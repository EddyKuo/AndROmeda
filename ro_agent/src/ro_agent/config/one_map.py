"""One map, and what for (265 §5.18): ``route: 單地圖練功``, ``單地圖打寶``, or ``{map: pay_dun00, aim: 打寶}``.

The first two choose the map themselves: the best one that is safe at the present level, for experience or for money.
They change it only when it is outgrown, or has proved too hard. With the last one the player has said where, and
nothing leads away from there: who dies again and again is told so, and the run ends (behavior/routes).

How to fight, and with which ammunition, comes from the job's own route, as for any map that ``route`` names
(config.maps): the step is called "弓箭單人練功＋pay_dun00".
"""

from __future__ import annotations

from collections.abc import Callable, Mapping, Sequence
from dataclasses import replace

from ro_agent.config.ladder import Ladders, Rung, ladder
from ro_agent.config.maps import Grounds, step_on
from ro_agent.config.plan_name import WITH
from ro_agent.config.routes import EASY, FOR_EXP, FOR_MONEY, Route, Stage, Step, Training


def training(
    plan: str,
    current: str | None,
    aim: str,
    ways: Mapping[int, tuple[Route, ...]],
    grounds: Grounds,
    ladders: Ladders,
    asides: Callable[[Route], Sequence[tuple[str, Step]]],
    *,
    leads: bool,
) -> Training:
    """The map that is best at each level, for every job by its own route (``ways``)."""
    by_job = {job: chain[0] for job, chain in ways.items()}
    keys = {job: way.key for job, way in by_job.items()}
    stages = {
        way.key: _stages(way, ladder(way, aim, ladders), grounds, asides(way)) for way in dict.fromkeys(by_job.values())
    }
    return Training(plan, current, keys, stages, keys if leads else {}, aim=aim)


def _stages(
    way: Route, rungs: Sequence[Rung], grounds: Grounds, asides: Sequence[tuple[str, Step]]
) -> tuple[Stage, ...]:
    found = [
        Stage(rung.low, rung.high, f"{way.name}{WITH}{rung.map}", grounds.known[rung.map].text, rung.map)
        for rung in rungs
    ]
    # The ground of the novices goes first, at no level: for who dies even on the first one.
    aside = [(end, Stage(0, 0, way.name + end, f"{step.map_name}（{step.map}）", step.map)) for end, step in asides]
    easy = [stage for end, stage in aside if end == EASY and stage.map != found[0].map]
    return (*easy, *found, *(stage for end, stage in aside if end != EASY))


def step_of(
    grounds: Grounds, known: tuple[Route, ...], stage: str, aim: str, sold: set[int] | None
) -> tuple[Route, Step] | None:
    """The settings' step of that name. None: it is one of the asides."""
    way_name, _, place = stage.partition(WITH)
    way = next((route for route in known if route.name == way_name), None)
    if way is None or place not in grounds.known:
        return None
    return way, usual_step(grounds, way, place, aim, sold)


def usual_step(grounds: Grounds, way: Route, place: str, aim: str, sold: set[int] | None = None) -> Step:
    # For experience the job's own route may know that map: what to hunt there and what to keep away from.
    own = next((step for step in way.steps if step.map == place), None) if aim == FOR_EXP else None
    # There are monsters enough where the money is, and a wing costs as much as what most of them drop.
    return own or replace(step_on(grounds, grounds.known[place], way, sold), on_foot=aim == FOR_MONEY)
