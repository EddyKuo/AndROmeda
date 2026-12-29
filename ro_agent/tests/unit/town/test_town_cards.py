"""Cards go into what we wear (265 §5.29)."""

from __future__ import annotations

from collections import Counter
from dataclasses import replace
from typing import Any

import pytest
from smithy import SCIMITAR, SWORD, goal, look, make_known, on_us, plan, round_trip, smithy, worn
from town_fakes import Town

from ro_agent.behavior import outfit
from ro_agent.behavior.town import cards
from ro_agent.behavior.town.state import Trip
from ro_agent.config.denied import without
from ro_agent.engine.types import ActionKind, BagItem
from ro_agent.rules.card_table import CARDS, PLACES
from ro_agent.sources import mock_town
from ro_agent.sources.mock_smith import ELUNIUM, HYDRA_CARD, PUPA_CARD, SHIRT
from ro_agent.sources.mock_town import TownWorld, new_item

ANDRE, SKELETON, PECO, SHIELD_EGG, SHOOTER = 4043, 4025, 4031, 4012, 4094
ON = {"cards": {"enabled": True}}


@pytest.fixture(autouse=True)
def known(monkeypatch: pytest.MonkeyPatch) -> None:
    make_known(monkeypatch)
    for card_id, name in {ANDRE: "白蟻卡片", SKELETON: "邪骸戰士卡片", PECO: "大嘴鳥卡片"}.items():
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
    s = look(*bag, items={"cards": {"enabled": True, **(rule or {})}}, **me)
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
        # What is enchanted into it lies behind the hole.
        ({"cards": (0, 0, 0, 4_700)}, [(SCIMITAR, ANDRE)]),
        # Forged by somebody: the name lies there.
        ({"cards": (0x00FF, 0, 5, 1)}, []),
        ({"favorite": True}, []),
        ({"rented": True}, []),
    ],
)
def test_only_into_a_free_hole(more: dict[str, Any], found: list[tuple[int, int]]) -> None:
    assert fitted(worn(70, SCIMITAR, **{"slots": 1, **more}), new_item(80, ANDRE, 1)) == found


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
