"""How much is carried, what is left lying, and when it is time for town (265 §5.20)."""

from __future__ import annotations

import random
from dataclasses import dataclass, replace
from typing import Any

import pytest
from town_fakes import Town

from ro_agent.behavior import combat, loot, recovery
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import buying, departure, goods, potions, pushcart, storing, why_go
from ro_agent.behavior.town.pace import Pace
from ro_agent.behavior.town.state import Trip
from ro_agent.config.models import Supply
from ro_agent.config.profile import LoadedProfile, Resolved
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import (
    ActionKind,
    BagItem,
    Epochs,
    Frame,
    GroundItem,
    Mode,
    RunState,
    SelfState,
    ShopRow,
    SkillState,
    SkillTarget,
    SourceRef,
)
from ro_agent.rules.potions import KINDS, Drinker, choose
from ro_agent.rules.worth_table import PAYS, RARE
from ro_agent.sources.mock_town import (
    ARROW,
    FIELD,
    INDOORS,
    JELLOPY,
    WHITE_POTION,
    WING,
    TownWorld,
    demo_profile,
    new_item,
)

SHOP = f"{INDOORS} 126 76"
SYRUP, CATNIP, FLY_WING = 11623, 11602, 601
MINUTE = 60_000


def profile(items: dict[str, Any] | None = None, **config: Any) -> LoadedProfile:
    prices = {501: 10, SYRUP: 1_500, CATNIP: 15}
    base = {"potions": {"enabled": True}, "sell_whitelist": ["傑勒比結晶"], "pickup": {"by_worth": True}}
    town = {"goods": {SHOP: prices}, "min_zeny_reserve": 0, **config.pop("town_service", {})}
    return demo_profile({**base, **(items or {})}, town_service=town, mode="active", **config)


def me(**more: Any) -> SelfState:
    values: dict[str, Any] = {
        "hp": 6_000,
        "max_hp": 6_000,
        "base_level": 95,
        "weight": 6_000,
        "max_weight": 30_000,
        "zeny": 300_000,
        "map": FIELD,
        "cell": (100, 100),
        "alive": True,
        **more,
    }
    return SelfState(**values)


def stack(item_id: int, amount: int, weight: int = 10, **more: Any) -> BagItem:
    return BagItem(item_id, item_id, amount, f"{item_id}-0", unit_weight=weight, identified=True, **more)


def situation(
    settings: LoadedProfile | None = None, own: SelfState | None = None, memory: Memory | None = None, **more: Any
) -> Situation:
    frame = Frame(index=1, now_ms=1_000, self=own or me(), epochs=Epochs(1, 1, 1), observed_ms=1_000, **more)
    context = PlanContext(frame, settings or profile(), (), Mode.ACTIVE, 0, {})
    return Situation(context, memory or Memory(), (), None, True)


def measured(minutes: float, loot_a_minute: float = 0.0, **used: float) -> Memory:
    memory = Memory()
    each = {int(name[1:]): amount * minutes for name, amount in used.items()}
    memory.town.pace = Pace(minutes, loot_a_minute * minutes, each)
    return memory


def on_ground(item_id: int, weight: int, amount: int = 1, **more: Any) -> GroundItem:
    return GroundItem("d:1", item_id, (101, 100), ours=True, unit_weight=weight, amount=amount, **more)


# --- what a minute takes and brings --------------------------------------------------------------


def test_the_pace_counts_what_is_drunk_and_found_and_not_what_is_bought() -> None:
    seen = Pace()

    def look(minute: float, bag: tuple[BagItem, ...], *, hunting: bool = True, cart: Any = None) -> None:
        now = round(minute * MINUTE)
        seen.see(Frame(index=1, now_ms=now, self=me(), epochs=Epochs(1, 1, 1), bag=bag, cart=cart), hunting=hunting)

    look(0, (stack(SYRUP, 50, 140),))
    look(1, (stack(SYRUP, 40, 140),))
    assert not seen.known and seen.healing({SYRUP: 1.0}) is None, "one minute says little"
    look(4, (stack(SYRUP, 20, 140), stack(JELLOPY, 40)))
    assert seen.of([SYRUP]) == pytest.approx(30 / 4, rel=0.1) and seen.loot() == pytest.approx(400 / 4, rel=0.1)
    before = dict(seen.used), seen.gained
    look(5, (stack(JELLOPY, 40),), hunting=False)
    look(6, (stack(SYRUP, 90, 140),), hunting=False)
    look(7, (stack(SYRUP, 90, 140),))
    assert (seen.used, seen.gained) == before, "a trip is neither found nor drunk"
    look(8, (stack(SYRUP, 10, 140),), cart=(stack(SYRUP, 80, 140),))
    assert seen.of([SYRUP]) < 30 / 4, "into the cart is not drunk"


