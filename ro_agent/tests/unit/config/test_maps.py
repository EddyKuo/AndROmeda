"""One map to stay on, or some of them, as ``route``: presets/maps.json and what the loader makes of it."""

from __future__ import annotations

import json
import shutil
from itertools import pairwise
from pathlib import Path

import pytest

from ro_agent import home
from ro_agent.behavior.town.goods import PRECIOUS
from ro_agent.config import builds, maps, plan_name, routes
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.profile import ConfigError, LoadedProfile
from ro_agent.config.towns import Towns
from ro_agent.engine.types import SourceRef
from ro_agent.rules.gear_table import GEAR
from ro_agent.rules.keep_table import GROUPS, STORE
from ro_agent.rules.one_way_table import ONE_WAY
from ro_agent.rules.potions import KINDS

PRESETS = Path(__file__).parents[3] / "presets"
SHIPPED = maps.read(PRESETS)
PLAIN_ARROW = 1750
HUNTER, KNIGHT = 11, 7
BOW = "弓箭單人練功"
KEPT = {item for group in STORE for item in GROUPS[group]}


def load(root: Path, plan: str, stage: str = "") -> LoadedProfile:
    file = root / "設定.yaml"
    file.write_text(f"plans:\n  甲:\n    {plan}\n", encoding="utf-8")
    loader = FileProfileLoader(PRESETS, None, JsonCatalog.demo(), None, file)
    return loader.load("甲" + (plan_name.MARK + stage if stage else ""))


def wrong(root: Path, plan: str) -> str:
    with pytest.raises(ConfigError) as caught:
        load(root, plan)
    return "\n".join(str(problem) for problem in caught.value.problems)


def stages(profile: LoadedProfile, job: int = HUNTER) -> list[tuple[int, int, str]]:
    assert profile.training is not None
    return [(s.low, s.high, s.map) for s in profile.training.of_job(job) if s.low]


def sold(profile: LoadedProfile) -> set[int | None]:
    return {profile.names.id("item", ref) for ref in profile.settings.items.sell_whitelist}


# --- what the player writes ------------------------------------------------------------------------------


@pytest.mark.parametrize(
    ("plan", "told"),
    [
        ("lock_map: { map: mjolnir_04 }", True),
        ("lock_map: { map: mjolnir_04 }\n    includes: [jobs/swordman_melee.yaml]", False),
        ("route: mjolnir_04", False),
        ("route: 自動", False),
        ("mode: observe", False),
    ],
)
def test_a_map_without_a_script_is_told_whose_script_it_gets(tmp_path: Path, plan: str, told: bool) -> None:
    """Seen live: a knight stood in front of the plants and waited for arrows."""
    found = [str(w) for w in load(tmp_path, plan).warnings if "弓箭手的打法" in str(w)]
    assert len(found) == told and all("設定.yaml 第 3 行" in text and "includes" in text for text in found)


@pytest.mark.parametrize("name", ["pay_fild02", "PAY_FILD02", "斐揚青蛇", "[pay_fild02]", "[{ map: pay_fild02 }]"])
def test_one_map_is_for_every_level_and_every_job(tmp_path: Path, name: str) -> None:
    profile = load(tmp_path, f"route: {name}")
    assert profile.training is not None and profile.training.by_job.keys() >= {0, HUNTER, KNIGHT}
    assert stages(profile) == stages(profile, KNIGHT) == [(1, 276, "pay_fild02")]


def test_a_list_leaves_no_level_without_a_map(tmp_path: Path) -> None:
    profile = load(tmp_path, "route: [pay_fild02, mjolnir_08, yuno_fild07]")
    # Each begins as its script says and lasts until the next one does.
    assert stages(profile) == [(1, 50, "pay_fild02"), (50, 76, "mjolnir_08"), (76, 276, "yuno_fild07")]


def test_own_levels_go_before_those_of_the_script(tmp_path: Path) -> None:
    rows = "[{ map: pay_fild02, levels: [12, 28] }, { map: 妙勒尼巨象甲蟲, levels: [45, 60] }, yuno_fild07]"
    assert [low for low, _, _ in stages(load(tmp_path, f"route: {rows}"))] == [1, 45, 76]


