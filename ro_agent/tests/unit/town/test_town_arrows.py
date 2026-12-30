"""Loot becomes arrows when that is worth more than selling it, before any are bought."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import replace
from typing import Any

import pytest
from town_fakes import Town

from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import goods, storing
from ro_agent.behavior.town.arrows import NOTHING, Plan
from ro_agent.config.models import CraftArrows
from ro_agent.config.profile import LoadedProfile
from ro_agent.config.routes import Stage, Training
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, MakeList, Mode, RunState, SkillState, SkillTarget
from ro_agent.rules.arrow_table import ARROWS, BEST, BETTER, CRAFTS
from ro_agent.sources.mock_town import (
    ARROW,
    BURNT_TREE,
    CRAFTING,
    FIELD,
    FIRE_ARROW,
    JELLOPY,
    RED_BLOOD,
    TRUNK,
    TownWorld,
    demo_profile,
    new_item,
)

SKILL = SkillState(CRAFTING, 1, SkillTarget.SELF, "製作箭矢", 10, 0, 0, cast_ms=0, ready_at_ms=0)
SUPPLIES = {"火箭矢": {"min": 100, "keep": 1000, "buy_to": 1000}, "箭矢": {"min": 0, "keep": 1000, "buy_to": 1000}}


def archer(on: bool = True, items: dict[str, Any] | None = None, **config: Any) -> LoadedProfile:
    found = {"supplies": SUPPLIES, "sell_others": True, "craft_arrows": {"enabled": on}, **(items or {})}
    ammo = {"combat": {"preferred_distance": 6, "max_distance": 9, "auto_ammo": ["火箭矢", "箭矢"]}}
    return demo_profile(found, **{"safety": {"retry_times": 20}, **ammo, **config})


def loot(fire: int = 0, stored: dict[int, int] | None = None, **more: int) -> Callable[[TownWorld], None]:
    ids = {"blood": RED_BLOOD, "tree": BURNT_TREE, "trunk": TRUNK, "jelly": JELLOPY, "arrow": ARROW}

    def change(world: TownWorld) -> None:
        world.bag = [item for item in world.bag if item.item_id not in (ARROW, JELLOPY)]
        if fire:
            world.bag.append(new_item(9, FIRE_ARROW, fire, equipped=True))
        world.me = replace(world.me, ammo_item_id=FIRE_ARROW if fire else 0)
        world.bag += [new_item(20 + at, ids[name], n) for at, (name, n) in enumerate(more.items()) if n]
        world.stored += [new_item(20 + at, item, n) for at, (item, n) in enumerate((stored or {}).items())]
        world.skills.append(SKILL)
        world.prices[FIRE_ARROW] = 5
        world.pays |= {RED_BLOOD: 500, BURNT_TREE: 361, TRUNK: 30, ARROW: 0}
        world.me = replace(world.me, weight=sum(i.amount * (i.unit_weight or 0) for i in world.bag))

    return change


def planned(change: Callable[[TownWorld], None], profile: LoadedProfile | None = None) -> Plan:
    s = situation(change, profile)
    return goods.arrow_plan(s)


def situation(change: Callable[[TownWorld], None], profile: LoadedProfile | None = None) -> Situation:
    world = Town(change).world
    return Situation(PlanContext(world.frame(1), profile or archer(), (), Mode.ACTIVE), Memory(), (), None, True)


def bought(town: Town, item_id: int) -> int:
    return sum(
        row["amount"] for args in town.did(ActionKind.SHOP_BUY) for row in args["items"] if row["item_id"] == item_id
    )


def test_the_table() -> None:
    assert ARROWS[FIRE_ARROW].element == "Fire" and ARROWS[FIRE_ARROW].price == 5
    assert CRAFTS[BURNT_TREE] == ((FIRE_ARROW, 250),) and CRAFTS[RED_BLOOD] == ((FIRE_ARROW, 600),)
    assert BEST["pay_dun00"] == FIRE_ARROW
    # Oridecon and steel arrows in place of iron ones, holy ones in place of silver.
    assert BETTER[1770] == (1765, 1753) and BETTER[1751] == (1772,)
    assert all(ARROWS[arrow].price for arrow in BETTER) and all(
        not ARROWS[better].price for some in BETTER.values() for better in some
    )
    assert all(arrow in ARROWS for made in CRAFTS.values() for arrow, _ in made)


def test_as_many_as_are_shot() -> None:
    plan = planned(loot(fire=200, tree=30))
    # 800 are missing. Each piece makes 250 for which a shop asks 1,250 Zeny, and brings 361 itself.
    assert plan.now == {BURNT_TREE: 4} and plan.makes == {FIRE_ARROW: 1000}
    # 3,000 in all are planned ahead. The last 50 are not worth one more, so the others are sold.
    assert plan.later == {BURNT_TREE: 7}
    sold = {move.item.item_id: move.amount for move in goods.to_sell(situation(loot(fire=200, tree=30)))}
    assert sold == {BURNT_TREE: 19}
    stored = {move.item.item_id: move.amount for move in storing.to_store(situation(loot(fire=200, tree=30)))}
    assert stored == {BURNT_TREE: 7}


def test_loot_that_sells_for_more_is_sold() -> None:
    # A trunk makes 40 plain arrows of 1 Zeny and sells for 30.
    assert planned(loot(fire=200, trunk=10)) == NOTHING or not planned(loot(fire=200, trunk=10)).now
    assert goods.to_sell(situation(loot(fire=200, trunk=10)))[0].amount == 10


def test_ore_goes_out_of_the_bag_only() -> None:
    plan = planned(loot(fire=200, blood=5))
    # Two of them do; no more are kept for later than the storage takes anyway.
    assert plan.now == {RED_BLOOD: 2} and plan.later == {}
    s = situation(loot(fire=200))
    s.memory.town.stored = {RED_BLOOD: 9, BURNT_TREE: 9}
    assert goods.arrow_plan(s).fetch == {BURNT_TREE: 4}


def test_without_the_skill_or_the_switch_nothing_changes() -> None:
    def unlearned(world: TownWorld) -> None:
        loot(fire=200, tree=5)(world)
        world.skills.remove(SKILL)

    assert planned(unlearned) == NOTHING
    assert planned(loot(fire=200, tree=5), archer(on=False)) == NOTHING


def test_what_the_player_says_goes_first() -> None:
    assert not planned(loot(fire=200, tree=5), archer(items={"sell_whitelist": ["燃燒一半的木材"]})).now


def test_harder_arrows_of_the_same_element() -> None:
    iron = {"supplies": {1770: {"min": 100, "keep": 1000, "buy_to": 1000}}}
    profile = archer(items=iron, combat={"preferred_distance": 6, "auto_ammo": [1765, 1753, 1770]})
    world = Town(loot()).world
    # An old hilt: 1,000 oridecon arrows for 75 Zeny.
    world.bag.append(replace(new_item(30, TRUNK, 1), item_id=7022))
    s = Situation(PlanContext(world.frame(1), profile, (), Mode.ACTIVE), Memory(), (), None, True)
    assert goods.arrow_plan(s).now == {7022: 1}
    world.bag[-1] = replace(new_item(30, ARROW, 1000), item_id=1765)
    s = Situation(PlanContext(world.frame(1), profile, (), Mode.ACTIVE), Memory(), (), None, True)
    # With those in the bag no iron arrows are bought beside them.
    assert not [ware for ware in goods.to_buy(s) if ware[0] == 1770]


def test_loot_for_the_grounds_to_come() -> None:
    stages = (
        Stage(70, 80, "弓1", "", "gl_church"),
        Stage(80, 95, "弓2", "", "pay_dun00"),
        Stage(120, 140, "弓3", "", ""),
    )
    training = Training("自動", "弓1", {11: "bow"}, {"bow": stages})
    silver = {"supplies": {1751: {"min": 100, "keep": 1000, "buy_to": 1000}}}
    base = archer(items=silver, combat={"preferred_distance": 6, "auto_ammo": [1751]})
    plan = planned(loot(tree=20), replace(base, training=training))
    assert not plan.now and plan.later == {BURNT_TREE: 12}
    assert not planned(loot(tree=20), base).later


async def test_made_in_town_before_the_shop() -> None:
    town = await Town(loot(fire=400, tree=6, jelly=300), profile=archer()).begin()
    await town.until(lambda: bool(town.did(ActionKind.SHOP_SELL)))
    await town.until(lambda: town.world.me.map == FIELD and town.world._goal is None)
    assert town.state is RunState.RUNNING, town.why
    assert [args["item"] for args in town.did(ActionKind.MAKE)] == [BURNT_TREE] * 3
    # Fire arrows are full, the plain ones are bought.
    assert bought(town, FIRE_ARROW) == 0 and bought(town, ARROW) == 1000
    assert town.world.has(FIRE_ARROW) >= 1000 and town.world.has_stored(BURNT_TREE) == 3
    kinds = [kind for kind, _ in town.world.done if kind in (ActionKind.MAKE, ActionKind.SHOP_BUY)]
    assert kinds == [ActionKind.MAKE] * 3 + [ActionKind.SHOP_BUY]


async def test_out_of_the_storage() -> None:
    town = await Town(loot(fire=50, jelly=300, stored={BURNT_TREE: 9}), profile=archer()).begin()
    await town.until(lambda: bool(town.did(ActionKind.SHOP_BUY)))
    await town.until(lambda: town.world.me.map == FIELD and town.world._goal is None)
    assert len(town.did(ActionKind.MAKE)) == 4 and town.world.has_stored(BURNT_TREE) == 5
    assert bought(town, FIRE_ARROW) == 0 and town.state is RunState.RUNNING, town.why


@pytest.mark.parametrize("plain", [0, 1000])
async def test_in_the_field_before_the_last_one_is_gone(plain: int) -> None:
    town = await Town(loot(fire=CraftArrows().below - 1, tree=2, arrow=plain), profile=archer()).begin()
    await town.until(lambda: bool(town.did(ActionKind.MAKE)))
    assert town.world.me.map == FIELD and town.world.making is None
    kills = town.controller.view().stats.kills
    await town.until(lambda: town.controller.view().stats.kills >= kills + 3)
    # One is enough for now, and there was no way home for arrows.
    assert len(town.did(ActionKind.MAKE)) == 1 and not town.sent(ActionKind.NAVIGATE)
    assert town.state is RunState.RUNNING, town.why


async def test_no_list_comes() -> None:
    def broken(world: TownWorld) -> None:
        loot(fire=50, tree=6, jelly=300)(world)
        world.no_bench = True

    town = await Town(broken, profile=archer()).begin()
    await town.until(lambda: bought(town, FIRE_ARROW) > 0)
    await town.until(lambda: town.world.me.map == FIELD and town.world._goal is None)
    casts = [args for args in town.did(ActionKind.CAST_UNIT) if args["skill_id"] == CRAFTING]
    assert len(casts) == 3 and town.state is RunState.RUNNING, town.why


async def test_a_list_that_nobody_wants_is_closed() -> None:
    town = await Town(loot(fire=900, trunk=3), profile=archer()).begin()
    town.world.making = MakeList("arrow", (TRUNK,))
    await town.until(lambda: bool(town.did(ActionKind.MAKE_CANCEL)))
    assert town.world.making is None and not town.did(ActionKind.MAKE)