def test_the_last_bad_minutes_count_more_than_the_quiet_ones_before() -> None:
    """Seen live: 26 quiet minutes, potions bought by those, and home again after five, twice in a row."""
    seen, left = Pace(), 200
    for minute in range(31):
        left -= 10 if minute > 26 else 0
        bag = (stack(SYRUP, left, 140),)
        seen.see(Frame(index=1, now_ms=minute * MINUTE, self=me(), epochs=Epochs(1, 1, 1), bag=bag), hunting=True)
    assert (seen.healing({SYRUP: 1.0}) or 0) > 1.5 * seen.of([SYRUP]) > 0


# --- potions -------------------------------------------------------------------------------------


def test_potions_for_as_long_as_the_bag_lasts() -> None:
    settings = profile()
    unknown = potions.pick(situation(settings), room=20_000, zeny=300_000)
    slow = potions.pick(situation(settings, memory=measured(10, 60, i11623=0.2)), room=20_000, zeny=3_000_000)
    fast = potions.pick(situation(settings, memory=measured(10, 60, i11623=2.0)), room=20_000, zeny=3_000_000)
    who = potions.drinker(situation(settings))
    assert who is not None
    assert who.holds(slow) < who.holds(unknown) < who.holds(fast), (slow, unknown, fast)
    assert fast[SYRUP] >= 2.0 * 15, "a quarter of an hour at the least when there is money and room"


def test_when_loot_fills_the_bag_first_potions_leave_it_room() -> None:
    settings = profile()
    heavy = potions.pick(situation(settings, memory=measured(10, 1_500, i11623=2.0)), room=20_000, zeny=3_000_000)
    light = potions.pick(situation(settings, memory=measured(10, 30, i11623=2.0)), room=20_000, zeny=3_000_000)
    assert sum(KINDS[i].weight * n for i, n in heavy.items()) < sum(KINDS[i].weight * n for i, n in light.items())


def test_loot_that_is_about_to_be_sold_does_not_put_the_potions_into_the_storage() -> None:
    """Seen live: with a full bag all 63 potions went into the storage, and 58 were bought a minute later, each trip."""
    bag = (stack(SYRUP, 60, 140), stack(JELLOPY, 800, category="material"), stack(1505, 1, 1_000, category="equipment"))
    s = situation(own=me(weight=20_000), memory=measured(10, 1_500, i11623=2.0), bag=bag)
    assert potions.pick(s, room=0, zeny=0)[SYRUP] == 60


ORANGE = 502
SHELF = {501: 10, ORANGE: 50, 503: 180, 504: 1_200, SYRUP: 1_500, CATNIP: 15}


