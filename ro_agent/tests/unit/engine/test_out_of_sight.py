"""A boss to keep away from is in sight, and there is neither a wing nor Teleport: off on foot, and not back at once."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import replace
from typing import Any

import pytest
from engine_fakes import BAPHOMET, PORING, Plans, item, me, monster, profile, ticket
from fight_fakes import WING, args, kind, reasons, rejected

from ro_agent.engine.types import ActionKind, Cell, Decision, Epochs, Ticket, TicketState
from ro_agent.rules.geometry import square_distance, towards

BOSS = {"monsters": {"rules": {"巴風特": {"policy": "ignore", "teleport": "on_sight"}}}}
# As the plans of the grounds have it: no retreat point.
GROUND: dict[str, Any] = {"lock_map": {"map": "prt_fild08", "waypoints": [[60, 100], [100, 60], [140, 100]]}}
GOES_ON = {**GROUND, "safety": {"keep_going": True, "retry_times": 20}}
SIGHT = 14
CELL_MS = 150


class Field:
    """Walks as the game does: a cell in 150 ms, in a straight line, and not onto a wall."""

    def __init__(
        self, config: dict[str, Any], boss: Cell | None, wall: Callable[[Cell], bool] = lambda _: False
    ) -> None:
        self.plans = Plans(profile(config, **BOSS))
        self.cell: Cell = (100, 100)
        self.boss, self.wall = boss, wall
        self.now = 0
        self.going: Ticket | None = None
        self.told: tuple[Ticket, ...] = ()
        self.trail: list[Cell] = []
        self.asked = 0
        self.halted = 0

    def step(self, **more: Any) -> Decision:
        if self.going is not None and self.now % CELL_MS == 0:
            goal = (self.going.args["x"], self.going.args["y"])
            nxt = towards(self.cell, goal, 1)
            if self.cell == goal or self.wall(nxt):
                self.told, self.going = (replace(self.going, state=TicketState.CONFIRMED, updated_ms=self.now),), None
            else:
                self.cell = nxt
        self.trail.append(self.cell)
        seen = self.boss is not None and square_distance(self.cell, self.boss) <= SIGHT
        units = (monster("9:1", self.boss, BAPHOMET),) if seen and self.boss else ()
        going = (self.going,) if self.going else ()
        out = self.plans.see(
            now_ms=self.now,
            own=me(cell=self.cell),
            units=units + more.pop("units", ()),
            open_tickets=going,
            tickets=self.told,
            bag=(),
            **more,
        )
        self.told = ()
        self.halted += out.halt is not None
        if kind(out) is ActionKind.MOVE_TO:
            self.asked += 1
            goal, name = (args(out)["x"], args(out)["y"]), f"m{self.asked}"
            if self.wall(goal):
                self.told = (rejected(ActionKind.MOVE_TO, name, self.now, "NoPath", **args(out)),)
            else:
                self.going = ticket(ActionKind.MOVE_TO, TicketState.SENT, name, self.now, **args(out))
        self.now += 50
        return out

    def run(self, seconds: float) -> list[Cell]:
        start = len(self.trail)
        for _ in range(round(seconds * 20)):
            self.step()
        return self.trail[start:]

    def apart(self, trail: list[Cell]) -> int:
        assert self.boss is not None
        return min(square_distance(cell, self.boss) for cell in trail)


def test_it_walks_away_from_the_boss() -> None:
    field = Field(GROUND, (112, 100))
    out = field.step()
    assert kind(out) is ActionKind.MOVE_TO and "巴風特" in out.intent.label + out.intent.reason  # type: ignore[union-attr]
    assert square_distance((args(out)["x"], args(out)["y"]), (112, 100)) > 12


@pytest.mark.parametrize("boss", [(112, 100), (100, 112), (95, 95), (91, 108), (101, 100)])
def test_it_is_soon_out_of_sight_and_stays_out(boss: Cell) -> None:
    field = Field(GOES_ON, boss)
    first = square_distance(field.cell, boss)
    away = field.run(5)
    assert field.apart(away) >= first, "never nearer than it was"
    assert square_distance(field.cell, boss) > SIGHT
    later = field.run(50)
    assert field.apart(later) > SIGHT - 1 and field.asked < 60 and not field.halted
    if boss == (112, 100):
        # The round goes on, but not to the point beyond the boss.
        for point, comes in (((60, 100), True), ((100, 60), True), ((140, 100), False)):
            assert any(square_distance(cell, point) <= 2 for cell in later) is comes


def test_after_a_minute_the_place_is_looked_at_again() -> None:
    field = Field(GOES_ON, (112, 100))
    field.run(10)
    field.boss = None
    assert any(square_distance(cell, (140, 100)) <= 2 for cell in field.run(110))


def test_a_wall_behind_is_gone_round() -> None:
    round_ = {"map": "prt_fild08", "waypoints": [[100, 60], [140, 100]]}
    field = Field({**GOES_ON, "lock_map": round_}, (112, 100), wall=lambda cell: cell[0] < 95)
    trail = field.run(15)
    assert field.apart(trail) >= 12 and square_distance(field.cell, (112, 100)) > SIGHT
    assert field.asked < 40


def test_walled_in_it_waits_and_does_not_ask_all_the_time() -> None:
    field = Field(GOES_ON, (110, 100), wall=lambda cell: cell != (100, 100))
    field.run(30)
    assert field.cell == (100, 100) and field.asked < 60
    # Without the wish to go on by itself it is for the player.
    alone = Field(GROUND, (110, 100), wall=lambda cell: cell != (100, 100))
    alone.run(10)
    assert alone.halted


def test_loot_and_targets_beside_the_boss_are_left_alone() -> None:
    plans = Plans(profile(GROUND, **BOSS))
    boss = monster("9:1", (112, 100), BAPHOMET)
    poring = monster("8:1", (105, 100), PORING)
    assert kind(plans.see(now_ms=0, units=(boss, poring), bag=())) is ActionKind.MOVE_TO
    # Out of sight by now, and the poring stands between us.
    out = plans.see(now_ms=2_000, own=me(cell=(97, 100)), units=(monster("8:1", (109, 100), PORING),), bag=())
    assert "避開" in reasons(out)
    assert kind(out) is not ActionKind.ATTACK
    if kind(out) is ActionKind.MOVE_TO:
        assert args(out)["x"] <= 97


def test_who_is_struck_strikes_back() -> None:
    plans = Plans(profile(GROUND, **BOSS))
    units = (monster("9:1", (112, 100), BAPHOMET), monster("8:1", (101, 100), PORING, attacking_us=True))
    assert kind(plans.see(now_ms=0, units=units, bag=())) is ActionKind.ATTACK


def test_with_a_wing_it_flies() -> None:
    plans = Plans(profile(GROUND, **BOSS))
    out = plans.see(units=(monster("9:1", (112, 100), BAPHOMET),), bag=(item(WING),))
    assert args(out)["item_id"] == WING


def test_another_map_knows_nothing_of_it() -> None:
    plans = Plans(profile(GROUND, **BOSS))
    plans.see(now_ms=0, units=(monster("9:1", (112, 100), BAPHOMET),), bag=())
    assert plans.planner._memory.shunned
    plans.see(now_ms=1_000, own=me(map="geffen", cell=(10, 10)), bag=(), epochs=Epochs(session=1, map=2, control=1))
    assert not plans.planner._memory.shunned


@pytest.mark.parametrize("point", [(100, 100), (96, 100), (104, 108), (125, 100), (150, 100)])
def test_a_retreat_point_in_its_sight_or_behind_it_does_not_lead_us_back(point: Cell) -> None:
    # Seen live: at the point it left it by three cells and was led back, again and again.
    field = Field({"lock_map": {**GROUND["lock_map"], "retreat_point": list(point)}}, (107, 100))
    first = field.apart([field.cell])
    away = field.run(6)
    assert field.apart(away) >= first, "never nearer than it was"
    assert square_distance(field.cell, (107, 100)) > SIGHT


def test_a_retreat_point_out_of_its_sight_is_where_it_goes() -> None:
    field = Field({"lock_map": {**GROUND["lock_map"], "retreat_point": [70, 100]}}, (107, 100))
    field.step()
    assert field.going is not None and field.going.args["x"] < 100 == field.going.args["y"]
    field.run(5)
    assert field.apart(field.trail) >= 7 and square_distance(field.cell, (107, 100)) > SIGHT
