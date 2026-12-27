"""What a job quest asks for is not sold with "all others", whatever the money is."""

from __future__ import annotations

from dataclasses import replace
from pathlib import Path
from types import SimpleNamespace
from typing import Any

import pytest
from quest_world import HUNTER, HUNTER_ID, MATERIALS, PRESETS, SETS, step_of

from ro_agent.behavior.job_quest.state import Lesson, Offers
from ro_agent.behavior.town import goods, potions
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.loader import FileProfileLoader
from ro_agent.engine.types import SelfState
from ro_agent.sources.mock_town import JELLOPY, new_item

PLAN = """plans:
  小弓:
    home: 普隆德拉
    lock_map: { map: prt_fild08, waypoints: [[155, 190]] }
    items: { SELLS, craft_arrows: { enabled: false } }
    job_change: [{ to: 弓箭手 }, { to: 獵人 }]
"""
NOVICE, ARCHER = 0, 3


@pytest.fixture(params=["sell_others: true", "sell_others_below_zeny: 30000"], autouse=True)
def sells(request: pytest.FixtureRequest, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setitem(globals(), "PLAN", PLAN.replace("SELLS", request.param))


def sold(folder: Path, job: int, level: int, quests: Any = ()) -> set[int]:
    """Of the materials and of a thing that nobody asks for: what a shop would get."""
    book = folder / "設定.yaml"
    book.write_text(PLAN, encoding="utf-8")
    profile = FileProfileLoader(PRESETS, None, JsonCatalog.demo(), None, book).load("小弓")
    bag = [
        replace(new_item(at, JELLOPY, 50), item_id=item, category="material")
        for at, item in enumerate([JELLOPY, *MATERIALS])
    ]
    frame = SimpleNamespace(bag=bag, quests=quests, unread=frozenset())
    trip = SimpleNamespace(short=profile.settings.items.sell_others_below_zeny > 100, poor=False, sells=frozenset())
    s: Any = SimpleNamespace(
        profile=profile,
        config=profile.settings.config,
        me=SelfState(job_id=job, job_level=level, base_level=60, map="prt_fild08", zeny=100),
        memory=SimpleNamespace(town=SimpleNamespace(trip=trip), offers=Offers(), lesson=Lesson()),
        frame=frame,
        now=0,
        skip=lambda *_: None,
        where=lambda *_: None,
    )
    return {item.item_id for item in bag if goods.why_not_sold(s, item) is None}


@pytest.mark.parametrize(("job", "level"), [(NOVICE, 5), (ARCHER, 1), (ARCHER, 49), (ARCHER, 50)])
def test_before_the_change_nothing_of_any_set_is_sold(tmp_path: Path, job: int, level: int) -> None:
    assert sold(tmp_path, job, level) == {JELLOPY}


@pytest.mark.parametrize("number", SETS)
def test_the_drawn_set_is_not_sold_while_the_quest_runs(tmp_path: Path, number: int) -> None:
    drawn = {item.item for item in step_of(HUNTER, "gather", number).items}
    left = sold(tmp_path, ARCHER, 50, [SimpleNamespace(quest_id=number)])
    assert drawn and not left & drawn and JELLOPY in left


def test_afterwards_they_are_like_all_others(tmp_path: Path) -> None:
    """The herbs among them are drunk."""
    assert sold(tmp_path, HUNTER_ID, 1) == {JELLOPY, *MATERIALS} - potions.KINDS.keys()
