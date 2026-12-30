"""Does the hunt pay: what is found against what is used up."""

from __future__ import annotations

from dataclasses import replace
from types import SimpleNamespace
from typing import Any, cast

import pytest
from test_town_jobs import Shelf
from test_town_routes import ENDLESS, grown, plan
from town_fakes import Town

from ro_agent.behavior import escape, routes
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.rests import Rest, Rests
from ro_agent.behavior.routes import _earner
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import stock
from ro_agent.behavior.town.balance import BOOST_MIN, LEAST_MIN, Balance
from ro_agent.config.models import ConfigFile, WhenPoor
from ro_agent.config.profile import LoadedProfile
from ro_agent.config.routes import EARNING, SAFE, Stage
from ro_agent.engine.ports import Command, CommandKind, PlanContext
from ro_agent.engine.types import ActionKind, Frame, Mode, RunState, SelfState, StorageState
from ro_agent.rules.bag import FREE_FLY_WING
from ro_agent.rules.worth_table import PAYS
from ro_agent.sources.mock_town import ARROW, FIELD, JELLOPY, SPARE, WHITE_POTION, TownWorld, new_item, standard

AWAKENING = 656


def seen(*bags: tuple[int, int], storage: bool = False) -> Balance:
    """A minute between two looks into the bag: (white potions, jellopies)."""
    balance, frame = Balance(), TownWorld(now_ms=0, seed=1).frame(0)
    for minute, (potions, loot) in enumerate(bags, 1):
        bag = (new_item(1, WHITE_POTION, potions), new_item(2, JELLOPY, loot))
        now: Frame = replace(frame, now_ms=minute * 60_000, bag=bag, unread=frozenset(), shop=None, dialog=None)
        balance.see(replace(now, storage=StorageState(open=True, items=()) if storage else None))
    return balance


def test_what_is_found_counts_as_a_shop_pays_and_what_is_used_as_it_asks() -> None:
    balance = seen((10, 0), (8, 5))
    assert balance.brought == 5 * PAYS[JELLOPY] and balance.spent == 2 * 2 * PAYS[WHITE_POTION]
    assert balance.a_minute is None, "one minute says nothing yet"
    balance.minutes = LEAST_MIN
    assert balance.a_minute is not None and balance.a_minute < 0
    balance.begin()
    assert balance.a_minute is None


def test_what_goes_into_the_storage_is_not_used_up() -> None:
    balance = seen((10, 5), (0, 0), (50, 0), storage=True)
    assert balance.brought == balance.spent == 0


@pytest.mark.parametrize(("zeny", "leaves"), [(5_000, True), (5_000_000, False)])
async def test_a_ground_that_eats_the_money_is_left_for_the_one_before(zeny: int, leaves: bool) -> None:
    easier, now = plan("弓箭1"), plan("弓箭2")

    def begins(world: TownWorld) -> None:
        grown(41)(world)
        world.me = replace(world.me, zeny=zeny)

    town = await Town(begins, profile=now, loader=Shelf(**{easier.name: easier, now.name: now})).begin()
    await town.until(lambda: bool(town.sent(ActionKind.ATTACK)))
    memory = town.controller._planner._memory  # type: ignore[attr-defined]
    memory.town.balance.minutes, memory.town.balance.spent = 20.0, 20 * 500.0
    if not leaves:
        # Who is rich may be there for the experience.
        await town.until(lambda: len(town.sent(ActionKind.ATTACK)) > 8)
        assert not memory.training.rests.levels() and town.controller.view().profile_name == now.name
        return
    await town.until(lambda: town.controller.view().profile_name == easier.name)
    assert memory.training.rests.levels() == {"弓箭2": 44}, "one level changes nothing"
    await town.until(lambda: memory.training.stage == "弓箭1")
    assert not memory.training.loses and memory.town.balance.a_minute is None


def test_what_a_quest_costs_is_no_fault_of_the_ground() -> None:
    """The ground brought 100 Zeny a minute, and the monsters of a job quest took 40 white potions in ten."""
    memory, world = Memory(), TownWorld(now_ms=0, seed=1)
    standard(world)
    ground = plan("弓箭2")
    quest = replace(ground, name=f"{ground.name}＋轉職騎士9001：老妖精鬍鬚1")

    def hunt(settings: LoadedProfile, minutes: int, potions: int, loot: int, led: bool = False) -> Situation:
        for _ in range(minutes):
            world.now_ms += 60_000
            world._take(WHITE_POTION, potions)
            world.give(JELLOPY, loot)
            memory.quest.led_ms = world.now_ms if led else None
            context = PlanContext(world.frame(0), settings, (), Mode.ACTIVE, 0, {})
            memory.observe(context)
        return Situation(context, memory, [], None, True)

    def gives_up(s: Situation) -> bool:
        routes._count_setbacks(s, "弓箭2", 41)
        return memory.training.loses

    memory.training.stage, memory.training.level = "弓箭2", 41
    world.me = replace(world.me, zeny=5_000)
    world.give(WHITE_POTION, 400)
    hunt(ground, 15, 0, 30)
    before = memory.town.balance.a_minute
    assert before is not None and before > 0
    at_it = hunt(quest, 20, 4, 0)
    balance = memory.town.balance
    assert balance.a_minute is not None and balance.a_minute < 0, "how well a wing pays there is still known"
    assert not gives_up(at_it)
    # To talk to somebody, among monsters, by the settings of the ground.
    back = hunt(ground, 20, 4, 0, led=True)
    assert memory.town.balance.a_minute == before and not gives_up(back)
    assert gives_up(hunt(ground, 20, 4, 0)), "and what the ground takes still counts"


