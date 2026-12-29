"""Around the controller of a live run: gets into the map, starts once, keeps the statistics, tells what is missing.

It decides nothing about play. Everything it does itself is about the login screen, and only with --launch.
"""

from __future__ import annotations

import asyncio
from collections import deque
from collections.abc import Awaitable, Callable, Collection
from dataclasses import dataclass, replace
from typing import TYPE_CHECKING, Any, Protocol

from ro_agent.behavior.login import LoginCall, LoginDriver, LoginStop
from ro_agent.config.compare import name_differences
from ro_agent.config.needs import permissions_for
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine import events
from ro_agent.engine.clock import Clock
from ro_agent.engine.ports import Command, CommandKind, ControllerPort
from ro_agent.engine.types import Frame, Mode, RunState
from ro_agent.engine.view import DashboardView, LiveStatus, LogLine
from ro_agent.rules import map_names
from ro_agent.rules.error_words import fault_text
from ro_agent.rules.names import visible
from ro_agent.telemetry.recorder import RecordingStatus
from ro_agent.telemetry.stats_store import Stats, StatsError
from ro_agent.telemetry.trips import TripRecorder

LOG_LINES = 200
# The controller says why it cannot start each time it is asked.
START_AGAIN_MS = 5_000


class LoginFailed(Exception):
    """A call of the login has failed; the message is for the player and holds no secret.

    ``unknown``: no answer came in time, which says nothing about what became of it. Seen live with six games that were
    started at once: two seconds after such an "error" the character was in the map.
    """

    def __init__(self, message: str, *, unknown: bool = False) -> None:
        super().__init__(message)
        self.unknown = unknown


Call = Callable[[str, dict[str, Any]], Awaitable[Any]]


class LinkInfo(Protocol):
    """What the connection knows and no frame tells."""

    @property
    def granted(self) -> Collection[str] | None:
        """None: just changed, not known yet."""
        ...

    @property
    def ended_reason(self) -> str | None: ...

    @property
    def trouble(self) -> str | None:
        """The last error of our own in the connection, which has begun anew after it."""
        ...


@dataclass(slots=True)
class LiveParts:
    trips: TripRecorder
    stats: Stats
    clock: Clock
    link: LinkInfo
    # Raises LoginFailed.
    call: Call
    # None: the player logs in.
    login: LoginDriver | None = None
    # Press start once when the character is in the map. Only for a client that we started for this (267 §2).
    auto_start: bool = False
    recording: Callable[[], RecordingStatus] = lambda: RecordingStatus(None, True)
    # Told timeouts.tick_interval_sec of the settings in use.
    pace: Callable[[float], None] = lambda seconds: None
    # In plain words, while there is no link to the game but a way back; None: linked, or over.
    waiting: Callable[[], str | None] = lambda: None
    # Asks the game to let us in again.
    ask_in: Callable[[], None] = lambda: None
    # Whom to play instead of the one that the settings name.
    character: str | None = None


@dataclass(slots=True)
class _About:
    """What is worked out once for each version of the settings."""

    profile: LoadedProfile
    needs: tuple[tuple[str, bool], ...] = ()
    differences: tuple[str, ...] = ()


