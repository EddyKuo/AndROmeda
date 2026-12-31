"""A piece of the gear list that somebody gives for other things than Zeny (config/gear_goals.py, ``barter``): he has a
word with us, and then his shop opens (266 §15). The talk is a step like any other; here is what comes after it."""

from __future__ import annotations

from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import goods, talk
from ro_agent.behavior.town.money import For
from ro_agent.config.job_quests import QuestStep
from ro_agent.engine.types import ActionKind, JsonValue, Priority, ShopState

MODE = "barter"
# So long after the shop has said yes the bag may still be without it.
COMES_MS = 5_000
MOST_REFUSALS = 2


def step(s: Situation, q: QuestMemory, step: QuestStep, name: str) -> Outcome:
    """None: his shop is not open."""
    window, p = s.frame.shop, s.memory.pieces
    if window is None or not window.open or window.mode != MODE:
        return None
    p.counter, q.label = window.shop_key or "", name
    if s.waiting(ActionKind.BARTER_BUY):
        return Hold(f"{name}：等待交換的結果")
    refused = s.memory.town.failed(ActionKind.BARTER_BUY)
    if not refused and p.traded == step.makes and s.now - p.traded_ms < COMES_MS:
        return Hold(f"{name}：等東西放進背包")
    what = goods.called(s, step.makes)
    if refused >= MOST_REFUSALS:
        s.memory.town.failures.pop(ActionKind.BARTER_BUY)
        return Halt("shop_missing", f"{name}：{what}換了 {refused} 次都不成功")
    row = next((row for row in window.rows if row.item_id == step.makes), None)
    asked = None if row is None else {cost.item_id: cost.amount for cost in row.cost}
    if row is None or asked != dict(step.trades) or row.price > step.cost:
        return Halt("shop_missing", f"{name}：換不到{what}，或要的東西不一樣")
    if row.price > (left := goods.budget(s, For.PURCHASE)):
        # It was reckoned with before the way here, and that may have cost something. None of the pieces costs Zeny yet.
        return Halt("quest_by_hand", f"{name}：換{what}要 {row.price:,} Zeny，現在能花的只有 {left:,}")
    lines: list[JsonValue] = [{"row": row.row, "item_id": step.makes, "amount": 1}]
    args = _args(window, lines, row.price)
    paid = "、".join(f"{goods.called(s, item)} × {count}" for item, count in step.trades)
    out = s.intent(ActionKind.BARTER_BUY, args, Priority.SUPPORT, f"換{row.name or what}", f"用{paid}換", None)

    def note(_: object) -> None:
        p.traded, p.traded_ms = step.makes, s.now

    return s.once_sent(out, note)


def _args(window: ShopState, lines: list[JsonValue], most: int) -> dict[str, JsonValue]:
    return {"shop_key": window.shop_key, "revision": window.revision, "rows": lines, "max_total": most}


def leftover(s: Situation) -> Outcome:
    """His window, and there is nothing more to be had for what we have: with it open we cannot take a step."""
    window, p = s.frame.shop, s.memory.pieces
    if not p.counter or s.waiting(ActionKind.BARTER_BUY):
        return None
    if window is None or not window.open or window.shop_key != p.counter:
        if not s.waiting(ActionKind.SHOP_CLOSE):
            p.counter = ""
        return None
    if s.quest is not None and s.quest.piece and any(step.trades for step in s.quest.steps):
        return None
    return talk.close_windows(s)
