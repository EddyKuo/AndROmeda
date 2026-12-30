"""The trial that is a whole instance: when an act is over, and what is passed over after a restart or a death."""

from __future__ import annotations

from types import SimpleNamespace
from typing import Any, cast

import pytest

from ro_agent.behavior import movement
from ro_agent.behavior.job_quest import run, tour
from ro_agent.behavior.job_quest.state import QuestMemory, Tour
from ro_agent.behavior.situation import Halt, Hold, Situation
from ro_agent.config import job_quests
from ro_agent.config.job_quests import QuestStep
from ro_agent.engine.types import NO_WAY, ActionKind, Cell, Epochs, Intent, Priority, Unit, UnitKind

GUARD, GAS = 3627, 20352
ACTS: list[dict[str, Any]] = [
    {"text": "找亞斯", "speaks": [[10, 10]], "until": {"at": [10, 30, 3]}},
    {"text": "清掉警衛", "round": [[10, 40], [20, 40]], "until": {"out": [[30, 40]]}},
    {"text": "操作控制器", "speaks": [[30, 40]], "room": [25, 35, 45, 60], "until": {"out": [[40, 40]]}},
    {"text": "過門", "treads": [50, 40], "until": {"at": [70, 40, 3]}},
    {"text": "離開", "speaks": [[80, 40]], "until": {"leaves": True}, "then": 5, "answers": [["離開", "Leave."]]},
]


class Place:
    """An instance: who stands where, and what our last wish was."""

    def __init__(self, monkeypatch: pytest.MonkeyPatch, me: Cell, *people: Cell, **trial: Any) -> None:
        self.wish: Any = None
        self.failed = 0
        # Whether what we wish is sent, or put off by something else.
        self.sent = True
        self.q: Any = SimpleNamespace(tour=Tour())
        self.s: Any = SimpleNamespace(
            now=0,
            me=SimpleNamespace(
                cell=me, sitting=False, moving=False, casting=False, attack_target=None, hp=100, max_hp=100
            ),
            on_us=set(),
            monsters=[],
            target=None,
            context=SimpleNamespace(counters={}),
            frame=SimpleNamespace(units=[], quests=(), unread=()),
            waiting=lambda *_: None,
            once_sent=self._once_sent,
            memory=SimpleNamespace(town=SimpleNamespace(failures={}, missing_ms=None, failed=lambda _: self.failed)),
        )
        self.people(*people)
        self.trial = {"kind": "tour", "map": "1@rgsr", "acts": ACTS} | trial
        monkeypatch.setattr(tour, "_keep_alive", lambda _: None)
        monkeypatch.setattr(tour.course, "breathe", lambda *_: None)
        monkeypatch.setattr(tour.combat, "buffs", lambda _: None)
        monkeypatch.setattr(tour.travel, "go", self._go)
        monkeypatch.setattr(tour.travel, "to_npc", self._to_npc)
        monkeypatch.setattr(
            tour.dialog, "begin", lambda _s, _q, npc, about, _l: self._wants(("speak", npc.cell, about))
        )
        monkeypatch.setattr(tour.arena, "go", lambda _s, cell, *_: self._wants(("step", cell)))
        monkeypatch.setattr(
            tour.course, "fight", lambda s, *_: self._wants(("fight", [m.unit.class_id for m in s.monsters]))
        )

    def _wants(self, wish: Any) -> Hold:
        self.wish = wish
        return Hold("")

    def _once_sent(self, out: Any, note: Any) -> Any:
        if self.sent:
            note(None)
        return out

    def _go(self, s: Any, place: Any, cells: int, *_: Any) -> Hold | None:
        apart = max(abs(place.cell[0] - s.me.cell[0]), abs(place.cell[1] - s.me.cell[1]))
        return None if apart <= cells else self._wants(("walk", place.cell))

    def _to_npc(self, s: Any, place: Any, *_: Any) -> Any:
        there = [unit for unit in s.frame.units if unit.cell == place.cell]
        return there[0] if there else Halt("npc_missing", "")

    def people(self, *cells: Cell) -> None:
        self.s.frame.units = [Unit(key=str(cell), kind=UnitKind.NPC, cell=cell) for cell in cells]

    def monster(self, class_id: int, key: str = "m", distance: int = 5, hp: int = 9) -> None:
        unit = SimpleNamespace(key=key, class_id=class_id, hp=hp, cell=(0, 0))
        self.s.monsters.append(SimpleNamespace(unit=unit, distance=distance))

    def after(self, ms: int, *, me: Cell | None = None, talked: bool = False) -> Any:
        self.s.now += ms
        self.s.me.cell = me or self.s.me.cell
        if talked:
            tour.answered(self.q, self.s.now)
        self.wish = None
        step: Any = SimpleNamespace(trial=self.trial, answers=())
        self.out = tour.step(self.s, self.q, "", step)
        return self.wish

    @property
    def at(self) -> int:
        return int(self.q.tour.at)


