"""The Kafra of a town on the way is paid when there is money for it (town_service.max_fare)."""

from __future__ import annotations

from dataclasses import replace

import pytest
from town_fakes import Town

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
