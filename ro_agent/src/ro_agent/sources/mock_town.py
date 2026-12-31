"""A made-up world with towns in it: maps, NPCs, talks, a shop, a storage, repairs, money and lost connections.

The rules are those that rAthena and its standard scripts have: the storage costs a fee, a sale ends the shop, broken
gear is taken off. Seeded and without real time, so the same settings and seed play the same.
"""

from __future__ import annotations

from collections.abc import Callable, Generator
from dataclasses import dataclass, field, replace
from typing import Any

from ro_agent.config.models import Settings
from ro_agent.config.profile import LoadedProfile, NameTable, Resolved
from ro_agent.engine.types import (
    ActionKind,
    BagItem,
    Cell,
    DialogState,
    Frame,
    Intent,
    ItemPick,
    JsonValue,
    MakeList,
    NavState,
    Quest,
    SelfState,
    ShopRow,
    ShopState,
    SkillState,
    SkillTarget,
    StorageState,
    TicketState,
    Unit,
    UnitKind,
)
from ro_agent.rules.arrow_table import CRAFTS
from ro_agent.rules.geometry import square_distance
from ro_agent.rules.quiver_table import QUIVERS
from ro_agent.rules.weapon_table import WEAPONS
from ro_agent.sources import mock_smith
from ro_agent.sources.mock_smith import Smith
from ro_agent.sources.mock_world import ARROW, DOUBLE_STRAFE, JELLOPY, WHITE_POTION, MockWorld, Monster, _why_not_item
from ro_agent.sources.mock_world import _Order as Order

WING, BOW, SPARE_BOW, RED_POTION, TELEPORT = 602, 1705, 1704, 501, 26
# A magnifier with the skill it stands for, and a quiver of 500 arrows.
GLASS, IDENTIFY, QUIVER = 611, 40, 12004
# Arrow Crafting, and what is made: fire arrows of ore or of half burnt wood, plain ones of a trunk.
CRAFTING, FIRE_ARROW, RED_BLOOD, BURNT_TREE, TRUNK = 147, 1752, 990, 7068, 1019
# What the guild gives a new swordman or thief.
FALCHION, MAIN_GAUCHE = 13415, 13041
BOTH_HANDS = 34
FIELD, SPARE, TOWN, INDOORS = "prt_fild08", "prt_fild05", "prontera", "prt_in"
KAFRA, DEALER, REPAIRMAN, WARPER, BOARD = 501, 502, 503, 504, 505
STORAGE_FEE, REPAIR_FEE, CART_FEE = 40, 5_000, 800
SIGHT = 14
LEG_MS = 1_500
WEIGHTS = {
    WHITE_POTION: 150,
    RED_POTION: 70,
    JELLOPY: 10,
    ARROW: 1,
    WING: 50,
    BOW: 500,
    SPARE_BOW: 500,
    FALCHION: 500,
    MAIN_GAUCHE: 500,
    GLASS: 50,
    QUIVER: 250,
    FIRE_ARROW: 1,
    RED_BLOOD: 50,
    BURNT_TREE: 10,
    TRUNK: 10,
    **mock_smith.WEIGHTS,
}
NAMES = {
    WHITE_POTION: "白色藥水",
    RED_POTION: "紅色藥水",
    JELLOPY: "傑勒比結晶",
    ARROW: "箭矢",
    WING: "蝴蝶翅膀",
    BOW: "坎普茲弓",
    SPARE_BOW: "組合弓",
    FALCHION: "初學者大刀",
    MAIN_GAUCHE: "初學者短刀",
    GLASS: "放大鏡",
    QUIVER: "箭筒",
    FIRE_ARROW: "火箭矢",
    RED_BLOOD: "火靈礦石",
    BURNT_TREE: "燃燒一半的木材",
    TRUNK: "瑪哪樹枝",
    **mock_smith.NAMES,
}
CATEGORIES = {
    WHITE_POTION: "healing",
    RED_POTION: "healing",
    ARROW: "ammo",
    FIRE_ARROW: "ammo",
    WING: "usable",
    GLASS: "usable",
    QUIVER: "usable",
    BOW: "equipment",
    SPARE_BOW: "equipment",
    FALCHION: "equipment",
    MAIN_GAUCHE: "equipment",
    **mock_smith.CATEGORIES,
}
# Where it is worn; of the other gear the game does not say.
PLACES = {BOW: BOTH_HANDS, SPARE_BOW: BOTH_HANDS}
OPENS_DIALOG = "DialogOpened"

Args = dict[str, JsonValue]


@dataclass(frozen=True, slots=True)
class Page:
    kind: str
    text: str = ""
    options: tuple[str, ...] = ()


#: Yields pages and is sent the option picked, or the number (None for "next" and "close").
Script = Generator[Page, int | None, None]


@dataclass(slots=True)
class Npc:
    unit_id: int
    name: str
    map: str
    cell: Cell
    talk: Callable[[TownWorld], Script] | None = None
    shop: bool = False
    # Item ids; None: all that the world has a price for.
    sells: frozenset[int] | None = None
    # A dealer with a menu first, whose shop only sells: the entry that opens it.
    entry: int | None = None
    # What a barter shop has; each row with its number, and what it costs.
    barter: tuple[ShopRow, ...] = ()
    # So far from the NPC a route ends.
    counter: int = 2

    @property
    def key(self) -> str:
        return f"{self.unit_id}:1"


