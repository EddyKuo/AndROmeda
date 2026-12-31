"""Flying away, dying and getting up again."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

import pytest
from engine_fakes import BAPHOMET, WHITE, Plans, damage, item, me, monster, profile, skill, ticket
from fight_fakes import TELEPORT, WING, args, kind, reasons, rejected, situation, spell

from ro_agent.behavior import movement, recovery
from ro_agent.behavior.movement import MAX_FAILURES
from ro_agent.behavior.planner import RulePlanner
from ro_agent.behavior.situation import Hold
from ro_agent.behavior.town.places import Place
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import (
    ActionKind,
    Cell,
    Epochs,
    Frame,
    GameEvent,
    Intent,
    Mode,
    NavState,
    Priority,
    SkillTarget,
    TicketState,
    Unit,
    UnitKind,
)
from ro_agent.rules.geometry import square_distance

HOP = spell(TELEPORT, SkillTarget.SELF, sp_cost=10, level=2)
# 飛來飛去的箱子
BOX = 3061
RUN: dict[str, Any] = {"lock_map": {"map": "prt_fild08", "retreat_point": [120, 100]}}
CROWD = tuple(monster(f"{10 + i}:1", (101 + i, 100), attacking_us=True) for i in range(3))


def flying(**auto: Any) -> dict[str, Any]:
    return {"teleport_auto": {"enabled": True, "min_threat_weight": 3.0, **auto}, **RUN}


def test_the_skill_goes_first_and_the_wing_steps_in() -> None:
    bag = (item(WING, 5), item(12323, 1))
    both = Plans(profile(flying())).see(units=CROWD, skills=(HOP,), bag=bag)
    assert kind(both) is ActionKind.TELEPORT and args(both) == {"choice": "random"}
    assert both.intent is not None and both.intent.priority is Priority.DANGER and both.intent.cost == {"sp": 10}
    first_wing = Plans(profile(flying(prefer_skill=False))).see(units=CROWD, skills=(HOP,), bag=bag)
    # The free one of beginners goes before the one that costs something.
    assert kind(first_wing) is ActionKind.USE_ITEM and args(first_wing)["item_id"] == 12323


@pytest.mark.parametrize(
    ("own", "skills", "why"),
    [
        ({}, (), "沒有學"),
        ({}, (replace(HOP, level=0, upgradable=True),), "沒有學"),
        ({"sp": 9}, (HOP,), "SP 剩 9，要 10"),
        ({"sp": None}, (HOP,), "未知"),
        ({}, (replace(HOP, ready_at_ms=500),), "冷卻中"),
        ({}, (replace(HOP, ready_at_ms=None),), "冷卻中"),
        ({"global_ready_at_ms": 500}, (HOP,), "冷卻中"),
    ],
)
def test_what_keeps_the_skill_back(own: dict[str, Any], skills: Any, why: str) -> None:
    seen: dict[str, Any] = {"units": CROWD, "skills": skills, "own": me(**own)}
    winged = Plans(profile(flying())).see(**seen, bag=(item(WING, 2),))
    assert args(winged)["item_id"] == WING and why in reasons(winged)
    on_foot = Plans(profile(flying())).see(**seen, bag=())
    assert kind(on_foot) is ActionKind.MOVE_TO and "背包沒有" in reasons(on_foot)


@pytest.mark.parametrize(
    ("own", "blow", "flies"),
    [
        ({"hp": 1000, "max_hp": 1000}, 10, False),
        # Three of them take 60 of 1000 with one blow each; and who is hurt already does not stay for scratches.
        ({"hp": 1000, "max_hp": 1000}, 20, True),
        ({"hp": 490, "max_hp": 1000}, 10, True),
    ],
)
def test_a_mob_that_only_scratches_is_no_mob(own: dict[str, Any], blow: int, flies: bool) -> None:
    settings = profile({**flying(), "lock_map": {**RUN["lock_map"], "max_hostiles": 2}})
    seen: dict[str, Any] = {"units": CROWD, "own": me(**own), "bag": (item(WING),)}
    out = Plans(settings).see(**seen, events=(damage("10:1", "self", blow),))
    assert (out.intent is not None and args(out).get("item_id") == WING) is flies


@pytest.mark.parametrize(
    ("ground", "hp", "blow", "flies"),
    [
        ("prt_fild08", 1000, 40, True),
        ("ein_fild07", 1000, 40, False),
        ("ein_fild07", 450, 40, False),
        ("ein_fild07", 300, 40, True),
        ("ein_fild07", 1000, 60, True),
        ("prt_fild08", 1000, 0, True),
        ("ein_fild07", 1000, 0, False),
    ],
)
def test_from_a_mob_on_the_way_we_fly_later(ground: str, hp: int, blow: int, flies: bool) -> None:
    """Seen live: a Dragon Knight was thrown back three times from the door that it had walked to for a minute."""
    settings = profile({**flying(), "lock_map": {**RUN["lock_map"], "map": ground}})
    seen: dict[str, Any] = {"units": CROWD, "own": me(hp=hp, max_hp=1000), "bag": (item(WING),)}
    out = Plans(settings).see(**seen, events=(damage("10:1", "self", blow),))
    assert (out.intent is not None and args(out).get("item_id") == WING) is flies


@pytest.mark.parametrize(
    ("cells", "hp", "blow", "flies"),
    [
        (61, 700, 60, False),
        (190, 700, 55, False),
        # It takes half a minute, and by then more than half would be gone.
        (190, 700, 70, True),
        (210, 700, 55, True),
        (None, 700, 60, True),
        (61, 490, 60, True),
        (61, 700, 350, True),
    ],
)
def test_from_a_mob_close_to_the_goal_we_do_not_fly(cells: int | None, hp: int, blow: int, flies: bool) -> None:
    """Seen live: 61 cells from the examiner of the Eden Group a hunter flew to 434 cells from him, and so on until the
    potions were gone."""
    settings = profile({**flying(), "lock_map": {**RUN["lock_map"], "map": "ein_fild07"}})
    way = NavState(active=True, phase="walk", leg_cells=cells)
    seen: dict[str, Any] = {"units": CROWD, "own": me(hp=hp, max_hp=1000), "bag": (item(WING),), "nav": way}
    out = Plans(settings).see(**seen, events=(damage("10:1", "self", blow),))
    assert (out.intent is not None and args(out).get("item_id") == WING) is flies
    if (cells, blow) == (190, 70):
        # With something to drink on the way we get there.
        more = {**seen, "bag": (item(WING), item(WHITE, 30, category="healing"))}
        out = Plans(settings).see(**more, events=(damage("10:1", "self", blow),))
        assert out.intent is None or args(out).get("item_id") != WING


def test_a_refused_flight_is_not_tried_again_by_the_same_means() -> None:
    plans = Plans(profile(flying()))
    seen: dict[str, Any] = {"units": CROWD, "skills": (HOP,), "bag": (item(WING, 1),)}
    assert kind(plans.see(**seen, now_ms=0)) is ActionKind.TELEPORT
    second = plans.see(**seen, now_ms=100, tickets=(rejected(ActionKind.TELEPORT, "a", choice="random"),))
    assert args(second)["item_id"] == WING
    wing = rejected(ActionKind.USE_ITEM, "b", 100, item_id=WING, index=WING, fingerprint="601-0", amount=1)
    third = plans.see(**seen, now_ms=200, tickets=(wing,))
    assert kind(third) is ActionKind.MOVE_TO
    assert kind(plans.see(**seen, now_ms=29_000)) is ActionKind.MOVE_TO
    # Another map may allow it.
    there = plans.see(**seen, now_ms=29_100, epochs=Epochs(session=1, map=2, control=1))
    assert kind(there) is ActionKind.TELEPORT


def test_a_wing_refused_while_the_map_changed_is_soon_used_again() -> None:
    plans = Plans(profile(flying()))
    seen: dict[str, Any] = {"units": CROWD, "bag": (item(WING, 5),)}
    assert args(plans.see(**seen, now_ms=0))["item_id"] == WING
    late = rejected(
        ActionKind.USE_ITEM, "a", reason="StaleEpoch: 20", item_id=WING, index=WING, fingerprint="601-0", amount=1
    )
    assert kind(plans.see(**seen, now_ms=100, tickets=(late,))) is ActionKind.MOVE_TO
    assert args(plans.see(**seen, now_ms=4_000))["item_id"] == WING


@pytest.mark.parametrize("reason", ["StaleEpoch: 20", "StaleRevision", "RateLimited", "NotSent"])
def test_the_rest_after_a_voided_wing_is_counted_from_its_end(reason: str) -> None:
    """Seen live: the ticket stayed listed, every frame began the rest anew, and we stood beside a boss. And a wing
    asked for as a potion left the bag was left alone for half a minute: a wanderer with 991 HP died of it."""
    plans = Plans(profile(flying()))
    seen: dict[str, Any] = {"units": CROWD, "bag": (item(WING, 5),)}
    late = rejected(ActionKind.USE_ITEM, "a", reason=reason, item_id=WING, index=WING, fingerprint="601-0", amount=1)
    assert kind(plans.see(**seen, now_ms=100, tickets=(late,))) is ActionKind.MOVE_TO
    assert args(plans.see(**seen, now_ms=1_000, tickets=(late,)))["item_id"] == WING


def test_a_wing_on_the_heels_of_a_potion_is_used_again_at_once() -> None:
    """The server takes no item within a tenth of a second after another one."""
    plans = Plans(profile(flying()))
    seen: dict[str, Any] = {"units": CROWD, "bag": (item(WING, 5),)}
    potion = ticket(ActionKind.USE_ITEM, TicketState.CONFIRMED, "a", 0)
    late = rejected(ActionKind.USE_ITEM, "b", 50, item_id=WING, index=WING, fingerprint="601-0", amount=1)
    assert kind(plans.see(**seen, now_ms=100, tickets=(potion, late))) is ActionKind.MOVE_TO
    assert args(plans.see(**seen, now_ms=400, tickets=(potion, late)))["item_id"] == WING


@pytest.mark.parametrize(
    ("cast", "until", "casting"),
    [(TicketState.SENT, 0, False), (TicketState.CONFIRMED, 60, False), (TicketState.CONFIRMED, 0, True)],
)
def test_a_wing_asked_for_as_a_spell_began_is_used_when_it_is_over(
    cast: TicketState, until: int, casting: bool
) -> None:
    """The server takes no wing from somebody who is casting. Seen live: an arch mage among six had none for half a
    minute after that, and died with 35 of them in the bag."""
    plans = Plans(profile(flying()))
    seen: dict[str, Any] = {"units": CROWD, "bag": (item(WING, 5),)}
    spell = ticket(ActionKind.CAST_UNIT, cast, "a", 0, until)
    late = rejected(ActionKind.USE_ITEM, "b", 50, item_id=WING, index=WING, fingerprint="601-0", amount=1)
    again = plans.see(**seen, own=me(casting=casting), now_ms=100, tickets=(spell, late))
    assert again.intent is None or args(again).get("item_id") != WING
    over = ticket(ActionKind.CAST_UNIT, TicketState.CONFIRMED, "a", 0)
    assert args(plans.see(**seen, now_ms=1_000, tickets=(over, late)))["item_id"] == WING


def test_a_wing_refused_for_another_reason_stays_in_the_bag_for_a_while() -> None:
    plans = Plans(profile(flying()))
    seen: dict[str, Any] = {"units": CROWD, "bag": (item(WING, 5),)}
    spell = ticket(ActionKind.CAST_UNIT, TicketState.CONFIRMED, "a", 0)
    late = rejected(ActionKind.USE_ITEM, "b", 2_000, item_id=WING, index=WING, fingerprint="601-0", amount=1)
    plans.see(**seen, now_ms=2_050, tickets=(spell, late))
    assert kind(plans.see(**seen, now_ms=9_000, tickets=(spell, late))) is ActionKind.MOVE_TO


def test_a_map_that_lets_nobody_teleport() -> None:
    settings = {**flying(), "teleport_search": {"enabled": True, "use_wings": True}}
    plans = Plans(profile(settings))
    seen: dict[str, Any] = {"skills": (HOP,), "bag": (item(WING, 9),)}
    no = rejected(ActionKind.TELEPORT, "a", 0, "ServerRefused: no teleport on this map", choice="random")
    assert kind(plans.see(**seen, units=CROWD, now_ms=0)) is ActionKind.TELEPORT
    # Neither the wing nor the skill, however long it takes.
    on_foot = plans.see(**seen, units=CROWD, now_ms=100, tickets=(no,))
    assert kind(on_foot) is ActionKind.MOVE_TO and "這張地圖不能瞬移" in reasons(on_foot)
    looking = plans.see(**seen, now_ms=900_000)
    assert kind(looking) not in (ActionKind.TELEPORT, ActionKind.USE_ITEM) and "這張地圖不能瞬移" in reasons(looking)
    # The next map may allow it, though the old answer is still listed.
    there = Epochs(session=1, map=2, control=1)
    out = plans.see(**seen, units=CROWD, own=me(map="gef_fild00"), now_ms=900_100, epochs=there, tickets=(no,))
    assert "這張地圖不能瞬移" not in reasons(out)


def test_waiting_for_the_answer_leaves_room_for_a_potion() -> None:
    settings = profile({**flying(hp_below="20%"), "recovery_items": [{"item": "白色藥水", "hp_below": "50%"}]})
    going = ticket(ActionKind.TELEPORT, choice="random")
    seen: dict[str, Any] = {"units": CROWD, "skills": (HOP,), "bag": (item(504), item(WING))}
    waiting = Plans(settings).see(**seen, open_tickets=(going,))
    assert waiting.intent is None and "等待瞬間移動" in waiting.reason
    # And with so little left that it flies before it drinks: died with 18 wings and 50 potions in the bag.
    for hp in (400, 150):
        drinking = Plans(settings).see(**seen, own=me(hp=hp), open_tickets=(going,))
        assert args(drinking)["item_id"] == 504


@pytest.mark.parametrize("blow", [10, 200])
def test_on_a_journey_too_there_is_room_for_a_potion(blow: int) -> None:
    config = {**flying(hp_below="20%"), "recovery_items": [{"item": "白色藥水", "hp_below": "50%"}]}
    settings = profile({**config, "lock_map": {"map": "gef_fild07"}})
    going = ticket(ActionKind.TELEPORT, choice="random")
    s = situation(settings, own=me(hp=150), units=CROWD, skills=(HOP,), bag=(item(504),), open_tickets=(going,))
    s.memory.hits = [(0, blow)]
    out = recovery.on_the_road(s)
    assert isinstance(out, Intent) and out.args["item_id"] == 504
    # Nothing to drink: then it waits, and does not walk on.
    s = situation(settings, own=me(hp=150), units=CROWD, skills=(HOP,), bag=(), open_tickets=(going,))
    s.memory.hits = [(0, blow)]
    assert isinstance(recovery.on_the_road(s), Hold)


@pytest.mark.parametrize(("state", "why"), [(885, "沉默"), (880, "正在石化")])
def test_who_cannot_cast_flies_by_wing(state: int, why: str) -> None:
    """The server does not answer a spell of the silenced, and the game asks for five seconds."""
    settings = profile({**RUN, **LOW_AUTO})
    seen: dict[str, Any] = {"units": CROWD[:1], "skills": (HOP,), "own": me(hp=150, statuses=(state,))}
    out = Plans(settings).see(**seen, bag=(item(WING, 3), item(501, 5)))
    assert args(out)["item_id"] == WING and why in reasons(out)
    # No wing: a potion, and not a spell that will not come.
    assert args(Plans(settings).see(**seen, bag=(item(501, 5),)))["item_id"] == 501


@pytest.mark.parametrize("state", [875, 876, 877, 878, 882])
def test_a_frozen_one_keeps_potions_and_wings_for_when_it_thaws(state: int) -> None:
    """The server refuses both then (rathena pc_useitem), and a refused wing was left alone for half a minute."""
    plans = Plans(profile({**RUN, **LOW_AUTO}))
    seen: dict[str, Any] = {"units": CROWD[:1], "skills": (HOP,), "bag": (item(WING, 3), item(501, 5))}
    for now in range(0, 3_000, 500):
        out = plans.see(**seen, now_ms=now, own=me(hp=150, statuses=(state,)))
        assert kind(out) not in (ActionKind.USE_ITEM, ActionKind.TELEPORT), out
    assert kind(plans.see(**seen, now_ms=3_000, own=me(hp=150))) is ActionKind.TELEPORT
    drinker = {**seen, "skills": (), "bag": (item(501, 5),)}
    assert "冰凍" in reasons(Plans(profile({**RUN, **LOW_AUTO})).see(**drinker, own=me(hp=150, statuses=(876,))))


def test_an_unknown_result_is_never_sent_again() -> None:
    lost = ticket(ActionKind.TELEPORT, TicketState.UNKNOWN, choice="random")
    out = Plans(profile(flying())).see(units=CROWD, skills=(HOP,), bag=(), open_tickets=(lost,))
    assert kind(out) is ActionKind.MOVE_TO and "結果不明" in reasons(out)
    lost_wing = ticket(state=TicketState.UNKNOWN, item_id=WING, index=WING, fingerprint="601-0", amount=1)
    out = Plans(profile(flying())).see(units=CROWD, bag=(item(WING, 4),), open_tickets=(lost_wing,))
    assert kind(out) is ActionKind.MOVE_TO


def test_the_rule_of_one_monster_needs_no_teleport_auto() -> None:
    on_sight = {"monsters": {"rules": {"巴風特": {"policy": "ignore", "teleport": "on_sight"}}}}
    boss = monster("9:1", (110, 100), BAPHOMET)
    assert kind(Plans(profile(RUN, **on_sight)).see(units=(boss,), skills=(HOP,))) is ActionKind.TELEPORT
    on_hit = {"monsters": {"rules": {"巴風特": {"policy": "ignore", "teleport": "on_hit"}}}}
    assert kind(Plans(profile(RUN, **on_hit)).see(units=(boss,), skills=(HOP,))) is not ActionKind.TELEPORT
    struck = replace(boss, attacking_us=True)
    assert kind(Plans(profile(RUN, **on_hit)).see(units=(struck,), skills=(HOP,))) is ActionKind.TELEPORT
    # What the routes say of who is best avoided: off when it hits us, but we hit back where nobody can fly.
    avoided = profile(**{"monsters": {"rules": {"巴風特": {"policy": "retaliate", "teleport": "on_hit"}}}})
    assert kind(Plans(avoided).see(units=(boss,))) is not ActionKind.ATTACK
    assert kind(Plans(avoided).see(units=(struck,), skills=(HOP,))) is ActionKind.TELEPORT
    beside = replace(struck, cell=(101, 100))
    assert kind(Plans(avoided).see(units=(beside,))) is ActionKind.ATTACK


@pytest.mark.parametrize(
    ("auto", "own", "events"),
    [
        ({"single_hit_damage": 100}, {}, (damage("10:1", "self", 101),)),
        ({"single_hit_damage": "30%"}, {"hp": 700, "max_hp": 1000}, (damage("10:1", "self", 301),)),
        ({"on_deadly_blow": True}, {"hp": 300}, (damage("10:1", "self", 300),)),
        ({"hp_below": "20%"}, {"hp": 199}, ()),
    ],
)
def test_the_other_reasons_to_fly(auto: dict[str, Any], own: dict[str, Any], events: Any) -> None:
    settings = profile({"teleport_auto": {"enabled": True, **auto}, **RUN})
    out = Plans(settings).see(units=CROWD[:1], skills=(HOP,), own=me(**own), events=events)
    assert kind(out) is ActionKind.TELEPORT


def test_a_blow_is_measured_against_the_hp_of_who_takes_it() -> None:
    """2000 a blow is nothing to somebody with 58000 HP: no reason to leave the monster and spend a wing."""
    settings = profile({"teleport_auto": {"enabled": True, "single_hit_damage": "30%"}, **RUN})
    blow = (damage("10:1", "self", 2_000),)
    out = Plans(settings).see(units=CROWD[:1], skills=(HOP,), own=me(hp=50_000, max_hp=58_000), events=blow)
    assert kind(out) is ActionKind.ATTACK


def test_a_novice_with_potions_bears_a_blow_until_the_next_could_kill() -> None:
    """Each monster of its level takes a third of its HP with a blow, and dying costs it nothing."""
    settings = profile({"teleport_auto": {"enabled": True, "single_hit_damage": "30%", "on_deadly_blow": True}, **RUN})
    apples = (item(512, category="healing"),)

    def does(job: int, hp: int, bag: tuple[Any, ...]) -> ActionKind | None:
        blow = (damage("10:1", "self", 101),)
        own = me(job_id=job, hp=hp, max_hp=308)
        return kind(Plans(settings).see(units=CROWD[:1], skills=(HOP,), own=own, bag=bag, events=blow))

    assert does(0, 200, apples) is ActionKind.ATTACK
    assert {does(0, 101, apples), does(0, 200, ()), does(6, 200, apples)} == {ActionKind.TELEPORT}


def test_too_many_at_once_flies_only_when_allowed() -> None:
    crowd = {"units": CROWD, "skills": (HOP,)}
    few = {"lock_map": {**RUN["lock_map"], "max_hostiles": 2}}
    assert kind(Plans(profile(few)).see(**crowd)) is ActionKind.MOVE_TO
    assert kind(Plans(profile({**few, "teleport_auto": {"enabled": True}})).see(**crowd)) is ActionKind.TELEPORT


@pytest.mark.parametrize(("struck", "blow", "stays"), [(True, 50, True), (False, 50, False), (True, 600, False)])
def test_what_the_quest_wants_and_loses_one_hp_a_blow_is_ended_first(struck: bool, blow: int, stays: bool) -> None:
    """Seen live: two boxes of 30 HP, down to 13 and 10, left for a fourth monster; no box in four minutes."""
    few = {"lock_map": {**RUN["lock_map"], "max_hostiles": 2}, "teleport_auto": {"enabled": True}}
    kites = {"combat": {"preferred_distance": 6, "kite_when_closer_than": 3}}
    plans = Plans(profile({**few, **kites}))
    plans.planner._memory.quest.sought = frozenset({BOX})
    box = monster("90:1", (102, 100), class_id=BOX, attacking_us=True, hp=13, max_hp=30)
    seen: dict[str, Any] = {"units": (box, *CROWD), "skills": (HOP,), "bag": (item(501, 50, category="healing"),)}
    blows = [damage("10:1", "self", blow, 100)] + [damage("self", "90:1", 1, 100, 2)] * struck
    plans.see(**seen, now_ms=100, events=tuple(blows))
    out = plans.see(**seen, now_ms=300)
    assert (kind(out) is ActionKind.ATTACK and args(out)["target"] == "90:1") is stays, out.reason
    assert (kind(out) is ActionKind.TELEPORT) is not stays, out.reason


def test_low_hp_with_nothing_around_rests_instead_of_flying() -> None:
    auto = {"teleport_auto": {"enabled": True, "hp_below": "30%"}, **RUN}
    sit = {"sit_auto": {"enabled": True, "hp_enter": "50%", "hp_exit": "90%"}}
    seen: dict[str, Any] = {"own": me(hp=250), "skills": (HOP,), "bag": ()}
    assert args(Plans(profile({**auto, **sit})).see(**seen)) == {"sitting": True}
    assert kind(Plans(profile(auto)).see(**seen)) is ActionKind.MOVE_TO


def test_sitting_or_casting() -> None:
    settings = profile(flying())
    up = Plans(settings).see(units=CROWD, skills=(HOP,), own=me(sitting=True))
    assert kind(up) is ActionKind.SET_SITTING and args(up) == {"sitting": False}
    assert kind(Plans(settings).see(units=CROWD, skills=(HOP,), own=me(casting=True))) is None


@pytest.mark.parametrize("beside_it", [False, True])
def test_who_looks_for_one_monster_stands_up_before_the_wing(beside_it: bool) -> None:
    """The client sends a wing off a chair too, and the server refuses it (rathena pc_useitem: what is only used up
    after its effect is not for who sits). Then no wing is tried for half a minute."""
    search = {"enabled": True, "use_wings": True, "keep_wings": 5}
    plans, bag = Plans(profile({"teleport_search": search, **RUN})), (item(WING, 20),)
    plans.planner._memory.quest.foe = BAPHOMET
    others = tuple(monster(f"{10 + i}:1", (101 + i, 100), attacking_us=True) for i in range(8 if beside_it else 1))
    units = (*others, monster("1:1", (100, 101), BAPHOMET)) if beside_it else others
    up = plans.see(units=units, bag=bag, own=me(sitting=True))
    assert kind(up) is ActionKind.SET_SITTING and args(up) == {"sitting": False}, up.intent
    off = plans.see(units=units, bag=bag)
    assert kind(off) is ActionKind.USE_ITEM and args(off)["item_id"] == WING, off.reason
    assert ("旁邊還有 8 隻" if beside_it else "別的怪不理") in off.reason


def test_after_landing_the_old_plans_are_gone() -> None:
    plans = Plans(profile(flying(single_hit_damage=100)))
    first = plans.see(units=CROWD[:1], skills=(HOP,), events=(damage("10:1", "self", 500),))
    assert kind(first) is ActionKind.TELEPORT
    landed = ticket(ActionKind.TELEPORT, TicketState.CONFIRMED, choice="random")
    there = plans.see(
        units=(monster("20:1", (201, 200), attacking_us=True),), own=me(cell=(200, 200)), tickets=(landed,)
    )
    # The blow from before says nothing about this one.
    assert kind(there) is ActionKind.ATTACK and there.target_key == "20:1"


# --- a map that starts anew ------------------------------------------------------------------------


def ask(planner: RulePlanner, code: str, settings: Any, tickets: Any = (), **more: Any) -> bool:
    now = more.pop("now_ms", 1_000)
    seen = Frame(1, now, Epochs(session=1, map=2, control=1), me(**more), observed_ms=now)
    return planner.expects(code, PlanContext(seen, settings, tickets, Mode.ACTIVE))


def test_a_flight_is_expected_to_stay_on_the_map() -> None:
    settings = profile(flying())
    plans = Plans(settings)
    plans.see(now_ms=0)
    going = (ticket(ActionKind.TELEPORT, choice="random"),)
    assert ask(plans.planner, "map_changed", settings, going)
    assert not ask(plans.planner, "map_changed", settings, going, map="prontera")
    assert not ask(plans.planner, "map_changed", settings)
    assert not ask(plans.planner, "death", settings, going)
    plans.see(now_ms=500, tickets=(ticket(ActionKind.TELEPORT, TicketState.CONFIRMED, choice="random"),))
    assert ask(plans.planner, "map_changed", settings)
    assert not ask(plans.planner, "map_changed", settings, now_ms=9_000)


# --- death -----------------------------------------------------------------------------------------

BACK = {"safety": {"on_death": "respawn"}, **RUN}
DEAD = me(hp=0, alive=False)


def test_death_pauses_unless_asked_otherwise() -> None:
    assert Plans(profile(RUN)).see(own=DEAD).halt == "death"
    plans = Plans(profile(BACK))
    assert kind(plans.see(own=DEAD, now_ms=0)) is ActionKind.RESPAWN
    sent = ticket(ActionKind.RESPAWN)
    waiting = plans.see(own=DEAD, now_ms=100, open_tickets=(sent,))
    assert waiting.intent is None and waiting.halt is None
    refused = plans.see(own=DEAD, now_ms=200, tickets=(rejected(ActionKind.RESPAWN, "t-0001"),))
    assert refused.intent is None and refused.halt is None
    assert kind(plans.see(own=DEAD, now_ms=3_300)) is ActionKind.RESPAWN
    plans.see(own=DEAD, now_ms=3_400, tickets=(rejected(ActionKind.RESPAWN, "b"),))
    assert plans.see(own=DEAD, now_ms=3_500, tickets=(rejected(ActionKind.RESPAWN, "c"),)).halt == "death"


def test_who_waits_for_a_friend_goes_on_when_raised() -> None:
    settings = profile({"safety": {"on_death": "wait"}, "goal": {"max_deaths": 3}, **RUN})
    plans = Plans(settings)
    for at in (0, 60_000):
        # Twice within a minute is nothing unusual with a boss.
        down = plans.see(own=DEAD, now_ms=at)
        assert down.intent is None and down.halt is None and "等隊友復活" in down.reason
        assert ask(plans.planner, "death", settings) and not ask(plans.planner, "map_changed", settings)
        assert kind(plans.see(own=me(), now_ms=at + 5_000, units=(monster(),))) is ActionKind.ATTACK
    plans.see(own=DEAD, now_ms=100_000)
    assert plans.see(own=DEAD, now_ms=219_000).halt is None
    assert plans.see(own=DEAD, now_ms=220_000).halt == "death"
    assert Plans(settings, {"deaths": 3}).see(own=DEAD).halt == "goal_reached"


def fallen(plans: Plans, *at: int) -> Any:
    """Down at each of these times and raised a second later, but for the last."""
    for now in at:
        plans.see(own=me(), now_ms=now - 1)
        down = plans.see(own=DEAD, now_ms=now)
    return down


def test_who_is_raised_only_to_fall_again_stops() -> None:
    settings = profile({"safety": {"on_death": "wait"}, "goal": {"max_deaths": 0}, **RUN})
    plans = Plans(settings)
    assert fallen(plans, 1_000, 11_000, 21_000, 31_000).halt is None
    out = fallen(plans, 41_000)
    assert out.halt == "death" and "5 分鐘內倒下 5 次" in out.reason and "太危險" in out.reason
    # Raised, and the player goes on: counted anew.
    plans.planner.reset("death")
    assert fallen(plans, 60_000, 70_000, 80_000, 90_000).halt is None
    assert fallen(plans, 100_000).halt == "death"
    # Five times, but not that close together.
    assert fallen(Plans(settings), 1_000, 100_000, 200_000, 300_000, 301_000).halt is None
    # Another pause does not wipe out what happened.
    other = Plans(settings)
    fallen(other, 1_000, 11_000, 21_000, 31_000)
    other.planner.reset("user_pause")
    assert fallen(other, 41_000).halt == "death"


def test_dying_too_often_is_the_end() -> None:
    limited = profile({**BACK, "goal": {"max_deaths": 2}})
    assert Plans(limited, {"deaths": 2}).see(own=DEAD).halt == "goal_reached"
    soon = Plans(profile(BACK))
    soon.see(own=DEAD, now_ms=0)
    soon.see(now_ms=1_000)
    again = soon.see(own=DEAD, now_ms=299_000)
    assert again.halt == "death" and "連續死亡" in again.reason
    slow = Plans(profile(BACK))
    for at in (0, 400_000):
        assert kind(slow.see(own=DEAD, now_ms=at)) is ActionKind.RESPAWN
        slow.see(now_ms=at + 1_000)
    assert slow.see(own=DEAD, now_ms=800_000).halt == "death"


def test_after_getting_up_we_go_back() -> None:
    settings = profile(BACK)
    plans = Plans(settings)
    plans.see(own=DEAD, now_ms=0)
    assert ask(plans.planner, "death", settings)
    assert not ask(plans.planner, "map_changed", settings)
    sent = ticket(ActionKind.RESPAWN)
    plans.see(own=DEAD, now_ms=100, open_tickets=(sent,))
    assert ask(plans.planner, "map_changed", settings, map="prontera")
    there: dict[str, Any] = {"epochs": Epochs(session=1, map=2, control=1)}
    up = plans.see(own=me(map="prontera"), now_ms=200, tickets=(replace(sent, state=TicketState.CONFIRMED),), **there)
    assert kind(up) is ActionKind.NAVIGATE and up.intent is not None and up.intent.args["map"] == "prt_fild08"
    home = plans.see(own=me(), now_ms=300, epochs=Epochs(session=1, map=3, control=1), units=(monster(),))
    assert kind(home) is ActionKind.ATTACK


def test_with_no_hunting_map_named_the_save_point_is_not_hunted_on() -> None:
    plans = Plans(profile({"safety": {"on_death": "respawn"}}))
    plans.see(own=DEAD, now_ms=0, open_tickets=(ticket(ActionKind.RESPAWN),))
    assert plans.see(own=me(map="prontera"), now_ms=100, units=(monster(),)).halt == "wrong_map"


def test_a_friend_who_raises_us_changes_nothing() -> None:
    plans = Plans(profile(BACK))
    plans.see(own=DEAD, now_ms=0)
    assert kind(plans.see(own=me(), now_ms=100, units=(monster(),))) is ActionKind.ATTACK


# --- real cooldowns and combos ---------------------------------------------------------------------


def test_the_delay_after_a_skill_and_level_zero() -> None:
    settings = profile({"attack_skills": [{"skill": "二連矢"}]})
    seen: dict[str, Any] = {"units": (monster(),)}
    late = Plans(settings).see(own=me(global_ready_at_ms=1_700), skills=(skill(),), **seen)
    assert kind(late) is ActionKind.ATTACK and "技能後延遲，還要 1.7 秒" in reasons(late)
    # Within a second nobody shoots in between: that would only put the skill off.
    soon = Plans(settings).see(own=me(global_ready_at_ms=700), skills=(skill(),), **seen)
    assert soon.intent is None and "技能後延遲，還要 0.7 秒" in reasons(soon)
    assert kind(Plans(settings).see(own=me(global_ready_at_ms=0), skills=(skill(),), **seen)) is ActionKind.CAST_UNIT
    assert "未學" in reasons(Plans(settings).see(skills=(skill(level=0, upgradable=True),), **seen))


def test_a_combo_opens_with_a_blow_nobody_asked_for_and_waits_for_the_delay() -> None:
    settings = profile({"combo_skills": [{"skill": "連環全身掌", "after_skill": "六合拳"}]})
    plans = Plans(settings)
    seen: dict[str, Any] = {"units": (monster(cell=(101, 100)),), "skills": (skill(273),)}
    used = GameEvent(1, "SkillUsed", 0, None, {"source": "self", "skill_id": 272, "target": "10:1"})
    monk = me(global_ready_at_ms=2_000, spirits=5)
    first = plans.see(now_ms=0, events=(used,), own=monk, **seen)
    assert "技能後延遲" in reasons(first)
    assert kind(plans.see(now_ms=2_100, own=monk, **seen)) is ActionKind.CAST_UNIT
    assert "接續時間已過" in reasons(plans.see(now_ms=4_000, own=monk, **seen))
    other = GameEvent(1, "SkillUsed", 0, None, {"source": "10:1", "skill_id": 272, "target": "self"})
    assert "還沒看到" in reasons(Plans(settings).see(events=(other,), own=me(spirits=5), **seen))


def test_a_skill_that_is_refused_again_and_again_is_asked_for_less_and_less() -> None:
    settings = profile({"attack_skills": [{"skill": "二連矢"}]})

    def casts(reason: str) -> int:
        plans, count, news = Plans(settings), 0, ()
        for now in range(0, 60_000, 100):
            out = plans.see(units=(monster(),), skills=(skill(),), now_ms=now, tickets=news)
            news = ()
            if kind(out) is ActionKind.CAST_UNIT:
                count += 1
                news = (rejected(ActionKind.CAST_UNIT, f"t{now}", now, reason, skill_id=46, target="10:1"),)
        return count

    assert casts("ServerRefused") <= 6
    # The aim was at fault, not the skill.
    assert casts("TargetLost: gone") > 20


def hunting(**search: Any) -> dict[str, Any]:
    return {"lock_map": {"map": "prt_fild08"}, "teleport_search": {"enabled": True, "after_sec": 3, **search}}


def test_no_flight_away_from_what_has_just_come_into_sight() -> None:
    """Seen live: half of the flights left a monster that was free a second later."""
    plans = Plans(profile({**hunting(), "combat": {"preferred_distance": 6}}))
    plans.see(now_ms=0, skills=(HOP,))
    unsure = monster(cell=(105, 100), engaged_by_others=None)
    stays = plans.see(now_ms=3_100, units=(unsure,), skills=(HOP,))
    assert stays.intent is None and "剛出現" in stays.reason
    assert kind(plans.see(now_ms=4_600, units=(monster(cell=(105, 100)),), skills=(HOP,))) is ActionKind.ATTACK
    # It never became clear.
    other = Plans(profile({**hunting(), "combat": {"preferred_distance": 6}}))
    other.see(now_ms=0, skills=(HOP,))
    other.see(now_ms=3_100, units=(unsure,), skills=(HOP,))
    assert kind(other.see(now_ms=5_200, units=(unsure,), skills=(HOP,))) is ActionKind.TELEPORT


def test_where_a_walk_ended_on_another_map_is_not_gone_again() -> None:
    area = {"map": "prt_fild08", "waypoints": [[60, 100], [100, 60]]}
    plans = Plans(profile({"lock_map": area}))
    assert args(plans.see(now_ms=0))["y"] == 100
    plans.see(own=me(cell=(90, 100)), now_ms=500)
    gone = rejected(ActionKind.MOVE_TO, "m1", 600, "MapChanged")
    plans.see(own=me(map="geffen", cell=(10, 10)), now_ms=1_000, tickets=(gone,))
    back = plans.see(now_ms=9_000)
    assert args(back)["y"] < 100 and "傳點" in reasons(back)


def test_the_client_leads_the_retreat_round_a_wall() -> None:
    on_hit = {"monsters": {"rules": {"巴風特": {"policy": "ignore", "teleport": "on_sight"}}}}
    boss, plans = monster("9:1", (95, 100), BAPHOMET), Plans(profile(RUN, **on_hit))
    first = plans.see(units=(boss,), now_ms=0)
    assert kind(first) is ActionKind.MOVE_TO
    no = rejected(ActionKind.MOVE_TO, "m1", 0, "Unreachable", **args(first))
    led = plans.see(units=(boss,), now_ms=100, tickets=(no,))
    assert kind(led) is ActionKind.NAVIGATE and args(led)["x"] == 120
    going = ticket(ActionKind.NAVIGATE, created_ms=100, **args(led))
    on_it = plans.see(units=(boss,), now_ms=200, open_tickets=(going,))
    assert on_it.intent is None and on_it.halt is None


def test_a_crowd_on_the_way_to_the_hunting_ground_is_flown_from() -> None:
    settings = profile(flying())
    trip = ticket(ActionKind.NAVIGATE, **args(Plans(settings).see(own=me(map="prt_fild07"))))
    # Who has not hurt us yet is walked past.
    blow = (damage("10:1", "self", 100),)
    away = {"own": me(map="prt_fild07"), "open_tickets": (trip,), "events": blow}
    # The journey owns our movement: the skill needs it ended first, a wing does not.
    assert kind(Plans(settings).see(**away, units=CROWD, skills=(HOP,))) is ActionKind.CANCEL_NAVIGATION
    ended = Plans(settings).see(**{**away, "open_tickets": ()}, units=CROWD, skills=(HOP,))
    assert kind(ended) is ActionKind.TELEPORT
    assert kind(Plans(settings).see(**away, units=CROWD, bag=(item(WING, 5),))) is ActionKind.USE_ITEM
    # Without a way to fly, or with one monster only, on we walk.
    for more in ({"units": CROWD}, {"units": CROWD[:1], "skills": (HOP,)}):
        out = Plans(settings).see(**away, **more)
        assert out.intent is None and out.halt is None and "前往普隆德拉原野（prt_fild08" in out.reason


def test_who_flies_about_looks_for_monsters_from_the_first_cell_of_the_map() -> None:
    area = {"map": "prt_fild08", "waypoints": [[200, 200]]}
    for flies, expected in ((True, ActionKind.CANCEL_NAVIGATION), (False, None)):
        settings = profile({"lock_map": area, "teleport_search": {"enabled": flies}})
        trip = ticket(ActionKind.NAVIGATE, **args(Plans(settings).see(own=me(map="prt_fild07"))))
        assert kind(Plans(settings).see(open_tickets=(trip,))) is expected


def test_low_hp_on_the_way_is_a_potion_first_and_a_flight_without() -> None:
    potions = [{"item": "白色藥水", "hp_below": "45%", "cooldown_sec": 0}]
    settings = profile({"teleport_auto": {"enabled": True, "hp_below": "20%"}, "recovery_items": potions, **RUN})
    seen: dict[str, Any] = {"own": me(map="prt_fild07", hp=70), "units": CROWD[:1], "bag": (item(WING, 5),)}
    drinks = Plans(settings).see(**{**seen, "bag": (item(WING, 5), item(504, 30))})
    assert args(drinks)["item_id"] == 504
    assert args(Plans(settings).see(**seen))["item_id"] == WING


@pytest.mark.parametrize(
    ("area", "warp", "asked", "expected"),
    [
        ({"map": "prt_fild08"}, (113, 100), ActionKind.MOVE_TO, True),
        ({"map": "prt_fild08"}, (118, 100), ActionKind.MOVE_TO, False),
        ({"map": "prt_fild08"}, (105, 100), ActionKind.USE_ITEM, False),
        # Without a hunting map there is no way back that we know of.
        ({"center": [100, 100], "radius": [30, 30]}, (105, 100), ActionKind.MOVE_TO, False),
    ],
)
def test_a_step_into_a_portal_does_not_end_the_run(
    area: dict[str, Any], warp: Cell, asked: ActionKind, expected: bool
) -> None:
    settings = profile({"lock_map": area})
    plans = Plans(settings)
    plans.see(units=(Unit("70:1", UnitKind.WARP, warp, 45),), now_ms=0)
    step = rejected(asked, "t1", 0, "MapChanged: prt_fild07")
    there = Frame(1, 100, Epochs(session=1, map=2, control=1), me(map="prt_fild07"), tickets=(step,))
    assert plans.planner.expects("map_changed", PlanContext(there, settings, (), Mode.ACTIVE)) is expected
    if expected:
        # Back it goes, and round that cell from now on.
        back = plans.see(own=me(map="prt_fild07"), now_ms=100, tickets=(step,))
        assert kind(back) is ActionKind.NAVIGATE and args(back)["map"] == "prt_fild08"
        assert plans.planner._memory.town.exits == {"prt_fild08": {(100, 100)}}


def test_the_same_portal_does_not_take_us_twice() -> None:
    """gef_fild02, seen on 2026-12-25: a point of the round lay in a portal 12 cells high, and we were last seen seven
    cells before it. So the wrong place was remembered, and it went there and back for ten minutes.
    Here on a map of which no wide portal is known."""
    round_ = [[378, 300], [340, 297]]
    settings = profile({"lock_map": {"map": "prt_fild08", "waypoints": round_}})
    plans = Plans(settings)
    seen = {"units": (Unit("70:1", UnitKind.WARP, (380, 289), 45),)}
    first = plans.see(own=me(map="prt_fild08", cell=(375, 292)), now_ms=0, **seen)
    assert (args(first)["x"], args(first)["y"]) == (378, 300)
    plans.see(own=me(map="prt_fild08", cell=(376, 293)), now_ms=200, **seen)
    walk = replace(rejected(ActionKind.MOVE_TO, "t1", 0, "MapChanged"), args={"x": 378, "y": 300})
    away = Frame(3, 400, Epochs(session=1, map=2, control=1), me(map="prt_fild07"), tickets=(walk,))
    plans.planner.plan(PlanContext(away, settings, (), Mode.ACTIVE))
    again = Frame(
        4, 3_000, Epochs(session=1, map=3, control=1), me(map="prt_fild08", cell=(375, 292)), observed_ms=3_000, **seen
    )
    out = plans.planner.plan(PlanContext(again, settings, (), Mode.ACTIVE))
    assert out.intent is not None and "(340, 297)" in out.intent.label, reasons(out)


def test_a_wide_portal_is_known_before_it_takes_us() -> None:
    """The same portal: a squirrel behind its upper end is left alone, eleven cells from what is seen of it."""
    behind = monster("10:1", (383, 299))
    settings = profile({"lock_map": {"map": "gef_fild02", "waypoints": [[340, 297]]}})
    out = Plans(settings).see(own=me(map="gef_fild02", cell=(372, 300)), units=(behind,))
    assert out.intent is not None and "(340, 297)" in out.intent.label, reasons(out)
    assert "傳點" in reasons(out)


def test_the_cells_beside_the_portals_are_counted_once_for_a_map() -> None:
    """With 2,000 things on the ground each cell of each way was held against each of 102 cells: 160 ms a frame."""
    s = situation(profile({"lock_map": {"map": "prt_fild08"}}))
    s.portals = ((110, 101), (111, 101), (3, 120))
    cells = [(x, y) for x in range(100, 118) for y in range(94, 110)] + [(0, 117), (6, 123), (7, 120)]
    for cell in cells:
        slow = any(square_distance(cell, portal) <= movement.PORTAL_CELLS for portal in s.portals)
        assert movement._on_portal(s, cell) is slow, cell
    known = s.memory.beside_portals
    s.portals = tuple(list(s.portals))
    movement._on_portal(s, (100, 100))
    assert s.memory.beside_portals[1] is known[1]
    s.portals = ((90, 90),)
    assert movement._on_portal(s, (92, 92)) and not movement._on_portal(s, (110, 101))


def test_a_portal_is_not_walked_over_by_accident() -> None:
    area = {"map": "prt_fild08", "waypoints": [[130, 100], [100, 130]]}
    portal = Unit("70:1", UnitKind.WARP, (110, 101), 45)
    out = Plans(profile({"lock_map": area})).see(units=(portal,))
    assert out.intent is not None and "(100, 130)" in out.intent.label
    # The only way there is may be risked, but a point on the portal itself is never gone to.
    only = {**area, "waypoints": [[130, 100]]}
    assert kind(Plans(profile({"lock_map": only})).see(units=(portal,))) is ActionKind.MOVE_TO
    on_it = {**area, "waypoints": [[110, 100]]}
    out = Plans(profile({"lock_map": on_it})).see(units=(portal,))
    assert out.intent is None and "傳點" in reasons(out)
    behind = monster("10:1", (113, 101))
    out = Plans(profile({"lock_map": only})).see(units=(portal, behind))
    assert out.target_key is None or kind(out) is not ActionKind.ATTACK
    assert "踩到傳點" in reasons(out)


def test_flies_on_when_there_is_nothing_to_fight() -> None:
    plans = Plans(profile(hunting()))
    assert kind(plans.see(now_ms=0, skills=(HOP,))) is not ActionKind.TELEPORT
    assert kind(plans.see(now_ms=2_900, skills=(HOP,))) is not ActionKind.TELEPORT
    flight = plans.see(now_ms=3_000, skills=(HOP,))
    assert kind(flight) is ActionKind.TELEPORT and flight.intent is not None
    assert flight.intent.priority is Priority.MOVE and "3 秒沒有可打的目標" in flight.intent.reason
    # Landed: the map starts anew, and so does the look around.
    done = ticket(ActionKind.TELEPORT, TicketState.CONFIRMED, choice="random")
    landed = Epochs(session=1, map=2, control=1)
    assert plans.see(now_ms=4_000, skills=(HOP,), epochs=landed, tickets=(done,)).halt is None
    assert kind(plans.see(now_ms=6_900, skills=(HOP,), epochs=landed)) is not ActionKind.TELEPORT
    assert kind(plans.see(now_ms=7_000, skills=(HOP,), epochs=landed)) is ActionKind.TELEPORT
    poring = plans.see(now_ms=7_100, skills=(HOP,), epochs=landed, units=(monster("9:1", (101, 100)),))
    assert kind(poring) is ActionKind.ATTACK


def test_the_whole_map_is_the_hunting_ground_of_who_flies() -> None:
    small = {"map": "prt_fild08", "center": [300, 300], "radius": [5, 5], "waypoints": [[300, 300]]}
    plans = Plans(profile({**hunting(), "lock_map": small}))
    poring = (monster("9:1", (101, 100)),)
    assert kind(plans.see(now_ms=0, skills=(HOP,), units=poring)) is ActionKind.ATTACK
    plans.see(now_ms=100, skills=(HOP,))
    assert kind(plans.see(now_ms=3_100, skills=(HOP,))) is ActionKind.TELEPORT


def test_nothing_is_tried_while_the_map_is_loading() -> None:
    plans = Plans(profile({**hunting(), "lock_map": {"map": "prt_fild08", "waypoints": [[140, 100]]}}))
    plans.see(now_ms=0, skills=(HOP,))
    done = ticket(ActionKind.TELEPORT, TicketState.CONFIRMED, choice="random")
    landed = Epochs(session=1, map=2, control=1)
    seen: dict[str, Any] = {"skills": (HOP,), "epochs": landed}
    for i in range(20):
        out = plans.see(now_ms=3_000 + i * 100, ready=False, tickets=(done,) if i == 0 else (), **seen)
        assert out.intent is None and out.halt is None and "載入" in out.reason
    for i in range(10):
        # An answer that was still on its way. It says nothing about the way we wanted to go.
        no = rejected(ActionKind.MOVE_TO, f"m{i}", 5_000 + i, "NotReady")
        assert args(plans.see(now_ms=5_000 + i * 50, tickets=(no,), **seen)) == {"x": 140, "y": 100, "max_steps": 60}
    for i, code in enumerate(("LeaseLost", "StaleRevision", "NotSent", "LinkLost", "StaleEpoch", "RateLimited")):
        no = rejected(ActionKind.MOVE_TO, f"n{i}", 5_600 + i, code)
        assert args(plans.see(now_ms=5_600 + i * 50, tickets=(no,), **seen)) == {"x": 140, "y": 100, "max_steps": 60}
    # The look around starts when the map is there, at 4900.
    assert kind(plans.see(now_ms=7_800, **seen)) is ActionKind.MOVE_TO
    assert kind(plans.see(now_ms=7_900, **seen)) is ActionKind.TELEPORT


@pytest.mark.parametrize("flies", [True, False])
def test_a_player_who_is_typing_says_nothing_about_the_way(flies: bool) -> None:
    # Seen live (2026-12-25): the chat line was open, so the game refused every step. All six points of the round were
    # given up as out of reach within a second, for minutes, and the run stopped.
    area = {"map": "prt_fild08", "waypoints": [[140, 100], [100, 140], [60, 100]]}
    plans = Plans(profile({"lock_map": area, "teleport_search": {"enabled": flies}}))
    out, no, asked = plans.see(now_ms=0), None, 0
    for now in range(100, 20_000, 100):
        assert out.halt is None
        if out.intent is not None:
            asked += 1
            no = rejected(out.intent.kind, f"m{now}", now, "ManualInput", **out.intent.args)
        out = plans.see(now_ms=now, tickets=(no,) if no else ())
        assert out.intent is not None or "你正在操作" in out.reason
    # Asked again now and then, not ten times a second.
    assert 5 <= asked <= 25
    # The line is closed: on to the same point, by the same means as before.
    out = plans.see(now_ms=22_000)
    assert kind(out) is ActionKind.MOVE_TO and args(out) == {"x": 140, "y": 100, "max_steps": 60}


def test_a_monster_that_every_step_leaves_as_far_away_is_given_up() -> None:
    # Seen live: we were one cell away from where the server had us, and each step was over without a move.
    area = {"map": "prt_fild08", "waypoints": [[140, 100]]}
    plans = Plans(profile({"combat": {"preferred_distance": 1, "max_distance": 1}, "lock_map": area}))
    near = monster(cell=(100, 102), attacking_us=True)
    step = {"x": 100, "y": 101, "max_steps": 28}
    for i in range(5):
        done = ticket(ActionKind.MOVE_TO, TicketState.CONFIRMED, f"m{i}", i * 900, **step)
        out = plans.see(now_ms=i * 900 + 100, units=(near,), tickets=(done,))
        assert args(out) == step
    out = plans.see(now_ms=4_600, units=(near,))
    assert "先放棄" in str(reasons(out)) and args(out) == {"x": 140, "y": 100, "max_steps": 60}
    # The way on puts both back to the same cell, and then it is a target again.
    plans.see(now_ms=5_000, units=(near,), own=me(cell=(108, 100)))
    again = plans.see(now_ms=35_000, units=(near,), own=me(cell=(106, 100)))
    assert again.intent is not None and "接近" in again.intent.label


def test_landed_where_there_is_no_way_on() -> None:
    def cornered(**more: Any) -> Any:
        plans = Plans(profile({**hunting(after_sec=60), "lock_map": {"map": "prt_fild08", "waypoints": [[140, 100]]}}))
        for i in range(12):
            no = rejected(ActionKind.MOVE_TO, f"m{i}", i * 100, "Unreachable")
            out = plans.see(now_ms=i * 100, tickets=(no,), **more)
            if kind(out) is ActionKind.NAVIGATE:
                # Neither does the client know a way.
                none = rejected(ActionKind.NAVIGATE, f"n{i}", i * 100, "NoPath", **args(out))
                out = plans.see(now_ms=i * 100 + 50, tickets=(none,), **more)
                out = out if out.halt else plans.see(now_ms=i * 100 + 80, **more)
            if out.halt or kind(out) is not ActionKind.MOVE_TO:
                return out
        raise AssertionError("still walking")

    assert kind(cornered(skills=(HOP,))) is ActionKind.TELEPORT
    tired = cornered(skills=(HOP,), own=me(sp=1))
    assert tired.halt is None and "等 SP" in tired.reason
    assert cornered().halt == "stuck"


def test_flying_on_does_not_keep_us_on_an_empty_map() -> None:
    area = {"map": "prt_fild07", "search_timeout_sec": 5, "center": [100, 100]}
    plans = Plans(profile({**hunting(), "fallback_areas": [area]}))
    plans.see(now_ms=0, skills=(HOP,))
    done = ticket(ActionKind.TELEPORT, TicketState.CONFIRMED, choice="random")
    landed = Epochs(session=1, map=2, control=1)
    plans.see(now_ms=4_000, skills=(HOP,), epochs=landed, tickets=(done,))
    assert "換到" in plans.see(now_ms=5_000, skills=(HOP,), epochs=landed).reason


@pytest.mark.parametrize(
    ("settings", "more", "why"),
    [
        ({"teleport_search": {"enabled": True, "keep_sp": "50%"}}, {"own": me(sp=20, max_sp=100)}, "SP 低於 50%"),
        ({"teleport_search": {"enabled": True}}, {"skills": ()}, "沒有學"),
    ],
)
def test_when_it_does_not_fly_on(settings: dict[str, Any], more: dict[str, Any], why: str) -> None:
    plans = Plans(profile({**hunting(), **settings}))
    seen: dict[str, Any] = {"skills": (HOP,), "bag": (item(WING, 50),), **more}
    plans.see(now_ms=0, **seen)
    out = plans.see(now_ms=5_000, **seen)
    assert kind(out) not in (ActionKind.TELEPORT, ActionKind.USE_ITEM) and why in reasons(out)


def test_a_skill_that_costs_nothing_needs_no_sp_kept() -> None:
    plans = Plans(profile({**hunting(), "teleport_search": {"enabled": True, "keep_sp": "50%"}}))
    seen: dict[str, Any] = {"skills": (replace(HOP, sp_cost=0),), "own": me(sp=20, max_sp=100)}
    plans.see(now_ms=0, **seen)
    assert kind(plans.see(now_ms=5_000, **seen)) is ActionKind.TELEPORT


def test_wings_for_the_search_stop_at_what_is_kept() -> None:
    plans = Plans(profile(hunting(use_wings=True, keep_wings=5)))
    plans.see(now_ms=0, bag=(item(WING, 6),))
    assert args(plans.see(now_ms=5_000, bag=(item(WING, 6),)))["item_id"] == WING
    assert "要保留 5 個" in reasons(plans.see(now_ms=5_100, bag=(item(WING, 5),)))


def test_the_wings_of_the_academy_search_also_where_money_is_saved() -> None:
    """Seen live: a merchant walked round the beach for money, 41 of them unused."""
    free, bought = item(12323, 41), item(WING, 11)
    plans = Plans(profile(hunting(free_wings=True, keep_wings=10)))
    plans.see(now_ms=0, bag=(bought, free))
    assert args(plans.see(now_ms=5_000, bag=(bought, free)))["item_id"] == 12323
    none_given = Plans(profile(hunting(free_wings=True, keep_wings=10)))
    none_given.see(now_ms=0, bag=(bought,))
    assert kind(none_given.see(now_ms=5_000, bag=(bought,))) is ActionKind.MOVE_TO


def test_walled_in_the_wings_that_are_kept_are_used_now_and_then() -> None:
    plans = Plans(profile({**hunting(use_wings=True, keep_wings=10), "safety": {"keep_going": True}}))
    memory, seen = plans.planner._memory, {"bag": (item(WING, 10),)}
    plans.see(now_ms=0, **seen)
    memory.patrol.failures = MAX_FAILURES
    out = plans.see(now_ms=100, **seen)
    assert args(out)["item_id"] == WING and "附近沒有路可走" in out.reason
    # Where that ends there may be a way to where there was none.
    memory.suspend("way:prt_fild08 1 1", 900_000, "走不到")
    done = ticket(ActionKind.USE_ITEM, TicketState.CONFIRMED, **args(out))
    plans.see(now_ms=200, tickets=(done,), **seen)
    assert not memory.why_suspended("way:prt_fild08 1 1")
    memory.patrol.failures = MAX_FAILURES
    assert kind(plans.see(now_ms=5_000, **seen)) is not ActionKind.USE_ITEM
    memory.patrol.failures = MAX_FAILURES
    assert kind(plans.see(now_ms=61_000, **seen)) is ActionKind.USE_ITEM


def test_out_of_an_emptied_hall_the_wings_that_are_kept_lead_too() -> None:
    """Seen live: twenty minutes up and down in one hall of the pyramid, and ten wings in the bag."""
    plans, seen = Plans(profile(hunting(use_wings=True, keep_wings=10))), {"bag": (item(WING, 10),)}
    flown = []
    for now in range(0, 260_000, 5_000):
        out = plans.see(now_ms=now, **seen)
        if kind(out) is ActionKind.USE_ITEM:
            flown.append(now)
            plans.see(
                now_ms=now + 100, tickets=(ticket(ActionKind.USE_ITEM, TicketState.CONFIRMED, **args(out)),), **seen
            )
    assert flown == [180_000, 245_000], "one, and the next after another minute"


def test_with_one_waypoint_left_it_looks_around() -> None:
    """It stood on the only one that could be walked to, until the others were tried again half an hour later."""
    area = {"map": "prt_fild08", "waypoints": [[100, 100], [250, 250]]}
    plans = Plans(profile({"lock_map": area}))
    plans.see(now_ms=0)
    plans.planner._memory.suspend(f"way:{Place('prt_fild08', (250, 250))}", 900_000, "走不到")
    out = plans.see(now_ms=100)
    assert kind(out) is ActionKind.MOVE_TO and "沒去過的地方" in out.reason
    # One that is the only one written is a place to stand.
    alone = Plans(profile({"lock_map": {**area, "waypoints": [[100, 100]]}}))
    assert alone.see(now_ms=0).intent is None


def test_a_monster_that_cannot_be_reached_is_left_and_the_run_goes_on() -> None:
    plans = Plans(profile({"lock_map": {"map": "prt_fild08"}, "combat": {"preferred_distance": 1, "max_distance": 1}}))
    behind = monster("9:1", (105, 100))
    out = plans.see(now_ms=0, units=(behind,))
    assert args(out) == {"x": 104, "y": 100, "max_steps": 28}
    tried = []
    for i in range(1, 6):
        no = rejected(ActionKind.MOVE_TO, f"m{i}", i * 100 - 100, "Unreachable", **args(out))
        out = plans.see(now_ms=i * 100, units=(behind,), tickets=(no,))
        assert out.halt is None
        if out.intent is not None:
            tried.append(args(out))
    # The straight line ends in a tree, so then the cell it stands on; after that it is left alone.
    assert {"x": 105, "y": 100, "max_steps": 28} in tried and "巡邏" in out.reason + (
        out.intent.label if out.intent else ""
    )
    other = plans.see(now_ms=700, units=(behind, monster("8:1", (101, 100))))
    assert kind(other) is ActionKind.ATTACK and args(other)["target"] == "8:1"


def test_stuck_with_the_result_of_a_skill_unknown_is_told_and_not_waited_out() -> None:
    lost = ticket(ActionKind.CAST_UNIT, TicketState.UNKNOWN, "t-1", skill_id=46, target="1:1")
    waypoint = {"map": "prt_fild08", "waypoints": [[150, 150]]}
    plans = Plans(profile({**hunting(), "lock_map": waypoint}))
    plans.see(now_ms=0, skills=(HOP,), open_tickets=(lost,))
    plans.planner._memory.patrol.failures = 2
    way = plans.see(now_ms=100, skills=(HOP,), open_tickets=(lost,))
    no = rejected(ActionKind.NAVIGATE, "n1", 100, "NoPath", **args(way))
    plans.see(now_ms=200, skills=(HOP,), open_tickets=(lost,), tickets=(no,))
    out = plans.see(now_ms=300, skills=(HOP,), open_tickets=(lost,), tickets=(no,))
    # The lock is held until the player or the game settles it: SP and time change nothing.
    assert out.halt == "stuck" and "結果不明" in reasons(out)


LOW_AUTO = {"teleport_auto": {"enabled": True, "hp_below": "20%"}, "recovery_items": [{"item": 501, "hp_below": "70%"}]}


def test_little_hp_and_potions_left_and_still_it_flies() -> None:
    """Two monsters took 700 HP a second and a potion gave 135: it drank until it was dead."""
    bag = (item(WING, 5), item(501, 13))
    low = {"own": me(hp=150, max_hp=1000), "units": CROWD[:2], "bag": bag}
    plans = Plans(profile({**RUN, **LOW_AUTO}))
    assert args(plans.see(**low))["item_id"] == WING
    # Nobody at us: a potion is enough.
    assert args(Plans(profile({**RUN, **LOW_AUTO})).see(**{**low, "units": ()}))["item_id"] == 501
    # No way to fly: drink on.
    assert args(Plans(profile({**RUN, **LOW_AUTO})).see(**{**low, "bag": bag[1:]}))["item_id"] == 501
    # Not that low yet.
    assert args(Plans(profile({**RUN, **LOW_AUTO})).see(**{**low, "own": me(hp=500, max_hp=1000)}))["item_id"] == 501
