"""What this run brought and cost. Only what was seen counts; nothing is guessed."""

from __future__ import annotations

from collections.abc import Iterable

from ro_agent.engine import events
from ro_agent.engine.ticket_book import TicketChange
from ro_agent.engine.types import ActionKind, Frame, Ticket, TicketState
from ro_agent.engine.view import RunStats
from ro_agent.rules.arrow_table import ARROWS
from ro_agent.rules.quiver_table import QUIVERS

#: Their price comes off our Zeny, also when the answer comes after a pause.
PAYS = frozenset(
    {ActionKind.SHOP_BUY, ActionKind.REPAIR, ActionKind.NAVIGATE, ActionKind.REFINE_DO, ActionKind.BARTER_BUY}
)
#: They bring things into the bag that were ours already, or were paid for.
BRINGS = frozenset({ActionKind.SHOP_BUY, ActionKind.BARTER_BUY, ActionKind.STORAGE_TAKE, ActionKind.CART_TAKE})
_AMMO = frozenset(quiver.ammo for quiver in QUIVERS.values()) | ARROWS.keys()

# Below either of these, experience per hour says more about luck than about the hunting ground.
MIN_RATE_MS = 60_000
MIN_RATE_KILLS = 3


def brings(ticket: Ticket, item_id: object) -> bool:
    """Whether this item comes into the bag by it, and so was neither picked up nor given."""
    args = ticket.args
    if ticket.kind is ActionKind.MAKE:
        # For arrows ``item`` is what they are made of, for all else it is what becomes of it.
        return item_id in _AMMO or item_id == args.get("item")
    if ticket.kind is ActionKind.USE_ITEM:
        return args.get("item_id") in QUIVERS and item_id in _AMMO
    if ticket.kind not in BRINGS:
        return False
    rows = args.get("rows" if ticket.kind is ActionKind.BARTER_BUY else "items")
    named = {row.get("item_id") for row in (rows if isinstance(rows, list | tuple) else (args,))}
    return item_id in named or None in named


class _Exp:
    """What was gained, also over a level: the game tells how much each level takes."""

    def __init__(self) -> None:
        self.gained: int | None = None
        # Level, experience in it, and how much it takes.
        self._last: tuple[int | None, int, int | None] | None = None

    def pause(self) -> None:
        self._last = None

    def see(self, level: int | None, exp: int | None, takes: int | None) -> None:
        if exp is None:
            return
        self.gained = self.gained or 0
        now, last = (level, exp, takes), self._last
        if last is not None and last[0] != level:
            if last[1:] == now[1:]:
                # The level is told a moment before the numbers that belong to it.
                return
            if level is not None and last[0] is not None and level > last[0]:
                # Of two levels at once the second is not known; what is known is counted.
                self.gained += exp + (max(0, last[2] - last[1]) if last[2] else 0)
        elif last is not None and exp > last[1]:
            self.gained += exp - last[1]
        self._last = now

    def per_hour(self, active_ms: int) -> int | None:
        return None if self.gained is None else self.gained * 3_600_000 // active_ms


