"""What has no words for us: rocks to dig at and fish, and monsters that no quest counts."""

from __future__ import annotations

from dataclasses import replace
from types import SimpleNamespace
from typing import Any, cast

import pytest

from ro_agent.behavior.job_quest import dialog, gather, progress, run, way
from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Halt, Hold, Situation
from ro_agent.behavior.town.travel import APPEAR_MS
from ro_agent.config import job_quests
from ro_agent.config.job_quests import HuntingPlace, JobQuest, Material, QuestStep, When
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, Intent, Mode, Quest, SelfState, Ticket, TicketState, Unit, UnitKind
from ro_agent.sources.mock_town import FIELD, TownWorld, demo_profile

ROCKS = ((FIELD, 103, 100), (FIELD, 97, 100))
DIG = QuestStep(when=When(), do="talk", npcs=ROCKS, in_turn=True, silent_ms=12_000, tries=9)
BAR_MS = 10_000


def beside_the_rocks(
    there: dict[str, tuple[int, int]], step: QuestStep = DIG, known: Memory | None = None
) -> tuple[Memory, Any]:
    me = SelfState(map=FIELD, cell=(100, 100), hp=1_000, max_hp=1_000, alive=True, casting=False, sitting=False)
    frame, memory = TownWorld(1_000, 1).frame(1), known or Memory()

    def look(at_ms: int, *tickets: Ticket) -> Any:
        rocks = tuple(Unit(key=key, kind=UnitKind.NPC, name="石頭", cell=cell) for key, cell in there.items())
        now = replace(frame, self=me, units=rocks, now_ms=at_ms, dialog=None, tickets=tickets)
        s = Situation(PlanContext(now, demo_profile(), (), Mode.ACTIVE), memory, (), None, True)
        return run._lead(s, memory.quest, step, "找礦石")

    return memory, look


def test_a_rock_is_given_the_time_of_its_bar_and_then_the_next_one_is_tried() -> None:
    memory, look = beside_the_rocks({"rock": (103, 100), "other": (97, 100)})
    begun = look(1_000)
    assert isinstance(begun, Intent) and begun.args["target"] == "rock"
    # The client has clicked. No window will ever open.
    click = Ticket("n-1", "", ActionKind.DIALOG_TALK, TicketState.CONFIRMED, {"target": "rock"}, 1_000, 1_100)
    for now in range(1_100, 1_000 + BAR_MS + 500, 500):
        waits = look(now, click)
        assert isinstance(waits, Hold) and "進度條" in waits.reason
    assert not memory.quest.tries
    following = look(13_500, click)
    assert memory.quest.tries == 1
    assert isinstance(following, Intent) and following.args["target"] == "other"


@pytest.mark.parametrize(("stood_ms", "doors"), [(2_000, 1), (200, 0)], ids=["tried", "only just there"])
def test_whoever_is_driven_off_a_place_goes_on_to_the_next_one(stood_ms: int, doors: int) -> None:
    """Seen live in the temple of Odin: one of five places lets us in. The crowd at the third drove the ranger off
    before the four seconds were up, and she kept coming back to it."""
    places = replace(DIG, do="warp", npcs=((FIELD, 100, 100), (FIELD, 160, 100)), silent_ms=0)
    memory, look = beside_the_rocks({}, places)
    assert isinstance(look(1_000), Hold)
    gone = replace(places, npcs=((FIELD, 120, 100), (FIELD, 160, 100)))
    # A wing has carried us twenty cells away.
    _, look = beside_the_rocks({}, gone, memory)
    look(1_000 + stood_ms)
    assert memory.quest.course.doors == doors


@pytest.mark.parametrize(("tries", "in_turn", "times"), [(2, False, 2), (5, False, 5), (4, True, 4), (1, True, 2)])
def test_a_portal_that_does_nothing_is_given_up(tries: int, in_turn: bool, times: int) -> None:
    """Review 967: off it and on again, for as long as the program ran. Each of several is tried once at least."""
    way_on = replace(DIG, do="warp", npcs=((FIELD, 100, 100), (FIELD, 101, 100)), silent_ms=0, reach=2)
    memory, look = beside_the_rocks({}, replace(way_on, tries=tries, in_turn=in_turn))
    out, now, off = None, 1_000, 0
    while not isinstance(out, Halt):
        assert now < 60_000
        out = look(now)
        off += isinstance(out, Intent)
        now += 500
    assert (out.code, off) == ("quest_stuck", times - 1) and "都沒有反應" in out.reason
    assert not memory.quest.course.doors and isinstance(look(now), Hold), "after a while it is tried again"


