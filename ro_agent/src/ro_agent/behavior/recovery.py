"""Staying alive: danger, recovery items and sitting down (263 §7)."""

from __future__ import annotations

from ro_agent.behavior import boosts, combat, setbacks
from ro_agent.behavior.escape import fly_off, get_away
from ro_agent.behavior.memory import CASTS
from ro_agent.behavior.movement import leave, on_the_way, stand_up
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import areas, departure, food, goods, potions
from ro_agent.config.models import RecoveryItem
from ro_agent.config.routes import MONEY
from ro_agent.config.rules import NO_REGEN_PCT
from ro_agent.config.values import Amount
from ro_agent.engine.types import ActionKind, Intent, Priority, SourceRef, Ticket
from ro_agent.rules.boost_table import SPEED, SYRUP
from ro_agent.rules.conditions import check_cooldown, check_recovery, judge, keeps_up, percent, shown
from ro_agent.rules.first_jobs import SITTING_LEVEL
from ro_agent.rules.keep_table import GROUPS
from ro_agent.rules.names import has_status, id_of
from ro_agent.rules.potions import KINDS, SNACKS
from ro_agent.rules.resources import item_key

# An item that is ready again within this time still counts as help.
SOON_MS = 1_000
# Chased on the way, we walk for this long before we stop again to heal ourselves.
HEAL_MS = 3_000
# A step from whom a quest leads us to we do not fly from a mob, for so long after we were last seen there.
BESIDE_MS = 1_500
# So long after our own healing that stands above a potion we wait for what it did.
HEALED_MS = 1_500
# So many things that are not there are told by name.
NAMED = 3
# Who has no money for potions sits no longer than ``when_poor.sit_until``. Seen live: five minutes of sitting in town
# from 21 % to 85 %, where the first kill brings a level and all of the HP.
# And with the settings of the ground where money is earned, below the first up to the second. Seen live: four minutes
# from 5 % to 55 % for monsters that take a hundredth of it. Anywhere else a beginner would walk on half dead.
LITTLE_HP, FOR_THE_EARNER = Amount(20, True), Amount(28, True)
# On the way to the foe of a quest, among monsters of its own level, a syrup of 180 SP is drunk below this, as long as
# there are more than are kept for the foe itself (items.boosts.foe_syrups).
SPENT_SP = Amount(15, True)
Line = list[tuple[int, RecoveryItem]]


def is_critical(s: Situation) -> bool:
    """Any danger is taken as deadly then (263 §7)."""
    return s.config.teleport_auto.critical_below.above(s.me.hp, s.me.max_hp) is False


def flee(s: Situation) -> Outcome:
    """What is dangerous whatever our HP is."""
    found = _danger(s)
    if found is None or s.me.casting is not False:
        return None
    why, source, fly = found
    return on_the_way(s, get_away(s, "danger", why, source, fly=fly))


def flee_on_the_road(s: Situation) -> Outcome:
    """On the way somewhere only flying helps: there is no retreat, and the journey goes on from where it ends.

    What is merely in sight is walked past.
    """
    if s.me.casting is not False or not s.on_us:
        return None
    if (found := _danger(s)) is not None and found[2]:
        return fly_off(s, found[0], found[1])
    blow = _deadly_blow(s)
    return None if blow is None else fly_off(s, *blow)


def fly_before_drinking(s: Situation) -> Outcome:
    """With so little HP a potion does not make up for the next blows. Only flying: with no way to, we drink on."""
    if s.me.casting is not False or not s.on_us or s.me.hp is None:
        return None
    found = _deadly_blow(s) or _low_and_attacked(s)
    return None if found is None else fly_off(s, *found)


def low_on_the_road(s: Situation) -> Outcome:
    """After use_recovery_item, as in a fight: off only when no potion can be had now or in a moment."""
    if s.me.casting is not False or not s.on_us or s.me.hp is None or s.hp_item_soon:
        return None
    low = _low_and_attacked(s)
    return None if low is None else fly_off(s, *low)


