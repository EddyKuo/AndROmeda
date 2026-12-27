"""The pet, the homunculus and the mercenary: food, rest and whom to hit (265 §5.5)."""

from __future__ import annotations

from ro_agent.behavior.situation import Outcome, Situation
from ro_agent.engine.types import ActionKind, HelperState, Intent, Priority, SourceRef
from ro_agent.rules.conditions import percent
from ro_agent.rules.resources import amount_of, item_key

REST = 244
# Below this it does not go off (rAthena skill_check_condition_castbegin, AM_REST).
REST_FROM_PCT = 80
# Between two meals: the hunger shown lags behind.
MEAL_MS = 3_000
# A companion is told again to turn to our target after this long.
AGAIN_MS = 5_000


def care(s: Situation) -> Outcome:
    settings = s.config.companions
    pet, homunculus = s.frame.pet, s.frame.homunculus
    if pet is not None and settings.pet.auto_feed:
        limit = settings.pet.feed_hunger_below
        out = _feed(s, ActionKind.PET_FEED, "pet", "寵物", pet.hunger, limit, pet.food_item_id)
        if out is not None:
            return out
    if homunculus is None or homunculus.alive is not True or homunculus.vaporized is not False:
        return None
    if settings.homunculus.auto_feed:
        limit, food = settings.homunculus.feed_hunger_below, homunculus.food_item_id
        out = _feed(s, ActionKind.HOMUNCULUS_FEED, "homunculus", "生命體", homunculus.hunger, limit, food)
        if out is not None:
            return out
    return _rest(s, homunculus)


def _feed(
    s: Situation, kind: ActionKind, which: str, label: str, hunger: int | None, limit: int, food: int | None
) -> Intent | None:
    source = s.where("companions", which, "feed_hunger_below")
    if hunger is None:
        s.skip(f"餵{label}", "飢餓度未知", source)
        return None
    if hunger >= limit:
        return None
    if s.waiting(kind) is not None or s.now - s.memory.last_used.get(f"feed:{which}", -MEAL_MS) < MEAL_MS:
        return None
    left = None if food is None else amount_of(s.frame, item_key(food))
    name = next((b.name for b in s.frame.bag if b.item_id == food and b.name), None) or _food_name(s, food)
    problem = None
    if s.locked(kind) is not None:
        problem = "上一次餵食的結果不明，對帳前不再餵"
    elif (refused := s.memory.why_suspended(f"feed:{which}")) is not None:
        problem = refused
    elif food is None or left is None:
        problem = "不知道牠吃什麼"
    elif left == 0:
        problem = f"背包沒有{name}"
    if problem is not None or food is None:
        s.skip(f"餵{label}", problem or "", source)
        return None
    reason = f"飢餓度 {hunger} < {limit}，{name}剩 {left} 個"
    return s.intent(kind, {}, Priority.SUPPORT, f"餵{label}", reason, source, {item_key(food): 1})


def _food_name(s: Situation, food: int | None) -> str:
    """With none in the bag the frame has no name for it, and the settings need not name it either."""
    name = s.label("item", food or 0)
    return f"牠吃的飼料（物品編號 {food}）" if name == str(food) else name


def _rest(s: Situation, homunculus: HelperState) -> Intent | None:
    limit = s.config.companions.homunculus.rest_hp_below
    if limit is None or not limit.below(homunculus.hp, homunculus.max_hp):
        return None
    source = s.where("companions", "homunculus", "rest_hp_below")
    if s.waiting(ActionKind.HOMUNCULUS_REST) is not None:
        return None
    problem = None
    if all(k.skill_id != REST or k.level <= 0 for k in s.frame.skills):
        problem = "沒有學安息"
    elif s.locked(ActionKind.HOMUNCULUS_REST) is not None:
        problem = "上一次收回的結果不明"
    elif (homunculus.hp or 0) * 100 < REST_FROM_PCT * (homunculus.max_hp or 0):
        problem = f"HP 低於 {REST_FROM_PCT}%，安息放不出來"
    else:
        problem = s.memory.why_suspended("rest:homunculus")
    if problem is not None:
        s.skip("收回生命體", problem, source)
        return None
    reason = f"生命體 HP {percent(homunculus.hp, homunculus.max_hp)} < {limit}"
    return s.intent(ActionKind.HOMUNCULUS_REST, {}, Priority.SUPPORT, "收回生命體", reason, source)


def fight_along(s: Situation) -> Outcome:
    """Join in on our target. The client leaves companions alone while we are in control, so without this they idle.

    One that hits what may not be hit is turned to our target; there is no way to just call it off.
    """
    settings = s.config.companions
    if not settings.commands:
        return None
    for which, state, wanted, label in (
        ("homunculus", s.frame.homunculus, settings.homunculus.sync_ignore_monsters, "生命體"),
        ("mercenary", s.frame.mercenary, settings.mercenary.sync_ignore_monsters, "傭兵"),
    ):
        if state is None or state.key is None or state.alive is not True or state.vaporized:
            continue
        out = _redirect(s, which, state.key, label, wanted, s.where("companions", which, "sync_ignore_monsters"))
        if out is not None:
            return out
    return None


def _redirect(s: Situation, which: str, key: str, label: str, sync: bool, source: SourceRef | None) -> Intent | None:
    wrong = next((m for m in s.monsters if m.forbidden is not None and s.memory.sights.hits(key, m.unit.key)), None)
    if wrong is not None and not sync:
        # It may: let it finish.
        return None
    target = s.target
    engaged = target is not None and (
        s.memory.attacking == target.unit.key or target.unit.key in s.memory.misses or target.unit.key in s.on_us
    )
    if target is None or not engaged:
        if wrong is not None:
            s.skip(f"指揮{label}", f"牠在打{wrong.label}（{wrong.forbidden}），但沒有可以改打的目標", source)
        return None
    if wrong is None and s.memory.sights.hits(key, target.unit.key):
        return None
    if s.waiting(ActionKind.COMPANION_ATTACK) is not None:
        return None
    if (refused := s.memory.why_suspended(f"companion:{which}")) is not None:
        s.skip(f"指揮{label}", refused, source)
        return None
    if s.now - s.memory.last_used.get(f"companion:{which}", -AGAIN_MS) < AGAIN_MS:
        return None
    reason = f"牠在打{wrong.label}（{wrong.forbidden}）" if wrong is not None else "和主人打同一隻"
    args = {"which": which, "target": target.unit.key}
    return s.intent(
        ActionKind.COMPANION_ATTACK, args, Priority.COMBAT, f"指揮{label}攻擊{target.label}", reason, source
    )
