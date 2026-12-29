"""The strokes, the colours and the names of the jobs."""

from __future__ import annotations

import re
from pathlib import Path

import pytest
from rich.cells import cell_len
from textual.color import Color

from ro_agent.rules import job_names
from ro_agent.ui import banner, draw
from ro_agent.ui.look import GAUGES, STEPS, themes

TITLES = Path(__file__).parents[3] / "ro_client/src/locale/job_titles.cpp"


@pytest.mark.parametrize("width", [1, 5, 6, 7, 40])
def test_a_gauge_is_as_wide_as_told_and_never_lies(width: int) -> None:
    shades = []
    for now in range(0, 101):
        found = draw.bar(now, 100, width, draw.HP)
        assert found.cell_length == width
        shades.append(sum(end - start for start, end, style in found.spans if style != "$track"))
    assert shades[0] == 0 and shades[1] == 1 and shades[100] == width
    assert shades == sorted(shades)
    # What is not known is not zero.
    assert draw.bar(None, 100, width, draw.HP).plain == draw.bar(5, None, width, draw.HP).plain == " " * width
    assert draw.bar(900, 100, width, draw.HP).cell_length == width


def test_pack_goes_to_a_new_line_by_cell_width() -> None:
    packed = draw.pack([draw.row("模擬"), draw.row("觀察"), draw.row("已連線")], 10).plain
    assert packed == "模擬  觀察\n已連線"
    assert all(cell_len(row) <= 10 for row in packed.splitlines())


def test_a_chart_has_its_newest_at_the_right() -> None:
    above, below = draw.chart([0, 4, 8, None, 16], 7, 2, draw.EXP)
    assert (above.plain, below.plain) == ("      █", "  ▁▄█ █")
    assert draw.chart([1, 2, 3], 0, 2, draw.EXP) == []
    assert [row.cell_length for row in draw.chart(range(200), 30, 3, draw.EXP)] == [30, 30, 30]


def test_a_purse_far_from_empty_still_has_a_curve() -> None:
    assert draw.trend([1_000_000, None, 1_000_070]) == [10, None, 80]
    assert draw.trend([None]) == [] and draw.trend([5, 5]) == [1, 1]


@pytest.mark.parametrize("width", [8, 11, 20, 60])
def test_the_head_of_a_card(width: int) -> None:
    for about in ("", "擊殺 412　死亡 1", ("要補", draw.BAD)):
        assert draw.head("收益", width, about).cell_length == width


def test_text_wraps_as_chinese_does() -> None:
    assert draw.wrap("用這個接回去。只找得到", 12) == ["用這個接回", "去。只找得到"]
    assert draw.wrap("寫上 ro_client.exe 的位置", 14) == ["寫上", "ro_client.exe", "的位置"]
    assert draw.wrap("a" * 25, 10) == ["a" * 10, "a" * 10, "a" * 5]
    assert draw.wrap("", 10) == [""]
    # An opening mark does not end a line, and a closing one after a Latin word does not begin one.
    assert draw.wrap("你可以改寫成「中文」", 14) == ["你可以改寫成", "「中文」"]
    assert draw.wrap("修好再按（F4）", 13) == ["修好再按", "（F4）"]
    text = "設定.yaml 的「client」寫上 C:\\很長\\的資料夾\\ro_client.exe，再開一次。"
    for width in range(4, 60):
        found = draw.wrap(text, width)
        assert all(cell_len(row) <= width for row in found), (width, found)
        assert "".join(found).replace(" ", "") == text.replace(" ", "")


@pytest.mark.parametrize("width", [68, 71, 96])
def test_the_name_in_big_letters(width: int) -> None:
    assert [row.cell_length for row in banner.banner(width, roomy=True).split("\n")] == [width] * 3
    assert banner.ABOUT in banner.banner(40, roomy=False).plain


# --- colours -----------------------------------------------------------------------------------


@pytest.mark.parametrize("colours", ["truecolor", "256", "standard", "windows"])
def test_words_can_be_read_on_every_ground(colours: str) -> None:
    for theme in themes(colours):
        told = {**theme.variables, **{name: getattr(theme, name) for name in (*GAUGES, "surface", "panel")}}
        grounds = [Color.parse(told[name]) for name in ("surface", "hero", "panel")]
        words = Color.parse(theme.foreground or "")
        for ground in grounds:
            assert _contrast(words, ground) >= 7, (theme.name, ground.hex)
            assert _contrast(ground.blend(words, 0.62), ground) >= 3, (theme.name, ground.hex)
        assert _contrast(Color.parse(told["ink"]), Color.parse(told["primary"])) >= 4.5, theme.name
        for name in GAUGES:
            assert _contrast(Color.parse(told[name]), grounds[0]) >= 3, (theme.name, name)
            assert {f"{name}-step-{step}" for step in range(STEPS)} <= told.keys()


def _contrast(one: Color, other: Color) -> float:
    def light(colour: Color) -> float:
        parts = (part / 255 for part in colour.rgb)
        red, green, blue = (p / 12.92 if p <= 0.03928 else ((p + 0.055) / 1.055) ** 2.4 for p in parts)
        return 0.2126 * red + 0.7152 * green + 0.0722 * blue

    low, high = sorted((light(one), light(other)))
    return (high + 0.05) / (low + 0.05)


# --- jobs --------------------------------------------------------------------------------------


@pytest.mark.skipif(not TITLES.is_file(), reason="the client is not here")
def test_the_jobs_are_called_as_in_the_game() -> None:
    game = {int(n): name for n, name in re.findall(r'^    \{(\d+), "([^"]+)"\}', TITLES.read_text("utf-8"), re.M)}
    assert len(game) > 80
    assert {number: job_names.name(number) for number in game} == game
    assert {number: job_names.NAMES[number] for number in job_names.NAMES} == game
    assert job_names.name(None) == job_names.name(9_999) == ""
