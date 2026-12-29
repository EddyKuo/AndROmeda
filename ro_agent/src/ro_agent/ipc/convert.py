"""From the sections of 266 §13 to a Frame. A missing or null field becomes None, never 0.

Every record is checked by a model first. A section with something in it that does not fit is not used at all: half a
bag would look like an empty one. ``Reading.bad`` names it; without the sections in ESSENTIAL no frame is complete.
"""

from __future__ import annotations

from collections.abc import Callable, Mapping
from dataclasses import dataclass, replace
from typing import Annotated, Any, Final

from pydantic import BaseModel, BeforeValidator, ValidationError
from pydantic.alias_generators import to_snake

from ro_agent.engine.types import (
    BagItem,
    Cell,
    CharSlot,
    ChatRoom,
    DialogState,
    Epochs,
    Frame,
    GameEvent,
    GroundItem,
    Hazard,
    HelperState,
    ItemPick,
    JsonValue,
    LoginState,
    MakeList,
    NavState,
    PartyInfo,
    PartyMember,
    PetState,
    Quest,
    QuestObjective,
    RefineMaterial,
    RefineState,
    SelfState,
    ShopCost,
    ShopRow,
    ShopState,
    SkillState,
    SkillTarget,
    StorageState,
    Ticket,
    Unit,
    UnitKind,
)
from ro_agent.ipc.mirror import Copy
from ro_agent.ipc.protocol import EventMessage, In, Ms
from ro_agent.rules import job_names

#: Every section, in the order of 266 §13, with the permission that opens it. "" needs none; a "*" at the end stands
#: for any permission that begins like that.
SECTIONS: Final[dict[str, str]] = {
    "session": "",
    "login": "",
    "self": "read.self",
    "status": "read.self",
    "units": "read.world",
    "ground_items": "read.world",
    "hazards": "read.world",
    "bag": "read.bag",
    "cart": "read.bag",
    "skills": "read.skills",
    "party": "read.party",
    "party_info": "read.party",
    "companions": "read.self",
    "quests": "read.self",
    "nav": "read.world",
    "dialog": "act.dialog",
    "shop": "act.shop.*",
    "refine": "act.refine",
    "storage": "act.storage.*",
}
#: Wrong content here leaves no frame to act on.
ESSENTIAL: Final = frozenset({"session", "self", "status", "units", "bag", "skills", "ground_items"})

Clocked = Callable[[int], int]


def allowed(section: str, granted: frozenset[str]) -> bool:
    need = SECTIONS[section]
    if need.endswith("*"):
        return any(name.startswith(need[:-1]) for name in granted)
    return not need or need in granted


def _words(table: Mapping[str, str]) -> BeforeValidator:
    """A word of the wire to the word the settings use; one we do not know becomes None."""

    def read(value: object) -> object:
        return table.get(value.lower()) if isinstance(value, str) else None

    return BeforeValidator(read)


_ELEMENTS = dict(neutral="無", water="水", earth="地", fire="火", wind="風", poison="毒", holy="聖", dark="暗")
_ELEMENTS |= dict(shadow="暗", ghost="念", undead="不死")
_RACES = dict(formless="無形", undead="不死", brute="動物", animal="動物", plant="植物", insect="昆蟲", fish="魚貝")
_RACES |= dict(demon="惡魔", demihuman="人形", demi_human="人形", human="人形", angel="天使", dragon="龍族")
_SIZES = dict(small="小型", medium="中型", large="大型")
_MOUNTS = dict(warg="騎狼", mado="魔導機甲", cash="商城坐騎", rental="商城坐騎", riding="騎乘")

Element = Annotated[str | None, _words(_ELEMENTS)]
Race = Annotated[str | None, _words(_RACES)]
Size = Annotated[str | None, _words(_SIZES)]


class StatIn(In):
    base: int
    bonus: int = 0
    cost: int = 0


class SessionStorage(In):
    open: bool = False
    kind: str | None = None
    name: str | None = None
    used: int | None = None
    max: int | None = None


class RoomIn(In):
    id: int
    title: str = ""
    users: int = 0
    limit: int = 0
    locked: bool = False


class PickIn(In):
    kind: str
    indexes: list[int]


class MakeIn(In):
    kind: str
    items: list[int]


