"""A pushcart is rented when a skill of the plan is of no use without one."""

from __future__ import annotations

from town_fakes import Town

from ro_agent.engine.types import RunState, SkillState, SkillTarget
from ro_agent.sources.mock_town import CART_FEE, TownWorld, demo_profile

CART_REVOLUTION, PUSHCART = 153, 39


def merchant(world: TownWorld) -> None:
    world.has_cart = False
    world.skills += [
        SkillState(PUSHCART, 10, SkillTarget.PASSIVE, "手推車使用", 0, 0, 0),
        SkillState(CART_REVOLUTION, 1, SkillTarget.ENEMY, "手推車攻擊", 12, 1, 0),
    ]


async def test_it_is_rented_for_the_skill_that_needs_it() -> None:
    town = Town(merchant, profile=demo_profile(attack_skills=[{"skill": CART_REVOLUTION}]))
    await town.begin()
    money = town.world.me.zeny or 0
    await town.until(lambda: town.world.has_cart is True)
    assert town.state is RunState.RUNNING, town.why
    assert town.world.me.zeny is not None and town.world.me.zeny <= money - CART_FEE


async def test_nobody_goes_for_one_that_no_skill_needs() -> None:
    town = await Town(merchant).begin()
    for _ in range(600):
        await town.controller.step()
    assert town.world.has_cart is False
    assert town.state is RunState.RUNNING, town.why
