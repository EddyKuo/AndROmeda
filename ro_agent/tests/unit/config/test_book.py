"""設定.yaml: everything in one file, in chapters."""

from __future__ import annotations

from pathlib import Path

import pytest
from settings_folders import PRESETS

from ro_agent import home
from ro_agent.config import book, book_edit
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.credentials import load_credentials
from ro_agent.config.loader import DEFAULT_NAME, FileProfileLoader
from ro_agent.config.profile import ConfigError, LoadedProfile

ALL = """# 我的設定
start: 弓手
server: "127.0.0.1:7900"
account: { user: "tester", password: "hunter2" }

mode: active
includes: [jobs/bow_ranged.yaml]
goal: { max_minutes: 0, max_zeny_spent: 0 }
character: { name: "小艾" }
monsters:
  ignore_list: [瘋兔]

plans:
  弓手:   # 第一段
    goal: { base_level: 25, then: 弓手2 }
    monsters:
      ignore_list: [波利]

  弓手2:
    server: "10.0.0.5:7000"
    goal: { max_zeny_spent: 900 }
    account: { user: "other", password: "s3cret" }
"""


class Desk:
    def __init__(self, root: Path) -> None:
        self.file, self.plans = root / book.NAME, root / "方案"

    def loader(self, text: str) -> FileProfileLoader:
        self.file.write_text(text, encoding="utf-8")
        return FileProfileLoader(PRESETS, None, JsonCatalog.demo(), self.plans, self.file)

    def load(self, text: str, name: str | None = None) -> LoadedProfile:
        return self.loader(text).load(name)

    def wrong(self, text: str, name: str | None = None) -> list[str]:
        with pytest.raises(ConfigError) as caught:
            self.load(text, name)
        return [str(problem) for problem in caught.value.problems]


@pytest.fixture
def desk(tmp_path: Path) -> Desk:
    return Desk(tmp_path)


def test_what_stands_at_the_top_holds_for_every_plan(desk: Desk) -> None:
    loader = desk.loader(ALL)
    assert loader.own_names() == ("弓手", "弓手2")
    first, second = loader.load("弓手"), loader.load("弓手2")
    for one in (first, second):
        assert one.settings.config.mode == "active" and one.settings.config.character.name == "小艾"
        assert one.settings.config.attack_skills and one.settings.config.goal.max_minutes == 0
    assert first.settings.config.goal.base_level == 25 and second.settings.config.goal.base_level == 0
    assert {"瘋兔", "波利"} <= set(first.settings.monsters.ignore_list)
    # A plan's own number holds, though the top says "no limit".
    assert second.settings.config.goal.max_zeny_spent == 900
    assert not [w for w in second.warnings if "沒有採用" in w.message]
    at = first.where("config", "goal", "base_level")
    assert at is not None and (at.file, at.line) == (book.NAME, 15)


def test_without_plans_the_file_is_the_plan(desk: Desk) -> None:
    loader = desk.loader(ALL.partition("plans:")[0].replace("start: 弓手\n", ""))
    assert loader.own_names() == (DEFAULT_NAME,)
    assert loader.load(DEFAULT_NAME).settings.config.character.name == "小艾"
    assert desk.loader('server: "127.0.0.1:7900"\n').own_names() == ()


def test_a_plan_in_a_file_of_its_own_goes_on_working(desk: Desk) -> None:
    desk.plans.mkdir()
    (desk.plans / "弓手.yaml").write_text("mode: active\ngoal: { job_level: 40 }\n", encoding="utf-8")
    # Only the server of it stood here.
    loader = desk.loader('plans:\n  弓手:\n    server: "10.0.0.5:7000"\n')
    assert loader.own_names() == ("弓手",) and loader.load("弓手").settings.config.goal.job_level == 40
    both = desk.load(ALL, "弓手")
    assert both.settings.config.goal.job_level == 0 and any("有兩個「弓手」" in w.message for w in both.warnings)


@pytest.mark.parametrize(
    ("change", "line", "words"),
    [
        (("base_level: 25", "base_levl: 25"), 15, "base_level"),
        (("start: 弓手", "start: [a]"), 2, "方案的名稱"),
        (('server: "10', 'serverr: "10'), 20, "serverr"),
        (("  弓手2:\n", "  弓手2:\n    start: x\n"), 20, "最外層"),
        (("then: 弓手2", "then: 弓手3"), 15, "弓手3"),
        (("{ max_zeny_spent: 900 }", "{ then: 弓手 }"), 15, "換來換去"),
    ],
)
def test_a_mistake_is_told_with_its_line(desk: Desk, change: tuple[str, str], line: int, words: str) -> None:
    name = "弓手2" if "server" in change[0] else "弓手"
    wrong = desk.wrong(ALL.replace(*change), name)
    assert any(f"{book.NAME} 第 {line} 行" in row and words in row for row in wrong), wrong


