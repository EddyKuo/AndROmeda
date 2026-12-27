"""Runs one agent: commands, then a frame, its tickets, a decision, at most one submission (263 §3, 267 §4).

There is one writer for all of this state: whoever awaits step(). post() may be called at any time in between and
closes the gate for sending at once.
"""

from __future__ import annotations

import asyncio
import re
from collections import deque
from collections.abc import Awaitable, Callable, Sequence
from dataclasses import replace
from functools import partial
from typing import Protocol, runtime_checkable

from ro_agent.behavior.respawn import gets_up
from ro_agent.behavior.sights import LEADER_LOST, Leaderless
from ro_agent.config.profile import ConfigError, LoadedProfile
from ro_agent.config.routes import MARK
from ro_agent.engine import events
from ro_agent.engine.clock import Clock
from ro_agent.engine.comeback import BY_HAND, Comeback, ended_by_player
from ro_agent.engine.command_bus import CommandBus, closes_gate
from ro_agent.engine.play import SettingRow, Survey
from ro_agent.engine.ports import (
    REFUSED_BY_PLAYER,
    Command,
    CommandKind,
    Errands,
    Foresight,
    Grant,
    LeasedSink,
    PlanContext,
    Planner,
    ProfileLoader,
    Recorder,
    Sink,
    Source,
    Surveys,
)
from ro_agent.engine.progress import ProgressKeeper
from ro_agent.engine.reasons import explain
from ro_agent.engine.recorder import NullRecorder
from ro_agent.engine.state_store import (
    CONTROL_EXPIRED,
    CONTROL_UNTOLD,
    StateStore,
    touched,
    who_ended_it,
    who_took_control,
)
from ro_agent.engine.stats import StatsKeeper
from ro_agent.engine.ticket_book import TicketBook, TicketChange
from ro_agent.engine.types import (
    ActionKind,
    Decision,
    Frame,
    Intent,
    Mode,
    RunState,
    SourceKind,
    Ticket,
    TicketState,
)
from ro_agent.engine.view import ConfigDiff, DashboardView, Deed, LogLine
from ro_agent.rules.resources import amount_of, item_key

DiffFunction = Callable[[LoadedProfile, LoadedProfile], Sequence[ConfigDiff]]

# What a line of the settings can ask for.
_BY_RULE = (ActionKind.USE_ITEM, ActionKind.CAST_UNIT, ActionKind.CAST_GROUND, ActionKind.SET_SITTING)
LOG_LINES = 200
# How long each part may take to close before the shutdown goes on without it.
CLOSE_SEC = 2.0
# More than the recorder gives itself, so that it can still tell what is missing.
RECORDER_CLOSE_SEC = 4.0
# Control that ran out is asked for again at once this often within the window; then only after a wait.
ASK_AGAIN_LIMIT, ASK_AGAIN_WINDOW_MS, ASK_AGAIN_WAIT_MS = 5, 600_000, 5_000
# The reason for lost control comes this soon after it, or not at all.
UNTOLD_MS = 3_000
# With safety.keep_going: after an error of our own it goes on this long after, so many times within the span. With
# more of them it waits longer each time, but never for good.
MEND_MS, MEND_LIMIT, MEND_SPAN_MS, MEND_LATER_MS = 10_000, 3, 3_600_000, 300_000
# A wait of this length is written to the log even when only the wait before it was.
LONG_WAIT_MS = 3_000

_TICKET_TEXT = {
    TicketState.PROPOSED: "已提出",
    TicketState.QUEUED: "已排入",
    TicketState.APPROACHING: "接近中",
    TicketState.SENT: "已送出",
    TicketState.CONFIRMED: "已確認",
    TicketState.DISPATCHED: "已派送",
    TicketState.NO_OP: "已是目標狀態",
    TicketState.REJECTED: "被拒絕",
    TicketState.CANCELLED: "已取消",
    TicketState.TIMED_OUT: "逾時，等待對帳",
    TicketState.UNKNOWN: "結果不明，等待對帳",
}


@runtime_checkable
class ScenarioSource(Protocol):
    """A source with more than one world to choose from: the mock."""

    @property
    def scenario(self) -> str: ...

    @property
    def scenarios(self) -> tuple[str, ...]: ...

    @property
    def profile(self) -> LoadedProfile:
        """The demo settings of the scenario now chosen."""
        ...

    def select_scenario(self, name: str) -> None: ...


