"""Changing weapons by rule (265 §3.5). The first rule that fits and has something to put on decides."""

from __future__ import annotations

from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.config.models import EquipRule
from ro_agent.config.values import Ref
from ro_agent.engine.types import ActionKind, BagItem, Intent, Priority, SourceRef
from ro_agent.rules.logic import Truth, all_of
from ro_agent.rules.names import id_of, is_any

RIGHT, LEFT = 2, 32
# A change shows in the bag within this time, or it did not work.
SETTLE_MS = 2_000
# How long a set stays on before the target may ask for another one.
DWELL_MS = 5_000
# Something that was put on and is not on is left alone this long.
FAILED_MS = 30_000


def broken_weapon(s: Situation) -> Outcome:
    if not s.me.weapon_broken:
        return None
    if s.waiting(ActionKind.EQUIP) is not None:
        return Hold("武器損壞，等待換裝的結果")
    for index, rule in enumerate(s.config.equip_rules):
        if rule.when_weapon_broken:
            out = _put_on(s, index, rule, "武器損壞", Priority.RECOVERY)
            if out is not None:
                return out
    if s.now - s.memory.last_used.get("worn", -SETTLE_MS) < SETTLE_MS:
        return Hold("剛換過武器，等待更新")
    return Halt("weapon_broken", "武器損壞，沒有可以換上的備用武器")


def dress(s: Situation) -> Outcome:
    """For the target we are about to fight; without one, what goes on whatever the target will be."""
    for index, rule in enumerate(s.config.equip_rules):
        if s.target is None and (rule.target_elements or rule.target_races) and not rule.for_skills:
            return None
        if rule.for_skills or not _fits(s, rule):
            continue
        since = s.now - s.memory.last_used.get("worn", -DWELL_MS)
        if since < DWELL_MS and not _half_on(s, rule):
            if _missing(s, rule):
                s.skip(
                    rule.name, f"剛換過裝備，{(DWELL_MS - since) / 1000:.1f} 秒後再換", s.where("equip_rules", index)
                )
            return None
        why = f"目標是{s.target.label}" if s.target else "平常用的"
        if (out := _put_on(s, index, rule, why, Priority.SUPPORT)) is not None or _is_in_use(s, rule):
            return out
    return None


def for_skill(s: Situation, skill_id: int, label: str) -> Intent | None:
    """What has to be put on before this skill. None: nothing, or it cannot be; the skill is then tried as we are."""
    for index, rule in enumerate(s.config.equip_rules):
        if rule.for_skills and is_any(s.profile.names, "skill", rule.for_skills, skill_id) and _fits(s, rule):
            return _put_on(s, index, rule, f"要用{label}", Priority.SUPPORT)
    return None


def _fits(s: Situation, rule: EquipRule) -> bool:
    unit = s.target.unit if s.target else None
    conditions: list[Truth] = []
    if rule.when_weapon_broken is not None:
        broken = s.me.weapon_broken
        conditions.append(None if broken is None else broken == rule.when_weapon_broken)
    if rule.target_elements:
        conditions.append(None if unit is None or unit.element is None else unit.element in rule.target_elements)
    if rule.target_races:
        conditions.append(None if unit is None or unit.race is None else unit.race in rule.target_races)
    return all_of(conditions) is True


def _hands(rule: EquipRule) -> list[tuple[Ref, int]]:
    pairs = ((rule.right_hand, RIGHT), (rule.left_hand, LEFT))
    return [(ref, slot) for ref, slot in pairs if ref is not None]


def _half_on(s: Situation, rule: EquipRule) -> bool:
    """The last thing put on is one of this set, so the other hand goes with it."""
    last, ids = s.memory.last_used, [id_of(s.profile.names, "item", ref) for ref, _ in _hands(rule)]
    return any(i is not None and "worn" in last and last.get(f"equip:{i}") == last["worn"] for i in ids)


def _is_in_use(s: Situation, rule: EquipRule) -> bool:
    """On, also when only one hand of it could be filled, or being put on. Else the rule after it has its turn."""
    ids = [(id_of(s.profile.names, "item", ref), slot) for ref, slot in _hands(rule)]
    asked = [s.memory.last_used.get(f"equip:{item_id}", -SETTLE_MS) for item_id, _ in ids]
    return any(_worn(s, item_id, slot) for item_id, slot in ids) or any(s.now - at < SETTLE_MS for at in asked)


def _missing(s: Situation, rule: EquipRule) -> bool:
    return any(_worn(s, id_of(s.profile.names, "item", ref), slot) is None for ref, slot in _hands(rule))


def _worn(s: Situation, item_id: int | None, slot: int) -> BagItem | None:
    return next(
        (b for b in s.frame.bag if b.item_id == item_id and b.equipped and (b.equip_slots or slot) & slot), None
    )


def _put_on(s: Situation, index: int, rule: EquipRule, why: str, priority: Priority) -> Intent | None:
    source = s.where("equip_rules", index)
    both_hands = False
    for ref, slot in _hands(rule):
        label, item_id = s.label("item", ref), id_of(s.profile.names, "item", ref)
        if slot == LEFT and both_hands:
            s.skip(label, "右手是雙手武器，左手不能再拿", source)
            continue
        if item_id is None:
            s.skip(label, "查不到這個物品", source)
            continue
        on = _worn(s, item_id, slot)
        if on is not None and not on.damaged:
            both_hands = slot == RIGHT and bool((on.equip_slots or 0) & LEFT)
            continue
        spare = _spare(s, item_id, slot, label, source)
        if spare is None:
            continue
        return s.intent(
            ActionKind.EQUIP,
            {"index": spare.index, "item_id": item_id, "fingerprint": spare.fingerprint},
            priority,
            f"換上{spare.name or label}",
            f"{rule.name}：{why}",
            source,
        )
    return None


def _spare(s: Situation, item_id: int, slot: int, label: str, source: SourceRef | None) -> BagItem | None:
    found = [b for b in s.frame.bag if b.item_id == item_id and not b.equipped and b.amount > 0]
    usable = [b for b in found if not b.damaged and b.identified is not False and (b.wear_slots or slot) & slot]
    put_on = s.memory.last_used.get(f"equip:{item_id}")
    problem = None
    if not found:
        problem = "背包沒有"
    elif not usable:
        problem = "損壞、未鑑定，或不能裝在這隻手"
    elif len({b.fingerprint for b in usable}) > 1:
        problem = "背包裡有好幾把不一樣的，無法分辨要換哪一把"
    elif (refused := s.memory.why_suspended(f"equip:{item_id}")) is not None:
        problem = refused
    elif put_on is not None and s.now - put_on < (FAILED_MS if put_on == s.memory.last_used.get("worn") else SETTLE_MS):
        problem = "剛換過，但沒有換上"
    if problem is not None:
        s.skip(label, problem, source)
        return None
    return min(usable, key=lambda b: b.index)
