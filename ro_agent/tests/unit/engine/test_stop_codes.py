"""For each way in which a run can stop: whether it goes on by itself, after how long, and why.

A new code is a decision about what happens to a player who is not there. So each one has to be in the table.
"""

from __future__ import annotations

import ast
import re
from pathlib import Path
from typing import Any, NamedTuple

import pytest
from engine_fakes import command, me, potion_intent, profile
from test_comeback import ON, slowly
from test_engine_lease import HELD, START, GrantingSink, Table, event, table

import ro_agent
from ro_agent.behavior import setbacks
from ro_agent.engine.comeback import SOON, STAYS
from ro_agent.engine.leader import LEADER_LOST
from ro_agent.engine.ports import CommandKind, PlanContext
from ro_agent.engine.state_store import _LOST_CODES, CONTROL_EXPIRED
from ro_agent.engine.types import Decision, Epochs, RunState
from ro_agent.engine.words import HALTS

NEVER = None
# With safety.resume_after_sec at 5.
AT_ONCE, SETTLED, HAND, LATER, MENDED = 0, 3, 5, 30, 10


class Row(NamedTuple):
    # How many seconds after the world is in order again it goes on, with safety.keep_going and without it.
    on: int | None
    off: int | None
    why: str
    # What the frames of the stop show. None: the planner says it, in a world in which nothing is wrong.
    stop: dict[str, Any] | None = None
    # What the first frame after it shows.
    then: dict[str, Any] | None = None


def told(reason: str) -> dict[str, Any]:
    return {"epochs": Epochs(session=1, map=1, control=9), "events": (event("ControlChanged", reason=reason),)}


def cut(words: str) -> dict[str, Any]:
    return {"connected": False, "events": (event("Disconnected", reason=words),)}


BACK = {"connected": True}
ITSELF = "nobody asked for it, and the next try may do better"
BY_THE_PLAYER = "the player asked for it"

TABLE = {
    # --- the player, or another person ---
    "manual": Row(NEVER, NEVER, BY_THE_PLAYER),
    "goal_reached": Row(NEVER, NEVER, "it has done what it was told to"),
    "emergency": Row(NEVER, NEVER, BY_THE_PLAYER, told("emergency")),
    "elsewhere": Row(NEVER, NEVER, "two would throw each other out", cut("already logged in"), BACK),
    "kicked": Row(NEVER, NEVER, "a GM wanted it", cut("disconnected by a GM"), BACK),
    "manual_takeover": Row(HAND, NEVER, "a hand on the mouse, for as long as it is there", told("takeover")),
    # --- the world has settled again ---
    "disconnected": Row(SETTLED, NEVER, "the line is back", {"connected": False}, BACK),
    "session_changed": Row(SETTLED, NEVER, "logged in again, as the same character", told("session")),
    "reconnected": Row(SETTLED, NEVER, "our own link is back", {"epochs": Epochs(generation=2, session=1, map=1)}),
    "access_changed": Row(SETTLED, NEVER, "now we know what we may do", {"epochs": Epochs(session=1, map=1, access=9)}),
    "map_changed": Row(SETTLED, NEVER, "the planner knows the way back", {"epochs": Epochs(session=1, map=9)}),
    "host_paused": Row(SETTLED, NEVER, "asked for again; the game says no for as long as it means it", told("revoked")),
    "death": Row(SETTLED, NEVER, "on its feet again", {"own": me(alive=False, hp=0)}, {"own": me()}),
    "wrong_map": Row(SETTLED, NEVER, "the planner knows the way back"),
    # --- with a way back of their own, whatever the settings say ---
    CONTROL_EXPIRED: Row(AT_ONCE, AT_ONCE, "a busy computer: the yes of the player still counts", told("expired")),
    LEADER_LOST: Row(NEVER, NEVER, "waits for the leader, not for a time"),
    # --- a person has to do something first ---
    setbacks.STORAGE_FULL: Row(NEVER, NEVER, "nothing gets better by trying again"),
    setbacks.CANNOT_STAY: Row(NEVER, NEVER, "the player wants this map and no other, and it is too hard"),
    # --- an error of our own ---
    "fault": Row(MENDED, NEVER, "the next frame may be one that we can do something with"),
    # --- all the rest ---
    **dict.fromkeys(
        (
            "armour_broken", "bad_place", "bag_full", "danger", "dialog_stuck", "healer_dead", "job_not_ready",
            "job_unchanged", "mounted", "no_fare", "no_route", "no_supply", "no_target", "no_training_map",
            "not_sold", "npc_missing", "npc_refused", "overweight", "profile_not_loaded", "quest_by_hand",
            "quest_complete", "quest_failed", "quest_stuck", "quest_swings", "quest_unconfirmed", "refused",
            "shop_missing", "storage_refused", "stuck",
            "unknown_dialog", "unknown_result", "unsettled", "weapon_broken", "window_stuck", "wrong_storage",
        ),
        Row(LATER, NEVER, ITSELF),
    ),
}  # fmt: skip
STOPPED_AT = 5


