"""Every operation asked for and what became of it. It is right in every run state: also paused, stopped, reloaded."""

from __future__ import annotations

from collections import deque
from collections.abc import Iterable, Mapping
from dataclasses import dataclass, replace

from ro_agent.engine.reasons import has_no_answer
from ro_agent.engine.types import ActionKind, Intent, JsonValue, Ticket, TicketState

#: These use something up. Each group has one lock, held until its ticket is final (266 §7.4).
_LOCK_GROUPS: dict[ActionKind, str] = {
    ActionKind.USE_ITEM: "item",
    ActionKind.SHOP_BUY: "trade",
    ActionKind.SHOP_SELL: "trade",
    ActionKind.REPAIR: "trade",
    ActionKind.REFINE_DO: "trade",
    ActionKind.BARTER_BUY: "trade",
    ActionKind.CARD_INSERT: "goods",
    ActionKind.BANK_DEPOSIT: "trade",
    ActionKind.BANK_WITHDRAW: "trade",
    ActionKind.STORAGE_PUT: "goods",
    ActionKind.STORAGE_TAKE: "goods",
    ActionKind.CART_PUT: "goods",
    ActionKind.CART_TAKE: "goods",
    ActionKind.CART_TO_STORAGE: "goods",
    ActionKind.STORAGE_TO_CART: "goods",
    ActionKind.CAST_UNIT: "cast",
    ActionKind.CAST_GROUND: "cast",
    ActionKind.TELEPORT: "cast",
    ActionKind.PET_FEED: "pet",
    ActionKind.HOMUNCULUS_FEED: "homunculus",
    ActionKind.ALLOCATE_STAT: "stat",
    ActionKind.ALLOCATE_SKILL: "skill_point",
}
#: What is paid once more when it is asked for once more. The others go by what is there: what has been sold or put away
#: is not in the bag to be sold twice, and what is mended is not broken.
PAID = frozenset(
    {
        ActionKind.SHOP_BUY,
        ActionKind.BARTER_BUY,
        ActionKind.REFINE_DO,
        ActionKind.NAVIGATE,
        ActionKind.BANK_DEPOSIT,
        ActionKind.BANK_WITHDRAW,
    }
)
_ORDER = {
    TicketState.PROPOSED: 0,
    TicketState.QUEUED: 1,
    TicketState.APPROACHING: 2,
    TicketState.SENT: 3,
    TicketState.TIMED_OUT: 4,
    TicketState.UNKNOWN: 5,
}
_LOST = (TicketState.TIMED_OUT, TicketState.UNKNOWN)

# No answer for this long: the ticket counts as timed out, though its answer may still come.
ANSWER_MS = 10_000
# These answer only once they are through.
# An attack that was sent and no blow seen for this long: it may be asked for again. The game itself asks the server
# again only after 2.5 seconds without a swing (ro_client action_plans.cpp plan_attack); sooner would do nothing.
ATTACK_QUIET_MS = 2_600
# Whoever is invited to a party has to answer; the client gives up after 20 seconds.
SLOW_ANSWER_MS = {ActionKind.NAVIGATE: 1_800_000, ActionKind.REPAIR: 60_000, ActionKind.PARTY_INVITE: 25_000}


def lock_group(wanted: Intent | Ticket) -> str | None:
    """The lock this holds. A way that may cost money is a consumption, a free one is only a walk."""
    if wanted.kind is ActionKind.NAVIGATE:
        most = wanted.args.get("max_zeny", 0)
        return "trade" if isinstance(most, int) and most > 0 else None
    return _LOCK_GROUPS.get(wanted.kind)


def pays_again(wanted: Intent, lost: Ticket) -> bool:
    """Whether this may be paid for already by the other: for one of the same things, or to the same place."""
    if wanted.kind is not lost.kind or wanted.kind not in PAID or lock_group(wanted) is None:
        return False
    mine, theirs = _about(wanted.args), _about(lost.args)
    return not mine or not theirs or bool(mine & theirs)


def _about(args: Mapping[str, JsonValue]) -> set[JsonValue]:
    rows = args.get("items") or args.get("rows")
    named = [row for row in (rows if isinstance(rows, list | tuple) else (args,)) if isinstance(row, Mapping)]
    return {what for row in named if isinstance(what := row.get("item_id", row.get("map")), int | str)}


# Spell Fist (SO_SPELLFIST) is for the time while a bolt is being cast, and ends that cast.
SPELL_FIST = 2445


def _goes_into(intent: Intent, cast: Ticket) -> bool:
    fist = intent.kind is ActionKind.CAST_UNIT and intent.args.get("skill_id") == SPELL_FIST
    return fist and cast.kind is ActionKind.CAST_UNIT and cast.args.get("skill_id") != SPELL_FIST


RECENT = 20
REMEMBERED = 1_000


@dataclass(frozen=True, slots=True)
class TicketChange:
    # None: not seen before.
    old: TicketState | None
    ticket: Ticket


