"""The operations the host still has open, or that nobody told us the end of (266 §7). No I/O.

An operation leaves this list only with a final state from the host, or when it is sure that it never took place.
Nothing here ever sends an operation again.
"""

from __future__ import annotations

from collections.abc import Callable, Iterable
from dataclasses import dataclass, field, replace

from ro_agent.engine.ticket_book import lock_group
from ro_agent.engine.types import ActionKind, Epochs, JsonValue, Ticket, TicketState
from ro_agent.ipc.convert import snake
from ro_agent.ipc.protocol import TicketSummary

# How long an open operation may stay silent before the host is asked about it.
SILENCE_MS = 5_000
# "Never heard of it" is believed only when the host says so twice, this far apart.
SURE_MS = 1_000
# A lost operation that used nothing up is of no interest after this long. Any other is asked about until it is settled.
FORGET_MS = 60_000
_LOST = (TicketState.TIMED_OUT, TicketState.UNKNOWN)
_REMEMBERED = 100


@dataclass(slots=True)
class Entry:
    ticket: Ticket
    epochs: Epochs
    # The host has confirmed that it has this one.
    known: bool
    asked_ms: int
    # When the host first said that it does not know it.
    denied_ms: int | None = None
    # The program that had it is gone, and its list with it.
    orphan: bool = False
    # The answer to its submission is still being waited for.
    in_flight: bool = False


@dataclass(slots=True)
class Ledger:
    to_ours: Callable[[int], int]
    now_ms: Callable[[], int]
    entries: dict[str, Entry] = field(default_factory=dict)
    # Those that ended while the answer to their submission was still waited for. Oldest first.
    ended: dict[str, Ticket] = field(default_factory=dict)

    @property
    def unsent(self) -> list[str]:
        """Those the host may still take back."""
        early = (TicketState.PROPOSED, TicketState.QUEUED, TicketState.APPROACHING)
        return [op for op, entry in self.entries.items() if entry.ticket.state in early]

    def begin(self, operation_id: str, kind: ActionKind, args: dict[str, JsonValue], epochs: Epochs) -> Ticket:
        """Before anything is sent, so that whatever happens then finds it here."""
        now = self.now_ms()
        ticket = Ticket(operation_id, "", kind, TicketState.PROPOSED, dict(args), now, now)
        self.entries[operation_id] = Entry(ticket, epochs, known=False, asked_ms=now, in_flight=True)
        return ticket

    def refuse(self, operation_id: str, reason: str) -> Ticket:
        """The host did not take it: nothing took place."""
        return self._settle(operation_id, TicketState.REJECTED, reason)

    def lose(self, operation_id: str, reason: str) -> Ticket:
        """It may have been carried out. The entry stays until the host tells."""
        if (ended := self.ended.get(operation_id)) is not None:
            return ended
        entry = self.entries[operation_id]
        entry.in_flight = False
        entry.ticket = replace(entry.ticket, state=TicketState.UNKNOWN, reason=reason, updated_ms=self.now_ms())
        return entry.ticket

    def _settle(self, operation_id: str, state: TicketState, reason: str) -> Ticket:
        if (ended := self.ended.get(operation_id)) is not None:
            return ended
        entry = self.entries.pop(operation_id)
        return replace(entry.ticket, state=state, reason=reason, updated_ms=self.now_ms())

    def take(self, summary: TicketSummary, epochs: Epochs) -> Ticket | None:
        """What the host says about an operation. None: it is of a kind or state that we cannot read."""
        now = self.now_ms()
        entry = self.entries.get(summary.operation_id)
        if entry is None and (ended := self.ended.get(summary.operation_id)) is not None:
            return ended  # at most an answer from before its end
        try:
            state = TicketState(summary.state)
            kind = entry.ticket.kind if entry is not None else ActionKind(summary.kind)
        except ValueError:
            return None
        if entry is not None:
            args, created = entry.ticket.args, entry.ticket.created_ms
        else:
            told = snake(summary.args)
            args = told if isinstance(told, dict) else {}
            created = now if summary.created_ms is None else min(now, self.to_ours(summary.created_ms))
        updated = now if summary.updated_ms is None else min(now, self.to_ours(summary.updated_ms))
        ticket = Ticket(
            summary.operation_id,
            summary.ticket_id or (entry.ticket.ticket_id if entry else ""),
            kind,
            state,
            args,
            created,
            max(created, updated),
            None if summary.expires_ms is None else self.to_ours(summary.expires_ms),
            summary.reason,
        )
        if ticket.open:
            self.entries[ticket.operation_id] = Entry(ticket, entry.epochs if entry else epochs, True, now)
        else:
            self.entries.pop(ticket.operation_id, None)
            if entry is not None and entry.in_flight:
                self.ended[ticket.operation_id] = ticket
                if len(self.ended) > _REMEMBERED:
                    del self.ended[next(iter(self.ended))]
        return ticket

    def deny(self, operation_id: str, epochs: Epochs) -> Ticket | None:
        """The host does not know this operation. Gives a ticket when that settles it."""
        entry = self.entries.get(operation_id)
        if entry is None:
            return None
        if entry.in_flight:
            return None
        now = self.now_ms()
        entry.asked_ms = now
        # In another login the host keeps quiet about it when this is another character, or none yet (266 §7.4):
        # that says nothing about what became of it.
        if entry.known or entry.orphan or entry.epochs.session != epochs.session:
            return self.lose(operation_id, "NotFound") if entry.ticket.state is not TicketState.UNKNOWN else None
        if entry.denied_ms is None:
            entry.denied_ms = now
            return None
        if now - entry.denied_ms < SURE_MS:
            return None
        return self._settle(operation_id, TicketState.CANCELLED, "NotSent")

    def other_host(self) -> list[Ticket]:
        """The game was started anew: whatever was open there can no longer be asked for."""
        lost = []
        for operation_id, entry in list(self.entries.items()):
            entry.orphan = True
            if entry.ticket.state is not TicketState.UNKNOWN:
                lost.append(self.lose(operation_id, "NotFound: 遊戲已重新啟動，結果無法查證"))
        return lost

    def to_ask(self, listed: Iterable[str] | None = None) -> list[str]:
        """Operations to look up now. ``listed``: those the host has just told us about in full."""
        if listed is not None:
            told = set(listed)
            return [
                op for op, entry in self.entries.items() if op not in told and not entry.orphan and not entry.in_flight
            ]
        now = self.now_ms()
        for op, entry in list(self.entries.items()):
            ticket = entry.ticket
            if (
                ticket.state in _LOST
                and not entry.in_flight
                and lock_group(ticket) is None
                and now - ticket.updated_ms >= FORGET_MS
            ):
                del self.entries[op]
        return [
            op
            for op, entry in self.entries.items()
            if not entry.orphan
            and not entry.in_flight
            and now - entry.asked_ms >= (SILENCE_MS if entry.known else SURE_MS)
        ]

    def confirm_open(self, operation_id: str) -> Ticket | None:
        """The host was asked and it is still going on: the same ticket with a new date, so it does not time out."""
        entry = self.entries.get(operation_id)
        if entry is None or entry.ticket.state in _LOST:
            return None
        entry.ticket = replace(entry.ticket, updated_ms=self.now_ms())
        return entry.ticket
