"""What we wear goes to the smith once the rest of the trip is done (265 §5.28)."""

from __future__ import annotations

from collections import Counter
from dataclasses import replace
from pathlib import Path
from typing import Any

import pytest
from smithy import (
    BLADE,
    BOOTS,
    EMVERETARCON,
    MACE,
    SCIMITAR,
    SWORD,
    SWORDMAN,
    by_the_book,
    goal,
    look,
    make_known,
    on_us,
    plan,
    round_trip,
    smithy,
    take_off,
    with_list,
    with_shop,
    worn,
)
from town_fakes import Town

import ro_agent
from ro_agent.behavior import claims
from ro_agent.behavior.claims import Claim, Who
from ro_agent.behavior.situation import Hold, Situation
from ro_agent.behavior.town import forge, ores, refine
from ro_agent.behavior.town.anvil import Anvil
from ro_agent.behavior.town.state import Trip
from ro_agent.config import job_quests
from ro_agent.config.gear_goals import Career, GearGoals, Needs, Part, Way
from ro_agent.config.job_quests import Shop
from ro_agent.config.models import JobChange
from ro_agent.engine.ports import Command, CommandKind
from ro_agent.engine.types import ActionKind, BagItem, Intent, RefineState, RunState, Ticket, TicketState
from ro_agent.rules import refining
from ro_agent.sources.mock_smith import BLESSING, ELUNIUM, ELUNIUM_STONE, ORIDECON, SHIRT
from ro_agent.sources.mock_town import FIELD, INDOORS, Npc, TownWorld, new_item

PRESETS = Path(ro_agent.__file__).parents[2] / "presets"
MERCHANT = 5


@pytest.fixture(autouse=True)
def known(monkeypatch: pytest.MonkeyPatch) -> None:
    make_known(monkeypatch)


async def test_weapon_and_armour_go_to_the_safe_limit_and_on_again() -> None:
    ore = (new_item(80, ELUNIUM, 9),)
    town = await Town(smithy(worn(70, SCIMITAR), worn(71, SHIRT), worn(72, BOOTS, 2), *ore), profile=plan()).begin()
    await round_trip(town)
    assert [on_us(town, item_id).refine for item_id in (SCIMITAR, SHIRT, BOOTS)] == [6, 4, 4]
    assert not town.world.smith.open and town.world.has(EMVERETARCON) == town.world.has(ELUNIUM) == 0
    # What it had no use for went into the storage before.
    assert [item.amount for item in town.world.stored if item.item_id == ELUNIUM] == [3]
    # 6 tries with ore for 1,000 and a fee of 200, and 6 for 2,000.
    paid = [intent.args["max_total"] for intent in town.sent(ActionKind.REFINE_DO)]
    assert paid == [200] * 6 + [2_000] * 6
    assert len(town.did(ActionKind.SHOP_BUY)) <= 2


async def test_what_lies_in_the_storage_is_taken_along_and_stones_are_changed() -> None:
    stored = (new_item(90, ELUNIUM, 1), new_item(91, ELUNIUM_STONE, 12))
    town = await Town(smithy(worn(71, SHIRT), stored=stored), profile=plan()).begin()
    await round_trip(town)
    assert on_us(town, SHIRT).refine == 3 and town.world.has(ELUNIUM) == 0
    assert [args["rows"][0]["amount"] for args in town.did(ActionKind.BARTER_BUY)] == [2]
    assert sum(item.amount for item in town.world.stored if item.item_id == ELUNIUM_STONE) == 2


@pytest.mark.parametrize(("clears", "buys", "left"), [(False, True, 12), (True, True, 0), (True, False, 12)])
async def test_ore_that_the_smith_gets_is_not_sold_on_the_way_to_him(clears: bool, buys: bool, left: int) -> None:
    """Seen live: where the settings sell such stones, twenty for the smith came out of the storage one by one, each
    counted as sold already, and the shop, which comes before him, had them all. And what no shop would have goes back
    into the storage before he is asked: not with the ore that was made of the stones on the way."""

    def change(world: TownWorld) -> None:
        smithy(worn(71, SHIRT), stored=(new_item(91, ELUNIUM_STONE, 32),))(world)
        world.pays = {**world.pays, ELUNIUM_STONE: 500} if buys else world.pays

    asked = plan(sell_whitelist=["傑勒比結晶", "鋁原石"], clear_storage=clears)
    town = await Town(change, profile=asked).begin()
    await round_trip(town)
    assert on_us(town, SHIRT).refine == 4
    took = [args["amount"] for args in town.did(ActionKind.STORAGE_TAKE) if args["item_id"] == ELUNIUM_STONE]
    assert took[0] == 20 and town.world.has(ELUNIUM_STONE) == 0
    assert town.world.has_stored(ELUNIUM_STONE) == left


