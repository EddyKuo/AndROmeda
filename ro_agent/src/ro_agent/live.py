"""Runs on a real client (262 §2, 267 §2): gets the connection, builds the parts, sees the run to its end.

Only the four live modes import this module; the offline ones never load anything that can open a socket.
"""

from __future__ import annotations

import asyncio
import contextlib
import time
from collections.abc import Awaitable, Callable, Sequence
from dataclasses import dataclass, field
from functools import partial
from pathlib import Path
from typing import TYPE_CHECKING, Any

from ro_agent import connect
from ro_agent.app import FAILED, OK, Refused, RunFailed, Write, added, local_minute, shipped
from ro_agent.config.profile import ConfigError
from ro_agent.connect import ConnectError, Details, Instance, TokenFile, WayBack
from ro_agent.engine.ports import ControllerPort
from ro_agent.engine.types import Mode, RunState, SourceKind
from ro_agent.engine.view import LogLine, RunStats
from ro_agent.home import Home, show
from ro_agent.launch import LaunchedClient, LaunchPlan, policy_file
from ro_agent.live_controller import LiveController, LiveParts, LoginFailed
from ro_agent.ui import panels
from ro_agent.ui.runner import NoWait, Runner

if TYPE_CHECKING:
    from ro_agent.behavior.login import LoginDriver
    from ro_agent.config.profile import LoadedProfile
    from ro_agent.sources.live import LiveLink

# sysexits EX_NOPERM. The client tells it from a crash: starting again without a change to the settings is no use.
BAD_SETTINGS = 77
# sysexits EX_TEMPFAIL, between run_live and its caller: the game has crashed in the middle of a run that was to go on.
AGAIN = 75
TELL_SEC = 0.2
# The client gives 1.5 s after plugin.shutdown.
STATS_CLOSE_SEC = 1.0

Ask = Callable[[Sequence[Instance]], Instance | None]


@dataclass(frozen=True, slots=True)
class LiveOptions:
    # Exactly one of these four.
    host_stdin: bool = False
    connect: Path | None = None
    attach: bool = False
    launch: LaunchPlan | None = None
    # With attach.
    pid: int | None = None
    character: str | None = None
    instance: str | None = None

    profile: str | None = None
    # None: the folder that the client names.
    config_dir: Path | None = None
    # Where the plans and accounts are, if not in a config_dir.
    home: Home | None = None
    observe: bool = False
    # Into stateDir/replays.
    record: bool = False
    read_only: bool = False
    # With attach: begin to play without waiting for F1. A game that we start always does.
    auto_start: bool = False
    # With launch: the caller starts the game again after AGAIN, so one that hangs may be ended.
    restarts: bool = False


@dataclass(slots=True)
class _Opened:
    details: Details
    # After the connection broke; None: there is no way back, the game starts another one of us.
    way: WayBack | None = None
    client: LaunchedClient | None = None
    # The file that tells the game what the player allows, if it reads one.
    policy: Path | None = None


async def _open(options: LiveOptions, write: Write, ask: Ask | None) -> _Opened:
    if options.launch is not None:
        client = LaunchedClient(options.launch)
        asks = options.launch.policy is None
        write("啟動遊戲…" + ("第一次使用時，遊戲視窗會詢問要不要允許 ro-agent，請在那裡回答。" if asks else ""))
        try:
            details = await client.start()
        except BaseException:
            await client.close()
            raise
        way = WayBack(client.next_details, lambda: client.running, client.pid)
        return _Opened(details, way, client, options.launch.policy)
    if options.host_stdin:
        return _Opened(await asyncio.to_thread(connect.read_stdin))
    path, policy, pid = options.connect, None, None
    if path is None:
        found = await asyncio.to_thread(connect.find_instances, connect.instances_folder())
        chosen = connect.choose_instance(
            found, pid=options.pid, character=options.character, tag=options.instance, ask=ask
        )
        chosen = await connect.wait_until_free(chosen, write)
        path, pid = chosen.connect_file, chosen.pid
        assert path is not None, "only free ones are chosen"
        write(f"連接 {chosen.label}")
        if options.home is not None and chosen.tag:
            policy = policy_file(connect.settings_root(), chosen.tag)
    file = TokenFile(path)
    first = await file.next(must_exist=True)
    assert first is not None, "it waits without an end"
    return _Opened(first, WayBack(file.next, pid=pid), policy=policy)