@pytest.fixture(autouse=True)
def _plain_steps(monkeypatch: pytest.MonkeyPatch) -> None:
    def replaced(step: Any, **more: Any) -> Any:
        return SimpleNamespace(**vars(step) | more)

    monkeypatch.setattr(tour, "replace", replaced)


def test_one_act_after_the_other_each_over_by_what_is_seen(monkeypatch: pytest.MonkeyPatch) -> None:
    p = Place(monkeypatch, (10, 12), (10, 10))
    assert p.after(0)[:2] == ("speak", (10, 10))
    # What he has to say takes its time; he is not spoken to again meanwhile.
    assert p.after(500, talked=True) is None and p.at == 0
    assert p.after(500, me=(10, 30)) == ("walk", (10, 40)) and p.at == 1
    p.monster(GUARD)
    assert p.after(500) == ("fight", [GUARD])
    p.s.monsters.clear()
    p.after(500, me=(10, 40))
    assert p.after(100) == ("walk", (20, 40))
    # Somebody fell on this round, so another one, until he comes out.
    p.after(500, me=(20, 40))
    p.after(100)
    p.after(tour.COMES_MS)
    assert p.after(100, me=(18, 40)) == ("walk", (10, 40)) and p.at == 1
    p.people((30, 40))
    assert p.after(100, me=(28, 40))[:2] == ("speak", (30, 40)) and p.at == 2
    p.people((30, 40), (40, 40))
    assert p.after(100, me=(45, 40)) == ("step", (50, 40)) and p.at == 3
    assert p.after(100, me=(50, 40)) is None
    assert p.after(tour.WORKS_MS) == ("step", (50, 36))
    p.people((80, 40))
    kind, cell, about = p.after(100, me=(70, 40))
    assert (kind, cell, about.then, about.answers[0].en) == ("speak", (80, 40), 5, "Leave.")


def test_a_door_that_has_opened_is_seen(monkeypatch: pytest.MonkeyPatch) -> None:
    # Seen live in the temple's garden: the last guard had fallen and the door stood open, but two more minutes were
    # spent on looking for guards, for only people counted as come out.
    p = Place(monkeypatch, (10, 12))
    p.q.tour.at = 1
    assert p.after(0) == ("walk", (10, 40)) and p.at == 1
    p.s.frame.units = [Unit(key="door", kind=UnitKind.WARP, cell=(30, 40))]
    p.after(100, me=(18, 40))
    assert p.at == 2
    # Whom we have spoken to has gone, though a door has opened where he stood.
    act = {"text": "", "speaks": [[30, 40]], "until": {"gone": [[30, 40]]}}
    p = Place(monkeypatch, (30, 42), (30, 40), acts=[act, ACTS[4]])
    p.after(0)
    p.s.frame.units = [Unit(key="door", kind=UnitKind.WARP, cell=(30, 40))]
    p.after(100, talked=True)
    assert p.at == 1


