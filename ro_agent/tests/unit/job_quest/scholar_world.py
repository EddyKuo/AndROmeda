"""A mage at Job 50 in a trial, for the quests of the wizard and the sage: magic only, SP that runs out, monsters that
never move and reach far, and some that go out of sight. (``CourseWorld`` lets everybody shoot.)"""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import dataclass, field, replace
from pathlib import Path
from typing import Any

from course_world import PLAN, CourseWorld, Run

from ro_agent.engine.types import Cell, JsonValue, SkillState, SkillTarget, Unit
from ro_agent.rules.geometry import skill_distance, square_distance
from ro_agent.sources.mock_world import BITE_MS, Monster

FIRE_BALL, SOUL, COLD, FIRE, THUNDER, SIGHT = 17, 13, 14, 19, 20, 10
# Skill to its delay afterwards, and what one level of it costs over the first.
AFTER_MS, SP = (
    1_400,
    {FIRE_BALL: (25, 0), SOUL: (18, 0), COLD: (12, 2), FIRE: (12, 2), THUNDER: (12, 2), SIGHT: (10, 0)},
)
MAGE_PLAN = PLAN + "includes: [jobs/mage_bolter.yaml]\n"
# Shown by Sight within this many cells, and for so long.
LIT_CELLS, LIT_MS = 3, 10_000


def cost(skill: int, level: int) -> int:
    first, more = SP[skill]
    return first + more * (level - 1)


def skills(**levels: int) -> list[SkillState]:
    """``skills(FIRE=10)``."""
    found = []
    for name, level in levels.items():
        number = globals()[name]
        target = SkillTarget.SELF if number == SIGHT else SkillTarget.ENEMY
        splash = {FIRE_BALL: 2, SIGHT: LIT_CELLS}.get(number, 0)
        reach = 0 if number == SIGHT else 9
        found.append(SkillState(number, level, target, name, cost(number, level), 0, 0, reach, splash, 0, 0))
    return found


@dataclass
class MageWorld(CourseWorld):
    # Monster to how far it reaches without ever moving.
    rooted: dict[int, int] = field(default_factory=dict)
    # Those that go out of sight as soon as they have been hit once, but not with the light on them.
    shy: frozenset[int] = frozenset()
    # Skill, its level, the monster, and how far off it was.
    cast: list[tuple[int, int, int, int]] = field(default_factory=list)
    # Bites of the rooted ones, and where we stood when something was cast in the trial.
    bitten: int = 0
    lit_ms: int = -LIT_MS
    # HP, SP (in percent) at the beginning of each trial.
    fresh: list[tuple[int, int]] = field(default_factory=list)

    def begin_trial(self, at: int, room: int = 0) -> None:
        me = self.me
        if not room and self.raw["steps"][at]["trial_data"].get("waits"):
            self.fresh.append((100 * (me.hp or 0) // (me.max_hp or 1), 100 * (me.sp or 0) // (me.max_sp or 1)))
        super().begin_trial(at, room)
        if self.quest.job == "Wizard":
            # The script heals whoever goes on to the next room.
            self.me = replace(self.me, hp=self.me.max_hp, sp=self.me.max_sp)

    def _cast(self, args: dict[str, JsonValue]) -> None:
        number, level = args["skill_id"], args["level"]
        assert isinstance(number, int) and isinstance(level, int)
        self.me = replace(
            self.me, sp=(self.me.sp or 0) - cost(number, level), global_ready_at_ms=self.now_ms + AFTER_MS
        )
        if number == SIGHT:
            self.lit_ms = self.now_ms
            return
        target, me = self._monster(args.get("target")), self.me.cell
        if target is None or me is None:
            return
        self.cast.append((number, level, target.class_id, square_distance(me, target.cell)))
        assert skill_distance(me, target.cell) <= 9
        reached = [m for m in self.monsters if square_distance(m.cell, target.cell) <= 2] if number == FIRE_BALL else []
        for monster in reached or [target]:
            if monster in self.monsters:
                self._hit(monster, 60)

    def _monster_turn(self, monster: Monster) -> None:
        reach = self.rooted.get(monster.class_id)
        if reach is None:
            super()._monster_turn(monster)
        elif self.me.cell and square_distance(self.me.cell, monster.cell) <= reach:
            if self.now_ms >= monster.next_bite_ms:
                monster.next_bite_ms = self.now_ms + BITE_MS
                self.bitten += 1
                self.hurt(5, monster)

    def _hidden(self, unit: Unit) -> bool:
        monster = self._monster(unit.key)
        if monster is None or monster.class_id not in self.shy or monster.hp == monster.max_hp:
            return False
        near = self.me.cell is not None and square_distance(self.me.cell, monster.cell) <= LIT_CELLS
        return not (near and self.now_ms - self.lit_ms < LIT_MS)

    def frame(self, index: int) -> Any:
        seen = super().frame(index)
        return replace(seen, units=tuple(unit for unit in seen.units if not self._hidden(unit)))


def mage(folder: Path, file: str, change: Callable[[MageWorld], None] | None = None, **levels: int) -> Run:
    """In the field at Job 50 with these skills, and with half of the SP."""

    def build(world: CourseWorld) -> None:
        assert isinstance(world, MageWorld)
        world.skills = skills(**(levels or {"FIRE": 10, "COLD": 5, "THUNDER": 4, "FIRE_BALL": 10, "SIGHT": 1}))
        world.me = replace(world.me, sp=350, max_sp=700, attack_range=1)
        if change is not None:
            change(world)

    return Run(folder, file, 0, build, plan=MAGE_PLAN, world=MageWorld)


def world_of(run: Run) -> MageWorld:
    assert isinstance(run.world, MageWorld)
    return run.world


def nearest_to(cells: list[Cell], cell: Cell) -> int:
    return min(square_distance(cell, other) for other in cells)
