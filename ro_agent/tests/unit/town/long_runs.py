"""A run that is to go on whatever happens, for the tests of what once left one standing for good."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import replace
from typing import Any

from town_fakes import Town

from ro_agent.config.profile import LoadedProfile
from ro_agent.sources.mock_town import (
    ARROW,
    INDOORS,
    JELLOPY,
    RED_POTION,
    WHITE_POTION,
    TownWorld,
    demo_profile,
)

SHOP = f"{INDOORS} 126 76"
ARROWS = {"箭矢": {"min": 150, "keep": 1500, "buy_to": 1500}}
SELLS = ["傑勒比結晶"]


def endless(items: dict[str, Any] | None = None, **config: Any) -> LoadedProfile:
    town = {
        "goods": {SHOP: {RED_POTION: 10, WHITE_POTION: 1200, ARROW: 1}},
        "min_zeny_reserve": 0,
        **config.pop("town_service", {}),
    }
    wanted = items or {"supplies": ARROWS, "potions": {"enabled": True}, "sell_whitelist": SELLS}
    drinks = [{"item": "白色藥水", "hp_below": "55%"}, {"item": "紅色藥水", "hp_below": "70%"}]
    sits = {"enabled": True, "hp_enter": "45%", "hp_exit": "85%", "only_when_needed": True}
    safety = {"keep_going": True, "on_death": "respawn"}
    return demo_profile(
        wanted, town_service=town, recovery_items=drinks, sit_auto=sits, safety=safety, mode="active", **config
    )


def light(world: TownWorld) -> None:
    world._take(JELLOPY, 279)
    world.me = replace(world.me, weight=2_000)


async def play(town: Town, minutes: float, tick: Callable[[int], None] | None = None) -> int:
    """So long, whatever happens. How many monsters fell in the last half of it."""
    start, kills = None, []
    while start is None or town.tape.frames[-1].now_ms - start < minutes * 60_000:
        # The mock stands still while the run is paused; a game does not.
        town.source.set_running(True)
        await town.controller.step()
        if not town.tape.frames:
            continue
        start = town.tape.frames[-1].now_ms if start is None else start
        kills.append(town.controller.view().stats.kills)
        if tick is not None:
            tick(town.tape.frames[-1].now_ms - start)
    return kills[-1] - kills[len(kills) // 2]
