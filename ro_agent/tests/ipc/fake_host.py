"""A plugin host on a real local socket, written after 266 and not after the client: whatever both get wrong must
not cancel out. Tests put a world into it, drive the player's side, and make things go wrong.

    async with FakeHost() as host:
        link = await connect_live(host.info())
        host.patch("self", hp=10)

``on_submit`` decides what becomes of an operation; ``trouble`` lists what is to go wrong with which command.
"""

from __future__ import annotations

import asyncio
import contextlib
import copy
import json
import re
import secrets
import time
from collections import defaultdict
from collections.abc import Callable
from dataclasses import dataclass, field
from typing import Any

from ro_agent.ipc.client import ConnectInfo

Data = dict[str, Any]

PLUGIN = "ro-agent"
KEYED = {"status", "units", "ground_items", "hazards", "bag", "cart", "skills", "party", "quests", "storage"}
NEEDS = {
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
    "shop": "act.shop.",
    "refine": "act.refine",
    "storage": "act.storage.",
}
BAG = {"index", "itemId", "fingerprint"}
CAST = {"skillId", "level"}
# 266 §15: the permission, and the args that must be there.
ACTIONS: dict[str, tuple[str, set[str]]] = {
    "move_to": ("act.move", {"x", "y"}),
    "set_sitting": ("act.move", {"sitting"}),
    "attack": ("act.attack", {"target"}),
    "stop_attack": ("act.attack", set()),
    "cast_unit": ("act.skill", CAST | {"target"}),
    "cast_ground": ("act.skill", CAST | {"x", "y"}),
    "use_item": ("act.item", BAG | {"amount"}),
    "pick_up": ("act.pickup", {"key"}),
    "equip_ammo": ("act.equip", BAG),
    "equip": ("act.equip", BAG),
    "unequip": ("act.equip", BAG),
    "dismount": ("act.equip", set()),
    "identify": ("act.item", BAG),
    "pick_cancel": ("act.item", set()),
    "make": ("act.item", {"item"}),
    "make_cancel": ("act.item", set()),
    "refine_put": ("act.refine", BAG),
    "refine_do": ("act.refine", BAG | {"material", "blessing", "maxTotal"}),
    "refine_close": ("act.refine", set()),
    "card_insert": ("act.refine", BAG | {"cardIndex", "cardItemId"}),
    "teleport": ("act.skill", {"choice"}),
    "respawn": ("act.move", set()),
    "navigate": ("act.navigate", {"map", "x", "y", "maxZeny"}),
    "cancel_navigation": ("act.navigate", set()),
    "dialog_talk": ("act.dialog", {"target"}),
    "dialog_next": ("act.dialog", {"step"}),
    "dialog_close": ("act.dialog", {"step"}),
    "dialog_choose": ("act.dialog", {"step", "option", "text"}),
    "dialog_number": ("act.dialog", {"step", "value"}),
    "dialog_text": ("act.dialog", {"step", "text"}),
    "room_enter": ("act.dialog", {"room"}),
    "room_leave": ("act.dialog", set()),
    "party_create": ("act.party", {"name"}),
    "party_share": ("act.party", {"exp", "items"}),
    "party_leave": ("act.party", {"party"}),
    "party_invite": ("act.party", {"name"}),
    "party_answer": ("act.party", {"party", "accept"}),
    "shop_open": ("act.shop.", {"shopKey", "mode"}),
    "shop_buy": ("act.shop.buy", {"shopKey", "revision", "items", "maxTotal"}),
    "shop_sell": ("act.shop.sell", {"shopKey", "revision", "items"}),
    "shop_close": ("act.shop.", set()),
    "barter_buy": ("act.shop.buy", {"shopKey", "revision", "rows", "maxTotal"}),
    "repair": ("act.shop.repair", {"target", "maxTotal"}),
    "storage_put": ("act.storage.deposit", BAG | {"amount"}),
    "cart_to_storage": ("act.storage.deposit", BAG | {"amount"}),
    "storage_take": ("act.storage.withdraw", BAG | {"amount"}),
    "storage_to_cart": ("act.storage.withdraw", BAG | {"amount"}),
    "storage_close": ("act.storage.", set()),
    "bank_look": ("act.storage.", set()),
    "bank_deposit": ("act.storage.deposit", {"zeny"}),
    "bank_withdraw": ("act.storage.withdraw", {"zeny"}),
    "cart_put": ("act.item", BAG | {"amount"}),
    "cart_take": ("act.item", BAG | {"amount"}),
    "allocate_stat": ("act.allocate.stat", {"stat", "amount"}),
    "allocate_skill": ("act.allocate.skill", {"skillId"}),
    "pet_feed": ("act.companion", set()),
    "homunculus_feed": ("act.companion", set()),
    "homunculus_rest": ("act.companion", set()),
    "mercenary_dismiss": ("act.companion", set()),
    "companion_attack": ("act.companion", {"which", "target"}),
}
#: What uses something up. While one is open no new settings come into force (266 §7.4).
CONSUMING = {"use_item", "shop_buy", "shop_sell", "repair", "allocate_stat", "allocate_skill", "pet_feed"}
CONSUMING |= {"homunculus_feed", "storage_put", "storage_take", "cart_put", "cart_take", "cart_to_storage"}
CONSUMING |= {"storage_to_cart", "refine_do", "card_insert", "barter_buy"}
METHODS = {
    "api.snapshot",
    "api.poll_tick",
    "api.page",
    "query.resolve_name",
    "query.catalog",
    "query.path",
    "query.los",
    "action.check",
    "action.submit",
    "action.lookup",
    "action.cancel",
    "action.pending",
    "control.acquire",
    "control.heartbeat",
    "control.release",
    "profile.commit",
    "profile.status",
    "session.login",
    "session.select_server",
    "session.submit_pin",
    "char.select",
    "char.create",
    "ui.register_panel",
    "ui.update_panel",
    "ui.publish_overlay",
    "cmd.register",
    "input.register_action",
}
PERMISSIONS = frozenset(
    {"read.self", "read.world", "read.bag", "read.skills", "read.party", "query.catalog", "query.path"}
    | {name if not name.endswith(".") else name + "buy" for name, _ in ACTIONS.values() if name != "act.storage."}
    | {"act.session.login", "act.char.select", "act.char.create"}
    | {"ui.panel", "ui.map_overlay", "command.local", "input.binding", "control.acquire", "store.own"}
)
OPEN = {"Proposed", "Queued", "Approaching", "Sent", "TimedOut", "Unknown"}
SECRET = {"token", "password", "pin", "user"}


