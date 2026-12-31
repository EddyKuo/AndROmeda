"""What is picked up and heals is eaten where it is found, unless a shop pays more than it is worth (265 §5.23)."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

import pytest
from test_carry import SHOP, SYRUP, me, on_ground, profile, stack
from town_fakes import Town

from ro_agent.behavior import loot, recovery
from ro_agent.behavior.cart import _is_loot
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import food, goods, potions, storing
from ro_agent.behavior.town.balance import Balance
from ro_agent.behavior.town.pace import Pace
from ro_agent.behavior.town.state import Trip
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import (
    ActionKind,
    BagItem,
    Epochs,
    Frame,
    Intent,
    Mode,
    PetState,
    SelfState,
    SkillState,
    SkillTarget,
    SourceRef,
)
from ro_agent.sources.mock_town import WEIGHTS, WHITE_POTION, TownWorld, demo_profile, new_item

RED, APPLE, MEAT, HONEY, JELLY, STRAWBERRY, BLUE_HERB, CHEESE = 501, 512, 517, 518, 526, 578, 510, 548
GRAPE, GRAPE_JUICE, ORANGE, BLUE_SYRUP = 514, 533, 582, 11_624
CANDY, STEAK, RED_HERB = 530, 11706, 507
DRINKS = [{"item": SYRUP, "hp_below": "50%"}, {"item": RED, "hp_below": "70%"}]
EATS = {"enabled": True, "eat_found": True}
BOLT = {"attack_skills": [{"skill": 19}], "combat": {"basic_attack_fallback": False}}


def eats(items: dict[str, Any] | None = None, **config: Any) -> LoadedProfile:
    return profile({"potions": EATS, "equipment": "sell", **(items or {})}, **{"recovery_items": DRINKS, **config})


def own(hp: int, max_hp: int = 1_000, **more: Any) -> SelfState:
    values: dict[str, Any] = {"base_level": 40, "sp": 100, "max_sp": 100, **more}
    return me(hp=hp, max_hp=max_hp, **values)


def snack(item_id: int, amount: int = 10) -> BagItem:
    """As the game tells of it."""
    plain: dict[str, Any] = {"refine": 0, "cards": (), "options": 0}
    return stack(item_id, amount, food.FOODS[item_id].weight, category="healing", **plain)


def look(
    self: SelfState, *bag: BagItem, settings: LoadedProfile | None = None, memory: Memory | None = None, **more: Any
) -> Situation:
    on_us = more.pop("on_us", frozenset())
    frame = Frame(index=1, now_ms=60_000, self=self, epochs=Epochs(1, 1, 1), observed_ms=60_000, bag=bag, **more)
    context = PlanContext(frame, settings or eats(), (), Mode.ACTIVE, 0, {})
    return Situation(context, memory or Memory(), (), None, not on_us, on_us)


def used(s: Situation) -> int | None:
    out = recovery.use_recovery_item(s)
    assert out is None or (isinstance(out, Intent) and out.kind is ActionKind.USE_ITEM), out
    return None if out is None else int(str(out.args["item_id"]))


def test_a_line_of_the_player_goes_before_what_was_found() -> None:
    """And that before what comes with the program."""
    bag, hurt = (snack(APPLE), stack(RED, 5)), own(500)
    line = {"item": RED, "hp_below": "70%"}
    assert used(look(hurt, *bag, settings=eats(recovery_items=[line]))) == APPLE
    assert used(look(hurt, *bag, settings=eats(recovery_items=[{**line, "mine": True}]))) == RED
    assert used(look(own(800), *bag, settings=eats(recovery_items=[{**line, "mine": True}]))) == APPLE


def test_a_drink_before_a_long_talk_says_how_far_it_is_to_go() -> None:
    """Seen live before the king of the Royal Guards: 80% < 50%."""
    s = look(own(800), stack(SYRUP, 5), settings=profile({}, recovery_items=DRINKS))
    out = recovery.fill_up(s, 90, 0)
    assert isinstance(out, Intent) and out.args["item_id"] == SYRUP and "80% < 90%" in out.reason
    assert recovery.fill_up(s, 80, 0) is None


# --- when ------------------------------------------------------------------------------------------


def test_what_was_found_is_eaten_before_what_was_bought() -> None:
    red = stack(RED, 50, 70)
    assert used(look(own(600), red, snack(APPLE))) == APPLE
    assert used(look(own(600), red, snack(APPLE), settings=profile({"potions": {"enabled": True}}))) != APPLE, "off"
    assert used(look(own(860), red, snack(APPLE))) == APPLE, "early, at a share where no potion is drunk yet"
    assert used(look(own(930), red, snack(APPLE))) is None, "a scratch"


def test_it_is_not_wasted() -> None:
    assert used(look(own(870), snack(MEAT))) == MEAT, "85 HP into a gap of 130"
    assert used(look(own(870), snack(STEAK))) is None, "850 HP into the same gap"
    assert used(look(own(400), snack(STEAK))) == STEAK


def test_the_heavy_one_goes_first_and_the_next_one_after_a_moment() -> None:
    memory = Memory()
    assert used(look(own(600), snack(CANDY), snack(MEAT), memory=memory)) == MEAT, "it frees the most weight"
    memory.last_used[f"item:{MEAT}"] = 59_800
    s = look(own(600), snack(CANDY), snack(MEAT), stack(RED, 9, 70), memory=memory)
    assert used(s) is None and s.hp_item_soon, "no potion in between two bites"
    memory.last_used[f"item:{MEAT}"] = 59_000
    assert used(look(own(600), snack(CANDY), snack(MEAT), memory=memory)) == MEAT


def test_when_hp_fall_faster_the_strong_ones_are_drunk() -> None:
    memory, bag = Memory(), (stack(SYRUP, 20, 140), snack(APPLE))
    memory.hits = [(59_000, 300), (58_000, 300)]
    mob = frozenset({"m:1"})
    assert used(look(own(480, base_level=95), *bag, memory=memory, on_us=mob)) == SYRUP
    assert used(look(own(700, base_level=95), *bag, memory=memory, on_us=mob)) is None, "19 HP against 120 a second"
    assert used(look(own(700, base_level=95), *bag, on_us=mob)) == APPLE, "a weak one"
    assert used(look(own(400, base_level=95), *bag, on_us=mob)) == SYRUP, "little HP left, and somebody at us"
    assert used(look(own(400, base_level=95), snack(APPLE), memory=memory, on_us=mob)) == APPLE, "nothing else is there"


def test_in_need_the_dear_one_is_eaten_too() -> None:
    mob = frozenset({"m:1"})
    assert used(look(own(400), snack(JELLY), on_us=mob)) == JELLY
    assert used(look(own(400), snack(JELLY))) is None, "nobody is at us: it sits down, and sells it"
    assert used(look(own(400), snack(JELLY), stack(RED, 5, 70), on_us=mob)) == RED
    never = eats({"potions": {**EATS, "never_eat": [JELLY]}})
    assert used(look(own(400), snack(JELLY), settings=never, on_us=mob)) is None


def test_with_food_at_hand_nobody_sits_down_for_hp() -> None:
    sits = eats(sit_auto={"enabled": True, "hp_enter": "45%", "only_when_needed": True}, town_service={"goods": {}})
    assert not recovery.sits_for_hp(look(own(400, zeny=0), snack(APPLE), settings=sits))
    assert recovery.sits_for_hp(look(own(400, zeny=0), settings=sits))


def test_on_the_way_to_town_it_is_eaten_until_hp_are_full() -> None:
    memory = Memory()
    memory.town.trip = Trip("weight", "負重", 0)
    assert used(look(own(960), snack(APPLE), memory=memory)) == APPLE
    assert used(look(own(960), snack(APPLE))) is None
    assert used(look(own(990), snack(APPLE), memory=memory)) is None, "it would be wasted"


def test_a_state_is_cured_before_the_next_bite() -> None:
    cure = eats(recovery_items=[*DRINKS, {"item": 506, "when_status_active": [883]}])
    s = look(own(600, statuses=(883,)), snack(APPLE), stack(506, 3, 70), settings=cure)
    assert used(s) == 506


# --- what ------------------------------------------------------------------------------------------


@pytest.mark.parametrize(
    ("item", "level", "max_hp", "ours"),
    [
        (APPLE, 20, 700, True),
        (APPLE, 90, 8_000, False),  # nineteen HP
        (MEAT, 60, 5_000, True),
        (MEAT, 99, 12_000, False),
        (HONEY, 20, 700, False),  # 250 Zeny: 25 red potions
        (JELLY, 95, 8_000, False),  # 3,500 Zeny
        (CANDY, 95, 8_000, True),
        (BLUE_HERB, 40, 1_000, False),  # it hits by hand and has no skill
    ],
)
def test_worth_and_strength_decide_what_is_food(item: int, level: int, max_hp: int, ours: bool) -> None:
    s = look(own(max_hp, max_hp, base_level=level), snack(item))
    assert food.is_ours(s, item) is ours
    assert bool(food.to_keep(s)) is ours
    # The rest is loot, and goes to the shop instead of lying in the storage for good.
    assert [m.item.item_id for m in goods.to_sell(s)] == ([] if ours else [item])


def test_nothing_is_too_dear_to_be_eaten_where_nothing_is_sold() -> None:
    away = eats(town_service={"enabled": False})
    assert food.is_ours(look(own(700), snack(HONEY), settings=away), HONEY)


def test_sp_food_is_for_those_whose_sp_limit_them() -> None:
    mage = eats(**BOLT)
    bolt = SkillState(19, 5, SkillTarget.ENEMY, sp_cost=20)

    def bite(sp: int, item: int, settings: LoadedProfile) -> int | None:
        return used(look(own(1_000, sp=sp, max_sp=300), snack(item), settings=settings, skills=(bolt,)))

    assert bite(120, STRAWBERRY, mage) == STRAWBERRY
    assert bite(250, STRAWBERRY, mage) is None, "enough SP"
    assert bite(120, CHEESE, mage) is None, "1,400 Zeny for 12 SP"
    fighter = eats(attack_skills=[{"skill": 19}])
    assert bite(60, BLUE_HERB, fighter) == BLUE_HERB and bite(150, BLUE_HERB, fighter) is None
    assert bite(60, CHEESE, fighter) is None
    assert bite(60, BLUE_HERB, eats()) is None, "no skill that costs SP"


@pytest.mark.parametrize("item", [STRAWBERRY, GRAPE, GRAPE_JUICE, ORANGE, HONEY])
def test_who_strikes_by_hand_eats_what_is_cheap_for_sp_too(item: int) -> None:
    """The player saw a hunter sell its strawberries for 100 Zeny each and go on without SP."""
    bolt = SkillState(19, 5, SkillTarget.ENEMY, sp_cost=20)

    def bite(zeny: int = 300_000, sp: int = 60, **potions: Any) -> int | None:
        plan = eats({"potions": {**EATS, **potions}, "sell_others_below_zeny": 30_000}, attack_skills=[{"skill": 19}])
        return used(look(own(1_000, sp=sp, max_sp=300, zeny=zeny), snack(item), settings=plan, skills=(bolt,)))

    assert bite() == item and bite(sp=150) is None
    assert bite(zeny=29_000) is None, "with so little money it is sold"
    assert bite(sp_zeny=[10, 2]) is None and bite(sp_zeny=[10, 0]) is None, "as the player wants it"


def test_a_syrup_for_sp_is_opened_in_a_fight_by_who_can_strike_on_by_hand() -> None:
    """One is 7,000 Zeny: not for the way to town. A mage has to have SP before the next monster comes."""
    bolt = SkillState(19, 5, SkillTarget.ENEMY, sp_cost=20)
    line = {"recovery_items": [{"item": BLUE_SYRUP, "sp_below": "20%"}]}

    def drunk(source: str, *on_us: str, **config: Any) -> int | None:
        plan = replace(eats(**line, **config), sources={"config.recovery_items.0": SourceRef(source, 3)})
        us = {"on_us": frozenset(on_us)} if on_us else {}
        return used(look(own(1_000, sp=30, max_sp=300), stack(BLUE_SYRUP, 5), settings=plan, skills=(bolt,), **us))

    shipped, fighter = "presets/control/config.yaml", {"attack_skills": [{"skill": 19}]}
    assert drunk(shipped, **fighter) is None and drunk(shipped, "m:1", **fighter) == BLUE_SYRUP
    assert drunk("設定.yaml", **fighter) == BLUE_SYRUP, "as the player has written it"
    assert drunk(shipped, **BOLT) == BLUE_SYRUP


def test_what_is_only_worth_its_sp_is_not_eaten_for_hp() -> None:
    """Honey for 250 Zeny heals 85 HP: with all SP there a potion for 10 does that."""
    bolt = SkillState(19, 5, SkillTarget.ENEMY, sp_cost=20)
    fighter = eats(attack_skills=[{"skill": 19}])

    def bite(sp: int, *bag: BagItem) -> int | None:
        return used(look(own(600, sp=sp, max_sp=300), *bag, settings=fighter, skills=(bolt,)))

    assert bite(300, snack(HONEY), stack(RED, 5)) == RED
    assert bite(300, snack(HONEY), snack(APPLE)) == APPLE
    assert bite(60, snack(HONEY), stack(RED, 5)) == HONEY, "good for both"


def test_the_word_of_the_player_goes_first() -> None:
    def ours(items: dict[str, Any], source: str = "設定.yaml") -> bool:
        plan = eats(items)
        paths = ("items.sell_whitelist.0", "items.supplies.512", "items.pickup.skip_items.0")
        plan = replace(plan, sources={path: SourceRef(source, 3) for path in paths})
        return food.is_ours(look(own(600), snack(APPLE), settings=plan), APPLE)

    assert ours({})
    assert not ours({"sell_whitelist": [APPLE]})
    assert ours({"sell_whitelist": [APPLE]}, "presets/maps.json"), "that list only says what the map drops"
    assert not ours({"supplies": {APPLE: {"keep": 0, "excess": "store"}}})
    assert not ours({"pickup": {"skip_items": [APPLE]}})
    assert not ours({"potions": {**EATS, "never_eat": [APPLE]}})
    named = eats(recovery_items=[{"item": APPLE, "hp_below": "30%"}])
    assert used(look(own(600), snack(APPLE), settings=named)) is None, "a rule of its own says when"


def test_what_is_never_eaten_is_not_sold_for_that() -> None:
    plan = eats({"potions": {**EATS, "never_eat": [HONEY]}})
    s = look(own(700), snack(HONEY), settings=plan)
    assert not goods.to_sell(s) and [m.item.item_id for m in storing.to_store(s)] == [HONEY]


def test_what_the_pet_eats_is_neither_eaten_nor_sold() -> None:
    pet = PetState(food_item_id=531)
    assert not food.is_ours(look(own(600), snack(531), pet=pet), 531) and food.is_ours(look(own(600), snack(531)), 531)
    assert not goods.to_sell(look(own(600, 8_000), snack(531), pet=pet))


# --- how much ----------------------------------------------------------------------------------------


def test_more_than_can_be_eaten_is_sold() -> None:
    few, many = look(own(1_000), snack(MEAT, 10)), look(own(1_000), snack(MEAT, 300))
    assert food.to_keep(few) == {MEAT: 10} and not goods.to_sell(few)
    kept = food.to_keep(many)[MEAT]
    assert 10 < kept and kept * 150 <= 0.1 * 30_000
    assert [(m.item.item_id, m.amount) for m in goods.to_sell(many)] == [(MEAT, 300 - kept)]


def test_the_light_one_is_kept_before_the_heavy_one() -> None:
    kept = food.to_keep(look(own(1_000), snack(MEAT, 300), snack(CANDY, 60)))
    assert kept[CANDY] == 60 and kept.get(MEAT, 0) < 20


def test_food_counts_for_half_of_what_is_carried_at_the_most() -> None:
    settings = eats()
    who = potions.drinker(look(own(3_000, 3_000, base_level=80), settings=settings))
    assert who is not None

    def bought(*bag: BagItem) -> float:
        s = look(own(3_000, 3_000, base_level=80), *bag, settings=settings)
        return who.holds(potions.pick(s, room=20_000, zeny=3_000_000))

    without, some, lots = bought(), bought(snack(CANDY, 60)), bought(snack(CANDY, 600))
    assert some == pytest.approx(without - 60 * 125, abs=who.gets(SYRUP) + 1)
    assert without * 0.45 < lots < some


def test_with_food_nobody_goes_home_for_potions_so_soon() -> None:
    few = stack(RED, 20, 70)
    assert potions.short(look(own(1_000), few), 300_000)
    assert not potions.short(look(own(1_000), few, snack(CANDY, 10)), 300_000)
    assert potions.short(look(own(1_000), snack(CANDY, 60)), 300_000), "but it is no potion"


def test_food_is_picked_up_also_when_the_bag_is_rather_full() -> None:
    heavy = own(1_000, weight=17_000)
    on_floor = on_ground(MEAT, 150, category="healing")

    def takes(*bag: BagItem, settings: LoadedProfile | None = None) -> bool:
        return loot._wanted(look(heavy, *bag, settings=settings), on_floor)

    assert takes()
    assert not takes(settings=profile({"equipment": "sell"})), "25 Zeny for a weight of 15"
    assert not takes(snack(MEAT, 25)), "enough of it"


def test_food_stays_out_of_the_cart() -> None:
    s = look(own(1_000), snack(APPLE), snack(HONEY))
    s.context = replace(s.context, counters={f"collected:{item}": 5 for item in (APPLE, HONEY)})
    assert [_is_loot(s, item, []) for item in s.frame.bag] == [False, True]


async def test_who_has_no_wing_home_sells_it_for_one() -> None:
    def poor(world: TownWorld) -> None:
        world.me = replace(world.me, zeny=10)

    town = await Town(poor).begin()
    s = look(own(1_000, zeny=10), snack(MEAT, 10), settings=_wants_a_wing())
    assert town and goods.no_wing_home(s) and [m.item.item_id for m in goods.to_sell(s)] == [MEAT]


def _wants_a_wing() -> LoadedProfile:
    items = {"potions": EATS, "equipment": "sell", "supplies": {602: {"buy_to": 1, "keep": 1}}}
    return demo_profile(items, recovery_items=DRINKS, town_service={"goods": {SHOP: {RED: 10, 602: 1_000}}})


# --- the books ---------------------------------------------------------------------------------------


def test_what_was_eaten_was_neither_paid_for_nor_carried_home() -> None:
    pace, balance = Pace(), Balance()
    for minute, apples in enumerate((0, 100, 40)):
        bag = (snack(APPLE, apples), stack(WHITE_POTION, 5, 150)) if apples else (stack(WHITE_POTION, 5, 150),)
        frame = Frame(index=1, now_ms=(minute + 1) * 60_000, self=me(), epochs=Epochs(1, 1, 1), bag=bag)
        pace.see(frame, hunting=True)
        balance.see(frame)
    assert pace.gained == pytest.approx(40 * 20, rel=0.15)
    assert balance.spent == 0 and balance.brought > 0


async def test_a_whole_trip_with_food_in_the_bag(monkeypatch: pytest.MonkeyPatch) -> None:
    """Into town with half the HP, meat and honey: the meat is eaten, the honey sold, and no meat is stored."""
    items = {"potions": EATS, "sell_whitelist": ["傑勒比結晶"], "equipment": "sell"}
    plan = demo_profile(
        items, recovery_items=[{"item": "白色藥水", "hp_below": "45%"}], town_service={"goods": {SHOP: {RED: 10}}}
    )

    def hungry(world: TownWorld) -> None:
        world.me = replace(world.me, hp=600, max_hp=1_200)
        for index, (item, amount) in enumerate(((MEAT, 5), (HONEY, 4)), 90):
            row = food.FOODS[item]
            world.pays[item] = row.pays
            monkeypatch.setitem(WEIGHTS, item, row.weight)
            plain = new_item(index, WHITE_POTION, amount)
            more = {"item_id": item, "name": row.name, "fingerprint": f"{item}-0", "unit_weight": row.weight}
            world.bag.append(replace(plain, **more))

    town = await Town(hungry, profile=plan).begin()

    def left(item: int) -> int:
        return sum(b.amount for b in town.world.bag if b.item_id == item)

    await town.until(lambda: not left(HONEY))
    eaten = [intent.args["item_id"] for intent in town.sent(ActionKind.USE_ITEM)]
    assert MEAT in eaten and HONEY not in eaten
    sold = {row["item_id"] for args in town.did(ActionKind.SHOP_SELL) for row in args["items"]}
    assert HONEY in sold and MEAT not in sold
    stored = {args.get("item_id") for args in town.did(ActionKind.STORAGE_PUT)}
    assert not stored & {MEAT, HONEY}
