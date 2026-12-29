"""The Kafra of a town on the way is paid when there is money for it (town_service.max_fare)."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

import pytest
from town_fakes import Town

from ro_agent.behavior.memory import WAITING
from ro_agent.behavior.town import travel
from ro_agent.engine.types import ActionKind, Intent
from ro_agent.sources.mock_town import FIELD, TownWorld, demo_profile


@pytest.mark.parametrize(
    ("zeny", "most", "fare"),
    # 1,000 stay with us in this plan. Home we go by the Kafra when there is any money for her, else on foot.
    [(50_000, 2_000, 2_000), (50_000, 0, 0), (2_250, 2_000, 1_250), (1_500, 2_000, 0)],
)
async def test_what_a_trip_may_cost(zeny: int, most: int, fare: int) -> None:
    def far_off(world: object) -> None:
        world.me = replace(world.me, zeny=zeny, weight=(world.me.max_weight or 0) * 8 // 10)  # type: ignore[attr-defined]

    town = await Town(far_off, profile=demo_profile(town_service={"max_fare": most})).begin()
    await town.until(lambda: bool(town.sent(ActionKind.NAVIGATE)))
    assert town.world.me.map == FIELD
    assert town.sent(ActionKind.NAVIGATE)[0].args["max_zeny"] == fare


@pytest.mark.parametrize(
    "why", ["Busy: GPS：有其他對話視窗開著，GPS 已停止", "PendingReconciliation: operation t88 is still open"]
)
async def test_who_was_refused_for_something_else_still_pays_the_kafra(
    monkeypatch: pytest.MonkeyPatch, why: str
) -> None:
    refusals = [why]

    def far_off(world: TownWorld) -> None:
        world.me = replace(world.me, zeny=50_000, weight=(world.me.max_weight or 0) * 8 // 10)

    refused = TownWorld._why_refused

    def spoken_to(world: TownWorld, intent: Intent) -> str | None:
        return refusals.pop() if refusals and intent.kind is ActionKind.NAVIGATE else refused(world, intent)

    monkeypatch.setattr(TownWorld, "_why_refused", spoken_to)
    town = await Town(far_off, profile=demo_profile(town_service={"max_fare": 2_000})).begin()
    await town.until(lambda: len(town.sent(ActionKind.NAVIGATE)) == 2)
    assert [sent.args["max_zeny"] for sent in town.sent(ActionKind.NAVIGATE)] == [2_000, 2_000]


async def test_a_way_that_may_cost_waits_for_the_potion_drunk_before_it(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: the server never answered to the fruit eaten in the step before the warper. The client takes no way
    with a fare while that is open; twelve refusals in a second struck off both shops, and the Doram left the town
    without a wing home."""
    refusals: list[str] = []
    refused, begin = TownWorld._why_refused, TownWorld._begin

    def thirsty(world: TownWorld) -> None:
        world.me = replace(world.me, zeny=50_000, hp=(world.me.max_hp or 0) // 3)
        world.me = replace(world.me, weight=(world.me.max_weight or 0) * 8 // 10)

    def without_an_answer(world: TownWorld, order: Any) -> None:
        if order.intent.kind is ActionKind.USE_ITEM:
            world._leave_open(order)
        else:
            begin(world, order)

    def as_the_client(world: TownWorld, intent: Intent) -> str | None:
        drinks = any(o.intent.kind is ActionKind.USE_ITEM and o.ticket.state in WAITING for o in world._orders.values())
        if drinks and intent.kind is ActionKind.NAVIGATE and intent.args["max_zeny"]:
            refusals.append("PendingReconciliation: operation t88 is still open")
            return refusals[-1]
        return refused(world, intent)

    monkeypatch.setattr(TownWorld, "_begin", without_an_answer)
    monkeypatch.setattr(TownWorld, "_why_refused", as_the_client)
    town = await Town(thirsty, profile=demo_profile(town_service={"max_fare": 2_000})).begin()
    await town.until(
        lambda: ActionKind.NAVIGATE in {order.intent.kind for order in town.world._orders.values() if order.ticket.open}
    )
    assert town.sent(ActionKind.USE_ITEM)
    assert not refusals
    assert town.sent(ActionKind.NAVIGATE)[0].args["max_zeny"] == 2_000


@pytest.mark.parametrize(
    ("said", "told"),
    [
        ("GPS：出發，目的地 prt_in", ""),
        ("GPS：已抵達 prt_fild08", ""),
        ("GPS：外掛的行程已停止", ""),
        ("GPS：走向目的地", ""),
        (None, ""),
        ("GPS：卡普拉職員的車資超過上限，改走別的路", "卡普拉職員的車資超過上限，改走別的路"),
        ("GPS：走向prontera的出口", "走向普隆德拉（prontera）的出口"),
    ],
)
def test_the_gps_is_quoted_only_with_what_is_new(said: str | None, told: str) -> None:
    assert travel._news_of(said) == told
