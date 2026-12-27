"""Skills and attacks: buffs, status cures, combos, attack skills, basic attack (263 §6 to §8, 264 §4)."""

from __future__ import annotations

from collections.abc import Iterator, Sequence
from dataclasses import dataclass, replace

from ro_agent.behavior import close_up, gear, mech, needs, setbacks, spell_fist
from ro_agent.behavior.memory import CASTS, COMBO_WINDOW_MS, FIRE_WALL
from ro_agent.behavior.monsters import Assessed, describe
from ro_agent.behavior.movement import close_in, leave, no_way, off_its_cell, round_the_wall, step_back
from ro_agent.behavior.situation import FIST, Hold, Outcome, Situation
from ro_agent.behavior.town import quivers
from ro_agent.config.models import ComboRule, SkillRule
from ro_agent.config.values import Ref
from ro_agent.engine.types import ActionKind, Cell, Intent, JsonValue, Priority, SkillState, SkillTarget, Unit
from ro_agent.rules.conditions import (
    RESOURCE_LABELS,
    Check,
    Hits,
    Verdict,
    check_conditions,
    check_skill,
    judge,
    shown,
)
from ro_agent.rules.effects import refills
from ro_agent.rules.geometry import beyond, skill_distance, square_distance, towards
from ro_agent.rules.names import id_of, is_any
from ro_agent.rules.needs_table import AMMO
from ro_agent.rules.resources import amount_of, item_key

# Summon Spirit Sphere: one more each time, up to its level.
SPHERES_BY_LEVEL = 261
# A skill without a delay of its own still has one of 0.1 s on the server, which drops what comes sooner and says
# nothing about it (rathena min_skill_delay_limit, clif_skill_fail with display_skill_fail 2).
BETWEEN_SKILLS_MS = 300
# A friend walks on while we do: go this much nearer than the skill reaches.
NEARER_CELLS = 2
# The longest delay after a skill that a combo is still held open for.
MAX_DELAY_MS = 5_000
# Ammunition that is in the bag and was refused so often in a row cannot be used with what we have in our hands.
AMMO_TRIES = 3
# A few that a monster dropped are not put on in place of what is on.
WORTH_A_CHANGE = 30

# States in which the server drops every skill but the few that end them, without a word (rathena
# pc_cant_act2, clif_parse_skill_toid): EFST_BODYSTATE_*.
_HELPLESS = {875: "石化", 876: "冰凍", 877: "昏迷", 878: "睡眠", 880: "正在石化", 882: "被囚禁"}


# EFST_HEALTHSTATE_SILENCE: the server casts nothing and does not say why (rathena skill_isNotOk, sc.cant.cast).
SILENCED = 885
# Backstab steps behind the target, and the server refuses it to whoever stands on the same cell
# (rathena src/map/skills/thief/backstab.cpp:55).
_NOT_FROM_THE_SAME_CELL = frozenset({212})
ICE_WALL = 87
IDLE_CASTS = 2
_SAME_CELL = "和怪站在同一格，伺服器不讓放"
_NO_ROOM = "怪的背後沒有空位，伺服器不讓放"
# The one skill for friends that hurts something.
HEAL, UNDEAD = 28, "不死"


@dataclass(frozen=True, slots=True)
class Aim:
    kind: ActionKind
    args: dict[str, JsonValue]
    hits: Hits | None
    # Why the skill cannot be aimed; None: it can.
    problem: Check | None = None
    # The reach is all that is missing: how near we must get.
    reach: int | None = None


@dataclass(frozen=True, slots=True)
class Ally:
    """A friend in sight, with what the party list knows better than the eye."""

    unit: Unit
    name: str
    role: str | None = None


@dataclass(frozen=True, slots=True)
class Tried:
    """A skill that is not cast now. ``reach``: it would be, from this near."""

    label: str
    verdict: Verdict
    reach: int | None = None


def buffs(s: Situation) -> Outcome:
    return _own_skills(s, "buffs", s.config.buffs, Priority.BUFF)


