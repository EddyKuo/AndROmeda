"""What a job quest asks for is not sold with "all others", whatever the money is."""

from __future__ import annotations

from collections import Counter
from dataclasses import replace
from pathlib import Path
from typing import Any

import pytest
from quest_world import HUNTER, HUNTER_ID, MATERIALS, PRESETS, SETS, step_of

from ro_agent.behavior.job_quest import choice
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import goods, potions
from ro_agent.behavior.town.state import Trip
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.loader import FileProfileLoader
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import Epochs, Frame, Mode, Quest, SelfState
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


def sold(folder: Path, job: int, level: int, quests: Any = (), stored: int = 0, there: int = 1) -> set[int]:
    """Of the materials and of a thing that nobody asks for: what a shop would get."""
    book = folder / "設定.yaml"
    book.write_text(PLAN, encoding="utf-8")
    profile = FileProfileLoader(PRESETS, None, JsonCatalog.demo(), None, book).load("小弓")
    bag = [
        replace(new_item(at, JELLOPY, there), item_id=item, category="material")
        for at, item in enumerate([JELLOPY, *MATERIALS])
    ]
    own = SelfState(
        job_id=job, job_level=level, base_level=60, hp=900, max_hp=900, map="prt_fild08", cell=(155, 190), zeny=100
    )
    frame = Frame(0, 0, Epochs(session=1, map=1, control=1), own, bag=tuple(bag), quests=quests)
    memory, context = Memory(), PlanContext(frame, profile, (), Mode.ACTIVE, 0, {})
    memory.observe(context)
    memory.town.trip = Trip("overweight", "", 0, None, short=profile.settings.items.sell_others_below_zeny > 100)
    memory.town.stored = dict.fromkeys(MATERIALS, stored)
    s = Situation(context, memory, [], None, True)
    choice.choose(s)
    return {item.item_id for item in bag if goods.why_not_sold(s, item) is None}


@pytest.mark.parametrize(("job", "level"), [(NOVICE, 5), (ARCHER, 1), (ARCHER, 49), (ARCHER, 50)])
def test_before_the_change_nothing_of_any_set_is_sold(tmp_path: Path, job: int, level: int) -> None:
    assert sold(tmp_path, job, level) == {JELLOPY}


def test_what_no_set_will_ask_for_is_sold(tmp_path: Path) -> None:
    """With so much that every set of the hunters is there."""
    many = Counter({item: 0 for item in MATERIALS})
    many.update(item.item for step in HUNTER.steps for item in step.items for _ in range(item.count))
    # One in the bag and two stored: whatever is asked for once or twice is there, and the third is money.
    there = {item for item, count in many.items() if count <= 2}
    assert there and sold(tmp_path, ARCHER, 30, stored=2) == {JELLOPY, *there} - potions.KINDS.keys()
    assert sold(tmp_path, ARCHER, 30, there=500) == {JELLOPY, *MATERIALS} - potions.KINDS.keys()
    assert sold(tmp_path, ARCHER, 30, stored=500) == {JELLOPY, *MATERIALS} - potions.KINDS.keys()


@pytest.mark.parametrize("number", SETS)
def test_the_drawn_set_is_not_sold_while_the_quest_runs(tmp_path: Path, number: int) -> None:
    drawn = {item.item for item in step_of(HUNTER, "gather", number).items}
    left = sold(tmp_path, ARCHER, 50, [Quest(number, "")])
    assert drawn and not left & drawn and JELLOPY in left


def test_afterwards_they_are_like_all_others(tmp_path: Path) -> None:
    """The herbs among them are drunk."""
    assert sold(tmp_path, HUNTER_ID, 1) == {JELLOPY, *MATERIALS} - potions.KINDS.keys()