class LiveController:
    def __init__(self, inner: ControllerPort, parts: LiveParts) -> None:
        self._inner, self._parts = inner, parts
        self._login, self._auto_start = parts.login, parts.auto_start
        self._asked_start_ms: int | None = None
        self._start_seen: tuple[RunState, str, str] | None = None
        self._frame: Frame | None = None
        self._login_text: str | None = None
        self._rests_told = 0
        self._calling: asyncio.Task[None] | None = None
        self._tasks: set[asyncio.Task[None]] = set()
        self._about: _About | None = None
        self._log: deque[LogLine] = deque(maxlen=LOG_LINES)
        self._stats_problem: str | None = None
        self._waited_for: str | None = None
        self._told_names = False
        self._trouble_told: str | None = None
        self._start_from = {RunState.READY}
        # As it was with the link still there: what goes on once we are back.
        self._was_running = False
        # The last word of the player was to pause or stop. Doing it may take a step, and the link can break just then:
        # it was not the link that stopped the play.
        self._told_to_stop = False
        # Who was played when the link broke; None before that.
        self._ran_as: str | None = None
        # At the last sight of the game: it played, or was about to by itself.
        self._wanted = False
        self._ended = self._closed = False

    # --- the port ------------------------------------------------------------------------------

    async def start(self) -> None:
        try:
            await self._parts.stats.start()
        except StatsError as error:
            # Playing goes on without; every number that is lost is counted by the store.
            self._stats_problem = str(error)
        await self._inner.start()

    async def step(self) -> bool:
        more = await self._inner.step()
        self._ended = not more
        self._tell_waiting()
        if more:
            view = self._inner.view()
            # With the link away the controller has only paused. How it was before counts then, or what was asked since.
            away = self._parts.waiting() is not None and self._was_running
            self._wanted = away or self._auto_start or view.run_state is RunState.RUNNING or view.coming_back
        profile = self._parts.trips.profile_now
        if profile is not None and (self._about is None or self._about.profile is not profile):
            self._about = _About(profile)
            self._parts.pace(profile.settings.timeouts.tick_interval_sec)
            self._spawn(self._look_into(self._about))
        frame = self._parts.trips.frame_now
        if more and frame is not None and frame is not self._frame:
            self._frame = frame
            self._see(frame)
        return more

    def post(self, command: Command) -> None:
        if command.origin != "system":
            # The player has said what they want; nothing is started behind their back after that.
            if command.kind in (CommandKind.START, CommandKind.PAUSE, CommandKind.STOP, CommandKind.QUIT):
                self._auto_start = False
                self._told_to_stop = command.kind is not CommandKind.START
                if self._parts.waiting() is not None or self._told_to_stop:
                    self._was_running = not self._told_to_stop
            if command.kind is CommandKind.START and self._parts.waiting() is not None:
                self._parts.ask_in()
        if command.kind in (CommandKind.PAUSE, CommandKind.STOP, CommandKind.QUIT):
            self._stop_login("登入停止：使用者停止")
        self._inner.post(command)

    def view(self) -> DashboardView:
        view = self._inner.view()
        if self._ended and (why := self._parts.link.ended_reason) is not None:
            view = replace(view, connected=False, state_reason=why)
        elif not self._ended and (waiting := self._parts.waiting()) is not None:
            view = replace(view, connected=False, state_reason=waiting)
        return replace(view, live=self._status(view), log=self._merged(view.log))

    @property
    def wanted(self) -> bool:
        """The run was to go on when the game went away: nobody had stopped it."""
        return self._wanted

    async def shutdown(self) -> None:
        if self._closed:
            return
        self._closed = True
        self._stop_login("登入停止：程式關閉")
        for task in tuple(self._tasks):
            task.cancel()
        try:
            await self._inner.shutdown()
        finally:
            self._parts.trips.recorded(self._parts.recording())
            await self._parts.stats.close()

    # --- what a frame brings -------------------------------------------------------------------

    def _see(self, frame: Frame) -> None:
        if frame.scene == "login":
            self._see_login(frame)
            return
        self._login_text = None
        if not frame.complete or not frame.connected:
            return
        if self._login is not None:
            # Once in the map our part is over: back at the login screen the player is the one who acts.
            self._login = None
            self._say("登入", "已進入地圖")
        self._start_once(frame)

    def _see_login(self, frame: Frame) -> None:
        driver = self._login
        if driver is None:
            self._login_text = "請在遊戲視窗登入並選擇角色"
            return
        if any(event.type == events.TAKEOVER for event in frame.events):
            self._auto_start = False
            self._stop_login("登入停止：玩家自己操作")
        if driver.stopped is not None:
            self._login_text = f"{driver.stopped.reason}。請在遊戲視窗自己登入"
            return
        if self._calling is not None or frame.login is None or not frame.complete:
            return
        match driver.next(frame.login, frame.now_ms):
            case LoginCall() as call:
                self._login_text = f"{call.label}…"
                self._say("登入", call.label)
                self._calling = self._spawn(self._send(driver, call))
            case LoginStop(reason):
                self._stopped(reason)
            case None if (why := driver.resting(frame.now_ms)) is not None:
                self._login_text = why
                if driver.rests != self._rests_told:
                    self._rests_told = driver.rests
                    self._say("登入", why)

    async def _send(self, driver: LoginDriver, call: LoginCall) -> None:
        try:
            await self._parts.call(call.command, call.params)
        except LoginFailed as error:
            if error.unknown:
                # The screen tells how it went, and the driver knows how long to look at it.
                self._say("登入", f"{call.label}：{error}，繼續看畫面")
            elif driver.stopped is None:
                self._stopped(driver.refused(str(error)).reason)
        finally:
            self._calling = None

    def _stop_login(self, reason: str) -> None:
        if self._login is not None and self._login.stopped is None:
            self._stopped(self._login.stop(reason).reason)

    def _stopped(self, reason: str) -> None:
        # Whoever gets into the map after all, by a late answer or by hand, wants to play: only the player's own hands
        # or keys take the start away (_see_login, _start_once, post).
        self._login_text = f"{reason}。請在遊戲視窗自己登入"
        self._say("登入", reason)

    def _not_ours(self, name: str | None) -> str | None:
        """The character that the settings in use are for, when this is another one."""
        if self._about is None or not name:
            return None
        who = self._about.profile.settings.config.character
        wanted = self._parts.character or who.name
        return wanted if wanted and name not in (wanted, *who.fallback_names) else None

    def _start_once(self, frame: Frame) -> None:
        if not self._auto_start:
            return
        if any(event.type == events.TAKEOVER for event in frame.events):
            self._auto_start = False
            self._say("狀態", "玩家自己操作，不自動開始")
            return
        if (wanted := self._not_ours(frame.self.name)) is not None:
            # What a plan does with points and goods cannot be taken back.
            self._auto_start = False
            text = f"遊戲裡是「{frame.self.name}」，方案寫的是「{wanted}」，不自動開始。真的要用這個方案玩就按開始"
            self._say("狀態", text)
            return
        if self._ran_as is not None and frame.self.name != self._ran_as:
            # Nobody knows yet who that is, or it is another one: the controller has said so.
            self._auto_start = frame.self.name is None
            return
        view = self._inner.view()
        # Changed since we asked: it runs, waits for the player's leave, or the leave was refused. Never ask that twice.
        before, self._start_seen = self._start_seen, (view.run_state, view.lease, view.state_reason)
        if view.run_state not in self._start_from or before not in (None, self._start_seen):
            self._auto_start = False
            return
        if self._asked_start_ms is None or frame.now_ms - self._asked_start_ms >= START_AGAIN_MS:
            self._asked_start_ms = frame.now_ms
            self._inner.post(Command(CommandKind.START, origin="system"))

    # --- telling people ------------------------------------------------------------------------

    def _tell_waiting(self) -> None:
        if (trouble := self._parts.link.trouble) is not None and trouble != self._trouble_told:
            self._trouble_told = trouble
            self._say("錯誤", trouble)
        now, before = None if self._ended else self._parts.waiting(), self._waited_for
        self._waited_for = now
        if now is not None and now != before:
            self._say("連線", now)
        elif now is None and before is not None and not self._ended:
            self._say("連線", "已經接回遊戲")
            if self._was_running:
                # The controller has paused for the lost link. Nobody but the link stopped the play, so it goes on.
                self._auto_start, self._start_from = True, {RunState.READY, RunState.PAUSED}
                self._asked_start_ms = self._start_seen = None
        if now is None:
            view = self._inner.view()
            self._was_running = view.run_state is RunState.RUNNING and not self._told_to_stop
            if self._was_running and view.self is not None and view.self.name:
                self._ran_as = view.self.name

    async def _look_into(self, about: _About) -> None:
        def work() -> None:
            about.needs = tuple((need.name, need.only_active) for need in permissions_for(about.profile))
            about.differences = name_differences(about.profile)

        await asyncio.to_thread(work)
        # Once in a run: they are much the same for each plan, and the page of the settings has those of this one.
        if about.differences and not self._told_names:
            self._told_names = True
            for text in about.differences:
                self._say("設定", text)

    def _status(self, view: DashboardView) -> LiveStatus:
        frame, about, granted = self._frame, self._about, self._parts.link.granted
        missing: tuple[str, ...] = ()
        if about is not None and granted is not None:
            active = view.mode is Mode.ACTIVE
            missing = tuple(name for name, only in about.needs if name not in granted and (active or not only))
        stopped = self._login is not None and self._login.stopped is not None
        return LiveStatus(
            login=self._login_text,
            login_stopped=self._login_text is not None and stopped,
            missing_permissions=missing,
            name_differences=() if about is None else about.differences,
            errand=None if frame is None else _errand(frame),
            party=None if frame is None else frame.party,
            keeping=self._keeping(),
        )

    def _keeping(self) -> str | None:
        problem = self._stats_problem or self._parts.stats.status.problem
        if problem is not None:
            return f"統計沒有完整保存：{problem}"
        recording = self._parts.recording()
        return None if recording.problem is None else f"錄製不完整：{recording.problem}"

    def _merged(self, log: tuple[LogLine, ...]) -> tuple[LogLine, ...]:
        if not self._log:
            return log
        # When the controller has dropped old lines, ours from before them go too: a log has no holes.
        first = log[0].at_ms if len(log) >= LOG_LINES else 0
        ours = [entry for entry in self._log if entry.at_ms >= first]
        return tuple(sorted((*log, *ours), key=lambda entry: entry.at_ms))[-LOG_LINES:]

    def tell(self, category: str, text: str) -> None:
        """For the parts of a live run that have no log of their own."""
        self._say(category, text)

    def _say(self, category: str, text: str) -> None:
        self._log.append(LogLine(self._parts.clock.now_ms(), category, text))

    def _spawn(self, work: Any) -> asyncio.Task[None]:
        task: asyncio.Task[None] = asyncio.create_task(work)
        self._tasks.add(task)
        task.add_done_callback(self._done)
        return task

    def _done(self, task: asyncio.Task[None]) -> None:
        self._tasks.discard(task)
        if not task.cancelled() and (error := task.exception()) is not None:
            # Without its text: it may hold what was sent.
            self._say("錯誤", f"背景工作出錯：{fault_text(error)}")
            self._stop_login("登入停止：內部錯誤")


def _errand(frame: Frame) -> str | None:
    if frame.dialog is not None and frame.dialog.open:
        return f"和「{visible(frame.dialog.npc_name or '') or '沒有名字的 NPC'}」對話"
    if frame.shop is not None and frame.shop.open:
        return {"buy": "在商店購買", "sell": "在商店販售"}.get(frame.shop.mode or "", "在商店")
    if frame.storage is not None and frame.storage.open:
        return "在倉庫整理"
    if frame.nav is not None and frame.nav.active:
        return f"前往{map_names.told(frame.nav.map, frame.nav.cell)}"
    return None


if TYPE_CHECKING:
    _port: type[ControllerPort] = LiveController