def cures(s: Situation) -> Outcome:
    return _own_skills(s, "status_cure_skills", s.config.status_cure_skills, Priority.SUPPORT)


def _own_skills(s: Situation, key: str, rules: list[SkillRule], priority: Priority) -> Outcome:
    for index, rule in enumerate(rules):
        # Without either of these nothing tells when it is due again, and it would be cast without end.
        due = bool(rule.when_status_missing or rule.when_status_active or rule.cooldown_sec) or _refills(s, rule)
        extra = [] if due else [_spheres_due(s, rule)]
        if rule.when_status_missing and _broken_off(s, rule):
            extra.append(Check("skill", False, "被打就會中斷，等沒有怪在打再放"))
        out = try_rule(s, ("config", key, index), rule, priority, extra=extra)
        if out is not None:
            return out
    return None


def _broken_off(s: Situation, rule: SkillRule) -> bool:
    """The last try was broken off by a blow, and we are still being hit. Seen live: with two monsters on her an arch
    bishop began four buffs again every eleven seconds; 116 of 149 were broken off, and with them went the time to
    strike."""
    return bool(s.attackers) and f"skill:{id_of(s.profile.names, 'skill', rule.skill)}" in s.memory.broken


def _spheres_due(s: Situation, rule: SkillRule) -> Check:
    """``spirits_below`` says when by itself, except that Summon Spirit Sphere stops at as many as its level."""
    if rule.spirits_below is None:
        return Check("skill", False, "沒有寫狀態條件或 cooldown_sec，無法判斷何時該放")
    skill_id = id_of(s.profile.names, "skill", rule.skill)
    level = next((k.level for k in s.frame.skills if k.skill_id == skill_id), 0) if skill_id == SPHERES_BY_LEVEL else 0
    full = bool(level) and (s.me.spirits or 0) >= level
    return Check("skill", not full, f"氣球已經有 {s.me.spirits} 個，這個等級最多就這麼多")


def _refills(s: Situation, rule: SkillRule) -> bool:
    skill_id = id_of(s.profile.names, "skill", rule.skill)
    return refills(skill_id, hp=rule.hp_below is not None, sp=rule.sp_below is not None)


def fight(s: Situation, first: Sequence[SkillRule] = (), skills: bool = True) -> Outcome:
    """``first``: what goes before the skills of the settings (a trial knows its monsters). Without ``skills`` the
    SP is being kept for something later."""
    if s.target is None:
        return None
    back = step_back(s, s.target)
    if back is not None:
        return back
    nearer: list[int] = []
    skill = attack_rules(s, first, nearer) if skills else None
    # Before a weaker skill that would do from here. Seen live: a shadow stood on our cell for five minutes, and not one
    # Backstab was cast; and with a wall behind the shadow the step was never taken, for Envenom was always ready.
    if s.on_its_cell and (aside := off_its_cell(s, s.target)) is not None:
        return aside
    if skill is not None:
        return skill
    if nearer and not s.hand_to_hand:
        # Seen live: nine cells off along a slant is out of reach of a skill that reaches nine. A summoner with 6,475 SP
        # beat a monster of 545,000 HP with the staff from there for a minute.
        return close_in(s, s.target, max(nearer))
    return _basic_attack(s, s.target)


