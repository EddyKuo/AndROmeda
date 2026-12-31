"""Staying alive: danger, recovery items and sitting down (263 §7)."""

from __future__ import annotations

from ro_agent.behavior import boosts, close_up, combat, setbacks, thrift
from ro_agent.behavior.escape import fly_off, get_away
from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.memory import CASTS, HIT_MEMORY_MS
from ro_agent.behavior.monsters import Assessed
from ro_agent.behavior.movement import is_retreat_clear, leave, on_the_way, out_of_sight, stand_up
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import areas, departure, food, goods, potions
from ro_agent.behavior.town.state import count
from ro_agent.config.models import RecoveryItem
from ro_agent.config.routes import MONEY
from ro_agent.config.values import Amount
from ro_agent.engine.types import ActionKind, Intent, Priority, SourceRef, Ticket
from ro_agent.rules.bag import NO_REGEN_PCT
from ro_agent.rules.boost_table import SPEED, SYRUP
from ro_agent.rules.conditions import check_cooldown, check_recovery, judge, keeps_up, percent, shown
from ro_agent.rules.effects import SAFETY_WALL
from ro_agent.rules.first_jobs import NOVICES, SITTING_LEVEL
from ro_agent.rules.keep_table import GROUPS
from ro_agent.rules.names import has_status, id_of, map_key
from ro_agent.rules.potions import KINDS, SNACKS, is_feeble
from ro_agent.rules.resources import item_key

# An item that is ready again within this time still counts as help.
SOON_MS = 1_000
# Chased on the way, we walk for this long before we stop again to heal ourselves.
HEAL_MS = 3_000
# A step from whom a quest leads us to we do not fly from a mob, for so long after we were last seen there.
BESIDE_MS = 1_500
# On the way so few cells are walked to their end in a crowd; a cell takes so long on foot.
# With so many potions they may take all that we have.
NEAR_CELLS, CELL_MS, ENOUGH_POTIONS = 200, 150, 10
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


def _heals_anyway(s: Situation) -> bool:
    """So near to death nothing is kept for later (``teleport_auto.heal_anyway_below``)."""
    auto = s.config.teleport_auto
    limit = auto.critical_below if auto.heal_anyway_below is None else auto.heal_anyway_below
    return limit.above(s.me.hp, s.me.max_hp) is False


def flee(s: Situation) -> Outcome:
    """What is dangerous whatever our HP is."""
    found = _danger(s)
    if found is None or s.me.casting is not False or s.cannot_use is not None:
        # Frozen, nobody goes anywhere.
        return None
    why, source, fly = found
    seen = _bosses_in_sight(s) if s.config.encounter is None else []
    if fly and (out := fly_off(s, why, source)) is not None:
        return on_the_way(out)
    # Nobody has struck us yet. To stand there is to wait until it does.
    if seen and not s.attackers and not is_retreat_clear(s, seen):
        out = out_of_sight(s, seen, why, source) or leave(s, "danger", why)
    elif isinstance(out := leave(s, "danger", why), Halt) and seen:
        out = out_of_sight(s, seen, why, source) or out
    return on_the_way(out)


def _bosses_in_sight(s: Situation) -> list[Assessed]:
    return [m for m in s.monsters if m.rule is not None and m.rule.teleport == "on_sight"]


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
    # While we wait for the answer there is time for a potion.
    return None if found is None else on_the_way(fly_off(s, *found))


def low_on_the_road(s: Situation) -> Outcome:
    """After use_recovery_item, as in a fight: off only when no potion can be had now or in a moment."""
    if s.me.casting is not False or not s.on_us or s.me.hp is None or s.hp_item_soon:
        return None
    low = _low_and_attacked(s)
    return None if low is None else fly_off(s, *low)


def on_the_road(s: Situation) -> Outcome:
    """Beside a journey: off from what is deadly, our own healing, a potion. None: walk on."""
    off = flee_on_the_road(s)
    if off is not None and not isinstance(off, Hold):
        return off
    if not s.on_us and (heal := _heal_on_the_road(s)) is not None:
        # It costs nothing that will not come back.
        return heal
    out = use_recovery_item(s)
    if isinstance(out, Intent) or (out := off or low_on_the_road(s)) is not None:
        return out
    return _heal_on_the_road(s) if s.on_us and not s.hp_item_soon else None