@pytest.mark.parametrize("how", ["pause", "stop", "line"])
async def test_what_the_player_sells_by_hand_is_no_loss_of_the_hunt(how: str) -> None:
    """8,000 jellopies sold in a pause: a ground that brought 700 Zeny a minute "cost" 1,700 and was left at once."""
    easier, now = plan("弓箭1"), plan("弓箭2")

    def begins(world: TownWorld) -> None:
        grown(41)(world)
        world.me = replace(world.me, zeny=20_000, max_weight=200_000)
        world.give(JELLOPY, 9_000)

    town = await Town(begins, profile=now, loader=Shelf(**{easier.name: easier, now.name: now})).begin()
    await town.until(lambda: len(town.sent(ActionKind.ATTACK)) > 3)
    memory = town.controller._planner._memory  # type: ignore[attr-defined]
    balance, pace, world = memory.town.balance, memory.town.pace, town.world
    balance.minutes, balance.brought, balance.spent = 20.0, 20 * 800.0, 20 * 100.0
    pace.minutes = pace.quick_minutes = 20.0
    if how == "line":
        world.break_connection()
    else:
        town.controller.post(Command(CommandKind.PAUSE if how == "pause" else CommandKind.STOP, None))
    for _ in range(3):
        await town.controller.step()
    assert town.state is not RunState.RUNNING
    world._take(JELLOPY, 8_000)
    world._take(ARROW, 500)
    world.me = replace(world.me, zeny=44_000)
    if how == "line":
        world.reconnect()
        await town.controller.step()
    town.go_on()
    fights = len(town.sent(ActionKind.ATTACK)) + 3
    await town.until(lambda: len(town.sent(ActionKind.ATTACK)) > fights)
    assert town.controller.view().profile_name == now.name and not memory.training.rests.levels()
    assert balance.a_minute == pytest.approx(700, abs=50)
    # Nor are the arrows shot: else a thousand of them would be bought for the next round.
    assert pace.of([ARROW]) < 5


def named(current: str | None, where: str) -> LoadedProfile:
    found, name = plan(current, where, **ENDLESS), f"弓箭{EARNING}"
    assert found.training is not None
    stages = (Stage(1, 276, "弓箭＋丙地", "丙地"), Stage(0, 0, name, "存錢地"))
    return replace(found, training=replace(found.training, stages={"bow": stages}, named=True))


@pytest.mark.parametrize("why", ["money", "deaths", "deaths elsewhere", "poor", "full"])
async def test_the_map_of_the_player_is_left_only_when_it_does_not_work(why: str) -> None:
    here, earner = named("弓箭＋丙地", FIELD), named(f"弓箭{EARNING}", SPARE)

    def begins(world: TownWorld) -> None:
        grown(82)(world)
        world.me = replace(world.me, zeny=1_500 if why == "poor" else 9_000)
        if why == "full":
            world.me = replace(world.me, base_exp_next=99_999_999, job_exp_next=999_999_999)

    town = await Town(begins, profile=here, loader=Shelf(**{here.name: here, earner.name: earner})).begin()
    await town.until(lambda: bool(town.sent(ActionKind.ATTACK)))
    memory = town.controller._planner._memory  # type: ignore[attr-defined]
    if why == "money":
        memory.town.balance.minutes, memory.town.balance.spent = 4.0, 8_000.0
    elif why == "deaths":
        memory.training.died["弓箭＋丙地"] = [0, 0]
        town.world.hurt_to(0)
    elif why == "deaths elsewhere":
        # Of a quest, within this hour.
        memory.deaths += [0, 0]
        town.world.hurt_to(0)
        await town.until(lambda: town.world.me.map != FIELD)
        await town.until(lambda: "巡邏" in town.last.reason)
        assert town.controller.view().profile_name == here.name and not memory.training.rests.levels()
        return
    else:
        await town.until(lambda: len(town.sent(ActionKind.ATTACK)) > 8)
        assert town.controller.view().profile_name == here.name
        return
    await town.until(lambda: town.controller.view().profile_name == earner.name)
    assert memory.training.rests.levels() == {"弓箭＋丙地": 85 if why == "money" else 83}


