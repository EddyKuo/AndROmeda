"""The copy of the host's state, its clock, its operations and its words, without a socket."""

from __future__ import annotations

from collections.abc import Sequence
from typing import Any, get_args

import pytest
from fake_host import item, monster, standard_world

from ro_agent.config.models import Element, Race, Size
from ro_agent.engine.types import ActionKind, Epochs, ItemPick, MakeList, TicketState
from ro_agent.ipc import ledger as ledger_module
from ro_agent.ipc.convert import SECTIONS, Converter, allowed, game_event
from ro_agent.ipc.errors import Gap
from ro_agent.ipc.host_clock import HostClock
from ro_agent.ipc.ledger import Ledger
from ro_agent.ipc.mirror import Copy, Mirror, Pages
from ro_agent.ipc.protocol import EventMessage, SyncReply, TicketSummary

HEAD: dict[str, Any] = {"streamId": "s1", "sessionEpoch": 1, "mapEpoch": 1, "accessEpoch": 1, "eventSeq": 10}
UNITS = ("units",)


def reply(sections: dict[str, Any] | None = None, *, events: Sequence[int] = (), **more: Any) -> SyncReply:
    told = [{"seq": seq, "type": "UnitSeen"} for seq in events]
    return SyncReply.model_validate({**HEAD, "sections": sections or {}, "events": told, **more})


def full(revision: int, **records: Any) -> dict[str, Any]:
    return {"mode": "full", "revision": revision, "data": records}


def delta(base: int, revision: int, removed: Sequence[str] = (), **upsert: Any) -> dict[str, Any]:
    return {"mode": "delta", "baseRevision": base, "revision": revision, "removed": list(removed), "upsert": upsert}


@pytest.fixture
def mirror() -> Mirror:
    copy = Mirror()
    copy.begin(reply({"units": full(5, a=1, b=2)}), UNITS)
    return copy


# --- the copy ----------------------------------------------------------------------------------


def test_changes_are_applied(mirror: Mirror) -> None:
    news = mirror.apply(reply({"units": delta(5, 7, ["a", "b"], b=3, c=4)}, events=[11, 12], eventSeq=12), 10, UNITS)
    assert mirror.sections["units"].data == {"b": 3, "c": 4}
    assert mirror.known_revisions() == {"units": 7} and mirror.event_seq == 12
    assert [event.seq for event in news.events] == [11, 12]


def test_unchanged_keeps_the_same_copy(mirror: Mirror) -> None:
    before = mirror.sections["units"]
    mirror.apply(reply({"units": {"mode": "unchanged", "revision": 5}}), 10, UNITS)
    assert mirror.sections["units"] is before


def test_an_empty_whole_replaces_and_a_missing_one_is_unknown(mirror: Mirror) -> None:
    mirror.apply(reply({"units": full(6)}), 10, UNITS)
    assert mirror.sections["units"].data == {}
    mirror.apply(reply(), 10, UNITS)
    assert mirror.sections["units"].data is None and mirror.known_revisions() == {}


@pytest.mark.parametrize(
    "wrong",
    [
        {"sections": {"units": delta(4, 7)}},
        {"sections": {"units": delta(5, 4)}},
        {"sections": {"units": {"mode": "unchanged", "revision": 6}}},
        {"events": [12], "eventSeq": 12},
        {"events": [11], "eventSeq": 12},
        {"eventSeq": 9},
        {"mapEpoch": 2},
        {"accessEpoch": 2},
        {"streamId": "s2", "sections": {"units": delta(5, 7)}},
    ],
)
def test_what_does_not_fit_changes_nothing(mirror: Mirror, wrong: dict[str, Any]) -> None:
    before = mirror.sections["units"], mirror.event_seq
    with pytest.raises(Gap):
        mirror.apply(reply(**wrong), 10, UNITS)
    assert (mirror.sections["units"], mirror.event_seq) == before


