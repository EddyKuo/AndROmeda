"""What is remembered about trips. Fed by the contexts only, like the rest of the planner's memory."""

from __future__ import annotations

import re
from collections.abc import Iterable, Sequence
from dataclasses import dataclass, field
from functools import reduce
from operator import or_
from typing import TYPE_CHECKING

from ro_agent.behavior.town.balance import Balance
from ro_agent.behavior.town.bench import Bench
from ro_agent.behavior.town.looks import Looks
from ro_agent.behavior.town.pace import Pace
from ro_agent.behavior.town.places import Place
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine import events
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.reasons import explain
from ro_agent.engine.types import ActionKind, BagItem, Cell, Frame, StorageState, Ticket, TicketState, UnitKind
from ro_agent.rules.arrow_table import CRAFTS
from ro_agent.rules.geometry import square_distance
from ro_agent.rules.quiver_table import QUIVERS
from ro_agent.rules.ways_out import Exit

if TYPE_CHECKING:
    from ro_agent.behavior.town.arrows import Plan
    from ro_agent.behavior.town.outfitting import Offer

# Another plan is read, looked up in the game and taken over within this time.
SWITCH_MS = 60_000

LOST = (TicketState.TIMED_OUT, TicketState.UNKNOWN)
REFUSED = (TicketState.REJECTED, TicketState.CANCELLED)

#: Zeny changes hands, or things move into or out of the storage: checked against what the next frames show.
TRADES = (
    ActionKind.SHOP_BUY,
    ActionKind.SHOP_SELL,
    ActionKind.REPAIR,
    ActionKind.STORAGE_PUT,
    ActionKind.STORAGE_TAKE,
)
TALKING = (
    ActionKind.DIALOG_TALK,
    ActionKind.DIALOG_NEXT,
    ActionKind.DIALOG_CLOSE,
    ActionKind.DIALOG_CHOOSE,
    ActionKind.DIALOG_NUMBER,
    ActionKind.DIALOG_TEXT,
)
WINDOWS = (ActionKind.SHOP_OPEN, ActionKind.SHOP_CLOSE, ActionKind.STORAGE_CLOSE)
#: The client itself talks to NPCs while one of these goes on.
HOSTED = (ActionKind.NAVIGATE, ActionKind.REPAIR, ActionKind.TELEPORT)

#: The client did not even begin: somebody else's window was open already.
WINDOW_OPEN = ("Busy", "WindowOpen")
#: Refusals no further apart than this are about the same window.
SAME_WINDOW_MS = 10_000

BUTTERFLY_WING, TELEPORT_SKILL = 602, 26
# What a novice is given: it does the same, no shop has it and no storage takes it. Used up first.
FREE_WING, FREE_FLY_WING = 12324, 12323
WINGS_HOME = (FREE_WING, BUTTERFLY_WING)
# What the client says of an operation whose answer was lost, when it finds that nothing happened.
NEVER_ARRIVED = frozenset({"NoEffect", "NoEvidence"})
# The client's refusal when the NPC names a price above max_total.
PRICE_NAMED = re.compile(r"BudgetExceeded: (\d+)")
# Its refusal of a purchase over one of the player's own limits. How much is left it does not say.
OVER_LIMIT = "BudgetExceeded"
RIGHT_HAND = 2
# What is broken shows as broken this soon after it came off.
BROKEN_MS = 5_000
# Standing still for this long on the way: the route does not work out.
# A refused wing or skill home: when to try again, and how often.
HOP_AGAIN_MS, HOP_TRIES = 800, 6
# The server took the order for the wing, and so long after it the wing is still in the bag: it did nothing.
IDLE_WING_MS = 3_000
# The new map shows this long after the wing or the skill, or it did not work.
HOP_MS = 5_000
# A busy computer takes longer to load the town. Seen live: 6.8 seconds, and the program paused as if somebody else had
# moved us.
LOADED_MS = 20_000
NAV_STALL_MS = 60_000
# A walk that ended on another map: its answer and the new map are at most this far apart.
STRAYED_MS = 3_000
# A portal in sight this near may have taken us: a wide one reaches 11 cells to each side of what is seen of it
# (moc_fild02), and the last step before it is not always told.
BY_EXIT_CELLS = 15
# So far on from the last cell we were seen on the portal is looked for, and in such steps.
EXIT_REACH, EXIT_STRIP = 12, 3
WALKING = (ActionKind.MOVE_TO, ActionKind.ATTACK, ActionKind.PICK_UP)
REMEMBERED = 500


def place_of(ticket: Ticket) -> Place:
    args = ticket.args
    return Place(str(args.get("map")), (args.get("x", 0), args.get("y", 0)))


def count(items: Iterable[BagItem], item_id: int) -> int:
    return sum(item.amount for item in items if item.item_id == item_id)


def wings_home(bag: Iterable[BagItem]) -> int:
    """How many ways home there are in it."""
    return sum(item.amount for item in bag if item.item_id in WINGS_HOME)


def damaged(frame: Frame) -> int:
    """How many things are to be repaired. The weapon counts as broken until it is worn again, so the bag goes first."""
    if any(item.damaged is not None for item in frame.bag):
        return sum(1 for item in frame.bag if item.damaged)
    return int(bool(frame.self.weapon_broken))