def _heal_on_the_road(s: Situation) -> Outcome:
    """Each one stops the walk. With somebody at our heels we go on for a while between two."""
    if s.me.casting is not False:
        return None
    lately = s.now - max((at for what, at in s.memory.last_used.items() if what.startswith("skill:")), default=-HEAL_MS)
    if s.on_us and lately < HEAL_MS and s.waiting(*CASTS) is None:
        return None
    return own_heal(s, urgent=bool(s.on_us))[0]


def _deadly_blow(s: Situation) -> tuple[str, SourceRef | None] | None:
    auto, worst = s.config.teleport_auto, s.memory.worst_hit()
    if s.me.hp is None or not (auto.enabled and auto.on_deadly_blow and s.attackers and worst >= s.me.hp):
        return None
    why = f"HP 剩 {s.me.hp:,}，近期單下受傷 {worst:,}，下一擊可能致死"
    return why, s.where("teleport_auto", "on_deadly_blow")


def _is_low(s: Situation) -> bool:
    auto = s.config.teleport_auto
    return auto.enabled and auto.hp_below is not None and auto.hp_below.below(s.me.hp, s.me.max_hp) is True


def _low_and_attacked(s: Situation) -> tuple[str, SourceRef | None] | None:
    if not _is_low(s) or not s.attackers:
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
    # Beside the boss of a quest escape.from_the_crowd_around_the_foe says when there are too many. Seen live: a stalker
    # had taken a quarter off a shadow in ten seconds, with 91 % of the HP and 63 of the best potions left, flew from
    # the sixth turtle, and went home from the search for it.
    at_it = s.foe_is_here or close_up.holds_on(s)
    beside_the_foe = at_it and not is_critical(s) and not nothing_to_drink(s)
    if auto.enabled and attackers:
        weight = sum(m.weight for m in attackers)
        crowded = auto.min_threat_weight is not None and weight >= auto.min_threat_weight and not beside_the_foe
        if crowded and auto.min_threat_weight is not None and not _scratches(s) and not _is_nearly_there(s):
            source = s.where("teleport_auto", "min_threat_weight")
            return f"圍著打的怪太多，威脅 {weight:g}，到 {auto.min_threat_weight:g} 就走", source, True
        worst = s.memory.worst_hit()
        hard = auto.single_hit_damage is not None and auto.single_hit_damage.above(worst, s.me.max_hp) is True
        if hard and not _bears_it(s):
            source = s.where("teleport_auto", "single_hit_damage")
            return f"單下受傷 {worst}，超過 {auto.single_hit_damage}", source, True
    limit = s.config.lock_map.max_hostiles
    if limit and len(attackers) > limit and not (beside_the_foe or _scratches(s) or _is_nearly_there(s)):
        why = f"{len(attackers)} 隻怪同時攻擊，超過 {limit} 隻"
        return why, s.where("lock_map", "max_hostiles"), auto.enabled
    return None


def _bears_it(s: Situation) -> bool:
    """A novice who still has something to drink stays until the next blow could kill it (``on_deadly_blow``). Dying
    costs it no experience, and it has so few HP that every monster of its level takes a third of them with a blow.

    Seen live: Base 53 with 308 HP among the seals of cmd_fild02, for the ten Cyfar of the ninja. It flew from every
    third blow of 90, and had two of them after 15 minutes, seven deaths and 7,750 z for wings.
    """
    return s.me.job_id in NOVICES and any(b.amount for b in s.frame.bag if b.category == "healing")