class Refused(Exception):
    def __init__(self, code: str, message: str = "", retry_after_ms: int | None = None) -> None:
        self.code, self.message, self.retry_after_ms = code, message, retry_after_ms


class Hang(Exception):
    """No answer at all."""


@dataclass
class Trouble:
    """What goes wrong with the next ``times`` requests of one command."""

    # "refuse", "ignore" (never carried out, no answer), "silent" (carried out, no answer), "slow", "twice",
    # "cut_before", "cut_after" (the connection breaks before or after it is carried out), "raw" (other bytes)
    what: str
    times: int = 1
    error: Refused | None = None
    sec: float = 0.0
    raw: bytes = b""


@dataclass
class Operation:
    summary: Data
    meaning: tuple[Any, ...]
    params: Data
    number: int = 0
    character: str = ""


@dataclass
class Connection:
    writer: asyncio.StreamWriter
    last_id: int = 0
    greeted: bool = False
    stream: str = ""
    stream_sections: tuple[str, ...] = ()
    stream_epochs: tuple[int, int, int] = (0, 0, 0)
    # What the client has confirmed to have read.
    read_to: int = 0
    tickets_to: int = 0
    polling: bool = False
    pages: dict[str, tuple[Data, list[Data]]] = field(default_factory=dict)
    tasks: set[asyncio.Task[None]] = field(default_factory=set)


def item(index: int, item_id: int, amount: int = 1, **more: Any) -> Data:
    return {
        "index": index,
        "itemId": item_id,
        "name": f"物品{item_id}",
        "amount": amount,
        "category": "other",
        "unitWeight": 10,
        "equipped": False,
        "fingerprint": f"{item_id}-{index}",
        "identified": True,
        "damaged": False,
        "refine": 0,
        "cards": [],
        "options": 0,
        "bound": False,
        **more,
    }


def monster(x: int, y: int, class_id: int = 1002, **more: Any) -> Data:
    return {
        "kind": "monster",
        "classId": class_id,
        "name": "波利",
        "x": x,
        "y": y,
        "alive": True,
        "statuses": [],
        **more,
    }


def standard_world() -> dict[str, Data]:
    return {
        "session": {
            "scene": "map",
            "connected": True,
            "ready": True,
            "map": "prt_fild08",
            "blockingWindow": None,
            "controller": "none",
            "mode": "observe",
            "gmFrozen": False,
            "hasCart": False,
            "storage": {"open": False, "kind": None, "name": None, "used": None, "max": None},
            "room": None,
            "rooms": [],
        },
        "login": {"stage": "entering", "servers": [], "slots": [], "maxSlots": 15, "error": None, "pinAction": None},
        "self": {
            "key": "self",
            "name": "測試者",
            "jobId": 11,
            "jobName": "獵人",
            "baseLevel": 50,
            "jobLevel": 30,
            "baseExp": 1000,
            "baseExpNext": 5000,
            "jobExp": 500,
            "jobExpNext": 900,
            "hp": 1000,
            "maxHp": 1000,
            "sp": 500,
            "maxSp": 1000,
            "ap": 0,
            "maxAp": 0,
            "weight": 1000,
            "maxWeight": 10000,
            "zeny": 12345,
            "map": "prt_fild08",
            "x": 100,
            "y": 100,
            "moving": False,
            "alive": True,
            "sitting": False,
            "casting": False,
            "castSkill": None,
            "castEndsAtMs": None,
            "attackTarget": None,
            "spirits": 0,
            "mounts": [],
            "weaponBroken": False,
            "ammoItemId": 1750,
            "attackRange": 9,
            "statusPoints": 0,
            "skillPoints": 0,
            "stats": {"dex": {"base": 50, "bonus": 5, "cost": 6}},
            "globalReadyAtMs": 0,
        },
        "status": {},
        "units": {},
        "ground_items": {},
        "hazards": {},
        "bag": {"2": item(2, 504, 10, category="healing"), "3": item(3, 1750, 100, category="ammo")},
        "cart": {},
        "skills": {
            "46": {
                "skillId": 46,
                "aegis": "AC_DOUBLE",
                "name": "二連矢",
                "level": 10,
                "maxLevel": 10,
                "target": "enemy",
                "spCost": 12,
                "hpCost": 0,
                "apCost": 0,
                "rangeCells": 9,
                "splashCells": 0,
                "castMs": 0,
                "readyAtMs": 0,
                "upgradable": False,
            }
        },
        "party": {},
        "party_info": {"name": None, "exp": None, "invitation": None},
        "companions": {"pet": None, "homunculus": None, "mercenary": None},
        "quests": {},
        "nav": {"active": False},
        "dialog": {"open": False},
        "shop": {"open": False},
        "refine": {"open": False, "revision": 0, "index": None, "itemId": None, "materials": [], "blessing": 0},
        "storage": {},
    }


def _one_short_line(text: str) -> bool:
    """clean_text (plugin_ui.cpp) would leave it as it is."""
    unseen = r"[\x00-\x1f\x7f-\x9f\u200b-\u200f\u2028-\u202e\u2060-\u2069\ufeff]"
    return len(text.encode()) <= 96 and not re.search(unseen, text)


