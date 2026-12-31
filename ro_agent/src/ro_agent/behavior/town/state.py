"""What is remembered about trips. Fed by the contexts only, like the rest of the planner's memory."""

from __future__ import annotations

import re
from collections.abc import Iterable, Mapping, Sequence, Set
from dataclasses import dataclass, field
from functools import reduce
from operator import or_
from typing import TYPE_CHECKING

from ro_agent.behavior.rests import Rests
from ro_agent.behavior.town.anvil import CARDS, REFINE, Anvil
from ro_agent.behavior.town.balance import Balance
from ro_agent.behavior.town.bank import Bank
from ro_agent.behavior.town.bench import Bench
from ro_agent.behavior.town.looks import Looks
from ro_agent.behavior.town.pace import Pace
from ro_agent.behavior.town.places import Place
from ro_agent.behavior.until import Mark, forget, until
from ro_agent.config.job_quests import is_gathering
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine import events
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.reasons import GAME_GONE, explain
from ro_agent.engine.ticket_book import lock_group
from ro_agent.engine.types import (
    ActionKind,
    BagItem,
    Cell,
    Frame,
    ShopState,
    StorageState,
    Ticket,
    TicketState,
    UnitKind,
)
from ro_agent.rules.arrow_table import CRAFTS
from ro_agent.rules.bag import BUTTERFLY_WING, FREE_BUTTERFLY_WING
from ro_agent.rules.brewing import HERBS, TOOLS
from ro_agent.rules.geometry import square_distance
from ro_agent.rules.quiver_table import QUIVERS
from ro_agent.rules.ways_out import Exit

if TYPE_CHECKING:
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
    ActionKind.REFINE_DO,
    ActionKind.BARTER_BUY,
    ActionKind.CARD_INSERT,
)
TALKING = (
    ActionKind.DIALOG_TALK,
    ActionKind.DIALOG_NEXT,
    ActionKind.DIALOG_CLOSE,
    ActionKind.DIALOG_CHOOSE,
    ActionKind.DIALOG_NUMBER,
    ActionKind.DIALOG_TEXT,
)
WINDOWS = (ActionKind.SHOP_OPEN, ActionKind.SHOP_CLOSE, ActionKind.STORAGE_CLOSE, ActionKind.REFINE_CLOSE)
#: The client itself talks to NPCs while one of these goes on.
HOSTED = (ActionKind.NAVIGATE, ActionKind.REPAIR, ActionKind.TELEPORT)

#: The client did not even begin: somebody else's window was open already.
WINDOW_OPEN = "Busy"
#: Refusals no further apart than this are about the same window.
SAME_WINDOW_MS = 10_000

# The errands that take off what we wear (refine.py, cards.py).
SMITHS = (REFINE, CARDS)

TELEPORT_SKILL = 26
# The free one first.
WINGS_HOME = (FREE_BUTTERFLY_WING, BUTTERFLY_WING)
# What the client says of an operation whose answer was lost, when it finds that nothing happened.
NEVER_ARRIVED = frozenset({"NoEffect", "NoEvidence"})
# So often in a row, and the storage is left as it is until the next trip: each time takes a quarter of a minute.
SILENT = 4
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
# Walking up and down within so many cells for so long is no way forward either. Seen live: a ranger paced before a door
# that opens only to whoever talks to it, and every step set the time above back to nothing.
PACING, PACING_MS = 5, 120_000
# A walk that ended on another map: its answer and the new map are at most this far apart.
STRAYED_MS = 3_000
# A portal in sight this near may have taken us: a wide one reaches 11 cells to each side of what is seen of it
# (moc_fild02), and the last step before it is not always told.
BY_EXIT_CELLS = 15
# So far on from the last cell we were seen on the portal is looked for, and in such steps.
EXIT_REACH, EXIT_STRIP = 12, 3
WALKING = (ActionKind.MOVE_TO, ActionKind.ATTACK, ActionKind.PICK_UP)
REMEMBERED = 500


def kind_of(errand: str) -> str:
    """What "shop:1" and "quest:7" begin with. The names of all of them are in errands.ERRANDS."""
    return errand.partition(":")[0]


def number_of(errand: str) -> int:
    """Which one of its kind: 1 of "shop:1", the second of the other shops."""
    return int(errand.partition(":")[2])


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
    zeny: int | None = None
    # What else we have. None: not to be seen, which is not the same as empty.
    cart: tuple[BagItem, ...] | None = None
    stored: tuple[BagItem, ...] | None = None
    # The counter we stood at: the order for a sale names no price, and one for a barter not what is given for it.
    shop: ShopState | None = None

    @classmethod
    def of(cls, frame: Frame) -> Snapshot:
        bag: dict[int, int] = {}
        for item in frame.bag:
            bag[item.item_id] = bag.get(item.item_id, 0) + item.amount
        store, shop = frame.storage, frame.shop
        ours = store is not None and store.open and store.kind in (None, "personal") and "storage" not in frame.unread
        return cls(
            bag,
            damaged(frame),
            frame.self.zeny,
            frame.cart,
            store.items if store is not None and ours else None,
            shop if shop is not None and shop.open else None,
        )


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
    # Tickets whose answer got lost: the page showed that it went on, or that it did not.
    heard: set[str] = field(default_factory=set)
    unheard: set[str] = field(default_factory=set)
    # What the NPC said last, for people; and the same without the pages that only show a menu.
    text: str = ""
    said: str = ""
    # The last menu we chose from: menus answered before it, its options, our choice.
    asked: tuple[int, tuple[str, ...], int] | None = None
    # The NPC will not do it: what to tell the player once the talk is closed.
    refusal: str | None = None


