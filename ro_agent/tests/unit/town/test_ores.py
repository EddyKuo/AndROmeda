"""A piece of the gear list that waits for the smith's ore (265 §5.28): the player is told what is missing, it is
fetched, and until then what was wanted before it will do."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

import pytest
import smithy
from smithy import EMVERETARCON, SCIMITAR, SWORD, goal, look, make_known, on_us, plan, round_trip, with_list, worn
from town_fakes import Town

from ro_agent.behavior import aims, outfit
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import forge, gear_goals, ores, storing
from ro_agent.config.gear_goals import Hunt, Prey, Way
from ro_agent.config.job_quests import JobQuest, Shop, from_data
from ro_agent.engine.play import Aim
from ro_agent.engine.types import ActionKind, BagItem, ShopCost, ShopRow
from ro_agent.sources.mock_smith import BLESSING, ELUNIUM, ELUNIUM_STONE, ORIDECON, ORIDECON_STONE, SHIRT
from ro_agent.sources.mock_smith import NAMES as SMITHS_NAMES
from ro_agent.sources.mock_town import INDOORS, TownWorld, new_item

ORE, ROUGH = SMITHS_NAMES[ORIDECON], SMITHS_NAMES[ORIDECON_STONE]
THERE, ELSEWHERE = f"{ORE}（時鐘塔）", f"{ROUGH}（原野）"
CHANGED = ShopRow(ORIDECON, 0, ORE, unit_weight=200, row=0, refine=0, cost=(ShopCost(ORIDECON_STONE, 5, ROUGH),))
LISTED = goal(SWORD, 30, refine=5, wear_at=5)
# The one in the hand is of the list as well.
BEFORE = goal(SCIMITAR)
SHOP = Shop(map=INDOORS, x=172, y=130, price=3_000, town="prontera", near=("prontera",))


@pytest.fixture(autouse=True)
def known(monkeypatch: pytest.MonkeyPatch) -> None:
    make_known(monkeypatch)


def waiting(refine: int = 0) -> BagItem:
    return replace(worn(71, SWORD, refine), equipped=False, worn_in=0)


def hunt(chance: float, hours: float = 20.0, place: str = "alde_dun03") -> Hunt:
    prey = (Prey(1209, 40, 2_000, 40, 50, chance),)
    return Hunt(map=place, prey=prey, kills_h=100, most_ms=round(hours * gear_goals.HOUR), flat=True)


def quest(name: str, item: int, count: int) -> JobQuest:
    place = {"map": "alde_dun03", "map_name": "時鐘塔", "hunt": [[1209, "龐克"]], "bosses": [], "waypoints": [[9, 9]]}
    step: dict[str, Any] = {"when": {"lacks": {str(item): count}}, "do": "gather", "key": "1"}
    step["items"] = [{"item": item, "name": SMITHS_NAMES[item], "count": count, "from": [place]}]
    row = {"job": f"piece:{name}", "name": name, "ids": [], "from": [], "zeny": 0, "quests": [], "keep": []}
    return from_data(row | {"weapon": None, "piece": item, "steps": [step]})


def seen(*bag: BagItem, ways: tuple[Way, ...] = (), goals: Any = (BEFORE, LISTED), **more: Any) -> Situation:
    s = look(worn(70, SCIMITAR), *bag, goals=goals, **{"base_level": 120} | more)
    lists = replace(s.profile.gear_goals, ores={ORIDECON: ways})
    lists = replace(lists, pieces={THERE: quest(THERE, ORIDECON, 5), ELSEWHERE: quest(ELSEWHERE, ORIDECON_STONE, 25)})
    s.context = replace(s.context, profile=replace(s.profile, gear_goals=lists))
    return s


def direct(chance: float = 100, **more: Any) -> Way:
    return Way(kind="drop", piece=THERE, hunt=hunt(chance, **more))


def rough(chance: float = 100) -> Way:
    return Way(kind="drop", piece=ELSEWHERE, hunt=hunt(chance), gives=(ORIDECON_STONE, 5))


# --- the reason ----------------------------------------------------------------------------------


@pytest.mark.parametrize(
    ("refine", "bag", "stored", "missing"),
    [(0, 0, 0, 5), (2, 0, 0, 3), (0, 2, 0, 3), (0, 2, 8, 2), (0, 0, 25, 0), (5, 0, 0, 0)],
)
def test_the_storage_is_told_what_is_missing(refine: int, bag: int, stored: int, missing: int) -> None:
    """Seen live: 「超過要帶的數量」, for the sword of the list of a Dragon Knight. Five rough ones make one."""
    held = [new_item(80, ORIDECON, bag)] if bag else []
    s = seen(waiting(refine), *held)
    s.memory.town.stored = {ORIDECON_STONE: stored}
    (sword,) = (one for one in storing.verdicts(s) if one.item.item_id == SWORD)
    assert sword.sell == 0
    why = f"要精煉到 +5 才穿，還缺{ORE} × {missing}，先存著"
    assert (sword.why == why) is bool(missing)
    assert (ores.why_put_by(s, waiting(refine)) == why) is bool(missing)


async def test_the_reason_stands_beside_the_way_into_the_storage() -> None:
    profile = with_list(plan(gear={"enabled": True}), BEFORE, LISTED)
    town = await Town(smithy.smithy(worn(70, SCIMITAR), waiting()), profile=profile).begin()
    await round_trip(town)
    (put,) = (one for one in town.sent(ActionKind.STORAGE_PUT) if one.args["item_id"] == SWORD)
    assert put.reason == f"要精煉到 +5 才穿，還缺{ORE} × 5，先存著"
    assert on_us(town, SCIMITAR) and not any(item.item_id == SWORD for item in town.world.bag)


@pytest.mark.parametrize(
    ("about", "care"),
    [({"refine": 9, "wear_at": 7}, {}), ({"refine": 5}, {}), ({"refine": 5, "wear_at": 5}, {"enabled": False})],
)
def test_ore_alone_would_not_help(about: dict[str, int], care: dict[str, Any]) -> None:
    """Only the player can allow it to be risked; it may be worn as it is; or nothing is refined."""
    s = seen(waiting(), goals=(BEFORE, goal(SWORD, 30, **about)), refine=care)
    assert ores.lacking(s, goal(SWORD, 30, **about)) is None


# --- from the dealer -----------------------------------------------------------------------------


async def test_rough_ore_out_of_the_storage_is_changed_for_it() -> None:
    """The dealer beside the smith takes five for one, and no Zeny (npc/re/merchants/barters/refine.yml)."""

    def change(world: TownWorld) -> None:
        stored = (replace(waiting(), index=3), new_item(90, ORIDECON_STONE, 20), new_item(91, ORIDECON, 1))
        smithy.smithy(worn(70, SCIMITAR), stored=stored)(world)
        for npc in world.npcs:
            npc.barter = (CHANGED,) if npc.barter else npc.barter

    town = await Town(change, profile=with_list(plan(gear={"enabled": True}), LISTED)).begin()
    await round_trip(town)
    await town.until(lambda: any(item.item_id == SWORD and item.equipped for item in town.world.bag), 200)
    assert on_us(town, SWORD).refine == 5 and town.world.has(ORIDECON) == 0


# --- what the player has locked --------------------------------------------------------------------


def locked(index: int, item_id: int, amount: int = 1) -> BagItem:
    return new_item(index, item_id, amount, favorite=True)


@pytest.mark.parametrize("item_id", [ORIDECON_STONE, ORIDECON, ELUNIUM, BLESSING])
@pytest.mark.parametrize("marked", [False, True])
def test_nothing_of_a_kind_that_is_locked_is_used(item_id: int, marked: bool) -> None:
    """966 R3-13. Also what lies in the storage: it would come to lie on the locked heap, and the smith takes from any
    of the kind (rathena pc_additem, clif_parse_refineui_refine)."""
    s = seen(new_item(80, item_id, 5, favorite=marked))
    s.memory.town.stored = {item_id: 10}
    assert ores.to_use(s, ores.everywhere(s), {})[item_id] == (0 if marked else 15)
    assert ores.to_use(s, ores.in_the_bag(s))[item_id] == (0 if marked else 5)


def test_a_blessing_that_is_locked_makes_no_try_safe() -> None:
    bag, care = (worn(71, SHIRT, 7), new_item(80, ELUNIUM, 9)), {"armour": 9, "beyond_safe": "no_break"}
    for blessing, tries in ((new_item(81, BLESSING, 1), 1), (locked(81, BLESSING), 0)):
        s = look(*bag, blessing, refine=care)
        assert len(forge.plan(s, ores.to_use(s, ores.in_the_bag(s)), 100_000).blows) == tries


async def test_nor_is_more_of_it_bought() -> None:
    """What is bought would lie on the locked heap as well: it would be bought again and again, and never struck."""
    bag = (worn(70, SCIMITAR), worn(71, SHIRT), locked(80, EMVERETARCON), new_item(81, ELUNIUM, 4))
    town = await Town(smithy.smithy(*bag), profile=plan()).begin()
    await round_trip(town)
    assert (on_us(town, SCIMITAR).refine, on_us(town, SHIRT).refine) == (0, 4)
    assert town.world.has(EMVERETARCON) == 1


async def test_nor_are_stones_changed_for_it() -> None:
    bag = (worn(71, SHIRT), locked(80, ELUNIUM), new_item(81, ELUNIUM_STONE, 20))
    town = await Town(smithy.smithy(*bag), profile=plan()).begin()
    await round_trip(town)
    assert on_us(town, SHIRT).refine == 0 and not town.did(ActionKind.BARTER_BUY)


@pytest.mark.parametrize(("kind", "way"), [(ORIDECON, "direct"), (ORIDECON, "rough"), (ORIDECON_STONE, "rough")])
def test_nor_does_anybody_hunt_for_it(kind: int, way: str) -> None:
    """The player reads why: it lies there, and is not taken."""
    ways = (direct() if way == "direct" else rough(chance=600),)
    assert gear_goals.plans(seen(waiting(), new_item(80, kind, 1), ways=ways))[0].way is not None
    (found,) = gear_goals.plans(seen(waiting(), locked(80, kind), ways=ways))
    assert found.way is None and f"{SMITHS_NAMES[kind]}你鎖定了，不會拿來用" in found.why


# --- the hunt ------------------------------------------------------------------------------------


@pytest.mark.parametrize(
    ("ways", "taken", "count"),
    [
        # 1 % of 100 kills an hour: five take five hours.
        ((direct(),), THERE, 5),
        # Too long for the file, or on a map that nobody has reckoned.
        ((direct(hours=4.0),), None, 0),
        ((direct(place="nowhere"),), None, 0),
        # The quicker one of two, whichever stands first. Of the rough ones five times as many are wanted.
        ((direct(), rough()), THERE, 5),
        ((direct(), rough(chance=600)), ELSEWHERE, 25),
        ((), None, 0),
    ],
)
def test_it_is_hunted_for_like_a_piece_of_the_list(ways: tuple[Way, ...], taken: str | None, count: int) -> None:
    s = seen(waiting(), ways=ways)
    s.memory.town.stored = {SWORD: 1}
    (found,) = gear_goals.plans(s)
    assert (found.way.piece if found.way is not None else None, found.count) == (taken, count)
    if taken is None:
        assert found.why.startswith(f"要精煉到 +5 才穿，還缺{ORE} × 5")


def test_only_as_much_as_the_smith_needs() -> None:
    s = seen(waiting(2), new_item(80, ORIDECON, 1), ways=(direct(),))
    s.memory.town.stored = {ORIDECON: 1}
    (found,) = gear_goals.plans(s)
    # One lies in the storage, and one is still missing for the third step.
    assert found.lack is not None and (found.lack.count, found.count) == (1, 3)
    (step,) = gear_goals.as_many_as_needed(s, s.profile.gear_goals.pieces[THERE]).steps
    assert step.items[0].count == 3 and step.when.lacks == ((ORIDECON, 3),)
    told = Aim("裝備", f"打怪拿{THERE}，精煉火焰劍用", 1, 3, "個")
    assert [aim for aim in aims.ahead(s) if aim.name == "裝備"] == [told]


def test_what_is_found_on_that_hunt_is_for_the_smith_at_once(monkeypatch: pytest.MonkeyPatch) -> None:
    s = seen(waiting(), new_item(80, ORIDECON, 2), ways=(direct(),))
    s.quest = gear_goals.as_many_as_needed(s, s.profile.gear_goals.pieces[THERE])
    monkeypatch.setattr(forge, "to_spend", lambda _: 1_000_000)
    blows = forge.plan(s, ores.to_use(s, ores.in_the_bag(s)), 1_000_000).blows
    assert [blow.item.item_id for blow in blows if blow.choice.way.material == ORIDECON] == [SWORD, SWORD]


# --- until then ----------------------------------------------------------------------------------


@pytest.mark.parametrize("level", [60, 120])
@pytest.mark.parametrize(("have", "wanted"), [(False, [SCIMITAR]), (True, [SWORD])])
def test_what_waits_for_its_ore_does_not_count_as_worn(level: int, have: bool, wanted: list[int]) -> None:
    """So the one before it on the list is bought, unless we have that."""
    before = goal(SCIMITAR, 1, Way(kind="buy", zeny=3_000, shops=(SHOP,)))
    s = look(
        waiting(), *([worn(70, SCIMITAR)] if have else []), goals=(before, replace(LISTED, level=30)), base_level=level
    )
    assert [found.goal.item for found in gear_goals.plans(s)] == wanted


def test_it_is_not_put_on_before_it_is_refined_so_far() -> None:
    """At +0 it has more ATK than the scimitar, but the list has reckoned with what it does from +5 on."""
    s = seen(waiting(4))
    assert outfit.improves(s, s.frame.bag[-1]) is None and storing.to_store(s)
    s = seen(waiting(5))
    assert outfit.improves(s, s.frame.bag[-1]) is not None
    s = seen(waiting(4), goals=(LISTED,))
    assert outfit.improves(s, s.frame.bag[-1]) is not None, "what is on is not of the list, and worse"


def test_ore_is_fetched_as_well_for_one_that_is_worn_for_want_of_a_better() -> None:
    s = look(worn(71, SWORD, 2), goals=(LISTED,), base_level=120)
    (found,) = gear_goals.plans(s)
    assert found.lack is not None and found.lack.count == 3
    assert not gear_goals.plans(look(worn(71, SWORD, 5), goals=(LISTED,), base_level=120))