class FakeHost:
    def __init__(self, *, mode: str = "observe", allow_active: bool = False, granted: set[str] | None = None) -> None:
        self.world = standard_world()
        self.mode, self.allow_active = mode, allow_active
        self.granted = set(PERMISSIONS if granted is None else granted)
        self.capabilities = METHODS | {f"section:{name}" for name in NEEDS} | {f"action:{kind}" for kind in ACTIONS}
        self.limits: Data = {
            "requestBytes": 65536,
            "responseBytes": 1048576,
            "maxPending": 16,
            "maxBatch": 128,
            "maxWaitMs": 100,
            "leaseMs": 1000,
            "dedupWindowMs": 600000,
        }
        self.pid = 4242
        self.generation = 1
        self.session_epoch, self.map_epoch, self.access_epoch = 12, 4, 1
        self.control_epoch, self.profile_epoch = 7, 2
        self.protocol_version, self.client_api = 1, {"major": 1, "minor": 0}
        self.catalog_version = "test-1"
        self.has_catalog = True
        self.hello_extra: Data = {}
        self.names: dict[tuple[str, int | str], Data] = {
            ("item", 504): {"status": "resolved", "id": 504, "name": "白色藥水"},
            ("item", "白色藥水"): {"status": "resolved", "id": 504, "name": "白色藥水"},
            ("monster", "波利"): {"status": "resolved", "id": 1002, "name": "波利"},
            ("skill", "AC_DOUBLE"): {"status": "resolved", "id": 46, "name": "二連矢"},
            ("map", "prt_fild08"): {"status": "resolved", "id": "prt_fild08"},
        }
        self.rows: dict[tuple[str, int | str], Data] = {
            ("item", 504): {"id": 504, "aegis": "White_Potion", "name": "白色藥水", "price": 1200},
        }
        # Cells nobody can see through or walk over.
        self.walls: set[tuple[int, int]] = set()

        # New settings wait for open consumption, as at the real host.
        self.holds_settings = True
        self._deferred: Data | None = None
        # What comes of an operation: "hold" keeps it in Queued, any other word is its new state at once.
        self.on_submit: Callable[[Operation], str] = lambda operation: "hold"
        self.trouble: dict[str, list[Trouble]] = defaultdict(list)
        # A reply is split when it is longer than limits.responseBytes, or has more records than this.
        self.page_records: int | None = None
        # Pages answer PageExpired from the second one on, as often as this says.
        self.expire_pages = 0

        # Everything asked for, in order, without secrets.
        self.log: list[tuple[str, Data]] = []
        self.operations: dict[str, Operation] = {}
        # How often each operation was really carried out. More than once is a bug of somebody.
        self.carried_out: dict[str, int] = defaultdict(int)
        self.waiting_for_player: Data | None = None
        self.panels: dict[str, Data] = {}
        self.registered: list[tuple[str, Data]] = []
        self.overlay: Data | None = None
        self.accepted = 0

        self._candidates: dict[str, Data] = {}
        self._tokens: set[str] = set()
        self._holder: Connection | None = None
        self._lease_until = 0.0
        self._connection: Connection | None = None
        self._revisions: dict[str, int] = {}
        self._old: dict[tuple[str, int], Any] = {}
        self._events: list[Data] = []
        self._event_seq = 80
        self._ticket_number = 0
        self._streams = 0
        self._frame = 300
        self._changed = asyncio.Event()
        self._server: asyncio.Server | None = None
        self._started = time.monotonic()
        self._watch: asyncio.Task[None] | None = None
        self._handlers: set[asyncio.Task[Any]] = set()
        self.crashes: list[BaseException] = []

    # --- life ----------------------------------------------------------------------------------

    async def __aenter__(self) -> FakeHost:
        self._server = await asyncio.start_server(self._serve, "127.0.0.1", 0, limit=2**21)
        self._watch = asyncio.create_task(self._watch_lease())
        return self

    async def __aexit__(self, *exc: object) -> None:
        assert self._server is not None and self._watch is not None
        self._watch.cancel()
        self._server.close()
        await self.disconnect()
        for task in tuple(self._handlers):
            task.cancel()
        await asyncio.gather(*self._handlers, self._watch, return_exceptions=True)
        if exc[0] is None and self.crashes:
            raise self.crashes[0]

    @property
    def port(self) -> int:
        assert self._server is not None
        return int(self._server.sockets[0].getsockname()[1])

    def info(self) -> ConnectInfo:
        """A new token, good for one connection."""
        token = secrets.token_hex(16)
        self._tokens.add(token)
        return ConnectInfo(self.port, token)

    async def reconnect(self) -> ConnectInfo | None:
        return self.info()

    def now_ms(self) -> int:
        return 50_000 + round((time.monotonic() - self._started) * 1000)

    async def disconnect(self) -> None:
        """The connection breaks. What was sent stays sent."""
        connection, self._connection = self._connection, None
        if connection is not None:
            self._drop_lease(connection, "session")
            for task in tuple(connection.tasks):
                task.cancel()
            connection.writer.transport.abort()
            await asyncio.sleep(0)

    async def restart(self) -> None:
        """The game is started anew: another program, that has forgotten all."""
        await self.disconnect()
        self.pid += 1
        self.generation += 1
        self.session_epoch, self.map_epoch, self.control_epoch, self.profile_epoch = 1, 1, 0, 0
        self._started = time.monotonic() + 40
        self.mode = "observe"
        self.operations.clear()
        self._candidates.clear()
        self._events.clear()
        self._event_seq = 0

    def shutdown(self, grace_ms: int = 1500) -> None:
        self.push(json.dumps({"cmd": "plugin.shutdown", "params": {"graceMs": grace_ms}}).encode() + b"\n")

    def push(self, raw: bytes) -> None:
        """Any bytes, as if the host had sent them."""
        assert self._connection is not None
        self._connection.writer.write(raw)

    # --- the world -----------------------------------------------------------------------------

    def set(self, name: str, data: Data) -> None:
        self._remember(name)
        self.world[name] = data
        self._touch(name)

    def patch(self, name: str, **fields: Any) -> None:
        self.set(name, {**self.world[name], **fields})

    def put(self, name: str, key: str, record: Data) -> None:
        self.set(name, {**self.world[name], key: record})

    def drop(self, name: str, key: str) -> None:
        self.set(name, {k: v for k, v in self.world[name].items() if k != key})

    def _revision(self, name: str) -> int:
        return self._revisions.setdefault(name, 1)

    def _remember(self, name: str) -> None:
        self._old[(name, self._revision(name))] = self.world[name]

    def _touch(self, name: str) -> None:
        self._revisions[name] = self._revision(name) + 1
        self._frame += 1
        self._changed.set()

    def event(self, type_: str, key: str | None = None, /, **data: Any) -> int:
        self._event_seq += 1
        seen = {"seq": self._event_seq, "type": type_, "atMs": self.now_ms(), "data": data}
        if key is not None:
            seen["key"] = key
        self._events.append(seen)
        self._changed.set()
        return self._event_seq

    def lose_events(self) -> None:
        """More happened than the host keeps."""
        self._event_seq += 5
        self._events.clear()
        self._changed.set()

    def change_map(self, name: str, x: int = 50, y: int = 60, *, expected: bool = False) -> None:
        self.map_epoch += 1
        for section in ("units", "ground_items", "hazards"):
            self.set(section, {})
        self.patch("session", map=name)
        self.patch("self", map=name, x=x, y=y)
        self.event("MapChanged", mapEpoch=self.map_epoch, map=name, expected=expected)

    def relog(self) -> None:
        """Back to the characters and in again."""
        self.session_epoch += 1
        self.map_epoch += 1
        self._drop_lease(self._holder, "session")
        self.event("SessionChanged", sessionEpoch=self.session_epoch)

    def leave(self) -> None:
        """Back to the characters: from here on nobody knows who is playing."""
        self.relog()
        self.patch("session", scene="login")
        self.set("self", {**self.world["self"], "name": None})

    def enter(self, name: str) -> None:
        """A character comes onto a map. The session is the one that began with ``leave``."""
        self.patch("session", scene="map")
        self.set("self", {**self.world["self"], "name": name})

    @property
    def character(self) -> str:
        """Whose operations are shown (266 §7.4)."""
        own, session = self.world["self"] or {}, self.world["session"] or {}
        return str(own.get("name") or "") if session.get("scene") == "map" else ""

    # --- the player ----------------------------------------------------------------------------

    def takeover(self, what: str = "move") -> None:
        self.event("ManualTakeover", what=what)
        self._cancel_unsent("Superseded")
        self._drop_lease(self._holder, "takeover")

    def revoke(self, *names: str) -> None:
        self.granted -= set(names)
        self.access_epoch += 1
        self.event(
            "AccessChanged",
            accessEpoch=self.access_epoch,
            reason="revoked",
            grantedPermissions=sorted(self.granted),
        )

    def grant(self, *names: str) -> None:
        self.granted |= set(names)
        self.access_epoch += 1
        self.event(
            "AccessChanged",
            accessEpoch=self.access_epoch,
            reason="granted",
            grantedPermissions=sorted(self.granted),
        )

    def answer(self, yes: bool) -> None:
        """The player presses a button in the question about active mode."""
        waiting, self.waiting_for_player = self.waiting_for_player, None
        assert waiting is not None, "nobody has asked"
        if yes:
            self._accept(waiting)
        else:
            waiting["status"] = "rejected"

    def press(self, control: str, value: Any = None, *, revision: int | None = None, panel: str = "main") -> None:
        shown = self.panels[panel].get("revision", 0) if revision is None else revision
        self.event("UiControlTriggered", panelId=panel, controlId=control, value=value, revision=shown)

    def settle(self, operation_id: str, state: str, reason: str | None = None) -> None:
        operation = self.operations[operation_id]
        operation.summary |= {"state": state, "reason": reason, "updatedMs": self.now_ms()}
        self._ticket_number += 1
        operation.number = self._ticket_number
        self._changed.set()
        if self._deferred is not None and not self._consuming():
            waiting, self._deferred = self._deferred, None
            self._accept(waiting)

    # --- what went wrong and what was asked ----------------------------------------------------

    def fail(self, cmd: str, code: str, message: str = "", retry_after_ms: int | None = None, times: int = 1) -> None:
        self.trouble[cmd].append(Trouble("refuse", times, Refused(code, message, retry_after_ms)))

    def upset(self, cmd: str, what: str, *, times: int = 1, sec: float = 0.0, raw: bytes = b"") -> None:
        self.trouble[cmd].append(Trouble(what, times, sec=sec, raw=raw))

    def asked(self, cmd: str) -> list[Data]:
        return [params for name, params in self.log if name == cmd]

    @property
    def lease_held(self) -> bool:
        return self._holder is not None

    # --- the wire ------------------------------------------------------------------------------

    async def _serve(self, reader: asyncio.StreamReader, writer: asyncio.StreamWriter) -> None:
        task = asyncio.current_task()
        assert task is not None
        self._handlers.add(task)
        self.accepted += 1
        connection = Connection(writer)
        try:
            while True:
                line = await reader.readuntil(b"\n")
                if len(line) > self.limits["requestBytes"] + 1:
                    return
                message = json.loads(line)
                number = message.get("id")
                if type(number) is not int or number <= connection.last_id:
                    return
                connection.last_id = number
                if not await self._take(connection, message):
                    return
        except (asyncio.IncompleteReadError, asyncio.LimitOverrunError, OSError, ValueError):
            pass
        except asyncio.CancelledError:
            pass
        except BaseException as error:
            self.crashes.append(error)
        finally:
            if self._connection is connection:
                await self.disconnect()
            writer.close()
            self._handlers.discard(task)

    async def _take(self, connection: Connection, message: Data) -> bool:
        """False: hang up."""
        cmd, number = message.get("cmd"), message["id"]
        if not connection.greeted:
            if cmd != "plugin.hello":
                return False
            return self._greet(connection, message)
        params = message.get("params", {})
        self.log.append((cmd, {k: v for k, v in params.items() if k not in SECRET}))
        trouble = self._next_trouble(cmd)
        if trouble is not None and trouble.what == "cut_before":
            await self.disconnect()
            return False
        if trouble is not None and trouble.what == "ignore":
            return True
        if trouble is not None and trouble.what == "raw":
            connection.writer.write(trouble.raw)
            return True
        if trouble is not None and trouble.what == "slow":
            self._spawn(connection, self._later(connection, number, cmd, params, trouble.sec))
            return True
        if cmd == "api.poll_tick" and connection.polling:
            trouble = Trouble("refuse", error=Refused("RateLimited", "one at a time", 50))
        if cmd == "api.poll_tick" and trouble is None:
            self._spawn(connection, self._poll(connection, number, params))
            return True
        reply = self._answer(connection, number, cmd, params, trouble.error if trouble else None)
        if trouble is not None and trouble.what == "cut_after":
            await self.disconnect()
            return False
        if trouble is None or trouble.what != "silent":
            connection.writer.write(reply)
            if trouble is not None and trouble.what == "twice":
                connection.writer.write(reply)
        return True

    def _next_trouble(self, cmd: str) -> Trouble | None:
        waiting = self.trouble.get(cmd)
        if not waiting:
            return None
        trouble = waiting[0]
        trouble.times -= 1
        if trouble.times <= 0:
            waiting.pop(0)
        return trouble

    def _spawn(self, connection: Connection, work: Any) -> None:
        async def guarded() -> None:
            try:
                await work
            except (OSError, asyncio.CancelledError):
                pass
            except BaseException as error:
                self.crashes.append(error)

        task = asyncio.create_task(guarded())
        connection.tasks.add(task)
        task.add_done_callback(connection.tasks.discard)
        # Cancelled before it began: nobody will await it.
        task.add_done_callback(lambda _: work.close())

    async def _later(self, connection: Connection, number: int, cmd: str, params: Data, sec: float) -> None:
        reply = self._answer(connection, number, cmd, params, None)
        await asyncio.sleep(sec)
        connection.writer.write(reply)

    async def _poll(self, connection: Connection, number: int, params: Data) -> None:
        until = time.monotonic() + min(params.get("waitMs", 0), self.limits["maxWaitMs"]) / 1000
        connection.polling = True
        try:
            while not self._has_news(connection, params) and (left := until - time.monotonic()) > 0:
                self._changed.clear()
                with contextlib.suppress(TimeoutError):
                    await asyncio.wait_for(self._changed.wait(), left)
        finally:
            connection.polling = False
        connection.writer.write(self._answer(connection, number, "api.poll_tick", params, None))

    def _has_news(self, connection: Connection, params: Data) -> bool:
        known = params.get("knownRevisions", {})
        return (
            self._event_seq > params.get("afterEventSeq", 0)
            or self._ticket_number > connection.tickets_to
            or connection.stream_epochs != self._epochs()
            or any(self._revision(name) != known.get(name) for name in params.get("sections", ()))
        )

    def _answer(self, connection: Connection, number: int, cmd: str, params: Data, error: Refused | None) -> bytes:
        try:
            if error is not None:
                raise error
            message: Data = {"id": number, "ok": True, "result": self._carry_out(connection, cmd, params)}
        except Refused as refusal:
            told: Data = {"code": refusal.code, "message": refusal.message}
            if refusal.retry_after_ms is not None:
                told["retryAfterMs"] = refusal.retry_after_ms
            message = {"id": number, "ok": False, "error": told}
        return json.dumps(message, ensure_ascii=False).encode() + b"\n"

    # --- the commands --------------------------------------------------------------------------

    def _greet(self, connection: Connection, message: Data) -> bool:
        def refuse(code: str) -> bool:
            error = {"id": message["id"], "ok": False, "error": {"code": code, "message": "no"}}
            connection.writer.write(json.dumps(error).encode() + b"\n")
            return False

        if message.get("protocolVersion") != self.protocol_version:
            return refuse("VersionMismatch")
        if message.get("token") not in self._tokens or message.get("pluginId") != PLUGIN or self._connection:
            return refuse("AuthFailed")
        self._tokens.discard(message["token"])
        connection.greeted = True
        connection.read_to = self._event_seq
        self._connection = connection
        result = {
            "protocolVersion": self.protocol_version,
            "clientApi": self.client_api,
            "hostPid": self.pid,
            "pluginId": PLUGIN,
            "generation": self.generation,
            "sessionEpoch": self.session_epoch,
            "mapEpoch": self.map_epoch,
            "controlEpoch": self.control_epoch,
            "profileEpoch": self.profile_epoch,
            "accessEpoch": self.access_epoch,
            "mode": self.mode,
            "grantedPermissions": sorted(self.granted),
            "capabilities": sorted(self.capabilities),
            "catalogVersion": self.catalog_version,
            "pendingOperations": [],
            "limits": self.limits,
            **self.hello_extra,
        }
        connection.writer.write(json.dumps({"id": message["id"], "ok": True, "result": result}).encode() + b"\n")
        return True

    def _carry_out(self, connection: Connection, cmd: str, params: Data) -> Data:
        if cmd not in self.capabilities or cmd not in METHODS:
            raise Refused("Unsupported", cmd)
        handler: Callable[[Connection, Data], Data] = getattr(self, "_" + cmd.replace(".", "_"))
        return handler(connection, params)

    def _epochs(self) -> tuple[int, int, int]:
        return self.session_epoch, self.map_epoch, self.access_epoch

    def _may(self, need: str) -> bool:
        return any(name.startswith(need) for name in self.granted) if need.endswith(".") else need in self.granted

    def _check_sections(self, names: list[str]) -> None:
        for name in names:
            if name not in NEEDS or f"section:{name}" not in self.capabilities:
                raise Refused("Unsupported", name)
            if NEEDS[name] and not self._may(NEEDS[name]):
                raise Refused("Forbidden", name)

    def _head(self, connection: Connection, event_seq: int) -> Data:
        return {
            "streamId": connection.stream,
            "sessionEpoch": self.session_epoch,
            "mapEpoch": self.map_epoch,
            "accessEpoch": self.access_epoch,
            "frame": self._frame,
            "eventSeq": event_seq,
            "nowMs": self.now_ms(),
        }

    def _new_stream(self, connection: Connection, names: list[str]) -> None:
        self._streams += 1
        connection.stream = f"s{self._streams}"
        connection.stream_sections, connection.stream_epochs = tuple(sorted(names)), self._epochs()

    def _full(self, name: str) -> Data:
        return {"mode": "full", "revision": self._revision(name), "data": copy.deepcopy(self.world[name])}

    def _api_snapshot(self, connection: Connection, params: Data) -> Data:
        names = params["sections"]
        self._check_sections(names)
        self._new_stream(connection, names)
        head = self._head(connection, connection.read_to)
        return self._paged(connection, {**head, "sections": {name: self._full(name) for name in names}})

    def _api_poll_tick(self, connection: Connection, params: Data) -> Data:
        if (epoch := params.get("controlEpoch")) is not None and self._holds(connection, epoch):
            self._renew()
        after = params["afterEventSeq"]
        if params["streamId"] != connection.stream or connection.stream_epochs != self._epochs():
            connection.read_to = max(connection.read_to, min(after, self._event_seq))
            raise Refused("Gap", "another stream")
        names, known = params["sections"], params["knownRevisions"]
        self._check_sections(names)
        connection.read_to = after
        events = [event for event in self._events if event["seq"] > after]
        if len(events) != self._event_seq - after:
            connection.read_to = self._event_seq
            raise Refused("Gap", "events lost")
        if tuple(sorted(names)) != connection.stream_sections:
            self._new_stream(connection, names)
            known = {}
        tickets = [op.summary for op in self._of_character() if op.number > connection.tickets_to]
        connection.tickets_to = self._ticket_number
        reply = {
            **self._head(connection, self._event_seq),
            "events": events,
            "sections": {name: self._changes(name, known.get(name)) for name in names},
            "tickets": copy.deepcopy(tickets),
        }
        return self._paged(connection, reply)

    def _changes(self, name: str, known: int | None) -> Data:
        now = self._revision(name)
        if known == now:
            return {"mode": "unchanged", "revision": now}
        old = self._old.get((name, known or -1))
        if name not in KEYED or old is None:
            return self._full(name)
        new = self.world[name]
        return {
            "mode": "delta",
            "baseRevision": known,
            "revision": now,
            "removed": [key for key in old if key not in new],
            "upsert": {key: value for key, value in new.items() if old.get(key) != value},
        }

    def _paged(self, connection: Connection, reply: Data) -> Data:
        long = len(json.dumps(reply, ensure_ascii=False).encode()) > self.limits["responseBytes"] - 200
        if not long and self.page_records is None:
            return reply
        sections, pages = reply.pop("sections"), [dict[str, Any]()]
        room = self.page_records or 50
        left = room
        for name, section in sections.items():
            field_name = {"full": "data", "delta": "upsert"}.get(section["mode"])
            if field_name is None or name not in KEYED:
                pages[-1][name] = section
                continue
            records = list(section[field_name].items())
            while True:
                part = {**section, field_name: dict(records[:left])}
                if name in pages[-1] or any(name in page for page in pages[:-1]):
                    part.pop("removed", None)
                pages[-1][name] = part
                records, left = records[left:], left - len(records[:left])
                if left <= 0:
                    pages.append({})
                    left = room
                if not records:
                    break
        pages = [page for page in pages if page] or [{}]
        if len(pages) == 1:
            return {**reply, "sections": pages[0]}
        name = f"p{len(connection.pages) + 1}"
        connection.pages.clear()
        connection.pages[name] = (reply, pages)
        return {**reply, "sections": pages[0], "snapshotId": name, "nextCursor": "1"}

    def _api_page(self, connection: Connection, params: Data) -> Data:
        if self.expire_pages > 0:
            self.expire_pages -= 1
            connection.pages.clear()
        found = connection.pages.get(params["snapshotId"])
        if found is None or connection.stream_epochs != self._epochs():
            raise Refused("PageExpired")
        reply, pages = found
        at = int(params["cursor"])
        rest = {key: value for key, value in reply.items() if key not in ("events", "tickets")}
        following = str(at + 1) if at + 1 < len(pages) else None
        return {**rest, "sections": pages[at], "snapshotId": params["snapshotId"], "nextCursor": following}

    # --- control -------------------------------------------------------------------------------

    def _holds(self, connection: Connection | None, epoch: int) -> bool:
        return connection is not None and self._holder is connection and epoch == self.control_epoch

    def _renew(self) -> None:
        self._lease_until = time.monotonic() + self.limits["leaseMs"] / 1000

    async def _watch_lease(self) -> None:
        while True:
            await asyncio.sleep(0.01)
            if self._holder is not None and time.monotonic() > self._lease_until:
                self._cancel_unsent("LeaseLost")
                self._drop_lease(self._holder, "expired")

    def _drop_lease(self, connection: Connection | None, reason: str) -> None:
        if connection is None or self._holder is not connection:
            return
        self._holder = None
        self.control_epoch += 1
        self.event("ControlChanged", controlEpoch=self.control_epoch, reason=reason)

    def _cancel_unsent(self, reason: str) -> None:
        for operation_id, operation in self.operations.items():
            if operation.summary["state"] in ("Proposed", "Queued", "Approaching"):
                self.settle(operation_id, "Cancelled", reason)

    def _control_acquire(self, connection: Connection, params: Data) -> Data:
        if self.mode != "active" or "control.acquire" not in self.granted:
            raise Refused("Forbidden", "observe")
        if self._holder is not None:
            raise Refused("LeaseLost", "held")
        self._holder = connection
        self.control_epoch += 1
        self._renew()
        self.event("ControlChanged", controlEpoch=self.control_epoch)
        return {"controlEpoch": self.control_epoch, "leaseMs": self.limits["leaseMs"]}

    def _control_heartbeat(self, connection: Connection, params: Data) -> Data:
        if not self._holds(connection, params["controlEpoch"]):
            raise Refused("LeaseLost")
        self._renew()
        return {"leaseMs": self.limits["leaseMs"]}

    def _control_release(self, connection: Connection, params: Data) -> Data:
        if self._holds(connection, params["controlEpoch"]):
            self._cancel_unsent("released")
            self._drop_lease(connection, "released")
        return {}

    # --- settings ------------------------------------------------------------------------------

    def _committed(self, candidate: Data) -> Data:
        return {"status": candidate["status"], "profileEpoch": self.profile_epoch, "mode": self.mode}

    def _accept(self, candidate: Data) -> None:
        candidate["status"] = "committed"
        self.profile_epoch += 1
        if candidate["mode"] != self.mode:
            self.mode = candidate["mode"]
            self.event("ModeChanged", mode=self.mode, profileEpoch=self.profile_epoch)

    def _profile_commit(self, connection: Connection, params: Data) -> Data:
        expected = {"expectedProfileEpoch", "candidateId", "mode", "permissions", "summary"}
        if set(params) != expected:
            raise Refused("InvalidParams", str(set(params) ^ expected))
        known = self._candidates.get(params["candidateId"])
        if known is not None:
            return self._committed(known)
        if params["mode"] == "observe":
            self.waiting_for_player = None
            self._cancel_unsent("ModeChanged")
            self._drop_lease(self._holder, "revoked")
        if params["expectedProfileEpoch"] != self.profile_epoch:
            raise Refused("StaleEpoch", "profile")
        if not set(params["permissions"]) <= self.granted:
            raise Refused("Forbidden", ", ".join(sorted(set(params["permissions"]) - self.granted)))
        candidate = {**params, "status": "awaiting_confirmation"}
        self._candidates[params["candidateId"]] = candidate
        if params["mode"] == "active" and self.mode != "active" and not self.allow_active:
            self.waiting_for_player = candidate
        elif self.holds_settings and self._consuming():
            candidate["status"] = "pending_operations"
            self._deferred = candidate
        else:
            self._accept(candidate)
        return self._committed(candidate)

    def _consuming(self) -> bool:
        return any(op.summary["kind"] in CONSUMING and op.summary["state"] in OPEN for op in self._of_character())

    def _profile_status(self, connection: Connection, params: Data) -> Data:
        name = params.get("candidateId")
        if name is None:
            return self._committed({"status": "committed"})
        if name not in self._candidates:
            raise Refused("NotFound", name)
        return self._committed(self._candidates[name])

    # --- operations ----------------------------------------------------------------------------

    def _action_submit(self, connection: Connection, params: Data) -> Data:
        wanted = {"operationId", "generation", "sessionEpoch", "mapEpoch", "controlEpoch", "profileEpoch"}
        wanted |= {"accessEpoch", "ttlMs", "kind", "args"}
        if set(params) - {"reason"} != wanted or not 1 <= params["ttlMs"] <= 60_000:
            raise Refused("InvalidParams", str(set(params) ^ wanted))
        operation_id, kind, args = params["operationId"], params["kind"], params["args"]
        if kind not in ACTIONS or f"action:{kind}" not in self.capabilities:
            raise Refused("Unsupported", kind)
        need, keys = ACTIONS[kind]
        if set(args) != keys:
            raise Refused("InvalidParams", f"{kind}: {sorted(set(args) ^ keys)}")
        meaning = (kind, json.dumps(args, sort_keys=True))
        known = self.operations.get(operation_id)
        if known is not None:
            if known.meaning != meaning:
                raise Refused("OperationConflict", operation_id)
            return self._taken(known, True)
        if self.mode != "active" or not self._may(need):
            raise Refused("Forbidden", need)
        if not self._holds(connection, params["controlEpoch"]):
            raise Refused("LeaseLost")
        if (params["generation"], params["sessionEpoch"], params["mapEpoch"], params["profileEpoch"]) != (
            self.generation,
            self.session_epoch,
            self.map_epoch,
            self.profile_epoch,
        ) or params["accessEpoch"] != self.access_epoch:
            raise Refused("StaleEpoch")
        self._ticket_number += 1
        now = self.now_ms()
        summary = {
            "operationId": operation_id,
            "ticketId": f"t{self._ticket_number}",
            "kind": kind,
            "args": args,
            "state": "Queued",
            "reason": None,
            "createdMs": now,
            "updatedMs": now,
            "expiresMs": now + params["ttlMs"],
        }
        operation = Operation(summary, meaning, params, self._ticket_number, self.character)
        self.operations[operation_id] = operation
        self.carried_out[operation_id] += 1
        state = self.on_submit(operation)
        if state != "hold":
            self.settle(operation_id, state)
        return self._taken(operation, False)

    def _taken(self, operation: Operation, duplicate: bool) -> Data:
        """Only this much comes back at once; the rest is in the next poll."""
        told = {key: operation.summary[key] for key in ("operationId", "ticketId", "state")}
        return {**told, "duplicate": duplicate}

    def _summary(self, operation: Operation) -> Data:
        return copy.deepcopy(operation.summary)

    def _action_check(self, connection: Connection, params: Data) -> Data:
        return {"ok": params["kind"] in ACTIONS, "reason": None}

    def _action_lookup(self, connection: Connection, params: Data) -> Data:
        for operation in self._of_character():
            if params.get("operationId", operation.summary["operationId"]) == operation.summary["operationId"] and (
                params.get("ticketId", operation.summary["ticketId"]) == operation.summary["ticketId"]
            ):
                return self._summary(operation)
        raise Refused("NotFound", "unknown operation")

    def _action_cancel(self, connection: Connection, params: Data) -> Data:
        found = self._action_lookup(connection, params)
        if found["state"] in ("Proposed", "Queued", "Approaching"):
            self.settle(found["operationId"], "Cancelled", "Cancelled")
        return self._action_lookup(connection, params)

    def _of_character(self) -> list[Operation]:
        return [op for op in self.operations.values() if self.character and op.character == self.character]

    def _action_pending(self, connection: Connection, params: Data) -> Data:
        return {"operations": [self._summary(op) for op in self._of_character() if op.summary["state"] in OPEN]}

    # --- questions -----------------------------------------------------------------------------

    def _query_resolve_name(self, connection: Connection, params: Data) -> Data:
        rows = params["requests"]
        if len(rows) > self.limits["maxBatch"]:
            raise Refused("InvalidParams", "too many")
        results = [
            {"key": row["key"], **self.names.get((row["domain"], row["query"]), {"status": "not_found"})}
            for row in rows
        ]
        return {"catalogVersion": self.catalog_version, "results": results}

    def _query_catalog(self, connection: Connection, params: Data) -> Data:
        if len(params["ids"]) > self.limits["maxBatch"]:
            raise Refused("InvalidParams", "too many")
        if not self.has_catalog:
            raise Refused("Unsupported", "agent_catalog.tsv is not installed")
        found = [self.rows.get((params["domain"], id_)) for id_ in params["ids"]]
        return {"catalogVersion": self.catalog_version, "rows": [row for row in found if row is not None]}

    def _on_map(self, params: Data) -> tuple[tuple[int, int], tuple[int, int]]:
        if "query.path" not in self.granted:
            raise Refused("Forbidden", "query.path")
        if params["mapEpoch"] != self.map_epoch:
            raise Refused("StaleEpoch", "map")
        (x, y), (to_x, to_y) = params["from"], params["to"]
        return (x, y), (to_x, to_y)

    def _straight(self, start: tuple[int, int], goal: tuple[int, int]) -> list[tuple[int, int]]:
        cells, at = [start], start
        while at != goal:
            at = tuple(a + (b > a) - (b < a) for a, b in zip(at, goal, strict=True))  # type: ignore[assignment]
            cells.append(at)
        return cells

    def _query_path(self, connection: Connection, params: Data) -> Data:
        cells = self._straight(*self._on_map(params))
        if self.walls & set(cells):
            return {"reachable": False, "cells": [], "cost": None}
        return {"reachable": True, "cells": cells, "cost": 10 * len(cells)}

    def _query_los(self, connection: Connection, params: Data) -> Data:
        cells = self._straight(*self._on_map(params))
        return {"clear": not self.walls & set(cells), "inRange": len(cells) - 1 <= params["range"]}

    # --- login ---------------------------------------------------------------------------------

    def _at_login(self) -> Data:
        if self.world["session"]["scene"] != "login":
            raise Refused("InvalidParams", "not at the login")
        return {}

    def _session_login(self, connection: Connection, params: Data) -> Data:
        return self._at_login()

    _session_select_server = _session_submit_pin = _char_select = _char_create = _session_login

    # --- panel ---------------------------------------------------------------------------------

    def _ui_register_panel(self, connection: Connection, params: Data) -> Data:
        if "ui.panel" not in self.granted:
            raise Refused("Forbidden", "ui.panel")
        # As check_panel (ro_client/src/plugins/plugin_ui.cpp): one thing that does not fit, and there is no panel.
        if len(params["controls"]) > 32:
            raise Refused("InvalidParams", "more than 32 controls")
        for control in params["controls"]:
            if control["type"] == "select":
                if not 1 <= len(control.get("options") or ()) <= 64:
                    raise Refused("InvalidParams", "a select needs 1 to 64 options")
                if not all(_one_short_line(option) for option in control["options"]):
                    raise Refused("InvalidParams", "an option must be one short line of text")
        self.panels[params["panelId"]] = {**params, "revision": 0, "rows": []}
        self.registered.append(("panel", params))
        return {}

    def _ui_update_panel(self, connection: Connection, params: Data) -> Data:
        panel = self.panels.get(params["panelId"])
        if panel is None or params["revision"] <= panel["revision"]:
            raise Refused("StaleRevision")
        known = {control["id"] for control in panel["controls"]}
        shown = {id_ for row in params["rows"] if row["type"] == "controls" for id_ in row["ids"]}
        if not shown <= known:
            raise Refused("InvalidParams", str(shown - known))
        if not set(params.get("values", {})) <= known:
            raise Refused("InvalidParams", "values")
        panel |= {"revision": params["revision"], "rows": params["rows"], "values": params.get("values", {})}
        return {}

    def _ui_publish_overlay(self, connection: Connection, params: Data) -> Data:
        if params["mapEpoch"] != self.map_epoch:
            raise Refused("StaleEpoch", "map")
        self.overlay = params
        return {}

    def _cmd_register(self, connection: Connection, params: Data) -> Data:
        self.registered.append(("command", params))
        return {}

    def _input_register_action(self, connection: Connection, params: Data) -> Data:
        self.registered.append(("hotkey", params))
        return {}