def attack_rules(s: Situation, first: Sequence[SkillRule] = (), nearer: list[int] | None = None) -> Intent | None:
    """Combos, then attack skills. Also asked when something more urgent goes first, to show what is passed over.
    ``nearer`` takes from how near those could be cast that only the distance keeps from it."""
    if s.target is None:
        return None
    for wish in first:
        out = try_rule(s, ("config", "attack_skills"), wish, Priority.COMBAT, target=s.target)
        if out is not None:
            return out
    combo = s.memory.combo
    for index, rule in enumerate(s.config.combo_skills):
        path = ("config", "combo_skills", index)
        out = try_rule(s, path, rule, Priority.COMBAT, target=s.target, extra=[_combo_open(s, rule, combo)])
        if out is not None:
            return out
    # What the settings keep of the SP is for the next fights. Of this one there is no next. Seen live: 70 seconds of
    # plain blows at 500 a second with 190 SP left, for a skill that does 5,000 for 16 SP. The small ones beside it
    # make it hit us twice as often, so they are worth as much.
    spends = s.foe_is_here or s.all_sp
    gap = close_up.gap_ms(s)
    target = s.target if gap is None else close_up.awake_one(s, s.target)
    slow: list[tuple[int, SkillRule]] = []
    for index, attack in enumerate(s.config.attack_skills):
        used: SkillRule = attack
        if id_of(s.profile.names, "skill", attack.skill) == FIST:
            if s.fist_is_on and not spell_fist.is_due(s):
                return None  # The blows do more now than what follows.
            if _knows(s, attack) and (bolt := _bolt_for_the_fist(s, index, nearer)) is not None:
                return bolt
            continue
        if spends and _knows(s, attack):
            # Of the first one only: the next would take the SP for it while it cools down.
            used, spends = attack.model_copy(update={"sp_above": None, "min_sp_after": None}), False
        broken = close_up.breaks_off(s, _learned(s, attack), gap)
        if broken is not None:
            slow.append((index, used))
        path, extra = ("config", "attack_skills", index), [] if broken is None else [broken]
        out = try_rule(s, path, used, Priority.COMBAT, target=target, extra=extra, nearer=nearer)
        if out is not None:
            return out
    # Nothing quicker is left: a blow may miss, and to stand there and take them is worse.
    for index, used in slow:
        out = try_rule(s, ("config", "attack_skills", index), used, Priority.COMBAT, target=target, nearer=nearer)
        if out is not None:
            return out
    return None


def _bolt_for_the_fist(s: Situation, fist: int, nearer: list[int] | None) -> Intent | None:
    """Spell Fist goes into a bolt that is being cast (behavior.spell_fist): of those the settings have for this target
    the one learned highest, for its level counts for minutes, but none of the target's own element. What the settings
    keep of the SP for later bolts does not count, for this one is not let go of."""
    ready = attempt(s, ("config", "attack_skills", fist), s.config.attack_skills[fist], Priority.COMBAT)
    if isinstance(ready, Tried):
        s.skip_rule(ready.label, ready.verdict)
        return None
    levels = {skill.skill_id: skill.level for skill in s.frame.skills if skill.skill_id in spell_fist.BOLTS}
    element = s.target.unit.element if s.target is not None else None
    bolts = [
        (index, rule, levels[skill_id])
        for index, rule in enumerate(s.config.attack_skills)
        if (skill_id := id_of(s.profile.names, "skill", rule.skill)) in levels
        and (element is None or spell_fist.BOLTS[skill_id] != element)
    ]
    for index, rule, _ in sorted(bolts, key=lambda bolt: -bolt[2]):
        plain = rule.model_copy(update={"sp_above": None, "min_sp_after": None})
        path = ("config", "attack_skills", index)
        out = try_rule(s, path, plain, Priority.COMBAT, target=s.target, nearer=nearer)
        if out is not None:
            return replace(out, reason=f"先詠唱，再接{ready.label}；{out.reason}")
    return None


def _learned(s: Situation, rule: SkillRule) -> SkillState | None:
    skill_id = id_of(s.profile.names, "skill", rule.skill)
    return next((skill for skill in s.frame.skills if skill.skill_id == skill_id and skill.level > 0), None)


def _knows(s: Situation, rule: SkillRule) -> bool:
    return _learned(s, rule) is not None


def _combo_open(s: Situation, rule: ComboRule, last: tuple[int, int] | None) -> Check:
    before = id_of(s.profile.names, "skill", rule.after_skill)
    label = s.label("skill", rule.after_skill)
    if before is None:
        return Check("after_skill", None, f"查不到前置技能「{label}」")
    if last is None or last[0] != before:
        return Check("after_skill", False, f"還沒看到{label}成功")
    # The delay after the skill before does not count: nothing can follow until it is over.
    since = max(last[1], min(s.me.global_ready_at_ms or 0, last[1] + MAX_DELAY_MS))
    return Check("after_skill", s.now - since <= COMBO_WINDOW_MS, f"{label}的接續時間已過")