@dataclass(frozen=True, slots=True)
class Snapshot:
    bag: dict[int, int]
    damaged: int

    @classmethod
    def of(cls, frame: Frame) -> Snapshot:
        bag: dict[int, int] = {}
        for item in frame.bag:
            bag[item.item_id] = bag.get(item.item_id, 0) + item.amount
        return cls(bag, damaged(frame))


@dataclass(slots=True)
class Check:
    """A trade, and what we had just before it."""

    ticket: Ticket
    before: Snapshot
    # When its answer was seen; None: not yet.
    answered_ms: int | None = None


@dataclass(slots=True)
class Talk:
    npc: str
    about: str
    since_ms: int
    # DIALOG_TALK tickets that were answered.
    tries: int = 0
    turns: int = 0
    # Menus answered.
    menus: int = 0
    # The last sign of life: an answer, or a page that changed.
    last_ms: int = 0
    step: int | None = None
    # The page that has been answered.
    answered: int | None = None
    opened: bool = False
    # What the NPC said last, for people; and the same without the pages that only show a menu.
    text: str = ""
    said: str = ""
    # The last menu we chose from: menus answered before it, its options, our choice.
    asked: tuple[int, tuple[str, ...], int] | None = None
    # The NPC will not do it: what to tell the player once the talk is closed.
    refusal: str | None = None


@dataclass(slots=True)
class Trip:
    code: str
    reason: str
    since_ms: int
    # Where it began. Only gone back to when the settings name no hunting ground.
    home: Place | None = None
    # Still in the field, finishing the fight.
    leaving: bool = True
    # Go at once, whoever is hitting us.
    urgent: bool = False
    # End the run with this once everything is done.
    final: str | None = None
    # Stay for the break.
    rest: bool = False
    # To the academy to register, or only to the helper near it (lessons).
    registers: bool = True
    # Errands finished, and items that were refused, with the reason.
    done: set[str] = field(default_factory=set)
    # The errand going on; "back" once all are finished.
    now: str | None = None
    refused: dict[int, str] = field(default_factory=dict)
    # Better gear that was taken out of the storage. Once a trip: if it is put back, it does not come out again.
    fetched: set[int] = field(default_factory=set)
    # And what was taken out of it to be sold.
    cleared: set[int] = field(default_factory=set)
    # A sale of several things was refused, and nobody said for which of them: half as many each time, till it is found.
    batch: int | None = None
    # How often the cart was emptied into the bag for the sale, and how often it was filled with potions.
    loads: int = 0
    fills: int = 0
    # How often each kind of potion went from the bag into it.
    pushed: dict[int, int] = field(default_factory=dict)
    # How often a shop was opened and nothing came of it.
    visits: int = 0
    # The errand whose shop is open, and what the shops of this trip sell.
    trading: str | None = None
    offered: set[int] = field(default_factory=set)
    # What each shop, by its place, could not give us in full: too little money, or no room.
    passed: dict[str, set[int]] = field(default_factory=dict)
    # Began with less money than items.sell_others_below_zeny; None: not looked at yet.
    short: bool | None = None
    # Without a wing home and the money for one.
    poor: bool = False
    # Item ids that were bought on this trip.
    bought: set[int] = field(default_factory=set)
    # HP potions to set out with, once the shop has told what there is to spend (potions.pick).
    potions: dict[int, int] | None = None
    # Since when we stand in town and drink, and how often what was drunk there has been bought again.
    drink_ms: int | None = None
    refills: int = 0
    # Errands that came to nothing and were begun again.
    again: set[str] = field(default_factory=set)
    # Where to hunt next has been asked (behavior.routes.next_ground), and as what we asked. Once on each trip.
    decided: bool = False
    decided_as: int | None = None
    # And once before that, on coming to town.
    asked: bool = False
    # What the map that we came from has for sale; the settings of the next one do not name it.
    sells: frozenset[int] = frozenset()
    # Some place could not be reached.
    lost: bool = False
    # Unidentified things that are made out on this trip.
    looks: Looks = field(default_factory=Looks)
    # Of these a part has been sold for want of any money (goods.stranded).
    pawned: set[int] = field(default_factory=set)
    # The storage has been open. After that no shop would have these: they weigh little and go there the next time.
    stored: bool = False
    leftover: set[str] = field(default_factory=set)
    # Gear that is being bought (behavior.town.outfitting), how much of it was, and how often such a shop was opened.
    offer: Offer | None = None
    outfits: int = 0
    fittings: int = 0
    # What could not be had, for the last check.
    notes: list[str] = field(default_factory=list)

    def note(self, text: str) -> None:
        if text not in self.notes:
            self.notes.append(text)


# Errands that other settings do not undo.
PUT_AWAY = frozenset({"wear", "repair", "glass", "identify", "storage", "fetch"})


@dataclass(slots=True)
class JobChanging:
    # Place in job_change.
    index: int
    # Which of its NPCs is next, and when the last one had finished.
    stop: int = 0
    told_ms: int | None = None
    changed_ms: int | None = None
    # Boxes that came with the job and have been opened; whether the weapon has been seen to.
    opened: set[int] = field(default_factory=set)
    gift_done: bool = False
    # When the other profile was asked for.
    switch_ms: int | None = None


