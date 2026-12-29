"""A pushcart is rented when a skill of the plan is of no use without one."""

from __future__ import annotations

from dataclasses import replace
from itertools import groupby

import pytest
from long_runs import SELLS, endless, play
from town_fakes import Town

from ro_agent.engine.types import ActionKind, RunState, SkillState, SkillTarget, TicketState
from ro_agent.sources.mock_town import BURNT_TREE, CART_FEE, JELLOPY, TRUNK, TownWorld, demo_profile, new_item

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


# What holds the goods: one of these without a result, and the client takes no other one.
MOVES = (
    ActionKind.CART_TAKE,
    ActionKind.CART_PUT,
    ActionKind.CART_TO_STORAGE,
    ActionKind.STORAGE_PUT,
    ActionKind.STORAGE_TAKE,
)


@pytest.mark.parametrize("when", ["after", "before"])
@pytest.mark.parametrize("lost", MOVES[:3])
async def test_a_move_without_a_result_does_not_keep_us_in_town(lost: ActionKind, when: str) -> None:
    """The line broke while the cart was being emptied: "waiting for the cart" for the rest of the night."""

    def loaded(world: TownWorld) -> None:
        world.has_cart = True
        world.me = replace(world.me, job_id=5, zeny=20_000)
        world.cart = [new_item(2, JELLOPY, 400), new_item(3, BURNT_TREE, 30)]
        world.give(TRUNK, 5)  # for the storage
        world.breaks_at = (lost, when)

    cut: list[int] = []

    def tick(now: int) -> None:
        if not town.world.connected:
            cut.append(now)
            if now - cut[0] > 2_000:
                town.world.reconnect()

    arrows = {"箭矢": {"min": 50, "keep": 900, "buy_to": 900}}
    items = {"supplies": arrows, "sell_whitelist": SELLS, "cart": {"enabled": True}, "potions": {"enabled": True}}
    town = await Town(loaded, profile=endless({**items, "default_excess": "store"})).begin()
    # The potions ride in the cart once it is known how fast they go.
    kills = await play(town, 8 if lost is ActionKind.CART_PUT else 3, tick)
    assert cut, "the order was never given"
    assert kills > 10, (town.why, town.last.reason)
    stood = max((len(list(same)), why) for why, same in groupby(d.reason for d in town.tape.decisions))
    assert stood[0] < 400, stood
    # Whether it went through is not known, so there is no second one: not of the same, and not of another kind.
    asked = [intent.kind for _, intent in town.tape.sent if intent.kind in MOVES]
    assert asked[-1] is lost
    town.world.reconcile(lost, TicketState.CONFIRMED if when == "after" else TicketState.REJECTED)
    await play(town, 3)
    assert len([1 for _, intent in town.tape.sent if intent.kind in MOVES]) > len(asked), "none for good"