def _is_nearly_there(s: Situation) -> bool:
    """The door or the person we walk to is so near that what follows us cannot take half of what we have until then,
    or all of it when there is something to drink on the way.

    Seen live: a hunter was 61 cells from the examiner in the undersea tunnel, flew from four monsters with 72% HP and
    came down 434 cells away. In five minutes that cost 24 wings and all 36 potions, and he never got there. A knight
    with 4750 HP did the same at 101 cells.
    """
    nav = s.frame.nav
    left = nav.leg_cells if nav is not None and nav.active else None
    if areas.on_ground(s) or left is None or left > NEAR_CELLS or s.me.hp is None or not s.me.max_hp:
        return False
    lost = sum(amount for _, amount in s.memory.hits)
    potions = sum(b.amount for b in s.frame.bag if b.category == "healing")
    share = 1 if potions >= ENOUGH_POTIONS else 2
    return s.me.hp * 2 >= s.me.max_hp and lost * (left * CELL_MS / HIT_MEMORY_MS) * share <= s.me.hp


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
    meal = food.next_meal(s) if s.locked(ActionKind.USE_ITEM) is None and s.cannot_use is None else None
    for line in lines(s):
        rule = line[0][1]
        eaten = meal is not None and ((meal.hp and rule.hp_below) or (meal.sp and rule.sp_below))
        if keeps_up(rule) or (eaten and not rule.mine):
            continue
        quest = s.memory.quest
        is_syrup = id_of(s.profile.names, "item", rule.item) == SYRUP
        if is_syrup and (quest.foe is not None or quest.saves_for is not None):
            # Seen live: one of 7,000 Zeny drunk among the otters that were to bring the money for more of them.
            boosts = s.profile.settings.items.boosts
            if not s.foe_is_here and not (s.all_sp and _in_stock(s, SYRUP) > boosts.foe_syrups):
                source = s.profile.where("config", "recovery_items", line[0][0])
                s.skip(s.label("item", rule.item), "留著打任務的怪時喝", source)
                continue
            # It works once in ten seconds: who waits until the SP are gone strikes plain blows for most of the fight.
            rule = rule.model_copy(update={"sp_below": boosts.foe_sp_below if s.foe_is_here else SPENT_SP})
            line = [(line[0][0], rule), *line[1:]]
        elif is_syrup and _keeps_for_a_fight(s, rule, line[0][0]):
            continue
        elif (sooner := _sooner_for_a_foe(s, rule)) is not None:
            line = [(line[0][0], rule.model_copy(update={"hp_below": sooner})), *line[1:]]
        elif (above := thrift.sooner(s, rule, line[0][0])) is not None:
            line = [(line[0][0], rule.model_copy(update={"sp_below": above})), *line[1:]]
        out = _drink(s, line)
        if out is not None:
            return out
    if meal is not None and meal.bite is None:
        s.hp_item_soon = s.hp_item_soon or meal.hp
    return None if meal is None else meal.bite


def _keeps_for_a_fight(s: Situation, rule: RecoveryItem, index: int) -> bool:
    """A syrup for SP costs 7,000 Zeny. Who can strike on by hand walks and flies about without SP just as well."""
    if food.lives_on_sp(s) or s.target is not None or s.on_us:
        return False
    path = ("config", "recovery_items", index)
    if rule.mine or rule.sp_below is None or not thrift.is_built_in(s, *path):
        return False
    if rule.sp_below.above(s.me.sp, s.me.max_sp) is False:
        s.skip(s.label("item", rule.item), "打怪時才喝", s.profile.where(*path))
    return True


def _sooner_for_a_foe(s: Situation, rule: RecoveryItem) -> Amount | None:
    """Around the boss of a quest a blow of more than half of the HP comes without a warning, and to drink sooner costs
    no potion more. Seen live: a stalker with 38 of the best potions had 62 % left, waited for 50 %, and the Sonic Blow
    of a turtle took 5,720 of 9,611 HP."""
    below, item_id = s.config.job_quests.boss_drink_below, id_of(s.profile.names, "item", rule.item)
    who, sooner = potions.drinker(s), Amount(below, True)
    if s.memory.quest.foe is None or rule.hp_below is None or who is None:
        return None
    if item_id is None or item_id not in KINDS or is_feeble(who, item_id):
        return None
    return sooner if (rule.hp_below.reserve(who.max_hp) or 0) < (sooner.reserve(who.max_hp) or 0) else None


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
    if (state := s.cannot_use) is not None:
        s.skip(label, f"{state}，現在不能用道具", source)
        if rule.hp_below is not None and any(not is_missing(s, each) for _, each in line):
            s.hp_item_soon = True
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
            return boosts.count_from_here(s, got, item_id) if keeps_up(each) else got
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
    if s.memory.boosts_unseen.get(item_id, (0, 0))[0] < boosts.TRIES:
        return ""
    s.memory.boosts_unseen.pop(item_id)
    s.memory.suspend(item_key(item_id), s.now + boosts.GIVEN_UP_MS, why := "用了沒有看到效果，先不再用")
    return why


