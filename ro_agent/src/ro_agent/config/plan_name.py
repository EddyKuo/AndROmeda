"""The name that settings are loaded by: ``全自動＠弓箭單人練功7＋轉職獵人4002：瑪哪樹枝1``.

It begins with the plan as the player calls it. Whoever looks something up that the player wrote for a plan, or asks
whether it is this one, goes by ``plan_of`` and never by the whole name.
"""

from __future__ import annotations

from dataclasses import dataclass
from typing import Self

# Between the name of the plan and that of the step.
MARK = "＠"
# "弓箭單人練功＋獸人英雄": fighting by the route, at the place of the boss.
WITH = "＋"
# Behind the step of the route: hunting the materials for a job change.
GATHER = f"{WITH}轉職"
# The same for a quest that is done for its experience (presets/exp_quests.json) or for a skill (skill_quests.json).
TASK = f"{WITH}任務"


@dataclass(frozen=True, slots=True)
class PlanName:
    # As the player wrote it.
    plan: str
    # Of the training route. Empty: the plan alone.
    stage: str = ""
    # GATHER or TASK with what stands behind it. Empty: nothing is fetched for a quest.
    errand: str = ""

    @classmethod
    def parse(cls, name: str) -> Self:
        plan, mark, rest = name.rpartition(MARK)
        if not mark:
            return cls(name)
        at = min((found for word in (GATHER, TASK) if (found := rest.find(word)) >= 0), default=len(rest))
        return cls(plan, rest[:at], rest[at:])

    def __str__(self) -> str:
        return f"{self.plan}{MARK}{self.stage}{self.errand}" if self.stage or self.errand else self.plan

    @property
    def sought(self) -> str:
        """What stands behind GATHER or TASK."""
        return self.errand.removeprefix(GATHER).removeprefix(TASK)


def plan_of(name: str) -> str:
    return PlanName.parse(name).plan
