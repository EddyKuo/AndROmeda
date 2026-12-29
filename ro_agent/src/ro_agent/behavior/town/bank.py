"""The account's bank, as far as money of ours lies there or is on its way (behavior/job_quest/leave.py).

An order without an answer may have gone through. The balance tells: what lay there before is noted with every order.
"""

from __future__ import annotations

from dataclasses import dataclass, field

from ro_agent.engine.reasons import explain
from ro_agent.engine.types import ActionKind, Ticket, TicketState

BANKING = (ActionKind.BANK_LOOK, ActionKind.BANK_DEPOSIT, ActionKind.BANK_WITHDRAW)
_LOST = (TicketState.TIMED_OUT, TicketState.UNKNOWN)
# So often in a row it has refused or kept quiet: left alone for a while, each time longer.
MAX_FAILS = 3
REST_MS, MOST_REST_MS = 60_000, 600_000


@dataclass(frozen=True, slots=True)
class Transfer:
    # Above 0: into the bank; below 0: out of it.
    zeny: int
    # What lay in the bank before.
    balance: int

    def shows_in(self, balance: int) -> bool:
        change = balance - self.balance
        return change >= self.zeny if self.zeny > 0 else change <= self.zeny


def transfer_of(kind: ActionKind, zeny: int, balance: int) -> Transfer:
    return Transfer(zeny if kind is ActionKind.BANK_DEPOSIT else -zeny, balance)


@dataclass(slots=True)
class Bank:
    # Put there for a quest and not taken back yet.
    ours: int = 0
    # The order of which we do not know yet whether it went through, and since when.
    moving: Transfer | None = None
    moving_ms: int = 0
    # When the last order was given that it has answered, and when that answer came.
    asked_ms: int = -1
    told_ms: int = -1
    # Without success, in a row, and the last reason.
    fails: int = 0
    why: str = ""
    # How often it was left alone in a row, and until when.
    rests: int = 0
    again_ms: int = 0
    # Orders that were without an answer once, and those that have ended.
    quiet: set[str] = field(default_factory=set)
    # Of those that nobody will ever answer: what the balance has shown, or the character itself (behavior/growth.py),
    # for whoever holds the locks.
    proofs: dict[str, bool] = field(default_factory=dict)
    ended: set[str] = field(default_factory=set)

    def begin(self, transfer: Transfer, now: int) -> None:
        self.moving, self.moving_ms = transfer, now

    def learn(self, ticket: Ticket, now: int) -> None:
        """Every order to the bank, each time it is seen."""
        name, why = ticket.operation_id, ticket.reason or ""
        if ticket.kind not in BANKING or name in self.ended:
            return
        if ticket.open:
            if ticket.state in _LOST and name not in self.quiet:
                self.quiet.add(name)
                self._fail("銀行沒有回應")
            return
        self.ended.add(name)
        if why.startswith("Reconciled") or (name in self.quiet and ticket.kind is not ActionKind.BANK_LOOK):
            # Read by the client off the purse, which other things change as well; or it took the answer to our question
            # for the one to this order (seen live: 60,000 of the player's own came out as well). We read the balance.
            return
        if ticket.state in (TicketState.CONFIRMED, TicketState.NO_OP):
            self.asked_ms, self.told_ms = ticket.created_ms, now
            self.fails = self.rests = 0
            self._book(ticket)
            return
        if ticket.kind is not ActionKind.BANK_LOOK:
            # Refused at once: nothing is on its way.
            self.moving = None
        if not why.startswith("ManualInput") and name not in self.quiet:
            self._fail(explain(ticket.reason) or "沒有說明")

    def settle(self, done: bool) -> None:
        """What became of the order was found out without its answer."""
        moving, self.moving = self.moving, None
        if moving is None:
            return
        if done:
            self.ours = max(0, self.ours + moving.zeny)

    def proven(self) -> tuple[tuple[str, bool], ...]:
        """Each is told once."""
        told, self.proofs = tuple(self.proofs.items()), {}
        return told

    def rest(self, now: int) -> None:
        self.again_ms = now + min(REST_MS * 2**self.rests, MOST_REST_MS)
        self.rests, self.fails = self.rests + 1, 0

    def _book(self, ticket: Ticket) -> None:
        zeny = ticket.args.get("zeny")
        if ticket.kind is ActionKind.BANK_LOOK or not isinstance(zeny, int):
            return
        # Each order is noted before it is given. One that is not has been counted already.
        if self.moving is not None and self.moving.zeny == transfer_of(ticket.kind, zeny, 0).zeny:
            self.settle(True)

    def _fail(self, why: str) -> None:
        self.fails, self.why = self.fails + 1, why
