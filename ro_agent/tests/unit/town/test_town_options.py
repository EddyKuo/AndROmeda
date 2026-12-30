"""The numbers of the program that are options: each says by itself what used to hold, and another does something."""

from __future__ import annotations

from dataclasses import replace
from types import SimpleNamespace
from typing import Any, cast

import pytest
from pydantic import ValidationError
from test_carry import SHOP, SYRUP, me, measured, on_ground, profile, situation, stack
from town_fakes import Town

from ro_agent.behavior import cart, company, escape, loot, mend, movement, recovery, respawn, routes, setbacks, stand
from ro_agent.behavior.job_quest import arena, gather, way
from ro_agent.behavior.job_quest.state import Arena
from ro_agent.behavior.memory import Memory, Mend, Setback
from ro_agent.behavior.rests import Rest
from ro_agent.behavior.situation import Halt, Hold, Situation
from ro_agent.behavior.town import (
    buying,
    catalysts,
    goods,
    magnify,
    outfitting,
    potions,
    rest,
    state,
    steeds,
    travel,
    why_go,
)
from ro_agent.config.job_quests import HuntingPlace, Material, QuestStep, When
from ro_agent.config.models import (
    Cart,
    Combat,
    GearCare,
    Identify,
    ItemsFile,
    JobQuests,
    LeaveMap,
    LockMap,
    Pickup,
    Safety,
    SkillItems,
    Supply,
    TeleportSearch,
    TownService,
    WhenPoor,
)
from ro_agent.config.profile import LoadedProfile
from ro_agent.config.routes import EARNING, Stage, Training
from ro_agent.engine.types import BagItem, Intent, SkillState, SkillTarget, SourceRef
from ro_agent.rules.boost_table import SYRUP as BLUE
from ro_agent.sources.mock_town import ARROW, FIELD, JELLOPY, SPARE, TOWN, WING, TownWorld, demo_profile, new_item

MINUTE = 60_000


def seen(own: Any = None, memory: Memory | None = None, items: Any = None, **config: Any) -> Situation:
    return situation(demo_profile(items, **config), own, memory)


# --- leave_map, when_poor ------------------------------------------------------------------------


def on_route(named: bool, **config: Any) -> LoadedProfile:
    stages = {"bow": (Stage(1, 276, "弓箭2", "乙地"),)}
    route = Training("全自動", "弓箭2", dict.fromkeys(range(5000), "bow"), stages, named=named)
    return replace(demo_profile(**config), training=route)


@pytest.mark.parametrize(("exp_next", "why"), [(99_999_999, "已經滿級，先到乙地存錢"), (5_000, "只差錢，先到乙地存錢")])
def test_why_it_goes_where_the_money_is(exp_next: int, why: str) -> None:
    own = me(base_level=99, job_level=50, base_exp_next=exp_next, job_exp_next=999_999_999, zeny=10_863_386)
    s = situation(on_route(False), own)
    assert routes._why(s, None, Stage(0, 0, f"弓箭{EARNING}", "乙地")) == why


def too_hard_below(named: bool, died: int, times: int = 1, **rule: Any) -> tuple[int | None, int]:
    """Up to which level the ground is left alone after so many deaths there, and when it may be tried again."""
    memory = Memory()
    memory.training.stage, memory.training.level = "弓箭2", 95
    memory.training.rests.of["弓箭2"] = Rest(times=times - 1)
    memory.training.died["弓箭2"] = [1_000] * died
    s = situation(on_route(named, leave_map=rule), None, memory)
    routes._count_setbacks(s, "弓箭2", 95)
    rest = memory.training.rests.about("弓箭2")
    return rest.level or None, max(0, rest.until_ms - 1_000)


def test_after_how_many_deaths_a_ground_is_left() -> None:
    assert LeaveMap() == LeaveMap(deaths=1, deaths_on_my_map=3, levels_before_return=3, try_again_min=240)
    assert [too_hard_below(False, n)[0] for n in (0, 1)] == [None, 96]
    assert [too_hard_below(True, n)[0] for n in (2, 3)] == [None, 96]
    assert [too_hard_below(False, n, deaths=2)[0] for n in (1, 2)] == [None, 96]
    assert too_hard_below(True, 1, deaths_on_my_map=1)[0] == 96
    assert too_hard_below(False, 9, deaths=0)[0] is too_hard_below(True, 9, deaths_on_my_map=0)[0] is None


@pytest.mark.parametrize(
    ("here", "errand", "leads", "counts"),
    [
        (FIELD, "", False, True),
        (FIELD, "storage", False, True),
        (SPARE, "", False, False),
        (SPARE, "risen", False, True),
        (SPARE, "back", False, True),
        (SPARE, "storage", False, False),
        (TOWN, "back", False, False),
        # The leader sets out when they have met.
        (SPARE, "back", True, False),
        # Caught on a map without a way home: we hunt there, whichever it is.
        (FIELD, "way out", False, True),
        (SPARE, "way out", False, False),
    ],
)
def test_where_a_death_counts_for_our_ground(here: str, errand: str, leads: bool, counts: bool) -> None:
    memory, stages = Memory(), (Stage(1, 276, "弓箭2", "乙地", FIELD),)
    route = Training("全自動", "弓箭2", {3: "bow"}, {"bow": stages}, {3: "bow"})
    if errand == "way out":
        memory.town.way_out = state.WayOut(0, hunting=here)
    elif errand == "risen":
        memory.refit_since_ms = 500
    elif errand:
        memory.town.trip = state.Trip("route", "", 0, leaving=False, now=errand)
    memory.company.part = company.LEAD if leads else None
    settings = replace(demo_profile(), training=route)
    memory.training.stage, memory.training.level = "弓箭2", 95
    # What lies on the ground is not shown to the planner when the run pauses for it.
    for own, deaths in ((me(job_id=3, map=here), 0), (me(job_id=3, map=TOWN), 1)):
        s = situation(settings, own, memory)
        s = replace(s, context=replace(s.context, counters={"deaths": deaths}))
        routes.see_deaths(s)
        routes.step(s)
    assert bool(memory.training.rests.levels()) is counts


