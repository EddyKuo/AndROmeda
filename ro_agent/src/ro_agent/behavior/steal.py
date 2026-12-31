"""Steal (TF_STEAL, 偷竊) and Mug (RG_STEALCOIN, 偷錢): each monster gives once, and nothing on the screen says it has.

The server takes the skill again and again and says no, for the same 10 SP (rathena pc_steal_item, pc_steal_coin). It
says no as well when only the roll was lost, so a few tries are worth it. Gank (RG_SNATCHER) steals by itself with a
plain blow and is told of as a Steal of ours: the pockets are empty after that too.

A rule for one of them among the attack skills switches it on."""

from __future__ import annotations

from collections.abc import Iterator
from dataclasses import dataclass, field
from typing import TYPE_CHECKING, Final

from ro_agent.engine import events
from ro_agent.engine.types import ActionKind, GameEvent, Ticket, TicketState
from ro_agent.rules.conditions import Check

if TYPE_CHECKING:
    from ro_agent.behavior.monsters import Assessed
    from ro_agent.behavior.situation import Situation

STEAL, MUG = 50, 211
THEFTS: Final = frozenset({STEAL, MUG})


@dataclass(slots=True)
class Pockets:
    """By unit and skill, which operations came to nothing, and which units gave what they had."""

    # By their ids: a ticket that is told of again is no new try. No more of them than a unit is tried for, and all are
    # forgotten with the units at the next landing (Memory.pockets).
    tried: dict[tuple[str, int], set[str]] = field(default_factory=dict)
    empty: set[tuple[str, int]] = field(default_factory=set)

    def see_event(self, event: GameEvent) -> None:
        skill_id, target = events.our_skill(event), event.data.get("target")
        if skill_id in THEFTS and isinstance(target, str):
            self.empty.add((target, skill_id))

    def see_refusal(self, ticket: Ticket) -> bool:
        """Whether this was a theft that came to nothing: the skill itself is as good as before."""
        skill_id, target = ticket.args.get("skill_id"), ticket.args.get("target")
        if (
            ticket.kind is not ActionKind.CAST_UNIT
            or ticket.state is not TicketState.REJECTED
            or skill_id not in THEFTS
            or not isinstance(target, str)
            or not (ticket.reason or "").startswith("ServerRefused")
        ):
            return False
        self.tried.setdefault((target, int(str(skill_id))), set()).add(ticket.operation_id)
        return True


def checks(s: Situation, skill_id: int, target: Assessed | None) -> Iterator[Check]:
    if skill_id not in THEFTS or target is None:
        return
    key, pockets = (target.unit.key, skill_id), s.memory.pockets
    # Seen live: among turtles on the way to a shadow of 190,000 HP a stalker tried it five times in five seconds, for
    # the SP of three Back Stabs, and fell from 78 % to 53 % of the HP.
    yield Check("skill", s.memory.quest.foe is None, "SP 要留給任務指定的王")
    # And in a trial against the clock: an assassin cross came in with 85 SP, and 30 went into three thefts from a foe
    # of 120,000 HP, so that none were left for its blows.
    yield Check("skill", not s.memory.quest.arena.inside, "試煉裡先打倒對手")
    # And back from there through the ice cave: 26 tries beside three snowmen, with 900 HP lost each second.
    yield Check("skill", not s.all_sp, "趕路時先脫身，不偷")
    yield Check("skill", target.unit.boss is not True, "王身上偷不到東西")
    yield Check("skill", key not in pockets.empty, "這隻已經偷過了")
    # At two in three for each try, the fourth would be for one monster in 27.
    tries = s.config.combat.steal_tries
    yield Check(
        "skill", len(pockets.tried.get(key, ())) < tries, f"這隻偷了 {tries} 次都沒有得手" if tries else "設定為不偷"
    )
