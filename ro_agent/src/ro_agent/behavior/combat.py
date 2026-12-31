"""Skills and attacks: buffs, status cures, combos, attack skills, basic attack (263 §6 to §8, 264 §4)."""

from __future__ import annotations

from collections.abc import Iterator, Sequence
from dataclasses import dataclass, replace

from ro_agent.behavior import (
    close_up,
    gear,
    hatred,
    mech,
    mild_wind,
    needs,
    setbacks,
    shafts,
    spell_fist,
    steal,
    thrift,
)
from ro_agent.behavior.escape import flies_on, fly_off
from ro_agent.behavior.memory import CASTS, COMBO_WINDOW_MS, FIRE_WALL, Memory, vain_key
from ro_agent.behavior.monsters import Assessed, describe
from ro_agent.behavior.movement import close_in, leave, no_way, off_its_cell, round_the_wall, step_back
from ro_agent.behavior.situation import FIST, HELPLESS, SILENCED, Halt, Hold, Outcome, Situation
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
from ro_agent.rules.effects import SAFETY_WALL, refills
from ro_agent.rules.geometry import beyond, skill_distance, square_distance, towards
from ro_agent.rules.names import id_of, is_any
from ro_agent.rules.needs_table import AMMO
from ro_agent.rules.one_a_blow import ONE_A_BLOW
from ro_agent.rules.resources import amount_of, item_key

# Summon Spirit Sphere: one more each time, up to its level.
SPHERES_BY_LEVEL = 261
# A skill without a delay of its own still has one of 0.1 s on the server, which drops what comes sooner and says
# nothing about it (rathena min_skill_delay_limit, clif_skill_fail with display_skill_fail 2).
BETWEEN_SKILLS_MS = 300
# For a skill that is ready so soon we stand and wait, rather than walk up for one blow or load for a weaker skill.
SOON_MS = 1_000
# Between two casts of a skill whose level goes by the target: until its state is seen.
CHOICE_SEC = 3
# A friend walks on while we do: go this much nearer than the skill reaches.
NEARER_CELLS = 2
# The longest delay after a skill that a combo is still held open for.
MAX_DELAY_MS = 5_000
# Ammunition that is in the bag and was refused so often in a row cannot be used with what we have in our hands.
AMMO_TRIES = 3

# Backstab steps behind the target, and the server refuses it to whoever stands on the same cell
# (rathena src/map/skills/thief/backstab.cpp:55).
_NOT_FROM_THE_SAME_CELL = frozenset({212})
ICE_WALL = 87
# Milliseconds for a cell (rathena db/re/mob_db.yml, WalkSpeed): most monsters are between these two.
QUICK_PACE_MS, SLOW_PACE_MS = 150, 400
IDLE_CASTS = 2
# A skill that reaches no farther is cast from beside the monster.
AT_HAND = 3
# With SP for fewer blows than these there is no fight left in us.
FEW_BLOWS = 4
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
    """A skill that is not cast now. ``reach``: it would be, from this near. ``soon``: from here, within SOON_MS."""

    label: str
    verdict: Verdict
    reach: int | None = None
    soon: bool = False


def buffs(s: Situation) -> Outcome:
    if flies_on(s):
        # Not where we stay for a moment only. Seen live: a wizard cast Energy Coat and Mystical Amplification in each
        # of the places where he came down, two seconds, and lost 1,900 of 6,400 HP there.
        return None
    return _own_skills(s, "buffs", s.config.buffs, Priority.BUFF)


def cures(s: Situation) -> Outcome:
    return _own_skills(s, "status_cure_skills", s.config.status_cure_skills, Priority.SUPPORT)