def try_rule(
    s: Situation,
    path: tuple[str | int, ...],
    rule: SkillRule,
    priority: Priority,
    *,
    target: Assessed | None = None,
    extra: Sequence[Check] = (),
    nearer: list[int] | None = None,
) -> Intent | None:
    out = attempt(s, path, rule, priority, target=target, extra=extra)
    if isinstance(out, Tried):
        if nearer is not None and out.reach is not None:
            nearer.append(out.reach)
        s.skip_rule(out.label, out.verdict)
        return None
    return out


def attempt(
    s: Situation,
    path: tuple[str | int, ...],
    rule: SkillRule,
    priority: Priority,
    *,
    target: Assessed | None = None,
    ally: Ally | None = None,
    extra: Sequence[Check] = (),
) -> Intent | Tried:
    skill_id = id_of(s.profile.names, "skill", rule.skill)
    skill = next((k for k in s.frame.skills if k.skill_id == skill_id), None) if skill_id is not None else None
    label = s.label("skill", rule.skill)
    if skill_id is None:
        return Tried(label, Verdict(None, "查不到這個技能", s.profile.where(*path, "skill")))
    if label == str(skill_id) and skill is not None and skill.name:
        label = skill.name  # a bare number in the settings, or a skill of our own
    level = 1 if skill is None else skill.level if rule.level is None or rule.use_learned_max else rule.level
    aim = None if skill is None else _aim_ally(s, skill, ally) if ally is not None else _aim(s, skill, target)
    # The cost seen is that of the learned level; a lower level never costs more, so this errs on the safe side.
    cost = {} if skill is None else {"sp": skill.sp_cost, "hp": skill.hp_cost, "ap": skill.ap_cost}
    facts = s.facts(
        target=ally.unit if ally else target.unit if target else None,
        skill=None if skill is None else replace(skill, name=label),
        cost=cost,
        hits=aim.hits if aim else None,
        last_used_ms=s.memory.last_used.get(f"skill:{skill_id}"),
        role=ally.role if ally else None,
    )

    def checks() -> Iterator[Check]:
        yield from check_skill(rule, facts)
        yield from extra
        if s.locked(ActionKind.TELEPORT, *CASTS) is not None:
            yield Check("skill", False, "上一次施法的結果不明，對帳前不再施法")
        if (state := next((x for x in s.me.statuses or () if x in _HELPLESS), None)) is not None and state not in {
            id_of(s.profile.names, "status", ref) for ref in rule.when_status_active
        }:
            yield Check("skill", False, f"{_HELPLESS[state]}，現在不能施法")
        if not isinstance(rule, ComboRule) and s.now - _last_cast_ms(s) < BETWEEN_SKILLS_MS:
            yield Check("skill", False, "剛放完上一招")
        if (refused := s.memory.why_suspended(f"skill:{skill_id}")) is not None:
            yield Check("skill", False, refused)
        if SILENCED in (s.me.statuses or ()):
            yield Check("skill", False, "沉默中，不能施法")
        yield from mech.checks(s, skill_id)
        yield from needs.checks(s, skill_id, level)
        yield from check_conditions(rule, facts)

    verdict = judge(checks(), s.profile, *path)
    if verdict.fires and aim is not None and aim.problem is not None:
        verdict = judge(iter([aim.problem]), s.profile, *path)
        s.on_its_cell = s.on_its_cell or aim.problem.text in {_SAME_CELL, _NO_ROOM}
        return Tried(label, verdict, aim.reach)
    if not verdict.fires or skill is None or aim is None:
        return Tried(label, verdict)
    if target and skill_id in _NOT_FROM_THE_SAME_CELL and s.memory.idle_casts[0] == target.unit.key:
        if s.memory.idle_casts[1] >= IDLE_CASTS and s.memory.why_suspended("aside") is None:
            # Seen live: a minute and a half of Backstabs that never came, two cells away as the client had it.
            s.on_its_cell = True
            return Tried(label, Verdict(False, "連續放了都沒有結果，換個位置", s.profile.where(*path)))
    dressed = gear.for_skill(s, skill_id, label)
    if dressed is not None:
        return dressed
    if (loaded := needs.load(s, skill_id, label)) is not None:
        return loaded
    if target and skill_id in _NOT_FROM_THE_SAME_CELL and s.me.cell is not None:
        s.memory.behind = beyond(s.me.cell, target.unit.cell)
    spent = {name: amount for name, amount in cost.items() if amount}
    return s.intent(
        aim.kind,
        {"skill_id": skill_id, "level": level, **aim.args},
        priority,
        f"{label} Lv{level}" + (f"（{ally.name}）" if ally else ""),
        _ally_why(s, rule, ally, spent) if ally else _why(s, rule, target, spent, aim),
        s.profile.where(*path),
        spent,
    )