class Stops:
    """Says once that the run has to stop."""

    def __init__(self, code: str) -> None:
        self.code = code

    def plan(self, context: PlanContext) -> Decision:
        halt = self.code if context.frame.index == STOPPED_AT else None
        if halt == "fault":
            raise ValueError("測試")
        return Decision(context.frame.index, context.frame.now_ms, None if halt else potion_intent(), "測試", halt=halt)

    def see(self, tickets: Any, now_ms: int) -> None: ...

    def reset(self, reason: str) -> None: ...


async def stopped(code: str, row: Row, keeps_going: bool, after: dict[int, dict[str, Any]] | None = None) -> Table:
    changes: dict[int, dict[str, Any]] = {STOPPED_AT: row.stop or {}, STOPPED_AT + 1: row.then or {}, **(after or {})}
    settings = profile(ON if keeps_going else {"safety": {"keep_going": False}})
    run = await table(GrantingSink(HELD), slowly(changes, 80), profile=settings)
    if row.stop is None:
        run.controller._planner = Stops(code)
    run.controller.post(command(START))
    while (run.controller.view().frame_index or 0) < STOPPED_AT:
        if code == "manual" and run.controller.view().frame_index == STOPPED_AT - 1:
            run.controller.post(command(CommandKind.PAUSE))
        await run.steps()
    assert run.state is not RunState.RUNNING
    return run


async def went_on(run: Table) -> int | None:
    """How many seconds after the first frame in order again."""
    while await run.controller.step():
        index = run.controller.view().frame_index
        assert index is not None
        if run.state is RunState.RUNNING:
            # Control is asked for in one step and there in the next.
            return max(0, index - 1 - (STOPPED_AT + 1))
        if index > STOPPED_AT + 60:
            break
    return None


@pytest.mark.parametrize("keeps_going", [True, False])
@pytest.mark.parametrize("code", TABLE)
async def test_whether_it_goes_on_by_itself(code: str, keeps_going: bool) -> None:
    row = TABLE[code]
    run = await stopped(code, row, keeps_going)
    wanted = row.on if keeps_going else row.off
    assert await went_on(run) == wanted, row.why


def test_every_code_is_in_the_table() -> None:
    known = {*_codes_in_the_source(), *SOON, *STAYS, *_LOST_CODES.values()}
    assert known == TABLE.keys()


def test_every_code_has_words_for_the_screen() -> None:
    # These two are no decision: the state says it.
    assert TABLE.keys() - HALTS.keys() == {"manual", "fault"}


def test_the_manual_has_the_same_words() -> None:
    manual = Path(__file__).parents[4] / "docs/2-dev/26-agent/263-client-agent.md"
    text = manual.read_text(encoding="utf-8").split("### 16.2", 1)[1].split("### 16.3", 1)[0]
    assert dict(re.findall(r"^\| `(\w+)` \| ([^|]+) \|", text, re.MULTILINE)) == HALTS


def _codes_in_the_source() -> set[str]:
    # What the round in town may lack at its end is handed on by a function (behavior/town/trip.py).
    found = {"armour_broken", "bag_full"}
    for file in Path(ro_agent.__file__).parent.rglob("*.py"):
        for node in ast.walk(ast.parse(file.read_text(encoding="utf-8"))):
            if isinstance(node, ast.Call):
                func = node.func
                name = func.attr if isinstance(func, ast.Attribute) else getattr(func, "id", "")
                # Those of movement.py hand the code on to Halt.
                if name in ("Halt", "Interruption", "leave", "get_away", "_pause", "Comeback"):
                    found |= {
                        arg.value
                        for arg in node.args[:2]
                        if isinstance(arg, ast.Constant) and isinstance(arg.value, str) and arg.value.isascii()
                    }
    return found