async def test_only_money_that_is_left_over() -> None:
    """The potions of this round and of the next one come first, and each try of the weapon takes 1,200."""
    town = await Town(smithy(worn(70, SCIMITAR), zeny=50_000), profile=plan()).begin()
    await round_trip(town)
    tries = len(town.did(ActionKind.REFINE_DO))
    assert 0 < tries < 6 and on_us(town, SCIMITAR).refine == tries
    assert (town.world.me.zeny or 0) >= 20 * 1_200


async def test_not_beyond_what_the_server_calls_sure() -> None:
    def change(world: TownWorld) -> None:
        smithy(worn(71, SHIRT), new_item(80, ELUNIUM, 9))(world)
        world.smith.offers = lambda item: tuple(
            replace(row, chance=90 if (item.refine or 0) >= 2 else 100) for row in by_the_book(item)
        )

    town = await Town(change, profile=plan()).begin()
    await round_trip(town)
    assert on_us(town, SHIRT).refine == 2


@pytest.mark.parametrize(
    ("refine", "more", "level"),
    [
        ({"armour": 7}, (), 4),
        ({"armour": 7, "beyond_safe": "no_break"}, (), 4),
        ({"armour": 0}, (), 0),
        ({"armour": 2}, (), 2),
        ({"enabled": False}, (), 0),
        # Nobody knows yet what the hunt brings, and there is no other shirt.
        ({"armour": 7, "beyond_safe": "if_it_pays"}, (), 4),
    ],
)
async def test_how_far_the_settings_let_it_go(refine: dict[str, Any], more: tuple[BagItem, ...], level: int) -> None:
    bag = (worn(71, SHIRT), new_item(80, ELUNIUM, 9), new_item(81, BLESSING, 9), *more)
    town = await Town(smithy(*bag), profile=plan(refine)).begin()
    await round_trip(town)
    assert on_us(town, SHIRT).refine == level


async def test_what_the_player_has_named_or_locked_stays_as_it_is() -> None:
    bag = (worn(70, SCIMITAR, favorite=True), worn(71, SHIRT), new_item(80, ELUNIUM, 9))
    town = await Town(smithy(*bag), profile=plan(sell_whitelist=["傑勒比結晶", "棉襯衫"])).begin()
    await round_trip(town)
    assert not town.did(ActionKind.REFINE_DO) and not town.did(ActionKind.UNEQUIP)


async def test_a_smith_who_is_not_there_keeps_nobody_in_town() -> None:
    def change(world: TownWorld) -> None:
        smithy(worn(71, SHIRT), new_item(80, ELUNIUM, 9))(world)
        world.npcs = [npc for npc in world.npcs if npc.name != "精煉師"]

    town = await Town(change, profile=plan()).begin()
    await round_trip(town)
    assert on_us(town, SHIRT).refine == 0


async def test_after_a_pause_the_window_is_closed_and_all_is_on_again() -> None:
    town = await Town(smithy(worn(71, SHIRT), new_item(80, ELUNIUM, 9)), profile=plan()).begin()
    await town.until(lambda: len(town.did(ActionKind.REFINE_DO)) == 2)
    town.controller.post(Command(CommandKind.PAUSE, None))
    await town.until(lambda: town.state is not RunState.RUNNING)
    town.go_on()
    await town.until(lambda: town.world.me.map == FIELD and town.world._goal is None, 12_000)
    assert town.state is RunState.RUNNING, town.why
    assert not town.world.smith.open and (on_us(town, SHIRT).refine or 0) >= 2


