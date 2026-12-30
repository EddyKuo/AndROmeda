"""Better gear goes on and is not sold, and the town's shops are asked for more when there is money left (265 §5.19)."""

from __future__ import annotations

import json
from dataclasses import replace
from pathlib import Path
from types import SimpleNamespace
from typing import Any, cast

import pytest
from smithy import goal, with_list
from town_fakes import Town

from ro_agent.behavior import combat, outfit, weapons
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import errands, goods, outfitting, storing
from ro_agent.behavior.town.money import For
from ro_agent.behavior.town.state import Trip
from ro_agent.config.builds import Build
from ro_agent.config.gear_goals import Way
from ro_agent.config.job_quests import Shop, read
from ro_agent.config.profile import LoadedProfile, Resolved
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import (
    ActionKind,
    BagItem,
    Intent,
    Mode,
    RunState,
    SkillState,
    SkillTarget,
    StorageState,
)
from ro_agent.rules.bag import BUTTERFLY_WING
from ro_agent.rules.eden_gear import EDEN_GEAR
from ro_agent.rules.gear_fit import can_wear
from ro_agent.rules.gear_table import GEAR
from ro_agent.rules.job_forms import FOURTH, NORMAL, THIRD, THIRD_UPPER, UPPER, form_of
from ro_agent.sources.mock_town import (
    CATEGORIES,
    FALCHION,
    FIELD,
    INDOORS,
    NAMES,
    PLACES,
    QUIVER,
    WEIGHTS,
    WHITE_POTION,
    Npc,
    Page,
    Script,
    TownWorld,
    demo_profile,
    new_item,
)
from ro_agent.sources.mock_world import Extra, MockWorld

KNIFE, MAIN_GAUCHE, STILETTO, GLADIUS = 1201, 1207, 1216, 1219
DRAGON, LOKI = 2553, 2568
SWORD, BLADE, KATANA, BASTARD = 1101, 1107, 1116, 1154
BOW = 1701
ROD, WAND, STAFF, AXE = 1601, 1604, 1607, 1351
JACKET, SUIT, SUIT_1, MANTLE, CHAIN, PLATE = 2303, 2305, 2306, 2307, 2314, 2316
GUARD, BUCKLER, SANDALS, BOOTS = 2101, 2103, 2401, 2405
SWORDMAN, MAGE, ARCHER, MERCHANT, THIEF, KNIGHT, ASSASSIN = 1, 2, 3, 5, 6, 7, 12
RUNE_KNIGHT, DRAGON_KNIGHT = 4060, 4252
HUNTER, RANGER = 11, 4062
# Both hands: from amicitia1, for level 200, and one for level 99 that is stronger.
CLAYMORE, FORCE = 600013, 21053
DOUBLE_ATTACK, KATAR = 48, 134
MONK, COMBO, HOLY_LIGHT = 15, 272, 156
ARMOURY = f"{INDOORS} 172 130"
CATALOG = {
    **{
        BOW: "弓",
        1713: "亞伯雷弓",
        KNIFE: "短刀",
        MAIN_GAUCHE: "短劍",
        STILETTO: "尖銳短劍",
        GLADIUS: "羅馬短劍",
        SWORD: "劍",
        BLADE: "刀刃",
    },
    **{
        KATANA: "武士刀",
        CLAYMORE: "強化大劍",
        FORCE: "全力",
        BASTARD: "混用劍",
        ROD: "手杖",
        WAND: "魔杖",
        STAFF: "法杖",
        AXE: "戰斧",
        JACKET: "夾克",
        SUIT: "冒險衣",
    },
    **{15009: "伊甸園制服I", 15010: "伊甸園制服Ⅱ", 2456: "伊甸園短靴I", 2457: "伊甸園短靴 Ⅱ", 15031: "伊甸園 制服Ⅳ"},
    **{
        SUIT_1: "冒險衣1",
        DRAGON: "龍族披風",
        LOKI: "洛基的圍巾",
        MANTLE: "斗篷",
        CHAIN: "鎖子甲",
        PLATE: "鎧甲",
        GUARD: "盾牌",
        BUCKLER: "圓盾",
        SANDALS: "涼鞋",
        BOOTS: "長靴",
    },
}
ITEMS: dict[str, Any] = {
    "supplies": {"白色藥水": {"min": 5, "keep": 15, "buy_to": 20}},
    "equipment": "sell",
    "gear": {"enabled": True},
}
RICH = 200_000
NECKLACE = 490087
PRESETS = Path(__file__).parents[3] / "presets"


@pytest.fixture(autouse=True)
def known(monkeypatch: pytest.MonkeyPatch) -> None:
    for item_id, name in CATALOG.items():
        monkeypatch.setitem(NAMES, item_id, name)
        monkeypatch.setitem(WEIGHTS, item_id, GEAR[item_id].weight)
        monkeypatch.setitem(CATEGORIES, item_id, "equipment")
        monkeypatch.setitem(PLACES, item_id, GEAR[item_id].slots)


def gear(index: int, item_id: int, on: bool = False, **more: Any) -> BagItem:
    slots = GEAR[item_id].slots
    # The cards and the like of a plain thing.
    made = replace(new_item(index, FALCHION, 1), item_id=item_id, fingerprint=f"{item_id}-{index}", fits_in=slots)
    return replace(made, name=CATALOG[item_id], equipped=on, worn_in=slots if on else 0, **more)


def skill(skill_id: int, level: int) -> SkillState:
    return SkillState(skill_id, level, SkillTarget.PASSIVE)


def profile(items: dict[str, Any] | None = None, sold: dict[int, int] | None = None, **config: Any) -> LoadedProfile:
    shops = {"gear_shops": [ARMOURY], "goods": {ARMOURY: sold}} if sold else {}
    config = {"combat": {}, **config}
    found = demo_profile(ITEMS | (items or {}), town_service={**shops, **config.pop("town_service", {})}, **config)
    names = {("item", name): Resolved("resolved", item_id, name) for item_id, name in CATALOG.items()}
    return replace(found, names=replace(found.names, entries={**found.names.entries, **names}))


def world_with(*found: BagItem, sold: dict[int, int] | None = None, **me: Any) -> Any:
    """Nothing on but what is given; a second dealer has the gear."""

    def change(world: TownWorld) -> None:
        stay = (item for item in world.bag if item.category != "equipment")
        world.bag = [*stay, *found]
        about = {"job_id": THIEF, "base_level": 40, "ammo_item_id": 0, "max_weight": 60_000} | me
        world.me = replace(world.me, **about)
        world.pays |= {item_id: 100 for item_id in CATALOG}
        if sold:
            world.prices |= sold
            for npc in world.npcs:
                npc.sells = npc.sells if not npc.shop or npc.sells else frozenset(world.prices.keys() - sold.keys())
            world.npcs.append(Npc(590, "武器商人", INDOORS, (172, 130), shop=True, sells=frozenset(sold)))

    return change


async def worn(*found: BagItem, plan: LoadedProfile | None = None, **more: Any) -> set[int]:
    town = await Town(world_with(*found, **more), profile=plan or profile()).begin()
    for _ in range(200):
        await town.controller.step()
    return on(town)


