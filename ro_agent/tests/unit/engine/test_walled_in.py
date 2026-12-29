"""A small piece of ground with no way out: what can be reached in there is fought, and what cannot is left."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

import pytest
from engine_fakes import Plans, me, monster, profile, ticket
from fight_fakes import args, kind, rejected, spell

from ro_agent.behavior.escape import TELEPORT
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.movement import MAX_FAILURES
from ro_agent.engine.types import ActionKind, Cell, Decision, SkillTarget, Ticket, TicketState
from ro_agent.rules.geometry import square_distance, towards

# The mage of the plans: no blow by hand, seven cells off.
MAGE: dict[str, Any] = {
    "lock_map": {"map": "prt_fild08", "waypoints": [[40, 100], [160, 100]]},
    "attack_skills": [{"skill": 19}],
    "combat": {"preferred_distance": 7, "max_distance": 9, "basic_attack_fallback": False},
}
# No wing in the bag and Teleport not learned: it looks for a flight and does not get one.
FLIES = {"teleport_search": {"enabled": True, "after_sec": 2, "use_wings": True}}
GOES_ON = {"safety": {"keep_going": True, "retry_times": 20}}
CELL_MS, STEP_MS = 150, 50


class Pit:
    """Ground as far as ``reach`` cells from the middle and nothing beyond. A cast fells what it is aimed at."""

    def __init__(self, config: dict[str, Any], reach: int) -> None:
        self.plans = Plans(profile(config))
        self.reach, self.now, self.asked = reach, 0, 0
        self.cell: Cell = (100, 100)
        self.foes: dict[str, Cell] = {}
        self.going: Ticket | None = None
        self.told: tuple[Ticket, ...] = ()
        self.up_to: list[str] = []
        self.felled: list[str] = []

    def step(self) -> Decision:
        if self.going is not None and self.now % CELL_MS == 0:
            goal = (self.going.args["x"], self.going.args["y"])
            self.cell = towards(self.cell, goal, 1)
            if self.cell == goal:
                self.told, self.going = (replace(self.going, state=TicketState.CONFIRMED, updated_ms=self.now),), None
        out = self.plans.see(
            now_ms=self.now,
            own=me(cell=self.cell, job_id=9),
            units=tuple(monster(key, cell) for key, cell in self.foes.items()),
            skills=(spell(19, SkillTarget.ENEMY),),
            open_tickets=(self.going,) if self.going else (),
            tickets=self.told,
            bag=(),
        )
        self.told = ()
        self._do(out)
        self.now += STEP_MS
        return out

    def _do(self, out: Decision) -> None:
        if out.intent is None:
            return
        self.asked += 1
        name, wanted = f"t{self.asked}", args(out)
        if kind(out) is ActionKind.CAST_UNIT:
            self.felled.append(str(wanted["target"]))
            del self.foes[self.felled[-1]]
            self.told = (ticket(ActionKind.CAST_UNIT, TicketState.CONFIRMED, name, self.now, **wanted),)
        elif kind(out) in (ActionKind.MOVE_TO, ActionKind.NAVIGATE):
            if out.intent.label.startswith("接近"):
                self.up_to.append(str(out.target_key))
            if square_distance((wanted["x"], wanted["y"]), (100, 100)) > self.reach:
                self.told = (rejected(kind(out) or ActionKind.MOVE_TO, name, self.now, "NoPath", **wanted),)
            else:
                self.going = ticket(ActionKind.MOVE_TO, TicketState.SENT, name, self.now, **wanted)


@pytest.mark.parametrize("more", [GOES_ON, {**GOES_ON, **FLIES}])
def test_with_no_way_to_the_round_the_monsters_in_reach_are_fought(more: dict[str, Any]) -> None:
    """Nine of eleven were given up as out of reach the moment they came into sight, without one step."""
    pit = Pit({**MAGE, **more}, reach=12)
    for number in range(10):
        for _ in range(100):
            pit.step()
        # On open ground, but not to be hit from here.
        pit.foes = {f"{number + 10}:1": (pit.cell[0] + (12 if pit.cell[0] <= 100 else -12), 100)}
    for _ in range(100):
        pit.step()
    assert pit.felled == [f"{number + 10}:1" for number in range(10)]


def test_what_cannot_be_reached_from_there_is_left_after_a_few_tries_each() -> None:
    pit = Pit({**MAGE, **GOES_ON}, reach=4)
    pit.foes = {"10:1": (112, 100), "11:1": (100, 114)}
    for _ in range(20 * 20):
        pit.step()
    assert not pit.felled and all(1 <= pit.up_to.count(key) <= 4 for key in pit.foes), pit.up_to


@pytest.mark.parametrize("more", [{}, FLIES])
@pytest.mark.parametrize("foes", [{}, {"10:1": (112, 100), "11:1": (100, 114)}])
def test_walled_in_with_nothing_in_reach_it_still_ends(more: dict[str, Any], foes: dict[str, Cell]) -> None:
    pit = Pit({**MAGE, **more}, reach=4)
    pit.foes = foes
    out = pit.step()
    while out.halt is None and pit.now < 20_000:
        out = pit.step()
    assert out.halt == "stuck" and pit.now < 5_000


@pytest.mark.parametrize(("weight", "waits"), [(6_900, True), (7_000, False)])
def test_walled_in_it_waits_for_sp_only_while_that_comes_back(weight: int, waits: bool) -> None:
    """From 70% of the weight on nothing comes back by itself: it waited for the SP of a teleport for ever."""
    plans = Plans(profile({**MAGE, **FLIES}))
    seen: dict[str, Any] = {
        "own": me(sp=3, max_sp=100, weight=weight, max_weight=10_000),
        "skills": (spell(TELEPORT, SkillTarget.SELF, sp_cost=10),),
    }
    plans.see(now_ms=0, **seen)
    plans.planner._memory.patrol.failures = MAX_FAILURES
    out = plans.see(now_ms=3_000, **seen)
    assert ("等 SP" in out.reason) is waits
    assert kind(out) is (None if waits else ActionKind.NAVIGATE), out.reason


def test_a_step_long_after_the_monster_is_not_a_step_up_to_it() -> None:
    """The last steps to a gate do not come from ``walk``."""
    memory = Memory()
    memory.approach_to("10:1", (100, 100), 0)
    memory.walks_up = True
    memory.no_progress(100)
    assert memory.approach is not None and (memory.approach.refused, memory.patrol.shrink) == (1, 0)
    memory.no_progress(5_000)
    assert (memory.approach.refused, memory.patrol.shrink) == (1, 1)


@pytest.mark.parametrize(("reason", "goes_on"), [("NoPath: too far round", False), ("NoPath", True)])
def test_what_only_a_long_way_round_leads_to_is_left_at_once(reason: str, goes_on: bool) -> None:
    """Seen live: every cell of the round was a new try, ten in a second, for a mummy behind the wall."""
    plans = Plans(profile(MAGE))
    foe = monster("10:1", (100, 112))
    seen: dict[str, Any] = {"own": me(job_id=9), "skills": (spell(19, SkillTarget.ENEMY),), "units": (foe,)}
    out = plans.see(now_ms=0, **seen)
    assert out.target_key == "10:1" and kind(out) is ActionKind.MOVE_TO
    no = rejected(ActionKind.MOVE_TO, "t1", 0, reason, **args(out))
    out = plans.see(now_ms=100, tickets=(no,), **{**seen, "own": me(cell=(101, 100), job_id=9)})
    assert (out.target_key == "10:1") is goes_on, out.reason
    out = plans.see(now_ms=10_200, **seen)
    assert out.target_key == "10:1"


def test_the_count_of_the_round_is_not_that_of_the_monster() -> None:
    plans = Plans(profile(MAGE))
    seen: dict[str, Any] = {"own": me(job_id=9), "skills": (spell(19, SkillTarget.ENEMY),)}
    plans.see(now_ms=0, **seen)
    plans.planner._memory.patrol.failures = MAX_FAILURES
    out = plans.see(now_ms=100, units=(monster("10:1", (100, 112)),), **seen)
    assert kind(out) is ActionKind.MOVE_TO and (args(out)["x"], args(out)["y"]) == (100, 105)
