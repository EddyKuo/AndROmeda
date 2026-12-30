"""Somebody on another floor of the same map: whoever opens the door between them is asked first."""

from __future__ import annotations

from dataclasses import replace
from types import SimpleNamespace
from typing import Any

import pytest

from ro_agent.behavior.job_quest import way
from ro_agent.behavior.situation import Halt, Hold
from ro_agent.behavior.town import talk
from ro_agent.behavior.town.places import Place
from ro_agent.behavior.town.state import Talk
from ro_agent.engine.types import ActionKind, Cell, Unit, UnitKind
from ro_agent.rules import gates

OUT, IN = gates.DOORS["sp_rudus"]
INSIDE, OUTSIDE, ELENA = (185, 258), (197, 288), (184, 360)


class Fence:
    """The first floor of the ruins: on foot nobody gets from one side of the fence to the other."""

    def __init__(self, monkeypatch: pytest.MonkeyPatch, me: Cell) -> None:
        self.asked: list[Cell] = []
        self.opens = True
        self.q: Any = SimpleNamespace(door=None, doors=0)
        self.town: Any = SimpleNamespace(talk=None, missing_ms=None, failures={})
        self.s: Any = SimpleNamespace(
            now=0, me=SimpleNamespace(cell=me), memory=SimpleNamespace(quest=self.q, town=self.town)
        )
        monkeypatch.setattr(way, "_on_the_way", self._on_the_way)
        monkeypatch.setattr(way.travel, "to_npc", self._to_npc)
        monkeypatch.setattr(way.talk, "converse", self._converse)

    def _reaches(self, cell: Cell) -> bool:
        return (cell[1] < 277) == (self.s.me.cell[1] < 277)

    def _on_the_way(self, _s: Any, _step: Any, _here: str, place: Any, *_: Any) -> Any:
        return None if self._reaches(place.cell) else Halt("no_route", "")

    def _to_npc(self, _s: Any, place: Any, *_: Any) -> Any:
        if not self._reaches(place.cell):
            return Halt("no_route", "")
        return Unit(key=str(place.cell), kind=UnitKind.NPC, cell=place.cell)

    def _converse(self, _s: Any, npc: Any, *_: Any, **__: Any) -> Any:
        if self.town.talk is not None:
            return None
        self.asked.append(npc.cell)
        self.town.talk = SimpleNamespace(last_ms=self.s.now)
        if self.opens:
            # Being set down elsewhere ends the talk.
            self.s.me.cell, self.town.talk = OUT.lands if npc.cell == OUT.cell else IN.lands, None
            return Hold("")
        return None

    def until_asked(self, goal: Cell) -> None:
        talks = len(self.asked)
        while len(self.asked) == talks:
            self.s.now += 1000
            out = way._go(self.s, SimpleNamespace(), "sp_rudus", Place("sp_rudus", goal), 4, "", "")  # type: ignore[arg-type]
            assert isinstance(out, Hold)

    def until_there(self, goal: Cell) -> Any:
        for _ in range(40):
            self.s.now += 1000
            out = way._go(self.s, SimpleNamespace(), "sp_rudus", Place("sp_rudus", goal), 4, "", "")  # type: ignore[arg-type]
            if not isinstance(out, Hold):
                return out
        raise AssertionError("for ever")


def test_out_over_the_fence_and_in_again(monkeypatch: pytest.MonkeyPatch) -> None:
    fence = Fence(monkeypatch, INSIDE)
    assert fence.until_there(ELENA) is None
    assert fence.asked == [OUT.cell] and fence.s.me.cell == OUTSIDE and fence.q.door is None
    # Another step: the one door of the two that is on our side.
    fence.q.doors = 0
    assert fence.until_there(INSIDE) is None
    assert fence.asked == [OUT.cell, IN.cell]


def test_a_door_that_stays_shut_ends_in_no_route(monkeypatch: pytest.MonkeyPatch) -> None:
    fence = Fence(monkeypatch, OUTSIDE)
    fence.opens = False
    out = fence.until_there(INSIDE)
    assert isinstance(out, Halt) and out.code == "no_route"
    assert fence.asked and set(fence.asked) == {IN.cell}


def test_other_maps_have_none(monkeypatch: pytest.MonkeyPatch) -> None:
    fence = Fence(monkeypatch, INSIDE)
    out = way._go(fence.s, SimpleNamespace(), "prontera", Place("prontera", ELENA), 4, "", "")  # type: ignore[arg-type]
    assert isinstance(out, Halt) and fence.asked == []