class SessionIn(In):
    scene: str | None = None
    connected: bool | None = None
    ready: bool | None = None
    map: str | None = None
    blocking_window: str | None = None
    item_pick: PickIn | None = None
    make_list: MakeIn | None = None
    controller: str | None = None
    mode: str | None = None
    gm_frozen: bool | None = None
    has_cart: bool | None = None
    storage: SessionStorage | None = None
    # The one we are in; read only to see that there is one.
    room: dict[str, Any] | None = None
    # Of NPCs, in sight. Not sent without read.world.
    rooms: list[RoomIn] | None = None


class ServerIn(In):
    index: int
    name: str


class SlotIn(In):
    slot: int
    name: str
    job_id: int | None = None
    base_level: int | None = None
    job_level: int | None = None
    map: str | None = None


class LoginIn(In):
    stage: str
    servers: list[ServerIn] | None = None
    slots: list[SlotIn] | None = None
    max_slots: int | None = None
    error: str | None = None
    pin_action: str | None = None


class SelfIn(In):
    key: str | None = None
    name: str | None = None
    sex: str | None = None
    job_id: int | None = None
    job_name: str | None = None
    base_level: int | None = None
    job_level: int | None = None
    base_exp: int | None = None
    base_exp_next: int | None = None
    job_exp: int | None = None
    job_exp_next: int | None = None
    hp: int | None = None
    max_hp: int | None = None
    sp: int | None = None
    max_sp: int | None = None
    ap: int | None = None
    max_ap: int | None = None
    weight: int | None = None
    max_weight: int | None = None
    zeny: int | None = None
    bank: int | None = None
    map: str | None = None
    x: int | None = None
    y: int | None = None
    moving: bool | None = None
    alive: bool | None = None
    sitting: bool | None = None
    casting: bool | None = None
    cast_skill: int | None = None
    cast_ends_at_ms: Ms | None = None
    attack_target: str | None = None
    spirits: int | None = None
    mounts: list[str] | None = None
    falcon: bool | None = None
    warg: bool | None = None
    weapon_broken: bool | None = None
    ammo_item_id: int | None = None
    attack_range: int | None = None
    status_points: int | None = None
    trait_points: int | None = None
    skill_points: int | None = None
    stats: dict[str, StatIn] | None = None
    global_ready_at_ms: Ms | None = None


class StatusIn(In):
    id: int
    ends_at_ms: Ms | None = None


class UnitIn(In):
    kind: str = "other"
    own: bool | None = None
    class_id: int | None = None
    name: str | None = None
    x: int | None = None
    y: int | None = None
    to_x: int | None = None
    to_y: int | None = None
    sitting: bool | None = None
    hp: int | None = None
    max_hp: int | None = None
    alive: bool | None = None
    casting: bool | None = None
    cast_skill: int | None = None
    cast_ends_at_ms: Ms | None = None
    cast_target: str | None = None
    cast_x: int | None = None
    cast_y: int | None = None
    element: Element = None
    race: Race = None
    size: Size = None
    level: int | None = None
    boss: bool | None = None
    party_member: bool | None = None
    statuses: list[int] | None = None
    attacking_us: bool | None = None
    engaged_by_others: bool | None = None


class GroundIn(In):
    item_id: int
    name: str | None = None
    x: int
    y: int
    amount: int = 1
    category: str | None = None
    unit_weight: int | None = None
    ours: bool | None = None


class HazardIn(In):
    skill_id: int | None = None
    unit_type: int | None = None
    x: int
    y: int
    owner: str | None = None
    hostile: bool | None = None


class BagIn(In):
    index: int
    item_id: int
    name: str | None = None
    amount: int
    category: str | None = None
    unit_weight: int | None = None
    equipped: bool | None = None
    equip_slots: int | None = None
    wear_slots: int | None = None
    fingerprint: str
    identified: bool | None = None
    damaged: bool | None = None
    refine: int | None = None
    cards: list[int] | None = None
    options: int | None = None
    bound: bool | None = None
    favorite: bool | None = None
    grade: int | None = None
    slots: int | None = None
    # Unix seconds; of a rented thing only.
    expires_at: int | None = None
    ready_at_ms: Ms | None = None


class SkillIn(In):
    skill_id: int
    name: str | None = None
    level: int
    max_level: int | None = None
    target: SkillTarget
    sp_cost: int | None = None
    hp_cost: int | None = None
    ap_cost: int | None = None
    range_cells: int | None = None
    splash_cells: int | None = None
    cast_ms: Ms | None = None
    ready_at_ms: Ms | None = None
    upgradable: bool | None = None


class PartyIn(In):
    name: str = ""
    job_id: int | None = None
    level: int | None = None
    map: str | None = None
    x: int | None = None
    y: int | None = None
    hp: int | None = None
    max_hp: int | None = None
    online: bool | None = None
    leader: bool | None = None
    alive: bool | None = None
    unit_key: str | None = None
    self: bool | None = None