@pytest.mark.parametrize(
    ("route", "said"),
    [
        ("斐揚森林", "請寫代號：pay_fild02（斐揚青蛇）"),
        ("gld_dun01", "免費傳送師不去那裡"),
        ("[no_such_map]", "沒有這張地圖的資料"),
        ("打醬油", "也沒有這張地圖"),
        ("[]", "至少要寫一張地圖"),
        ("[yuno_fild07, pay_fild02]", "由低到高"),
        ("[pay_fild02, 斐揚青蛇]", "寫了兩次"),
        ("[{ map: pay_fild02, levels: [30, 12] }]", "沒有比 12 小"),
        ("[{ levels: [30, 42] }]", "map"),
        ("[pay_fild02, 自動]", "「自動」不能"),
    ],
)
def test_what_cannot_be_is_told_where_it_stands(tmp_path: Path, route: str, said: str) -> None:
    told = wrong(tmp_path, f"route: {route}")
    assert said in told and "第 3 行" in told, told


def test_no_second_map_beside_the_route(tmp_path: Path) -> None:
    assert "兩個留一個" in wrong(tmp_path, "route: pay_fild02\n    lock_map: { map: prt_fild08 }")


def test_little_ground_in_reach_is_told(tmp_path: Path) -> None:
    told = [str(w) for w in load(tmp_path, "route: treasure01").warnings]
    assert any("只占" in text for text in told), told


# --- what a plan becomes ---------------------------------------------------------------------------------


def test_a_script_brings_monsters_loot_town_and_arrows(tmp_path: Path) -> None:
    profile = load(tmp_path, "route: xmas_dun01", f"{BOW}{plan_name.WITH}xmas_dun01")
    settings, ground = profile.settings, SHIPPED.known["xmas_dun01"]
    config, rules = settings.config, settings.monsters.rules
    assert config.lock_map.map == "xmas_dun01" and len(config.lock_map.waypoints) == len(ground.waypoints)
    assert config.town_service.enabled and config.town_service.save_map == "prontera"
    assert config.includes and config.attack_skills and config.server_features.tw_warper
    assert settings.monsters.default_policy == "retaliate"
    assert all(rules[mob].policy == "attack" for mob, _ in ground.hunt)
    assert (rules[1090].policy, rules[1090].teleport) == ("ignore", "on_sight")
    # Gingerbread is food, so it would only have been stored.
    assert {item for item, _ in ground.sell} <= sold(profile) and {538, 539} <= sold(profile)
    # The best arrow of the town, and plain ones.
    ammo = [item for item in config.combat.auto_ammo if item in SHIPPED.arrows or item == PLAIN_ARROW]
    assert ammo[0] == ground.arrows[0] and 1 <= len(ammo) <= 2
    # Before them those that only go with one bow, and are left out without it (behavior/combat.py).
    assert config.combat.auto_ammo[-len(ammo) :] == ammo
    bought = {profile.names.id("item", ref) for ref, supply in settings.items.supplies.items() if supply.buy_to}
    assert set(config.combat.auto_ammo) <= bought and settings.items.potions.enabled


def test_a_map_without_a_script_works_too(tmp_path: Path) -> None:
    profile = load(tmp_path, "route: gef_dun01", f"{BOW}{plan_name.WITH}gef_dun01")
    settings, ground = profile.settings, SHIPPED.known["gef_dun01"]
    assert not ground.title and settings.monsters.default_policy == "attack"
    assert settings.config.lock_map.waypoints and settings.config.town_service.enabled
    # Dracula lives one floor further down, his mini boss here.
    assert ground.bosses and all(settings.monsters.rules[mob].teleport == "on_sight" for mob in ground.bosses)
    assert set(ground.loot) - KEPT <= sold(profile)
    kept = {profile.names.id("item", ref): supply for ref, supply in settings.items.supplies.items()}
    assert {item for item, _ in ground.keep} <= kept.keys() and not {item for item, _ in ground.keep} & sold(profile)


def test_the_player_has_the_last_word_on_the_loot(tmp_path: Path) -> None:
    plan = "route: yuno_fild06\n    items: { each: { 997: store, 756: sell } }"
    names = sold(load(tmp_path, plan, f"{BOW}{plan_name.WITH}yuno_fild06"))
    assert 756 in names and 997 not in names and 7124 in names


@pytest.mark.parametrize("stage", ["", "弓箭單人練功・存錢"])
def test_the_rest_in_the_storage_and_the_loot_of_the_map_in_the_shop(tmp_path: Path, stage: str) -> None:
    """Every template has that word; seen live, a wizard sold nothing for twenty minutes, with shells in the bag."""
    where = "route: 自動" if stage else "lock_map: { map: cmd_fild04 }"
    found = sold(load(tmp_path, f'{where}\n    items: {{ each: {{ "@others": store }} }}', stage))
    assert set(SHIPPED.known["cmd_fild04"].loot) - KEPT <= found and len(found) > 10


