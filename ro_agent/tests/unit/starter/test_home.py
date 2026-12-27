"""ro-agent as one folder: all that is the player's lies in it, and it can be moved."""

from __future__ import annotations

import json
import os
import shutil
from collections.abc import Iterator
from pathlib import Path

import pytest
from test_starter import FIRST, PROJECT, Answers

from ro_agent import connect, home, policy, starter
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.credentials import Credentials, load_credentials
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.private_file import is_private
from ro_agent.config.profile import ConfigError
from ro_agent.home import Home, SettingsFile, home_of
from ro_agent.launch import CLIENT, prepare_prefs
from ro_agent.live import LiveOptions
from ro_agent.rules.permissions import LABELS
from ro_agent.starter import StartOptions
from ro_agent.starter_help import ACCOUNT, CONFIRM, MENU, SETTING


class Computer:
    """A game with ro-agent's folder in it, and the folder where Windows keeps the user's settings."""

    def __init__(self, root: Path, data: Path) -> None:
        self.game = root / "遊戲 資料夾"
        self.home = Home(self.game / "ro-agent")
        self.program = self.home.plugins / "ro-agent"
        self.program.mkdir(parents=True)
        (self.program / "plugin.json").touch()
        (self.game / CLIENT).touch()
        self.data = data
        self.runs: list[LiveOptions] = []

    def start(self, *answers: str, **options: object) -> Answers:
        os.environ.pop(connect.DATA_DIR, None)
        here = home_of(self.program)
        assert here is not None
        home.settle(here)
        talk = Answers(*answers)
        asked = StartOptions(home=here, **options)  # type: ignore[arg-type]

        def run(live: LiveOptions) -> int:
            self.runs.append(live)
            return 0

        assert starter.start(asked, run, self.program, terminal=True, talk=talk) == 0
        assert not talk.answers
        return talk


