"""The training route: which step, the way to its map, and what happens when it is too hard."""

from __future__ import annotations

from dataclasses import replace
from pathlib import Path
from types import SimpleNamespace
from typing import Any, cast

import pytest
from test_town_jobs import Shelf, novice
from town_fakes import Town

from ro_agent.behavior import routes
from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.memory import Memory, TrainingMemory
from ro_agent.behavior.planner import RulePlanner
from ro_agent.behavior.routes import TOO_OFTEN_DRY
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import goods
from ro_agent.config.models import Supply, WhenPoor
from ro_agent.config.profile import ConfigError, LoadedProfile, Problem
from ro_agent.config.route_layer import layers
from ro_agent.config.routes import (
    EARNING,
    EASY,
    MONEY,
    SAFE,
    STRANDED,
    Stage,
    TooHard,
    Training,
    fitting,
    read,
    step_of,
    training,
)
from ro_agent.engine.ports import Command, CommandKind, PlanContext
from ro_agent.engine.types import ActionKind, Mode, RunState, SkillState, SkillTarget
from ro_agent.rules.needs_table import AMMO
from ro_agent.sources.mock_town import (
    ARROW,
    FIELD,
    JELLOPY,
    SPARE,
    TOWN,
    WHITE_POTION,
    TownWorld,
    demo_profile,
    new_item,
)

PRESETS = Path(__file__).resolve().parents[3] / "presets"
STAGES = (Stage(1, 40, "弓箭1", "甲地"), Stage(40, 60, "弓箭2", "乙地"), Stage(60, 90, "弓箭3", "丙地"))


def plan(current: str | None, map_name: str = FIELD, **config: Any) -> LoadedProfile:
    area = {"map": map_name, "waypoints": [[300, 200], [320, 200]] if map_name == SPARE else [[155, 190], [175, 180]]}
    profile = demo_profile(mode="active", lock_map=area, **config)
    jobs = dict.fromkeys(range(30), "bow")
    name = "全自動" + (f"＠{current}" if current else "")
    return replace(profile, name=name, training=Training("全自動", current, jobs, {"bow": STAGES}))


def below(levels: dict[str, int]) -> TooHard:
    return lambda step, level: level < levels.get(step, 0)


def grown(level: int) -> Any:
    def change(world: TownWorld) -> None:
        world.me = replace(world.me, base_level=level)

    return change


def test_what_was_too_hard_in_the_last_life_says_nothing_about_this_one() -> None:
    """After a rebirth the harder maps came one to three levels late, for the deaths of level 60."""
    town = Town(grown(99), profile=plan("弓箭3"))
    planner, world = town.controller._planner, town.world
    assert isinstance(planner, RulePlanner)

    def see(number: int) -> TrainingMemory:
        planner.plan(PlanContext(world.frame(number), plan("弓箭3"), (), Mode.ACTIVE, 0, {}))
        return planner._memory.training

    known = see(1)
    known.rests.put_off("弓箭2", until_ms=1, level=60)
    known.costly = {"弓箭2"}
    world.me = replace(world.me, base_level=98)
    assert see(2).rests.of, "a level more or less is no new life"
    world.me = replace(world.me, base_level=1)
    known = see(3)
    assert not known.rests.of and not known.costly


def test_below_the_first_step_there_is_the_ground_of_the_novices() -> None:
    known = read(PRESETS)
    for route in (r for r in known if r.mode == "solo"):
        stages = training("甲", None, {1: (route,)}, known).of_job(1)
        assert fitting(stages, 1) is not None
        if route.steps[0].map == "prt_fild08":
            continue
        first, second = stages[:2]
        assert first.name.endswith(EASY) and fitting(stages, 1, below({second.name: 2})) == first
        found = step_of(known, first.name)
        assert found is not None and found[0] is route and found[1].map == "prt_fild08"
        assert found[1].ammo == route.steps[0].ammo


def test_the_step_goes_by_the_level() -> None:
    assert [fitting(STAGES, level) for level in (1, 39, 40, 89)] == [STAGES[0], STAGES[0], STAGES[1], STAGES[2]]
    assert fitting(STAGES, 90) is None and fitting((), 5) is None
    assert (
        fitting(STAGES, 61, below({"弓箭3": 63})) == STAGES[1]
        and fitting(STAGES, 63, below({"弓箭3": 63})) == STAGES[2]
    )
    assert fitting(STAGES, 61, below({"弓箭3": 63, "弓箭2": 63})) == STAGES[0]


async def test_the_step_is_chosen_before_anything_else() -> None:
    first = plan("弓箭1")
    town = await Town(grown(20), profile=plan(None, SPARE), loader=Shelf(**{first.name: first})).begin()
    await town.until(lambda: bool(town.sent(ActionKind.ATTACK)))
    assert town.controller.view().profile_name == "全自動＠弓箭1" and town.world.me.map == FIELD
    assert not town.sent(ActionKind.NAVIGATE), "nowhere near the map of the plan without a step"


async def test_a_plan_that_goes_on_with_itself_after_the_job_change_is_in_use_already() -> None:
    """Seen as another plan than 全自動＠弓箭1, it was loaded again and again, each time with a trip to town."""
    first = plan("弓箭1", job_change=[{"to": "弓箭手", "then": "全自動"}])
    shelf = Shelf(**{first.name: first, "全自動": plan(None)})

    def archer(world: TownWorld) -> None:
        world.me = replace(world.me, base_level=20, job_id=3)

    town = await Town(archer, profile=first, loader=shelf).begin()
    await town.until(lambda: len(town.sent(ActionKind.ATTACK)) >= 3)
    assert not shelf.asked and town.controller.view().profile_name == first.name


async def test_with_a_new_level_by_way_of_the_town_to_the_next_map() -> None:
    second = plan("弓箭2", SPARE)
    town = await Town(grown(39), profile=plan("弓箭1"), loader=Shelf(**{second.name: second})).begin()
    await town.until(lambda: bool(town.sent(ActionKind.ATTACK)))
    assert town.controller.view().profile_name == "全自動＠弓箭1"
    town.world.me = replace(town.world.me, base_level=40)
    maps: list[str | None] = []

    def there() -> bool:
        if not maps or maps[-1] != town.world.me.map:
            maps.append(town.world.me.map)
        return town.world.me.map == SPARE

    await town.until(there)
    assert town.controller.view().profile_name == "全自動＠弓箭2" and TOWN in maps, maps
    assert town.state is RunState.RUNNING, town.why


async def test_no_step_for_the_level_is_told() -> None:
    town = await Town(grown(95), profile=plan(None), loader=Shelf()).begin()
    await town.until(lambda: False)
    assert town.state is RunState.PAUSED and "Base 95" in town.why