@pytest.mark.parametrize("own", ['each: { "@others": keep }', "sell_whitelist: [毛]"])
@pytest.mark.parametrize("where", ["route: yuno_fild06", "lock_map: { map: yuno_fild06 }"])
def test_who_says_what_to_sell_sells_only_that(tmp_path: Path, own: str, where: str) -> None:
    stage = f"{BOW}{plan_name.WITH}yuno_fild06" if where.startswith("route") else ""
    profile = load(tmp_path, f"{where}\n    items: {{ {own} }}", stage)
    assert not {997, 7124} & sold(profile) and not profile.settings.items.sell_others


def test_a_plan_with_only_a_map_and_a_town_is_complete(tmp_path: Path) -> None:
    plan = "lock_map: { map: mjolnir_04 }\n    home: aldebaran\n    includes: [jobs/bow_ranged.yaml]"
    profile = load(tmp_path, plan)
    settings, ground = profile.settings, SHIPPED.known["mjolnir_04"]
    assert profile.training is None
    assert [tuple(cell) for cell in settings.config.lock_map.waypoints] == list(ground.waypoints)
    assert settings.config.lock_map.center is None and settings.config.server_features.tw_warper
    # The presets have that one under its name.
    rules = {profile.names.id("monster", ref) or ref: rule for ref, rule in settings.monsters.rules.items()}
    assert rules[1059].teleport == "on_sight"
    assert set(ground.loot) - KEPT <= sold(profile) and settings.items.potions.enabled
    # Every potion that may be bought is drunk.
    drunk = {profile.names.id("item", rule.item) for rule in settings.config.recovery_items}
    assert KINDS.keys() <= drunk


def test_no_potion_is_bought_that_is_never_drunk(tmp_path: Path) -> None:
    own = "home: payon\n    recovery_items: [{ item: 白色藥水, hp_below: 40% }, { item: 紅色藥水, hp_below: 60% }]"
    settings = load(tmp_path, own).settings
    priced = {item for goods in settings.config.town_service.goods.values() for item in goods}
    assert settings.items.potions.enabled and priced & KINDS.keys() == {501, 504}


def test_own_places_stay(tmp_path: Path) -> None:
    plan = "lock_map: { map: mjolnir_04, waypoints: [[10, 20], [30, 40]] }\n    home: aldebaran"
    assert load(tmp_path, plan).settings.config.lock_map.waypoints == [[10, 20], [30, 40]]
    usual = load(tmp_path, "lock_map: { map: prt_fild08 }").settings.config.lock_map
    assert usual.center is not None, "the presets have an area for that one"


def test_a_boss_of_the_route_leaves_an_archer_his_arrows(tmp_path: Path) -> None:
    """The same step is for all jobs and names no ammunition, so the bow was left empty."""
    profile = load(tmp_path, "route: 獸人英雄", f"{BOW}{plan_name.WITH}獸人英雄")
    assert profile.settings.config.combat.auto_ammo


@pytest.mark.parametrize("word", ["sell", "skip"])
def test_what_the_player_does_not_want_is_not_carried_either(tmp_path: Path, word: str) -> None:
    """A step of a route buys 60 wings; with only the word of the player changed they were bought again and again."""
    plan = f'route: pay_fild02\n    items: {{ each: {{ "蒼蠅翅膀 #601": {word} }} }}'
    profile = load(tmp_path, plan, f"{BOW}{plan_name.WITH}pay_fild02")
    assert 601 not in {profile.names.id("item", ref) for ref in profile.settings.items.supplies}


@pytest.mark.parametrize(("far", "sword"), [(9, 1), (3, 1)])
def test_one_distance_for_all_jobs_is_no_mistake(tmp_path: Path, far: int, sword: int) -> None:
    plan = f"route: 自動\n    combat: {{ preferred_distance: {far} }}"
    training = load(tmp_path, plan).training
    assert training is not None
    step = training.of_job(0)[0].name
    assert load(tmp_path, plan, step).settings.config.combat.preferred_distance == sword


# --- what is shipped -------------------------------------------------------------------------------------


@pytest.mark.parametrize("ground", SHIPPED.scripts, ids=lambda ground: ground.map)
def test_every_script_loads(tmp_path: Path, ground: maps.Ground) -> None:
    for way in (BOW, "騎士單人練功"):
        known = {route.name for route in routes.read(PRESETS)}
        name = way if way in known else BOW
        profile = load(tmp_path, f"route: {ground.map}", f"{name}{plan_name.WITH}{ground.map}")
        assert {item for item, _ in ground.sell} - KEPT <= sold(profile) and not KEPT & sold(profile)
        assert not [w for w in profile.warnings if not str(w.message).startswith("待查")]


