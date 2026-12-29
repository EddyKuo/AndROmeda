"""presets/routes.json and the setting ``route`` that reads it."""

from __future__ import annotations

import json
import shutil
from pathlib import Path
from typing import Any

import pytest

from ro_agent.config import builds, plan_name, routes
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.profile import ConfigError, LoadedProfile
from ro_agent.config.towns import Towns

PRESETS = Path(__file__).parents[3] / "presets"
SHIPPED = routes.read(PRESETS)

STEP: dict[str, Any] = {
    "home": "payon",
    "avoid": [],
    "bosses": [],
    "ammo": [[1750, "箭矢", 1]],
    "potions": [[501, "紅色藥水", 10], [504, "白色藥水", 1200]],
    "waypoints": [[30, 40], [70, 40]],
    "note": "",
}
FIRST = STEP | {"levels": [1, 20], "map": "pay_fild01", "map_name": "斐揚森林", "hunt": [[1010, "樹精"]]}
SECOND = STEP | {"levels": [20, 276], "map": "pay_fild08", "map_name": "斐揚森林", "hunt": [[1014, "孢子"]], "ammo": []}
SECOND |= {"avoid": [[1010, "樹精"]], "bosses": [1059]}
OLD = {
    "key": "bow",
    "name": "弓箭單人",
    "mode": "solo",
    "jobs": [3, 11],
    "styles": [],
    "script": "jobs/bow_ranged.yaml",
}
FALCON = OLD | {
    "key": "falcon",
    "name": "獵鷹單人",
    "jobs": [11],
    "styles": ["獵鷹"],
    "steps": [SECOND | {"levels": [1, 276]}],
}


@pytest.fixture
def presets(tmp_path: Path) -> Path:
    folder = tmp_path / "presets"
    shutil.copytree(PRESETS, folder)
    rows = [OLD | {"steps": [FIRST, SECOND]}, FALCON]
    (folder / routes.NAME).write_text(json.dumps({"routes": rows}, ensure_ascii=False), encoding="utf-8")
    return folder


def load(presets: Path, plan: str, stage: str = "", top: str = "") -> LoadedProfile:
    file = presets.parent / "設定.yaml"
    file.write_text(f"{top}plans:\n  全自動: {{ {plan} }}\n", encoding="utf-8")
    loader = FileProfileLoader(presets, None, JsonCatalog.demo(), None, file)
    return loader.load("全自動" + (plan_name.MARK + stage if stage else ""))


def test_a_step_brings_its_map_monsters_and_supplies(presets: Path) -> None:
    profile = load(presets, "route: 自動", "弓箭單人1")
    config, items = profile.settings.config, profile.settings.items
    assert profile.name == "全自動＠弓箭單人1" and profile.training is not None
    assert profile.training.current == "弓箭單人1" and profile.training.plan == "全自動"
    assert config.lock_map.map == "pay_fild01" and config.lock_map.center is None
    assert config.lock_map.waypoints == [[30, 40], [70, 40]]
    assert config.attack_skills and config.server_features.tw_warper and config.mode == "active"
    assert config.teleport_search.enabled and config.teleport_search.use_wings
    assert config.town_service.save_map == "payon" and config.town_service.shop_npc
    assert profile.settings.monsters.default_policy == "retaliate"
    assert profile.settings.monsters.rules[1010].policy == "attack"
    assert 1750 in {profile.names.id("item", ref) for ref, s in items.supplies.items() if s.buy_to}
    # Which potions is decided in town: every kind is drunk, and the shop that has the strong ones is known.
    assert items.potions.enabled and not {501, 504} & {profile.names.id("item", ref) for ref in items.supplies}
    assert {501, 504, 11623} <= {profile.names.id("item", rule.item) for rule in config.recovery_items}
    assert any(501 in goods for goods in config.town_service.goods.values())
    # The two that no shop has and we may make are shot first.
    assert config.combat.auto_ammo == [1765, 1753, 1750]
    assert LoadedProfile.from_snapshot(profile.to_snapshot()).training == profile.training


def test_the_next_step_leaves_nothing_of_the_one_before(presets: Path) -> None:
    profile = load(presets, "route: 自動", "弓箭單人2")
    assert profile.settings.config.lock_map.map == "pay_fild08" and profile.settings.config.combat.auto_ammo == []
    # The presets have the boss under its name.
    rules = {profile.names.id("monster", ref): rule for ref, rule in profile.settings.monsters.rules.items()}
    assert (rules[1010].policy, rules[1010].teleport) == ("retaliate", "on_hit") and rules[1059].teleport == "on_sight"


