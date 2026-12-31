"""Cards go into what we wear (265 §5.29)."""

from __future__ import annotations

from collections import Counter
from dataclasses import replace
from typing import Any

import pytest
from smithy import (
    GUARD,
    SCIMITAR,
    SHIELD,
    SWORD,
    goal,
    look,
    make_known,
    on_us,
    plan,
    round_trip,
    smithy,
    take_off,
    with_shop,
    worn,
)
from town_fakes import Town

from ro_agent.behavior import outfit
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import cards, gear_goals
from ro_agent.behavior.town.state import Trip
from ro_agent.config.denied import without
from ro_agent.engine.types import ActionKind, BagItem
from ro_agent.rules.card_table import CARDS, PLACES
from ro_agent.sources import mock_town
from ro_agent.sources.mock_smith import ELUNIUM, HYDRA_CARD, PUPA_CARD, SHIRT
from ro_agent.sources.mock_town import ARROW, BOW, TownWorld, new_item

ANDRE, SKELETON, PECO, SHIELD_EGG, SHOOTER = 4043, 4025, 4031, 4012, 4094
# Of a boss; and what is enchanted into something, here STR +1.
ABYSMAL, STRENGTH = 4140, 4700
ROGUE = 17
ON = {"cards": {"enabled": True}}


@pytest.fixture(autouse=True)
def known(monkeypatch: pytest.MonkeyPatch) -> None:
    make_known(monkeypatch)
    names = {ANDRE: "白蟻卡片", SKELETON: "邪骸戰士卡片", PECO: "大嘴鳥卡片", SHIELD_EGG: "盜蟲卵卡片"}
    for card_id, name in (names | {SHOOTER: "邪骸弓箭手卡片"}).items():
        monkeypatch.setitem(mock_town.NAMES, card_id, name)
        monkeypatch.setitem(mock_town.WEIGHTS, card_id, 10)
        monkeypatch.setitem(mock_town.CATEGORIES, card_id, "card")
        monkeypatch.setitem(mock_town.PLACES, card_id, PLACES[card_id])


async def test_cards_out_of_bag_and_storage_go_in_and_all_is_on_again() -> None:
    bag = (worn(70, SCIMITAR, slots=2), worn(71, SHIRT, slots=1), new_item(80, ANDRE, 1))
    stored = (new_item(90, PUPA_CARD, 3), new_item(91, SKELETON, 1), new_item(92, HYDRA_CARD, 1))
    town = await Town(smithy(*bag, stored=stored), profile=plan({"enabled": False}, **ON)).begin()
    await round_trip(town)
    assert on_us(town, SCIMITAR).cards == (ANDRE, SKELETON) and on_us(town, SHIRT).cards == (PUPA_CARD,)
    assert Counter({i.item_id: i.amount for i in town.world.stored})[PUPA_CARD] == 2
    assert not town.did(ActionKind.REFINE_DO)


async def test_then_the_smith_has_his_turn() -> None:
    bag = (worn(71, SHIRT, slots=1), new_item(80, PUPA_CARD, 1), new_item(81, ELUNIUM, 4))
    town = await Town(smithy(*bag), profile=plan(**ON)).begin()
    await round_trip(town)
    shirt = on_us(town, SHIRT)
    assert (shirt.refine, shirt.cards) == (4, (PUPA_CARD,))
    # Seen live: once it was on again the trip took itself for done, and turned round after a few steps.
    kinds = [intent.kind for _, intent in town.tape.sent]
    between = kinds[kinds.index(ActionKind.CARD_INSERT) : kinds.index(ActionKind.REFINE_PUT)]
    assert between.count(ActionKind.NAVIGATE) == 1 and ActionKind.CANCEL_NAVIGATION not in between


@pytest.mark.parametrize("allowed", [True, False])
def test_the_right_is_the_one_for_the_smith(allowed: bool) -> None:
    """Without it the client does not tell of his window: no errand, and nothing out of the storage for it."""
    s = look(worn(70, SCIMITAR, slots=2), new_item(80, ANDRE, 1), items=ON)
    if not allowed:
        s.context = replace(s.context, frame=replace(s.context.frame, refine=None))
    trip = Trip("supplies", "", 0)
    assert (cards.is_on(s), cards.due(s, trip), bool(cards.from_storage(s))) == (allowed,) * 3


async def test_a_plan_without_the_right_puts_no_card_in() -> None:
    bag = (worn(70, SCIMITAR, slots=2), new_item(80, ANDRE, 1))
    allowed = plan({"enabled": False}, **ON)
    left = without(allowed, {"act.refine": None})
    assert not left.settings.items.cards.enabled and left.warnings[-1].message.endswith("所以不精煉裝備，也不插卡片")
    town = await Town(smithy(*bag), profile=left).begin()
    await round_trip(town)
    assert not town.did(ActionKind.CARD_INSERT) and on_us(town, SCIMITAR).cards == ()