def on_the_road(s: Situation) -> Outcome:
    """Beside a journey: off from what is deadly, our own healing, a potion. None: walk on."""
    if (off := flee_on_the_road(s)) is not None:
        return off
    if not s.on_us and (heal := _heal_on_the_road(s)) is not None:
        # It costs nothing that will not come back.
        return heal
    out = use_recovery_item(s)
    if isinstance(out, Intent) or (out := low_on_the_road(s)) is not None:
        return out
    return _heal_on_the_road(s) if s.on_us and not s.hp_item_soon else None


def _heal_on_the_road(s: Situation) -> Outcome:
    """Each one stops the walk. With somebody at our heels we go on for a while between two."""
    if s.me.casting is not False:
        return None
    lately = s.now - max((at for what, at in s.memory.last_used.items() if what.startswith("skill:")), default=-HEAL_MS)
    if s.on_us and lately < HEAL_MS and s.waiting(*CASTS) is None:
        return None
    return own_heal(s)[0]


def _deadly_blow(s: Situation) -> tuple[str, SourceRef | None] | None:
    auto, worst = s.config.teleport_auto, s.memory.worst_hit()
    if s.me.hp is None or not (auto.enabled and auto.on_deadly_blow and s.attackers and worst >= s.me.hp):
        return None
    why = f"HP 剩 {s.me.hp}，近期單下受傷 {worst}，下一擊可能致死"
    return why, s.where("teleport_auto", "on_deadly_blow")


def _is_low(s: Situation) -> bool:
    auto = s.config.teleport_auto
    return auto.enabled and auto.hp_below is not None and auto.hp_below.below(s.me.hp, s.me.max_hp) is True


def _low_and_attacked(s: Situation) -> tuple[str, SourceRef | None] | None:
    if not _is_low(s) or s.safe:
        return None
    why = f"HP {percent(s.me.hp, s.me.max_hp)} < {s.config.teleport_auto.hp_below}，正被攻擊"
    return why, s.where("teleport_auto", "hp_below")


def _danger(s: Situation) -> tuple[str, SourceRef | None, bool] | None:
    """Why, by which setting, and whether to fly. A rule for one monster stands without teleport_auto."""
    rules = s.profile.settings.monsters.rules
    for monster in s.monsters:
        wish = monster.rule.teleport if monster.rule else "none"
        if wish == "on_sight" or (wish == "on_hit" and monster.unit.key in s.on_us):
            ref = next(ref for ref, rule in rules.items() if rule is monster.rule)
            why = f"看到{monster.label}" if wish == "on_sight" else f"被{monster.label}攻擊"
            return why, s.profile.where("monsters", "rules", ref, "teleport"), True
    auto = s.config.teleport_auto
    attackers = s.attackers
    beside = s.memory.quest.beside_ms
    if beside is not None and s.now - beside < BESIDE_MS and not is_critical(s):
        return None
    if auto.enabled and attackers:
        weight = sum(m.weight for m in attackers)
        if auto.min_threat_weight is not None and weight >= auto.min_threat_weight and not _scratches(s):
            source = s.where("teleport_auto", "min_threat_weight")
            return f"圍毆的威脅權重 {weight:g}，達到 {auto.min_threat_weight:g}", source, True
        worst = s.memory.worst_hit()
        if auto.single_hit_damage is not None and auto.single_hit_damage.above(worst, s.me.max_hp) is True:
            source = s.where("teleport_auto", "single_hit_damage")
            return f"單下受傷 {worst}，超過 {auto.single_hit_damage}", source, True
    limit = s.config.lock_map.max_hostiles
    if limit and len(attackers) > limit and not _scratches(s):
        why = f"{len(attackers)} 隻怪同時攻擊，超過 {limit} 隻"
        return why, s.where("lock_map", "max_hostiles"), auto.enabled
    return None


def _scratches(s: Situation) -> bool:
    """Their blows are known, and all of them together take next to nothing off somebody who is well.

    Seen live: level 215 on the second floor of the ice cave (level 100), flying from 300 damage every eight seconds
    and so never at the other end of it. Again at level 210: three times back from the very door, for blows of 500 to
    1300 out of 41,000.
    """
    worst, hp, most = s.memory.worst_hit(), s.me.hp, s.me.max_hp
    on_ground = areas.on_ground(s)
    # On the way a potion at half is soon enough. Seen live: off from five cells before the gate, with 49% left.
    auto = s.config.teleport_auto
    pct, least = (auto.scratch_pct, 1 / 2) if on_ground else (auto.scratch_pct_on_the_way, 1 / 3)
    # Seen live: on the way 74 of 79 blows missed, and the other five were too long ago to be known.
    if (not worst and on_ground) or hp is None or not most or hp < most * least or not pct:
        return False
    return worst * len(s.attackers) * 100 <= most * pct


