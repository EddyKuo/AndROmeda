"""``styles`` of a plan: the scripts of the careers have what the program would choose, and only what the player changes
there goes otherwise (265 §5.36)."""

from __future__ import annotations

import re
from pathlib import Path

import pytest

from ro_agent import app
from ro_agent.config import careers, ladder, routes
from ro_agent.config import loader as loading
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.profile import ConfigError, LoadedProfile

PRESETS = Path(__file__).parents[3] / "presets"
CAREERS = careers.read(PRESETS)
WINDHAWK = 4257
HUNTER, ARCHER, RANGER = 11, 3, 4062
PLAN = """
mode: active
job_change: 風鷹狩獵者
build: 弓箭
"""


def without_styles(text: str) -> str:
    found, inside = [], False
    for row in text.splitlines():
        if row and not row.startswith((" ", "#")):
            inside = row.startswith("styles:")
        if not inside:
            found.append(row)
    return "\n".join(found) + "\n"


def load(tmp_path: Path, text: str, stage: str = "") -> loading._Load:
    book = tmp_path / "設定.yaml"
    rows = "\n".join(f"    {row}" if row else row for row in text.strip("\n").splitlines())
    book.write_text(f"plans:\n  甲:\n{rows}\n", encoding="utf-8")
    one = loading._Load(FileProfileLoader(PRESETS, None, JsonCatalog.demo(), book_file=book), f"甲{stage}")
    one.profile = one.run()  # type: ignore[attr-defined]
    return one


def profile(tmp_path: Path, text: str, stage: str = "") -> LoadedProfile:
    found = load(tmp_path, text, stage).profile  # type: ignore[attr-defined]
    assert isinstance(found, LoadedProfile)
    return found


def told(found: LoadedProfile) -> list[str]:
    return [problem.message for problem in found.warnings if "待查" not in problem.message]


def stages(found: LoadedProfile, job: int) -> list[tuple[int, int, str]]:
    assert found.training is not None
    return [(stage.low, stage.high, stage.map) for stage in found.training.of_job(job) if stage.low]


def step_at(tmp_path: Path, text: str, level: int, job: int = WINDHAWK) -> LoadedProfile:
    plan = profile(tmp_path, text).training
    assert plan is not None
    name = next(stage.name for stage in plan.of_job(job) if stage.low <= level < stage.high)
    return profile(tmp_path, text, f"＠{name}")


@pytest.mark.parametrize("career", CAREERS, ids=lambda career: career.name)
def test_a_script_that_nobody_has_changed_plays_as_without_its_tables(career: careers.Career, tmp_path: Path) -> None:
    """Each plan with each way to fight. The steps come from ``known`` and ``ladders``: the very same ones."""
    for plan in career.plans:
        text = careers.body(career, plan)
        for style in re.findall(r"^  (\S+):$", text[text.index("\nstyles:") :], re.MULTILINE):
            text = re.sub(r"^build: \S+", f"build: {style}", text, flags=re.MULTILINE)
            one = load(tmp_path, careers.only_style(text, style))
            ours, bare = one.profile, profile(tmp_path, without_styles(text))  # type: ignore[attr-defined]
            where = (plan, style)
            assert one.step.own is not None and one.step.own.name == style, where
            assert one.step.known is routes.read(PRESETS) and one.step.ladders is ladder.read(PRESETS), where
            assert not one.step.own.changes and ours.own == (), where
            assert (ours.settings, ours.builds, ours.training) == (bare.settings, bare.builds, bare.training), where
            assert ours.gear_goals == bare.gear_goals and len(told(ours)) == len(told(bare)), where


def test_the_whole_file_goes_too(tmp_path: Path) -> None:
    """With the chapters of all the ways to fight, as it stands among the templates."""
    career = max(CAREERS, key=lambda one: one.file.stat().st_size)
    whole, bare = (profile(tmp_path, text) for text in (careers.body(career, career.name), "mode: active\n"))
    assert whole.builds and whole.own == () and not bare.builds


MAPS = (
    PLAN
    + """
route: 自動
styles:
  弓箭:
    maps:
      弓箭手、獵人、神射手、遊俠、風鷹狩獵者:
        - { levels: [50, 75], map: pay_dun00, monsters: ["邪骸戰士 #1076"], arrows: ["銀箭矢 #1751"] }
"""
)


