"""Struck, 15 % of the HP left, potions and wings in the bag: within two seconds one of them is used, whatever answer
is still to come and whatever keeps us from casting. With the settings that are shipped for each kind of job."""

from __future__ import annotations

from dataclasses import replace
from functools import cache
from pathlib import Path
from typing import Any

import pytest
from engine_fakes import BAPHOMET, Plans, damage, item, me, monster, profile, ticket
from fight_fakes import TELEPORT, WING, args, kind, spell

from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.types import ActionKind, DialogState, SkillTarget, TicketState

PRESETS = Path(__file__).parents[3] / "presets"
HOP = spell(TELEPORT, SkillTarget.SELF, sp_cost=10, level=2)
POTION, AXE, BOW = 504, 1301, 1701
JOBS = {
    "arch_mage": 9,
    "bow_ranged": 11,
    "swordman_melee": 7,
    "monk_combo": 15,
    "acolyte_support": 8,
    "biolo": 18,
    "novice_basic": 0,
}
OPEN: dict[ActionKind | None, dict[str, Any]] = {
    None: {},
    ActionKind.ATTACK: {"target": "10:1"},
    ActionKind.MOVE_TO: {"x": 90, "y": 90},
    ActionKind.CAST_UNIT: {"target": "10:1", "skill_id": 5, "level": 1},
    ActionKind.EQUIP: {"index": 3, "item_id": AXE, "fingerprint": "x"},
    ActionKind.SET_SITTING: {"sitting": False},
    ActionKind.PICK_UP: {"key": "g:1", "item_id": 909, "amount": 1},
    ActionKind.TELEPORT: {"choice": "random"},
    ActionKind.NAVIGATE: {"map": "prt_fild08", "x": 60, "y": 60},
}
STATES: dict[str, dict[str, Any]] = {
    "well": {},
    "silenced": {"statuses": (885,)},
    "sitting": {"sitting": True},
    "stripped": {"statuses": (50,)},
    "heavy": {"weight": 9_100},
}


@cache
def shipped(name: str) -> LoadedProfile:
    return FileProfileLoader(PRESETS, None, JsonCatalog.demo()).load(name)


def first_help(
    settings: LoadedProfile, job: int, waits_for: ActionKind | None, state: dict[str, Any], hop: bool
) -> int:
    """Milliseconds until a potion, a wing or Teleport. What else is asked for is done at once."""
    plans, own = Plans(settings), me(job_id=job, hp=150, **state)
    gear = item(BOW if job == 11 else AXE, 1, category="equipment")
    waiting = () if waits_for is None else (ticket(waits_for, created_ms=0, **OPEN[waits_for]),)
    for now in range(0, 3_000, 250):
        out = plans.see(
            now_ms=now,
            own=own,
            units=(monster("10:1", (101, 100), attacking_us=True),),
            bag=(item(501, 20), item(POTION, 20), item(WING, 10), gear),
            skills=(HOP,) if hop else (),
            events=(damage("10:1", "self", 20, now, now),),
            open_tickets=waiting,
        )
        wanted = kind(out)
        if wanted in (ActionKind.USE_ITEM, ActionKind.TELEPORT):
            return now
        if wanted is ActionKind.SET_SITTING:
            own = replace(own, sitting=args(out)["sitting"])
        elif wanted is ActionKind.CANCEL_NAVIGATION:
            waiting = ()
        elif wanted is ActionKind.EQUIP:
            gear = replace(gear, equipped=True, worn_in=2)
    return 99_999


@pytest.mark.parametrize("name", JOBS)
def test_a_potion_or_a_flight_comes_first(name: str) -> None:
    late = {
        (str(waits_for), state, hop): ms
        for waits_for in OPEN
        for state, own in STATES.items()
        for hop in (False, True)
        if (ms := first_help(shipped(name), JOBS[name], waits_for, own, hop)) > 2_000
    }
    assert not late


