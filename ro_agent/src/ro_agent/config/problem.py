"""What is wrong with the settings, and where. Without the models, so that the generators of the presets can use what
tells of a problem."""

from __future__ import annotations

from collections.abc import Sequence
from dataclasses import dataclass

from ro_agent.engine.types import SourceRef


@dataclass(frozen=True, slots=True)
class Problem:
    message: str
    source: SourceRef | None = None
    # Dotted path of the setting, if there is one.
    path: str | None = None

    def __str__(self) -> str:
        if self.source is None:
            return self.message
        return f"{self.source.file} 第 {self.source.line} 行第 {self.source.column} 欄：{self.message}"


#: The path of a problem with what stands behind the plan in the name that was asked for (config.plan_name).
STEP_IS_GONE = "step"


class ConfigError(Exception):
    """The files were refused. Whatever was loaded before stays in use."""

    def __init__(self, problems: Sequence[Problem]) -> None:
        self.problems = tuple(problems)
        super().__init__("\n".join(str(p) for p in self.problems))

    @property
    def step_is_gone(self) -> bool:
        """The plan has no such step or errand any more. Anything else is wrong with the settings themselves."""
        return any(problem.path == STEP_IS_GONE for problem in self.problems)
