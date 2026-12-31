"""A town with a smith and a dealer in ore, and somebody who wears things that can be made better."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import replace
from typing import Any

import pytest
from town_fakes import Town

from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Situation
from ro_agent.config.gear_goals import Career, GearGoals, Goal, Way
from ro_agent.config.profile import LoadedProfile, Resolved
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import BagItem, Mode, RefineMaterial, RunState, ShopCost, ShopRow
from ro_agent.rules import refining
from ro_agent.rules.gear_table import GEAR
from ro_agent.sources.mock_smith import ELUNIUM, ELUNIUM_STONE, SHIRT
from ro_agent.sources.mock_town import (
    CATEGORIES,
    FIELD,
    INDOORS,
    NAMES,
    PLACES,
    WEIGHTS,
    WHITE_POTION,
    Npc,
    TownWorld,
    demo_profile,
    new_item,
    ore_dealer,
    refiner,
)

# Level 1, 2 and 3 of weapons, and what a knight wears. The mace is for swordmen, but not for a knight's skills.
BLADE, SCIMITAR, SWORD, BOOTS, MACE = 1107, 1113, 1129, 2405, 1507
GUARD, SHIELD = 2102, 2105
PHRACON, EMVERETARCON = 1010, 1011
SWORDMAN, KNIGHT = 1, 7
CATALOG = {BLADE: "刀刃", SCIMITAR: "彎刀", SWORD: "火焰劍", BOOTS: "長靴", MACE: "釘鎚", GUARD: "鐵盾", SHIELD: "鋼盾"}
ORES = {PHRACON: "強化武器金屬1", EMVERETARCON: "強化武器金屬2"}
SWAPS = (ShopRow(ELUNIUM, 0, "鋁", unit_weight=200, row=1, refine=0, cost=(ShopCost(ELUNIUM_STONE, 5, "鋁原石"),)),)


def make_known(monkeypatch: pytest.MonkeyPatch) -> None:
    for item_id, name in CATALOG.items():
        monkeypatch.setitem(NAMES, item_id, name)
        monkeypatch.setitem(WEIGHTS, item_id, GEAR[item_id].weight)
        monkeypatch.setitem(CATEGORIES, item_id, "equipment")
        monkeypatch.setitem(PLACES, item_id, GEAR[item_id].slots)
    for item_id, name in ORES.items():
        monkeypatch.setitem(NAMES, item_id, name)
        monkeypatch.setitem(WEIGHTS, item_id, 200)
    monkeypatch.setitem(PLACES, SHIRT, GEAR[SHIRT].slots)


def by_the_book(item: BagItem) -> tuple[RefineMaterial, ...]:
    steps, level = refining.steps_of(item.item_id), item.refine or 0
    if level >= len(steps):
        return ()
    return tuple(RefineMaterial(w.material, w.fee, w.chance // 100) for w in steps[level].ways)


def worn(index: int, item_id: int, refine: int = 0, **more: Any) -> BagItem:
    slots, print_ = GEAR[item_id].slots, f"{item_id}-{refine}"
    on = new_item(index, item_id, 1, equipped=True, worn_in=slots, damaged=False, refine=refine, **more)
    return replace(on, fingerprint=print_)


def plan(refine: dict[str, Any] | None = None, keep_going: bool = False, **items: Any) -> LoadedProfile:
    found = demo_profile(
        {
            "supplies": {"白色藥水": {"min": 5, "keep": 15, "buy_to": 20}},
            "sell_whitelist": ["傑勒比結晶"],
            "equipment": "store",
            "refine": {"enabled": True, **(refine or {})},
            **items,
        },
        combat={},
        town_service={"save_map": "prontera"},
        safety={"retry_times": 20, "keep_going": keep_going},
    )
    names: dict[tuple[str, int | str], Resolved] = {
        ("item", name): Resolved("resolved", item_id, name) for item_id, name in (CATALOG | ORES).items()
    }
    return replace(found, names=replace(found.names, entries={**found.names.entries, **names}))


def goal(item_id: int, level: int = 1, *ways: Way, **more: Any) -> Goal:
    """On the list of the career. Without a way it is one that we have already."""
    known = GEAR[item_id]
    about = {"level": level, "slot": known.slots & -known.slots, "slots": known.slots, "item": item_id}
    about |= {"name": CATALOG.get(item_id, "棉襯衫"), "jobs": frozenset({SWORDMAN, KNIGHT}), "weapon": bool(known.kind)}
    return Goal(**about | {"holes": known.holes, "ways": ways} | more)


def with_list(found: LoadedProfile, *goals: Goal) -> LoadedProfile:
    career = Career(name="盧恩騎士", ids=frozenset({SWORDMAN, KNIGHT}), styles=(), goals=goals)
    return replace(found, gear_goals=GearGoals({career.name: career}))


def with_shop(found: LoadedProfile, goods: dict[int, int]) -> LoadedProfile:
    """Somebody in town sells this gear, at these prices."""
    where, config = f"{INDOORS} 172 130", found.settings.config
    town = config.town_service.model_copy(update={"gear_shops": [where], "goods": {where: goods}})
    config = config.model_copy(update={"town_service": town})
    return replace(found, settings=found.settings.model_copy(update={"config": config}))


def smithy(
    *found: BagItem,
    zeny: int = 200_000,
    stored: tuple[BagItem, ...] = (),
    job: int = KNIGHT,
    base_level: int = 78,
) -> Callable[[TownWorld], None]:
    def change(world: TownWorld) -> None:
        world.bag = [item for item in world.bag if item.category not in ("equipment", "ammo")]
        world.bag += found
        world.stored += stored
        # Too few potions: that is what the trip is for.
        world._take(WHITE_POTION, 9)
        weight = sum(item.amount * (item.unit_weight or 0) for item in world.bag)
        world.me = replace(world.me, job_id=job, base_level=base_level, zeny=zeny, ammo_item_id=0)
        world.me = replace(world.me, max_weight=30_000, weight=weight)
        world.prices |= {PHRACON: 200, EMVERETARCON: 1_000}
        for npc in world.npcs:
            npc.sells = npc.sells or (frozenset(world.prices.keys() - ORES.keys()) if npc.shop else npc.sells)
        ore = frozenset(ORES)
        world.npcs += [
            Npc(700, "精煉師", INDOORS, (63, 60), refiner),
            Npc(701, "礦石商人", INDOORS, (63, 69), ore_dealer, sells=ore, barter=SWAPS),
        ]
        world.smith.offers = by_the_book

    return change


async def round_trip(town: Town) -> None:
    await town.until(lambda: town.world.me.map != FIELD)
    await town.until(lambda: town.world.me.map == FIELD and town.world._goal is None, 12_000)
    assert town.state is RunState.RUNNING, town.why


def on_us(town: Town, item_id: int) -> BagItem:
    return next(item for item in town.world.bag if item.item_id == item_id and item.equipped)


def look(
    *bag: BagItem,
    refine: dict[str, Any] | None = None,
    items: dict[str, Any] | None = None,
    minutes: float = 60.0,
    sold: int = 0,
    goals: tuple[Goal, ...] = (),
    shop: dict[int, int] | None = None,
    **me: Any,
) -> Situation:
    """In town. Half an hour of hunting has brought 600,000 Zeny and cost 300,000."""
    found = with_list(plan(refine, **{"gear": {"enabled": True}, **(items or {})}), *goals)
    if sold:
        goods = {f"{INDOORS} 172 130": {SHIRT: sold}}
        town = found.settings.config.town_service.model_copy(update={"goods": goods})
        config = found.settings.config.model_copy(update={"town_service": town})
        found = replace(found, settings=found.settings.model_copy(update={"config": config}))
    if shop:
        found = with_shop(found, shop)
    world = Town(smithy(*bag, **({"zeny": 3_000_000} | me)), profile=found).world
    s = Situation(PlanContext(world.frame(1), found, (), Mode.ACTIVE), Memory(), (), None, True)
    s.memory.town.wardrobe = ()
    balance = s.memory.town.balance
    balance.minutes, balance.brought, balance.spent = minutes, 1_200_000.0, 600_000.0
    return s


def take_off(s: Situation, item_id: int) -> Situation:
    """The next look: this one has come off for the smith or for a card."""
    (item,) = (item for item in s.frame.bag if item.item_id == item_id and item.equipped)
    s.memory.town.anvil.off[item.index] = item.item_id, item.refine or 0, item.cards or ()
    bag = tuple(replace(one, equipped=False, worn_in=0) if one is item else one for one in s.frame.bag)
    s.context = replace(s.context, frame=replace(s.frame, bag=bag))
    s.known.clear()
    return s
