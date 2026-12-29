"""What has become of the arrows or potions that were to be made. Fed by the tickets only."""

from __future__ import annotations

from dataclasses import dataclass

from ro_agent.config.job_quests import CRAFTING
from ro_agent.engine.reasons import explain
from ro_agent.engine.types import ActionKind, Ticket, TicketState
from ro_agent.rules.brewing import PHARMACY

# In a row, before it is left alone, and for how long.
MAX_MISSES, OFF_MS = 3, 600_000


@dataclass(slots=True)
class Bench:
    # The skill was used, and its list has not come or has not been answered yet.
    asked_ms: int | None = None
    misses: int = 0
    # Until when nothing is made, and why.
    off_ms: int = 0
    why: str = ""

    def learn(self, ticket: Ticket, now: int) -> None:
        """An operation has ended."""
        refused = ticket.state in (TicketState.REJECTED, TicketState.CANCELLED)
        kind, why = ticket.kind, explain(ticket.reason or "")
        if kind is ActionKind.CAST_UNIT and ticket.args.get("skill_id") in (CRAFTING, PHARMACY):
            self.asked_ms = None if refused else now
            if refused:
                self.miss(why or "技能用不出來", now)
        elif kind is ActionKind.MAKE:
            self.asked_ms = None
            if ticket.state is TicketState.CONFIRMED:
                self.misses = 0
            else:
                self.miss(why or "做了沒有結果", now)
        elif kind is ActionKind.MAKE_CANCEL:
            self.asked_ms = None

    def miss(self, why: str, now: int) -> None:
        self.misses += 1
        if self.misses >= MAX_MISSES:
            self.misses, self.off_ms, self.why = 0, now + OFF_MS, why