class InvitationIn(In):
    party: str


class PartyInfoIn(In):
    name: str | None
    exp: str | None = None
    invitation: InvitationIn | None = None
    items: str | None = None


class PetIn(In):
    name: str | None = None
    hunger: int | None = None
    intimacy: int | None = None
    food_item_id: int | None = None


class HelperIn(In):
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


class CompanionsIn(In):
    pet: PetIn | None = None
    homunculus: HelperIn | None = None
    mercenary: HelperIn | None = None


class ObjectiveIn(In):
    monster_id: int | None = None
    item_id: int | None = None
    name: str | None = None
    count: int
    need: int


class QuestIn(In):
    title: str | None = None
    complete: bool | None = None
    objectives: list[ObjectiveIn] | None = None
    # Seconds since 1970, by the clock of the server.
    ends_at: int | None = None


class NavIn(In):
    active: bool | None = None
    phase: str | None = None
    map: str | None = None
    x: int | None = None
    y: int | None = None
    message: str | None = None
    cells: int | None = None
    leg_cells: int | None = None


class DialogIn(In):
    open: bool | None = None
    npc: str | None = None
    npc_name: str | None = None
    step: int | None = None
    kind: str | None = None
    text: str | None = None
    options: list[str] | None = None
    server_text: str | None = None
    server_options: list[str] | None = None


class ShopCostIn(In):
    item_id: int
    amount: int
    name: str | None = None
    refine: int = 0


class ShopRowIn(In):
    item_id: int
    price: int
    name: str | None = None
    index: int | None = None
    stock: int | None = None
    unit_weight: int | None = None
    row: int | None = None
    refine: int | None = None
    cost: list[ShopCostIn] | None = None


class RefineMaterialIn(In):
    item_id: int
    name: str | None = None
    chance: int
    zeny: int


class RefineIn(In):
    open: bool | None = None
    revision: int | None = None
    index: int | None = None
    item_id: int | None = None
    cannot_refine: bool | None = None
    materials: list[RefineMaterialIn] | None = None
    blessing: int | None = None


class ShopIn(In):
    open: bool | None = None
    shop_key: str | None = None
    revision: int | None = None
    mode: str | None = None
    rows: list[ShopRowIn] | None = None
    sell_rows: list[ShopRowIn] | None = None


def _cell(x: int | None, y: int | None) -> Cell | None:
    return None if x is None or y is None else (x, y)


def _same(model: BaseModel, *leave_out: str) -> dict[str, Any]:
    """The fields that are called the same on both sides. Lists become tuples, so that a frame cannot be changed."""
    return {name: tuple(value) if isinstance(value, list) else value for name, value in model if name not in leave_out}


@dataclass(frozen=True, slots=True)
class Reading:
    """One look at all sections, still without what only a frame knows (its number, events, tickets)."""

    parts: dict[str, Any]
    # Sections with nothing to read: not allowed, not offered, or nothing there now.
    unread: tuple[str, ...]
    # Sections whose content was wrong: the name and the field.
    bad: dict[str, str]
    connected: bool

    @property
    def usable(self) -> bool:
        return not self.bad.keys() & ESSENTIAL


class Converter:
    """Keeps what a section became for as long as its revision stays the same."""

    def __init__(self, to_ours: Clocked, from_unix: Clocked | None = None) -> None:
        """``from_unix``: seconds since 1970 to our clock. Left out, nobody knows when the time of a quest is over."""
        self._at, self._unix = to_ours, from_unix
        self._done: dict[str, tuple[Copy, Any]] = {}

    def read(self, sections: Mapping[str, Copy]) -> Reading:
        found: dict[str, Any] = {}
        bad: dict[str, str] = {}
        for name in SECTIONS:
            copy = sections.get(name)
            if copy is None or copy.data is None:
                self._done.pop(name, None)
                continue
            done = self._done.get(name)
            if done is None or done[0] is not copy:
                try:
                    done = (copy, _READERS[name](copy.data, self._at))
                    if name == "quests" and self._unix is not None:
                        done = (copy, _with_times(done[1], copy.data, self._unix))
                except ValidationError as error:
                    self._done.pop(name, None)
                    first = error.errors(include_url=False, include_input=False)[0]
                    bad[name] = ".".join(str(part) for part in first["loc"]) or first["type"]
                    continue
                self._done[name] = done
            found[name] = done[1]
        unread = tuple(name for name in SECTIONS if name not in found)
        return _assemble(found, unread, bad)


