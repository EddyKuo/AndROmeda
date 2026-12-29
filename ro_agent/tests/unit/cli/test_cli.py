from __future__ import annotations

import os
import re
import signal
import subprocess
import sys
from collections.abc import Sequence
from dataclasses import replace
from pathlib import Path

import pytest
from ui_fakes import FakeController

from ro_agent import app, cli
from ro_agent.config.models import Settings
from ro_agent.config.profile import ConfigError, LoadedProfile, NameTable, Problem, Resolved
from ro_agent.connect import Instance
from ro_agent.engine.clock import ManualClock
from ro_agent.engine.types import RunState, SourceRef
from ro_agent.engine.view import LogLine
from ro_agent.launch import CLIENT, LaunchPlan
from ro_agent.live import LiveOptions

HERE = Path(__file__).parent


def call(*args: str) -> int:
    with pytest.raises(SystemExit) as left:
        cli.main(list(args))
    assert isinstance(left.value.code, int)
    return left.value.code


@pytest.fixture
def made(monkeypatch: pytest.MonkeyPatch) -> list[app.Options]:
    """Mock runs get a fake controller; the options they were asked for are kept."""
    asked: list[app.Options] = []

    def make(options: app.Options) -> app.Run:
        asked.append(options)
        return app.Run(FakeController(frames=3), ManualClock(), lambda: ("p",))

    monkeypatch.setattr(app, "make_mock", make)
    return asked


def test_no_argument_prints_help_and_does_nothing(
    made: list[app.Options], capsys: pytest.CaptureFixture[str], monkeypatch: pytest.MonkeyPatch
) -> None:
    monkeypatch.setattr(sys, "argv", ["ro-agent"])
    with pytest.raises(SystemExit) as left:
        cli.main()
    assert left.value.code == 0
    out = capsys.readouterr().out
    assert "--mock" in out and "退出碼" in out
    assert made == []


@pytest.mark.parametrize(
    ("args", "told"),
    [
        (("--config",), "沒有 --config 這個選項，要的是 --config-dir 嗎？"),
        (("--nix",), "沒有 --nix 這個選項。"),
        (("--replay",), "--replay 後面少了或多了東西。"),
        (("--mock", "--max-frames", "many"), "--max-frames 後面的值不對。"),
    ],
)
def test_a_wrong_line_is_told_in_chinese(args: tuple[str, ...], told: str, capsys: pytest.CaptureFixture[str]) -> None:
    assert call(*args) == app.USAGE
    said = capsys.readouterr().err.strip()
    assert said == f"{told}全部的用法看 ro-agent --help"


def test_the_help_has_a_row_for_each_option_and_no_english(capsys: pytest.CaptureFixture[str]) -> None:
    assert call("--help") == 0
    rows = capsys.readouterr().out.splitlines()
    options = [row for row in rows if row.startswith("  --")]
    assert len(options) == len({row.split()[0] for row in options}) >= 20
    # Behind the option and what it wants there are only Chinese words, other options and names of files.
    for row in rows:
        words = re.findall(r"(?<![\w-])[A-Za-z][A-Za-z-]+(?![\w.])", row)
        assert set(words) <= {"RO", "Client", "Agent", "PID", "ro-agent", "agent", "cmd"}, row


def test_an_offline_mode_opens_no_socket_and_starts_no_process() -> None:
    """In a process of its own: nothing that could is even loaded."""
    code = """
import sys
from ro_agent import cli
try:
    cli.main(["--mock", "--headless", "--max-frames", "3"])
finally:
    print([name for name in ("ro_agent.live", "ro_agent.ipc.client", "ro_agent.launch") if name in sys.modules])
"""
    done = subprocess.run([sys.executable, "-c", code], capture_output=True, timeout=60)
    assert done.returncode == 0
    assert done.stdout.decode("utf-8", "replace").rstrip().endswith("[]")


@pytest.fixture
def live(monkeypatch: pytest.MonkeyPatch) -> list[tuple[LiveOptions, bool, bool]]:
    """Live runs do nothing; what they were asked for is kept: options, with a screen, somebody to ask."""
    asked: list[tuple[LiveOptions, bool, bool]] = []

    async def run(options: LiveOptions, *, screen: bool, write: object, ask: object = None) -> int:
        asked.append((options, screen, ask is not None))
        return 0

    monkeypatch.setattr("ro_agent.live.run_live", run)
    return asked