DRINKS: dict[str, Any] = {
    "lock_map": {"map": "prt_fild08"},
    "recovery_items": [{"item": POTION, "hp_below": "50%"}],
}
BOW_ASKED = ticket(ActionKind.EQUIP, created_ms=0, index=1, item_id=BOW, fingerprint="x")


@pytest.mark.parametrize("struck", [True, False])
def test_a_potion_does_not_wait_for_the_answer_about_the_bow(struck: bool) -> None:
    seen: dict[str, Any] = {"open_tickets": (BOW_ASKED,), "bag": (item(POTION),), "now_ms": 200}
    if struck:
        seen["units"] = (monster("10:1", (101, 100), attacking_us=True),)
    assert args(Plans(profile(DRINKS)).see(own=me(hp=150), **seen))["item_id"] == POTION
    # Nothing else has its turn before the answer.
    well = Plans(profile(DRINKS)).see(own=me(), **seen)
    assert well.intent is None and "等待換上弓的結果" in well.reason


AGAIN = {"safety": {"keep_going": True, "retry_times": 3}}


def test_who_waits_minutes_for_another_try_flees_meanwhile() -> None:
    """The next try can be five minutes away. Only what was at us already ended the wait."""
    boss = {"rules": {"巴風特": {"policy": "ignore", "teleport": "on_sight"}}}
    auto = {"teleport_auto": {"enabled": True, "prefer_skill": False}}
    plans, own = Plans(profile({**DRINKS, **AGAIN, **auto}, monsters=boss)), me(map="payon")
    out, now = plans.see(own=own), 0
    while "秒後再試" not in out.reason:
        now += 100
        assert now < 10_000 and out.intent is not None, out
        refused = ticket(out.intent.kind, TicketState.REJECTED, f"m-{now}", now, **out.intent.args)
        out = plans.see(now_ms=now, own=own, tickets=(refused,))
    seen = plans.see(now_ms=now + 100, own=own, bag=(item(WING),), units=(monster("20:1", (110, 100), BAPHOMET),))
    assert args(seen)["item_id"] == WING, seen


def test_nobody_drinks_in_the_middle_of_a_talk() -> None:
    """The server refuses it (rathena pc_useitem: npc_id), and each refusal makes the next try later."""
    plans = Plans(profile({**DRINKS, **AGAIN}))
    dialog = DialogState(open=True, step=4, kind="menu", options=("好", "不要"))
    closing = ticket(ActionKind.DIALOG_CLOSE, TicketState.UNKNOWN, created_ms=0, step=4)
    for now in range(0, 3_000, 500):
        out = plans.see(now_ms=now, own=me(hp=150), bag=(item(POTION),), dialog=dialog, open_tickets=(closing,))
        assert kind(out) is not ActionKind.USE_ITEM, out


def test_a_wait_is_not_turned_into_a_stop() -> None:
    """Low HP and nothing to drink would pause the run. That is asked again when the answer about the bow is there."""
    low = me(hp=150)
    settings = profile({**DRINKS, "teleport_auto": {"enabled": True, "hp_below": "30%"}})
    assert Plans(settings).see(own=low, now_ms=200, bag=()).halt is not None
    assert Plans(settings).see(own=low, now_ms=200, bag=(), open_tickets=(BOW_ASKED,)).halt is None


def test_nor_does_anybody_set_out_for_town_in_the_middle_of_it() -> None:
    """The steps in between have had no turn yet. A ranger on its way to the job was risen with two HP, and went to buy
    1,000 arrows and 50 wings, for the bow was not in its hand yet: with those nobody let it in to the test."""
    low, trips = me(hp=150), []
    shop = {"enabled": True, "auto_storage": True, "storage_npc": "prontera 150 30"}
    settings = profile({**DRINKS, "town_service": shop})
    for waits in ((), (BOW_ASKED,)):
        plans = Plans(settings)
        plans.see(own=low, now_ms=200, bag=(), open_tickets=waits)
        trips.append(plans.planner._memory.town.trip)
    assert trips[0] is not None and trips[1] is None
