"""Trades are believed when the bag shows them (263 §11). Until then there is no other one.

A purchase whose answer is lost may have gone through. It is never sent again under a new id: either the bag comes to
show it, or the client settles the ticket, or the run stays paused.
"""

from __future__ import annotations

from ro_agent.behavior.memory import WAITING
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import goods
from ro_agent.behavior.town.state import LOST, Check, Snapshot
from ro_agent.engine.types import ActionKind, Ticket, TicketState

# After the answer the bag must show the trade within this time.
SHOWN_MS = 5_000
# Without any answer for this long the trade counts as lost. A repair is a whole conversation.
LOST_MS = 20_000
REPAIR_LOST_MS = 60_000
_NAMES = {
    ActionKind.SHOP_BUY: "購買",
    ActionKind.SHOP_SELL: "販售",
    ActionKind.REPAIR: "修理",
    ActionKind.STORAGE_PUT: "存倉",
    ActionKind.STORAGE_TAKE: "領倉",
    ActionKind.REFINE_DO: "精煉",
    ActionKind.BARTER_BUY: "兌換",
    ActionKind.CARD_INSERT: "插卡",
}
# The argument that says what is used up.
_USED = {ActionKind.REFINE_DO: "material", ActionKind.CARD_INSERT: "card_item_id"}


def settle(s: Situation) -> Outcome:
    """None: nothing is pending."""
    town, now = s.memory.town, Snapshot.of(s.frame)
    for operation_id, check in list(town.checks.items()):
        ticket = check.ticket
        name = _NAMES[ticket.kind]
        if ticket.state in WAITING or late(s, ticket):
            return Hold(f"等待{name}的結果")
        if _shows(check, now):
            del town.checks[operation_id]
            if ticket.open:
                town.settled.add(operation_id)
            continue
        if check.answered_ms is not None and s.now - check.answered_ms < SHOWN_MS:
            return Hold(f"{name}已有回覆，等背包更新再核對")
        if s.config.safety.keep_going and ticket.state is TicketState.CONFIRMED:
            # The server has said yes to it. The bag may differ for reasons of its own, such as a thing found since.
            del town.checks[operation_id]
            continue
        why = f"{name}{goods.names_of(s, ticket)}的結果不明，背包也看不出來"
        if s.config.safety.keep_going:
            # Hunting goes on. No trade does (``unsettled``), until the bag or the client tells how it ended.
            s.skip("買賣與存倉", f"{why}，對帳前不再交易")
            continue
        return Halt("unknown_result", f"{why}；為了不重複交易，請先核對背包與 Zeny，對帳前不再買賣")
    return None


def unsettled(s: Situation) -> str | None:
    """A trade whose end nobody knows. As long as there is one, no other may follow."""
    lost = s.locked(*_NAMES)
    if lost is None:
        lost = next((check.ticket for check in s.memory.town.checks.values()), None)
    if lost is None or lost.state in WAITING or late(s, lost):
        return None
    return f"上一筆{_NAMES[lost.kind]}（{goods.names_of(s, lost) or '修理'}）的結果不明，對帳前不再交易"


def late(s: Situation, ticket: Ticket) -> bool:
    """No answer yet, but one may still come: from a slow server, or from the client, which compares the bag itself
    a few seconds after an answer is overdue and after a new login."""
    patience = REPAIR_LOST_MS if ticket.kind is ActionKind.REPAIR else LOST_MS
    return ticket.state in LOST and s.now - max(ticket.created_ms, s.memory.town.session_ms) < patience


def _shows(check: Check, now: Snapshot) -> bool:
    ticket, before = check.ticket, check.before
    if ticket.kind is ActionKind.REPAIR:
        return not now.damaged
    changes = amounts_of(ticket)
    if (used := ticket.args.get(_USED.get(ticket.kind, ""))) is not None:
        # However it has ended, that is gone.
        return isinstance(used, int) and now.bag.get(used, 0) < before.bag.get(used, 0)
    if ticket.kind in (ActionKind.SHOP_BUY, ActionKind.STORAGE_TAKE, ActionKind.BARTER_BUY):
        return all(now.bag.get(i, 0) >= before.bag.get(i, 0) + amount for i, amount in changes.items())
    return all(now.bag.get(i, 0) <= before.bag.get(i, 0) - amount for i, amount in changes.items())


def amounts_of(ticket: Ticket) -> dict[int, int]:
    rows = ticket.args.get("items") or ticket.args.get("rows")
    found: dict[int, int] = {}
    for row in rows if isinstance(rows, list | tuple) else (ticket.args,):
        item_id, amount = row.get("item_id"), row.get("amount")
        if isinstance(item_id, int) and isinstance(amount, int):
            found[item_id] = found.get(item_id, 0) + amount
    return found
