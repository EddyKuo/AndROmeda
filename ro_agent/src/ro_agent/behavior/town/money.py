"""How much may be spent, by what it is for. The one way in is goods.budget, which knows what a quest has put by.

What it is for decides which of the money that is put by may be touched. The limits of the player come last, whatever it
is for."""

from __future__ import annotations

from enum import Enum, auto

from ro_agent.behavior.situation import BOW_ZENY, Situation
from ro_agent.behavior.town import stock


class For(Enum):
    # What a trip is usually made for: supplies, repairs, wings. Nothing that is put by for something else.
    TRIP = auto()
    # The same, for one purchase now: no more than half of the last one that was over the limit of the game.
    PURCHASE = auto()
    # The plainest bow for who has none: what TRIP holds back for it, and the money for the next job, for without a bow
    # none is earned.
    BOW = auto()
    # The potion for the lesson of a novice: a handful of Zeny that brings the wings for all the time as one.
    LESSON = auto()
    # To be let out of a place without a shop and without a hunt.
    FARE = auto()
    # What the Kafra takes for the storage or for something that she rents out.
    FEE = auto()


# Not from what a quest has put by.
FOR_A_TRIP = (For.TRIP, For.PURCHASE)
# The game cannot refuse what somebody takes in a talk. It pauses the plugin afterwards, so we look at the limits first.
_IN_A_TALK = (For.FARE, For.FEE)


def left(s: Situation, what: For, set_aside: int) -> int:
    """``set_aside``: what the quest for the next job wants us to have, as far as it counts here."""
    zeny = s.me.zeny or 0
    if what in FOR_A_TRIP or what is For.BOW:
        zeny -= s.config.town_service.min_zeny_reserve + set_aside
        zeny -= BOW_ZENY if s.no_bow and what is not For.BOW else 0
        if (over := stock.over_the_goal(s)) is not None:
            # Seen live: 73,460 with 60,000 for a goal, and 27,360 once the next hunt had been bought for.
            zeny = min(zeny, max(over, BOW_ZENY) if what is For.BOW else over)
    return max(0, min([zeny, *_limits(s, what)]))


def limit(s: Situation) -> int | None:
    """What the player lets us spend on one thing now, however much Zeny there is. None: no limit."""
    return min(_limits(s, For.TRIP), default=None)


def _limits(s: Situation, what: For) -> list[int]:
    by_game = s.frame.pay_left if what in _IN_A_TALK else s.frame.pay_once
    found = [] if by_game is None else [by_game]
    if (goal := s.config.goal.max_zeny_spent) and what is not For.FEE:
        # A few Zeny for the storage are no reason to carry everything about once it is spent.
        found.append(goal - s.context.counters.get("zeny_spent", 0))
    if (allowance := s.memory.town.allowance) is not None and what in (For.PURCHASE, For.BOW):
        found.append(allowance)
    return found