@dataclass(slots=True)
class Voyage:
    """Off the island of the Doram (behavior/voyage): on the way to the dealer, and how often that was not enough."""

    selling: bool = False
    sales: int = 0


@dataclass(slots=True)
class WayOut:
    """Off a map that only a wing leads home from (way_out)."""

    since_ms: int
    # Who did not let us out, and the maps of the dealers who had no wing for us.
    closed: set[Exit] = field(default_factory=set)
    sold_out: set[str] = field(default_factory=set)
    # The map where the money for the wing is being earned, and those that we did not get to for it.
    hunting: str | None = None
    no_ground: set[tuple[str, str]] = field(default_factory=set)
    # A trip was given up for that: the errands are still to be done.
    dropped: bool = False
    # Since when we stand on the cell that takes us away, and how often somebody was asked who did not.
    there_ms: int | None = None
    talks: int = 0
    # The monster beside us and since when; and those that do nothing to us.
    beside: tuple[str, int] | None = None
    mild: set[str] = field(default_factory=set)


@dataclass(slots=True)
class TownMemory:
    trip: Trip | None = None
    job: JobChanging | None = None
    # A novice has been sent to the academy in this run (town.academy).
    academy: bool = False
    # The talks a novice had with the shop helper of Izlude, and whether nothing more is to be had from her (lessons).
    lessons: int = 0
    lessons_over: bool = False
    # Since when a novice could change the job, and has waited for the wing (goods.guild_is_far).
    ripe_ms: int | None = None
    # At least half of its price is there, in money and loot (goods.brings_money).
    wing_near: bool = False
    # No way home that is free, no wing and too little money for the Kafra: it is earned right there (behavior/routes).
    stranded: bool = False
    # The map whose dealer had no wing for us, and when (behavior/town/wing_shops).
    no_wing_shop: tuple[str, int] | None = None
    # When we spoke to one who has.
    wing_deal_ms: int | None = None
    voyage: Voyage = field(default_factory=Voyage)
    # Without a wing where only a wing leads home, and until when nothing helps against that.
    way_out: WayOut | None = None
    way_out_again_ms: int = 0
    # Until when the guild from where only a wing leads home waits for one that could not be bought.
    wing_again_ms: int | None = None
    # When the plan of goal.then was asked for.
    next_plan_ms: int | None = None
    talk: Talk | None = None
    # Trades that do not show yet, by operation id. They outlive a pause, a stop and a new login.
    checks: dict[str, Check] = field(default_factory=dict)
    # Trades that the bag has shown while their tickets are still open.
    settled: set[str] = field(default_factory=set)
    # The frame planned on last, before what was then sent had any effect.
    before: Snapshot | None = None
    # Lately seen: weight of one, and the first price asked for it.
    weights: dict[int, int] = field(default_factory=dict)
    prices: dict[int, int] = field(default_factory=dict)
    names: dict[int, str] = field(default_factory=dict)
    # Fingerprints of what no shop takes: it goes into the storage instead.
    unsold: set[str] = field(default_factory=set)
    # Of behavior.job_quest.leave: when falcon and cart were left, and the Zeny in the bank until the quest is done.
    unburdened_ms: int | None = None
    banked: int = 0
    # In the storage when it was last open: unidentified things, and the ammunition in quivers.
    dusty: int = 0
    quivers: dict[int, int] = field(default_factory=dict)
    # How making arrows went (behavior/town/fletching.py).
    bench: Bench = field(default_factory=Bench)
    # What becomes arrows, as reckoned at that time.
    arrows: tuple[int, Plan] | None = None
    # The gear that lay there then; None: not seen yet.
    wardrobe: tuple[BagItem, ...] | None = None
    # Off to a shop of another town (outfitting).
    abroad: bool = False
    # Where nobody stood who sells gear, and until when nobody goes there again.
    shut: dict[str, int] = field(default_factory=dict)
    # What a quest had us take off and store (job_quest.bare): item id, refinement and cards. It comes back out and on.
    undressed: list[tuple[int, int, tuple[int, ...]]] = field(default_factory=list)
    # Bought as gear or sold in this run: not bought (again).
    traded: set[int] = field(default_factory=set)
    # Shops that have no magnifiers.
    no_glasses: set[str] = field(default_factory=set)
    # When this login began, as far as we have seen it.
    session_ms: int = 0
    # Refusals in a row, with the last reason.
    failures: dict[ActionKind, tuple[int, str]] = field(default_factory=dict)
    # What the repairman wants, when that was more than we allowed.
    repair_asked: int = 0
    # What the client may still let us pay in shops on this trip: half of what it refused, less what was then bought.
    allowance: int | None = None
    # What the game would let us pay at once, when last told.
    pay_seen: int | None = None
    # When we last walked with a fare set aside, and what one payment and all might take before (setbacks.steady_limit).
    fare_ms: int | None = None
    pay_before: tuple[int, int] = (0, 0)
    # The purse and the limit when last seen, and since when a sale is not in the limit yet (setbacks.steady_limit).
    purse: tuple[int, int] | None = None
    earned_ms: int | None = None
    # A trade without a result keeps us from trading (ledger.unsettled).
    unsettled: bool = False
    # Ways home used up: "skill", "wing"; and when the last one was answered.
    tried: set[str] = field(default_factory=set)
    hop_ms: int | None = None
    # How often in a row the way home by wing or skill was refused, and when it may be tried again.
    hop_refused: int = 0
    hop_again_ms: int = 0
    # Wings home in the bag, when there was last one less, and how often one did nothing.
    wings_held: int = 0
    wing_spent_ms: int = 0
    idle_wings: int = 0
    # Where the last navigation ended.
    arrived: Place | None = None
    # How often on this map we have walked its last steps ourselves.
    short: int = 0
    # Since when the NPC we came for has not been in sight.
    missing_ms: int | None = None
    # Place in fallback_areas; -1: the main hunting ground.
    area: int = -1
    area_since_ms: int | None = None
    # Areas that could not be reached.
    closed: set[int] = field(default_factory=set)
    # Where we came in on each map, for a hunting ground without coordinates.
    entry: dict[str, Cell] = field(default_factory=dict)
    # Where we left a map without meaning to: a portal is wider than what is seen of it, and is learned this way.
    exits: dict[str, set[Cell]] = field(default_factory=dict)
    # Points of the round the client was asked to find the way to (movement.patrol): no journey of a trip.
    rounds: set[Place] = field(default_factory=set)
    # A portal was near when we were last seen on ``where``.
    by_exit: bool = False
    left: tuple[str, Cell, int] | None = None
    strayed_ms: int | None = None
    # Where that walk was to end, and what stood where in the last frame of the map we left.
    strayed_to: Cell | None = None
    around: dict[str, Cell] = field(default_factory=dict)
    # Time spent in breaks does not count as time hunted.
    resting: bool = False
    rested_ms: int = 0
    seen_ms: int | None = None
    # What the gear for the trial of a quest costs that is still missing, what we want to have before we go in, and when
    # to look again (job_quest.readiness).
    trial_gear: int = 0
    trial_zeny: int = 0
    trial_ms: int = 0
    # When the last trip ended and why it was made.
    last_trip: tuple[int, str] | None = None
    # The save point turned out to be on another map than the settings say.
    saved_elsewhere: bool = False
    # The free warper was asked for the other end of the city we stand before, and did not take us there (across).
    not_into_the_city: bool = False
    # On which map and to where we last used fly wings to get on, and how many (fly_on).
    flying_on: tuple[str, Place] | None = None
    flights: int = 0
    # From where the last of them went: map, cell, how far it was to go then, and when.
    flown_from: tuple[str, Cell, int, int] | None = None
    # An errand of this trip leads to a far town (steeds): one wing more than the settings say, for the way back.
    far_errand: bool = False
    # The Kafra was asked to change that and has answered. Once in a run is enough, whatever she said.
    save_asked: bool = False
    # By errand (pushcart, steed): until then nobody is asked for one, for the last one had none for us.
    unrented: dict[str, int] = field(default_factory=dict)
    # The map that the wing or the skill last brought us to: from there it is of no use.
    save_seen: str | None = None
    # When a journey was last broken off: the steps already asked for are still walked.
    broke_off_ms: int | None = None
    # When we came to this map, and when the last way home by wing or skill was asked for.
    came_ms: int = 0
    hopped_ms: int = 0
    # What a trip did not mend, by its code: how many trips in a row, and until when no other is made for it.
    unmended: dict[str, tuple[int, int]] = field(default_factory=dict)
    # What we weighed after a trip that could not make us lighter.
    heavy_left: int | None = None
    # What shops pay for all that was left lying since the last trip because the bag was nearly full.
    passed_up: int = 0
    # Until when the storage is known to have nothing that helps without money (goods.stranded). It takes its fee.
    searched_ms: int = 0
    # HP potions we set out with last; and what we would buy now, as reckoned at that time.
    potions: dict[int, int] | None = None
    reckoned: tuple[int, dict[int, int]] | None = None
    # What a minute of hunting uses up and brings.
    pace: Pace = field(default_factory=Pace)
    # By item: what our own storage had when it was last open in this run (behavior/town/stock).
    stored: dict[int, int] = field(default_factory=dict)
    # How far the money and the things to be owned are, for people.
    towards: str | None = None
    # Whether it pays.
    balance: Balance = field(default_factory=Balance)
    # Quests an NPC was asked about. Never asked again: the reward may have been given.
    handed_in: set[int] = field(default_factory=set)
    # Bag index to item id: worn lately, with the time it was last seen on us; and worn when it broke. The latter is
    # put on again after the repair.
    worn: dict[int, tuple[int, int]] = field(default_factory=dict)
    broken: dict[int, int] = field(default_factory=dict)
    # Until when the free warper is left out: he was not there, or did nothing for us.
    no_warper_ms: int = 0
    # At the gate of a map that the warper does not go to (gates.py): since when, how often we have asked, and which of
    # those is next who are to be talked to for it.
    gate_ms: int | None = None
    gate_talks: int = 0
    gate_stop: int = 0
    # Since when we have fought on the way and nothing has fallen (behavior.stand).
    stand_ms: int | None = None
    # The warper has brought us to a guild far away: the way back on foot may be more than a beginner survives.
    far: bool = False
    # Where a wing has already cut the way short.
    flown_to: Place | None = None
    # The last time something of ours was under way that changes the map, or during which the client talks.
    traveled_ms: int | None = None
    hosted_ms: int | None = None
    # When the client last refused to begin, because of a window that was open already.
    window_ms: int | None = None
    moved_ms: int = 0
    where: tuple[str | None, Cell | None] = (None, None)
    # Finished operations whose outcome has been counted.
    counted: dict[str, None] = field(default_factory=dict)
    epochs: tuple[int, int, int] | None = None
    # The settings with the spare area put in: (made from, area and mode, result).
    view: tuple[LoadedProfile, tuple[object, ...], LoadedProfile] | None = None

    def failed(self, *kinds: ActionKind) -> int:
        return sum(self.failures.get(kind, (0, ""))[0] for kind in kinds)

    def armour_broken(self, frame: Frame) -> bool:
        """Something other than the weapon broke while it was worn. For a weapon the spare one is tried first."""
        return any(
            item.damaged and self.broken.get(item.index) == item.item_id and not item.wear_slots & RIGHT_HAND
            for item in frame.bag
            if item.wear_slots
        )

    # --- learning ------------------------------------------------------------------------------

    def observe(self, context: PlanContext) -> None:
        frame, now = context.frame, context.frame.now_ms
        if self.resting and self.seen_ms is not None:
            self.rested_ms += max(0, now - self.seen_ms)
        self.seen_ms = now
        epochs = (frame.epochs.generation, frame.epochs.session, frame.epochs.map)
        if self.epochs is not None and epochs != self.epochs:
            # Unit keys, dialogs and cells of the other map mean nothing here.
            self.talk = self.arrived = self.missing_ms = None
            self.short = 0
            if epochs[:2] != self.epochs[:2]:
                self.session_ms = now
        self.epochs = epochs
        self._see_place(frame)
        if "bag" not in frame.unread:
            self._see_items(frame)
            self._see_wings(frame)
        self.pace.see(frame, hunting=self.trip is None and self.area_since_ms is not None and not self.resting)
        self.balance.see(frame)
        self.see_tickets((*context.open_tickets, *frame.tickets), now)
        self._see_dialog(frame)
        if "bag" not in frame.unread:
            self.before = Snapshot.of(frame)

    def _see_wings(self, frame: Frame) -> None:
        """Seen live: hit in the moment of the wing, a wizard stayed where he was with all three of them, took it for
        used up, set out on foot and died on the way."""
        held, now = wings_home(frame.bag), frame.now_ms
        if held < self.wings_held:
            self.wing_spent_ms, self.idle_wings = now, 0
        self.wings_held = held
        if self.hop_ms is None or "wing" not in self.tried or now - self.hop_ms < IDLE_WING_MS:
            return
        if held and self.idle_wings < HOP_TRIES and max(self.came_ms, self.wing_spent_ms) <= self.hopped_ms:
            self.tried.discard("wing")
            self.hop_ms, self.idle_wings = None, self.idle_wings + 1

    def _see_place(self, frame: Frame) -> None:
        where = frame.self.map, frame.self.cell
        before, cell = self.where
        if before is not None and cell is not None and where[0] not in (None, before):
            self.left = before, cell, frame.now_ms
            self._learn_exit()
            # Only the first map after it is where it led to. What follows is walked, or an NPC's doing.
            landed = self.came_ms > self.hopped_ms and self.save_seen is not None
            self.came_ms = frame.now_ms
            if self.hop_ms is not None and frame.now_ms - self.hop_ms < HOP_MS and not landed:
                self.save_seen = where[0]
            elif not self.saved_elsewhere:
                # Gone on from there: the next wing is another way home. Seen live: with one in the bag on foot from
                # Hugel, for the trip had begun with a wing.
                self.tried -= {"wing", "skill"}
        if where[0] in (None, before):
            self.around = {unit.key: unit.cell for unit in frame.units} | {i.key: i.cell for i in frame.ground_items}
        if where != self.where:
            self.where, self.moved_ms = where, frame.now_ms
        if (me := frame.self.cell) is not None:
            portals = [unit.cell for unit in frame.units if unit.kind is UnitKind.WARP]
            self.by_exit = any(square_distance(me, portal) <= BY_EXIT_CELLS for portal in portals)
        if frame.self.map is not None and frame.self.cell is not None:
            self.entry.setdefault(frame.self.map, frame.self.cell)

    def _learn_exit(self) -> None:
        """The refused walk and the new map come in either order."""
        if self.left is None or self.strayed_ms is None or abs(self.left[2] - self.strayed_ms) > STRAYED_MS:
            return
        (name, cell, _), goal = self.left, self.strayed_to
        found = self.exits.setdefault(name, set())
        found.add(cell)
        if goal is not None:
            # We were last seen some cells before the portal: it lies between there and where the walk was to end.
            far = square_distance(cell, goal)
            for at in (*range(EXIT_STRIP, min(far, EXIT_REACH) + 1, EXIT_STRIP), *([far] if far <= EXIT_REACH else [])):
                x, y = (a + round((b - a) * at / far) for a, b in zip(cell, goal, strict=True))
                found.add((x, y))
        self.left = self.strayed_ms = self.strayed_to = None

    def _see_items(self, frame: Frame) -> None:
        bags = (frame.bag, frame.cart or (), frame.storage.items if frame.storage else ())
        seen = [(item.item_id, item.unit_weight) for bag in bags for item in bag]
        seen += [(item.item_id, item.unit_weight) for item in frame.ground_items]
        if frame.shop is not None and frame.shop.open:
            seen += [(row.item_id, row.unit_weight) for row in frame.shop.rows]
        self.weights.update({item_id: weight for item_id, weight in seen if weight is not None})
        self.names.update({item.item_id: item.name for bag in bags for item in bag if item.name})
        if frame.storage is not None and frame.storage.open:
            self._see_storage(frame.storage)
        in_use = reduce(or_, (item.wear_slots or 0 for item in frame.bag if item.equipped), 0)
        for item in frame.bag:
            # Things only break while they are worn, so with nothing else in its place it was worn before a restart.
            missing = bool(item.wear_slots) and not (item.wear_slots or 0) & in_use
            if item.wear_slots is None and frame.self.weapon_broken and item.category == "equipment":
                # Where it goes is not known, but a weapon is broken, and this is.
                missing = True
            known = item.equipped or self.worn.get(item.index, (None, 0))[0] == item.item_id
            if item.damaged and (known or missing):
                self.broken[item.index] = item.item_id
            elif item.equipped and self.broken.pop(item.index, None) is not None:
                # That one is back. Anything else that was repaired for the same place was its spare.
                for other in frame.bag:
                    if other.damaged is False and (other.wear_slots or 0) & (item.wear_slots or 0):
                        self.broken.pop(other.index, None)
        # The server takes it off first and then sends the whole bag anew, with the mark that it is broken.
        self.worn = {index: seen for index, seen in self.worn.items() if frame.now_ms - seen[1] < BROKEN_MS}
        self.worn |= {item.index: (item.item_id, frame.now_ms) for item in frame.bag if item.equipped}
        if frame.shop is not None and frame.shop.open:
            for row in frame.shop.rows:
                self.prices.setdefault(row.item_id, row.price)

    def _see_storage(self, store: StorageState) -> None:
        refused = {*self.trip.refused, *self.trip.looks.odd} if self.trip is not None else set()
        self.dusty = sum(item.identified is False and item.item_id not in refused for item in store.items)
        self.wardrobe = tuple(item for item in store.items if item.category == "equipment")
        if store.kind in (None, "personal"):
            self.stored = {}
            for item in store.items:
                self.stored[item.item_id] = self.stored.get(item.item_id, 0) + item.amount
        self.quivers = {}
        for item in store.items:
            if (quiver := QUIVERS.get(item.item_id)) is not None and item.item_id not in refused:
                self.quivers[quiver.ammo] = self.quivers.get(quiver.ammo, 0) + quiver.amount * item.amount

    def _see_dialog(self, frame: Frame) -> None:
        talk, dialog = self.talk, frame.dialog
        if talk is None:
            return
        if dialog is None or not dialog.open:
            if (frame.shop is not None and frame.shop.open) or (frame.storage is not None and frame.storage.open):
                # It led to what we wanted.
                self.talk = None
            return
        if dialog.step != talk.step or not talk.opened:
            talk.step, talk.last_ms = dialog.step, frame.now_ms
        talk.opened = True
        if dialog.text:
            talk.text = dialog.text
            if dialog.kind != "menu":
                talk.said = dialog.text

    def see_tickets(self, tickets: Sequence[Ticket], now: int) -> None:
        """Also while paused, when no frame is planned on."""
        latest = {ticket.operation_id: ticket for ticket in tickets}
        for ticket in sorted(latest.values(), key=lambda t: (t.created_ms, t.operation_id)):
            by_warper = ticket.kind in TALKING and self.talk is not None and self.talk.about == "warper"
            if is_travel(ticket) or by_warper:
                self.traveled_ms = now
            if ticket.kind in HOSTED:
                shut_out = (ticket.reason or "").startswith(WINDOW_OPEN)
                # The first time it may still close by itself. Asking again must not make that wait longer.
                if not shut_out or self.window_ms is None or now - self.window_ms > SAME_WINDOW_MS:
                    self.hosted_ms = now
                self.window_ms = now if shut_out else self.window_ms
            if ticket.kind is ActionKind.CANCEL_NAVIGATION and ticket.operation_id not in self.counted:
                self.broke_off_ms = now
            known = ticket.operation_id in self.counted or ticket.operation_id in self.settled
            if ticket.kind in TRADES and not known:
                check = self.checks.get(ticket.operation_id)
                if check is not None:
                    check.ticket = ticket
                elif self.before is not None:
                    self.checks[ticket.operation_id] = Check(ticket, self.before)
            if not ticket.open and ticket.operation_id not in self.counted:
                self.counted[ticket.operation_id] = None
                self.settled.discard(ticket.operation_id)
                if len(self.counted) > REMEMBERED:
                    del self.counted[next(iter(self.counted))]
                self._count(ticket, now)

    def believe(self) -> None:
        """While paused the player may use or sell what a trade brought, so the bag proves nothing afterwards. What the
        client has confirmed by then is settled."""
        for operation_id, check in list(self.checks.items()):
            if check.ticket.state is TicketState.CONFIRMED:
                del self.checks[operation_id]

    def _count_hop(self, how: str, refused: bool, now: int, asked_ms: int) -> None:
        """Right after another item or a change of map the server refuses the wing, and a moment later it works. The way
        out of a dungeon on foot is no substitute."""
        self.hop_ms = None if refused else now
        self.hopped_ms = asked_ms
        if not refused and self.came_ms > asked_ms:
            # The new map was there before the answer.
            self.save_seen = self.where[0]
        self.hop_refused = self.hop_refused + 1 if refused else 0
        self.hop_again_ms = now + HOP_AGAIN_MS if refused else 0
        if not refused or self.hop_refused >= HOP_TRIES:
            self.tried.add(how)
            self.hop_refused = 0

    def _count(self, ticket: Ticket, now: int) -> None:
        kind, refused = ticket.kind, ticket.state in REFUSED
        if refused:
            self.checks.pop(ticket.operation_id, None)
        elif (check := self.checks.get(ticket.operation_id)) is not None:
            check.answered_ms = now
        if self.talk is not None and kind in TALKING:
            self._count_talk(self.talk, ticket, now)
        if is_hop(ticket):
            self._count_hop("skill" if kind is ActionKind.TELEPORT else "wing", refused, now, ticket.created_ms)
        if refused and kind in WALKING and (ticket.reason or "").startswith("MapChanged"):
            x, y, target = (ticket.args.get(name) for name in ("x", "y", "target"))
            went = (x, y) if isinstance(x, int) and isinstance(y, int) else None
            self.strayed_ms, self.strayed_to = now, went or self.around.get(str(target or ticket.args.get("key")))
            self._learn_exit()
        gave_up = kind is ActionKind.NAVIGATE and refused and now - self.moved_ms >= NAV_STALL_MS
        if kind is ActionKind.NAVIGATE and refused and place_of(ticket) in self.rounds:
            return
        if ticket.state is TicketState.REJECTED and (ticket.reason or "").startswith("ManualInput"):
            # The player was typing: nobody has refused anything.
            return
        if self.trip is not None:
            self.trip.done -= self.trip.looks.learn(ticket, now)
            if kind is ActionKind.STORAGE_TAKE and not refused and ticket.args.get("item_id") in CRAFTS:
                self.trip.done.discard("arrows")
        self.bench.learn(ticket, now)
        self._count_what_is_left_behind(ticket, now)
        if ticket.state is TicketState.REJECTED or gave_up:
            why = explain(ticket.reason) or ("一直沒有前進" if gave_up else "沒有說明")
            if kind is ActionKind.REPAIR and (named := PRICE_NAMED.fullmatch(ticket.reason or "")):
                self.repair_asked = int(named[1])
            if kind is ActionKind.SHOP_BUY and (ticket.reason or "").startswith(OVER_LIMIT):
                self.allowance = _paid(ticket) // 2
            if ticket.reason in NEVER_ARRIVED and self.failures.get(kind, (0, ""))[0] < 2:
                # Lost on the way: nobody has refused anything.
                self.failures[kind] = self.failures.get(kind, (0, ""))[0] + 1, why
            elif kind is ActionKind.SHOP_SELL and self.trip and len(items_of(ticket)) > 1:
                self.trip.batch = len(items_of(ticket)) // 2
            elif kind is ActionKind.SHOP_SELL and self.trip and (ticket.reason or "").startswith("ProtectedItem"):
                self.not_sold(ticket.args["items"][0]["fingerprint"])
                self.trip.batch = None
            elif kind in (ActionKind.STORAGE_PUT, ActionKind.STORAGE_TAKE, ActionKind.SHOP_SELL) and self.trip:
                # That thing cannot go there; the others still can.
                for item_id in items_of(ticket):
                    self.trip.refused[item_id] = why
            else:
                self.failures[kind] = self.failures.get(kind, (0, ""))[0] + 1, why
        elif not refused:
            self.failures.pop(kind, None)
            if kind in (ActionKind.SHOP_BUY, ActionKind.SHOP_SELL) and self.trip is not None:
                self.trip.visits = 0
            if kind is ActionKind.SHOP_SELL:
                self.traded.update(items_of(ticket))
            if kind is ActionKind.SHOP_BUY and self.trip is not None:
                self.trip.bought.update(items_of(ticket))
                if self.trip.offer is not None and self.trip.offer.item_id in items_of(ticket):
                    self.traded.add(self.trip.offer.item_id)
                    self.trip.offer, self.trip.fittings = None, 0
                    self.trip.outfits += 1
            if kind is ActionKind.SHOP_BUY and self.allowance is not None:
                self.allowance = max(0, self.allowance - _paid(ticket))
            if kind is ActionKind.NAVIGATE:
                self.arrived = place_of(ticket)

    def _count_what_is_left_behind(self, ticket: Ticket, now: int) -> None:
        """For behavior.job_quest.leave: into the bank, and off the mount."""
        kind, zeny = ticket.kind, ticket.args.get("zeny")
        done = ticket.state in (TicketState.CONFIRMED, TicketState.NO_OP)
        if kind is ActionKind.DISMOUNT and done and ticket.args.get("all"):
            self.unburdened_ms = now
        elif kind is ActionKind.BANK_DEPOSIT and done and isinstance(zeny, int):
            self.banked += zeny
        elif kind is ActionKind.BANK_WITHDRAW and done and isinstance(zeny, int):
            self.banked = max(0, self.banked - zeny)

    def not_sold(self, fingerprint: str) -> None:
        self.unsold.add(fingerprint)
        if self.trip is None:
            return
        if self.trip.stored:
            self.trip.leftover.add(fingerprint)
        else:
            self.trip.done.discard("storage")

    def _count_talk(self, talk: Talk, ticket: Ticket, now: int) -> None:
        if ticket.kind is ActionKind.DIALOG_TALK:
            if ticket.args.get("target") != talk.npc:
                return
            talk.tries += 1
            if talk.about.startswith("quest:") and ticket.state is not TicketState.REJECTED:
                self.handed_in.add(int(talk.about.removeprefix("quest:")))
        if ticket.state in REFUSED:
            return
        talk.last_ms = now
        if ticket.kind is not ActionKind.DIALOG_TALK:
            talk.turns += 1
            step = ticket.args.get("step")
            talk.answered = step if isinstance(step, int) else talk.answered
        if ticket.kind is ActionKind.DIALOG_CHOOSE:
            talk.menus += 1

    # --- forgetting ----------------------------------------------------------------------------

    def reset(self, reason: str) -> None:
        """Errands that are finished stay finished; what was half done is looked at again."""
        self.talk = self.seen_ms = self.arrived = self.missing_ms = self.hop_ms = None
        self.resting, self.failures, self.tried, self.prices = False, {}, set(), {}
        self.unmended, self.heavy_left, self.searched_ms = {}, None, 0
        self.allowance = self.next_plan_ms = self.towards = None
        self.bench = Bench()
        if reason == "stop":
            # The player may move things by hand now.
            self.stored = {}
            self.trip = self.last_trip = self.job = None
            self.saved_elsewhere = self.save_asked = False
            self.save_seen = None
            self.far, self.flown_to = False, None
            self.area, self.area_since_ms, self.rested_ms = -1, None, 0
            self.closed, self.handed_in, self.entry = set(), set(), {}
        elif reason == "profile":
            self.area, self.area_since_ms, self.no_warper_ms = -1, None, 0
            self.closed, self.view, self.job = set(), None, None
        if self.trip is not None:
            self.trip.refused, self.trip.notes, self.trip.visits = {}, [], 0
            self.trip.trading, self.trip.offered, self.trip.offer = None, set(), None
            self.trip.looks.again()
            if reason == "profile":
                # The next map has been chosen: what was put away and sold for this trip is done. Only the shops are
                # asked again, for what that map needs.
                self.trip.done &= PUT_AWAY
                self.trip.done |= {"storage", "fetch"} if self.trip.stored else set()