class Controller:
    """A ``ControllerPort``.

    ``mode``: None takes the mode of the settings. ``force_observe`` beats that, SET_MODE, reloads and profile switches.
    ``clock``: for ages and log times only; the source's clock when left out.
    ``local_minute``: the player's own time, in minutes since the midnight before Monday, for break_schedule. It goes
    into each frame; left out, frames keep what they have (a replay) or do not know it.
    ``wait_for_load``: a reload is finished inside the step that starts it, so the swap always lands on the same frame.
    None: yes for mock and replay, no for a live source, where files must hold up neither tickets nor a stop.
    ``rows``: lists the settings for the console.
    """

    def __init__(
        self,
        *,
        source: Source,
        sink: Sink,
        planner: Planner,
        profile: LoadedProfile,
        run_id: str,
        loader: ProfileLoader | None = None,
        recorder: Recorder | None = None,
        force_observe: bool = False,
        mode: Mode | None = None,
        diff: DiffFunction | None = None,
        clock: Clock | None = None,
        wait_for_load: bool | None = None,
        local_minute: Callable[[], int] | None = None,
        rows: Callable[[LoadedProfile], tuple[SettingRow, ...]] | None = None,
    ) -> None:
        self._source, self._sink, self._planner = source, sink, planner
        self._loader = loader
        self._recorder: Recorder = recorder if recorder is not None else NullRecorder()
        self._diff = diff
        self._clock = clock if clock is not None else source.clock
        self._local_minute = local_minute
        self._run_id, self._operations = run_id, 0
        self._force_observe = force_observe
        self._wait_for_load = source.kind is not SourceKind.LIVE if wait_for_load is None else wait_for_load

        self._profile, self._profile_epoch = profile, 0
        wanted = Mode(profile.settings.config.mode) if mode is None else mode
        self._mode = Mode.OBSERVE if force_observe else wanted
        self._state, self._reason = RunState.DISABLED, "尚未啟動"
        self._not_started: str | None = None

        self._bus, self._store, self._book, self._stats = CommandBus(), StateStore(), TicketBook(), StatsKeeper()
        self._progress = ProgressKeeper()
        self._list_settings = rows
        self._rows = () if rows is None else rows(profile)
        self._decision: Decision | None = None
        self._said: tuple[str | None, str | None] | None = None
        # The wait going on: its text without numbers, since when, and whether the log has it.
        self._wait: tuple[str | None, int, bool] = (None, 0, True)
        # Given back by the sink since the last frame: news the next frame has to carry.
        self._fresh: list[Ticket] = []
        # Who the live frames are about, and what other characters left without a result: theirs, not this one's.
        self._character: str | None = None
        self._away: dict[str, dict[str, Ticket]] = {}
        self._loading: tuple[Command, asyncio.Task[LoadedProfile]] | None = None
        self._ready: LoadedProfile | None = None
        # A command that needs the control of the game and waits for it. It counts, and is recorded, once granted.
        self._asking: Command | None = None
        # When the control ran out with nobody taking it, and we asked for it again by ourselves.
        self._asked_again: list[int] = []
        # Control went at this time and nobody has said why.
        self._untold_at: int | None = None
        # When to ask for it again after it ran out too often.
        self._ask_at: int | None = None
        # Paused because the party leader is gone; the player has not touched anything since.
        self._leaderless: Leaderless | None = None
        # Paused by itself, and to go on by itself (safety.keep_going).
        self._comeback: Comeback | None = None
        # Errors of our own after which it went on by itself.
        self._mended: list[int] = []
        # The command that brought ``_ready``, not recorded yet: only the game says on which frame it takes effect.
        self._untold: Command | None = None
        # The error that keeps the console without its numbers, once told.
        self._no_survey: str | None = None
        # What was said of settings that have to wait.
        self._held_told: str | None = None
        self._config_diff: tuple[ConfigDiff, ...] = ()
        self._config_errors: tuple[str, ...] = ()
        self._warnings = _warnings(profile)
        self._item_names: dict[int, str] = {}
        self._log: deque[LogLine] = deque(maxlen=LOG_LINES)
        self._closed = False

    # --- the port ------------------------------------------------------------------------------

    async def start(self) -> None:
        if self._closed or self._state is not RunState.DISABLED:
            return
        try:
            await self._source.start()
            self._recorder.profile(self._profile, self._profile_epoch)
        except Exception as error:
            await self._fault(error)
            return
        self._set_state(RunState.READY, "等待開始")
        for warning in self._warnings:
            self._say("設定", warning)

    def post(self, command: Command) -> None:
        # The gate looks into the queue, so it is shut from here on (see _may_send).
        self._bus.post(command)

    async def step(self) -> bool:
        if self._closed or self._state is RunState.DISABLED:
            return False
        try:
            if not await self._handle_commands():
                return False
            await self._follow_lease()
            await self._collect_load()
            self._swap_if_free()
        except Exception as error:
            await self._fault(error)
            return True
        try:
            frame = await self._source.next_frame()
        except Exception as error:
            await self._fault(error)
            return False
        if frame is None:
            if self._state in (RunState.RUNNING, RunState.PAUSED):
                await self._stop("來源已結束")
            return False
        try:
            await self._handle_frame(frame)
        except Exception as error:
            await self._fault(error)
        return True

    def view(self) -> DashboardView:
        frame, decision, planner = self._store.frame, self._decision, self._planner
        target = None
        if frame is not None and decision is not None and decision.target_key is not None:
            target = next((unit for unit in frame.units if unit.key == decision.target_key), None)
        held = None
        if self._ready is not None:
            held = self._why_held()
        view = DashboardView(
            source=self._source.kind,
            mode=self._mode,
            run_state=self._state,
            state_reason=self._reason,
            profile_name=self._profile.name,
            scenario=self._source.scenario if isinstance(self._source, ScenarioSource) else None,
            connected=frame is not None and frame.connected,
            lease=self._sink.lease if isinstance(self._sink, LeasedSink) else "無",
            data_age_ms=None if frame is None else max(0, self._clock.now_ms() - frame.observed_ms),
            target=target,
            decision=decision,
            stats=self._stats.summary(),
            open_tickets=self._book.open,
            recent_tickets=self._book.recent,
            frame_index=None if frame is None else frame.index,
            log=tuple(self._log),
            config_diff=self._config_diff,
            config_errors=self._config_errors,
            config_warnings=self._warnings if held is None else (held, *self._warnings),
            config_held=held,
            coming_back=self._comeback is not None or self._ask_at is not None or self._leaderless is not None,
            errand=planner.errand if self._state is RunState.RUNNING and isinstance(planner, Errands) else None,
            item_names=dict(self._item_names),
            play=self._progress.play,
            settings=self._rows,
        )
        if frame is None:
            return view
        return replace(view, self=frame.self, epochs=frame.epochs, ammo_count=_ammo(frame))

    async def shutdown(self) -> None:
        if self._closed:
            return
        self._closed = True
        if self._loading is not None:
            self._loading[1].cancel()
            self._loading = None
        try:
            while (command := self._bus.take()) is not None:
                if closes_gate(command):
                    self._recorder.command(command, self._store.next_index)
            await self._stop("程式關閉")
        except Exception as error:
            self._say("錯誤", f"停止時出錯（{type(error).__name__}）")
        await self._release()
        await self._quietly("關閉來源", self._source.close())
        await self._quietly("關閉紀錄", self._recorder.close(), RECORDER_CLOSE_SEC)
        self._state, self._reason = RunState.DISABLED, "已關閉"

    # --- commands ------------------------------------------------------------------------------

    async def _handle_commands(self) -> bool:
        while (command := self._bus.take()) is not None:
            # As if each came in a step of its own: a replay gets those of several steps all at once.
            self._swap_if_free()
            # Whatever the player wants now counts more than why control was lost.
            if self._leaderless is not None and closes_gate(command):
                self._say("狀態", "不再等隊長回來")
            settings = command.kind in (CommandKind.RELOAD, CommandKind.SELECT_PROFILE)
            if not settings:
                # Other settings are no word about going on: with them alone it would stand there for good.
                self._untold_at = self._ask_at = self._leaderless = None
            if self._comeback is not None and not settings:
                self._comeback = None
                if closes_gate(command) and self._state in (RunState.PAUSED, RunState.READY):
                    self._reason = "使用者暫停"
                    self._say("狀態", "不會自動繼續，請按開始")
            if settings:
                # Recorded when the load is done: that is the frame it takes effect on.
                await self._begin_load(command)
                continue
            if closes_gate(command) and self._asking is not None:
                self._asking = None
                await self._release()
                self._say("狀態", "不再等待授權")
            if self._needs_lease(command):
                if self._asking is not None:
                    # Pressed again: the player may have closed the game's question, so it is put anew.
                    await self._release()
                self._asking = command
                self._say("狀態", "等待授權")
                await self._follow_lease()
                continue
            if not (command.kind is CommandKind.SET_MODE and self._force_observe):
                # What is refused only because of --observe would be obeyed in a replay, which does not know of it.
                self._recorder.command(command, self._store.next_index)
            match command.kind:
                case CommandKind.START:
                    # The program's own start is tried again for as long as the reason stays the same (live_controller).
                    self._start_run(shown=command.origin != "system")
                case CommandKind.PAUSE:
                    if self._state is RunState.RUNNING:
                        await self._pause("manual", "使用者暫停")
                case CommandKind.STOP:
                    await self._stop("使用者停止")
                case CommandKind.SET_MODE:
                    await self._set_mode(command.arg)
                case CommandKind.SELECT_SCENARIO:
                    await self._select_scenario(command.arg)
                case CommandKind.QUIT:
                    await self._stop("使用者結束程式")
                    return False
        return True

    def _needs_lease(self, command: Command) -> bool:
        """Sending for real has to be granted first. What cannot be done anyway is refused without asking."""
        if not isinstance(self._sink, LeasedSink) or self._force_observe:
            return False
        if command.kind is CommandKind.START:
            return self._mode is Mode.ACTIVE and self._state is not RunState.RUNNING and self._why_not_start() is None
        return (
            command.kind is CommandKind.SET_MODE
            and command.arg == Mode.ACTIVE.value
            and self._mode is Mode.OBSERVE
            and self._state is RunState.RUNNING
        )

    async def _follow_lease(self) -> None:
        command, sink = self._asking, self._sink
        if command is None or not isinstance(sink, LeasedSink):
            return
        answer = sink.ask(self._profile)
        if answer.grant is Grant.WAITING:
            if self._state is not RunState.RUNNING:
                self._reason = answer.reason
            return
        self._asking = None
        if answer.grant is Grant.REFUSED:
            if self._comeback is not None:
                if answer.reason == REFUSED_BY_PLAYER:
                    self._comeback = None
                else:
                    self._comeback.refused()
            elif answer.reason != REFUSED_BY_PLAYER:
                self._try_later(command)
            if self._state is not RunState.RUNNING:
                self._reason = f"不能開始：{answer.reason}"
            kept = "，維持觀察" if command.kind is CommandKind.SET_MODE else "，沒有開始"
            self._say("狀態", f"沒有取得控制權：{answer.reason}{kept}")
            return
        # From here on as if the command had come now, which is also when a replay gets it.
        self._recorder.command(command, self._store.next_index)
        if command.kind is CommandKind.START:
            self._start_run(shown=True)
            if self._state is not RunState.RUNNING:
                # Something happened while the player was asked. Control that nobody uses would be taken from us later.
                await self._release()
        else:
            self._go_active()

    def _try_later(self, command: Command) -> None:
        """Our own wish to begin or go on was refused, by a game that was busy or gone for a moment. It is put again,
        less and less often. What a person has asked for is answered once."""
        frame, safety = self._store.frame, self._profile.settings.config.safety
        ours = command.kind is CommandKind.START and command.origin == "system"
        if ours and safety.keep_going and frame is not None and self._state in (RunState.PAUSED, RunState.READY):
            hand = safety.resume_after_sec * 1000
            self._comeback = Comeback(CONTROL_EXPIRED, None, ASK_AGAIN_WAIT_MS, hand, frame.self.name)

    async def _see_the_player_end_it(self, frame: Frame) -> None:
        """Pressed while we were about to go on by ourselves: that is over."""
        asking = self._asking is not None and self._asking.origin == "system"
        paused = self._state in (RunState.PAUSED, RunState.READY)
        if paused and (asking or self._ask_at is not None) and ended_by_player(frame):
            self._asking = self._ask_at = self._comeback = None
            await self._release()
            self._say("狀態", "不會自動繼續，請按開始")

    def _ask_again(self, now_ms: int) -> None:
        """The player's yes still counts, nobody touched the game: go on, after a while if it happens again and again.

        A replay gets the command that this ends in, as one that anybody gave.
        """
        if not isinstance(self._sink, LeasedSink):
            return
        self._asked_again = [at for at in self._asked_again if now_ms - at < ASK_AGAIN_WINDOW_MS]
        again = Command(CommandKind.START, origin="system")
        if not self._needs_lease(again):
            return
        often = len(self._asked_again) >= ASK_AGAIN_LIMIT
        self._asked_again.append(now_ms)
        if often:
            # Never for good: a character that is left standing in a field dies there.
            self._ask_at = now_ms + ASK_AGAIN_WAIT_MS
            wait = ASK_AGAIN_WAIT_MS // 1000
            self._say("狀態", f"控制權一直逾時，{wait} 秒後再繼續：電腦可能太忙，關掉一些程式會比較順")
            return
        self._asking = again
        self._say("狀態", "電腦剛才太忙，重新取得控制權後自動繼續")

    def _look_for_leader(self, frame: Frame) -> None:
        """The leader is back: go on as if the player had pressed start, unless the player did anything meanwhile."""
        if self._leaderless is None or self._source.kind is SourceKind.REPLAY:
            # A replay has the start that came of it among its commands.
            return
        if self._state is not RunState.PAUSED or touched(frame):
            self._leaderless = None
            if self._state is RunState.PAUSED:
                self._mean_to_come_back(BY_HAND)
            if self._state is RunState.PAUSED and self._comeback is None:
                self._say("狀態", "你動過角色了，隊長回來也不會自動繼續，請按開始")
        elif self._leaderless.back(frame, self._profile) and self._store.why_not_start() is None:
            self._leaderless = None
            self._say("狀態", "隊長回來了，自動繼續")
            again = Command(CommandKind.START, origin="system")
            if self._needs_lease(again):
                self._asking = again
            else:
                self._recorder.command(again, self._store.next_index)
                self._start_run()

    def _come_back(self, frame: Frame) -> None:
        """What made us pause has passed: go on as if the player had pressed start."""
        back = self._comeback
        if back is None or self._asking is not None or self._state in (RunState.DISABLED, RunState.RUNNING):
            return
        go = back.see(frame, self._rises)
        if go is None:
            self._comeback = None
            if (ended := who_ended_it(frame)) is not None:
                self._set_state(RunState.PAUSED, ended.reason)
            self._say("狀態", "不會自動繼續，請按開始")
            return
        if not go:
            told, seconds = self._reason.partition("｜")[0], back.seconds(frame.now_ms)
            # In steps, or the picture in the game would change with every second.
            self._reason = told if seconds is None else f"{told}｜{-(-seconds // 5) * 5} 秒內沒有狀況就自動繼續"
            return
        self._say("狀態", "自動繼續")
        if self._state is RunState.FAULTED:
            self._set_state(RunState.PAUSED, "內部錯誤後重新開始")
        again = Command(CommandKind.START, origin="system")
        if self._needs_lease(again):
            self._asking = again
            return
        self._recorder.command(again, self._store.next_index)
        self._start_run()
        if self._comeback is not None:
            self._comeback.refused()

    def _hear_why(self, frame: Frame) -> None:
        """What took our control may be told only after we have stopped."""
        if self._untold_at is None:
            return
        if self._state is not RunState.PAUSED or frame.now_ms - self._untold_at > UNTOLD_MS:
            self._untold_at = None
        elif (taken := who_took_control(frame)) is not None:
            self._untold_at = None
            self._set_state(RunState.PAUSED, taken.reason)
            if self._comeback is not None:
                safety = self._profile.settings.config.safety
                self._comeback = Comeback.after(taken.code, frame, safety.resume_after_sec)
            if taken.code == CONTROL_EXPIRED:
                self._ask_again(frame.now_ms)

    def _go_active(self) -> None:
        self._mode = Mode.ACTIVE
        self._say("狀態", "切換為自動操作")
        # Taking control moves the control epoch; that was us, not a takeover.
        self._store.new_run()

    def _why_not_start(self) -> str | None:
        return "先按停止重置錯誤" if self._state is RunState.FAULTED else self._store.why_not_start(self._rises)

    @property
    def _rises(self) -> bool:
        """A character that lies on the ground can be started: the run brings it back to the save point."""
        safety = self._profile.settings.config.safety
        return safety.keep_going and gets_up(safety)

    def _start_run(self, shown: bool = False) -> None:
        if self._state is RunState.RUNNING:
            return
        why_not = self._why_not_start()
        if why_not is not None:
            if shown and self._state is not RunState.FAULTED:
                self._reason = f"不能開始：{why_not}"
            # Asked again every few seconds while a start is wanted: say it once.
            if self._not_started != why_not:
                self._not_started = why_not
                self._say("狀態", f"不能開始：{why_not}")
            return
        self._not_started = self._comeback = None
        now = None if self._store.frame is None else self._store.frame.now_ms
        resumed = self._state is RunState.PAUSED
        if resumed:
            self._stats.resume(now)
        else:
            self._stats.start(now)
            self._progress.start()
        self._store.new_run()
        self._source.set_running(True)
        self._set_state(RunState.RUNNING, "繼續" if resumed else "開始")

    async def _pause(self, code: str, reason: str) -> None:
        self._untold_at = self._ask_at = self._leaderless = self._comeback = None
        self._halt_play(code)
        self._set_state(RunState.PAUSED, reason)
        await self._release()

    async def _stop(self, reason: str) -> None:
        """Also the way out of FAULTED. Open tickets stay in the book: their answers still count."""
        if self._state in (RunState.READY, RunState.DISABLED):
            return
        self._halt_play("stop")
        self._decision = None
        self._set_state(RunState.STOPPING, reason)
        await self._release()
        self._set_state(RunState.READY, reason)

    def _halt_play(self, code: str) -> None:
        self._source.set_running(False)
        self._stats.pause()
        self._planner.reset(code)
        self._said = None

    async def _release(self) -> None:
        await self._quietly("取消未送出的操作", self._sink.cancel_unsent())
        await self._quietly("釋放控制", self._sink.release())

    async def _set_mode(self, wanted: str | None) -> None:
        if wanted not in (Mode.OBSERVE.value, Mode.ACTIVE.value):
            self._say("錯誤", f"沒有「{wanted}」這種模式")
            return
        mode = Mode(wanted)
        if mode is Mode.ACTIVE and self._force_observe:
            self._say("設定", "以強制觀察啟動，不能切換到自動操作")
            return
        if mode is self._mode:
            return
        if mode is Mode.ACTIVE:
            self._go_active()
            return
        self._mode = mode
        self._say("狀態", "切換為觀察，停止派送")
        await self._release()
        if isinstance(self._sink, LeasedSink):
            await self._quietly("通知遊戲改為觀察", self._sink.observe())
        # Letting go moves the control epoch; that was us, not a takeover.
        self._store.new_run()

    async def _select_scenario(self, name: str | None) -> None:
        source = self._source
        if not isinstance(source, ScenarioSource):
            # A replay of a mock run: the frames change world by themselves, our own state has to follow.
            if source.kind is SourceKind.REPLAY:
                await self._new_world()
            else:
                self._say("錯誤", "只有模擬可以切換情境")
            return
        if name not in source.scenarios:
            self._say("錯誤", f"沒有「{name}」這個情境，可用：{'、'.join(source.scenarios)}")
            return
        uses_demo = self._profile is source.profile
        await self._new_world()
        source.select_scenario(name)
        self._say("狀態", f"切換情境：{name}")
        if uses_demo and self._profile is not source.profile:
            # Told as a command too, so that a replay asks for these settings at the same place.
            told = Command(CommandKind.SELECT_PROFILE, source.profile.name, origin="system")
            self._recorder.command(told, self._store.next_index)
            self._ready = None
            self._config_diff = self._config_errors = ()
            self.swap_profile(source.profile)
            if self._mode is Mode.ACTIVE:
                # The mode stays, but in a replay these settings come in as a file would and take it down.
                self._recorder.command(
                    Command(CommandKind.SET_MODE, Mode.ACTIVE.value, origin="system"), self._store.next_index
                )

    async def _follow_character(self, frame: Frame) -> None:
        """Another character has another bag, purse and open trades: nothing of the run goes on (263 §14)."""
        name, before = frame.self.name, self._character
        if self._source.kind is not SourceKind.LIVE or not name or name == before:
            return
        self._character = name
        if before is None:
            return
        # A recording calls every character of the player the same, so a replay has to be told.
        self._recorder.command(Command(CommandKind.SELECT_SCENARIO, origin="system"), frame.index)
        left = {ticket.operation_id: ticket for ticket in self._book.open}
        await self._new_world("換了角色，按開始重新執行")
        if left:
            self._away[before] = left
        # Back again: what this character left open still is, until the game tells how it ended.
        self._fresh = list(self._away.pop(name, {}).values())

    def _set_aside(self, tickets: tuple[Ticket, ...]) -> tuple[Ticket, ...]:
        """Without the news about operations of a character who is not playing now; it is kept for them."""
        if not self._away:
            return tickets
        ours = []
        for ticket in tickets:
            theirs = next((left for left in self._away.values() if ticket.operation_id in left), None)
            if theirs is None:
                ours.append(ticket)
            elif ticket.open:
                theirs[ticket.operation_id] = ticket
            else:
                del theirs[ticket.operation_id]
        return tuple(ours)

    async def _new_world(self, why: str = "切換情境") -> None:
        await self._stop(why)
        self._book, self._fresh, self._decision = TicketBook(), [], None
        self._stats.start(None)
        self._progress.start()
        self._store.new_world()
        self._planner.reset("scenario")

    # --- settings ------------------------------------------------------------------------------

    async def _begin_load(self, command: Command) -> None:
        if self._loader is None:
            self._recorder.command(command, self._store.next_index)
            self._refuse_config(("目前使用示範設定，沒有可重載的檔案",))
            return
        if self._loading is not None:
            # The newest wish counts; what the older one brings is thrown away.
            self._loading[1].add_done_callback(_ignore_result)
        again = command.kind is CommandKind.RELOAD
        load = partial(_load_again, self._loader) if again else self._loader.load
        name = self._profile.name if again else command.arg
        self._loading = command, asyncio.create_task(asyncio.to_thread(load, name))
        if self._wait_for_load:
            await asyncio.wait((self._loading[1],))
            await self._collect_load()

    def _is_coming(self, name: str) -> bool:
        """The planner may say in every frame what it wants. To begin anew each time would never end."""
        if self._loading is not None:
            return self._loading[0].kind is CommandKind.SELECT_PROFILE and self._loading[0].arg == name
        return self._ready is not None and self._ready.name == name

    async def _collect_load(self) -> None:
        if self._loading is None or not self._loading[1].done():
            return
        command, task = self._loading
        self._loading = None
        leased = isinstance(self._sink, LeasedSink)
        if not leased or task.exception() is not None:
            self._recorder.command(command, self._store.next_index)
        try:
            loaded = task.result()
        except ConfigError as error:
            self._refuse_config(tuple(str(problem) for problem in error.problems) or ("設定檔有錯",))
            return
        except Exception as error:
            self._refuse_config((f"讀取設定失敗（{type(error).__name__}）：{error}",))
            return
        self._config_errors = self._config_diff = ()
        self._ready = loaded
        self._untold = command if leased else None
        await self._follow_mode(command, loaded)

    async def _follow_mode(self, command: Command, loaded: LoadedProfile) -> None:
        """Less power takes effect at once, even while the rest waits; more power is never taken from a file."""
        now, before = Mode(loaded.settings.config.mode), Mode(self._profile.settings.config.mode)
        if now is Mode.OBSERVE and self._mode is Mode.ACTIVE:
            if command.kind is CommandKind.SELECT_PROFILE or before is Mode.ACTIVE:
                told = Command(CommandKind.SET_MODE, Mode.OBSERVE.value, origin="system")
                self._recorder.command(told, self._store.next_index)
                await self._set_mode(told.arg)
        elif now is Mode.ACTIVE and self._mode is Mode.OBSERVE:
            self._say("設定", "設定檔寫的是自動操作；仍維持觀察，要另外切換")

    def _refuse_config(self, errors: tuple[str, ...]) -> None:
        self._config_errors, self._config_diff = errors, ()
        for error in errors:
            self._say("錯誤", error)
        self._say("設定", "沿用原本的設定")

    def _swap_if_free(self) -> None:
        if self._ready is None:
            return
        waiting, unknown = self._book.consumption_open, self._book.consumption_unknown
        # What nobody knows the end of goes to the game: there the player looks and says that it is settled (266 §7).
        if waiting > unknown or (unknown and not isinstance(self._sink, LeasedSink)):
            return self._tell_held()
        if isinstance(self._sink, LeasedSink):
            answer = self._sink.adopt(self._ready)
            if answer.grant is Grant.WAITING:
                return self._tell_held() if unknown else None
            if self._untold is not None:
                self._recorder.command(self._untold, self._store.next_index)
                self._untold = None
            if answer.grant is Grant.REFUSED:
                self._ready = None
                self._refuse_config((f"遊戲沒有接受新設定：{answer.reason}",))
                return
        old, new, self._ready = self._profile, self._ready, None
        try:
            self._config_diff = tuple(self._diff(old, new)) if self._diff is not None else ()
        except Exception as error:
            self._config_diff = ()
            self._say("錯誤", f"比較設定時出錯（{type(error).__name__}）")
        self.swap_profile(new)

    def _why_held(self) -> str:
        waiting, unknown = self._book.consumption_open, self._book.consumption_unknown
        if waiting > unknown or (waiting and not isinstance(self._sink, LeasedSink)):
            return f"新設定已驗證，等 {waiting} 筆消耗結案後換版"
        if unknown:
            return f"新設定已驗證，有 {unknown} 筆操作結果不明：請看過背包和 Zeny，在遊戲的面板按「繼續」後換版"
        return "新設定已驗證，等遊戲確認"

    def _tell_held(self) -> None:
        """Once for each wait: the old settings go on, and the player should not wonder why."""
        if (why := self._why_held()) != self._held_told:
            self._held_told = why
            self._say("設定", why)

    def swap_profile(self, profile: LoadedProfile) -> None:
        """Use other settings from the next frame on. Only between two steps."""
        self._profile = profile
        self._held_told = None
        self._profile_epoch += 1
        self._rows = () if self._list_settings is None else self._list_settings(profile)
        self._warnings = _warnings(profile)
        self._recorder.profile(profile, self._profile_epoch)
        self._planner.reset("profile")
        self._say("設定", f"已套用「{profile.name}」，第 {self._profile_epoch} 版")
        for warning in self._warnings:
            self._say("設定", warning)

    # --- a frame -------------------------------------------------------------------------------

    async def _handle_frame(self, seen: Frame) -> None:
        if self._store.frame is not None and seen.index <= self._store.frame.index:
            return
        await self._follow_character(seen)
        frame = self._complete(seen)
        await self._act_on(frame)
        self._survey(frame)

    async def _act_on(self, frame: Frame) -> None:
        self._store.accept(frame)
        self._recorder.frame(frame)
        self._note(self._book.apply(frame.tickets))
        self._note(self._book.expire(frame.now_ms))
        self._stats.see_money(frame, self._book.open)
        self._tell_events(frame)
        for item in frame.bag:
            if item.name:
                self._item_names[item.item_id] = item.name
        if self._state is not RunState.RUNNING:
            self._planner.see(frame.tickets, frame.now_ms)
            await self._see_the_player_end_it(frame)
            self._hear_why(frame)
            self._look_for_leader(frame)
            self._come_back(frame)
            if self._ask_at is not None and frame.now_ms >= self._ask_at:
                self._ask_at = None
                self._asking = Command(CommandKind.START, origin="system")
            return
        self._stats.see(frame, self._book.open)
        context = PlanContext(
            frame, self._profile, self._book.open, self._mode, self._stats.active_ms, self._stats.counters()
        )
        planner = self._planner
        stopped = self._store.interruption(
            frame, lambda code: isinstance(planner, Foresight) and planner.expects(code, context)
        )
        if stopped is not None:
            self._planner.see(frame.tickets, frame.now_ms)
            decision = Decision(frame.index, frame.now_ms, None, stopped.reason, halt=stopped.code)
        else:
            decision = self._planner.plan(context)
        self._decision = decision
        self._recorder.decision(decision)
        self._tell_decision(decision)
        if decision.halt == "goal_reached":
            await self._stop(decision.reason)
        elif decision.halt is not None:
            waits = "；隊長回來就自動繼續" if decision.halt == LEADER_LOST else ""
            await self._pause(decision.halt, decision.reason + waits)
            self._mean_to_come_back(decision.halt)
            if decision.halt == CONTROL_EXPIRED:
                self._ask_again(frame.now_ms)
            elif decision.halt == LEADER_LOST:
                self._leaderless = Leaderless.since(frame, self._profile)
            elif stopped is not None and stopped.reason == CONTROL_UNTOLD:
                self._untold_at = frame.now_ms
        elif decision.intent is not None:
            await self._submit(decision.intent)
        elif (
            decision.profile is not None
            and self._source.kind is not SourceKind.REPLAY
            and not self._is_coming(decision.profile)
        ):
            # Recorded as a command, which is how a replay gets it.
            self._say("設定", f"改用方案「{decision.profile}」")
            await self._begin_load(Command(CommandKind.SELECT_PROFILE, decision.profile, origin="system"))

    def _survey(self, frame: Frame) -> None:
        """For the console alone: it must be able to fail without holding up the run."""
        planner, running = self._planner, self._state is RunState.RUNNING
        if not isinstance(planner, Surveys) or not frame.complete or not self._progress.due(frame.now_ms):
            return
        counters = self._stats.counters()
        context = PlanContext(frame, self._profile, self._book.open, self._mode, self._stats.active_ms, counters)
        try:
            survey = planner.survey(context, running)
        except Exception as error:
            survey, why = Survey(), type(error).__name__
            if why != self._no_survey:
                self._no_survey = why
                self._say("錯誤", f"畫面上的循環和補給算不出來（{why}），不影響執行")
        self._progress.see(frame, running, self._stats.summary(), counters, survey)

    def _mean_to_come_back(self, code: str) -> None:
        safety, frame = self._profile.settings.config.safety, self._store.frame
        if safety.keep_going and frame is not None and self._source.kind is not SourceKind.REPLAY:
            self._comeback = Comeback.after(code, frame, safety.resume_after_sec)

    def _complete(self, frame: Frame) -> Frame:
        """Add what only we know, so that a recorded frame holds all that the decision was made from."""
        if (tickets := self._set_aside(frame.tickets)) != frame.tickets:
            frame = replace(frame, tickets=tickets)
        listed = {ticket.operation_id for ticket in frame.tickets}
        fresh = tuple(ticket for ticket in self._fresh if ticket.operation_id not in listed)
        self._fresh = []
        if fresh:
            frame = replace(frame, tickets=fresh + frame.tickets)
        if self._source.kind is SourceKind.MOCK and frame.epochs.profile != self._profile_epoch:
            frame = replace(frame, epochs=replace(frame.epochs, profile=self._profile_epoch))
        if self._local_minute is not None:
            frame = replace(frame, local_minute=self._local_minute())
        return frame

    @property
    def _may_send(self) -> bool:
        return (
            self._state is RunState.RUNNING
            and self._mode is Mode.ACTIVE
            and not self._force_observe
            and not self._closed
            and not self._bus.closing
        )

    async def _submit(self, intent: Intent) -> None:
        if not self._may_send:
            return
        blocking = self._book.blocked(intent)
        if blocking is not None:
            deed = Deed(intent.label, intent.kind, why="等上一個動作有結果")
            self._say("票據", f"{intent.label}：等 {blocking.operation_id} 結案，先不送", deed)
            return
        self._operations += 1
        operation_id = f"{self._run_id}-{self._operations:04d}"
        try:
            ticket = await self._sink.submit(operation_id, intent)
        except BaseException as error:
            # It may have gone out. The lock stays, whoever goes on: nothing is paid twice (266 §7.4).
            now = 0 if self._store.frame is None else self._store.frame.now_ms
            why = f"送出時出錯（{type(error).__name__}）"
            lost = Ticket(operation_id, "", intent.kind, TicketState.UNKNOWN, dict(intent.args), now, now, reason=why)
            self._take_in(operation_id, intent, lost)
            if not isinstance(error, Exception):
                raise
            await self._pause("unknown_result", f"{intent.label}{why}，結果不明")
            self._mean_to_come_back("unknown_result")
            return
        self._take_in(operation_id, intent, ticket)

    def _take_in(self, operation_id: str, intent: Intent, ticket: Ticket) -> None:
        self._fresh.append(ticket)
        self._note(self._book.apply((ticket,)), intent.label)
        self._recorder.submitted(operation_id, intent, ticket)

    # --- telling people ------------------------------------------------------------------------

    def _note(self, changes: list[TicketChange], label: str | None = None) -> None:
        for change in changes:
            self._stats.ticket(change)
            ticket = change.ticket
            self._progress.ticket(ticket)
            because = (explain(ticket.reason) or "") if ticket.reason else ""
            why = f"（{because}）" if ticket.reason else ""
            what = label or _KIND_TEXT[ticket.kind]
            deed = Deed(what, ticket.kind, ticket.operation_id, ticket.state, because)
            self._say("票據", f"{ticket.operation_id} {what}：{_TICKET_TEXT[ticket.state]}{why}", deed)

    def _tell_events(self, frame: Frame) -> None:
        for event in frame.events:
            if (taken := events.hit_on_us(event)) > 0:
                self._say("事件", f"受到 {taken} 傷害，HP {'未知' if frame.self.hp is None else frame.self.hp}")
            elif event.type == events.TAKEOVER:
                self._say("事件", "玩家手動操作")
            elif events.our_death(event):
                self._say("事件", "角色死亡")
            elif event.type == events.EVENTS_LOST:
                self._say("事件", "漏收了一段事件，擊殺與收益可能少算")

    def _tell_decision(self, decision: Decision) -> None:
        """Once per change: numbers that move every frame would push everything else out of the log."""
        said = (decision.intent.label if decision.intent else None, decision.halt)
        wait = None if decision.intent else re.sub(r"\d+", "", decision.reason)
        if wait != self._wait[0]:
            self._wait = (wait, decision.now_ms, said != self._said)
        elif wait is not None and not self._wait[2] and decision.now_ms - self._wait[1] >= LONG_WAIT_MS:
            # One wait after another: a short one is no news, but a log that ends here looks like a run that hangs.
            self._wait = (wait, self._wait[1], True)
            self._said = None
        if said == self._said:
            return
        self._said = said
        if decision.intent is not None:
            only_told = self._mode is Mode.OBSERVE
            deed = Deed(decision.intent.label, decision.intent.kind, why=decision.reason, advice=only_told)
            verb = "建議" if only_told else "決定"
            self._say("決策", f"{verb}{decision.intent.label}：{decision.reason}{_line_of(decision.intent)}", deed)
        else:
            self._say("決策", decision.reason)

    def _say(self, category: str, text: str, deed: Deed | None = None) -> None:
        self._log.append(LogLine(self._clock.now_ms(), category, text, deed))

    def _set_state(self, state: RunState, reason: str) -> None:
        self._state, self._reason = state, reason
        self._say("狀態", f"{_STATE_TEXT[state]}：{reason}")
        self._recorder.state(state, reason, self._source.clock.now_ms())

    async def _fault(self, error: Exception) -> None:
        """Something of ours broke. Nothing more is sent until a person resets it with STOP."""
        self._state, self._reason = RunState.FAULTED, f"內部錯誤（{type(error).__name__}）：{error}"
        self._say("錯誤", self._reason)
        try:
            self._halt_play("fault")
            self._recorder.state(self._state, self._reason, self._source.clock.now_ms())
        except Exception as second:
            # The recorder or planner may be what broke.
            self._say("錯誤", f"收尾時又出錯（{type(second).__name__}）")
        await self._release()
        self._comeback = self._after_fault()

    def _after_fault(self) -> Comeback | None:
        safety, frame, now = self._profile.settings.config.safety, self._store.frame, self._source.clock.now_ms()
        self._mended = [at for at in self._mended if now - at < MEND_SPAN_MS]
        if not safety.keep_going or self._source.kind is SourceKind.REPLAY:
            return None
        often = len(self._mended) >= MEND_LIMIT
        if not often:
            self._mended.append(now)
        name = None if frame is None else frame.self.name
        return Comeback("fault", None, MEND_LATER_MS if often else MEND_MS, safety.resume_after_sec * 1000, name)

    async def _quietly(self, what: str, work: Awaitable[None], limit: float = CLOSE_SEC) -> None:
        """Closing goes on whatever one part does, but the failure is shown."""
        try:
            async with asyncio.timeout(limit):
                await work
        except Exception as error:
            self._say("錯誤", f"{what}失敗（{type(error).__name__}）")