def use_recovery_item(s: Situation) -> Outcome:
    """The list from top to bottom: the first item that is wanted and can be had."""
    waiting = s.waiting(ActionKind.USE_ITEM)
    if waiting is not None:
        # An answer that takes this long is no help any more: look for another way out, but never drink twice.
        out = None if s.now - waiting.created_ms < SOON_MS else low_hp(s)
        return out or Hold(f"等待{_item_label(s, waiting)}的回覆，期間不重複用藥")
    # What was found goes before what was bought, but not before what the player wrote.
    meal = food.next_meal(s) if s.locked(ActionKind.USE_ITEM) is None else None
    for line in lines(s):
        rule = line[0][1]
        eaten = meal is not None and ((meal.hp and rule.hp_below) or (meal.sp and rule.sp_below))
        if keeps_up(rule) or (eaten and not rule.mine):
            continue
        if id_of(s.profile.names, "item", rule.item) == SYRUP and s.memory.quest.foe is not None:
            boosts = s.profile.settings.items.boosts
            if not s.foe_is_here and not (s.all_sp and _in_stock(s, SYRUP) > boosts.foe_syrups):
                source = s.profile.where("config", "recovery_items", line[0][0])
                s.skip(s.label("item", rule.item), "留著打任務的怪時喝", source)
                continue
            # It works once in ten seconds: who waits until the SP are gone strikes plain blows for most of the fight.
            rule = rule.model_copy(update={"sp_below": boosts.foe_sp_below if s.foe_is_here else SPENT_SP})
            line = [(line[0][0], rule), *line[1:]]
        out = _drink(s, line)
        if out is not None:
            return out
    if meal is not None and meal.bite is None:
        s.hp_item_soon = s.hp_item_soon or meal.hp
    return None if meal is None else meal.bite


def keep_statuses(s: Situation) -> Outcome:
    """What the player wants to have on all the time, such as food: when nothing is more urgent."""
    if s.waiting(ActionKind.USE_ITEM) is not None:
        return None
    for line in lines(s):
        if not keeps_up(line[0][1]):
            continue
        if has_status(s.profile.names, line[0][1].when_status_missing, s.me.statuses):
            for _, rule in line:
                s.memory.boosts_unseen.pop(id_of(s.profile.names, "item", rule.item) or 0, None)
        out = _drink(s, line)
        if out is not None:
            return out
    return None


def lines(s: Situation) -> list[Line]:
    """The rules with their places. Several things that the player wrote in one line are together."""
    found: list[Line] = []
    for index, rule in enumerate(s.config.recovery_items):
        if rule.or_else and found:
            found[-1].append((index, rule))
        else:
            found.append([(index, rule)])
    return found