def test_a_new_stream_brings_everything(mirror: Mirror) -> None:
    mirror.apply(reply({"units": full(1, z=1)}, streamId="s2", events=[11], eventSeq=11), 10, UNITS)
    assert mirror.stream_id == "s2" and mirror.sections["units"].data == {"z": 1}


def test_pages_become_one_reply() -> None:
    pages = Pages(reply({"units": delta(5, 6, ["a"], b=1)}, snapshotId="p", nextCursor="1"))
    pages.add(reply({"units": delta(5, 6, [], c=1), "bag": full(1)}, snapshotId="p", nextCursor=None))
    whole = pages.whole()
    assert pages.cursor is None and whole.sections["units"].upsert == {"b": 1, "c": 1}
    assert whole.sections["units"].removed == ["a"] and "bag" in whole.sections


@pytest.mark.parametrize(
    "wrong", [{"mapEpoch": 2}, {"snapshotId": "q"}, {"frame": 9}, {"nextCursor": "1"}, {"sections": {"units": full(6)}}]
)
def test_a_page_of_something_else(wrong: dict[str, Any]) -> None:
    pages = Pages(reply({"units": full(5, a=1)}, snapshotId="p", nextCursor="1"))
    with pytest.raises(Gap):
        pages.add(reply(**{"snapshotId": "p", "nextCursor": "1", **wrong}))
        pages.add(reply(**{"snapshotId": "p", "nextCursor": "1", **wrong}))


# --- the clock ---------------------------------------------------------------------------------


def test_the_clock_follows_the_host_and_never_goes_back() -> None:
    local = [0]
    clock = HostClock(lambda: local[0])
    clock.heard(1_000_000)
    assert clock.now_ms() == 1_000_000
    local[0] = 500
    # This reply was 200 ms on its way.
    clock.heard(1_000_300)
    assert clock.now_ms() == 1_000_500
    clock.restart()
    local[0] = 600
    clock.heard(5_000)
    assert clock.now_ms() == 1_000_500
    local[0] = 700
    assert clock.now_ms() - clock.to_ours(5_000) == 100


# --- operations --------------------------------------------------------------------------------


class Book:
    def __init__(self) -> None:
        self.now = 10_000
        self.ledger = Ledger(lambda host_ms: host_ms, lambda: self.now)
        self.epochs = Epochs(1, 1, 1, 1, 1, 1)

    def begin(self, operation_id: str = "a") -> None:
        self.ledger.begin(operation_id, ActionKind.USE_ITEM, {"index": 2, "item_id": 504}, self.epochs)

    def told(self, state: str, operation_id: str = "a", **more: Any) -> Any:
        return self.ledger.take(TicketSummary(operation_id=operation_id, state=state, **more), self.epochs)


def test_our_arguments_are_kept_when_the_host_leaves_them_out() -> None:
    book = Book()
    book.begin()
    ticket = book.told("Sent", ticket_id="t1")
    assert (ticket.args, ticket.ticket_id) == ({"index": 2, "item_id": 504}, "t1")
    assert book.told("Confirmed").state is TicketState.CONFIRMED and not book.ledger.entries


def test_an_operation_from_before_us() -> None:
    book = Book()
    ticket = book.told("Unknown", "old", kind="use_item", args={"itemId": 504}, created_ms=4_000, updated_ms=5_000)
    assert (ticket.kind, ticket.args, ticket.created_ms) == (ActionKind.USE_ITEM, {"item_id": 504}, 4_000)
    assert book.told("Sent", "odd", kind="dance") is None


def test_not_known_is_believed_the_second_time() -> None:
    book = Book()
    book.begin()
    assert book.ledger.deny("a", book.epochs) is None, "its answer is still on its way"
    assert book.ledger.lose("a", "LinkLost").state is TicketState.UNKNOWN
    assert book.ledger.deny("a", book.epochs) is None
    book.now += ledger_module.SURE_MS
    assert book.ledger.to_ask() == ["a"]
    ticket = book.ledger.deny("a", book.epochs)
    assert ticket is not None and (ticket.state, ticket.reason) == (TicketState.CANCELLED, "NotSent")


