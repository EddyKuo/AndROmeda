"""Which ground for money, for whom only the money is missing (265 §5.12, 152 §5).

The routes name a dozen of them. rules.grounds reckons what each brings an hour to this character as it is now, and of
the best few each character takes one of its own: seen live, eight that saved for their rebirth stood in the first
floor of the cave of Payon at once, hunted it empty and walked from one point to the next. When far fewer fall than
there should, that ground is left alone for a while, and the next best gets its turn.
"""

from __future__ import annotations

from collections.abc import Sequence
from zlib import crc32

from ro_agent.behavior import ground_risk
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import areas
from ro_agent.config.routes import MONEY, Stage
from ro_agent.rules import grounds
from ro_agent.rules.grounds import Yield

MINUTE, HOUR = 60_000, 3_600_000
# Between two frames no more than that counts as hunting.
LOOK_MS = 2_000


def richest(s: Situation, stages: Sequence[Stage]) -> Stage | None:
    """The one for this character. None: nothing is known of any of them, or of us."""
    known = [(stage, hour) for stage in stages if (hour := ground_risk.for_money(s, stage.map)) is not None]
    for fits in (_soft_and_full, _full, _any):
        if found := [(stage, grounds.surely(hour)) for stage, hour in known if fits(s, stage, hour)]:
            break
    else:
        return None
    # Of those that bring this share of the best one each character has its own. The ledger is right within a factor of
    # 1.3 (152 §4): what lies closer together than that it cannot tell apart.
    most, as_good = max(brings for _, brings in found), s.config.when_poor.as_good_pct / 100
    good = [stage for stage, brings in found if brings >= most - (1 - as_good) * abs(most)]
    plan, seen = s.profile.training, s.memory.training
    names = {stage.name: stage for stage in good}
    for name in (seen.wanted, plan.current if plan is not None else None):
        if name in names:
            # No way for a few Zeny more.
            return names[name]
    # Always the same one for the same character, whatever else is on the list.
    return max(good, key=lambda stage: crc32(f"{s.me.name}@{stage.map}".encode()))


def pays_as_well(s: Situation, stage: Stage, earner: Stage) -> bool:
    """The ground that the player has named, against the one that we would choose."""
    mine, best = (ground_risk.for_money(s, one.map) for one in (stage, earner))
    as_good = s.config.when_poor.as_good_pct / 100
    return mine is not None and best is not None and grounds.surely(mine) >= as_good * grounds.surely(best)


def _soft_and_full(s: Situation, stage: Stage, hour: Yield) -> bool:
    # For money nobody dies, as long as there is one like that.
    return hour.danger <= s.config.when_poor.deaths_an_hour and _full(s, stage, hour)


def _full(s: Situation, stage: Stage, hour: Yield) -> bool:
    return not is_empty(s, stage.name)


def _any(s: Situation, stage: Stage, hour: Yield) -> bool:
    return True


def is_empty(s: Situation, step: str | None) -> bool:
    return step is not None and s.now < s.memory.training.empty.get(step, 0)


def watch(s: Situation) -> None:
    """In every frame: does enough fall on the ground for money? What is reckoned is right within a third; when far less
    falls, others are at it (``when_poor.watch_min``, ``few_kills_pct`` and ``empty_rest_min``)."""
    rule = s.config.when_poor
    plan, seen, kills = s.profile.training, s.memory.training, s.context.counters.get("kills", 0)
    since, seen.looked_ms = seen.looked_ms, s.now
    if plan is None or plan.current is None or not plan.current.endswith(MONEY) or seen.stage != plan.current:
        seen.hunted_ms, seen.kills_before = 0, kills
        return
    if s.memory.town.trip is not None or not areas.on_ground(s) or s.me.sitting:
        return
    seen.hunted_ms += min(LOOK_MS, max(0, s.now - since))
    if seen.hunted_ms < rule.watch_min * MINUTE:
        return
    ground = areas.ground(s)
    hour = ground_risk.for_money(s, ground.map) if ground is not None else None
    killed = kills - seen.kills_before
    if hour is not None and 100 * killed < rule.few_kills_pct * hour.kills_h * seen.hunted_ms / HOUR:
        seen.empty[plan.current] = s.now + rule.empty_rest_min * MINUTE
    seen.hunted_ms, seen.kills_before = 0, kills
