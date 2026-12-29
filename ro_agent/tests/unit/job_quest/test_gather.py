"""How long one hunts for what a quest wants, when nothing comes of it."""

from __future__ import annotations

from dataclasses import replace
from pathlib import Path
from types import SimpleNamespace
from typing import Any, cast

import pytest
from course_world import PLAN, CourseWorld, Run
from quest_world import PRESETS

from ro_agent.behavior.job_quest import gather, progress
from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.situation import Situation
from ro_agent.config.job_quests import Material, QuestStep, Shop, When, read
from ro_agent.engine.types import Unit, UnitKind

SOON = PLAN + "job_quests: {{ next_place_min: 1 }}\n"
# Only one map has the monsters of it.
STICKS = next(item for step in read(PRESETS)["超級初學者"].steps for item in step.items if len(item.places) == 1)
SECOND = replace(STICKS, places=(STICKS.places[0], replace(STICKS.places[0], map="gef_fild00", map_name="吉芬原野")))
MINUTE = 60_000


def hunt(item: Material, minutes: int, *, kills: int = 0, hurt: bool = False) -> tuple[QuestMemory, str, list[str]]:
    """So long among them, with a look every second, and so many killed in each minute."""
    q, said = QuestMemory(label="收集"), list[str]()
    step = QuestStep(when=When(), do="gather", items=(item,))
    settings = SimpleNamespace(next_place_min=15)
    mob, why = item.places[0].hunt[0][0], ""
    for second in range(60 * minutes + 1):
        s = SimpleNamespace(
            now=1_000 * second,
            frame=SimpleNamespace(bag=(), quests=()),
            context=SimpleNamespace(counters={f"kills:{mob}": kills * (second // 60)}),
            config=SimpleNamespace(job_quests=settings, town_service=SimpleNamespace(enabled=False)),
            foe_is_hurt=hurt,
            skip=lambda label, reason: said.append(reason),
        )
        gather._watch(cast(Situation, s), q, item)
        if why := gather.in_vain(cast(Situation, s), q, step):
            break
    return q, why, said


def test_a_map_without_the_monster_is_left() -> None:
    q, why, _ = hunt(STICKS, 60)
    assert STICKS.name in why and STICKS.places[0].map_name in why and "45 分鐘" in why
    assert q.vain_ms == 45 * MINUTE


def test_all_the_places_are_tried_first() -> None:
    q, why, said = hunt(SECOND, 60)
    assert q.place[SECOND.item] == 3 and "吉芬原野" in why and not said


def test_what_falls_once_in_a_thousand_is_hunted_on() -> None:
    """The one diamond of the soul linker: 0.1 percent."""
    q, why, said = hunt(STICKS, 120, kills=5)
    assert not why and q.fruitless_ms == 120 * MINUTE
    # And it is told how long already.
    assert said[-1].startswith("已經 120 分鐘")


def test_a_foe_that_is_being_fought_is_not_left() -> None:
    assert not hunt(STICKS, 60, hurt=True)[1]


async def test_the_hunt_for_a_job_is_put_off_when_its_monsters_are_not_there(tmp_path: Path) -> None:
    run = Run(tmp_path, "super_novice", bring=False, plan=SOON)
    await run.until(lambda: "先不做" in run.reasons[-1], 6_000)
    assert STICKS.name in run.reasons[-1] and "3 分鐘" in run.reasons[-1]
    # The player can read why, as long as the ordinary hunt goes on.
    await run.until(lambda: run.world.me.map == "prt_fild08", 6_000)
    view: Any = run.controller.view()
    assert any("上次卡住了" in row.reason and STICKS.name in row.reason for row in view.decision.skipped)


async def test_without_keep_going_the_player_is_asked(tmp_path: Path) -> None:
    def near(world: CourseWorld) -> None:
        place = STICKS.places[0]
        world.enter(place.map, place.waypoints[0], expected=False)

    run = Run(
        tmp_path, "super_novice", bring=False, change=near, plan=SOON.replace("keep_going: true", "keep_going: false")
    )
    with pytest.raises(AssertionError, match="沒有打到"):
        await run.until(lambda: False, 6_000)


def test_a_shop_behind_a_deadly_street_is_left_for_the_monsters() -> None:
    """Seen live: a swordman fell twenty times in Niflheim on the way to ten pumpkin heads for 374 Zeny each."""
    shop = Shop(map="nif_in", x=145, y=23, price=374, town="niflheim", near=())
    dear, only = replace(STICKS, shop=shop), replace(STICKS, shop=shop, places=())
    q, counters = QuestMemory(), {"deaths": 2}
    s = cast(
        Situation,
        SimpleNamespace(
            context=SimpleNamespace(counters=counters),
            config=SimpleNamespace(town_service=SimpleNamespace(enabled=True)),
        ),
    )
    # What we died of before counts for nothing.
    assert not gather._fell_on_the_way(s, q, dear) and not gather._fell_on_the_way(s, q, dear)
    counters["deaths"] = 3
    assert gather._fell_on_the_way(s, q, dear) and not gather.buys(s, q, dear)
    # What no monster has is still bought.
    q = QuestMemory(bound=(only.item, 2))
    assert not gather._fell_on_the_way(s, q, only) and gather.buys(s, q, only)


def test_a_shop_that_sold_us_some_has_not_run_out(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: a professor had bought one stone of earth there, came back with the Zeny for fifteen, and turned away
    at the counter, for its second visit counted as the second in vain, and that when it began."""
    shop = Shop(map="paramk", x=80, y=104, price=10_000, town="prontera", near=())
    stones, town = replace(STICKS, shop=shop, places=()), SimpleNamespace(trip=None)
    q, bag = QuestMemory(fetched="1", peeked="1"), list[Any]()
    frame, me = SimpleNamespace(bag=bag, quests=()), SimpleNamespace(base_level=99, map="paramk", cell=(80, 100))
    context = SimpleNamespace(counters={})
    memory = SimpleNamespace(quest=q, town=town)
    s = cast(Situation, SimpleNamespace(memory=memory, frame=frame, me=me, context=context))
    step, quest = SimpleNamespace(key="1", when=When(sold_out=stones.item)), SimpleNamespace(goal="轉職")

    def set_out(*_: object) -> None:
        town.trip = SimpleNamespace(only_buys=False)

    monkeypatch.setattr(gather.travel, "close_windows", lambda s: None)
    monkeypatch.setattr(gather.way, "to", lambda *_: Unit(key="1", kind=UnitKind.NPC, name="艾爾", cell=(80, 104)))
    monkeypatch.setattr(gather.departure, "start", set_out)

    def visit(sold: int) -> bool:
        """Whether it is given up as sold out while we are there. The trip is over after that."""
        gather._shop(s, q, cast(Any, quest), cast(Any, step), stones)
        progress.note_the_visit(s)
        early = progress.sells_none(s, stones.item)
        bag[:] = [SimpleNamespace(item_id=stones.item, amount=sold)] if sold else []
        town.trip = None
        progress.note_the_visit(s)
        return early

    assert [visit(1), visit(15), visit(16)] == [False] * 3 and not progress.sells_none(s, stones.item)
    # Used up at the staff in between.
    bag.clear()
    assert not visit(15) and not progress.sells_none(s, stones.item)
    # Nothing left there: twice, and each time we look first.
    bag.clear()
    assert not visit(0) and not visit(0) and progress.sells_none(s, stones.item)


def test_what_lives_among_many_others_is_sought_until_it_is_had() -> None:
    step = next(step for step in read(PRESETS)["咒術士"].steps if step.do == "gather")
    profile = SimpleNamespace(names=SimpleNamespace(label=lambda kind, ref: ref))

    def sought(map_name: str, *bag: int) -> frozenset[int]:
        stones = tuple(SimpleNamespace(item_id=stone, amount=1) for stone in bag)
        s = SimpleNamespace(
            frame=SimpleNamespace(bag=stones, quests=()), me=SimpleNamespace(map=map_name), profile=profile
        )
        return gather._sought(cast(Situation, s), step, step.items[0])

    assert sought("spl_fild02") == {2047, 2049} and sought("spl_fild02", 6152) == {2049}
    assert not sought("prontera")