async def test_after_a_lost_answer_no_other_card_goes_in() -> None:
    def change(world: TownWorld) -> None:
        smithy(worn(70, SCIMITAR, slots=2), new_item(80, ANDRE, 2))(world)
        world.loses = [(ActionKind.CARD_INSERT, "after")]

    town = await Town(change, profile=plan({"enabled": False}, keep_going=True, **ON)).begin()
    await round_trip(town)
    assert len(town.did(ActionKind.CARD_INSERT)) == 1 and on_us(town, SCIMITAR).cards == (ANDRE,)


def fitted(*bag: BagItem, rule: dict[str, Any] | None = None, **me: Any) -> list[tuple[int, int]]:
    return planned(look(*bag, items={"cards": {"enabled": True, **(rule or {})}}, **me))


def planned(s: Situation) -> list[tuple[int, int]]:
    return [(one.item.item_id, one.card_id) for one in cards.plan(s, cards._in_the_bag(s))]


@pytest.mark.parametrize(
    ("level", "minutes", "sold", "beyond", "goes_in"),
    [
        # It is to be tried now, or we do not know yet whether that pays, or it is still on the way to the limit.
        (4, 60.0, 1_000, "if_it_pays", False),
        (4, 1.0, 1_000, "if_it_pays", False),
        (0, 60.0, 1_000, "if_it_pays", False),
        # As far as it is to go; nothing would take its place; or nothing is risked.
        (6, 60.0, 1_000, "if_it_pays", True),
        (4, 60.0, 0, "if_it_pays", True),
        (4, 60.0, 1_000, "never", True),
    ],
)
def test_no_card_goes_into_what_may_break(level: int, minutes: float, sold: int, beyond: str, goes_in: bool) -> None:
    """Seen live: the smith's errand comes after the cards, and a sword with two cards in it was not tried."""
    care = {"armour": 6, "beyond_safe": beyond, "pays_back_hours": 100}
    bag = (worn(71, SHIRT, level, slots=1), new_item(80, PUPA_CARD, 1), new_item(81, ELUNIUM, 30))
    assert bool(fitted(*bag, refine=care, minutes=minutes, sold=sold)) is goes_in


def test_what_the_list_wants_goes_in_first_and_its_holes_are_kept_free() -> None:
    blade, wanted = worn(70, SCIMITAR, slots=2), ((HYDRA_CARD, "海葵卡片"),)
    goals = (goal(SCIMITAR, cards=wanted, holes=2),)
    assert fitted(blade, new_item(80, ANDRE, 3), goals=goals) == [(SCIMITAR, ANDRE)]
    more = new_item(81, HYDRA_CARD, 1)
    assert fitted(blade, new_item(80, ANDRE, 3), more, goals=goals) == [(SCIMITAR, HYDRA_CARD), (SCIMITAR, ANDRE)]
    twice = (goal(SCIMITAR, cards=wanted * 2, holes=2),)
    assert fitted(blade, new_item(80, ANDRE, 3), more, goals=twice) == [(SCIMITAR, HYDRA_CARD)]


@pytest.mark.parametrize(
    ("rule", "each", "goes_in"),
    [
        ({"never": [HYDRA_CARD]}, False, False),
        ({}, True, False),
        ({"prefer": [HYDRA_CARD]}, True, True),
        ({"prefer": [HYDRA_CARD], "never": [HYDRA_CARD]}, False, False),
    ],
)
def test_the_player_has_the_last_word_on_a_card_of_the_list(rule: dict[str, Any], each: bool, goes_in: bool) -> None:
    """It never comes out again."""
    said = {"supplies": {HYDRA_CARD: {"min": 0, "keep": 0, "buy_to": 0, "excess": "keep"}}} if each else {}
    goals = (goal(SCIMITAR, cards=((HYDRA_CARD, "海葵卡片"),), holes=1),)
    s = look(
        worn(70, SCIMITAR, slots=1),
        new_item(80, HYDRA_CARD, 1),
        items={"cards": {"enabled": True, **rule}, **said},
        goals=goals,
    )
    assert [one.card_id for one in cards.plan(s, cards._in_the_bag(s))] == [HYDRA_CARD] * goes_in


@pytest.mark.parametrize(
    ("more", "found"),
    [
        ({}, [(SCIMITAR, ANDRE)]),
        ({"slots": None}, []),
        ({"slots": 0}, []),
        ({"cards": (HYDRA_CARD, 0, 0, 0)}, []),
        # Forged by somebody: the name lies there.
        ({"cards": (0x00FF, 0, 5, 1)}, []),
        ({"favorite": True}, []),
        ({"rented": True}, []),
    ],
)
def test_only_into_a_free_hole(more: dict[str, Any], found: list[tuple[int, int]]) -> None:
    assert fitted(worn(70, SCIMITAR, **{"slots": 1, **more}), new_item(80, ANDRE, 1)) == found