def on(town: Town) -> set[int]:
    return {item.item_id for item in town.world.bag if item.equipped and item.category == "equipment"}


async def hunt(change: Any, plan: LoadedProfile) -> Town:
    """A whole trip, begun for want of potions."""

    def dry(world: TownWorld) -> None:
        change(world)
        world.bag = [item for item in world.bag if item.category != "healing"]

    town = await Town(dry, profile=plan).begin()
    await town.until(lambda: bool(town.did(ActionKind.SHOP_BUY)) and town.world.me.map == FIELD)
    assert town.state is RunState.RUNNING, town.why
    return town


class Stubborn(Extra):
    def refuse(self, world: MockWorld, intent: Intent) -> str | None:
        return "ServerRefused: no" if intent.kind is ActionKind.EQUIP else None


def ids(town: Town, kind: ActionKind) -> list[int]:
    return [row["item_id"] for args in town.did(kind) for row in args["items"]]


# --- what is in the bag -----------------------------------------------------------------------------


async def test_better_armour_goes_on() -> None:
    assert await worn(gear(60, JACKET, on=True), gear(61, MANTLE), job_id=MERCHANT) == {MANTLE}
    assert await worn(gear(60, MANTLE, on=True), gear(61, JACKET), job_id=MERCHANT) == {MANTLE}
    assert await worn(gear(61, SANDALS), gear(62, SUIT), gear(63, GUARD), gear(64, KNIFE)) == {
        *(SANDALS, SUIT, GUARD, KNIFE)
    }


async def test_the_next_gear_of_the_eden_group_goes_on_over_the_one_before() -> None:
    first, second, boots, better = 15009, 15010, 2456, 2457
    found = (gear(60, first, True), gear(61, second), gear(62, boots, True), gear(63, better))
    assert await worn(*found, base_level=45) == {second, better}
    # And never back again.
    assert await worn(gear(60, first), gear(61, second, True), base_level=45) == {second}


async def test_what_was_enchanted_goes_on_again() -> None:
    """Seen live: the armour of the Eden Group came back from its enchantment into the bag, and stayed there."""
    assert await worn(gear(60, 15031, cards=(0, 0, 4787, 4702)), base_level=90) == {15031}
    assert await worn(gear(60, 15031, True, cards=(0, 0, 4787, 4702)), gear(61, SUIT_1), base_level=90) == {15031}
    chains = json.loads((PRESETS / "eden_quests.json").read_text("utf-8"))["quests"]
    advanced = [set(row["keep"]) for row in chains if "高階訓練" in row["name"]]
    # The hat is not among them, and the ice cave has things to hand over as well.
    assert advanced and all(outfit.ENCHANTABLE < kept for kept in advanced)


@pytest.mark.parametrize(
    ("job_id", "level", "sold"),
    [
        # A ranger who was born anew: only what is better than the thing worn stays, and that is put on.
        (RANGER, 133, {15009, 15010, 2456}),
        # Before the rebirth all of it stays, for afterwards it is worn once more, and no course is given twice.
        (HUNTER, 90, set()),
    ],
)
async def test_the_old_gear_of_the_eden_group_goes_though_no_shop_pays_for_it(
    job_id: int, level: int, sold: set[int]
) -> None:
    """The owner's bag: twelve pieces that no storage takes, for the shop said 0 Zeny and that passed for a refusal."""
    found = (gear(60, 15031, True), gear(61, 15009), gear(62, 15010), gear(63, 2457, True), gear(64, 2456))
    plan = profile(town_service={"auto_sell_whitelist": True})

    def nothing_paid(world: TownWorld) -> None:
        world_with(*found, job_id=job_id, base_level=level)(world)
        world.pays |= dict.fromkeys((15009, 15010, 2456), 0)

    town = await hunt(nothing_paid, plan)
    assert {item_id for item_id in ids(town, ActionKind.SHOP_SELL) if item_id in EDEN_GEAR} == sold


async def test_or_it_stays_when_the_player_says_so() -> None:
    keeps = {"gear": {**ITEMS["gear"], "sell_eden_gear": False}}
    plan = profile(keeps, town_service={"auto_sell_whitelist": True})
    town = await hunt(world_with(gear(60, 15031, True), gear(61, 15009), job_id=RANGER, base_level=133), plan)
    assert not EDEN_GEAR.intersection(ids(town, ActionKind.SHOP_SELL))


async def test_what_a_story_gives_once_is_not_sold_unless_the_player_names_it() -> None:
    """Seen live: the leek from Poring Village went to the first dealer, and it is never given again."""
    # Neither is better than what is worn, which would keep it as well.
    worn_ones = gear(60, DRAGON, True, refine=9), gear(61, SUIT, True)
    found = world_with(*worn_ones, gear(62, DRAGON), gear(63, LOKI), gear(64, JACKET))
    selling = {"auto_sell_whitelist": True}
    sold = ids(await hunt(found, profile(town_service=selling)), ActionKind.SHOP_SELL)
    assert JACKET in sold and not {DRAGON, LOKI} & {*sold}
    named = {**ITEMS, "sell_whitelist": [CATALOG[LOKI]]}
    assert LOKI in ids(await hunt(found, profile(named, town_service=selling)), ActionKind.SHOP_SELL)


def test_what_the_courses_give_is_known() -> None:
    chains = json.loads((PRESETS / "eden_quests.json").read_text("utf-8"))["quests"]
    assert {item_id for row in chains for item_id in row["keep"] if item_id in GEAR} == EDEN_GEAR


async def test_what_makes_armour_better() -> None:
    suit, other = gear(60, SUIT, on=True), gear(61, SUIT_1)
    assert await worn(suit, other) == {SUIT_1}, "the same with a place for a card"
    assert await worn(replace(suit, refine=4), other) == {SUIT}, "refined"
    assert await worn(suit, replace(other, item_id=JACKET, fingerprint="j", refine=9)) == {JACKET}
    for more in ({"cards": (4001, 0, 0, 0)}, {"options": 1}, {"grade": 1}):
        assert await worn(replace(suit, **more), gear(61, SUIT_1, refine=9)) == {SUIT}, "never taken off by itself"


@pytest.mark.parametrize("change", [{"identified": False}, {"damaged": True}, {"rented": True}])
async def test_what_cannot_be_worn_or_goes_back(change: dict[str, Any]) -> None:
    assert await worn(gear(60, JACKET, on=True), gear(61, SUIT, **change)) == {JACKET}


async def test_gear_with_cards_in_the_bag_is_the_players_business() -> None:
    assert await worn(gear(60, JACKET, on=True), gear(61, SUIT_1, cards=(4001, 0, 0, 0))) == {JACKET}
    # With the name of its owner on it: what an Oboro is given.
    assert await worn(gear(60, JACKET, on=True), gear(61, SUIT_1, cards=(254, 18958, 2))) == {SUIT_1}


async def test_only_what_the_job_and_the_level_allow() -> None:
    assert await worn(gear(60, SUIT, on=True), gear(61, CHAIN), job_id=MAGE) == {SUIT}
    assert await worn(gear(60, KNIFE, on=True), gear(61, STILETTO), base_level=5) == {KNIFE}
    assert await worn(gear(60, KNIFE, on=True), gear(61, STILETTO), base_level=12) == {STILETTO}