def _last_cast_ms(s: Situation) -> int:
    return max((at for what, at in s.memory.last_used.items() if what.startswith("skill:")), default=-BETWEEN_SKILLS_MS)


def _ally_why(s: Situation, rule: SkillRule, ally: Ally, spent: dict[str, int]) -> str:
    unit = ally.unit
    if not unit.alive:
        parts = [f"{ally.name}倒下"]
    elif rule.target_hp_below is not None:
        parts = [f"{ally.name} HP {shown(unit.hp, unit.max_hp, rule.target_hp_below)} < {rule.target_hp_below}"]
    elif rule.target_status_missing:
        parts = [f"{ally.name}缺{'、'.join(s.label('status', ref) for ref in rule.target_status_missing)}狀態"]
    else:
        parts = [ally.name]
    return "，".join([*parts, *_spending(s, spent)])


def _spending(s: Situation, spent: dict[str, int]) -> Iterator[str]:
    for name, amount in spent.items():
        have = s.memory.reservations.available(s.frame, name)
        if have is not None:
            yield f"{RESOURCE_LABELS[name]} {have} → {have - amount}"


def _state_text(s: Situation, rule: SkillRule) -> Iterator[str]:
    """What of our own state made a rule for ourselves come true."""
    if rule.hp_below is not None:
        yield f"HP {shown(s.me.hp, s.me.max_hp, rule.hp_below)} < {rule.hp_below}"
    if rule.sp_below is not None:
        yield f"SP {shown(s.me.sp, s.me.max_sp, rule.sp_below)} < {rule.sp_below}"
    if rule.when_status_active:
        yield f"有{s.on_now(rule.when_status_active)}狀態"
    if rule.when_status_missing:
        yield "缺" + "、".join(s.label("status", ref) for ref in rule.when_status_missing) + "狀態"
    if rule.spirits_below is not None:
        yield f"氣球 {s.me.spirits} 個，少於 {rule.spirits_below}"


def _why(s: Situation, rule: SkillRule, target: Assessed | None, spent: dict[str, int], aim: Aim) -> str:
    parts = []
    if target is not None:
        parts.append(describe(target))
        if aim.hits is not None and rule.min_safe_hits is not None:
            parts.append(f"可命中 {aim.hits.safe} 隻")
    else:
        parts += _state_text(s, rule)
    parts.extend(_spending(s, spent))
    return "，".join(parts) or "條件都成立"


