"""Skills cast on the ground or around oneself that hurt nobody: the server says nothing of it, and neither does the
ticket name the monster that was meant."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

import pytest
from engine_fakes import ARROW, Plans, damage, item, me, monster, profile, ticket
from fight_fakes import args, kind, spell

from ro_agent.engine.types import ActionKind, Cell, GameEvent, SkillTarget, Ticket, TicketState

GROUND, SELF = SkillTarget.GROUND, SkillTarget.SELF
MAGNUM, SHOWER, HEAVENS_DRIVE = 7, 47, 91
SAFETY_WALL, FIRE_WALL, METEOR, VERMILION, STORM_GUST, LAND_MINE, PSYCHIC_WAVE = 12, 18, 83, 85, 89, 116, 2449
BLUE_GEM, TRAP = 717, 1065
CASTS = (ActionKind.CAST_GROUND, ActionKind.CAST_UNIT)
STEP_MS, CAST_MS = 100, 500
FOE = "10:1"


class Ground:
    """One monster that nothing kills, and a skill that takes half a second. ``shows_ms``: so long after the skill went
    off the monster is hurt; None: never."""

    def __init__(self, skill_id: int, target: SkillTarget, shows_ms: int | None = None, answered: bool = True) -> None:
        lock_map = {"map": "prt_fild08", "waypoints": [[60, 100], [140, 100]], "give_up_after_misses": 8}
        # From where it stands it needs no step.
        combat = {"basic_attack_fallback": False, "preferred_distance": 7, "max_distance": 9}
        rules = {"attack_skills": [{"skill": skill_id}], "combat": combat}
        self.plans = Plans(profile({"lock_map": lock_map, "safety": {"keep_going": True}, **rules}))
        self.skill = spell(skill_id, target, sp_cost=1, splash_cells=2)
        self.shows_ms, self.answered = shows_ms, answered
        self.now, self.casts = 0, 0
        self.foe: Cell | None = (102, 100)
        self.goes: dict[int, Cell | None] = {}
        self.under_way: Ticket | None = None
        self.blows: list[int] = []
        self.missed = 0

    def run(self, seconds: int) -> None:
        for _ in range(seconds * 1_000 // STEP_MS):
            self.step()

    def step(self) -> None:
        told: tuple[Ticket, ...] = ()
        if self.under_way is not None and self.now >= self.under_way.created_ms + CAST_MS:
            told, self.under_way = (self._end(self.under_way),), None
            self.foe = self.goes.get(self.casts, self.foe)
            if self.shows_ms is not None:
                self.blows.append(self.now + self.shows_ms)
        out = self.plans.see(
            now_ms=self.now,
            own=me(job_id=9, max_sp=500, sp=500),
            units=() if self.foe is None else (monster(FOE, self.foe),),
            skills=(self.skill,),
            bag=(item(BLUE_GEM, 500), item(TRAP, 500), item(ARROW, 500, equipped=True)),
            open_tickets=(self.under_way,) if self.under_way else (),
            tickets=told,
            events=self._hurt(),
        )
        self.missed = max(self.missed, self.plans.planner._memory.misses.get(FOE, 0))
        if self.under_way is None and kind(out) in CASTS:
            self.casts += 1
            self.under_way = ticket(kind(out) or CASTS[0], TicketState.SENT, f"c{self.casts}", self.now, **args(out))
        self.now += STEP_MS

    def _end(self, done: Ticket) -> Ticket:
        if self.answered:
            return replace(done, state=TicketState.CONFIRMED, updated_ms=self.now)
        return replace(done, state=TicketState.REJECTED, updated_ms=self.now, reason="Timeout: no answer")

    def _hurt(self) -> tuple[GameEvent, ...]:
        due = [at for at in self.blows if at <= self.now]
        self.blows = [at for at in self.blows if at > self.now]
        return tuple(damage("self", FOE, 10, at, seq) for seq, at in enumerate(due, 1))

    @property
    def given_up(self) -> str | None:
        return self.plans.planner._memory.why_suspended(f"unit:{FOE}")


@pytest.mark.parametrize(("skill_id", "target"), [(SHOWER, GROUND), (HEAVENS_DRIVE, GROUND), (MAGNUM, SELF)])
def test_what_is_never_hurt_is_given_up(skill_id: int, target: SkillTarget) -> None:
    """Immune, or behind a wall that only the server knows of: 1200 casts in ten minutes, and it went on."""
    ground = Ground(skill_id, target)
    ground.run(10)
    assert 8 <= ground.casts <= 11 and "沒有命中" in str(ground.given_up)


@pytest.mark.parametrize(("skill_id", "target"), [(HEAVENS_DRIVE, GROUND), (MAGNUM, SELF)])
def test_what_the_server_does_not_answer_is_given_up_sooner(skill_id: int, target: SkillTarget) -> None:
    ground = Ground(skill_id, target, answered=False)
    ground.run(20)
    assert ground.casts == 3 and "沒有命中" in str(ground.given_up)


@pytest.mark.parametrize("shows_ms", [0, 100, 600])
@pytest.mark.parametrize(("skill_id", "target"), [(HEAVENS_DRIVE, GROUND), (MAGNUM, SELF)])
def test_a_blow_that_shows_a_little_later_is_one(skill_id: int, target: SkillTarget, shows_ms: int) -> None:
    ground = Ground(skill_id, target, shows_ms)
    ground.run(60)
    assert ground.casts > 80 and ground.given_up is None


@pytest.mark.parametrize(
    "skill_id", [SAFETY_WALL, FIRE_WALL, METEOR, VERMILION, STORM_GUST, LAND_MINE, PSYCHIC_WAVE, 987_654]
)
def test_what_does_not_hurt_at_once_says_nothing(skill_id: int) -> None:
    """Walls, traps and storms; and what is not in the table."""
    ground = Ground(skill_id, GROUND)
    ground.run(60)
    assert ground.casts > 10 and ground.given_up is None and ground.missed == 0


def test_who_walked_away_from_it_was_not_missed() -> None:
    ground = Ground(HEAVENS_DRIVE, GROUND)
    # Each time it is gone from there before the spell is out.
    ground.goes = {n: (102, 100) if n % 2 else (102, 106) for n in range(1, 200)}
    ground.foe = (102, 106)
    ground.run(60)
    assert ground.casts > 80 and ground.given_up is None


@pytest.mark.parametrize("target", [GROUND, SELF])
def test_who_was_felled_by_somebody_else_was_not_missed(target: SkillTarget) -> None:
    ground = Ground(HEAVENS_DRIVE if target is GROUND else MAGNUM, target)
    for _ in range(12):
        ground.foe = (102, 100)
        ground.goes = {ground.casts + 1: None}
        ground.run(2)
    assert ground.casts == 12 and ground.given_up is None and ground.missed == 0


def test_a_ticket_that_stays_in_the_list_counts_once() -> None:
    ground = Ground(HEAVENS_DRIVE, GROUND)
    done = ticket(ActionKind.CAST_GROUND, TicketState.CONFIRMED, "c1", 0, skill_id=HEAVENS_DRIVE, x=102, y=100)
    seen: dict[str, Any] = {"own": me(job_id=9), "units": (monster(FOE, (102, 100)),), "skills": (ground.skill,)}
    for now in range(0, 20_000, 100):
        ground.plans.see(now_ms=now, tickets=(done,) if now else (), **seen)
    assert ground.plans.planner._memory.misses == {FOE: 1}


SOUL_EXPANSION, FIRE_BALL, ELDER = 2202, 17, 1377


@pytest.mark.parametrize(("hurts", "other"), [((), True), ((1,), False), ((5,), False)])
def test_a_spell_that_a_kind_takes_nothing_from_makes_room_for_another(hurts: tuple[int, ...], other: bool) -> None:
    """Seen live: a warlock cast ghost at an elder for three minutes, 0 damage each, until its SP was gone. Who has hurt
    that kind before is only out of luck."""
    combat = {"basic_attack_fallback": False, "preferred_distance": 7, "max_distance": 9}
    rules = [{"skill": SOUL_EXPANSION}, {"skill": FIRE_BALL}]
    plans = Plans(profile({"attack_skills": rules, "combat": combat, "safety": {"keep_going": True}}))
    skills = tuple(spell(skill_id, SkillTarget.ENEMY, sp_cost=1) for skill_id in (SOUL_EXPANSION, FIRE_BALL))
    cast: list[Any] = []
    under_way: Ticket | None = None
    for step in range(24):
        now, told, blow = step * 500, (), ()
        if under_way is not None:
            told = (replace(under_way, state=TicketState.CONFIRMED, updated_ms=now),)
            lost = 0 if len(cast) not in hurts and cast[-1] == SOUL_EXPANSION else 900
            hit = damage("self", FOE, lost, now, step, miss=not lost)
            blow, under_way = (replace(hit, data={**hit.data, "skill_id": cast[-1]}),), None
        foe = replace(monster(FOE, (104, 100)), class_id=ELDER)
        out = plans.see(
            now_ms=now, own=me(job_id=9, max_sp=500, sp=500), units=(foe,), skills=skills, tickets=told, events=blow
        )
        if kind(out) in CASTS:
            cast.append(args(out)["skill_id"])
            under_way = ticket(kind(out) or CASTS[0], TicketState.SENT, f"c{len(cast)}", now, **args(out))
    assert cast[:6] == [SOUL_EXPANSION] * 6 and (cast[6:].count(FIRE_BALL) >= 4) is other, cast
