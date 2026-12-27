"""Situations for leaving the hunting ground: a full bag, a death, a leader who went on, a broken weapon."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

from ro_agent.sources.mock_party import Friend, Party
from ro_agent.sources.mock_scenarios import Scenario
from ro_agent.sources.mock_town import (
    BOW,
    FIELD,
    SPARE,
    SPARE_BOW,
    WEIGHTS,
    TownWorld,
    demo_profile,
    new_item,
    standard,
)
from ro_agent.sources.mock_world import ARROW, JELLOPY, WHITE_POTION, MockWorld

KNIGHT = 7
BREAKS_MS = 3_000


def _light(world: TownWorld, *, potions: int = 18, jellopies: int = 10, spare_bow: bool = False) -> None:
    """As in ``standard``, but with nothing to go to town for yet."""
    standard(world)
    world.bag = [
        new_item(2, BOW, 1, equipped=True, damaged=False, identified=True),
        new_item(3, ARROW, 900, equipped=True),
        new_item(4, WHITE_POTION, potions),
    ]
    if jellopies:
        world.bag.append(new_item(5, JELLOPY, jellopies))
    if spare_bow:
        world.bag.append(new_item(6, SPARE_BOW, 1, damaged=False, identified=True))
    world.me = replace(world.me, weight=sum(i.amount * WEIGHTS[i.item_id] for i in world.bag))


def _killed(world: TownWorld) -> None:
    _light(world, potions=7)
    for monster in world.monsters:
        # Only these: those that come up later are harmless again.
        monster.bite = (1_100, 1_200)

    def anger(_: MockWorld) -> None:
        for monster in world.monsters:
            monster.angry = True

    world.script = [(1_000, anger)]


def _with_leader(world: TownWorld) -> None:
    # One more kind of thing and the bag is full.
    _light(world, jellopies=0)
    leader = Friend(1, "隊長", KNIGHT, (163, 185), FIELD, leader=True)
    world.extras.append(Party([leader]))
    world.sight = 14
    world.bag.append(new_item(7, SPARE_BOW, 1, identified=False))
    world.monsters_of[SPARE] = [(130 + n, 1002, "波利", (358 + n, 204)) for n in range(3)]

    def leave(_: MockWorld) -> None:
        leader.map, leader.cell = SPARE, (362, 200)

    world.script = [(6_000, leave)]


def _breaks(world: TownWorld, *, spare: bool) -> None:
    _light(world, spare_bow=spare)
    world.script = [(BREAKS_MS, lambda _: world.break_weapon())]


def _breaks_with_spare(world: TownWorld) -> None:
    _breaks(world, spare=True)


def _breaks_without(world: TownWorld) -> None:
    _breaks(world, spare=False)


_SPARE: dict[str, Any] = {
    "equip_rules": [{"name": "備用弓", "right_hand": "組合弓", "when_weapon_broken": True}],
}


def _trip(name: str, description: str, build: Any, title: str, **config: Any) -> Scenario:
    return Scenario(name, description, build, replace(demo_profile(**config), name=title), TownWorld)


TRIPS: tuple[Scenario, ...] = (
    _trip("town", "滿重：回城存、賣、買，再走回練功圖", standard, "回城整補"),
    _trip("death-refit", "死亡：回儲存點、整補、走回去繼續打", _killed, "死亡後整補", safety={"on_death": "respawn"}),
    _trip(
        "leader-town",
        "跟隨隊長時背包滿了：回城整補後去隊長所在的地圖",
        _with_leader,
        "跟隨隊長整補",
        party_follow={"enabled": True, "leader_name": "隊長", "lost_leader_wait_sec": 20},
        loot={"min_free_slots": 95},
    ),
    _trip("spare-weapon", "武器損壞：換上備用武器繼續打", _breaks_with_spare, "備用武器", **_SPARE),
    _trip("broken-weapon", "武器損壞又沒有備用：回城修理再回來", _breaks_without, "修理武器", **_SPARE),
)
