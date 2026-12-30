"""Puts a run together and sees it to its end (267 §5.5). The one place that knows the concrete parts.

The parts are imported inside the ``make_`` functions: headless never loads the screen, and no offline mode loads
anything that can open a socket.
"""

from __future__ import annotations

import asyncio
import io
import signal
import sys
from collections.abc import Callable, Coroutine, Sequence
from dataclasses import dataclass, field
from datetime import datetime
from pathlib import Path
from types import FrameType
from typing import TYPE_CHECKING, Any

from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.clock import Clock
from ro_agent.engine.ports import Command, CommandKind, ControllerPort, ProfileLoader
from ro_agent.engine.types import Mode, RunState
from ro_agent.engine.view import LogLine
from ro_agent.rules.error_words import error_text
from ro_agent.rules.permissions import named as permission_names
from ro_agent.ui import panels
from ro_agent.ui.runner import NoWait, Pacer, RealTime, RecordedTime, Runner

if TYPE_CHECKING:
    from ro_agent.config.catalog import JsonCatalog
    from ro_agent.telemetry.replay_runner import ReplayReport, ReplayRun

OK = 0
DIFFERENT = 1  # settings refused, or a replay that decided otherwise
USAGE = 2
FAILED = 3  # the run itself broke
INTERRUPTED = 130  # Ctrl+C

Write = Callable[[str], None]


class Refused(Exception):
    """What was asked for cannot be started. The message is for the player."""

    def __init__(self, message: str, code: int = USAGE) -> None:
        super().__init__(message)
        self.code = code


NAMES = "agent_catalog.tsv"


@dataclass(frozen=True, slots=True)
class Options:
    replay: Path | None = None
    scenario: str | None = None
    profile: str | None = None
    observe: bool = False
    # Mock only: begin with sending, as F7 does.
    execute: bool = False
    config_dir: Path | None = None
    # In ro-agent's own folder, see home.py: the plans from before 設定.yaml held them, and 設定.yaml.
    plans_dir: Path | None = None
    book_file: Path | None = None
    # ro_client.exe: its table knows every name. Without it only those of the practice world are checked.
    client: Path | None = None
    record: Path | None = None
    # --no-prefs (262): presets only, and nothing is written.
    read_only: bool = False


@dataclass(frozen=True, slots=True)
class Report:
    ok: bool = True
    lines: Sequence[str] = field(default_factory=tuple)


@dataclass(frozen=True, slots=True)
class Run:
    controller: ControllerPort
    clock: Clock
    profiles: Callable[[], Sequence[str]]
    # (name, what it shows)
    scenarios: Sequence[tuple[str, str]] = ()
    # What to tell once everything is closed, and the exit code if that is not well.
    result: Callable[[], Report] = Report
    bad: int = FAILED


# --- wiring ------------------------------------------------------------------------------------


def program_folder() -> Path:
    """Where the released program lies: the plugin's own folder. In a checkout: the folder of the project."""
    if getattr(sys, "frozen", False):
        return Path(sys.executable).resolve().parent
    return Path(__file__).resolve().parents[2]


def shipped(name: str) -> Path:
    """A folder that comes with the program: next to the released program, inside the package, or in the checkout."""
    package = Path(__file__).resolve().parent
    found = next((p for p in (package / name, program_folder() / name) if p.is_dir()), None)
    if found is None:
        raise Refused(f"安裝不完整，找不到隨附的 {name} 資料夾", FAILED)
    return found


def make_loader(options: Options) -> ProfileLoader:
    from ro_agent.config.catalog import JsonCatalog
    from ro_agent.config.loader import FileProfileLoader

    if options.read_only:
        return FileProfileLoader(shipped("presets"), None, JsonCatalog.demo())
    names = _names_of(options.client) or JsonCatalog.demo()
    return FileProfileLoader(shipped("presets"), options.config_dir, names, options.plans_dir, options.book_file)


def _names_of(client: Path | None) -> JsonCatalog | None:
    from ro_agent.config.catalog import JsonCatalog

    if client is None:
        return None
    folder = client if client.is_dir() else client.parent
    for path in (folder / "data" / "tables" / NAMES, folder / NAMES):
        try:
            return JsonCatalog.of_the_game(path)
        except (OSError, ValueError, IndexError):
            continue
    return None


class _MockProfiles:
    """The settings files, and the demo settings of the scenario now chosen under their own name."""

    def __init__(self, files: ProfileLoader, demo: Callable[[], LoadedProfile]) -> None:
        self._files = files
        self._demo = demo

    def names(self) -> tuple[str, ...]:
        files, demo = self._files.names(), self._demo().name
        return files if demo in files else (demo, *files)

    def load(self, name: str | None) -> LoadedProfile:
        demo = self._demo()
        return demo if name == demo.name and name not in self._files.names() else self._files.load(name)