def test_a_map_of_the_players_takes_its_levels_and_the_rest_stays(tmp_path: Path) -> None:
    found = profile(tmp_path, MAPS)
    before = stages(profile(tmp_path, without_styles(MAPS)), WINDHAWK)
    after = stages(found, WINDHAWK)
    assert (50, 75, "pay_dun00") in after and (40, 50, "xmas_dun01") in after and (75, 90, "ayo_dun01") in after
    assert [row for row in after if row[0] >= 90] == [row for row in before if row[0] >= 90]
    assert found.own == ("弓箭手、獵人、神射手、遊俠、風鷹狩獵者的地圖照你寫的走",)
    here = step_at(tmp_path, MAPS, 60).settings
    assert here.config.lock_map.map == "pay_dun00" and here.monsters.priority_order[0] == 1076
    assert here.monsters.default_policy == "retaliate"
    assert 1751 in here.config.combat.auto_ammo


def test_a_job_apart_from_the_others_goes_its_own_way(tmp_path: Path) -> None:
    """One route is for all of them. Who changes it for the hunter alone does not send the ranger there."""
    found = profile(tmp_path, MAPS.replace("弓箭手、獵人、神射手、遊俠、風鷹狩獵者:", "獵人:"))
    assert (50, 75, "pay_dun00") in stages(found, HUNTER)
    assert (50, 75, "pay_dun00") not in stages(found, RANGER) + stages(found, ARCHER)
    here = step_at(tmp_path, MAPS.replace("弓箭手、獵人、神射手、遊俠、風鷹狩獵者:", "獵人:"), 60, HUNTER)
    assert here.settings.config.lock_map.map == "pay_dun00"


def test_a_monster_that_is_not_there_is_not_waited_for(tmp_path: Path) -> None:
    """The map was changed and the monsters of the old one were left in the row."""
    text = MAPS.replace("邪骸戰士 #1076", "青蛇 #1025")
    assert any("青蛇" in word and "pay_dun00" in word for word in told(profile(tmp_path, text)))
    assert 1025 not in step_at(tmp_path, text, 60).settings.monsters.rules


def test_the_single_maps_can_be_changed_as_well(tmp_path: Path) -> None:
    text = MAPS.replace("route: 自動", "route: 單地圖打寶")
    assert (50, 75, "pay_dun00") in stages(profile(tmp_path, text), WINDHAWK)
    here = step_at(tmp_path, text, 60).settings
    assert here.monsters.priority_order[0] == 1076 and 1751 in here.config.combat.auto_ammo


def test_maps_do_not_count_where_the_route_names_one(tmp_path: Path) -> None:
    found = profile(tmp_path, MAPS.replace("route: 自動", "route: pay_fild02"))
    assert any("styles 裡的 maps 不會用" in word for word in told(found)) and found.own == ()


@pytest.mark.parametrize(
    ("before", "after", "said"),
    [
        ("levels: [50, 75]", "levels: [75, 50]", "沒有比"),
        ("map: pay_dun00", "map: nowhere_1", "nowhere_1"),
        ("銀箭矢 #1751", "紅色藥水 #501", "不是箭或子彈"),
        ("弓箭手、獵人、", "弓劍手、獵人、", "不認得職業「弓劍手」"),
        ('arrows: ["銀箭矢 #1751"] }', "arrow: [1751] }", "arrow"),
        ("[50, 75]", "[50, 75], map: pay_fild02 }\n        - { levels: [60, 80]", "等級重疊"),
    ],
)
def test_a_slip_is_told_with_its_place(before: str, after: str, said: str, tmp_path: Path) -> None:
    with pytest.raises(ConfigError) as caught:
        load(tmp_path, MAPS.replace(before, after))
    assert any(said in p.message and p.source and p.source.line > 7 for p in caught.value.problems), caught.value


def test_points_of_one_job(tmp_path: Path) -> None:
    text = PLAN + "styles:\n  弓箭:\n    points:\n      獵人: { stats: [{ agi: 50, dex: 40 }, { agi: 90 }] }\n"
    ours, bare = profile(tmp_path, text), profile(tmp_path, PLAN)
    assert ours.builds[HUNTER].stats == (("agi", 50), ("dex", 40), ("agi", 90))
    assert ours.builds[HUNTER].skills == bare.builds[HUNTER].skills
    assert {job: build for job, build in ours.builds.items() if build != bare.builds[job]}.keys() == {11, 4034}
    assert ours.own == ("獵人的素質照你寫的點",)