def _aim(s: Situation, skill: SkillState, target: Assessed | None) -> Aim:
    me = s.me.cell
    kind, none = ActionKind.CAST_UNIT, Hits(0)
    if skill.target is SkillTarget.PASSIVE:
        return Aim(kind, {}, none, Check("skill", False, "是被動技能，不能施放"))
    if target is None:
        if skill.target is SkillTarget.ENEMY:
            return Aim(kind, {}, none, Check("skill", False, "是攻擊技能，不能對自己放"))
        if skill.target is not SkillTarget.GROUND:
            return Aim(kind, {"target": "self"}, none)
        if me is None:
            return Aim(kind, {}, none, Check("skill", None, "自己的位置未知"))
        return Aim(ActionKind.CAST_GROUND, {"x": me[0], "y": me[1]}, none)
    if skill.target is SkillTarget.FRIEND and (skill.skill_id != HEAL or target.unit.element != UNDEAD):
        only = "只傷得到不死屬性的目標" if skill.skill_id == HEAL else "是輔助技能，不能攻擊"
        return Aim(kind, {}, none, Check("skill", False, only))
    if me is None:
        return Aim(kind, {}, none, Check("skill", None, "自己的位置未知"))
    if skill.target is SkillTarget.SELF:
        apart = square_distance(me, target.unit.cell)
        if not skill.splash_cells and skill.range_cells:
            # Cast on ourselves, but the server turns it on what we are hitting: the steps of the monk's combo.
            return Aim(kind, {"target": "self"}, Hits(1), _out_of_reach(s, skill, me, target.unit.cell))
        reached = apart <= skill.splash_cells
        problem = None if reached else Check("skill", False, f"以自己為中心 {skill.splash_cells} 格，打不到目標")
        return Aim(kind, {"target": "self"}, _hits(s, me, skill.splash_cells), problem)
    if skill.skill_id == FIRE_WALL:
        cell, problem = close_up.wall_cell(s, target.unit)
        # The reach is that of the wall, which stands beside us.
        return Aim(ActionKind.CAST_GROUND, {"x": cell[0], "y": cell[1]}, Hits(1), problem)
    if skill.target is SkillTarget.GROUND:
        cell, hits = _best_cell(s, skill, target)
        args: dict[str, JsonValue] = {"x": cell[0], "y": cell[1]}
        return Aim(ActionKind.CAST_GROUND, args, hits, _out_of_reach(s, skill, me, cell), _nearer(skill, me, cell))
    cell = target.unit.cell
    hits = _hits(s, cell, skill.splash_cells) if skill.splash_cells else Hits(1)
    return Aim(kind, {"target": target.unit.key}, hits, _out_of_reach(s, skill, me, cell), _nearer(skill, me, cell))


def _aim_ally(s: Situation, skill: SkillState, ally: Ally) -> Aim:
    me, cell, kind = s.me.cell, ally.unit.cell, ActionKind.CAST_UNIT
    if skill.target is SkillTarget.PASSIVE:
        return Aim(kind, {}, None, Check("skill", False, "是被動技能，不能施放"))
    if skill.target is SkillTarget.ENEMY:
        return Aim(kind, {}, None, Check("skill", False, "是攻擊技能，不能對隊友放"))
    if me is None:
        return Aim(kind, {}, None, Check("skill", None, "自己的位置未知"))
    apart = skill_distance(me, cell)
    if skill.target is SkillTarget.SELF:
        # It goes out from us to the whole party; how far is not always told.
        reach = skill.splash_cells
        problem = Check("skill", False, f"以自己為中心 {reach} 格，{ally.name}在 {apart} 格外")
        far = 0 < reach < square_distance(me, cell)
        return Aim(kind, {"target": "self"}, None, problem if far else None, reach if far else None)
    if skill.range_cells is None:
        return Aim(kind, {}, None, Check("skill", None, "射程未知"))
    far = apart > skill.range_cells
    problem = Check("skill", False, f"離{ally.name} {apart} 格，超過射程 {skill.range_cells} 格")
    args: dict[str, JsonValue] = {"target": ally.unit.key}
    if skill.target is SkillTarget.GROUND:
        kind, args = ActionKind.CAST_GROUND, {"x": cell[0], "y": cell[1]}
    return Aim(kind, args, None, problem if far else None, max(1, skill.range_cells - NEARER_CELLS) if far else None)


def _out_of_reach(s: Situation, skill: SkillState, me: Cell, cell: Cell) -> Check | None:
    if skill.range_cells is None:
        return Check("skill", None, "射程未知")
    apart, limit = square_distance(me, cell), max(s.stand_off, s.config.combat.max_distance)
    if skill_distance(me, cell) > skill.range_cells:
        return Check("skill", False, f"距離 {apart} 格，超過射程 {skill.range_cells} 格")
    if apart > limit:
        return Check("skill", False, f"距離 {apart} 格，超過設定的最大距離 {limit} 格")
    if apart == 0 and skill.skill_id in _NOT_FROM_THE_SAME_CELL:
        return Check("skill", False, _SAME_CELL)
    if skill.skill_id in _NOT_FROM_THE_SAME_CELL and s.now < s.memory.no_room.get(beyond(me, cell), 0):
        return Check("skill", False, _NO_ROOM)
    return None


