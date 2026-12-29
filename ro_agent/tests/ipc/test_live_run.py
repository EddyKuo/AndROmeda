"""A whole run against a plugin host on a real socket: from the way in to the files that are left behind."""

from __future__ import annotations

import asyncio
import json
import os
import re
import sys
from collections.abc import AsyncIterator, Callable, Coroutine, Iterator
from contextlib import asynccontextmanager
from dataclasses import dataclass
from pathlib import Path
from typing import Any

import pytest
from demo_names import DemoNames
from kept_runs import kept_runs

from ro_agent import connect
from ro_agent.app import Refused
from ro_agent.connect import Details
from ro_agent.engine.ports import Command, CommandKind
from ro_agent.engine.types import Mode, RunState
from ro_agent.engine.view import DashboardView
from ro_agent.home import Home
from ro_agent.launch import LaunchPlan
from ro_agent.live import AGAIN, BAD_SETTINGS, LiveOptions, LiveRun, make_live, run_live
from ro_agent.live_controller import LiveController
from ro_agent.telemetry.format import FrameRecord, load_recording
from ro_agent.ui.runner import NoWait, Runner

FakeHost = pytest.importorskip("fake_host").FakeHost

HERO = "測試者"
CONFIG = 'mode: active\ncharacter:\n  name: "測試者"\n'


@dataclass
class Game:
    host: Any
    root: Path

    @property
    def config(self) -> Path:
        return self.root / "設定" / "control" / "config.yaml"

    @property
    def state(self) -> Path:
        return self.root / "state"

    def connect_file(self) -> Path:
        info = self.host.info()
        path = self.root / "connect.json"
        path.write_text(json.dumps({"port": info.port, "token": info.token}), encoding="utf-8")
        return path

    def files(self) -> dict[str, bytes]:
        return {p.relative_to(self.root).as_posix(): p.read_bytes() for p in self.root.rglob("*") if p.is_file()}