def test_after_a_death_what_has_been_done_is_passed_over(monkeypatch: pytest.MonkeyPatch) -> None:
    p = Place(monkeypatch, (10, 12))
    p.after(0)
    assert p.q.tour.passed, "nobody stands there any more"
    assert p.after(100) == ("walk", (10, 40)) and p.at == 1
    for cell in ((10, 40), (20, 40)):
        p.after(100, me=cell)
    p.after(100)
    p.after(tour.COMES_MS)
    p.after(100)
    assert p.at == 2, "one round through an empty room is enough"


def test_a_restart_goes_on_in_the_room_we_stand_in(monkeypatch: pytest.MonkeyPatch) -> None:
    p = Place(monkeypatch, (30, 42), (30, 40))
    assert p.after(0)[:2] == ("speak", (30, 40)) and p.at == 2


def test_only_who_can_be_hurt_and_reached_is_fought(monkeypatch: pytest.MonkeyPatch) -> None:
    p = Place(monkeypatch, (10, 12), (10, 10), never=[20344], kills=[GUARD])
    p.monster(GUARD, "far", distance=30)
    p.monster(GUARD, "near")
    assert p.after(0)[0] == "speak", "on the way to somebody nobody is looked for"
    p.s.on_us = {"gas", "plant", "wall"}
    p.monster(GAS, "gas")
    p.monster(20344, "plant")
    p.monster(GUARD, "wall", distance=NO_WAY)
    assert p.after(0) == ("fight", [GAS])
    p.q.tour = Tour(at=1)
    assert sorted(p.after(0)[1]) == [GUARD, GAS]


def test_whom_nothing_hurts_is_left(monkeypatch: pytest.MonkeyPatch) -> None:
    p = Place(monkeypatch, (10, 12), (10, 10))
    p.monster(GUARD)
    p.s.on_us, p.s.target = {"m"}, p.s.monsters[0]
    assert p.after(0) == ("fight", [GUARD])
    assert p.after(tour.IN_VAIN_MS + 1) == ("fight", [GUARD])
    assert p.after(100)[0] == "speak"


def test_so_many_are_counted_from_where_we_began(monkeypatch: pytest.MonkeyPatch) -> None:
    acts = [{"text": "", "round": [[10, 12], [20, 12]], "kills": [GUARD, GAS], "until": {"count": 3}}, ACTS[0]]
    p = Place(monkeypatch, (10, 12), acts=acts)
    p.s.context.counters = {f"kills:{GUARD}": 7}
    for cell in ((10, 12), (20, 12)) * 3:
        p.after(tour.COMES_MS, me=cell)
    assert p.at == 0, "however often the round is walked"
    p.s.context.counters |= {f"kills:{GUARD}": 9, f"kills:{GAS}": 1}
    p.after(0)
    assert p.at == 1


def test_a_quest_in_the_log_ends_an_act_only_when_the_log_is_read(monkeypatch: pytest.MonkeyPatch) -> None:
    acts = [{"text": "", "speaks": [[10, 10]], "until": {"no_log": 16354}}, ACTS[1]]
    p = Place(monkeypatch, (10, 12), (10, 10), acts=acts)
    p.s.frame.unread = ("quests",)
    p.after(0)
    assert p.at == 0
    p.s.frame.unread, p.s.frame.quests = (), (SimpleNamespace(quest_id=16354),)
    p.after(0)
    assert p.at == 0
    p.s.frame.quests = ()
    p.after(0)
    assert p.at == 1