def _drink(s: Situation, line: Line) -> Outcome:
    """The first of one line that is in the bag, if its time has come."""
    index, rule = line[0]
    path = ("config", "recovery_items", index)
    source = s.profile.where(*path)
    label = _names(s, line)
    ids = [id_of(s.profile.names, "item", each.item) for _, each in line]
    used = [at for item_id in ids if item_id and (at := s.memory.last_used.get(item_key(item_id))) is not None]
    facts = s.facts(last_used_ms=max(used, default=None))
    wanted = judge(check_recovery(rule, facts), s.profile, *path)
    if not wanted.fires:
        s.skip_rule(label, wanted)
        return None
    if (locked := s.locked(ActionKind.USE_ITEM)) is not None:
        s.skip(label, f"上一次使用{_item_label(s, locked)}的結果不明，對帳前不再用藥", source)
        return None
    if not any(ids):
        s.skip(label, "查不到這個物品，不使用", source)
        return None
    wait = max(rule.cooldown_sec, boosts.AGAIN_MS / 1000) if keeps_up(rule) else rule.cooldown_sec
    ready = judge(check_cooldown(wait, facts), s.profile, *path)
    if not ready.fires:
        s.skip_rule(label, ready)
        if rule.hp_below is not None and any(not is_missing(s, each) for _, each in line):
            s.hp_item_soon = True
        return None
    if rule.after_skills and (skill := _skill_first(s, rule, label)) is not None:
        return skill if isinstance(skill, Intent | Hold | Halt) else None
    gone: Line = []
    for (at, each), item_id in zip(line, ids, strict=True):
        if len(line) > 1 and is_missing(s, each):
            gone.append((at, each))
            continue
        assert item_id is not None
        name = s.label("item", each.item)
        if keeps_up(each) and (why := _of_no_use(s, item_id)):
            s.skip(name, why, source)
            continue
        if (got := _take(s, each, item_id, name, source, _names(s, gone) if gone else "")) is not None:
            if keeps_up(each):
                s.memory.boosts_unseen[item_id] = s.memory.boosts_unseen.get(item_id, 0) + 1
            return got
        if s.memory.why_suspended(item_key(item_id)) is None:
            # It only waits for its delay: that is no reason to take what stands behind it.
            return None
    if len(gone) == len(line) > 1:
        s.skip(label, "背包裡都沒有", source)
        if rule.hp_below is not None:
            s.used_up.append(label)
    return None


def _names(s: Situation, line: Line) -> str:
    # Several items of one name are one thing to the player.
    names = list(dict.fromkeys(s.label("item", rule.item) for _, rule in line))
    return "、".join(names[:NAMED]) + (f"等 {len(names)} 種" if len(names) > NAMED else "")


def _of_no_use(s: Situation, item_id: int) -> str:
    """Why an item for a status is not to be taken; what was taken twice without anything to see is given up."""
    boost = SPEED.get(item_id)
    if boost is not None and (s.me.job_id not in boost.jobs or (s.me.base_level or 0) < boost.level):
        return "這個職業或等級不能喝"
    if s.memory.boosts_unseen.get(item_id, 0) < boosts.TRIES:
        return ""
    s.memory.boosts_unseen.pop(item_id)
    s.memory.suspend(item_key(item_id), s.now + boosts.GIVEN_UP_MS, why := "用了沒有看到效果，先不再用")
    return why


def _skill_first(s: Situation, rule: RecoveryItem, label: str) -> Outcome | bool:
    """The healing that the player wrote above this item. True: it was cast just now, so the item waits. None: it
    cannot be cast."""
    for index, buff in enumerate(s.config.buffs[: rule.after_skills]):
        same = (rule.hp_below and buff.hp_below) or (rule.sp_below and buff.sp_below)
        if not (same or (rule.when_status_active and buff.when_status_active)):
            continue
        skill_id = id_of(s.profile.names, "skill", buff.skill)
        waiting = s.waiting(*CASTS)
        if waiting is not None and waiting.args.get("skill_id") == skill_id:
            return Hold(f"等待{s.label('skill', buff.skill)}的結果，先不用{label}")
        if s.me.casting is not False:
            continue
        out = combat.try_rule(s, ("config", "buffs", index), buff, Priority.RECOVERY)
        if out is not None:
            return stand_up(s, "要施放補血技能", Priority.RECOVERY) if s.me.sitting is True else out
        cast = s.memory.last_used.get(f"skill:{skill_id}")
        if cast is not None and s.now - cast < HEALED_MS and not is_critical(s):
            s.skip(label, f"剛放過{s.label('skill', buff.skill)}，先看夠不夠")
            return True
    return None