def test_of_two_on_one_cell_the_other_is_asked_when_the_first_does_not_answer() -> None:
    """Seen live: the man in ice and the same man freed stand on one cell, and only one of them speaks."""
    word = replace(DIG, npcs=((FIELD, 103, 100),), silent_ms=0)
    _, look = beside_the_rocks({"frozen": (103, 100), "freed": (103, 100)}, word)
    asked = look(1_000)
    assert isinstance(asked, Intent)
    first, second = asked.args["target"], ({"frozen", "freed"} - {asked.args["target"]}).pop()
    click = Ticket("n-1", "", ActionKind.DIALOG_TALK, TicketState.CONFIRMED, {"target": first}, 1_000, 1_100)
    assert isinstance(look(5_000, click), Hold)
    assert isinstance(look(1_100 + dialog.OPEN_MS, click), Hold)
    following = look(1_600 + dialog.OPEN_MS, click)
    assert isinstance(following, Intent) and following.args["target"] == second
    # Nor does this one: then it is nobody here.
    also = Ticket("n-2", "", ActionKind.DIALOG_TALK, TicketState.CONFIRMED, {"target": second}, 11_600, 11_700)
    assert isinstance(look(12_000, click, also), Hold)
    assert isinstance(look(12_000 + dialog.OPEN_MS, click, also), Halt)


def test_a_scene_that_changes_the_quest_before_its_time_is_over_is_followed_by_a_new_word() -> None:
    """Seen live: 29 seconds after the click the next quest was in the log, of the 45 that were allowed, and Muyeon was
    held to have said nothing for half a minute. The story was put aside for hours."""
    scene = replace(DIG, npcs=((FIELD, 103, 100),), silent_ms=45_000)
    memory, look = beside_the_rocks({"muyeon": (103, 100)}, scene)
    assert isinstance(look(1_000), Intent)
    click = Ticket("n-1", "", ActionKind.DIALOG_TALK, TicketState.CONFIRMED, {"target": "muyeon"}, 1_000, 1_100)
    assert isinstance(look(29_000, click), Hold)
    _, look = beside_the_rocks({"muyeon": (103, 100)}, replace(scene, silent_ms=0, key="next"), memory)
    following = look(30_000, click)
    assert isinstance(following, Intent) and following.kind is ActionKind.DIALOG_TALK


def test_a_bar_is_not_begun_in_the_middle_of_a_fight() -> None:
    """A word with whoever gives a quest takes a second and may be had among monsters. The first blow ends a bar."""
    talk = replace(DIG, silent_ms=0)
    quest = cast(JobQuest, SimpleNamespace(reward=object()))
    me = SimpleNamespace(cell=(101, 100), hp=1_000, max_hp=1_000, map=FIELD)
    s = cast(Situation, SimpleNamespace(me=me))
    assert run._quick_word(s, quest, talk) and not run._quick_word(s, quest, DIG)


def test_that_no_rock_answers_is_no_refusal() -> None:
    memory, look = beside_the_rocks({"rock": (103, 100), "other": (97, 100)})
    # What the clicks at three rocks before have come to, long after their bars were over.
    memory.town.failures[ActionKind.DIALOG_TALK] = (dialog.MAX_REFUSALS, "沒有發生的跡象")
    assert isinstance(look(1_000), Intent)
    # This one does not let us speak to it at all.
    memory.town.failures[ActionKind.DIALOG_TALK] = (dialog.MAX_REFUSALS, "太遠")
    assert isinstance(look(1_500), Halt)


@pytest.mark.parametrize("stands", [{}, {ROCKS[0]: (101, 100)}])
def test_a_rock_that_is_gone_for_a_while_is_passed_over(stands: dict[Any, Any]) -> None:
    """Also one in the wall, before which the generator has us stand on a cell of its own."""
    memory, look = beside_the_rocks({"other": (97, 100)}, replace(DIG, stands=stands))
    now, out = 1_000, look(1_000)
    while not memory.quest.tries:
        now += 500
        assert now < 2_000 + 2 * APPEAR_MS and isinstance(out, Hold)
        out = look(now)
    following = look(now + 500)
    assert isinstance(following, Intent) and following.args["target"] == "other"


