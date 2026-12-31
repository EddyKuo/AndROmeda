"""Blue herbs go to the old pharmacist of Alberta, who makes a potion for 2,500 Zeny out of two of them for anybody."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import replace
from pathlib import Path
from typing import Any

import pytest
from town_fakes import Town

from ro_agent import app
from ro_agent.behavior import loot
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import blue_herbs, brews, food, goods, pharmacist, storing
from ro_agent.behavior.town.state import Trip
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, GroundItem, Mode, RunState, SkillState, SkillTarget, SourceRef
from ro_agent.rules.brewing import OVERCHARGE, PHARMACY
from ro_agent.rules.pharmacist import FEE_ZENY, FLASK, HERB, HERBS_EACH, POTION
from ro_agent.sources import mock_town
from ro_agent.sources.mock_town import (
    INDOORS,
    JELLOPY,
    TOWN,
    WARPER,
    WING,
    Npc,
    Page,
    Script,
    TownWorld,
    demo_profile,
    new_item,
)

SCELL, GUIDE, BOWL, BOTTLE = 911, 7144, 7134, 1093
NAMES = {
    **{HERB: "藍色藥草", FLASK: "空瓶", POTION: "藍色藥水", SCELL: "雪勒結晶"},
    **{GUIDE: "一般藥水製作說明書", BOWL: "藥缽", BOTTLE: "空藥瓶"},
}
WEIGHTS = {HERB: 70, FLASK: 20, POTION: 150} | dict.fromkeys((SCELL, GUIDE, BOWL, BOTTLE), 10)
SHOP = f"{INDOORS} 126 76"
START = 200_000


@pytest.fixture(autouse=True)
def _known(monkeypatch: pytest.MonkeyPatch) -> None:
    for item, name in NAMES.items():
        monkeypatch.setitem(mock_town.NAMES, item, name)
        monkeypatch.setitem(mock_town.WEIGHTS, item, WEIGHTS[item])
        kind = "usable" if item == POTION else "healing" if item == HERB else "material"
        monkeypatch.setitem(mock_town.CATEGORIES, item, kind)


def plan(goes: bool = True, items: dict[str, Any] | None = None, **more: Any) -> LoadedProfile:
    """As the settings that come with the program have it: blue potions are stored, herbs are sold."""
    supplies = {"蝴蝶翅膀": {"min": 1, "buy_to": 1, "max_price": 500}}
    found = {
        "supplies": supplies,
        "sell_others": True,
        "default_excess": "store",
        "groups": {"好補品": "store", "藥草": "sell"},
        "craft": {"old_pharmacist": goes},
        **(items or {}),
    }
    town = {"save_map": TOWN, "goods": {SHOP: {WING: 300, FLASK: 400}}}
    made = demo_profile(found, **{"server_features": {"tw_warper": True}, "town_service": town, **more})
    ours = [made.path_of("items", "groups", name) for name in ("好補品", "藥草")]
    return replace(made, sources=dict.fromkeys(ours, SourceRef("presets/player.yaml", 1, 1)))


def by_the_warper(world: TownWorld) -> Script:
    where = yield Page("menu", "要去哪裡呢？", ("普隆德拉（prontera）", "艾爾貝塔（alberta）", "離開"))
    if where is not None and where < 2:
        world.enter(*((TOWN, (156, 180)), ("alberta", (117, 56)))[where], expected=False)


def take(world: TownWorld, item_id: int, amount: int) -> None:
    index = next(item.index for item in world.bag if item.item_id == item_id)
    world._remove(world.bag, index, amount)


def old_man(world: TownWorld) -> Script:
    yield Page("next", "你來這裡做什麼…？")
    if (yield Page("menu", "", ("製作藥水", "聊天。", "混合說明", "取消"))) != 0:
        return
    yield Page("next", "要哪一種？")
    which = ("紅色藥水。", "橘色藥水。", "黃色藥水。", "白色藥水。", "藍色藥水。", "綠色藥水。", "其實我什麼都不要。")
    assert (yield Page("menu", "", which)) == 4
    many = min(world.has(HERB) // HERBS_EACH, world.has(FLASK))
    yield Page("next", "要多少？")
    if (yield Page("menu", "", ("能做多少就做多少。", "我想自己選數量。", "其實我什麼都不要。"))) == 0:
        world._pay(many * FEE_ZENY)
        take(world, HERB, many * HERBS_EACH)
        take(world, FLASK, many)
        world.give(POTION, many)
    yield Page("close", "拿去吧，都做好了。")


def has(
    bag: dict[int, int] | None = None,
    stored: dict[int, int] | None = None,
    zeny: int = START,
    talk: Any = old_man,
    wings: int = 2,
) -> Callable[[TownWorld], None]:
    def change(world: TownWorld) -> None:
        worn = [item for item in world.bag if item.equipped]
        world.bag = [new_item(40, WING, wings)] if wings else []
        world.bag += worn
        world.npcs = [npc for npc in world.npcs if npc.unit_id != WARPER]
        world.npcs.append(Npc(WARPER, "免費傳送師", "prt_fild08", (166, 372), by_the_warper))
        world.npcs.append(Npc(704, "藥劑師爺爺", "alberta_in", (16, 28), talk))
        world.links |= {"alberta": {"alberta_in": (74, 44)}, "alberta_in": {"alberta": (37, 41)}}
        world.bag += [new_item(50 + at, item, n) for at, (item, n) in enumerate((bag or {}).items())]
        world.stored = [new_item(50 + at, item, n) for at, (item, n) in enumerate((stored or {}).items())]
        world.pays |= {POTION: 2_500, HERB: 30, FLASK: 3}
        world.prices |= {WING: 300, FLASK: 400}
        weight = sum(i.amount * (i.unit_weight or 0) for i in world.bag)
        world.me = replace(world.me, weight=weight, max_weight=40_000, zeny=zeny)

    return change


def heavy(change: Callable[[TownWorld], None], jellopies: int = 3_000) -> Callable[[TownWorld], None]:
    """So that the way leads to town at once."""

    def loaded(world: TownWorld) -> None:
        change(world)
        world.give(JELLOPY, jellopies)

    return loaded


def seen(change: Callable[[TownWorld], None], settings: LoadedProfile | None = None, **me: Any) -> Situation:
    world = Town(change).world
    memory = Memory()
    frame = world.frame(1)
    frame = replace(frame, self=replace(frame.self, **{"map": TOWN, **me}))
    s = Situation(PlanContext(frame, settings or plan(), (), Mode.ACTIVE), memory, (), None, True)
    memory.town.trip = Trip("no_supply", "", 0)
    memory.town.wardrobe, memory.town.stored = (), {item.item_id: item.amount for item in world.stored}
    memory.town.weights |= WEIGHTS
    return s


def sold(s: Situation) -> dict[int, int]:
    return {move.item.item_id: move.amount for move in goods.to_sell(s)}


def learned(s: Situation, *skills: int, level: int = 10) -> Situation:
    known = [SkillState(i, level, SkillTarget.SELF, str(i), 5, 0, 0, cast_ms=0, ready_at_ms=0) for i in skills]
    return replace(s, context=replace(s.context, frame=replace(s.frame, skills=tuple(known))))


# --- what becomes of the herbs -------------------------------------------------------------------


def test_what_a_herb_is_worth_there() -> None:
    """2,500 for the potion, less 30 for him and 400 for the bottle, by two."""
    s = seen(has())
    assert blue_herbs.worth(s) == 1_035
    # 3,100 with 高價賣出 10.
    assert blue_herbs.worth(learned(s, OVERCHARGE)) == 1_335


def test_blue_herbs_are_neither_sold_nor_eaten_and_go_into_the_storage() -> None:
    bag, eats = {HERB: 12, FLASK: 5}, {"potions": {"enabled": True, "eat_found": True}}
    s = seen(has(bag), plan(items=eats))
    assert sold(s).keys() & bag.keys() == set() and not food.is_free(s, HERB)
    assert {m.item.item_id: m.amount for m in storing.to_store(s) if m.item.item_id in bag} == bag
    off = seen(has(bag), plan(goes=False))
    assert sold(off)[HERB] == 12, "with the switch off it is as it was"
    assert food.is_free(seen(has(bag), plan(goes=False, items=eats)), HERB)


@pytest.mark.parametrize("why", ["no warper", "too young", "a rule", "gathered"])
def test_when_he_gets_none(why: str) -> None:
    more: dict[str, Any] = {
        "no warper": {"server_features": {"tw_warper": False}},
        "a rule": {"items": {"sell_whitelist": ["藍色藥草"]}},
        "gathered": {"goal": {"stock": {"藍色藥草": 70}}},
    }.get(why, {})
    s = seen(has({HERB: 90, FLASK: 45}), plan(**more), **({"base_level": 39} if why == "too young" else {}))
    assert not blue_herbs.is_on(s) and not pharmacist.from_storage(s)


@pytest.mark.parametrize(("name", "level", "on"), [("全自動", 60, True), ("全自動", 20, False), ("採藥草", 60, False)])
def test_with_the_settings_that_come_with_the_program(name: str, level: int, on: bool) -> None:
    # "@藥草": sell is no word of the player's there; whoever gathers herbs gives none away.
    world = TownWorld(1_000, 7)
    world.me = replace(world.me, base_level=level)
    profile = app.make_loader(app.Options()).load(name)
    s = Situation(PlanContext(world.frame(1), profile, (), Mode.ACTIVE), Memory(), (), None, True)
    assert blue_herbs.is_on(s) is on


@pytest.mark.parametrize(("craft", "known"), [("", True), ("craft: { old_pharmacist: false }", False)])
def test_the_shops_of_a_plan_are_known_to_sell_the_bottles(tmp_path: Path, craft: str, known: bool) -> None:
    """Seen live: fifty herbs stayed in the storage, for the list of what the shop has named only what the supplies ask
    for, and no bottle."""
    file = tmp_path / "設定.yaml"
    items = f"\n    items: {{ {craft} }}" if craft else ""
    file.write_text(f"plans:\n  甲:\n    route: 自動{items}\n", encoding="utf-8")
    profile = app.make_loader(app.Options(book_file=file)).load("甲")
    town = profile.settings.config.town_service
    assert any(FLASK in town.goods.get(place, {}) for place in (town.shop_npc, *town.more_shops)) is known
    world = TownWorld(1_000, 7)
    world.me = replace(world.me, base_level=60)
    s = Situation(PlanContext(world.frame(1), profile, (), Mode.ACTIVE), Memory(), (), None, True)
    assert pharmacist._can_buy_flasks(s) is known


def test_on_the_ground_a_blue_herb_counts_for_what_he_makes_of_it() -> None:
    """A shop gives 30 Zeny for one of weight 7, and that stays on the ground when the bag is half full."""
    picks = {"pickup": {"by_worth": True}}

    def refused(settings: LoadedProfile, item_id: int = HERB) -> bool:
        s = seen(has({JELLOPY: 2_300}), settings)
        here = s.me.cell
        assert here is not None
        lies = GroundItem("g:1", item_id=item_id, amount=1, cell=here, ours=True, unit_weight=WEIGHTS[item_id])
        return loot._not_worth_it(s, lies) is not None

    assert refused(plan(goes=False, items=picks)) and not refused(plan(items=picks))
    assert not refused(plan(items=picks), FLASK), "400 Zeny in the shop"


def test_an_alchemist_gives_them_to_whoever_makes_more_of_them() -> None:
    items = {HERB: 40, SCELL: 40, GUIDE: 1, BOWL: 50, BOTTLE: 50}
    able = {"dex": (60, 0, 0), "luk": (30, 0, 0), "int": (40, 0, 0)}
    good = learned(seen(has(items), stats=able, job_level=50), PHARMACY)
    assert POTION in brews.plan(good).now and not pharmacist.from_storage(good)
    # New to it, with 24 % only.
    poor = learned(seen(has(items), stats={}, job_level=10), PHARMACY, level=5)
    assert POTION not in brews.plan(poor).now and pharmacist.from_storage(poor)[HERB] == 40


def test_an_alchemist_brings_him_what_there_is_no_scell_for() -> None:
    able = {"dex": (60, 0, 0), "luk": (30, 0, 0), "int": (40, 0, 0)}
    s = learned(seen(has({}, {HERB: 90, SCELL: 10}), stats=able, job_level=50), PHARMACY)
    assert pharmacist.from_storage(s)[HERB] == 80


# --- when it is worth the way --------------------------------------------------------------------


@pytest.mark.parametrize(
    ("stored", "zeny", "wings", "herbs"),
    [
        ({HERB: 60}, START, 2, 60),
        ({HERB: 61, FLASK: 40}, START, 2, 60),
        # Not worth the way yet: a trip takes three minutes.
        ({HERB: 19}, START, 2, 0),
        ({HERB: 20}, START, 2, 20),
        # 30 bottles for 12,000: half of what there is may go on them.
        ({HERB: 60}, 11_000, 2, 22),
        # No wing home, and none to be had.
        ({HERB: 60}, 600, 0, 0),
    ],
)
def test_how_many_go_with_us(stored: dict[int, int], zeny: int, wings: int, herbs: int) -> None:
    s = seen(has({}, stored, zeny, wings=wings))
    wanted = pharmacist.from_storage(s)
    assert wanted.get(HERB, 0) == herbs
    assert wanted.get(FLASK, 0) == min(stored.get(FLASK, 0), herbs // 2)


def test_not_more_than_there_is_room_for() -> None:
    s = seen(has({}, {HERB: 900}))
    # A quarter of what he can carry.
    assert pharmacist.from_storage(s)[HERB] * WEIGHTS[HERB] <= 10_000


# --- a trip --------------------------------------------------------------------------------------


async def test_from_the_storage_to_alberta_and_to_the_shop() -> None:
    town = await Town(heavy(has({HERB: 10}, {HERB: 40})), profile=plan()).begin()
    await town.until(lambda: town.world.has(POTION) == 25)
    assert town.world.me.map == "alberta_in", town.why
    await town.until(lambda: any(r["item_id"] == POTION for b in town.did(ActionKind.SHOP_SELL) for r in b["items"]))
    rows = [r for b in town.did(ActionKind.SHOP_SELL) for r in b["items"] if r["item_id"] == POTION]
    assert [row["amount"] for row in rows] == [25]
    bought = [r for b in town.did(ActionKind.SHOP_BUY) for r in b["items"] if r["item_id"] == FLASK]
    assert [row["amount"] for row in bought] == [25]
    kills = town.controller.view().stats.kills
    await town.until(lambda: town.controller.view().stats.kills > kills + 2)
    assert town.state is RunState.RUNNING and not town.world.has(HERB) and not town.world.has(FLASK), town.why


async def test_what_was_there_before_stays_there() -> None:
    """Blue potions in the storage of the account may be for another character."""
    town = await Town(heavy(has({HERB: 2}, {HERB: 48, POTION: 8})), profile=plan()).begin()
    await town.until(lambda: any(r["item_id"] == POTION for b in town.did(ActionKind.SHOP_SELL) for r in b["items"]))
    kills = town.controller.view().stats.kills
    await town.until(lambda: town.controller.view().stats.kills > kills + 2)
    sales = [r["amount"] for b in town.did(ActionKind.SHOP_SELL) for r in b["items"] if r["item_id"] == POTION]
    assert sales == [25] and town.world.has_stored(POTION) == 8, town.why


@pytest.mark.parametrize("why", ["stored", "gathered", "drunk"])
async def test_his_potions_stay_when_the_player_wants_them(why: str) -> None:
    more: dict[str, Any] = {
        "stored": {"items": {"groups": {"好補品": "store"}}},
        "gathered": {"goal": {"stock": {"藍色藥水": 500}}},
        "drunk": {"recovery_items": [{"item": "藍色藥水", "sp_below": "20%"}]},
    }[why]
    settings = plan(**more)
    # Written by the player, not by the settings that come with the program.
    at = ("items", "groups", "好補品") if why == "stored" else ("config", "recovery_items", 0)
    settings = replace(settings, sources=settings.sources | {settings.path_of(*at): SourceRef("設定.yaml", 1, 1)})
    town = await Town(heavy(has({HERB: 2}, {HERB: 48})), profile=settings).begin()
    await town.until(lambda: town.world.has(POTION) == 25)
    kills = town.controller.view().stats.kills
    await town.until(lambda: town.controller.view().stats.kills > kills + 2)
    left = town.world.has(POTION) + town.world.has_stored(POTION)
    assert left == (20 if why == "stored" else 25), "of the good ones 20 are enough (rules/tables/keep.json)"


async def test_with_a_full_bag_the_loot_is_sold_first() -> None:
    """Whoever comes home at 92 % has no room for herbs before the shop."""
    town = await Town(heavy(has({HERB: 2}, {HERB: 118}), 3_650), profile=plan()).begin()
    await town.until(lambda: town.world.has(POTION) > 0)
    assert town.world.has(POTION) == 60, town.why


async def test_who_gives_nothing_is_asked_no_second_time() -> None:
    def cheat(world: TownWorld) -> Script:
        yield Page("next", "你來這裡做什麼…？")
        yield Page("menu", "", ("製作藥水", "取消"))
        yield Page("menu", "", ("藍色藥水。", "其實我什麼都不要。"))
        yield Page("menu", "", ("能做多少就做多少。", "其實我什麼都不要。"))
        world._pay(900)
        yield Page("close", "拿去吧。")

    town = await Town(heavy(has({HERB: 2}, {HERB: 48}, talk=cheat)), profile=plan()).begin()
    await town.until(lambda: town.world.me.map == "alberta_in")
    kills = town.controller.view().stats.kills
    await town.until(lambda: town.controller.view().stats.kills > kills + 3)
    asked = [args for args in town.did(ActionKind.DIALOG_CHOOSE) if args["text"] == "能做多少就做多少。"]
    assert len(asked) == 1 and town.state is RunState.RUNNING, town.why
    assert town.world.has_stored(HERB) == 50, "and the herbs are not carried about"