def fill_up(s: Situation, pct: int, spare: int) -> Outcome:
    """Up to ``pct`` percent HP by potion, where sitting would only take time (user rule, 2026-12-25). None: that much
    is there, or no more than ``spare`` of any potion for it."""
    if s.me.hp is None or not s.me.max_hp or s.me.hp * 100 >= pct * s.me.max_hp:
        return None
    if (waiting := s.waiting(ActionKind.USE_ITEM)) is not None:
        return Hold(f"等待{_item_label(s, waiting)}的回覆")
    if s.locked(ActionKind.USE_ITEM) is not None:
        return None
    for index, rule in enumerate(s.config.recovery_items):
        item_id = id_of(s.profile.names, "item", rule.item)
        if rule.hp_below is None or item_id is None or _in_stock(s, item_id) <= max(spare, rule.keep_at_least):
            continue
        source = s.profile.where("config", "recovery_items", index)
        if (drink := _take(s, rule, item_id, s.label("item", rule.item), source)) is not None:
            return drink
    return None


def _wanted_text(s: Situation, rule: RecoveryItem) -> str:
    parts = [
        f"{prefix}{shown(now, maximum, limit)} < {limit}"
        for prefix, limit, now, maximum in (
            ("", rule.hp_below, s.me.hp, s.me.max_hp),
            ("SP ", rule.sp_below, s.me.sp, s.me.max_sp),
            ("AP ", rule.ap_below, s.me.ap, s.me.max_ap),
        )
        if limit is not None
    ]
    if rule.when_status_active:
        parts.append(f"有{s.on_now(rule.when_status_active)}狀態")
    if rule.when_status_missing:
        parts.append("沒有" + "、".join(_spaced(s.label("status", r)) for r in rule.when_status_missing) + "狀態")
    return "，".join(parts)


def _spaced(label: str) -> str:
    return f" {label} " if label.isdecimal() else label


def _take(
    s: Situation, rule: RecoveryItem, item_id: int, label: str, source: SourceRef | None, gone: str = ""
) -> Intent | None:
    """``gone``: what stands before it in its line and is not in the bag."""
    if potions.saved(s, item_id):
        s.skip(label, "轉職任務要用，不喝", source)
        return None
    stacks = [b for b in s.frame.bag if b.item_id == item_id and b.amount > 0]
    left = _in_stock(s, item_id)
    unit = "瓶" if "藥水" in label else "個"
    if _is_built_in(rule, source) and (other := potions.cheaper_will_do(s, item_id)) is not None:
        s.skip(label, f"怪打得不痛，先喝便宜的{KINDS[other].name}", source)
        return None
    if left - 1 < rule.keep_at_least or not stacks:
        keep = f"，要保留 {rule.keep_at_least} {unit}" if rule.keep_at_least else ""
        s.skip(label, f"剩 {max(left, 0)} {unit}{keep}", source)
        if rule.hp_below is not None:
            s.used_up.append(label)
        return None
    if (refused := s.memory.why_suspended(item_key(item_id))) is not None:
        s.skip(label, refused, source)
        return None
    ready = [b for b in stacks if b.ready_at_ms is None or b.ready_at_ms <= s.now]
    if not ready:
        first = min(b.ready_at_ms or 0 for b in stacks)
        s.skip(label, f"冷卻中，還要 {(first - s.now) / 1000:.1f} 秒", source)
        if rule.hp_below is not None and first - s.now <= SOON_MS:
            s.hp_item_soon = True
        return None
    stack = min(ready, key=lambda b: b.index)
    return s.intent(
        ActionKind.USE_ITEM,
        {"index": stack.index, "item_id": item_id, "fingerprint": stack.fingerprint, "amount": 1},
        _urgency(s, rule),
        f"{label} × 1",
        f"{_wanted_text(s, rule)}，{f'沒有{gone}，' if gone else ''}剩 {left} {unit}",
        source,
        {item_key(item_id): 1},
    )


def _is_built_in(rule: RecoveryItem, source: SourceRef | None) -> bool:
    return not rule.mine and source is not None and source.file.startswith("presets/")


def _urgency(s: Situation, rule: RecoveryItem) -> Priority:
    if keeps_up(rule):
        return Priority.SUPPORT
    return Priority.CRITICAL if rule.hp_below is not None and is_critical(s) else Priority.RECOVERY


def _in_stock(s: Situation, item_id: int) -> int:
    """To drink. Seen live: an archer stood in town for a minute, waiting to eat the herbs of its next job."""
    if potions.saved(s, item_id):
        return 0
    return s.memory.reservations.available(s.frame, item_key(item_id)) or 0