@dataclass(slots=True)
class Visit:
    """To the old pharmacist (behavior.town.pharmacist)."""

    # Blue potions in the bag before: those are not from him.
    had: int
    # Not yet home again.
    away: bool = True
    made: int = 0


@dataclass(slots=True)
class Trip:
    code: str = field(metadata=until("trip"))
    reason: str = field(metadata=until("trip"))
    since_ms: int = field(metadata=until("trip"))
    # Where it began. Only gone back to when the settings name no hunting ground.
    home: Place | None = field(default=None, metadata=until("trip"))
    # Still in the field, finishing the fight.
    leaving: bool = field(default=True, metadata=until("trip"))
    # Go at once, whoever is hitting us.
    urgent: bool = field(default=False, metadata=until("trip"))
    # End the run with this once everything is done.
    final: str | None = field(default=None, metadata=until("trip"))
    # Stay for the break.
    rest: bool = field(default=False, metadata=until("trip"))
    # Only a look into the storage. A quest that buys names its shop in the settings, and that may be a world away.
    no_shop: bool = field(default=False, metadata=until("trip"))
    # To the academy to register, or only to the helper near it (lessons).
    registers: bool = field(default=True, metadata=until("trip"))
    # Errands finished.
    done: set[str] = field(default_factory=set, metadata=until("itself"))
    # The errand going on; "back" once all are finished.
    now: str | None = field(default=None, metadata=until("trip"))
    # Items that were refused, by what was asked for, with the reason. Kept apart: that a bow of +5 finds no place in
    # the storage is no reason not to sell the plain ones of the same kind.
    refused: dict[ActionKind, dict[int, str]] = field(default_factory=dict, metadata=until("pause"))
    # How often in a row the storage took nothing in and gave nothing out, and did not say why.
    silent: int = field(default=0, metadata=until("pause"))
    # Better gear that was taken out of the storage. Once a trip: if it is put back, it does not come out again.
    fetched: set[int] = field(default_factory=set, metadata=until("trip"))
    # And what was taken out of it to be sold.
    cleared: set[int] = field(default_factory=set, metadata=until("trip"))
    # A sale of several things was refused, and nobody said for which of them: half as many each time, till it is found.
    batch: int | None = field(default=None, metadata=until("trip"))
    # How often the cart was emptied into the bag for the sale, and how often it was filled with potions.
    loads: int = field(default=0, metadata=until("trip"))
    fills: int = field(default=0, metadata=until("trip"))
    # How often each kind of potion went from the bag into it.
    pushed: dict[int, int] = field(default_factory=dict, metadata=until("trip"))
    # How often a shop was opened and nothing came of it.
    visits: int = field(default=0, metadata=until("pause"))
    # The errand whose shop is open, and what the shops of this trip sell.
    trading: str | None = field(default=None, metadata=until("pause"))
    offered: set[int] = field(default_factory=set, metadata=until("pause"))
    # What each shop, by its place, could not give us in full: too little money, or no room.
    passed: dict[str, set[int]] = field(default_factory=dict, metadata=until("trip"))
    # Began with less money than items.sell_others_below_zeny; None: not looked at yet.
    short: bool | None = field(default=None, metadata=until("trip"))
    # Without a wing home and the money for one.
    poor: bool = field(default=False, metadata=until("trip"))
    # Item ids that were bought on this trip.
    bought: set[int] = field(default_factory=set, metadata=until("trip"))
    # HP potions to set out with, once the shop has told what there is to spend (potions.pick).
    potions: dict[int, int] | None = field(default=None, metadata=until("trip"))
    # Of these there were enough before, on this trip. What is drunk of them in town is made up for at the end of it
    # (trip._drink_up), and no reason to turn round for.
    had: set[int] = field(default_factory=set, metadata=until("trip"))
    # Since when we stand in town and drink, and how often what was drunk there has been bought again.
    drink_ms: int | None = field(default=None, metadata=until("trip"))
    refills: int = field(default=0, metadata=until("trip"))
    # Errands that came to nothing and were begun again.
    again: set[str] = field(default_factory=set, metadata=until("trip"))
    # Where to hunt next has been asked (behavior.routes.next_ground), and as what we asked. Once on each trip.
    decided: bool = field(default=False, metadata=until("trip"))
    decided_as: int | None = field(default=None, metadata=until("trip"))
    # And once before that, on coming to town.
    asked: bool = field(default=False, metadata=until("trip"))
    # The job has changed on this trip, so it is asked again, whatever the trip was begun for.
    new_job: bool = field(default=False, metadata=until("trip"))
    # What the map that we came from has for sale; the settings of the next one do not name it.
    sells: frozenset[int] = field(default=frozenset(), metadata=until("trip"))
    # Some place could not be reached.
    lost: bool = field(default=False, metadata=until("trip"))
    # Unidentified things that are made out on this trip.
    looks: Looks = field(default_factory=Looks, metadata=until("itself"))
    # Of these a part has been sold for want of any money (goods.stranded).
    pawned: set[int] = field(default_factory=set, metadata=until("trip"))
    # The storage has been open. After that no shop would have these: they weigh little and go there the next time.
    stored: bool = field(default=False, metadata=until("trip"))
    leftover: set[str] = field(default_factory=set, metadata=until("trip"))
    # Gear that is being bought (behavior.town.outfitting), how much of it was, and how often such a shop was opened.
    offer: Offer | None = field(default=None, metadata=until("pause"))
    outfits: int = field(default=0, metadata=until("trip"))
    # We stand before the dealer of a quest, maybe at the end of the world: the storage has been looked into before, and
    # nothing takes us back there. Seen live: three things made out on the coast of Comodo, one of them for the storage,
    # and an archer went to Prontera and back before the boots were bought.
    only_buys: bool = field(default=False, metadata=until("trip"))
    # The arrows that we are fetching from far away (behavior.town.far_arrows): their item id, until we are home again.
    shafts: int = field(default=0, metadata=until("trip"))
    # Potions that were tried on this trip, and what it is short of to make more: that is bought far away
    # (behavior.town.brewing). None: nothing, or we are home again.
    brewed: int = field(default=0, metadata=until("trip"))
    back_for_herbs: int = field(default=0, metadata=until("trip"))
    tools: dict[int, int] | None = field(default=None, metadata=until("trip"))
    fittings: int = field(default=0, metadata=until("trip"))
    # At the old pharmacist of Alberta with blue herbs (behavior.town.pharmacist). Once a trip.
    visit: Visit | None = field(default=None, metadata=until("trip"))
    # Ore, cards and herbs that this trip has a use for, by item id: they come out of the storage and are not put in
    # there.
    # None: nobody has asked yet.
    for_the_smith: dict[int, int] | None = field(default=None, metadata=until("trip"))
    # Asked with the storage open.
    smith_asked: bool = field(default=False, metadata=until("trip"))
    # What could not be had, for the last check.
    notes: list[str] = field(default_factory=list, metadata=until("pause"))

    def note(self, text: str) -> None:
        if text not in self.notes:
            self.notes.append(text)

    def shop_again(self, *others: str) -> None:
        """To all the shops once more, and what is to be bought there is reckoned out anew."""
        self.done = {name for name in self.done if kind_of(name) not in ("shop", *others)}
        self.potions, self.bought, self.had = None, set(), set()

    def refuse(self, kind: ActionKind, item_id: int, why: str) -> None:
        self.refused.setdefault(kind, {})[item_id] = why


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
    # Wings used to come down where that somebody can be walked to.
    flights: int = 0
    # The monster beside us and since when; and those that do nothing to us.
    beside: tuple[str, int] | None = None
    mild: set[str] = field(default_factory=set)


