"""Each field of the maps and of the steps of the training routes is what the preset says of it."""

from __future__ import annotations

from rows import PRESETS, Rows, compare, rows

from ro_agent.config import maps, routes
from ro_agent.config.maps import Ground
from ro_agent.config.routes import Step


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
