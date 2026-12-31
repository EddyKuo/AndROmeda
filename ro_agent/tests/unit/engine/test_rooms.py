"""The wreck off Izlude is cut into rooms, and our server has no portal between them. The client thinks it has."""

from __future__ import annotations

from pathlib import Path

from engine_fakes import Plans, me, profile
from fight_fakes import reasons

from ro_agent.config import maps
from ro_agent.engine.types import Decision

WRECK = "treasure_n2"
POINTS = maps.read(Path(__file__).parents[3] / "presets").known[WRECK].waypoints
WEST, EAST = (30, 30, 65, 101), (138, 28, 173, 101)


def goes_to(out: Decision, room: tuple[int, int, int, int]) -> bool:
    assert out.intent is not None and {"x", "y"} <= out.intent.args.keys(), reasons(out)
    x, y = out.intent.args["x"], out.intent.args["y"]
    assert isinstance(x, int) and isinstance(y, int)
    return room[0] <= x <= room[2] and room[1] <= y <= room[3]


def test_the_round_stays_in_the_room() -> None:
    """Seen live: one room was done, the next point was in another, the client led us to a portal of the official
    server, and there we stood beside a wall for 13 to 22 seconds, until the next wing was due."""
    settings = profile({"lock_map": {"map": WRECK, "waypoints": [list(point) for point in POINTS]}})
    for room in (WEST, EAST):
        plans = Plans(settings)
        for x, y in (point for point in POINTS if room[0] <= point[0] <= room[2] and room[1] <= point[1] <= room[3]):
            assert goes_to(plans.see(own=me(map=WRECK, cell=(x, y))), room)


def test_a_room_without_a_point_is_left_with_the_next_wing() -> None:
    where = {"map": WRECK, "waypoints": [[100, 28], [165, 51]]}
    settings = profile({"lock_map": where, "teleport_search": {"enabled": True, "use_wings": True}})
    out = Plans(settings).see(own=me(map=WRECK, cell=(49, 97)))
    assert out.halt is None and "看能不能瞬移離開" in out.reason, out.reason


def test_on_any_other_map_every_point_is_tried() -> None:
    settings = profile({"lock_map": {"map": "prt_fild08", "waypoints": [[100, 28], [165, 51]]}})
    out = Plans(settings).see(own=me(map="prt_fild08", cell=(49, 97)))
    assert out.intent is not None and "(100, 28)" in out.intent.label, reasons(out)