@dataclass
class TownWorld(MockWorld):
    npcs: list[Npc] = field(default_factory=list)
    # From each map to its neighbours, and the cell where one comes in there.
    links: dict[str, dict[str, Cell]] = field(default_factory=dict)
    save_point: tuple[str, Cell] = (TOWN, (156, 180))
    monsters_of: dict[str, list[tuple[int, int, str, Cell]]] = field(default_factory=dict)
    stored: list[BagItem] = field(default_factory=list)
    storage_max: int = 600
    storage_kind: str = "personal"
    # Things that no storage takes; and what lies in the account's bank.
    not_stored: set[int] = field(default_factory=set)
    bank: int = 0
    # The player's limits in the game (262); None: no limit.
    max_per_purchase: int | None = None
    left_in_total: int | None = None
    # As the client does since 2026-12-25; False: an older one, where a refusal is the first word about them.
    tells_limits: bool = False
    # So many looks later than the purse: they come with the renewal of the lease.
    limits_late: int = 0
    _told: tuple[int, int] | None = None
    _told_late: int = 0
    # Of a merchant: whether there is a pushcart behind us.
    has_cart: bool | None = None
    repair_fee: int = REPAIR_FEE
    prices: dict[int, int] = field(default_factory=dict)
    # What the dealer pays.
    pays: dict[int, int] = field(default_factory=dict)
    # Never sold by the game, which does not say so before.
    protected: set[int] = field(default_factory=set)
    # Bag indexes that the server will not make out, and whether magnifiers open no list at all.
    puzzling: set[int] = field(default_factory=set)
    blind: bool = False
    # The skill for arrows opens no list, and no hammer does.
    no_bench: bool = False
    # Of a smith by the hammer, of an alchemist by the skill: what can be made with it, and from what (0: it must only
    # be there). And how the next tries end; after them well.
    forges: dict[int, dict[int, dict[int, int]]] = field(default_factory=dict)
    forge_ends: list[bool] = field(default_factory=list)
    quests: list[Quest] = field(default_factory=list)
    cart: list[BagItem] = field(default_factory=list)
    smith: Smith = field(default_factory=Smith)
    connected: bool = True
    # The connection breaks at this order: before the server gets it, or after it has carried it out.
    breaks_at: tuple[ActionKind, str] | None = None
    # The game goes on, but nobody tells what became of this order: "before", nothing; "after", it was carried out.
    loses: list[tuple[ActionKind, str]] = field(default_factory=list)
    # Called when an order of this kind comes in, before it is looked at. Once.
    on_order: dict[ActionKind, Callable[[TownWorld], None]] = field(default_factory=dict)

    def __post_init__(self) -> None:
        super().__post_init__()
        self.revision = 1
        # For tests: what was carried out, in order.
        self.done: list[tuple[ActionKind, dict[str, JsonValue]]] = []
        self._legs: list[tuple[str, Cell]] = []
        self._next_leg_ms = 0
        self._goal: tuple[str, Cell] | None = None
        self._npc: Npc | None = None
        self._script: Script | None = None
        self._page: Page | None = None
        self._step = 0
        self._shop_mode: str | None = None
        self._shop_no = 0
        self._storage_open = False
        self._news = False
        self.pick: ItemPick | None = None
        self.making: MakeList | None = None

    # --- orders --------------------------------------------------------------------------------

    def _why_refused(self, intent: Intent) -> str | None:
        if (act := self.on_order.pop(intent.kind, None)) is not None:
            act(self)
        if not self.connected:
            return "NotReady: not in the game"
        refused = super()._why_refused(intent)
        return refused or self._why_not_in_town(intent.kind, intent.args)

    def _why_not_in_town(self, kind: ActionKind, args: Args) -> str | None:
        if (self.pick or self.making) and kind in (ActionKind.CAST_UNIT, ActionKind.CAST_GROUND, ActionKind.TELEPORT):
            # The server drops a skill then and says nothing (rathena clif_parse_UseSkillToId).
            silent = "Timeout: the server did not cast it"
            return "ServerRefused: no menu came" if kind is ActionKind.TELEPORT else silent
        act = ACTS.get(kind)
        return act.refuses(self, args) if act is not None and act.refuses is not None else None

    def _is_so(self, intent: Intent) -> bool:
        act = ACTS.get(intent.kind)
        return super()._is_so(intent) or (act is not None and act.is_so is not None and act.is_so(self, intent.args))

    def _begin(self, order: Order) -> None:
        kind, args = order.intent.kind, order.intent.args
        if self.breaks_at is not None and self.breaks_at[0] is kind:
            when, self.breaks_at = self.breaks_at[1], None
            if when == "after":
                self._carry_out(kind, args)
            self.break_connection(but=order)
            return
        if self.loses and self.loses[0][0] is kind:
            if self.loses.pop(0)[1] == "after":
                self._carry_out(kind, args)
            self._set(order, TicketState.UNKNOWN, "Timeout")
            return
        if kind in (ActionKind.MOVE_TO, ActionKind.ATTACK):
            self._stop_route()
        if kind is ActionKind.NAVIGATE:
            self._stand_still(but=order)
            self._stop_route(but=order)
            self.me = replace(self.me, sitting=False)
            self._legs, self._goal = self._route(args["map"]) or [], (args["map"], (args["x"], args["y"]))
            self._next_leg_ms = self.now_ms + LEG_MS
            return
        super()._begin(order)

    def _answer(self, order: Order) -> None:
        if order.intent.kind is ActionKind.IDENTIFY and order.intent.args["index"] in self.puzzling:
            self.pick = None
            self._set(order, TicketState.REJECTED, "ServerRefused")
            return
        if self._carry_out(order.intent.kind, order.intent.args):
            self._set(order, TicketState.CONFIRMED)
            if self.smith.told:
                self._changed[order.ticket.operation_id] = order.ticket = replace(order.ticket, result=self.smith.told)
                self.smith.told = {}
        else:
            super()._answer(order)
        if order.intent.kind is ActionKind.USE_ITEM and order.intent.args["item_id"] == WING:
            self.enter(*self.save_point, expected=True)

    def _carry_out(self, kind: ActionKind, args: Args) -> bool:
        """What the server does. False: it is not about a town."""
        act = ACTS.get(kind)
        if act is None or act.does is None or act.does(self, args) is False:
            return False
        self.done.append((kind, dict(args)))
        return True

    @property
    def _busy(self) -> bool:
        return self._page is not None or self._shop_mode is not None or self._storage_open or self.smith.open

    # --- the operations (ACTS): when one is refused, and what it does ---------------------------

    # on the way

    # With a window open the client asks for these two, and the server answers nothing (rathena pc_cant_act).

    def _why_not_walk(self, args: Args) -> str | None:
        return "NoPath: the server does not walk there" if self._busy else None

    def _why_not_attack(self, args: Args) -> str | None:
        return "Timeout" if self._busy else None

    def _why_not_travel(self, args: Args) -> str | None:
        if self._busy:
            return "Busy: a dialog is open"
        if self._route(str(args["map"])) is None:
            return "NoPath: none that is free" if not int(args.get("max_zeny") or 0) else "NoPath"
        return None

    def _do_stop_travelling(self, args: Args) -> None:
        self._stop_route()

    def _do_teleport(self, args: Args) -> bool:
        if args["choice"] != "save":
            return False
        self.enter(*self.save_point, expected=True)
        return True

    def _do_rise(self, args: Args) -> None:
        self.enter(*self.save_point, expected=True)
        self.me = replace(self.me, alive=True, hp=(self.me.max_hp or 0) // 2, sitting=False, statuses=())

    # --- things and skills that open a list ----------------------------------------------------

    def _why_not_use(self, args: Args) -> str | None:
        if args.get("item_id") == GLASS and self._busy:
            return "ServerRefused"
        return "ServerRefused" if args.get("item_id") == WING and self.me.sitting else None

    def _do_use(self, args: Args) -> bool:
        if args["item_id"] == GLASS:
            if self.open_pick():
                self._take(GLASS, 1)
        elif args["item_id"] in QUIVERS:
            self._take(QUIVER, 1)
            self.give(ARROW, QUIVERS[QUIVER].amount)
        elif args["item_id"] in self.forges:
            self._take(args["item_id"], 1)
            self._open_bench(args["item_id"])
        else:
            return False
        return True

    def _open_bench(self, with_it: int) -> None:
        makes = self.forges[with_it]
        can = tuple(item for item, of in makes.items() if all(self.has(i) >= max(1, n) for i, n in of.items()))
        self.making = MakeList("produce", can) if can and not self.no_bench else None

    def _do_cast(self, args: Args) -> bool:
        if args["skill_id"] == IDENTIFY:
            if self.open_pick():
                self.me = replace(self.me, sp=(self.me.sp or 0) - 10)
        elif args["skill_id"] in self.forges:
            self.me = replace(self.me, sp=(self.me.sp or 0) - 5)
            self._open_bench(args["skill_id"])
        elif args["skill_id"] == CRAFTING:
            self.me = replace(self.me, sp=(self.me.sp or 0) - 10)
            loot = tuple(sorted({item.item_id for item in self.bag if item.item_id in CRAFTS}))
            self.making = MakeList("arrow", loot) if loot and not self.no_bench else None
        else:
            return False
        return True

    def _why_not_identify(self, args: Args) -> str | None:
        if (why := _why_not_item(self.bag, args)) is not None:
            return why
        if self.pick is None or self.pick.kind != "identify":
            return "NotReady: no list of unidentified things is open"
        return "StaleStep: not in the list" if args.get("index") not in self.pick.indexes else None

    def _do_identify(self, args: Args) -> None:
        self.pick = None
        self.bag = [replace(i, identified=True) if i.index == args["index"] else i for i in self.bag]

    def _do_pick_nothing(self, args: Args) -> None:
        self.pick = None

    def _why_not_make(self, args: Args) -> str | None:
        if self.making is None:
            return "NotReady: no list of things to make is open"
        return "StaleStep: not in the list" if args.get("item") not in self.making.items else None

    def _do_make(self, args: Args) -> None:
        kind, self.making = self.making.kind if self.making else "", None
        if kind == "produce":
            wanted = next(makes[args["item"]] for makes in self.forges.values() if args["item"] in makes)
            for item, count in wanted.items():
                if count:
                    self._take(item, count)
            if not self.forge_ends or self.forge_ends.pop(0):
                self.give(args["item"], 1)
            return
        self._take(args["item"], 1)
        for arrow, amount in CRAFTS[args["item"]]:
            if arrow in WEIGHTS:
                self.give(arrow, amount)

    def _do_make_nothing(self, args: Args) -> None:
        self.making = None

    # --- gear ----------------------------------------------------------------------------------

    def _do_put_on(self, args: Args) -> None:
        self._wear(args["index"])

    def _do_take_off(self, args: Args) -> None:
        self.bag = [replace(i, equipped=False) if i.index == args["index"] else i for i in self.bag]

    def _do_dismount(self, args: Args) -> bool:
        if not args.get("all"):
            return False
        self.me = replace(self.me, mounts=(), falcon=False)
        self.has_cart = None if self.has_cart is None else False
        return True

    # --- talks ---------------------------------------------------------------------------------

    def _why_not_talk(self, args: Args) -> str | None:
        if self._npc_by_key(args.get("target")) is None:
            return "TargetLost"
        return "Busy: a dialog is open" if self._busy else None

    def _do_talk(self, args: Args) -> None:
        npc = self._npc_by_key(args["target"])
        if npc is not None:
            self.talk_to(npc)

    def _why_not_turn(self, args: Args) -> str | None:
        return "StaleStep" if self._page is None or args.get("step") != self._step else None

    def _do_next_page(self, args: Args) -> None:
        self._turn(None)

    def _do_close_page(self, args: Args) -> None:
        if self._page is not None and self._page.kind == "menu":
            # Cancelling a menu ends the script.
            self._script = self._page = None
        else:
            self._turn(None)

    def _why_not_choose(self, args: Args) -> str | None:
        if (why := self._why_not_turn(args)) is not None:
            return why
        assert self._page is not None
        if self._page.kind != "menu":
            return "StaleStep: no menu"
        option = args.get("option")
        if not isinstance(option, int) or self._page.options[option : option + 1] != (args.get("text"),):
            return "StaleStep: the option reads differently"
        return None

    def _do_choose(self, args: Args) -> None:
        self._turn(args["option"])

    def _why_not_number(self, args: Args) -> str | None:
        wants = self._page is not None and self._page.kind == "number"
        return self._why_not_turn(args) or (None if wants else "StaleStep: no number")

    def _do_number(self, args: Args) -> None:
        self._turn(args["value"])

    def _why_not_repair(self, args: Args) -> str | None:
        if (why := self._why_not_talk(args)) is not None:
            return why
        if self.max_per_purchase is not None and args["max_total"] > self.max_per_purchase:
            return "BudgetExceeded: over the player's limit for one payment"
        if (cost := self._repair_cost()) > args["max_total"]:
            return f"BudgetExceeded: {cost}"
        return "NotEnoughZeny" if cost > (self.me.zeny or 0) else None

    def _do_repair(self, args: Args) -> None:
        self._pay(self._repair_cost())
        self.bag = [replace(i, damaged=False) if i.damaged else i for i in self.bag]

    # --- shops and the bank --------------------------------------------------------------------

    def _why_not_open_shop(self, args: Args) -> str | None:
        return "StaleStep: another shop, or none" if self._shop_mode != "choose" else None

    def _do_open_shop(self, args: Args) -> None:
        self._shop_mode = args["mode"]

    def _do_close_shop(self, args: Args) -> None:
        self._shop_mode = None

    def _why_no_trade(self, mode: str, args: Args) -> str | None:
        if self._shop_mode is None:
            return "StaleStep: another shop, or none"
        if self._shop_mode != mode:
            return "StaleStep: the shop shows something else"
        return "StaleStep: the list changed" if args.get("revision") != self.revision else None

    def _why_not_buy(self, args: Args) -> str | None:
        if (why := self._why_no_trade("buy", args)) is not None:
            return why
        for row in args["items"]:
            if (price := self.prices.get(row["item_id"])) is None:
                return f"StaleStep: item {row['item_id']} is not sold here"
            if price > row["unit_price"]:
                return f"BudgetExceeded: item {row['item_id']} costs {price}"
        total = sum(row["amount"] * self.prices[row["item_id"]] for row in args["items"])
        weight = sum(row["amount"] * WEIGHTS[row["item_id"]] for row in args["items"])
        if (why := self._why_not_paid(total, args["max_total"])) is not None:
            return why
        return "Overweight" if (self.me.weight or 0) + weight > (self.me.max_weight or 0) else None

    def _why_not_paid(self, total: int, most: int) -> str | None:
        """The limits of the player, that of the order, and the purse."""
        if self.max_per_purchase is not None and total > self.max_per_purchase:
            return "BudgetExceeded: over the player's limit for one payment"
        if self.left_in_total is not None and total > self.left_in_total:
            return "BudgetExceeded: over the player's limit in total"
        if total > most:
            return f"BudgetExceeded: {total}"
        return "NotEnoughZeny" if total > (self.me.zeny or 0) else None

    def _do_buy(self, args: Args) -> None:
        for row in args["items"]:
            self._pay(row["amount"] * row["unit_price"])
            self.give(row["item_id"], row["amount"])
        self._shop_mode = None

    def _why_not_sell(self, args: Args) -> str | None:
        if (why := self._why_no_trade("sell", args)) is not None:
            return why
        if (why := next(filter(None, (_why_not_item(self.bag, row) for row in args["items"])), None)) is not None:
            return why
        offered = [item for row in args["items"] for item in self.bag if item.index == row["index"]]
        return next(filter(None, (self._why_not_sold(item) for item in offered)), None)

    def _why_not_sold(self, item: BagItem) -> str | None:
        """sell_refusal of the client (game_api/item_rules.cpp), for what an item here can say of itself."""
        if item.equipped:
            return "ProtectedItem: worn"
        if item.favorite:
            return "ProtectedItem: a favourite"
        if item.bound:
            return "ProtectedItem: bound"
        if item.rented:
            return "ProtectedItem: rented"
        if item.refine:
            return "ProtectedItem: refined"
        if item.grade:
            return "ProtectedItem: graded"
        if any(item.cards or ()):
            return "ProtectedItem: cards or a maker's name"
        if item.options:
            return "ProtectedItem: random options"
        if item.category == "card":
            return "ProtectedItem: a card or a pet's"
        if item.item_id in self.protected:
            return "ProtectedItem: a quest needs it"
        if item.identified is False and item.category != "equipment":
            return "ProtectedItem: not identified"
        return None

    def _do_sell(self, args: Args) -> None:
        for row in args["items"]:
            self._remove(self.bag, row["index"], row["amount"])
            self._pay(-row["amount"] * self.pays[row["item_id"]])
            self._weigh(-row["amount"] * WEIGHTS[row["item_id"]])
        self._shop_mode = None

    def _do_look_at_the_bank(self, args: Args) -> None:
        self.me = replace(self.me, bank=self.bank)

    def _why_not_deposit(self, args: Args) -> str | None:
        return "NotEnoughZeny" if args["zeny"] > (self.me.zeny or 0) else None

    def _do_deposit(self, args: Args) -> None:
        self._to_the_bank(args["zeny"])

    def _why_not_withdraw(self, args: Args) -> str | None:
        if self.me.bank is None:
            return "NotReady: the balance is not known, look first"
        return f"NotEnoughZeny: the bank has {self.bank}" if args["zeny"] > self.bank else None

    def _do_withdraw(self, args: Args) -> None:
        self._to_the_bank(-args["zeny"])

    def _to_the_bank(self, zeny: int) -> None:
        self._pay(zeny)
        self.bank += zeny
        self.me = replace(self.me, bank=self.bank)

    # --- the storage and the pushcart ----------------------------------------------------------

    def _do_close_storage(self, args: Args) -> None:
        self._storage_open = False

    def _why_not_store(self, args: Args) -> str | None:
        if not self._storage_open:
            return "NotReady: the storage is closed"
        if args["item_id"] in self.not_stored:
            return "ServerRefused"
        if any(i.index == args["index"] and i.equipped for i in self.bag):
            return "ProtectedItem: worn"
        if (why := _why_not_item(self.bag, args)) is not None:
            return why
        new = all(i.item_id != args["item_id"] for i in self.stored)
        return "BagFull: the storage" if new and len(self.stored) >= self.storage_max else None

    def _do_store(self, args: Args) -> None:
        self._move(self.bag, self.stored, args)

    def _why_not_fetch(self, args: Args) -> str | None:
        if not self._storage_open:
            return "NotReady: the storage is closed"
        return _why_not_item(self.stored, args)

    def _do_fetch(self, args: Args) -> None:
        self._move(self.stored, self.bag, args)

    def _why_not_load(self, args: Args) -> str | None:
        return self._why_not_cart(self.bag, args)

    def _do_load(self, args: Args) -> None:
        self._move(self.bag, self.cart, args)

    def _why_not_unload(self, args: Args) -> str | None:
        return self._why_not_cart(self.cart, args)

    def _do_unload(self, args: Args) -> None:
        self._move(self.cart, self.bag, args)

    def _why_not_store_the_load(self, args: Args) -> str | None:
        return self._why_not_cart(self.cart, args) if self._storage_open else "NotReady: the storage is closed"

    def _do_store_the_load(self, args: Args) -> None:
        self._move(self.cart, self.stored, args)

    def _why_not_cart(self, here: list[BagItem], args: Args) -> str | None:
        return _why_not_item(here, args) if self.has_cart else "NotReady: no cart"

    def _move(self, here: list[BagItem], there: list[BagItem], args: Args) -> None:
        """Only what we carry ourselves weighs anything."""
        like = next((i for i in here if i.index == args["index"]), None)
        self._remove(here, args["index"], args["amount"])
        _put(there, args["item_id"], args["amount"], like)
        if here is self.bag or there is self.bag:
            weight = args["amount"] * WEIGHTS[args["item_id"]]
            self._weigh(weight if there is self.bag else -weight)

    # --- the connection ------------------------------------------------------------------------

    def break_connection(self, but: Order | None = None) -> None:
        """What has been sent has no answer any more: its result is not known."""
        self.connected = False
        self._news = True
        for order in self._orders.values():
            if order.ticket.open and order is not but:
                self._set(order, TicketState.UNKNOWN, "SessionLost")
        if but is not None:
            but.ticket = replace(but.ticket, state=TicketState.UNKNOWN, reason="SessionLost")
        self._stand_still("SessionLost")
        self._close_all()

    def reconnect(self) -> None:
        self.connected = True
        self.epochs = replace(self.epochs, session=self.epochs.session + 1)
        self._news = True

    def reconcile(self, kind: ActionKind, state: TicketState, reason: str | None = None) -> None:
        """The client has found out what became of the lost order."""
        found = {TicketState.CONFIRMED: "Reconciled", TicketState.REJECTED: "NoEffect"}
        for order in self._orders.values():
            if order.ticket.kind is kind and order.ticket.state is TicketState.UNKNOWN:
                self._set(order, state, reason or found.get(state))

    def deliver(self) -> bool:
        if not self.connected:
            news, self._news = self._news, False
            return news
        news, self._news = super().deliver() or self._news, False
        return news

    def advance(self, tick_ms: int) -> None:
        super().advance(tick_ms)
        if self.me.alive is not True:
            self._stop_route("Dead", state=TicketState.REJECTED)
        if self._goal is not None and self.connected and self.now_ms >= self._next_leg_ms:
            self._next_leg_ms += LEG_MS
            if self._legs:
                self.enter(*self._legs.pop(0), expected=True)
            else:
                (_, (x, y)), self._goal = self._goal, None
                npc = next((n for n in self.npcs if n.map == self.me.map and n.cell == (x, y)), None)
                if (x, y) != (0, 0):
                    # 0, 0: anywhere on that map.
                    self.me = replace(self.me, cell=(x - npc.counter, y) if npc else (x, y))
                for order in self._open(ActionKind.NAVIGATE):
                    self._set(order, TicketState.CONFIRMED)

    def _travel(self) -> None:
        """Journeys go map by map here."""

    def release(self) -> None:
        self._stop_route("LeaseLost")
        super().release()

    # --- maps ----------------------------------------------------------------------------------

    def _route(self, goal: str) -> list[tuple[str, Cell]] | None:
        """The shortest way over the links, first come first served."""
        assert self.me.map is not None
        ways: list[list[tuple[str, Cell]]] = [[]]
        seen = {self.me.map}
        while ways:
            way = ways.pop(0)
            here = way[-1][0] if way else self.me.map
            if here == goal:
                return way
            for name, cell in self.links.get(here, {}).items():
                if name not in seen:
                    seen.add(name)
                    ways.append([*way, (name, cell)])
        return None

    def _stop_route(
        self, why: str = "Superseded", but: Order | None = None, state: TicketState = TicketState.CANCELLED
    ) -> None:
        self._legs, self._goal = [], None
        for order in self._open(ActionKind.NAVIGATE):
            if order is not but:
                self._set(order, state, why)

    def enter(self, name: str, cell: Cell, *, expected: bool) -> None:
        self._close_all()
        self.change_map(name, cell, expected=expected)
        for unit_id, class_id, called, at in self.monsters_of.get(name, []):
            self.add(Monster(unit_id, class_id, called, at))

    # --- NPCs ----------------------------------------------------------------------------------

    def _npc_by_key(self, key: JsonValue) -> Npc | None:
        return next((npc for npc in self._npcs_here() if npc.key == key), None)

    def _npcs_here(self) -> list[Npc]:
        cell = self.me.cell
        return [n for n in self.npcs if n.map == self.me.map and cell and square_distance(n.cell, cell) <= SIGHT]

    def talk_to(self, npc: Npc) -> None:
        self._npc = npc
        if npc.shop:
            self._shop_mode, self._shop_no = "choose", self._shop_no + 1
        elif npc.barter and npc.talk is None:
            self.swap_only()
        elif npc.talk is not None or npc.entry is not None:
            self._script = npc.talk(self) if npc.talk is not None else dealer(self, npc)
            self.tell(OPENS_DIALOG, npc.key)
            self._turn(None)

    def sell_only(self) -> None:
        self._shop_mode, self._shop_no = "buy", self._shop_no + 1

    def swap_only(self) -> None:
        self._shop_mode, self._shop_no = "barter", self._shop_no + 1

    def _turn(self, picked: int | None) -> None:
        assert self._script is not None
        self._step += 1
        try:
            self._page = self._script.send(picked) if self._page is not None else next(self._script)
        except StopIteration:
            self._script = self._page = None

    def open_pick(self) -> bool:
        """The list of what is not identified. Without any such thing nothing happens."""
        dusty = tuple(item.index for item in self.bag if item.identified is False)
        if dusty and not self.blind:
            self.pick = ItemPick("identify", dusty)
        return self.pick is not None

    def open_storage(self) -> None:
        self._storage_open = True

    def open_refine(self) -> None:
        """As an NPC of the server does it: he has his say, and the window comes when the talk is closed."""
        self.smith.open = True
        self.smith.show(None)

    def barter_rows(self) -> tuple[ShopRow, ...]:
        return self._npc.barter if self._npc is not None else ()

    def _close_all(self) -> None:
        self._script = self._page = self._shop_mode = self.pick = self.making = None
        self._storage_open = False
        self.smith.close()

    def _repair_cost(self) -> int:
        return self.repair_fee * sum(1 for item in self.bag if item.damaged)

    # --- things --------------------------------------------------------------------------------

    def _pay(self, zeny: int) -> None:
        self.me = replace(self.me, zeny=(self.me.zeny or 0) - zeny)

    def give(self, item_id: int, amount: int, like: BagItem | None = None) -> None:
        _put(self.bag, item_id, amount, like)
        self._weigh(amount * WEIGHTS[item_id])

    def weight_of(self, item_id: int) -> int:
        return WEIGHTS.get(item_id, 0)

    def _remove(self, where: list[BagItem], index: int, amount: int) -> None:
        for at, item in enumerate(where):
            if item.index == index:
                left = item.amount - amount
                where[at : at + 1] = [replace(item, amount=left)] if left > 0 else []
                return

    def break_weapon(self) -> None:
        """Broken gear is taken off (rAthena: ATTR_BROKEN)."""
        self.bag = [replace(i, equipped=False, damaged=True) if i.item_id == BOW else i for i in self.bag]
        self.me = replace(self.me, weapon_broken=True)

    def has(self, item_id: int) -> int:
        return sum(item.amount for item in self.bag if item.item_id == item_id)

    def has_stored(self, item_id: int) -> int:
        return sum(item.amount for item in self.stored if item.item_id == item_id)

    # --- the view ------------------------------------------------------------------------------

    def frame(self, index: int) -> Frame:
        seen = super().frame(index)
        npcs = [Unit(npc.key, UnitKind.NPC, npc.cell, name=npc.name) for npc in self._npcs_here()]
        page, npc = self._page, self._npc
        goal = self._goal
        left = once = None
        if self.tells_limits:
            caps = [self.me.zeny or 0, *([] if self.left_in_total is None else [self.left_in_total])]
            # What the Kafra may take on the way is set aside as long as we walk.
            aside = sum(int(order.intent.args.get("max_zeny") or 0) for order in self._open(ActionKind.NAVIGATE))
            left = max(0, min(caps) - aside)
            once = left if self.max_per_purchase is None else min(left, self.max_per_purchase)
            if self._told is not None and self._told != (left, once) and self._told_late < self.limits_late:
                self._told_late += 1
                left, once = self._told
            else:
                self._told, self._told_late = (left, once), 0
        return replace(
            seen,
            has_cart=seen.has_cart if self.has_cart is None else self.has_cart,
            pay_left=left,
            pay_once=once,
            connected=self.connected,
            item_pick=self.pick,
            make_list=self.making,
            refine=mock_smith.window(self),
            blocking_window="item_pick"
            if self.pick
            else "make_list"
            if self.making
            else "refine"
            if self.smith.open
            else None,
            units=tuple(sorted([*seen.units, *npcs], key=lambda unit: unit.key)),
            quests=tuple(self.quests),
            cart=tuple(self.cart) if self.has_cart else seen.cart,
            nav=NavState() if goal is None else NavState(True, "walking", goal[0], goal[1]),
            dialog=DialogState(step=self._step)
            if page is None or npc is None
            else DialogState(True, npc.key, npc.name, self._step, page.kind, page.text, page.options),
            shop=self._shop(),
            storage=StorageState(True, self.storage_kind, len(self.stored), self.storage_max, tuple(self.stored))
            if self._storage_open
            else StorageState(),
        )

    def _shop(self) -> ShopState:
        if self._shop_mode is None:
            return ShopState()
        sold = self._npc.sells if self._npc else None
        rows = tuple(
            ShopRow(i, price, NAMES[i], unit_weight=WEIGHTS.get(i))
            for i, price in sorted(self.prices.items())
            if sold is None or i in sold
        )
        sales = tuple(
            ShopRow(i.item_id, self.pays[i.item_id], i.name, i.index)
            for i in self.bag
            if i.item_id in self.pays and not i.equipped
        )
        mode = self._shop_mode
        return ShopState(
            True,
            f"shop:{self._shop_no}",
            self.revision,
            mode,
            rows if mode == "buy" else self.barter_rows() if mode == "barter" else (),
            sales if mode == "sell" else (),
        )


@dataclass(frozen=True, slots=True)
class Act:
    """An operation in a town."""

    # What the server does. False: it is not about a town.
    does: Callable[[TownWorld, Args], bool | None] | None = None
    # Why it is not done, if it is not.
    refuses: Callable[[TownWorld, Args], str | None] | None = None
    # Whether it is so already.
    is_so: Callable[[TownWorld, Args], bool] | None = None


ACTS = {
    ActionKind.MOVE_TO: Act(refuses=TownWorld._why_not_walk),
    ActionKind.ATTACK: Act(refuses=TownWorld._why_not_attack),
    ActionKind.NAVIGATE: Act(refuses=TownWorld._why_not_travel),
    ActionKind.CANCEL_NAVIGATION: Act(TownWorld._do_stop_travelling),
    ActionKind.TELEPORT: Act(TownWorld._do_teleport),
    ActionKind.RESPAWN: Act(TownWorld._do_rise),
    ActionKind.USE_ITEM: Act(TownWorld._do_use, TownWorld._why_not_use),
    ActionKind.CAST_UNIT: Act(TownWorld._do_cast),
    ActionKind.IDENTIFY: Act(TownWorld._do_identify, TownWorld._why_not_identify),
    ActionKind.PICK_CANCEL: Act(TownWorld._do_pick_nothing),
    ActionKind.MAKE: Act(TownWorld._do_make, TownWorld._why_not_make),
    ActionKind.MAKE_CANCEL: Act(TownWorld._do_make_nothing),
    ActionKind.REFINE_PUT: Act(mock_smith.put, mock_smith.why_not_put, mock_smith.lies_there),
    ActionKind.REFINE_DO: Act(mock_smith.refine, mock_smith.why_not_refine),
    ActionKind.REFINE_CLOSE: Act(
        lambda world, args: world.smith.close(), is_so=lambda world, args: not world.smith.open
    ),
    ActionKind.CARD_INSERT: Act(mock_smith.insert, mock_smith.why_not_insert),
    ActionKind.BARTER_BUY: Act(mock_smith.barter, mock_smith.why_not_barter),
    ActionKind.EQUIP: Act(TownWorld._do_put_on),
    ActionKind.UNEQUIP: Act(TownWorld._do_take_off),
    ActionKind.DISMOUNT: Act(TownWorld._do_dismount),
    ActionKind.DIALOG_TALK: Act(TownWorld._do_talk, TownWorld._why_not_talk),
    ActionKind.DIALOG_NEXT: Act(TownWorld._do_next_page, TownWorld._why_not_turn),
    ActionKind.DIALOG_CLOSE: Act(TownWorld._do_close_page, TownWorld._why_not_turn),
    ActionKind.DIALOG_CHOOSE: Act(TownWorld._do_choose, TownWorld._why_not_choose),
    ActionKind.DIALOG_NUMBER: Act(TownWorld._do_number, TownWorld._why_not_number),
    ActionKind.REPAIR: Act(TownWorld._do_repair, TownWorld._why_not_repair),
    ActionKind.SHOP_OPEN: Act(TownWorld._do_open_shop, TownWorld._why_not_open_shop),
    ActionKind.SHOP_CLOSE: Act(TownWorld._do_close_shop, is_so=lambda world, args: world._shop_mode is None),
    ActionKind.SHOP_BUY: Act(TownWorld._do_buy, TownWorld._why_not_buy),
    ActionKind.SHOP_SELL: Act(TownWorld._do_sell, TownWorld._why_not_sell),
    ActionKind.BANK_LOOK: Act(TownWorld._do_look_at_the_bank),
    ActionKind.BANK_DEPOSIT: Act(TownWorld._do_deposit, TownWorld._why_not_deposit),
    ActionKind.BANK_WITHDRAW: Act(TownWorld._do_withdraw, TownWorld._why_not_withdraw),
    ActionKind.STORAGE_CLOSE: Act(TownWorld._do_close_storage),
    ActionKind.STORAGE_PUT: Act(TownWorld._do_store, TownWorld._why_not_store),
    ActionKind.STORAGE_TAKE: Act(TownWorld._do_fetch, TownWorld._why_not_fetch),
    ActionKind.CART_PUT: Act(TownWorld._do_load, TownWorld._why_not_load),
    ActionKind.CART_TAKE: Act(TownWorld._do_unload, TownWorld._why_not_unload),
    ActionKind.CART_TO_STORAGE: Act(TownWorld._do_store_the_load, TownWorld._why_not_store_the_load),
}


def _put(where: list[BagItem], item_id: int, amount: int, like: BagItem | None = None) -> None:
    for at, item in enumerate(where):
        if item.item_id == item_id and item.category != "equipment":
            where[at] = replace(item, amount=item.amount + amount)
            return
    index = max((item.index for item in where), default=1) + 1
    where.append(new_item(index, item_id, amount) if like is None else replace(like, index=index, amount=amount))


def new_item(index: int, item_id: int, amount: int, **more: Any) -> BagItem:
    category = CATEGORIES.get(item_id, "equipment" if item_id in WEAPONS else "material")
    # As the game tells of every item.
    more = {"identified": True, "refine": 0, "cards": (), "options": 0, **more}
    if item_id in PLACES:
        more = {"fits_in": PLACES[item_id], **more}
    return BagItem(index, item_id, amount, f"{item_id}-0", NAMES[item_id], category, WEIGHTS[item_id], **more)


# --- the people --------------------------------------------------------------------------------


def kafra(world: TownWorld) -> Script:
    yield Page("next", "[卡普拉 職員]\n歡迎光臨卡普拉公司。")
    options = ("儲存記錄點", "使用倉庫", "使用傳送服務", "租用手推車", "查看其他資訊", "取消")
    picked = yield Page("menu", "需要什麼服務呢？", options)
    if picked == 0 and world.me.map is not None and world.me.cell is not None:
        world.save_point = (world.me.map, world.me.cell)
        yield Page("close", "已經為你儲存了。")
        return
    if picked == 3 and world.has_cart is False:
        # As the scripts of the real one: the fee, once more the question, and then the first menu again.
        text = f"[卡普拉職員]\n手推車租用費為 {CART_FEE} Zeny。\n請問你要租用手推車嗎？"
        if (yield Page("menu", text, ("租用手推車。", "取消"))) == 0:
            world._pay(CART_FEE)
            world.has_cart = True
        yield Page("close", "歡迎再度光臨。")
        return
    if picked != 1:
        yield Page("close", "歡迎再度光臨。")
        return
    if (world.me.zeny or 0) < STORAGE_FEE:
        yield Page("close", "你身上的錢不夠。")
        return
    world._pay(STORAGE_FEE)
    yield Page("close", "我來為你開啟倉庫。")
    world.open_storage()


def refiner(world: TownWorld) -> Script:
    """Hollgrehenn and his like (npc/merchants/refine.txt): a word, and the window."""
    yield Page("close", "[武器店老闆]\n我是專門精煉武器和防具的鐵匠。")
    world.open_refine()


def ore_dealer(world: TownWorld) -> Script:
    """Vurewell and his like (npc/re/merchants/refine.txt): two kinds of ore for Zeny, the others for other ore."""
    options = ("基本的精煉材料", "進階的精煉材料", "乙太礦石", "取消")
    if (picked := (yield Page("menu", "我們買賣和交換精煉用的礦石。", options))) in (0, 1):
        yield Page("close", "請慢慢看。")
        world.sell_only() if picked == 0 else world.swap_only()


def renamed_kafra(world: TownWorld) -> Script:
    """After an update of the server the menu reads differently."""
    yield Page("menu", "需要什麼服務呢？", ("使用公會倉庫", "使用倉庫（活動價 5,000 Zeny）", "取消"))
    yield Page("close", "歡迎再度光臨。")


def warper(world: TownWorld) -> Script:
    while True:
        kind = yield Page("menu", "要去哪裡呢？", ("城鎮", "野外", "迷宮", "離開"))
        if kind == 0:
            yield Page("menu", "要去哪裡呢？", ("港都 艾爾貝塔（alberta）", "下一頁", "回上一層", "離開"))
            yield Page("menu", "要去哪裡呢？", ("沙漠之都 夢羅克（moc_ruins）", "上一頁", "回上一層", "離開"))
            world.enter("moc_ruins", (79, 99), expected=False)
            return
        if kind != 1:
            break
        regions = ("盧恩 米德加茲王國 首都普隆德拉地區", "魔法之都 吉芬地區", "回上一層", "離開")
        region = yield Page("menu", "要去哪裡呢？", regions)
        if region == 0:
            maps = ("普隆德拉原野（prt_fild05）", "普隆德拉原野（prt_fild08）", "回上一層", "離開")
            if (yield Page("menu", "要去哪裡呢？", maps)) == 0:
                world.enter(SPARE, (200, 200), expected=False)
                return
        elif region == 3:
            break
    yield Page("close", "路上小心。")


def dealer(world: TownWorld, npc: Npc) -> Script:
    """The ammunition dealers of npc/re/merchants/Extended_Ammunition.txt."""
    yield Page("next", f"[{npc.name}]\n要買什麼呢？")
    if (yield Page("menu", "要買什麼呢？", ("購買箭矢", "兌換箭筒", "販賣物品", "取消"))) == npc.entry:
        world.sell_only()


def board(world: TownWorld) -> Script:
    yield Page("next", "[任務看板]\n辛苦了。")
    if (yield Page("menu", "要回報嗎？", ("回報任務", "離開"))) == 0:
        world.quests = [quest for quest in world.quests if not quest.complete]
        yield Page("close", "這是你的報酬。")


# --- a world to start from -----------------------------------------------------------------------

Build = Callable[[TownWorld], None]


def standard(world: TownWorld) -> None:
    """In the field and just below the weight to go home at: one more jellopy will do it."""
    world.links = {
        FIELD: {TOWN: (156, 30), SPARE: (370, 200)},
        SPARE: {FIELD: (20, 200)},
        TOWN: {FIELD: (170, 375), INDOORS: (126, 60)},
        INDOORS: {TOWN: (150, 60)},
    }
    world.npcs = [
        Npc(KAFRA, "卡普拉 職員", TOWN, (151, 29), kafra),
        Npc(BOARD, "任務看板", TOWN, (160, 34), board),
        Npc(DEALER, "道具商人", INDOORS, (126, 76), shop=True),
        Npc(REPAIRMAN, "修理工", INDOORS, (63, 54)),
        Npc(WARPER, "免費傳送師", FIELD, (166, 372), warper),
    ]
    cells = ((165, 185), (156, 180), (163, 191), (170, 178))
    world.monsters_of = {FIELD: [(110 + n, 1002, "波利", cell) for n, cell in enumerate(cells)]}
    world.monsters_of[SPARE] = [(130 + n, 1002, "波利", (200 + n, 205)) for n in range(3)]
    world.prices = {WHITE_POTION: 1_200, RED_POTION: 50, ARROW: 1}
    world.pays = {JELLOPY: 3, WHITE_POTION: 600, RED_POTION: 25}
    world.bag = [
        new_item(2, BOW, 1, equipped=True, damaged=False, identified=True),
        new_item(3, ARROW, 900, equipped=True),
        new_item(4, WHITE_POTION, 12),
        new_item(5, JELLOPY, 279),
    ]
    world.stored = [new_item(2, WHITE_POTION, 5)]
    world.skills = [
        SkillState(DOUBLE_STRAFE, 5, SkillTarget.ENEMY, "二連矢", 12, 0, 0, range_cells=9, cast_ms=0, ready_at_ms=0)
    ]
    weight = sum(item.amount * WEIGHTS[item.item_id] for item in world.bag)
    world.me = SelfState(
        name="示範角色",
        job_id=11,
        base_level=78,
        job_level=42,
        base_exp=120_000,
        job_exp=80_000,
        hp=1000,
        max_hp=1000,
        sp=1000,
        max_sp=1000,
        ap=0,
        max_ap=0,
        weight=weight,
        max_weight=8_000,
        zeny=50_000,
        map=FIELD,
        cell=(160, 185),
        alive=True,
        sitting=False,
        casting=False,
        spirits=0,
        statuses=(),
        mounts=(),
        weapon_broken=False,
        ammo_item_id=ARROW,
    )
    for unit_id, class_id, name, cell in world.monsters_of[FIELD]:
        world.add(Monster(unit_id, class_id, name, cell))


def demo_profile(items: dict[str, Any] | None = None, **config: Any) -> LoadedProfile:
    town = {
        "enabled": True,
        "return_weight_pct": 75,
        "resume_weight_pct": 65,
        "min_zeny_reserve": 1_000,
        "storage_npc": f"{TOWN} 151 29",
        "shop_npc": f"{INDOORS} 126 76",
        "repair_npc": f"{INDOORS} 63 54",
        "auto_storage": True,
        "auto_sell_whitelist": True,
        "auto_repair": True,
        **config.pop("town_service", {}),
    }
    settings = {
        "config": {
            "lock_map": {"map": FIELD, "center": [160, 185], "radius": [35, 35], "waypoints": [[155, 190], [175, 180]]},
            "recovery_items": [{"item": "白色藥水", "hp_below": "45%"}],
            "combat": {"preferred_distance": 6, "max_distance": 9, "auto_ammo": ["箭矢"]},
            "town_service": town,
            **config,
        },
        "items": items
        or {
            "supplies": {"白色藥水": {"min": 5, "keep": 15, "buy_to": 20}},
            "sell_whitelist": ["傑勒比結晶"],
        },
    }
    names: dict[tuple[str, int | str], Resolved] = {
        ("item", name): Resolved("resolved", item_id, name) for item_id, name in NAMES.items()
    }
    names[("monster", "波利")] = Resolved("resolved", 1002, "波利")
    return LoadedProfile("回城整補", Settings.model_validate(settings), NameTable(names, "mock-1"))
