"""One map for ever: ``route: prt_fild08`` as the loader makes it, over several trips in the made-up world."""

from __future__ import annotations

from dataclasses import replace
from pathlib import Path

from town_fakes import Town

from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.plan_name import MARK, WITH
from ro_agent.config.profile import LoadedProfile, NameTable
from ro_agent.engine.types import ActionKind, RunState
from ro_agent.sources.mock_town import FIELD, JELLOPY, TOWN, demo_profile, new_item

PRESETS = Path(__file__).resolve().parents[3] / "presets"
STAGE = f"弓箭單人練功{WITH}{FIELD}"


def one_map(root: Path) -> LoadedProfile:
    """The training and the loot of the real plan, with the people and the walks of the made-up town."""
    file = root / "設定.yaml"
    file.write_text(f"plans:\n  甲: {{ route: {FIELD} }}\n", encoding="utf-8")
    real = FileProfileLoader(PRESETS, None, JsonCatalog.demo(), None, file).load(f"甲{MARK}{STAGE}")
    items = {
        "supplies": {"白色藥水": {"min": 5, "keep": 15, "buy_to": 20}},
        # Not the names: those are the few things that everybody sells. What the map brings has numbers.
        "sell_whitelist": [ref for ref in real.settings.items.sell_whitelist if isinstance(ref, int)],
    }
    assert JELLOPY in items["sell_whitelist"]
    small = demo_profile(items, mode="active")
    names = NameTable({**real.names.entries, **small.names.entries}, "mock-1")
    return replace(small, name=real.name, training=real.training, names=names)


async def test_trip_after_trip_on_the_same_map_whatever_the_level(tmp_path: Path) -> None:
    town = await Town(profile=one_map(tmp_path)).begin()
    earned = []
    for trip in range(1, 4):
        await town.until(lambda: town.world.me.map == TOWN, 9_000)
        await town.until(lambda n=trip: town.world.me.map == FIELD and len(town.did(ActionKind.SHOP_SELL)) >= n, 9_000)
        assert town.state is RunState.RUNNING, town.why
        assert not any(item.item_id == JELLOPY for item in town.world.bag), "what was farmed is sold"
        assert not any(item.item_id == JELLOPY for item in town.world.stored)
        earned.append(len(town.did(ActionKind.SHOP_SELL)))
        # Another bag full, and some levels more.
        town.world.bag.append(new_item(90 + trip, JELLOPY, 420))
        me = town.world.me
        town.world.me = replace(me, weight=(me.weight or 0) + 4_200, base_level=(me.base_level or 0) + 30)
    assert earned == [1, 2, 3]
    assert town.controller.view().profile_name == f"甲{MARK}{STAGE}"
