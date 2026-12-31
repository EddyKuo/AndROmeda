"""偷竊: a monster gives once, a try that fails is nothing to rest for, and neither is a blow in vain."""

from __future__ import annotations

from dataclasses import replace

from engine_fakes import Plans, me, monster, profile, ticket
from fight_fakes import args, kind, reasons, situation, spell

from ro_agent.behavior.job_quest import beset
from ro_agent.behavior.monsters import assess
from ro_agent.engine.types import ActionKind, Decision, GameEvent, Intent, SkillTarget, Ticket, TicketState

STEAL = 50
FOE, NEXT = "10:1", "11:1"


class Thief:
    """At the side of a monster that lives on. ``wins``: the try at which the server lets us have something."""

    def __init__(self, wins: int | None = None) -> None:
        lock_map = {"map": "prt_fild08", "waypoints": [[60, 100], [140, 100]], "give_up_after_misses": 3}
        rules = {"attack_skills": [{"skill": STEAL}], "safety": {"keep_going": True}}
        self.plans = Plans(profile({"lock_map": lock_map, **rules}))
        self.wins, self.now, self.tries, self.key = wins, 0, 0, FOE
        self.under_way: Ticket | None = None

    def hear(self, *told: Ticket) -> None:
        """What came of earlier tries, while nothing is asked for."""
        self.plans.planner.see(told, self.now)
        self.now += 1000

    def step(self, *events: GameEvent) -> Decision:
        told: tuple[Ticket, ...] = ()
        if self.under_way is not None:
            done, self.under_way = self.under_way, None
            if self.tries == self.wins:
                told = (replace(done, state=TicketState.CONFIRMED, updated_ms=self.now),)
                events = (*events, stolen(self.key, self.now))
            else:
                told = (
                    replace(done, state=TicketState.REJECTED, updated_ms=self.now, reason="ServerRefused: cause 0"),
                )
        out = self.plans.see(
            now_ms=self.now,
            own=me(job_id=6, sp=500, max_sp=500),
            units=(monster(self.key, (101, 100)),),
            skills=(spell(STEAL, SkillTarget.ENEMY, sp_cost=10, range_cells=1),),
            tickets=told,
            events=events,
        )
        if kind(out) is ActionKind.CAST_UNIT:
            self.tries += 1
            self.under_way = ticket(ActionKind.CAST_UNIT, TicketState.SENT, f"c{self.tries}", self.now, **args(out))
        self.now += 700
        return out


def refused(operation: str, at_ms: int) -> Ticket:
    """A theft from the first monster that came to nothing."""
    asked = ticket(ActionKind.CAST_UNIT, TicketState.REJECTED, operation, at_ms, skill_id=STEAL, target=FOE)
    return replace(asked, updated_ms=at_ms + 500, reason="ServerRefused: cause 0")


def stolen(key: str, at_ms: int) -> GameEvent:
    return GameEvent(at_ms + 1, "SkillUsed", at_ms, None, {"source": "self", "skill_id": STEAL, "target": key})


def test_once_it_has_given_it_is_struck_and_no_more_robbed() -> None:
    thief = Thief(wins=2)
    seen = [thief.step() for _ in range(8)]
    assert thief.tries == 2
    assert "已經偷過了" in reasons(seen[-1])
    thief.key = NEXT
    thief.step()
    assert thief.tries == 3


def test_after_three_tries_in_vain_it_is_let_be_and_the_next_is_tried_at_once() -> None:
    """Without this the third refusal put the skill aside for three minutes, and with it all monsters of that time."""
    thief = Thief()
    seen = [thief.step() for _ in range(8)]
    assert thief.tries == 3
    assert "偷了 3 次" in reasons(seen[-1])
    assert thief.plans.planner._memory.why_suspended(f"unit:{FOE}") is None
    thief.key = NEXT
    thief.step()
    assert thief.tries == 4


def test_a_refusal_told_again_beside_another_is_still_one_try() -> None:
    """Only the last one counted was known: two of them made each other new again in each frame."""
    thief = Thief()
    first, second = refused("c1", 0), refused("c2", 700)
    for told in ((first,), (first, second), (first, second), (), (first, second)):
        thief.hear(*told)
    assert "偷了" not in reasons(thief.step()) and thief.tries == 1
    thief.hear(first, second, refused("c3", 1400))
    out = thief.step()
    assert "偷了 3 次" in reasons(out) and thief.tries == 1


def test_what_a_blow_has_stolen_by_itself_is_not_asked_for_again() -> None:
    """Gank tells of itself as a Steal."""
    thief = Thief()
    out = thief.step(stolen(FOE, 0))
    assert thief.tries == 0 and "已經偷過了" in reasons(out)


def test_on_a_way_full_of_monsters_nobody_is_robbed() -> None:
    """Seen live: 26 tries beside three snowmen that took 900 HP a second."""
    plan = profile({"attack_skills": [{"skill": STEAL}]})
    foe = monster(FOE, (101, 100), attacking_us=True)
    known = (spell(STEAL, SkillTarget.ENEMY, sp_cost=10, range_cells=1),)
    s = situation(plan, own=me(job_id=6, sp=500, max_sp=500), units=(foe,), skills=known)
    s.monsters, s.on_us = assess(s.frame, plan, {}), frozenset({FOE})
    out = beset.fight_back(s, "路上")
    assert isinstance(out, Intent) and out.kind is ActionKind.ATTACK, out


def test_on_the_way_to_the_boss_of_a_quest_nobody_is_robbed() -> None:
    thief = Thief()
    thief.plans.planner._memory.quest.foe = 2076
    out = thief.step()
    assert thief.tries == 0 and "任務指定的王" in reasons(out)


def test_in_a_trial_nobody_is_robbed() -> None:
    """Seen live: 30 of 85 SP went into three thefts from the foe of a trial, and it was struck by hand."""
    thief = Thief()
    thief.plans.planner._memory.quest.arena.inside = True
    out = thief.step()
    assert thief.tries == 0 and "試煉裡先打倒對手" in reasons(out)