@pytest.mark.parametrize(("silent_ms", "fights"), [(12_000, True), (0, False)])
def test_whoever_is_on_us_goes_first_where_a_bar_has_to_run(
    monkeypatch: pytest.MonkeyPatch, silent_ms: int, fights: bool
) -> None:
    """Each blow ends the bar. Who only has something to say is spoken to all the same."""
    blow = Hold("先打掉追來的怪")
    monkeypatch.setattr(run.beset, "beside", lambda s, q, step: True)
    monkeypatch.setattr(run.beset, "near", lambda s, step: True)
    monkeypatch.setattr(run.beset, "fly_nearer", lambda s, q, step, label: None)
    monkeypatch.setattr(run.beset, "fight_back", lambda s, label, near: blow)
    q = QuestMemory(talk=dialog.QuestTalk("rock", 1_000, 1_000, DIG, ""))
    s = cast(
        Situation,
        SimpleNamespace(
            now=2_000,
            me=SimpleNamespace(map=FIELD, cell=(100, 100)),
            frame=SimpleNamespace(dialog=None),
            memory=SimpleNamespace(quest=q),
        ),
    )
    due = cast(Any, SimpleNamespace(step=replace(DIG, silent_ms=silent_ms, fight_back=True), name="找礦石"))
    assert run._is_beset(s, due) is (blow if fights else run.GO_ON)
    assert (q.talk is None) is fights


@pytest.mark.parametrize(
    ("on_us", "engaged", "fights"), [(3, False, True), (2, False, False), (1, True, True), (0, True, False)]
)
def test_on_a_map_before_his_own_we_fight_when_they_hold_us(
    monkeypatch: pytest.MonkeyPatch, on_us: int, engaged: bool, fights: bool
) -> None:
    """The field before the tower of Eclage, where twenty held a windhawk on one cell until it had to go home."""
    blow = Hold("先打掉追來的怪")
    monkeypatch.setattr(run.beset, "fight_back", lambda s, label: blow)
    s = cast(
        Situation,
        SimpleNamespace(
            now=2_000,
            me=SimpleNamespace(map="ecl_fild01", cell=(100, 100)),
            on_us=frozenset(f"m{n}" for n in range(on_us)),
            frame=SimpleNamespace(dialog=None),
            memory=SimpleNamespace(quest=QuestMemory(), target="m0", engaged=lambda key: engaged),
        ),
    )
    for step in (replace(DIG, fight_back=True), replace(DIG, fight_back=False)):
        due = cast(Any, SimpleNamespace(step=step, name="找礦石"))
        assert run._is_beset(s, due) is (blow if fights and step.fight_back else run.GO_ON)


def test_of_several_people_the_one_who_is_not_there_is_passed_over() -> None:
    """The researcher's creature in Mora: it hides for an hour, or comes out when one steps into a pool."""
    creature = {"npcs": [[FIELD, 103, 100]], "pages": 600}
    pools = {"npcs": [[FIELD, 97, 100], [FIELD, 95, 100]], "touch": True}
    step = job_quests._step({"when": {}, "do": "talk", "in_turn": True, "wear": [2782], "stops": [creature, pools]})
    assert [(stop.pages, stop.wear) for stop in step.stops] == [(600, (2782,)), (0, (2782,))]
    step = replace(step, stops=tuple(replace(stop, wear=()) for stop in step.stops))
    memory, look = beside_the_rocks({}, step)
    now, out = 1_000, look(1_000)
    while not memory.quest.tries:
        now += 500
        assert now < 2_000 + 2 * APPEAR_MS and isinstance(out, Hold)
        out = look(now)
    first = look(now + 500)
    assert isinstance(first, Intent) and first.kind is ActionKind.MOVE_TO and first.args["x"] == 97
    memory.quest.course.doors += 1
    second = look(now + 1_000)
    assert isinstance(second, Intent) and second.args["x"] == 95, "nothing came of the first pool"