def _skill_first(s: Situation, rule: RecoveryItem, label: str) -> Outcome | bool:
    """The healing that the player wrote above this item. True: it was cast just now, so the item waits. None: it
    cannot be cast."""
    if rule.hp_below and s.me.casting is False and s.waiting(*CASTS) is None:
        if (wall := _shelter(s, rule.after_skills)) is not None:
            return stand_up(s, "要放暗之障壁", Priority.RECOVERY) if s.me.sitting is True else wall
    for index, buff in enumerate(s.config.buffs[: rule.after_skills]):
        heals = buff.hp_below and any(index == at for at, _ in s.heals)
        same = (rule.hp_below and heals) or (rule.sp_below and buff.sp_below)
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
        # The player is told what we drink it for: seen live, 80% < 50%.
        until = rule.model_copy(update={"hp_below": Amount(pct, True)})
        if (drink := _take(s, until, item_id, s.label("item", rule.item), source)) is not None:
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
    if potions.saved(s, item_id) or _is_for_the_quest(s, item_id):
        s.skip(label, "任務、收集目標、做藥水或賣錢要用，不喝", source)
        return None
    stacks = [b for b in s.frame.bag if b.item_id == item_id and b.amount > 0]
    left = _in_stock(s, item_id)
    unit = "瓶" if "藥水" in label else "個"
    if (other := _cheaper_one(s, rule, item_id, source)) is not None:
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
        if rule.hp_below is not None and s.memory.suspended_until(item_key(item_id)) - s.now <= SOON_MS:
            s.hp_item_soon = True
        return None
    ready = [b for b in stacks if b.ready_at_ms is None or b.ready_at_ms <= s.now]
    if not ready:
        first = min(b.ready_at_ms or 0 for b in stacks)
        s.skip(label, f"冷卻中，還要 {(first - s.now) / 1000:.1f} 秒", source)
        if rule.hp_below is not None and first - s.now <= SOON_MS:
            s.hp_item_soon = True
        return None
    stack = min(ready, key=lambda b: b.index)
    why = f"{_wanted_text(s, rule)}，{f'沒有{gone}，' if gone else ''}剩 {left} {unit}"
    return s.use(stack, f"{label} × 1", why, source, _urgency(s, rule))


def _cheaper_one(s: Situation, rule: RecoveryItem, item_id: int, source: SourceRef | None) -> int | None:
    """What is drunk in its place, once HP are low enough for that one. Never for a rule of the player."""
    built_in = not rule.mine and source is not None and source.file.startswith("presets/")
    return potions.cheaper_will_do(s, item_id) if built_in else None


def _urgency(s: Situation, rule: RecoveryItem) -> Priority:
    if keeps_up(rule):
        return Priority.SUPPORT
    return Priority.CRITICAL if rule.hp_below is not None and is_critical(s) else Priority.RECOVERY


def _in_stock(s: Situation, item_id: int) -> int:
    """To drink. Seen live: an archer stood in town for a minute, waiting to eat the herbs of its next job."""
    if potions.saved(s, item_id):
        return 0
    there = s.memory.reservations.available(s.frame, item_key(item_id)) or 0
    return max(0, there - progress.asked_for(s, item_id))


def _is_for_the_quest(s: Situation, item_id: int) -> bool:
    return 0 < count(s.frame.bag, item_id) <= progress.asked_for(s, item_id)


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
        out = fly_off(s, *blow)
        if out is None and _heals_anyway(s):
            # No way to fly: a heal comes before the next blow of ours, and before a walk with them at our heels.
            out, _ = _heal_first(s)
        return leave(s, "danger", blow[0]) if out is None else out
    low = _is_low(s)
    sit = s.config.sit_auto
    if (
        why_not_rest(s) is None
        and sits_for_hp(s)
        and sit.hp_enter is not None
        and ("hp" in s.memory.resting or sit.hp_enter.below(s.me.hp, s.me.max_hp))
    ):
        return None
    if low or s.used_up or is_critical(s) or _heals_anyway(s):
        heal, can_heal = _heal_first(s)
        if heal is not None or can_heal:
            return heal
    if s.waits is not None and s.safe:
        # With nothing at us the rest has time until the steps in between have been asked.
        return None
    if s.used_up and not sits_for_hp(s) and not _more_hp_items(s):
        why = f"{now}，補血道具用完：{'、'.join(s.used_up)}"
        about = departure.POTIONS if s.profile.settings.items.potions.enabled else ""
        if (home := departure.request(s, "no_supply", why, urgent=True, about=about)) is not None:
            return home
    if low and not s.safe:
        # One that is to be cleared first stands beside us and does not strike yet.
        why = f"{now} < {auto.hp_below}，怪就在旁邊，沒有可用的補血"
        return get_away(s, "danger", why, s.where("teleport_auto", "hp_below"), fly=True)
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


