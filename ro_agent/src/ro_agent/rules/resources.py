"""What is left to spend: the seen amount less what open tickets may still take (265 §4.2)."""

from __future__ import annotations

from collections.abc import Iterable
from dataclasses import dataclass, field

from ro_agent.engine.types import ActionKind, Frame, Ticket


def item_key(item_id: int) -> str:
    return f"item:{item_id}"


def amount_of(frame: Frame, resource: str) -> int | None:
    """``resource``: sp, hp, ap, zeny or item:<id>. An item that is not in the bag is 0, not unknown."""
    if resource.startswith("item:"):
        if "bag" in frame.unread:
            return None
        wanted = int(resource[5:])
        return sum(item.amount for item in frame.bag if item.item_id == wanted)
    match resource:
        case "hp":
            return frame.self.hp
        case "sp":
            return frame.self.sp
        case "ap":
            return frame.self.ap
        case "zeny":
            return frame.self.zeny
    raise ValueError(f"unknown resource {resource!r}")


def ticket_cost(ticket: Ticket, frame: Frame) -> dict[str, int | None]:
    """What a ticket will take, worked out from its arguments so that a replayed ticket gives the same answer."""
    if ticket.kind is ActionKind.USE_ITEM:
        item_id = ticket.args.get("item_id")
        return {item_key(item_id): ticket.args.get("amount", 1)} if isinstance(item_id, int) else {}
    if ticket.kind in (ActionKind.CAST_UNIT, ActionKind.CAST_GROUND):
        for skill in frame.skills:
            if skill.skill_id == ticket.args.get("skill_id"):
                return {"sp": skill.sp_cost, "hp": skill.hp_cost, "ap": skill.ap_cost}
        return {"sp": None, "hp": None, "ap": None}
    return {}


@dataclass(slots=True)
class Reservations:
    """Follows open tickets from frame to frame.

    Once the seen amount has dropped by a ticket's cost, that cost is in the numbers already and is no longer held
    back, although the answer to the ticket is still to come.
    """

    # Operation id to what it may still take.
    _holds: dict[str, dict[str, int | None]] = field(default_factory=dict)
    _previous: Frame | None = None

    def observe(self, frame: Frame, open_tickets: Iterable[Ticket]) -> None:
        # The same operation listed twice is still one cost.
        tickets = {ticket.operation_id: ticket for ticket in open_tickets}
        for gone in self._holds.keys() - tickets.keys():
            del self._holds[gone]
        dropped: dict[str, int] = {}
        for operation_id, ticket in tickets.items():
            if operation_id not in self._holds:
                self._holds[operation_id] = {k: v for k, v in ticket_cost(ticket, frame).items() if v != 0}
            hold = self._holds[operation_id]
            for resource, cost in list(hold.items()):
                if resource not in dropped:
                    before = amount_of(self._previous, resource) if self._previous else None
                    now = amount_of(frame, resource)
                    dropped[resource] = 0 if before is None or now is None else before - now
                if cost is not None and dropped[resource] >= cost:
                    dropped[resource] -= cost
                    del hold[resource]
        self._previous = frame

    def reserved(self, resource: str) -> int | None:
        """None: an open ticket takes an amount that is not known."""
        total = 0
        for hold in self._holds.values():
            if resource in hold:
                cost = hold[resource]
                if cost is None:
                    return None
                total += cost
        return total

    def available(self, frame: Frame, resource: str) -> int | None:
        seen, held = amount_of(frame, resource), self.reserved(resource)
        return None if seen is None or held is None else seen - held
