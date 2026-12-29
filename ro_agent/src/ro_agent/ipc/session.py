"""The whole life of one link to the game: connect, say hello, copy the state, follow it, and start over (267 §5).

One background task owns the copy. It hands out nothing but whole states: while pages are missing or something did not
fit, ``news`` stays quiet and ``whole`` is False. After every new copy the host is asked for its open operations
before the state counts as whole.
"""

from __future__ import annotations

import asyncio
import contextlib
from collections.abc import Awaitable, Callable, Iterator, Sequence
from contextlib import contextmanager
from dataclasses import dataclass, field, replace
from enum import StrEnum
from itertools import count
from typing import Any, Final

from pydantic import TypeAdapter, ValidationError

from ro_agent import PLUGIN_ID
from ro_agent.engine import events as kinds
from ro_agent.engine.types import Epochs, Ticket
from ro_agent.ipc.client import CALL_SEC, ConnectInfo, IpcClient
from ro_agent.ipc.control import Control
from ro_agent.ipc.convert import SECTIONS, allowed
from ro_agent.ipc.errors import LINK_LOST, NOT_FOR_US, PROTOCOL, RESYNC, TIMEOUT, Gap, IpcError
from ro_agent.ipc.host_clock import HostClock
from ro_agent.ipc.ledger import Ledger
from ro_agent.ipc.mirror import Mirror, News, Pages
from ro_agent.ipc.protocol import EpochFields, EventMessage, Hello, SyncReply, TicketSummary, newer
from ro_agent.rules.error_words import fault_text

WAIT_MS = 50
# Between two polls, so that a game where something always moves is not asked without end.
POLL_GAP_SEC = 0.02
# No step of the engine for this long: it hangs, and must not keep control.
ENGINE_SEC = 1.5
# Nobody takes the frames: stop asking for more.
IDLE_SEC = 3.0
# A client that loads a map answers late. Only after this long is it taken for dead.
DEAD_SEC = 20.0
TROUBLE_SPAN_SEC = 3600.0
TROUBLE_WAIT_SEC = 2.0
RESYNC_WAIT_SEC = (0.0, 0.05, 0.2, 0.5, 1.0)
RECONNECT_WAIT_SEC = (0.2, 0.5, 1.0, 2.0, 5.0)
STOPPED: Final = "遊戲要求外掛結束"
GONE: Final = "遊戲已經關閉"

#: These wake the engine at once instead of at the next tick.
URGENT: Final = frozenset(
    {
        kinds.TAKEOVER,
        kinds.MAP_CHANGED,
        kinds.DISCONNECTED,
        # Ours, or that of what we fight: then there is something to pick up.
        kinds.DEATH,
        kinds.DIALOG_OPENED,
        "SessionChanged",
        kinds.CONTROL_CHANGED,
        "ModeChanged",
        "AccessChanged",
        "CastStarted",
        "UiControlTriggered",
        "Resumed",
        "LocalCommand",
        "HotkeyTriggered",
    }
)

Reconnect = Callable[[], Awaitable[ConnectInfo | None]]
Listener = Callable[[EventMessage], None]


class LinkState(StrEnum):
    CONNECTING = "connecting"
    SYNCING = "syncing"
    READY = "ready"
    RECONNECTING = "reconnecting"
    CLOSED = "closed"


@dataclass(slots=True)
class Inbox:
    """What has come in since the last frame."""

    events: list[EventMessage] = field(default_factory=list)
    tickets: dict[str, Ticket] = field(default_factory=dict)

    def put(self, tickets: Sequence[Ticket | None]) -> None:
        self.tickets.update({ticket.operation_id: ticket for ticket in tickets if ticket is not None})

    def take(self) -> tuple[list[EventMessage], tuple[Ticket, ...]]:
        events, tickets = self.events, tuple(self.tickets.values())
        self.events, self.tickets = [], {}
        return events, tickets


_REPLY = TypeAdapter(SyncReply)
_SUMMARIES = TypeAdapter(list[TicketSummary])


