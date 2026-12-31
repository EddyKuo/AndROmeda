"""A map of which nothing is known but its name: it is looked at step by step, and not the same part over and over."""

from __future__ import annotations

from collections import deque
from dataclasses import dataclass, replace
from typing import Any

import pytest
from engine_fakes import Plans, me, profile, ticket
from fight_fakes import args, kind, rejected

from ro_agent.engine.types import ActionKind, Cell, Decision, Ticket, TicketState

ONLY_THE_NAME: dict[str, Any] = {"lock_map": {"map": "yggdrasil01", "waypoints": []}}
STEP_MS = 150


@dataclass(frozen=True)
class Ground:
    """A corridor of that length, a way up out of it, and the next room at its end."""

    length: int
    exit_x: int
    up: int

    def __contains__(self, cell: Cell) -> bool:
        (x, y), room = cell, 101 + self.up
        return (
            (100 <= x <= 100 + self.length and 99 <= y <= 101)
            or (abs(x - self.exit_x) <= 1 and 99 <= y <= room)
            or (abs(x - self.exit_x) <= 30 and room <= y <= room + 39)
        )


class Leaves:
    """The game walks to a cell that a way of so many steps leads to, and refuses all others."""

    def __init__(self, ground: Ground, start: int) -> None:
        self.plans, self.now, self.asked = Plans(profile(ONLY_THE_NAME)), 0, 0
        self.ground = ground
        self.cell: Cell = (start, 100)
        self.way: list[Cell] = []
        self.going: Ticket | None = None
        self.told: tuple[Ticket, ...] = ()

    def path(self, goal: Cell) -> list[Cell] | None:
        before: dict[Cell, Cell] = {self.cell: self.cell}
        todo = deque([self.cell])
        while todo and goal not in before and goal in self.ground:
            x, y = cell = todo.popleft()
            for dx in (-1, 0, 1):
                for dy in (-1, 0, 1):
                    if (to := (x + dx, y + dy)) in self.ground and to not in before:
                        before[to] = cell
                        todo.append(to)
        if goal not in before:
            return None
        way = [goal]
        while way[-1] != self.cell:
            way.append(before[way[-1]])
        return way[-2::-1]

    def step(self) -> Decision:
        if self.going is not None:
            if self.way:
                self.cell = self.way.pop(0)
            if not self.way:
                self.told, self.going = (replace(self.going, state=TicketState.CONFIRMED, updated_ms=self.now),), None
        out = self.plans.see(
            now_ms=self.now,
            own=me(cell=self.cell, map="yggdrasil01"),
            units=(),
            open_tickets=(self.going,) if self.going else (),
            tickets=self.told,
            bag=(),
        )
        self.told = ()
        self.do(out)
        self.now += STEP_MS
        return out

    def do(self, out: Decision) -> None:
        if out.intent is None or kind(out) is not ActionKind.MOVE_TO:
            return
        self.asked += 1
        wanted, name = args(out), f"t{self.asked}"
        way = self.path((wanted["x"], wanted["y"]))
        if way is None or len(way) > wanted.get("max_steps", 17):
            self.told = (rejected(ActionKind.MOVE_TO, name, self.now, "NoPath", **wanted),)
        elif way:
            self.way, self.going = way, ticket(ActionKind.MOVE_TO, TicketState.SENT, name, self.now, **wanted)


@pytest.mark.parametrize(
    ("ground", "start"),
    [
        (Ground(60, 115, 40), 156),
        (Ground(60, 115, 40), 104),
        (Ground(70, 121, 45), 104),
        (Ground(70, 121, 45), 135),
        (Ground(90, 145, 44), 186),
    ],
)
def test_out_of_a_long_corridor_into_the_next_room(ground: Ground, start: int) -> None:
    """Seen live on a leaf of Yggdrasil: 340 seconds up and down one corridor, "to where we have not been"."""
    world = Leaves(ground, start)
    while world.now < 120_000 and world.cell[1] < 110 + ground.up:
        world.step()
    assert world.cell[1] >= 110 + ground.up