PLACE = HuntingPlace(map="moc_fild22b", map_name="裂縫", hunt=((1851, "傭兵"),), bosses=(), waypoints=((200, 200),))
SOLDIERS = Material(item=1851, name="傭兵", count=40, places=(PLACE,), quest=10078, tally=True)
FIGHT = QuestStep(when=When(quests=(10078,), orders=(6,)), do="gather", key="10078", items=(SOLDIERS,), then=5)


def test_kills_that_no_quest_counts_are_counted_from_the_beginning_of_the_hunt() -> None:
    q, counters = QuestMemory(order=6), {"kills:1851": 7}
    s = cast(Situation, SimpleNamespace(memory=SimpleNamespace(quest=q), context=SimpleNamespace(counters=counters)))
    assert progress.have(s, SOLDIERS) == 0
    counters["kills:1851"] = 46
    assert progress.have(s, SOLDIERS) == 39 and gather.wanted(s, q, replace(FIGHT, zeny=0)) == SOLDIERS
    counters["kills:1851"] = 47
    assert gather.wanted(s, q, FIGHT) is None
    # Whoever is told to begin once more begins at nothing.
    talk = dialog.QuestTalk(None, 0, 0, replace(FIGHT, do="talk", then=6), "")
    dialog._next_in_order(q, talk)
    assert progress.have(s, SOLDIERS) == 0


def test_after_the_last_of_them_or_when_no_more_come_somebody_is_asked() -> None:
    for killed, vain_ms, over in ((39, 0, False), (40, 0, True), (12, gather.NO_MORE_MS, True)):
        q = QuestMemory(order=6, tallied={1851: 0}, vain_ms=vain_ms)
        counters = {"kills:1851": killed}
        s = cast(
            Situation, SimpleNamespace(memory=SimpleNamespace(quest=q), context=SimpleNamespace(counters=counters))
        )
        assert gather.counted_out(s, q, FIGHT, gather.wanted(s, q, FIGHT)) is over
        assert q.order == (5 if over else 6)


def test_who_closes_his_window_for_a_scene_is_spoken_to_until_he_goes_on() -> None:
    """Seen live: Eisen Werner lets his window go for four seconds. The client took the next one for the rest of the old
    one and sent it away, with "cancel" for its menu, so the story began anew each time."""
    memory, _ = beside_the_rocks({})
    me = SelfState(map=FIELD, cell=(100, 100), hp=1_000, max_hp=1_000, alive=True, casting=False, sitting=False)
    frame = replace(TownWorld(1_000, 1).frame(1), self=me, dialog=None)

    def look(at_ms: int, *tickets: Ticket) -> Any:
        now = replace(frame, now_ms=at_ms, tickets=tickets)
        s = Situation(PlanContext(now, demo_profile(), (), Mode.ACTIVE), memory, (), None, True)
        return dialog.resumes(s, memory.quest)

    memory.quest.talk = dialog.QuestTalk("werner", 0, 0, DIG, "把話問完", opened=True)
    assert look(1_000) is None, "nobody has said that he goes on"
    memory.quest.talk.about = replace(DIG, resumes_ms=6_000)
    first = look(1_000)
    assert isinstance(first, Intent) and first.kind is ActionKind.DIALOG_TALK and first.args["target"] == "werner"
    memory.quest.talk.called = True
    assert isinstance(look(6_500), Hold)
    assert look(7_000) is None, "that was all"