def _assemble(found: Mapping[str, Any], unread: tuple[str, ...], bad: dict[str, str]) -> Reading:
    session: SessionIn = found.get("session") or SessionIn()
    me: SelfState = found.get("self") or SelfState(map=session.map)
    if "status" in found:
        ends: dict[int, int | None] = found["status"]
        me = replace(
            me,
            statuses=tuple(sorted(ends)),
            status_ends_at_ms={id_: at for id_, at in sorted(ends.items()) if at is not None},
        )
    pet, homunculus, mercenary = found.get("companions") or (None, None, None)
    storage = None
    if "storage" in found or (session.storage is not None and "storage" not in bad):
        now = session.storage or SessionStorage()
        items = found.get("storage", ())
        storage = StorageState(now.open, now.kind, now.used, now.max, items if now.open else ())
    pick, make = session.item_pick, session.make_list
    parts = {
        "self": me,
        "units": found.get("units", ()),
        "ground_items": found.get("ground_items", ()),
        "bag": found.get("bag", ()),
        "skills": found.get("skills", ()),
        "scene": session.scene,
        "login": found.get("login"),
        "blocking_window": session.blocking_window,
        "item_pick": pick and ItemPick(pick.kind, tuple(pick.indexes)),
        "make_list": make and MakeList(make.kind, tuple(make.items)),
        "ready": session.ready if session.scene == "map" else None,
        "hazards": found.get("hazards"),
        "party": found.get("party"),
        "party_info": found.get("party_info"),
        "pet": pet,
        "homunculus": homunculus,
        "mercenary": mercenary,
        "quests": found.get("quests"),
        "nav": found.get("nav"),
        "dialog": found.get("dialog"),
        "rooms": None
        if session.rooms is None
        else tuple(ChatRoom(r.id, r.title, r.users, r.limit, r.locked) for r in session.rooms),
        "in_room": None if session.rooms is None else session.room is not None,
        "shop": found.get("shop"),
        "refine": found.get("refine"),
        "storage": storage,
        "has_cart": session.has_cart,
        "cart": found.get("cart"),
    }
    return Reading(parts, unread, bad, session.connected is True)


# --- one section each --------------------------------------------------------------------------

Data = Mapping[str, Any]


def _session(data: Data, at: Clocked) -> SessionIn:
    return SessionIn.model_validate(data)


def _login(data: Data, at: Clocked) -> LoginState:
    seen = LoginIn.model_validate(data)
    return LoginState(
        seen.stage,
        tuple((server.index, server.name) for server in seen.servers or ()),
        tuple(CharSlot(**_same(slot)) for slot in seen.slots or ()),
        seen.max_slots,
        seen.error,
        seen.pin_action,
    )


def _job_name(seen: SelfIn) -> str | None:
    """A client that has no Chinese name for a job tells the one of its files, or only the number."""
    told = seen.job_name
    return (job_names.name(seen.job_id) or told) if told is None or told.isascii() else told


def _self(data: Data, at: Clocked) -> SelfState:
    seen = SelfIn.model_validate(data)
    known = _same(seen, "x", "y", "job_name", "mounts", "stats", "cast_ends_at_ms", "global_ready_at_ms")
    return SelfState(
        **known,
        job_name=_job_name(seen),
        cell=_cell(seen.x, seen.y),
        mounts=None if seen.mounts is None else tuple(_MOUNTS.get(name.lower(), name) for name in seen.mounts),
        stats=None if seen.stats is None else {k: (v.base, v.bonus, v.cost) for k, v in seen.stats.items()},
        cast_ends_at_ms=_when(seen.cast_ends_at_ms, at),
        global_ready_at_ms=_when(seen.global_ready_at_ms, at),
    )


def _status(data: Data, at: Clocked) -> dict[int, int | None]:
    seen = [StatusIn.model_validate(record) for record in data.values()]
    return {status.id: _when(status.ends_at_ms, at) for status in seen}


def _units(data: Data, at: Clocked) -> tuple[Unit, ...]:
    # A unit whose place is not known cannot be reached, hit or walked around.
    seen = ((key, UnitIn.model_validate(record)) for key, record in data.items())
    return tuple(_unit(key, unit, cell, at) for key, unit in seen if (cell := _cell(unit.x, unit.y)) is not None)