def _paid(ticket: Ticket) -> int:
    total = ticket.args.get("max_total")
    return total if isinstance(total, int) else 0


def items_of(ticket: Ticket) -> list[int]:
    rows = ticket.args.get("items")
    found = [row.get("item_id") for row in rows] if isinstance(rows, list | tuple) else [ticket.args.get("item_id")]
    return [item_id for item_id in found if isinstance(item_id, int)]


def is_hop(ticket: Ticket) -> bool:
    """To the save point."""
    if ticket.kind is ActionKind.USE_ITEM:
        return ticket.args.get("item_id") in WINGS_HOME
    return ticket.kind is ActionKind.TELEPORT and ticket.args.get("choice") == "save"


def is_travel(ticket: Ticket) -> bool:
    return ticket.kind is ActionKind.NAVIGATE or is_hop(ticket)


def expects(code: str, context: PlanContext, town: TownMemory) -> bool:
    """A change of map that we asked for, or that the client says was meant (266 §14)."""
    if code != "map_changed":
        return False
    frame = context.frame
    if any(e.type == events.MAP_CHANGED and e.data.get("expected") is True for e in frame.events):
        return True
    if any(is_travel(t) and t.state not in REFUSED for t in (*context.open_tickets, *frame.tickets)):
        return True
    if town.traveled_ms is not None and frame.now_ms - town.traveled_ms <= LOADED_MS:
        return True
    # Into a portal on a walk of ours: back to the hunting ground, if we know which that is.
    walks = any(
        t.kind in WALKING and (t.state not in REFUSED or (t.reason or "").startswith("MapChanged"))
        for t in (*context.open_tickets, *frame.tickets)
    )
    return walks and town.by_exit and context.profile.settings.config.lock_map.map is not None