async def test_a_money_ground_that_brings_none_is_left_for_the_safer_one() -> None:
    """Seen live: a knight of level 82 in what the shops sell lost 22,000 Zeny an hour to the otters, with 50,000."""
    here, safer = named(f"弓箭{EARNING}", FIELD), named(f"弓箭{SAFE}", SPARE)
    assert here.training is not None
    ways = {"bow": (*here.training.stages["bow"], Stage(0, 0, f"弓箭{SAFE}", "洞穴"))}
    here, safer = (replace(p, training=replace(p.training, stages=ways)) for p in (here, safer) if p.training)

    def begins(world: TownWorld) -> None:
        grown(120)(world)
        # For four hours like these: on any other ground that would do.
        world.me = replace(world.me, zeny=25_000)

    town = await Town(begins, profile=here, loader=Shelf(**{here.name: here, safer.name: safer})).begin()
    await town.until(lambda: bool(town.sent(ActionKind.ATTACK)))
    memory = town.controller._planner._memory  # type: ignore[attr-defined]
    # It wanted to go to "丙地" first, which is not on the shelf.
    memory.training.rests.put_off("弓箭＋丙地", level=130)
    memory.training.refused_until_ms = 0
    memory.town.last_trip, memory.town.unmended = None, Rests()
    memory.town.balance.minutes, memory.town.balance.spent = 20.0, 20 * 100.0
    await town.until(lambda: town.controller.view().profile_name == safer.name)
    assert memory.training.rests.levels() == {"弓箭＋丙地": 130, f"弓箭{EARNING}": 123}


async def test_a_step_that_costs_money_leads_to_the_money_ground_not_to_the_step_before() -> None:
    """Seen live: a smith and a monk of level 80 paid for one step of the route after the other."""
    here, safer = plan("弓箭2", FIELD, **ENDLESS), plan(f"弓箭{SAFE}", SPARE, **ENDLESS)
    assert here.training is not None and safer.training is not None
    ways = {
        "bow": (Stage(1, 60, "弓箭1", "甲地"), Stage(60, 276, "弓箭2", "乙地"), Stage(0, 0, f"弓箭{SAFE}", "洞穴")),
    }
    here, safer = (replace(p, training=replace(p.training, stages=ways)) for p in (here, safer) if p.training)

    def begins(world: TownWorld) -> None:
        grown(82)(world)
        world.me = replace(world.me, zeny=9_000)

    town = await Town(begins, profile=here, loader=Shelf(**{here.name: here, safer.name: safer})).begin()
    await town.until(lambda: bool(town.sent(ActionKind.ATTACK)))
    memory = town.controller._planner._memory  # type: ignore[attr-defined]
    memory.town.balance.minutes, memory.town.balance.spent = 4.0, 8_000.0
    await town.until(lambda: town.controller.view().profile_name == safer.name)
    assert memory.training.costly == {"弓箭2"} and memory.training.rests.levels() == {"弓箭2": 85}


@pytest.mark.parametrize(
    ("level", "zeny", "now", "costly", "costs"),
    [
        (82, 9_000, 0, {"弓箭3"}, True),
        (82, 9_000, 0, {"弓箭2"}, True),
        (82, 9_000, 0, set(), False),
        (82, 9_000, 500, {"弓箭3"}, True),
        (82, 90_000, 50, {"弓箭3"}, True),
        (82, 90_000, 500, {"弓箭3"}, False),
        (50, 9_000, 0, {"弓箭3"}, False),
    ],
    ids=["left", "the one below", "left for deaths", "still poor", "too soon", "again", "not for our level"],
)
def test_how_long_a_step_that_costs_money_is_left(
    monkeypatch: pytest.MonkeyPatch, level: int, zeny: int, now: int, costly: set[str], costs: bool
) -> None:
    monkeypatch.setattr(routes.goods, "is_well_off", lambda _: zeny > 50_000)
    stages = (Stage(1, 40, "弓箭1", "甲"), Stage(40, 60, "弓箭2", "乙"), Stage(60, 276, "弓箭3", "丙"))
    seen = SimpleNamespace(costly=costly, rests=Rests({name: Rest(until_ms=100) for name in costly}))
    s: Any = SimpleNamespace(memory=SimpleNamespace(training=seen), now=now)
    assert routes._costs(s, stages, 0 if level > 60 else 1, level) is costs


