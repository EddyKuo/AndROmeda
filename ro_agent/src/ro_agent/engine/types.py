"""Values shared by every part: what was seen (Frame), what is wanted (Intent, Decision), what was sent (Ticket).

All are frozen dataclasses of plain values, so pydantic's TypeAdapter can write and read them as JSON
(telemetry). ``None`` always means "not known": never turn it into 0, and a condition on it is not met
(263 §4, 265 §4.2).
"""

from __future__ import annotations

from dataclasses import dataclass, field
from enum import StrEnum
from typing import Any, Final

JsonValue = Any
Cell = tuple[int, int]
#: Unit.path_cells when there is no way: further than any chase.
NO_WAY: Final = 999


class SourceKind(StrEnum):
    MOCK = "mock"
    REPLAY = "replay"
    LIVE = "live"


class Mode(StrEnum):
    """observe only previews; active hands intents to the sink."""

    OBSERVE = "observe"
    ACTIVE = "active"


class RunState(StrEnum):
    """263 §3."""

    DISABLED = "disabled"
    READY = "ready"
    RUNNING = "running"
    PAUSED = "paused"
    STOPPING = "stopping"
    FAULTED = "faulted"


@dataclass(frozen=True, slots=True)
class SourceRef:
    """Where a setting was written. ``file`` is relative to its root, with forward slashes; line and column from 1."""

    file: str
    line: int
    column: int = 1

    def __str__(self) -> str:
        return f"{self.file}:{self.line}"


@dataclass(frozen=True, slots=True)
class Epochs:
    """266 §4. An intent made under one value is stale once that value moves on."""

    generation: int = 0
    session: int = 0
    map: int = 0
    control: int = 0
    profile: int = 0
    access: int = 0


# --- what was seen -----------------------------------------------------------------------------


@dataclass(frozen=True, slots=True)
class SelfState:
    name: str | None = None
    # male or female.
    sex: str | None = None
    job_id: int | None = None
    job_name: str | None = None
    base_level: int | None = None
    job_level: int | None = None
    base_exp: int | None = None
    job_exp: int | None = None
    hp: int | None = None
    max_hp: int | None = None
    sp: int | None = None
    max_sp: int | None = None
    ap: int | None = None
    max_ap: int | None = None
    weight: int | None = None
    max_weight: int | None = None
    zeny: int | None = None
    # Zeny in the bank; None: nobody has asked since the login.
    bank: int | None = None
    map: str | None = None
    cell: Cell | None = None
    alive: bool | None = None
    sitting: bool | None = None
    casting: bool | None = None
    spirits: int | None = None
    # EFST ids, sorted. None: not known; (): known to have none.
    statuses: tuple[int, ...] | None = None
    # Names from config.models.Mount.
    mounts: tuple[str, ...] | None = None
    # None: an older client, which does not tell.
    falcon: bool | None = None
    # It runs beside us. None: an older client.
    warg: bool | None = None
    weapon_broken: bool | None = None
    # Item id of the equipped ammunition; 0: none.
    ammo_item_id: int | None = None
    # From here on: 266 §13, only a live source fills them.
    key: str | None = None
    base_exp_next: int | None = None
    job_exp_next: int | None = None
    moving: bool | None = None
    cast_skill: int | None = None
    cast_ends_at_ms: int | None = None
    # Unit key the client keeps attacking.
    attack_target: str | None = None
    attack_range: int | None = None
    status_points: int | None = None
    # Of a fourth job, for "pow" and the like; None: no such points, or not told.
    trait_points: int | None = None
    skill_points: int | None = None
    # "str", "agi", ..., and the traits of a fourth job, to (base, bonus, points the next one costs).
    stats: dict[str, tuple[int, int, int]] | None = None
    # No skill before this time (after-cast delay).
    global_ready_at_ms: int | None = None
    # EFST id to its end; an id missing here has no known end.
    status_ends_at_ms: dict[int, int] = field(default_factory=dict)


class UnitKind(StrEnum):
    MONSTER = "monster"
    PLAYER = "player"
    NPC = "npc"
    WARP = "warp"
    COMPANION = "companion"
    OTHER = "other"