def test_what_the_player_writes_goes_before_the_route(presets: Path) -> None:
    own = "route: 自動, home: 普隆德拉, lock_map: { max_hostiles: 7 }, includes: [jobs/novice_basic.yaml]"
    profile = load(presets, own, "弓箭單人1", "items: { each: { 紅色藥水: { buy_to: 7 } } }\n")
    config = profile.settings.config
    assert config.lock_map.map == "pay_fild01" and config.lock_map.max_hostiles == 7
    assert config.town_service.save_map == "prontera" and config.includes == ["jobs/novice_basic.yaml"]
    supply = next(s for ref, s in profile.settings.items.supplies.items() if profile.names.id("item", ref) == 501)
    assert supply.buy_to == 7 and not profile.settings.items.potions.enabled


@pytest.mark.parametrize("stage", ["弓箭單人1", "弓箭單人2"])
def test_so_many_arrows_may_be_asked_for_without_saying_how_many_to_keep(presets: Path, stage: str) -> None:
    """The route has its own lines for them, with less to keep than is bought here, or none."""
    each = "items: { each: { 箭矢: { min: 200, buy_to: 1500 }, '蒼蠅翅膀 #601': { min: 40, buy_to: 60 } } }"
    items = load(presets, f"route: 自動, {each}", stage).settings.items
    assert {(s.min, s.keep, s.buy_to) for s in items.supplies.values()} >= {(200, 1500, 1500), (40, 60, 60)}


def test_style_and_name_choose_the_route(presets: Path) -> None:
    def of(plan: str) -> dict[int, str]:
        training = load(presets, plan).training
        assert training is not None and training.current is None
        return dict(training.by_job)

    assert of("route: 自動") == {3: "bow", 11: "bow"}
    assert of("route: 自動, build: 獵鷹") == {3: "bow", 11: "falcon"}
    assert of("route: 獵鷹單人") == {3: "bow", 11: "falcon"}


@pytest.mark.parametrize(
    ("plan", "stage", "said"),
    [
        ("route: 打醬油", "", "沒有「打醬油」這條練功路線"),
        ("route: 自動, lock_map: { map: prt_fild08 }", "", "兩個留一個"),
        ("route: 自動", "弓箭單人9", "沒有「弓箭單人9」這一段"),
        ("mode: active", "弓箭單人1", "沒有寫 route"),
    ],
)
def test_what_cannot_be_is_told(presets: Path, plan: str, stage: str, said: str) -> None:
    with pytest.raises(ConfigError, match=said):
        load(presets, plan, stage)


def test_a_change_between_two_loads_is_seen(presets: Path) -> None:
    """What every step of a plan needs is kept from one load to the next."""
    file = presets.parent / "設定.yaml"
    loader = FileProfileLoader(presets, None, JsonCatalog.demo(), None, file)

    def of_the_hunter(plan: str) -> str:
        file.write_text(f"plans:\n  全自動: {{ {plan} }}\n", encoding="utf-8")
        training = loader.load("全自動").training
        assert training is not None
        return training.by_job[11]

    ways = [of_the_hunter(f"route: 自動, build: {build}") for build in ("獵鷹", "箭雨", "獵鷹")]
    assert ways == ["falcon", "bow", "falcon"]
    assert of_the_hunter("route: 弓箭單人, build: 獵鷹") == "bow"


def test_new_prices_of_a_town_are_seen(presets: Path) -> None:
    file = presets / "towns.json"
    rows = json.loads(file.read_text(encoding="utf-8"))
    old, place = Towns.read(presets), next(iter(rows["payon"]["shops"]))
    assert Towns.read(presets) is old
    item = next(iter(rows["payon"]["shops"][place]))
    rows["payon"]["shops"][place][item] += 1
    file.write_text(json.dumps(rows, ensure_ascii=False), encoding="utf-8")
    assert Towns.read(presets).known["payon"].shops[place][int(item)] == old.known["payon"].shops[place][int(item)] + 1


def test_no_route_without_the_setting(presets: Path) -> None:
    profile = load(presets, "mode: active")
    assert profile.training is None and "training" not in profile.to_snapshot()


# --- what is shipped ---------------------------------------------------------------------------------


