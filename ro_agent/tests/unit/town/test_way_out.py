"""Without a wing on maps that only a wing leads home from (town.way_out)."""

from __future__ import annotations

import re
from collections.abc import Callable
from dataclasses import replace
from pathlib import Path
from typing import Any

import pytest
from town_fakes import Town

from ro_agent.behavior.town import wing_shops
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.types import ActionKind, RunState
from ro_agent.rules import ways_out
from ro_agent.rules.bag import FLY_WING
from ro_agent.rules.one_way_table import NEAR_MOROCC, ONE_WAY
from ro_agent.sources.mock_town import FIELD, JELLOPY, TOWN, WING, Npc, Page, Script, TownWorld, demo_profile, new_item
from ro_agent.sources.mock_world import Monster

SITS = {"enabled": True, "hp_enter": "45%", "hp_exit": "85%", "only_when_needed": True}
SCRIPTS = Path(__file__).parents[4] / "upstream" / "rathena" / "npc"


def _plan(**more: Any) -> LoadedProfile:
    wings = {"min": 1, "keep": 1, "buy_to": 1}
    settings: dict[str, Any] = {
        "town_service": {"save_map": TOWN, "min_zeny_reserve": 0},
        "server_features": {"tw_warper": True},
        "lock_map": {"map": FIELD, "center": [160, 185], "radius": [35, 35]},
        "safety": {"keep_going": True, "on_death": "respawn"},
    }
    return demo_profile({"supplies": {"蝴蝶翅膀": wings}, "sell_whitelist": ["傑勒比結晶"]}, **(settings | more))


def _ship(world: TownWorld, gate: ways_out.Exit, lands: str) -> Npc:
    def talk(world: TownWorld) -> Script:
        yield Page("next", "旅途愉快嗎？")
        if (yield Page("menu", "要回去嗎？", ("回艾爾貝塔", "取消"))) == 0:
            yield Page("close", "出發！")
            world.enter(lands, (20, 20), expected=False)

    return Npc(800 + len(world.npcs), "船長", gate.map, gate.cell, talk)