def local_minute() -> int:
    """The player's own time, in minutes since the midnight before Monday. A replay has its own in the frames."""
    now = datetime.now()
    return (now.weekday() * 24 + now.hour) * 60 + now.minute


def make_mock(options: Options) -> Run:
    """Built only from simulated parts."""
    from ro_agent.behavior.planner import RulePlanner
    from ro_agent.config.listing import setting_rows
    from ro_agent.config.validate import diff_profiles
    from ro_agent.engine.controller import Controller
    from ro_agent.sources.mock import DEFAULT_SCENARIO, SCENARIOS, MockSink, MockSource
    from ro_agent.telemetry.recorder import JsonlRecorder, NullRecorder, RunInfo, new_run_id

    try:
        source = MockSource(options.scenario or DEFAULT_SCENARIO)
    except ValueError as error:
        raise Refused(str(error)) from error
    loader = _MockProfiles(make_loader(options), lambda: source.profile)
    uses_files = options.profile is not None or options.config_dir is not None
    profile = loader.load(options.profile) if uses_files else source.profile
    mode = Mode(profile.settings.config.mode)
    if options.execute:
        mode = Mode.ACTIVE
    if options.observe:
        mode = Mode.OBSERVE
    run_id = new_run_id()
    recorder: JsonlRecorder | NullRecorder = NullRecorder()
    if options.record is not None:
        info = RunInfo(run_id, profile, source.kind, mode, source.seed, source.clock.now_ms())
        recorder = JsonlRecorder(options.record, info)
    controller = Controller(
        source=source,
        sink=MockSink(source),
        planner=RulePlanner(),
        profile=profile,
        run_id=run_id,
        loader=loader,
        recorder=recorder,
        force_observe=options.observe,
        mode=mode,
        diff=diff_profiles,
        rows=setting_rows,
        local_minute=local_minute,
    )

    def recorded() -> Report:
        status = recorder.status
        if status.path is None:
            return Report(True)
        if status.complete:
            return Report(True, (f"已錄製 {status.frames} 格：{status.path}",))
        why = status.problem or f"遺失 {status.lost} 筆"
        return Report(False, (f"錄製不完整（{why}）：{status.path}",))

    return Run(controller, source.clock, loader.names, SCENARIOS, recorded, FAILED)


def _open_replay(options: Options, *, paused: bool) -> ReplayRun:
    from ro_agent.behavior.planner import RulePlanner
    from ro_agent.config.listing import setting_rows
    from ro_agent.config.validate import diff_profiles
    from ro_agent.engine.controller import Controller
    from ro_agent.telemetry.format import FormatError, load_recording
    from ro_agent.telemetry.replay_runner import ReplayError, ReplayParts, ReplayRun

    def factory(parts: ReplayParts) -> ControllerPort:
        return Controller(
            source=parts.source,
            sink=parts.sink,
            planner=RulePlanner(),
            profile=parts.profile,
            run_id=parts.run_id,
            loader=parts.loader,
            recorder=parts.recorder,
            mode=parts.mode,
            diff=diff_profiles,
            rows=setting_rows,
        )

    assert options.replay is not None
    try:
        return ReplayRun(load_recording(options.replay), factory, paused=paused)
    except (FormatError, ReplayError) as error:
        raise Refused(str(error), FAILED) from error
    except OSError as error:
        raise Refused(f"讀不到錄製檔：{options.replay}（{error_text(error)}）", FAILED) from error


def _told(report: ReplayReport) -> tuple[str, ...]:
    from rich.console import Console

    from ro_agent.telemetry.summary import render

    out = io.StringIO()
    Console(file=out, width=100, no_color=True, highlight=False).print(render(report))
    return tuple(row.rstrip() for row in out.getvalue().splitlines())


def make_replay(options: Options) -> Run:
    """For the screen. The sink of a replay only compares."""
    from ro_agent.telemetry.replay_runner import Verdict

    replay = _open_replay(options, paused=True)

    def compared() -> Report:
        report = replay.report()
        # Leaving early is no failure, but what was seen by then still counts.
        ok = report.ok or (replay.controller.stopped_early and report.verdict is Verdict.INCOMPLETE)
        return Report(ok, _told(report))

    return Run(replay.controller, replay.source.clock, tuple, (), compared, DIFFERENT)


async def replay_report(options: Options) -> Report:
    """Without a screen: the whole recording, as fast as it goes."""
    replay = await asyncio.to_thread(_open_replay, options, paused=False)
    report = await replay.finish()
    return Report(report.ok, _told(report))


# To be said before a check, which reads the plan once for each step of its training route.
CHECKING = "檢查中…"


