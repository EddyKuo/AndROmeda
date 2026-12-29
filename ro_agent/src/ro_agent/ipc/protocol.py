"""The messages of 266. What we read may hold fields we do not know; what we send may not."""

from __future__ import annotations

from typing import Annotated, Any, Final, Literal

from pydantic import BaseModel, BeforeValidator, ConfigDict, Field, ValidationError
from pydantic.alias_generators import to_camel

from ro_agent.engine.types import ActionKind, Epochs, JsonValue
from ro_agent.ipc.errors import IpcError

PROTOCOL_VERSION: Final = 1
CLIENT_API_MAJOR: Final = 1

Count = Annotated[int, Field(ge=0, le=2**53 - 1)]
# The host's clock may give fractions.
Ms = Annotated[int, BeforeValidator(lambda value: round(value) if isinstance(value, float) else value)]


class In(BaseModel):
    model_config = ConfigDict(extra="ignore", frozen=True, alias_generator=to_camel, populate_by_name=True)


class Out(BaseModel):
    model_config = ConfigDict(
        extra="forbid",
        frozen=True,
        strict=True,
        alias_generator=to_camel,
        populate_by_name=True,
        hide_input_in_errors=True,
    )

    def wire(self) -> dict[str, Any]:
        return self.model_dump(mode="json", by_alias=True, exclude_none=True)


# --- received ----------------------------------------------------------------------------------


class ApiVersion(In):
    major: Count
    minor: Count = 0


class Limits(In):
    request_bytes: Annotated[int, Field(ge=1024)] = 65_536
    response_bytes: Annotated[int, Field(ge=1024)] = 1_048_576
    max_pending: Annotated[int, Field(ge=1)] = 16
    max_batch: Annotated[int, Field(ge=1)] = 128
    max_wait_ms: Count = 100
    lease_ms: Annotated[int, Field(ge=50)] = 1000
    dedup_window_ms: Count = 600_000


class EpochFields(In):
    """Whatever a message says about the epochs; None: it does not say."""

    generation: Count | None = None
    session_epoch: Count | None = None
    map_epoch: Count | None = None
    control_epoch: Count | None = None
    profile_epoch: Count | None = None
    access_epoch: Count | None = None


class LeaseReply(EpochFields):
    """What the player's limits in the game still allow, all together and in one payment. None: an older game."""

    pay_left: Count | None = None
    pay_once: Count | None = None


class TicketSummary(In):
    operation_id: str
    ticket_id: str = ""
    kind: str = ""
    args: dict[str, JsonValue] = {}
    state: str
    reason: str | None = None
    created_ms: Ms | None = None
    updated_ms: Ms | None = None
    expires_ms: Ms | None = None
    result: dict[str, JsonValue] | None = None


class Hello(EpochFields):
    protocol_version: Count
    client_api: ApiVersion
    host_pid: Count | None = None
    plugin_id: str
    generation: Count
    mode: str = "observe"
    granted_permissions: frozenset[str] = frozenset()
    capabilities: frozenset[str] = frozenset()
    catalog_version: str = "none"
    pending_operations: tuple[TicketSummary, ...] = ()
    limits: Limits = Limits()
    config_dir: str | None = None
    state_dir: str | None = None
    preset_dir: str | None = None
    read_only_storage: bool = False

    def can(self, name: str) -> bool:
        """``name``: a method, "section:<name>" or "action:<kind>"."""
        return name in self.capabilities


class SectionReply(In):
    mode: Literal["full", "delta", "unchanged"]
    revision: Count = 0
    base_revision: Count | None = None
    # full; None: the host has nothing to show now, which is not the same as "empty".
    data: dict[str, Any] | None = None
    removed: list[str] = []
    upsert: dict[str, Any] = {}


class EventMessage(In):
    seq: Count
    type: str
    at_ms: Ms | None = None
    key: str | None = None
    data: dict[str, JsonValue] | None = None


class SyncReply(EpochFields):
    """api.snapshot, api.poll_tick and api.page."""

    stream_id: str
    session_epoch: Count
    map_epoch: Count
    access_epoch: Count
    frame: Count = 0
    event_seq: Count
    now_ms: Ms | None = None
    sections: dict[str, SectionReply] = {}
    events: list[EventMessage] = []
    tickets: list[TicketSummary] = []
    snapshot_id: str | None = None
    next_cursor: str | int | None = None


class CommitReply(EpochFields):
    status: str
    mode: str | None = None


# --- sent --------------------------------------------------------------------------------------

