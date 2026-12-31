"""What we took off to have it refined or to put a card in, and how that goes (refine.py, cards.py)."""

from __future__ import annotations

from collections.abc import Sequence
from dataclasses import dataclass, field

from ro_agent.behavior.until import until
from ro_agent.engine.reasons import code_of, explain
from ro_agent.engine.types import ActionKind, BagItem, Ticket, TicketState

# In a row, before it is left alone, and for how long.
MAX_MISSES, OFF_MS = 3, 1_800_000
WORK = (ActionKind.REFINE_PUT, ActionKind.REFINE_DO, ActionKind.CARD_INSERT, ActionKind.BARTER_BUY)

# The errands that work with it.
REFINE, CARDS = "refine", "cards"

# Item id, refinement and cards.
Mark = tuple[int, int, tuple[int, ...]]


@dataclass(slots=True)
class Anvil:
    # By its place in the bag what was to be taken off, as last seen, and which of them have been seen off.
    off: dict[int, Mark] = field(default_factory=dict, metadata=until("character"))
    seen_off: set[int] = field(default_factory=set, metadata=until("character"))
    # When each was asked to come off.
    asked_ms: dict[int, int] = field(default_factory=dict, metadata=until("character"))
    # Zeny when it began, and how much of it may go for this trip.
    purse: tuple[int, int] | None = field(default=None, metadata=until("pause", "trip"))
    # Tries paid for on this trip, and how often somebody was spoken to for it.
    tries: int = field(default=0, metadata=until("trip"))
    visits: int = field(default=0, metadata=until("pause", "trip"))
    # Errands with nothing more to do here: what is off goes on again.
    over: set[str] = field(default_factory=set, metadata=until("pause", "trip"))
    # The dealer in ore was not there or had nothing for us.
    no_dealer: bool = field(default=False, metadata=until("trip"))
    # The number of the list of materials that the last try went by, and when: the next list is waited for.
    tried_at: tuple[int, int] | None = field(default=None, metadata=until("pause", "trip"))
    # Items that somebody has refused, or that broke.
    spoiled: set[int] = field(default_factory=set, metadata=until("trip"))
    broken: list[int] = field(default_factory=list, metadata=until("trip"))
    misses: int = field(default=0, metadata=until("trip"))
    # Until when nothing is refined, no card is put in, and why.
    off_ms: int = field(default=0, metadata=until("character"))
    no_cards_ms: int = field(default=0, metadata=until("character"))
    why: str = field(default="", metadata=until("character"))

    def took_off(self, item: BagItem) -> bool:
        """This very thing is off for the work, or has been asked to come off."""
        return item.index in self.off and self.off[item.index][0] == item.item_id

    def see(self, bag: Sequence[BagItem], undressed: list[Mark], redressed: dict[int, int]) -> None:
        """A new level or a card makes another thing of it. ``undressed`` waits to be worn again, also after a pause,
        so it is told; so it is once the thing is on."""
        ours = {item.index: item for item in bag if item.index in self.off}
        for index, kept in list(self.off.items()):
            item = ours.get(index)
            if item is not None and item.item_id == kept[0]:
                now = item.item_id, item.refine or 0, item.cards or ()
                if now != kept and kept in undressed:
                    undressed[undressed.index(kept)] = now
                self.off[index] = now
                if not item.equipped:
                    self.seen_off.add(index)
                    continue
                if index not in self.seen_off:
                    # The answer is still to come.
                    continue
                if now in undressed:
                    undressed.remove(now)
                redressed.pop(item.item_id, None)
            # On again, or gone.
            del self.off[index]
            self.seen_off.discard(index)

    def all_on(self) -> None:
        """Whatever is not on by now is left to ``undressed``."""
        self.off, self.seen_off, self.asked_ms = {}, set(), {}

    def learn(self, ticket: Ticket, now: int) -> None:
        """An operation has ended."""
        if ticket.kind not in WORK or code_of(ticket.reason) == "OperationConflict":
            # Asked while something else was still open in the client: it says nothing about the thing.
            return
        carding = ticket.kind is ActionKind.CARD_INSERT
        item_id = ticket.args.get("card_item_id" if carding else "item_id")
        if ticket.state is TicketState.REJECTED:
            self.why = explain(ticket.reason) or "沒有說明"
            self.misses += 1
            if isinstance(item_id, int):
                self.spoiled.add(item_id)
            if self.misses >= MAX_MISSES:
                self.misses = 0
                self.over.add(CARDS if carding else REFINE)
                if carding:
                    self.no_cards_ms = now + OFF_MS
                else:
                    self.off_ms = now + OFF_MS
            return
        self.misses = 0
        if ticket.kind is ActionKind.REFINE_DO:
            self.tries += 1
            if ticket.result.get("result") == "broken" and isinstance(item_id, int):
                self.broken.append(item_id)
                self.spoiled.add(item_id)