def test_nobody_is_asked_to_go_on_once_the_log_wants_something_else() -> None:
    """Seen live: the manager of the mansion had said all of it, and was spoken to twice a second for ever."""
    talk_to = replace(DIG, silent_ms=0, resumes_ms=20_000)
    steps = (replace(talk_to, when=When(quests=(17333,))), replace(DIG, when=When(quests=(17334,)), silent_ms=0))
    quest = JobQuest(
        job="story",
        name="轉播器",
        ids=frozenset(),
        before=frozenset(),
        zeny=0,
        base_level=0,
        awaits=(),
        quests=frozenset({17333, 17334}),
        keep=frozenset(),
        weapon=0,
        weaker=frozenset(),
        steps=steps,
    )
    me = SelfState(map=FIELD, cell=(100, 100), hp=1_000, max_hp=1_000, alive=True, casting=False, sitting=False)
    frame = replace(TownWorld(1_000, 1).frame(1), self=me, dialog=None, unread=())

    def look(quest_id: int) -> Any:
        memory = Memory()
        memory.quest.job, memory.quest.index = "story", 0
        memory.quest.talk = dialog.QuestTalk("manager", 0, 0, steps[0], "說話", opened=True)
        now = replace(frame, now_ms=1_000, quests=(Quest(quest_id, "", None),))
        return run._find(Situation(PlanContext(now, demo_profile(), (), Mode.ACTIVE), memory, (), None, True), quest)

    waits, goes_on = look(17333), look(17334)
    assert isinstance(waits, Intent) and waits.args["target"] == "manager"
    assert isinstance(goes_on, run.Due) and goes_on.step is steps[1]


def twins_are_asked(step: QuestStep, *keys: str) -> tuple[list[str], list[Any]]:
    """Whom we speak to and where we walk, until it is given up. Nobody ever answers."""
    memory, _ = beside_the_rocks({})
    me = SelfState(map=FIELD, cell=(100, 100), hp=1_000, max_hp=1_000, alive=True, casting=False, sitting=False)
    twins = tuple(Unit(key=key, kind=UnitKind.NPC, name="斯基亞", cell=(103, 100)) for key in keys)
    frame = replace(TownWorld(1_000, 1).frame(1), self=me, units=twins, dialog=None)
    done: list[Any] = []
    for now in range(1_000, 40_000, 500):
        s = Situation(PlanContext(replace(frame, now_ms=now), demo_profile(), (), Mode.ACTIVE), memory, (), None, True)
        out = run._lead(s, memory.quest, step, "說話")
        if isinstance(out, Intent):
            what = out.args.get("target") or (out.args["x"], out.args["y"])
            done += [] if what in done else [what]
        if isinstance(out, Halt):
            return done, [out.code]
    return done, []


TWIN = replace(DIG, npcs=((FIELD, 103, 100),), in_turn=False, silent_ms=0)


def test_of_two_on_one_cell_the_other_one_is_tried_when_the_first_says_nothing() -> None:
    """Seen live: Skia Nerius in the palace of Prontera, once in the shape of her sister, who had nothing to say."""
    assert twins_are_asked(TWIN, "a", "b") == (["a", "b"], ["dialog_stuck"])


def test_who_says_nothing_is_not_the_one_who_is_yet_to_come_out() -> None:
    done, _ = twins_are_asked(replace(TWIN, comes_out=(120, 100)), "a")
    assert done == ["a", (120, 100)]


NEAREST = replace(DIG, npcs=((FIELD, 130, 100), (FIELD, 60, 100), (FIELD, 103, 100)), nearest=True, silent_ms=0)


def test_of_places_that_are_all_the_same_the_nearest_is_gone_to_first() -> None:
    """Seen live: seven traces of a crocodile in a wood full of monsters, gone to in the order of the script. Whenever a
    wing took the ranger out of the crowd she came down beside another one, and walked by it."""
    memory, frame = Memory(), TownWorld(1_000, 1).frame(1)

    def whom(cell: tuple[int, int], now_ms: int) -> tuple[str, int, int]:
        me = SelfState(map=FIELD, cell=cell, hp=1_000, max_hp=1_000, alive=True, casting=False, sitting=False)
        now = replace(frame, self=me, units=(), dialog=None, now_ms=now_ms)
        s = Situation(PlanContext(now, demo_profile(), (), Mode.ACTIVE), memory, (), None, True)
        return way._nearest(s, NEAREST, FIELD)

    assert whom((100, 100), 1_000) == (FIELD, 103, 100)
    # On foot the mind is not changed half-way: 117 is as near to the other one.
    assert whom((118, 100), 2_000) == (FIELD, 103, 100)
    # A wing.
    assert whom((70, 100), 3_000) == (FIELD, 60, 100)
    # Asked, and nothing has changed: the nearest of the others, and not this one before it has grown again.
    memory.quest.tries += 1
    assert whom((61, 100), 4_000) == (FIELD, 103, 100)
    assert whom((61, 140), 60_000) == (FIELD, 60, 100)