def test_who_opens_no_window_is_clicked_once(monkeypatch: pytest.MonkeyPatch) -> None:
    acts = [
        {"text": "", "speaks": [[10, 10]], "silent": True, "wait_ms": 60_000, "until": {"out": [[40, 40]]}},
        ACTS[1],
    ]
    p = Place(monkeypatch, (10, 12), (10, 10), acts=acts)
    p.s.intent = lambda kind, args, *_: p._wants((kind.name, args["target"]))
    p.sent = False
    assert p.after(0) == ("DIALOG_TALK", "(10, 10)")
    p.sent = True
    assert p.after(100) == ("DIALOG_TALK", "(10, 10)"), "that click was put off, and does not count"
    assert p.after(50_000) is None, "the scene goes on"
    assert p.after(11_000) == ("DIALOG_TALK", "(10, 10)")
    p.people((40, 40))
    p.after(100)
    assert p.at == 1


def test_who_goes_on_speaking_over_his_head_is_not_asked_again(monkeypatch: pytest.MonkeyPatch) -> None:
    act = {"text": "", "speaks": [[10, 10]], "silent": True, "until": {"after_ms": 33_000}}
    p = Place(monkeypatch, (10, 12), (10, 10), acts=[act, ACTS[1]])
    p.s.intent = lambda kind, args, *_: p._wants((kind.name, args["target"]))
    assert p.after(0) == ("DIALOG_TALK", "(10, 10)")
    assert p.after(20_000) is None and p.at == 0
    p.after(13_000)
    assert p.at == 1


@pytest.mark.parametrize("ours", [True, False])
def test_a_window_that_opened_by_itself_is_no_talk(ours: bool) -> None:
    """The doors below Os speak up as we walk to the one behind them."""
    q, step = QuestMemory(), cast(QuestStep, SimpleNamespace(do="trial"))
    run._count(cast(Situation, SimpleNamespace(now=5)), q, step, step, ours)
    assert q.tour.talks == ours


def test_who_does_not_answer_has_said_it_before(monkeypatch: pytest.MonkeyPatch) -> None:
    acts = [{"text": "", "speaks": [[10, 10]]}, {"text": "", "speaks": [[10, 10]], "until": {"after_ms": 30_000}}]
    p = Place(monkeypatch, (10, 12), (10, 10), acts=acts)
    monkeypatch.setattr(tour.dialog, "begin", lambda *_: Halt("dialog_stuck", ""))
    p.after(0)
    p.after(100)
    assert p.at == 1
    p.after(29_000)
    assert p.at == 1, "he is still speaking"
    p.after(30_000)
    assert p.q.tour.at != 1 or p.q.tour.rounds, "and now he is through"


def test_a_guide_is_waited_for_and_asked_until_he_goes_on(monkeypatch: pytest.MonkeyPatch) -> None:
    acts = [{"text": "", "speaks": [[10, 10]], "comes_ms": 30_000, "until": {"gone": [[10, 10]]}}]
    p = Place(monkeypatch, (10, 12), acts=[*acts, {"text": "", "round": [[20, 20]]}])
    p.after(0)
    p.after(29_000)
    assert p.at == 0, "he is on his way"
    p.people((10, 10))
    assert p.after(500)[0] == "speak"
    p.after(100, talked=True)
    assert p.at == 0, "he was not ready yet"
    p.people()
    p.after(100)
    assert p.at == 1


def test_monsters_that_are_called_out_may_take_a_moment(monkeypatch: pytest.MonkeyPatch) -> None:
    p = Place(monkeypatch, (20, 20), acts=[{"text": "", "round": [[20, 20]], "comes_ms": 8_000}, *ACTS[4:]])
    for ms in (0, 100, 7_000):
        p.after(ms)
    assert p.at == 0
    p.after(8_000)
    p.after(8_100)
    assert p.at == 1