def _item_label(s: Situation, ticket: Ticket) -> str:
    wanted = ticket.args.get("item_id")
    for rule in s.config.recovery_items:
        if id_of(s.profile.names, "item", rule.item) == wanted:
            return s.label("item", rule.item)
    return next((b.name for b in s.frame.bag if b.item_id == wanted and b.name), "道具")


def low_hp(s: Situation) -> Outcome:
    """HP is low and no item can help now."""
    if s.me.hp is None or not s.me.max_hp:
        return Hold("HP 或上限未知，停止戰鬥")
    if s.retreat is not None:
        return s.retreat
    if s.me.casting is not False:
        return None
    if s.hp_item_soon:
        return None
    now = f"HP {percent(s.me.hp, s.me.max_hp)}"
    auto = s.config.teleport_auto
    if (blow := _deadly_blow(s) or _low_and_attacked(s)) is not None:
        return get_away(s, "danger", *blow, fly=True)
    low = _is_low(s)
    sit = s.config.sit_auto
    if (
        why_not_rest(s) is None
        and sits_for_hp(s)
        and sit.hp_enter is not None
        and ("hp" in s.memory.resting or sit.hp_enter.below(s.me.hp, s.me.max_hp))
    ):
        return None
    if low or s.used_up or is_critical(s):
        heal, can_heal = own_heal(s)
        if heal is not None or can_heal:
            # Seen live: resting for SP, and a healing skill refused every two seconds, for nobody casts while sitting.
            up = isinstance(heal, Intent) and s.me.sitting is True
            return stand_up(s, "要施放補血技能", Priority.RECOVERY) if up else heal
    if s.used_up and not sits_for_hp(s) and not _more_hp_items(s):
        why = f"{now}，補血道具用完：{'、'.join(s.used_up)}"
        about = departure.POTIONS if s.profile.settings.items.potions.enabled else ""
        if (home := departure.request(s, "no_supply", why, urgent=True, about=about)) is not None:
            return home
    if low:
        # Nothing is at us: flying would only bring us to something that is.
        return leave(s, "danger", f"{now} < {auto.hp_below}，沒有可用的補血")
    if s.used_up and not _more_hp_items(s) and not _well_enough(s):
        return leave(s, "no_supply", f"{now}，補血道具不足：{'、'.join(s.used_up)}")
    if is_critical(s):
        why = f"{now}，沒有可用的補血"
        return get_away(s, "danger", why, s.where("teleport_auto", "enabled"), fly=auto.enabled and not s.safe)
    return None


def _well_enough(s: Situation) -> bool:
    """No potion and no money for one: a run that is to go on fights until the HP is so low that it sits down."""
    sit = s.config.sit_auto
    if not sit.enabled or sit.hp_enter is None:
        return False
    return sit.instead_of_items or (setbacks.goes_on(s) and sit.hp_enter.below(s.me.hp, s.me.max_hp) is False)


def own_heal(s: Situation) -> tuple[Outcome, bool]:
    """The healing skill among the buffs: cast now, and whether it is there at all to live on without potions."""
    able = False
    for index, rule in enumerate(s.config.buffs):
        if rule.hp_below is None:
            continue
        if s.waiting(*CASTS) is not None:
            return Hold("等待施法的結果"), True
        if (out := combat.try_rule(s, ("config", "buffs", index), rule, Priority.RECOVERY)) is not None:
            return out, True
        skill_id = id_of(s.profile.names, "skill", rule.skill)
        skill = next((k for k in s.frame.skills if k.skill_id == skill_id and k.level > 0), None)
        sp = s.memory.reservations.available(s.frame, "sp")
        if skill is not None and sp is not None and skill.sp_cost is not None and sp >= skill.sp_cost:
            able = able or rule.sp_above is None or rule.sp_above.above(s.me.sp, s.me.max_sp) is True
    return None, able


def heal_in_a_trial(s: Situation) -> Intent | None:
    """Between two potions, where nothing but the trial has a turn. Seen live: a high priest with 2,200 SP struck a
    nightmare with Heal down to 2% and fell, for not one of them went to herself."""
    heal, _ = own_heal(s) if s.me.casting is False and s.me.sitting is not True else (None, False)
    return heal if isinstance(heal, Intent) else None


