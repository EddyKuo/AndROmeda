"""An alchemist makes potions of the herbs that he finds, sells the dear ones, and fetches what it takes from two far
towns once the herbs pay for it."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import replace
from typing import Any

import pytest
from town_fakes import Town

from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import barrow, brewing, brews, food, goods, potions, storing
from ro_agent.behavior.town.state import Trip
from ro_agent.config.models import Craft
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, Mode, RunState, SkillState, SkillTarget, SourceRef
from ro_agent.rules import brewing as rules
from ro_agent.rules.brewing import BLUE, BOTTLE, BOWL, GUIDE, HERBS, OVERCHARGE, PHARMACY, TOOLS, WHITE, YELLOW
from ro_agent.sources import mock_town
from ro_agent.sources.mock_town import JELLOPY, TOWN, WARPER, WING, Npc, Page, Script, TownWorld, demo_profile, new_item

YELLOW_HERB, WHITE_HERB, BLUE_HERB, SCELL = 508, 509, 510, 911
SYRUP = 11623
NAMES = {
    **{YELLOW_HERB: "黃色藥草", WHITE_HERB: "白色藥草", BLUE_HERB: "藍色藥草", SCELL: "雪勒結晶", SYRUP: "白色糖漿"},
    **{item: rules.NAMES[item] for item in (GUIDE, BOWL, BOTTLE, YELLOW, BLUE)},
}
WAYS = {
    BLUE: {BLUE_HERB: 1, SCELL: 1, BOWL: 1, BOTTLE: 1, GUIDE: 0},
    WHITE: {WHITE_HERB: 1, BOWL: 1, BOTTLE: 1, GUIDE: 0},
    YELLOW: {YELLOW_HERB: 1, BOWL: 1, BOTTLE: 1, GUIDE: 0},
}
KIT = {GUIDE: 1, BOWL: 300, BOTTLE: 300}
EASY = {"dex": (60, 0, 0), "luk": (30, 0, 0), "int": (40, 0, 0), "vit": (1, 0, 0)}


@pytest.fixture(autouse=True)
def _known(monkeypatch: pytest.MonkeyPatch) -> None:
    for item, name in NAMES.items():
        monkeypatch.setitem(mock_town.NAMES, item, name)
        monkeypatch.setitem(mock_town.WEIGHTS, item, 10)
        monkeypatch.setitem(mock_town.CATEGORIES, item, "material" if item in TOOLS | {SCELL} else "healing")


def alchemist(brew: bool = True, items: dict[str, Any] | None = None, **more: Any) -> LoadedProfile:
    supplies = {"白色藥水": {"min": 0, "keep": 50, "buy_to": 0}, "蝴蝶翅膀": {"min": 1, "buy_to": 1, "max_price": 500}}
    found = {"supplies": supplies, "sell_others": True, "craft": {"brew": brew}, **(items or {})}
    town = {"save_map": TOWN, "goods": {"prt_in 126 76": {SYRUP: 500, WING: 300}}, "gear_shops": [f"{TOWN} 1 1"]}
    plan = demo_profile(found, **{"server_features": {"tw_warper": True}, "town_service": town, **more})
    # The supplies of the plan are ours, not the player's.
    ours = {plan.path_of("items", "supplies", name): SourceRef("presets/player.yaml", 1, 1) for name in supplies}
    return replace(plan, sources=ours)


def by_the_warper(world: TownWorld) -> Script:
    towns = {"普隆德拉（prontera）": (TOWN, (156, 180)), "吉芬（geffen）": ("geffen_in", (170, 120))}
    towns["艾爾帕蘭（aldebaran）"] = "alde_alche", (26, 180)
    where = yield Page("menu", "要去哪裡呢？", (*towns, "離開"))
    if where is not None and where < len(towns):
        world.enter(*list(towns.values())[where], expected=False)


def has(
    bag: dict[int, int] | None = None, stored: dict[int, int] | None = None, zeny: int = 50_000, level: int = 10
) -> Callable[[TownWorld], None]:
    def change(world: TownWorld) -> None:
        worn = [item for item in world.bag if item.equipped]
        world.bag = [new_item(40, WING, 2)]
        world.bag += worn
        world.npcs = [npc for npc in world.npcs if npc.unit_id != WARPER]
        world.npcs.append(Npc(WARPER, "免費傳送師", "prt_fild08", (166, 372), by_the_warper))
        world.bag += [new_item(50 + at, item, n) for at, (item, n) in enumerate((bag or {}).items())]
        world.stored = [new_item(50 + at, item, n) for at, (item, n) in enumerate((stored or {}).items())]
        for skill, name in ((PHARMACY, "配藥"), (OVERCHARGE, "高價賣出")):
            world.skills.append(SkillState(skill, level, SkillTarget.SELF, name, 5, 0, 0, cast_ms=0, ready_at_ms=0))
        world.forges[PHARMACY] = WAYS
        world.pays |= {BLUE: 3_100, WHITE: 744, YELLOW: 111, BLUE_HERB: 37, WHITE_HERB: 74, YELLOW_HERB: 24}
        world.prices |= {WING: 300}
        weight = sum(i.amount * (i.unit_weight or 0) for i in world.bag)
        world.me = replace(world.me, weight=weight, max_weight=40_000, stats=EASY, zeny=zeny)

    return change


def heavy(change: Callable[[TownWorld], None], jellopies: int = 3_000) -> Callable[[TownWorld], None]:
    """So that the way leads to town at once."""

    def loaded(world: TownWorld) -> None:
        change(world)
        world.give(JELLOPY, jellopies)

    return loaded


def seen(change: Callable[[TownWorld], None], plan: LoadedProfile | None = None, trip: bool = True) -> Situation:
    world = Town(change).world
    memory = Memory()
    s = Situation(PlanContext(world.frame(1), plan or alchemist(), (), Mode.ACTIVE), memory, (), None, True)
    memory.town.trip = Trip("no_supply", "", 0) if trip else None
    # As the last look into the storage found it.
    memory.town.wardrobe, memory.town.stored = (), {item.item_id: item.amount for item in world.stored}
    return s


def sold(s: Situation) -> dict[int, int]:
    return {move.item.item_id: move.amount for move in goods.to_sell(s)}


def tried(town: Town) -> list[int]:
    return [args["item"] for args in town.did(ActionKind.MAKE)]


# --- the numbers ---------------------------------------------------------------------------------


def test_how_often_it_works_out() -> None:
    blue, white, yellow = rules.BREWS
    usual = {"learning": 10, "pharmacy": 10, "job_level": 50, "int_": 41, "dex": 60, "luk": 30}
    # 500 + 3,000 + 1,000 + 200 + 600 + 300 of 10,000; the easy ones 2,505 more on the average.
    assert rules.chance(blue, **usual) == pytest.approx(0.56)
    assert rules.chance(white, **usual) == rules.chance(yellow, **usual) == pytest.approx(0.8105)
    assert rules.chance(white, **{**usual, "dex": 900}) == 1.0


@pytest.mark.parametrize(("level", "pays"), [(0, 600), (1, 642), (9, 738), (10, 744)])
def test_what_a_shop_gives_a_merchant(level: int, pays: int) -> None:
    assert rules.overcharged(600, level) == pays


def test_the_dear_ones_are_sold_and_the_herbs_kept() -> None:
    s = seen(has({**KIT, BLUE_HERB: 20, SCELL: 9, WHITE_HERB: 30, BLUE: 4, WHITE: 6}))
    assert brews.plan(s).now == {BLUE: 9, WHITE: 30}
    assert brews.for_the_shop(s) >= {BLUE, WHITE}, "what a white one brings buys three times the HP in syrups"
    assert sold(s).keys() & (HERBS | TOOLS) == set() and sold(s)[BLUE] == 4 and sold(s)[WHITE] == 6
    assert potions.saved(s, WHITE_HERB) and potions.saved(s, WHITE)


@pytest.mark.parametrize("brews_them", [True, False])
def test_herbs_for_a_potion_are_no_food(brews_them: bool) -> None:
    more = {"potions": {"enabled": True, "eat_found": True}, "craft": {"brew": brews_them, "old_pharmacist": False}}
    s = seen(has({**KIT, BLUE_HERB: 30, SCELL: 30}), alchemist(items=more), trip=False)
    assert food.is_free(s, BLUE_HERB) is not brews_them, "the only herb that is eaten as found, for the SP"


@pytest.mark.parametrize("about", ["group", "drinks"])
@pytest.mark.parametrize("file", ["設定.yaml", "presets/player.yaml"])
def test_what_the_player_says_of_a_potion_goes_before_selling_it(about: str, file: str) -> None:
    """117 white ones out of the storage of the account were sold, which the settings said to store."""
    drinks = {"recovery_items": [{"item": "白色藥水", "hp_below": "55%"}]} if about == "drinks" else {}
    groups = {"groups": {"回復藥水": "store"}} if about == "group" else {}
    plan = alchemist(items={"clear_storage": True, **groups}, **drinks)
    at = ("items", "groups", "回復藥水") if about == "group" else ("config", "recovery_items", 0)
    plan = replace(plan, sources={**plan.sources, plan.path_of(*at): SourceRef(file, 1, 1)})
    s = seen(has({GUIDE: 1, WHITE: 6}, {WHITE: 200}), plan)
    assert (WHITE in brews.for_the_shop(s)) is (file != "設定.yaml")
    if file == "設定.yaml":
        assert WHITE not in sold(s) and storing.for_sale_in(s, (new_item(50, WHITE, 200),)) is None


@pytest.mark.parametrize(("signed", "amount"), [(True, 6), (False, 0)])
def test_only_our_own_are_sold_of_a_kind_that_is_stored(signed: bool, amount: int) -> None:
    """The settings that come with the program store blue ones: what lies there may be meant for another character."""
    plan = alchemist(items={"groups": {"好補品": "store"}})
    source = SourceRef("presets/player.yaml", 1, 1)
    plan = replace(plan, sources={**plan.sources, plan.path_of("items", "groups", "好補品"): source})
    s = seen(has({GUIDE: 1, BLUE: 6}), plan)
    bag = [replace(i, cards=(brews.SIGNED, 7)) if signed and i.item_id == BLUE else i for i in s.frame.bag]
    s = replace(s, context=replace(s.context, frame=replace(s.frame, bag=tuple(bag))))
    assert sold(s).get(BLUE, 0) == amount


def test_what_waits_for_its_tools_waits_in_the_storage() -> None:
    """Seen live: the white herbs stayed in the bag, for the plan names them to eat."""
    eats = {"recovery_items": [{"item": "白色藥草", "hp_below": "75%"}]}
    s = seen(has({WHITE_HERB: 50, YELLOW_HERB: 20}), alchemist(**eats))
    put_away = {move.item.item_id: move.amount for move in storing.to_store(s)}
    assert put_away[WHITE_HERB] == 50 and put_away[YELLOW_HERB] == 20


def test_herbs_in_the_cart_go_into_the_storage_too() -> None:
    def change(world: TownWorld) -> None:
        has({})(world)
        world.has_cart, world.cart = True, [new_item(2, WHITE_HERB, 50), new_item(3, YELLOW, 20)]

    cart = {"cart": {"enabled": True}, "default_excess": "store"}
    found = barrow.to_put_away(seen(change, alchemist(items=cart)))
    assert found is not None and found.item_id == WHITE_HERB
    assert barrow.to_put_away(seen(change, alchemist(brew=False, items=cart))) is None, "those are to eat"


def test_our_name_on_a_potion_is_no_card() -> None:
    s = seen(has({GUIDE: 1, WHITE: 6}))
    signed = [replace(i, cards=(brews.SIGNED, 7)) if i.item_id == WHITE else i for i in s.frame.bag]
    marked = replace(s, context=replace(s.context, frame=replace(s.frame, bag=tuple(signed))))
    assert sold(marked)[WHITE] == 6


@pytest.mark.parametrize("why", ["the switch", "the skill", "too hard", "a rule"])
def test_when_nothing_changes(why: str) -> None:
    items = {"sell_whitelist": ["白色藥草"]} if why == "a rule" else {}
    plan = alchemist(brew=why != "the switch", items=items)
    s = seen(has({**KIT, WHITE_HERB: 30}, level=1 if why == "too hard" else 10), plan)
    if why == "the skill":
        s = replace(s, context=replace(s.context, frame=replace(s.frame, skills=())))
    if why == "too hard":
        s = replace(s, context=replace(s.context, frame=replace(s.frame, self=replace(s.me, stats={}, job_level=1))))
        assert brews.gain(s, rules.BREWS[1]) > 0, "a white one pays even then"
        return
    assert brews.plan(s) == brews.Plan() and WHITE_HERB not in brews.kept(s)


def test_what_a_quest_asks_for_is_left_alone(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(progress, "keeps", lambda s, given=True: frozenset({WHITE_HERB}))
    s = seen(has({**KIT, WHITE_HERB: 30, BLUE_HERB: 5, SCELL: 5}, {WHITE_HERB: 90}))
    assert brews.plan(s).now == {BLUE: 5} and WHITE_HERB not in brews.plan(s).fetch


def test_not_more_than_there_is_time_and_sp_for() -> None:
    many = has({GUIDE: 1, BOWL: 400, BOTTLE: 400, WHITE_HERB: 400})
    s = seen(many)
    # 1,000 SP at 5 each.
    assert sum(brews.plan(s).now.values()) == Craft().brew_per_trip == 200
    tired = replace(s, context=replace(s.context, frame=replace(s.frame, self=replace(s.me, sp=60))))
    assert sum(brews.plan(tired).now.values()) == 12


def test_the_storage_gives_what_is_missing() -> None:
    s = seen(has({BOWL: 5}, {GUIDE: 1, BOTTLE: 50, BLUE_HERB: 40, SCELL: 12}))
    assert not brews.plan(s).now and brews.plan(s).ready == {BLUE: 5}, "for so many there are bowls"
    assert {item: n for item, n, _ in storing.to_take(s) if item in NAMES} == {
        **{GUIDE: 1, BOTTLE: 5, BLUE_HERB: 5, SCELL: 5}
    }


# --- a trip --------------------------------------------------------------------------------------


async def test_from_the_storage_to_the_shop() -> None:
    def change(world: TownWorld) -> None:
        has({}, {**KIT, BLUE_HERB: 12, SCELL: 12, WHITE_HERB: 8})(world)
        world.forge_ends = [False, True, True, False]

    town = await Town(heavy(change), profile=alchemist()).begin()
    await town.until(lambda: any(row["item_id"] == BLUE for b in town.did(ActionKind.SHOP_SELL) for row in b["items"]))
    assert tried(town) == [BLUE] * 12 + [WHITE] * 8, town.why
    rows = {r["item_id"]: r["amount"] for b in town.did(ActionKind.SHOP_SELL) for r in b["items"]}
    assert rows[BLUE] == 10 and rows[WHITE] == 8, "two of them failed"
    casts = [args for args in town.did(ActionKind.CAST_UNIT) if args["skill_id"] == PHARMACY]
    assert len(casts) == 20 and town.world.making is None
    kills = town.controller.view().stats.kills
    await town.until(lambda: town.controller.view().stats.kills > kills + 1)
    assert len(tried(town)) == 20, "it is not begun again"


async def test_first_the_loot_then_the_herbs() -> None:
    """With 92 % on him no skill works, and nothing goes into the bag."""
    herbs = {**KIT, BLUE_HERB: 25, SCELL: 25}
    town = await Town(heavy(has({}, herbs), 3_700), profile=alchemist()).begin()
    await town.until(lambda: any(row["item_id"] == BLUE for b in town.did(ActionKind.SHOP_SELL) for row in b["items"]))
    order = [kind for kind, _ in town.world.done if kind in (ActionKind.SHOP_SELL, ActionKind.MAKE)]
    assert order[0] is ActionKind.SHOP_SELL and tried(town) == [BLUE] * 25, town.why
    kills = town.controller.view().stats.kills
    await town.until(lambda: town.controller.view().stats.kills > kills + 1)
    assert len(tried(town)) == 25


@pytest.mark.parametrize(
    ("herbs", "change", "goes"),
    [
        (60, {}, True),
        # Not worth the way, not yet at the shop, refused, often enough.
        (1, {}, False),
        (60, {"done": {"storage"}}, False),
        (60, {"refused": {ActionKind.STORAGE_TAKE: {BLUE_HERB: "ServerRefused"}}}, False),
        (60, {"back_for_herbs": brewing.MOST_BACK}, False),
    ],
)
def test_back_to_the_storage_when_the_loot_is_sold(herbs: int, change: dict[str, Any], goes: bool) -> None:
    """Seen live: too heavy to take anything out when he came, and with the loot sold the trip was over."""
    s = seen(has({}, {**KIT, BLUE_HERB: herbs, SCELL: herbs}))
    trip = s.memory.town.trip
    assert trip is not None
    trip.done = {"storage", "shop", "wear"}
    for name, value in change.items():
        setattr(trip, name, value)
    assert brewing.goes_back(s, trip) is goes
    brewing.go_back(trip)
    assert not brewing.goes_back(s, trip), "the storage comes first now"
    assert change or trip.done == {"wear"}


async def test_without_its_list_the_trip_goes_on() -> None:
    def change(world: TownWorld) -> None:
        has({**KIT, WHITE_HERB: 8})(world)
        world.no_bench = True

    town = await Town(heavy(change), profile=alchemist()).begin()
    kills = town.controller.view().stats.kills
    await town.until(lambda: bool(town.did(ActionKind.SHOP_SELL)))
    await town.until(lambda: town.controller.view().stats.kills > kills + 2)
    casts = [args for args in town.did(ActionKind.CAST_UNIT) if args["skill_id"] == PHARMACY]
    assert not tried(town) and len(casts) == 3 and town.state is RunState.RUNNING, town.why


# --- what it takes -------------------------------------------------------------------------------


def dealer(world: TownWorld) -> Script:
    yield Page("next", "How can I assist you today?")
    what = yield Page("menu", "", ("購買材料。", "購買製作說明書。", "離開。"))
    yield Page("next", "你需要什麼？")
    if what == 0:
        if (yield Page("menu", "", ("藥缽 - 8 Zeny", "取消。"))) == 0:
            yield Page("next", "你要多少？")
            many = yield Page("number", "")
            world._pay(8 * (many or 0))
            world.give(BOWL, many or 0)
    elif (yield Page("menu", "", ("一般藥水製作說明書", "酒精製作說明書", "取消。"))) == 0:
        yield Page("next", "一共是 100000 Zeny。")
        if (yield Page("menu", "", ("購買。", "離開。"))) == 0:
            world._pay(rules.GUIDE_ZENY)
            world.give(GUIDE, 1)
    yield Page("close", "Thank you.")


def abroad(stored: dict[int, int], zeny: int = 400_000, talk: Any = dealer) -> Callable[[TownWorld], None]:
    def change(world: TownWorld) -> None:
        has({}, stored, zeny)(world)
        world.npcs.append(Npc(702, "道具商人", "geffen_in", (171, 123), shop=True, sells=frozenset({BOTTLE})))
        world.npcs.append(Npc(703, "公會銷售員", "alde_alche", (24, 188), talk))
        world.links |= {"geffen_in": {}, "alde_alche": {}}
        world.prices[BOTTLE] = 10

    return change


@pytest.mark.parametrize(
    ("stored", "zeny", "goes"),
    [
        ({BLUE_HERB: 90, SCELL: 90}, 400_000, True),
        ({BLUE_HERB: 30, SCELL: 30}, 400_000, False),
        ({BLUE_HERB: 90, SCELL: 3}, 400_000, False),
        ({BLUE_HERB: 90, SCELL: 90}, 60_000, False),
        ({BLUE_HERB: 90, SCELL: 90, **KIT}, 400_000, False),
        # With the guide there is only the way to pay for.
        ({BLUE_HERB: 30, SCELL: 30, GUIDE: 1}, 60_000, True),
    ],
)
def test_when_it_is_worth_the_way(stored: dict[int, int], zeny: int, goes: bool) -> None:
    s = seen(abroad(stored, zeny))
    s = replace(s, context=replace(s.context, frame=replace(s.frame, self=replace(s.me, map=TOWN))))
    trip = s.memory.town.trip
    assert trip is not None and brewing.is_short(s, trip) is goes


async def test_all_of_it_is_fetched_once_and_used() -> None:
    town = await Town(heavy(abroad({BLUE_HERB: 90, SCELL: 90})), profile=alchemist()).begin()
    await town.until(lambda: town.world.has(GUIDE) > 0)
    bottles = town.world.has(BOTTLE) + town.world.has_stored(BOTTLE)
    assert town.world.me.map == "alde_alche" and bottles == town.world.has(BOWL) == 100, town.why
    await town.until(lambda: len(tried(town)) == 90)
    kills = town.controller.view().stats.kills
    await town.until(lambda: town.controller.view().stats.kills > kills + 2)
    bought = [r for b in town.did(ActionKind.SHOP_BUY) for r in b["items"] if r["item_id"] == BOTTLE]
    assert len(bought) == 1 and len(town.did(ActionKind.DIALOG_NUMBER)) == 1
    assert town.world.me.zeny < 410_000 + 90 * 3_100 - rules.GUIDE_ZENY, "and paid for"
    assert town.world.has(GUIDE) + town.world.has_stored(GUIDE) == 1 and town.state is RunState.RUNNING, town.why


async def test_who_gives_nothing_is_paid_no_second_time() -> None:
    def cheat(world: TownWorld) -> Script:
        yield Page("next", "How can I assist you today?")
        yield Page("menu", "", ("購買材料。", "購買製作說明書。", "離開。"))
        yield Page("menu", "", ("藥缽 - 8 Zeny", "取消。"))
        world._pay(8 * ((yield Page("number", "")) or 0))
        yield Page("close", "Thank you.")

    town = await Town(heavy(abroad({BLUE_HERB: 90, SCELL: 90}, talk=cheat)), profile=alchemist()).begin()
    await town.until(lambda: bool(town.did(ActionKind.DIALOG_NUMBER)))
    kills = town.controller.view().stats.kills
    await town.until(lambda: town.controller.view().stats.kills > kills + 3)
    assert len(town.did(ActionKind.DIALOG_NUMBER)) == 1 and not town.world.has(GUIDE), town.why
    assert town.state is RunState.RUNNING