def test_when_it_is_tried_again() -> None:
    assert [too_hard_below(True, 3, times) for times in (1, 3, 9)] == [
        (96, 240 * MINUTE),
        (98, 720 * MINUTE),
        (98, 2160 * MINUTE),
    ]
    assert too_hard_below(True, 3, 9, levels_before_return=5, try_again_min=10) == (100, 90 * MINUTE)


@pytest.mark.parametrize("last", [True, False])
@pytest.mark.parametrize("why", ["death", "money", "no way"])
@pytest.mark.parametrize("named", [True, False])
def test_at_the_last_level_the_time_is_all_that_a_ground_waits_for(named: bool, why: str, last: bool) -> None:
    """No level comes after it, whatever the ground was left for."""
    memory, minutes = Memory(), 60 if why == "no way" else 240
    memory.training.stage, memory.training.level = "弓箭2", 95
    stages = (Stage(1, 90, "弓箭1", "甲地"), Stage(90, 276, "弓箭2", "乙地"), Stage(0, 0, f"弓箭{EARNING}", "存錢地"))
    route = Training("全自動", "弓箭2", dict.fromkeys(range(5000), "bow"), {"bow": stages}, named=named)
    settings = replace(demo_profile(safety={"keep_going": True}), training=route)
    own = me(job_id=3, base_level=95, zeny=20_000, base_exp_next=99_999_999 if last else 50_000)
    s = situation(settings, own, memory)

    def ground(at_ms: int) -> str:
        later = replace(s, context=replace(s.context, frame=replace(s.frame, now_ms=at_ms)))
        return "" if (best := routes._best(later)) is None else best.name

    assert ground(1_000) == "弓箭2"
    if why == "no way":
        memory.setback = Setback(1_000, count=routes.TRIES)
        out = routes.elsewhere(s, Halt("no_route", "到不了"))
        assert out is not None and out.profile is not None
    else:
        memory.training.dry = routes.TOO_OFTEN_DRY if why == "death" else 0
        memory.town.balance.minutes, memory.town.balance.spent = (4.0, 15_000.0) if why == "money" else (0.0, 0.0)
        routes._count_setbacks(s, "弓箭2", 95)
    assert ground(1_000) != "弓箭2" and ground(1_000 + minutes * MINUTE - 1) != "弓箭2"
    assert (ground(1_000 + minutes * MINUTE) == "弓箭2") is last


def test_with_nowhere_else_to_go_an_old_mark_stays_over() -> None:
    memory = Memory(setback=Setback(1_000, count=routes.TRIES))
    memory.training.rests.put_off("弓箭2", until_ms=500, level=96)
    s = situation(replace(on_route(False), settings=demo_profile(safety={"keep_going": True}).settings), None, memory)
    s = replace(s, context=replace(s.context, frame=replace(s.frame, self=me(job_id=3, base_exp_next=99_999_999))))
    assert not s.is_too_hard("弓箭2", 95) and routes.elsewhere(s, Halt("no_route", "到不了")) is None
    assert not s.is_too_hard("弓箭2", 95) and memory.training.rests.ends() == {"弓箭2": 500}


def test_what_was_to_wait_longer_still_does() -> None:
    """An hour and one level for the way that could not be found, in place of the three hours and five levels for the
    deaths before."""
    memory = Memory(setback=Setback(1_000, count=routes.TRIES))
    memory.training.rests.put_off("弓箭2", until_ms=180 * MINUTE, level=100)
    stages = (Stage(1, 90, "弓箭1", "甲地"), Stage(90, 276, "弓箭2", "乙地"))
    route = Training("全自動", "弓箭2", dict.fromkeys(range(5000), "bow"), {"bow": stages})
    settings = replace(demo_profile(safety={"keep_going": True}), training=route)
    s = situation(settings, me(job_id=3, base_level=95, zeny=20_000), memory)
    out = routes.elsewhere(s, Halt("no_route", "到不了"))
    assert out is not None and out.profile is not None
    rest = memory.training.rests.about("弓箭2")
    assert (rest.until_ms, rest.level) == (180 * MINUTE, 100)


@pytest.mark.parametrize(
    ("minutes", "lasts", "counted"), [(8, 8, 0), (7, 8, 1), (2, 8, 2), (10, 12, 1), (4, 12, 2), (0, 0, 0)]
)
def test_potions_that_are_gone_too_soon(minutes: int, lasts: int, counted: int) -> None:
    assert LeaveMap().potions_last_min == 8
    memory = Memory()
    memory.town.area_since_ms = 1_000 - minutes * MINUTE
    why_go.count_dry(seen(None, memory, leave_map={"potions_last_min": lasts}))
    assert memory.training.dry == counted