@pytest.mark.parametrize(("word", "is_sold"), [("store", False), ("keep", False), ("skip", False), ("sell", True)])
def test_a_script_sells_nothing_of_a_group_that_is_kept(tmp_path: Path, word: str, is_sold: bool) -> None:
    crafts, needless = 972, 906
    assert crafts in GROUPS["製作材料"] and all(needless not in members for members in GROUPS.values())
    plan = f'route: pay_fild02\n    items: {{ each: {{ "@製作材料": {word} }} }}'
    found = sold(load(tmp_path, plan, f"{BOW}{plan_name.WITH}pay_fild02"))
    assert (crafts in found) is is_sold and needless in found


def test_the_table_holds_together() -> None:
    towns = Towns.read(PRESETS)
    assert len(SHIPPED.scripts) == 16 and len(SHIPPED.known) > 300
    for ground in SHIPPED.known.values():
        assert ground.home in towns.known and ground.home not in ONE_WAY and ground.waypoints, ground.map
        assert 0 < ground.low < ground.high and set(ground.arrows) == SHIPPED.arrows.keys()
        # What the script does not name is stored if it is worth something, and never both.
        assert not PRECIOUS & set(ground.loot), ground.map
        assert not {item for item, _ in ground.keep} & {*ground.loot, *(item for item, _ in ground.sell)}
    for ground in SHIPPED.scripts:
        assert ground.share >= 95 and ground.hunt and ground.sell and ground.note
        assert set(ground.who) <= {"近戰", "弓箭", "魔法"} and ground.purpose in ("打寶", "練功", "卡片")


def told(place: str) -> str:
    ground = SHIPPED.known[place]
    return "".join(str(p) for p in maps.warnings([maps.Choice(ground, ground.low, ground.high, SourceRef("x", 1))]))


def test_every_room_that_only_a_wing_leads_to_has_points_of_its_own() -> None:
    """Both floors of the wreck off Izlude are cut into rooms, and our server has no portal between them. With points
    in the first room alone a flight into another one ended at a wall, and the next wing was used at once."""
    rooms = {
        "treasure_n1": [(58, 22, 79, 77), (150, 38, 177, 91), (142, 114, 167, 165), (38, 140, 99, 183)],
        "treasure_n2": [(80, 22, 123, 103), (138, 28, 173, 101), (30, 30, 65, 101), (88, 118, 115, 167)],
    }
    for name, boxes in rooms.items():
        points = SHIPPED.known[name].waypoints
        for left, low, right, high in boxes:
            assert any(left <= x <= right and low <= y <= high for x, y in points), (name, left, low)
        assert not told(name), name  # from one room to the next it flies by itself
    assert "隔成好幾塊" in told("prt_maze01")
    # Through the others one walks from part to part, and what lies behind a portal is not for the round.
    assert len(SHIPPED.known["treasure01"].waypoints) == 2


def test_a_gun_for_little_money_is_known_wherever_we_live() -> None:
    """Seen live: with 300,000 Zeny and no gun a gunslinger bought none. The one at home costs 1,200,000."""
    towns = Towns.read(PRESETS)
    weapons = {item: (gear.kind, max(gear.power, gear.magic)) for item, gear in GEAR.items() if gear.kind}
    for town in towns.known.values():
        afar = towns.sold_in(towns.armouries_but(town, weapons))
        shops = [*town.shops.values(), *(sold for places in afar.values() for sold in places.values())]
        cheap = {
            weapons[item][0] for sold in shops for item, price in sold.items() if item in weapons and price <= 20_000
        }
        assert {"Revolver", "Rifle", "Shotgun"} <= cheap, town.map


def test_a_merchant_whom_the_server_moves_is_looked_for_where_he_stands_then() -> None:
    """Seen live: rathena npc/re/merchants/Dealer_Update.txt moves the one with the cheap guns when the server starts.
    At his old place a gunslinger spoke to the merchant of arrows beside it, twice, and went hunting without a gun."""
    shops = Towns.read(PRESETS).known["izlude"].shops
    assert "izlude_in 72 102" not in shops
    assert shops["izlude_in 72 110"][13102] == 20_000


FARMING = ("單地圖打寶", "存錢", "收集材料", "採藥草")