def _own_skills(s: Situation, key: str, rules: list[SkillRule], priority: Priority) -> Outcome:
    for index, wish in enumerate(rules):
        chosen = _by_the_target(s, wish)
        if chosen is None:
            continue
        rule, star = chosen
        # Without either of these nothing tells when it is due again, and it would be cast without end.
        shelter = id_of(s.profile.names, "skill", rule.skill) == SAFETY_WALL
        due = bool(rule.when_status_missing or rule.when_status_active or rule.cooldown_sec) or _refills(s, rule)
        extra = [close_up.wants_shelter(s)] if shelter else [] if due else [_spheres_due(s, rule)]
        if rule.when_status_missing and _broken_off(s, rule):
            extra.append(Check("skill", False, "被打就會中斷，等沒有怪在打再放"))
        if rule.monsters:
            # There is no target here to hold them against: it is about who beats us.
            extra.append(_beaten_by(s, rule))
            rule = rule.model_copy(update={"monsters": []})
        out = try_rule(s, ("config", key, index), rule, priority, target=s.target if star else None, extra=extra)
        if out is not None:
            return out if star is None else s.once_sent(out, hatred.asked(s, star))
    return None


def _beaten_by(s: Situation, rule: SkillRule) -> Check:
    asked = [is_any(s.profile.names, "monster", rule.monsters, m.unit.class_id) for m in s.attackers]
    return Check("monsters", True in asked, "指定的怪物沒有在打我們")


def _by_the_target(s: Situation, rule: SkillRule) -> tuple[SkillRule, int | None] | None:
    """Three skills whose level is no strength but says what: unless the settings name one, it goes by the target. The
    number is the star of behavior.hatred. None: not now."""
    skill = id_of(s.profile.names, "skill", rule.skill)
    if rule.level is not None or skill not in {mild_wind.WIND, hatred.HATE, hatred.DOCUMENT}:
        return rule, None
    known = _learned(s, rule)
    if known is None:
        return rule, None  # And it will be said that it is not learned.
    level: int | None
    star: int | None = None
    if skill != mild_wind.WIND:
        hatred.see(s)
    if skill == mild_wind.WIND:
        level = mild_wind.level_for(s, known.level)
    elif skill == hatred.HATE:
        level = star = hatred.star_for(s, known.level)
    else:
        hate = s.learned(hatred.HATE)
        due = known.level >= hatred.WIPES_HATRED and hate is not None and hatred.is_out_of_date(s, hate.level)
        level, star = (hatred.WIPES_HATRED, 0) if due else (None, None)
    if level is None:
        return None
    changes = {"level": level, "use_learned_max": False, "cooldown_sec": rule.cooldown_sec or CHOICE_SEC}
    return rule.model_copy(update=changes), star


def _broken_off(s: Situation, rule: SkillRule) -> bool:
    """The last try was broken off by a blow, and we are still being hit. Seen live: with two monsters on her an arch
    bishop began four buffs again every eleven seconds; 116 of 149 were broken off, and with them went the time to
    strike."""
    return bool(s.attackers) and f"skill:{id_of(s.profile.names, 'skill', rule.skill)}" in s.memory.broken


def _spheres_due(s: Situation, rule: SkillRule) -> Check:
    """``spirits_below`` says when by itself, except that Summon Spirit Sphere stops at as many as its level."""
    if rule.spirits_below is None:
        return Check("skill", False, "沒有寫狀態條件，也沒有寫間隔秒數（cooldown_sec），不知道什麼時候該放")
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
    if _is_behind_a_wall(s, s.target):
        return round_the_wall(s, s.target)
    nearer: list[int] = []
    # Seen live: a soul reaper cast Espa and Curse Explosion, 95 SP each, at a White Plant of 7 HP.
    skills = skills and s.target.unit.class_id not in ONE_A_BLOW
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
    if s.next_skill and not s.hand_to_hand:
        # Seen live: a ninja threw every second shuriken from one cell away. The blow of the knife in between had walked
        # her up to the monster, and after it she stepped back again. And a shot in between of a gun that reaches costs
        # more than it does: a Night Watch had 0.9 seconds between two Fire Dances with it and 0.6 without, 3.6 and 2.3
        # between two of Magazine for One, which hits fifty times as hard.
        return Hold(f"等{s.next_skill}可以再用")
    return _basic_attack(s, s.target)