@dataclass(slots=True)
class LiveRun:
    controller: ControllerPort
    profiles: Callable[[], Sequence[str]]
    # What to close after the controller, in this order.
    closing: list[Callable[[], Awaitable[None]]] = field(default_factory=list)
    # Told after everything is closed.
    ending: Callable[[], Sequence[str]] = tuple
    # The game that we started has crashed, and nobody had stopped the run.
    crashed: Callable[[], bool] = lambda: False

    async def close(self) -> None:
        for close in self.closing:
            with contextlib.suppress(Exception):
                await close()


async def make_live(options: LiveOptions, write: Write, ask: Ask | None = None) -> LiveRun:
    """Raises Refused. Whatever was opened by then is closed again; a game we started stays open."""
    from ro_agent.ipc.client import ConnectInfo
    from ro_agent.ipc.errors import IpcError
    from ro_agent.sources.live import connect_live

    try:
        opened = await _open(options, write, ask)
    except ConnectError as error:
        raise Refused(str(error), FAILED) from None

    way = opened.way

    async def again() -> ConnectInfo | None:
        try:
            details = None if way is None else await way.next()
        except ConnectError:
            return None
        return None if details is None else ConnectInfo(details.port, details.token)

    closing: list[Callable[[], Awaitable[None]]] = [] if opened.client is None else [opened.client.close]
    try:
        info: ConnectInfo | None = ConnectInfo(opened.details.port, opened.details.token)
        while True:
            assert info is not None
            try:
                link = await connect_live(info, reconnect=None if way is None else again)
                break
            except IpcError as error:
                # Busy with a map, or somebody was faster: the game offers another way in.
                if error.code != "VersionMismatch" and way is not None and way.running:
                    write(f"還沒接上遊戲（{error.message}），正在等它重新開放連線…")
                    info = await again()
                    if info is not None:
                        continue
                raise Refused(f"不能連接遊戲：{error.message}", FAILED) from None
        closing.insert(0, link.close)
        if way is not None and way.pid is None:
            way.pid = link.session.hello.host_pid
        if opened.client is not None and link.session.hello.host_pid != opened.client.pid:
            raise Refused("連到的不是剛才啟動的遊戲，已中斷連線", FAILED)
        return await _build(options, link, opened, closing)
    except BaseException as error:
        for close in closing:
            with contextlib.suppress(Exception):
                await close()
        if isinstance(error, ConfigError):
            raise Refused(f"設定有誤，沒有開始：\n{error}", BAD_SETTINGS) from None
        raise