XY = Annotated[list[int], Field(min_length=2, max_length=2)]
Name = Annotated[str, Field(min_length=1, max_length=256)]
Tone = Literal["normal", "good", "warn", "bad", "dim"]
Domain = Literal["item", "monster", "skill", "status", "map"]


class Nothing(Out): ...


class Snapshot(Out):
    sections: list[str]


class PollTick(Out):
    stream_id: str
    after_event_seq: Count
    wait_ms: Count
    sections: list[str]
    known_revisions: dict[str, int]
    control_epoch: Count | None = None


class Page(Out):
    snapshot_id: str
    cursor: str | int


class NameQuery(Out):
    key: str
    domain: Domain
    query: int | str


class ResolveName(Out):
    requests: list[NameQuery]


class CatalogQuery(Out):
    domain: Domain
    ids: list[int | str]


class PathQuery(Out):
    map_epoch: Count
    from_: XY = Field(alias="from")
    to: XY
    max_nodes: Count | None = None
    avoid_warps: bool | None = None


class LosQuery(Out):
    map_epoch: Count
    from_: XY = Field(alias="from")
    to: XY
    range: Count | None = None


class ControlEpoch(Out):
    control_epoch: Count


class ProfileCommit(Out):
    expected_profile_epoch: Count
    candidate_id: Name
    mode: Literal["observe", "active"]
    permissions: list[str]
    summary: str


class ProfileStatus(Out):
    candidate_id: str | None = None


class ActionCheck(Out):
    generation: Count
    session_epoch: Count
    map_epoch: Count
    control_epoch: Count
    profile_epoch: Count
    access_epoch: Count
    ttl_ms: Annotated[int, Field(ge=1, le=60_000)]
    kind: str
    args: dict[str, JsonValue]
    reason: str | None = None


class ActionSubmit(ActionCheck):
    operation_id: Name


class ActionLookup(Out):
    operation_id: str | None = None
    ticket_id: str | None = None


class Login(Out):
    user: str | None = None
    password: str | None = None


class ServerIndex(Out):
    index: Count


class Pin(Out):
    pin: str


class Slot(Out):
    slot: Count


class CharCreate(Out):
    slot: Count
    name: Name
    race: Literal["human", "doram"]
    sex: Literal["male", "female"]
    hair_style: Count
    hair_color: Count


class PanelControl(Out):
    id: Name
    type: Literal["button", "select", "toggle"]
    label: str
    options: list[str] | None = None


class RegisterPanel(Out):
    panel_id: Name
    title: str
    controls: list[PanelControl]


class TextRow(Out):
    type: Literal["text"]
    text: str
    tone: Tone = "normal"


class PairRow(Out):
    type: Literal["pair"]
    label: str
    value: str
    tone: Tone = "normal"


class BarRow(Out):
    type: Literal["bar"]
    label: str
    value: int | float
    max: int | float
    tone: Tone = "normal"


class TableRow(Out):
    type: Literal["table"]
    columns: list[str]
    rows: list[list[str]]


class ControlsRow(Out):
    type: Literal["controls"]
    ids: list[str]


PanelRow = Annotated[TextRow | PairRow | BarRow | TableRow | ControlsRow, Field(discriminator="type")]


class UpdatePanel(Out):
    panel_id: Name
    revision: Count
    rows: list[PanelRow]
    # What the selects and toggles stand at.
    values: dict[str, bool | str] | None = None


class Mark(Out):
    shape: Literal["cell", "circle", "path"]
    x: Count | None = None
    y: Count | None = None
    radius: Count | None = None
    label: str | None = None
    cells: list[XY] | None = None
    tone: Tone = "normal"


class PublishOverlay(Out):
    map_epoch: Count
    marks: list[Mark]


class RegisterCommand(Out):
    name: Name
    help: str


class RegisterAction(Out):
    action_id: Name
    label: str
    default_key: str | None = None


#: Every command that we use. Anything else is refused here: there is no way to delete a character, to chat or to trade.
COMMANDS: Final[dict[str, type[Out]]] = {
    "api.snapshot": Snapshot,
    "api.poll_tick": PollTick,
    "api.page": Page,
    "query.resolve_name": ResolveName,
    "query.catalog": CatalogQuery,
    "query.path": PathQuery,
    "query.los": LosQuery,
    "action.check": ActionCheck,
    "action.submit": ActionSubmit,
    "action.lookup": ActionLookup,
    "action.cancel": ActionLookup,
    "action.pending": Nothing,
    "control.acquire": Nothing,
    "control.heartbeat": ControlEpoch,
    "control.release": ControlEpoch,
    "profile.commit": ProfileCommit,
    "profile.status": ProfileStatus,
    "session.login": Login,
    "session.select_server": ServerIndex,
    "session.submit_pin": Pin,
    "char.select": Slot,
    "char.create": CharCreate,
    "ui.register_panel": RegisterPanel,
    "ui.update_panel": UpdatePanel,
    "ui.publish_overlay": PublishOverlay,
    "cmd.register": RegisterCommand,
    "input.register_action": RegisterAction,
}


