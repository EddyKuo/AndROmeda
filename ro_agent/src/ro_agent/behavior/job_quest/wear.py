"""What has to be worn before somebody of a quest talks to us: the rosary of the crusaders, or a weapon that breaks what
is in the way; and who talks to no rider.
Or what is worn while we hunt for him: the rings of the warlocks, which he then wants to see in the bag."""

from __future__ import annotations

from ro_agent.behavior import mounts, outfit
from ro_agent.behavior.job_quest import bare
from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation, places_of
from ro_agent.behavior.town.state import RIGHT_HAND
from ro_agent.config.job_quests import QuestStep
from ro_agent.engine.types import ActionKind, BagItem, Priority
from ro_agent.rules.gear_table import GEAR

# It shows in the bag within this time. So often refused, and the player is asked.
SHOWS_MS = 2_500
MAX_REFUSALS = 3
# One request takes us off either. The fourth job stood before its master in a madogear and asked him to no end.
RIDDEN = frozenset({"騎乘", mounts.MADO})


def first(s: Situation, q: QuestMemory, step: QuestStep, name: str) -> Outcome:
    """None: all of it is on, or nothing is asked for."""
    if step.on_foot and RIDDEN & {*(s.me.mounts or ())} and (out := _get_off(s, q, name)) is not None:
        return out
    for item_id in step.wear:
        ours = [item for item in s.frame.bag if item.item_id == item_id and item.amount > 0]
        if any(item.equipped for item in ours):
            continue
        label = next((item.name for item in ours if item.name), None) or s.label("item", item_id)
        if not ours:
            return Halt("quest_by_hand", f"{name}：要戴著{label}，背包裡沒有")
        if s.waiting(ActionKind.EQUIP) or (q.dressed_ms is not None and s.now - q.dressed_ms < SHOWS_MS):
            return None if s.attackers else Hold(f"{name}：等待戴上{label}")
        town = s.memory.town
        if town.failed(ActionKind.EQUIP) >= MAX_REFUSALS:
            why = town.failures.pop(ActionKind.EQUIP)[1]
            return Halt("quest_by_hand", f"{name}：{label}戴不上（{why}），請自己戴好再繼續")
        q.dressed_ms = s.now
        best = min(ours, key=lambda item: item.index)
        args = best.args()
        return s.intent(ActionKind.EQUIP, args, Priority.SUPPORT, f"戴上{label}", name, None)
    return None


def off(s: Situation, step: QuestStep, name: str) -> Outcome:
    """None: none of it is on."""
    item = next((item for item in s.frame.bag if item.equipped and item.item_id in step.take_off), None)
    if item is None:
        return None
    label, town = item.name or s.label("item", item.item_id), s.memory.town
    if s.waiting(ActionKind.UNEQUIP):
        return Hold(f"{name}：等待脫下{label}")
    if town.failed(ActionKind.UNEQUIP) >= MAX_REFUSALS:
        why = town.failures.pop(ActionKind.UNEQUIP)[1]
        return Halt("quest_by_hand", f"{name}：{label}脫不下來（{why}），請自己脫下再繼續")
    args = item.args()
    return s.intent(ActionKind.UNEQUIP, args, Priority.SUPPORT, f"脫下{label}", name, None)


def arm(s: Situation, q: QuestMemory, step: QuestStep, name: str) -> Outcome:
    """Beside something that yields only to a weapon of one level (``QuestStep.weapon_level``). None: it is in the hand,
    or nothing is asked for. What was there before goes on again when the step is over (outfit)."""
    level, town = step.weapon_level, s.memory.town
    if not level or outfit.holds_level(s, level):
        return None
    if not (ours := of_level(s, level)):
        return Halt("quest_by_hand", f"{name}：右手要拿武器等級 {level} 的武器，背包裡沒有現在能用的")
    if s.waiting(ActionKind.EQUIP) or (q.dressed_ms is not None and s.now - q.dressed_ms < SHOWS_MS):
        return Hold(f"{name}：等待換上武器")
    best = max(ours, key=lambda item: (outfit.strength(s, item), -item.index))
    label = best.name or s.label("item", best.item_id)
    if town.failed(ActionKind.EQUIP) >= MAX_REFUSALS:
        why = town.failures.pop(ActionKind.EQUIP)[1]
        return Halt("quest_by_hand", f"{name}：{label}拿不起來（{why}），請自己換上武器等級 {level} 的武器再繼續")
    for item in s.frame.bag:
        if item.equipped and places_of(item) & (GEAR[best.item_id].slots | RIGHT_HAND):
            bare.keep_in_mind(s, item)
    q.dressed_ms = s.now
    args = best.args()
    return s.intent(
        ActionKind.EQUIP, args, Priority.SUPPORT, f"換上{label}", f"{name}：要武器等級 {level} 的武器", None
    )


def of_level(s: Situation, level: int) -> list[BagItem]:
    """Weapons that we have with us and can wear now, whether one is on or not."""
    return [
        item
        for item in s.frame.bag
        if item.amount > 0
        and (gear := GEAR.get(item.item_id)) is not None
        and gear.weapon_level == level
        and (item.equipped or (not item.damaged and item.identified is not False and outfit.suits(s, gear)))
    ]


def _get_off(s: Situation, q: QuestMemory, name: str) -> Outcome:
    if s.waiting(ActionKind.DISMOUNT) or (q.dressed_ms is not None and s.now - q.dressed_ms < SHOWS_MS):
        return Hold(f"{name}：等待下坐騎")
    town = s.memory.town
    if town.failed(ActionKind.DISMOUNT) >= MAX_REFUSALS:
        why = town.failures.pop(ActionKind.DISMOUNT)[1]
        return Halt("quest_by_hand", f"{name}：騎著坐騎不能說話，下不來（{why}），請自己下坐騎再繼續")
    q.dressed_ms = s.now
    return s.intent(ActionKind.DISMOUNT, {}, Priority.SUPPORT, "下坐騎", f"{name}：騎著坐騎不能說話", None)