def _more_hp_items(s: Situation) -> bool:
    """Something for a lower HP is still there: one kind running out is no reason to go."""
    return food.is_at_hand(s) or any(
        rule.hp_below is not None
        and (item_id := id_of(s.profile.names, "item", rule.item)) is not None
        and _in_stock(s, item_id) > rule.keep_at_least
        for rule in s.config.recovery_items
    )


def wants_hp_item(s: Situation) -> bool:
    """HP is still so low that one of those in the bag is for it."""
    if not s.me.max_hp or s.me.hp is None:
        return False
    return any(
        rule.hp_below is not None
        and rule.hp_below.below(s.me.hp, s.me.max_hp) is True
        and (item_id := id_of(s.profile.names, "item", rule.item)) is not None
        and _in_stock(s, item_id) > rule.keep_at_least
        for rule in s.config.recovery_items
    )


def is_missing_snack(s: Situation, rule: RecoveryItem) -> bool:
    """Eaten early because it heals little. With none of it in the bag that is no reason to wait for more HP."""
    item_id = id_of(s.profile.names, "item", rule.item)
    return (item_id in SNACKS or item_id in GROUPS["食物"]) and is_missing(s, rule)


def is_missing(s: Situation, rule: RecoveryItem) -> bool:
    item_id = id_of(s.profile.names, "item", rule.item)
    return item_id is None or _in_stock(s, item_id) <= rule.keep_at_least


def nothing_to_drink(s: Situation) -> bool:
    """There are rules for potions against low HP, and none of them in the bag."""
    return any(rule.hp_below is not None for rule in s.config.recovery_items) and not _more_hp_items(s)


def sits_for_hp(s: Situation) -> bool:
    """Sitting takes minutes: with a potion to drink or the money for one it is only a waste of time."""
    auto = s.config.sit_auto
    if not auto.only_when_needed or auto.instead_of_items or "hp" in auto.always:
        return True
    return not (
        _more_hp_items(s) or (departure.can_request(s, "no_supply", departure.POTIONS) and _can_buy_hp_items(s))
    )


def _can_buy_hp_items(s: Situation) -> bool:
    money = goods.budget(s)
    if s.profile.settings.items.potions.enabled:
        return potions.worth_a_trip(s, money)
    heals = {id_of(s.profile.names, "item", rule.item) for rule in s.config.recovery_items if rule.hp_below is not None}
    asked = s.memory.town.prices
    return any(item_id in heals and money >= max(1, asked.get(item_id, 1)) for item_id, *_ in goods.to_buy(s))


def why_not_rest(s: Situation) -> tuple[str, SourceRef | None] | None:
    """Why sitting down is no use now; None: it is."""
    source = s.where("sit_auto")
    if not s.config.sit_auto.enabled:
        return "沒有開啟坐下休息", s.where("sit_auto", "enabled")
    if not s.knows_basics(SITTING_LEVEL):
        return f"基本技能要 Lv{SITTING_LEVEL} 才會坐下", source
    if not s.safe:
        return "附近有危險，不坐下", source
    boss = s.memory.sights.boss
    if boss is not None and boss.lost_ms is None:
        return "王就在附近，不坐下", source
    if (first := next((m for m in s.monsters if m.policy == "aggressive_first" and m.wanted), None)) is not None:
        return f"看到要先清掉的{first.label}", first.source
    if s.me.weight is None or not s.me.max_weight:
        return "負重未知，無法確認坐下會不會回復", source
    if no_regen(s):
        return f"負重 {percent(s.me.weight, s.me.max_weight)}，坐下不會自然回復", source
    refused = s.memory.why_suspended("sit")
    return None if refused is None else (refused, source)


def no_regen(s: Situation) -> bool:
    """HP and SP do not come back by themselves."""
    return bool(s.me.max_weight) and (s.me.weight or 0) * 100 >= NO_REGEN_PCT * (s.me.max_weight or 0)


def _can_go_on_without_sp(s: Situation) -> bool:
    return s.by_hand or any(
        rule.sp_below is not None
        and (item_id := id_of(s.profile.names, "item", rule.item)) is not None
        and _in_stock(s, item_id) > rule.keep_at_least
        for rule in s.config.recovery_items
    )


