"""Who has a claim on a thing: the quest that is being done, the jobs still to come, the gear list, the quest for a
skill, and the player who gathers it (``goal.stock``). Whoever picks up, sells, eats, brews, makes arrows, refines or
puts cards into something asks here, so that none of them forgets one (265 §5.39). Before that each asked its own two or
three of the five: what the player gathered was not sold, but made into arrows.

Each claim stands for itself: one thing may do for two of them, or be handed over to the first. So they are neither
added up nor is the highest number taken, but where all of them take theirs for good (``given_away``). Whoever asks says
which ones matter to him, and counts himself what there is: the storage is known only as it was when it was last open.
"""

from __future__ import annotations

from collections.abc import Mapping
from dataclasses import dataclass
from enum import StrEnum

from ro_agent.behavior import wishes
from ro_agent.behavior.job_quest import progress, untaught
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import stock


class Who(StrEnum):
    """In the order in which a reason is given, with the words that the player reads."""

    # Of the quest that is being done, or of a story that waits: it stays in the bag, and may be worn.
    QUEST = "任務要用"
    # For the others the storage will do as well.
    LIST = "裝備清單要的東西用它做"
    JOB = "轉職任務要用"
    GOAL = "要存到目標數量（stock）的"
    SKILL = "技能任務要用"


@dataclass(frozen=True, slots=True)
class Claim:
    who: Who
    # So many are asked for. None: that is not known, so all of it.
    many: int | None = None


@dataclass(frozen=True, slots=True)
class Claims:
    """As they are now. A quest may go on within a look, so nobody keeps this for later."""

    s: Situation
    now: frozenset[int]
    counted: tuple[tuple[Who, Mapping[int, int]], ...]

    def on(self, item_id: int) -> tuple[Claim, ...]:
        found = [Claim(who, many[item_id]) for who, many in self.counted if item_id in many]
        if item_id in self.now:
            found.append(Claim(Who.QUEST))
        if stock.is_wanted(self.s, item_id):
            # Also what is more than the player wants: nobody else says what becomes of that.
            found.append(Claim(Who.GOAL))
        return tuple(sorted(found, key=lambda claim: ORDER[claim.who]))

    def __contains__(self, item_id: int) -> bool:
        """Not to be used up."""
        return bool(self.on(item_id))


ORDER = {who: at for at, who in enumerate(Who)}


def of(s: Situation, *, now: bool = True) -> Claims:
    """``now``: also ``Who.QUEST``."""
    counted = (Who.LIST, wishes.reserve(s)), (Who.JOB, progress.many_later(s)), (Who.SKILL, untaught.reserve(s))
    return Claims(s, progress.keeps(s) if now else frozenset(), counted)


def given_away(s: Situation, item_id: int) -> int:
    """So many will be handed over for good: to the quests of the jobs to come and to the one for a skill, each of which
    takes its own."""
    return progress.many_later(s).get(item_id, 0) + untaught.reserve(s).get(item_id, 0)
