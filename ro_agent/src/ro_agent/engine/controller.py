"""Runs one agent: commands, then a frame, its tickets, a decision, at most one submission (263 §3, 267 §4).

There is one writer for all of this state: whoever awaits step(). post() may be called at any time in between and
closes the gate for sending at once.
"""

from __future__ import annotations

import asyncio
import re
from collections.abc import Awaitable, Callable
from dataclasses import replace
from typing import Protocol, runtime_checkable

from ro_agent.config.models import Safety
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine import events
from ro_agent.engine.clock import Clock
from ro_agent.engine.command_bus import CommandBus, closes_gate
from ro_agent.engine.leader import LEADER_LOST
from ro_agent.engine.play import SettingRow, Survey
from ro_agent.engine.ports import (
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
from ro_agent.engine.profile_swap import DiffFunction, ProfileSwap
from ro_agent.engine.progress import ProgressKeeper
from ro_agent.engine.reasons import explain, with_names
from ro_agent.engine.recorder import NullRecorder
from ro_agent.engine.resume import NOT_BY_ITSELF, Resume
from ro_agent.engine.state_store import CONTROL_EXPIRED, CONTROL_UNTOLD, StateStore
from ro_agent.engine.stats import StatsKeeper
from ro_agent.engine.status import Status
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
from ro_agent.engine.view import DashboardView, Deed
from ro_agent.engine.words import ACTIONS, SHIPPED, TICKETS, place
from ro_agent.rules.error_words import error_text, fault_text
from ro_agent.rules.resources import amount_of, item_key

# What a line of the settings can ask for.
_BY_RULE = (ActionKind.USE_ITEM, ActionKind.CAST_UNIT, ActionKind.CAST_GROUND, ActionKind.SET_SITTING)
# How long each part may take to close before the shutdown goes on without it.
CLOSE_SEC = 2.0
# More than the recorder gives itself, so that it can still tell what is missing.
RECORDER_CLOSE_SEC = 4.0
# When the next frame could not be had, it is asked for again after this.
SOURCE_AGAIN_SEC = 1.0
# A wait of this length is written to the log even when only the wait before it was.
LONG_WAIT_MS = 3_000
# What only the player can mend is shown for so long after a decision that told it.
STILL_SO_MS = 60_000


@runtime_checkable
class ScenarioSource(Protocol):
    """A source with more than one world to choose from: the mock."""

    @property
    def scenario(self) -> str: ...

    @property
    def scenario_text(self) -> str:
        """What it is called for a player."""
        ...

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
        self._recorder: Recorder = recorder if recorder is not None else NullRecorder()
        self._clock = clock if clock is not None else source.clock
        self._status = Status(self._recorder, self._clock.now_ms, source.clock.now_ms)
        self._say, self._set_state = self._status.say, self._status.become
        self._local_minute = local_minute
        self._run_id, self._operations = run_id, 0
        self._force_observe = force_observe
        waits = source.kind is not SourceKind.LIVE if wait_for_load is None else wait_for_load
        self._swap = ProfileSwap(self._status, self._recorder, sink, loader, diff, waits)

        self._profile, self._profile_epoch = profile, 0
        wanted = Mode(profile.settings.config.mode) if mode is None else mode
        self._mode = Mode.OBSERVE if force_observe else wanted
        self._not_started: str | None = None

        self._bus, self._store, self._book, self._stats = CommandBus(), StateStore(), TicketBook(), StatsKeeper()
        self._progress = ProgressKeeper()
        self._list_settings = rows
        self._rows = () if rows is None else rows(profile)
        self._decision: Decision | None = None
        self._said: tuple[str | None, str | None] | None = None
        # What was not sent last, and what it waits for.
        self._held_back: tuple[str, str] | None = None
        # What the player alone can change, told once.
        # What only the player can mend, and when it was last so.
        self._loud: dict[str, int] = {}
        # The wait going on: its text without numbers, since when, and whether the log has it.
        self._wait: tuple[str | None, int, bool] = (None, 0, True)
        # Given back by the sink since the last frame: news the next frame has to carry.
        self._fresh: list[Ticket] = []
        # Who the live frames are about, and what other characters left without a result: theirs, not this one's.
        self._character: str | None = None
        self._away: dict[str, dict[str, Ticket]] = {}
        self._resume = Resume(self._status, source.kind is SourceKind.REPLAY)
        # The error that keeps the console without its numbers, once told.
        self._no_survey: str | None = None
        self._warnings = _warnings(profile)
        self._item_names: dict[int, str] = {}
        self._closed = False

    @property
    def _state(self) -> RunState:
        return self._status.state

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
            # The frame is taken all the same, or this would go round and round without waiting for anything.
            await self._fault(error)
        try:
            frame = await self._source.next_frame()
        except Exception as error:
            await self._fault(error)
            if not self._resume.mends:
                return False
            await asyncio.sleep(SOURCE_AGAIN_SEC)
            return True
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
        held = self._swap.held(self._book)
        view = DashboardView(
            source=self._source.kind,
            mode=self._mode,
            run_state=self._state,
            state_reason=self._status.reason,
            profile_name=self._profile.name,
            profile_text=self._profile.title,
            scenario=self._source.scenario if isinstance(self._source, ScenarioSource) else None,
            scenario_text=self._source.scenario_text if isinstance(self._source, ScenarioSource) else "",
            connected=frame is not None and frame.connected,
            lease=self._sink.lease if isinstance(self._sink, LeasedSink) else "無",
            data_age_ms=None if frame is None else max(0, self._clock.now_ms() - frame.observed_ms),
            target=target,
            decision=decision,
            stats=self._stats.summary(),
            open_tickets=self._book.open,
            recent_tickets=self._book.recent,
            frame_index=None if frame is None else frame.index,
            log=self._status.log,
            config_diff=self._swap.diff,
            config_errors=self._swap.errors,
            config_warnings=self._warnings if held is None else (held, *self._warnings),
            config_held=held,
            to_do=self._to_do(decision),
            coming_back=self._resume.waits,
            errand=planner.errand if self._state is RunState.RUNNING and isinstance(planner, Errands) else None,
            item_names=dict(self._item_names),
            play=self._progress.play,
            settings=self._rows,
        )
        if frame is None:
            return view
        return replace(view, self=frame.self, epochs=frame.epochs, ammo_count=_ammo(frame))

    def _to_do(self, decision: Decision | None) -> tuple[str, ...]:
        """Not each decision comes to a rule: what one of the last minute has told still holds."""
        if decision is None or self._state is not RunState.RUNNING:
            return ()
        return tuple(reason for reason, at in self._loud.items() if decision.now_ms - at <= STILL_SO_MS)

    async def shutdown(self) -> None:
        if self._closed:
            return
        self._closed = True
        self._swap.close()
        try:
            while (command := self._bus.take()) is not None:
                if closes_gate(command):
                    self._recorder.command(command, self._store.next_index)
            await self._stop("程式關閉")
        except Exception as error:
            self._say("錯誤", f"停止時出錯：{fault_text(error)}")
        await self._release()
        await self._quietly("關閉來源", self._source.close())
        await self._quietly("關閉紀錄", self._recorder.close(), RECORDER_CLOSE_SEC)
        self._status.state = RunState.DISABLED
        self._status.because("已關閉")

    # --- commands ------------------------------------------------------------------------------

    async def _handle_commands(self) -> bool:
        while (command := self._bus.take()) is not None:
            # As if each came in a step of its own: a replay gets those of several steps all at once.
            self._swap_if_free()
            self._resume.heard(command)
            if command.kind in (CommandKind.RELOAD, CommandKind.SELECT_PROFILE):
                await self._begin_load(command)
                continue
            if closes_gate(command) and self._resume.asking is not None:
                self._resume.asking = None
                await self._release()
                self._say("狀態", "不再等待授權")
            if self._needs_lease(command):
                if self._resume.asking is not None:
                    # Pressed again: the player may have closed the game's question, so it is put anew.
                    await self._release()
                self._resume.asking = command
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
        command, sink = self._resume.asking, self._sink
        if command is None or not isinstance(sink, LeasedSink):
            return
        if (fitted := sink.fitted(self._profile)) is not self._profile:
            self._use_at_once(fitted)
        answer = sink.ask(self._profile)
        if answer.grant is Grant.WAITING:
            if self._state is not RunState.RUNNING:
                self._status.because(answer.reason)
            return
        self._resume.asking = None
        if answer.grant is Grant.REFUSED:
            self._resume.refused(command, answer.reason, self._store.frame, self._safety)
            if self._state is not RunState.RUNNING:
                self._status.because(f"不能開始：{answer.reason}")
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

    async def _look_for_a_way_on(self, frame: Frame) -> None:
        """Nothing runs. Each of these may change what the next one sees."""
        resume = self._resume
        if resume.ended(frame):
            await self._release()
            self._say("狀態", NOT_BY_ITSELF)
        if resume.ran_out(frame, self._safety):
            self._ask_again(frame.now_ms)
        if resume.leader_is_back(frame, self._profile, self._store.why_not_start() is None):
            self._go_on()
        resume.leave_it_to_the_player(frame, self._safety)
        if resume.has_passed(frame, self._rises):
            self._go_on()
            resume.tried()
        if resume.is_due(frame.now_ms):
            resume.asking = Command(CommandKind.START, origin="system")

    def _go_on(self) -> None:
        """As if the player had pressed start."""
        again = Command(CommandKind.START, origin="system")
        if self._needs_lease(again):
            self._resume.asking = again
            return
        self._recorder.command(again, self._store.next_index)
        self._start_run()

    def _ask_again(self, now_ms: int) -> None:
        again = Command(CommandKind.START, origin="system")
        if self._needs_lease(again):
            self._resume.ask_again(again, now_ms)

    def _go_active(self) -> None:
        self._mode = Mode.ACTIVE
        self._say("狀態", "切換為自動操作")
        # Taking control moves the control epoch; that was us, not a takeover.
        self._store.new_run()

    def _why_not_start(self) -> str | None:
        return "先按停止重置錯誤" if self._state is RunState.FAULTED else self._store.why_not_start(self._rises)

    @property
    def _safety(self) -> Safety:
        return self._profile.settings.config.safety

    @property
    def _rises(self) -> bool:
        """A character that lies on the ground can be started: the run brings it back to the save point."""
        return self._safety.keep_going and self._safety.gets_up

    def _start_run(self, shown: bool = False) -> None:
        if self._state is RunState.RUNNING:
            return
        why_not = self._why_not_start()
        if why_not is not None:
            if shown and self._state is not RunState.FAULTED:
                self._status.because(f"不能開始：{why_not}")
            # Asked again every few seconds while a start is wanted: say it once.
            if self._not_started != why_not:
                self._not_started = why_not
                self._say("狀態", f"不能開始：{why_not}")
            return
        self._not_started = None
        self._resume.forget()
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
        self._resume.forget()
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
        self._say("狀態", "切換為觀察，只看不操作")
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
        self._say("狀態", f"切換情境：{source.scenario_text}")
        if uses_demo and self._profile is not source.profile:
            self._swap.forget_ready()
            self._use_at_once(source.profile)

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
            elif theirs[ticket.operation_id].open:
                # Its end as well, and that is the last word: whoever gave the order hears of it when they are back.
                theirs[ticket.operation_id] = ticket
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
        came = await self._swap.begin(command, self._profile.name, self._store.next_index)
        if came is not None:
            await self._follow_mode(*came)

    async def _collect_load(self) -> None:
        if (came := self._swap.collect(self._store.next_index)) is not None:
            await self._follow_mode(*came)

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

    def _swap_if_free(self) -> None:
        if (new := self._swap.when_free(self._book, self._profile, self._store.next_index)) is not None:
            self.swap_profile(new)

    def _use_at_once(self, profile: LoadedProfile) -> None:
        """Settings that no file was read for. Told as a command too, so that a replay asks for them at the same
        place."""
        told = Command(CommandKind.SELECT_PROFILE, profile.name, origin="system")
        self._recorder.command(told, self._store.next_index)
        self.swap_profile(profile)
        if self._mode is Mode.ACTIVE:
            # The mode stays, but in a replay these settings come in as a file would and take it down.
            told = Command(CommandKind.SET_MODE, Mode.ACTIVE.value, origin="system")
            self._recorder.command(told, self._store.next_index)

    def swap_profile(self, profile: LoadedProfile) -> None:
        """Use other settings from the next frame on. Only between two steps."""
        self._profile = profile
        self._swap.used()
        self._profile_epoch += 1
        self._rows = () if self._list_settings is None else self._list_settings(profile)
        known, self._warnings = self._warnings, _warnings(profile)
        self._recorder.profile(profile, self._profile_epoch)
        self._planner.reset("profile")
        self._say("設定", f"已套用「{profile.title}」，第 {self._profile_epoch} 版")
        for warning in self._warnings:
            # On the way through the maps the plan changes by itself, and each has the same notes.
            if warning not in known:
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
            await self._look_for_a_way_on(frame)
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
        for operation_id, done in decision.settled:
            closed = self._book.close(operation_id, done)
            self._note(closed)
            # The planner hears of it like of any other end.
            self._fresh += [change.ticket for change in closed]
        self._tell_decision(decision)
        if decision.halt == "goal_reached":
            await self._stop(decision.reason)
        elif decision.halt is not None:
            waits = "；隊長回來就自動繼續" if decision.halt == LEADER_LOST else ""
            await self._pause(decision.halt, decision.reason + waits)
            untold = stopped is not None and stopped.reason == CONTROL_UNTOLD
            self._resume.stopped(decision.halt, frame, self._profile, untold)
            if decision.halt == CONTROL_EXPIRED:
                self._ask_again(frame.now_ms)
        elif decision.intent is not None:
            await self._submit(decision.intent)
        elif (
            decision.profile is not None
            and self._source.kind is not SourceKind.REPLAY
            and not self._swap.is_coming(decision.profile)
        ):
            # Recorded as a command, which is how a replay gets it.
            self._say("設定", f"改用方案「{self._profile.title_of(decision.profile)}」")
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
            survey, why = Survey(), fault_text(error)
            if why != self._no_survey:
                self._no_survey = why
                self._say("錯誤", f"畫面上的循環和補給算不出來（{why}），不影響執行")
        self._progress.see(frame, running, self._stats.summary(), counters, survey)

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
            if (told := (intent.label, blocking.operation_id)) == self._held_back:
                # Wanted anew in each frame: told once, or nothing else would be left of the log.
                return
            self._held_back = told
            deed = Deed(intent.label, intent.kind, why="等上一個動作有結果")
            self._say("動作", f"{intent.label}：先等上一個動作（{ACTIONS[blocking.kind]}）有結果", deed)
            return
        self._operations += 1
        operation_id = f"{self._run_id}-{self._operations:04d}"
        try:
            ticket = await self._sink.submit(operation_id, intent)
        except BaseException as error:
            # It may have gone out. The lock stays, whoever goes on: nothing is paid twice (266 §7.4).
            now = 0 if self._store.frame is None else self._store.frame.now_ms
            why = f"送出時出錯：{fault_text(error)}"
            lost = Ticket(operation_id, "", intent.kind, TicketState.UNKNOWN, dict(intent.args), now, now, reason=why)
            self._take_in(operation_id, intent, lost)
            if not isinstance(error, Exception):
                raise
            await self._pause("unknown_result", f"{intent.label}{why}。不知道有沒有成功")
            self._resume.stopped("unknown_result", self._store.frame, self._profile)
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
            because = with_names(explain(ticket.reason) or "", self._item_name) if ticket.reason else ""
            why = f"（{because}）" if ticket.reason else ""
            what = label or ACTIONS[ticket.kind]
            deed = Deed(what, ticket.kind, ticket.operation_id, ticket.state, because)
            self._say("動作", f"{what}：{TICKETS[ticket.state]}{why}", deed)

    def _item_name(self, item_id: int) -> str:
        return self._profile.names.label("item", item_id)

    def _tell_events(self, frame: Frame) -> None:
        for event in frame.events:
            if (taken := events.hit_on_us(event)) > 0:
                self._say(
                    "事件", f"受到 {taken:,} 傷害，HP {'未知' if frame.self.hp is None else f'{frame.self.hp:,}'}"
                )
            elif event.type == events.TAKEOVER:
                self._say("事件", "玩家手動操作")
            elif events.our_death(event):
                self._say("事件", "角色死亡")
            elif event.type == events.EVENTS_LOST:
                self._say("事件", "漏收了一段事件，擊殺與收益可能少算")

    def _tell_decision(self, decision: Decision) -> None:
        """Once per change: numbers that move every frame would push everything else out of the log."""
        for rule in decision.skipped:
            if rule.loud and rule.reason not in self._loud:
                self._say("設定", f"{rule.label}：{rule.reason}")
            if rule.loud:
                self._loud[rule.reason] = decision.now_ms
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

    async def _fault(self, error: Exception) -> None:
        """Something of ours broke. Nothing more is sent until a person resets it with STOP."""
        text = fault_text(error)
        if self._state is RunState.FAULTED and self._status.reason.startswith(text):
            # In every frame again: told once, and the wait does not begin anew each time.
            return
        self._status.state = RunState.FAULTED
        self._status.because(text)
        self._say("錯誤", text)
        try:
            self._halt_play("fault")
            self._status.record()
        except Exception as second:
            # The recorder or planner may be what broke.
            self._say("錯誤", f"收尾時又出錯：{fault_text(second)}")
        await self._release()
        self._resume.broke(self._source.clock.now_ms(), self._store.frame, self._safety)

    async def _quietly(self, what: str, work: Awaitable[None], limit: float = CLOSE_SEC) -> None:
        """Closing goes on whatever one part does, but the failure is shown."""
        try:
            async with asyncio.timeout(limit):
                await work
        except Exception as error:
            self._say("錯誤", f"{what}失敗：{error_text(error)}")


def _warnings(profile: LoadedProfile) -> tuple[str, ...]:
    return tuple(
        problem.message if problem.source is None else f"{place(problem.source)}：{problem.message}"
        for problem in profile.warnings
    )


def _ammo(frame: Frame) -> int | None:
    on = frame.self.ammo_item_id
    if on is None:
        return None
    return 0 if on == 0 else amount_of(frame, item_key(on))


def _line_of(intent: Intent) -> str:
    """The line of the player's own file behind an item, a skill or sitting down: that is where to change it."""
    source = intent.source
    if source is None or intent.kind not in _BY_RULE or source.file.startswith(SHIPPED):
        return ""
    return f"（{place(source)}）"
