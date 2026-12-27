"""What has happened, told from one view and the next; and the parts that stand out most: the round and the party."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

import pytest
from ui_demo import demo_view, party

from ro_agent.engine.play import Moved, Play, Stage
from ro_agent.engine.types import RunState
from ro_agent.engine.view import DashboardView, LiveStatus
from ro_agent.ui.hero import hero
from ro_agent.ui.members import LEAST, member_row
from ro_agent.ui.members import party as party_card
from ro_agent.ui.news import Kind, News

VIEW = demo_view(item_names={1019: "原木", 4001: "長老樹精卡片"})
assert VIEW.play is not None and VIEW.decision is not None
PLAY: Play = VIEW.play


def after(sec: int, stage: Stage = Stage.HUNT, *, me: Any = None, stats: Any = None, **play: object) -> DashboardView:
    assert VIEW.decision is not None
    return replace(
        VIEW,
        decision=replace(VIEW.decision, now_ms=VIEW.decision.now_ms + sec * 1000),
        self=replace(VIEW.self, **(me or {})),
        stats=replace(VIEW.stats, **(stats or {})),
        play=replace(PLAY, survey=replace(PLAY.survey, stage=stage), **play),  # type: ignore[arg-type]
    )


def told(news: News) -> list[tuple[Kind, str, int]]:
    return [(each.kind, each.text, each.amount) for each in news.happened]


def test_what_was_before_is_no_news() -> None:
    news = News()
    assert news.hear(VIEW) == [] and news.hear(VIEW) == [] and not news.happened


def test_kills_and_loot_are_counted_together_for_a_while() -> None:
    news = News()
    news.hear(VIEW)
    for sec, kills, wood in ((1, 301, 640), (20, 303, 645), (200, 304, 645)):
        moved = (Moved(1019, "picked", wood), Moved(1019, "sold", 900))
        news.hear(after(sec, killed=(("長老樹精", kills), ("殭屍", 112)), moved=moved))
    assert told(news) == [(Kind.KILL, "長老樹精", 3), (Kind.LOOT, "原木", 5), (Kind.KILL, "長老樹精", 1)]


def test_a_card_is_worth_looking_up_for() -> None:
    news = News()
    news.hear(VIEW)
    (toast,) = news.hear(after(1, moved=(*PLAY.moved, Moved(4001, "picked", 1))))
    assert toast.text == "長老樹精卡片" and told(news) == [(Kind.PRIZE, "長老樹精卡片", 1)]


def test_levels_jobs_and_deaths() -> None:
    news = News()
    news.hear(VIEW)
    assert [t.text for t in news.hear(after(1, me={"base_level": 79}))] == ["Base 升到 79 級"]
    (toast,) = news.hear(after(2, me={"base_level": 79, "job_name": "神射手", "job_level": 1}))
    assert toast.text == "從獵人變成神射手"
    # Another character is no change of job.
    assert news.hear(after(3, me={"name": "別人", "job_name": "祭司"})) == []
    (toast,) = news.hear(after(4, me={"name": "別人", "job_name": "祭司"}, stats={"deaths": 2}))
    assert toast.severity == "error" and "payon_dun02" in toast.text and "第 2 次" in toast.text
    assert [kind for kind, _, _ in told(news)] == [Kind.LEVEL, Kind.JOB, Kind.DEATH]


def test_back_in_town_once_a_round() -> None:
    news = News()
    news.hear(VIEW)
    stages = (Stage.RETURN, Stage.STORE, Stage.SELL, Stage.SUPPLY, Stage.TRAVEL, Stage.HUNT)
    toasts = [news.hear(after(at, stage)) for at, stage in enumerate(stages)]
    assert [len(found) for found in toasts] == [0, 1, 0, 0, 0, 0]
    assert "第 4 趟" in toasts[1][0].text and "+61,200" in toasts[1][0].text
    assert [kind for kind, _, _ in told(news)] == [Kind.TOWN, Kind.OUT]


def test_another_run_begins_at_nothing() -> None:
    news = News()
    news.hear(VIEW)
    assert news.hear(after(1, stats={"kills": 0, "active_ms": 0, "deaths": 5}, me={"base_level": 99})) == []


# --- the round ---------------------------------------------------------------------------------


@pytest.mark.parametrize("width", [40, 58, 68, 76, 98, 118, 198])
@pytest.mark.parametrize("stage", [None, *Stage])
def test_the_round_fits_and_names_where_it_is(width: int, stage: Stage | None) -> None:
    view = after(0, stage) if stage else replace(VIEW, play=None)
    # Where the cards stand below each other it is as high as it needs to be.
    for height in (0, 4, 7, 9) if width >= 76 else (0,):
        found = hero(view, width, height).split("\n")
        assert all(row.cell_length <= width for row in found)
        assert height == 0 or len(found) <= height
    if stage is Stage.HUNT:
        assert "打怪撿物  12:03" in hero(view, width, 9).plain


def test_a_stopped_run_says_so_first() -> None:
    text = hero(replace(VIEW, run_state=RunState.PAUSED, state_reason="玩家接管"), 98, 9).plain
    assert "已暫停，按 F1 或「開始」" in text and "玩家接管" in text


# --- the party ---------------------------------------------------------------------------------


@pytest.mark.parametrize("width", range(LEAST, 130, 7))
def test_a_member_takes_a_row_of_the_same_width(width: int) -> None:
    view = replace(VIEW, live=LiveStatus(party=party(5)))
    for member in party(5):
        assert member_row(view, member, width).cell_length == width


@pytest.mark.parametrize("friends", range(1, 12))
@pytest.mark.parametrize(("width", "height"), [(38, 14), (48, 9), (64, 5), (58, 12), (24, 4)])
def test_the_party_fits_its_card(friends: int, width: int, height: int) -> None:
    found = party_card(replace(VIEW, live=LiveStatus(party=party(friends))), width, height).split("\n")
    assert len(found) <= height and all(row.cell_length <= width for row in found)
    text = "\n".join(row.plain for row in found)
    seen = sum(f"隊友{n} " in text for n in range(1, friends + 1))
    assert seen == friends or f"另 {friends - seen} 人" in text


def test_who_lies_there_is_away_or_leads() -> None:
    text = party_card(replace(VIEW, live=LiveStatus(party=party(5))), 58, 9).plain.split("\n")
    assert "5 人" not in text[0] and "隊伍　6 人" in text[0] and "3 人在同一張地圖" in text[0]
    assert "◆" in text[1] and "1 格" in text[1]
    assert "倒地" in text[2] and "離線" in text[3] and "payon" in text[4] and "%" not in text[2] + text[3]