def test_a_job_and_the_same_one_after_the_rebirth(tmp_path: Path) -> None:
    """The plain name means both, unless the other has rows of its own."""
    plan = "mode: active\njob_change: 禁咒魔導士\nbuild: 火\nstyles:\n  火:\n    points:\n"
    both = profile(tmp_path, plan + "      魔法師: { stats: [{ int: 50 }] }\n").builds
    assert both[2].stats == both[4003].stats == (("int", 50),)
    text = "      進階魔法師: { stats: [{ int: 60 }] }\n      魔法師: { stats: [{ int: 50 }] }\n"
    apart = profile(tmp_path, plan + text).builds
    assert (apart[2].stats, apart[4003].stats) == ((("int", 50),), (("int", 60),))


def goals(found: LoadedProfile, slot: int) -> list[tuple[int, int, int]]:
    (career,) = found.gear_goals.careers.values()
    return [(g.level, g.item, g.refine) for g in career.goals if g.slot == slot and career.is_for(g, "弓箭")]


def test_a_place_with_gear_of_the_players_is_the_players_alone(tmp_path: Path) -> None:
    text = PLAN + "styles:\n  弓箭:\n    gear:\n      - { level: 30, slot: 武器, item: '獵人之弓 #1718', refine: 7 }\n"
    ours, bare = profile(tmp_path, text), profile(tmp_path, PLAN)
    assert goals(ours, 2) == [(30, 1718, 7)] and len(goals(bare, 2)) > 3
    assert goals(ours, 16) == goals(bare, 16) and ours.own == ("裝備目標的武器照你寫的",)
    (career,) = ours.gear_goals.careers.values()
    bow = next(goal for goal in career.goals if goal.item == 1718)
    assert [way.kind for way in bow.ways] == ["buy"]


def test_a_piece_that_no_list_has(tmp_path: Path) -> None:
    """From the shops, if one has it; else we have to come by it ourselves, and are told so."""
    gear = PLAN + "styles:\n  弓箭:\n    gear:\n      - { level: 18, slot: 武器, item: %d }\n"
    (career,) = profile(tmp_path, gear % 1710).gear_goals.careers.values()
    (bow,) = [goal for goal in career.goals if goal.slot == 2]
    assert bow.item == 1710 and bow.ways and bow.ways[0].shops and bow.jobs
    with pytest.raises(ConfigError, match="不是可以穿在武器的裝備"):
        load(tmp_path, gear % 1151)


def test_a_name_of_the_players_own(tmp_path: Path) -> None:
    text = "mode: active\njob_change: 風鷹狩獵者\nbuild: 我的弓\nstyles:\n  我的弓:\n    like: 弓箭\n    points:\n"
    text += "      弓箭手: { stats: [{ agi: 99 }] }\n"
    found = profile(tmp_path, text)
    assert found.builds[ARCHER].stats == (("agi", 99),) and found.builds[HUNTER].style == "弓箭"
    with pytest.raises(ConfigError, match="like"):
        load(tmp_path, text.replace("    like: 弓箭\n", ""))


def test_a_chapter_that_nothing_uses_is_told(tmp_path: Path) -> None:
    found = profile(tmp_path, PLAN + "styles:\n  弓劍:\n    points: { 弓箭手: { stats: [{ agi: 99 }] } }\n")
    assert any("「弓劍」不是內建的流派" in word for word in told(found))
    assert found.builds == profile(tmp_path, PLAN).builds
    # One that the program knows waits for ``build``.
    assert not told(profile(tmp_path, PLAN + "styles:\n  陷阱: { points: {} }\n")) or found.own == ()


def test_without_a_word_on_the_style_it_is_the_first_one_of_the_job(tmp_path: Path) -> None:
    text = PLAN.replace("build: 弓箭", "build: 自動")
    text += "styles:\n  弓箭:\n    points: { 弓箭手: { stats: [{ agi: 99 }] } }\n"
    assert profile(tmp_path, text).builds[ARCHER].stats == (("agi", 99),)


def test_the_plan_of_who_has_chosen_a_style_has_only_that_one() -> None:
    career = next(one for one in CAREERS if one.name == "風鷹狩獵者")
    text = careers.only_style(careers.body(career, career.name), "陷阱")
    assert "\n  陷阱:\n" in text and "\n  弓箭:\n" not in text and "\nroute: 自動" in text


def test_the_check_of_the_settings_says_what_goes_as_the_player_wrote(tmp_path: Path) -> None:
    load(tmp_path, MAPS)
    lines = app.validate(app.Options(book_file=tmp_path / "設定.yaml", profile="甲")).lines
    assert "照你在各流派的內容（styles）改的：" in lines and any("的地圖照你寫的走" in row for row in lines)
    load(tmp_path, without_styles(MAPS))
    assert (
        "照你在各流派的內容（styles）改的："
        not in app.validate(app.Options(book_file=tmp_path / "設定.yaml", profile="甲")).lines
    )