@pytest.mark.parametrize(
    ("args", "wanted"),
    [
        (("--host-stdin",), LiveOptions(host_stdin=True)),
        (("--host-stdin", "--record-live"), LiveOptions(host_stdin=True, record=True)),
        (("--connect", "x.json", "--observe"), LiveOptions(connect=Path("x.json"), observe=True)),
        (("--attach",), LiveOptions(attach=True)),
        (("--attach", "42", "--profile", "p"), LiveOptions(attach=True, pid=42, profile="p")),
        (("--attach", "--character", "風鷹艾迪"), LiveOptions(attach=True, character="風鷹艾迪")),
        (("--attach", "--instance", "二", "--no-prefs"), LiveOptions(attach=True, instance="二", read_only=True)),
    ],
)
def test_live_modes(
    args: tuple[str, ...],
    wanted: LiveOptions,
    live: list[tuple[LiveOptions, bool, bool]],
    monkeypatch: pytest.MonkeyPatch,
) -> None:
    assert call(*args) == 0
    monkeypatch.setattr(cli, "has_terminal", lambda: True)
    assert call(*args) == 0
    assert call(*args, "--headless") == 0
    by_host = wanted.host_stdin
    # Without a terminal there is no screen and nobody to ask; what the client starts has neither at any time.
    assert live == [(wanted, False, False), (wanted, not by_host, True), (wanted, False, True)]