async def test_after_a_lost_answer_nothing_more_is_paid_and_nobody_goes_out_half_dressed() -> None:
    """What became of it the client finds out later. Until then no other payment goes out, and that is no reason to
    stand in town."""

    def change(world: TownWorld) -> None:
        smithy(worn(71, SHIRT), new_item(80, ELUNIUM, 9))(world)
        world.loses = [(ActionKind.REFINE_DO, "after")]

    town = await Town(change, profile=plan(keep_going=True)).begin()
    await round_trip(town)
    assert len(town.did(ActionKind.REFINE_DO)) == on_us(town, SHIRT).refine == 1
    assert not town.world.smith.open


def test_nothing_goes_into_the_window_before_the_talk_has_ended() -> None:
    """Seen live: the window opens a moment before the client has settled the end of the talk, and it turned the sword,
    the mail and the cloak away; the knight went out again with +5 and sixteen Elunium in the bag."""
    s = look(worn(71, SHIRT), new_item(80, ELUNIUM, 9))
    frame = replace(s.frame, refine=RefineState(open=True), bag=tuple(replace(i, equipped=False) for i in s.frame.bag))
    closing = Ticket("a", "a", ActionKind.DIALOG_CLOSE, TicketState.SENT)
    s.context, trip = replace(s.context, frame=frame, open_tickets=(closing,)), Trip("supplies", "", 0)
    s.memory.town.anvil.off = {71: (SHIRT, 0, ())}
    out = refine.step(s, trip)
    assert isinstance(out, Hold) and "對話" in out.reason
    s.context = replace(s.context, open_tickets=())
    out = refine.step(s, trip)
    assert isinstance(out, Intent) and out.kind is ActionKind.REFINE_PUT


def test_what_the_client_turns_away_for_something_else_is_not_the_fault_of_the_thing() -> None:
    anvil = Anvil()
    for _ in range(4):
        said = Ticket("a", "a", ActionKind.REFINE_PUT, TicketState.REJECTED, {"item_id": SHIRT})
        anvil.learn(replace(said, reason="OperationConflict"), 1)
    assert not anvil.spoiled and not anvil.over and not anvil.off_ms
    anvil.learn(replace(said, reason="ServerRefused"), 1)
    assert anvil.spoiled == {SHIRT}


async def test_with_the_weapon_in_the_bag_nobody_takes_us_for_unarmed() -> None:
    """The shield would come off for a spare sword, or a new one be bought."""
    bag = (worn(70, SWORD), replace(new_item(73, BLADE, 1), identified=True, damaged=False), new_item(80, ORIDECON, 5))
    town = await Town(smithy(*bag), profile=plan(gear={"enabled": True})).begin()
    await round_trip(town)
    assert on_us(town, SWORD).refine == refining.safe_limit(SWORD)
    assert [args["item_id"] for args in town.did(ActionKind.EQUIP)] == [SWORD]


# --- beyond the safe limit -------------------------------------------------------------------------


def planned(s: Situation) -> forge.Plan:
    return forge.plan(s, ores.in_the_bag(s), forge.to_spend(s))


@pytest.mark.parametrize("lies_in", ["bag", "storage"])
async def test_a_listed_weapon_is_refined_before_it_is_worn(lies_in: str) -> None:
    """As it is ours is better. It would go into the storage, and there it would stay."""
    listed = with_list(plan(gear={"enabled": True}), goal(SCIMITAR, refine=6, wear_at=6))
    other = replace(worn(71, SCIMITAR, 1), equipped=False, worn_in=0)
    bag = (worn(70, SWORD), new_item(80, EMVERETARCON, 9), *((other,) if lies_in == "bag" else ()))
    stored = () if lies_in == "bag" else (replace(other, index=3, refine=0, fingerprint="1113-0"), other)
    town = await Town(smithy(*bag, stored=stored), profile=listed).begin()
    await round_trip(town)
    await town.until(lambda: any(item.item_id == SCIMITAR and item.equipped for item in town.world.bag), 200)
    assert on_us(town, SCIMITAR).refine == 6
    assert [item.refine for item in town.world.bag + town.world.stored if item.item_id == SWORD] == [0]
    assert town.world.has(EMVERETARCON) == 0 and len(town.did(ActionKind.REFINE_DO)) == 5