@dataclass(frozen=True, slots=True)
class Unit:
    """A unit in sight. ``key`` is "unitId:firstSeenSeq" (266 §5), only good inside its session and map."""

    key: str
    kind: UnitKind
    cell: Cell
    # Monster (class) id; None for other kinds.
    class_id: int | None = None
    name: str | None = None
    hp: int | None = None
    max_hp: int | None = None
    alive: bool = True
    casting: bool = False
    element: str | None = None
    race: str | None = None
    size: str | None = None
    # Evidence, not hidden server state (263 §6.1): it hit us or our party lately.
    attacking_us: bool = False
    # Another party is fighting it. None: cannot tell, which counts as "do not take it".
    engaged_by_others: bool | None = False
    party_member: bool = False
    statuses: tuple[int, ...] | None = None
    # Line of sight and a walkable path from our cell; None: not asked yet.
    in_sight_line: bool | None = None
    path_cells: int | None = None
    # A companion of ours.
    own: bool = False
    level: int | None = None
    boss: bool | None = None
    # Where it is walking to.
    heading: Cell | None = None
    cast_skill: int | None = None
    cast_ends_at_ms: int | None = None
    # Unit key or "self".
    cast_target: str | None = None
    cast_cell: Cell | None = None
    # Of a player; None: not told.
    sitting: bool | None = None


@dataclass(frozen=True, slots=True)
class GroundItem:
    key: str
    item_id: int
    cell: Cell
    amount: int = 1
    name: str | None = None
    # We may take it. None: not known.
    ours: bool | None = None
    # As in BagItem. The weight limit cannot be checked without it (263 §11).
    category: str | None = None
    unit_weight: int | None = None


# CARD0_CREATE of rAthena (src/map/itemdb.hpp): made for the character whose number follows.
SIGNED = 0x00FE


@dataclass(frozen=True, slots=True)
class BagItem:
    index: int
    item_id: int
    amount: int
    fingerprint: str
    name: str | None = None
    # Item type as in config.models (card, healing, ammo, ...).
    category: str | None = None
    unit_weight: int | None = None
    equipped: bool = False
    # When the item can be used again; None: no known delay.
    ready_at_ms: int | None = None
    # Bit masks: the places it is worn in now, and those it could be worn in (wearSlots and equipSlots of the protocol).
    worn_in: int | None = None
    fits_in: int | None = None
    identified: bool | None = None
    damaged: bool | None = None
    refine: int | None = None
    cards: tuple[int, ...] | None = None
    # How many random options it has.
    options: int | None = None
    bound: bool | None = None
    favorite: bool | None = None
    # Graded or rented: no shop gets it. None: the game did not say.
    grade: int | None = None
    rented: bool | None = None
    # How many cards it can take in all; those in it are ``cards``. None: the client has no such table.
    slots: int | None = None

    @property
    def has_cards(self) -> bool:
        """What a quest gives may be signed for us, and the name lies where the cards do. Seen live: an Oboro put the
        weapon of its new job into the storage, and went on with the knife of the ninjas."""
        return any(self.cards or ()) and (self.cards or ())[0] != SIGNED

    def args(self, amount: int | None = None) -> dict[str, JsonValue]:
        """For an operation on this very stack. The game refuses it when something else has come to lie there."""
        found: dict[str, JsonValue] = {"index": self.index, "item_id": self.item_id, "fingerprint": self.fingerprint}
        return found if amount is None else {**found, "amount": amount}


class SkillTarget(StrEnum):
    PASSIVE = "passive"
    SELF = "self"
    ENEMY = "enemy"
    FRIEND = "friend"
    GROUND = "ground"


@dataclass(frozen=True, slots=True)
class SkillState:
    """A learned skill. A skill not in Frame.skills is not learned."""

    skill_id: int
    level: int
    target: SkillTarget
    name: str | None = None
    sp_cost: int | None = None
    hp_cost: int | None = None
    ap_cost: int | None = None
    range_cells: int | None = None
    # Cells around the target it also hits; 0: one target.
    splash_cells: int = 0
    cast_ms: int | None = None
    ready_at_ms: int | None = None
    max_level: int | None = None
    upgradable: bool | None = None


