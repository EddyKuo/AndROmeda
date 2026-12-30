"""The way on foot into a portal or up to somebody who speaks up himself: the last bit of many a quest."""

from __future__ import annotations

from dataclasses import replace

import pytest

from ro_agent.behavior.job_quest import progress, run
from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Hold, Situation
from ro_agent.config import job_quests
from ro_agent.config.job_quests import QuestStep, When
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, Intent, Mode, SelfState, Ticket, TicketState
from ro_agent.sources.mock_town import FIELD, WHITE_POTION, TownWorld, demo_profile, new_item


def test_a_trunk_in_the_wall_is_stepped_up_to() -> None:
    me = SelfState(map=FIELD, cell=(100, 100), hp=1_000, max_hp=1_000, alive=True, casting=False, sitting=False)
    s = Situation(
        PlanContext(replace(TownWorld(1_000, 1).frame(1), self=me), demo_profile(), (), Mode.ACTIVE),
        Memory(),
        (),
        None,
        True,
    )
    trunk = QuestStep(when=When(), do="talk", npcs=((FIELD, 105, 100),), touch=True, stand=(104, 100))
    out = run._step_in(s, QuestMemory(), trunk, "劇情")
    assert isinstance(out, Intent) and out.kind is ActionKind.MOVE_TO
    assert (out.args["x"], out.args["y"]) == (104, 100)


@pytest.mark.parametrize("do", ["warp", "talk"])
@pytest.mark.parametrize("percent", [30, 100])
def test_a_potion_does_not_wait_for_the_end_of_the_way(do: str, percent: int) -> None:
    me = SelfState(map=FIELD, cell=(100, 100), hp=10 * percent, max_hp=1_000, alive=True, casting=False, sitting=False)
    frame = replace(TownWorld(1_000, 1).frame(1), self=me, bag=(new_item(1, WHITE_POTION, 20),))
    walk = Ticket("n-1", "", ActionKind.NAVIGATE, TicketState.SENT, {"map": FIELD, "x": 140, "y": 100})
    s = Situation(PlanContext(frame, demo_profile(), (walk,), Mode.ACTIVE), Memory(), (), None, True)
    out = run._step_in(s, QuestMemory(), QuestStep(when=When(), do=do, npcs=((FIELD, 140, 100),)), "轉職")
    if percent == 100:
        assert isinstance(out, Hold) and "走向" in out.reason
    else:
        assert isinstance(out, Intent) and out.kind is ActionKind.USE_ITEM


def test_who_is_in_the_wall_speaks_up_when_we_come_near() -> None:
    """Seen live: a dirty wall of the palace of Prontera, and nobody can walk to its own cell."""
    me = SelfState(map=FIELD, cell=(100, 100), hp=1_000, max_hp=1_000, alive=True, casting=False, sitting=False)
    frame = replace(TownWorld(1_000, 1).frame(1), self=me)
    s = Situation(PlanContext(frame, demo_profile(), (), Mode.ACTIVE), Memory(), (), None, True)
    out = run._step_in(
        s, QuestMemory(), QuestStep(when=When(), do="talk", npcs=((FIELD, 106, 100),), stand=(104, 100)), "刷牆"
    )
    assert isinstance(out, Intent) and (out.args["x"], out.args["y"]) == (104, 100)


@pytest.mark.parametrize(
    ("moves", "ways", "kind"),
    [(0, 0, ActionKind.MOVE_TO), (2, 0, ActionKind.NAVIGATE), (2, 1, ActionKind.MOVE_TO)],
)
def test_what_is_behind_a_wall_is_reached_around_it(moves: int, ways: int, kind: ActionKind) -> None:
    me = SelfState(map=FIELD, cell=(100, 100), hp=1_000, max_hp=1_000, alive=True, casting=False, sitting=False)
    frame = replace(TownWorld(1_000, 1).frame(1), self=me)
    s = Situation(PlanContext(frame, demo_profile(), (), Mode.ACTIVE), Memory(), (), None, True)
    s.memory.town.failures = {
        what: (n, "NoPath") for what, n in ((ActionKind.MOVE_TO, moves), (ActionKind.NAVIGATE, ways)) if n
    }
    out = run._step_in(s, QuestMemory(), QuestStep(when=When(), do="talk", npcs=((FIELD, 100, 114),)), "刷牆")
    assert isinstance(out, Intent) and out.kind is kind
    # The forty squares of the ninjas' game are refused because they are other rooms: there is no way around.
    dice = QuestStep(when=When(), do="talk", npcs=((FIELD, 100, 114),), signs=((100, 114), (108, 114)))
    out = run._step_in(s, QuestMemory(), dice, "擲骰子")
    assert isinstance(out, Intent) and out.kind is ActionKind.MOVE_TO


@pytest.mark.parametrize(("away", "there"), [("que_thr", False), (["que_thr", "1@tcamp"], False), (["1@tcamp"], True)])
def test_a_step_may_leave_out_more_than_one_map(away: str | list[str], there: bool) -> None:
    """Seen live: who stood before the door of the base was sent back to the one who had led us there."""
    me = SelfState(map="que_thr", cell=(181, 53), hp=1_000, max_hp=1_000, alive=True, casting=False, sitting=False)
    frame = replace(TownWorld(1_000, 1).frame(1), self=me)
    s = Situation(PlanContext(frame, demo_profile(), (), Mode.ACTIVE), Memory(), (), None, True)
    assert progress.holds(s, job_quests._when({"not_map": away})) is there


@pytest.mark.parametrize(("worn", "kind"), [(False, ActionKind.EQUIP), (True, ActionKind.MOVE_TO)])
def test_what_the_guard_behind_a_door_wants_to_see_is_put_on_before_it(worn: bool, kind: ActionKind) -> None:
    """Behind the stairs to the laboratory of Rekenber stands a guard who throws out whoever wears no beard."""
    me = SelfState(map=FIELD, cell=(100, 100), hp=1_000, max_hp=1_000, alive=True, casting=False, sitting=False)
    beard = replace(new_item(1, WHITE_POTION, 1), item_id=2241, equipped=worn)
    frame = replace(TownWorld(1_000, 1).frame(1), self=me, bag=(beard,))
    s = Situation(PlanContext(frame, demo_profile(), (), Mode.ACTIVE), Memory(), (), None, True)
    door = QuestStep(when=When(), do="warp", npcs=((FIELD, 105, 100),), touch=True, wear=(2241,))
    out = run._pass_through(s, QuestMemory(), door, "總統")
    assert isinstance(out, Intent) and out.kind is kind
