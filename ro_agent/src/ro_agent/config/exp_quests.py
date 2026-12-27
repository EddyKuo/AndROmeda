"""Hunting quests that are done again and again for their experience: presets/exp_quests.json, made by
tools/datagen/build_agent_exp_quests.py from ro_agent/exp_quests/*.yaml. ``exp_quests`` turns them on (265 §5.21).

They have the shape of the job quests, with a ``Reward``, and the same engine does them. Which one is worth it and when
is for behavior/job_quest/offers.py.
"""

from __future__ import annotations

import json
from collections.abc import Mapping
from dataclasses import dataclass, field
from functools import lru_cache
from pathlib import Path
from typing import Any

from ro_agent.config.job_quests import JobQuest, from_data

NAME = "exp_quests.json"
LABEL = f"presets/{NAME}"


@dataclass(frozen=True, slots=True)
class ExpQuests:
    known: Mapping[str, JobQuest] = field(default_factory=dict)
    # Monster id to its level and what it gives.
    mobs: Mapping[int, tuple[int, int]] = field(default_factory=dict)
    # And to its element, as the settings name it.
    elements: Mapping[int, str] = field(default_factory=dict)
    # And to its HP and its attack.
    bodies: Mapping[int, tuple[int, int]] = field(default_factory=dict)
    # Its level less ours, to what is left of that in percent; the lowest first (rathena db/re/level_penalty.yml).
    penalty: tuple[tuple[int, int], ...] = ()

    def share(self, difference: int) -> float:
        """From 3 levels up the next lower step counts, below that the next higher (rathena mob.cpp)."""
        best = 100
        for step, rate in self.penalty:
            if 0 < step <= difference:
                best = rate
            elif difference <= step < 0:
                return rate / 100
        return best / 100

    def only(self, maps: frozenset[str]) -> ExpQuests:
        """Those whose monsters are there."""
        found = {name: q for name, q in self.known.items() if q.reward is not None and q.reward.map in maps}
        return ExpQuests(found, self.mobs, self.elements, self.bodies, self.penalty) if found else ExpQuests()

    def to_data(self) -> dict[str, Any]:
        return {
            "quests": [quest.data for quest in self.known.values()],
            "mobs": {
                str(mob): [*row, self.elements.get(mob, ""), *self.bodies.get(mob, (0, 0))]
                for mob, row in self.mobs.items()
            },
            "penalty": [list(row) for row in self.penalty],
        }

    @classmethod
    def from_data(cls, data: Mapping[str, Any]) -> ExpQuests:
        return cls(
            {quest.name: quest for quest in map(from_data, data["quests"])},
            {int(mob): (level, exp) for mob, (level, exp, *_) in data["mobs"].items()},
            {int(mob): element for mob, (_, _, element, *_) in data["mobs"].items()},
            {int(mob): (hp, attack) for mob, (*_, hp, attack) in data["mobs"].items()},
            tuple((step, rate) for step, rate in data["penalty"]),
        )


@lru_cache(maxsize=4)
def read(presets: Path) -> ExpQuests:
    file = presets / NAME
    return ExpQuests.from_data(json.loads(file.read_text(encoding="utf-8"))) if file.is_file() else ExpQuests()
