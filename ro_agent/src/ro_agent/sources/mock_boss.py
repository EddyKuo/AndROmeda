"""A boss in the made-up game: it casts, leaves burning ground behind, and may be gone from one moment to the next."""

from __future__ import annotations

from dataclasses import dataclass, field, replace

from ro_agent.engine import events
from ro_agent.engine.types import ActionKind, Cell, Frame, Hazard, Intent
from ro_agent.rules.geometry import square_distance
from ro_agent.sources.mock_world import Extra, MockWorld, Monster

STORM_GUST, KYRIE = 89, 73
EFST_KYRIE = 19
POOL_MS = 3_000


@dataclass(slots=True)
class Spell:
    # From the start of the world.
    at_ms: int
    cast_ms: int
    skill_id: int = STORM_GUST
    reach: int = 5
    damage: int = 400
    # On the cell we stand on when it starts, not on the boss.
    on_us: bool = True


@dataclass
class Boss(Extra):
    monster: Monster
    spells: list[Spell] = field(default_factory=list)
    casting: tuple[Spell, Cell, int] | None = None
    hazards: list[tuple[int, Hazard]] = field(default_factory=list)

    def advance(self, world: MockWorld) -> None:
        self.hazards = [(until, hazard) for until, hazard in self.hazards if until > world.now_ms]
        here = self.monster in world.monsters
        if self.casting is not None:
            spell, cell, ends = self.casting
            if not here:
                self.casting = None
            elif world.now_ms >= ends:
                self.casting = None
                self._land(world, spell, cell)
        if any(hazard.cell == world.me.cell for _, hazard in self.hazards) and world.me.alive:
            world.hurt(5, self.monster)
        due = [spell for spell in self.spells if spell.at_ms <= world.now_ms - world.started_ms]
        if due and self.casting is None and here and world.me.cell is not None:
            self.spells.remove(due[0])
            cell = world.me.cell if due[0].on_us else self.monster.cell
            self.casting = due[0], cell, world.now_ms + due[0].cast_ms
            world.tell("CastStarted", None, source=self.monster.key, skill_id=due[0].skill_id, x=cell[0], y=cell[1])

    def _land(self, world: MockWorld, spell: Spell, cell: Cell) -> None:
        if world.me.cell is not None and square_distance(world.me.cell, cell) <= spell.reach and world.me.alive:
            held = EFST_KYRIE in (world.me.statuses or ())
            world.me = replace(world.me, statuses=tuple(s for s in world.me.statuses or () if s != EFST_KYRIE))
            world.hurt(0 if held else spell.damage, self.monster)
        for dx in (-1, 0, 1):
            for dy in (-1, 0, 1):
                there = (cell[0] + dx, cell[1] + dy)
                hazard = Hazard(f"p:{there[0]}:{there[1]}", there, spell.skill_id, self.monster.key, True)
                self.hazards.append((world.now_ms + POOL_MS, hazard))

    def slip_away(self, world: MockWorld, cell: Cell) -> None:
        """It teleports: out of sight here, and under a new key wherever it turns up."""
        self.casting = None
        world.monsters.remove(self.monster)
        world.tell(events.UNIT_LOST, self.monster.key, reason="teleported")
        self.monster.cell, self.monster.angry, self.monster.bitten_ms = cell, False, None
        world.add(self.monster)

    def answer(self, world: MockWorld, intent: Intent) -> None:
        if intent.kind is ActionKind.CAST_UNIT and intent.args.get("skill_id") == KYRIE:
            world.me = replace(world.me, statuses=tuple(sorted({*(world.me.statuses or ()), EFST_KYRIE})))

    def fill(self, world: MockWorld, frame: Frame) -> Frame:
        units = []
        for unit in frame.units:
            if unit.key == self.monster.key:
                unit = replace(unit, boss=True)
                if self.casting is not None:
                    spell, cell, ends = self.casting
                    unit = replace(unit, casting=True, cast_skill=spell.skill_id, cast_cell=cell, cast_ends_at_ms=ends)
            units.append(unit)
        return replace(frame, units=tuple(units), hazards=tuple(hazard for _, hazard in self.hazards))