def _nearer(skill: SkillState, me: Cell, cell: Cell) -> int | None:
    """From how near it reaches, if it does not from here."""
    if skill.range_cells is None or skill_distance(me, cell) <= skill.range_cells:
        return None
    return max(1, skill.range_cells - NEARER_CELLS)


def _hits(s: Situation, centre: Cell, reach: int) -> Hits:
    """Who an area skill would hit. One that must be left alone spoils the place, however many others there are."""
    inside = [m for m in s.monsters if square_distance(centre, m.unit.cell) <= reach]
    spoiled = next((m for m in inside if m.leave_alone is not None), None)
    note = None if spoiled is None else f"{spoiled.label}（{spoiled.leave_alone}）"
    return Hits(sum(1 for m in inside if m.leave_alone is None), note)


def walled(s: Situation) -> set[Cell]:
    """Where Ice Wall stands: the server refuses every ground skill there (cause 26, USESKILL_FAIL_POS)."""
    return {h.cell for h in s.frame.hazards or () if h.skill_id == ICE_WALL}


def _best_cell(s: Situation, skill: SkillState, target: Assessed) -> tuple[Cell, Hits]:
    """The cell that hits most and still the target. Only cells a monster stands on: those are sure to be ground."""
    aim_at = target.unit.cell
    cells = {m.unit.cell for m in s.monsters if square_distance(m.unit.cell, aim_at) <= skill.splash_cells} | {aim_at}
    cells = cells - walled(s) or {aim_at}
    places = [(cell, _hits(s, cell, skill.splash_cells)) for cell in cells]

    def worth(place: tuple[Cell, Hits]) -> tuple[bool, bool, int, int, Cell]:
        cell, hits = place
        me = s.me.cell
        reached = me is not None and _out_of_reach(s, skill, me, cell) is None
        return hits.forbidden is None, reached, hits.safe, -square_distance(cell, aim_at), cell

    return max(places, key=worth)


def _basic_attack(s: Situation, target: Assessed) -> Outcome:
    combat = s.config.combat
    source = s.where("combat", "basic_attack_fallback")
    key, me = target.unit.key, s.me.cell
    apart = None if me is None else square_distance(me, target.unit.cell)
    if apart is None:
        return Hold("自己的位置未知，先不攻擊")
    if apart > combat.max_distance or (not s.by_hand and apart > combat.preferred_distance):
        return close_in(s, target)
    if not s.by_hand:
        s.skip("普攻", "設定為不用普攻", source)
        return Hold("技能都不適用，也不用普攻")
    # With magic one stands further off than a staff reaches.
    reach = min(combat.preferred_distance, s.me.attack_range or 1) if s.hand_to_hand else combat.preferred_distance
    in_reach = apart <= (s.me.attack_range or reach)
    if s.memory.attack_goes_on(key, s.now, in_reach):
        return Hold(f"持續攻擊{describe(target)}")
    if apart > 1 and target.unit.in_sight_line is False:
        return round_the_wall(s, target)
    if me is not None and apart > reach:
        # The host walks up by itself when the weapon does not reach, and knows nothing of avoid zones.
        if no_way(s, target, towards(me, target.unit.cell, apart - reach)):
            return None
    reason = f"{'技能都不適用，' if s.config.attack_skills else ''}{describe(target)}"
    return s.intent(ActionKind.ATTACK, {"target": key}, Priority.COMBAT, f"普攻{target.label}", reason, source)