def sits_for_sp(s: Situation) -> bool:
    """Who hits as well without a skill goes on hitting. Magic needs the SP, and our own healing with nothing to
    drink. Seen live: a monk with 50 potions hunted for forty seconds and sat for three minutes, again and again."""
    if not s.config.sit_auto.only_when_needed or "sp" in s.config.sit_auto.always:
        return True
    heals = any(rule.hp_below is not None for rule in s.config.buffs)
    return not s.by_hand or (heals and not _more_hp_items(s))


def _too_dear(s: Situation) -> bool:
    """Not one attack skill can be paid, though the SP is not low by its share: a bolt of level 10 at Base 20."""
    costs = [skill.sp_cost for skill in s.attack_skills()]
    return s.me.sp is not None and bool(costs) and all(cost is not None and cost > (s.me.sp or 0) for cost in costs)


def rest(s: Situation) -> Outcome:
    auto = s.config.sit_auto
    hp_enter, hp_exit = auto.hp_enter, auto.hp_exit or auto.hp_enter
    if s.broke and hp_enter is not None and hp_enter.percent:
        plan = s.profile.training
        if plan is not None and (plan.current or "").endswith(MONEY) and hp_enter.value > LITTLE_HP.value:
            hp_enter, hp_exit = LITTLE_HP, FOR_THE_EARNER
        elif ((enough := s.config.when_poor.sit_until).reserve(s.me.max_hp) or 0) > (
            hp_enter.reserve(s.me.max_hp) or 0
        ):
            hp_exit = enough
    limits = {
        "hp": (hp_enter, hp_exit, s.me.hp, s.me.max_hp),
        "sp": (auto.sp_enter, auto.sp_exit or auto.sp_enter, s.me.sp, s.me.max_sp),
    }
    wish = {name for name, (enter, _, now, top) in limits.items() if enter is not None and enter.below(now, top)}
    # What made us sit down decides when to get up: each stays until its own exit value is reached.
    for name in s.memory.resting:
        _, leave_at, now, top = limits[name]
        if leave_at is not None and leave_at.below(now, top) is not False:
            wish.add(name)
    if auto.sp_enter is not None and not s.by_hand and _too_dear(s):
        wish.add("sp")
    if "hp" in wish and not sits_for_hp(s):
        wish.discard("hp")
    if "sp" in wish and not sits_for_sp(s):
        wish.discard("sp")
    if "hp" in wish and any(r.hp_below is not None and r.hp_below.below(s.me.hp, s.me.max_hp) for r in s.config.buffs):
        # Our own healing is much faster than sitting.
        heal, can_heal = own_heal(s)
        if can_heal:
            wish.discard("hp")
            if s.me.sitting is not True and heal is not None:
                return heal
    why_not = why_not_rest(s)
    if why_not is not None:
        if wish and auto.enabled:
            s.skip("坐下休息", *why_not)
        s.memory.resting = frozenset()
        if "sp" in wish and auto.enabled and s.safe and no_regen(s) and not _can_go_on_without_sp(s):
            why = f"SP {percent(s.me.sp, s.me.max_sp)}，{why_not[0]}；請減輕負重到 {NO_REGEN_PCT}% 以下"
            return leave(s, "overweight", why)
        return _stand_up(s, why_not[0])
    s.memory.resting = frozenset(wish)
    if not wish:
        return _stand_up(s, "已經回復")
    text = "，".join(
        f"{name.upper()} {percent(limits[name][2], limits[name][3])}，休息到 {limits[name][1]}" for name in sorted(wish)
    )
    if s.me.sitting is None:
        return Hold("坐姿未知，不切換坐下或起身")
    if s.me.sitting:
        return Hold(f"坐下休息中：{text}")
    source = s.where("sit_auto", f"{min(wish)}_enter")
    return s.intent(ActionKind.SET_SITTING, {"sitting": True}, Priority.RECOVERY, "坐下休息", text, source)


def _stand_up(s: Situation, why: str) -> Outcome:
    return stand_up(s, why, Priority.RECOVERY) if s.me.sitting is True else None