async def test_a_step_that_does_not_load_is_told() -> None:
    town = await Town(grown(20), profile=plan(None), loader=Shelf()).begin()
    await town.until(lambda: False)
    assert town.state is RunState.PAUSED and "甲地" in town.why


@pytest.mark.parametrize("keeps_going", [True, False])
async def test_an_edit_that_is_wrong_only_with_the_step_leaves_the_settings_in_use(keeps_going: bool) -> None:
    """The plan alone was loaded instead, no step could be taken from it, and the hunt was over."""
    more = {"safety": {"keep_going": keeps_going}}
    here = plan("弓箭1", **more)
    shelf = Shelf(**{here.name: here, "全自動": plan(None, **more)})
    town = await Town(grown(20), profile=here, loader=shelf).begin()
    await town.until(lambda: town.controller.view().stats.kills >= 3)
    shelf.wrong[here.name] = ConfigError([Problem("「箭矢」的 min 150 比 keep 100 多")])
    town.controller.post(Command(CommandKind.RELOAD))
    kills = town.controller.view().stats.kills
    await town.until(lambda: town.controller.view().stats.kills >= kills + 3)
    view = town.controller.view()
    assert view.profile_name == here.name and view.config_errors == ("「箭矢」的 min 150 比 keep 100 多",)
    assert view.stats.kills >= kills + 3, town.why


async def test_one_death_leads_to_the_step_before_and_each_one_more_for_longer() -> None:
    """Every death costs experience."""
    easier, now = plan("弓箭1", **ENDLESS), plan("弓箭2", **ENDLESS)
    town = await Town(grown(41), profile=now, loader=Shelf(**{easier.name: easier, now.name: now})).begin()
    seen: TrainingMemory = town.controller._planner._memory.training  # type: ignore[attr-defined]
    level = 41
    for more in (1, 2, 3, 3):
        await town.until(lambda: "巡邏" in town.last.reason and town.controller.view().profile_name == now.name)
        assert (seen.stage, seen.level) == ("弓箭2", level)
        town.world.hurt_to(0)
        await town.until(lambda: town.controller.view().profile_name == easier.name)
        assert town.world.me.map in (TOWN, "prt_in") and seen.rests.levels() == {"弓箭2": level + more}
        await town.until(lambda: "巡邏" in town.last.reason)
        level += more
        town.world.me = replace(town.world.me, base_level=level)
    assert ARROW and town.state is RunState.RUNNING


@pytest.mark.parametrize(
    ("where", "counts"), [("ground", True), ("way out", True), ("town", False), ("way home", False)]
)
async def test_a_death_counts_for_the_ground_or_the_way_out_to_it(where: str, counts: bool) -> None:
    """Whoever was killed in town, or on another errand, found its ground too hard."""
    easier, now = plan("弓箭1", **ENDLESS), plan("弓箭2", SPARE, **ENDLESS)
    town = await Town(grown(41), profile=now, loader=Shelf(**{easier.name: easier, now.name: now})).begin()
    memory = town.controller._planner._memory  # type: ignore[attr-defined]
    await town.until(lambda: "巡邏" in town.last.reason and town.world.me.map == SPARE)
    if where != "ground":
        weight = town.world.me.weight
        town.world.me = replace(town.world.me, weight=town.world.me.max_weight)
        await town.until(lambda: town.world.me.map == FIELD)
        assert memory.town.trip is not None
        if where != "way home":
            await town.until(lambda: town.world.me.map == TOWN)
            town.world.me = replace(town.world.me, weight=weight)
        if where == "way out":
            await town.until(lambda: town.world.me.map == FIELD)
            assert memory.town.trip.now == "back"
    town.world.hurt_to(0)
    for _ in range(600):
        assert await town.controller.step()
    seen: TrainingMemory = memory.training
    assert town.controller.view().stats.deaths == 1 and bool(seen.rests.of) is counts, seen


@pytest.mark.parametrize("last", [True, False])
async def test_at_the_last_level_a_ground_is_tried_again_after_its_time(last: bool) -> None:
    """There is no next level to wait for: each death took a ground away for good, down to that of the novices."""
    easier, now = plan("弓箭1", **ENDLESS), plan("弓箭2", **ENDLESS)

    def begins(world: TownWorld) -> None:
        world.me = replace(world.me, base_level=45, base_exp_next=99_999_999 if last else 50_000)

    town = await Town(begins, profile=now, loader=Shelf(**{easier.name: easier, now.name: now})).begin()

    def hunts(name: str) -> bool:
        return "巡邏" in town.last.reason and town.controller.view().profile_name == name

    for rounds in (1, 2):
        await town.until(lambda: hunts(now.name), 4_000)
        town.world.hurt_to(0)
        await town.until(lambda: hunts(easier.name), 4_000)
        # Each time it takes as much longer.
        town.world.now_ms += (240 * rounds - 10) * 60_000
        town.world.bag = [replace(i, amount=900) if i.item_id == ARROW else i for i in town.world.bag]
        for _ in range(600):
            assert await town.controller.step()
        assert town.controller.view().profile_name == easier.name, "too soon"
        town.world.now_ms += 10 * 60_000
        if not last:
            for _ in range(600):
                assert await town.controller.step()
            assert town.controller.view().profile_name == easier.name, "that takes a level"
            return


