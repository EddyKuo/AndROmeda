"""What did not work out is put aside, and tried again later: after some time, or some levels higher.

One way to remember that. For how long, and with what it is forgotten (behavior.until), is said where it is put aside:
each of those times was found by trying."""

from __future__ import annotations

from collections.abc import Hashable
from dataclasses import dataclass, field, replace

LATER = "晚一點再試"


@dataclass(frozen=True, slots=True)
class Rest:
    until_ms: int = 0
    # Not below this Base level.
    level: int = 0
    # How often in a row, for whoever waits longer each time.
    times: int = 0
    why: str = ""


NONE = Rest()


@dataclass(slots=True)
class Rests[K: Hashable]:
    of: dict[K, Rest] = field(default_factory=dict)

    def about(self, key: K) -> Rest:
        """For whoever has a rule of its own."""
        return self.of.get(key, NONE)

    def why_not(self, key: K, now: int, level: int | None = None) -> str:
        """Empty: it may be tried."""
        rest = self.of.get(key)
        if rest is None or (now >= rest.until_ms and (level is None or level >= rest.level)):
            return ""
        return rest.why or LATER

    def put_off(self, key: K, *, until_ms: int | None = None, level: int | None = None, why: str = "") -> None:
        """What is not said stays: a quest that took too long is not less hard for that."""
        was = self.about(key)
        self.of[key] = Rest(
            was.until_ms if until_ms is None else until_ms, was.level if level is None else level, was.times, why
        )

    def once_more(self, key: K) -> int:
        """It did not work out, and that for the how many-th time."""
        was = self.about(key)
        self.of[key] = replace(was, times=was.times + 1)
        return was.times + 1

    def clear(self, key: K) -> None:
        self.of.pop(key, None)

    def ends(self) -> dict[K, int]:
        return {key: rest.until_ms for key, rest in self.of.items() if rest.until_ms}

    def levels(self, above: int = 0) -> dict[K, int]:
        """Those that wait for a level above this one."""
        return {key: rest.level for key, rest in self.of.items() if rest.level > above}
