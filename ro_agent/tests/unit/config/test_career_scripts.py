"""The scripts of the twenty careers: each is there, loads, and leaves no level without a map, a script and supplies."""

from __future__ import annotations

import re
from itertools import pairwise
from pathlib import Path

import pytest

from ro_agent.config import builds, careers, maps, routes
from ro_agent.config import ladder as ladders
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.ladder import BEGINNING, TOP, ladder
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.profile import ConfigError
from ro_agent.config.routes import FOR_EXP, FOR_MONEY, Training
from ro_agent.config.towns import Towns
from ro_agent.config.validate import validate_profile
from ro_agent.rules import grounds, job_tree

PRESETS = Path(__file__).parents[3] / "presets"
CAREERS = careers.read(PRESETS)
BUILDS, ROUTES, GROUNDS = builds.read(PRESETS), routes.read(PRESETS), maps.read(PRESETS)
LADDERS = ladders.read(PRESETS)
TWENTY = (
    *("盧恩龍爵", "帝國聖衛軍", "禁咒魔導士", "元素支配者", "風鷹狩獵者", "天籟頌者", "樂之舞靈", "樞機主教"),
    *("聖裁者", "機甲神匠", "生命締造者", "十字影武", "深淵追跡者", "天帝", "契靈士", "流浪忍者", "疾風忍者"),
    *("夜行使", "終極初學者", "魂靈師"),
)
EVERY = pytest.mark.parametrize("career", CAREERS, ids=lambda career: career.name)


@pytest.fixture
def loader() -> FileProfileLoader:
    return FileProfileLoader(PRESETS, None, JsonCatalog.demo())


def training(found: Training | None) -> Training:
    assert found is not None
    return found


def jobs_of(career: careers.Career) -> list[job_tree.Job]:
    jobs = [job for name in career.way if (job := job_tree.find(name)) is not None and job.ids]
    assert jobs[-1].name == career.name
    return jobs


def test_there_is_one_for_each_of_the_twenty() -> None:
    assert {career.name for career in CAREERS} == set(TWENTY) and len(TWENTY) == 20
    assert {job.name for job in job_tree.JOBS if job.tier == job_tree.FOURTH} == set(TWENTY)


@EVERY
def test_the_way_has_every_job(career: careers.Career, loader: FileProfileLoader) -> None:
    config = loader.load(career.name).settings.config
    assert [change.to for change in config.job_change] == list(job_tree.way(career.name))
    assert config.route == "自動" and config.build in {style.name for style in styles(jobs_of(career)[-1])}
    # The one map: for experience the jobs are done too, for money nothing leads away from it.
    exp, money = (loader.load(plan).settings.config for plan in career.plans[1:])
    assert (exp.route, exp.job_change[-1].to) == ("單地圖練功", career.name)
    assert (money.route, money.job_change) == ("單地圖打寶", []) and not money.exp_quests.enabled


@EVERY
def test_each_of_its_plans_can_be_checked_by_its_name(career: careers.Career, loader: FileProfileLoader) -> None:
    """With every step that the character may come to, as --validate does it."""
    whole, exp, money = career.plans
    for plan in (whole, exp):
        report = validate_profile(loader, plan, stages=True)
        assert report.ok, [str(problem) for problem in report.problems]
    # Without a change of the job that would be every step of all the jobs there are: only its own.
    plan = training(loader.load(money).training)
    for stage in {stage.name for job in jobs_of(career) for stage in plan.of_job(min(job.ids))}:
        assert loader.load(plan.profile_of(stage)).settings.config.lock_map.map


def styles(job: job_tree.Job) -> tuple[builds.Style, ...]:
    return next(known.styles for known in BUILDS if job.every & set(known.ids))


@EVERY
def test_no_level_is_without_a_map_a_script_and_supplies(career: careers.Career, tmp_path: Path) -> None:
    """For every way to fight that the last job has, each of the jobs before it at every level from 1 to 275."""
    towns = Towns.read(PRESETS)
    for style in styles(jobs_of(career)[-1]):
        picked = builds.pick(BUILDS, style.name, jobs_of(career)[-1].every)[0]
        ways = routes.pick(ROUTES, builds.AUTO[0], picked)
        for job in jobs_of(career):
            number = min(job.high or job.ids)
            way, build = ways[number][0], picked[number]
            assert build.stats and build.skills, (style.name, job.name)
            assert (PRESETS / way.script).is_file(), way.name
            plan = routes.training("甲", None, {number: ways[number]}, ROUTES)
            by_level = [stage for stage in plan.of_job(number) if stage.low]
            # A gap or two maps for one level would show here. Nobody stays a high novice until Base 99.
            for level in range(1, 99 if job.tier == job_tree.REBORN else TOP):
                assert len([s for s in by_level if s.low <= level < s.high]) == 1, (style.name, job.name, level)
            for step in way.steps:
                where = (way.name, step.low)
                assert step.map in GROUNDS.known and step.hunt and step.waypoints, where
                sold = {item for goods in towns.known[step.home].shops.values() for item in goods}
                # Potions and arrows, all of them from the shops of the town that one goes back to.
                assert step.potions and {item for item, *_ in (*step.potions, *step.ammo)} <= sold, where
            shoots = [bool(step.ammo) for step in way.steps]
            # A cannon comes with the second job or later; who shoots goes on shooting.
            assert shoots == sorted(shoots), way.name