@pytest.mark.parametrize("quest", [False, True])
def test_the_map_of_a_quest_is_not_the_ground_that_we_train_on(quest: bool) -> None:
    """Potions gone within minutes at the monsters of a job quest: the ground of the route was left for it."""
    memory = Memory()
    memory.town.area_since_ms = 1_000 - 2 * MINUTE
    s = seen(None, memory, leave_map={"potions_last_min": 8})
    named = replace(s.profile, name="全自動＠弓箭2" + ("＋轉職騎士9001：老妖精鬍鬚1" if quest else ""))
    why_go.count_dry(replace(s, context=replace(s.context, profile=named)))
    assert memory.training.dry == (0 if quest else 2)


@pytest.mark.parametrize(("lasts", "leaves"), [(60, True), (10, False), (0, False)])
def test_how_long_the_money_has_to_last(lasts: int, leaves: bool) -> None:
    assert LeaveMap().money_lasts_min == 180
    memory = Memory()
    memory.town.balance.minutes, memory.town.balance.spent = 20.0, 20 * 500.0
    s = seen(me(zeny=15_000), memory, leave_map={"money_lasts_min": lasts})
    assert routes._loses_money(s) is leaves


def test_who_is_poor() -> None:
    assert WhenPoor() == WhenPoor(below_zeny=3_000, until_zeny=30_000, from_level=45)

    def who(zeny: int, **rule: int) -> tuple[bool, bool]:
        s = seen(me(zeny=zeny), when_poor=rule, town_service={"min_zeny_reserve": 0})
        return goods.is_poor(s), goods.is_well_off(s)

    assert [who(zeny) for zeny in (2_999, 3_000, 30_000)] == [(True, False), (False, False), (False, True)]
    other = {"below_zeny": 20_000, "until_zeny": 100_000}
    assert [who(zeny, **other) for zeny in (19_999, 99_999, 100_000)] == [(True, False), (False, False), (False, True)]
    assert seen().for_ammo == 3_000 and seen().for_potions == 1_500
    assert [routes._may_earn(seen(me(base_level=level))) for level in (44, 45)] == [False, True]
    assert routes._may_earn(seen(me(base_level=20), when_poor={"from_level": 20}))


@pytest.mark.parametrize(("until", "hp", "rests"), [(None, 50, True), (None, 56, False), ("90%", 56, True)])
def test_who_cannot_buy_potions_sits_no_longer_than_that(until: str | None, hp: int, rests: bool) -> None:
    memory = Memory()
    memory.resting = frozenset({"hp"})
    rule = {} if until is None else {"when_poor": {"sit_until": until}}
    auto = {"enabled": True, "hp_enter": "40%", "hp_exit": "95%"}
    s = seen(me(zeny=0, hp=hp, max_hp=100, sitting=True), memory, sit_auto=auto, **rule)
    out = recovery.rest(s)
    assert (out is not None and getattr(out, "args", {}).get("sitting") is not False) is rests, out


def test_a_number_out_of_its_range_is_refused() -> None:
    for rule in ({"deaths": -1}, {"money_lasts_min": 1.5}, {"deaths": True}):
        with pytest.raises(ValidationError):
            LeaveMap.model_validate(rule)


# --- town_service --------------------------------------------------------------------------------


def test_what_the_town_service_says_by_itself() -> None:
    town = TownService()
    assert (town.hunt_min, town.potions_left_times, town.potions_left_pct, town.potions_worth_min) == (45, 1.5, 25, 6)
    assert (town.room_for_loot_pct, town.wing_if_walk_sec, town.rent_mount, town.repair_zeny) == (15, 60, True, 5_000)


def test_supplies_for_as_long_as_the_hunt_is_to_last() -> None:
    def potion_hp(minutes: int) -> float:
        s = situation(profile(town_service={"hunt_min": minutes}), memory=measured(10, 60, i11623=0.5))
        who = potions.drinker(s)
        assert who is not None
        return potions.enough(s, who)

    assert potion_hp(20) < potion_hp(45) < potion_hp(90)


def goes_for_potions(syrups: int, set_out_with: int = 0, **town: Any) -> bool:
    s = situation(profile(town_service=town), bag=(stack(SYRUP, syrups, 140),))
    s.memory.town.potions = {SYRUP: set_out_with} if set_out_with else None
    return potions.short(s, 300_000) is not None


def test_how_few_potions_lead_home() -> None:
    who = potions.drinker(situation(profile()))
    assert who is not None
    whole = who.max_hp / who.gets(SYRUP)
    one, two, three = round(whole), round(2 * whole), round(3 * whole)
    assert [goes_for_potions(n) for n in (one, two)] == [True, False]
    assert goes_for_potions(two, potions_left_times=2.5) and not goes_for_potions(three, potions_left_times=2.5)
    assert not goes_for_potions(0, potions_left_times=0) and not goes_for_potions(0, potions_left_pct=0)
    # Of what we set out with: a quarter, or what the player says.
    assert not goes_for_potions(one, 3 * one) and goes_for_potions(one, 3 * one, potions_left_pct=50)