@pytest.mark.parametrize("name", ["單地圖練功", *FARMING])
def test_the_examples_in_the_templates_load(tmp_path: Path, name: str) -> None:
    text = (PRESETS / "profiles" / f"{name}.yaml").read_text(encoding="utf-8")
    body = text.partition("\nmode:")[2]
    plan = "mode:" + body.replace('name: ""', "name: 小艾")
    assert stages(load(tmp_path, plan.replace("\n", "\n    ")))[-1][1] == maps.TOP
    for line in text.splitlines():
        if "route: [" in line:
            chain = line[line.index("route: ") :]
            assert len(stages(load(tmp_path, chain))) == chain.count(",") + 1


@pytest.mark.parametrize("name", FARMING)
def test_a_plan_for_hours_of_farming_goes_nowhere_else(tmp_path: Path, name: str) -> None:
    text = (PRESETS / "profiles" / f"{name}.yaml").read_text(encoding="utf-8")
    plan = "mode:" + text.partition("\nmode:")[2].replace('name: ""', "name: 小艾")
    config = load(tmp_path, plan.replace("\n", "\n    ")).settings.config
    assert not config.exp_quests.enabled and not config.job_change and not config.quest_goals
    # From the first level on, one map after the other without a gap.
    found = stages(load(tmp_path, plan.replace("\n", "\n    ")))
    assert found[0][0] == 1 and all(before[1] + 1 >= after[0] for before, after in pairwise(found))
    if name in ("收集材料", "採藥草"):
        # Seen live: an alchemist without the list's gear went to the courses of the Eden Group first, to hunt orcs.
        at_work = load(tmp_path, plan.replace("\n", "\n    "), f"{BOW}{plan_name.WITH}{found[-1][2]}")
        assert not at_work.eden_quests and not at_work.gear_goals.pieces
    if name == "存錢":
        assert config.goal.zeny == 1_000_000
    if name == "收集材料":
        rows = [line[1:].split("  ") for line in text.splitlines() if line.startswith("#   ") and "{ " in line]
        examples = [[cell.strip() for cell in row if cell.strip()] for row in rows]
        assert len(examples) == 5
        for _, route, stock, _ in examples:
            one = load(tmp_path, f"\n    route: {route}\n    goal: {{ stock: {stock} }}\n")
            [(_, amount)] = one.settings.config.goal.stock.items()
            assert amount > 0 and {stage[2] for stage in stages(one)} == {route}
    if name == "採藥草":
        assert {stage[2] for stage in found} == {"treasure_n2"}
        profile = load(tmp_path, plan.replace("\n", "\n    "), f"{BOW}{plan_name.WITH}treasure_n2")
        # What is there is weak, but nobody came for it. Only a wing leads from room to room.
        assert profile.settings.monsters.default_policy == "retaliate"
        assert profile.settings.config.teleport_search.use_wings and profile.settings.config.goal.stock


def test_the_list_for_the_player_has_every_script() -> None:
    text = home.route_list(routes.read(PRESETS), builds.read(PRESETS), SHIPPED.scripts)
    assert all(f"【{ground.title}】　寫法：route: {ground.map}\n" in text for ground in SHIPPED.scripts)


def test_without_the_table_all_is_as_before(tmp_path: Path) -> None:
    folder = tmp_path / "presets"
    shutil.copytree(PRESETS, folder)
    (folder / maps.NAME).unlink()
    file = tmp_path / "設定.yaml"
    file.write_text("plans:\n  甲: { lock_map: { map: mjolnir_04 } }\n", encoding="utf-8")
    config = FileProfileLoader(folder, None, JsonCatalog.demo(), None, file).load("甲").settings.config
    assert config.lock_map.map == "mjolnir_04" and not config.lock_map.waypoints
    assert json.loads((PRESETS / maps.NAME).read_text(encoding="utf-8"))["maps"]


@pytest.mark.parametrize(("job", "end"), [(HUNTER, routes.EARNING), (KNIGHT, routes.EARNING), (KNIGHT, routes.EASY)])
def test_there_is_a_place_to_earn_money_besides_the_named_map(tmp_path: Path, job: int, end: str) -> None:
    """Seen live: with one map only a wizard died there four times in twenty minutes and went back each time."""
    first = load(tmp_path, "route: yuno_fild07")
    assert first.training is not None and first.training.named
    stage = next(stage for stage in first.training.of_job(job) if stage.name.endswith(end))
    there = load(tmp_path, "route: yuno_fild07", stage.name)
    assert there.settings.config.lock_map.map == stage.map != "yuno_fild07"
    assert there.training is not None and there.training.named and there.training.current == stage.name
    assert routes.Training.from_data(there.training.to_data()) == there.training
