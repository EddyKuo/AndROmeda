"""On the way to an NPC: the free warper from far away, on foot from near by, and never half of each."""

from __future__ import annotations

from types import SimpleNamespace
from typing import Any

import pytest
from quest_world import PRESETS

from ro_agent.behavior.job_quest import way
from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.town.places import Place
from ro_agent.config import job_quests
from ro_agent.config.job_quests import QuestStep, When
from ro_agent.config.models import TownService
from ro_agent.engine.types import ActionKind, NavState, Ticket, TicketState, Unit, UnitKind

SHOP = Place("lighthalzen", (112, 44))


def beside(memory: QuestMemory, wings: int, *, now: int = 0, elsewhere: bool = False, **more: Any) -> Any:
    return SimpleNamespace(
        now=now,
        memory=SimpleNamespace(quest=memory, town=SimpleNamespace(no_warper_ms=0, saved_elsewhere=elsewhere)),
        config=SimpleNamespace(
            town_service=TownService(save_map="prontera"), server_features=SimpleNamespace(tw_warper=True)
        ),
        label=lambda kind, ref: ref,
        attackers=(),
        frame=SimpleNamespace(bag=[SimpleNamespace(item_id=602, amount=1)] * wings, nav=more.get("nav")),
        waiting=lambda *kinds: more.get("going"),
    )


def walks(memory: QuestMemory, here: str, now: int, place: Place = SHOP) -> bool:
    step = QuestStep(
        when=When(), do="talk", npcs=((place.map, *place.cell),), town=place.map, near=(place.map, "lhz_fild01")
    )
    s = beside(memory, 0, now=now)
    return way._walks(s, step, here, place)


def test_whoever_has_set_out_on_foot_does_not_turn_back() -> None:
    memory = QuestMemory()
    assert not walks(memory, "ein_fild03", 0)
    assert walks(memory, "lhz_fild01", 1_000)
    # The way of the client leads over a map that is not near.
    assert walks(memory, "ein_fild03", 30_000)
    assert walks(memory, "ein_fild03", 80_000)


@pytest.mark.parametrize(
    ("here", "now", "place"),
    [("prontera", 30_000, SHOP), ("ein_fild03", 90_000, SHOP), ("ein_fild03", 30_000, Place("yuno", (5, 5)))],
)
def test_back_at_the_warper_or_after_something_else_it_begins_anew(here: str, now: int, place: Place) -> None:
    memory = QuestMemory()
    assert walks(memory, "lhz_fild01", 1_000)
    assert not walks(memory, here, now, place)


def test_the_workshop_between_four_towns_joins_none_of_them() -> None:
    """Live, on the way to the roses in Lighthalzen: by Kafra to Geffen, back for the warper, and so on, 1,200 Zeny
    each time."""
    towns = {"prontera", "lighthalzen", "rachel", "yuno"}
    for quest in job_quests.read(PRESETS).values():
        for step in quest.steps:
            # Without a town of its own (on board of an airship) nobody turns back for the warper.
            near = [step.near if step.town else (), *(item.shop.near for item in step.items if item.shop is not None)]
            assert all(len(towns & set(maps)) <= 1 for maps in near), (quest.name, step.town)


@pytest.mark.parametrize(("wings", "elsewhere", "on_foot"), [(1, False, False), (0, False, True), (1, True, True)])
def test_from_a_field_far_off_the_wing_home_is_safer_than_the_way_on_foot(
    wings: int, elsewhere: bool, on_foot: bool
) -> None:
    near = ("lighthalzen", "lhz_fild01", "ein_fild03")
    step = QuestStep(
        when=When(), do="talk", npcs=((SHOP.map, *SHOP.cell),), town=SHOP.map, near=near, far=("ein_fild03",)
    )
    s = beside(QuestMemory(), wings, elsewhere=elsewhere)
    assert way._walks(s, step, "ein_fild03", SHOP) is on_foot
    assert way._walks(s, step, "lhz_fild01", SHOP)


@pytest.mark.parametrize(
    ("cells", "wings", "turns"), [(850, 1, True), (850, 0, False), (200, 1, False), (None, 1, False)]
)
def test_from_one_half_of_the_workshop_to_the_other_by_wing(cells: int | None, wings: int, turns: bool) -> None:
    """Seen live: 850 cells by way of Einbech, two fields and Einbroch, with a wing in the bag."""
    there, near = Place("ein_in01", (18, 28)), ("ein_in01", "einbech", "ein_fild09", "einbroch")
    step = QuestStep(when=When(), do="talk", npcs=((there.map, *there.cell),), town="einbroch", near=near)
    args: dict[str, Any] = {"map": there.map, "x": there.cell[0], "y": there.cell[1]}
    going = Ticket("o", "t", ActionKind.NAVIGATE, TicketState.SENT, args, 0, 0)
    s = beside(QuestMemory(index=3), wings, going=going, nav=NavState(True, cells=cells))
    assert way._walks(s, step, "einbech", there) is not turns
    # Until the wing is used; then he sets us down at the right end, however far it is from there.
    assert way._walks(s, step, "einbech", there) is not turns
    assert way._walks(s, step, "einbroch", there)
    if turns:
        # Seen live: come back into the workshop by the right door, it flew home again, seven cells from him.
        s.me = SimpleNamespace(cell=(14, 17))
        q = s.memory.quest
        q.turned = q.turning = None
        assert not way._walks(s, step, "ein_in01", there)
        assert not way._walks(s, step, "prontera", there)
        assert way._walks(s, step, "ein_in01", there)


@pytest.mark.parametrize(("cell", "out"), [((146, 136), False), ((147, 135), True)])
def test_who_stands_beside_the_place_is_not_the_one_who_comes_out(cell: tuple[int, int], out: bool) -> None:
    """Seen live: the dancer of Lutie comes out when somebody steps before the stage. A wanderer came from the other
    side, and talked to the clown next to her place for two minutes."""
    step = next(step for step in job_quests.read(PRESETS)["浪姬舞者"].steps if step.comes_out)
    assert step.npcs[0] == ("xmas", 147, 135)
    s: Any = SimpleNamespace(frame=SimpleNamespace(units=(Unit("1:1", UnitKind.NPC, cell),)))
    assert way._is_out(s, Place("xmas", (147, 135))) is out