def params_for(cmd: str, params: dict[str, Any]) -> dict[str, Any]:
    """Checked and in camelCase. The error names the field, never its value: it may be a password."""
    model = COMMANDS.get(cmd)
    if model is None:
        raise IpcError("Unsupported", f"協定沒有「{cmd}」這個命令", sent=False)
    return _checked(model, params, cmd).wire()


def _checked(model: type[Out], values: dict[str, Any], what: str) -> Out:
    try:
        return model.model_validate(values)
    except ValidationError as error:
        first = error.errors(include_url=False, include_input=False, include_context=False)[0]
        where = ".".join(str(part) for part in first["loc"])
        raise IpcError("InvalidParams", f"{what} 的「{where}」不正確", detail=f"{what}.{where}", sent=False) from None


# --- action.submit args, 266 §15 ---------------------------------------------------------------


class AtCell(Out):
    x: Count
    y: Count


class Sitting(Out):
    sitting: bool


class Target(Out):
    target: Name


class CastUnit(Target):
    skill_id: Count
    level: Annotated[int, Field(ge=1)]


class MoveTo(AtCell):
    #: The longest way round that is still walked; None: any.
    max_steps: Count | None = None


class CastGround(AtCell):
    skill_id: Count
    level: Annotated[int, Field(ge=1)]


class BagKey(Out):
    index: Count
    item_id: Count
    fingerprint: Name


class BagAmount(BagKey):
    amount: Annotated[int, Field(ge=1)]


class UseItem(BagKey):
    amount: Annotated[int, Field(ge=1, le=1)] = 1
    #: What the skill that it casts is for: a unit, or a cell. Not said otherwise: an older client knows neither.
    target: Name | None = None
    x: Count | None = None
    y: Count | None = None


class Dismount(Out):
    #: The falcon and the cart too. Not said otherwise: an older client does not know the word.
    all: Literal[True] | None = None


class Zeny(Out):
    zeny: Annotated[int, Field(ge=1)]


class GroundKey(Out):
    key: Name


class Teleport(Out):
    choice: Literal["random", "save"]


class Navigate(AtCell):
    map: Name
    max_zeny: Count = 0


class Step(Out):
    step: Count


class Choose(Step):
    option: Count
    text: str


class Number(Step):
    value: int


class Text(Step):
    text: str


class Make(Out):
    item: Annotated[int, Field(ge=1)]


class RoomKey(Out):
    room: Count


class PartyName(Out):
    name: Name


class PartyShare(Out):
    exp: Literal["even", "each"]
    # Left out: it stays as it is. Older hosts know no such key.
    items: Literal["even", "each"] | None = None


class PartyLeave(Out):
    party: Name


class PartyAnswer(Out):
    party: Name
    accept: bool


class ShopOpen(Out):
    shop_key: Name
    mode: Literal["buy", "sell"]


class BuyLine(Out):
    item_id: Count
    amount: Annotated[int, Field(ge=1)]
    unit_price: Count


class ShopBuy(Out):
    shop_key: Name
    revision: Count
    items: Annotated[list[BuyLine], Field(min_length=1)]
    max_total: Count


class ShopSell(Out):
    shop_key: Name
    revision: Count
    items: Annotated[list[BagAmount], Field(min_length=1)]


class BarterLine(Out):
    row: Count
    item_id: Count
    amount: Annotated[int, Field(ge=1)]


class BarterBuy(Out):
    shop_key: Name
    revision: Count
    rows: Annotated[list[BarterLine], Field(min_length=1)]
    max_total: Count


class RefineDo(BagKey):
    material: Annotated[int, Field(ge=1)]
    blessing: bool = False
    max_total: Count


class CardInsert(BagKey):
    """The bag key is that of the gear."""

    card_index: Count
    card_item_id: Annotated[int, Field(ge=1)]


class Repair(Target):
    max_total: Count


class AllocateStat(Out):
    stat: Literal["str", "agi", "vit", "int", "dex", "luk", "pow", "sta", "wis", "spl", "con", "crt"]
    amount: Annotated[int, Field(ge=1)]


class AllocateSkill(Out):
    skill_id: Count


class CompanionAttack(Target):
    which: Literal["homunculus", "mercenary"]