def _is_behind_a_wall(s: Situation, target: Assessed) -> bool:
    """Neither does the server say so of a spell. Seen live: the last stone of the warlocks' trial was behind a pillar
    seven cells off, and a wizard cast at it for nine minutes. In the hunting ground such a one is no target at all."""
    me = s.me.cell
    ranged = s.config.combat.preferred_distance > 1 and not s.hand_to_hand
    hidden = target.unit.in_sight_line is False
    return ranged and hidden and me is not None and square_distance(me, target.unit.cell) > 1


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
    short = Short(s, target)
    for index, attack in enumerate(s.config.attack_skills):
        path, used = ("config", "attack_skills", index), attack
        if id_of(s.profile.names, "skill", attack.skill) == FIST:
            if s.fist_is_on and not spell_fist.is_due(s):
                return None  # The blows do more now than what follows.
            if _knows(s, attack) and (bolt := _bolt_for_the_fist(s, index, nearer)) is not None:
                return bolt
            continue
        if spends and _knows(s, attack) and id_of(s.profile.names, "skill", attack.skill) not in steal.THEFTS:
            # Of the first one only: the next would take the SP for it while it cools down. One for a crowd or for a
            # moment is mostly not cast at all. Seen live: a stalker with 200 of 640 SP struck three snowmen by hand,
            # and drank 33 of the best potions in a minute.
            used = attack.model_copy(update={"sp_above": None, "min_sp_after": None})
            spends = not _does_the_work(s, attack)
        elif s.packs and (attack.min_safe_hits or 1) > 1 and thrift.is_built_in(s, *path):
            # Seen live in Sara's memories: ten guards came at a ranger with 270 of 1,300 SP. One Arrow Storm takes four
            # fifths of the HP of each, but it waited for 25 % of the SP, and Double Strafe kept them under that. She
            # drank 120 potions in two minutes; another one died.
            used = attack.model_copy(update={"sp_above": None, "min_sp_after": None})
        broken = close_up.breaks_off(s, _learned(s, attack), gap)
        if broken is not None:
            slow.append((index, used))
        extra = [] if broken is None else [broken]
        out = try_rule(s, path, used, Priority.COMBAT, target=target, extra=extra, nearer=nearer)
        if out is not None and (out := short.of_sp(index, used, out)) is not None:
            return out
        short.passed(index, used, extra)
    # Nothing quicker is left: a blow may miss, and to stand there and take them is worse.
    short = Short(s, target)
    for index, used in slow:
        out = try_rule(s, ("config", "attack_skills", index), used, Priority.COMBAT, target=target, nearer=nearer)
        if out is not None and (out := short.of_sp(index, used, out)) is not None:
            return out
        short.passed(index, used, [])
    return None


class Short:
    """The attacks that only the SP keep from us, while we go down the list (behavior.thrift)."""

    def __init__(self, s: Situation, target: Assessed | None) -> None:
        self.s, self.target = s, target
        self.waiting: list[tuple[int, SkillRule, Sequence[Check]]] = []

    def passed(self, index: int, rule: SkillRule, extra: Sequence[Check]) -> None:
        skill = _learned(self.s, rule)
        if skill is None or skill.skill_id in steal.THEFTS or not self._is_ours_to_change(index):
            return
        if thrift.is_held_back(self.s, rule, skill):
            self.waiting.append((index, rule, extra))

    def of_sp(self, index: int, rule: SkillRule, out: Intent) -> Intent | None:
        """``out`` would be cast now. The first above it that does more with the same SP goes instead; None: it is worth
        waiting for."""
        s, weak = self.s, _learned(self.s, rule)
        if weak is None or weak.skill_id in steal.THEFTS or not self._is_ours_to_change(index):
            return out
        for at, wish, extra in self.waiting:
            strong = _learned(s, wish)
            if strong is None or not thrift.does_more(s, strong, weak, self._hp_left()):
                continue
            path = ("config", "attack_skills", at)
            free = wish.model_copy(update={"sp_above": None, "min_sp_after": None})
            tried = attempt(s, path, free, Priority.COMBAT, target=self.target, extra=extra)
            if isinstance(tried, Intent):
                return replace(tried, reason=f"SP 不多，先放同樣 SP 傷害較高的；{tried.reason}")
            if not tried.soon and thrift.comes_soon(s, strong.sp_cost or 0):
                tried = attempt(s, path, free, Priority.COMBAT, target=self.target, extra=extra, paid=True)
            if isinstance(tried, Intent) or tried.soon:
                if isinstance(tried, Tried) and not s.next_skill:
                    s.next_skill = tried.label
                name = s.label("skill", wish.skill)
                s.skip(s.label("skill", rule.skill), f"SP 留給{name}，同樣的 SP 傷害較高", s.profile.where(*path))
                return None
        return out

    def _is_ours_to_change(self, index: int) -> bool:
        return thrift.is_built_in(self.s, "config", "attack_skills", index)

    def _hp_left(self) -> int | None:
        if self.target is None:
            return None
        unit = self.target.unit
        return unit.hp or unit.max_hp or self.s.memory.most_hp.get(unit.class_id or 0)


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


