"""HP potions chosen in town, and no sitting while there is a potion or the money for one."""

from __future__ import annotations

from dataclasses import replace
from pathlib import Path
from types import SimpleNamespace
from typing import Any, cast

import pytest
from town_fakes import Town

from ro_agent.behavior import boosts
from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.memory import Memory, Mend
from ro_agent.behavior.planner import RulePlanner
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import goods, potions, storing
from ro_agent.config import job_quests
from ro_agent.config.models import Boosts, JobChange, Supply
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, Epochs, Frame, Mode, RunState, SelfState, SkillState, SkillTarget
from ro_agent.rules.bag import FLY_WING
from ro_agent.rules.potions import Drinker
from ro_agent.sources.mock_town import (
    ARROW,
    FIELD,
    INDOORS,
    NAMES,
    RED_POTION,
    TOWN,
    WEIGHTS,
    WHITE_POTION,
    WING,
    Npc,
    TownWorld,
    demo_profile,
    new_item,
)

SHOP = f"{INDOORS} 126 76"
HERB, WHITE_SYRUP, CAT_NIP = 507, 11_623, 11_602
SITS = {"enabled": True, "hp_enter": "45%", "hp_exit": "85%", "only_when_needed": True}


def auto(potions: dict[str, Any] | None = None, **config: Any) -> LoadedProfile:
    drinks = [{"item": "白色藥水", "hp_below": "50%"}, {"item": "紅色藥水", "hp_below": "70%"}]
    town = {"goods": {SHOP: {RED_POTION: 10, WHITE_POTION: 1_200}}, **config.pop("town_service", {})}
    return demo_profile(
        {"potions": {"enabled": True, **(potions or {})}, "sell_whitelist": ["傑勒比結晶"]},
        town_service=town,
        recovery_items=drinks,
        **{"sit_auto": SITS, "mode": "active", **config},
    )


def bare(world: TownWorld, zeny: int, share: float = 1.0) -> None:
    for item in (WHITE_POTION, RED_POTION):
        if world.has(item):
            world._take(item, world.has(item))
    world.prices |= {RED_POTION: 10, WHITE_POTION: 1_200}
    world.me = replace(world.me, zeny=zeny, hp=int((world.me.max_hp or 0) * share))


async def test_an_empty_bag_is_filled_by_what_there_is_to_spend() -> None:
    town = await Town(lambda world: bare(world, 9_000), profile=auto()).begin()
    await town.until(lambda: bool(town.did(ActionKind.SHOP_BUY)))
    rows = [row for args in town.did(ActionKind.SHOP_BUY) for row in args["items"]]
    assert {row["item_id"] for row in rows} == {RED_POTION} and rows[0]["amount"] > 20
    await town.until(lambda: bool(town.sent(ActionKind.ATTACK)) and town.world.me.map == FIELD)
    assert town.state is RunState.RUNNING, town.why
    assert len(town.did(ActionKind.SHOP_BUY)) == 1, "the smaller purse asks for no other choice"


@pytest.mark.parametrize("saving", [False, True])
async def test_who_saves_up_for_the_next_job_drinks_cheap_ones(monkeypatch: pytest.MonkeyPatch, saving: bool) -> None:
    """A hunter with 1,284,000 Zeny bought potions for 16,500 on each trip, and sold for 7,000."""
    monkeypatch.setattr(progress, "saving", lambda s: saving)
    town = await Town(lambda world: bare(world, 1_284_000), profile=auto()).begin()
    await town.until(lambda: bool(town.did(ActionKind.SHOP_BUY)))
    rows = [row for args in town.did(ActionKind.SHOP_BUY) for row in args["items"]]
    assert {row["item_id"] for row in rows} == {RED_POTION if saving else WHITE_POTION}


