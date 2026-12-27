"""What has become of the unidentified things on one trip. Fed by the tickets only."""

from __future__ import annotations

from dataclasses import dataclass, field

from ro_agent.engine.reasons import explain
from ro_agent.engine.types import ActionKind, Ticket, TicketState

# In a row, before it is left alone for this trip.
MAX_MISSES = 3
# Told of the thing itself: another list would say the same.
OF_THE_THING = ("ServerRefused", "ProtectedItem")
_GLASSES, _SKILL = (12325, 611), 40


def asks_for_list(ticket: Ticket) -> bool:
    args = ticket.args
    if ticket.kind is ActionKind.USE_ITEM:
        return args.get("item_id") in _GLASSES
    return ticket.kind is ActionKind.CAST_UNIT and args.get("skill_id") == _SKILL


@dataclass(slots=True)
class Looks:
    # Things made out or refused so far.
    used: int = 0
    # Those the server did not let us make out (magnify.key).
    tried: set[str] = field(default_factory=set)
    # Something was made out since the errands were last sorted out.
    fresh: bool = False
    # The same by item id: not taken out of the storage again.
    odd: set[int] = field(default_factory=set)
    # A magnifier was used, and its list has not come yet.
    asked_ms: int | None = None
    misses: int = 0
    # Why no more are made out on this trip; "" while it goes on.
    off: str = ""
    # Set while magnifiers are bought: nothing else is then sold or bought.
    buying: bool = False
    # Batches out of the storage, by ``used`` when each began; and whether no more fits into the bag.
    rounds: set[int] = field(default_factory=set)
    full: bool = False

    def learn(self, ticket: Ticket, now: int) -> set[str]:
        """An operation has ended. The errands that have something to do again."""
        refused = ticket.state in (TicketState.REJECTED, TicketState.CANCELLED)
        kind, reason = ticket.kind, ticket.reason or ""
        if asks_for_list(ticket):
            self.asked_ms = None if refused else now
            if refused:
                self.miss(explain(reason) or "放大鏡用不出來")
        elif kind is ActionKind.PICK_CANCEL:
            self.asked_ms = None
            # The magnifier is gone all the same.
            self.miss("清單裡沒有要鑑定的東西")
        elif kind is ActionKind.IDENTIFY:
            self.asked_ms, self.fresh = None, True
            if not refused or reason.startswith(OF_THE_THING):
                self.used += 1
            if reason.startswith(OF_THE_THING):
                self.tried.add(f"{ticket.args.get('index')}:{ticket.args.get('fingerprint')}")
                self.odd.add(ticket.args.get("item_id", 0))
            if refused:
                self.miss(explain(reason) or "鑑定被拒絕")
            else:
                self.misses = 0
            return {"glass", "identify", "fetch"}
        elif kind is ActionKind.STORAGE_TAKE and not refused:
            return {"identify"}
        elif kind is ActionKind.SHOP_BUY and not refused and self.buying_glasses(ticket):
            return {"identify", "fetch"}
        return set()

    @staticmethod
    def buying_glasses(ticket: Ticket) -> bool:
        rows = ticket.args.get("items")
        return isinstance(rows, list | tuple) and any(row.get("item_id") in _GLASSES for row in rows)

    def miss(self, why: str) -> None:
        self.misses += 1
        if self.misses >= MAX_MISSES:
            # What was taken out for it goes back.
            self.off, self.fresh = why, True

    def again(self) -> None:
        """After a pause: what went wrong is tried again, and what has been made out still counts."""
        self.misses, self.off, self.asked_ms, self.full = 0, "", None, False
        self.tried = set()