@pytest.fixture
def installed(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> Path:
    """A client's folder with the plugin in it."""
    folder = tmp_path / "遊戲 資料夾"
    (folder / "plugins" / "ro-agent").mkdir(parents=True)
    (folder / "plugins" / "ro-agent" / "plugin.json").touch()
    (folder / CLIENT).touch()
    monkeypatch.setattr(app, "program_folder", lambda: folder / "plugins" / "ro-agent")
    monkeypatch.setenv("APPDATA", str(tmp_path / "appdata"))
    return folder


def test_launch(installed: Path, tmp_path: Path, live: list[tuple[LiveOptions, bool, bool]]) -> None:
    assert call("--launch") == 0
    prefs = tmp_path / "appdata/ro-research/ro_client/instances/agent/client.ini"
    plan = LaunchPlan(installed / CLIENT, installed / "plugins", "agent", prefs)
    assert live[0][0].launch == plan
    assert "--plugin-allow-active" not in plan.command(Path("f"))

    more = ("--launch", "--allow-active", "--no-prefs", "--instance", "弓手", "--", "--host", "127.0.0.1")
    assert call(*more) == 0
    other = LaunchPlan(installed / CLIENT, installed / "plugins", "弓手", None, True, ("--host", "127.0.0.1"))
    assert live[1][0].launch == other
    assert live[1][0].read_only


SETTINGS = """client: ../ro_client.exe
server: "10.0.0.5:7900"
game_args: ["--mute"]
account: { user: "u", password: "p" }
plans:
  弓手:
    character: { name: "小艾" }
    lock_map: { map: prt_fild08 }
    safety: { login_again: false }
"""


@pytest.fixture
def folder_of_a_player(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> Path:
    """ro-agent with its settings beside it, as it is installed."""
    folder = tmp_path / "ro-agent"
    program = folder / "program" / "ro-agent"
    program.mkdir(parents=True)
    (program / "plugin.json").touch()
    (tmp_path / CLIENT).touch()
    (folder / "設定.yaml").write_text(SETTINGS, encoding="utf-8")
    monkeypatch.setattr(app, "program_folder", lambda: program)
    for module in ("ro_agent.app", "ro_agent.starter"):
        monkeypatch.setattr(f"{module}.shipped", lambda name: Path(__file__).parents[3] / name)
    monkeypatch.setenv("RO_CLIENT_DATA_DIR", str(tmp_path / "data"))
    return folder


def words(live: LiveOptions) -> list[str]:
    """How the game is started, but for the window's name and its preferences."""
    assert live.launch is not None
    command = live.launch.command(Path("connect.json"))
    for name in ("--instance", "--prefs", "--plugin-policy"):
        at = command.index(name)
        del command[at : at + 2]
    return command


def test_launch_and_start_begin_the_game_alike(
    folder_of_a_player: Path, live: list[tuple[LiveOptions, bool, bool]]
) -> None:
    """--launch did not look at the server, the game_args and the login_again of 設定.yaml."""
    assert call("--start", "弓手", "--headless") == 0
    assert call("--launch", "--profile", "弓手", "--headless") == 0
    started, launched = (words(one[0]) for one in live)
    assert started == launched
    assert started[-6:] == ["--host", "10.0.0.5", "--port", "7900", "--mute", "--no-reconnect"]


def test_what_is_typed_for_the_game_comes_last(
    folder_of_a_player: Path, live: list[tuple[LiveOptions, bool, bool]]
) -> None:
    assert call("--launch", "--profile", "弓手", "--headless", "--", "--port", "7910") == 0
    assert words(live[0][0])[-3:] == ["--no-reconnect", "--port", "7910"]
    # Who names another folder of settings does not mean these.
    (folder_of_a_player / "other").mkdir()
    assert call("--launch", "--headless", "--config-dir", str(folder_of_a_player / "other")) == 0
    assert live[1][0].launch is not None and live[1][0].launch.extra == ()


def test_a_server_that_cannot_be_read_is_told(
    folder_of_a_player: Path, live: list[tuple[LiveOptions, bool, bool]], capsys: pytest.CaptureFixture[str]
) -> None:
    file = folder_of_a_player / "設定.yaml"
    file.write_text(SETTINGS.replace("10.0.0.5:7900", "my server"), encoding="utf-8")
    assert call("--launch", "--profile", "弓手", "--headless") == 2
    assert "my server" in capsys.readouterr().err and live == []


def test_only_the_command_line_may_ask_for_no_question(
    installed: Path, live: list[tuple[LiveOptions, bool, bool]], monkeypatch: pytest.MonkeyPatch
) -> None:
    monkeypatch.setenv("RO_AGENT_ALLOW_ACTIVE", "1")
    config = installed / "設定"
    (config / "control").mkdir(parents=True)
    (config / "control" / "config.yaml").write_text("mode: active\n", encoding="utf-8")
    assert call("--launch", "--config-dir", str(config)) == 0
    plan = live[0][0].launch
    assert plan is not None and not plan.allow_active


def test_launch_needs_an_installed_plugin(
    tmp_path: Path,
    capsys: pytest.CaptureFixture[str],
    monkeypatch: pytest.MonkeyPatch,
    live: list[tuple[LiveOptions, bool, bool]],
) -> None:
    monkeypatch.setattr(app, "program_folder", lambda: tmp_path / "a" / "ro-agent")
    assert call("--launch") == 2
    assert "--plugin-dir" in capsys.readouterr().err
    assert live == []


@pytest.mark.parametrize(
    ("typed", "chosen"), [("2", 1), ("", None), ("0", None), ("3", None), ("x", None), (None, None)]
)
def test_asks_which_window(typed: str | None, chosen: int | None, monkeypatch: pytest.MonkeyPatch) -> None:
    def answer(_: str) -> str:
        if typed is None:
            raise EOFError
        return typed

    monkeypatch.setattr("builtins.input", answer)
    found = [Instance(1, Path("a"), character="甲\x1b[2J"), Instance(2, Path("b"))]
    assert cli._ask(found) == (None if chosen is None else found[chosen])


@pytest.mark.parametrize(
    ("args", "words"),
    [
        (("--mock", "--validate"), "不能同時使用"),
        (("--profile", "x"), "沒有指定模式"),
        (("--validate", "--scenario", "x"), "--scenario 不能和 --validate"),
        (("--validate", "--record", "x"), "--record 不能和 --validate"),
        (("--mock", "--max-frames", "3"), "--headless"),
        (("--mock", "--no-prefs", "--record", "x"), "不寫檔案"),
        (("--mock", "--no-prefs", "--config-dir", "."), "只讀隨附範本"),
        (("--mock", "--config-dir", "no-such-folder"), "找不到設定資料夾"),
        (("--replay", "no-such-file"), "找不到重播檔"),
        (("--mock", "--headless", "--record", __file__), "不會覆寫"),
        (("--mock",), "沒有終端機"),
        (("--bogus",), "--bogus"),
        (("--mock", "--headless", "--max-frames", "0"), "--max-frames"),
        (("--mock", "--launch"), "不能同時使用"),
        (("--attach", "--connect", "x"), "不能同時使用"),
        (("--mock", "--character", "x"), "--character 不能和 --mock"),
        (("--connect", "x", "--instance", "x"), "--instance 不能和 --connect"),
        (("--attach", "--allow-active"), "--allow-active 不能和 --attach"),
        (("--attach", "--scenario", "x"), "--scenario 不能和 --attach"),
        (("--attach", "--execute"), "--execute 不能和 --attach"),
        (("--mock", "--record-live"), "--record-live 不能和 --mock"),
        (("--attach", "--no-prefs", "--record-live"), "不寫檔案"),
        (("--launch", "--allow-active", "--observe"), "不能同時使用"),
        (("--attach", "abc"), "一個 PID"),
        (("--mock", "abc"), "abc"),
    ],
)
def test_usage_errors(
    args: tuple[str, ...], words: str, capsys: pytest.CaptureFixture[str], made: list[app.Options]
) -> None:
    assert call(*args) == 2
    assert words in capsys.readouterr().err
    assert made == []


def test_headless_mock_passes_the_options_on(made: list[app.Options], capsys: pytest.CaptureFixture[str]) -> None:
    assert call("--mock", "--headless", "--scenario", "low-hp", "--profile", "p", "--observe", "--no-prefs") == 0
    assert made == [app.Options(scenario="low-hp", profile="p", observe=True, read_only=True)]
    out = capsys.readouterr().out
    assert "00:00:03.0  決策  保命先於攻擊" in out
    assert "模擬｜觀察中　方案 弓手練功" in out


def test_a_failing_run_and_a_failing_start(monkeypatch: pytest.MonkeyPatch, capsys: pytest.CaptureFixture[str]) -> None:
    fake = FakeController()

    def fail(_: FakeController) -> None:
        raise RuntimeError("壞\x1b[2J了")

    fake.on_step = fail
    monkeypatch.setattr(app, "make_mock", lambda _: app.Run(fake, ManualClock(), tuple))
    assert call("--mock", "--headless") == 3
    err = capsys.readouterr().err
    assert "執行中斷，已停止操作：壞了" in err and "\x1b" not in err
    assert fake.calls[-2:] == ["stop", "shutdown"]

    def broken(_: app.Options) -> app.Run:
        raise ValueError("格式版本不對")

    monkeypatch.setattr(app, "make_mock", broken)
    assert call("--mock", "--headless") == 3
    assert "格式版本不對" in capsys.readouterr().err


@pytest.mark.parametrize("there", [True, False])
@pytest.mark.parametrize(
    ("error", "code"),
    [
        (ConfigError([Problem("讀不懂", SourceRef("設定.yaml", 3, 1))]), 2),
        (app.Refused("這個方案不能用"), 2),
        (OSError("磁碟滿了"), 3),
    ],
)
def test_the_window_of_a_double_click_stays_after_an_error(
    error: Exception,
    code: int,
    there: bool,
    installed: Path,
    monkeypatch: pytest.MonkeyPatch,
    capsys: pytest.CaptureFixture[str],
) -> None:
    """The start menu may not even come: a mistake in 設定.yaml. Closed at once, the window would have told nothing."""

    def fail(*_: object, **__: object) -> int:
        raise error

    waited: list[str] = []
    monkeypatch.setattr("ro_agent.starter.start", fail)
    monkeypatch.setattr(cli, "has_terminal", lambda: there)
    monkeypatch.setattr("builtins.input", lambda prompt="": waited.append(prompt) or "")
    assert call("--start") == code
    assert str(error) in capsys.readouterr().err
    assert waited == (["\n按 Enter 關閉"] if there else [])


def test_leaving_the_menu_closes_the_window(installed: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr("ro_agent.starter.start", lambda *_, **__: 0)
    monkeypatch.setattr(cli, "has_terminal", lambda: True)
    monkeypatch.setattr("builtins.input", lambda prompt="": pytest.fail("nobody asked to stay"))
    assert call("--start") == 0


@pytest.mark.parametrize(("ok", "code"), [(True, 0), (False, 1)])
def test_headless_replay(
    ok: bool, code: int, tmp_path: Path, monkeypatch: pytest.MonkeyPatch, capsys: pytest.CaptureFixture[str]
) -> None:
    async def report(options: app.Options) -> app.Report:
        assert options.replay == tmp_path / "r.jsonl"
        return app.Report(ok, ("比較完成",))

    (tmp_path / "r.jsonl").touch()
    monkeypatch.setattr(app, "replay_report", report)
    assert call("--replay", str(tmp_path / "r.jsonl"), "--headless") == code
    assert "比較完成" in capsys.readouterr().out


class Loader:
    def __init__(self, result: LoadedProfile | ConfigError) -> None:
        self.result = result

    def load(self, name: str | None) -> LoadedProfile:
        if isinstance(self.result, ConfigError):
            raise self.result
        return self.result

    def names(self) -> tuple[str, ...]:
        return ()


def test_validate(monkeypatch: pytest.MonkeyPatch, capsys: pytest.CaptureFixture[str]) -> None:
    names = NameTable({("item", "怪東西"): Resolved("unsupported"), ("item", "白色藥水"): Resolved("resolved", 504)})
    used = [{"item": "怪東西", "hp_below": "30%"}, {"item": "白色藥水", "hp_below": "45%"}]
    settings = Settings.model_validate({"config": {"recovery_items": used}})
    good = LoadedProfile("p", settings, names, warnings=(Problem("少一個權限"),))
    monkeypatch.setattr(app, "make_loader", lambda _: Loader(good))
    assert call("--validate") == 0
    out = capsys.readouterr().out
    assert "設定正確：方案 p" in out and "少一個權限" in out
    assert "物品「怪東西」" in out and "物品「白色藥水」" not in out
    assert "{ hp_below: 45%, use: 白色藥水 }" in out, "what holds, as it would be written"

    bad = ConfigError([Problem("不可小於 0", SourceRef("control/config.yaml", 23, 5))])
    monkeypatch.setattr(app, "make_loader", lambda _: Loader(bad))
    assert call("--validate") == 1
    assert "control/config.yaml 第 23 行第 5 欄：不可小於 0" in capsys.readouterr().out


def test_validate_tells_how_far_it_is(monkeypatch: pytest.MonkeyPatch, capsys: pytest.CaptureFixture[str]) -> None:
    """Beside the result, which a program may read, and only where somebody waits for it."""
    assert call("--validate", "--no-prefs", "--profile", "新手練功") == 0
    quiet = capsys.readouterr()
    assert not quiet.err
    monkeypatch.setattr(cli, "has_terminal", lambda: True)
    assert call("--validate", "--no-prefs", "--profile", "新手練功") == 0
    told = capsys.readouterr()
    assert told.out == quiet.out and "檢查中" in told.err


def test_validate_finds_the_profiles_the_game_uses(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch, capsys: pytest.CaptureFixture[str]
) -> None:
    """A player's own profile is checked by its name alone, from the folder a connected game reads."""
    mine = tmp_path / "plugins" / "ro-agent" / "config" / "profiles" / "我的 方案"
    mine.mkdir(parents=True)
    (mine / "config.yaml").write_text("mode: observe\n", encoding="utf-8")
    monkeypatch.setenv("RO_CLIENT_DATA_DIR", str(tmp_path))
    assert call("--validate", "--profile", "我的 方案") == 0
    (mine / "config.yaml").write_text("mode: observe\nno_such: 1\n", encoding="utf-8")
    capsys.readouterr()
    assert call("--validate", "--profile", "我的 方案") == 1
    assert "第 2 行" in capsys.readouterr().out
    assert call("--validate", "--no-prefs", "--profile", "我的 方案") == 1
    assert "找不到方案" in capsys.readouterr().out


def test_with_a_terminal_the_screen_is_used(monkeypatch: pytest.MonkeyPatch, made: list[app.Options]) -> None:
    async def screen(run: app.Run, options: app.Options, write: app.Write) -> int:
        assert options.observe
        return 0

    monkeypatch.setattr(cli, "has_terminal", lambda: True)
    monkeypatch.setattr(app, "run_screen", screen)
    assert call("--mock", "--observe") == 0
    assert len(made) == 1


# --- the headless loop -------------------------------------------------------------------------


async def test_headless_ends_at_the_limit_and_shuts_down() -> None:
    fake = FakeController()
    lines: list[str] = []
    assert await app.run_headless(app.Run(fake, ManualClock(), tuple), 5, lines.append) == 0
    assert fake.steps == 5
    assert fake.asked()[0] == ("start", None)
    assert fake.calls[-1] == "shutdown" and fake.shutdowns == 1
    # The same log lines are not told again at each step.
    assert sum("保命先於攻擊" in row for row in lines) == 1


@pytest.mark.parametrize(("state", "code"), [(RunState.PAUSED, 0), (RunState.FAULTED, 3)])
async def test_headless_ends_when_nobody_could_go_on(state: RunState, code: int) -> None:
    fake = FakeController()

    def change(_: FakeController) -> None:
        if fake.steps == 2:
            fake.now = replace(fake.now, run_state=state, state_reason="玩家接管")

    fake.on_step = change
    lines: list[str] = []
    assert await app.run_headless(app.Run(fake, ManualClock(), tuple), 100, lines.append) == code
    assert fake.steps == 2
    assert any("玩家接管" in row for row in lines)


async def test_a_closed_pipe_stops_the_run() -> None:
    fake = FakeController()

    def write(_: str) -> None:
        raise BrokenPipeError

    with pytest.raises(app.RunFailed):
        await app.run_headless(app.Run(fake, ManualClock(), tuple), 100, write)
    assert fake.steps == 1 and fake.calls[-2:] == ["stop", "shutdown"]


def test_added_log_lines() -> None:
    def log(*numbers: int) -> Sequence[LogLine]:
        return tuple(LogLine(n, "事件", str(n)) for n in numbers)

    assert app.added(log(), log(1, 2)) == log(1, 2)
    assert app.added(log(1, 2, 3), log(2, 3, 4)) == log(4)
    assert app.added(log(1, 2), log(1, 2)) == ()
    assert app.added(log(1, 2), log(7, 8)) == log(7, 8)


# --- a process of its own ----------------------------------------------------------------------

SETUP = """
import sys
sys.path.insert(0, sys.argv.pop(1))
from ui_fakes import FakeController, full_view
from ro_agent import app, cli
from ro_agent.engine.clock import ManualClock
from ro_agent.engine.view import LogLine
fake = FakeController(full_view(log=(LogLine(0, "事件", "한국어 ✓ 波利"),)), frames=FRAMES)
app.make_mock = lambda options: app.Run(fake, ManualClock(), tuple)
try:
    cli.main(["--mock", "--headless", "--max-frames", "1000000000"])
finally:
    print("textual", "textual" in sys.modules, "last", fake.calls[-1])
"""


def child(frames: object) -> list[str]:
    return [sys.executable, "-c", SETUP.replace("FRAMES", str(frames)), str(HERE.parents[1] / "ui")]


@pytest.mark.parametrize("encoding", ["cp950", "utf-8"])
def test_headless_loads_no_screen_and_survives_a_cp950_pipe(encoding: str) -> None:
    done = subprocess.run(child(3), capture_output=True, timeout=60, env={**os.environ, "PYTHONIOENCODING": encoding})
    out = done.stdout.decode(encoding)
    assert done.returncode == 0, done.stderr.decode(encoding, "replace")
    assert "波利" in out
    assert "textual False last shutdown" in out


def test_ctrl_c_runs_the_shutdown() -> None:
    windows = sys.platform == "win32"
    process = subprocess.Popen(
        child(None),
        stdout=subprocess.PIPE,
        env={**os.environ, "PYTHONIOENCODING": "utf-8"},
        # A group of its own: the signal must not reach pytest. Windows can send such a group only Ctrl+Break.
        creationflags=subprocess.CREATE_NEW_PROCESS_GROUP if windows else 0,
    )
    try:
        assert process.stdout is not None
        assert "波利" in process.stdout.readline().decode()
        process.send_signal(signal.CTRL_BREAK_EVENT if windows else signal.SIGINT)
        out, _ = process.communicate(timeout=30)
    finally:
        process.kill()
    assert process.returncode == 130
    assert "last shutdown" in out.decode()


def test_python_dash_m() -> None:
    done = subprocess.run([sys.executable, "-m", "ro_agent", "--mock", "--launch"], capture_output=True, timeout=60)
    assert done.returncode == 2


# --- the screen from end to end ----------------------------------------------------------------


@pytest.mark.parametrize("fails", [False, True])
async def test_run_screen(fails: bool, monkeypatch: pytest.MonkeyPatch) -> None:
    from textual.app import App
    from textual.pilot import Pilot

    from ro_agent.ui.dashboard import AgentConsole

    async def leave(pilot: Pilot[None]) -> None:
        await pilot.press("q")

    fake = FakeController()

    def step(_: FakeController) -> None:
        if fails:
            raise RuntimeError("壞了")

    fake.on_step = step
    original = App.run_async
    monkeypatch.setattr(AgentConsole, "run_async", lambda self: original(self, headless=True, auto_pilot=leave))
    work = app.run_screen(app.Run(fake, ManualClock(), tuple), app.Options())
    if fails:
        with pytest.raises(app.RunFailed, match="壞了"):
            await work
    else:
        assert await work == 0
    assert fake.shutdowns == 1
    assert "stop" in fake.calls[: fake.calls.index("shutdown")]