class LiveSession:
    def __init__(
        self,
        info: ConnectInfo,
        *,
        plugin_id: str = PLUGIN_ID,
        reconnect: Reconnect | None = None,
        clock: HostClock | None = None,
        wait_ms: int = WAIT_MS,
    ) -> None:
        self._info: ConnectInfo | None = info
        self._plugin_id, self._reconnect, self._wait_ms = plugin_id, reconnect, wait_ms
        self.clock = clock or HostClock()
        self.mirror = Mirror()
        self.inbox = Inbox()
        self.ledger = Ledger(self.clock.to_ours, self.clock.now_ms)
        self.epochs = Epochs()
        self.mode = "observe"
        self.control = Control(self, self._wake_now)
        self.state = LinkState.CONNECTING
        # The copy is whole and the open operations are known.
        self.whole = False
        # Set when there is something for a new frame; ``urgent`` when it should not wait for the next tick.
        self.news, self.urgent = asyncio.Event(), asyncio.Event()
        self.ended = asyncio.Event()
        self.ended_reason: str | None = None
        # The last error of our own in here, for the log.
        self.trouble: str | None = None
        self._troubles: list[float] = []
        self.grace_ms: int | None = None
        # Counts new states, so that a taker can tell whether it has this one.
        self.version = 0
        self._listeners: list[Listener] = []
        self._client: IpcClient | None = None
        self._hello: Hello | None = None
        self._granted: frozenset[str] | None = frozenset()
        # The link is lost and there is no whole copy yet over a new one.
        self.away = False
        # By the game, not by a broken link.
        self._stopped = False
        self._refused: set[str] = set()
        self._task: asyncio.Task[None] | None = None
        self._loop = asyncio.get_running_loop()
        self._engine_at = self._loop.time()
        self._engine_waits = 0
        # Whose open operations the host has listed.
        self._listed_for: tuple[int, str | None, str | None] | None = None
        # The last event taken in; None before the first copy.
        self._heard_to: int | None = None

    # --- what the others ask -------------------------------------------------------------------

    @property
    def hello(self) -> Hello:
        assert self._hello is not None, "open() first"
        return self._hello

    @property
    def ready(self) -> bool:
        return self._client is not None and self._client.usable and self.state is not LinkState.CLOSED

    @property
    def granted(self) -> frozenset[str] | None:
        """None: it has changed and the host has not said to what. Then only asking tells."""
        return self._granted

    @property
    def engine_alive(self) -> bool:
        return self._engine_waits > 0 or self._loop.time() - self._engine_at < ENGINE_SEC

    @contextmanager
    def engine_waiting(self) -> Iterator[None]:
        """The engine waits for the game: that is no sign of its hanging."""
        self._engine_waits += 1
        try:
            yield
        finally:
            self._engine_waits -= 1
            self._engine_at = self._loop.time()

    def saw(self, seen: EpochFields) -> None:
        self.epochs = newer(self.epochs, seen)

    def listen(self, listener: Listener) -> Callable[[], None]:
        """Told each event of the host once, when it comes in. Gives the way to stop it."""
        self._listeners.append(listener)

        def stop() -> None:
            with contextlib.suppress(ValueError):
                self._listeners.remove(listener)

        return stop

    async def call(
        self, cmd: str, params: dict[str, Any] | None = None, *, limit_sec: float = CALL_SEC, urgent: bool = False
    ) -> dict[str, Any]:
        client = self._client
        if client is None or self.state is LinkState.CLOSED:
            raise IpcError(LINK_LOST, sent=False)
        return await client.call(cmd, params, limit_sec=limit_sec, urgent=urgent)

    # --- life ----------------------------------------------------------------------------------

    async def open(self) -> None:
        """Ready when it returns, with a whole state. Raises IpcError."""
        try:
            info, self._info = self._info, None
            assert info is not None, "open() only once"
            await self._connect(info)
            async with asyncio.timeout(DEAD_SEC):
                await self._synchronise()
        except TimeoutError:
            await self.close()
            raise IpcError(TIMEOUT, "遊戲一直沒有給出完整的狀態") from None
        except BaseException:
            await self.close()
            raise
        self._task = asyncio.create_task(self._run(), name="ro-agent-ipc-sync")

    async def close(self) -> None:
        """Gives control back, then the connection. Safe to call twice."""
        if self.state is not LinkState.CLOSED:
            with contextlib.suppress(IpcError):
                await self.control.close()
        self._finish("已關閉連線")
        if self._task is not None and self._task is not asyncio.current_task():
            self._task.cancel()
            await asyncio.wait({self._task}, timeout=1.0)
        if self._client is not None:
            await self._client.close()

    def _finish(self, why: str) -> None:
        self.state = LinkState.CLOSED
        self.whole = False
        if not self.ended.is_set():
            self.ended_reason = why
            self.ended.set()
        self._wake_now()

    def _shutdown(self, grace_ms: int) -> None:
        if self._reconnect is not None and self._client is not None:
            # The player stopped us in the game, or closes the game. We go, but stay for as long as the game is there:
            # "start" in the game lets us in again.
            self._stopped = True
            self._client.drop(IpcError(LINK_LOST, STOPPED))
            return
        self.grace_ms = grace_ms
        self.ended_reason = STOPPED
        self.ended.set()
        self._wake_now()

    def _wake_now(self) -> None:
        self.news.set()
        self.urgent.set()

    async def _connect(self, info: ConnectInfo) -> None:
        self.state = LinkState.CONNECTING
        client = await IpcClient.open(info.port)
        client.on_shutdown = self._shutdown
        hello = await client.hello(self._plugin_id, info.token)
        before, self._client, self._hello = self._hello, client, hello
        self.clock.restart()
        self.ledger.kept_ms = hello.limits.dedup_window_ms
        self.control.new_connection()
        self.epochs = newer(Epochs(), hello)
        self.control.shown_profile = self.epochs.profile
        if before is not None:
            # Nobody will tell what happened while the link was down.
            self._heard_to = None
            self.inbox.events.append(EventMessage(seq=0, type=kinds.EVENTS_LOST))
        self.mode, self._granted, self._refused = hello.mode, hello.granted_permissions, set()
        if before is not None and (hello.host_pid is None or before.host_pid != hello.host_pid):
            self.inbox.put(self.ledger.other_host())

    async def _run(self) -> None:
        """Until the end: follow, and when that breaks, begin again."""
        try:
            while not self.ended.is_set():
                try:
                    await self._follow()
                    continue
                except IpcError as error:
                    why = error.message
                    # What we cannot read comes again with the next connection, most likely.
                    wait_sec = self._in_trouble(why) if error.code == PROTOCOL else 0.0
                except Exception as error:
                    # Ours. A new connection begins with a new copy of everything, so what broke may be gone with it.
                    why = _own_error(error)
                    wait_sec = self._in_trouble(why)
                if self.ended.is_set() or not await self._again(wait_sec):
                    self._finish(self.ended_reason or why)
                    return
        except asyncio.CancelledError:
            raise
        except Exception as error:
            self._finish(f"和遊戲同步時出錯：{fault_text(error)}")

    def _in_trouble(self, why: str) -> float:
        """Tells what broke, and how long to wait before the new connection. Behind it nobody would read what happens,
        and the state would look like a new one. Not in a circle: each trouble within the hour waits longer."""
        self.trouble = why
        now = self._loop.time()
        self._troubles = [at for at in (*self._troubles, now) if now - at < TROUBLE_SPAN_SEC]
        return min(60, TROUBLE_WAIT_SEC * len(self._troubles) ** 2)

    async def _again(self, wait_sec: float) -> bool:
        """After the link broke, and at the earliest in ``wait_sec``. False: there is no way back."""
        self.whole = False
        self.away = self._reconnect is not None
        self.state = LinkState.RECONNECTING
        self.control.new_connection()
        self._wake_now()
        if self._client is not None:
            await self._client.close()
        if self._reconnect is None:
            return False
        await asyncio.sleep(wait_sec)
        # Without an end: only the game itself, by being closed, takes the way back away.
        for number in count():
            await asyncio.sleep(RECONNECT_WAIT_SEC[min(number, len(RECONNECT_WAIT_SEC) - 1)])
            self.state = LinkState.RECONNECTING
            try:
                info = await self._reconnect()
                if info is None:
                    self.ended_reason = STOPPED if self._stopped else GONE
                    return False
                await self._connect(info)
                await self._synchronise()
                self._stopped = self.away = False
                return True
            except IpcError as error:
                if error.code == "VersionMismatch":
                    self.ended_reason = error.message
                    return False
                if error.code == PROTOCOL:
                    self.trouble = error.message
                if self._client is not None:
                    await self._client.close()
            except OSError:
                # The file with the new token is not there yet.
                continue
            except Exception as error:
                self.trouble = _own_error(error)
                if self._client is not None:
                    await self._client.close()
        raise AssertionError("count() has no end")

    # --- following -----------------------------------------------------------------------------

    def _sections(self) -> tuple[str, ...]:
        offered = self.hello.capabilities
        named = any(name.startswith("section:") for name in offered)
        return tuple(
            name
            for name in SECTIONS
            if name not in self._refused
            and (not named or f"section:{name}" in offered)
            and (self._granted is None or allowed(name, self._granted))
        )

    async def _synchronise(self) -> None:
        """A new copy and the open operations. Goes on until it has them or the link breaks."""
        self.whole = False
        self.state = LinkState.SYNCING
        tries = 0
        since = self._loop.time()
        while True:
            await asyncio.sleep(RESYNC_WAIT_SEC[min(tries, len(RESYNC_WAIT_SEC) - 1)])
            tries += 1
            wanted = self._sections()
            try:
                reply = await self._fetch("api.snapshot", {"sections": list(wanted)}, DEAD_SEC)
                news = self.mirror.begin(reply, wanted)
                # The events of one connection are numbered through, from one stream to the next.
                if self._heard_to is not None and reply.event_seq > self._heard_to:
                    self.inbox.events.append(EventMessage(seq=0, type=kinds.EVENTS_LOST))
                self._heard_to = max(self._heard_to or 0, reply.event_seq)
                self._heard(reply, news)
                await self._reconcile()
                # What happened meanwhile, so that no frame shows the change without the event that explains it.
                await self._poll(0)
            except Gap:
                continue
            except IpcError as error:
                if error.code in NOT_FOR_US:
                    await self._find_refused(wanted)
                elif error.code not in RESYNC and error.code not in (TIMEOUT, "RateLimited"):
                    raise
                if self._loop.time() - since > DEAD_SEC and error.code == TIMEOUT:
                    raise IpcError(LINK_LOST, "遊戲太久沒有回應") from None
                continue
            break
        self.whole = True
        self.state = LinkState.READY
        self.version += 1
        self._wake_now()

    async def _find_refused(self, wanted: Sequence[str]) -> None:
        """Which of the sections it was."""
        for name in wanted:
            try:
                await self._fetch("api.snapshot", {"sections": [name]}, CALL_SEC)
            except IpcError as error:
                if error.code not in NOT_FOR_US:
                    raise
                self._refused.add(name)

    async def _reconcile(self) -> None:
        """What is still open at the host, and what became of the rest (266 §5, §7.4)."""
        self._listed_for = self._who()
        try:
            result = await self.call("action.pending", urgent=True)
        except IpcError as error:
            if error.code not in NOT_FOR_US:
                raise
            result = {}
        try:
            listed = _SUMMARIES.validate_python(result.get("operations") or [])
        except ValidationError:
            raise IpcError(PROTOCOL) from None
        self.inbox.put([self.ledger.take(summary, self.epochs, self.character) for summary in listed])
        for operation_id in self.ledger.to_ask(summary.operation_id for summary in listed):
            await self.look_up(operation_id)

    def _who(self) -> tuple[int, str | None, str | None]:
        """The host lists operations by character and has none to list before the character is on a map."""
        scene, name = (self.mirror.value(section, field) for section, field in (("session", "scene"), ("self", "name")))
        return self.epochs.session, scene, name

    @property
    def character(self) -> str | None:
        """Who is on a map now."""
        _, scene, name = self._who()
        return name if scene == "map" else None

    async def look_up(self, operation_id: str) -> None:
        """Asks what became of an operation. Never sends it again."""
        entry = self.ledger.entries.get(operation_id)
        if entry is not None:
            entry.asked_ms = self.clock.now_ms()
        try:
            result = await self.call("action.lookup", {"operation_id": operation_id}, urgent=True)
            summary = TicketSummary.model_validate({"operationId": operation_id, **result})
        except ValidationError:
            return
        except IpcError as error:
            if error.code in ("NotFound", "InvalidParams"):
                self.inbox.put([self.ledger.deny(operation_id, self.epochs, self.character)])
            elif error.code == LINK_LOST:
                raise
            return
        before = entry.ticket.state if entry is not None else None
        ticket = self.ledger.take(summary, self.epochs, self.character)
        if ticket is not None and ticket.open and ticket.state is before:
            ticket = self.ledger.confirm_open(operation_id)
        self.inbox.put([ticket])

    async def _follow(self) -> None:
        silent = 0.0
        while not self.ended.is_set():
            if self._loop.time() - self._engine_at > IDLE_SEC and not self._engine_waits:
                await asyncio.sleep(POLL_GAP_SEC)
                continue
            try:
                await self._poll()
                silent = 0.0
                for operation_id in self.ledger.to_ask():
                    await self.look_up(operation_id)
            except Gap:
                await self._synchronise()
            except IpcError as error:
                if error.code in RESYNC or error.code in NOT_FOR_US:
                    # A change of map, login or access: the host tells of it in the new stream.
                    await self._synchronise()
                elif error.code == "RateLimited":
                    await asyncio.sleep((error.retry_after_ms or 100) / 1000)
                elif error.code == TIMEOUT:
                    client = self._client
                    silent = 0.0 if client is None else self._loop.time() - client.last_heard
                    self.whole = False
                    self._wake_now()
                    if silent > DEAD_SEC:
                        raise IpcError(LINK_LOST, "遊戲太久沒有回應") from None
                    # The late answer may have moved the stream on without us.
                    await self._synchronise()
                else:
                    raise
            await asyncio.sleep(POLL_GAP_SEC)

    async def _poll(self, wait_ms: int | None = None) -> None:
        mirror, wanted = self.mirror, self._sections()
        after = mirror.event_seq
        params: dict[str, Any] = {
            "stream_id": mirror.stream_id,
            "after_event_seq": after,
            "wait_ms": min(self._wait_ms if wait_ms is None else wait_ms, self.hello.limits.max_wait_ms),
            "sections": list(wanted),
            "known_revisions": mirror.known_revisions(),
        }
        if self.control.epoch is not None and self.engine_alive:
            params["control_epoch"] = self.control.epoch
        reply = await self._fetch("api.poll_tick", params, CALL_SEC)
        news = mirror.apply(reply, after, wanted)
        heard_to = self._heard_to or 0
        # A new stream may begin before what we have already had from the old one.
        self._heard(reply, replace(news, events=[event for event in news.events if event.seq > heard_to]))
        self._heard_to = max(heard_to, mirror.event_seq)
        if self._who() != self._listed_for:
            # No frame before we know what this character still has open: the planner would do it again.
            self.whole = False
            raise Gap
        self.version += 1
        self.news.set()

    async def _fetch(self, cmd: str, params: dict[str, Any], limit_sec: float) -> SyncReply:
        """A reply with all its pages."""
        first = _reply(await self.call(cmd, params, limit_sec=limit_sec, urgent=True))
        if first.next_cursor is None:
            return first
        pages = Pages(first)
        while pages.cursor is not None:
            page = {"snapshot_id": pages.snapshot_id, "cursor": pages.cursor}
            pages.add(_reply(await self.call("api.page", page, urgent=True)))
        return pages.whole()

    def _heard(self, reply: SyncReply, news: News) -> None:
        """The copy has been brought up to this reply: now everybody may know."""
        if reply.now_ms is not None:
            self.clock.heard(reply.now_ms)
        self.saw(reply)
        for event in news.events:
            self._note(event)
        self.inbox.events.extend(news.events)
        told = [self.ledger.take(summary, self.epochs, self.character) for summary in news.tickets]
        self.inbox.put(told)
        if any(ticket is not None and not ticket.open for ticket in told):
            # What was waited for is over: the next thing can be asked for at once.
            self.urgent.set()
        for event in news.events:
            for listener in tuple(self._listeners):
                # A panel that breaks must not take the link with it.
                with contextlib.suppress(Exception):
                    listener(event)

    def _note(self, event: EventMessage) -> None:
        data = event.data or {}
        if event.type in (kinds.CONTROL_CHANGED, "ModeChanged", "AccessChanged", "SessionChanged", kinds.MAP_CHANGED):
            with contextlib.suppress(ValidationError):
                self.saw(EpochFields.model_validate(data))
        if event.type == "ModeChanged" and isinstance(data.get("mode"), str):
            self.mode = data["mode"]
        elif event.type == "AccessChanged":
            # Anything may be open or shut now. The next snapshot finds out.
            told = data.get("grantedPermissions")
            self._granted = frozenset(map(str, told)) if isinstance(told, list) else None
            self._refused.clear()
        self.control.heard(event)
        if event.type in URGENT:
            self.urgent.set()

    # --- for the source ------------------------------------------------------------------------

    def engine_step(self) -> None:
        self._engine_at = self._loop.time()


def _reply(result: dict[str, Any]) -> SyncReply:
    try:
        return _REPLY.validate_python(result)
    except ValidationError as error:
        first = error.errors(include_url=False, include_input=False)[0]
        where = ".".join(str(part) for part in first["loc"])
        raise IpcError(PROTOCOL, f"遊戲送來的「{where}」不符合協定") from None


def _own_error(error: Exception) -> str:
    return f"和遊戲同步時出錯：{fault_text(error)}"
