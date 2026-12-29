"""The game as a source. ``connect_live`` gives everything a run needs of the link to the game.

Unlike the mock this source keeps time itself: ``next_frame`` comes back about every FRAME_SEC, at once when something
urgent happened. Step the controller as fast as it goes (ui.runner.NoWait).
"""

from __future__ import annotations

import asyncio
import contextlib
import time
from dataclasses import dataclass, replace
from typing import TYPE_CHECKING, Any

from ro_agent import PLUGIN_ID
from ro_agent.engine import events as kinds
from ro_agent.engine.clock import Clock
from ro_agent.engine.ports import Sink, Source
from ro_agent.engine.types import Epochs, Frame, GameEvent, SelfState, SourceKind, Ticket
from ro_agent.ipc.client import CALL_SEC, ConnectInfo
from ro_agent.ipc.convert import Converter, Reading, build_frame, game_event
from ro_agent.ipc.protocol import EventMessage
from ro_agent.ipc.queries import LiveCatalog, LiveQueries
from ro_agent.ipc.session import LinkState, LiveSession, Reconnect
from ro_agent.sources.live_sink import LiveSink

FRAME_SEC = 0.1
# Urgent news does not make frames come faster than this.
SHORTEST_SEC = 0.02
# How long past its time a frame is waited for before the engine is told that there is none.
LATE_SEC = 0.25


class LiveSource:
    def __init__(self, session: LiveSession, queries: LiveQueries, *, frame_sec: float = FRAME_SEC) -> None:
        self._session, self._queries, self._frame_sec = session, queries, frame_sec
        self._converter = Converter(session.clock.to_ours, self._from_unix)
        self._index = 0
        self._event_seq = 0
        self._last: Frame | None = None
        self._last_at = 0.0
        # We held control when the last frame was made.
        self._held = False
        self._told_end = False
        self.problem: str | None = None

    def _from_unix(self, seconds: int) -> int:
        """The time of day at which a quest ends, on the clock of the frames."""
        return self._session.clock.now_ms() + round((seconds - time.time()) * 1000)

    @property
    def kind(self) -> SourceKind:
        return SourceKind.LIVE

    @property
    def clock(self) -> Clock:
        return self._session.clock

    async def start(self) -> None: ...

    def set_pace(self, frame_sec: float) -> None:
        """timeouts.tick_interval_sec: from the next frame on. Urgent news still makes one at once."""
        self._frame_sec = frame_sec

    def set_running(self, running: bool) -> None:
        """The game does not stop for us."""

    async def close(self) -> None:
        await self._session.close()

    async def next_frame(self) -> Frame | None:
        session = self._session
        if session.grace_ms is not None or (session.ended.is_set() and self._told_end):
            return None
        session.engine_step()
        with session.engine_waiting():
            await self._turn()
            if session.grace_ms is not None:
                return None
            session.news.clear()
            session.urgent.clear()
            if session.whole and session.state is LinkState.READY:
                frame = await self._whole()
            else:
                frame = self._partial()
        self._last_at = asyncio.get_running_loop().time()
        return frame

    async def _turn(self) -> None:
        """Until the next frame is due and there is news for it, or something cannot wait."""
        session, now = self._session, asyncio.get_running_loop().time()
        with contextlib.suppress(TimeoutError):
            async with asyncio.timeout(max(0.0, self._last_at + SHORTEST_SEC - now)):
                await session.ended.wait()
        with contextlib.suppress(TimeoutError):
            async with asyncio.timeout(max(0.0, self._last_at + self._frame_sec - now)):
                await session.urgent.wait()
        with contextlib.suppress(TimeoutError):
            async with asyncio.timeout(LATE_SEC):
                await session.news.wait()
                # A new copy after a change of map takes a moment and is worth waiting for.
                while session.state is LinkState.SYNCING and not session.ended.is_set():
                    session.news.clear()
                    await session.news.wait()

    async def _whole(self) -> Frame:
        session = self._session
        # Everything of one state is taken before the first wait: the copy goes on changing after it.
        reading = self._converter.read(session.mirror.sections)
        said, tickets = session.inbox.take()
        epochs, seen = self._epochs(), session.mirror.now_ms
        observed = session.clock.now_ms() if seen is None else session.clock.to_ours(seen)
        events = self._events(said)
        self._say_bad(reading)
        if reading.usable and reading.parts["units"]:
            units = await self._queries.measure(reading.parts["units"], reading.parts["self"].cell)
            reading = replace(reading, parts={**reading.parts, "units": units})
        frame = build_frame(
            reading,
            index=self._index,
            now_ms=session.clock.now_ms(),
            observed_ms=observed,
            epochs=epochs,
            events=events,
            tickets=tickets,
        )
        control = session.control
        return self._hand_out(replace(frame, pay_left=control.pay_left, pay_once=control.pay_once))

    def _partial(self) -> Frame:
        """No whole state now: the last one again, marked as nothing to act on. Told once, not ten times a second."""
        session, last = self._session, self._last
        linked = session.state in (LinkState.READY, LinkState.SYNCING)
        connected = linked and last is not None and last.connected
        if session.ended.is_set():
            self._told_end = True
        elif last is not None and not last.complete and last.connected == connected and not session.inbox.tickets:
            return last
        said: list[EventMessage] = []
        tickets: tuple[Ticket, ...] = ()
        if linked:
            tickets, session.inbox.tickets = tuple(session.inbox.tickets.values()), {}
        else:
            said, tickets = session.inbox.take()
        base = last or Frame(0, 0, Epochs(), SelfState())
        epochs = self._epochs()
        if linked:
            # A new session or map shows together with the event that explains it, in the next whole frame.
            before = base.epochs
            epochs = replace(epochs, session=before.session, map=before.map, access=before.access)
        return self._hand_out(
            replace(
                base,
                index=self._index,
                now_ms=session.clock.now_ms(),
                epochs=epochs,
                events=self._events(said),
                tickets=tickets,
                connected=connected,
                complete=False,
            )
        )

    def _hand_out(self, frame: Frame) -> Frame:
        self._index += 1
        self._last = frame
        self._held = self._session.control.epoch is not None
        return frame

    def _epochs(self) -> Epochs:
        """Control and settings as the controller knows them: see Control.shown_control."""
        control = self._session.control
        return replace(self._session.epochs, control=control.for_a_frame(), profile=control.shown_profile)

    def _events(self, said: list[EventMessage]) -> tuple[GameEvent, ...]:
        now, at = self._session.clock.now_ms(), self._session.clock.to_ours
        held = self._held or self._session.control.epoch is not None
        found = []
        for event in said:
            if event.type == kinds.TAKEOVER and (not held or (event.data or {}).get("held") is False):
                # The player plays and we only look on: there is nothing to take over.
                event = event.model_copy(update={"type": kinds.PLAYER_ACTED})
            self._event_seq += 1
            found.append(game_event(event, self._event_seq, now, at))
        return tuple(found)

    def _say_bad(self, reading: Reading) -> None:
        self.problem = "、".join(f"{name}（{where}）" for name, where in reading.bad.items()) or None