def test_a_listed_weapon_that_has_to_go_beyond_the_safe_limit_needs_the_word_of_the_player() -> None:
    """As it is it is no use to us, so it may break; what we wear stays."""
    bag = (worn(70, SCIMITAR, 6), replace(worn(71, SWORD, 5), equipped=False, worn_in=0), new_item(80, ORIDECON, 9))
    goals = (goal(SWORD, refine=9, wear_at=7),)
    s = look(*bag, goals=goals)
    assert not planned(s).blows and any("才值得穿" in skipped.reason for skipped in s.skipped)
    (blow,) = planned(look(*bag, goals=goals, refine={"beyond_safe": "if_it_pays"})).blows
    assert (blow.item.item_id, blow.at) == (SWORD, 5)
    # A second one of it has to wait for its turn.
    more = replace(worn(72, SWORD), equipped=False, worn_in=0)
    (blow,) = planned(look(*bag, more, goals=goals, refine={"beyond_safe": "if_it_pays"})).blows
    assert blow.item.index == 71


@pytest.mark.parametrize(("ours", "blows"), [(0, 6), (5, 0)])
def test_a_listed_weapon_that_would_not_be_worn_even_then_is_left_alone(ours: int, blows: int) -> None:
    """A weapon that is half as good again stays in the hand, whatever the list says (behavior/outfit.py)."""
    other = replace(worn(71, SCIMITAR), equipped=False, worn_in=0)
    s = look(worn(70, SWORD, ours), other, goals=(goal(SCIMITAR, refine=6, wear_at=6),))
    assert len([blow for blow in planned(s).blows if blow.item.item_id == SCIMITAR]) == blows


def test_the_list_wants_what_we_wear_to_go_further() -> None:
    bag = (worn(71, SHIRT, 4), new_item(80, ELUNIUM, 30), new_item(81, BLESSING, 9))
    assert not planned(look(*bag, goals=(goal(SHIRT, refine=8),))).blows
    s = look(worn(71, SHIRT, 7), *bag[1:], goals=(goal(SHIRT, refine=8),), refine={"beyond_safe": "no_break"})
    assert [blow.at for blow in planned(s).blows] == [7]


def test_what_the_list_replaces_before_long_is_not_refined() -> None:
    shop = Shop(map=INDOORS, x=172, y=130, price=90_000, town="prontera", near=("prontera",))
    way = Way(kind="buy", zeny=90_000, shops=(shop,))
    assert len(planned(look(worn(70, SCIMITAR))).blows) == 6
    assert not planned(look(worn(70, SCIMITAR), goals=(goal(SWORD, 1, way),))).blows


def test_what_came_off_for_the_smith_is_still_refined() -> None:
    """The list wants another one that would not go on over ours; with nothing on it would."""
    shop = Shop(map=INDOORS, x=172, y=130, price=90_000, town="prontera", near=("prontera",))
    goals = (goal(SCIMITAR, 1, Way(kind="buy", zeny=90_000, shops=(shop,))),)
    ours, ore = worn(70, SWORD, 3), new_item(80, ORIDECON, 9)
    on, off = look(ours, ore, goals=goals), look(replace(ours, equipped=False, worn_in=0), ore, goals=goals)
    off.memory.town.anvil.off[ours.index] = (SWORD, 3, ())
    assert [blow.at for blow in planned(on).blows] == [blow.at for blow in planned(off).blows] == [3, 4]


def test_ore_that_something_on_the_list_is_made_of_is_not_struck() -> None:
    needs = Needs(parts=(Part(item=ELUNIUM, count=5),))
    goals = (goal(BOOTS, 1, Way(kind="craft", needs=needs)),)
    bag = (worn(71, SHIRT), new_item(80, ELUNIUM, 7))
    assert len(planned(look(*bag)).blows) == 4
    s = look(*bag, goals=goals)
    assert ores.to_use(s, ores.in_the_bag(s))[ELUNIUM] == 2
    # What lies in the storage is enough for it.
    s.memory.town.stored = {ELUNIUM: 5}
    assert ores.to_use(s, ores.in_the_bag(s))[ELUNIUM] == 7
    assert ores.to_use(s, Counter({ELUNIUM: 12}), {})[ELUNIUM] == 7