_STATE_TEXT = {
    RunState.DISABLED: "未啟用",
    RunState.READY: "就緒",
    RunState.RUNNING: "執行中",
    RunState.PAUSED: "已暫停",
    RunState.RECOVERING: "脫困中",
    RunState.STOPPING: "停止中",
    RunState.FAULTED: "錯誤",
}
_KIND_TEXT = {
    ActionKind.MOVE_TO: "移動",
    ActionKind.ATTACK: "普攻",
    ActionKind.STOP_ATTACK: "停止攻擊",
    ActionKind.CAST_UNIT: "施法",
    ActionKind.CAST_GROUND: "地面施法",
    ActionKind.USE_ITEM: "使用道具",
    ActionKind.PICK_UP: "撿物",
    ActionKind.SET_SITTING: "坐下或起身",
    ActionKind.EQUIP_AMMO: "換彈藥",
    ActionKind.EQUIP: "穿上裝備",
    ActionKind.UNEQUIP: "脫下裝備",
    ActionKind.DISMOUNT: "下坐騎",
    ActionKind.IDENTIFY: "鑑定",
    ActionKind.PICK_CANCEL: "關閉選物品的清單",
    ActionKind.MAKE: "製作",
    ActionKind.MAKE_CANCEL: "關閉製作的清單",
    ActionKind.TELEPORT: "瞬間移動",
    ActionKind.RESPAWN: "回存檔點復活",
    ActionKind.NAVIGATE: "導航",
    ActionKind.CANCEL_NAVIGATION: "取消導航",
    ActionKind.DIALOG_TALK: "和 NPC 說話",
    ActionKind.DIALOG_NEXT: "對話下一頁",
    ActionKind.DIALOG_CLOSE: "關閉對話",
    ActionKind.DIALOG_CHOOSE: "選擇對話選項",
    ActionKind.DIALOG_NUMBER: "輸入數字",
    ActionKind.DIALOG_TEXT: "輸入文字",
    ActionKind.ROOM_ENTER: "進入等候室",
    ActionKind.ROOM_LEAVE: "離開聊天室",
    ActionKind.PARTY_CREATE: "建立隊伍",
    ActionKind.PARTY_SHARE: "設定分配方式",
    ActionKind.PARTY_INVITE: "邀請加入隊伍",
    ActionKind.PARTY_ANSWER: "答覆組隊邀請",
    ActionKind.PARTY_LEAVE: "離開隊伍",
    ActionKind.SHOP_OPEN: "開啟商店",
    ActionKind.SHOP_BUY: "購買",
    ActionKind.SHOP_SELL: "販售",
    ActionKind.SHOP_CLOSE: "關閉商店",
    ActionKind.REPAIR: "修理裝備",
    ActionKind.STORAGE_PUT: "存倉",
    ActionKind.STORAGE_TAKE: "領倉",
    ActionKind.STORAGE_CLOSE: "關閉倉庫",
    ActionKind.BANK_LOOK: "查銀行存款",
    ActionKind.BANK_DEPOSIT: "存進銀行",
    ActionKind.BANK_WITHDRAW: "從銀行領錢",
    ActionKind.CART_PUT: "放進手推車",
    ActionKind.CART_TAKE: "從手推車拿",
    ActionKind.CART_TO_STORAGE: "手推車存倉",
    ActionKind.STORAGE_TO_CART: "倉庫放手推車",
    ActionKind.ALLOCATE_STAT: "配素質點",
    ActionKind.ALLOCATE_SKILL: "配技能點",
    ActionKind.PET_FEED: "餵寵物",
    ActionKind.HOMUNCULUS_FEED: "餵生命體",
    ActionKind.HOMUNCULUS_REST: "收回生命體",
    ActionKind.MERCENARY_DISMISS: "解除傭兵契約",
    ActionKind.COMPANION_ATTACK: "指揮夥伴攻擊",
}


def _warnings(profile: LoadedProfile) -> tuple[str, ...]:
    return tuple(
        problem.message if problem.source is None else f"{problem.source} {problem.message}"
        for problem in profile.warnings
    )


def _ammo(frame: Frame) -> int | None:
    on = frame.self.ammo_item_id
    if on is None:
        return None
    return 0 if on == 0 else amount_of(frame, item_key(on))


def _load_again(loader: ProfileLoader, name: str) -> LoadedProfile:
    """The player may have chosen another map or route: then there is no such step any more, and the plan alone is
    loaded. The planner takes the step from there, as at the start."""
    try:
        return loader.load(name)
    except ConfigError:
        plan, mark, _ = name.rpartition(MARK)
        if not mark:
            raise
        return loader.load(plan)


def _ignore_result(task: asyncio.Task[LoadedProfile]) -> None:
    if not task.cancelled():
        task.exception()


def _line_of(intent: Intent) -> str:
    """The line of the player's own file behind an item, a skill or sitting down: that is where to change it."""
    source = intent.source
    if source is None or intent.kind not in _BY_RULE or source.file.startswith("presets/"):
        return ""
    return f"（{source.file} 第 {source.line} 行）"
