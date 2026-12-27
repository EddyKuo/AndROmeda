"""What ends a run, and what is only tried again (behavior.setbacks)."""

from __future__ import annotations

from dataclasses import replace
from types import SimpleNamespace
from typing import Any

import pytest
from engine_fakes import Plans, frame, me, monster, plan_once, profile, ticket
from fight_fakes import args, kind

from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.job_quest import run as job_quest_run
from ro_agent.behavior.memory import Memory, Setback
from ro_agent.behavior.planner import _not_beside_a_lost_one
from ro_agent.behavior.situation import Halt, Hold, Situation
from ro_agent.behavior.town.state import Trip
from ro_agent.behavior.town.trip import _left_out
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, DialogState, GameEvent, Intent, Mode, Priority, TicketState

TRIES = {"safety": {"retry_times": 3}}
EMPTY = {"own": me(ammo_item_id=0), "bag": ()}
BOW = {"combat": {"preferred_distance": 6, "auto_ammo": ["箭矢"]}}


def test_waits_longer_each_time_and_then_hands_over() -> None:
    plans, waits, last = Plans(profile({**TRIES, **BOW})), [], 0
    for now in range(0, 200_000, 500):
        out = plans.see(now_ms=now, **EMPTY)
        if out.halt:
            break
        if "再試一次" in out.reason:
            waits.append(now - last)
            last = now
    assert out.halt == "no_supply" and "已經重試 3 次" in out.reason
    assert waits == [5_000, 15_500, 30_500]


def test_a_kill_begins_the_count_anew() -> None:
    plans = Plans(profile({**TRIES, **BOW}))
    assert "第 1 次" in plans.see(now_ms=0, **EMPTY).reason
    plans.see(now_ms=5_000, **EMPTY)
    assert "第 2 次" in plans.see(now_ms=5_100, **EMPTY).reason
    plans.see(now_ms=6_000, units=(monster(),))
    plans.see(now_ms=6_100, events=(GameEvent(1, "Death", 6_100, "10:1", {}),))
    assert "第 1 次" in plans.see(now_ms=30_000, **EMPTY).reason


def test_without_tries_it_pauses_at_once() -> None:
    assert plan_once(profile(BOW), **EMPTY).halt == "no_supply"


def test_what_is_for_the_player_pauses_at_once() -> None:
    settings = profile(TRIES)
    taken = GameEvent(1, "ManualTakeover", 0, None, {"what": "keyboard"})
    assert plan_once(settings, events=(taken,)).halt == "manual_takeover"


def test_stuck_on_the_round_it_starts_afresh_later() -> None:
    plans = Plans(profile({**TRIES, "lock_map": {"waypoints": [[140, 100], [100, 140]]}}))
    out, stood = plans.see(), 0
    for number in range(1, 400):
        now = number * 100
        refused = ()
        if out.intent is not None:
            what = {**out.intent.args}
            refused = (ticket(out.intent.kind, TicketState.REJECTED, f"m-{number}", now, **what),)
        out = plans.see(now_ms=now, tickets=refused)
        assert out.halt is None
        stood += "秒後再試" in out.reason
        if stood and kind(out) is not None:
            break
    assert stood and kind(out) in (ActionKind.MOVE_TO, ActionKind.NAVIGATE)
    # A monster that comes along meanwhile is fought.
    assert args(plans.see(now_ms=now + 100, units=(monster(),))) == {"target": "10:1"}


ENDLESS = {"safety": {"keep_going": True, "retry_times": 3, "on_death": "respawn"}}


def test_it_never_gives_up_when_it_is_to_keep_going() -> None:
    plans, tries = Plans(profile({**ENDLESS, **BOW})), 0
    for now in range(0, 3_000_000, 1_000):
        out = plans.see(now_ms=now, **EMPTY)
        assert out.halt is None
        tries += "再試一次" in out.reason
    assert tries > 8 and "會一直試" in out.reason


def test_a_dialog_nobody_answers_is_closed() -> None:
    dialog = DialogState(open=True, step=4, kind="menu", options=("好", "不要"))
    out = plan_once(profile(ENDLESS), dialog=dialog)
    assert kind(out) is ActionKind.DIALOG_CLOSE and args(out) == {"step": 4}
    assert plan_once(profile(TRIES), dialog=dialog).halt == "unknown_dialog"


def test_a_window_is_closed_also_when_the_round_goes_on_behind_it() -> None:
    """Seen live: "I feel dazed, as if I'm dreaming." opened behind the gate of the ice cave, just after the route had
    ended. The round asked for the next route every 1.5 seconds, each was refused because of the window, and each was
    taken for a talk of the client's own: 158 seconds on one cell, and nothing would have ended it."""
    dialog = DialogState(open=True, step=97, kind="close", npc="110018929:432", npc_name="dream#frozen")
    plans, closed = Plans(profile({**ENDLESS, "lock_map": {"waypoints": [[140, 100], [100, 140]]}})), 0
    plans.see(now_ms=0)
    for number in range(1, 20):
        now = number * 1_500
        busy = ticket(ActionKind.NAVIGATE, TicketState.REJECTED, f"n-{number}", now, map="prt_fild08", x=140, y=100)
        busy = replace(busy, reason="Busy: a dialog is open")
        closed += kind(plans.see(now_ms=now, dialog=dialog, tickets=(busy,))) is ActionKind.DIALOG_CLOSE
    assert closed


