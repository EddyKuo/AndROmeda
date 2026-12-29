"""Every field of a memory says how long it lives (behavior.until), and each way to forget goes by it."""

from __future__ import annotations

from collections.abc import Callable, Iterator
from dataclasses import fields
from types import SimpleNamespace
from typing import Any, cast, get_args

import pytest
from engine_fakes import frame, me, profile
from test_party_part import settings

from ro_agent.behavior import company, routes
from ro_agent.behavior.job_quest import run
from ro_agent.behavior.job_quest.state import Chains, Lesson, Offers, QuestMemory
from ro_agent.behavior.memory import Company, Hatred, Memory, Patrol, TrainingMemory
from ro_agent.behavior.planner import RulePlanner
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import departure
from ro_agent.behavior.town.errands import LASTING
from ro_agent.behavior.town.looks import Looks
from ro_agent.behavior.town.state import TownMemory, Trip
from ro_agent.behavior.until import ENDS, Mark
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import Mode, PartyInfo

MEMORIES = (Memory, Patrol, TrainingMemory, Company, Hatred, QuestMemory, Lesson, Chains, Offers, TownMemory, Trip)


@pytest.mark.parametrize("memory", MEMORIES)
def test_every_field_says_how_long_it_lives(memory: type) -> None:
    known = set(get_args(Mark.__value__))
    silent = [each.name for each in fields(memory) if not each.metadata.get("until")]
    wrong = [each.name for each in fields(memory) if not set(each.metadata.get("until", ())) <= known]
    assert (silent, wrong) == ([], []), 'say it as in field(default=None, metadata=until("map"))'


class Kept:
    """In a field that nothing reads on the way."""


# What is read on the way has to look like itself.
REAL: dict[str, Any] = {
    "suspended": {
        "item:501": (9**9, ""),
        "skill:5": (9**9, ""),
        "item:601": (9**9, ""),
        "unit:1:1": (9**9, ""),
        "way:here": (9**9, ""),
    },
    "asked": None,
    "company.alone_until_ms": 9**9,
    "company.apart": False,
    "company.seen_ms": 1,
    "company.left_ms": 1,
    "company.strayed_ms": None,
    "quest.asked": (("衛兵", 1, 1), 2),
    "quest.index": 0,
    "quest.job": "",
    "quest.trials": {},
    "quest.wrong": set(),
}


def parts(memory: object, path: str = "") -> Iterator[tuple[object, Any, str]]:
    """Each field that lives as one, with the memory that it is in and the way to it."""
    for each in fields(cast(Any, memory)):
        name = path + each.name
        if each.metadata["until"] == {"itself"}:
            continue
        if "parts" not in each.metadata["until"]:
            yield memory, each, name
        else:
            yield from parts(getattr(memory, each.name), f"{name}.")


def full() -> Memory:
    memory = Memory()
    memory.suspended = dict(REAL["suspended"])
    fill(memory)
    return memory


def fill(memory: object, path: str = "") -> None:
    for owner, each, name in parts(memory, path):
        empty = getattr(owner, each.name)
        kept: Any = Kept()
        if isinstance(empty, list):
            kept = [Kept()]
        elif isinstance(empty, dict):
            kept = {Kept(): Kept()}
        elif isinstance(empty, set):
            kept = {Kept()}
        setattr(owner, each.name, REAL.get(name, kept))


def values(memory: object) -> dict[str, Any]:
    return {name: getattr(owner, each.name) for owner, each, name in parts(memory)}


def marked(memory: object, event: Mark) -> set[str]:
    return {name for _, each, name in parts(memory) if each.metadata["until"] & ENDS[event]}


def emptied(before: dict[str, Any], memory: object, fresh: object) -> set[str]:
    """What is as in the beginning again."""
    new = values(fresh)
    return {name for name, value in values(memory).items() if value == new[name] != before[name]}


def planner_with(memory: Memory) -> RulePlanner:
    planner = RulePlanner()
    planner._memory = memory
    return planner


def comes_to(reason: str) -> Callable[[Memory], None]:
    return lambda memory: planner_with(memory).reset(reason)


def begins_the_next_step(memory: Memory) -> None:
    quest = SimpleNamespace(job="", name="", steps=[SimpleNamespace(do="talk", when=SimpleNamespace(has=()))] * 2)
    run._advance(cast(Any, SimpleNamespace(memory=memory)), memory.quest, cast(Any, quest), 1)


def is_born_again(memory: Memory) -> None:
    memory.training.base = 99
    routes._forget_the_last_life(cast(Any, SimpleNamespace(memory=memory, me=SimpleNamespace(base_level=1))))