def test_what_the_host_had_and_forgot_stays_unknown() -> None:
    book = Book()
    book.begin()
    book.told("Sent")
    for _ in range(3):
        book.now += 10_000
        book.ledger.deny("a", book.epochs)
    assert book.ledger.entries["a"].ticket.state is TicketState.UNKNOWN


@pytest.mark.parametrize("known", [True, False])
def test_silence_in_another_login_is_no_proof(known: bool) -> None:
    book = Book()
    book.begin()
    if known:
        book.told("Sent")
    else:
        book.ledger.lose("a", "Timeout")
    for _ in range(3):
        book.ledger.deny("a", Epochs(1, 2, 1, 1, 1, 1))
        assert book.ledger.entries["a"].ticket.state is TicketState.UNKNOWN
        book.now += 60_000


def test_nobody_can_be_asked_after_the_game_was_started_anew() -> None:
    book = Book()
    book.begin()
    book.told("Sent")
    [ticket] = book.ledger.other_host()
    assert ticket.state is TicketState.UNKNOWN
    book.now += 60_000
    assert book.ledger.to_ask() == [] and book.ledger.deny("a", Epochs(2, 9)) is None


def test_silence_is_asked_about() -> None:
    book = Book()
    book.begin()
    assert book.ledger.to_ask() == []
    book.told("Sent")
    book.now += ledger_module.SILENCE_MS
    assert book.ledger.to_ask() == ["a"]
    ticket = book.ledger.confirm_open("a")
    assert ticket is not None and ticket.updated_ms == book.now


def test_the_end_told_before_the_answer_came_is_kept() -> None:
    book = Book()
    book.begin()
    done = book.told("Confirmed")
    # The answer to the submission never came, or came late and knows less.
    assert book.ledger.lose("a", "Timeout") == done
    assert book.ledger.refuse("a", "Timeout") == done
    assert book.told("Sent") == done
    assert not book.ledger.entries


def test_a_lost_step_is_not_asked_about_for_ever() -> None:
    book = Book()
    for number in range(50):
        book.ledger.begin(f"m{number}", ActionKind.MOVE_TO, {"x": number, "y": 1}, book.epochs)
        book.told("Unknown", f"m{number}")
    book.begin("potion")
    book.told("Unknown", "potion")
    book.now += ledger_module.FORGET_MS
    # What was used up is asked about until it is settled; a walk of long ago is of no use to anybody.
    assert book.ledger.to_ask() == ["potion"] and list(book.ledger.entries) == ["potion"]


# --- the words ---------------------------------------------------------------------------------


def read(**changes: Any) -> Any:
    world = standard_world() | changes
    return Converter(lambda host_ms: host_ms + 7).read({name: Copy(1, data) for name, data in world.items()})


def test_every_section_is_read() -> None:
    reading = read()
    assert reading.unread == () and reading.bad == {} and reading.usable and reading.connected


def test_the_time_of_a_quest_is_on_our_clock() -> None:
    log = {"3220": {"id": 3220, "title": "等待", "endsAt": 1000}, "3203": {"id": 3203, "title": "試煉", "endsAt": None}}
    reading = Converter(lambda ms: ms, lambda sec: sec * 1000 - 5).read(
        {name: Copy(1, data) for name, data in (standard_world() | {"quests": log}).items()}
    )
    assert reading.bad == {}
    assert {q.quest_id: q.ends_at_ms for q in reading.parts["quests"]} == {3220: 999_995, 3203: None}