def in_tenths(tell: Write) -> Callable[[int, int], None]:
    """How far a check is, in words, each time that another tenth of it is done."""
    told = 0

    def progress(done: int, of: int) -> None:
        nonlocal told
        if (tenth := 10 * done // of) > told:
            told = tenth
            tell(f"{CHECKING}練功路線看過 {done}／{of} 段")

    return progress


def validate(options: Options, tell: Write | None = None) -> Report:
    """Offline: names and abilities that need the game's tables are listed as still to be checked. ``tell``: hears
    meanwhile how far it is."""
    from ro_agent.config import in_force
    from ro_agent.config.validate import validate_profile

    if tell is not None:
        tell(CHECKING)
    progress = None if tell is None else in_tenths(tell)
    found = validate_profile(make_loader(options), options.profile, stages=True, progress=progress)
    if not found.ok:
        return Report(False, ("設定有誤：", *(f"  {problem}" for problem in found.problems)))
    rows = [f"設定正確：方案 {found.profile_name}"]
    # Without the game only the few names of the practice world are known: what they are not is no news to the player.
    named = tuple(problem for problem in found.warnings if not problem.message.startswith("待查"))
    if named:
        rows += ["提醒：", *(f"  {problem}" for problem in named)]
    if found.pending:
        rows.append(f"待查的名稱（連上遊戲後才能確認）：{'、'.join(str(name) for name in found.pending)}")
    if found.profile is not None and found.profile.own:
        rows += ["照你在各流派的內容（styles）改的：", *(f"  {row}" for row in found.profile.own)]
    if found.profile is not None:
        rows.append("自動使用，由上往下（可以抄到「設定.yaml」的自動使用（auto_use）再改）：")
        rows += [f"  {row}" for row in in_force.report(found.profile)]
    if found.permissions:
        rows += [
            "自動操作需要的權限：",
            *(f"  {permission_names((need.name,))}　{need.reason}" for need in found.permissions),
        ]
    return Report(True, tuple(rows))


# --- running -----------------------------------------------------------------------------------


async def run_screen(run: Run, options: Options, write: Write = print) -> int:
    from ro_agent.ui.dashboard import AgentConsole, run_console

    pacer: Pacer = RealTime() if options.replay is None else RecordedTime(run.clock)
    runner = Runner(run.controller, pacer)
    app = AgentConsole(runner, profiles=run.profiles, scenarios=run.scenarios, read_only=options.observe)
    await run_console(app)
    if runner.error is not None:
        raise RunFailed(runner.error)
    return _end(run, write)


def _end(run: Run, write: Write) -> int:
    report = run.result()
    for row in report.lines:
        write(row)
    return OK if report.ok else run.bad


class RunFailed(Exception):
    def __init__(self, error: BaseException) -> None:
        super().__init__(f"執行中斷，已停止操作：{error_text(error)}")


async def run_headless(run: Run, max_steps: int, write: Write) -> int:
    """No screen and no keys: starts by itself, ends with the source, a pause nobody could lift, or ``max_steps``."""
    runner = Runner(run.controller, NoWait())
    shown: tuple[LogLine, ...] = ()

    def tell() -> None:
        nonlocal shown
        now = run.controller.view().log
        for entry in added(shown, now):
            write(panels.log((entry,)).plain)
        shown = now

    try:
        await run.controller.start()
        runner.post(Command(CommandKind.START, origin="system"))
        for _ in range(max_steps):
            more = await runner.step()
            tell()
            if not more or panels.is_over(run.controller.view()):
                break
            await asyncio.sleep(0)
        # Before the shutdown changes it.
        result = run.controller.view()
    except Exception as error:
        runner.fail(error)
    finally:
        await runner.close()
    if runner.error is not None:
        raise RunFailed(runner.error)
    tell()
    write("")
    write(panels.summary(result).plain)
    ended = _end(run, write)
    return FAILED if result.run_state is RunState.FAULTED else ended


def added(old: Sequence[LogLine], new: Sequence[LogLine]) -> Sequence[LogLine]:
    """The lines of a bounded log that were not in it before."""
    for start in range(len(old) + 1):
        kept = old[start:]
        if new[: len(kept)] == kept:
            return new[len(kept) :]
    return new


def execute(work: Coroutine[Any, Any, int]) -> int:
    """Runs on the program's one event loop. Ctrl+C and a closed terminal cancel it, which runs its shutdown."""
    try:
        return asyncio.run(_guarded(work))
    except (KeyboardInterrupt, asyncio.CancelledError):
        return INTERRUPTED


async def _guarded(work: Coroutine[Any, Any, int]) -> int:
    loop = asyncio.get_running_loop()
    task = asyncio.current_task()
    assert task is not None

    def stop(_signal: int, _frame: FrameType | None) -> None:
        loop.call_soon_threadsafe(task.cancel)

    # asyncio.run looks after SIGINT. SIGBREAK is also what Windows sends when the terminal window is closed.
    names = [name for name in ("SIGTERM", "SIGBREAK", "SIGHUP") if hasattr(signal, name)]
    before = {name: signal.signal(getattr(signal, name), stop) for name in names}
    try:
        return await work
    finally:
        for name, handler in before.items():
            signal.signal(getattr(signal, name), handler)