def test_the_way_to_another_map_may_begin_behind_a_door(monkeypatch: pytest.MonkeyPatch) -> None:
    # Seen live: from the slum of Lighthalzen to the police station in the upper town.
    fence = Fence(monkeypatch, INSIDE)
    monkeypatch.setattr(way, "_on_the_way", lambda *_: Halt("no_route", "") if fence.s.me.cell[1] < 277 else None)
    step: Any = SimpleNamespace(near=("sp_rudus", "sp_cor"))
    for _ in range(9):
        fence.s.now += 1000
        out = way._go(fence.s, step, "sp_rudus", Place("sp_cor", ELENA), 4, "", "")
    assert out is None and fence.asked == [OUT.cell]


def test_a_guard_who_only_looks_away_now_and_then_is_asked_until_he_does(monkeypatch: pytest.MonkeyPatch) -> None:
    # Lighthalzen: without the pass he lets one by in one talk of six.
    fence = Fence(monkeypatch, OUTSIDE)
    fence.opens = False
    monkeypatch.setitem(gates.DOORS, "sp_rudus", (replace(OUT, tries=20), replace(IN, tries=20)))
    for _ in range(12):
        fence.until_asked(INSIDE)
    fence.opens = True
    assert fence.until_there(INSIDE) is None
    assert fence.asked == [IN.cell] * 13


def test_the_door_is_kept_in_mind_on_the_way_to_it_over_the_yard(monkeypatch: pytest.MonkeyPatch) -> None:
    """The rooms of Varmundt's mansion are one map, and from one to the next the way leads over another. Seen live:
    outside the guard of Elena's room was forgotten, and inside he was thought of again, once a second."""
    (guard,) = gates.DOORS["ba_in01"]
    fence, elena = Fence(monkeypatch, (206, 106)), Place("ba_in01", (20, 145))
    wanted: list[Cell] = []

    def to_npc(_s: Any, place: Any, *_: Any) -> Any:
        wanted.append(place.cell)
        return Hold("on the way")

    monkeypatch.setattr(way, "_on_the_way", lambda *_: Halt("no_route", ""))
    monkeypatch.setattr(way.travel, "to_npc", to_npc)
    step: Any = SimpleNamespace(near=("ba_in01", "ba_maison"))
    for here in ("ba_in01", "ba_in01", "ba_maison", "ba_maison", "ba_in01"):
        assert isinstance(way._go(fence.s, step, here, elena, 4, "", ""), Hold)
    assert wanted == [guard.cell] * 4 and fence.q.doors == 1
    # On another map a cell with the numbers of the one behind the door is not the one behind the door.
    fence.s.me.cell = guard.lands
    way._go(fence.s, step, "ba_maison", elena, 4, "", "")
    assert fence.q.door is not None
    # Back in town, after a fall: from there it is the usual way again.
    way._go(fence.s, step, "prontera", elena, 4, "", "")
    assert fence.q.door is None


def test_each_door_opens_at_its_own_entry() -> None:
    # The prison in the palace of Eclage (npc/re/quests/quests_eclage.txt): the look inside comes before the way out.
    into, out = gates.DOORS["ecl_in02"]
    menu = ["看看裡面。", "帶我離開這裡。"]
    assert gates.opens(out)(menu, 0) == 1 and gates.opens(into)(menu, 0) == 0
    # A menu that has no such entry is not his, and he is not asked for ever.
    assert gates.opens(out)(menu[:1], 0) is None and gates.opens(out)(menu, gates.MOST_MENUS) is None


def test_a_guard_who_asks_whom_one_visits_is_told_a_name() -> None:
    """Seen live: past him once, and he asks for a name before he shows his menu. The way out was given up there."""
    _, out = gates.DOORS["ecl_in02"]
    guard = Unit(key="guard", kind=UnitKind.NPC, cell=out.cell)
    asks = SimpleNamespace(open=True, npc="guard", step=4, kind="text", options=())
    done = Talk("guard", "warper", 0, turns=1, opened=True)
    sent: list[tuple[ActionKind, dict[str, Any]]] = []
    s: Any = SimpleNamespace(
        now=500,
        frame=SimpleNamespace(dialog=asks),
        context=SimpleNamespace(open_tickets=()),
        memory=SimpleNamespace(town=SimpleNamespace(talk=done, failed=lambda *_: 0)),
        waiting=lambda *_: None,
        intent=lambda kind, args, *_: sent.append((kind, args)),
    )
    talk.converse(s, guard, "warper", gates.opens(out), "", None, word=out.word)
    assert sent == [(ActionKind.DIALOG_TEXT, {"step": 4, "text": "吳虎路"})]
    # Who is not expected to ask for one is left to the player.
    assert isinstance(talk.converse(s, guard, "warper", gates.yes, "", None), Halt)