async def test_before_a_long_fight_the_bag_is_filled_with_potions(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: 55 syrups for a trial of 310 seconds, with 142,000 Zeny and half a bag of room; dead after 248."""

    async def bought(long: bool) -> int:
        monkeypatch.setattr(potions, "_long_fight", lambda s: long)
        town = await Town(lambda world: bare(world, 1_000_000), profile=auto()).begin()
        await town.until(lambda: bool(town.did(ActionKind.SHOP_BUY)))
        await town.until(lambda: bool(town.sent(ActionKind.ATTACK)) and town.world.me.map == FIELD)
        return sum(row["amount"] for args in town.did(ActionKind.SHOP_BUY) for row in args["items"])

    assert await bought(True) > await bought(False)


def test_what_the_potions_for_a_trial_still_cost(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: a lord knight drank 22 times his HP in 248 seconds of 310, and died when nothing was left."""
    who = Drinker(max_hp=10_000, level=99)
    syrup = who.gets(WHITE_SYRUP)
    monkeypatch.setattr(potions, "drinker", lambda s: who)
    monkeypatch.setattr(potions, "in_cart", lambda s: {})
    monkeypatch.setattr(potions, "prices", lambda s: {RED_POTION: 10, WHITE_SYRUP: 1_500})
    have = {WHITE_SYRUP: 0}
    monkeypatch.setattr(potions, "bag", lambda s: have)
    nothing = cast(Situation, SimpleNamespace(memory=SimpleNamespace(quest=SimpleNamespace(wild=False))))
    empty = potions.price_for_a_trial(nothing)
    assert empty / 1_500 == pytest.approx(270_000 / syrup, abs=1)
    have[WHITE_SYRUP] = round(250_000 / syrup)
    assert potions.price_for_a_trial(nothing) == 0
    have[WHITE_SYRUP] = round(200_000 / syrup)
    assert 0 < potions.price_for_a_trial(nothing) < empty / 2


async def test_the_gear_for_a_trial_goes_before_dear_potions() -> None:
    """Seen live: a lord knight who saved for a sword drank up 57,000 of 58,000 Zeny as syrups."""
    town = await Town(lambda world: bare(world, 60_000), profile=auto()).begin()
    town.controller._planner._memory.town.trial_gear = 60_000  # type: ignore[attr-defined]
    await town.until(lambda: bool(town.did(ActionKind.SHOP_BUY)))
    rows = [row for args in town.did(ActionKind.SHOP_BUY) for row in args["items"]]
    assert {row["item_id"] for row in rows} == {RED_POTION}


async def test_the_share_for_the_next_job_is_not_drunk(monkeypatch: pytest.MonkeyPatch) -> None:
    """The level for it is still far away, but its money is not there for the dear ones."""
    monkeypatch.setattr(progress, "put_by", lambda s: 1_285_000)
    town = await Town(lambda world: bare(world, 600_000), profile=auto()).begin()
    await town.until(lambda: bool(town.did(ActionKind.SHOP_BUY)))
    rows = [row for args in town.did(ActionKind.SHOP_BUY) for row in args["items"]]
    assert {row["item_id"] for row in rows} == {RED_POTION}


@pytest.mark.parametrize("better", [False, True])
def test_herbs_that_heal_next_to_nothing_are_put_away(better: bool) -> None:
    """Seen live: 161 of them lay in the bag of a priest, for a rule of its script names them."""
    drinks = [{"item": HERB, "hp_below": "70%"}, {"item": "白色藥水", "hp_below": "50%"}]
    plan = demo_profile({"potions": {"enabled": True}}, recovery_items=drinks)

    def strong(world: TownWorld) -> None:
        bare(world, 0)
        world.me = replace(world.me, hp=7_000, max_hp=7_000)
        herbs = new_item(90, RED_POTION, 161)
        world.bag.append(replace(herbs, item_id=HERB, name="紅色藥草", fingerprint=f"{HERB}-0", unit_weight=30))
        if better:
            world.bag.append(new_item(91, WHITE_POTION, 10))

    town = Town(strong, profile=plan)
    s = Situation(PlanContext(town.world.frame(1), plan, (), Mode.ACTIVE), Memory(), (), None, True)
    assert any(one.spare for one in storing.verdicts(s) if one.item.item_id == HERB) is better


@pytest.mark.parametrize("saving", [False, True])
def test_who_saves_up_takes_more_loot_and_fewer_potions(monkeypatch: pytest.MonkeyPatch, saving: bool) -> None:
    monkeypatch.setattr(progress, "saving", lambda s: saving)
    plan = auto({"room_pct": [100, 10]})
    town = Town(profile=plan)
    memory = Memory()
    memory.town.pace.minutes, memory.town.pace.gained = 10.0, 10_000.0
    s = Situation(PlanContext(town.world.frame(1), plan, (), Mode.ACTIVE), memory, (), None, True)
    assert (potions._share(s, {}) < (s.me.max_weight or 0) * 0.1) is saving


@pytest.mark.parametrize("zeny", [9_000, 0])
async def test_low_hp_without_potions(zeny: int) -> None:
    """Off to buy some. Only who cannot pay sits down."""
    town = await Town(lambda world: bare(world, zeny, 0.35), profile=auto()).begin()
    await town.until(
        lambda: bool(town.sent(ActionKind.SET_SITTING) or town.did(ActionKind.SHOP_BUY)),
    )
    assert bool(town.did(ActionKind.SHOP_BUY)) == bool(zeny), town.why
    assert bool(town.sent(ActionKind.SET_SITTING)) == (not zeny), town.why


async def test_a_potion_goes_before_sitting() -> None:
    def low(world: TownWorld) -> None:
        world.me = replace(world.me, hp=int((world.me.max_hp or 0) * 0.40))

    town = await Town(low, profile=auto()).begin()
    await town.until(lambda: bool(town.sent(ActionKind.USE_ITEM) or town.sent(ActionKind.SET_SITTING)))
    assert town.sent(ActionKind.USE_ITEM) and not town.sent(ActionKind.SET_SITTING)


@pytest.mark.parametrize("zeny", [9_000, 0])
async def test_risen_with_nothing_shops_first(zeny: int) -> None:
    def fell(world: TownWorld) -> None:
        bare(world, zeny)
        world.enter(TOWN, (156, 180), expected=True)
        world.me = replace(world.me, hp=5)

    town = Town(fell, profile=auto(town_service={"save_map": TOWN}))
    planner = town.controller._planner
    assert isinstance(planner, RulePlanner)
    planner._memory.refit_since_ms, planner._memory.mend = 0, Mend()
    await town.begin()
    await town.until(lambda: town.world.me.map == FIELD or bool(town.sent(ActionKind.SET_SITTING)))
    assert bool(town.did(ActionKind.SHOP_BUY)) == bool(zeny), town.why
    assert bool(town.sent(ActionKind.SET_SITTING)) == (not zeny), town.why


async def test_no_way_to_a_shop_that_has_nothing_we_want() -> None:
    more = {"more_shops": [f"{INDOORS} 118 70"], "goods": {SHOP: {RED_POTION: 10}, f"{INDOORS} 118 70": {1750: 1}}}
    town = await Town(lambda world: bare(world, 9_000), profile=auto(town_service=more)).begin()
    await town.until(lambda: bool(town.did(ActionKind.SHOP_BUY)) and town.world.me.map == FIELD)
    assert town.state is RunState.RUNNING, town.why
    assert not any("118 70" in str(intent.args) for _, intent in town.tape.sent)


async def test_too_many_cheap_ones_go_into_the_storage() -> None:
    """Seen live: 120 red potions left no room for a single arrow."""

    def loaded(world: TownWorld) -> None:
        bare(world, 9_000)
        world.bag.append(new_item(90, RED_POTION, 400))
        world.enter(TOWN, (156, 180), expected=True)

    profile = auto()
    town = Town(loaded, profile=profile)
    planner = town.controller._planner
    assert isinstance(planner, RulePlanner)
    planner._memory.refit_since_ms = 0
    await town.begin()
    await town.until(lambda: town.world.me.map == FIELD)
    limits = profile.settings.items.potions
    assert limits.first_trip_pct < limits.weight_pct
    most = (town.world.me.max_weight or 0) * limits.first_trip_pct // 100
    assert town.world.has(RED_POTION) == most // WEIGHTS[RED_POTION], town.why


async def test_what_nobody_sells_does_not_keep_us_from_buying_potions() -> None:
    """Seen live: no silver arrows in town, so nothing at all was fetched for five minutes; the archer sat instead."""
    profile = demo_profile(
        {"potions": {"enabled": True}, "supplies": {"蝴蝶翅膀": {"min": 1, "buy_to": 2}}},
        town_service={"goods": {SHOP: {RED_POTION: 10}}},
        recovery_items=[{"item": "紅色藥水", "hp_below": "70%"}],
        sit_auto=SITS,
        mode="active",
        safety={"keep_going": True},
    )
    town = await Town(lambda world: bare(world, 9_000), profile=profile).begin()
    await town.until(lambda: bool(town.did(ActionKind.SHOP_BUY)) and bool(town.sent(ActionKind.ATTACK)))
    assert not town.world.has(WING), "nobody sells it"
    bare(town.world, 9_000, 0.35)
    await town.until(lambda: len(town.did(ActionKind.SHOP_BUY)) > 1 or bool(town.sent(ActionKind.SET_SITTING)))
    assert len(town.did(ActionKind.SHOP_BUY)) == 2 and not town.sent(ActionKind.SET_SITTING), town.why
    memory = town.controller._planner._memory  # type: ignore[attr-defined]
    assert memory.training.dry == 2, "gone at once: this map is too much for us"


async def test_who_drinks_beside_the_shop_does_not_buy_every_bottle_again() -> None:
    """At 36 % HP it drank one, bought one, drank one: 17 times the shop was opened, for 10 Zeny each."""
    town = await Town(lambda world: bare(world, 9_000, 0.36), profile=auto()).begin()
    await town.until(lambda: town.world.me.map != FIELD)
    await town.until(lambda: town.world.me.map == FIELD)
    assert len(town.did(ActionKind.SHOP_BUY)) <= 2, town.did(ActionKind.SHOP_BUY)


@pytest.mark.parametrize(("zeny", "wings"), [(2_104, 1), (4_900, 1), (60_000, 3)])
async def test_butterfly_wings_do_not_take_the_money_for_potions(zeny: int, wings: int) -> None:
    def purse(world: TownWorld) -> None:
        bare(world, zeny)
        if world.has(WING):
            world._take(WING, world.has(WING))
        world.prices |= {WING: 1_000, ARROW: 10}
        if world.has(ARROW):
            world._take(ARROW, world.has(ARROW))

    config = auto()
    items = config.settings.items.model_copy(
        update={"supplies": {"箭矢": Supply(buy_to=400), "蝴蝶翅膀": Supply(min=1, buy_to=3)}}
    )
    config = replace(config, settings=config.settings.model_copy(update={"items": items}))
    town = await Town(purse, profile=config).begin()
    await town.until(lambda: bool(town.did(ActionKind.SHOP_BUY)))
    rows = {row["item_id"]: row["amount"] for args in town.did(ActionKind.SHOP_BUY) for row in args["items"]}
    assert rows.get(WING) == wings and rows.get(RED_POTION, 0) >= (zeny > 2_104) * 20, rows


async def test_with_a_few_hundred_zeny_it_buys_potions_and_does_not_sit() -> None:
    """Risen with 854 Zeny and red potions at 10: it sat for minutes, since a quarter of that was not worth the way."""
    town = await Town(lambda world: bare(world, 854, 0.29), profile=auto(town_service={"min_zeny_reserve": 0})).begin()
    await town.until(lambda: bool(town.did(ActionKind.SHOP_BUY)))
    assert not town.sent(ActionKind.SET_SITTING)
    assert sum(row["amount"] for row in town.did(ActionKind.SHOP_BUY)[0]["items"]) > 20


async def test_what_is_drunk_beside_the_shop_is_bought_again_before_the_way_out() -> None:
    """It came home with 13 % HP, bought eight, drank them all on the way to the warper, and sat down in the field."""

    def hurt(world: TownWorld) -> None:
        bare(world, 3_400, 0.13)
        world.prices[RED_POTION] = 60

    town = await Town(hurt, profile=auto(town_service={"min_zeny_reserve": 0})).begin()
    await town.until(lambda: bool(town.did(ActionKind.SHOP_BUY)))
    await town.until(lambda: town.world.me.map == FIELD)
    hp, most = town.world.me.hp or 0, town.world.me.max_hp or 1
    assert hp >= 0.7 * most and town.world.has(RED_POTION) >= 10, (hp, town.world.has(RED_POTION))
    assert not town.sent(ActionKind.SET_SITTING) and len(town.did(ActionKind.SHOP_BUY)) <= 3


@pytest.mark.parametrize("left", [17, 24])
async def test_the_last_of_the_cheap_ones_are_not_fetched_again_on_the_way_to_the_syrups(
    monkeypatch: pytest.MonkeyPatch, left: int
) -> None:
    """Seen live: a windhawk at 25 % HP had two red potions left when it was reckoned what to take along. It drank them
    on the way to the next dealer, turned round for two more, drank those: 146 times, for four and a half minutes."""
    monkeypatch.setitem(WEIGHTS, WHITE_SYRUP, 140)
    monkeypatch.setitem(NAMES, WHITE_SYRUP, "白色糖漿")
    other = f"{INDOORS} 118 70"
    goods_ = {SHOP: {RED_POTION: 10, WING: 1_000}, other: {WHITE_SYRUP: 1_500}}

    def hurt(world: TownWorld) -> None:
        bare(world, 900_000)
        world.me = replace(world.me, max_hp=60_000, hp=15_000, base_level=150, max_weight=72_000)
        world._take(WING, world.has(WING))
        world.bag.append(new_item(91, RED_POTION, left))
        world.prices |= {WHITE_SYRUP: 1_500, WING: 1_000}
        next(npc for npc in world.npcs if npc.shop).sells = frozenset({RED_POTION, WING})
        world.npcs.append(Npc(591, "藥水商人", INDOORS, (118, 70), shop=True, sells=frozenset({WHITE_SYRUP})))

    config = auto(town_service={"more_shops": [other], "goods": goods_})
    items = config.settings.items.model_copy(update={"supplies": {"蝴蝶翅膀": Supply(min=1, buy_to=3)}})
    config = replace(config, settings=config.settings.model_copy(update={"items": items}))
    town = await Town(hurt, profile=config).begin()
    await town.until(lambda: town.world.me.map != FIELD)
    await town.until(lambda: town.world.me.map == FIELD, 1_500)
    assert town.world.has(WHITE_SYRUP) > 20 and len(town.did(ActionKind.SHOP_BUY)) <= 3


async def test_what_is_drunk_on_the_way_in_is_no_reason_to_turn_round() -> None:
    """Eleven times from the ice cave home for five potions, with 31 syrups in the bag."""

    def far_in(world: TownWorld) -> None:
        bare(world, 9_000)
        world.bag.append(new_item(90, WHITE_POTION, 30))

    drinks = [{"item": "紅色藥水", "hp_below": "70%"}, {"item": "白色藥水", "hp_below": "50%"}]
    profile = demo_profile({"supplies": {"紅色藥水": {"min": 1, "buy_to": 10}}}, recovery_items=drinks, mode="active")
    town = Town(far_in, profile=profile)
    planner = cast(RulePlanner, town.controller._planner)
    await town.begin()
    memory = planner._memory.town
    await town.until(lambda: town.world.me.map == FIELD and memory.trip is not None and memory.trip.now == "back")
    town.world._take(RED_POTION, town.world.has(RED_POTION) - 2)
    bought = len(town.did(ActionKind.SHOP_BUY))
    await town.until(lambda: memory.trip is None or town.world.me.map == TOWN)
    assert town.world.me.map == FIELD and len(town.did(ActionKind.SHOP_BUY)) == bought, town.last.reason


PRESETS = Path(__file__).parents[3] / "presets"
GREEN_SPEED, YELLOW_SPEED, RED_SPEED, SYRUP = 645, 656, 657, 11624


def boosted(
    zeny: int,
    *,
    level: int = 90,
    job: int = 7,
    magic: bool = False,
    skilled: bool = False,
    shelf: tuple[int, ...] = (),
    pct: int = 12,
    **more: Any,
) -> Situation:
    """In town, before a shop that has these."""
    prices = {GREEN_SPEED: 1_200, YELLOW_SPEED: 2_200, RED_SPEED: 4_500, SYRUP: 7_000}
    sold = {i: p for i, p in prices.items() if not shelf or i in shelf}
    profile = demo_profile(
        {"boosts": {"enabled": True, "zeny_pct": pct, **more}},
        town_service={"goods": {SHOP: sold}},
        combat={"basic_attack_fallback": not magic},
        attack_skills=[{"skill": 19}] if skilled else [],
    )
    me = SelfState(name="自己", job_id=job, base_level=level, zeny=zeny, statuses=())
    skills = (SkillState(19, 5, SkillTarget.ENEMY, sp_cost=20),) if skilled else ()
    frame = Frame(1, 0, Epochs(session=1, map=1, control=1), me, skills=skills)
    return Situation(PlanContext(frame, profile, (), Mode.ACTIVE), Memory(), [], None, True, ())


@pytest.mark.parametrize(
    ("asked", "expected"),
    [
        # Of what the money allows the best one that this job can drink at this level.
        ({"zeny": 100_000}, {RED_SPEED: 2}),
        ({"zeny": 40_000}, {RED_SPEED: 1}),
        ({"zeny": 20_000}, {YELLOW_SPEED: 1}),
        ({"zeny": 12_000}, {GREEN_SPEED: 1}),
        ({"zeny": 5_000}, {}),
        # What is left as it is. Seen live: 4,400 Zeny an hour for these, of the 17,000 that an archer of 55 earned.
        ({"zeny": 50_000, "pct": Boosts().zeny_pct}, {YELLOW_SPEED: 1}),
        ({"zeny": 30_000, "pct": Boosts().zeny_pct}, {GREEN_SPEED: 1}),
        ({"zeny": 20_000, "pct": Boosts().zeny_pct}, {}),
        ({"zeny": 100_000, "level": 84}, {YELLOW_SPEED: 2}),
        ({"zeny": 100_000, "level": 39}, {GREEN_SPEED: 2}),
        # A priest can drink the first kind only, a hunter the first two.
        ({"zeny": 100_000, "job": 8}, {GREEN_SPEED: 2}),
        ({"zeny": 100_000, "job": 11}, {YELLOW_SPEED: 2}),
        # Izlude has no red one.
        ({"zeny": 100_000, "shelf": (GREEN_SPEED, YELLOW_SPEED)}, {YELLOW_SPEED: 2}),
        ({"zeny": 200_000, "job": 9, "magic": True}, {SYRUP: 3}),
        ({"zeny": 200_000, "job": 9, "magic": True, "level": 59}, {}),
        # Who has skills but strikes by hand as well: a few, of what the speed has left over.
        ({"zeny": 200_000, "job": 11, "skilled": True}, {YELLOW_SPEED: 2, SYRUP: 2}),
        ({"zeny": 90_000, "job": 11, "skilled": True}, {YELLOW_SPEED: 2}),
        ({"zeny": 9_000_000, "job": 11, "skilled": True}, {YELLOW_SPEED: 2, SYRUP: Boosts().syrups_by_hand}),
        ({"zeny": 9_000_000, "job": 11, "skilled": True, "syrups_by_hand": 0}, {YELLOW_SPEED: 2}),
        ({"zeny": 9_000_000, "job": 11, "skilled": True, "level": 59}, {YELLOW_SPEED: 2}),
        ({"zeny": 9_000_000, "job": 11}, {YELLOW_SPEED: 2}),
    ],
)
def test_which_potions_for_the_fight_are_bought(asked: dict[str, Any], expected: dict[int, int]) -> None:
    s = boosted(**asked)
    assert {i: n for i, _, n in boosts.to_carry(s, goods.budget(s))} == expected


def test_no_more_potions_of_speed_are_carried_than_are_wanted() -> None:
    """Seen live: 39 came out of the storage to be sold, as too many, and a Ranger carried 390 kg of them about."""
    s = boosted(1_000, job=11)
    for amount in (1, 39):
        frame = replace(s.frame, bag=(replace(new_item(7, RED_POTION, amount), item_id=GREEN_SPEED),))
        s = Situation(PlanContext(frame, s.profile, (), Mode.ACTIVE), Memory(), [], None, True, ())
        assert {i: n for i, _, n in boosts.to_carry(s, 0)} == {GREEN_SPEED: min(amount, Boosts().carry)}


@pytest.mark.parametrize(("zeny", "job_level", "bought"), [(50_000, 50, 0), (60_000, 50, 1), (50_000, 49, 1)])
def test_money_for_a_quest_is_not_drunk(zeny: int, job_level: int, bought: int) -> None:
    """Seen live: an archer who needed 55,000 Zeny to become a bard went on buying potions of speed."""
    s = boosted(zeny, job=3, level=70)
    change = s.config.model_copy(update={"job_change": [JobChange(to="吟遊詩人", from_job="弓箭手")]})
    settings = s.profile.settings.model_copy(update={"config": change})
    profile = replace(s.profile, settings=settings, job_quests=job_quests.read(PRESETS))
    frame = replace(s.frame, self=replace(s.me, job_level=job_level), quests=())
    s = Situation(PlanContext(frame, profile, (), Mode.ACTIVE), Memory(), [], None, True, ())
    assert len(list(boosts.to_carry(s, 30_000))) == bought


def test_a_hunt_among_stronger_monsters_asks_for_strong_potions() -> None:
    """Seen live: a high wizard with 6,400 HP flew among the nagas with 60 red potions, one of 100 HP after the other,
    and died three times while his money went from 29,000 to 4,750."""
    world = TownWorld(1_000, 1)
    bare(world, 1_000_000)
    world.me = replace(world.me, base_level=99, max_hp=6_400, hp=6_400, weight=0, max_weight=25_000)
    config = auto(town_service={"goods": {SHOP: {RED_POTION: 10, WHITE_SYRUP: 1_500}}})
    s = Situation(PlanContext(world.frame(1), config, (), Mode.ACTIVE), Memory(), (), None, True)
    calm = potions.pick(s, room=30_000, zeny=1_000_000)
    s.memory.quest.wild = True
    wild = potions.pick(s, room=30_000, zeny=1_000_000)
    who = potions.drinker(s)
    assert who is not None and wild.get(WHITE_SYRUP, 0) * who.gets(WHITE_SYRUP) >= 10 * who.max_hp
    assert calm.get(WHITE_SYRUP, 0) < wild[WHITE_SYRUP] and RED_POTION not in wild
    # The whole of it before the way there; whoever is there already goes on.
    asked = potions.price_for_the_wild(s)
    assert asked > 0.9 * 1_500 * potions.WILD * who.max_hp / who.gets(WHITE_SYRUP)


def test_leaves_and_red_potions_do_not_count_for_that_hunt() -> None:
    """Seen live: the same high wizard came back with 404 leaves of 38 HP each, they passed for half of what the hunt
    takes, and it set out with nine syrups and died within a minute."""
    world = TownWorld(1_000, 1)
    bare(world, 1_000_000)
    world.me = replace(world.me, base_level=99, max_hp=6_400, hp=6_400, weight=0, max_weight=25_000)
    config = auto(town_service={"goods": {SHOP: {RED_POTION: 10, WHITE_SYRUP: 1_500}}})

    def with_leaves(amount: int) -> Situation:
        leaves = replace(new_item(70, RED_POTION, amount), item_id=CAT_NIP, name="貓薄荷果實", unit_weight=1)
        world.bag = [leaves, new_item(71, RED_POTION, amount)] if amount else []
        s = Situation(PlanContext(world.frame(1), config, (), Mode.ACTIVE), Memory(), (), None, True)
        s.memory.quest.wild = True
        return s

    full, bare_one = with_leaves(400), with_leaves(0)
    assert potions.price_for_the_wild(full) == potions.price_for_the_wild(bare_one) > 0
    of = [potions.pick(s, room=30_000, zeny=1_000_000) for s in (full, bare_one)]
    assert of[0] == of[1] and of[0].keys() == {WHITE_SYRUP}
    # While we earn the money for it they do.
    full.memory.quest.earning = 40_000
    assert potions.pick(full, room=30_000, zeny=1_000_000).get(WHITE_SYRUP, 0) < of[0][WHITE_SYRUP]


def test_that_hunt_takes_wings_and_keeps_them_while_the_money_is_earned() -> None:
    """Seen live: 61 wings in six minutes, and the wizard who went there with six walked into the first crowd."""
    world = TownWorld(1_000, 1)
    world.bag = [replace(new_item(70, RED_POTION, 26), item_id=FLY_WING, name="蒼蠅翅膀")]
    profile = demo_profile({"supplies": {FLY_WING: {"buy_to": 10}}}, mode="active")
    s = Situation(PlanContext(world.frame(1), profile, (), Mode.ACTIVE), Memory(), (), None, True)

    def of_wings() -> Supply:
        return next(supply for item_id, _, supply in goods.written(s) if item_id == FLY_WING)

    as_set, wild = of_wings(), s.config.job_quests.wild_wings
    s.memory.quest.wild = True
    assert as_set.buy_to < of_wings().buy_to == of_wings().keep == wild and of_wings().min > 0
    s.memory.quest.earning = 40_000
    assert (of_wings().buy_to, of_wings().keep) == (as_set.buy_to, wild)