def _does_the_work(s: Situation, rule: SkillRule) -> bool:
    """No theft, and nothing for a crowd or for a certain moment only."""
    theft = id_of(s.profile.names, "skill", rule.skill) in steal.THEFTS
    return not theft and (rule.min_safe_hits or 1) <= 1 and not rule.when_status_active


def is_spent(s: Situation) -> bool:
    """The SP is as good as gone for the skill that does the work, so each monster takes half a minute."""
    works = (_learned(s, rule) for rule in s.config.attack_skills if _does_the_work(s, rule))
    main = next((skill for skill in works if skill is not None), None)
    return main is not None and s.me.sp is not None and s.me.sp < FEW_BLOWS * (main.sp_cost or 0)


def _learned(s: Situation, rule: SkillRule) -> SkillState | None:
    """None also for one that the rule leaves alone until it is learned further, or the character is older."""
    if rule.base_level_at_least is not None and (s.me.base_level or 0) < rule.base_level_at_least:
        return None
    skill = s.learned(id_of(s.profile.names, "skill", rule.skill))
    return None if skill is None or skill.level < (rule.learned_at_least or 1) else skill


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
        if target is not None and out.soon and not s.next_skill:
            s.next_skill = out.label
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
    paid: bool = False,
) -> Intent | Tried:
    """``paid``: as if there were SP enough."""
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
    cost = {} if skill is None else {"sp": 0 if paid else skill.sp_cost, "hp": skill.hp_cost, "ap": skill.ap_cost}
    facts = s.facts(
        target=ally.unit if ally else target.unit if target else None,
        skill=None if skill is None else replace(skill, name=label),
        cost=cost,
        hits=aim.hits if aim else None,
        last_used_ms=s.memory.last_used.get(f"skill:{skill_id}"),
        role=ally.role if ally else None,
    )

    def checks(timed: bool = True) -> Iterator[Check]:
        if skill is not None and skill.level > 0 and s.is_beyond(skill):
            yield Check("skill", False, f"要 {skill.sp_cost:,} SP，上限只有 {s.me.max_sp:,}，要再升級才放得出來")
        yield from check_skill(rule, facts, timed=timed)
        yield from extra
        if s.locked(ActionKind.TELEPORT, *CASTS) is not None:
            yield Check("skill", False, "上一次施法的結果不明，對帳前不再施法")
        if (state := next((x for x in s.me.statuses or () if x in HELPLESS), None)) is not None and state not in {
            id_of(s.profile.names, "status", ref) for ref in rule.when_status_active
        }:
            yield Check("skill", False, f"{HELPLESS[state]}，現在不能施法")
        if timed and not isinstance(rule, ComboRule) and s.now - _last_cast_ms(s) < BETWEEN_SKILLS_MS:
            yield Check("skill", False, "剛放完上一招")
        if timed or f"skill:{skill_id}" not in s.memory.suspended:
            if (refused := s.memory.why_suspended(f"skill:{skill_id}")) is not None:
                yield Check("skill", False, refused)
        if target is not None and skill_id is not None and target.unit.class_id is not None:
            # Seen live: a warlock cast 靈魂爆炸 at an elder for three minutes. It takes nothing from ghost.
            if (vain := s.memory.why_suspended(vain_key(skill_id, target.unit.class_id))) is not None:
                yield Check("skill", False, vain)
        if SILENCED in (s.me.statuses or ()):
            yield Check("skill", False, "沉默中，不能施法")
        yield from mech.checks(s, skill_id)
        yield from needs.checks(s, skill_id, level)
        yield from steal.checks(s, skill_id, target)
        if target is not None and skill is not None and (skill.range_cells or AT_HAND + 1) <= AT_HAND:
            # It keeps a request for a skill from close by until our next step, and that never comes when we were
            # stopped. A plain blow sets it right. Seen live: a stalker cast five times in ten seconds at the snowman
            # beside it, while three of them took 6,000 of its 9,600 HP.
            yield Check("skill", not s.memory.is_deaf(target.unit.key, s.now), "上一招沒有回應，先普攻一下")
        yield from check_conditions(rule, facts)

    verdict = judge(checks(), s.profile, *path)
    if verdict.fires and aim is not None and aim.problem is not None:
        verdict = judge(iter([aim.problem]), s.profile, *path)
        s.on_its_cell = s.on_its_cell or aim.problem.text in {_SAME_CELL, _NO_ROOM}
        return Tried(label, verdict, aim.reach)
    if skill is None or aim is None:
        return Tried(label, verdict)
    if not verdict.fires:
        soon = aim.problem is None and _is_ready_soon(s, skill) and judge(checks(timed=False), s.profile, *path).fires
        return Tried(label, verdict, soon=soon)
    if target and skill_id in _NOT_FROM_THE_SAME_CELL and s.memory.idle_casts[0] == target.unit.key:
        if s.memory.idle_casts[1] >= IDLE_CASTS and s.memory.why_suspended("aside") is None:
            # Seen live: a minute and a half of Backstabs that never came, two cells away as the client had it.
            s.on_its_cell = True
            return Tried(label, Verdict(False, "連續放了都沒有結果，換個位置", s.profile.where(*path)))
    dressed = gear.for_skill(s, skill_id, label)
    if dressed is not None:
        return dressed
    if (loaded := needs.load(s, skill_id, label)) is not None:
        if target is not None and s.next_skill:
            # Seen live: from kunai to shuriken and back, twice within five seconds, and nothing was thrown meanwhile.
            text = f"{s.next_skill}馬上可以再用，先不換彈藥"
            return Tried(label, Verdict(False, text, s.profile.where(*path)))
        return loaded
    spent = {name: amount for name, amount in cost.items() if amount}
    out = s.intent(
        aim.kind,
        {"skill_id": skill_id, "level": level, **aim.args},
        priority,
        f"{label} Lv{level}" + (f"（{ally.name}）" if ally else ""),
        _ally_why(s, rule, ally, spent) if ally else _why(s, rule, target, spent, aim),
        s.profile.where(*path),
        spent,
    )
    if target and skill_id in _NOT_FROM_THE_SAME_CELL and s.me.cell is not None:
        behind = beyond(s.me.cell, target.unit.cell)

        def takes_us_there(memory: Memory) -> None:
            memory.behind = behind

        return s.once_sent(out, takes_us_there)
    return out