@EVERY
def test_what_is_written_in_it_is_what_it_goes_by(career: careers.Career, loader: FileProfileLoader) -> None:
    text = career.file.read_text(encoding="utf-8")
    assert " → ".join(career.way) in text and all(style.name in text for style in styles(jobs_of(career)[-1]))
    last = min(jobs_of(career)[-1].ids)
    for plan in career.plans:
        written = careers.body(career, plan)
        for stage in training(loader.load(plan).training).of_job(last):
            # Before Base 200 the last job is not to be had, so its own steps up to there need not be told.
            if stage.high > 200:
                row = rf"^ +- {{ levels: \[{stage.low}, {stage.high}\], map: {stage.map},"
                assert re.search(row, written, re.MULTILINE), (plan, stage)
    # The player's lines are marked, and nothing goes over the edge of the editor.
    assert text.count('name: ""                      # ←') == 3
    assert max(map(len, text.splitlines())) <= 120


@pytest.mark.parametrize("aim", [FOR_EXP, FOR_MONEY])
def test_one_map_is_there_for_every_job_and_style(aim: str, loader: FileProfileLoader) -> None:
    for way in ROUTES:
        if way.mode != "solo" or way.key.startswith(tuple(routes.APART.values())):
            continue
        rungs = ladder(way, aim, LADDERS)
        # Not what is made up for a route that the table has not been made for.
        assert (way.key, aim) in LADDERS, way.name
        assert (rungs[0].low, rungs[-1].high) == (1, TOP) and all(a.high == b.low for a, b in pairwise(rungs))
        assert all(rung.map in GROUNDS.known for rung in rungs), way.name


@pytest.mark.parametrize(
    ("key", "at_80", "at_110"),
    [
        ("knight_twohand", "pay_dun00", "cmd_fild04"),
        ("bow", "cmd_fild04", "cmd_fild04"),
        ("mage_fire", "pay_dun00", "cmd_fild04"),
        ("smith_mech", "pay_dun00", "cmd_fild04"),
    ],
)
def test_the_otters_are_for_who_has_been_seen_to_earn_there(key: str, at_80: str, at_110: str) -> None:
    """results/farm-plans.md: Base 82 without refining, who strikes loses 23,000 to 31,000 Zeny an hour there."""
    rungs = ladder(next(way for way in ROUTES if way.key == key), FOR_MONEY, LADDERS)
    assert [next(r.map for r in rungs if r.low <= level < r.high) for level in (80, 110)] == [at_80, at_110]


def test_every_caster_that_is_named_has_a_route() -> None:
    assert ladders._CASTERS <= {way.key for way in ROUTES}


def test_a_route_that_the_table_does_not_know_goes_by_its_own_maps() -> None:
    bow = next(way for way in ROUTES if way.key == "bow")
    assert ladder(bow, FOR_EXP, {}) == ladders.usual(bow, FOR_EXP)
    assert {rung.map for rung in ladders.usual(bow, FOR_EXP)} <= {"prt_fild08", *(step.map for step in bow.steps)}


@pytest.mark.parametrize("aim", [FOR_EXP, FOR_MONEY])
def test_nobody_is_sent_where_the_normal_character_dies_all_the_time(aim: str) -> None:
    """Seen in the table before: a high novice 60 on the beach of the otters, ten deaths an hour, and an archer sent on
    at 62, where the old route began, with the HP for it only at 70. Below 30 the first level is not asked: those are
    the maps of the job's own route, and nobody has reckoned what a beginner wears."""
    book = grounds.book()
    for (key, wanted), rungs in LADDERS.items():
        way = next(way for way in ROUTES if way.key == key)
        for rung in rungs:
            middle = max(way.steps[0].low, (rung.low + rung.high) // 2)
            for level in (rung.low, middle) if rung.low >= 30 else (middle,):
                who = grounds.normal(key, level)
                if wanted != aim or who is None or level >= rung.high:
                    continue
                died = grounds.danger(rung.map, who)
                assert died <= 1.5 * grounds.DEADLY, (key, level, rung.map, died)
                wish = grounds.EXP if aim == FOR_EXP else grounds.MONEY
                hour = grounds.reckon(book, book.grounds[rung.map], who, wish)
                assert hour is not None, (key, level, rung.map)
                # Nobody is on the field of the beginners for its income.
                assert aim == FOR_EXP or hour.net_h > 0 or rung.map == BEGINNING.map, (key, level, rung.map)


def test_a_plan_that_is_not_there_is_told_with_those_that_are(loader: FileProfileLoader) -> None:
    with pytest.raises(ConfigError) as caught:
        loader.load("盧恩騎士")
    assert "盧恩龍爵" in str(caught.value.problems[0])


def test_who_only_watches_the_list_is_not_offered_sixty_plans(loader: FileProfileLoader) -> None:
    assert not {plan for career in CAREERS for plan in career.plans} & set(loader.names())