def test_words_and_times_become_ours() -> None:
    units = {
        "1:1": monster(1, 2, element="Water", race="demihuman", size="large", toX=3, toY=4, castEndsAtMs=100.4),
        "2:1": monster(1, 2, element="shadow", race="fish", size="huge", attackingUs=None),
    }
    party = {"9": {"name": "友", "x": 1, "y": 2, "unitKey": "9:3", "self": True, "leader": None}}
    status = {"3": {"id": 3, "endsAtMs": 50}, "1": {"id": 1}}
    own = standard_world()["self"] | {"mounts": ["warg", "unheard"], "traitPoints": 7}
    parts = read(units=units, party=party, status=status, self=own).parts
    first, second = parts["units"]
    assert (first.element, first.race, first.size) == ("水", "人形", "大型")
    assert (first.heading, first.cast_ends_at_ms) == ((3, 4), 107)
    assert (second.element, second.race, second.size, second.attacking_us) == ("暗", "魚貝", None, False)
    assert parts["party"][0].is_self and parts["party"][0].cell == (1, 2) and not parts["party"][0].leader
    assert parts["self"].statuses == (1, 3) and parts["self"].status_ends_at_ms == {3: 57}
    assert parts["self"].trait_points == 7
    assert parts["self"].mounts == ("騎狼", "unheard") and parts["self"].stats == {"dex": (50, 5, 6)}


def test_skills_not_learnt_show_only_when_they_can_be() -> None:
    skill = standard_world()["skills"]["46"]
    skills = {"1": skill | {"skillId": 1, "level": 0}, "2": skill | {"skillId": 2, "level": 0, "upgradable": True}}
    assert [one.skill_id for one in read(skills=skills).parts["skills"]] == [2]


def test_the_list_a_magnifier_opens() -> None:
    session = standard_world()["session"]
    pick = {"kind": "identify", "indexes": [4, 9]}
    parts = read(session=session | {"blockingWindow": "item_pick", "itemPick": pick}).parts
    assert parts["blocking_window"] == "item_pick" and parts["item_pick"] == ItemPick("identify", (4, 9))
    assert read(session=session | {"itemPick": None}).parts["item_pick"] is None and read().parts["item_pick"] is None


def test_the_list_that_arrow_crafting_opens() -> None:
    session = standard_world()["session"]
    make = {"kind": "arrow", "items": [990, 992]}
    parts = read(session=session | {"blockingWindow": "make_list", "makeList": make}).parts
    assert parts["blocking_window"] == "make_list" and parts["make_list"] == MakeList("arrow", (990, 992))
    assert read(session=session | {"makeList": None}).parts["make_list"] is None and read().parts["make_list"] is None


def test_town_sections() -> None:
    rows = [{"itemId": 504, "name": "白色藥水", "price": 1200, "stock": None, "unitWeight": 150}]
    parts = read(
        session=standard_world()["session"] | {"storage": {"open": True, "kind": "personal", "used": 1, "max": 600}},
        storage={"5": item(5, 909, 30)},
        shop={"open": True, "shopKey": "k", "revision": 3, "mode": "buy", "rows": rows, "sellRows": []},
        dialog={"open": True, "npc": "7:1", "npcName": "卡普拉", "step": 4, "kind": "menu", "options": ["存", "取"]},
        nav={"active": True, "phase": "walk", "map": "prontera", "x": 1, "y": 2},
        quests={
            "60201": {"title": "獵波利", "complete": False, "objectives": [{"monsterId": 1002, "count": 1, "need": 5}]}
        },
        companions={"pet": {"name": "小波", "hunger": 30}, "homunculus": None, "mercenary": None},
    ).parts
    assert parts["storage"].open and parts["storage"].items[0].item_id == 909
    assert (parts["shop"].shop_key, parts["shop"].rows[0].price, parts["shop"].rows[0].unit_weight) == ("k", 1200, 150)
    assert (parts["dialog"].step, parts["dialog"].options) == (4, ("存", "取"))
    assert parts["nav"].cell == (1, 2) and parts["quests"][0].objectives[0].need == 5
    assert (parts["pet"].hunger, parts["pet"].intimacy, parts["homunculus"]) == (30, None, None)


@pytest.mark.parametrize(("hp", "alive"), [(256, True), (0, False), (None, None)])
def test_a_mercenary_lives_as_long_as_it_has_hp(hp: int | None, alive: bool | None) -> None:
    # What the client sends for one (snapshot_sections.cpp): neither alive nor vaporized.
    seen = {"key": "9:1", "name": "弓箭手傭兵", "hp": hp, "maxHp": 256, "mode": "follow"}
    soldier = read(companions={"pet": None, "homunculus": None, "mercenary": seen}).parts["mercenary"]
    assert (soldier.alive, soldier.vaporized) == (alive, False)