def _is_ready_soon(s: Situation, skill: SkillState) -> bool:
    """Only the time keeps it from us, and not for long."""
    if skill.ready_at_ms is None:
        return False
    held, _ = s.memory.suspended.get(f"skill:{skill.skill_id}", (0, ""))
    at = max(skill.ready_at_ms, s.me.global_ready_at_ms or 0, _last_cast_ms(s) + BETWEEN_SKILLS_MS, held)
    return s.now < at <= s.now + SOON_MS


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
            yield f"{RESOURCE_LABELS[name]} {have:,} → {have - amount:,}"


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


def _hits(s: Situation, centre: Cell, reach: int, skill: SkillState | None = None) -> Hits:
    """Who an area skill would hit. One that must be left alone spoils the place, however many others there are; with a
    ``skill`` that takes its time, both where it is now and where it will be."""
    inside = [m for m in s.monsters if square_distance(centre, _then(m.unit, skill)) <= reach]
    around = [m for m in s.monsters if square_distance(centre, m.unit.cell) <= reach]
    spoiled = next((m for m in (*inside, *around) if m.leave_alone is not None), None)
    note = None if spoiled is None else f"{spoiled.label}（{spoiled.leave_alone}）"
    return Hits(sum(1 for m in inside if m.leave_alone is None), note)


