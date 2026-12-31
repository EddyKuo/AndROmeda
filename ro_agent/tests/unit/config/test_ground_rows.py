"""Each field of the maps and of the steps of the training routes is what the preset says of it."""

from __future__ import annotations

import pytest
from rows import PRESETS, Rows, compare, rows

from ro_agent.config import maps, routes
from ro_agent.config.maps import Ground
from ro_agent.config.routes import Step
from ro_agent.rules import grounds


def test_every_field_of_every_map() -> None:
    said = Rows(
        Ground, {"low": lambda r: r["levels"][0], "high": lambda r: r["levels"][1], "share": lambda r: r["ground"]}
    )
    known = maps.read(PRESETS).known
    for row in rows("maps.json", "maps"):
        compare(row["map"], known[row["map"]], said(row))
    assert said.look_alike() == []


def test_every_field_of_every_step_of_a_route() -> None:
    said = Rows(Step, {"low": lambda r: r["levels"][0], "high": lambda r: r["levels"][1]})
    known = {route.key: route for route in routes.read(PRESETS)}
    for route in rows("routes.json", "routes"):
        for at, row in enumerate(route["steps"]):
            compare(f"{route['key']} {at}", known[route["key"]].steps[at], said(row))
    assert said.look_alike() == []


def test_every_field_of_a_step_that_is_made_of_a_map() -> None:
    grounds, way = maps.read(PRESETS), routes.read(PRESETS)[0]
    same = ("low", "high", "map", "home", "hunt", "avoid", "bosses", "waypoints", "note")
    for ground in grounds.known.values():
        step = maps.step_on(grounds, ground, way, None)
        assert step.ammo and not step.potions and step.map_name == ground.name
        assert [getattr(step, name) for name in same] == [getattr(ground, name) for name in same]


@pytest.mark.parametrize("level", [50, 95, 200, 275])
def test_every_way_to_fight_has_a_safe_ground_that_pays(level: int) -> None:
    """Else a character whose money is gone would never get it back (behavior/earning.py). The cost counts twice."""
    earners = {
        step.map
        for way in routes.read(PRESETS)
        if way.key.startswith(("earner", "saver"))
        for step in way.steps
        if step.low <= level
    }
    normal = grounds.book().normal
    assert len(earners) > 10 and len(normal) > 50
    for style, stages in normal.items():
        who = grounds.normal(style, level)
        if stages[0][0] > level or who is None:
            continue
        hours = (grounds.for_money(place, who) for place in sorted(earners))
        assert any(hour and hour.danger <= 0.5 and grounds.surely(hour) > 5_000 for hour in hours), style