def test_potions_that_are_not_worth_the_way() -> None:
    def pays(minutes: int) -> bool:
        settings = profile(town_service={"potions_worth_min": minutes})
        memory, bag = measured(10, 60, i11623=5.0), (stack(SYRUP, 1, 140),)
        return potions.worth_a_trip(situation(settings, me(zeny=6_000), memory, bag=bag), 6_000)

    assert not pays(6) and pays(0)


@pytest.mark.parametrize(("room", "limit"), [(15, 60), (30, 45), (0, 65)])
def test_room_for_loot(room: int, limit: int) -> None:
    town = {"return_weight_pct": 75, "resume_weight_pct": 65, "room_for_loot_pct": room}
    assert goods.weight_limit(seen(me(max_weight=1_000), town_service=town)) == limit * 10


@pytest.mark.parametrize(("seconds", "cells"), [(60, 400), (30, 200), (0, 0)])
def test_how_far_nobody_goes_on_foot(seconds: int, cells: int) -> None:
    assert travel.far_cells(seen(town_service={"wing_if_walk_sec": seconds})) == cells


@pytest.mark.parametrize("rents", [True, False])
def test_whether_a_mount_is_rented(rents: bool) -> None:
    skills = tuple(SkillState(i, 5, SkillTarget.PASSIVE, str(i), 0, 0, 0) for i in (63, 64))
    own = me(job_id=7, mounts=(), falcon=False)
    s = situation(demo_profile(town_service={"rent_mount": rents}), own, skills=skills)
    assert (steeds.lacks(s) is not None) is rents


def test_what_a_repair_is_reckoned_at() -> None:
    kept = [outfitting.to_spend(seen(me(zeny=100_000), town_service={"repair_zeny": zeny})) for zeny in (5_000, 25_000)]
    assert kept[0] - kept[1] == 20_000 * GearCare().zeny_pct // 100


# --- items ---------------------------------------------------------------------------------------


def test_what_the_rules_for_things_say_by_themselves() -> None:
    items, take, gear = ItemsFile(), Pickup(), GearCare()
    assert (items.max_price_pct, items.ammo_zeny_pct, items.wings_zeny_pct) == (120, 50, 25)
    assert items.more_supplies_weight_pct == [8, 25] and Identify().zeny_pct == 25
    assert (SkillItems().casts, SkillItems().weight_pct) == (200, 4) and Cart().potions_hp_times == [4, 10]
    assert (take.zeny_per_weight, take.take_all_below_pct) == ([1, 100], 30)
    assert (take.leave_below_zeny, take.last_slot_zeny) == (0, 2_000)
    assert (gear.better_weapon_pct, gear.better_armour_pct, gear.save_for_better_pct) == (20, 30, 50)
    assert (gear.other_towns_from_level, gear.fetch_weapon_times) == (40, 2)
    assert (gear.card_slot_points, gear.effect_points) == (3, 20)


def test_the_share_of_the_money(monkeypatch: pytest.MonkeyPatch) -> None:
    def shares(**items: Any) -> tuple[int, int, int]:
        s = situation(profile(items))
        return goods.ammo_pct(s), goods.for_wings(s, 10_000), magnify._for_glasses(s, 10_000)

    assert shares() == (50, 2_500, 2_500)
    assert shares(ammo_zeny_pct=80, wings_zeny_pct=10, identify={"zeny_pct": 5}) == (80, 1_000, 500)
    monkeypatch.setattr(goods.progress, "saving", lambda s: True)
    assert shares()[0] == 20 and shares(ammo_zeny_pct=1)[0] == 1


@pytest.mark.parametrize(("own", "arrows"), [({}, 2_400), ({"more_supplies_weight_pct": [4, 15]}, 1_200)])
def test_how_much_more_the_supplies_may_weigh(
    monkeypatch: pytest.MonkeyPatch, own: dict[str, Any], arrows: int
) -> None:
    s = situation(profile(own), memory=measured(10, 60, i1750=900.0))
    s.memory.town.weights[ARROW] = 1
    given = Supply(min=1, keep=100, buy_to=100)
    source = SourceRef("presets/control/items.yaml", 1, 1)
    monkeypatch.setattr(LoadedProfile, "where", lambda *_: source)
    assert goods._as_long_as_the_bag(s, "箭矢", ARROW, given).buy_to == arrows


@pytest.mark.parametrize(
    ("steps", "arrows"),
    [
        (
            [
                QuestStep(when=When(), do="talk", stock_up=True),
                QuestStep(when=When(), do="trial", kind="tour"),
            ],
            1_500,
        ),
        ([QuestStep(when=When(), do="talk"), QuestStep(when=When(), do="trial", kind="tour")], 500),
        (
            [
                QuestStep(when=When(), do="talk", stock_up=True),
                QuestStep(when=When(), do="trial", kind="arena"),
            ],
            500,
        ),
    ],
)
def test_nobody_goes_out_of_a_private_instance_for_arrows(
    monkeypatch: pytest.MonkeyPatch, steps: list[QuestStep], arrows: int
) -> None:
    """Seen live: 930 of 1,000 arrows were gone after 80 of the 162 guards in Sara's memories."""
    s = situation(profile({}))
    s.memory.town.weights[ARROW] = 1
    s.quest = SimpleNamespace(steps=steps)  # type: ignore[assignment]
    monkeypatch.setattr(goods.progress, "due", lambda _: steps[0])
    monkeypatch.setattr(goods.progress, "saving", lambda _: False)
    source = SourceRef("presets/control/items.yaml", 1, 1)
    monkeypatch.setattr(LoadedProfile, "where", lambda *_: source)
    given = Supply(min=100, keep=500, buy_to=500)
    assert goods._as_long_as_the_bag(s, "箭矢", ARROW, given).buy_to == arrows