def test_what_is_enchanted_into_it_lies_behind_the_holes() -> None:
    assert cards.free_holes(worn(70, SCIMITAR, slots=1, cards=(0, 0, 0, STRENGTH))) == 1


@pytest.mark.parametrize(
    "more",
    [{"cards": (ABYSMAL,)}, {"cards": (ANDRE, ABYSMAL)}, {"cards": (0, 0, 0, STRENGTH)}, {"grade": 1}, {"options": 2}],
)
def test_what_somebody_has_put_more_into_gets_no_card_of_ours(more: dict[str, Any]) -> None:
    """966 R3-02: the hole beside the card of a boss was filled with a common one, for good."""
    assert fitted(worn(70, SCIMITAR, slots=3, **more), new_item(80, ANDRE, 1)) == []


def test_ours_gets_its_second_card() -> None:
    """What we have put into it ourselves makes it nobody else's: a card of our table, of ``prefer`` or of the list."""
    ours = worn(70, SCIMITAR, slots=2, cards=(ANDRE,))
    assert fitted(ours, new_item(80, ANDRE, 1)) == [(SCIMITAR, ANDRE)]
    ours, more = replace(ours, cards=(HYDRA_CARD,)), new_item(80, HYDRA_CARD, 1)
    assert fitted(ours, more) == []
    assert fitted(ours, more, rule={"prefer": [HYDRA_CARD]}) == [(SCIMITAR, HYDRA_CARD)]
    goals = (goal(SCIMITAR, cards=((HYDRA_CARD, "海葵卡片"),) * 2, holes=2),)
    assert fitted(ours, more, goals=goals) == [(SCIMITAR, HYDRA_CARD)]


@pytest.mark.parametrize(
    ("more", "goes_in"), [({}, True), ({"options": 2}, True), ({"grade": 1}, False), ({"cards": (ABYSMAL,)}, False)]
)
def test_a_piece_of_the_list_may_have_dropped_with_options(more: dict[str, Any], goes_in: bool) -> None:
    """The crimson weapons, for Base 70, always do (rathena db/re/mob_db.yml, Group_5), and we hunt for those: options
    make them nobody's. For a card that would not go in there is no hunt either."""
    blade, card = worn(70, SCIMITAR, 6, slots=2, **more), (HYDRA_CARD, "海葵卡片")
    listed = goal(SCIMITAR, cards=(card,), holes=2)
    assert fitted(blade, new_item(80, HYDRA_CARD, 1), goals=(listed,)) == [(SCIMITAR, HYDRA_CARD)] * goes_in
    ways = (gear_goals.Way(kind="drop", piece="海葵卡片"),)
    s = look(blade, goals=(replace(listed, card_ways=ways),), items=ON)
    assert [plan.goal.item for plan in gear_goals.plans(s)] == [HYDRA_CARD] * goes_in


def test_which_card_goes_first() -> None:
    bag = (worn(70, SCIMITAR, slots=1), new_item(80, SKELETON, 1), new_item(81, ANDRE, 1), new_item(82, HYDRA_CARD, 1))
    assert fitted(*bag) == [(SCIMITAR, ANDRE)]
    assert fitted(*bag, rule={"prefer": [HYDRA_CARD]}) == [(SCIMITAR, HYDRA_CARD)]
    assert fitted(*bag, rule={"never": [ANDRE]}) == [(SCIMITAR, SKELETON)]
    # Not where it does not belong, whatever is wished for.
    assert fitted(worn(71, SHIRT, slots=1), *bag[1:], rule={"prefer": [HYDRA_CARD]}) == []
    locked = replace(new_item(80, ANDRE, 1), favorite=True)
    assert fitted(bag[0], locked) == []


@pytest.mark.parametrize(("hp", "card"), [(3_000, PUPA_CARD), (9_000, PECO)])
def test_percent_only_pays_with_much_hp(hp: int, card: int) -> None:
    bag = (worn(71, SHIRT, slots=1), new_item(80, PUPA_CARD, 1), new_item(81, PECO, 1))
    s = look(*bag, items=ON)
    s = replace_me(s, max_hp=hp)
    assert [one.card_id for one in cards.plan(s, cards._in_the_bag(s))] == [card]