class TicketBook:
    def __init__(self) -> None:
        self._open: dict[str, Ticket] = {}
        # Finished operations, so that a repeated answer is not counted again. Oldest first.
        self._done: dict[str, Ticket] = {}
        self._recent: deque[Ticket] = deque(maxlen=RECENT)
        self._now_ms = 0

    @property
    def open(self) -> tuple[Ticket, ...]:
        """Oldest first."""
        return tuple(self._open.values())

    @property
    def recent(self) -> tuple[Ticket, ...]:
        """Finished ones, newest last."""
        return tuple(self._recent)

    @property
    def consumption_open(self) -> int:
        return sum(1 for ticket in self._open.values() if lock_group(ticket) is not None)

    @property
    def consumption_unknown(self) -> int:
        """Those of ``consumption_open`` that may never close by themselves: only the player can."""
        return sum(1 for t in self._open.values() if lock_group(t) is not None and t.state is TicketState.UNKNOWN)

    def blocked(self, intent: Intent) -> Ticket | None:
        """The open ticket that keeps this intent from being sent. One that nobody will ever answer for keeps back only
        what may be paid for by it already: there is nobody left who would mind the rest."""
        group = lock_group(intent)
        for ticket in self._open.values():
            if group is not None:
                held = lock_group(ticket) == group and not _goes_into(intent, ticket)
                free = group in ("trade", "goods") and has_no_answer(ticket.reason) and not pays_again(intent, ticket)
                if held and not free:
                    return ticket
            elif (
                ticket.kind is intent.kind
                and ticket.args == intent.args
                and ticket.state not in _LOST
                and not self._unanswered(ticket)
            ):
                return ticket
        return None

    def _unanswered(self, ticket: Ticket) -> bool:
        """The server ignored the attack: the same one again takes its place."""
        sent = ticket.kind is ActionKind.ATTACK and ticket.state is TicketState.SENT
        return sent and self._now_ms - ticket.updated_ms >= ATTACK_QUIET_MS

    def apply(self, tickets: Iterable[Ticket]) -> list[TicketChange]:
        """Take in news. Late news about a finished ticket, or older news than we have, changes nothing."""
        changes = []
        for ticket in tickets:
            if ticket.operation_id in self._done:
                continue
            known = self._open.get(ticket.operation_id)
            if known is not None and ticket.open and _ORDER[ticket.state] <= _ORDER[known.state]:
                if ticket.state is known.state and ticket.updated_ms > known.updated_ms:
                    # Asked again, and it is still going on: its time to answer begins anew.
                    self._open[ticket.operation_id] = ticket
                continue
            if ticket.open:
                if known is None:
                    changes += self._set_aside(ticket)
                self._open[ticket.operation_id] = ticket
            else:
                self._open.pop(ticket.operation_id, None)
                self._finish(ticket)
            changes.append(TicketChange(known.state if known else None, ticket))
        return changes

    def _set_aside(self, new: Ticket) -> list[TicketChange]:
        """The same attack asked for again: the older one has no answer to wait for any more."""
        changes = []
        for old in self.open:
            if new.kind is ActionKind.ATTACK is old.kind and old.args == new.args and old.created_ms < new.created_ms:
                del self._open[old.operation_id]
                over = replace(old, state=TicketState.CANCELLED, updated_ms=new.created_ms, reason="Superseded")
                self._finish(over)
                changes.append(TicketChange(old.state, over))
        return changes

    def expire(self, now_ms: int) -> list[TicketChange]:
        """Mark what has had no answer. A lost walk or attack is let go after a while; a consumption never is."""
        self._now_ms = now_ms
        changes = []
        for ticket in self.open:
            if now_ms - ticket.updated_ms < SLOW_ANSWER_MS.get(ticket.kind, ANSWER_MS):
                continue
            if ticket.state not in _LOST:
                late = replace(ticket, state=TicketState.TIMED_OUT, updated_ms=now_ms, reason="Timeout")
                self._open[ticket.operation_id] = late
                changes.append(TicketChange(ticket.state, late))
            elif lock_group(ticket) is None:
                del self._open[ticket.operation_id]
                self._finish(ticket)
        return changes

    def close(self, operation_id: str, done: bool) -> list[TicketChange]:
        """Its answer can never come, and what became of it has been seen in the game: its lock is let go."""
        ticket = self._open.get(operation_id)
        if ticket is None or ticket.state not in _LOST:
            return []
        state, reason = (TicketState.CONFIRMED, "Reconciled") if done else (TicketState.REJECTED, "NoEffect")
        over = replace(ticket, state=state, reason=reason, updated_ms=self._now_ms)
        del self._open[operation_id]
        self._finish(over)
        return [TicketChange(ticket.state, over)]

    def _finish(self, ticket: Ticket) -> None:
        self._recent.append(ticket)
        self._done[ticket.operation_id] = ticket
        if len(self._done) > REMEMBERED:
            del self._done[next(iter(self._done))]
