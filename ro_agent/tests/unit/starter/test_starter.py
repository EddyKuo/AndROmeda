from __future__ import annotations

import json
import os
import signal
import subprocess
import sys
import time
from collections import deque
from pathlib import Path

import pytest

from ro_agent import app, starter
from ro_agent.app import FAILED, OK, Refused
from ro_agent.config.credentials import FILE_NAME, Credentials, load_credentials, save_credentials
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.private_file import is_private, write_private
from ro_agent.config.profile import ConfigError
from ro_agent.launch import CLIENT
from ro_agent.live import AGAIN, LiveOptions
from ro_agent.starter import Claim, Starter, StartOptions, parse_server, split_words, window_name
from ro_agent.starter_help import RISKY, TROUBLES, advice_for, everything

# The code page belongs to the console: tests side by side would change it under each other.
OWN_CONSOLE = getattr(subprocess, "CREATE_NO_WINDOW", 0)
PROJECT = Path(__file__).parents[3]
PLANS = ("新手練功", "組隊補師", "瞬移找怪", "遠程獵人")


class Answers:
    """Types the given answers; remembers all that was shown, and which questions hid what was typed."""

    def __init__(self, *answers: str) -> None:
        self.answers = deque(answers)
        self.shown: list[str] = []
        self.hidden: list[str] = []

    def say(self, text: str = "") -> None:
        self.shown.append(text)

    def ask(self, prompt: str) -> str:
        self.shown.append(prompt)
        assert self.answers, f"not expected: {prompt}"
        return self.answers.popleft()

    def secret(self, prompt: str) -> str:
        self.hidden.append(prompt)
        return self.ask(prompt)

    @property
    def text(self) -> str:
        return "\n".join(self.shown)


class Place:
    """A game folder with the plugin in it, and the player's folder. Both have spaces and Chinese in their names."""

    def __init__(self, tmp_path: Path) -> None:
        self.game = tmp_path / "遊戲 資料夾"
        self.program = self.game / "plugins" / "ro-agent"
        self.program.mkdir(parents=True)
        (self.program / "plugin.json").touch()
        (self.game / CLIENT).touch()
        self.root = tmp_path / "我的 設定"
        self.config = self.root / "plugins" / "ro-agent" / "config"
        self.runs: list[LiveOptions] = []
        self.result = 0

    def run(self, live: LiveOptions) -> int:
        self.runs.append(live)
        return self.result

    def starter(self, talk: Answers, **options: object) -> Starter:
        return Starter(StartOptions(**options), talk, self.run, self.program)  # type: ignore[arg-type]

    def start(self, talk: Answers, *, terminal: bool = True, **options: object) -> int:
        asked = StartOptions(**options)  # type: ignore[arg-type]
        return starter.start(asked, self.run, self.program, terminal=terminal, talk=talk)

    def window(self, **about: object) -> Path:
        """What a client that runs writes about itself; this process stands in for it."""
        folder = self.root / "runtime" / "instances"
        folder.mkdir(parents=True, exist_ok=True)
        path = folder / f"{os.getpid()}.json"
        data = {"hostPid": os.getpid(), "server": "127.0.0.1:6900", "attached": False, **about}
        path.write_text(json.dumps(data), encoding="utf-8")
        return path


