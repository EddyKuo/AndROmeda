"""Whoever opens a private instance speaks only to the leader of a party, so one is made of nobody but us."""

from __future__ import annotations

from collections.abc import Sequence
from dataclasses import replace

import pytest

from ro_agent.behavior import company
from ro_agent.behavior.job_quest import own_party, run
from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import travel
from ro_agent.config.job_quests import Answer, QuestStep, When
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, Intent, Mode, PartyInfo, PartyMember, Ticket, TicketState
from ro_agent.sources.mock_town import TownWorld, demo_profile

GUARD = ("prontera", 150, 150)
CREATE, ENTER = Answer("打開門。", "Open the door."), Answer("進入。", "Enter.")
DOOR = QuestStep(
    when=When(quests=(11719,)),
    do="talk",
    party=True,
    npcs=(GUARD,),
    stops=tuple(QuestStep(when=When(), do="talk", npcs=(GUARD,), answers=(answer,)) for answer in (CREATE, ENTER)),
)


def situation(
    info: PartyInfo | None, members: Sequence[PartyMember] | None = (), tickets: Sequence[Ticket] = ()
) -> Situation:
    frame = TownWorld(1_000, 1).frame(1)
    here = None if members is None else tuple(members)
    frame = replace(frame, party_info=info, party=here, self=replace(frame.self, name="小艾"))
    return Situation(PlanContext(frame, demo_profile(), tuple(tickets), Mode.ACTIVE), Memory(), (), None, True)


def one(name: str, *, us: bool = True, leader: bool = True) -> PartyMember:
    return PartyMember(key=name, name=name, is_self=us, leader=leader)


def told(out: Outcome) -> str:
    assert isinstance(out, Hold | Halt)
    return out.reason


def test_a_party_is_made_before_the_door_is_asked_for() -> None:
    out = run._lead(situation(PartyInfo()), QuestMemory(), DOOR, "歐茲迷宮")
    assert isinstance(out, Intent) and out.kind is ActionKind.PARTY_CREATE and out.args == {"name": "小艾"}


def test_with_a_party_of_our_own_we_go_to_the_door() -> None:
    out = run._lead(situation(PartyInfo("小艾"), [one("小艾")]), QuestMemory(), DOOR, "歐茲迷宮")
    assert not (isinstance(out, Intent) and out.kind is ActionKind.PARTY_CREATE) and not isinstance(out, Halt)


def test_the_first_talk_opens_it_and_the_next_one_goes_in() -> None:
    s, q = situation(PartyInfo("小艾"), [one("小艾")]), QuestMemory()
    asked = []
    for q.tries in range(4):
        asked.append(run._whom(s, q, DOOR).answers)
    assert asked == [(CREATE,), (ENTER,), (CREATE,), (ENTER,)]


def test_a_door_that_does_not_show_leads_back_to_its_guard() -> None:
    """Seen live: the rookie before the laboratory first talks about the gate, and only the second time he opens it."""
    here = PartyInfo("小艾"), [one("小艾")]
    q, memory = QuestMemory(tries=1), Memory()
    for now in (0, travel.APPEAR_MS):
        s = situation(*here)
        frame = replace(s.frame, now_ms=now, units=(), self=replace(s.frame.self, map=GUARD[0], cell=GUARD[1:]))
        s = Situation(replace(s.context, frame=frame), memory, (), None, True)
        assert isinstance(run._lead(s, q, DOOR, "研究所"), Hold)
    assert q.tries == 2 and run._whom(s, q, DOOR).answers == (CREATE,)


def test_an_instance_that_lives_on_is_waited_for() -> None:
    """Seen live: from the base of Thor straight on to the temple of Rachel, and from the base of the heart hunters to
    the laboratory. The second instance could not be opened and the story was given up, for the first one lives on for
    five minutes; and out of the party the server lets nobody meanwhile."""
    s, q = situation(PartyInfo("小艾"), [one("小艾")]), QuestMemory()
    for q.tries in range(own_party.STALE_TRIES):
        assert own_party.outlast(s, q, "歐茲迷宮") is None
    start, waited = s.now, 0
    for minute in range(own_party.STALE_WAITS):
        q.tries = own_party.STALE_TRIES
        for now in (start + minute * own_party.STALE_MS, start + (minute + 1) * own_party.STALE_MS - 1):
            later = Situation(replace(s.context, frame=replace(s.frame, now_ms=now)), s.memory, (), None, True)
            assert isinstance(own_party.outlast(later, q, "歐茲迷宮"), Hold)
        end = replace(s.frame, now_ms=start + (minute + 1) * own_party.STALE_MS)
        assert own_party.outlast(Situation(replace(s.context, frame=end), s.memory, (), None, True), q, "歐") is None
        assert q.tries == 0
        waited += own_party.STALE_MS
    assert waited >= 300_000
    # If that was not it, the door is asked as often as ever.
    q.tries = own_party.STALE_TRIES
    assert own_party.outlast(s, q, "歐茲迷宮") is None


def test_nobody_opens_it_in_the_party_of_somebody_else() -> None:
    s = situation(PartyInfo("大家"), [one("小艾", leader=False), one("阿德", us=False)])
    out = own_party.lead(s, "歐茲迷宮")
    assert isinstance(out, Halt) and "不是隊長" in told(out)


def test_what_cannot_be_seen_is_said() -> None:
    assert "看不到隊伍" in told(own_party.lead(situation(None, None), "歐茲迷宮"))


def test_a_name_that_is_taken_gets_a_number() -> None:
    s = situation(PartyInfo())
    s.memory.town.failures[ActionKind.PARTY_CREATE] = 1, "已經有這個隊伍"
    out = own_party.lead(s, "歐茲迷宮")
    assert isinstance(out, Intent) and out.args == {"name": "小艾2"}
    s.memory.town.failures[ActionKind.PARTY_CREATE] = own_party.MAX_REFUSALS, "已經有這個隊伍"
    assert "已經有這個隊伍" in told(own_party.lead(s, "歐茲迷宮"))


def test_it_is_asked_for_once() -> None:
    sent = Ticket("p-1", "", ActionKind.PARTY_CREATE, TicketState.SENT, {"name": "小艾"})
    assert isinstance(own_party.lead(situation(PartyInfo(), tickets=[sent]), "歐茲迷宮"), Hold)


@pytest.mark.parametrize("own", ["小艾", "一二三四五六七八九十一", "abcdefghijklmnopqrstuvw"])
def test_the_name_fits_into_what_the_game_has_room_for(own: str) -> None:
    for number in range(own_party.MAX_REFUSALS):
        assert len(own_party.name_of(own, number).encode("cp950")) <= own_party.NAME_BYTES
    assert own_party.name_of(own) == own


def test_whoever_trains_with_others_leaves_the_one_of_the_instance() -> None:
    s = situation(PartyInfo("小艾", items="each"), [one("小艾")])
    profile = demo_profile(party={"name": "練功隊", "leader": "阿德", "members": ["小艾"], "start": 1})
    s = Situation(replace(s.context, profile=profile), Memory(), (), None, True)
    out = company.form(s)
    assert isinstance(out, Intent) and out.kind is ActionKind.PARTY_LEAVE and out.args == {"party": "小艾"}


def test_a_party_with_others_in_it_is_left_alone() -> None:
    assert own_party.is_ours(situation(PartyInfo("小艾"), [one("小艾")]))
    assert not own_party.is_ours(situation(PartyInfo("小艾"), [one("小艾"), one("阿德", us=False)]))
    assert not own_party.is_ours(situation(PartyInfo("大家"), [one("小艾")]))