def test_nor_what_the_next_job_wants_as_well() -> None:
    """966 R3-01, with the quest of the alchemists, which asks for three rough Elunium. The list wants one of them, and
    only that one was kept from the dealer."""
    needs = Needs(parts=(Part(item=ELUNIUM_STONE, count=1),))
    listed = goal(BOOTS, 1, Way(kind="craft", needs=needs), jobs=frozenset({MERCHANT}))
    s = look(worn(71, SHIRT), new_item(80, ELUNIUM_STONE, 20), job=MERCHANT)
    career = Career(name="工匠", ids=frozenset({MERCHANT}), styles=(), goals=(listed,))
    lists, quests = GearGoals({career.name: career}), job_quests.read(PRESETS)
    s.context = replace(s.context, profile=replace(s.profile, gear_goals=lists, job_quests=quests))
    assert ores.to_use(s, ores.in_the_bag(s))[ELUNIUM_STONE] == 19 and len(planned(s).blows) == 4
    configured(s, job_change=[JobChange(to="鍊金術師")])
    assert claims.of(s).on(ELUNIUM_STONE) == (Claim(Who.LIST, 1), Claim(Who.JOB, 3))
    assert ores.to_use(s, ores.in_the_bag(s))[ELUNIUM_STONE] == 0


def test_for_tries_that_can_fail_all_that_helps_is_taken_along() -> None:
    stored = Counter({BLESSING: 5, EMVERETARCON: 30})
    s = look(worn(70, SCIMITAR, 7), refine={"weapon": 9, "beyond_safe": "no_break"})
    s.memory.town.stored = dict(stored)
    assert forge.from_storage(s) == {BLESSING: 5, EMVERETARCON: 20}


def test_without_the_blessing_only_what_breaks_nothing() -> None:
    """At +7 one of them makes it safe; the way there from +4 has none, and the ore of the game shop breaks nothing."""
    bare = {"armour": 9, "beyond_safe": "no_break"}
    at_seven = (worn(71, SHIRT, 7), new_item(80, ELUNIUM, 9))
    assert not planned(look(*at_seven, refine=bare)).blows
    (blow,) = planned(look(*at_seven, new_item(81, BLESSING, 1), refine=bare)).blows
    assert (blow.at, blow.choice.way.material, blow.choice.blessings) == (7, ELUNIUM, 1)
    assert not planned(look(*at_seven, new_item(81, BLESSING, 1), refine=bare | {"beyond_safe": "never"})).blows
    assert not planned(look(*at_seven, new_item(81, BLESSING, 1), refine=bare | {"armour": 7})).blows
    # Two of them for the next level.
    assert not planned(look(worn(71, SHIRT, 8), new_item(81, BLESSING, 1), refine=bare)).blows


@pytest.mark.parametrize(
    ("sold", "spare", "minutes", "cards", "dares"),
    [
        (1_000, False, 60.0, (), True),
        # Another one lies in the bag, or there is none to be had.
        (0, True, 60.0, (), True),
        (0, False, 60.0, (), False),
        # Nobody knows yet what the hunt brings.
        (1_000, False, 1.0, (), False),
        # With a card in it.
        (1_000, False, 60.0, (4003,), False),
    ],
)
def test_what_may_break_is_only_tried_when_it_pays(
    sold: int, spare: bool, minutes: float, cards: tuple[int, ...], dares: bool
) -> None:
    dared = {"armour": 6, "beyond_safe": "if_it_pays", "pays_back_hours": 100}
    bag = [worn(71, SHIRT, 4, cards=cards), new_item(80, ELUNIUM, 30)]
    bag += [replace(worn(72, SHIRT), equipped=False, worn_in=0)] if spare else []
    found = planned(look(*bag, refine=dared, sold=sold, minutes=minutes)).blows
    assert [blow.at for blow in found] == ([4] if dares else [])