@pytest.fixture
def place(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> Place:
    for name in ("USER", "PASSWORD", "PIN", "SERVER"):
        monkeypatch.delenv(f"RO_AGENT_{name}", raising=False)
    made = Place(tmp_path)
    monkeypatch.setenv("RO_CLIENT_DATA_DIR", str(made.root))
    return made


# character, make it, job to become, server, account for this plan, user, password, PIN, which server
FIRST = ("小艾", "y", "", "", "1", "tester", "hunter2", "0012", "")


def ready(place: Place, plan: str = "新手練功") -> None:
    place.start(Answers(*FIRST), plan=plan)
    place.runs.clear()


# --- from nothing --------------------------------------------------------------------------------


def test_the_first_start_asks_for_what_is_missing_and_no_more(place: Place) -> None:
    talk = Answers(*FIRST)
    assert place.start(talk, plan="新手練功") == 0
    assert not talk.answers

    run = place.runs[0]
    assert (run.profile, run.character, run.config_dir, run.observe) == ("新手練功", "小艾", place.config, False)
    assert run.launch is not None
    assert run.launch.client == place.game / CLIENT and run.launch.instance == "新手練功"
    assert run.launch.extra == ("--host", "127.0.0.1", "--port", "6900")
    assert not run.launch.allow_active

    character = FileProfileLoader(PROJECT / "presets", place.config, _demo()).load("新手練功").settings.config.character
    assert (character.name, character.create_if_missing) == ("小艾", True)
    # What the client leaves unticked is named before the client asks.
    assert "「建立角色」" in talk.text and "「分配技能點數」" in talk.text

    again = Answers()
    assert place.start(again, plan="新手練功") == 0
    assert len(place.runs) == 2


def test_the_account_is_hidden_private_and_nowhere_else(place: Place) -> None:
    talk = Answers(*FIRST)
    place.start(talk, plan="新手練功")
    assert len(talk.hidden) == 2
    secrets = place.config / "profiles" / "新手練功" / FILE_NAME
    assert load_credentials(place.config, "新手練功") == Credentials("tester", "hunter2", "0012")
    assert is_private(secrets)
    launched = place.runs[0].launch
    assert launched is not None
    seen = talk.text + repr(place.runs) + " ".join(launched.command(Path("ipc.json")))
    seen += "".join(p.read_text(encoding="utf-8") for p in place.root.rglob("*") if _is_text(p) and p != secrets)
    assert "hunter2" not in seen and "0012" not in seen


def _is_text(path: Path) -> bool:
    return path.suffix in (".yaml", ".json", ".ini")


def _demo() -> object:
    from ro_agent.config.catalog import JsonCatalog

    return JsonCatalog.demo()


def test_an_account_in_the_environment_is_used_as_it_is(place: Place, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setenv("RO_AGENT_USER", "tester")
    monkeypatch.setenv("RO_AGENT_PASSWORD", "hunter2")
    assert place.start(Answers("小艾", "", "11", "", "10.0.0.5:7000"), plan="瞬移找怪") == 0
    assert not list(place.root.rglob(FILE_NAME))
    assert place.runs[0].launch is not None
    assert place.runs[0].launch.extra == ("--host", "10.0.0.5", "--port", "7000")


def test_the_player_may_log_in_by_hand(place: Place) -> None:
    assert place.start(Answers("小艾", "", "11", "", "", "3"), plan="瞬移找怪") == 0
    assert len(place.runs) == 1 and not list(place.root.rglob(FILE_NAME))


def test_only_watching_needs_no_account(place: Place) -> None:
    talk = Answers("小艾", "", "", "")
    assert place.start(talk, plan="遠程獵人", observe=True) == 0
    assert place.runs[0].observe and not talk.hidden


def test_a_healer_needs_a_leader(place: Place) -> None:
    talk = Answers("小補", "", "小獵", "6", "", "3")
    place.start(talk, plan="組隊補師")
    config = _load(place, "組隊補師")
    # Only jobs that help a party are offered; the sixth is the cardinal's. The leader says where to hunt.
    assert "樞機主教" in talk.text and "弓箭手" not in talk.text and "哪張地圖" not in talk.text
    assert config.lock_map.map is None and _own_text(place, "組隊補師").count("jobs/cardinal_party.yaml]") == 1
    assert config.party_follow.leader_name == "小獵" and config.character.name == "小補"
    with pytest.raises(starter.Cancelled):
        place.starter(Answers("小補", "", "")).direct("組隊補師")


def _own_text(place: Place, name: str) -> str:
    return (place.config / "profiles" / f"{name}.yaml").read_text(encoding="utf-8")


def test_the_job_and_the_map_are_asked_for(place: Place) -> None:
    talk = Answers("小騎", "", "10", "普隆德拉", "gef_fild00", "", "3")
    place.start(talk, plan="瞬移找怪")
    assert "10. 劍士 → 騎士" in talk.text and "地圖代號只有" in talk.text
    config, text = _load(place, "瞬移找怪"), _own_text(place, "瞬移找怪")
    assert "includes: [jobs/swordman_melee.yaml]" in text
    # The cells were the other map's; the lines after them are still there.
    assert (config.lock_map.map, config.lock_map.retreat_point) == ("gef_fild00", None)
    assert "waypoints" not in text and len(config.lock_map.waypoints) > 10, "they come from presets/maps.json"
    assert config.teleport_search.enabled and "[65, 350]" not in text and "# SP 用完" in text


@pytest.mark.parametrize("word", ["no", "null", "1e5", "1@tower"])
def test_a_map_is_written_as_text(place: Place, word: str) -> None:
    # A "1" is the answer to a menu that is not there; yaml reads the others as something else than text.
    talk = Answers("小獵", "", "1", word, "", "3")
    place.start(talk, plan="遠程獵人")
    assert "地圖代號只有" in talk.text and _load(place, "遠程獵人").lock_map.map == word


def test_another_map_without_flying_stays_near_the_way_in(place: Place) -> None:
    talk = Answers("小獵", "", "lasa_fild01", "", "3")
    place.start(talk, plan="遠程獵人")
    assert "走進地圖的地方附近" in talk.text and _load(place, "遠程獵人").lock_map.waypoints == []


def test_another_map_that_is_known_brings_its_town_and_its_way_round(place: Place) -> None:
    talk = Answers("小獵", "", "mjolnir_04", "", "3")
    place.start(talk, plan="遠程獵人")
    config = _load(place, "遠程獵人")
    assert "走遍新地圖" in talk.text and config.lock_map.waypoints
    assert config.town_service.save_map == "prontera" and "home: prontera " in _own_text(place, "遠程獵人")


def test_one_map_is_chosen_from_a_list(place: Place) -> None:
    talk = Answers("小艾", "", "2", "", "3")
    place.start(talk, plan="單張地圖")
    assert "2. 16–36 級　斐揚腐屍（pay_dun00）" in talk.text
    assert "\nroute: pay_dun00 " in _own_text(place, "單張地圖")


def test_the_map_of_the_template_keeps_its_way_round(place: Place) -> None:
    place.start(Answers("小艾", "", "11", "", "", "3"), plan="瞬移找怪")
    config = _load(place, "瞬移找怪")
    assert config.lock_map.map == "moc_fild01" and len(config.lock_map.waypoints) == 36


def test_the_novice_plan_asks_which_job_to_become(place: Place) -> None:
    ready(place)
    talk = Answers("新手二號", "小艾", "", "99", "1", "1")
    assert place.starter(talk)._create("新手練功") == "新手二號"
    change = _load(place, "新手二號").job_change
    assert [(entry.to, entry.then) for entry in change] == [("劍士", "新手練功")]
    assert "只會普攻" not in talk.text
    talk = Answers("新手三號", "小艾", "", "1", "")
    place.starter(talk)._create("新手練功")
    assert [(e.to, e.then) for e in _load(place, "新手三號").job_change] == [("劍士", "")]
    assert _load(place, "新手三號").server_features.tw_warper
    assert "只會普攻" in talk.text


def test_the_whole_way_is_chosen_by_its_beginning_and_its_end(place: Place) -> None:
    ready(place)
    talk = Answers(
        "一號",
        "小艾",
        "",
        "3",
        "1",
        "二號",
        "小艾",
        "",
        "9",
        "2",
        "三號",
        "小艾",
        "",
        "10",
        "1",
        "四號",
        "小艾",
        "",
        "",
    )
    one = place.starter(talk)
    for _ in range(4):
        one._create("全自動")
    assert "弓箭手 → 獵人 → 轉生 → 神射手 → 遊俠 → 風鷹狩獵者" in talk.text
    last = [[entry.to for entry in _load(place, name).job_change][-1:] for name in ("一號", "二號", "三號", "四號")]
    assert last == [["風鷹狩獵者"], ["槍手"], ["終極初學者"], []]
    assert _load(place, "一號").route == "自動" == _load(place, "一號").build


def _load(place: Place, name: str) -> object:
    return FileProfileLoader(PROJECT / "presets", place.config, _demo()).load(name).settings.config


@pytest.mark.parametrize("name", ['引"號', "反\\斜線", "# 井字", "yes", "0012", "a: b"])
def test_any_character_name_is_written_as_text(place: Place, name: str) -> None:
    place.start(Answers(name, "", "", "", "3"), plan="新手練功")
    assert _load(place, "新手練功").character.name == name


def test_it_records_only_when_asked(place: Place) -> None:
    ready(place)
    place.start(Answers(), plan="新手練功")
    place.start(Answers(), plan="新手練功", record=True)
    assert [run.record for run in place.runs] == [False, True]


# --- permission ----------------------------------------------------------------------------------


def test_nothing_but_the_player_leaves_out_the_question(place: Place) -> None:
    ready(place)
    # Whatever a file says, it is not taken from there.
    choices = place.root / "plugins/ro-agent/state/start.json"
    kept = json.loads(choices.read_text(encoding="utf-8"))
    choices.write_text(json.dumps(kept | {"allow_active": True}), encoding="utf-8")
    place.start(Answers(), plan="新手練功")
    place.start(Answers(), plan="新手練功", allow_active=True)
    # The menu: play, the plan, "ask me in the game" and then "do not ask".
    place.start(Answers("1", "1", "1", "", "1", "1", "2", "", "0"))
    assert [run.launch.allow_active for run in place.runs if run.launch] == [False, True, False, True]
    place.start(Answers("5", "1", "1", "", "", "0"))
    assert set(json.loads(choices.read_text(encoding="utf-8"))) == {"server", "allow_active"}


# --- the game crashes ---------------------------------------------------------------------------


def test_a_game_that_crashes_is_started_again_for_as_long_as_it_takes(
    place: Place, monkeypatch: pytest.MonkeyPatch
) -> None:
    ready(place)
    pauses: list[float] = []
    clock = [0.0]
    monkeypatch.setattr(starter.time, "sleep", pauses.append)
    monkeypatch.setattr(starter.time, "monotonic", lambda: clock[0])
    ends: list[int | Refused] = [AGAIN, AGAIN, Refused("遊戲沒有開放外掛連線"), *[AGAIN] * 4, OK]

    def run(live: LiveOptions) -> int:
        place.runs.append(live)
        # The run before the last crash was a long one.
        clock[0] += 3600 if len(ends) == 2 else 20
        end = ends.pop(0)
        if isinstance(end, Refused):
            raise end
        return end

    talk = Answers()
    assert starter.start(StartOptions("新手練功"), run, place.program, terminal=False, talk=talk) == OK
    assert pauses == [15, 30, 60, 120, 300, 300, 15]
    assert len(place.runs) == 8 and len({id(live) for live in place.runs}) == 1


def test_the_first_start_that_fails_is_told_at_once(place: Place) -> None:
    ready(place)

    def run(live: LiveOptions) -> int:
        raise Refused("找不到遊戲")

    with pytest.raises(Refused):
        starter.start(StartOptions("新手練功"), run, place.program, terminal=False, talk=Answers())


def test_no_login_again_when_the_settings_say_so(place: Place) -> None:
    ready(place)
    place.start(Answers(), plan="新手練功")
    assert place.runs[-1].launch is not None and "--no-reconnect" not in place.runs[-1].launch.extra
    file = place.config / "profiles" / "新手練功.yaml"
    text = file.read_text(encoding="utf-8")
    assert "\nsafety:\n" in text
    file.write_text(text.replace("\nsafety:\n", "\nsafety:\n  login_again: false\n"), encoding="utf-8")
    place.result = AGAIN
    assert place.start(Answers(), plan="新手練功") == FAILED
    assert place.runs[-1].launch is not None and "--no-reconnect" in place.runs[-1].launch.extra


# --- the same character twice --------------------------------------------------------------------


def test_a_second_start_is_refused_while_the_first_runs(place: Place) -> None:
    ready(place)
    refused: list[str] = []

    def run(live: LiveOptions) -> int:
        with pytest.raises(Refused) as caught:
            place.start(Answers(), plan="新手練功")
        refused.append(str(caught.value))
        # Another plan with the same character is no way round it.
        with pytest.raises(Refused) as caught:
            place.start(Answers("", "3"), plan="第二個")
        refused.append(str(caught.value))
        return 0

    folder = place.config / "profiles"
    text = (folder / "新手練功.yaml").read_text(encoding="utf-8")
    (folder / "第二個.yaml").write_text(text, encoding="utf-8")
    starter.start(StartOptions("新手練功"), run, place.program, terminal=True, talk=Answers())
    assert ["方案「新手練功」" in refused[0], "角色「小艾」" in refused[1]] == [True, True]
    assert place.start(Answers(), plan="新手練功") == 0


def test_a_killed_run_leaves_no_claim_behind(tmp_path: Path) -> None:
    code = f"""
import os, sys, time
from pathlib import Path
from ro_agent.starter import Claim
claim = Claim(Path({str(tmp_path)!r}), "plan:x")
print(os.getpid() if claim.take() else 0, flush=True)
time.sleep(60)
"""
    other = subprocess.Popen([sys.executable, "-c", code], stdout=subprocess.PIPE)
    try:
        assert other.stdout is not None
        # Its own word for who it is: the python of a virtual environment only starts the real one.
        pid = int(other.stdout.readline())
        assert pid and not Claim(tmp_path, "plan:x").take()
        assert Claim(tmp_path, "plan:y").take()
        os.kill(pid, signal.SIGTERM)
    finally:
        other.kill()
        other.wait()
    again = Claim(tmp_path, "plan:x")
    for _ in range(100):
        if again.take():
            return
        time.sleep(0.05)
    raise AssertionError("still claimed")


def test_a_window_that_was_left_open_is_used_again(place: Place, tmp_path: Path) -> None:
    ready(place)
    file = tmp_path / "x.connect"
    place.window(instanceTag="新手練功", characterName="小艾", connectFile=str(file))
    talk = Answers()
    assert place.start(talk, plan="新手練功") == 0
    run = place.runs[0]
    assert run.launch is None and run.attach and run.pid == os.getpid() and run.profile == "新手練功"
    assert "不另外開新的" in talk.text


@pytest.mark.parametrize("about", [{}, {"attached": True}, {"ownPlugins": ["ro-agent"]}])
def test_a_window_that_lets_nobody_in_yet_is_joined_all_the_same(place: Place, about: dict[str, object]) -> None:
    """The run waits for it (connect.wait_until_free): no question, no second game, no "cannot connect"."""
    ready(place)
    place.window(instanceTag="別的", characterName="小艾", **about)
    assert place.start(Answers(), plan="新手練功") == 0
    run = place.runs[0]
    assert run.attach and run.pid == os.getpid() and run.launch is None


def test_the_same_name_on_another_server_is_somebody_else(place: Place) -> None:
    ready(place)
    place.window(instanceTag="別的", characterName="小艾", server="10.0.0.1:6900", attached=True)
    assert place.start(Answers(), plan="新手練功") == 0
    assert place.runs[0].launch is not None


# --- things that are missing or wrong --------------------------------------------------------------


def test_no_game(place: Place, tmp_path: Path) -> None:
    ready(place)
    (place.game / CLIENT).unlink()
    other = tmp_path / "別的 地方" / CLIENT
    other.parent.mkdir()
    other.touch()
    talk = Answers(str(tmp_path / "沒有"), f'"{other}"')
    assert place.start(talk, plan="新手練功") == 0
    assert "找不到遊戲程式" in talk.text
    assert place.runs[0].launch is not None and place.runs[0].launch.client == other
    # Told once.
    assert place.start(Answers(), plan="新手練功") == 0
    other.unlink()
    with pytest.raises(starter.Cancelled):
        place.starter(Answers("")).direct("新手練功")


def test_no_such_plan(place: Place) -> None:
    with pytest.raises(ConfigError, match="找不到方案「打王」") as caught:
        place.start(Answers(), plan="打王")
    assert "新手練功" in str(caught.value) and advice_for(str(caught.value))
    assert not place.runs


def test_a_mistake_in_a_plan_is_found_before_the_game_opens(place: Place) -> None:
    ready(place)
    path = place.config / "profiles/新手練功.yaml"
    path.write_text(path.read_text(encoding="utf-8") + "sit_auto: { enable: true }\n", encoding="utf-8")
    with pytest.raises(ConfigError, match=r"profiles/新手練功\.yaml 第 \d+ 行"):
        place.start(Answers(), plan="新手練功")
    assert not place.runs


def test_a_plugin_that_was_moved_away(place: Place) -> None:
    ready(place)
    (place.program / "plugin.json").unlink()
    with pytest.raises(Refused, match=r"plugin\.json"):
        place.start(Answers(), plan="新手練功")


def test_without_a_terminal(place: Place) -> None:
    with pytest.raises(Refused, match="加上方案名稱"):
        starter.start(StartOptions(), place.run, place.program, terminal=False)
    with pytest.raises(Refused, match="沒有終端機"):
        starter.start(StartOptions("新手練功"), place.run, place.program, terminal=False)
    ready(place)
    assert starter.start(StartOptions("新手練功"), place.run, place.program, terminal=False) == 0


def test_broken_choices_are_asked_for_again(place: Place) -> None:
    ready(place)
    (place.root / "plugins/ro-agent/state/start.json").write_text("[", encoding="utf-8")
    assert place.start(Answers("10.0.0.1"), plan="新手練功") == 0
    assert place.runs[0].launch is not None and "10.0.0.1" in place.runs[0].launch.extra


# --- the menu --------------------------------------------------------------------------------------


def test_the_menu_shows_the_plans_and_comes_back_after_a_problem(place: Place) -> None:
    ready(place)
    path = place.config / "profiles/新手練功.yaml"
    path.write_text("mode: fast\n", encoding="utf-8")
    talk = Answers("x", "9", "4", "1", "", "4", "0", "7", "0")
    assert place.start(talk) == 0
    assert "設定有誤" in talk.text and "→ " in talk.text and "請輸入 0 到 7" in talk.text
    assert "回到登入畫面時" in talk.text


def test_a_second_plan_from_the_same_template(place: Place) -> None:
    ready(place)
    # Play, "new" 新手練功 (after the one we have), a name that is taken, one that cannot be, a good one.
    rows = ("1", "5", "新手練功", "a/b", "小號 1", "小艾二", "", "", "0", "0")
    talk = Answers(*rows)
    assert place.start(talk) == 0
    assert _load(place, "小號 1").character.name == "小艾二"
    assert "已經有「新手練功」" in talk.text and "名稱不能有" in talk.text
    assert not list((place.config / "profiles").glob(".new-*"))


def test_settings_for_one_plan_and_for_all(place: Place) -> None:
    ready(place)
    talk = Answers(
        *("5", "1", "1", "bad host", "x:99999", "10.0.0.1:7000", ""),
        *("5", "2", "1", "10.0.0.2", ""),
        *("5", "2", "4", '--mute "D:\\我的 遊戲\\data.grf"', ""),
        *("5", "1", "4", "--password x", "", "", ""),
        "0",
    )
    assert place.start(talk) == 0
    assert "--password 不能寫在命令列" in talk.text
    place.start(Answers(), plan="新手練功")
    assert place.runs[0].launch is not None
    assert place.runs[0].launch.extra == (
        *("--host", "10.0.0.2", "--port", "6900", "--mute"),
        "D:\\我的 遊戲\\data.grf",
    )
    place.start(Answers("小艾二", "", "11", "", "3"), plan="瞬移找怪")
    assert place.runs[1].launch is not None and "10.0.0.1" in place.runs[1].launch.extra


def test_the_menu_shows_where_an_account_is_and_not_what(place: Place) -> None:
    ready(place)
    talk = Answers("4", "1", "", "5", "2", "2", "other", "hunter3", "", "", "", "0")
    assert place.start(talk) == 0
    assert FILE_NAME in talk.text
    assert not [word for word in ("tester", "hunter", "0012") if word in talk.text]
    assert load_credentials(place.config, "新手練功") == Credentials("other", "hunter3")


def test_connect_from_the_menu(place: Place, tmp_path: Path) -> None:
    ready(place)
    talk = Answers("2", "", "0")
    place.start(talk)
    assert "找不到開著的遊戲" in talk.text and not place.runs
    place.window(characterName="小艾", connectFile=str(tmp_path / "x"))
    place.start(Answers("2", "1", "1", "", "0"))
    assert place.runs[0].attach and place.runs[0].profile == "新手練功"


# --- parts ----------------------------------------------------------------------------------------


def test_words_and_names() -> None:
    assert parse_server("127.0.0.1") == ("127.0.0.1", 6900) and parse_server(" ro.example:1 ") == ("ro.example", 1)
    for wrong in ("", ":", "a:b", "a:0", "a b", "--host", "a:1:2"):
        with pytest.raises(ValueError):
            parse_server(wrong)
    assert split_words(r'--mute "C:\a b\c" D:\x') == ["--mute", r"C:\a b\c", r"D:\x"]
    from ro_agent.launch import check_instance

    for plan in ("新手練功", "弓手（1）", ".x", "a" * 60, "（）", "小號 1"):
        assert check_instance(window_name(plan))


def test_the_help_covers_the_messages_it_is_looked_up_for() -> None:
    assert all(what in everything() for what, _, _ in TROUBLES)
    source = "".join(
        p.read_text(encoding="utf-8") for p in (PROJECT / "src/ro_agent").rglob("*.py") if "help" not in p.name
    )
    for _, words, _ in TROUBLES:
        for word in words:
            assert word in source or word in ("找不到 ro_client", "密碼被拒絕"), word


def test_the_risky_permissions_are_those_of_the_client() -> None:
    text = (PROJECT.parent / "ro_client/src/plugins/plugin_permissions.cpp").read_text(encoding="utf-8")
    for name, label in RISKY.items():
        assert f'{{"{name}", "{label}"}}' in text


# --- private files -----------------------------------------------------------------------------------


def test_a_private_file_is_private_in_an_open_folder(tmp_path: Path) -> None:
    path = tmp_path / "資料 夾" / "a.yaml"
    write_private(path, "一\n")
    write_private(path, "二\n")
    assert path.read_text(encoding="utf-8") == "二\n" and is_private(path)
    assert [p.name for p in path.parent.iterdir()] == ["a.yaml"]


@pytest.mark.skipif(sys.platform != "win32", reason="access lists")
def test_a_file_for_everybody_is_told(place: Place) -> None:
    ready(place)
    path = place.config / "profiles/新手練功" / FILE_NAME
    # S-1-1-0: everybody.
    subprocess.run(["icacls", str(path), "/grant", "*S-1-1-0:R"], check=True, capture_output=True)
    assert not is_private(path)
    talk = Answers()
    place.start(talk, plan="新手練功")
    assert "其他使用者也讀得到" in talk.text
    save_credentials(path, Credentials("tester", "hunter2"))
    assert is_private(path)


def test_what_is_saved_is_read_back(tmp_path: Path) -> None:
    for value in ('a"b\\c', "# x", "0012", "中 文", "a: b", "\t"):
        save_credentials(tmp_path / FILE_NAME, Credentials(value, value, None, "1"))
        assert load_credentials(tmp_path, None, {}) == Credentials(value, value, None, "1")


@pytest.mark.skipif(sys.platform != "win32", reason="cmd.exe")
def test_the_starter_alone_in_a_folder_says_so(tmp_path: Path) -> None:
    lost = tmp_path / "桌面 上"
    lost.mkdir()
    # With the ends of line that build.py gives it.
    text = (PROJECT / "packaging/start-agent.cmd").read_text(encoding="utf-8")
    (lost / "start-agent.cmd").write_text(text, encoding="utf-8", newline="\r\n")
    # The way of a computer that is set to Chinese (Taiwan).
    command = f'cmd.exe /d /c "chcp 950 >nul & "{lost / "start-agent.cmd"}""'
    done = subprocess.run(
        command, stdin=subprocess.DEVNULL, capture_output=True, check=False, creationflags=OWN_CONSOLE
    )
    told = done.stdout.decode("utf-8")
    assert done.returncode == 3 and not done.stderr.strip()
    assert "找不到 ro_agent.exe。" in told and "想放桌面請建立捷徑。" in told and "解壓縮" not in told


@pytest.mark.skipif(sys.platform != "win32", reason="cmd.exe")
@pytest.mark.parametrize(
    ("code", "told"),
    [(0, ""), (2, ""), (3, ""), (130, ""), (1, "被強制關閉了"), (15, "被強制關閉了"), (-1073741515, "重新解壓縮")],
)
def test_a_program_that_could_not_tell_leaves_the_window_open(tmp_path: Path, code: int, told: str) -> None:
    text = (PROJECT / "packaging/start-agent.cmd").read_text(encoding="utf-8")
    # In place of the program: one that ends with that code.
    text = text.replace('"%~dp0ro_agent.exe" --start %*', f"cmd /d /c exit {code}")
    (tmp_path / "start-agent.cmd").write_text(text, encoding="utf-8", newline="\r\n")
    (tmp_path / "ro_agent.exe").touch()
    command = f'cmd.exe /d /c "chcp 950 >nul & "{tmp_path / "start-agent.cmd"}""'
    done = subprocess.run(
        command, stdin=subprocess.DEVNULL, capture_output=True, check=False, creationflags=OWN_CONSOLE
    )
    # Only the four codes the program chooses itself end without a pause.
    shown = done.stdout.decode("utf-8")
    assert (f"ro_agent.exe: {code}" in shown) == bool(told) and told in shown
    assert ("被強制關閉了" in shown) == (code in (1, 15))
    assert ("按任意鍵關閉" in shown) == bool(told) and "Press any key" not in shown


def test_the_starter_is_shipped() -> None:
    raw = (PROJECT / "packaging/start-agent.cmd").read_bytes()
    text = raw.decode("utf-8")
    # cmd.exe breaks other lines apart where its read buffer ends, and runs the second half as a command.
    assert all(row.isascii() for row in text.splitlines() if not row.startswith("::"))
    # It never decides for the player: the option may only be named in the notes.
    assert all(row.startswith("rem") for row in text.splitlines() if "allow" in row)
    assert app.shipped("presets") == PROJECT / "presets"