ACTION_ARGS: Final[dict[ActionKind, type[Out]]] = {
    ActionKind.MOVE_TO: MoveTo,
    ActionKind.SET_SITTING: Sitting,
    ActionKind.ATTACK: Target,
    ActionKind.STOP_ATTACK: Nothing,
    ActionKind.CAST_UNIT: CastUnit,
    ActionKind.CAST_GROUND: CastGround,
    ActionKind.USE_ITEM: UseItem,
    ActionKind.PICK_UP: GroundKey,
    ActionKind.EQUIP_AMMO: BagKey,
    ActionKind.EQUIP: BagKey,
    ActionKind.UNEQUIP: BagKey,
    ActionKind.DISMOUNT: Dismount,
    ActionKind.IDENTIFY: BagKey,
    ActionKind.PICK_CANCEL: Nothing,
    ActionKind.MAKE: Make,
    ActionKind.MAKE_CANCEL: Nothing,
    ActionKind.REFINE_PUT: BagKey,
    ActionKind.REFINE_DO: RefineDo,
    ActionKind.REFINE_CLOSE: Nothing,
    ActionKind.CARD_INSERT: CardInsert,
    ActionKind.TELEPORT: Teleport,
    ActionKind.RESPAWN: Nothing,
    ActionKind.NAVIGATE: Navigate,
    ActionKind.CANCEL_NAVIGATION: Nothing,
    ActionKind.DIALOG_TALK: Target,
    ActionKind.DIALOG_NEXT: Step,
    ActionKind.DIALOG_CLOSE: Step,
    ActionKind.DIALOG_CHOOSE: Choose,
    ActionKind.DIALOG_NUMBER: Number,
    ActionKind.DIALOG_TEXT: Text,
    ActionKind.ROOM_ENTER: RoomKey,
    ActionKind.ROOM_LEAVE: Nothing,
    ActionKind.PARTY_CREATE: PartyName,
    ActionKind.PARTY_SHARE: PartyShare,
    ActionKind.PARTY_INVITE: PartyName,
    ActionKind.PARTY_ANSWER: PartyAnswer,
    ActionKind.PARTY_LEAVE: PartyLeave,
    ActionKind.SHOP_OPEN: ShopOpen,
    ActionKind.SHOP_BUY: ShopBuy,
    ActionKind.SHOP_SELL: ShopSell,
    ActionKind.SHOP_CLOSE: Nothing,
    ActionKind.BARTER_BUY: BarterBuy,
    ActionKind.REPAIR: Repair,
    ActionKind.STORAGE_PUT: BagAmount,
    ActionKind.STORAGE_TAKE: BagAmount,
    ActionKind.STORAGE_CLOSE: Nothing,
    ActionKind.BANK_LOOK: Nothing,
    ActionKind.BANK_DEPOSIT: Zeny,
    ActionKind.BANK_WITHDRAW: Zeny,
    ActionKind.CART_PUT: BagAmount,
    ActionKind.CART_TAKE: BagAmount,
    ActionKind.CART_TO_STORAGE: BagAmount,
    ActionKind.STORAGE_TO_CART: BagAmount,
    ActionKind.ALLOCATE_STAT: AllocateStat,
    ActionKind.ALLOCATE_SKILL: AllocateSkill,
    ActionKind.PET_FEED: Nothing,
    ActionKind.HOMUNCULUS_FEED: Nothing,
    ActionKind.HOMUNCULUS_REST: Nothing,
    ActionKind.MERCENARY_DISMISS: Nothing,
    ActionKind.COMPANION_ATTACK: CompanionAttack,
}
#: Kept in the ticket for the statistics, but not part of the action.
_NOT_SENT = {ActionKind.PICK_UP: frozenset({"item_id", "amount"})}


def action_args(kind: ActionKind, args: dict[str, JsonValue]) -> dict[str, Any]:
    wanted = {key: value for key, value in args.items() if key not in _NOT_SENT.get(kind, ())}
    return _checked(ACTION_ARGS[kind], wanted, kind.value).wire()


def newer(now: Epochs, seen: EpochFields) -> Epochs:
    """Epochs only go up within a generation: a late reply cannot take one back."""
    if seen.generation is not None and seen.generation != now.generation:
        now = Epochs(generation=seen.generation)
    return Epochs(
        now.generation,
        max(now.session, seen.session_epoch or 0),
        max(now.map, seen.map_epoch or 0),
        max(now.control, seen.control_epoch or 0),
        max(now.profile, seen.profile_epoch or 0),
        max(now.access, seen.access_epoch or 0),
    )