@dataclass(slots=True)
class TownMemory:
    trip: Trip | None = field(default=None, metadata=until("trip", "stop"))
    job: JobChanging | None = field(default=None, metadata=until("settings", "stop"))
    # A novice has been sent to the academy in this run (town.academy).
    academy: bool = field(default=False, metadata=until("character"))
    # The talks a novice had with the shop helper of Izlude, and whether nothing more is to be had from her (lessons).
    lessons: int = field(default=0, metadata=until("character"))
    lessons_over: bool = field(default=False, metadata=until("character"))
    # Since when a novice could change the job, and has waited for the wing (goods.guild_is_far).
    ripe_ms: int | None = field(default=None, metadata=until("character"))
    # At least half of its price is there, in money and loot (why_go.brings_money).
    wing_near: bool = field(default=False, metadata=until("character"))
    # No way home that is free, no wing and too little money for the Kafra: it is earned right there (behavior/routes).
    stranded: bool = field(default=False, metadata=until("character"))
    # The map whose dealer had no wing for us, and when (behavior/town/wing_shops).
    no_wing_shop: tuple[str, int] | None = field(default=None, metadata=until("character"))
    # When we spoke to one who has, on this map.
    wing_deal_ms: int | None = field(default=None, metadata=until("character"))
    voyage: Voyage = field(default_factory=Voyage, metadata=until("character"))
    # Without a wing where only a wing leads home, and until when nothing helps against that.
    way_out: WayOut | None = field(default=None, metadata=until("character"))
    way_out_again_ms: int = field(default=0, metadata=until("character"))
    # Until when the guild from where only a wing leads home waits for one that could not be bought.
    wing_again_ms: int | None = field(default=None, metadata=until("character"))
    # When the plan of goal.then was asked for.
    next_plan_ms: int | None = field(default=None, metadata=until("pause"))
    talk: Talk | None = field(default=None, metadata=until("pause"))
    # Trades that do not show yet, by operation id. They outlive a pause, a stop and a new login.
    checks: dict[str, Check] = field(default_factory=dict, metadata=until("character"))
    # Trades that the bag has shown while their tickets are still open.
    settled: set[str] = field(default_factory=set, metadata=until("itself"))
    # The frame planned on last, before what was then sent had any effect.
    before: Snapshot | None = field(default=None, metadata=until("frame"))
    # The same just before each order that is still open and holds a lock (behavior/orphans.py). None: nobody looked,
    # and what is seen later tells of a time after it.
    had: dict[str, Snapshot | None] = field(default_factory=dict, metadata=until("itself"))
    # Of those the ones that nobody will answer for and that the character does not explain; and the tickets of those
    # that are open now. Only what they may have paid for is not asked for again (behavior/orphans.py).
    doubts: set[str] = field(default_factory=set, metadata=until("itself"))
    doubted: tuple[Ticket, ...] = field(default=(), metadata=until("frame"))
    # Lately seen: weight of one, and the first price asked for it.
    weights: dict[int, int] = field(default_factory=dict, metadata=until("character"))
    prices: dict[int, int] = field(default_factory=dict, metadata=until("pause", "trip"))
    names: dict[int, str] = field(default_factory=dict, metadata=until("character"))
    # Fingerprints of what no shop takes: it goes into the storage instead.
    unsold: set[str] = field(default_factory=set, metadata=until("stop"))
    # Of behavior.job_quest.leave: when falcon and cart were left, and the Zeny in the bank until the quest is done.
    unburdened_ms: int | None = field(default=None, metadata=until("character"))
    bank: Bank = field(default_factory=Bank, metadata=until("itself"))
    # In the storage when it was last open: unidentified things, and the ammunition in quivers.
    dusty: int = field(default=0, metadata=until("stop"))
    quivers: dict[int, int] = field(default_factory=dict, metadata=until("stop"))
    # How making arrows or potions went (behavior/town/fletching.py, brewing.py): nobody can do both.
    bench: Bench = field(default_factory=Bench, metadata=until("pause"))
    # The gear that lay there then; None: not seen yet.
    wardrobe: tuple[BagItem, ...] | None = field(default=None, metadata=until("stop"))
    # At the smith's (refine, cards).
    anvil: Anvil = field(default_factory=Anvil, metadata=until("parts"))
    # Off to a shop of another town (outfitting).
    abroad: bool = field(default=False, metadata=until("character"))
    # Where nobody stood who sells gear, and until when nobody goes there again.
    shut: Rests[str] = field(default_factory=Rests, metadata=until("character"))
    # What a quest had us take off and store (job_quest.bare): item id, refinement and cards. It comes back out and on.
    undressed: list[tuple[int, int, tuple[int, ...]]] = field(default_factory=list, metadata=until("character"))
    # Item id to how often it was asked to go on again since then.
    redressed: dict[int, int] = field(default_factory=dict, metadata=until("character"))
    # Bought as gear or sold in this run: not bought (again).
    traded: set[int] = field(default_factory=set, metadata=until("stop"))
    # Shops that have no magnifiers.
    no_glasses: set[str] = field(default_factory=set, metadata=until("character"))
    # When this login began, as far as we have seen it.
    session_ms: int = field(default=0, metadata=until("itself"))
    # Orders that went down with the game, once a character has been seen in the new one.
    gone: set[str] = field(default_factory=set, metadata=until("itself"))
    # Refusals in a row, with the last reason.
    failures: dict[ActionKind, tuple[int, str]] = field(default_factory=dict, metadata=until("pause", "trip"))
    # What the repairman wants, when that was more than we allowed.
    repair_asked: int = field(default=0, metadata=until("trip"))
    # What the client may still let us pay in shops on this trip: half of what it refused, less what was then bought.
    allowance: int | None = field(default=None, metadata=until("pause", "trip"))
    # What the game would let us pay at once, when last told.
    pay_seen: int | None = field(default=None, metadata=until("frame"))
    # When we last walked with a fare set aside, and what one payment and all might take before (setbacks.steady_limit).
    fare_ms: int | None = field(default=None, metadata=until("character"))
    pay_before: tuple[int, int] = field(default=(0, 0), metadata=until("character"))
    # The purse and the limit when last seen, and since when a sale is not in the limit yet (setbacks.steady_limit).
    purse: tuple[int, int] | None = field(default=None, metadata=until("frame"))
    earned_ms: int | None = field(default=None, metadata=until("character"))
    # A trade without a result keeps us from trading (ledger.unsettled).
    unsettled: bool = field(default=False, metadata=until("character"))
    # Ways home used up: "skill", "wing"; and when the last one was answered.
    tried: set[str] = field(default_factory=set, metadata=until("pause", "trip"))
    hop_ms: int | None = field(default=None, metadata=until("pause", "trip"))
    # How often in a row the way home by wing or skill was refused, and when it may be tried again.
    hop_refused: int = field(default=0, metadata=until("character"))
    hop_again_ms: int = field(default=0, metadata=until("character"))
    # Wings home in the bag, when there was last one less, and how often one did nothing.
    wings_held: int = field(default=0, metadata=until("frame"))
    wing_spent_ms: int = field(default=0, metadata=until("character"))
    idle_wings: int = field(default=0, metadata=until("character"))
    # Where the last navigation ended.
    arrived: Place | None = field(default=None, metadata=until("pause", "trip"))
    # And the cell we stood on then.
    ended: Cell | None = field(default=None, metadata=until("pause", "trip"))
    # How often on this map we have walked its last steps ourselves.
    short: int = field(default=0, metadata=until("itself"))
    # Since when the NPC we came for has not been in sight.
    missing_ms: int | None = field(default=None, metadata=until("pause"))
    # Who has not answered though somebody else stands on his cell.
    mute: set[str] = field(default_factory=set, metadata=until("pause"))
    # Place in fallback_areas; -1: the main hunting ground.
    area: int = field(default=-1, metadata=until("settings", "stop"))
    area_since_ms: int | None = field(default=None, metadata=until("settings", "stop"))
    # Areas that could not be reached.
    closed: set[int] = field(default_factory=set, metadata=until("settings", "stop"))
    # Where we came in on each map, for a hunting ground without coordinates.
    entry: dict[str, Cell] = field(default_factory=dict, metadata=until("stop"))
    # Where we left a map without meaning to: a portal is wider than what is seen of it, and is learned this way.
    exits: dict[str, set[Cell]] = field(default_factory=dict, metadata=until("character"))
    # Points of the round the client was asked to find the way to (movement.patrol): no journey of a trip.
    rounds: set[Place] = field(default_factory=set, metadata=until("character"))
    # A portal was near when we were last seen on ``where``.
    by_exit: bool = field(default=False, metadata=until("frame"))
    left: tuple[str, Cell, int] | None = field(default=None, metadata=until("character"))
    strayed_ms: int | None = field(default=None, metadata=until("character"))
    # Where that walk was to end, and what stood where in the last frame of the map we left.
    strayed_to: Cell | None = field(default=None, metadata=until("character"))
    around: dict[str, Cell] = field(default_factory=dict, metadata=until("frame"))
    # Time spent in breaks does not count as time hunted.
    resting: bool = field(default=False, metadata=until("pause"))
    rested_ms: int = field(default=0, metadata=until("stop"))
    seen_ms: int | None = field(default=None, metadata=until("pause"))
    # What the gear for the trial of a quest costs that is still missing, what we want to have before we go in, and when
    # to look again (job_quest.readiness).
    trial_gear: int = field(default=0, metadata=until("character"))
    trial_zeny: int = field(default=0, metadata=until("character"))
    trial_ms: int = field(default=0, metadata=until("character"))
    # When the last trip ended and why it was made.
    last_trip: tuple[int, str] | None = field(default=None, metadata=until("stop"))
    # The save point turned out to be on another map than the settings say.
    saved_elsewhere: bool = field(default=False, metadata=until("stop"))
    # The free warper was asked for the other end of the city we stand before, and did not take us there (across).
    not_into_the_city: bool = field(default=False, metadata=until("character"))
    # On which map and to where we last used fly wings to get on, and how many (fly_on).
    flying_on: tuple[str, Place] | None = field(default=None, metadata=until("character"))
    flights: int = field(default=0, metadata=until("character"))
    # From where the last of them went: map, cell, how far it was to go then, and when.
    flown_from: tuple[str, Cell, int, int] | None = field(default=None, metadata=until("character"))
    # An errand of this trip leads to a far town (steeds): one wing more than the settings say, for the way back.
    far_errand: bool = field(default=False, metadata=until("character"))
    # The Kafra was asked to change that and has answered. Once in a run is enough, whatever she said.
    save_asked: bool = field(default=False, metadata=until("stop"))
    # By errand (pushcart, steed): until then nobody is asked for one, for the last one had none for us.
    unrented: Rests[str] = field(default_factory=Rests, metadata=until("character"))
    # The map that the wing or the skill last brought us to: from there it is of no use.
    save_seen: str | None = field(default=None, metadata=until("stop"))
    # When a journey was last broken off: the steps already asked for are still walked.
    broke_off_ms: int | None = field(default=None, metadata=until("character"))
    # When we came to this map, and when the last way home by wing or skill was asked for.
    came_ms: int = field(default=0, metadata=until("itself"))
    hopped_ms: int = field(default=0, metadata=until("character"))
    # What a trip did not mend, by its code: how many trips in a row, and until when no other is made for it.
    unmended: Rests[str] = field(default_factory=Rests, metadata=until("pause"))
    # What we weighed after a trip that could not make us lighter.
    heavy_left: int | None = field(default=None, metadata=until("pause"))
    # What shops pay for all that was left lying since the last trip because the bag was nearly full.
    passed_up: int = field(default=0, metadata=until("trip"))
    # Until when the storage is known to have nothing that helps without money (goods.stranded). It takes its fee.
    searched_ms: int = field(default=0, metadata=until("pause"))
    # HP potions we set out with last.
    potions: dict[int, int] | None = field(default=None, metadata=until("character"))
    # What a minute of hunting uses up and brings.
    pace: Pace = field(default_factory=Pace, metadata=until("character"))
    # By item: what our own storage had when it was last open in this run (behavior/town/stock).
    stored: dict[int, int] = field(default_factory=dict, metadata=until("stop"))
    # How far the money and the things to be owned are, for people.
    towards: str | None = field(default=None, metadata=until("pause"))
    # Whether it pays where we hunt. While that is for a quest: what is known of the ground of the step in use.
    balance: Balance = field(default_factory=Balance, metadata=until("character"))
    ground_balance: Balance | None = field(default=None, metadata=until("character"))
    # Quests an NPC was asked about. Never asked again: the reward may have been given.
    handed_in: set[int] = field(default_factory=set, metadata=until("stop"))
    # Bag index to item id: worn lately, with the time it was last seen on us; and worn when it broke. The latter is
    # put on again after the repair.
    worn: dict[int, tuple[int, int]] = field(default_factory=dict, metadata=until("character"))
    broken: dict[int, int] = field(default_factory=dict, metadata=until("character"))
    # Until when the free warper is left out: he was not there, or did nothing for us.
    no_warper_ms: int = field(default=0, metadata=until("settings"))
    # At the gate of a map that the warper does not go to (gates.py): since when, how often we have asked, and which of
    # those is next who are to be talked to for it.
    gate_ms: int | None = field(default=None, metadata=until("character"))
    gate_talks: int = field(default=0, metadata=until("character"))
    gate_stop: int = field(default=0, metadata=until("character"))
    # Since when we have fought on the way and nothing has fallen (behavior.stand).
    stand_ms: int | None = field(default=None, metadata=until("character"))
    # The warper has brought us to a guild far away: the way back on foot may be more than a beginner survives.
    far: bool = field(default=False, metadata=until("stop"))
    # Where a wing has already cut the way short.
    flown_to: Place | None = field(default=None, metadata=until("stop"))
    # The last time something of ours was under way that changes the map, or during which the client talks.
    traveled_ms: int | None = field(default=None, metadata=until("character"))
    hosted_ms: int | None = field(default=None, metadata=until("character"))
    # When the client last refused to begin, because of a window that was open already.
    window_ms: int | None = field(default=None, metadata=until("character"))
    # The windows that are open for the game only, and the requests to close one that nobody answered (town.windows).
    left_open: set[str] = field(default_factory=set, metadata=until("character"))
    unanswered: dict[str, set[str]] = field(default_factory=dict, metadata=until("character"))
    moved_ms: int = field(default=0, metadata=until("character"))
    # Where we have been since, but for a few cells.
    about: tuple[str | None, Cell | None] = field(default=(None, None), metadata=until("character"))
    about_ms: int = field(default=0, metadata=until("character"))
    where: tuple[str | None, Cell | None] = field(default=(None, None), metadata=until("frame"))
    # Finished operations whose outcome has been counted.
    counted: dict[str, None] = field(default_factory=dict, metadata=until("character"))
    epochs: tuple[int, int, int] | None = field(default=None, metadata=until("character"))
    # The settings with the spare area put in: (made from, area and mode, result).
    view: tuple[LoadedProfile, tuple[object, ...], LoadedProfile] | None = field(
        default=None, metadata=until("settings")
    )

    @property
    def undressing(self) -> bool:
        """Something is off to be refined or to get a card, and the errand puts it on again itself."""
        return self.trip is not None and self.trip.now in SMITHS and bool(self.anvil.off)

    def failed(self, *kinds: ActionKind) -> int:
        return sum(self.failures.get(kind, (0, ""))[0] for kind in kinds)

    def refused(self, kind: ActionKind) -> Mapping[int, str]:
        """On this trip, by item id: why the storage or the shop would not."""
        return self.trip.refused.get(kind, {}) if self.trip is not None else {}

    def armour_broken(self, frame: Frame) -> bool:
        """Something other than the weapon broke while it was worn. For a weapon the spare one is tried first."""
        return any(
            item.damaged and self.broken.get(item.index) == item.item_id and not item.fits_in & RIGHT_HAND
            for item in frame.bag
            if item.fits_in
        )

    # --- learning ------------------------------------------------------------------------------

    def observe(self, context: PlanContext, *, on_quest: bool = False) -> None:
        """``on_quest``: one leads us, and we are not at the hunt for it."""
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
        gone = {ticket.operation_id for ticket in context.open_tickets if ticket.reason == GAME_GONE}
        if gone - self.gone:
            # The epochs say nothing of it: each game that is started counts its first login the same.
            self.session_ms = now
        self.gone = gone
        self._see_place(frame)
        if "bag" not in frame.unread:
            self.anvil.see(frame.bag, self.undressed, self.redressed)
            self._see_items(frame)
            self._see_wings(frame)
        self.pace.see(frame, hunting=self.trip is None and self.area_since_ms is not None and not self.resting)
        self._see_balance(context, on_quest or self.job is not None)
        self.see_tickets((*context.open_tickets, *frame.tickets), now)
        self._see_dialog(frame)
        if "bag" not in frame.unread:
            self.before = Snapshot.of(frame)

    def _see_balance(self, context: PlanContext, on_errand: bool) -> None:
        """What a quest costs says nothing about the ground of the step in use, which would be left for it."""
        gathers = is_gathering(context.profile.name)
        if gathers and self.ground_balance is None:
            self.ground_balance, self.balance = self.balance, Balance()
        elif not gathers and self.ground_balance is not None:
            self.balance, self.ground_balance = self.ground_balance, None
            self.balance.last = None
        if on_errand:
            self.balance.last = None
        else:
            self.balance.see(context.frame)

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
            # The dealer in wings has been left. Seen live: 19 seconds after the wing from Payon each window of the
            # shop in Prontera was closed as his, six times, and a new novice went out without a potion.
            self.wing_deal_ms = None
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
            seen, spot = self.about
            if seen != where[0] or spot is None or where[1] is None or square_distance(spot, where[1]) > PACING:
                self.about, self.about_ms = where, frame.now_ms
        if (me := frame.self.cell) is not None:
            portals = [unit.cell for unit in frame.units if unit.kind is UnitKind.WARP]
            self.by_exit = any(square_distance(me, portal) <= BY_EXIT_CELLS for portal in portals)
        if frame.self.map is not None and frame.self.cell is not None:
            self.entry.setdefault(frame.self.map, frame.self.cell)

    def stands(self, now: int, for_ms: int) -> bool:
        """No way forward for long, of the ``for_ms`` that we have been at it."""
        return min(now - self.moved_ms, for_ms) >= NAV_STALL_MS or min(now - self.about_ms, for_ms) >= PACING_MS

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
        in_use = reduce(or_, (item.fits_in or 0 for item in frame.bag if item.equipped), 0)
        for item in frame.bag:
            # Things only break while they are worn, so with nothing else in its place it was worn before a restart.
            missing = bool(item.fits_in) and not (item.fits_in or 0) & in_use
            if item.fits_in is None and frame.self.weapon_broken and item.category == "equipment":
                # Where it goes is not known, but a weapon is broken, and this is.
                missing = True
            known = item.equipped or self.worn.get(item.index, (None, 0))[0] == item.item_id
            if item.damaged and (known or missing):
                self.broken[item.index] = item.item_id
            elif item.equipped and self.broken.pop(item.index, None) is not None:
                # That one is back. Anything else that was repaired for the same place was its spare.
                for other in frame.bag:
                    if other.damaged is False and (other.fits_in or 0) & (item.fits_in or 0):
                        self.broken.pop(other.index, None)
        # The server takes it off first and then sends the whole bag anew, with the mark that it is broken.
        self.worn = {index: seen for index, seen in self.worn.items() if frame.now_ms - seen[1] < BROKEN_MS}
        self.worn |= {item.index: (item.item_id, frame.now_ms) for item in frame.bag if item.equipped}
        if frame.shop is not None and frame.shop.open:
            for row in frame.shop.rows:
                self.prices.setdefault(row.item_id, row.price)

    def _see_storage(self, store: StorageState) -> None:
        refused = {*self.refused(ActionKind.STORAGE_TAKE), *(self.trip.looks.odd if self.trip is not None else ())}
        self.dusty = sum(item.identified is False and item.item_id not in refused for item in store.items)
        if store.kind in (None, "personal"):
            self.wardrobe = tuple(item for item in store.items if item.category == "equipment")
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
            if any(window is not None and window.open for window in (frame.shop, frame.storage, frame.refine)):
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
            self.bank.learn(ticket, now)
            if ticket.kind is ActionKind.CANCEL_NAVIGATION and ticket.operation_id not in self.counted:
                self.broke_off_ms = now
            before = self.before
            if lock_group(ticket) is not None:
                # As it was when we first heard of the order. The bag of a later frame may have all of it already.
                before = self.had.setdefault(ticket.operation_id, before)
            if not ticket.open:
                self.had.pop(ticket.operation_id, None)
            known = any(ticket.operation_id in those for those in (self.counted, self.settled, self.doubts))
            if ticket.kind in TRADES and not known:
                check = self.checks.get(ticket.operation_id)
                if check is not None:
                    check.ticket = ticket
                elif before is not None:
                    self.checks[ticket.operation_id] = Check(ticket, before)
            if not ticket.open and ticket.operation_id not in self.counted:
                self.counted[ticket.operation_id] = None
                self.settled.discard(ticket.operation_id)
                self.doubts.discard(ticket.operation_id)
                if len(self.counted) > REMEMBERED:
                    del self.counted[next(iter(self.counted))]
                self._count(ticket, now)

    def take_over(self, left: TownMemory) -> None:
        """Somebody else is played. What there was before an order is known by the order, and waits for whoever gave it:
        back again, nothing else tells what has become of it."""
        self.had, self.settled, self.doubts, self.epochs = left.had, left.settled, left.doubts, left.epochs

    def believe(self) -> None:
        """While paused the player may use or sell what a trade brought, so the bag proves nothing afterwards. What the
        client has confirmed by then is settled."""
        for operation_id, check in list(self.checks.items()):
            if check.ticket.state is TicketState.CONFIRMED:
                del self.checks[operation_id]
        # Nor has the hunt used up what is gone then, or found what is new: both reckon on from the next look.
        self.balance.last = self.pace.last = None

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
            self.count_talk(self.talk, ticket, now)
        if is_hop(ticket):
            self._count_hop("skill" if kind is ActionKind.TELEPORT else "wing", refused, now, ticket.created_ms)
        if refused and kind in WALKING and (ticket.reason or "").startswith("MapChanged"):
            x, y, target = (ticket.args.get(name) for name in ("x", "y", "target"))
            went = (x, y) if isinstance(x, int) and isinstance(y, int) else None
            self.strayed_ms, self.strayed_to = now, went or self.around.get(str(target or ticket.args.get("key")))
            self._learn_exit()
        gave_up = kind is ActionKind.NAVIGATE and refused and self.stands(now, now - ticket.created_ms)
        if kind is ActionKind.NAVIGATE and refused and place_of(ticket) in self.rounds:
            return
        if ticket.state is TicketState.REJECTED and (ticket.reason or "").startswith("ManualInput"):
            # The player was typing: nobody has refused anything.
            return
        worn = ticket.args.get("item_id") if kind is ActionKind.EQUIP else None
        if isinstance(worn, int) and any(worn == kept[0] for kept in self.undressed):
            # A change of map that came between says nothing about the thing.
            self.redressed[worn] = self.redressed.get(worn, 0) + (not (ticket.reason or "").startswith("StaleEpoch"))
        if self.trip is not None:
            self.trip.done -= self.trip.looks.learn(ticket, now)
            taken = ticket.args.get("item_id") if kind is ActionKind.STORAGE_TAKE and not refused else None
            if taken in CRAFTS:
                self.trip.done.discard("arrows")
            elif taken in HERBS | TOOLS:
                self.trip.done.discard("brew")
        self.bench.learn(ticket, now)
        self.anvil.learn(ticket, now)
        if kind is ActionKind.REFINE_DO and ticket.result.get("result") == "broken":
            # Nothing that waits to be worn again.
            gone = next((kept for kept in self.undressed if kept[0] == ticket.args.get("item_id")), None)
            if gone is not None:
                self.undressed.remove(gone)
        if kind in (ActionKind.STORAGE_PUT, ActionKind.STORAGE_TAKE) and self.trip is not None:
            self.trip.silent = self.trip.silent + 1 if ticket.reason in NEVER_ARRIVED else 0
        done = ticket.state in (TicketState.CONFIRMED, TicketState.NO_OP)
        if kind is ActionKind.DISMOUNT and done and ticket.args.get("all"):
            self.unburdened_ms = now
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
                    self.trip.refuse(kind, item_id, why)
                if kind is ActionKind.SHOP_SELL:
                    # Found: the rest goes together again.
                    self.trip.batch = None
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
                self.arrived, self.ended = place_of(ticket), self.where[1]

    def not_sold(self, fingerprint: str) -> None:
        self.unsold.add(fingerprint)
        if self.trip is None:
            return
        if self.trip.stored:
            self.trip.leftover.add(fingerprint)
        else:
            self.trip.done.discard("storage")

    def count_talk(self, talk: Talk, ticket: Ticket, now: int) -> None:
        """Once: also when it is told in the end what the page has shown before."""
        if ticket.operation_id in talk.heard:
            return
        talk.heard.add(ticket.operation_id)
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

    def reset(self, event: Mark, lasting: Set[str]) -> None:
        """Errands that are finished stay finished; what was half done is looked at again. ``lasting``: those that stay
        so when the settings are other ones now (errands.LASTING)."""
        forget(self, event)
        if event == "stop":
            # Whoever presses start wants to see it tried.
            self.bank.again_ms = 0
        if self.trip is not None:
            forget(self.trip, event)
            self.trip.looks.again()
            if event == "settings":
                # The next map has been chosen: what was put away and sold for this trip is done. Only the shops are
                # asked again, for what that map needs.
                self.trip.done &= lasting
                self.trip.done |= {"storage", "fetch"} if self.trip.stored else set()
                if self.trip.asked:
                    # That map had been chosen before: the settings are read again, and what they say now counts.
                    self.trip.sells = frozenset()


def _paid(ticket: Ticket) -> int:
    total = ticket.args.get("max_total")
    return total if isinstance(total, int) else 0


def items_of(ticket: Ticket) -> list[int]:
    rows = ticket.args.get("items") or ticket.args.get("rows")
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