def test_dying_again_and_again_it_gets_up_at_once_each_time() -> None:
    """It lay there for 5 to 15 minutes, and that looked as if nobody saw to the death."""
    plans, dead = Plans(profile(ENDLESS)), {"own": me(alive=False, hp=0)}
    died = GameEvent(1, "Death", 0, "self", {})
    plans.see(now_ms=0)
    assert kind(plans.see(now_ms=1_000, events=(died,), **dead)) is ActionKind.RESPAWN
    plans.see(now_ms=60_000)
    for seq in range(2, 8):
        now = seq * 60_000
        out = plans.see(now_ms=now, events=(replace(died, seq=seq, at_ms=now),), **dead)
        assert kind(out) is ActionKind.RESPAWN, out.reason
        plans.see(now_ms=now + 30_000)


def test_with_no_friend_to_raise_it_the_way_leads_over_the_save_point() -> None:
    settings = {"safety": {**ENDLESS["safety"], "on_death": "wait"}, "goal": {"max_deaths": 0}}
    plans, dead = Plans(profile(settings)), {"own": me(alive=False, hp=0)}
    plans.see(now_ms=0)
    out = plans.see(now_ms=1_000, events=(GameEvent(1, "Death", 1_000, "self", {}),), **dead)
    assert out.intent is None and "等隊友復活" in out.reason
    assert kind(plans.see(now_ms=122_000, **dead)) is ActionKind.RESPAWN


def test_with_a_payment_that_nobody_knows_the_end_of_we_walk_for_nothing() -> None:
    """The way that may cost something is a payment as well, and waited for the end of the first one for good."""
    lost = ticket(ActionKind.SHOP_BUY, TicketState.UNKNOWN, "b-1", 0, items=[], max_total=10)

    def way(settings: LoadedProfile) -> Any:
        context = PlanContext(frame(now_ms=100_000), settings, (lost,), Mode.ACTIVE, 0, {})
        s = Situation(context, Memory(), [], None, True)
        out = s.intent(ActionKind.NAVIGATE, {"map": "a", "max_zeny": 2_000}, Priority.MOVE, "走", "測試", None)
        return _not_beside_a_lost_one(s, out, on_trip=True)

    walked = way(profile(ENDLESS))
    assert isinstance(walked, Intent) and walked.args["max_zeny"] == 0
    assert isinstance(way(profile(TRIES)), Halt)


def test_an_answer_that_nobody_knows_is_never_given_twice() -> None:
    """A choice at an NPC may have cost Zeny, and a second talk knows nothing of the first: no second try."""
    settings = profile(ENDLESS)
    context = PlanContext(frame(now_ms=100_000), settings, (), Mode.ACTIVE, 0, {})
    s, trip = Situation(context, Memory(), [], None, True), Trip("weight", "", 0)
    assert _left_out(s, trip, "repair", Halt("unknown_result", "對話操作的結果不明")) is None
    assert not trip.again and trip.notes
    assert isinstance(_left_out(s, trip, "storage", Halt("unknown_dialog", "不認得的選單")), Hold)


def test_a_quest_for_exp_that_waiting_does_not_help_is_left(monkeypatch: pytest.MonkeyPatch) -> None:
    """It held the hunt like the quest of a job, for a reason from outside of it such as no way to its ground."""
    context = PlanContext(frame(now_ms=100_000), profile(ENDLESS), (), Mode.ACTIVE, 0, {})
    s = Situation(context, Memory(), [], None, True)
    monkeypatch.setattr(progress, "current", lambda _: SimpleNamespace(reward=object(), aside=True, job="", goal=""))
    s.memory.offers.found, s.memory.offers.seen_ms = "討伐吉芬原野", s.now
    s.memory.quest.sent_back = 3
    s.memory.setback = Setback(s.now, count=job_quest_run.TRIES - 1)
    assert job_quest_run.put_off(s, Halt("no_route", "找不到路")) is None
    s.memory.setback = Setback(s.now, count=job_quest_run.TRIES)
    out = job_quest_run.put_off(s, Halt("no_route", "找不到路"))
    assert isinstance(out, Hold) and "討伐吉芬原野" in out.reason
    assert s.memory.setback is None and s.memory.quest.sent_back == 0
    assert s.memory.offers.closed["討伐吉芬原野"] > s.now, "and it is not taken again at once"