async def _build(
    options: LiveOptions, link: LiveLink, opened: _Opened, closing: list[Callable[[], Awaitable[None]]]
) -> LiveRun:
    from ro_agent.behavior.planner import RulePlanner
    from ro_agent.config.listing import setting_rows
    from ro_agent.config.loader import FileProfileLoader
    from ro_agent.config.validate import diff_profiles
    from ro_agent.engine.controller import Controller
    from ro_agent.engine.ports import Command, CommandKind, ProfileLoader
    from ro_agent.ipc.errors import IpcError
    from ro_agent.ipc.panel import ClientPanel
    from ro_agent.policy import TellingLoader
    from ro_agent.telemetry.characters import CharacterFiles
    from ro_agent.telemetry.recorder import RunInfo, new_run_id, open_recorder
    from ro_agent.telemetry.stats_store import open_stats
    from ro_agent.telemetry.trips import TripRecorder
    from ro_agent.ui.client_panel import rows
    from ro_agent.watch import SettingsWatch

    hello = link.session.hello
    read_only = options.read_only or bool(hello.read_only_storage)
    home = None if read_only or options.config_dir else options.home
    config_dir = None if read_only or home else options.config_dir or _folder(hello.config_dir)
    state_dir = None if read_only else _folder(hello.state_dir)
    if options.record and state_dir is None:
        raise Refused("沒有可以寫入的資料夾，不能錄製", FAILED)

    client, way = opened.client, opened.way
    files = FileProfileLoader(
        shipped("presets"),
        config_dir,
        link.catalog,
        home.plans if home else None,
        home.settings if home else None,
    )
    loader: ProfileLoader = files
    if home and opened.policy is not None:
        loader = TellingLoader(files, opened.policy, home.settings)
    watch = None
    if home:
        # As if the player had pressed the panel's button for it.
        reload = Command(CommandKind.RELOAD, origin="system")
        watch = SettingsWatch(
            home.settings,
            lambda: live.view().profile_name,
            lambda: live.post(reload),
            lambda text: live.tell("設定", text),
        )
    if not options.observe:
        await _need_names(link)
    # The catalog asks the client: not on the event loop.
    profile = await asyncio.to_thread(loader.load, options.profile)
    login = None
    if client is not None and not options.observe:
        login = await asyncio.to_thread(_login, config_dir, home, options, profile, link)

    mode = Mode.OBSERVE if options.observe else Mode(profile.settings.config.mode)
    run_id = new_run_id()
    # With a game that is open already, only that one knows who is in it before the first frame.
    seen = _instance_of(hello.host_pid)
    names = tuple(name for name in (options.character, seen.character if seen else None, *_own_names(profile)) if name)
    info = RunInfo(run_id, profile, SourceKind.LIVE, mode, 0, link.source.clock.now_ms(), names)
    recorder = open_recorder(state_dir, info, enabled=options.record, read_only=read_only)
    stats = open_stats(state_dir, read_only=read_only, close_limit_s=STATS_CLOSE_SEC)

    def summary() -> tuple[Mode, RunStats]:
        view = controller.view()
        return view.mode, view.stats

    def server() -> str | None:
        at = _instance_of(hello.host_pid)
        return None if at is None else at.server

    trips = TripRecorder(
        recorder,
        stats,
        run_id=run_id,
        summary=summary,
        wall_ms=lambda: time.time_ns() // 1_000_000,
        server=server,
    )
    book = None if state_dir is None else CharacterFiles(state_dir, server)
    controller = Controller(
        source=link.source,
        sink=link.sink,
        planner=RulePlanner(book),
        profile=profile,
        run_id=run_id,
        loader=loader,
        recorder=trips,
        force_observe=options.observe,
        mode=mode,
        diff=diff_profiles,
        rows=setting_rows,
        local_minute=local_minute,
    )

    async def call(command: str, params: dict[str, Any]) -> None:
        try:
            await link.call(command, params)
        except IpcError as error:
            raise LoginFailed(error.message, unknown=error.open_outcome) from None

    live = LiveController(
        controller,
        LiveParts(
            trips=trips,
            stats=stats,
            clock=link.source.clock,
            link=link.session,
            call=call,
            login=login,
            auto_start=client is not None or options.auto_start,
            recording=lambda: recorder.status,
            pace=link.source.set_pace,
            waiting=lambda: way.waiting if way and link.session.away else None,
            ask_in=way.ask if way else lambda: None,
            character=options.character,
        ),
    )
    locked = "這次是以 --observe 啟動，只看不操作" if options.observe else None
    plans = home.settings if home else next((p.folder for p in files.own_places() if p.folder.is_dir()), None)
    panel = ClientPanel(
        link.session,
        live.post,
        live.view,
        profiles=files.plans,
        locked=locked,
        open_settings=None if plans is None else partial(show, plans),
        rows=rows,
        tell=partial(live.tell, "設定"),
    )
    closing.insert(0, panel.close)
    await panel.start()
    if watch is not None:
        closing.insert(0, watch.close)
        watch.start()

    def ending() -> Sequence[str]:
        status = recorder.status
        if status.path is None:
            return ()
        return (f"{'已錄製' if status.complete else '錄製不完整'} {status.frames} 格：{status.path}",)

    if client is not None and way is not None and options.restarts:

        def end_hung() -> None:
            live.tell("連線", f"遊戲視窗 {connect.HUNG_SEC // 60:.0f} 分鐘沒有回應，已經把它關掉")
            client.end()

        way.may_end, way.end = lambda: live.wanted, end_hung

    def crashed() -> bool:
        return client is not None and client.exit_code not in (None, 0) and live.wanted

    return LiveRun(live, loader.names, closing, ending, crashed)