# --- the rest of the game, filled by a live source only (266 §13) ---------------------------------


@dataclass(frozen=True, slots=True)
class Hazard:
    """One cell of a ground skill."""

    key: str
    cell: Cell
    skill_id: int | None = None
    owner: str | None = None
    # None: not known whose it is.
    hostile: bool | None = None


@dataclass(frozen=True, slots=True)
class PartyMember:
    # The character id.
    key: str
    name: str
    job_id: int | None = None
    level: int | None = None
    map: str | None = None
    cell: Cell | None = None
    hp: int | None = None
    max_hp: int | None = None
    online: bool | None = None
    leader: bool = False
    alive: bool | None = None
    # Its key in Frame.units while in sight.
    unit_key: str | None = None
    is_self: bool = False


@dataclass(frozen=True, slots=True)
class PartyInfo:
    # None: we are in no party.
    name: str | None = None
    # How experience is shared: even or each; None: the server has not told.
    exp: str | None = None
    # The party that asks us to join. The game does not say who asked.
    invitation: str | None = None
    # How what is picked up is shared: even (it goes round) or each; None: not told, or a client that cannot set it
    # (nor leave a party) for us.
    items: str | None = None


@dataclass(frozen=True, slots=True)
class PetState:
    name: str | None = None
    hunger: int | None = None
    intimacy: int | None = None
    food_item_id: int | None = None


@dataclass(frozen=True, slots=True)
class HelperState:
    """A homunculus or a mercenary."""

    key: str | None = None
    name: str | None = None
    hunger: int | None = None
    hp: int | None = None
    max_hp: int | None = None
    sp: int | None = None
    max_sp: int | None = None
    alive: bool | None = None
    vaporized: bool | None = None
    food_item_id: int | None = None


@dataclass(frozen=True, slots=True)
class QuestObjective:
    count: int
    need: int
    monster_id: int | None = None
    item_id: int | None = None
    name: str | None = None


@dataclass(frozen=True, slots=True)
class Quest:
    quest_id: int
    title: str | None = None
    complete: bool | None = None
    objectives: tuple[QuestObjective, ...] = ()
    # When its time is over, by our clock. None: it has none.
    ends_at_ms: int | None = None


@dataclass(frozen=True, slots=True)
class NavState:
    active: bool = False
    phase: str | None = None
    map: str | None = None
    cell: Cell | None = None
    message: str | None = None
    # How far it is on foot, in all and on this map. None: unknown, or a client from before 2026-12-26.
    cells: int | None = None
    leg_cells: int | None = None


@dataclass(frozen=True, slots=True)
class DialogState:
    open: bool = False
    npc: str | None = None
    npc_name: str | None = None
    # Goes up each time the content changes.
    step: int = 0
    # next, close, menu, number, text, waiting
    kind: str | None = None
    text: str = ""
    options: tuple[str, ...] = ()
    # The same as the server wrote it, before the client put it into the player's language. Options only of a menu.
    server_text: str = ""
    server_options: tuple[str, ...] = ()


@dataclass(frozen=True, slots=True)
class ChatRoom:
    """One that an NPC keeps, where people wait for their turn."""

    room_id: int
    title: str
    users: int = 0
    limit: int = 0
    # A password is asked for.
    locked: bool = False


@dataclass(frozen=True, slots=True)
class ShopCost:
    """What a barter shop wants for one piece of a row, beside the Zeny."""

    item_id: int
    amount: int
    name: str | None = None
    # At least this level. 0: any, or just +0 - the server's packet does not tell the two apart.
    refine: int = 0


@dataclass(frozen=True, slots=True)
class ShopRow:
    item_id: int
    price: int
    name: str | None = None
    # Bag index of a thing we could sell; None in a buying list.
    index: int | None = None
    stock: int | None = None
    # Of a buying list, in 0.1: the bag tells it only of what is there already.
    unit_weight: int | None = None
    # Only of a barter shop: the number of the row, how far the thing is refined, and what it costs beside ``price``.
    row: int | None = None
    refine: int | None = None
    cost: tuple[ShopCost, ...] = ()