def dies(memory: Memory) -> None:
    memory.down = False
    memory._see_life(PlanContext(frame(own=me(hp=0, alive=False)), profile(), (), Mode.ACTIVE))


def looks_at_the_party(rules: dict[str, Any]) -> Callable[[Memory], None]:
    def look(memory: Memory) -> None:
        nobody = frame(now_ms=100, own=me(name="自己"), party=(), party_info=PartyInfo("小隊", "even"))
        company._see(Situation(PlanContext(nobody, profile(rules), (), Mode.ACTIVE), memory, (), None, True))

    return look


WAYS: dict[str, tuple[Mark, Callable[[Memory], None]]] = {
    "a wing": ("landing", lambda memory: memory.forget("landing")),
    "another map": ("map", lambda memory: memory.forget("map")),
    "a death": ("fall", dies),
    "a pause": ("pause", comes_to("pause")),
    "other settings": ("settings", comes_to("profile")),
    "too many deaths": ("falls", comes_to("death")),
    "stop": ("stop", comes_to("stop")),
    "the next step": ("step", begins_the_next_step),
    "born again": ("life", is_born_again),
    "alone for a while": ("part", looks_at_the_party(settings("自己"))),
    "no party any more": ("party", looks_at_the_party({})),
}
# Set again on the way, to what has just been seen.
SET_AGAIN = {
    "the next step": {"quest.job", "quest.job_name", "quest.index"},
}


@pytest.mark.parametrize("way", WAYS)
def test_each_way_forgets_what_is_marked_for_it(way: str) -> None:
    event, happens = WAYS[way]
    memory, new, again = full(), values(Memory()), SET_AGAIN.get(way, set())
    before = values(memory)
    happens(memory)
    wanted = {name for name in marked(memory, event) if before[name] != new[name]}
    assert emptied(before, memory, Memory()) - again == wanted - again


@pytest.mark.parametrize("event", ["pause", "falls", "settings", "stop"])
def test_the_same_for_town(event: Mark) -> None:
    town, trip = TownMemory(), Trip("weight", "", 0)
    fill(trip)
    fill(town)
    trip.done, trip.looks, town.trip = {"sell", "shop"}, Looks(), trip
    before, before_trip = values(town), values(trip)
    town.reset(event, LASTING)
    assert emptied(before, town, TownMemory()) == marked(town, event)
    assert town.trip is None or emptied(before_trip, trip, Trip("weight", "", 0)) == marked(trip, event)


def test_a_trip_begins_without_what_the_last_one_has_left() -> None:
    memory = Memory()
    fill(memory.town)
    memory.town.trip, before = None, values(memory.town)
    s = SimpleNamespace(memory=memory, now=5, me=SimpleNamespace(map="prontera", cell=(1, 1)))
    departure.start(cast(Any, s), "weight", "")
    assert emptied(before, memory.town, TownMemory()) == marked(memory.town, "trip") - {"trip"}
    assert memory.town.trip is not None and memory.town.trip.code == "weight"


@pytest.mark.parametrize(("way", "stays"), [
    ("a wing", {"item:501", "skill:5"}),
    ("another map", {"item:501", "skill:5", "way:here"}),
    ("stop", {"item:501", "skill:5"}),
    ("the next step", {"item:501", "skill:5", "way:here", "item:601", "unit:1:1"}),
])  # fmt: skip
def test_what_was_refused_goes_by_what_it_is_about(way: str, stays: set[str]) -> None:
    memory = full()
    WAYS[way][1](memory)
    assert set(memory.suspended) == stays


def test_a_wall_behind_a_monster_is_one_of_this_map_only() -> None:
    memory = Memory()
    memory.no_room = {(100, 100): 60_000}
    memory.forget("landing")
    assert memory.no_room
    memory.forget("map")
    assert not memory.no_room


def test_who_is_born_again_may_try_everything_again() -> None:
    """With two quests that had been too hard at 99 no hunt was taken any more before Base 102 (offers.WARNED)."""
    memory = Memory()
    memory.offers.rests.put_off("甲", level=102)
    memory.too_hard.put_off(1002, level=65)
    memory.can_hurt, memory.felled_by = {1063}, {1063: 19}
    memory.chains.rests.put_off("丙", level=63)
    for level in (99, 98, 1):
        assert memory.offers.rests.of and memory.chains.rests.of and memory.too_hard.of and memory.can_hurt
        s = SimpleNamespace(memory=memory, me=SimpleNamespace(base_level=level), context=SimpleNamespace(counters={}))
        routes.see_deaths(cast(Any, s))
    assert not memory.too_hard.of and not memory.can_hurt and not memory.felled_by
    assert not memory.offers.rests.of and not memory.chains.rests.of