@pytest.mark.parametrize(("marked", "taken"), [(False, {ANDRE: 2}), (True, {})])
def test_a_card_whose_kind_is_locked_stays_in_the_storage(marked: bool, taken: dict[int, int]) -> None:
    """It would come to lie on the locked heap, and be put away again: on every trip."""
    s = look(worn(70, SCIMITAR, slots=2), new_item(80, ANDRE, 1, favorite=marked), items=ON)
    s.memory.town.stored = {ANDRE: 5}
    assert dict(cards.from_storage(s)) == taken


def replace_me(s: Any, **me: Any) -> Any:
    frame = replace(s.context.frame, self=replace(s.context.frame.self, **me))
    s.context = replace(s.context, frame=frame)
    s.known.clear()
    return s


def test_nothing_for_what_a_shop_replaces_soon() -> None:
    bag = (worn(70, SCIMITAR, slots=1), new_item(80, ANDRE, 1))
    s = look(*bag, items=ON)
    known = s.profile.settings.config.town_service.model_copy(
        update={"gear_shops": ["prt_in 172 130"], "goods": {"prt_in 172 130": {SWORD: 4_000}}}
    )
    config = s.profile.settings.config.model_copy(update={"town_service": known})
    settings = s.profile.settings.model_copy(update={"config": config})
    s.context = replace(s.context, profile=replace(s.profile, settings=settings))
    s.known.clear()
    assert cards.plan(s, cards._in_the_bag(s)) == []


@pytest.mark.parametrize("off", [False, True])
@pytest.mark.parametrize(
    ("stays", "its_card", "goes", "sold"),
    [
        ((SHIRT, 71), PUPA_CARD, (SCIMITAR, 70, ANDRE), SWORD),
        # Beside an empty hand no shield is compared.
        ((SCIMITAR, 70), ANDRE, (GUARD, 72, SHIELD_EGG), SHIELD),
    ],
)
def test_with_one_thing_off_the_next_is_still_replaced_soon(
    stays: tuple[int, int], its_card: int, goes: tuple[int, int, int], sold: int, off: bool
) -> None:
    """966 R3-03: as soon as the first one lay in the bag the other was no longer asked about, and got a card."""
    on_us = worn(stays[1], stays[0], slots=1), worn(goes[1], goes[0], slots=1)
    s = look(*on_us, new_item(80, its_card, 1), new_item(81, goes[2], 1), items=ON, shop={sold: 90_000})
    assert planned(take_off(s, stays[0]) if off else s) == [(stays[0], its_card)]


async def test_only_the_one_that_stays_comes_off_for_its_card() -> None:
    """The card for the other one is still in the bag where the settings keep such things there."""
    bag = (worn(70, SCIMITAR, slots=1), worn(71, SHIRT, slots=1), new_item(80, ANDRE, 1), new_item(81, PUPA_CARD, 1))
    items = {"gear": {"enabled": True}, "default_excess": "keep", **ON}
    found = with_shop(plan({"enabled": False}, **items), {SWORD: 150_000})
    town = await Town(smithy(*bag), profile=found).begin()
    await round_trip(town)
    assert (on_us(town, SHIRT).cards, on_us(town, SCIMITAR).cards) == ((PUPA_CARD,), ())
    assert [args["item_id"] for args in town.did(ActionKind.UNEQUIP)] == [SHIRT]


def test_with_the_bow_off_he_is_still_an_archer() -> None:
    """966 R3-03: with an empty hand a rogue was taken for one with a dagger. The bow came off for its card, which was
    then not wanted any more, and went on again."""
    held = replace(worn(70, BOW, slots=4), worn_in=34), new_item(79, ARROW, 500)
    s = look(*held, new_item(80, SHOOTER, 1), items=ON, job=ROGUE)
    s = replace_me(s, ammo_item_id=ARROW)
    assert planned(s) == planned(take_off(s, BOW)) == [(BOW, SHOOTER)]


def test_our_own_cards_do_not_keep_a_thing_on_for_ever() -> None:
    """What the player has put in does (test_outfit)."""
    held = worn(70, SCIMITAR, slots=1, cards=(ANDRE,))
    better = replace(worn(75, SWORD), equipped=False, worn_in=0)
    assert outfit.best(look(held, better, items=ON), [better]) is not None
    assert outfit.best(look(held, better), [better]) is None
    assert outfit.best(look(replace(held, cards=(HYDRA_CARD,)), better, items=ON), [better]) is None


def test_the_table() -> None:
    """Each goes where it is listed, and for each way of fighting there is one for every place."""
    for card in CARDS:
        assert PLACES[card.item_id] == card.slots, card.name
    for way, slots in (("melee", 2), ("shoot", 2), *((way, s) for way in ("melee", "shoot", "magic") for s in (16, 4))):
        assert any(way in card.ways and card.slots == slots and not card.hp for card in CARDS), (way, slots)
    assert {PLACES[SHIELD_EGG], PLACES[SHOOTER]} == {32, 2}