@pytest.mark.parametrize(
    ("more", "listed", "dares"),
    [
        ({"grade": 1}, False, False),
        ({"grade": 1}, True, False),
        ({"options": 2}, False, False),
        # What we hunt for ourselves drops with them.
        ({"options": 2}, True, True),
        # A quest has signed it for us.
        ({"cards": (0x00FE, 0, 5, 1)}, False, True),
    ],
)
def test_what_has_not_its_like_is_never_at_stake(more: dict[str, Any], listed: bool, dares: bool) -> None:
    """966 R3-02: a plain one of the shop was taken for its like."""
    dared = {"armour": 6, "beyond_safe": "if_it_pays", "pays_back_hours": 100}
    goals = (goal(SHIRT, refine=6),) if listed else ()
    s = look(worn(71, SHIRT, 4, **more), new_item(80, ELUNIUM, 30), refine=dared, sold=1_000, goals=goals)
    assert bool(planned(s).blows) is dares


def test_but_up_to_the_safe_limit_it_is_refined() -> None:
    """Nothing can fail there."""
    s = look(worn(71, SHIRT, grade=1, cards=(4_142, 0, 0, 0)), new_item(80, ELUNIUM, 30))
    assert [blow.item.index for blow in planned(s).blows] == [71] * 4


@pytest.mark.parametrize("grade", [0, 1])
def test_nor_is_what_only_waits_in_the_bag(grade: int) -> None:
    """The list wants it at +7. As it is it is not worn, and so it was held to cost nothing."""
    waits = replace(worn(71, SWORD, 5, grade=grade), equipped=False, worn_in=0)
    bag = (worn(70, SCIMITAR, 6), waits, new_item(80, ORIDECON, 9))
    s = look(*bag, goals=(goal(SWORD, refine=9, wear_at=7),), refine={"beyond_safe": "if_it_pays"})
    assert len(planned(s).blows) == (0 if grade else 1)


async def _knows_the_hunt(town: Town) -> None:
    await town.controller.step()
    balance = town.controller._planner._memory.town.balance  # type: ignore[attr-defined]
    balance.minutes, balance.brought, balance.spent = 60.0, 600_000.0, 300_000.0


async def test_what_a_shop_sells_is_bought_again_when_it_breaks() -> None:
    care = {"weapon": 0, "armour": 6, "beyond_safe": "if_it_pays", "pays_back_hours": 1_000}
    profile = plan(care, gear={"enabled": True})
    set_up = smithy(worn(70, SCIMITAR, 6), worn(71, SHIRT, 4), new_item(80, ELUNIUM, 9), zeny=900_000)
    where, config = f"{INDOORS} 172 130", profile.settings.config
    shops = config.town_service.model_copy(update={"goods": {where: {SHIRT: 1_000}}, "gear_shops": [where]})
    config = config.model_copy(update={"town_service": shops})

    def change(world: TownWorld) -> None:
        set_up(world)
        world.prices |= {SHIRT: 1_000}
        world.npcs.append(Npc(590, "防具商人", INDOORS, (172, 130), shop=True, sells=frozenset({SHIRT})))

    profile = replace(profile, settings=profile.settings.model_copy(update={"config": config}))
    town = await Town(change, profile=profile).begin()
    town.world.smith.ends = ["broken"]
    await _knows_the_hunt(town)
    await round_trip(town)
    assert town.did(ActionKind.REFINE_DO)[0]["index"] == 71
    (shirt,) = [item for item in town.world.bag if item.item_id == SHIRT]
    assert shirt.index != 71 and not shirt.refine


@pytest.mark.parametrize("lies_in", ["bag", "storage", "for sale"])
async def test_the_spare_is_at_hand_when_ours_breaks(lies_in: str) -> None:
    """It would be put away or sold on the way, and then nothing would be tried. More than the one is not kept."""
    spares = tuple(replace(worn(i, SCIMITAR, 0), equipped=False, worn_in=0) for i in (72, 73))
    stored, bag = ((), spares) if lies_in != "storage" else (spares, ())
    care = {"weapon": 7, "beyond_safe": "if_it_pays", "pays_back_hours": 1_000}
    gear: dict[str, Any] = {"gear": {"enabled": True}} | ({"equipment": "sell"} if lies_in == "for sale" else {})
    profile = plan(care, **gear)
    town = await Town(smithy(worn(70, SCIMITAR, 6), *bag, stored=stored, zeny=900_000), profile=profile).begin()
    town.world.smith.ends = ["broken"]
    town.world.pays[SCIMITAR] = 100
    await _knows_the_hunt(town)
    await round_trip(town)
    tries = town.did(ActionKind.REFINE_DO)
    assert tries[0]["index"] == 70 and on_us(town, SCIMITAR).index != 70
    assert sum(item.item_id == SCIMITAR for item in town.world.bag) == 1