@dataclass(frozen=True, slots=True)
class ShopState:
    open: bool = False
    shop_key: str | None = None
    revision: int = 0
    # choose, buy, sell, barter
    mode: str | None = None
    rows: tuple[ShopRow, ...] = ()
    sell_rows: tuple[ShopRow, ...] = ()


@dataclass(frozen=True, slots=True)
class StorageState:
    open: bool = False
    # personal, guild, other
    kind: str | None = None
    used: int | None = None
    max: int | None = None
    items: tuple[BagItem, ...] = ()


@dataclass(frozen=True, slots=True)
class RefineMaterial:
    item_id: int
    # The fee of one try.
    zeny: int
    # Per cent, as the server tells it.
    chance: int
    name: str | None = None


@dataclass(frozen=True, slots=True)
class RefineState:
    """The refining window of an NPC. What a failure does is not told by the server: rAthena db/re/refine.yml."""

    open: bool = False
    # Goes up with each list of materials: after ``refine_put``, and after each try that has left the thing whole.
    revision: int = 0
    # The thing that lies in it; None: nothing yet, or it broke.
    index: int | None = None
    item_id: int | None = None
    # The server has no materials for it: at the end of its way, or not to be refined at all.
    cannot_refine: bool = False
    materials: tuple[RefineMaterial, ...] = ()
    # Blacksmith Blessings (6635) that one safe try takes; 0: it cannot be made safe at this level.
    blessing: int = 0


@dataclass(frozen=True, slots=True)
class ItemPick:
    """A list of things of the bag, one of which is to be picked. Until it is answered the server casts nothing else."""

    # identify, egg, card, refine, repair
    kind: str
    indexes: tuple[int, ...] = ()


@dataclass(frozen=True, slots=True)
class MakeList:
    """A list of things to make, or to make arrows of. The same lock as with ``ItemPick``."""

    # arrow, produce, cooking
    kind: str
    # Item ids: for arrows what they are made of, else what can be made.
    items: tuple[int, ...] = ()


@dataclass(frozen=True, slots=True)
class CharSlot:
    slot: int
    name: str
    job_id: int | None = None
    base_level: int | None = None
    job_level: int | None = None
    map: str | None = None


@dataclass(frozen=True, slots=True)
class LoginState:
    # login, servers, pin_pad, chars, create, busy, entering
    stage: str
    # (index, name)
    servers: tuple[tuple[int, str], ...] = ()
    slots: tuple[CharSlot, ...] = ()
    max_slots: int | None = None
    error: str | None = None
    pin_action: str | None = None