async def test_nothing_changes_when_it_is_switched_off() -> None:
    plan = profile({"gear": {"enabled": False}})
    assert await worn(gear(60, JACKET, on=True), gear(61, SUIT), plan=plan) == {JACKET}


async def test_the_words_of_the_player_go_first() -> None:
    told = profile(equip_rules=[{"name": "刀", "right_hand": KNIFE}])
    assert await worn(gear(60, KNIFE, on=True), gear(61, STILETTO), plan=told) == {KNIFE}
    kept = profile({"supplies": ITEMS["supplies"] | {JACKET: {"keep": 1, "excess": "keep"}}})
    assert await worn(gear(60, JACKET, on=True), gear(61, SUIT), plan=kept) == {JACKET}
    sold = profile({"sell_whitelist": [SUIT]})
    assert await worn(gear(60, JACKET, on=True), gear(61, SUIT), plan=sold) == {JACKET}


async def test_a_weapon_that_goes_with_the_way_we_fight() -> None:
    knife, more = gear(60, KNIFE, on=True), (gear(61, BLADE), gear(62, BASTARD))
    assert await worn(knife, *more, job_id=THIEF) == {KNIFE}, "a thief strikes twice with a dagger only"
    assert await worn(knife, *more, job_id=SWORDMAN) == {BLADE}
    town = await Town(world_with(knife, *more, job_id=SWORDMAN), profile=profile()).begin()
    town.world.skills = [skill(3, 10), skill(2, 1)]
    for _ in range(200):
        await town.controller.step()
    assert on(town) == {BASTARD}, "two-handed swords are learned"
    assert await worn(knife, gear(61, ROD), job_id=MAGE) == {ROD}, "it is the magic that counts"
    assert await worn(gear(60, ROD, on=True), gear(61, STILETTO), job_id=MAGE) == {ROD}


@pytest.mark.parametrize(("style", "kinds"), [("拳刃", {"Katar"}), ("雙刀", {"Dagger"}), (None, {"Dagger"})])
def test_the_build_tells_the_weapon_of_an_assassin(style: str | None, kinds: set[str]) -> None:
    """Seen live at Base 75: all of Double Attack from the time as a thief, so it kept the dagger of a novice."""
    s: Any = SimpleNamespace(
        me=SimpleNamespace(job_id=ASSASSIN, ammo_item_id=0),
        config=SimpleNamespace(combat=SimpleNamespace(auto_ammo=[]), attack_skills=[]),
        profile=SimpleNamespace(training=None, builds={} if style is None else {ASSASSIN: Build(style, (), ())}),
        frame=SimpleNamespace(bag=[gear(1, KNIFE, on=True)], skills=[skill(DOUBLE_ATTACK, 10), skill(KATAR, 6)]),
        attack_skills=list,
    )
    way = outfit.fighting(s)
    assert way is not None and way.kinds == kinds


@pytest.mark.parametrize(
    ("style", "kinds"), [("手槍", {"Revolver"}), ("格林", {"Gatling"}), ("霰彈", {"Shotgun"}), (None, {"Rifle"})]
)
def test_the_rifle_given_at_the_guild_does_not_tell_how_a_gunslinger_fights(style: str | None, kinds: set[str]) -> None:
    """Seen live: at Base 99 with it, and not one skill of the plan could be used."""
    s: Any = SimpleNamespace(
        me=SimpleNamespace(job_id=24, ammo_item_id=0),
        config=SimpleNamespace(combat=SimpleNamespace(auto_ammo=["子彈"]), attack_skills=[]),
        profile=SimpleNamespace(training=None, builds={} if style is None else {24: Build(style, (), ())}),
        frame=SimpleNamespace(bag=[replace(gear(1, KNIFE, on=True), item_id=13180)], skills=[]),
        attack_skills=list,
    )
    way = outfit.fighting(s)
    assert way is not None and way.kinds == kinds
    assert outfit.unarmed(s) is (style is not None)


