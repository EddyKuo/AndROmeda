"""What a quest wants used up is used one after the other (behavior/job_quest/using.py)."""

from typing import cast

from ro_agent.behavior.job_quest import using
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Halt, Hold, Situation
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.ports import Mode, PlanContext
from ro_agent.engine.types import ActionKind, BagItem, Epochs, Frame, Intent, SelfState, Ticket, TicketState

SCROLL = BagItem(4, 12_184, 2, "f", "卷軸")


def _situation(waits: bool = False, refused: int = 0) -> Situation:
    asked = Ticket("a", "1", ActionKind.USE_ITEM, TicketState.SENT)
    memory = Memory()
    if refused:
        memory.town.failures[ActionKind.USE_ITEM] = (refused, "ServerRefused")
    frame, no_plan = Frame(1, 0, Epochs(), SelfState()), cast(LoadedProfile, None)
    return Situation(PlanContext(frame, no_plan, (asked,) if waits else (), Mode.ACTIVE), memory, (), None, True)


def _use(s: Situation, item: BagItem | None = SCROLL) -> Intent | Hold | Halt:
    return using.one(s, item, "試煉", "叫幫手", "要有人幫忙")


def test_one_is_used_and_set_aside() -> None:
    out = _use(_situation())
    assert isinstance(out, Intent)
    assert (out.kind, out.args, out.cost) == (ActionKind.USE_ITEM, SCROLL.args(1), {"item:12184": 1})


def test_the_next_waits_for_the_answer_and_for_the_bag() -> None:
    assert _use(_situation(waits=True)) == Hold("試煉：等待使用物品的結果")
    assert _use(_situation(), None) == Hold("試煉：等待背包更新")


def test_after_three_refusals_it_is_given_up_and_a_new_start_tries_again() -> None:
    assert isinstance(_use(_situation(refused=2)), Intent)
    s = _situation(refused=3)
    out = _use(s)
    assert isinstance(out, Halt) and out.code == "quest_stuck" and "ServerRefused" in out.reason
    assert isinstance(_use(s), Intent)