@pytest.mark.parametrize(("minutes", "level", "kept"), [(1.0, 6, 2), (60.0, 6, 2), (60.0, 3, 2), (1.0, 7, 0)])
def test_the_spare_waits_until_we_know_whether_it_pays(minutes: float, level: int, kept: int) -> None:
    """Seen live: on the first trip, two minutes after the start, the second sword was sold."""
    bag = (worn(70, SCIMITAR, level), replace(worn(72, SCIMITAR), equipped=False, worn_in=0))
    care = {"weapon": 7, "beyond_safe": "if_it_pays", "pays_back_hours": 1_000}
    assert forge.from_storage(look(*bag, minutes=minutes, refine=care)).get(SCIMITAR, 0) == kept


def configured(s: Situation, **changes: Any) -> None:
    config = s.profile.settings.config.model_copy(update=changes)
    settings = s.profile.settings.model_copy(update={"config": config})
    s.context = replace(s.context, profile=replace(s.profile, settings=settings))
    s.known.clear()


def test_a_weapon_that_is_soon_replaced_is_not_worth_it() -> None:
    """A Falchion of the shop is the cheaper point than the last refinements of a blade."""
    s = look(worn(70, SCIMITAR), refine={})
    assert len(planned(s).blows) == 6
    known = s.profile.settings.config.town_service.model_copy(
        update={"gear_shops": ["prt_in 172 130"], "goods": {"prt_in 172 130": {SWORD: 4_000}}}
    )
    configured(s, town_service=known)
    assert not planned(s).blows


@pytest.mark.parametrize("off", [False, True])
def test_with_one_thing_off_the_next_is_still_not_worth_it(off: bool) -> None:
    """966 R3-03: with the shirt in the bag nobody looked at the shops any more, and the blade was refined after all."""
    s = look(worn(70, SCIMITAR), worn(71, SHIRT), new_item(80, ELUNIUM, 9), shop={SWORD: 4_000})
    found = planned(take_off(s, SHIRT) if off else s).blows
    assert {blow.item.item_id for blow in found} == {SHIRT}


def test_what_came_off_is_not_put_off_for_a_better_one() -> None:
    """It was looked at while it was on, and the money that has gone meanwhile must not leave it half done."""
    s = look(worn(70, SCIMITAR), shop={SWORD: 4_000})
    assert not planned(s).blows and len(planned(take_off(s, SCIMITAR)).blows) == 6


async def test_only_the_one_that_stays_goes_to_the_smith() -> None:
    """The ore for the other one is still in the bag where the settings keep such things there."""
    bag = (worn(70, SCIMITAR), worn(71, SHIRT), new_item(80, ELUNIUM, 9), new_item(81, EMVERETARCON, 6))
    found = with_shop(plan(gear={"enabled": True, "zeny_pct": 1}, default_excess="keep"), {SWORD: 3_000})
    town = await Town(smithy(*bag), profile=found).begin()
    await round_trip(town)
    assert (on_us(town, SHIRT).refine, on_us(town, SCIMITAR).refine) == (4, 0)
    assert [args["item_id"] for args in town.did(ActionKind.UNEQUIP)] == [SHIRT]


def test_what_the_next_job_has_no_use_for_stays_as_it_is() -> None:
    s = look(worn(70, MACE), worn(71, SHIRT), new_item(80, ELUNIUM, 9), job=SWORDMAN)
    assert {blow.item.item_id for blow in planned(s).blows} == {MACE, SHIRT}
    configured(s, job_change=[JobChange(to="騎士")])
    assert {blow.item.item_id for blow in planned(s).blows} == {SHIRT}
    s = look(worn(70, MACE), job=SWORDMAN, goals=(goal(MACE, refine=4),))
    configured(s, job_change=[JobChange(to="騎士")])
    assert len(planned(s).blows) == 6