def test_a_section_that_is_not_there() -> None:
    world = {name: Copy(1, data) for name, data in standard_world().items()}
    world["bag"], world["party"] = Copy(0, None), Copy(0, None)
    del world["status"]
    reading = Converter(lambda ms: ms).read(world)
    assert set(reading.unread) == {"bag", "party", "status"} and reading.usable
    assert reading.parts["party"] is None and reading.parts["self"].statuses is None


@pytest.mark.parametrize("section", sorted(SECTIONS))
def test_nonsense_never_gets_through(section: str) -> None:
    nonsense: dict[str, Any] = {"x": 5, "open": [], "stage": 5, "scene": [], "pet": 5, "active": "maybe", "hp": "x"}
    reading = read(**{section: nonsense})
    assert section in reading.bad and section in reading.unread


def test_a_section_is_read_once_for_each_revision() -> None:
    converter = Converter(lambda ms: ms)
    sections = {name: Copy(1, data) for name, data in standard_world().items()}
    first = converter.read(sections).parts["bag"]
    assert converter.read(sections).parts["bag"] is first
    sections["bag"] = Copy(2, {})
    assert converter.read(sections).parts["bag"] == ()


def test_events_speak_our_words() -> None:
    event = EventMessage.model_validate(
        {"seq": 4, "type": "SkillUsed", "atMs": 10, "data": {"skillId": 46, "to": [{"unitKey": "1:1"}]}}
    )
    seen = game_event(event, 9, 100, lambda ms: ms + 1)
    assert (seen.seq, seen.at_ms) == (9, 11)
    assert seen.data == {"skill_id": 46, "to": [{"unit_key": "1:1"}]}


@pytest.mark.parametrize(
    ("told", "data"),
    [
        (
            {"type": "SkillUsed", "data": {"source": "50:81", "skillId": 28, "target": "self"}},
            {"source": "50:81", "skill_id": 28, "target": "self"},
        ),
        ({"type": "UnitLost", "key": "50:81", "data": {"reason": "outOfSight"}}, {"reason": "outOfSight"}),
        ({"type": "UnitLost", "key": "50:81", "data": {"reason": "teleported"}}, {"reason": "teleported"}),
    ],
)
def test_events_the_rules_ask_about(told: dict[str, Any], data: dict[str, Any]) -> None:
    seen = game_event(EventMessage.model_validate({"seq": 1, "atMs": 5, **told}), 1, 100, lambda ms: ms)
    assert (seen.type, seen.key, seen.data) == (told["type"], told.get("key"), data)


def test_every_element_race_and_size_is_a_word_of_the_settings() -> None:
    kinds: list[tuple[str, Any, str]] = [
        ("element", Element, "neutral water earth fire wind poison holy dark ghost undead"),
        ("race", Race, "formless undead brute plant insect fish demon demihuman angel dragon"),
        ("size", Size, "small medium large"),
    ]
    for field, words, wire in kinds:
        names = wire.split()
        units = {f"{i}:1": monster(1, 1, **{field: name}) for i, name in enumerate(names)}
        found = {getattr(unit, field) for unit in read(units=units).parts["units"]}
        assert found == set(get_args(words)), field


def test_weights_stay_in_tenths() -> None:
    reading = read(self={**standard_world()["self"], "weight": 24005, "maxWeight": 30000})
    own, bag = reading.parts["self"], reading.parts["bag"]
    assert (own.weight, own.max_weight, bag[0].unit_weight) == (24005, 30000, 10)


def test_rights() -> None:
    assert allowed("shop", frozenset({"act.shop.sell"})) and not allowed("storage", frozenset({"act.shop.sell"}))
    assert allowed("login", frozenset()) and not allowed("bag", frozenset())