@pytest.mark.parametrize(
    ("level", "hard", "end"),
    [
        (82, {}, SAFE),
        (100, {}, EARNING),
        (82, {SAFE: 85}, EARNING),
        (120, {EARNING: 123}, SAFE),
        (123, {EARNING: 123}, EARNING),
    ],
)
def test_the_safer_money_ground_comes_first_until_the_gear_is_good(level: int, hard: dict[str, int], end: str) -> None:
    stages = tuple(Stage(0, 0, f"弓箭{each}", each) for each in (EARNING, SAFE))
    # What we are is not told yet, so nothing can be reckoned (test_town_earning has the other case).
    s: Any = SimpleNamespace(
        is_too_hard=lambda step, now: now < {f"弓箭{e}": n for e, n in hard.items()}.get(step, 0),
        config=SimpleNamespace(when_poor=WhenPoor()),
        profile=SimpleNamespace(training=None),
        me=SelfState(),
        known={},
        frame=SimpleNamespace(unread=(), bag=()),
    )
    found = _earner(s, stages, level)
    assert found is not None and found.name == f"弓箭{end}"


def seconds_on_foot(bag: tuple[tuple[int, int], ...], *, zeny: int, brought: float, minutes: float = 20.0) -> float:
    frame = TownWorld(now_ms=0, seed=1).frame(0)
    items = tuple(replace(new_item(at, JELLOPY, amount), item_id=item_id) for at, (item_id, amount) in enumerate(bag))
    town = SimpleNamespace(balance=Balance(minutes=minutes, brought=brought))
    s = SimpleNamespace(
        frame=replace(frame, bag=items),
        me=SimpleNamespace(zeny=zeny),
        where=lambda *_: None,
        config=ConfigFile(),
        memory=SimpleNamespace(town=town, quest=SimpleNamespace(foe=None, sought=frozenset())),
    )
    return 0.0 if escape._flies_for_nothing(cast(Any, s)) else escape._a_wing_pays_after(cast(Any, s))


def test_a_wing_is_used_for_the_search_when_walking_on_costs_more() -> None:
    wing = ((601, 30),)
    # 1,000 Zeny a minute: a wing for 250 is worth fifteen seconds.
    assert seconds_on_foot(wing, zeny=20_000, brought=20_000) == 15
    assert seconds_on_foot(wing, zeny=20_000, brought=200_000) == 1.5
    assert seconds_on_foot(wing, zeny=20_000, brought=0) == 20
    assert seconds_on_foot(wing, zeny=20_000, brought=0, minutes=1) == 8
    assert seconds_on_foot(wing, zeny=500_000, brought=0) == 0
    assert seconds_on_foot((*wing, (FREE_FLY_WING, 1)), zeny=0, brought=0) == 0, "those of the academy cost nothing"


def test_money_that_goes_fast_is_noticed_before_ten_minutes_are_over() -> None:
    town = SimpleNamespace(balance=Balance(minutes=4.0, spent=9_000.0))
    s = SimpleNamespace(
        memory=SimpleNamespace(town=town),
        frame=SimpleNamespace(bag=()),
        me=SimpleNamespace(zeny=15_000),
        config=ConfigFile(),
    )
    with pytest.MonkeyPatch.context() as patch:
        patch.setattr(routes.goods, "worth", lambda _: 15_000)
        assert routes._loses_money(cast(Any, s))
        patch.setattr(routes.goods, "worth", lambda _: 50_000)
        assert not routes._loses_money(cast(Any, s))
        # The knight with 12,000 gone in two minutes and 38,000 left.
        town.balance = Balance(minutes=2.1, spent=12_000.0)
        patch.setattr(routes.goods, "worth", lambda _: 38_000)
        assert routes._loses_money(cast(Any, s))


def test_a_speed_potion_is_paid_for_over_the_half_hour_that_it_lasts() -> None:
    world, balance = TownWorld(now_ms=0, seed=1), Balance()
    price = PAYS[AWAKENING] * 2
    for minutes, left in ((0, 1), (1, 0), (2, 0), (4, 0)):
        bag = (replace(new_item(1, JELLOPY, 1), item_id=AWAKENING),) if left else ()
        balance.see(replace(world.frame(0), now_ms=minutes * 60_000, bag=bag))
    assert 0 < balance.spent < price * 3.1 / BOOST_MIN


@pytest.mark.parametrize(
    ("purse", "bank", "goal", "over"), [(73, 0, 60, 13), (50, 20, 60, 10), (59, 0, 60, None), (9, 0, 0, None)]
)
def test_what_is_over_the_goal_may_be_spent(purse: int, bank: int, goal: int, over: int | None) -> None:
    s = SimpleNamespace(
        me=SimpleNamespace(zeny=purse, bank=bank), config=SimpleNamespace(goal=SimpleNamespace(zeny=goal))
    )
    assert stock.over_the_goal(cast(Any, s)) == over
