"""On the way to an NPC: the free warper from far away, on foot from near by, and never half of each."""

from __future__ import annotations

from dataclasses import replace
from types import SimpleNamespace
from typing import Any

import pytest
from quest_world import PRESETS

from ro_agent.behavior.job_quest import way
from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Halt, Hold, Situation
from ro_agent.behavior.town import travel
from ro_agent.behavior.town.places import Place
from ro_agent.config import job_quests
from ro_agent.config.job_quests import QuestStep, When
from ro_agent.config.models import TownService
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import (
    ActionKind,
    Epochs,
    Intent,
    Mode,
    NavState,
    Priority,
    SelfState,
    Ticket,
    TicketState,
    Unit,
    UnitKind,
)
from ro_agent.sources.mock_town import TownWorld, demo_profile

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


def test_who_comes_from_the_town_of_the_warper_does_not_turn_back_for_him() -> None:
    """Seen live: by the warper to Rachel, on foot towards the canyon of Oz, and home again half way."""
    there = Place("ra_fild10", (179, 176))
    step = QuestStep(
        when=When(), do="talk", npcs=((there.map, *there.cell),), town="rachel", near=("rachel", "ra_fild11", there.map)
    )
    args: dict[str, Any] = {"map": there.map, "x": there.cell[0], "y": there.cell[1]}
    going = Ticket("o", "t", ActionKind.NAVIGATE, TicketState.SENT, args, 0, 0)
    s = beside(QuestMemory(index=3), 1, going=going, nav=NavState(True, cells=850))
    assert way._walks(s, step, "rachel", there)
    assert way._walks(s, step, "ra_fild11", there)


def test_behind_a_gate_without_a_way_back_the_wing_is_used_once(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: in the forgotten time, with every spirit beaten, the quest was given up: whoever takes it stands in
    the garden, and the client knows no way there."""
    halt, wing = Halt("no_route", "走不到"), Intent(ActionKind.USE_ITEM, {}, Priority.MOVE, "", "", Epochs())
    s: Any = SimpleNamespace(memory=Memory(), once_sent=lambda out, note: (note(s.memory), out)[1])
    s.memory.quest.index = 3
    monkeypatch.setattr(way, "_on_the_way", lambda *_: halt)
    monkeypatch.setattr(travel, "hopping", lambda _: None)
    monkeypatch.setattr(travel, "by_way_of_the_save_point", lambda *_: wing)
    step = QuestStep(when=When(), do="talk")
    there = Place("t_garden", (126, 126))
    # The client finds the way out of a field by itself, or there is none.
    assert way._go(s, step, "xmas_fild01", there, 1, "", "") is halt
    assert way._go(s, step, "for_dun02", there, 1, "", "") is wing
    assert way._go(s, step, "for_dun02", there, 1, "", "") is halt


@pytest.mark.parametrize(("cell", "out"), [((146, 136), False), ((147, 135), True)])
def test_who_stands_beside_the_place_is_not_the_one_who_comes_out(cell: tuple[int, int], out: bool) -> None:
    """Seen live: the dancer of Lutie comes out when somebody steps before the stage. A wanderer came from the other
    side, and talked to the clown next to her place for two minutes."""
    step = next(step for step in job_quests.read(PRESETS)["浪姬舞者"].steps if step.comes_out)
    assert step.npcs[0] == ("xmas", 147, 135)
    town = SimpleNamespace(mute=set())
    s: Any = SimpleNamespace(
        frame=SimpleNamespace(units=(Unit("1:1", UnitKind.NPC, cell),)), memory=SimpleNamespace(town=town)
    )
    assert way._is_out(s, Place("xmas", (147, 135))) is out
    town.mute.add("1:1")
    assert not way._is_out(s, Place("xmas", (147, 135)))


def test_the_one_who_only_calls_him_out_is_not_him() -> None:
    """Seen live: #illtur01 stands on the cell of the archeologist Leiphen, and nobody can speak to it."""
    calls, him = (Unit(f"{n}:1", UnitKind.NPC, (26, 167), class_id=n) for n in (139, 749))
    for units, out in (((calls,), False), ((calls, him), True)):
        s: Any = SimpleNamespace(frame=SimpleNamespace(units=units), memory=Memory())
        assert way._is_out(s, Place("tur_d04_i", (26, 167))) is out


def test_whoever_came_out_and_said_nothing_is_asked_once_more_when_nobody_else_comes() -> None:
    """Seen live: a duke came out with a scene of five seconds in which the server hears no player."""
    place, duke = Place("prt_lib", (85, 82)), Unit("1:1", UnitKind.NPC, (85, 82))
    town = SimpleNamespace(mute={duke.key}, missing_ms=None)
    s: Any = SimpleNamespace(frame=SimpleNamespace(units=(duke,)), memory=SimpleNamespace(town=town), now=0)
    step = QuestStep(when=When(), do="talk", npcs=(("prt_lib", 85, 82),), comes_out=(88, 80))
    assert isinstance(way._seen(s, step, place, "儀式"), Hold)
    s.now = travel.APPEAR_MS
    assert way._seen(s, step, place, "儀式") is duke
    s.frame.units = (replace(duke, cell=(88, 83)),)
    out = way._seen(s, step, place, "儀式")
    assert isinstance(out, Halt) and out.code == "npc_missing"


def _on_the_way_to_one_who_hides(cell: tuple[int, int], q: QuestMemory, *, calls: tuple[int, int]) -> Any:
    """Where we are sent, as the map and the cell of the route."""
    me = SelfState(map="rachel", cell=cell, hp=900, max_hp=1_000, alive=True, casting=False, sitting=False)
    frame = replace(TownWorld(1_000, 1).frame(1), self=me, units=())
    memory = Memory()
    memory.quest = q
    s = Situation(PlanContext(frame, demo_profile(), (), Mode.ACTIVE), memory, (), None, True)
    step = QuestStep(when=When(), do="talk", npcs=(("rachel", 137, 85),), near=("rachel",), comes_out=calls)
    return way.to(s, step, "拉赫")


def test_whoever_comes_out_far_away_is_looked_for_after_the_treading() -> None:
    """The merchant of Rachel stands 40 cells from the place where the script lets him come out."""
    q = QuestMemory()
    first = _on_the_way_to_one_who_hides((150, 150), q, calls=(115, 125))
    assert isinstance(first, Intent) and (first.args["x"], first.args["y"]) == (115, 125)
    then = _on_the_way_to_one_who_hides((115, 126), q, calls=(115, 125))
    assert isinstance(then, Intent) and (then.args["x"], then.args["y"]) == (137, 85)
    on = _on_the_way_to_one_who_hides((125, 110), q, calls=(115, 125))
    assert isinstance(on, Intent) and (on.args["x"], on.args["y"]) == (137, 85)


def test_whoever_comes_out_near_by_is_waited_for_there() -> None:
    q = QuestMemory()
    out = _on_the_way_to_one_who_hides((140, 80), q, calls=(140, 80))
    assert isinstance(out, Hold) and not q.trodden