def test_every_job_has_a_way_to_the_last_level() -> None:
    every = {job: styles for job in builds.read(PRESETS) for styles in [job.styles] for job in job.ids}
    towns = Towns.read(PRESETS)
    picked = builds.pick(builds.read(PRESETS), "自動")[0]
    solo = routes.pick(SHIPPED, "自動", picked)
    assert every.keys() <= solo.keys()
    for route in SHIPPED:
        # Nobody stays a novice for ever.
        if not route.key.startswith(tuple(routes.APART.values())):
            assert route.steps[-1].high == (99 if route.key == "novice" else 276)
        assert all(step.waypoints and step.hunt for step in route.steps)
        assert (PRESETS / route.script).is_file() if route.mode != routes.BOSS else not route.script
        for step in route.steps:
            assert step.home in towns.known


def test_the_ball_for_the_cannon_is_the_one_that_hurts_there() -> None:
    cannon = next(route for route in SHIPPED if route.key == "alchemist_cannon")
    shot = {step.map: step.ammo[0][0] for step in cannon.steps if step.ammo and step.low >= 99}
    # Moles are of earth, in the frozen cave all is of water. Among undead, ghosts and beasts the heavy one does best.
    assert (shot["ein_fild06"], shot["ice_d03_i"], shot["pay_d03_i"]) == (18008, 18006, 18004)


def test_who_is_too_low_for_the_squirrels_goes_elsewhere() -> None:
    """The squirrels (level 38) are most of gef_fild09. Before level 23 the server gives next to nothing for them."""
    early = [route.key for route in SHIPPED for step in route.steps if step.map == "gef_fild09" and step.low < 23]
    assert not early


@pytest.mark.parametrize("key", ["katar", "burst", "dual", "breaker", "rogue_dagger", "rogue_bow", "rogue_magic"])
def test_a_thief_stays_where_its_hp_is_enough(key: str) -> None:
    """1,500 HP at Lv 64, and it cannot dodge what hits with 320: on yuno_fild08 four blows killed one (2026-12-29).
    Later ve_fild03, thor_v02 and ice_d03_i cost it 0.5 to 2 lives an hour and more potions than the loot pays for."""
    route = next(route for route in SHIPPED if route.key == key)
    first: dict[str, int] = {}
    for step in route.steps:
        first.setdefault(step.map, step.low)
    assert first.get("yuno_fild08", 99) >= 88 and first.get("ve_fild03", 199) >= 120
    assert not {"thor_v02", "ice_d03_i", "cmd_fild04"} & first.keys()
    # Job 50 has to be reached before the second job: the ants give four times the job experience of pay_dun00.
    ants = next(step for step in route.steps if step.map == "anthell01")
    assert ants.low <= 38 and ants.high >= 50


@pytest.mark.parametrize("route", SHIPPED, ids=lambda route: route.key)
def test_every_step_loads(tmp_path: Path, route: routes.Route) -> None:
    file = tmp_path / "設定.yaml"
    file.write_text(f"plans:\n  甲: {{ route: {route.name} }}\n", encoding="utf-8")
    loader = FileProfileLoader(PRESETS, None, JsonCatalog.demo(), None, file)
    way = f"弓箭單人練功{plan_name.WITH}" if route.mode == routes.BOSS else ""
    for at, step in enumerate(route.steps):
        profile = loader.load(f"甲{plan_name.MARK}{way}{route.stage(at)}")
        fight = profile.settings.config.encounter
        assert bool(step.encounter) == (route.mode == routes.BOSS) == (fight is not None)
        assert profile.settings.config.lock_map.map == step.map
        assert not [w for w in profile.warnings if not str(w.message).startswith("待查")], route.stage(at)


def test_the_route_brings_what_the_new_job_needs(presets: Path) -> None:
    own = "route: 自動, job_change: [{ to: 弓箭手 }]"
    told = [str(w) for w in load(presets, own, "弓箭單人2").warnings]
    assert any("轉了不能復原" in text for text in told) and not any("then" in text for text in told)


def test_a_step_that_is_gone_is_told_from_a_mistake_in_the_settings(presets: Path) -> None:
    """A reload goes by it: the plan alone is taken only when the step is no more."""
    route = "弓箭單人"
    for plan, stage, gone in (
        (f"route: {route}", "沒有這一段", True),
        ("lock_map: { map: pay_fild01, waypoints: [[30, 40]] }", f"{route}1", True),
        (f"route: {route}", f"{route}1＋轉職騎士1：沒有這個1", True),
        (f"route: {route}, items: {{ each: {{ 箭矢: {{ min: 150, keep: 100 }} }} }}", f"{route}1", False),
    ):
        with pytest.raises(ConfigError) as refused:
            load(presets, plan, stage)
        assert refused.value.step_is_gone is gone, refused.value