def _unit(key: str, seen: UnitIn, cell: Cell, at: Clocked) -> Unit:
    kinds = {kind.value: kind for kind in UnitKind}
    return Unit(
        key=key,
        kind=kinds.get(seen.kind, UnitKind.OTHER),
        cell=cell,
        class_id=seen.class_id,
        name=seen.name,
        hp=seen.hp,
        max_hp=seen.max_hp,
        alive=seen.alive is not False,
        casting=seen.casting is True,
        element=seen.element,
        race=seen.race,
        size=seen.size,
        attacking_us=seen.attacking_us is True,
        engaged_by_others=seen.engaged_by_others,
        party_member=seen.party_member is True,
        statuses=None if seen.statuses is None else tuple(seen.statuses),
        own=seen.own is True,
        level=seen.level,
        boss=seen.boss,
        heading=_cell(seen.to_x, seen.to_y),
        cast_skill=seen.cast_skill,
        cast_ends_at_ms=_when(seen.cast_ends_at_ms, at),
        cast_target=seen.cast_target,
        cast_cell=_cell(seen.cast_x, seen.cast_y),
        sitting=seen.sitting,
    )


def _ground(data: Data, at: Clocked) -> tuple[GroundItem, ...]:
    seen = ((key, GroundIn.model_validate(record)) for key, record in data.items())
    return tuple(GroundItem(key=key, cell=(item.x, item.y), **_same(item, "x", "y")) for key, item in seen)


# Ground units that two skills have (rathena skill_db.yml, Unit): the game names neither. Safety Wall is the homunculus'
# Steinwand too, and Fire Wall a thorn wall that burns. For us they do the same.
SHARED_UNITS = {0x7E: 12, 0x7F: 18}


def _hazards(data: Data, at: Clocked) -> tuple[Hazard, ...]:
    seen = ((key, HazardIn.model_validate(record)) for key, record in data.items())
    return tuple(
        Hazard(
            key=key,
            cell=(one.x, one.y),
            **{**_same(one, "x", "y", "unit_type"), "skill_id": one.skill_id or SHARED_UNITS.get(one.unit_type or 0)},
        )
        for key, one in seen
    )


def _bag(data: Data, at: Clocked) -> tuple[BagItem, ...]:
    seen = [BagIn.model_validate(record) for record in data.values()]
    return tuple(
        BagItem(
            **_same(item, "equipped", "ready_at_ms", "equip_slots", "wear_slots", "expires_at"),
            rented=item.expires_at is not None,
            equipped=item.equipped is True,
            # The game's wearSlots is where it is worn, its equipSlots where it could be.
            worn_in=item.wear_slots,
            fits_in=item.equip_slots,
            ready_at_ms=_when(item.ready_at_ms, at),
        )
        for item in sorted(seen, key=lambda item: item.index)
    )


def _skills(data: Data, at: Clocked) -> tuple[SkillState, ...]:
    seen = [SkillIn.model_validate(record) for record in data.values()]
    return tuple(
        SkillState(
            **_same(skill, "splash_cells", "ready_at_ms"),
            splash_cells=skill.splash_cells or 0,
            ready_at_ms=_when(skill.ready_at_ms, at),
        )
        for skill in sorted(seen, key=lambda skill: skill.skill_id)
        # Level 0 is listed only because a point can be put into it.
        if skill.level > 0 or skill.upgradable
    )


def _party(data: Data, at: Clocked) -> tuple[PartyMember, ...]:
    seen = ((key, PartyIn.model_validate(record)) for key, record in data.items())
    return tuple(
        PartyMember(
            key=key,
            **_same(one, "x", "y", "leader", "self"),
            cell=_cell(one.x, one.y),
            leader=one.leader is True,
            is_self=one.self is True,
        )
        for key, one in seen
    )


def _party_info(data: Data, at: Clocked) -> PartyInfo:
    seen = PartyInfoIn.model_validate(data)
    asked = None if seen.invitation is None else seen.invitation.party
    return PartyInfo(seen.name or None, seen.exp, asked, seen.items)


def _mercenary(seen: HelperIn) -> HelperState:
    """The game only ever tells its HP; one that is dead or dismissed is gone (266 §13)."""
    alive = None if seen.hp is None else seen.hp > 0
    return HelperState(**{**_same(seen), "alive": alive if seen.alive is None else seen.alive, "vaporized": False})


def _companions(data: Data, at: Clocked) -> tuple[PetState | None, HelperState | None, HelperState | None]:
    seen = CompanionsIn.model_validate(data)
    return (
        None if seen.pet is None else PetState(**_same(seen.pet)),
        None if seen.homunculus is None else HelperState(**_same(seen.homunculus)),
        None if seen.mercenary is None else _mercenary(seen.mercenary),
    )