class ActionKind(StrEnum):
    """The ``kind`` of action.submit. Arguments, permission and settlement of each: 266 §15."""

    MOVE_TO = "move_to"
    ATTACK = "attack"
    STOP_ATTACK = "stop_attack"
    CAST_UNIT = "cast_unit"
    CAST_GROUND = "cast_ground"
    USE_ITEM = "use_item"
    PICK_UP = "pick_up"
    SET_SITTING = "set_sitting"
    EQUIP_AMMO = "equip_ammo"
    EQUIP = "equip"
    UNEQUIP = "unequip"
    DISMOUNT = "dismount"
    IDENTIFY = "identify"
    PICK_CANCEL = "pick_cancel"
    MAKE = "make"
    MAKE_CANCEL = "make_cancel"
    REFINE_PUT = "refine_put"
    REFINE_DO = "refine_do"
    REFINE_CLOSE = "refine_close"
    CARD_INSERT = "card_insert"
    TELEPORT = "teleport"
    RESPAWN = "respawn"
    NAVIGATE = "navigate"
    CANCEL_NAVIGATION = "cancel_navigation"
    DIALOG_TALK = "dialog_talk"
    DIALOG_NEXT = "dialog_next"
    DIALOG_CLOSE = "dialog_close"
    DIALOG_CHOOSE = "dialog_choose"
    DIALOG_NUMBER = "dialog_number"
    DIALOG_TEXT = "dialog_text"
    ROOM_ENTER = "room_enter"
    ROOM_LEAVE = "room_leave"
    PARTY_CREATE = "party_create"
    PARTY_SHARE = "party_share"
    PARTY_INVITE = "party_invite"
    PARTY_ANSWER = "party_answer"
    PARTY_LEAVE = "party_leave"
    SHOP_OPEN = "shop_open"
    SHOP_BUY = "shop_buy"
    SHOP_SELL = "shop_sell"
    SHOP_CLOSE = "shop_close"
    BARTER_BUY = "barter_buy"
    REPAIR = "repair"
    STORAGE_PUT = "storage_put"
    STORAGE_TAKE = "storage_take"
    STORAGE_CLOSE = "storage_close"
    # The account's own vault (Ctrl+B): from everywhere, without an NPC.
    BANK_LOOK = "bank_look"
    BANK_DEPOSIT = "bank_deposit"
    BANK_WITHDRAW = "bank_withdraw"
    CART_PUT = "cart_put"
    CART_TAKE = "cart_take"
    CART_TO_STORAGE = "cart_to_storage"
    STORAGE_TO_CART = "storage_to_cart"
    ALLOCATE_STAT = "allocate_stat"
    ALLOCATE_SKILL = "allocate_skill"
    PET_FEED = "pet_feed"
    HOMUNCULUS_FEED = "homunculus_feed"
    HOMUNCULUS_REST = "homunculus_rest"
    MERCENARY_DISMISS = "mercenary_dismiss"
    COMPANION_ATTACK = "companion_attack"


class TicketState(StrEnum):
    """261 §5; NoOp from 266 §7."""

    PROPOSED = "Proposed"
    QUEUED = "Queued"
    APPROACHING = "Approaching"
    SENT = "Sent"
    CONFIRMED = "Confirmed"
    DISPATCHED = "Dispatched"
    NO_OP = "NoOp"
    REJECTED = "Rejected"
    CANCELLED = "Cancelled"
    TIMED_OUT = "TimedOut"
    # Sent, result not known: keeps its lock until reconciled. Never resend (266 §7.4).
    UNKNOWN = "Unknown"


#: States after which a ticket holds nothing any more. TIMED_OUT is not here: it was sent or not is still open.
FINAL_STATES: frozenset[TicketState] = frozenset(
    {
        TicketState.CONFIRMED,
        TicketState.DISPATCHED,
        TicketState.NO_OP,
        TicketState.REJECTED,
        TicketState.CANCELLED,
    }
)


@dataclass(frozen=True, slots=True)
class Ticket:
    operation_id: str
    ticket_id: str
    kind: ActionKind
    state: TicketState
    args: dict[str, JsonValue] = field(default_factory=dict)
    created_ms: int = 0
    updated_ms: int = 0
    expires_ms: int | None = None
    reason: str | None = None
    # What came of it, as the game tells it with the end of some kinds (266 §15): {"result": "broken", "spent": 2000}.
    # Empty: nothing told, an older client too.
    result: dict[str, JsonValue] = field(default_factory=dict)

    @property
    def open(self) -> bool:
        return self.state not in FINAL_STATES


@dataclass(frozen=True, slots=True)
class GameEvent:
    """``type`` as 263 §4 names them: UnitSeen, UnitLost, DamageObserved, Death, ManualTakeover, ..."""

    seq: int
    type: str
    at_ms: int
    key: str | None = None
    data: dict[str, JsonValue] = field(default_factory=dict)