@pytest.fixture
async def game(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> AsyncIterator[Game]:
    monkeypatch.setenv("APPDATA", str(tmp_path / "appdata"))
    for name in ("USER", "PASSWORD", "PIN", "SERVER"):
        monkeypatch.delenv(f"RO_AGENT_{name}", raising=False)
    async with FakeHost() as host:
        # 262 §2 has it, the list of the host for tests does not.
        host.granted.add("control.acquire")
        at = Game(host, tmp_path)
        at.config.parent.mkdir(parents=True)
        at.config.write_text(CONFIG, encoding="utf-8")
        host.names = DemoNames({("item", "白色藥水"): {"status": "resolved", "id": 11503, "name": "白色藥水"}})
        host.hello_extra = {"configDir": str(tmp_path / "設定"), "stateDir": str(at.state)}
        instances = connect.instances_folder()
        instances.mkdir(parents=True)
        about = {"hostPid": host.pid, "server": "本機", "characterName": HERO}
        (instances / "4242.json").write_text(json.dumps(about), encoding="utf-8")
        yield at


@asynccontextmanager
async def running(options: LiveOptions) -> AsyncIterator[tuple[LiveRun, Runner]]:
    run = await make_live(options, lambda _: None)
    runner = Runner(run.controller, NoWait())
    runner.start()
    try:
        yield run, runner
    finally:
        await runner.close()
        await run.close()
    assert runner.error is None


async def beside[A, B](run: Coroutine[Any, Any, A], told: Coroutine[Any, Any, B]) -> tuple[A, B]:
    """Both to the end, or neither: what goes wrong beside a run left the run waiting for ever, and the test with it."""
    return await asyncio.gather(run, told)


async def until(what: Callable[[], object], sec: float = 60.0) -> None:
    async with asyncio.timeout(sec):
        while not what():  # noqa: ASYNC110 (what is waited for lies in the view and the host)
            await asyncio.sleep(0.01)


def panel_text(host: Any) -> str:
    return json.dumps(host.panels.get("main", {}).get("rows", []), ensure_ascii=False)


async def test_the_player_confirms_in_the_game_and_everything_is_kept(
    game: Game, monkeypatch: pytest.MonkeyPatch
) -> None:
    host = game.host
    monkeypatch.setattr("ro_agent.live.local_minute", lambda: 754)
    async with running(LiveOptions(connect=game.connect_file(), record=True)) as (run, _):

        def view() -> DashboardView:
            return run.controller.view()

        await until(lambda: "待命" in panel_text(host))
        # Connected is not started: nothing is asked for until somebody presses start.
        await asyncio.sleep(0.3)
        assert host.asked("control.acquire") == [] and view().run_state is RunState.READY
        await until(lambda: view().live is not None and view().live.name_differences)
        assert any("白色藥水" in text and "照遊戲的做" in text for text in view().live.name_differences)  # type: ignore[union-attr]

        host.press("start", revision=host.panels["main"]["revision"])
        await until(lambda: host.waiting_for_player is not None)
        await until(lambda: view().lease == "等待授權" and "等待授權" in panel_text(host))
        assert view().run_state is not RunState.RUNNING and host.asked("action.submit") == []
        host.answer(True)
        await until(lambda: view().run_state is RunState.RUNNING)
        assert view().lease == "持有"
        await until(lambda: "進行中" in panel_text(host))
        host.takeover()
        await until(lambda: view().run_state is RunState.PAUSED)
        host.shutdown()
        await until(lambda: view().state_reason == "遊戲要求外掛結束")

    assert not host.lease_held
    (row,) = kept_runs(game.state)
    assert (row.server, row.outcome, row.mode, row.recording_complete) == ("本機", "ended", Mode.ACTIVE, True)
    (recording,) = (game.state / "replays").rglob("*.jsonl")
    frames = [record.frame for record in load_recording(recording).records if isinstance(record, FrameRecord)]
    assert {frame.local_minute for frame in frames} == {754}
    kept = b"".join(data for name, data in game.files().items() if name.startswith("state/"))
    assert kept and HERO.encode() not in kept
    assert game.config.read_text(encoding="utf-8") == CONFIG


async def test_settings_are_read_again_while_it_runs(game: Game) -> None:
    host = game.host
    host.allow_active = True
    async with running(LiveOptions(connect=game.connect_file())) as (run, _):
        view = run.controller.view
        await until(lambda: view().connected)
        run.controller.post(Command(CommandKind.START))
        await until(lambda: view().run_state is RunState.RUNNING)
        before = host.profile_epoch

        broken = CONFIG + "goal:\n  max_deaths: -3\n"
        game.config.write_text(broken, encoding="utf-8")
        run.controller.post(Command(CommandKind.RELOAD))
        await until(lambda: view().config_errors)
        assert "config.yaml" in view().config_errors[0]
        assert host.profile_epoch == before and view().run_state is RunState.RUNNING

        better = CONFIG + "goal:\n  max_deaths: 3\n"
        game.config.write_text(better, encoding="utf-8")
        run.controller.post(Command(CommandKind.RELOAD))
        await until(lambda: host.profile_epoch > before)
        await until(lambda: view().config_diff and not view().config_errors)
        assert any("max_deaths" in change.path for change in view().config_diff)
        assert game.config.read_text(encoding="utf-8") == better


async def test_a_goal_ends_the_trip_and_gives_control_back(game: Game) -> None:
    game.host.allow_active = True
    game.config.write_text(CONFIG + "goal:\n  base_level: 50\n", encoding="utf-8")
    async with running(LiveOptions(connect=game.connect_file())) as (run, runner):
        view = run.controller.view
        await until(lambda: view().connected)
        run.controller.post(Command(CommandKind.START))
        await until(lambda: view().run_state is RunState.READY and any("停機目標" in e.text for e in view().log))
        await until(lambda: not game.host.lease_held)
        # The connection stays: the player can start again from the panel.
        assert not runner.ended
    (row,) = kept_runs(game.state)
    assert row.outcome == "goal_reached"


async def test_wrong_settings_end_with_their_own_code_and_no_file(game: Game) -> None:
    game.config.write_text("mode: aktiv\n", encoding="utf-8")
    before = game.files()
    file = game.connect_file()
    with pytest.raises(Refused, match="control/config") as error:
        await make_live(LiveOptions(connect=file), lambda _: None)
    assert error.value.code == BAD_SETTINGS == 77
    assert {n: d for n, d in game.files().items() if n != "connect.json"} == before
    assert game.host.asked("profile.commit") == []


async def test_observe_beats_the_settings(game: Game) -> None:
    game.host.allow_active = True
    async with running(LiveOptions(connect=game.connect_file(), observe=True)) as (run, _):
        view = run.controller.view
        await until(lambda: view().connected)
        run.controller.post(Command(CommandKind.SET_MODE, "active"))
        run.controller.post(Command(CommandKind.START))
        await until(lambda: view().run_state is RunState.RUNNING)
        await asyncio.sleep(0.3)
        assert view().mode is Mode.OBSERVE
    assert game.host.asked("control.acquire") == [] and game.host.asked("action.submit") == []


@pytest.mark.parametrize("by_host", [True, False])
async def test_read_only_storage_writes_nothing(game: Game, by_host: bool) -> None:
    if by_host:
        game.host.hello_extra["readOnlyStorage"] = True
    file = game.connect_file()
    before = game.files()
    async with running(LiveOptions(connect=file, read_only=not by_host)) as (run, _):
        view = run.controller.view
        await until(lambda: view().connected)
        # Presets only: the player's file, which says active, is not read.
        assert view().mode is Mode.OBSERVE
        run.controller.post(Command(CommandKind.START))
        await until(lambda: view().run_state is RunState.RUNNING)
    assert game.files() == before


async def test_a_used_token_is_refused_in_words(game: Game) -> None:
    file = game.connect_file()
    async with running(LiveOptions(connect=file)):
        pass
    with pytest.raises(Refused, match="不能連接遊戲") as error:
        await make_live(LiveOptions(connect=file), lambda _: None)
    assert error.value.code == 3
    assert json.loads(await asyncio.to_thread(file.read_bytes))["token"] not in str(error.value)


async def test_started_by_the_client_it_runs_until_it_is_told_to_end(
    game: Game, monkeypatch: pytest.MonkeyPatch
) -> None:
    info = game.host.info()
    monkeypatch.setattr(connect, "read_stdin", lambda: Details(info.port, info.token))
    said: list[str] = []
    work = asyncio.create_task(run_live(LiveOptions(host_stdin=True), screen=False, write=said.append))
    await until(lambda: "待命" in panel_text(game.host))
    game.host.shutdown()
    assert await asyncio.wait_for(work, 5) == 0
    assert any("遊戲要求外掛結束" in row for row in said)
    assert not any(info.token in row for row in said)


async def test_attaches_to_the_only_client_that_is_free(game: Game) -> None:
    about = {"hostPid": os.getpid(), "characterName": HERO, "connectFile": str(game.connect_file())}
    (connect.instances_folder() / "1.json").write_text(json.dumps(about), encoding="utf-8")
    async with running(LiveOptions(attach=True)) as (run, _):
        await until(lambda: run.controller.view().connected)
    with pytest.raises(Refused, match="沒有符合條件") as error:
        await make_live(LiveOptions(attach=True, character="別人"), lambda _: None)
    assert error.value.code == 3


async def test_a_lost_link_comes_back_through_the_file_and_nothing_starts_by_itself(game: Game) -> None:
    game.host.allow_active = True
    async with running(LiveOptions(connect=game.connect_file())) as (run, _):
        view = run.controller.view
        await until(lambda: view().connected)
        run.controller.post(Command(CommandKind.START))
        await until(lambda: view().run_state is RunState.RUNNING)
        await game.host.disconnect()
        await until(lambda: view().run_state is not RunState.RUNNING)
        # The client puts a new token into the same file.
        game.connect_file()
        await until(lambda: view().connected)
        await asyncio.sleep(0.3)
        assert view().run_state is not RunState.RUNNING and not game.host.lease_held


async def test_the_screen_on_a_real_client(game: Game, monkeypatch: pytest.MonkeyPatch) -> None:
    from textual.app import App
    from textual.pilot import Pilot
    from textual.widgets import Static

    from ro_agent.ui.dashboard import AgentConsole

    seen: list[str] = []

    async def play(pilot: Pilot[None]) -> None:
        def text() -> str:
            return "\n".join(str(part.render()) for part in pilot.app.screen.query(Static))

        await until(lambda: "連線遊戲" in text() and HERO in text())
        await pilot.press("f1")
        await until(lambda: "請到遊戲視窗確認" in text() and "等待授權" in text())
        game.host.answer(True)
        await until(lambda: "進行中" in text() and "操作的是 程式" in text())
        await pilot.press("f3")
        await until(lambda: "待命" in text())
        seen.append(text())
        await pilot.press("q")

    original = App.run_async
    monkeypatch.setattr(AgentConsole, "run_async", lambda self: original(self, headless=True, auto_pilot=play))
    said: list[str] = []
    assert await run_live(LiveOptions(connect=game.connect_file()), screen=True, write=said.append) == 0
    assert seen and not game.host.lease_held


# --- --launch ----------------------------------------------------------------------------------

# Stands in for ro_client: hands on where the host of the test listens.
CLIENT = """
import json, os, sys, time
args = sys.argv[1:]
file = args[args.index("--plugin-ipc-file") + 1]
with open(args[args.index("--prefs") + 1] + ".way", encoding="utf-8") as f:
    way = f.read()
with open(file + ".tmp", "w") as f:
    f.write(way)
os.replace(file + ".tmp", file)
end = os.path.splitext(os.path.abspath(sys.argv[0]))[0] + ".end"
for _ in range(600):
    time.sleep(0.1)
    if os.path.exists(end):
        sys.exit(int(open(end, encoding="utf-8").read() or 0))
"""


@dataclass(frozen=True, slots=True)
class PythonPlan(LaunchPlan):
    def command(self, ipc_file: Path) -> list[str]:
        return [sys.executable, *LaunchPlan.command(self, ipc_file)]


@pytest.fixture
def started(tmp_path_factory: pytest.TempPathFactory, monkeypatch: pytest.MonkeyPatch) -> Iterator[list[Any]]:
    """The processes that --launch starts; they are ended with the test."""
    import subprocess
    import tempfile

    temporary = tmp_path_factory.mktemp("temp")
    monkeypatch.setattr(tempfile, "tempdir", str(temporary))
    found: list[Any] = []
    real = subprocess.Popen

    def start(*args: Any, **kwargs: Any) -> Any:
        # Closing our console window must not end the game.
        assert kwargs["creationflags"] == getattr(subprocess, "DETACHED_PROCESS", 0)
        found.append(real(*args, **kwargs))
        return found[-1]

    monkeypatch.setattr("ro_agent.launch.subprocess.Popen", start)
    yield found
    for process in found:
        process.kill()
        process.wait()


def plan(game: Game, way: dict[str, Any] | None = None) -> LaunchPlan:
    info = game.host.info()
    script, prefs = game.root / "client.py", game.root / "client.ini"
    script.write_text(CLIENT, encoding="utf-8")
    text = json.dumps(way or {"port": info.port, "token": info.token})
    prefs.with_name("client.ini.way").write_text(text, encoding="utf-8")
    return PythonPlan(script, game.root / "plugins", "agent", prefs)


def login(host: Any, stage: str, **rest: Any) -> None:
    host.patch("login", stage=stage, **rest)


async def test_launch_goes_from_the_login_screen_into_play(
    game: Game, started: list[Any], monkeypatch: pytest.MonkeyPatch
) -> None:
    host = game.host
    host.allow_active = True
    for name, value in (("USER", "me"), ("PASSWORD", "hunter2"), ("PIN", "0012")):
        monkeypatch.setenv(f"RO_AGENT_{name}", value)
    host.patch("session", scene="login", ready=False)
    login(host, "login")
    way = plan(game)

    async def pid() -> None:
        await until(lambda: started)
        host.pid = started[0].pid

    told = asyncio.create_task(pid())
    async with running(LiveOptions(launch=way, record=True)) as (run, _):
        await told
        view = run.controller.view
        await until(lambda: host.asked("session.login"))
        login(host, "servers", servers=[{"index": 0, "name": "ro", "users": 1}])
        await until(lambda: host.asked("session.select_server"))
        login(host, "pin_pad", pinAction="enter")
        await until(lambda: host.asked("session.submit_pin"))
        login(host, "chars", slots=[{"slot": 2, "name": HERO}])
        await until(lambda: host.asked("char.select"))
        assert host.asked("char.select") == [{"slot": 2}]
        login(host, "entering")
        host.patch("session", scene="map", ready=True)
        host.relog()
        await until(lambda: view().run_state is RunState.RUNNING)
        for command in ("session.login", "session.select_server", "session.submit_pin", "char.select"):
            assert len(host.asked(command)) == 1
    # The game goes on without us: the character is in it.
    assert started[0].poll() is None
    kept = b"".join(data for name, data in game.files().items() if name.startswith("state/"))
    # The hashes and the run's own name are different in every run: now and then four digits of one are the PIN.
    kept = re.sub(rb"[0-9a-f]{64}|[0-9a-f]{16}|[0-9]{8}-[0-9]{6}-[0-9a-f]{6}", b"#", kept)
    assert b'"frame"' in kept and b"hunter2" not in kept and b"0012" not in kept


@pytest.mark.parametrize(("code", "stopped", "result"), [(3, False, AGAIN), (0, False, 0), (3, True, 0)])
async def test_a_game_that_crashes_is_told_from_one_that_is_closed(
    game: Game, started: list[Any], code: int, stopped: bool, result: int
) -> None:
    host = game.host
    host.allow_active = True
    way = plan(game)

    async def meanwhile() -> None:
        await until(lambda: started)
        host.pid = started[0].pid
        await until(lambda: host.lease_held)
        if stopped:
            host.press("stop", revision=host.panels["main"]["revision"])
            await until(lambda: not host.lease_held)
        way.client.with_suffix(".end").write_text(str(code), encoding="utf-8")
        await asyncio.to_thread(started[0].wait)
        await host.disconnect()

    code, _ = await beside(run_live(LiveOptions(launch=way), screen=False, write=lambda _: None), meanwhile())
    assert code == result


@pytest.fixture
def playing(monkeypatch: pytest.MonkeyPatch) -> Callable[[], bool]:
    """Whether the run has come to playing. The lease alone is there a step earlier."""
    seen: list[LiveController] = []
    real = LiveController.step

    async def step(self: LiveController) -> bool:
        seen[:] = [self]
        return await real(self)

    monkeypatch.setattr(LiveController, "step", step)
    return lambda: bool(seen) and seen[0].view().run_state is RunState.RUNNING


@pytest.mark.parametrize("stopped", [False, True])
async def test_a_game_of_ours_that_hangs_is_ended_and_started_again(
    game: Game, started: list[Any], monkeypatch: pytest.MonkeyPatch, playing: Callable[[], bool], stopped: bool
) -> None:
    """Its program was still there, so it was waited for without an end."""
    for name, value in (("LOOK_AGAIN_SEC", 0.05), ("SETTLE_SEC", 0.0), ("HUNG_SEC", 0.5)):
        monkeypatch.setattr(connect, name, value)
    monkeypatch.setattr(connect, "is_hung", lambda pid: pid == started[0].pid)
    host, way = game.host, plan(game)
    host.allow_active = True
    said: list[str] = []

    async def meanwhile() -> None:
        await until(lambda: started)
        host.pid = started[0].pid
        await until(playing)
        if stopped:
            host.press("stop", revision=host.panels["main"]["revision"])
            await until(lambda: not host.lease_held)
        await host.disconnect()
        if stopped:
            # Nobody wants it to play: it is left alone.
            await asyncio.sleep(1.5)
            assert started[0].poll() is None
            way.client.with_suffix(".end").write_text("0", encoding="utf-8")

    code, _ = await beside(
        run_live(LiveOptions(launch=way, restarts=True), screen=False, write=said.append), meanwhile()
    )
    assert code == (0 if stopped else AGAIN)
    assert any("沒有回應，已經把它關掉" in row for row in said) is not stopped


async def test_an_error_of_ours_that_comes_with_the_crash_does_not_hide_it(
    game: Game, started: list[Any], monkeypatch: pytest.MonkeyPatch, playing: Callable[[], bool]
) -> None:
    """The error was raised first, so the game was not started again."""
    game.host.allow_active = True
    way, said = plan(game), []
    real = LiveController.step
    crashed = False

    async def step(self: LiveController) -> bool:
        if crashed:
            raise KeyError("what was not there any more")
        return await real(self)

    monkeypatch.setattr(LiveController, "step", step)

    async def meanwhile() -> None:
        nonlocal crashed
        await until(lambda: started)
        game.host.pid = started[0].pid
        await until(playing)
        way.client.with_suffix(".end").write_text("3", encoding="utf-8")
        await asyncio.to_thread(started[0].wait)
        crashed = True

    code, _ = await beside(run_live(LiveOptions(launch=way), screen=False, write=said.append), meanwhile())
    assert code == AGAIN
    assert any("KeyError" in row for row in said)


async def test_a_game_without_its_table_of_names_is_only_watched(game: Game, started: list[Any]) -> None:
    async def pid(count: int) -> None:
        await until(lambda: len(started) == count)
        game.host.pid = started[-1].pid

    game.host.has_catalog = False
    told = asyncio.create_task(pid(1))
    with pytest.raises(Refused, match=r"agent_catalog\.tsv") as error:
        await make_live(LiveOptions(launch=plan(game)), lambda _: None)
    await told
    assert "appearance_db.json" in str(error.value) and "--observe" in str(error.value)
    assert game.host.asked("session.login") == []
    told = asyncio.create_task(pid(2))
    async with running(LiveOptions(launch=plan(game), observe=True)) as (run, _):
        await told
        assert run.controller.view().mode is Mode.OBSERVE


async def test_launch_never_plays_on_another_client(game: Game, started: list[Any]) -> None:
    with pytest.raises(Refused, match="不是剛才啟動的遊戲"):
        await make_live(LiveOptions(launch=plan(game)), lambda _: None)
    assert game.host.asked("session.login") == []


async def test_launch_ends_when_the_player_says_no(game: Game, started: list[Any]) -> None:
    said: list[str] = []
    with pytest.raises(Refused, match="你在遊戲裡拒絕了這個外掛"):
        await make_live(LiveOptions(launch=plan(game, {"refused": True, "pluginId": "ro-agent"})), said.append)
    assert any("遊戲視窗會詢問" in row for row in said)
    assert started[0].poll() is None


async def test_launch_asks_the_player_only_once(game: Game, started: list[Any]) -> None:
    host = game.host
    way = plan(game)

    async def pid() -> None:
        await until(lambda: started)
        host.pid = started[0].pid

    told = asyncio.create_task(pid())
    async with running(LiveOptions(launch=way)) as (run, _):
        await told
        await until(lambda: host.waiting_for_player is not None)
        host.answer(False)
        await until(lambda: run.controller.view().lease != "等待授權")
        asked = len(host.asked("profile.commit"))
        # Longer than the wait before a start that only came too early is tried again.
        await asyncio.sleep(5.5)
        assert len(host.asked("profile.commit")) == asked and host.waiting_for_player is None
        assert run.controller.view().run_state is RunState.READY


async def test_launch_with_observe_does_not_log_in(game: Game, started: list[Any]) -> None:
    host = game.host
    host.patch("session", scene="login", ready=False)
    login(host, "login")
    way = plan(game)

    async def pid() -> None:
        await until(lambda: started)
        host.pid = started[0].pid

    told = asyncio.create_task(pid())
    async with running(LiveOptions(launch=way, observe=True)) as (run, _):
        await told
        await until(lambda: run.controller.view().live.login)  # type: ignore[union-attr]
        await asyncio.sleep(0.3)
    assert host.asked("session.login") == []


async def test_stopped_and_started_in_the_game_the_console_plays_on_by_itself(
    game: Game, monkeypatch: pytest.MonkeyPatch
) -> None:
    """What the player saw: the console could not come back, while the game went on with a copy of its own."""
    monkeypatch.setattr(connect, "SETTLE_SEC", 0.0)
    monkeypatch.setattr(connect, "LOOK_AGAIN_SEC", 0.05)
    game.host.allow_active, game.host.pid = True, os.getpid()
    file = game.connect_file()

    def about(**now: object) -> None:
        data = {"hostPid": os.getpid(), "characterName": HERO, **now}
        (connect.instances_folder() / "1.json").write_text(json.dumps(data), encoding="utf-8")

    about(connectFile=str(file))
    async with running(LiveOptions(attach=True)) as (run, runner):
        view = run.controller.view
        await until(lambda: view().connected)
        run.controller.post(Command(CommandKind.START))
        await until(lambda: view().run_state is RunState.RUNNING)
        seen = runner.steps
        await until(lambda: runner.steps > seen + 1)
        about()
        game.host.shutdown()
        await until(lambda: not view().connected and "按「開始」" in view().state_reason)
        assert not runner.ended
        about(connectFile=str(game.connect_file()))
        await until(lambda: view().connected and view().run_state is RunState.RUNNING and game.host.lease_held)
        assert game.host.accepted == 2


async def test_a_console_opened_again_gets_the_place_of_the_copy_in_the_game(
    game: Game, monkeypatch: pytest.MonkeyPatch
) -> None:
    monkeypatch.setattr(connect, "LOOK_AGAIN_SEC", 0.05)
    data: dict[str, object] = {"hostPid": os.getpid(), "characterName": HERO, "ownPlugins": ["ro-agent"]}
    window = connect.instances_folder() / "1.json"
    window.write_text(json.dumps(data), encoding="utf-8")
    said: list[str] = []
    work = asyncio.create_task(make_live(LiveOptions(attach=True), said.append))
    request = connect.instances_folder() / f"{os.getpid()}.attach"
    await until(request.exists)
    data.update(ownPlugins=[], connectFile=str(game.connect_file()))
    window.write_text(json.dumps(data), encoding="utf-8")
    run = await asyncio.wait_for(work, 5)
    assert any("讓位" in text for text in said)
    await run.controller.shutdown()
    await run.close()


async def test_saved_settings_are_in_use_by_themselves(game: Game, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr("ro_agent.watch.EVERY_SEC", 0.05)
    host, home = game.host, Home(game.root / "ro-agent")
    host.allow_active = True
    home.folder.mkdir()
    home.settings.write_text("goal: { max_deaths: 3 }\n", encoding="utf-8")
    async with running(LiveOptions(connect=game.connect_file(), home=home)) as (run, _):
        view = run.controller.view
        await until(lambda: view().connected)
        before = host.profile_epoch
        home.settings.write_text("mode: active\ngoal: { max_deaths: -3 }\n", encoding="utf-8")
        await until(lambda: view().config_errors)
        assert "設定.yaml 第 2 行" in view().config_errors[0] and host.profile_epoch == before
        home.settings.write_text("goal: { max_deaths: 5 }\n", encoding="utf-8")
        await until(lambda: view().config_diff and not view().config_errors)
        assert any("max_deaths" in change.path for change in view().config_diff)