async def _need_names(link: LiveLink) -> None:
    """Without its table the client knows no name: every rule would be left out, and we would stand there and be hit."""
    from ro_agent.ipc.errors import IpcError

    try:
        await link.queries.catalog("item", [501])
    except IpcError as error:
        if error.code == "Unsupported":
            raise Refused(
                "遊戲少了資料表（agent_catalog.tsv），查不到技能、物品和怪物的名稱，不能操作。"
                "它要和 appearance_db.json 放在同一個資料夾。只想看不操作的話，加上 --observe",
                FAILED,
            ) from None


def _folder(told: Path | str | None) -> Path | None:
    return Path(told) if told else None


def _own_names(profile: LoadedProfile) -> tuple[str, ...]:
    who = profile.settings.config.character
    return (who.name, *who.fallback_names)


def _login(
    config_dir: Path | None, home: Home | None, options: LiveOptions, profile: LoadedProfile, link: LiveLink
) -> LoginDriver:
    from ro_agent.behavior.login import ALL, LoginDriver
    from ro_agent.config.credentials import load_credentials

    credentials = load_credentials(
        config_dir,
        options.profile,
        accounts=home.accounts if home else None,
        book_file=home.settings if home else None,
    )

    def granted() -> frozenset[str]:
        # Not known for a moment after a change: the client itself refuses what it does not allow.
        now = link.session.granted
        return ALL if now is None else now

    character = profile.character
    if options.character is not None:
        character = character.model_copy(update={"name": options.character})
    return LoginDriver(character, credentials, granted, lambda: bool(profile.settings.config.safety.login_again))


def _instance_of(pid: int | None) -> connect.Instance | None:
    """What the game tells of itself in its own file."""
    found = connect.find_instances(connect.instances_folder(), alive=lambda other: other == pid)
    return found[0] if found else None


# --- running -----------------------------------------------------------------------------------


async def run_live(options: LiveOptions, *, screen: bool, write: Write, ask: Ask | None = None) -> int:
    run = await make_live(options, write, ask)
    runner = Runner(run.controller, NoWait())
    try:
        if screen:
            from ro_agent.ui import look
            from ro_agent.ui.dashboard import AgentConsole, run_console

            kept = look.Look(options.home.records / look.FILE) if options.home else None
            console = AgentConsole(runner, profiles=run.profiles, read_only=options.observe, look=kept)
            leaving = asyncio.create_task(_leave_after_crash(run, runner, console.exit))
            try:
                await run_console(console)
            finally:
                leaving.cancel()
        else:
            await _without_screen(runner, write)
        result = run.controller.view()
    finally:
        await runner.close()
        await run.close()
    # A game that is gone may be why something broke here. It is started again then, and the error only told.
    crashed = run.crashed()
    if runner.error is not None:
        failed = RunFailed(runner.error)
        if not crashed:
            raise failed
        write(str(failed))
    write("")
    write(panels.summary(result).plain)
    for row in run.ending():
        write(row)
    if crashed:
        write("遊戲不正常結束了")
        return AGAIN
    return FAILED if result.run_state is RunState.FAULTED else OK


async def _leave_after_crash(run: LiveRun, runner: Runner, leave: Callable[[], object]) -> None:
    """The screen stays after the end so that a person can read it. A new game cannot wait for that."""
    while not ((runner.ended or runner.error is not None) and run.crashed()):  # noqa: ASYNC110 (the end of a process tells nobody)
        await asyncio.sleep(TELL_SEC)
    leave()


async def _without_screen(runner: Runner, write: Write) -> None:
    """Goes on until the connection ends: start and pause come from the panel in the game."""
    shown: tuple[LogLine, ...] = ()

    async def tell() -> None:
        nonlocal shown
        now = runner.controller.view().log
        for entry in added(shown, now):
            # A terminal in which text is being marked takes nothing until it is let go. The game goes on meanwhile.
            await asyncio.to_thread(write, panels.log((entry,)).plain)
        shown = now

    runner.start()
    while not runner.ended and runner.error is None:
        await tell()
        await asyncio.sleep(TELL_SEC)
    await tell()