async def test_the_map_never_changes_in_the_middle_of_a_hunt() -> None:
    """Whatever happens out there, with other settings the ground is another, and no way may lead to it."""
    first, second = plan("弓箭1", **ENDLESS), plan("弓箭2", SPARE, **ENDLESS)
    town = await Town(grown(39), profile=first, loader=Shelf(**{first.name: first, second.name: second})).begin()
    planner = town.controller._planner
    asked: list[tuple[str | None, bool, float]] = []
    real = planner.plan

    def plan_and_see(context: Any) -> Any:
        out = real(context)
        memory = planner._memory.town  # type: ignore[attr-defined]
        if out.profile is not None:
            asked.append((town.world.me.map, memory.trip is not None, town.world.me.weight or 0))
        return out

    planner.plan = plan_and_see  # type: ignore[method-assign]
    for turn in range(12):
        await town.until(lambda: "巡邏" in town.last.reason and town.controller._planner._memory.town.trip is None)  # type: ignore[attr-defined]
        # A level up, a death, and a road that is gone for a while, in turn.
        if turn % 3 == 0:
            town.world.me = replace(town.world.me, base_level=40 + turn)
        elif turn % 3 == 1:
            town.world.hurt_to(0)
            await town.until(lambda: bool(town.world.me.alive) and town.world.me.map != TOWN)
        else:
            town.world.give(JELLOPY, 250)
            town.world.me = replace(town.world.me, weight=(town.world.me.max_weight or 0) * 8 // 10)
            await town.until(lambda: town.world.me.map == TOWN)
    assert len(asked) >= 4
    assert all(where in (TOWN, "prt_in") and on_a_trip for where, on_a_trip, _ in asked), asked


async def test_a_better_map_waits_while_no_road_leads_home() -> None:
    """With the settings changed at once, two monsters were killed and then nothing for ever."""
    second = plan("弓箭2", SPARE, **ENDLESS)
    town = await Town(grown(39), profile=plan("弓箭1", **ENDLESS), loader=Shelf(**{second.name: second})).begin()
    await town.until(lambda: bool(town.sent(ActionKind.ATTACK)))
    town.world.links = {name: {} for name in town.world.links}
    town.world.bag = [i for i in town.world.bag if i.item_id != 602]
    town.world.me = replace(town.world.me, base_level=40)
    fought = []
    for _ in range(6):
        before = len(town.sent(ActionKind.ATTACK))
        for _ in range(1_500):
            await town.controller.step()
        fought.append(len(town.sent(ActionKind.ATTACK)) - before)
    assert town.controller.view().profile_name == "全自動＠弓箭1"
    assert sum(n > 0 for n in fought) >= 5, fought


ENDLESS = {"safety": {"keep_going": True, "on_death": "respawn"}}


@pytest.mark.parametrize("step", ["弓箭2", "弓箭1"])
async def test_who_dies_does_not_lie_there(step: str) -> None:
    """It lay dead for 5 to 15 minutes, also when an easier step could be chosen."""
    easier, now = plan("弓箭1", **ENDLESS), plan(step, **ENDLESS)
    level = 41 if step == "弓箭2" else 20
    town = await Town(grown(level), profile=now, loader=Shelf(**{easier.name: easier, now.name: now})).begin()
    lain = [0]

    async def die() -> None:
        await town.until(lambda: town.world.me.map == FIELD and bool(town.world.me.alive), 9_000)
        town.world.hurt_to(0)
        for _ in range(1_000):
            town.source.set_running(True)
            await town.controller.step()
            if town.world.me.alive:
                break
            lain[0] += 1

    for _ in range(3 if step == "弓箭1" else 1):
        await die()
    assert lain[0] < 300
    if step == "弓箭1":
        await town.until(lambda: town.world.me.map == FIELD and bool(town.sent(ActionKind.ATTACK)))
        return
    await town.until(lambda: town.controller.view().profile_name == easier.name)


async def test_a_ground_that_no_way_leads_to_is_left_for_another() -> None:
    """Else it stands in town and asks for the same way every five minutes, all night long."""
    nearer, now = plan("弓箭1", **ENDLESS), plan("弓箭2", SPARE, **ENDLESS)

    def cut_off(world: TownWorld) -> None:
        world.me = replace(world.me, base_level=41)
        world.links = {name: {to: at for to, at in ways.items() if to != SPARE} for name, ways in world.links.items()}

    town = await Town(cut_off, profile=now, loader=Shelf(**{nearer.name: nearer, now.name: now})).begin()
    await town.until(lambda: town.world.me.map == FIELD and bool(town.sent(ActionKind.ATTACK)))
    assert town.controller.view().profile_name == nearer.name


@pytest.mark.parametrize("level", [70, 95])
async def test_with_no_other_settings_to_be_had_the_old_ones_go_on(level: int) -> None:
    """70: the file of the next step cannot be read. 95: no step is made for that level."""
    now = plan("弓箭2", **ENDLESS)
    town = await Town(grown(level), profile=now, loader=Shelf(**{now.name: now})).begin()
    kills = []
    for _ in range(9_000):
        town.source.set_running(True)
        await town.controller.step()
        kills.append(town.controller.view().stats.kills)
    assert kills[-1] - kills[3_000] > 20, town.why
    # Stood for a minute every five minutes, to wait for them.
    waits = [decision.reason for decision in town.tape.decisions if decision.reason.startswith("等待換成")]
    assert len(waits) < 700
    # By where it is, not by the name that the step has in our files (弓箭3).
    assert set(waits) == ({"等待換成「丙地」"} if level == 70 else set())


async def test_a_new_level_as_the_trip_begins_makes_one_round_of_it() -> None:
    second = plan("弓箭2", SPARE)
    second.settings.items.supplies["白色藥水"] = Supply(min=5, keep=30, buy_to=40)
    town = await Town(grown(39), profile=plan("弓箭1"), loader=Shelf(**{second.name: second})).begin()
    await town.until(lambda: bool(town.sent(ActionKind.ATTACK)))
    memory = town.controller._planner._memory.town  # type: ignore[attr-defined]
    town.world.give(JELLOPY, 279 - town.world.has(JELLOPY))
    town.world.me = replace(town.world.me, weight=6_100, casting=True)
    # The way home waits for the end of a cast or a fight, and that end may bring the level.
    await town.until(lambda: memory.trip is not None and memory.trip.leaving)
    town.world.me = replace(town.world.me, base_level=40, casting=False)
    await town.until(lambda: town.world.me.map == SPARE and memory.trip is None)
    talks = [intent.label for intent in town.sent(ActionKind.DIALOG_TALK)]
    assert len(town.did(ActionKind.SHOP_SELL)) == 1 and talks.count("使用倉庫") == 1, talks


@pytest.mark.parametrize("listed", [True, False])
async def test_the_next_map_says_what_is_stored_and_bought(listed: bool) -> None:
    """Seen live: 721 fire arrows were put away for the old map, and 652 of them bought for the new one."""
    first, second = plan("弓箭1", **ENDLESS), plan("弓箭2", SPARE, **ENDLESS)
    for profile, most in ((first, 5), (second, 15)):
        profile.settings.items.supplies["白色藥水"] = Supply(min=0, keep=most, buy_to=most)
    if not listed:
        # Only the old map has it for sale; the bag of the new one starts empty all the same.
        items = second.settings.items
        items = items.model_copy(update={"sell_whitelist": [705]})
        second = replace(second, settings=second.settings.model_copy(update={"items": items}))
    town = await Town(grown(39), profile=first, loader=Shelf(**{second.name: second})).begin()
    await town.until(lambda: bool(town.sent(ActionKind.ATTACK)))
    memory = town.controller._planner._memory.town  # type: ignore[attr-defined]
    town.world.give(JELLOPY, 30)
    town.world.give(WHITE_POTION, 15 - town.world.has(WHITE_POTION))
    town.world.me = replace(town.world.me, base_level=40)
    await town.until(lambda: town.world.me.map == SPARE and memory.trip is None, 9_000)
    assert town.controller.view().profile_name == second.name
    stored = [row["item_id"] for row in town.did(ActionKind.STORAGE_PUT)]
    assert WHITE_POTION not in stored and JELLOPY not in stored
    assert town.world.has(JELLOPY) == 0 and len(town.did(ActionKind.SHOP_SELL)) == 1


async def test_what_the_player_says_on_the_trip_goes_before_the_list_of_the_last_map() -> None:
    first, second = plan("弓箭1", **ENDLESS), plan("弓箭2", SPARE, **ENDLESS)

    def says(**words: Any) -> LoadedProfile:
        items = second.settings.items.model_copy(update=words)
        return replace(second, settings=second.settings.model_copy(update={"items": items}))

    shelf = Shelf(**{second.name: says(sell_whitelist=[705])})
    town = await Town(grown(39), profile=first, loader=shelf).begin()
    await town.until(lambda: bool(town.sent(ActionKind.ATTACK)))
    memory = town.controller._planner._memory.town  # type: ignore[attr-defined]
    had = town.world.has(JELLOPY)
    town.world.me = replace(town.world.me, base_level=40)
    await town.until(lambda: memory.trip is not None and memory.trip.asked and JELLOPY in memory.trip.sells)
    shelf.profiles[second.name] = says(sell_whitelist=[705], sell_others=False, default_excess="keep")
    town.controller.post(Command(CommandKind.RELOAD))
    await town.until(lambda: town.world.me.map == SPARE and memory.trip is None, 9_000)
    assert town.world.has(JELLOPY) == had and not town.did(ActionKind.SHOP_SELL)


async def test_potions_gone_within_minutes_go_one_step_back_too() -> None:
    easier, now = plan("弓箭1"), plan("弓箭2")
    town = await Town(grown(41), profile=now, loader=Shelf(**{easier.name: easier, now.name: now})).begin()
    await town.until(lambda: bool(town.sent(ActionKind.ATTACK)))
    seen: TrainingMemory = town.controller._planner._memory.training  # type: ignore[attr-defined]
    seen.dry = TOO_OFTEN_DRY
    await town.until(lambda: town.controller.view().profile_name == easier.name)
    assert seen.rests.levels() == {"弓箭2": 42} and seen.dry == 0


@pytest.mark.parametrize(("zeny", "basic", "calls"), [(0, 1, False), (90, 5, False), (90, 6, True)])
async def test_a_new_character_goes_hunting_and_not_to_a_storage_that_is_closed_to_it(
    zeny: int, basic: int, calls: bool
) -> None:
    """Five new characters walked for two and a half minutes to be told so."""
    second = plan("弓箭2", SPARE)

    def new(world: TownWorld) -> None:
        world.me = replace(world.me, base_level=40, job_id=0, zeny=zeny, weight=300)
        world.bag = [i for i in world.bag if i.equipped]
        world.skills = [SkillState(1, basic, SkillTarget.SELF, "基本技能")]
        world.prices = {}

    town = await Town(new, profile=plan("弓箭1"), loader=Shelf(**{second.name: second})).begin()
    await town.until(lambda: town.world.me.map == SPARE and "巡邏" in town.last.reason)
    assert any(i.args.get("option") for i in town.sent(ActionKind.DIALOG_CHOOSE)) is calls
    if not zeny:
        assert {i.args["map"] for i in town.sent(ActionKind.NAVIGATE)} == {SPARE}, "nothing to be had in town"


async def test_without_the_money_for_a_wing_it_earns_it_near_the_town_first() -> None:
    """With 39 Zeny it went to Payon, and walked home from there for ten minutes to buy a wing."""
    stages = (Stage(0, 0, f"弓箭{EASY}", "南門"), *STAGES)
    items = {"supplies": {"蝴蝶翅膀": {"min": 1, "keep": 1, "buy_to": 3}}, "sell_whitelist": ["傑勒比結晶"]}

    def of(current: str | None, where: str) -> LoadedProfile:
        found = plan(current, where, items=items, **ENDLESS)
        assert found.training is not None
        return replace(found, training=replace(found.training, stages={"bow": stages}))

    near, far = of(f"弓箭{EASY}", FIELD), of("弓箭1", SPARE)

    def poor(world: TownWorld) -> None:
        world.me = replace(world.me, base_level=20, zeny=39)
        world.bag = [i for i in world.bag if i.equipped]

    town = await Town(poor, profile=of(None, SPARE), loader=Shelf(**{near.name: near, far.name: far})).begin()
    await town.until(lambda: bool(town.sent(ActionKind.ATTACK)))
    assert town.controller.view().profile_name == near.name
    for _ in range(500):
        await town.controller.step()
    assert town.world.me.map == FIELD and not town.sent(ActionKind.SHOP_BUY), "nothing to be had at home yet"
    town.world.me = replace(town.world.me, zeny=5_000)
    await town.until(lambda: town.world.me.map == SPARE)
    assert town.controller.view().profile_name == far.name


async def test_who_only_saves_up_hunts_one_step_below(monkeypatch: pytest.MonkeyPatch) -> None:
    """A hunter with Base 99 spent on potions in harboro2 what it got there, and never came to 1,285,000 Zeny."""
    monkeypatch.setattr(progress, "saving", lambda s: True)
    below = plan("弓箭2")
    town = await Town(grown(70), profile=plan(None, SPARE), loader=Shelf(**{below.name: below})).begin()
    await town.until(lambda: bool(town.sent(ActionKind.ATTACK)))
    assert town.controller.view().profile_name == below.name


@pytest.mark.parametrize(("job_level", "ground"), [(1, "弓箭2"), (19, "弓箭2"), (20, "弓箭3")])
async def test_who_has_a_new_job_and_no_skill_of_it_begins_lower(job_level: int, ground: str) -> None:
    """Seen live: a gunslinger of Base 87 and Job 1, four deaths and 535 potions in 25 minutes, and still Job 1."""

    def new(world: TownWorld) -> None:
        world.me = replace(world.me, base_level=87, job_id=3, job_level=job_level)

    right = plan(ground)
    town = await Town(new, profile=plan(None, SPARE), loader=Shelf(**{right.name: right})).begin()
    await town.until(lambda: bool(town.sent(ActionKind.ATTACK)))
    assert town.controller.view().profile_name == right.name


def test_without_a_wing_the_step_below_the_earner_is_that_of_the_level(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: a ninja of Base 80 and Job 3 with 3 Zeny, sent to the hunter flies again and again: the ground of the
    earner stands last, so what came before it was the hardest that is near."""
    monkeypatch.setattr(routes.goods, "no_wing_home", lambda s: True)
    stages = (*STAGES, Stage(0, 0, f"弓箭{EARNING}", "克魔島", map="cmd_fild04"))
    s = cast(Situation, SimpleNamespace(config=SimpleNamespace(when_poor=WhenPoor())))
    assert routes._earns_first(s, stages, stages[-1], STAGES[1], 45) == STAGES[1]
    assert routes._earns_first(s, stages, stages[2], STAGES[2], 65) == STAGES[2]


@pytest.mark.parametrize("why", ["saves", "throws", "full", "poor"])
async def test_who_only_saves_up_hunts_where_the_money_is(monkeypatch: pytest.MonkeyPatch, why: str) -> None:
    """The same for a ninja with 3 Zeny and no shuriken: it ran from the hunter flies, home, and to them again. And for
    an assassin cross 99/70 who had to wait fifty minutes for the guild, with nothing more to learn."""
    monkeypatch.setattr(progress, "saving", lambda s: why == "saves")
    monkeypatch.setattr(Situation, "nothing_to_throw", why == "throws")
    name = f"弓箭{EARNING}"
    stages = (*STAGES, Stage(0, 0, name, "斐揚洞穴"))

    def of(current: str | None, where: str) -> LoadedProfile:
        found = plan(current, where)
        assert found.training is not None
        return replace(found, training=replace(found.training, stages={"bow": stages}))

    earner, usual = of(name, FIELD), of("弓箭3", SPARE)
    shelf = Shelf(**{earner.name: earner, usual.name: usual})

    def change(world: TownWorld) -> None:
        grown(70)(world)
        if why == "poor":
            world.me = replace(world.me, zeny=1_800)
            world.bag = [i for i in world.bag if i.equipped]
        if why == "full":
            world.me = replace(world.me, base_exp_next=99_999_999, job_exp_next=999_999_999)

    town = await Town(change, profile=of(None, SPARE), loader=shelf).begin()
    await town.until(lambda: bool(town.sent(ActionKind.ATTACK)))
    assert town.controller.view().profile_name == earner.name


async def test_who_begins_to_save_in_the_field_goes_home_for_the_ground_with_the_money(
    monkeypatch: pytest.MonkeyPatch,
) -> None:
    """Seen live: a priest reached Job 50 in the field, and the rebirth's 1,285,000 Zeny were missing. The program broke
    off with an internal error each time it was safe, as the ground of who saves is no step for a level."""
    saving = [False]
    monkeypatch.setattr(progress, "saving", lambda s: saving[0])
    name = f"弓箭{EARNING}"
    stages = (*STAGES, Stage(0, 0, name, "斐揚洞穴"))

    def of(current: str, where: str) -> LoadedProfile:
        found = plan(current, where)
        assert found.training is not None
        return replace(found, training=replace(found.training, stages={"bow": stages}))

    earner, usual = of(name, SPARE), of("弓箭3", FIELD)
    shelf = Shelf(**{earner.name: earner, usual.name: usual})
    town = await Town(grown(70), profile=usual, loader=shelf).begin()
    await town.until(lambda: bool(town.sent(ActionKind.ATTACK)))
    saving[0] = True
    await town.until(lambda: town.controller.view().profile_name == earner.name)
    assert town.state is RunState.RUNNING


async def test_who_was_poor_goes_on_with_the_money_for_a_few_trips(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: an oboro 142/45 with 205 Zeny earned 150,000 among the sea otters, and never left them."""
    worth = [500]
    monkeypatch.setattr(goods, "worth", lambda s: worth[0])
    name = f"弓箭{EARNING}"
    stages = (*STAGES, Stage(0, 0, name, "斐揚洞穴"))

    def of(current: str | None, where: str) -> LoadedProfile:
        found = plan(current, where, **ENDLESS)
        assert found.training is not None
        return replace(found, training=replace(found.training, stages={"bow": stages}))

    earner, usual = of(name, FIELD), of("弓箭3", SPARE)
    shelf = Shelf(**{earner.name: earner, usual.name: usual})
    town = await Town(grown(70), profile=of(None, SPARE), loader=shelf).begin()
    await town.until(lambda: bool(town.sent(ActionKind.ATTACK)))
    assert town.controller.view().profile_name == earner.name
    # More than what sent us there, and not enough yet to stay away.
    worth[0] = 9_000
    for _ in range(300):
        await town.controller.step()
    assert town.controller.view().profile_name == earner.name
    worth[0] = 31_000
    await town.until(lambda: town.controller.view().profile_name == usual.name)
    assert town.state is RunState.RUNNING


async def test_what_the_trip_costs_does_not_lead_back_to_where_the_money_is(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: 30,230 Zeny in loot were enough to go, 19,701 after the shops were not: eight more minutes there."""
    worth = [500]
    monkeypatch.setattr(goods, "worth", lambda s: worth[0] if s.memory.town.trip is None else min(worth[0], 19_701))
    name = f"弓箭{EARNING}"
    stages = (*STAGES, Stage(0, 0, name, "斐揚洞穴"))

    def of(current: str | None, where: str) -> LoadedProfile:
        found = plan(current, where, **ENDLESS)
        assert found.training is not None
        return replace(found, training=replace(found.training, stages={"bow": stages}))

    earner, usual = of(name, FIELD), of("弓箭3", SPARE)
    town = await Town(
        grown(70), profile=of(None, SPARE), loader=Shelf(**{earner.name: earner, usual.name: usual})
    ).begin()
    await town.until(lambda: bool(town.sent(ActionKind.ATTACK)))
    assert town.controller.view().profile_name == earner.name
    worth[0] = 30_230
    await town.until(lambda: town.controller.view().profile_name == usual.name)
    assert town.state is RunState.RUNNING


GROUNDS = {
    "mage_fire": "pay_dun00",
    "mage_ice": "pay_dun00",
    "mage_soul": "pay_dun00",
    "sage_elemental": "pay_dun00",
    "sage_fist": "pay_dun00",
    "song_support": "cmd_fild04",
}


OTHERS_FOR_MONEY = {
    "pay_fild02", "gef_fild05", "pay_fild06", "pay_fild08", "mjolnir_01", "cmd_fild02", "ayo_dun01", "ayo_fild02",
    "xmas_dun01", "xmas_dun02",
}  # fmt: skip


def test_near_morocc_there_is_a_step_for_who_cannot_pay_the_way_home() -> None:
    known = read(PRESETS)
    route = next(r for r in known if r.key == "novice")
    stages = training("甲", None, {0: (route,)}, known).of_job(0)
    last, earner, saver, *others = stages[-3 - len(OTHERS_FOR_MONEY) :]
    assert {stage.map for stage in others} == OTHERS_FOR_MONEY
    for stage in others:
        found = step_of(known, stage.name)
        assert stage.name.endswith(SAFE) and found is not None and (found[0].key, found[1].map) == ("novice", stage.map)
        assert found[1].on_foot
    paid = step_of(known, earner.name)
    assert earner.name.endswith(EARNING) and paid is not None and paid[1].map == "cmd_fild04"
    # The money goes for no wings there but a few to get away with.
    way: Any = layers(*paid, follows=False)
    found_by = way["config"].entries["teleport_search"].value.entries["use_wings"].value
    wings = way["items"].entries["each"].value.entries[601].value.entries["buy_to"].value
    assert found_by.value is False and wings.value == 5
    priest = next(r for r in known if r.key == "acolyte_exorcist")
    safe = step_of(known, saver.name)
    assert saver.name.endswith(SAFE) and safe is not None and safe[1].map == "pay_dun00"
    marks = tuple(MONEY)
    alone = [stage for stage in training("甲", None, {8: (priest,)}, known).of_job(8) if stage.name.endswith(marks)]
    assert [stage.map for stage in alone] == ["pay_dun01", "pay_dun00"], "the others have nothing for its spells"
    undead = step_of(known, f"{priest.name}{EARNING}")
    assert undead is not None and undead[1].map == "pay_dun01", "its spells are for the undead only"
    mages = {r.key: step_of(known, f"{r.name}{EARNING}") for r in known if r.key in GROUNDS}
    grounds = {key: step[1].map for key, step in mages.items() if step is not None}
    assert grounds == GROUNDS, "otters break off what mages cast, and a bard calls the way to help 輔助 as the sages do"
    assert last.name.endswith(STRANDED) and all(fitting(stages, level) != last for level in range(1, 100))
    found = step_of(known, last.name)
    assert found is not None and (found[1].map, found[1].home) == ("moc_fild12", "moc_ruins")
    layer = layers(*found, follows=False)["config"]
    assert "save_map" in str(layer), "the wing that is bought there leads to Prontera"


@pytest.mark.parametrize("end", [EARNING, SAFE])
def test_who_saves_up_throws_no_kunai(end: str) -> None:
    known = read(PRESETS)
    kinds = {}
    for key in ("ninja_throw", "ninja_throw_4th", "bow"):
        route = next(r for r in known if r.key == key)
        found = step_of(known, f"{route.name}{end}")
        assert found is not None
        kinds[key] = {AMMO.get(item) for item, _, _ in found[1].ammo}
        assert found[1].ammo, "something to throw is left"
    assert kinds == {"ninja_throw": {"Shuriken"}, "ninja_throw_4th": {"Shuriken"}, "bow": {"Arrow"}}


async def test_who_is_stranded_earns_the_wing_where_it_is_and_goes_home_with_it() -> None:
    """A thief stood in the pyramid with 955 Zeny: the Kafra takes 1,200, a wing costs 1,000."""
    island, name = "moc_fild12", f"弓箭{STRANDED}"
    stages = (*STAGES, Stage(0, 0, name, "城南"))
    items = {"supplies": {"蝴蝶翅膀": {"min": 1, "keep": 1, "buy_to": 1}}, "sell_whitelist": ["傑勒比結晶"]}

    def of(current: str, where: str, **town: Any) -> LoadedProfile:
        found = plan(current, where, items=items, **{**ENDLESS, "town_service": {"save_map": TOWN, **town}})
        assert found.training is not None
        return replace(found, training=replace(found.training, stages={"bow": stages}))

    usual, poor = of("弓箭1", FIELD), of(name, island, enabled=False, save_map=TOWN)

    def lost(world: TownWorld) -> None:
        world.links["moc_prydb1"] = {island: (100, 100)}
        world.links[island] = {"moc_prydb1": (50, 50)}
        world.me = replace(world.me, map="moc_prydb1", cell=(45, 133), base_level=20, zeny=39, weight=300)
        world.bag = [i for i in world.bag if i.equipped]
        world.units = {}

    town = await Town(lost, profile=usual, loader=Shelf(**{usual.name: usual, poor.name: poor})).begin()
    await town.until(lambda: town.world.me.map == island)
    assert town.controller.view().profile_name == poor.name and town.state is RunState.RUNNING
    town.world.give(602, 1)
    await town.until(lambda: town.controller.view().profile_name == usual.name)
    await town.until(lambda: town.world.me.map in (TOWN, FIELD))
    assert [i.args["item_id"] for i in town.sent(ActionKind.USE_ITEM)] == [602]


async def test_the_fare_that_is_set_aside_does_not_turn_us_round() -> None:
    """The thief once more: to the storage with 955 Zeny for the Kafra, so no money, so first to the shop, and back."""

    def change(world: TownWorld) -> None:
        world.tells_limits = True
        world.me = replace(world.me, zeny=955, weight=(world.me.max_weight or 0) * 8 // 10)
        world.links["far"] = {FIELD: (100, 100)}
        world.links[FIELD]["far"] = (50, 50)
        world.me = replace(world.me, map="far", cell=(45, 133))
        world.units = {}

    profile = demo_profile(town_service={"min_zeny_reserve": 0, "save_map": TOWN, "max_fare": 2_000})
    town = await Town(change, profile=profile).begin()
    await town.until(lambda: town.world.me.map in (TOWN, "prt_in"))
    assert not town.sent(ActionKind.CANCEL_NAVIGATION)
    assert any(i.args["max_zeny"] for i in town.sent(ActionKind.NAVIGATE)), "or the scene shows nothing"


async def test_without_a_spell_it_begins_on_the_ground_of_the_novices() -> None:
    """A super novice starts at Base 45 and Job 1. In the Byalan dungeon it had not killed one thing after four minutes,
    its knife against sea anemones."""
    spell = "落雷凝聚"
    stages = (Stage(0, 0, f"弓箭{EASY}", "南門"), *STAGES)
    fight = {"preferred_distance": 6, "max_distance": 9, "basic_attack_fallback": True}

    def of(current: str | None, where: str) -> LoadedProfile:
        found = plan(current, where, combat=fight, attack_skills=[{"skill": 14}], **ENDLESS)
        assert found.training is not None
        return replace(found, training=replace(found.training, stages={"bow": stages}))

    near, far = of(f"弓箭{EASY}", FIELD), of("弓箭1", SPARE)

    def unlearned(world: TownWorld) -> None:
        world.me = replace(world.me, base_level=20, attack_range=1, map=TOWN, cell=(150, 60))
        world.skills, world.units = [], {}

    town = await Town(unlearned, profile=far, loader=Shelf(**{near.name: near, far.name: far})).begin()
    await town.until(lambda: town.world.me.map == FIELD and bool(town.sent(ActionKind.ATTACK)))
    assert town.controller.view().profile_name == near.name
    town.world.skills = [SkillState(14, 1, SkillTarget.ENEMY, spell, sp_cost=12, range_cells=9)]
    await town.until(lambda: town.world.me.map == SPARE)
    assert town.controller.view().profile_name == far.name


async def test_a_ground_chosen_by_other_settings_changes_when_there_is_no_spell_yet() -> None:
    """Seen live: a novice of Base 56 became a mage. Its own settings chose the beetles of Mjolnir on that trip, and
    only those of the new step told that nothing was learned to fight with. It died there, beating them with a rod."""
    easy = f"弓箭{EASY}"
    stages = (Stage(0, 0, easy, "南門"), *STAGES)
    casts = {"preferred_distance": 6, "max_distance": 9, "basic_attack_fallback": False}

    def of(current: str | None, where: str, **fight: object) -> LoadedProfile:
        found = plan(current, where, **fight, **ENDLESS)
        assert found.training is not None
        return replace(found, training=replace(found.training, stages={"bow": stages}))

    spells: dict[str, object] = {"combat": casts, "attack_skills": [{"skill": 14}]}
    near, far = of(easy, FIELD, **spells), of("弓箭1", SPARE, **spells)

    def changed(world: TownWorld) -> None:
        world.me = replace(world.me, base_level=20, attack_range=1, weight=9_000)
        world.skills = []

    # Home from the ground of a step that hits by hand, as the novices' does.
    first = of("弓箭2", FIELD)
    town = await Town(changed, profile=first, loader=Shelf(**{near.name: near, far.name: far})).begin()
    await town.until(lambda: town.controller.view().profile_name == near.name)
    assert not town.world.me.map == SPARE


@pytest.mark.parametrize("lacks", ["nothing_to_throw", "nothing_to_drink"])
async def test_who_begins_in_town_with_nothing_to_throw_earns_it_first(
    monkeypatch: pytest.MonkeyPatch, lacks: str
) -> None:
    """Seen live: only the settings of the step told that a ninja throws, and it was sent to the hunter flies."""
    monkeypatch.setattr(Situation, lacks, property(lambda s: s.profile.training.current is not None))
    name = f"弓箭{EARNING}"
    stages = (*STAGES, Stage(0, 0, name, "斐揚洞穴"))

    def of(current: str | None, where: str) -> LoadedProfile:
        found = plan(current, where, **ENDLESS)
        assert found.training is not None
        return replace(found, training=replace(found.training, stages={"bow": stages}))

    earner, usual = of(name, FIELD), of("弓箭3", SPARE)
    shelf = Shelf(**{earner.name: earner, usual.name: usual})
    town = await Town(grown(70), profile=of(None, SPARE), loader=shelf).begin()
    seen = set()
    await town.until(lambda: seen.add(town.controller.view().profile_name) or bool(town.sent(ActionKind.ATTACK)))
    assert usual.name in seen and town.controller.view().profile_name == earner.name


@pytest.mark.parametrize(
    ("zeny", "potions", "job_id", "lacks"),
    [(3, 0, 3, True), (3, 9, 3, True), (3, 10, 3, False), (1_500, 0, 3, False), (3, 0, 0, False)],
)
async def test_without_a_potion_and_the_money_for_one_there_is_nothing_to_drink(
    zeny: int, potions: int, job_id: int, lacks: bool
) -> None:
    def poor(world: TownWorld) -> None:
        world.me = replace(world.me, zeny=zeny, job_id=job_id)
        world.bag = [new_item(5, WHITE_POTION, potions)] if potions else []

    town = await Town(poor, profile=plan("弓箭2", recovery_items=[{"item": "白色藥水", "hp_below": "55%"}])).begin()
    context = PlanContext(town.world.frame(1), town.controller._profile, (), Mode.ACTIVE)
    assert Situation(context, Memory(), (), None, True).nothing_to_drink is lacks


async def test_before_a_step_is_chosen_nothing_is_known_of_the_way_a_job_fights() -> None:
    """The plan itself still has the settings of everybody: an archer's skills and distance. A swordman of Base 82 was
    sent to the novices by them, and a taekwon of Base 41."""
    easy = f"弓箭{EASY}"
    stages = (Stage(0, 0, easy, "南門"), *STAGES)
    fight = {"preferred_distance": 6, "max_distance": 9, "basic_attack_fallback": True}
    first = plan(None, FIELD, combat=fight, attack_skills=[{"skill": 14}], **ENDLESS)
    hits = {"preferred_distance": 1, "max_distance": 9, "basic_attack_fallback": True}
    found = {name: plan(name, where, combat=hits, **ENDLESS) for name, where in ((easy, FIELD), ("弓箭1", SPARE))}

    def with_easy(profile: LoadedProfile) -> LoadedProfile:
        assert profile.training is not None
        return replace(profile, training=replace(profile.training, stages={"bow": stages}))

    def fighter(world: TownWorld) -> None:
        world.me = replace(world.me, base_level=20, attack_range=1, map=TOWN, cell=(150, 60))
        world.skills = []

    shelf = Shelf(**{made.name: with_easy(made) for made in found.values()})
    town = await Town(fighter, profile=with_easy(first), loader=shelf).begin()
    await town.until(lambda: town.world.me.map == SPARE or bool(town.sent(ActionKind.ATTACK)))
    assert town.world.me.map == SPARE and shelf.asked == [found["弓箭1"].name]


@pytest.mark.parametrize("table", ["ONE_WAY", "LONG_WALK"])
async def test_the_only_wing_used_up_on_the_way_changes_the_choice(monkeypatch: pytest.MonkeyPatch, table: str) -> None:
    """Seen live: a mage flew home from its guild with it, went on to Ayothaya and stood there at Job 50."""
    monkeypatch.setattr(routes, table, {SPARE.casefold()})
    monkeypatch.setattr(Situation, "nothing_to_drink", False)
    items = {"supplies": {"蝴蝶翅膀": {"min": 1, "keep": 1, "buy_to": 1}}, "sell_whitelist": ["傑勒比結晶"]}
    stages = (replace(STAGES[0], map=FIELD), replace(STAGES[1], map=SPARE))

    def of(current: str, where: str) -> LoadedProfile:
        found = plan(current, where, items=items, **ENDLESS)
        assert found.training is not None
        return replace(found, training=replace(found.training, stages={"bow": stages}))

    near, far = of("弓箭1", FIELD), of("弓箭2", SPARE)
    # What the new ground needs leads to the shop once more.
    far.settings.items.supplies["白色藥水"] = Supply(min=1, keep=2, buy_to=2)

    def one_wing(world: TownWorld) -> None:
        world.me = replace(world.me, base_level=45, zeny=900, weight=6_100)
        world.bag = [i for i in world.bag if i.equipped]
        world.give(602, 1)
        world.prices = {504: 100, 602: 1_000}
        world.give(JELLOPY, 3)

    town = await Town(one_wing, profile=near, loader=Shelf(**{near.name: near, far.name: far})).begin()
    await town.until(lambda: town.controller.view().profile_name == far.name)
    town.world.bag = [i for i in town.world.bag if i.item_id != 602]
    await town.until(lambda: bool(town.sent(ActionKind.ATTACK)))
    assert town.controller.view().profile_name == near.name and town.world.me.map == FIELD


async def test_the_way_home_on_foot_is_gone_once_and_with_the_money_for_a_wing(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: Base 50 was enough to leave a dungeon on foot, seven minutes, with 3 Zeny and nothing to sell."""
    monkeypatch.setattr(Situation, "nothing_to_drink", False)
    items = {"supplies": {"蝴蝶翅膀": {"min": 1, "keep": 1, "buy_to": 1}}, "sell_whitelist": ["傑勒比結晶"]}

    def poor(world: TownWorld) -> None:
        world.me = replace(world.me, base_level=45, zeny=3, weight=1_000)
        world.bag = [i for i in world.bag if i.equipped]
        world.prices = {504: 100, 602: 1_000}
        world.give(JELLOPY, 3)

    low, high = plan("弓箭1", FIELD, items=items, **ENDLESS), plan("弓箭2", SPARE, items=items, **ENDLESS)
    town = await Town(poor, profile=low, loader=Shelf(**{low.name: low, high.name: high})).begin()
    await town.until(lambda: "巡邏" in town.last.reason)
    for _ in range(80):
        assert await town.controller.step()
    assert town.world.me.map == FIELD and town.controller.view().profile_name == low.name
    town.world.give(JELLOPY, 80)
    await town.until(lambda: town.controller.view().profile_name == high.name)


async def test_a_new_job_on_the_way_changes_the_choice() -> None:
    """Seen live: with the ground of a novice of Base 50 a merchant of Job 1 went out and died."""
    novices = (Stage(1, 40, "初心者1", "甲地"), Stage(40, 99, "初心者2", "乙地"))
    jobs, stages = {0: "new", 5: "bow"}, {"new": novices, "bow": STAGES}

    def of(current: str, potions: int) -> LoadedProfile:
        found = replace(plan(current, SPARE), training=Training("全自動", current, jobs, stages))
        found.settings.items.supplies["白色藥水"] = Supply(min=5, keep=potions, buy_to=potions)
        return found

    def new(world: TownWorld) -> None:
        world.me = replace(world.me, base_level=45, job_id=0, weight=6_100)

    first, chosen, right = of("初心者1", 15), of("初心者2", 30), of("弓箭2", 30)
    town = await Town(new, profile=first, loader=Shelf(**{chosen.name: chosen, right.name: right})).begin()
    await town.until(lambda: town.controller.view().profile_name == chosen.name)
    # On the way to the shop once more, for what that ground needs.
    town.world.me = replace(town.world.me, job_id=5)
    await town.until(lambda: town.world.me.map == SPARE and "巡邏" in town.last.reason)
    assert town.controller.view().profile_name == right.name


async def test_the_settings_of_the_new_job_say_what_is_stored() -> None:
    """Seen live: 500 arrows came with the bow, the settings of the novice put them away, and with the 36 that its last
    Zeny bought the archer went out."""
    jobs = {0: "new", 1: "bow"}
    stages = {"new": (Stage(1, 99, "初心者1", "甲地"),), "bow": STAGES}

    def of(current: str, potions: int) -> LoadedProfile:
        found = plan(current, job_change=[{"to": "劍士"}], **ENDLESS)
        found.settings.items.supplies["白色藥水"] = Supply(min=0, keep=potions, buy_to=potions)
        return replace(found, training=Training("全自動", current, jobs, stages))

    def new(world: TownWorld) -> None:
        novice()(world)
        world.me = replace(world.me, base_level=12)
        world._take(WHITE_POTION, world.has(WHITE_POTION))
        world.give(WHITE_POTION, 5)

    first, right = of("初心者1", 5), of("弓箭1", 15)
    town = await Town(new, profile=first, loader=Shelf(**{right.name: right})).begin()
    memory = town.controller._planner._memory.town  # type: ignore[attr-defined]
    await town.until(lambda: town.world.me.job_id == 1, 9_000)
    town.world.give(WHITE_POTION, 10)
    await town.until(lambda: memory.trip is None and town.world.me.map == FIELD, 9_000)
    assert town.controller.view().profile_name == right.name
    assert WHITE_POTION not in [row["item_id"] for row in town.did(ActionKind.STORAGE_PUT)]


@pytest.mark.parametrize(("reach", "missing"), [(1, True), (3, True), (5, False)])
def test_who_has_a_bow_needs_no_spell(reach: int, missing: bool) -> None:
    """Seen live: an archer of Base 56 and Job 1, bow in hand, was sent to the ground of the beginners."""
    fight = {"preferred_distance": 6, "max_distance": 9, "basic_attack_fallback": True}

    def change(world: TownWorld) -> None:
        world.me = replace(world.me, attack_range=reach)
        world.skills = []

    settings = plan("弓箭1", SPARE, combat=fight, attack_skills=[{"skill": 14}])
    frame = Town(change, profile=settings).world.frame(1)
    s = Situation(PlanContext(frame, settings, (), Mode.ACTIVE), Memory(), (), None, True)
    assert s.no_spell_yet is missing


@pytest.mark.parametrize(
    ("job", "known", "missing"),
    [(4046, (418, 419), False), (4046, (418,), True), (4046, (), True), (4049, (418, 419), True)],
)
def test_who_kicks_needs_no_spell(job: int, known: tuple[int, ...], missing: bool) -> None:
    """Seen live: a taekwon kid on its way to the soul linker stayed with the porings from Base 22 to 83."""
    fight = {"preferred_distance": 7, "max_distance": 9, "basic_attack_fallback": True}

    def change(world: TownWorld) -> None:
        world.me = replace(world.me, attack_range=1, job_id=job)
        world.skills = [SkillState(skill, 1, SkillTarget.SELF, "踢") for skill in known]

    kick = [{"skill": 419, "after_skill": 418}]
    settings = plan("弓箭1", SPARE, combat=fight, attack_skills=[{"skill": 14}], combo_skills=kick)
    frame = Town(change, profile=settings).world.frame(1)
    s = Situation(PlanContext(frame, settings, (), Mode.ACTIVE), Memory(), (), None, True)
    assert s.no_spell_yet is missing