@dataclass(frozen=True, slots=True)
class LiveLink:
    session: LiveSession
    source: LiveSource
    sink: LiveSink
    queries: LiveQueries
    catalog: LiveCatalog

    @property
    def ended_reason(self) -> str | None:
        return self.session.ended_reason

    async def call(
        self, cmd: str, params: dict[str, Any] | None = None, *, limit_sec: float = CALL_SEC
    ) -> dict[str, Any]:
        """Any command of 266 §16. Raises IpcError, whose message is for the player and never quotes a parameter."""
        return await self.session.call(cmd, params, limit_sec=limit_sec)

    async def close(self) -> None:
        """Gives control back and closes the connection. Safe to call twice; the source's close does it too."""
        await self.session.close()


async def connect_live(
    info: ConnectInfo, *, plugin_id: str = PLUGIN_ID, reconnect: Reconnect | None = None
) -> LiveLink:
    """Connected, greeted and with a first whole state when it returns. Raises IpcError.

    ``reconnect``: gives a new one-time token after the link was lost, None to give up. Without it a lost link ends
    the run.
    """
    session = LiveSession(info, plugin_id=plugin_id, reconnect=reconnect)
    await session.open()
    queries = LiveQueries(session, session.clock.now_ms)
    return LiveLink(session, LiveSource(session, queries), LiveSink(session), queries, LiveCatalog(queries))


if TYPE_CHECKING:
    _source: type[Source] = LiveSource
    _sink: type[Sink] = LiveSink