def stop_wrong_attack(s: Situation) -> Outcome:
    """The host keeps hitting until told otherwise, so an attack on something that may not be hit must be ended."""
    wrong = next((m for m in s.monsters if m.unit.key == s.memory.attacking and m.forbidden is not None), None)
    if wrong is None or s.me.casting is not False:
        return None
    if s.waiting(ActionKind.STOP_ATTACK):
        return Hold(f"等待停止攻擊{wrong.label}")
    reason = f"{wrong.label}{wrong.forbidden}"
    return s.intent(ActionKind.STOP_ATTACK, {}, Priority.COMBAT, "停止攻擊", reason, wrong.source)


def ammo(s: Situation) -> Outcome:
    """Arrows and bullets: on goes the first kind of the list that is in the bag (265 §5.2)."""
    refs = s.config.combat.auto_ammo
    source = s.where("combat", "auto_ammo")
    if not refs or s.config.lock_map.attack_mode == "none":
        return None
    if s.no_bow:
        s.skip("換上箭矢", "還沒有弓，先用手上的武器打", source)
        return None
    on = s.me.ammo_item_id
    if on is None:
        return Hold("彈藥裝備狀態未知，先不攻擊")
    shoots = on != 0 and (amount_of(s.frame, item_key(on)) or 0) > 0
    named = is_any(s.profile.names, "item", refs, on)
    for ref in refs:
        label, item_id = s.label("item", ref), id_of(s.profile.names, "item", ref)
        if shoots and item_id == on:
            return None
        stacks = [b for b in s.frame.bag if b.item_id == item_id and b.amount > 0]
        total = sum(b.amount for b in stacks)
        problem = None
        if item_id is None:
            problem = "查不到這個物品"
        elif (refused := s.memory.why_suspended(f"ammo:{item_id}")) is not None:
            problem = refused
        elif not stacks:
            problem = "背包沒有"
        elif shoots and (total < WORTH_A_CHANGE or (named and AMMO.get(item_id) != AMMO.get(on))):
            # Another kind was put on for a skill (needs.load); the next one that wants this changes it back.
            continue
        if problem is not None:
            if not shoots:
                s.skip(label, problem, source)
            continue
        stack = min(stacks, key=lambda b: b.index)
        why = f"排在{s.label('item', on)}前面" if shoots else "目前沒有彈藥"
        return s.intent(
            ActionKind.EQUIP_AMMO,
            {"index": stack.index, "item_id": item_id, "fingerprint": stack.fingerprint},
            Priority.SUPPORT,
            f"換上{label}",
            f"{why}，{label}剩 {total} 個",
            source,
        )
    if shoots:
        return None
    if s.config.combat.ammo_optional:
        return None
    left = [s.label("item", ref) for ref in refs if _in_bag(s, ref)]
    if left and setbacks.goes_on(s) and not useless_ammo(s):
        return Hold(f"{'、'.join(left)}剛才換不上，馬上再試")
    if left:
        return leave(s, "no_supply", f"沒有可用的彈藥：背包有{'、'.join(left)}，但裝不上，請確認拿的武器和職業")
    return leave(s, "no_supply", f"彈藥用完：{'、'.join(s.label('item', ref) for ref in refs)}都沒有了")


def useless_ammo(s: Situation) -> bool:
    """There is some, and the game has refused every kind of it again and again. Once may be the moment: right after
    another item it refuses that too."""
    ids = [id_of(s.profile.names, "item", ref) for ref in s.config.combat.auto_ammo if _in_bag(s, ref)]
    return bool(ids) and all(s.memory.refused_times(f"ammo:{item_id}") >= AMMO_TRIES for item_id in ids)


def out_of_ammo(s: Situation) -> bool:
    """Nothing to shoot with, and the player wants no fight without."""
    combat = s.config.combat
    if not combat.auto_ammo or combat.ammo_optional or s.no_bow or s.config.lock_map.attack_mode == "none":
        return False
    return not any(_in_bag(s, ref) for ref in combat.auto_ammo)


def _in_bag(s: Situation, ref: Ref) -> bool:
    item_id = id_of(s.profile.names, "item", ref)
    if item_id is None:
        return False
    return quivers.held(s, item_id) > 0 or any(b.item_id == item_id and b.amount > 0 for b in s.frame.bag)
