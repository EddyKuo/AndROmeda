"""To use something that a quest has given us or wants none of left, one after the other. What came of the last one is
waited for each time: the bag shows late that it is gone, and what is asked for too early is refused."""

from __future__ import annotations

from ro_agent.behavior.situation import Halt, Hold, Situation
from ro_agent.engine.types import ActionKind, BagItem, Intent

MAX_REFUSALS = 3


def one(s: Situation, item: BagItem | None, name: str, label: str, why: str) -> Intent | Hold | Halt:
    """``item`` None: the bag does not show it yet, or it is too early for the next one."""
    if s.waiting(ActionKind.USE_ITEM):
        return Hold(f"{name}：等待使用物品的結果")
    town = s.memory.town
    if town.failed(ActionKind.USE_ITEM) >= MAX_REFUSALS:
        return Halt("quest_stuck", f"{name}：身上的東西用不了（{town.failures.pop(ActionKind.USE_ITEM)[1]}）")
    return Hold(f"{name}：等待背包更新") if item is None else s.use(item, label, why, None)