@dataclass(frozen=True, slots=True)
class Frame:
    """One whole, already checked view of the game. Sources never hand out a half-applied one."""

    index: int
    now_ms: int
    epochs: Epochs
    self: SelfState
    units: tuple[Unit, ...] = ()
    ground_items: tuple[GroundItem, ...] = ()
    bag: tuple[BagItem, ...] = ()
    skills: tuple[SkillState, ...] = ()
    # Only the events since the frame before.
    events: tuple[GameEvent, ...] = ()
    # Tickets whose state changed since the frame before.
    tickets: tuple[Ticket, ...] = ()
    # When the data was seen; now_ms - observed_ms is its age.
    observed_ms: int = 0
    connected: bool = True
    # False: a gap or a resync is going on. Do not act on it.
    complete: bool = True
    # From here on: None means "not read" (no permission, or the client cannot tell), never "there is none".
    # login or map; None: a source without scenes, taken as map.
    scene: str | None = None
    login: LoginState | None = None
    # npc_dialog, shop, storage, trade, item_pick, make_list, refine, other
    blocking_window: str | None = None
    item_pick: ItemPick | None = None
    make_list: MakeList | None = None
    # None too with a client from before 2026-12-29.
    refine: RefineState | None = None
    hazards: tuple[Hazard, ...] | None = None
    party: tuple[PartyMember, ...] | None = None
    party_info: PartyInfo | None = None
    pet: PetState | None = None
    homunculus: HelperState | None = None
    mercenary: HelperState | None = None
    quests: tuple[Quest, ...] | None = None
    nav: NavState | None = None
    dialog: DialogState | None = None
    # The waiting rooms in sight, and whether we sit in a chat room.
    rooms: tuple[ChatRoom, ...] | None = None
    in_room: bool | None = None
    shop: ShopState | None = None
    storage: StorageState | None = None
    has_cart: bool | None = None
    cart: tuple[BagItem, ...] | None = None
    # The player's own clock, in minutes since the midnight before Monday. The controller puts it in, so that a replay
    # has it too.
    local_minute: int | None = None
    # Sections of 266 §13 that could not be read. For the parts above that cannot be None (units, ground_items, bag,
    # skills, self) this tells "not known" from "there is none". Empty for a source that shows everything.
    unread: tuple[str, ...] = ()
    # False: the map is still being loaded and the client sends nothing yet. None: the source does not say.
    ready: bool | None = None
    # Zeny that the player's limits in the game still allow, all together and in one payment. None: not told.
    pay_left: int | None = None
    pay_once: int | None = None


# --- what is wanted ----------------------------------------------------------------------------


class Priority(StrEnum):
    """Highest first: the order of 263 §5."""

    DANGER = "danger"
    CRITICAL = "critical"
    RECOVERY = "recovery"
    SUPPORT = "support"
    BUFF = "buff"
    COMBAT = "combat"
    LOOT = "loot"
    MOVE = "move"


@dataclass(frozen=True, slots=True)
class Intent:
    kind: ActionKind
    args: dict[str, JsonValue]
    priority: Priority
    # For people, in Traditional Chinese: "白色藥水 × 1".
    label: str
    # Why, with the numbers: "42% < 45%，剩 12 瓶".
    reason: str
    epochs: Epochs
    ttl_ms: int = 500
    # The rule it came from.
    source: SourceRef | None = None
    # What it will use up: "sp", "hp", "ap", "zeny" or "item:<id>" to an amount.
    cost: dict[str, int] = field(default_factory=dict)


@dataclass(frozen=True, slots=True)
class Skipped:
    """A rule that was looked at and passed over (264 §5)."""

    label: str
    reason: str
    source: SourceRef | None = None
    # Nothing changes until the player does something: said in the log too, and in the window in the game.
    loud: bool = False


@dataclass(frozen=True, slots=True)
class Decision:
    frame_index: int
    now_ms: int
    intent: Intent | None
    # When there is no intent: why nothing is done.
    reason: str
    skipped: tuple[Skipped, ...] = ()
    # The unit fought now, if any.
    target_key: str | None = None
    # Set when the run must pause or stop: "death", "manual_takeover", "goal_reached", "no_supply", ...
    halt: str | None = None
    # Go on with this profile: the character has become what it was made for (job_change.then).
    profile: str | None = None
    # Operations whose end nobody can tell any more, and whether the game shows that they went through.
    settled: tuple[tuple[str, bool], ...] = ()
