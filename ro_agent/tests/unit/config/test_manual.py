"""The manual for 設定.yaml (docs 12f) and the guide for AI assistants (12h): what they tell to write is loaded here."""

from __future__ import annotations

import re
from pathlib import Path

import pytest
from settings_folders import PRESETS

from ro_agent import home
from ro_agent.behavior.claims import Who
from ro_agent.config import book, manual, reference
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.profile import ConfigError
from ro_agent.config.validate import ValidationReport, validate_profile

# ```yaml        is a whole 設定.yaml without a mistake
# ```yaml wrong  has one; the block after it is all that the program says
# ```yaml hint   loads, and the block after it is what the program calls to mind
# ```yaml soon   shows what is still being built: not looked at
KINDS = {"", "wrong", "hint", "soon"}
FENCE = re.compile(r"^```(\w+)(?: (\w+))?\n(.*?)^```$", re.DOTALL | re.MULTILINE)


def blocks(doc: Path) -> list[tuple[int, str, str, str]]:
    """Line, kind, the block, and the text of the one after it."""
    text = doc.read_text(encoding="utf-8")
    found = list(FENCE.finditer(text))
    after = [match[3] for match in found[1:]] + [""]
    return [
        (text[: match.start()].count("\n") + 1, match[2] or "", match[3], told.strip())
        for match, told in zip(found, after, strict=True)
        if match[1] == "yaml"
    ]


AI_GUIDE = manual.DOC.with_name("12h-ai-guide.md")
BLOCKS = [(f"{doc.name[:3]}-line-{line}", *rest) for doc in (manual.DOC, AI_GUIDE) for line, *rest in blocks(doc)]


def of_kind(kind: str) -> list[object]:
    return [pytest.param(body, told, id=where) for where, found, body, told in BLOCKS if found == kind]


def loaded(folder: Path, text: str) -> list[ValidationReport]:
    """Every plan in it."""
    file = folder / book.NAME
    file.write_text(text, encoding="utf-8")
    loader = FileProfileLoader(PRESETS, None, JsonCatalog.demo(), None, file)
    # As the menu does it, with every step of the route, takes seconds for each block. Seen: only what a plan says of
    # distances comes into conflict there, with the jobs that the example is not for.
    stages = "combat:" in text
    return [validate_profile(loader, name, stages=stages) for name in loader.own_names() or (None,)]


def warnings(report: ValidationReport) -> list[str]:
    # The table for tests has not every name.
    return [problem.message for problem in report.warnings if not problem.message.startswith("待查")]


def test_every_block_is_looked_at() -> None:
    assert {kind for _, kind, _, _ in BLOCKS} <= KINDS
    assert len(of_kind("")) > 30 and len(of_kind("wrong")) >= 10


@pytest.mark.parametrize(("text", "_told"), of_kind(""))
def test_the_examples_load(tmp_path: Path, text: str, _told: str) -> None:
    for report in loaded(tmp_path, text):
        assert [str(problem) for problem in report.problems] == []
        # A job cannot be taken back, and the text says so.
        assert [warning for warning in warnings(report) if "轉職成" not in warning] == []
    # The chapters that are no plan's: the game, the account, the money. Raises when one is wrong.
    book.home_keys(book.read_whole(tmp_path / book.NAME), None)


@pytest.mark.parametrize(("text", "told"), of_kind("wrong"))
def test_the_mistakes_are_told_as_quoted(tmp_path: Path, text: str, told: str) -> None:
    try:
        problems = [problem for report in loaded(tmp_path, text) for problem in report.problems]
    except ConfigError as error:
        problems = list(error.problems)
    assert [str(problem) for problem in problems] == [told]


@pytest.mark.parametrize(("text", "told"), of_kind("hint"))
def test_the_hints_are_given_as_quoted(tmp_path: Path, text: str, told: str) -> None:
    (report,) = loaded(tmp_path, text)
    assert report.ok and told in warnings(report)


def test_the_reasons_of_the_bag_are_told_as_quoted() -> None:
    """A player looks there for the words of the page. "N" stands for a number."""
    table = manual.DOC.read_text(encoding="utf-8").partition("### 物品頁怎麼看")[2].partition("### ")[0]
    reasons = [row.split("|")[1].strip() for row in table.splitlines() if row.startswith("| ")][1:]
    code = (Path(home.__file__).parent / "behavior").rglob("*.py")
    said = re.sub(r"\{[^{}]*\}", "N", "".join(path.read_text(encoding="utf-8") for path in code))
    assert len(reasons) > 12
    # Whoever still wants a thing says so in two parts (goods.py).
    wanted = {f"{who}，不賣" for who in Who}
    assert wanted <= set(reasons)
    assert not [reason for reason in reasons if reason not in said and reason not in wanted and reason != "---"]


def test_the_table_of_chapters_is_whole() -> None:
    text = manual.DOC.read_text(encoding="utf-8").partition("\n## 8. ")[2]
    for title in re.findall(r"^# -{10} (.+) -{10}$", reference.render(PRESETS), re.MULTILINE):
        assert f"\n| {title} |" in text
    for name in (*book.Book.model_fields,):
        assert name in {"plans", "plugins"} or f"`{name}`" in text, name


def test_the_copy_for_players(tmp_path: Path) -> None:
    assert not manual.stale(), "run: uv run python -m ro_agent.config.manual"
    folder = home.Home(tmp_path)
    home.prepare(folder, PRESETS, renew=True)
    text = (folder.templates / manual.NAME).read_text(encoding="utf-8")
    assert text == manual.render()
    # Nothing that leads to the docs, and nothing that cannot be written yet.
    assert "](" not in text and ".md" not in text and "soon" not in text and "還在做" not in text
    assert manual.NAME in home.default_settings() and manual.NAME in (tmp_path / home.README).read_text("utf-8")


def test_links_are_only_taken_out_of_the_text() -> None:
    block = '```yaml wrong\na: "[甲](乙)"\n```\n'
    later = "<!-- soon: x -->\n以後\n<!-- /soon -->\n"
    text = f"# 12f 題目\n\n先看[§2](#2-x)。詳細看[這裡](a.md#b)。\n\n{block}{later}完\n\n[回 12](README.md)\n"
    assert manual.for_players(text) == f"# 題目\n\n先看§2。\n\n{block.replace(' wrong', '')}完\n"