def _then(unit: Unit, skill: SkillState | None) -> Cell:
    """Where it will be when the cast is through: on the way to where it is walking. How fast it walks nobody says, so
    halfway between what a slow and a quick one would do."""
    if skill is None or not skill.cast_ms or unit.heading is None:
        return unit.cell
    far = square_distance(unit.cell, unit.heading)
    slow, quick = (min(far, skill.cast_ms // pace) for pace in (SLOW_PACE_MS, QUICK_PACE_MS))
    return towards(unit.cell, unit.heading, (slow + quick + 1) // 2)


def walled(s: Situation) -> set[Cell]:
    """Where Ice Wall stands: the server refuses every ground skill there (cause 26, USESKILL_FAIL_POS)."""
    return {h.cell for h in s.frame.hazards or () if h.skill_id == ICE_WALL}


def _best_cell(s: Situation, skill: SkillState, target: Assessed) -> tuple[Cell, Hits]:
    """The cell that hits most and still the target. Only cells a monster stands on, or comes by: those are sure to be
    ground."""
    aim_at = _then(target.unit, skill)
    found = (_then(m.unit, skill) for m in s.monsters)
    cells = {cell for cell in found if square_distance(cell, aim_at) <= skill.splash_cells} | {aim_at}
    cells = cells - walled(s) or {aim_at}
    places = [(cell, _hits(s, cell, skill.splash_cells, skill)) for cell in cells]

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
    if apart > reach and target.unit.in_sight_line is None and target.unit.class_id in ONE_A_BLOW:
        # Nobody has looked yet whether a wall is between (ipc.queries: the nearest eight). It does not come to us.
        return close_in(s, target)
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
    listed, source = shafts.refs(s), s.where("combat", "auto_ammo")
    if not listed or s.config.lock_map.attack_mode == "none":
        return None
    if not (refs := [ref for ref in listed if s.fires(id_of(s.profile.names, "item", ref) or 0)]):
        s.skip("換上彈藥", "還沒學會要用它的技能", source)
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
        elif shoots and (total < s.config.combat.ammo_least or (named and AMMO.get(item_id) != AMMO.get(on))):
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
            stack.args(),
            Priority.SUPPORT,
            f"換上{label}",
            f"{why}，{label}剩 {total:,} 個",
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
        return _unarmed(s, f"沒有可用的彈藥：背包有{'、'.join(left)}，但裝不上，請確認拿的武器和職業")
    return _unarmed(s, f"彈藥用完：{'、'.join(s.label('item', ref) for ref in refs)}都沒有了")


def _unarmed(s: Situation, why: str) -> Outcome:
    """The server lets nobody shoot with nothing on the string, so there is no hitting back until they are gone. Where
    there is no way home and none to a retreat point, only a flight helps."""
    out = leave(s, "no_supply", why, armed=False)
    if isinstance(out, Halt) and s.attackers and s.config.teleport_auto.enabled:
        return fly_off(s, why, s.where("teleport_auto", "enabled")) or out
    return out


def useless_ammo(s: Situation) -> bool:
    """There is some, and the game has refused every kind of it again and again. Once may be the moment: right after
    another item it refuses that too."""
    ids = [id_of(s.profile.names, "item", ref) for ref in shafts.refs(s) if _in_bag(s, ref)]
    return bool(ids) and all(s.memory.refused_times(f"ammo:{item_id}") >= AMMO_TRIES for item_id in ids)


def out_of_ammo(s: Situation) -> bool:
    """Nothing to shoot with, and the player wants no fight without."""
    combat = s.config.combat
    if not combat.auto_ammo or combat.ammo_optional or s.no_bow or s.config.lock_map.attack_mode == "none":
        return False
    return not any(_in_bag(s, ref) for ref in shafts.refs(s))


def _in_bag(s: Situation, ref: Ref) -> bool:
    item_id = id_of(s.profile.names, "item", ref)
    if item_id is None:
        return False
    return quivers.held(s, item_id) > 0 or any(b.item_id == item_id and b.amount > 0 for b in s.frame.bag)