def least(bag_pct: int, item: Any, *more: Any, zeny: int = 0, **pickup: Any) -> bool:
    """Whether it is taken with so full a bag."""
    settings = profile({"pickup": {"by_worth": True, **pickup}})
    return loot._not_worth_it(situation(settings, me(weight=300 * bag_pct, zeny=zeny), bag=more), item) is None


def test_what_is_picked_up() -> None:
    jellopy, club = on_ground(JELLOPY, 10), on_ground(1501, 700)
    assert least(20, jellopy) and least(20, club) and least(40, jellopy) and not least(40, club)
    assert least(40, club, zeny_per_weight=[1, 2]) or least(40, club, take_all_below_pct=45)
    assert least(40, club, take_all_below_pct=45) and not least(40, jellopy, zeny_per_weight=[10, 100])
    # Seen live: a hunter with 10,863,386 Zeny left all below 500 lying, and brought nothing home to sell. Only who asks
    # for it gets that.
    assert least(20, jellopy, zeny=10_863_386)
    assert not least(20, jellopy, zeny=10_863_386, leave_below_zeny=500)
    many = tuple(replace(new_item(i, JELLOPY, 1), item_id=20_000 + i) for i in range(60))
    dear = on_ground(JELLOPY, 1, amount=20)
    assert not least(20, dear, *many) and least(20, dear, *many, last_slot_zeny=0)


def offer(now: int, then: int, price: int = 100, weapon: bool = True) -> outfitting.Offer:
    return outfitting.Offer(1201, SHOP, price, now, then, weapon)


def test_what_is_clearly_better() -> None:
    rule, picky = GearCare(), GearCare(better_weapon_pct=50, better_armour_pct=60)
    assert outfitting._is_clear(offer(100, 120), rule) and not outfitting._is_clear(offer(100, 119), rule)
    assert not outfitting._is_clear(offer(100, 120), picky) and outfitting._is_clear(offer(100, 150), picky)
    assert outfitting._is_clear(offer(20, 26, weapon=False), rule)
    assert not outfitting._is_clear(offer(20, 26, weapon=False), picky)


def test_whether_a_better_one_is_waited_for() -> None:
    this = offer(50, 100)
    waits = [
        outfitting._worth_waiting(this, offer(50, 150, price), GearCare(save_for_better_pct=pct))
        for price, pct in ((150, 50), (151, 50), (200, 100), (150, 0))
    ]
    assert waits == [True, False, True, False]


def test_a_weapon_that_is_fetched_from_the_field() -> None:
    far = [
        outfitting._is_far_too_weak(offer(100, then), GearCare(fetch_weapon_times=times))
        for then, times in ((200, 2), (199, 2), (150, 1.5), (900, 0))
    ]
    assert far == [True, False, True, False]


@pytest.mark.parametrize(("level", "since", "goes"), [(39, 40, False), (40, 40, True), (39, 20, True), (99, 0, False)])
def test_from_which_level_other_towns_are_visited(level: int, since: int, goes: bool) -> None:
    town = {"far_armouries": {"alberta": ["alberta_in 188 21"]}, "save_map": TOWN}
    settings = profile(
        {"gear": {"other_towns_from_level": since}}, town_service=town, server_features={"tw_warper": True}
    )
    s = situation(settings, me(base_level=level), bag=(stack(WING, 2, 50),))
    assert bool([place for place in outfitting._shops(s, False) if place[0]]) is goes