def _heal_first(s: Situation) -> tuple[Outcome, bool]:
    """``own_heal`` with no potion to be had, on our feet."""
    heal, can_heal = own_heal(s, urgent=True)
    if isinstance(heal, Intent) and s.me.sitting is True:
        # Seen live: resting for SP, and a healing skill refused every two seconds, for nobody casts while sitting.
        return stand_up(s, "要施放補血技能", Priority.RECOVERY), can_heal
    return heal, can_heal


def own_heal(s: Situation, *, urgent: bool = False) -> tuple[Outcome, bool]:
    """The healing skill among the buffs: cast now, and whether it is there at all to live on without potions.

    ``urgent``: no potion helps now. Close to death (``heal_anyway_below``) the settings then keep back no SP and do not
    wait until nobody is beside us. That is for the hunt: a priest who saves 30 % of the SP for Holy Light would fall
    with six heals left."""
    able, anyway = False, urgent and _heals_anyway(s)
    for index, rule in s.heals:
        if anyway:
            rule = rule.model_copy(update={"sp_above": None, "min_sp_after": None, "only_when_safe": False})
        if s.waiting(*CASTS) is not None:
            return Hold("等待施法的結果"), True
        out = _shelter(s, index) or combat.try_rule(s, ("config", "buffs", index), rule, Priority.RECOVERY)
        if out is not None:
            return out, True
        skill = s.learned(id_of(s.profile.names, "skill", rule.skill))
        sp = s.memory.reservations.available(s.frame, "sp")
        if skill is not None and sp is not None and skill.sp_cost is not None and sp >= skill.sp_cost:
            able = able or rule.sp_above is None or rule.sp_above.above(s.me.sp, s.me.max_sp) is True
    return None, able


def _shelter(s: Situation, above: int) -> Outcome:
    """A Safety Wall for a low HP, when the player has it above the healing in place ``above``. Seen live: an arch
    bishop with two illusion zombies on her healed 66 times in 2.5 minutes until her SP was gone, and cast it once. On
    the way to another map we would walk out of it."""
    if (ground := s.config.lock_map.map) is not None and map_key(ground) != map_key(s.me.map):
        return None
    for index, rule in enumerate(s.config.buffs[:above]):
        if rule.hp_below is not None and id_of(s.profile.names, "skill", rule.skill) == SAFETY_WALL:
            extra = [close_up.wants_shelter(s)]
            return combat.try_rule(s, ("config", "buffs", index), rule, Priority.RECOVERY, extra=extra)
    return None


def heal_in_a_trial(s: Situation) -> Intent | None:
    """Between two potions, where nothing but the trial has a turn. Seen live: a high priest with 2,200 SP struck a
    nightmare with Heal down to 2% and fell, for not one of them went to herself."""
    if s.me.casting is not False or s.me.sitting is True:
        return None
    heal, _ = own_heal(s, urgent=True)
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
    """HP is still so low that one of those in the bag is for it, and it will be taken. Seen live: with 72 % the bread
    waited for the cheaper red potion, that one for 70 %, and the mage stood beside the shop for a minute."""
    if not s.me.max_hp or s.me.hp is None:
        return False
    return any(
        rule.hp_below is not None
        and rule.hp_below.below(s.me.hp, s.me.max_hp) is True
        and (item_id := id_of(s.profile.names, "item", rule.item)) is not None
        and _in_stock(s, item_id) > rule.keep_at_least
        and _cheaper_one(s, rule, item_id, s.profile.where("config", "recovery_items", index)) is None
        for index, rule in enumerate(s.config.recovery_items)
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
    if s.no_regen:
        return f"負重 {percent(s.me.weight, s.me.max_weight)}，坐下不會自然回復", source
    refused = s.memory.why_suspended("sit")
    return None if refused is None else (refused, source)


def _can_go_on_without_sp(s: Situation) -> bool:
    return not s.needs_sp or any(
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
    return s.needs_sp or (bool(s.heals) and not _more_hp_items(s))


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
    if auto.sp_enter is not None and s.needs_sp and _too_dear(s):
        wish.add("sp")
    if "hp" in wish and not sits_for_hp(s):
        wish.discard("hp")
    if "sp" in wish and not sits_for_sp(s):
        wish.discard("sp")
    if "hp" in wish and s.may_heal:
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
        if "sp" in wish and auto.enabled and s.safe and s.no_regen and not _can_go_on_without_sp(s):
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