def test_a_straggler_is_not_the_one_we_wait_for(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: the third Charleston stands up after 80 seconds of talk. A robot from the corridor was beaten
    meanwhile, and we went on to the next act before she was there."""
    acts = [{"text": "", "round": [[20, 20]], "kills": [GUARD], "comes_ms": 100_000}, *ACTS[4:]]
    p = Place(monkeypatch, (20, 20), acts=acts)
    p.after(0)
    p.monster(GAS, "gas")
    p.s.on_us = {"gas"}
    assert p.after(100) == ("fight", [GAS])
    p.s.monsters, p.s.on_us = [], set()
    for _ in range(4):
        p.after(tour.COMES_MS)
    assert p.at == 0
    p.monster(GUARD)
    assert p.after(100) == ("fight", [GUARD])
    p.s.monsters = []
    p.after(100)
    p.after(100)
    assert p.at == 1


def test_a_list_without_an_end_is_given_up(monkeypatch: pytest.MonkeyPatch) -> None:
    p = Place(monkeypatch, (10, 12), acts=[{"text": "", "speaks": [[10, 10]], "until": {"leaves": True}}])
    outs = []
    for _ in range(3 * tour.MOST_ROUNDS):
        p.after(100)
        outs.append(p.out)
    assert any(isinstance(out, Halt) and out.code == "quest_stuck" for out in outs)


@pytest.mark.parametrize("fell", [True, False])
def test_what_is_said_after_a_fight_is_waited_for_when_the_file_says_how_long(
    monkeypatch: pytest.MonkeyPatch, fell: bool
) -> None:
    """Nobody comes out at the end of it: the next one stands there already and does not listen before it is over."""
    acts = [
        {"text": "打倒灰狼", "round": [[10, 40]], "wait_ms": 50_000},
        {"text": "下一個人", "speaks": [[30, 40]], "until": {"log": 1}},
    ]
    p = Place(monkeypatch, (10, 40), (30, 40), acts=acts)
    if fell:
        p.monster(GUARD)
        p.after(0)
        p.s.monsters.clear()
    p.after(100)
    p.after(100)
    p.after(tour.LATE_MS)
    p.after(100)
    assert p.at == (0 if fell else 1), "without a fight there is little to wait for"
    p.after(50_000)
    # Round once more: nobody else has come.
    for _ in range(3):
        p.after(tour.LATE_MS)
    assert p.at == 1


def test_who_is_called_by_a_talk_may_come_a_moment_after_us(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: two toads came out 2.7 seconds after we had looked for them, and Imril was not helped."""
    p = Place(monkeypatch, (10, 40), acts=[{"text": "救伊姆利", "round": [[10, 40]]}, ACTS[0]])
    p.after(100)
    p.after(100)
    p.after(tour.LATE_MS - 1_000)
    assert p.at == 0
    p.monster(GUARD)
    assert p.after(500) == ("fight", [GUARD])


def test_nobody_is_spoken_to_again_while_he_goes_on_over_his_head(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live in the maze of Oz: Miriam speaks for 18 seconds, and was clicked again after 12."""
    acts = [{"text": "找米莉安", "speaks": [[10, 40]], "silent": True, "until": {"after_ms": 20_000}}]
    p = Place(monkeypatch, (10, 42), (10, 40), acts=acts)
    clicks: list[Any] = []

    def click(*wish: Any) -> Hold:
        clicks.append(wish)
        return Hold("")

    p.s.intent = click
    # Still walking the last steps: that click is put off, and does not count.
    p.sent = False
    p.after(1_000)
    p.sent = True
    clicks.clear()
    # The client refuses it while we cast. Seen live: the first lock of a base stayed shut, and we stood before it.
    p.s.me.casting = True
    p.after(1_000)
    p.s.me.casting = False
    assert not clicks
    for _ in range(19):
        p.after(1_000)
    assert len(clicks) == 1 and p.at == 0


def test_nobody_is_spoken_to_while_we_cast(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live in the chapel of the high priest: three talks were refused at once, for a skill was being
    cast, and that was taken for a talk."""
    p = Place(monkeypatch, (10, 12), (10, 10))
    p.s.me.casting = True
    assert p.after(100) is None and p.q.tour.talks == 0
    p.s.me.casting = False
    assert p.after(100)[:2] == ("speak", (10, 10))


def test_nobody_can_walk_while_a_scene_is_played(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live in the maze of Oz: 49 seconds of it after the two toads, and the maze was given up after three ways."""
    p = Place(monkeypatch, (10, 40), acts=[{"text": "打倒兩隻灰燼蟾蜍", "round": [[10, 60]], "wait_s": 52}, ACTS[0]])
    monkeypatch.setattr(tour.travel, "go", lambda *_: Halt("no_route", "到不了"))
    p.after(100)
    p.after(40_000)
    assert isinstance(p.out, Hold) and p.at == 0
    p.after(1_000, me=(10, 45))
    p.after(tour.SCENE_MS - 1_000)
    assert isinstance(p.out, Hold), "we have walked since: it begins anew"
    p.after(tour.STILL_MS)
    assert isinstance(p.out, Halt)


def test_whoever_was_led_away_from_the_end_of_his_way_is_not_there_any_more(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live in the temple of Rachel: the last guard fell twelve cells beside the end of our way. "The navigation
    says we are there" was taken for a scene in which nobody can walk, for a minute, and the story was given up."""
    p = Place(monkeypatch, (10, 0), acts=[{"text": "打倒", "round": [[30, 0]]}])
    town = p.s.memory.town
    town.arrived = (30, 0)
    halt = Halt("no_route", "導航說已經到了")
    monkeypatch.setattr(tour.travel, "go", lambda *_: halt if town.arrived else p._wants(("walk", (30, 0))))
    assert p.after(0) is None and isinstance(p.out, Hold)
    assert p.after(tour.STILL_MS) == ("walk", (30, 0))


def test_while_nobody_can_walk_the_next_way_is_not_tried_at_once(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: a door that did not open, and seventeen steps a second that came to nothing."""
    tried = []
    p = Place(monkeypatch, (10, 40), acts=[{"text": "", "round": [[10, 60]]}, ACTS[0]])
    monkeypatch.setattr(tour.travel, "go", lambda *_: tried.append(p.s.now) or Halt("no_route", "到不了"))
    for _ in range(40):
        p.after(100)
    assert len(tried) == 3


@pytest.mark.parametrize(
    ("trial", "hp", "stands"), [({}, 100, False), ({"stays": 60}, 60, True), ({"stays": 60}, 59, False)]
)
def test_where_the_time_is_short_a_shooter_stands(
    monkeypatch: pytest.MonkeyPatch, trial: dict[str, int], hp: int, stands: bool
) -> None:
    """Seen live: a third of the hour in Sara's memories went into steps back, with 70 of 99 potions left."""
    read = job_quests._step({"when": {}, "do": "trial", "kind": "tour", **trial}).trial
    assert read == trial, "and the reader of the generated file knows it"
    p = Place(monkeypatch, (10, 12), acts=[SHUT, ACTS[0]], **read)
    p.s.me.hp, p.s.me.max_hp = hp, 100
    p.monster(GUARD)
    p.after(100)
    assert p.s.stands is stands and p.s.packs
    # The very first thing that is asked of the step back.
    s: Any = SimpleNamespace(
        config=SimpleNamespace(combat=SimpleNamespace(kite_when_closer_than=3)),
        me=p.s.me,
        hand_to_hand=False,
        sheltered=False,
        stands=True,
        skip=lambda label, why, _: said.append(why),
        where=lambda *_: None,
    )
    said: list[str] = []
    assert movement.step_back(s, cast(Any, None)) is None and "站著打" in said[0]


def walked(p: Place, ticks: int, hits: Cell | None = None) -> list[Cell]:
    """Where he goes when he is always let through, up to the act after this one. Somebody stands at ``hits``, once."""
    way: list[Cell] = []
    for _ in range(ticks):
        p.wish = None
        p.after(100)
        if p.at:
            break
        if p.wish is not None and p.wish[0] == "walk":
            way.append(p.wish[1])
            if p.wish[1] == hits:
                hits = None
                p.monster(GUARD)
                p.after(100)
                p.s.monsters.clear()
            p.after(100, me=p.wish[1] if p.wish[0] == "walk" else way[-1])
    return way


SHUT = {"text": "", "round": [[10, 12], [30, 12]], "strays": [[60, 60]], "until": {"at": [90, 90, 3]}, "wait_ms": 1}


def test_the_door_is_still_shut_and_nobody_is_left_on_the_way(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live in Sara's memories: the last of 162 guards stood 40 cells off the way."""
    p = Place(monkeypatch, (10, 12), acts=[SHUT, ACTS[0]])
    assert walked(p, 30) == [(30, 12), (60, 60), (30, 12)], "beside the way, back to the door, and only then on"
    assert p.at == 1


@pytest.mark.parametrize("hits", [(60, 60), (30, 12)])
def test_whoever_was_found_begins_the_round_again(monkeypatch: pytest.MonkeyPatch, hits: Cell) -> None:
    """Beside the way first, when somebody was fought on it: a lap of the same way took a minute, and found nobody."""
    p = Place(monkeypatch, (10, 12), acts=[SHUT, ACTS[0]])
    way = walked(p, 60, hits=hits)
    assert way == [(30, 12), (60, 60), (30, 12), (10, 12), (30, 12), (60, 60), (30, 12)] and p.at == 1


def test_after_a_fight_the_round_is_walked_once_more(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live in the villa of the high priest: one of eleven was left behind a corner, and nothing went on."""
    p = Place(monkeypatch, (10, 12), acts=[{"text": "", "round": [[10, 12], [30, 12]]}, ACTS[0]])
    p.monster(GUARD)
    assert p.after(100) == ("fight", [GUARD])
    p.s.monsters.clear()
    p.after(100)
    assert p.after(100) == ("walk", (30, 12))
    p.after(100, me=(30, 12))
    p.after(100)
    assert p.after(100) == ("walk", (10, 12)), "another lap, for one may have been left"
    p.after(100, me=(10, 12))
    p.after(100, me=(30, 12))
    p.after(100)
    p.after(100)
    assert p.at == 1, "nobody was there any more"


def test_what_somebody_dropped_is_picked_up_and_what_is_in_the_bag_is_done(monkeypatch: pytest.MonkeyPatch) -> None:
    acts = [{"text": "", "picks": [10, 10], "item": 25154}, {"text": "", "round": [[20, 20]]}]
    p = Place(monkeypatch, (30, 10), acts=acts)
    p.s.frame.ground_items, p.s.frame.bag = [], []
    p.s.intent = lambda kind, args, *_: p._wants((kind.name, args["key"]))
    assert p.after(0) == ("walk", (10, 10))
    p.s.frame.ground_items = [
        SimpleNamespace(key=str(at), item_id=item, amount=1, cell=(at, 10)) for at, item in ((12, 501), (14, 25154))
    ]
    assert p.after(500, me=(13, 10)) == ("PICK_UP", "14")
    p.s.frame.ground_items, p.s.frame.bag = [], [SimpleNamespace(item_id=25154, amount=1)]
    p.after(500)
    assert p.at == 1


def test_what_nobody_dropped_is_not_waited_for_all_day(monkeypatch: pytest.MonkeyPatch) -> None:
    acts = [{"text": "", "picks": [10, 10], "item": 25154}, {"text": "", "round": [[20, 20]]}]
    p = Place(monkeypatch, (10, 10), acts=acts)
    p.s.frame.ground_items, p.s.frame.bag = [], []
    p.after(0)
    p.after(tour.WORKS_MS)
    p.after(100)
    assert p.at == 1


def test_whoever_speaks_up_when_he_is_stepped_on_may_go_on_for_a_while(monkeypatch: pytest.MonkeyPatch) -> None:
    acts = [{"text": "", "treads": [10, 10], "until": {"after_ms": 30_000}}, {"text": "", "round": [[20, 20]]}]
    p = Place(monkeypatch, (10, 10), acts=acts)
    p.after(0)
    assert p.after(29_000) is None and p.at == 0, "nobody steps off meanwhile"
    p.after(1_000)
    assert p.at == 1


def test_who_opens_a_door_at_his_feet_is_spoken_to_from_afar(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: we stood in the door that the tree opened, were taken along while it still spoke, and could
    neither fight nor walk until the server had heard our answer."""
    acts = [{"text": "砍樹", "speaks": [[10, 10]], "back": [13, 10]}, ACTS[1]]
    p = Place(monkeypatch, (11, 10), (10, 10), acts=acts)
    monkeypatch.setattr(tour.travel, "npc_there", p._to_npc)
    assert p.after(0) == ("step", (13, 10))
    assert p.after(100, me=(13, 10))[:2] == ("speak", (10, 10))


def test_a_chat_room_is_waited_in_for_our_turn(monkeypatch: pytest.MonkeyPatch) -> None:
    acts = [{"text": "", "waits": [10, 10], "chat": ["競技場", "Arena"], "until": {"at": [50, 50, 3]}}, ACTS[1]]
    p = Place(monkeypatch, (10, 12), acts=acts)
    monkeypatch.setattr(tour.arena, "wait", lambda _s, _q, _l, room, _me: p._wants((room["stand"], room["saves"])))
    assert p.after(0) == ([10, 10], False), "it is no place to come back to"
    p.after(100, me=(50, 50))
    assert p.at == 1


@pytest.mark.parametrize(
    ("me", "to", "seen"),
    [
        ((87, 101), (92, 101), False),
        ((87, 101), (92, 98), True),
        ((78, 90), (98, 90), True),
        ((90, 95), (92, 98), False),
    ],
)
def test_a_fight_beside_a_watchtower_does_not_lead_into_its_sight(me: Cell, to: Cell, seen: bool) -> None:
    """Seen live in the base of Thor: each step back from six soldiers into the sight of a tower called six more. Who
    stands in its sight has been seen already."""
    s: Any = SimpleNamespace(me=SimpleNamespace(cell=me))
    step = Intent(ActionKind.MOVE_TO, {"x": to[0], "y": to[1]}, Priority.COMBAT, "", "", Epochs(1, 1, 1))
    assert tour.course._is_seen(s, step, {"shuns": [[81, 85, 95, 99]]}) is seen


def test_whoever_is_on_another_floor_goes_on_from_there(monkeypatch: pytest.MonkeyPatch) -> None:
    """Mistwood Maze: one-way doors. After a death one stands at the entrance again, and a fight may push one through
    the wrong door. The act that was next cannot be walked to from there."""
    acts = [
        {"text": "過門", "treads": [5, 0], "until": {"at": [20, 0, 2]}, "on": 0},
        {"text": "過門", "treads": [25, 0], "until": {"at": [40, 0, 2]}, "on": 1},
        {"text": "找龍", "round": [[45, 0]], "on": 2},
        {"text": "走回來", "treads": [65, 0], "until": {"at": [20, 0, 2]}, "on": 3},
    ]
    floors = [[[0, 0, 9]], [[0, 20, 29]], [[0, 40, 49]], [[0, 60, 69]]]
    place = Place(monkeypatch, (2, 0), acts=acts, floors=floors)
    assert (place.after(0), place.at) == (("step", (5, 0)), 0)
    place.after(100, me=(21, 0))
    assert place.at == 1
    place.after(100, me=(62, 0))
    assert place.at == 3
    place.after(100, me=(21, 0))
    assert place.at == 1, "and from there as before"
    place.after(100, me=(15, 0))
    assert place.at == 1, "in a doorway, on no floor that we know"