@pytest.mark.parametrize(("pace", "wealth"), [(600, 55_000), (1_400, 55_000), (1_400, 300_000)])
def test_a_calm_hunt_is_healed_by_what_weighs_nothing(pace: float, wealth: int) -> None:
    """Seen live: 48,000 Zeny an hour for syrups where loot brought 42,000. A few are for bad moments."""
    who = Drinker(8_000, 82, 10)
    bought = choose(who, SHELF, {}, room=9_800, zeny=wealth // 2, wealth=wealth, enough=80_000, pace=pace)
    strong = {i: n for i, n in bought.items() if i != CATNIP}
    assert bought[CATNIP] > 500 and 2 * who.max_hp <= who.holds(strong) <= 3.5 * who.max_hp
    assert who.holds(bought) >= 40 * pace, "forty minutes"
    assert sum(KINDS[i].weight * n for i, n in bought.items()) < 9_800 / 2


@pytest.mark.parametrize("pace", [None, 6_000.0])
def test_a_hard_hunt_or_one_that_nobody_has_measured_takes_strong_ones(pace: float | None) -> None:
    bought = choose(Drinker(8_000, 82, 10), SHELF, {}, room=9_800, zeny=27_500, wealth=55_000, enough=96_000, pace=pace)
    assert set(bought) == {SYRUP}


@pytest.mark.parametrize(
    ("hp", "hit", "bag", "expected"),
    [
        (2_900, 100, (SYRUP, ORANGE), ORANGE),
        (2_900, 100, (SYRUP,), None),
        (2_900, 900, (SYRUP, ORANGE), None),
        (1_900, 100, (SYRUP, ORANGE), None),
    ],
)
def test_the_dear_one_waits_while_a_cheap_one_heals_faster_than_we_are_hurt(
    hp: int, hit: int, bag: tuple[int, ...], expected: int | None
) -> None:
    memory = Memory()
    memory.hits = [(100, hit), (900, hit)]
    s = situation(own=me(hp=hp), memory=memory, bag=tuple(stack(i, 20, KINDS[i].weight) for i in bag))
    assert potions.cheaper_will_do(s, SYRUP) == expected


@pytest.mark.parametrize(("hp", "shipped", "waits"), [(72, True, False), (65, True, True), (72, False, True)])
def test_nobody_waits_for_what_will_not_be_drunk(hp: int, shipped: bool, waits: bool) -> None:
    """The cheap one was for less HP than that, and the other one waited for it: for a minute on every trip."""
    rules = [{"item": 501, "hp_below": "70%"}, {"item": CATNIP, "hp_below": "80%"}]
    place = SourceRef("presets/control/config.yaml" if shipped else "設定.yaml", 1, 1)
    settings = replace(profile(recovery_items=rules), sources={"config.recovery_items": place})
    bag = (stack(501, 22, 70), stack(CATNIP, 178, 1))
    s = situation(settings, own=me(hp=hp * 60), bag=bag)
    assert recovery.wants_hp_item(s) is waits
    assert (recovery.use_recovery_item(s) is not None) is waits, "and somebody drinks"


def test_the_weak_and_the_poor_take_the_cheap_and_light_one() -> None:
    own = me(max_hp=300, hp=300, base_level=20, zeny=2_000, max_weight=21_000)
    assert set(potions.pick(situation(own=own), room=5_000, zeny=2_000)) <= {501, CATNIP}


def test_no_trip_for_potions_that_are_gone_in_minutes() -> None:
    poor, memory = me(zeny=6_000), measured(10, 60, i11623=5.0)
    bag = (stack(SYRUP, 1, 140),)
    assert not potions.worth_a_trip(situation(own=poor, memory=memory, bag=bag), 6_000)
    assert potions.worth_a_trip(situation(own=me(), memory=memory, bag=bag), 300_000)


def test_more_potions_before_a_trial_than_on_the_way() -> None:
    """Seen live: a knight drank 28 of them in 83 of 310 seconds and died. Nobody lets him out for more."""
    settings = profile()
    who = potions.drinker(situation(settings))
    assert who is not None
    twice = round(2 * who.max_hp / who.gets(SYRUP))
    for amount, on_the_way, before_a_trial in (
        (twice // 2, True, True),
        (twice, False, True),
        (twice * 6, False, False),
    ):
        s = situation(settings, bag=(stack(SYRUP, amount, 140),))
        assert (potions.short(s, 300_000) is not None) is on_the_way, amount
        assert (potions.short(s, 300_000, trial=True) is not None) is before_a_trial, amount
    # As much as there was money for the last time is enough.
    s = situation(settings, bag=(stack(SYRUP, twice, 140),))
    s.memory.town.potions = {SYRUP: twice}
    assert potions.short(s, 300_000, trial=True) is None


# --- other supplies ------------------------------------------------------------------------------


def test_no_way_home_for_a_wing_alone() -> None:
    settings = profile({"supplies": {"蝴蝶翅膀": {"min": 1, "buy_to": 2}}})
    s = situation(settings, bag=(stack(SYRUP, 90, 140),))
    assert why_go.can_wait(s, str(WING))
    assert why_go.look(s, True) is None


def test_a_reason_that_is_put_off_does_not_hide_the_next(monkeypatch: pytest.MonkeyPatch) -> None:
    asked: list[str] = []

    def reason(code: str, **more: Any) -> Any:
        def find(s: Any, here: Any) -> Any:
            asked.append(code)
            yield why_go.Reason(code, code, begun=lambda s: asked.append(f"{code} begun"), **more)

        return find

    monkeypatch.setattr(why_go, "REASONS", (reason("bag_full"), reason("no_supply", about="7"), reason("overweight")))
    s = situation(profile({}))
    s.memory.town.unmended.put_off("bag_full", until_ms=s.now + 1)
    assert why_go.look(s, True) is None and s.memory.town.trip is not None
    assert s.memory.town.trip.code == "no_supply" and asked == ["bag_full", "no_supply", "no_supply begun"]
    asked.clear()
    s = situation(profile({}))
    for code in ("bag_full", "no_supply:7", "overweight"):
        s.memory.town.unmended.put_off(code, until_ms=s.now + 1)
    monkeypatch.setattr(why_go, "REASONS", (*why_go.REASONS, reason("bag_full", always=True)))
    assert why_go.look(s, True) is None and asked[-2:] == ["bag_full", "bag_full begun"]


@pytest.mark.parametrize(("wild", "wings", "leaves"), [(True, 0, True), (True, 9, None), (False, 0, None)])
def test_without_a_wing_among_stronger_monsters_nobody_waits_for_the_end_of_the_fight(
    wild: bool, wings: int, leaves: bool | None
) -> None:
    bag = (stack(FLY_WING, 30, wings),) if wings else ()
    s = situation(profile(items={"supplies": {FLY_WING: {"keep": 50, "buy_to": 50}}}), bag=bag)
    s.memory.quest.wild = wild
    why = [r for r in why_go._short(s, why_go.Here(on_ground=True, no_trade=None)) if r.about == str(FLY_WING)]
    assert [r.urgent for r in why] == ([] if leaves is None else [leaves])


def test_a_trip_for_fly_wings_only_after_a_while_and_with_the_money_for_many() -> None:
    settings = profile(
        town_service={"goods": {SHOP: {FLY_WING: 250}}}, teleport_search={"enabled": True, "use_wings": True}
    )
    memory = measured(15, 60, i601=4.0)
    assert why_go.out_of_wings(situation(settings, memory=memory))
    assert not why_go.out_of_wings(situation(settings, memory=memory, bag=(stack(FLY_WING, 30, 50),)))
    assert not why_go.out_of_wings(situation(settings, me(zeny=20_000), memory)), "a handful is not worth the way"
    s = situation(settings, memory=memory)
    memory.town.area_since_ms = s.now - why_go.LONG_ENOUGH_MS + 1
    assert not why_go.long_enough(s)
    memory.town.area_since_ms = s.now - why_go.LONG_ENOUGH_MS
    assert why_go.long_enough(s)


# --- what is left lying --------------------------------------------------------------------------


def test_a_bag_with_room_takes_all_and_a_full_one_only_what_pays() -> None:
    club, jellopy = on_ground(1501, 700), on_ground(JELLOPY, 10)
    roomy, full = me(weight=6_000, zeny=0), me(weight=20_000, zeny=0)
    price = PAYS[JELLOPY]
    assert price == 3
    assert loot._not_worth_it(situation(own=roomy), jellopy) is None
    assert loot._not_worth_it(situation(own=full), jellopy) is not None
    assert loot._not_worth_it(situation(own=full), club) is not None


SITS: dict[str, Any] = {"enabled": True, "hp_enter": "45%", "hp_exit": "85%"}


@pytest.mark.parametrize(
    ("weight", "back", "sits", "goes"),
    [
        (20_300, 69, True, False),
        (20_690, 69, True, True),
        (20_690, 85, True, False),
        (25_300, 85, True, True),
        (20_690, 85, False, False),
        (19_600, 65, True, True),
    ],
)
def test_home_before_the_last_thing_is_refused(weight: int, back: int, sits: bool, goes: bool) -> None:
    """Seen live: a wizard at 68.97% for forty minutes. The next thing would have made it 69%, which is where the trip
    began and also where nothing was picked up any more."""
    settings = profile(town_service={"return_weight_pct": back}, sit_auto={**SITS, "enabled": sits})
    s = situation(settings, me(weight=weight))
    assert (why_go.too_heavy(s) is not None) is goes
    # Whatever the settings are, there is no weight at which we neither go home nor pick up.
    small = on_ground(JELLOPY, 10)
    assert goes or loot._too_heavy(s, small) is None


def test_what_a_full_bag_leaves_lying_is_worth_a_trip_after_a_while() -> None:
    memory, price = Memory(), PAYS[JELLOPY]
    settings = profile(town_service={"return_weight_pct": 69}, sit_auto=SITS)
    roomy, full = (situation(settings, me(weight=each, zeny=0), memory) for each in (12_000, 19_500))
    many = replace(on_ground(JELLOPY, 10), amount=400)
    for s, key in ((roomy, "a"), (full, "b"), (full, "b"), (full, "c")):
        loot._not_worth_it(s, replace(many, key=key))
    assert memory.town.passed_up == 2 * 400 * price, "each once, and none while there is room"
    assert why_go.too_heavy(full) is None
    loot._not_worth_it(full, replace(many, key="d"))
    found = why_go.too_heavy(full)
    assert found is not None and "3,600 Zeny" in found[0]
    departure.start(full, "overweight", found[0])
    assert memory.town.passed_up == 0


def test_where_much_is_found_little_left_lying_is_no_reason_yet() -> None:
    memory = Memory()
    memory.town.passed_up = 3_600
    memory.town.balance.minutes, memory.town.balance.brought = 20.0, 20 * 1_000.0
    settings = profile(town_service={"return_weight_pct": 69}, sit_auto=SITS)
    assert why_go.too_heavy(situation(settings, me(weight=19_500), memory)) is None
    memory.town.passed_up = 5_000
    assert why_go.too_heavy(situation(settings, me(weight=19_500), memory)) is not None


def test_one_of_the_gear_that_no_shop_wants_is_enough() -> None:
    whip = 26200
    assert PAYS[whip] == 0
    found = on_ground(whip, 1_000, category="equipment")
    assert loot._not_worth_it(situation(own=me(weight=6_000)), found) is None
    carried = situation(own=me(weight=6_000), bag=(replace(new_item(9, JELLOPY, 1), item_id=whip),))
    assert loot._not_worth_it(carried, found) is not None


def test_least_worth_rises_with_the_bag() -> None:
    steps = [loot.least_worth(n / 10) for n in range(11)]
    assert steps == sorted(steps) and steps[0] < 1 and steps[-1] == pytest.approx(100)


def test_cards_rare_things_and_supplies_are_always_taken() -> None:
    full = situation(profile({"supplies": {"箭矢": Supply(buy_to=400).model_dump()}}), me(weight=20_600))
    rare = next(iter(RARE & PAYS.keys()), None)
    if rare is not None:
        assert loot._not_worth_it(full, on_ground(rare, 9_000)) is None
    assert loot._not_worth_it(full, on_ground(JELLOPY, 900, category="card")) is None
    assert loot._not_worth_it(full, on_ground(ARROW, 900)) is None
    assert loot._not_worth_it(full, on_ground(WHITE_POTION, 9_000)) is None
    assert loot._not_worth_it(full, on_ground(99_999_999, 9_000)) is None, "nobody knows what it is worth"


@pytest.mark.parametrize("change", [{"pickup": {"by_worth": False}}, {"sell_whitelist": []}])
def test_the_player_decides_whether_worth_counts(change: dict[str, Any]) -> None:
    assert loot._not_worth_it(situation(profile(change), me(weight=20_600)), on_ground(1501, 700)) is None


# --- the pushcart --------------------------------------------------------------------------------


def cart_profile() -> LoadedProfile:
    return profile({"cart": {"enabled": True, "put_loot_when_bag_weight_above": 35}, "default_excess": "store"})


def too_heavy(world: TownWorld) -> None:
    more = 420 - world.has(JELLOPY)
    world.bag[-1] = new_item(5, JELLOPY, 420)
    world.me = replace(world.me, weight=(world.me.weight or 0) + 10 * more)


def light(
    own: SelfState, *bag: BagItem, memory: Memory | None = None, mine: bool = False, **light_bag: Any
) -> dict[int, Supply]:
    """What is to be carried of the arrows and wings, by the numbers of a route or by the player's."""
    each = {"min": 0, "keep": 1_000, "buy_to": 1_000}
    supplies = {"箭矢": each, "水靈箭矢": each, "蒼蠅翅膀": {"min": 0, "keep": 50, "buy_to": 50}}
    settings = profile(
        {"supplies": supplies, "light_bag": light_bag},
        combat={"auto_ammo": ["水靈箭矢", "箭矢"]},
        teleport_search={"enabled": True, "use_wings": True},
    )
    names = {("item", name): Resolved("resolved", number, name) for name, number in ARROWS_AND_WINGS.items()}
    settings = replace(settings, names=replace(settings.names, entries={**settings.names.entries, **names}))
    if not mine:
        found = {
            "items.supplies": SourceRef("presets/maps.json", 1),
            "config.combat": SourceRef("presets/maps.json", 1),
        }
        settings = replace(settings, sources=found)
    s = situation(settings, own, memory, bag=bag)
    s.memory.town.weights |= {1750: 1, 1754: 1, FLY_WING: 50}
    return {item_id: supply for item_id, _, supply in goods.supplies(s) if item_id in (1750, 1754, 1773, FLY_WING)}


ARROWS_AND_WINGS = {"箭矢": 1750, "水靈箭矢": 1754, "蒼蠅翅膀": FLY_WING}
ELVEN_BOW, ELVEN_ARROW = 1746, 1773


def test_little_is_taken_of_what_only_fills_a_small_bag() -> None:
    """The owner's ranger set out with half of what he can carry, and was home again after a few minutes."""
    ranger = me(job_id=4062, base_level=133, max_weight=32_300, ammo_item_id=ELVEN_ARROW)
    bow, arrows = stack(ELVEN_BOW, 1, 1_500, equipped=True, category="equipment"), stack(ELVEN_ARROW, 2_000, 1)
    found = light(ranger, bow, arrows)
    assert found[1750].buy_to == found[1754].buy_to == 200, "never shot beside those of the bow"
    assert found[FLY_WING].buy_to == 50, "too few of them is what sends it home, not the weight"
    assert light(replace(ranger, max_weight=20_000), bow, arrows)[FLY_WING].buy_to == 40
    assert found[ELVEN_ARROW].keep == 2_000, "nobody knows how many it takes"
    # Six a minute are 338 for 45 minutes.
    known = light(ranger, bow, arrows, memory=measured(20, 60, i1773=6))
    assert known[ELVEN_ARROW].keep == 1_000
    assert light(ranger, bow, arrows, mine=True)[1750].buy_to == 1_000, "the player has said so many"
    assert light(ranger, bow, arrows, mine=True)[FLY_WING].buy_to == 50


def test_how_little_is_for_the_player_to_say() -> None:
    ranger = me(job_id=4062, base_level=133, max_weight=32_300, ammo_item_id=ELVEN_ARROW)
    bow, arrows = stack(ELVEN_BOW, 1, 1_500, equipped=True, category="equipment"), stack(ELVEN_ARROW, 2_000, 1)
    found = light(ranger, bow, arrows, own_arrows_first=1_500, other_arrows=50, fly_wings_pct=1, fly_wings_least=12)
    assert {item_id: max(one.keep, one.buy_to) for item_id, one in found.items()} == {
        ELVEN_ARROW: 1_500,
        1750: 50,
        1754: 50,
        FLY_WING: 12,
    }
    known = light(ranger, bow, arrows, memory=measured(20, 60, i1773=6), own_arrows=500)
    assert known[ELVEN_ARROW].keep == 500
    as_ever = light(ranger, bow, arrows, enabled=False)
    assert as_ever[1750].buy_to == 1_000 and as_ever[FLY_WING].buy_to == 50


def test_but_all_that_is_needed() -> None:
    ranger = me(job_id=4062, base_level=133, max_weight=32_300, ammo_item_id=1750)
    bow = stack(ELVEN_BOW, 1, 1_500, equipped=True, category="equipment")
    assert light(ranger, bow, stack(ELVEN_ARROW, 100, 1))[1750].buy_to == 1_000, "the bow's own are nearly gone"
    other = replace(bow, item_id=1701)
    assert light(ranger, other, stack(ELVEN_ARROW, 2_000, 1))[1754].buy_to == 1_000, "they belong to another bow"
    ghosts = replace(ranger, map="ein_dun03")
    assert light(ghosts, bow, stack(ELVEN_ARROW, 2_000, 1))[1750].buy_to == 1_000
    assert light(replace(ranger, max_weight=80_000), bow)[FLY_WING].buy_to == 50
    # Two a minute.
    assert light(ranger, bow, memory=measured(20, 60, i601=2))[FLY_WING].buy_to > 90


def test_more_wings_when_the_bag_has_room_for_them() -> None:
    """Seen live: home every 16 minutes for want of wings, with 37 % in the bag."""
    bow, fast = stack(ELVEN_BOW, 1, 1_500, equipped=True, category="equipment"), {"i601": 5}
    ranger = me(job_id=4062, base_level=133, max_weight=32_300, weight=16_000, ammo_item_id=1750)
    # He may set out with 65 % here. Up to 62 % of the limit, 80 fit in beside what lies there; 96, 15 %, always do.
    assert light(ranger, bow, memory=measured(20, 60, **fast))[FLY_WING].buy_to == 96
    assert light(replace(ranger, weight=14_000), bow, memory=measured(20, 60, **fast))[FLY_WING].buy_to == 120
    assert light(replace(ranger, weight=9_000), bow, memory=measured(20, 60, **fast))[FLY_WING].buy_to == 161
    # The wings that are in the bag already are not counted twice.
    held = light(ranger, bow, stack(FLY_WING, 40, 50), memory=measured(20, 60, **fast))
    assert held[FLY_WING].buy_to == 120


async def test_a_merchant_rents_a_cart_on_the_first_trip() -> None:
    def merchant(world: TownWorld) -> None:
        world.skills.append(SkillState(pushcart.PUSHCART, 1, SkillTarget.PASSIVE, "手推車使用"))
        world.me, world.has_cart = replace(world.me, zeny=50_000), False
        too_heavy(world)

    town = await Town(merchant, profile=cart_profile()).begin()
    await town.until(lambda: town.world.has_cart is True)
    assert town.world.has_cart is True, town.why
    await town.until(lambda: town.world.me.map == FIELD)
    assert town.state is RunState.RUNNING, town.why


async def test_the_cart_is_emptied_over_the_counter() -> None:
    def loaded(world: TownWorld) -> None:
        world.has_cart, world.cart = True, [new_item(9, JELLOPY, 900)]
        world.me = replace(world.me, zeny=5_000)
        too_heavy(world)

    town = await Town(loaded, profile=cart_profile()).begin()
    await town.until(lambda: town.world.me.map != FIELD)
    await town.until(lambda: town.world.me.map == FIELD)
    assert town.state is RunState.RUNNING, town.why
    sold = sum(row["amount"] for args in town.did(ActionKind.SHOP_SELL) for row in args["items"])
    assert sold >= 900 and not town.world.cart, town.did(ActionKind.CART_TAKE)


# --- an hour of it, at the drop rates of an ordinary server and at a hundred times those -------------------------


@dataclass
class Hour:
    trips: int
    zeny: int
    left: int


# Item, chance in 10000, weight in tenths, zeny: what a goblin or an orc of the kind leaves.
DROPS = ((909, 5_000, 10, 3), (998, 700, 50, 50), (1501, 400, 700, 60), (2229, 5, 100, 4_000), (756, 60, 200, 150))


def hour(rate: int, *, by_worth: bool, top: float, kills: int = 900) -> Hour:
    dice, limit = random.Random(3), 28_000
    weight = base = 9_000
    trips = zeny = left = 0
    settings = profile({"pickup": {"by_worth": by_worth}}, sit_auto={"enabled": True})
    for _kill in range(kills):
        for _, chance, each, price in DROPS:
            if dice.randrange(10_000) >= min(9_000, chance * rate):
                continue
            own = me(weight=weight, max_weight=limit, zeny=0)
            if by_worth and price * 10 < loot.least_worth(loot.fullness(situation(settings, own))) * each:
                left += 1
                continue
            weight, zeny = weight + each, zeny + price
            if weight >= top * limit:
                trips, weight = trips + 1, base
    return Hour(trips, zeny, left)


@pytest.mark.parametrize("rate", [1, 100])
def test_fewer_trips_for_the_same_money(rate: int) -> None:
    before, after = hour(rate, by_worth=False, top=0.50), hour(rate, by_worth=True, top=0.66)
    assert after.trips * 2 <= before.trips, (before, after)
    # A trip takes a minute and a half of an hour's hunting.
    assert after.zeny / (60 + 1.5 * after.trips) >= 0.75 * before.zeny / (60 + 1.5 * before.trips), (before, after)


@pytest.mark.parametrize(("now", "left", "buys"), [("back", 20, False), ("back", 10, True), (None, 20, True)])
def test_what_is_used_on_the_way_out_does_not_bring_us_back(now: str | None, left: int, buys: bool) -> None:
    """Seen live: from the ice cave back to Prontera, for the one fly wing used in it."""
    settings = profile({"supplies": {"蝴蝶翅膀": {"min": 5, "buy_to": 30}}})
    s = situation(settings, bag=(stack(WING, left),))
    s.memory.town.trip = Trip("job", "轉職完成，整補後去練功", 0, now=now)
    assert any(item_id == WING for item_id, *_ in goods.to_buy(s)) is buys


@pytest.mark.parametrize(("searches", "sold"), [(True, 87), (False, 112)])
def test_some_fly_wings_stay_for_the_search(monkeypatch: pytest.MonkeyPatch, searches: bool, sold: int) -> None:
    monkeypatch.setattr(goods.progress, "saving", lambda s: True)
    search = {"enabled": searches, "use_wings": searches}
    settings = profile(town_service={"goods": {SHOP: {FLY_WING: 250}}}, teleport_search=search)
    there = situation(settings, memory=measured(15, 60), bag=(stack(FLY_WING, 112),))
    assert [one.spare for one in storing.verdicts(there) if one.item.item_id == FLY_WING] == [sold]


@pytest.mark.parametrize(("towns", "wings"), [(0, 1), (3, 3)])
def test_a_wing_for_each_far_town_of_the_quest(towns: int, wings: int) -> None:
    """Seen live: with 6,042 Zeny one at a time, and for each of them out of the city on foot again."""
    s = situation(profile({"supplies": {"蝴蝶翅膀": {"min": 1, "buy_to": 1}}}), own=me(zeny=6_042))
    s.memory.quest.wings, s.memory.town.weights[WING] = towns, 50
    bought, _ = buying.purchases(s, (ShopRow(WING, 1_000),))
    assert [row.amount for row in bought] == [wings]


@pytest.mark.parametrize(("given", "buys"), [(41, False), (10, True)])
def test_who_has_the_wings_of_the_academy_buys_none_for_the_search(given: int, buys: bool) -> None:
    settings = profile({"supplies": {FLY_WING: {"min": 0, "buy_to": 60}}})
    s = situation(settings, bag=(stack(12323, given, 0),))
    assert any(item_id == FLY_WING for item_id, *_ in goods.to_buy(s)) is buys


@pytest.mark.parametrize(("arrows", "again"), [(250, False), (100, True)])
def test_arrows_get_their_share_of_the_money_once(arrows: int, again: bool) -> None:
    """In the test world: a fifth of what was left, twelve times over; of 639 Zeny 46 were left for the wing."""
    settings = profile({"supplies": {ARROW: {"min": 200, "buy_to": 1_000}}})
    s = situation(settings, bag=(stack(ARROW, arrows, 1),))
    s.memory.town.trip = Trip("job", "", 0, now="shop", bought={ARROW})
    assert any(item_id == ARROW for item_id, *_ in goods.to_buy(s)) is again


@pytest.mark.parametrize(("learnt", "shoots"), [(0, False), (3, True)])
def test_cannonballs_wait_for_the_skill_that_fires_them(learnt: int, shoots: bool) -> None:
    """Seen live: a merchant 99/20 bought 186 of them for the last 7,380 Zeny, since the plan names them from the Base
    level of a third job on, and the server refused to put them on, again and again."""
    ball, kinds = 18000, {"auto_ammo": [18000], "ammo_optional": True}
    settings = profile({"supplies": {ball: {"min": 30, "buy_to": 150}}}, combat=kinds)
    known = (SkillState(2477, learnt, SkillTarget.ENEMY, "手推車加農砲", 0, 0, 0),)
    empty = situation(settings, me(ammo_item_id=0), skills=known)
    assert any(item_id == ball for item_id, *_ in goods.to_buy(empty)) is shoots
    full = situation(settings, me(ammo_item_id=0), skills=known, bag=(stack(ball, 150),))
    assert (combat.ammo(full) is not None) is shoots


def test_a_foe_is_not_looked_for_on_foot() -> None:
    """Seen live: with 25 wings kept and 35,056 Zeny a rogue walked through a dungeon for 57 potions."""
    search = {"enabled": True, "use_wings": True, "keep_wings": 25}
    settings = profile(teleport_search=search, town_service={"goods": {SHOP: {FLY_WING: 250}}})
    memory = Memory()
    memory.quest.foe = 2077
    few, many = (stack(FLY_WING, 25, 50),), (stack(FLY_WING, 30, 50),)
    assert why_go.out_of_wings(situation(settings, me(zeny=40_000), memory, bag=few))
    assert not why_go.out_of_wings(situation(settings, me(zeny=40_000), memory, bag=many))
    assert not why_go.out_of_wings(situation(settings, me(zeny=1_000), memory, bag=few)), (
        "the last ones are flown first"
    )
