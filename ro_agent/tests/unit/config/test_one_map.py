"""One map, for experience or for money, as ``route``: what the player may write, and what the loader makes of it."""

from __future__ import annotations

from itertools import pairwise
from pathlib import Path

import pytest

from ro_agent.config import maps, one_map, routes
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.plan_name import MARK, WITH
from ro_agent.config.profile import ConfigError, LoadedProfile
from ro_agent.config.routes import FOR_EXP, FOR_MONEY, Training

PRESETS = Path(__file__).parents[3] / "presets"
GROUNDS, ROUTES = maps.read(PRESETS), routes.read(PRESETS)
HUNTER, KNIGHT, WIZARD = 11, 7, 9
BOW = "弓箭單人練功"


def load(root: Path, plan: str, stage: str = "") -> LoadedProfile:
    file = root / "設定.yaml"
    file.write_text(f"plans:\n  甲:\n    {plan}\n", encoding="utf-8")
    return FileProfileLoader(PRESETS, None, JsonCatalog.demo(), None, file).load("甲" + (MARK + stage if stage else ""))


def wrong(root: Path, plan: str) -> str:
    with pytest.raises(ConfigError) as caught:
        load(root, plan)
    return "\n".join(str(problem) for problem in caught.value.problems)


def training(profile: LoadedProfile) -> Training:
    assert profile.training is not None
    return profile.training


@pytest.mark.parametrize("word", ["單地圖練功", "單地圖打寶", "單地圖 打寶"])
def test_it_finds_a_map_for_every_job_at_every_level(tmp_path: Path, word: str) -> None:
    found = training(load(tmp_path, f"route: {word}"))
    assert found.aim == word[-2:] and not found.named and not found.stays
    assert found.by_job.keys() == training(load(tmp_path, "route: 自動")).by_job.keys()
    for job in found.by_job:
        rungs = [stage for stage in found.of_job(job) if stage.low]
        assert (rungs[0].low, rungs[-1].high) == (1, maps.TOP), job
        assert all(one.high == other.low and one.map != other.map for one, other in pairwise(rungs)), job
        assert all(stage.map in GROUNDS.known for stage in rungs)


def test_each_job_fights_there_as_on_its_own_route(tmp_path: Path) -> None:
    found = training(load(tmp_path, "route: 單地圖打寶"))
    names = {job: found.of_job(job)[0].name for job in (HUNTER, KNIGHT, WIZARD)}
    assert len({name.split(WITH)[0] for name in names.values()}) == 3
    for job, name in names.items():
        profile = load(tmp_path, "route: 單地圖打寶", name)
        place = found.of_job(job)[0].map
        assert profile.settings.config.lock_map.map == place and profile.settings.config.includes
        assert profile.settings.config.town_service.shop_npc and profile.settings.config.server_features.tw_warper


def test_for_money_it_sells_what_is_worth_nothing_to_us_and_runs_no_errands(tmp_path: Path) -> None:
    stage = f"{BOW}{WITH}pay_dun00"
    settings = load(tmp_path, "route: 單地圖打寶", stage).settings
    assert settings.items.sell_others and settings.items.groups["精煉材料"] == "store"
    assert not settings.config.exp_quests.enabled and not settings.config.eden_quests.enabled
    assert not settings.config.teleport_search.use_wings, "a wing costs more than what is found with it"
    assert settings.items.gear.enabled and not settings.items.sell_others_below_zeny, "gear is bought from the money"
    assert not load(tmp_path, "route: 單地圖打寶", stage).eden_quests, "50,000 Zeny for the banquet at the palace"
    mine = load(tmp_path, 'route: 單地圖打寶\n    items: { each: { "@others": store } }', stage)
    assert not mine.settings.items.sell_others, "the last word is the player's"


def test_for_experience_the_loot_is_as_always(tmp_path: Path) -> None:
    profile = load(tmp_path, "route: 單地圖練功", f"{BOW}{WITH}pay_dun00")
    assert not profile.settings.items.sell_others and profile.settings.config.teleport_search.use_wings
    assert not profile.exp_quests.known and not profile.settings.config.eden_quests.enabled
    assert not profile.eden_quests and load(tmp_path, "route: 自動").eden_quests
    asked = load(tmp_path, "route: 單地圖練功\n    eden_quests: true", f"{BOW}{WITH}pay_dun00")
    assert asked.eden_quests, "the last word is the player's"


def test_whoever_has_locked_the_map_gets_no_course_either(tmp_path: Path) -> None:
    lock = "lock_map: { map: moc_fild12 }"
    assert not load(tmp_path, lock).eden_quests and load(tmp_path, f"{lock}\n    eden_quests: true").eden_quests


def test_a_map_of_the_route_is_hunted_as_there(tmp_path: Path) -> None:
    way = next(route for route in ROUTES if route.name == BOW)
    step = way.steps[2]
    known = one_map.step_of(GROUNDS, ROUTES, f"{BOW}{WITH}{step.map}", FOR_EXP, None)
    assert known is not None and known == (way, step)
    other = one_map.step_of(GROUNDS, ROUTES, f"{BOW}{WITH}{step.map}", FOR_MONEY, None)
    assert other is not None and other[1].on_foot and other[1].map == step.map


@pytest.mark.parametrize("aim", [FOR_EXP, FOR_MONEY])
def test_the_map_of_the_player_is_for_every_level(tmp_path: Path, aim: str) -> None:
    plan = f"route: {{ map: pay_dun00, aim: {aim} }}"
    found = training(load(tmp_path, plan))
    assert found.stays and found.aim == aim
    for job in (HUNTER, KNIGHT, WIZARD):
        assert [(s.low, s.high, s.map) for s in found.of_job(job) if s.low] == [(1, maps.TOP, "pay_dun00")]
    profile = load(tmp_path, plan, found.of_job(HUNTER)[0].name)
    assert profile.settings.config.lock_map.map == "pay_dun00"
    assert profile.settings.items.sell_others == (aim == FOR_MONEY)


def test_without_an_aim_it_is_for_experience(tmp_path: Path) -> None:
    assert training(load(tmp_path, "route: { map: 斐揚青蛇 }")).aim == FOR_EXP
    # As it was before there was an aim: such a map is left when it goes badly.
    assert not training(load(tmp_path, "route: pay_fild02")).stays


@pytest.mark.parametrize(
    ("route", "said"),
    [
        ("{ map: pay_dun00, aim: 賺錢 }", "練功"),
        ("{ map: no_such_map, aim: 打寶 }", "沒有這張地圖的資料"),
        ("{ aim: 打寶 }", "map"),
        ("{ map: pay_dun00, levels: [20, 40] }", "levels"),
        ("單地圖打王", "單地圖打寶"),
    ],
)
def test_what_cannot_be_is_told_where_it_stands(tmp_path: Path, route: str, said: str) -> None:
    told = wrong(tmp_path, f"route: {route}")
    assert said in told and "第 3 行" in told, told


def test_the_aim_goes_with_the_settings_to_the_next_run(tmp_path: Path) -> None:
    found = training(load(tmp_path, "route: { map: pay_dun00, aim: 打寶 }"))
    assert Training.from_data(found.to_data()) == found


def test_a_party_leader_may_go_by_it_too(tmp_path: Path) -> None:
    found = training(load(tmp_path, "route: 單地圖練功\n    party: { name: 小隊, leader: 劍客, members: [小弓] }"))
    assert found.of_job(HUNTER, leads=True) == found.of_job(HUNTER)