@pytest.fixture
def computer(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> Iterator[Computer]:
    for name in ("USER", "PASSWORD", "PIN", "SERVER"):
        monkeypatch.delenv(f"RO_AGENT_{name}", raising=False)
    data = tmp_path / "AppData"
    (data / "ro-research" / "ro_client").mkdir(parents=True)
    (data / "ro-research" / "ro_client" / "preferences.ini").write_text("Audio.BGM.play=false\n", encoding="utf-8")
    monkeypatch.setenv("APPDATA", str(data))
    # So that whatever the start sets is taken back.
    monkeypatch.setenv(connect.DATA_DIR, "")
    yield Computer(tmp_path, data)


def files(folder: Path) -> dict[str, bytes]:
    return {p.relative_to(folder).as_posix(): p.read_bytes() for p in folder.rglob("*") if p.is_file()}


def test_a_first_start_leaves_everything_in_the_one_folder(computer: Computer) -> None:
    before = files(computer.data)
    computer.start(*FIRST, plan="新手練功")
    assert files(computer.data) == before
    here = computer.home
    # One file has all of it, and nobody else on this computer can read that file.
    assert '"小艾"' in here.settings.read_text(encoding="utf-8")
    assert not here.plans.exists() and not here.accounts.exists()
    assert is_private(here.settings)
    assert load_credentials(None, "新手練功", {}, book_file=here.settings) == Credentials("tester", "hunter2", "0012")
    assert SettingsFile(here).get("server") == "127.0.0.1:6900"
    run = computer.runs[0]
    assert run.home == here and run.config_dir is None and run.launch is not None
    assert run.launch.client == computer.game / CLIENT and run.launch.plugin_dir == here.plugins
    assert run.launch.work is not None and run.launch.work.is_relative_to(here.records)
    assert run.launch.prefs is not None and run.launch.prefs.is_relative_to(here.records)
    # Permissions and limits go to the game in a file, and nothing is asked there.
    assert run.launch.policy is not None and run.launch.policy.parent == run.launch.prefs.parent
    told = json.loads(run.launch.policy.read_text(encoding="utf-8"))
    assert told["allowActive"] is True and told["source"] == "設定.yaml" and set(told["permissions"]) == set(LABELS)
    assert told["limits"] == {"maxPerPurchase": None, "maxTotal": None, "minZenyLeft": 0}
    assert "hunter2" not in run.launch.policy.read_text(encoding="utf-8")
    # What the client is given to write into, beginning with the player's own keys and sound.
    assert Path(os.environ[connect.DATA_DIR]) == here.records == connect.settings_root()
    assert run.launch.prefs.read_text(encoding="utf-8") == "Audio.BGM.play=false\n"


def test_nothing_ties_it_to_the_place(computer: Computer, tmp_path: Path) -> None:
    computer.start(*FIRST, plan="新手練功")
    for name, data in files(computer.home.folder).items():
        assert str(tmp_path).encode() not in data and tmp_path.as_uri().encode() not in data, name
    away = tmp_path / "朋友的 電腦"
    shutil.move(computer.game, away / "RO")
    there = Computer.__new__(Computer)
    there.data, there.runs = computer.data, []
    there.game, there.home = away / "RO", Home(away / "RO" / "ro-agent")
    there.program = there.home.plugins / "ro-agent"
    there.start(plan="新手練功")
    run = there.runs[0]
    assert run.launch is not None and run.launch.client == away / "RO" / CLIENT
    assert run.launch.extra == ("--host", "127.0.0.1", "--port", "6900")


def test_the_game_may_be_somewhere_else(computer: Computer, tmp_path: Path) -> None:
    (elsewhere := tmp_path / "別處" / "很深" / "RO").mkdir(parents=True)
    (elsewhere / CLIENT).touch()
    (computer.game / CLIENT).unlink()
    # The question for the way comes last, after all that a first start asks.
    talk = computer.start(*FIRST, str(elsewhere), plan="新手練功")
    assert "找不到遊戲程式" in talk.text
    assert computer.runs[0].launch is not None and computer.runs[0].launch.client == elsewhere / CLIENT
    computer.start(plan="新手練功")
    assert computer.runs[1].launch is not None and computer.runs[1].launch.client == elsewhere / CLIENT


def test_the_menu_changes_a_line_and_leaves_the_comments(computer: Computer) -> None:
    here = computer.home
    home.prepare(here, PROJECT / "presets", renew=True)
    here.settings.write_text(
        "# 我的註解\nclient: ../ro_client.exe  # 遊戲\nserver: 127.0.0.1:7900\n", encoding="utf-8-sig"
    )
    settings = SettingsFile(here)
    settings.put("server", "127.0.0.1:6900", "弓手")
    settings.put("game_args", ["--mute"])
    text = here.settings.read_text(encoding="utf-8")
    assert "# 我的註解\n" in text and "# 遊戲" in text
    again = SettingsFile(here)
    assert again.get("server") == "127.0.0.1:7900" and again.get("server", "弓手") == "127.0.0.1:6900"
    assert again.get("game_args", "弓手") == ["--mute"]
    assert again.client() == computer.game / "ro_client.exe"
    assert list(here.folder.glob(".*")) == []


@pytest.mark.parametrize(
    ("text", "line"),
    [
        ("server: 7900\n", 1),
        ("client: [a]\n", 1),
        ("# x\nclient: a\ngame_args: --mute\n", 3),
        ("a: 1\nb: [\n", 3),
        ("- a\n", 1),
        ("plans: { 弓手: 1 }\n", 1),
    ],
)
def test_a_mistake_in_the_settings_is_told_with_its_line(computer: Computer, text: str, line: int) -> None:
    computer.home.settings.write_text(text, encoding="utf-8")
    with pytest.raises(ConfigError, match=rf"設定\.yaml 第 {line} 行"):
        SettingsFile(computer.home)


def test_a_way_is_relative_only_for_a_game_nearby(computer: Computer, tmp_path: Path) -> None:
    settings = SettingsFile(computer.home)
    assert settings.way_to(computer.game / CLIENT) == os.path.join("..", CLIENT)
    far = Path(computer.home.folder.anchor) / "遊戲" / CLIENT
    assert settings.way_to(far) == str(far)


def test_an_account_for_all_plans(computer: Computer) -> None:
    here = computer.home
    here.accounts.mkdir()
    (here.accounts / "共用.yaml").write_text('user: "a"\npassword: "b"\n', encoding="utf-8")
    (here.accounts / "弓手.yaml").write_text('user: "c"\npassword: "d"\n', encoding="utf-8")
    assert load_credentials(None, "獵人", {}, accounts=here.accounts).user == "a"
    assert load_credentials(None, "弓手", {}, accounts=here.accounts).user == "c"
    (here.accounts / "弓手.yaml").write_text("user: [\n", encoding="utf-8")
    with pytest.raises(ConfigError, match=r"帳號/弓手\.yaml"):
        load_credentials(None, "弓手", {}, accounts=here.accounts)


def test_a_folder_chosen_in_the_environment_stays(computer: Computer, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setenv(connect.DATA_DIR, str(computer.game / "x"))
    home.settle(computer.home)
    assert connect.settings_root() == computer.game / "x" and not computer.home.records.exists()


def test_only_a_program_that_lies_so_has_a_home(tmp_path: Path) -> None:
    assert home_of(tmp_path / "ro-agent" / "program" / "ro-agent") == Home(tmp_path / "ro-agent")
    assert home_of(tmp_path / "plugins" / "ro-agent") is None and home_of(PROJECT) is None


def test_enter_keeps_the_server_that_is_set(computer: Computer) -> None:
    home.prepare(computer.home, PROJECT / "presets", renew=True)
    SettingsFile(computer.home).put("server", "127.0.0.1:7900")
    computer.start("5", "1", "1", "", "0", "0")
    assert SettingsFile(computer.home).get("server") == "127.0.0.1:7900"


def test_every_choice_tells_what_it_does(computer: Computer) -> None:
    home.prepare(computer.home, PROJECT / "presets", renew=True)
    computer.home.plans.mkdir()
    (computer.home.plans / "甲.yaml").write_text(
        "# yaml-language-server: $schema=x\n# =====\n# 甲：打波利的方案\n# =====\nmode: active\n", encoding="utf-8"
    )
    (computer.home.plans / "乙.yaml").write_text("mode: active\n", encoding="utf-8")
    text = computer.start("1", "0", "5", "1", "0", "0").text
    for words in (*MENU, *SETTING, "全部方案共用"):
        assert all(row in text for row in words.splitlines())
    assert "打波利的方案" in text and "language-server" not in text
    for rows in (MENU, ACCOUNT, CONFIRM):
        assert all(len(row.splitlines()) == 2 for row in rows)


def test_plans_of_the_folder_are_found(computer: Computer) -> None:
    home.prepare(computer.home, PROJECT / "presets", renew=True)
    computer.home.plans.mkdir()
    (computer.home.plans / "甲.yaml").write_text("mode: active\n", encoding="utf-8")
    loader = FileProfileLoader(PROJECT / "presets", None, JsonCatalog.demo(), computer.home.plans)
    assert loader.own_names() == ("甲",)
    assert prepare_prefs(computer.home.records, "甲").parent.is_dir()


def test_a_double_click_begins_with_the_plan_that_is_written_there(computer: Computer) -> None:
    computer.start(*FIRST, plan="新手練功")
    settings = SettingsFile(computer.home)
    settings.put("start", "新手練功")
    talk = computer.start("", "0")
    assert "直接開始" in talk.text and len(computer.runs) == 2 and computer.runs[1].profile == "新手練功"


def test_what_a_plan_may_do_and_spend(computer: Computer) -> None:
    computer.start(*FIRST, plan="新手練功")
    settings = SettingsFile(computer.home)
    settings.put("deny", ["分配素質點數"])
    settings.put("ask_in_game", True, "新手練功")
    text = settings.path.read_text(encoding="utf-8").replace("max_total: 0", "max_total: 5000")
    settings.path.write_text(text, encoding="utf-8")
    computer.start(plan="新手練功")
    launched = computer.runs[1].launch
    assert launched is not None and launched.policy is not None
    told = json.loads(launched.policy.read_text(encoding="utf-8"))
    assert told["allowActive"] is False and told["limits"]["maxTotal"] == 5000
    assert set(LABELS) - set(told["permissions"]) == {"act.allocate.stat"}


@pytest.mark.parametrize("word", ["撿東西", "讀取技能"])
def test_what_cannot_be_denied(computer: Computer, word: str) -> None:
    computer.start(*FIRST, plan="新手練功")
    SettingsFile(computer.home).put("deny", [word])
    keys, at = policy.read_keys(computer.home.settings, None)
    with pytest.raises(ConfigError, match=rf"設定\.yaml 第 \d+ 行.*{word}"):
        policy.allowed(keys, at)


def test_a_reload_tells_the_game_what_is_allowed_now(computer: Computer, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(policy, "SEEN_SEC", 0.0)
    computer.start(*FIRST, plan="新手練功")
    launched, here = computer.runs[0].launch, computer.home
    assert launched is not None and launched.policy is not None
    files = FileProfileLoader(PROJECT / "presets", None, JsonCatalog.demo(), here.plans, here.settings)
    loader = policy.TellingLoader(files, launched.policy, here.settings)
    text = here.settings.read_text(encoding="utf-8").replace("max_per_purchase: 0", "max_per_purchase: 77")
    here.settings.write_text(text, encoding="utf-8")
    assert loader.load("新手練功").name == "新手練功"
    assert json.loads(launched.policy.read_text(encoding="utf-8"))["limits"]["maxPerPurchase"] == 77
    # A game that somebody else has started has no such file, and gets none.
    other = launched.policy.with_name("other.json")
    policy.TellingLoader(files, other, here.settings).load("新手練功")
    assert not other.exists()