def test_what_the_skills_use_up(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(catalysts, "used_up", lambda s: {717: (1, False)})
    monkeypatch.setattr(catalysts, "price_of", lambda s, item_id: 1)

    def many(weight: int = 0, **rule: Any) -> int:
        s = situation(profile({"skill_items": {"enabled": True, **rule}}))
        s.memory.town.weights[717] = weight
        return next(amount for _, _, amount in catalysts.to_carry(s, 1_000_000))

    assert many() == 200 and many(casts=50) == 50
    # Four hundredths of 3,000.
    assert many(30) == 40 and many(30, weight_pct=10) == 100
    # Only a buff takes them, and that is not cast blow by blow.
    monkeypatch.setattr(catalysts, "used_up", lambda s: {717: (1, True)})
    assert many() == 30 and many(casts=10) == 10


@pytest.mark.parametrize(("times", "takes"), [([4, 10], False), ([6, 10], True)])
def test_when_potions_come_out_of_the_cart(times: list[int], takes: bool) -> None:
    settings = profile({"cart": {"enabled": True, "potions_hp_times": times}})
    who = potions.drinker(situation(settings))
    assert who is not None
    amount = round(5 * who.max_hp / who.gets(SYRUP))
    s = situation(settings, bag=(stack(SYRUP, amount, 140),), cart=(stack(SYRUP, 500, 140),), has_cart=True)
    assert (cart._potions(s) is not None) is takes


# --- safety --------------------------------------------------------------------------------------


def after_deaths(*minutes_ago: float, lain: float = 0, **safety: Any) -> Any:
    """What is done about the last of these deaths."""
    memory, now = Memory(), 1_000 + 60 * MINUTE
    memory.deaths += [round(now - ago * MINUTE) for ago in minutes_ago] or [round(now - lain * 1_000)]
    s = seen(me(hp=0, alive=False), memory, safety={"on_death": "respawn", **safety})
    return respawn.dead(replace(s, context=replace(s.context, frame=replace(s.frame, now_ms=now))))


def test_after_how_many_deaths_it_pauses() -> None:
    assert Safety().max_deaths_in_30_min == 3
    assert isinstance(after_deaths(25, 0), Intent) and isinstance(after_deaths(25, 15, 0), Halt)
    assert isinstance(after_deaths(3, 0), Halt)
    assert isinstance(after_deaths(25, 0, max_deaths_in_30_min=2), Halt)
    assert isinstance(after_deaths(25, 20, 15, 3, 0, max_deaths_in_30_min=0), Intent)
    assert isinstance(after_deaths(25, 15, 3, 0, keep_going=True), Intent)


def test_how_long_the_party_is_waited_for() -> None:
    assert Safety().wait_for_raise_sec == 120
    assert isinstance(after_deaths(lain=119, on_death="wait"), Hold)
    assert isinstance(after_deaths(lain=120, on_death="wait"), Halt)
    assert isinstance(after_deaths(lain=30, on_death="wait", wait_for_raise_sec=30), Halt)
    assert isinstance(after_deaths(lain=30, on_death="wait", wait_for_raise_sec=30, keep_going=True), Intent)


@pytest.mark.parametrize(("own", "minutes"), [({}, 5), ({"heal_wait_min": 1}, 1), ({"heal_wait_min": 0}, 0)])
def test_how_long_hp_come_back_by_themselves(own: dict[str, Any], minutes: int) -> None:
    def waits(ago: int) -> bool:
        care = Mend()
        care.wait_ms, care.shopped = 1_000 - ago, True
        s = seen(me(hp=100, zeny=0), Memory(mend=care), safety=own)
        return isinstance(mend._by_itself(s, care), Hold)

    assert not waits(minutes * MINUTE) and (not minutes or waits(minutes * MINUTE - 1))


def test_how_long_until_the_next_try() -> None:
    def waited(count: int, **safety: int) -> int:
        memory = Memory()
        memory.setback = Setback(1_000, count=count - 1)
        s = seen(None, memory, safety={"keep_going": True, **safety})
        assert isinstance(setbacks.bear(s, Halt("stuck", "卡住")), Hold)
        assert memory.setback is not None and memory.setback.until_ms is not None
        return (memory.setback.until_ms - s.now) // 1000

    assert [waited(n) for n in (1, 2, 3, 4, 5, 6, 7, 50)] == [5, 15, 30, 60, 120, 300, 300, 300]
    assert [waited(n, longest_retry_sec=20) for n in (1, 2, 3, 50)] == [5, 15, 20, 20]
    assert [waited(n, longest_retry_sec=1_800) for n in (6, 7, 8, 50)] == [300, 600, 1_200, 1_800]


@pytest.mark.parametrize("pauses", [False, True])
async def test_a_storage_that_is_full(pauses: bool) -> None:
    def full(world: TownWorld) -> None:
        world.storage, world.storage_max = [new_item(1, WING, 1)], 1
        world.me = replace(world.me, weight=(world.me.max_weight or 0) * 8 // 10)

    rule: dict[str, Any] = {"safety": {"on_storage_full": "pause", "keep_going": True}} if pauses else {}
    town = await Town(full, profile=demo_profile({"sell_whitelist": []}, **rule)).begin()
    await town.until(lambda: "倉庫滿了" in town.last.reason or town.last.halt is not None)
    assert "倉庫滿了（1/1）" in town.last.reason, town.why
    assert (town.last.halt == setbacks.STORAGE_FULL) is pauses


# --- the hours of rest ---------------------------------------------------------------------------


def test_a_break_on_some_days_only() -> None:
    def rests(day: int, hour: int, days: list[str], start: str = "23:00", end: str = "07:00") -> bool:
        settings = demo_profile(break_schedule=[{"start": start, "end": end, "days": days}])
        return rest.current(settings, (day * 24 + hour) * 60) is not None

    assert all(rests(day, hour, []) for day in range(7) for hour in (23, 0, 6))
    assert not any(rests(day, hour, []) for day in range(7) for hour in (7, 22))
    # From Sunday night to Monday morning.
    assert rests(6, 23, ["日"]) and rests(0, 6, ["日"]) and not rests(6, 6, ["日"]) and not rests(0, 23, ["日"])
    assert rests(5, 13, ["六", "日"], "12:00", "14:00") and not rests(4, 13, ["六", "日"], "12:00", "14:00")
    with pytest.raises(ValidationError):
        rests(0, 0, ["星期一"])


# --- lock_map, teleport_search, combat -----------------------------------------------------------


def test_what_the_rules_for_the_hunt_say_by_themselves() -> None:
    area, search, fight = LockMap(), TeleportSearch(), Combat()
    assert (area.detour_times, area.close_cells, area.switch_points) == (2, 2, 15)
    assert (area.fight_on_the_way_sec, area.search_sec) == (20, 90)
    assert (search.longest_walk_sec, search.no_saving_above, search.trip_from) == (20, 500_000, 30)
    assert (fight.kite_pause_sec, fight.cornered_sec) == (1, 10)


def test_how_far_round_a_wall() -> None:
    assert movement.round_about(seen()) == 28 and movement.round_about(seen(), 20) == 40
    assert movement.round_about(seen(lock_map={"detour_times": 1.5})) == 21


@pytest.mark.parametrize(("pause", "just"), [(1, True), (0.5, False)])
def test_a_shot_after_a_step_back(pause: float, just: bool) -> None:
    memory = Memory()
    memory.last_used["move"] = 1_000 - 700
    assert movement.has_just_moved(seen(None, memory, combat={"kite_pause_sec": pause})) is just


def test_how_long_we_fight_on_the_way() -> None:
    assert [stand.stand(0, now, None)[0] for now in (19_999, 20_000, 39_999, 40_000)] == [True, False, False, True]
    assert [stand.stand(0, now, None, 5)[0] for now in (4_999, 5_000, 10_000)] == [True, False, True]
    assert not any(stand.stand(since, 1_000, None, 0)[0] for since in (None, 0, 1_000))


def seconds_on_foot(zeny: int = 1_000, brought: float = 0, minutes: float = 20, **search: Any) -> float:
    memory = Memory()
    memory.town.balance.minutes, memory.town.balance.brought = minutes, brought
    return escape._a_wing_pays_after(seen(me(zeny=zeny), memory, teleport_search=search))


def test_how_long_on_foot_before_a_wing_is_used() -> None:
    assert seconds_on_foot() == 20 and seconds_on_foot(minutes=1) == 8
    assert seconds_on_foot(longest_walk_sec=10) == 10 and seconds_on_foot(minutes=1, longest_walk_sec=10) == 4
    assert seconds_on_foot(longest_walk_sec=0) == 0
    assert seconds_on_foot(zeny=500_000) == 0 and seconds_on_foot(zeny=500_000, no_saving_above=900_000) == 20


@pytest.mark.parametrize(("own", "goes"), [({}, False), ({"trip_from": 10}, True)])
def test_for_how_many_wings_it_goes_home(own: dict[str, int], goes: bool) -> None:
    settings = profile(
        town_service={"goods": {SHOP: {601: 250}}}, teleport_search={"enabled": True, "use_wings": True, **own}
    )
    assert why_go.out_of_wings(situation(settings, me(zeny=20_000), measured(15, 60, i601=4.0))) is goes


# --- job_quests ----------------------------------------------------------------------------------


def test_what_the_rules_for_the_quest_of_a_job_say_by_themselves() -> None:
    rule = JobQuests()
    assert (rule.max_fails, rule.rest_until_pct, rule.rest_min) == (10, 95, 5)
    assert (rule.trial_potions, rule.boss_potions, rule.boss_wings) == (10, 30, 200)
    assert (rule.wait_for_wing_min, rule.next_place_min) == (30, 15)


def for_the_foe(**rule: Any) -> Situation:
    s = situation(profile(job_quests=rule))
    s.memory.quest.foe = s.memory.quest.begun = 2077
    return s


def test_potions_and_wings_for_a_foe() -> None:
    def healing(s: Situation) -> float:
        who = potions.drinker(s)
        assert who is not None
        return potions.enough(s, who) / who.max_hp

    assert healing(for_the_foe()) == 30 and healing(for_the_foe(boss_potions=12)) == 12
    assert potions.missing_for_the_foe(for_the_foe(boss_potions=12)) < potions.missing_for_the_foe(for_the_foe())
    for rule, kept in (({}, 200), ({"boss_wings": 70}, 70)):
        s = situation(profile({"supplies": {601: {"min": 0, "buy_to": 10}}}, job_quests=rule))
        assert next(supply.keep for item_id, _, supply in goods.written(s) if item_id == 601) < kept
        for known in ("begun", "saves_for"):
            s.memory.quest.begun = s.memory.quest.saves_for = None
            setattr(s.memory.quest, known, 2077)
            assert next(supply.keep for item_id, _, supply in goods.written(s) if item_id == 601) == kept


def test_what_lies_in_the_storage_is_not_paid_for_twice() -> None:
    """31 syrups of a stalker went there while it earned the money for the fight, and were asked for once more."""
    s = for_the_foe()
    before = potions.missing_for_the_foe(s)
    s.memory.town.stored = {SYRUP: 31, BLUE: 6}
    assert potions.missing_for_the_foe(s) < before - 6 * potions.SYRUP_ZENY
    # In town it is in the bag by then, or stays where it is.
    s.memory.town.trip = state.Trip("no_supply", "", 0)
    assert potions.missing_for_the_foe(s) == before


def test_the_least_wings_for_a_foe_are_not_a_share_of_the_money() -> None:
    """25 of the 54 that were missing were bought, with the money for all of them, and off it went to earn some more."""
    flies = {"enabled": True, "use_wings": True}
    s = situation(profile({"supplies": {601: {"min": 0, "buy_to": 200}}}, teleport_search=flies), me(zeny=25_000))
    wings = Supply(min=0, buy_to=200)
    assert (buying._pays_a_wing(s, 601, wings, 25_000, 250) or 0) < 60
    s.memory.quest.foe = 2077
    assert buying._pays_a_wing(s, 601, wings, 25_000, 250) == 60
    assert buying._pays_a_wing(s, 601, wings, 5_000, 250) == 20


@pytest.mark.parametrize(("more", "wings", "syrups"), [(0, 60, 6), (100_000, 200, 13), (900_000, 200, 15)])
def test_the_potions_for_a_foe_come_before_more_wings_and_syrups(more: int, wings: int, syrups: int) -> None:
    """All of the money went into the most of both, and one potion was bought."""
    supplies = {601: {"min": 0, "buy_to": 200}, BLUE: {"min": 0, "buy_to": 15}}

    def seen(zeny: int) -> Situation:
        s = situation(profile({"supplies": supplies}), me(zeny=zeny))
        s.memory.quest.foe = 2077
        return s

    found = seen(potions.missing_for_the_foe(seen(0)) + more)
    assert {i: supply.buy_to for i, _, supply in goods.written(found)} == {601: wings, BLUE: syrups}
    found.memory.quest.foe = None
    assert {i: supply.buy_to for i, _, supply in goods.written(found)} == {601: 200, BLUE: 15}


@pytest.mark.parametrize(("wings", "counted"), [(200, 60), (30, 30), (0, 0)])
def test_a_foe_costs_as_much_with_the_settings_of_before(wings: int, counted: int) -> None:
    """What was enough with them was too little with the settings for the foe, that fly, and so on for ever."""

    def costs(flies: bool, *bag: BagItem) -> int:
        search = {"enabled": True, "use_wings": flies}
        s = situation(profile(job_quests={"boss_wings": wings}, teleport_search=search), bag=bag)
        s.memory.quest.foe = 2077
        return potions.missing_for_the_foe(s)

    assert costs(False) == costs(True)
    assert costs(False) - costs(False, stack(potions.FLY_WING, 60, 5)) == counted * 250


@pytest.mark.parametrize(("times", "enough"), [(10, False), (3, True)])
def test_potions_before_a_trial(times: int, enough: bool) -> None:
    settings = profile(job_quests={"trial_potions": times})
    who = potions.drinker(situation(settings))
    assert who is not None
    s = situation(settings, bag=(stack(SYRUP, round(4 * who.max_hp / who.gets(SYRUP)), 140),))
    assert (potions.short(s, 300_000, trial=True) is None) is enough


@pytest.mark.parametrize(
    ("rule", "hp", "rested_ms", "rests"),
    [
        ({}, 94, 0, True),
        ({}, 95, 0, False),
        ({}, 50, 5 * MINUTE, False),
        ({"rest_until_pct": 60}, 60, 0, False),
        ({"rest_min": 10}, 50, 5 * MINUTE, True),
    ],
)
def test_the_rest_before_a_trial(rule: dict[str, int], hp: int, rested_ms: int, rests: bool) -> None:
    own = me(hp=hp, max_hp=100, sp=100, max_sp=100, sitting=True)
    s = seen(own, job_quests=rule, sit_auto={"enabled": True})
    room = Arena(rest_ms=s.now - rested_ms)
    arena._rest(s, room, "試煉")
    assert room.rested is not rests


@pytest.mark.parametrize(("most", "stops"), [(10, False), (3, True)])
def test_after_how_many_trials_the_player_is_asked(most: int, stops: bool) -> None:
    s = seen(job_quests={"max_fails": most})
    s.memory.quest.arena.inside, s.memory.quest.arena.fails = True, 2
    out = arena.wait(s, s.memory.quest, "試煉", {"stand": [100, 100], "room": []}, (100, 100))
    assert (isinstance(out, Halt) and "連續 3 次" in out.reason) is stops


@pytest.mark.parametrize(("own", "at"), [({}, 15), ({"next_place_min": 5}, 5)])
def test_when_the_next_place_is_tried(own: dict[str, int], at: int) -> None:
    here = HuntingPlace(map="prt_fild08", map_name="", hunt=(), bosses=(), waypoints=())
    item = Material(item=909, name="", count=5, places=(here, here))
    for minutes, place in ((at - 1, 0), (at, 1)):
        s = seen(job_quests=own)
        q = s.memory.quest
        q.hunting, q.seen_ms, q.fruitless_ms = (909, gather.have(s, item)), s.now, minutes * MINUTE
        gather._watch(s, q, item)
        assert q.place.get(909, 0) == place


@pytest.mark.parametrize(("own", "minutes"), [({}, 30), ({"wait_for_wing_min": 6}, 6)])
def test_how_long_the_money_for_the_wing_home_is_earned(own: dict[str, int], minutes: int) -> None:
    def waits(ago: int) -> bool:
        s = seen(me(zeny=0), job_quests=own)
        s.memory.quest.index, s.memory.quest.saving_ms = 0, s.now - ago
        return way.saving(s, QuestStep(when=cast(Any, None), do="talk"))

    assert waits(minutes * MINUTE - 1) and not waits(minutes * MINUTE)