def _stands(
    here: str, zeny: int, loot: int = 0, share: int = 8, more: Callable[[TownWorld], None] | None = None
) -> Callable[[TownWorld], None]:
    """``share``: of the weight limit, in tenths; at 8 the plan goes home."""

    def change(world: TownWorld) -> None:
        world.links |= {
            "gon_dun02": {"gon_dun01": (20, 20)},
            "gon_dun01": {"gon_dun02": (20, 20), "gonryun": (20, 20)},
            "gonryun": {"gon_dun01": (20, 20), "gon_fild01": (20, 20)},
            "gon_fild01": {"gonryun": (20, 20)},
            "alberta": {TOWN: (156, 30)},
            "mal_dun01": {"malangdo": (20, 20)},
            "malangdo": {"mal_dun01": (20, 20)},
        }
        for name in ("gonryun", "malangdo"):
            place = wing_shops.SHOPS[name]
            world.npcs.append(Npc(700 + len(world.npcs), "道具商人", place.map, place.cell, shop=True))
        for gate in ways_out.EXITS:
            if gate.map in ("gon_fild01", "tur_d03_i"):
                world.npcs.append(_ship(world, gate, gate.to))
        most = world.me.max_weight or 0
        world.me = replace(world.me, map=here, cell=(100, 100), zeny=zeny, weight=most * share // 10)
        world.bag = [item for item in world.bag if item.item_id not in (WING, JELLOPY)]
        world.units = {}
        world.prices[WING] = 1_000
        if loot:
            world.give(JELLOPY, loot)
        if more is not None:
            more(world)

    return change


@pytest.mark.parametrize(("share", "loot"), [(8, 0), (9, 0), (9, 100)])
async def test_with_money_a_wing_is_bought_in_the_town_near_by(share: int, loot: int) -> None:
    """At the weight limit something has to be sold first."""
    town = await Town(_stands("gon_dun02", 354_000, loot, share), profile=_plan()).begin()
    await town.until(lambda: town.world.me.map == TOWN, 1_500)
    assert town.world.me.map == TOWN, town.why
    rows = [row for args in town.did(ActionKind.SHOP_BUY) for row in args["items"]]
    assert [(row["item_id"], row["amount"]) for row in rows[:1]] == [(WING, 1)]


@pytest.mark.parametrize(
    ("here", "share", "zeny"), [("gon_dun02", 8, 100), ("gon_dun02", 11, 354_000), ("tur_d03_i", 8, 100)]
)
async def test_else_the_ship_takes_us(here: str, share: int, zeny: int) -> None:
    """Seen live on gon_dun02: 354,000 Zeny, 111% of the weight limit, and "no way" for as long as it ran. Above the
    limit nobody sells us anything."""
    town = await Town(_stands(here, zeny, share=share), profile=_plan()).begin()
    await town.until(lambda: town.world.me.map == "alberta", 1_500)
    assert town.world.me.map == "alberta", town.why
    assert any("到艾爾貝塔（alberta）" in decision.reason for decision in town.tape.decisions)
    assert not town.did(ActionKind.SHOP_BUY)
    await town.until(lambda: town.world.me.map == TOWN, 1_500)
    assert town.world.me.map == TOWN, town.why


async def test_what_one_dealer_refused_is_not_held_against_the_next() -> None:
    """The first never opened the shop, and the one beyond the sea "would not sell" before anybody had asked."""

    def next_one(world: TownWorld) -> None:
        place = wing_shops.SHOPS["alberta"]
        world.links |= {"alberta": {TOWN: (156, 30), place.map: (20, 20)}, place.map: {"alberta": (20, 20)}}
        world.npcs.append(Npc(780, "道具商人", place.map, place.cell, shop=True))

    town = Town(_stands("gon_dun02", 354_000, more=next_one), profile=_plan())
    refused = town.world._why_refused
    town.world._why_refused = lambda intent: (  # type: ignore[method-assign]
        "Busy: moment" if intent.kind is ActionKind.SHOP_OPEN and town.world.me.map == "gonryun" else refused(intent)
    )
    await town.begin()
    await town.until(lambda: town.world.me.map == TOWN, 2_500)
    assert town.world.me.map == TOWN, town.why
    assert {frame.self.map for frame in town.tape.frames} >= {"gonryun", "alberta", "alberta_in"}
    rows = [row for args in town.did(ActionKind.SHOP_BUY) for row in args["items"]]
    assert [(row["item_id"], row["amount"]) for row in rows[:1]] == [(WING, 1)]
    # And the first one is not asked for ever.
    assert len(town.sent(ActionKind.SHOP_OPEN)) <= 6


def _hall(world: TownWorld) -> None:
    """Of the rune knights: only the Kafra leads out of it, for 600 Zeny."""

    def talk(world: TownWorld) -> Script:
        if (yield Page("menu", "需要什麼服務呢？", ("使用倉庫", "租用手推車", "使用傳送服務", "取消"))) != 2:
            return
        fares = ("依斯魯得島 -> 600z", "吉芬 -> 1200z", "艾爾貝塔 -> 1800z", "Cancel")
        if (yield Page("menu", "請選擇目的地。", fares)) == 0:
            world.me = replace(world.me, zeny=(world.me.zeny or 0) - 600)
            if world.left_in_total is not None:
                world.left_in_total -= 600
            world.enter("izlude", (20, 20), expected=False)

    world.links["izlude"] = {TOWN: (156, 30)}
    world.npcs.append(Npc(790, "卡普拉職員", "job3_rune01", (92, 62), talk))


async def test_out_of_the_hall_of_the_rune_knights_with_the_kafra() -> None:
    """Seen live: 211,000 Zeny and no wing right after the change of job, and "no way" until the run was ended."""
    town = await Town(_stands("job3_rune01", 211_000, more=_hall), profile=_plan()).begin()
    await town.until(lambda: town.world.me.map == TOWN, 1_500)
    assert town.world.me.map == TOWN, town.why
    assert town.world.me.zeny is not None and town.world.me.zeny <= 210_400


@pytest.mark.parametrize(
    ("left", "goal", "out"), [(0, 0, False), (599, 0, False), (600, 0, True), (None, 500, False), (None, 700, True)]
)
async def test_a_fare_over_the_limit_of_the_player_is_not_paid(left: int | None, goal: int, out: bool) -> None:
    """The game cannot refuse what is paid in a talk: it pauses the plugin afterwards. ``left``: the limit in the game;
    ``goal``: goal.max_zeny_spent. The reserve does not count, for nothing can be bought or earned in there."""

    def limited(world: TownWorld) -> None:
        _hall(world)
        world.left_in_total, world.tells_limits = left, left is not None

    plan = _plan(goal={"max_zeny_spent": goal}, town_service={"save_map": TOWN, "min_zeny_reserve": 900})
    town = await Town(_stands("job3_rune01", 1_200, more=limited), profile=plan).begin()
    for _ in range(600):
        await town.controller.step()
    assert (town.world.me.map != "job3_rune01") is out, town.last.reason
    assert (town.world.me.zeny == 1_200) is not out
    if not out:
        told = [skipped.reason for decision in town.tape.decisions for skipped in decision.skipped]
        assert any("600 Zeny" in reason and "花費上限" in reason for reason in told)


async def test_where_nobody_takes_us_the_wing_is_earned() -> None:
    def prey(world: TownWorld) -> None:
        for n in range(3):
            world.add(Monster(900 + n, 1002, "波利", (102 + n, 100)))

    town = await Town(_stands("mal_dun01", 100, more=prey), profile=_plan()).begin()
    await town.until(lambda: len(town.sent(ActionKind.ATTACK)) > 2, 1_500)
    assert town.world.me.map == "mal_dun01" and town.state is RunState.RUNNING, town.why
    town.world.give(JELLOPY, 500)
    await town.until(lambda: town.world.me.map == TOWN, 2_500)
    assert town.world.me.map == TOWN, town.why
    assert town.did(ActionKind.SHOP_SELL) and town.did(ActionKind.SHOP_BUY)


async def test_who_hunts_for_the_way_home_does_not_wait_for_a_trip() -> None:
    """Seen live: a Ranger in the pyramid, no wing, no potion, HP 60 percent and 225,000 Zeny. "On the way to town", he
    stood among the mummies for good."""

    def hurt(world: TownWorld) -> None:
        world.me = replace(world.me, hp=(world.me.max_hp or 0) * 6 // 10)
        world.bag = [item for item in world.bag if item.category != "healing" and "藥水" not in item.name]
        for n in range(3):
            world.add(Monster(900 + n, 1002, "波利", (102 + n, 100)))

    plan = _plan(recovery_items=[{"item": "紅色藥水", "hp_below": "70%"}], sit_auto=SITS)
    town = await Town(_stands("mal_dun01", 100, more=hurt), profile=plan).begin()
    await town.until(lambda: len(town.sent(ActionKind.ATTACK)) > 2, 1_500)
    assert town.world.me.map == "mal_dun01" and town.state is RunState.RUNNING, town.why


async def test_by_wing_out_of_a_hall_without_a_door_to_who_lets_us_out() -> None:
    """Seen live: ten minutes up and down in a hall of the pyramid, and the cat that leads home stood in the first."""

    def halls(world: TownWorld) -> None:
        gate = next(gate for gate in ways_out.EXITS if gate.map == "moc_prydn1")
        world.npcs.append(_ship(world, gate, "alberta"))
        world.bag.append(replace(new_item(70, WING, 20), item_id=FLY_WING, name="蒼蠅翅膀"))

    town = Town(_stands("moc_prydn1", 100, share=2, more=halls), profile=_plan())
    refused = town.world._why_refused

    def flown() -> int:
        return 20 - town.world.has(FLY_WING)

    town.world._why_refused = lambda intent: (  # type: ignore[method-assign]
        "NoPath" if intent.kind is ActionKind.NAVIGATE and flown() < 3 else refused(intent)
    )
    await town.begin()
    await town.until(lambda: town.world.me.map == "alberta", 2_500)
    assert town.world.me.map == "alberta" and flown() == 3, town.why


def _camp(world: TownWorld) -> None:
    """Of the expedition: a cat, the next cat, and a hole in the ground before Mora."""

    def cat(gate: ways_out.Exit) -> Npc:
        def talk(world: TownWorld) -> Script:
            yield Page("next", "今天天氣真好，對吧！")
            spoken = gate.says[1].split("（")[0]
            menu = ("算了", f"{spoken}（10個罐頭食品）", f"{spoken}（{gate.fare:,} Zeny）", "魔怒克野外（10,000 Zeny）")
            if (yield Page("menu", "我們提供傳送服務", menu)) == 2:
                world.me = replace(world.me, zeny=(world.me.zeny or 0) - gate.fare)
                world.enter(gate.to, (20, 20), expected=False)

        return Npc(800 + len(world.npcs), "貓咪傳送師", gate.map, gate.cell, talk)

    world.links |= {"mid_camp": {}, "dali": {"mid_camp": (20, 20)}, "spl_fild02": {}, "bif_fild02": {}, "mora": {}}
    for gate in ways_out.EXITS:
        if gate.map in ("mid_camp", "spl_fild02", "bif_fild02"):
            world.npcs.append(cat(gate) if gate.fare else _ship(world, gate, gate.to))
    place = wing_shops.SHOPS["mora"]
    world.npcs.append(Npc(699, "道具商人", place.map, place.cell, shop=True))


async def test_from_the_camp_beyond_the_rift_the_cats_lead_to_a_dealer_in_wings() -> None:
    """Seen live: a Ranger with 237,000 Zeny had no wing there, and tried for the storage, the shop and four grounds in
    turn until he was stopped by hand."""
    town = await Town(_stands("mid_camp", 237_000, share=2, more=_camp), profile=_plan()).begin()
    await town.until(lambda: town.world.me.map == TOWN, 3_000)
    assert town.world.me.map == TOWN, town.why
    seen = list(dict.fromkeys(frame.self.map for frame in town.tape.frames))
    assert seen[:5] == ["mid_camp", "spl_fild02", "bif_fild02", "mora", TOWN]
    assert town.world.me.zeny == 237_000 - 65_000 - 1_000, "two cats and a wing"


async def test_out_of_the_camp_beyond_the_rift_without_money_to_where_it_is_earned() -> None:
    town = await Town(_stands("mid_camp", 100, share=2, more=_camp), profile=_plan()).begin()
    await town.until(lambda: town.world.me.map == "dali", 1_500)
    assert town.world.me.map == "dali" and town.world.me.zeny == 100, town.why


async def test_out_of_a_room_without_a_door_to_where_there_is_prey() -> None:
    """Behind the rift there is no way home at all."""

    def guild(world: TownWorld) -> None:
        # The room of the master has no way to the door of the house.
        world.links |= {"spl_in02": {}, "splendide": {"spl_fild02": (20, 20)}, "spl_fild02": {"splendide": (20, 20)}}
        gate = next(gate for gate in ways_out.EXITS if gate.map == "spl_in02")
        world.npcs.append(_ship(world, gate, "splendide"))

    town = await Town(_stands("spl_in02", 100, more=guild), profile=_plan()).begin()
    await town.until(lambda: town.world.me.map == "spl_fild02", 1_500)
    assert town.world.me.map == "spl_fild02" and town.state is RunState.RUNNING, town.why


async def test_who_can_not_even_fight_there_is_sent_home_by_the_monsters() -> None:
    def foe(world: TownWorld) -> None:
        world.add(Monster(900, 1002, "波利", (108, 100), hp=9_000, bite=(150, 200), angry=True))

    town = await Town(_stands("dic_dun01", 100, share=10, more=foe), profile=_plan()).begin()
    await town.until(lambda: town.world.me.map == TOWN, 2_500)
    assert town.did(ActionKind.RESPAWN) and town.state is RunState.RUNNING, town.why


def test_the_way_is_known_from_where_the_plans_lead() -> None:
    dealers = {place.map for place in wing_shops.SHOPS.values()}
    found = {name: ways_out.find(name, dealers, home=NEAR_MOROCC) for name in ("gon_dun02", "tur_d03_i", "nif_fild01")}
    assert found["gon_dun02"] == ways_out.Way(None, "gonryun", 2)
    leads = {name: way.first.to for name, way in found.items() if way is not None and way.first is not None}
    assert leads == {"tur_d03_i": "alberta", "nif_fild01": "umbala"}
    pyramid = ways_out.find("moc_prydn2", dealers, home=NEAR_MOROCC)
    assert pyramid is not None and pyramid.first is not None and pyramid.first.map == "moc_prydn1"
    # Seen live: a Ranger with 237,000 Zeny and without a wing stood in the camp of the expedition.
    camp = ways_out.find("mid_camp", dealers, home=NEAR_MOROCC, zeny=60_000)
    assert camp is not None and camp.first is not None and camp.first.to == "spl_fild02"
    assert ways_out.find("mid_camp", dealers, home=NEAR_MOROCC, zeny=54_999) is None
    assert {gate.map for gate in ways_out.EXITS} - {"job3_rang01", "job3_arch01", "job3_arch02"} <= ONE_WAY
    arch = ways_out.find("job3_arch02", set())
    assert arch is not None and arch.first is not None and arch.first.to == "job3_arch01"
    assert ways_out.find("job3_rune01", dealers, zeny=599) is None
    # Seen live: a soul reaper of 132 tried for the storage, the shop and the ground in turn from the hall of Eden.
    eden = ways_out.find("moc_para01", set())
    assert eden is not None and eden.first is not None and not eden.first.talks and eden.first.to == "prontera"


@pytest.mark.skipif(not SCRIPTS.is_dir(), reason="needs upstream/rathena")
def test_each_exit_is_where_the_server_has_it() -> None:
    text = "\n".join(f.read_text(encoding="latin-1") for f in SCRIPTS.rglob("*.txt") if "custom" not in f.parts[-3:])
    for gate in ways_out.EXITS:
        at = rf"^{gate.map},{gate.cell[0]},{gate.cell[1]},\d+\t"
        if (twin := re.search(rf"{at}duplicate\((.*?)\)", text, re.M)) is not None:
            at = rf"^-\t(?=script\t{re.escape(twin[1])}\t)"
        start = re.search(rf"{at}(script|warp2)\t(.*)", text, re.M)
        assert start is not None, gate
        if start[1] == "warp2":
            assert f",{gate.to}," in start[2], gate
            continue
        body = text[start.start() : text.index("\n}", start.start())]
        if gate.fare and twin is not None:
            # The cats write their menu themselves, from two lists.
            name, zeny = re.fullmatch(r"(.*) \((.*) Zeny", gate.says[0]).groups()  # type: ignore[union-attr]
            assert int(zeny.replace(",", "")) == gate.fare, gate
            assert re.search(rf'"{name}"\) warp "{gate.to}"', body), gate
            lists = re.findall(r"@map\$\[0\],(.*?);.*?@cost\[0\],(.*?);", body, re.S)
            assert any(
                (f'"{name}"', str(gate.fare // 1_000)) in zip(places.split(","), costs.split(","), strict=False)
                for places, costs in lists
            ), gate
            continue
        if gate.fare:
            # A Kafra: what she does stands in functions of her own.
            fares = re.search(rf'"{gate.map}"\) \{{(.*?)\}}', text, re.S)
            assert "F_Kafra" in body and fares is not None and fares[1].lower().count(f'"{gate.to}"') == 1, gate
            assert re.search(rf"wrpP\[0\], {gate.fare},", fares[1]), gate
            continue
        assert re.search(rf'warp (".*",)?"{gate.to}"', body), gate