def _quests(data: Data, at: Clocked) -> tuple[Quest, ...]:
    checked = {key: QuestIn.model_validate(record) for key, record in data.items()}
    seen = ((int(key), one) for key, one in checked.items() if key.isdecimal())
    return tuple(
        Quest(id_, one.title, one.complete, tuple(QuestObjective(**_same(o)) for o in one.objectives or ()))
        for id_, one in sorted(seen, key=lambda entry: entry[0])
    )


def _with_times(quests: tuple[Quest, ...], data: Data, from_unix: Clocked) -> tuple[Quest, ...]:
    ends = {int(key): QuestIn.model_validate(record).ends_at for key, record in data.items() if key.isdecimal()}
    return tuple(replace(q, ends_at_ms=from_unix(end)) if (end := ends[q.quest_id]) else q for q in quests)


def _nav(data: Data, at: Clocked) -> NavState:
    seen = NavIn.model_validate(data)
    place = _cell(seen.x, seen.y)
    return NavState(seen.active is True, seen.phase, seen.map, place, seen.message, seen.cells, seen.leg_cells)


def _dialog(data: Data, at: Clocked) -> DialogState:
    seen = DialogIn.model_validate(data)
    return DialogState(
        seen.open is True,
        seen.npc,
        seen.npc_name,
        seen.step or 0,
        seen.kind,
        seen.text or "",
        tuple(seen.options or ()),
        seen.server_text or "",
        tuple(seen.server_options or ()),
    )


def _refine(data: Data, at: Clocked) -> RefineState:
    seen = RefineIn.model_validate(data)
    return RefineState(
        seen.open is True,
        seen.revision or 0,
        seen.index,
        seen.item_id,
        seen.cannot_refine is True,
        tuple(RefineMaterial(**_same(one)) for one in seen.materials or ()),
        seen.blessing or 0,
    )


def _shop_row(row: ShopRowIn) -> ShopRow:
    return ShopRow(**_same(row, "cost"), cost=tuple(ShopCost(**_same(one)) for one in row.cost or ()))


def _shop(data: Data, at: Clocked) -> ShopState:
    seen = ShopIn.model_validate(data)
    return ShopState(
        seen.open is True,
        seen.shop_key,
        seen.revision or 0,
        seen.mode,
        tuple(_shop_row(row) for row in seen.rows or ()),
        tuple(_shop_row(row) for row in seen.sell_rows or ()),
    )


def _when(host_ms: int | None, at: Clocked) -> int | None:
    return None if host_ms is None else at(host_ms)


_READERS: Final[dict[str, Callable[[Data, Clocked], Any]]] = {
    "session": _session,
    "login": _login,
    "self": _self,
    "status": _status,
    "units": _units,
    "ground_items": _ground,
    "hazards": _hazards,
    "bag": _bag,
    "cart": _bag,
    "skills": _skills,
    "party": _party,
    "party_info": _party_info,
    "companions": _companions,
    "quests": _quests,
    "nav": _nav,
    "dialog": _dialog,
    "shop": _shop,
    "refine": _refine,
    "storage": _bag,
}


# --- events, tickets, frames -------------------------------------------------------------------


def snake(value: JsonValue) -> JsonValue:
    """Keys of the wire as this program writes them: skillId → skill_id."""
    if isinstance(value, Mapping):
        return {to_snake(str(key)): snake(inner) for key, inner in value.items()}
    return [snake(inner) for inner in value] if isinstance(value, list) else value


def game_event(seen: EventMessage, seq: int, now_ms: int, at: Clocked) -> GameEvent:
    """``seq``: our own count, which goes on when the host begins a new one."""
    when = now_ms if seen.at_ms is None else at(seen.at_ms)
    data = snake(seen.data or {})
    return GameEvent(seq, seen.type, when, seen.key, data if isinstance(data, dict) else {})


def build_frame(
    reading: Reading,
    *,
    index: int,
    now_ms: int,
    observed_ms: int,
    epochs: Epochs,
    events: tuple[GameEvent, ...],
    tickets: tuple[Ticket, ...],
) -> Frame:
    return Frame(
        index=index,
        now_ms=now_ms,
        epochs=epochs,
        **reading.parts,
        events=events,
        tickets=tickets,
        observed_ms=min(observed_ms, now_ms),
        connected=reading.connected,
        complete=reading.usable,
        unread=reading.unread,
    )