class StatsKeeper:
    def __init__(self) -> None:
        # Deposits that have ended, by operation id, and what left the purse beside one that has not: into the bank or
        # not is known by its end.
        self._banked: set[str] = set()
        self._held: dict[str, int] = {}
        self.start(None)

    def start(self, now_ms: int | None) -> None:
        """A new run: everything from zero."""
        self._active_ms = 0
        self._started_ms = now_ms
        self._kills: dict[int | None, int] = {}
        self._deaths = 0
        self._spent = 0
        self._zeny: int | None = None
        # What the run before saw go into the bank is no part of this one, however it ends.
        self._held = dict.fromkeys(self._held, 0)
        self._playing = False
        self._used: dict[int, int] = {}
        self._collected: dict[int, int] = {}
        # What the bag held in the frame before, by item; None: not known.
        self._bag: dict[int, int] | None = None
        self._base, self._job = _Exp(), _Exp()
        # Units we hit, and their class: the evidence that a death is our kill.
        self._hit: dict[str, int | None] = {}
        self._dead: set[str] = set()
        # The classes in the frame before: between two slow frames a unit can be hit, die and be gone.
        self._seen: dict[str, int | None] = {}
        self._epochs: tuple[int, int, int] | None = None
        # The run may go on through a death: it counts once, not once per frame.
        self._down = False
        self.resume(now_ms)

    def resume(self, now_ms: int | None) -> None:
        self._last_ms = now_ms
        self._playing = True

    def pause(self) -> None:
        self._last_ms = self._bag = None
        self._playing = False
        self._base.pause()
        self._job.pause()

    def see(self, frame: Frame, open_tickets: Iterable[Ticket] = ()) -> None:
        """One frame of play. Not called while paused, so neither time nor numbers go on then."""
        if self._last_ms is not None:
            self._active_ms += max(0, frame.now_ms - self._last_ms)
        self._last_ms = frame.now_ms
        if self._started_ms is None:
            self._started_ms = frame.now_ms
        self._base.see(frame.self.base_level, frame.self.base_exp, frame.self.base_exp_next)
        self._job.see(frame.self.job_level, frame.self.job_exp, frame.self.job_exp_next)
        epochs = (frame.epochs.generation, frame.epochs.session, frame.epochs.map)
        if epochs != self._epochs:
            # The same key on another map is another unit.
            self._epochs, self._hit, self._dead, self._seen = epochs, {}, set(), {}
            self._bag = None
        self._see_kills(frame)
        self._see_bag(frame, open_tickets)

    def see_money(self, frame: Frame, open_tickets: Iterable[Ticket]) -> None:
        """Every frame. While paused only what our own open or just answered order took counts."""
        now, before = frame.self.zeny, self._zeny
        self._zeny = before if now is None else now
        lost = 0 if now is None or before is None else max(0, before - now)
        tickets = (*open_tickets, *frame.tickets)
        ours = self._playing or any(ticket.kind in PAYS for ticket in tickets)
        for ticket in tickets:
            # Into our own bank: that is not spent. With a limit on what may be spent nothing was bought any more.
            zeny, name = ticket.args.get("zeny"), ticket.operation_id
            if ticket.kind is not ActionKind.BANK_DEPOSIT or not isinstance(zeny, int) or name in self._banked:
                continue
            if name not in self._held and zeny <= lost:
                self._held[name] = zeny if ours else 0
                lost -= zeny
            if not ticket.open:
                self._banked.add(name)
                held = self._held.pop(name, 0)
                # It never got there: something else took that much.
                self._spent += 0 if ticket.state is TicketState.CONFIRMED else held
        if ours:
            self._spent += lost

    def _see_bag(self, frame: Frame, open_tickets: Iterable[Ticket]) -> None:
        """What came into the bag, picked up by us or by the server. Not what was bought, taken out or given."""
        if "bag" in frame.unread:
            self._bag = None
            return
        now: dict[int, int] = {}
        for item in frame.bag:
            now[item.item_id] = now.get(item.item_id, 0) + item.amount
        before, self._bag = self._bag, now
        if before is None or frame.blocking_window is not None:
            return
        tickets = (*open_tickets, *frame.tickets)
        for item_id, amount in now.items():
            if amount > before.get(item_id, 0) and not any(brings(ticket, item_id) for ticket in tickets):
                self._collected[item_id] = self._collected.get(item_id, 0) + amount - before.get(item_id, 0)

    def _see_kills(self, frame: Frame) -> None:
        units = {unit.key: unit for unit in frame.units}
        died = {unit.key for unit in frame.units if not unit.alive}
        fell = any(events.our_death(event) for event in frame.events)
        if (fell or frame.self.alive is False) and not self._down:
            self._deaths += 1
        self._down = frame.self.alive is False or (fell and frame.self.alive is None)
        now = {unit.key: unit.class_id for unit in frame.units}
        kinds, self._seen = {**self._seen, **now}, now
        for event in frame.events:
            blow = events.our_hit(event)
            if blow is not None and blow[1]:
                self._hit[blow[0]] = kinds.get(blow[0], self._hit.get(blow[0]))
            elif event.type == events.DEATH and event.key is not None and not events.our_death(event):
                died.add(event.key)
                if event.data.get("by") == events.SELF and event.key not in self._hit:
                    self._hit[event.key] = kinds.get(event.key)
        for key in sorted(died - self._dead):
            self._dead.add(key)
            unit = units.get(key)
            if key in self._hit and (unit is None or unit.engaged_by_others is False):
                self._kills[self._hit[key]] = self._kills.get(self._hit[key], 0) + 1

    def ticket(self, change: TicketChange) -> None:
        """Counted in every state: what was used is used, also when the answer comes after a stop."""
        ticket = change.ticket
        if ticket.state is not TicketState.CONFIRMED:
            return
        if self._started_ms is None or ticket.created_ms < self._started_ms:
            return
        item_id, amount = ticket.args.get("item_id"), ticket.args.get("amount", 1)
        if ticket.kind is ActionKind.USE_ITEM and isinstance(item_id, int):
            self._used[item_id] = self._used.get(item_id, 0) + amount

    @property
    def active_ms(self) -> int:
        return self._active_ms

    def counters(self) -> dict[str, int]:
        """What the goals are measured against (PlanContext.counters)."""
        return {
            "kills": sum(self._kills.values()),
            "deaths": self._deaths,
            "zeny_spent": self._spent,
            **{f"kills:{class_id}": n for class_id, n in self._kills.items() if class_id is not None},
            **{f"collected:{item_id}": n for item_id, n in self._collected.items()},
        }

    def summary(self) -> RunStats:
        kills = sum(self._kills.values())
        enough = self._active_ms >= MIN_RATE_MS and kills >= MIN_RATE_KILLS
        return RunStats(
            active_ms=self._active_ms,
            kills=kills,
            deaths=self._deaths,
            base_exp_gained=self._base.gained,
            job_exp_gained=self._job.gained,
            base_exp_per_hour=self._base.per_hour(self._active_ms) if enough else None,
            job_exp_per_hour=self._job.per_hour(self._active_ms) if enough else None,
            zeny_spent=self._spent,
            items_used=dict(self._used),
        )