def test_a_sword_that_the_skills_have_no_use_for_counts_half() -> None:
    """Seen live: a Dragon Knight kept a one-handed sword of 150, and none of its area skills was allowed with it."""

    def change(world: TownWorld) -> None:
        world_with(gear(60, SWORD, on=True), job_id=KNIGHT)(world)

    plan = replace(profile(), builds={KNIGHT: Build("雙手劍", (), ())})
    s = Situation(
        PlanContext(Town(change, profile=plan).world.frame(1), plan, (), Mode.ACTIVE), Memory(), (), None, True
    )
    held, two = GEAR[SWORD], GEAR[KATANA]
    assert (outfit.worth(s, held, 0), outfit.worth(s, two, 0)) == (held.power // 2, two.power)


@pytest.mark.parametrize(("spell", "kinds"), [(COMBO, {"Knuckle"}), (HOLY_LIGHT, {"Staff", "2hStaff"})])
def test_a_new_monk_is_what_his_plan_says(spell: int, kinds: set[str]) -> None:
    """Seen live: no skill learned yet, the rod of the acolyte in the hand, and the knuckles of the guild were sold."""
    s: Any = SimpleNamespace(
        me=SimpleNamespace(job_id=MONK, ammo_item_id=0),
        config=SimpleNamespace(combat=SimpleNamespace(auto_ammo=[]), attack_skills=[SimpleNamespace(skill=spell)]),
        profile=SimpleNamespace(training=None, builds={}, names=profile().names),
        frame=SimpleNamespace(bag=[gear(1, ROD, on=True)], skills=[]),
        attack_skills=list,
    )
    way = outfit.fighting(s)
    assert way is not None and way.kinds == kinds


async def test_the_shield_stays_on_for_a_weapon_for_both_hands() -> None:
    assert await worn(gear(60, KNIFE, on=True), gear(61, GUARD, on=True), gear(62, AXE), job_id=MERCHANT) == {
        *(KNIFE, GUARD)
    }


def necklace(index: int, **more: Any) -> BagItem:
    made = replace(new_item(index, FALCHION, 1), item_id=NECKLACE, fingerprint=f"necklace-{index}", fits_in=136)
    return replace(made, name="沙漏項鍊", category="equipment", **more)


async def test_what_the_quest_for_the_fourth_job_gives_is_worn(monkeypatch: pytest.MonkeyPatch) -> None:
    for table, value in ((NAMES, "沙漏項鍊"), (WEIGHTS, 1), (CATEGORIES, "equipment"), (PLACES, 136)):
        monkeypatch.setitem(cast(dict[int, Any], table), NECKLACE, value)
    assert await worn(necklace(60), base_level=200) == {NECKLACE}
    # Too early, and both places taken: what is there may be worth more.
    assert await worn(necklace(60), base_level=199) == set()
    rings = [replace(necklace(61 + n), item_id=2601, equipped=True, worn_in=bit) for n, bit in enumerate((8, 128))]
    assert await worn(*rings, necklace(60), base_level=200) == {2601}
    one = replace(necklace(61), item_id=2601, equipped=True, worn_in=8)
    assert NECKLACE in await worn(one, necklace(60), base_level=200)


async def test_the_gift_is_neither_sold_nor_put_away(monkeypatch: pytest.MonkeyPatch) -> None:
    for table, value in ((NAMES, "沙漏項鍊"), (WEIGHTS, 1), (CATEGORIES, "equipment"), (PLACES, 136)):
        monkeypatch.setitem(cast(dict[int, Any], table), NECKLACE, value)
    for equipment in ("sell", "store"):
        plan = profile({"gear": {"enabled": False}, "equipment": equipment})
        town = await hunt(world_with(necklace(60), base_level=200), plan)
        assert [item.item_id for item in town.world.bag if item.item_id == NECKLACE] == [NECKLACE]
        assert NECKLACE not in ids(town, ActionKind.SHOP_SELL)


async def test_a_refused_change_is_not_asked_for_without_end() -> None:
    town = await Town(world_with(gear(60, JACKET, on=True), gear(61, SUIT)), profile=profile()).begin()
    town.world.extras.append(Stubborn())
    for _ in range(1_500):
        await town.controller.step()
    assert town.state is RunState.RUNNING and len(town.sent(ActionKind.EQUIP)) <= 5


# --- what is sold and what is stored ----------------------------------------------------------------


async def test_what_is_better_is_not_sold() -> None:
    """Seen in the guide: armour better than ours, and with a place for a card, went to the shop with the rest."""
    jacket, found = gear(60, JACKET, on=True), (gear(61, SUIT_1), gear(62, SANDALS), gear(63, GLADIUS), gear(64, KNIFE))
    town = await hunt(world_with(jacket, *found, base_level=20), profile())
    sold = ids(town, ActionKind.SHOP_SELL)
    assert SUIT_1 not in sold and SANDALS not in sold and JACKET in sold
    assert GLADIUS not in sold and GLADIUS in [item.item_id for item in town.world.stored], "the level is still to come"


async def test_of_several_for_later_one_is_enough() -> None:
    twins = (gear(61, GLADIUS), gear(62, GLADIUS), gear(63, GLADIUS))
    town = await hunt(world_with(gear(60, STILETTO, on=True), *twins, base_level=20), profile())
    assert ids(town, ActionKind.SHOP_SELL).count(GLADIUS) == 2
    assert [item.item_id for item in town.world.stored].count(GLADIUS) == 1


async def test_what_lies_in_the_storage_is_fetched_when_the_level_is_there() -> None:
    def change(world: TownWorld) -> None:
        world_with(gear(60, STILETTO, on=True), base_level=24)(world)
        world.stored.append(gear(90, GLADIUS))

    town = await hunt(change, profile())
    assert GLADIUS in on(town)


@pytest.mark.parametrize(("weight", "armour"), [(1_000, True), (55_000, False)])
async def test_one_thing_in_the_storage_does_not_hide_the_others(weight: int, armour: bool) -> None:
    """Seen live: a Ranger took his bow out, and a worse one was then the best of what lay there. On the next visit the
    armour was too heavy. So he hunted without armour, shoes and cloak from level 99 to 170."""

    def change(world: TownWorld) -> None:
        world_with(gear(60, KNIFE, on=True), base_level=40)(world)
        world.stored += [gear(90, GLADIUS), gear(91, STILETTO), gear(92, BOOTS)]
        world.stored.append(gear(93, SUIT_1, unit_weight=weight))

    town = await hunt(change, profile())
    assert on(town) >= {GLADIUS, BOOTS} and (SUIT_1 in on(town)) is armour, town.why
    assert STILETTO in [item.item_id for item in town.world.stored]


async def test_what_only_the_new_job_can_use_is_fetched_after_the_guild() -> None:
    """Seen live: a high novice went to the storage and then to the guild. The bow lay there, so none was bought either,
    and the archer hunted with a dagger from level 10 to 59."""

    def guild(world: TownWorld) -> Script:
        world.me = replace(world.me, job_id=SWORDMAN, job_level=1)
        yield Page("close", "恭喜！")

    def change(world: TownWorld) -> None:
        # The other gladius is what brings it to the storage before.
        world_with(gear(60, KNIFE, on=True), gear(61, GLADIUS), job_id=0, base_level=12, job_level=10)(world)
        world.skills = [skill(1, 9)]
        world.stored.append(gear(90, CHAIN))
        world.npcs.append(Npc(601, "劍士公會服務人員", INDOORS, (74, 172), guild))

    town = await Town(change, profile=profile(job_change=[{"to": "劍士", "npc": f"{INDOORS} 74 172"}])).begin()
    await town.until(lambda: town.world.me.job_id == SWORDMAN)
    assert town.did(ActionKind.STORAGE_PUT) and CHAIN not in on(town), "it was there, and could not use it yet"
    await town.until(lambda: town.world.me.map == FIELD)
    assert CHAIN in on(town), town.why


# --- buying -----------------------------------------------------------------------------------------

THIEVES = {KNIFE: 50, MAIN_GAUCHE: 2_400, STILETTO: 19_500, GUARD: 500, BUCKLER: 14_000, BOOTS: 18_000}


@pytest.mark.parametrize("most", [1, 2])
async def test_better_things_than_those_worn_one_on_a_trip_or_two(most: int) -> None:
    sold = {STILETTO: 19_500, BUCKLER: 14_000}
    worn = gear(60, KNIFE, on=True), gear(61, GUARD, on=True)
    wanted = profile({"gear": {"enabled": True, "per_trip": most}}, sold=sold)
    town = await hunt(world_with(*worn, sold=sold, zeny=RICH), wanted)
    assert [i for i in ids(town, ActionKind.SHOP_BUY) if i in CATALOG] == [STILETTO, BUCKLER][:most]


async def test_the_money_that_is_left_buys_what_is_missing_and_it_is_worn() -> None:
    change = world_with(gear(60, KNIFE, on=True), sold=THIEVES, zeny=RICH)
    town = await hunt(change, profile(sold=THIEVES))
    bought = [i for i in ids(town, ActionKind.SHOP_BUY) if i in CATALOG]
    assert bought[0] == STILETTO, "the weapon first"
    assert set(bought) == {STILETTO, BUCKLER, BOOTS}, "and all that is missing on the same trip"
    assert STILETTO in on(town)


async def test_the_supplies_come_first_and_only_a_part_of_the_rest_is_spent() -> None:
    sold = {GLADIUS: 19_500, BUCKLER: 9_000}
    town = await hunt(world_with(gear(60, STILETTO, on=True), sold=sold, zeny=80_000), profile(sold=sold))
    # 24000 for the potions of this trip, as much for the next one, 5000 for a repair: half of 27000 is no dagger yet.
    # Then what is missing altogether, without a thought for the next round.
    assert ids(town, ActionKind.SHOP_BUY) == [WHITE_POTION, BUCKLER]


def test_who_wears_nothing_buys_for_all_places_rather_than_one_dear_coat() -> None:
    """Seen live: 65,000 of 66,000 Zeny for a coat of steel, and nothing for shield and shoes."""
    offers = [
        outfitting.Offer(item_id, "", price, 0, then, False)
        for item_id, price, then in ((2314, 65_000, 55), (2309, 22_000, 42), (BUCKLER, 14_000, 40), (BOOTS, 18_000, 16))
    ]
    assert {offer.item_id for offer in outfitting._most_for(offers, 66_580)} == {2309, BUCKLER, BOOTS}
    assert {offer.item_id for offer in outfitting._most_for(offers, 66_580 + 40_000)} == {2314, BUCKLER, BOOTS}
    assert outfitting._most_for(offers, 5_000) == []


@pytest.mark.parametrize("dressed", [False, True])
async def test_who_wears_nothing_does_not_save_for_another_round_of_potions(dressed: bool) -> None:
    """24000 for this trip and 24000 for the next: a rogue went off naked with 90,000 Zeny."""
    found = [gear(60, STILETTO, on=True), *([gear(61, GUARD, on=True), gear(62, BOOTS, on=True)] if dressed else [])]
    town = await hunt(world_with(*found, sold=THIEVES, zeny=65_000), profile(sold=THIEVES))
    bought = [i for i in ids(town, ActionKind.SHOP_BUY) if i in CATALOG]
    assert bought == ([] if dressed else [BUCKLER])


async def test_who_wears_nothing_is_dressed_on_one_trip() -> None:
    """Seen live: a gunslinger who had just changed bought 71 potions, up to the last of what it may carry, and no coat
    was light enough. Then the player's limit of one thing on a trip. It died three times in ten minutes."""
    sold = {**THIEVES, JACKET: 200, SUIT: 1_000}
    change = world_with(gear(60, STILETTO, on=True), sold=sold, zeny=65_000)
    town = await hunt(change, profile(sold=sold))
    assert on(town) == {STILETTO, BUCKLER, SUIT}
    s = Situation(PlanContext(town.world.frame(1), profile(sold=sold), (), Mode.ACTIVE), Memory(), (), None, True)
    assert goods._room_for_clothes(s) == 2 * goods.COAT_WEIGHT, "a garment and shoes are missing"


@pytest.mark.parametrize(("zeny", "bought"), [(37_000, []), (49_000, [STILETTO])])
async def test_a_weapon_twice_as_good_does_not_wait_for_another_round_of_potions(zeny: int, bought: list[int]) -> None:
    """18000 for this trip, 5000 for a repair, 15000 for the dagger."""
    change = world_with(gear(60, KNIFE, on=True), sold={STILETTO: 15_000}, base_level=99, zeny=zeny)
    town = await hunt(change, profile(sold={STILETTO: 15_000}))
    assert [i for i in ids(town, ActionKind.SHOP_BUY) if i in CATALOG] == bought


@pytest.mark.parametrize(("most", "wings", "price"), [(65_000, 1, 20_500), (10_000, 1, 1_000), (65_000, 0, 25_500)])
def test_what_the_gear_for_a_trial_costs(most: int, wings: int, price: int) -> None:
    """The best weapon and the best armour that one may pay for. Neither the shield nor what is hardly better. Without
    the wing home it can be told as well, and the wing comes on top."""
    sold = {STILETTO: 19_500, MAIN_GAUCHE: 2_400, SUIT: 1_000, GUARD: 500}
    plan = profile(sold=sold, town_service={"save_map": "prontera"})
    change = world_with(gear(60, KNIFE, on=True), *[new_item(61, 602, 1)] * wings, sold=sold, zeny=5_000, base_level=99)
    memory, frame = Memory(), Town(change, profile=plan).world.frame(1)
    s = Situation(PlanContext(frame, plan, (), Mode.ACTIVE), memory, (), None, True)
    assert outfitting.for_a_trial(s, most) == price


@pytest.mark.parametrize("zeny", [0, 3_000, 9_000])
async def test_with_little_money_nothing_is_bought_and_nothing_stops(zeny: int) -> None:
    town = await Town(
        world_with(gear(60, KNIFE, on=True), sold=THIEVES, zeny=zeny), profile=profile(sold=THIEVES)
    ).begin()
    for _ in range(2_000):
        await town.controller.step()
    assert not [i for i in ids(town, ActionKind.SHOP_BUY) if i in CATALOG]


async def test_not_what_we_have_already() -> None:
    def stored(world: TownWorld) -> None:
        world_with(gear(60, KNIFE, on=True), sold={STILETTO: 19_500}, zeny=RICH)(world)
        world.stored.append(gear(90, STILETTO, damaged=True))

    town = await hunt(stored, profile(sold={STILETTO: 19_500}))
    assert STILETTO not in ids(town, ActionKind.SHOP_BUY)
    worn_now = gear(60, STILETTO, on=True)
    town = await hunt(
        world_with(worn_now, sold={STILETTO: 19_500, MAIN_GAUCHE: 2_400}, zeny=RICH), profile(sold=THIEVES)
    )
    assert not [i for i in ids(town, ActionKind.SHOP_BUY) if i in CATALOG]


async def test_no_buying_and_selling_of_the_same_thing() -> None:
    """Trip after trip, with money for all of it."""
    plan = profile(sold=THIEVES, safety={"keep_going": True})
    town = await hunt(world_with(gear(60, KNIFE, on=True), sold=THIEVES, zeny=RICH), plan)
    for _ in range(6):
        for _ in range(100):
            await town.controller.step()
        town.world.bag = [item for item in town.world.bag if item.category != "healing"]
        town.world.me = replace(town.world.me, zeny=RICH, weight=1_000)
        await town.until(lambda: town.world.me.map != FIELD)
        await town.until(lambda: town.world.me.map == FIELD)
        assert town.state is RunState.RUNNING, town.why
    bought = [i for i in ids(town, ActionKind.SHOP_BUY) if i in CATALOG]
    assert bought == [STILETTO, BUCKLER, BOOTS]
    assert ids(town, ActionKind.SHOP_SELL).count(KNIFE) == 1
    assert not set(bought) & set(ids(town, ActionKind.SHOP_SELL))


async def test_a_dealer_who_is_not_there_is_no_reason_to_stop() -> None:
    def gone(world: TownWorld) -> None:
        world_with(gear(60, KNIFE, on=True), sold=THIEVES, zeny=RICH)(world)
        world.npcs = [npc for npc in world.npcs if npc.name != "武器商人"]

    town = await hunt(gone, profile(sold=THIEVES))
    assert town.state is RunState.RUNNING


@pytest.mark.parametrize(("savings", "bought"), [(0, True), (190_000, False)])
async def test_the_savings_for_the_quest_stay(savings: int, bought: bool) -> None:
    quests = read(PRESETS)
    plan = profile(sold={BLADE: 2_900}, job_change=[{"to": "騎士"}])
    plan = replace(plan, job_quests={"騎士": replace(quests["騎士"], zeny=savings)})
    change = world_with(gear(60, SWORD, on=True), sold={BLADE: 2_900}, zeny=RICH, job_id=SWORDMAN, job_level=49)
    town = await hunt(change, plan)
    assert (BLADE in ids(town, ActionKind.SHOP_BUY)) is bought


@pytest.mark.parametrize("level", [20, 50])
@pytest.mark.parametrize(("price", "bought"), [(40_000, True), (150_000, False)])
async def test_a_weapon_that_earns_its_price_is_bought_out_of_the_savings(level: int, price: int, bought: bool) -> None:
    """Seen live: a priest of level 99 went for the 1,285,000 Zeny of the rebirth with the hammer of a novice."""
    quests, sold = read(PRESETS), {BLADE: price, BUCKLER: 40_000}
    plan = profile(sold=sold, job_change=[{"to": "騎士"}])
    plan = replace(plan, job_quests={"騎士": replace(quests["騎士"], zeny=1_285_000)})
    change = world_with(gear(60, SWORD, on=True), sold=sold, zeny=RICH, job_id=SWORDMAN, job_level=level)
    town = await hunt(change, plan)
    asked = ids(town, ActionKind.SHOP_BUY)
    assert (BLADE in asked) is bought and BUCKLER not in asked


@pytest.mark.parametrize("level", [20, 50])
@pytest.mark.parametrize(("price", "bought"), [(30_000, True), (40_000, False)])
async def test_a_little_of_the_savings_goes_where_nothing_is_worn(level: int, price: int, bought: bool) -> None:
    """Seen live: a knight earned the 1,285,000 Zeny of the rebirth for hours without any body armour."""
    plan = profile(sold={BUCKLER: price}, job_change=[{"to": "騎士"}])
    plan = replace(plan, job_quests={"騎士": replace(read(PRESETS)["騎士"], zeny=1_285_000)})
    change = world_with(gear(60, SWORD, on=True), sold={BUCKLER: price}, zeny=RICH, job_id=SWORDMAN, job_level=level)
    town = await hunt(change, plan)
    assert (BUCKLER in ids(town, ActionKind.SHOP_BUY)) is bought


@pytest.mark.parametrize(("level", "armed", "buys"), [(49, True, True), (50, True, False), (50, False, True)])
def test_nothing_is_bought_right_before_the_change(level: int, armed: bool, buys: bool) -> None:
    plan = profile(sold={BLADE: 2_900}, job_change=[{"from_job": "劍士", "to": "騎士", "npc": "prontera 88 101"}])
    potions = new_item(70, WHITE_POTION, 20)
    change = world_with(gear(60, SWORD, on=armed), potions, zeny=RICH, job_id=SWORDMAN, job_level=level)
    memory, frame = Memory(), Town(change, profile=plan).world.frame(1)
    memory.town.wardrobe, memory.town.trip = (), Trip("no_supply", "", 0)
    s = Situation(PlanContext(frame, plan, (), Mode.ACTIVE), memory, (), None, True)
    assert outfitting.due(s, memory.town.trip) is buys


@pytest.mark.parametrize("trial", [False, True])
def test_but_before_a_trial_a_better_weapon_is_bought(trial: bool) -> None:
    """Seen live: a lord knight with 43,000 Zeny left for the trials of the Rune Knights with a novice's scimitar."""
    quest = read(PRESETS)["騎士"]
    steps = tuple(replace(step, do="trial" if trial else "talk") for step in quest.steps)
    plan = profile(sold={BLADE: 2_900}, job_change=[{"to": "騎士"}])
    plan = replace(plan, job_quests={"騎士": replace(quest, zeny=0, steps=steps)})
    potions = new_item(70, WHITE_POTION, 20)
    change = world_with(gear(60, SWORD, on=True), potions, zeny=RICH, job_id=SWORDMAN, job_level=50)
    memory, frame = Memory(), Town(change, profile=plan).world.frame(1)
    memory.town.wardrobe, memory.town.trip = (), Trip("no_supply", "", 0)
    s = Situation(PlanContext(frame, plan, (), Mode.ACTIVE), memory, (), None, True)
    assert outfitting.due(s, memory.town.trip) is trial


@pytest.mark.parametrize(
    ("where", "zeny", "held", "goes"),
    [
        ("prontera", RICH, None, True),
        ("prontera", RICH, STILETTO, False),
        ("prontera", 1_000, None, False),
        # Out here too, when what we hold is far too weak.
        (FIELD, RICH, None, True),
        (FIELD, RICH, STILETTO, False),
        (FIELD, 1_000, None, False),
    ],
)
def test_nobody_sets_out_with_bare_hands_and_a_full_purse(where: str, zeny: int, held: int | None, goes: bool) -> None:
    """A Cardinal of level 250 left the town with 5,000,000 Zeny and no staff, since there were potions enough."""
    plan, own = profile(sold=THIEVES), [gear(60, held, on=True)] if held else []
    change = world_with(*own, new_item(70, WHITE_POTION, 20), zeny=zeny, map=where)
    memory, frame = Memory(), Town(change, profile=plan).world.frame(1)
    s = Situation(PlanContext(frame, plan, (), Mode.ACTIVE), memory, (), None, True)
    assert (outfitting.before_setting_out(s) is not None) is goes
    assert (memory.town.trip is not None) is goes
    memory.town.trip, memory.town.last_trip = None, (0, "gear")
    assert outfitting.before_setting_out(s) is None, "not again at once"
    then = replace(frame, now_ms=frame.now_ms + outfitting.AGAIN_MS + 1)
    later = Situation(PlanContext(then, plan, (), Mode.ACTIVE), memory, (), None, True)
    assert (outfitting.before_setting_out(later) is not None) is goes


FAR = "alberta_in 188 21"


@pytest.mark.parametrize(
    ("home", "wing", "warper", "level", "buys"),
    [
        ({KNIFE: 50}, True, True, 60, (STILETTO, "alberta")),
        ({KNIFE: 50}, False, True, 60, (KNIFE, "")),
        ({KNIFE: 50}, True, False, 60, (KNIFE, "")),
        ({KNIFE: 50}, True, True, 20, (KNIFE, "")),
        ({STILETTO: 19_500}, True, True, 60, (STILETTO, "")),
    ],
)
def test_the_warper_leads_to_a_weapon_that_no_shop_at_home_has(
    home: dict[int, int], wing: bool, warper: bool, level: int, buys: tuple[int, str]
) -> None:
    """A Dragon Knight of Prontera went out with a sword of 60, and no two-handed axe is sold there at all."""
    shops = {"far_armouries": {"alberta": [FAR]}, "gear_shops": [ARMOURY]}
    goods_ = {ARMOURY: home, FAR: {STILETTO: 19_500, SUIT: 1_000}}
    plan = profile(
        town_service={**shops, "goods": goods_, "save_map": "prontera"}, server_features={"tw_warper": warper}
    )
    bag = [new_item(70, WHITE_POTION, 20), *([new_item(71, BUTTERFLY_WING, 2)] if wing else [])]

    def change(world: TownWorld) -> None:
        world_with(zeny=RICH, map="prontera", base_level=level)(world)
        world.bag = bag

    s = Situation(
        PlanContext(Town(change, profile=plan).world.frame(1), plan, (), Mode.ACTIVE), Memory(), (), None, True
    )
    offer = outfitting.choice(s)
    assert offer is not None and (offer.item_id, offer.town) == buys


@pytest.mark.parametrize(("level", "goes"), [(98, False), (99, True), (200, True)])
def test_the_last_weapon_of_the_shops_is_worth_the_way(monkeypatch: pytest.MonkeyPatch, level: int, goes: bool) -> None:
    """Seen live: a windhawk with 400,000 Zeny set out with the horn bow (100), the hunter bow (125) two towns away."""
    offer = outfitting.Offer(1, FAR, 64_000, 100, 125, True, "alberta")
    s: Any = SimpleNamespace(me=SimpleNamespace(base_level=level), profile=profile())
    monkeypatch.setattr(outfitting, "_to_spend_on", lambda s, offer: 90_000)
    assert outfitting._is_worth_the_way(s, offer, 100) is goes
    monkeypatch.setattr(outfitting, "_to_spend_on", lambda s, offer: 192_000)
    assert outfitting._is_worth_the_way(s, offer, 100)


def test_a_weapon_that_a_monster_took_off_is_kept_and_put_on_later() -> None:
    """Seen live: a metaling took the axe off a merchant. After three refusals it lay in the storage, and the merchant
    went on with bare hands."""

    def stands(*statuses: int) -> Situation:
        change = world_with(gear(60, KNIFE), statuses=statuses)
        frame = Town(change, profile=profile()).world.frame(1)
        return Situation(PlanContext(frame, profile(), (), Mode.ACTIVE), Memory(), (), None, True)

    stripped, free = stands(50), stands()
    assert weapons.hold_one(stripped) is None and outfit.best(stripped, stripped.frame.bag) is None
    assert isinstance(weapons.hold_one(free), Intent)
    stripped.memory.refusals[f"equip:{KNIFE}"] = (3, "")
    assert KNIFE not in {move.item.item_id for move in storing.to_store(stripped)}


def test_a_dealer_who_was_not_there_is_not_looked_for_on_every_trip() -> None:
    """Four trips of one quest led to Payon and back for a bow."""
    plan = profile(town_service={"gear_shops": [ARMOURY], "goods": {ARMOURY: {STILETTO: 19_500}}})
    frame = Town(world_with(zeny=RICH, map="prontera", base_level=60), profile=plan).world.frame(1)
    s = Situation(PlanContext(frame, plan, (), Mode.ACTIVE), Memory(), (), None, True)
    assert outfitting.choice(s) is not None
    s.memory.town.shut.put_off(ARMOURY, until_ms=s.now + 1)
    assert outfitting.choice(s) is None
    s.memory.town.shut.put_off(ARMOURY, until_ms=s.now)
    assert outfitting.choice(s) is not None


async def test_from_the_far_shop_by_wing() -> None:
    def change(world: TownWorld) -> None:
        world_with(gear(60, STILETTO, on=True), zeny=RICH, map="alberta_in", base_level=60)(world)
        world.bag.append(new_item(71, BUTTERFLY_WING, 2))

    memory, plan = Memory(), profile(town_service={"save_map": "prontera"})
    memory.town.abroad, trip = True, Trip("gear", "", 0)
    frame = Town(change, profile=plan).world.frame(1)
    s = Situation(PlanContext(frame, plan, (), Mode.ACTIVE), memory, (), None, True)
    assert outfitting.is_away(s, trip)
    out = outfitting.shop(s, trip)
    assert isinstance(out, Intent) and out.kind is ActionKind.USE_ITEM


async def test_nothing_that_the_next_job_cannot_use() -> None:
    plan = profile(sold={STILETTO: 19_500, SUIT: 1_000, ROD: 50}, job_change=[{"to": "魔法師"}])
    sold = {STILETTO: 19_500, SUIT: 1_000, ROD: 50}
    change = world_with(gear(60, KNIFE, on=True), sold=sold, zeny=RICH, job_id=0, base_level=12, job_level=5)
    town = await hunt(change, plan)
    assert [i for i in ids(town, ActionKind.SHOP_BUY) if i in CATALOG] == [SUIT]


@pytest.mark.parametrize(("price", "bought"), [(500, True), (30_000, False)])
async def test_a_novice_with_money_does_not_fight_with_bare_hands(price: int, bought: bool) -> None:
    """Seen live: a high novice with 280,000 Zeny bought a suit and beat rabbits with the fists, as an archer to be."""
    sold = {KNIFE: price}
    plan = profile(sold=sold, job_change=[{"to": "弓箭手"}, {"to": "神射手"}])
    town = await hunt(world_with(sold=sold, zeny=RICH, job_id=4001, base_level=1, job_level=1), plan)
    assert (KNIFE in ids(town, ActionKind.SHOP_BUY)) is bought


def test_an_archer_with_a_knife_buys_the_bow_however_weak_it_is() -> None:
    """Seen live: a sniper with 250,000 Zeny and the knife of a novice stood at the training map and could not nock."""
    sold = {BOW: 1_000}
    knife = gear(60, MAIN_GAUCHE, on=True)
    change = world_with(knife, sold=sold, zeny=RICH, job_id=4012, base_level=98, max_weight=27_000, weight=10_600)
    plan = profile(sold=sold, combat={"auto_ammo": [1750]})
    frame, memory = Town(change, profile=plan).world.frame(1), Memory()
    memory.town.wardrobe = ()
    s = Situation(PlanContext(frame, plan, (), Mode.ACTIVE), memory, (), None, True)
    offer = outfitting.choice(s)
    assert offer is not None and offer.item_id == BOW


@pytest.mark.parametrize("already", [0, 1])
def test_an_empty_hand_is_filled_before_the_coat_of_the_list(already: int) -> None:
    """Seen live: a gunslinger without a gun bought coat, shoes and cloak of the list, had used up what a trip may buy,
    and stood at the sea with 2,000 bullets and nothing to shoot them with."""
    shop = Shop(map=INDOORS, x=172, y=130, price=22_000, town="prontera", near=("prontera",))
    sold = {SWORD: 100, BLADE: 2_000, CHAIN: 22_000}
    plan = profile(sold=sold, town_service={"save_map": "prontera"})
    listed = with_list(plan, goal(CHAIN, 1, Way(kind="buy", zeny=22_000, shops=(shop,))))

    def buys(*bag: BagItem) -> int | None:
        change = world_with(*bag, zeny=RICH, map="prontera", job_id=KNIGHT, base_level=60)
        memory = Memory()
        memory.town.wardrobe, memory.town.trip = (), Trip("gear", "", 0)
        memory.town.trip.outfits = already
        frame = Town(change, profile=listed).world.frame(1)
        offer = outfitting.choice(Situation(PlanContext(frame, listed, (), Mode.ACTIVE), memory, (), None, True))
        return None if offer is None else offer.item_id

    assert buys() == BLADE
    assert buys(gear(60, BLADE, on=True)) == CHAIN


@pytest.mark.parametrize(
    ("limit", "takes"),
    [
        ({}, 60_000),
        ({"goal": {"max_zeny_spent": 5_000}}, 1_000),
        ({"goal": {"max_zeny_spent": 900}}, None),
        # With the goal reached only the rest is spent, but a bow there must be.
        ({"goal": {"zeny": 95_000}}, 1_000),
        ({"goal": {"zeny": 100_000}}, 1_000),
        ({"town_service": {"min_zeny_reserve": 90_000}}, 1_000),
    ],
)
def test_the_bow_stays_within_the_players_limits(limit: dict[str, Any], takes: int | None) -> None:
    """With 5,000 for the whole run a bow for 60,000 was bought."""
    sold = {BOW: 1_000, 1713: 60_000}
    knife = gear(60, MAIN_GAUCHE, on=True)
    change = world_with(knife, sold=sold, zeny=100_000, job_id=ARCHER, base_level=60, attack_range=1)
    plan = profile(sold=sold, combat={"auto_ammo": [1750]}, **limit)
    frame, memory = Town(change, profile=plan).world.frame(1), Memory()
    memory.town.wardrobe = ()
    s = Situation(PlanContext(frame, plan, (), Mode.ACTIVE), memory, (), None, True)
    offer = outfitting.choice(s)
    assert s.no_bow and (None if offer is None else offer.price) == takes
    memory.town.allowance = 800
    assert goods.budget(s, For.BOW) <= 800


@pytest.mark.parametrize(("zeny", "buys"), [(1_259, True), (300, False)])
def test_the_bow_comes_before_the_arrows(zeny: int, buys: bool) -> None:
    """Seen live: the guild gives none to who has been reborn. One put its last 1,259 Zeny into arrows, could not put
    them on, and waited at the training map for good. Until the bow is paid she fights with what is in her hand."""
    sold = {BOW: 1_000}
    items = {"supplies": {1750: {"min": 200, "keep": 1_500, "buy_to": 1_500}}, "sell_others_below_zeny": 30_000}
    me = {"zeny": zeny, "job_id": 4004, "base_level": 10, "job_level": 1, "attack_range": 1}
    change = world_with(gear(60, MAIN_GAUCHE, on=True), sold=sold, **me)
    plan = profile(items, sold=sold, combat={"auto_ammo": [1750]}, town_service={"min_zeny_reserve": 0})
    frame, memory = Town(change, profile=plan).world.frame(1), Memory()
    memory.town.wardrobe = ()
    s = Situation(PlanContext(frame, plan, (), Mode.ACTIVE), memory, (), None, True)
    offer = outfitting.choice(s)
    assert (offer is not None and offer.item_id == BOW) is buys
    assert not outfitting.lacks_something(s) and 1750 not in {item_id for item_id, *_ in goods.to_buy(s)}
    assert s.no_bow and s.by_hand and s.broke is not buys
    assert not combat.out_of_ammo(s) and combat.ammo(s) is None
    bag = (*frame.bag, gear(61, BOW))
    s = Situation(PlanContext(replace(frame, bag=bag), plan, (), Mode.ACTIVE), memory, (), None, True)
    assert not s.no_bow and 1750 in {item_id for item_id, *_ in goods.to_buy(s)}


SEARCHED = StorageState(True, "personal", 1, 600, (gear(5, PLATE),))


@pytest.mark.parametrize(
    ("kind", "seen"), [("personal", True), (None, True), ("guild", False)], ids=["personal", "unknown", "guild"]
)
def test_the_gear_in_the_storage_is_that_of_our_own(kind: str | None, seen: bool) -> None:
    memory = Memory()
    memory.town._see_storage(replace(SEARCHED, kind=kind))
    assert (memory.town.wardrobe is not None) is seen


def test_what_the_player_took_out_during_a_stop_is_not_one_of_two() -> None:
    """The list of the storage was kept over the stop, so the same coat in the bag was thought to be a second one."""
    coat = gear(60, PLATE)
    plan = profile()
    change = world_with(coat, job_id=SWORDMAN, base_level=GEAR[PLATE].level - 1)
    frame, memory = Town(change, profile=plan).world.frame(1), Memory()
    s = Situation(PlanContext(frame, plan, (), Mode.ACTIVE), memory, (), None, True)
    memory.town._see_storage(SEARCHED)
    assert outfit.why_kept(s, coat) is None, "one of the two is enough"
    memory.town.reset("stop", errands.LASTING)
    assert memory.town.wardrobe is None and outfit.why_kept(s, coat) is not None


def test_what_was_seen_of_the_storage_is_forgotten_when_the_player_stops_it() -> None:
    """Else a way to town for things that the player has taken out, or bought and sold, meanwhile."""
    town, fresh = Memory().town, Memory().town
    town._see_storage(replace(SEARCHED, items=(gear(5, PLATE, identified=False), new_item(6, QUIVER, 2))))
    town.unsold, town.traded = {"5-odd"}, {PLATE}
    seen = ("stored", "wardrobe", "dusty", "quivers", "unsold", "traded")
    assert all(getattr(town, name) != getattr(fresh, name) for name in seen)
    town.reset("pause", errands.LASTING)
    assert all(getattr(town, name) != getattr(fresh, name) for name in seen), "a pause is none"
    town.reset("stop", errands.LASTING)
    assert {name: getattr(town, name) for name in seen} == {name: getattr(fresh, name) for name in seen}


def test_instruments_are_for_bards_and_whips_for_dancers() -> None:
    """Live: a clown sold the guitar he had come with, for the table knew nothing that only one sex can wear."""
    guitar, whip = GEAR[1907], GEAR[1960]
    assert can_wear(guitar, "Bard") and not can_wear(guitar, "Dancer")
    assert can_wear(whip, "Dancer") and not can_wear(whip, "Bard")


# --- above level 99 ---------------------------------------------------------------------------------


async def test_what_the_high_maps_drop_is_worn_by_whom_it_is_for() -> None:
    held, better = gear(60, KATANA, on=True), gear(61, CLAYMORE, options=2)
    assert await worn(held, better, job_id=DRAGON_KNIGHT, base_level=200) == {CLAYMORE}
    assert await worn(held, better, job_id=DRAGON_KNIGHT, base_level=199) == {KATANA}
    assert await worn(held, better, job_id=RUNE_KNIGHT, base_level=200) == {KATANA}, "for fourth jobs only"
    # What dropped has options, and gives way to something better all the same.
    about = {"job_id": DRAGON_KNIGHT, "base_level": 200}
    assert await worn(replace(better, equipped=True, worn_in=34), gear(62, FORCE), **about) == {FORCE}


def test_the_forms_of_the_jobs() -> None:
    assert form_of(DRAGON_KNIGHT) == form_of(4308) == FOURTH and form_of(RUNE_KNIGHT) == THIRD_UPPER
    assert form_of(4054) == form_of(4239) == THIRD and form_of(4008) == UPPER
    assert form_of(KNIGHT) == form_of(4211) == form_of(4215) == NORMAL
    assert max(row.weapon_level for row in GEAR.values()) < len(outfit.REFINEMENT)


@pytest.mark.parametrize("skills", [(524,), (3009, 524)])
@pytest.mark.parametrize("found", [13066, 13332])
def test_a_ninja_takes_the_stronger_of_dagger_and_huuma(skills: tuple[int, ...], found: int) -> None:
    """Kunai (524) fly from any weapon. One skill of the plan that wants a huuma shuriken (3009) must not make a dagger
    useless."""
    plan = profile(attack_skills=[{"skill": number} for number in skills])
    new = replace(gear(61, KNIFE), item_id=found, name="新的", fingerprint="new", fits_in=GEAR[found].slots)

    def change(world: TownWorld) -> None:
        world_with(gear(60, KNIFE, on=True), new, job_id=4211, base_level=101)(world)
        world.skills = [SkillState(number, 5, SkillTarget.ENEMY, sp_cost=10, range_cells=9) for number in skills]

    frame = Town(change, profile=plan).world.frame(1)
    s = Situation(PlanContext(frame, plan, (), Mode.ACTIVE), Memory(), (), None, True)
    best = outfit.best(s, s.frame.bag)
    assert best is not None and best[0].item_id == found