def test_whose_account(desk: Desk) -> None:
    desk.file.write_text(ALL, encoding="utf-8-sig")
    assert load_credentials(None, "弓手", {}, book_file=desk.file).user == "tester"
    assert load_credentials(None, "弓手2", {}, book_file=desk.file).user == "other"
    accounts = desk.plans.parent / "帳號"
    accounts.mkdir()
    (accounts / "弓手.yaml").write_text('user: "old"\npassword: "x"\n', encoding="utf-8")
    assert load_credentials(None, "弓手", {}, accounts=accounts, book_file=desk.file).user == "old"
    assert load_credentials(None, "弓手2", {}, accounts=accounts, book_file=desk.file).user == "other"
    assert load_credentials(None, "弓手", {"RO_AGENT_USER": "env"}, book_file=desk.file).user == "env"


@pytest.mark.parametrize(
    "account",
    [
        "{ user: a, password: *hunter2 }",
        "\n  user: a\n  password: *hunter2",
        "\n  user: a\n  password:\n    *hunter2",
        "\n  user: a\n  hunter2:",
        "\n  user: 5\n  password: hunter2",
    ],
)
def test_a_mistake_in_the_account_does_not_show_it(desk: Desk, account: str) -> None:
    desk.file.write_text(f"account: {account}\nmode: active\n", encoding="utf-8")
    with pytest.raises(ConfigError) as caught:
        load_credentials(None, None, {}, book_file=desk.file)
    assert "hunter2" not in str(caught.value) and "加引號" in str(caught.value)


def test_a_change_leaves_all_other_lines_alone() -> None:
    text = home.default_settings()
    changed = book_edit.put(text, ("server",), "127.0.0.1:7900")
    changed = book_edit.put(changed, ("account", "pin"), "0012")
    before, after = text.splitlines(), changed.splitlines()
    differ = [(a, b) for a, b in zip(before, after, strict=True) if a != b]
    assert [b for _, b in differ] == [
        'server: "127.0.0.1:7900"                      # 伺服器「位址:連接埠」，'
        '例如 "127.0.0.1:7900"。空白＝第一次開始時問你',
        '  pin: "0012"                       # 伺服器沒有要求 PIN 碼就留空白',
    ]
    # Where there was nothing.
    changed = book_edit.put(ALL, ("plans", "弓手", "ask_in_game"), True)
    assert "  弓手:   # 第一段\n    ask_in_game: true\n    goal:" in changed
    changed = book_edit.put("mode: active\n", ("plans", "a b", "server"), "x")
    assert changed == 'mode: active\n\nplans:\n  "a b":\n    server: "x"\n'
    # All in one line: written anew, with the comments.
    changed = book_edit.put(ALL, ("account", "user"), "new")
    assert "tester" not in changed and "# 我的設定" in changed and "# 第一段" in changed


def test_a_plan_is_added_as_a_chapter(desk: Desk) -> None:
    for text in (home.default_settings(), ALL, ALL + "\n# 給自己看的\nsafety: { retry_times: 3 }\n"):
        for name, body in home.templates(PRESETS).items():
            made = book_edit.add_plan(
                text, name.removesuffix(".yaml"), body.replace('leader_name: ""', 'leader_name: "x"')
            )
            assert all(row in made.splitlines() for row in text.splitlines())
            loader = desk.loader(made)
            assert name.removesuffix(".yaml") in loader.own_names()
            loader.load(name.removesuffix(".yaml"))
            break
    lines = book_edit.plan_lines(ALL, "弓手")
    assert (lines.start, lines.stop) == (14, 19)


def test_the_examples_of_the_default_file_work_when_the_mark_is_taken_away(desk: Desk) -> None:
    head, mark, rest = home.default_settings().partition("# home: ")
    shown, _, tail = (mark + rest).partition("\n\n")
    text = head + "\n".join(row.removeprefix("# ") for row in shown.splitlines()) + "\n\n" + tail
    profile = desk.load(text)
    config, items = profile.settings.config, profile.settings.items
    assert config.town_service.shop_npc == "payon 159 96" and items.supplies["箭矢"].buy_to == 1500
    assert "樹根" in items.sell_whitelist and config.mode == "active"
