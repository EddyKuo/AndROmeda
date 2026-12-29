from __future__ import annotations

import subprocess
import sys
from collections.abc import Callable
from pathlib import Path

import pytest
from settings_folders import Folders

from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.profile import LoadedProfile, Problem

OneProblem = Callable[[str], Problem]


def at(problem: Problem) -> tuple[str, int, int]:
    assert problem.source is not None
    return problem.source.file, problem.source.line, problem.source.column


def includes(profile: LoadedProfile) -> list[str]:
    return profile.settings.config.includes


# --- layers and merging ---


def test_the_order_of_265_section_2(folders: Folders) -> None:
    """Each layer sets max_distance; taking the top one away uncovers the next."""
    text = "combat:\n  max_distance: {}\n"
    layers = {
        "presets/control/config.yaml": "includes: [jobs/a.yaml, jobs/b.yaml]\nlock_map: { map: prt_maze03 }\n"
        + text.format(1),
        "presets/jobs/a.yaml": text.format(2),
        "presets/jobs/b.yaml": text.format(3),
        "control/config.yaml": text.format(4),
        "profiles/p/config.yaml": text.format(5),
    }
    folders.write(layers)
    for name, value in [
        ("profiles/p/config.yaml", 5),
        ("control/config.yaml", 4),
        ("presets/jobs/b.yaml", 3),
        ("presets/jobs/a.yaml", 2),
    ]:
        profile = folders.loader().load("p")
        assert profile.settings.config.combat.max_distance == value
        assert str(profile.where("config", "combat", "max_distance")) == f"{name}:2"
        folders.write({name: ""})
    assert folders.loader().load("p").settings.config.combat.max_distance == 1


def test_encounters_go_over_jobs_and_under_the_player(folders: Folders) -> None:
    folders.write(
        {
            "presets/control/config.yaml": (
                "includes: [encounters/e.yaml, jobs/j.yaml]\nlock_map: { map: prt_maze03 }\n"
            ),
            "presets/jobs/j.yaml": "buffs: []\n",
            "presets/encounters/e.yaml": "encounter: { allow_maps: [prt_maze03], rally_point: [1, 2] }\n",
        }
    )
    loaded = folders.loader().load(None).settings.config
    assert loaded.encounter and loaded.encounter.rally_point == [1, 2]
    folders.write({"control/config.yaml": "encounter: { rally_point: [3, 4] }\n"})
    loaded = folders.loader().load(None).settings.config
    assert loaded.encounter and loaded.encounter.rally_point == [3, 4]
    assert loaded.encounter.allow_maps == ["prt_maze03"]


def test_dicts_merge_deep_lists_are_replaced_and_null_clears(folders: Folders) -> None:
    folders.write(
        {
            "presets/control/config.yaml": (
                "lock_map: { max_chase_cells: 9, max_hostiles: 2 }\n"
                "teleport_auto: { hp_below: 20%, single_hit_damage: 1500 }\n"
                "recovery_items:\n  - { item: 白色藥水, hp_below: 40% }\n  - { item: 紅色藥水, hp_below: 60% }\n"
            ),
            "control/config.yaml": (
                "lock_map:\n  max_hostiles: 5\n"
                "teleport_auto: { single_hit_damage: null }\n"
                "recovery_items:\n  - { item: 紅色藥水, hp_below: 50% }\n"
            ),
        }
    )
    profile = folders.loader().load(None)
    config = profile.settings.config
    assert (config.lock_map.max_chase_cells, config.lock_map.max_hostiles) == (9, 5)
    assert str(config.teleport_auto.hp_below) == "20%" and config.teleport_auto.single_hit_damage is None
    assert [item.item for item in config.recovery_items] == ["紅色藥水"]
    # No place is left over from the list that was replaced.
    assert "config.recovery_items.1" not in profile.sources
    where = profile.sources["config.recovery_items.0.hp_below"]
    assert (where.file, where.line, where.column) == ("control/config.yaml", 5, 19)
    # Names that only a replaced value used are not part of the profile.
    assert ("item", "白色藥水") not in profile.names.entries


def test_another_map_leaves_the_places_of_the_old_one_behind(folders: Folders) -> None:
    here = "map: prt_fild08\n  center: [1, 2]\n  radius: [3, 3]\n  waypoints: [[1, 2]]\n  retreat_point: [5, 5]\n"
    folders.write({"presets/control/config.yaml": f"lock_map:\n  {here}  max_hostiles: 7\n"})
    folders.write({"profiles/same/config.yaml": "lock_map: { map: prt_fild08, radius: [9, 9] }\n"})
    folders.write({"profiles/other/config.yaml": "lock_map: { map: prt_maze03, waypoints: [[8, 8]] }\n"})
    same = folders.loader().load("same").settings.config.lock_map
    assert (same.center, same.radius, same.retreat_point) == ([1, 2], [9, 9], [5, 5])
    other = folders.loader().load("other").settings.config.lock_map
    assert (other.center, other.radius, other.retreat_point, other.waypoints) == (None, None, None, [[8, 8]])
    assert other.max_hostiles == 7


def test_two_spellings_of_one_monster_are_one_rule(folders: Folders) -> None:
    folders.write(
        {
            "presets/control/monsters.yaml": "rules:\n  瘋兔: { threat_weight: 0.5, policy: attack }\n",
            "control/monsters.yaml": "rules:\n  LUNATIC: { policy: ignore }\n",
            "profiles/p/monsters.yaml": "rules:\n  1063: { min_hp: 80 }\n",
        }
    )
    rules = folders.loader().load("p").settings.monsters.rules
    assert list(rules) == ["瘋兔"]
    assert rules["瘋兔"].policy == "ignore" and rules["瘋兔"].threat_weight == 0.5 and str(rules["瘋兔"].min_hp) == "80"


def test_two_spellings_in_one_file_are_refused(folders: Folders) -> None:
    folders.write({"control/monsters.yaml": "rules:\n  瘋兔: {}\n  LUNATIC: {}\n"})
    (problem,) = folders.problems()
    assert at(problem) == ("control/monsters.yaml", 3, 3) and "第 2 行" in problem.message


# --- the strict settings ---


def test_return_weight_is_an_ordinary_gate(folders: Folders) -> None:
    """65, 60 and 58 give 58 (265 §2)."""
    line = "town_service: {{ return_weight_pct: {} }}\n"
    folders.write(
        {
            "presets/control/config.yaml": line.format(65),
            "control/config.yaml": line.format(60),
            "profiles/p/config.yaml": line.format(58),
        }
    )
    assert folders.loader().load("p").settings.config.town_service.return_weight_pct == 58


def test_ignore_lists_add_up(folders: Folders) -> None:
    folders.write(
        {
            "presets/control/monsters.yaml": 'ignore_list: [紅草, "6001..6046"]\n',
            "control/monsters.yaml": "ignore_list: [綠草, 1078]\n",
            "profiles/p/monsters.yaml": "ignore_list: []\n",
        }
    )
    profile = folders.loader().load("p")
    # 1078 is 紅草 again.
    assert profile.settings.monsters.ignore_list == ["紅草", "6001..6046", "綠草"]
    assert str(profile.where("monsters", "ignore_list", 2)) == "control/monsters.yaml:1"
    assert profile.names.matches("monster", "6001..6046", 6010) is True


def test_one_of_a_name_starts_from_the_rule_for_the_name(folders: Folders) -> None:
    folders.write(
        {
            "control/monsters.yaml": (
                'rules:\n  "波利 #1725": { policy: ignore }\n  波利: { min_hp: 80, policy: attack }\n'
            )
        }
    )
    rules = folders.loader().load(None).settings.monsters.rules
    assert rules["波利"].policy == "attack"
    assert rules["波利 #1725"].policy == "ignore" and str(rules["波利 #1725"].min_hp) == "80"


def test_a_later_file_with_the_name_wins_over_one_number_before(folders: Folders) -> None:
    folders.write(
        {
            "presets/control/monsters.yaml": 'rules:\n  "巴風特 #1039": { policy: ignore, threat_weight: 3 }\n',
            "control/monsters.yaml": "rules:\n  巴風特: { policy: attack }\n",
            "profiles/p/monsters.yaml": "rules:\n  1929: { policy: retaliate }\n",
            "presets/control/config.yaml": 'goal: { kill_counts: { "波利 #1002": 5, 瘋兔: 3 } }\n',
            "control/config.yaml": "goal: { kill_counts: { 波利: 9 } }\n",
        }
    )
    settings = folders.loader().load("p").settings
    rules = settings.monsters.rules
    assert {ref: rule.policy for ref, rule in rules.items()} == {
        "巴風特 #1039": "attack",
        "巴風特": "attack",
        1929: "retaliate",
    }
    assert rules["巴風特 #1039"].threat_weight == 3
    assert settings.config.goal.kill_counts == {"瘋兔": 3, "波利": 9}


def ignored(folders: Folders, *lists: str) -> tuple[list[int | str], list[str]]:
    """The ban list and warnings of up to three files, lowest first."""
    places = ("presets/control/monsters.yaml", "control/monsters.yaml", "profiles/p/monsters.yaml")
    folders.write({"profiles/p/config.yaml": "", **dict(zip(places, lists, strict=False))})
    profile = folders.loader().load("p")
    return profile.settings.monsters.ignore_list, [w.message for w in profile.warnings]


def test_a_ban_can_be_taken_out_by_name(folders: Folders) -> None:
    # 1078 is 紅草.
    assert ignored(folders, "ignore_list: [紅草, 綠草]\n", "ignore_remove: [1078]\n") == (["綠草"], [])


def test_a_ban_taken_out_can_be_put_back_by_a_later_file(folders: Folders) -> None:
    files = "ignore_list: [紅草, 波利]\n", "ignore_remove: [紅草, 波利]\n", 'ignore_list: [紅草, "波利 #1725"]\n'
    assert ignored(folders, *files) == (["紅草", "波利 #1725"], [])


def test_a_part_of_a_ban_can_be_taken_out(folders: Folders) -> None:
    files = 'ignore_list: [波利, "6001..6046"]\n', 'ignore_remove: ["波利 #1002", "6010..6012", "6046..6046"]\n'
    assert ignored(folders, *files) == ([1725, 2401, "6001..6009", "6013..6045"], [])
    # The whole name again.
    assert ignored(folders, *files, "ignore_list: [波利]\n")[0] == ["6001..6009", "6013..6045", "波利"]


def test_taking_out_what_is_not_banned_gives_a_warning(folders: Folders) -> None:
    banned, (warning,) = ignored(folders, "ignore_list: [紅草]\n", "ignore_remove: [瘋兔]\n")
    assert banned == ["紅草"] and "沒有移除" in warning
    banned, (warning,) = ignored(folders, "", "ignore_list: [紅草]\nignore_remove: [紅草]\n")
    assert banned == ["紅草"] and "仍然不打" in warning


@pytest.mark.parametrize(
    ("shared", "own", "spend", "reserve", "warned"),
    [
        # Only the preset: its value.
        (None, None, 100, 50, 0),
        # The preset is no more than a starting value.
        ((900, 10), None, 900, 10, 0),
        # Between the player's own files the stricter one holds, whichever comes last.
        ((900, 10), (300, 70), 300, 70, 0),
        ((300, 70), (900, 10), 300, 70, 2),
        # 0 is "no limit", so it is the loosest.
        ((300, 70), (0, 70), 300, 70, 1),
        ((0, 0), (300, 0), 300, 0, 0),
    ],
)
def test_limits_and_reserves(
    folders: Folders,
    shared: tuple[int, int] | None,
    own: tuple[int, int] | None,
    spend: int,
    reserve: int,
    warned: int,
) -> None:
    line = "goal: {{ max_zeny_spent: {} }}\ntown_service: {{ min_zeny_reserve: {} }}\n"
    folders.write({"presets/control/config.yaml": line.format(100, 50), "profiles/p/config.yaml": ""})
    if shared:
        folders.write({"control/config.yaml": line.format(*shared)})
    if own:
        folders.write({"profiles/p/config.yaml": line.format(*own)})
    profile = folders.loader().load("p")
    config = profile.settings.config
    assert (config.goal.max_zeny_spent, config.town_service.min_zeny_reserve) == (spend, reserve)
    assert len(profile.warnings) == warned
    if warned:
        assert str(profile.warnings[0].source) == "profiles/p/config.yaml:1"
        assert str(profile.where("config", "goal", "max_zeny_spent")) == "control/config.yaml:1"


@pytest.mark.parametrize(("most", "warned"), [(1, 1), (3, 0), (0, 0)])
def test_going_back_to_the_save_point_needs_more_than_one_death(folders: Folders, most: int, warned: int) -> None:
    folders.write({"presets/control/config.yaml": f"goal: {{max_deaths: {most}}}\nsafety: {{on_death: respawn}}\n"})
    assert len(folders.loader().load(None).warnings) == warned


def test_a_rule_for_an_ignored_monster_gives_a_warning(folders: Folders) -> None:
    folders.write({"control/monsters.yaml": "ignore_list: [紅草]\nrules:\n  1078:\n    policy: attack\n"})
    (warning,) = folders.loader().load(None).warnings
    assert at(warning) == ("control/monsters.yaml", 4, 5) and "禁打" in warning.message


PRESET_AREA = "lock_map: { map: prt_fild08, center: [1, 2], radius: [3, 4], waypoints: [[1, 2]], max_chase_cells: 9 }"


def test_cells_do_not_go_along_to_another_map(folders: Folders) -> None:
    folders.write(
        {
            "presets/control/config.yaml": PRESET_AREA + "\n",
            "control/config.yaml": "lock_map: { waypoints: [[5, 5]] }\n",
            "profiles/same/config.yaml": "lock_map: { map: prt_fild08 }\n",
            "profiles/other/config.yaml": "lock_map: { map: prt_maze03, radius: [7, 7] }\n",
        }
    )
    same = folders.loader().load("same").settings.config.lock_map
    assert (same.center, same.waypoints) == ([1, 2], [[5, 5]])
    other = folders.loader().load("other").settings.config.lock_map
    assert (other.map, other.center, other.radius, other.waypoints) == ("prt_maze03", None, [7, 7], [])
    assert other.max_chase_cells == 9


def test_who_follows_a_leader_has_no_hunting_ground_of_the_preset(folders: Folders) -> None:
    follow = "party_follow: { enabled: true, leader_name: 小艾 }\n"
    folders.write(
        {
            "presets/control/config.yaml": PRESET_AREA + "\n",
            "profiles/follows/config.yaml": follow + "lock_map: { attack_mode: retaliate }\n",
            "profiles/named/config.yaml": follow + "lock_map: { map: prt_fild08 }\n",
            "profiles/alone/config.yaml": "party_follow: { enabled: false }\n",
        }
    )
    area = folders.loader().load("follows").settings.config.lock_map
    assert (area.map, area.center, area.radius, area.waypoints) == (None, None, None, [])
    assert (area.attack_mode, area.max_chase_cells) == ("retaliate", 9)
    for name in ("named", "alone"):
        area = folders.loader().load(name).settings.config.lock_map
        assert (area.map, area.center) == ("prt_fild08", [1, 2])


@pytest.mark.parametrize(
    ("area", "wrong"),
    [("center: [10, 10], radius: [5, 5]", 1), ("polygon: [[0, 0], [12, 0], [12, 12], [0, 12]]", 1), ("", 0)],
)
def test_a_point_outside_the_area_gives_a_warning(folders: Folders, area: str, wrong: int) -> None:
    more = f", {area}" if area else ""
    text = f"lock_map: {{ map: prt_maze03, waypoints: [[11, 11], [50, 50]]{more} }}\n"
    folders.write({"presets/control/config.yaml": text})
    warnings = folders.loader().load(None).warnings
    assert len(warnings) == wrong and all("第 2 個巡邏點" in warning.message for warning in warnings)


# --- includes ---


def test_the_last_list_of_includes_replaces_the_others(folders: Folders) -> None:
    folders.write(
        {
            "presets/control/config.yaml": "includes: [jobs/a.yaml]\n",
            "presets/jobs/a.yaml": "buffs: [{ skill: 心神凝聚 }]\n",
            "presets/jobs/b.yaml": "combat: { max_distance: 3 }\n",
            "control/config.yaml": "includes: [jobs/b.yaml]\n",
            "profiles/same/config.yaml": "mode: observe\n",
            "profiles/none/config.yaml": "includes: []\n",
        }
    )
    same = folders.loader().load("same")
    assert includes(same) == ["jobs/b.yaml"] and not same.settings.config.buffs
    none = folders.loader().load("none")
    assert includes(none) == [] and none.settings.config.combat.max_distance == 9


def test_the_first_folder_that_has_the_file_wins_whole(folders: Folders) -> None:
    folders.write(
        {
            "presets/control/config.yaml": "includes: [jobs/a.yaml]\n",
            "presets/jobs/a.yaml": "combat: { max_distance: 3, preferred_distance: 2 }\n",
            "jobs/a.yaml": "combat: { max_distance: 4 }\n",
            "profiles/p/jobs/a.yaml": "combat: { max_distance: 5 }\n",
        }
    )
    combat = folders.loader().load("p").settings.config.combat
    assert (combat.max_distance, combat.preferred_distance) == (5, 1)
    assert folders.loader().load(None).settings.config.combat.max_distance == 4
    # A broken file is not passed over for the next one.
    folders.write({"profiles/p/jobs/a.yaml": "combat: 1\n"})
    (problem,) = folders.problems("p")
    assert at(problem) == ("profiles/p/jobs/a.yaml", 1, 9)


def test_nested_includes_go_below_the_file_that_asks(folders: Folders) -> None:
    folders.write(
        {
            "control/config.yaml": "includes: [jobs/a.yaml]\n",
            "jobs/a.yaml": "includes: [jobs/base.yaml]\ncombat: { max_distance: 3 }\n",
            "jobs/base.yaml": "combat: { max_distance: 7, preferred_distance: 2 }\n",
        }
    )
    profile = folders.loader().load(None)
    combat = profile.settings.config.combat
    assert (combat.max_distance, combat.preferred_distance) == (3, 2)
    # The nested list does not leak into the settings.
    assert includes(profile) == ["jobs/a.yaml"]


@pytest.mark.parametrize(
    "path",
    [
        "/etc/passwd",
        "C:/x.yaml",
        "../jobs/a.yaml",
        "jobs/../../a.yaml",
        "jobs/./a.yaml",
        "jobs//a.yaml",
        "jobs\\a.yaml",
        "control/config.yaml",
        "a.yaml",
        "jobs/a.yml",
        "jobs/a.yaml:x.yaml",
        "jobs/.. /a.yaml",
        "",
    ],
)
def test_paths_that_are_never_included(folders: Folders, path: str) -> None:
    folders.write({"control/config.yaml": f"mode: observe\nincludes:\n  - '{path}'\n", "jobs/a.yaml": ""})
    (problem,) = folders.problems()
    assert at(problem) == ("control/config.yaml", 3, 5) and "不能引入" in problem.message


def test_missing_twice_and_in_a_circle(folders: Folders) -> None:
    folders.write(
        {
            "control/config.yaml": (
                "includes:\n  - jobs/none.yaml\n  - jobs/a.yaml\n  - jobs/a.yaml\n"
                "  - jobs/loop1.yaml\n  - jobs/mix.yaml\n"
            ),
            "jobs/a.yaml": "",
            "jobs/loop1.yaml": "includes: [jobs/loop2.yaml]\n",
            "jobs/loop2.yaml": "includes: [jobs/loop1.yaml]\n",
            "jobs/mix.yaml": "includes: [encounters/e.yaml]\n",
            "encounters/e.yaml": "",
        }
    )
    missing, twice, circle, mixed = folders.problems()
    assert at(missing) == ("control/config.yaml", 2, 5) and "找不到" in missing.message
    assert at(twice) == ("control/config.yaml", 4, 5) and "第 3 行" in twice.message
    assert at(circle) == ("jobs/loop2.yaml", 1, 12)
    assert "jobs/loop1.yaml → jobs/loop2.yaml → jobs/loop1.yaml" in circle.message
    assert at(mixed) == ("jobs/mix.yaml", 1, 12) and "只能再引入 jobs/" in mixed.message


def test_a_link_out_of_the_folder_is_refused(folders: Folders) -> None:
    outside = folders.root / "outside"
    outside.mkdir()
    (outside / "a.yaml").write_text("combat: { max_distance: 3 }\n", encoding="utf-8")
    link = folders.own / "jobs"
    if sys.platform == "win32":
        # A junction needs no special rights.
        subprocess.run(["cmd", "/c", "mklink", "/J", str(link), str(outside)], check=True, capture_output=True)
    else:
        link.symlink_to(outside, target_is_directory=True)
    folders.write({"control/config.yaml": "includes: [jobs/a.yaml]\n"})
    (problem,) = folders.problems()
    assert at(problem) == ("control/config.yaml", 1, 12) and "外面" in problem.message


# --- encounters and maps ---


def boss_files(map_line: str) -> dict[str, str]:
    return {
        "presets/control/config.yaml": map_line,
        "control/config.yaml": "includes: [encounters/boss.yaml, encounters/boss_local.yaml]\n",
        "encounters/boss.yaml": "encounter: { allow_maps: [prt_maze03], rally_point: [1, 1] }\n",
        "encounters/boss_local.yaml": "encounter: { rally_point: [2, 2] }\n",
    }


def test_an_encounter_is_used_only_on_its_maps(folders: Folders) -> None:
    folders.write(boss_files("lock_map: { map: prt_maze03 }\n"))
    profile = folders.loader().load(None)
    assert profile.settings.config.encounter and profile.settings.config.encounter.rally_point == [2, 2]
    assert not profile.warnings
    # Another map takes the encounter away, and what went with it.
    folders.write(boss_files("lock_map: { map: prt_fild08 }\n"))
    away = folders.loader().load(None)
    assert away.settings.config.encounter is None and len(away.warnings) == 2
    assert "prt_fild08" in away.warnings[0].message


def test_an_encounter_with_maps_is_not_used_without_a_map(folders: Folders) -> None:
    folders.write(boss_files("mode: observe\n"))
    profile = folders.loader().load(None)
    assert profile.settings.config.encounter is None
    assert "沒有設定" in profile.warnings[0].message


def test_a_follower_takes_the_encounter_along(folders: Folders) -> None:
    follow = "party_follow: { enabled: true, leader_name: 小艾 }\n"
    boss = "encounter: { allow_maps: [prt_maze03], rally_point: [1, 1] }\n"
    text = "includes: [encounters/boss.yaml]\n" + follow
    folders.write({"encounters/boss.yaml": boss, "profiles/p/config.yaml": text})
    encounter = folders.loader().load("p").settings.config.encounter
    assert encounter is not None and encounter.allow_maps == ["prt_maze03"]


def test_an_encounter_without_maps_is_used_everywhere(folders: Folders) -> None:
    folders.write(
        {
            "control/config.yaml": "includes: [encounters/e.yaml]\n",
            "encounters/e.yaml": "encounter:\n  boss: 巴風特 #1039\n",
        }
    )
    # The unquoted number is a comment, so the name would mean all of them.
    (problem,) = folders.problems()
    assert '"巴風特 #1039"' in problem.message
    assert at(problem) == ("encounters/e.yaml", 2, 9)
    folders.write({"encounters/e.yaml": 'encounter: { boss: "巴風特 #1039" }\n'})
    assert folders.loader().load(None).settings.config.encounter is not None


# --- profiles ---


def test_names_and_a_job_as_a_profile(folders: Folders) -> None:
    folders.write(
        {
            "presets/control/config.yaml": "includes: [jobs/a.yaml]\n",
            "presets/jobs/a.yaml": "",
            "presets/jobs/b.yaml": "combat: { max_distance: 3 }\n",
            "jobs/own.yaml": "",
            "profiles/風鷹單練/config.yaml": "",
            "profiles/b/config.yaml": "mode: active\n",
        }
    )
    loader = folders.loader()
    assert loader.names() == ("b", "風鷹單練", "預設", "a", "own")
    assert loader.load("風鷹單練").name == "風鷹單練"
    assert loader.load("b").settings.config.mode == "active"
    own = loader.load("own")
    assert includes(own) == ["jobs/own.yaml"] and str(own.where("config", "includes", 0)) == "jobs/own.yaml:1"
    assert loader.load(None).name == "預設"


@pytest.mark.parametrize("name", ["nope", "..", "", "a/b", "a\\b", "C:", "p.", " p"])
def test_a_profile_that_is_not_there(folders: Folders, name: str) -> None:
    folders.write({"profiles/p/config.yaml": ""})
    (problem,) = folders.problems(name)
    assert "方案" in problem.message


def test_other_files_are_named_but_secrets_are_left_alone(folders: Folders) -> None:
    folders.write(
        {
            "control/monster.yaml": "nonsense",
            "control/items.yml": "",
            "control/secrets.local.yaml": "password: [",
            "control/readme.txt": "",
        }
    )
    warnings = folders.loader().load(None).warnings
    assert [w.source.file for w in warnings if w.source] == ["control/items.yml", "control/monster.yaml"]


def test_without_a_config_folder(tmp_path: Path, demo: JsonCatalog) -> None:
    from ro_agent.config.loader import FileProfileLoader
    from ro_agent.config.profile import ConfigError

    (tmp_path / "presets/control").mkdir(parents=True)
    assert FileProfileLoader(tmp_path / "presets", None, demo).load(None).settings.config.mode == "observe"
    assert FileProfileLoader(tmp_path / "presets", tmp_path / "not there", demo).names() == ()
    with pytest.raises(ConfigError):
        FileProfileLoader(tmp_path / "nowhere", None, demo).load(None)


# --- problems ---


def test_all_problems_of_all_files_are_told(folders: Folders) -> None:
    folders.write(
        {
            "control/config.yaml": "mode: go\nloot:\n  max_distanse: 3\nincludes: [jobs/a.yaml]\n",
            "control/monsters.yaml": "rules:\n  瘋兔:\n    threat_weight: 很強\n",
            "control/items.yaml": "a: [\n",
            "jobs/a.yaml": "attack_skills:\n  - skill: 箭雨風爆\n",
        }
    )
    assert sorted(at(p) for p in folders.problems()) == [
        ("control/config.yaml", 1, 7),
        ("control/config.yaml", 3, 3),
        ("control/items.yaml", 2, 1),
        ("control/monsters.yaml", 3, 20),
        ("jobs/a.yaml", 2, 12),
    ]


@pytest.mark.parametrize(
    ("text", "line", "column", "part"),
    [
        ("mode: go\n", 1, 7, "只能寫 observe、active"),
        ("goal:\n  max_minutes: '60'\n", 2, 16, "整數"),
        ("goal: { max_minutes: 1.5 }\n", 1, 22, "整數"),
        ("goal: { max_minutes: true }\n", 1, 22, "整數"),
        ("goal: { max_minutes: -1 }\n", 1, 22, "不可小於 0"),
        ("town_service:\n  return_weight_pct: 65%\n", 2, 22, "整數"),
        ("town_service: { return_weight_pct: 101 }\n", 1, 36, "不可大於 100"),
        ("sit_auto: { enabled: yes }\n", 1, 22, "true 或 false"),
        ("teleport_auto: { hp_below: 105% }\n", 1, 28, "百分比"),
        ("teleport_auto: { min_threat_weight: .inf }\n", 1, 37, "一般的數字"),
        ("recovery_items: null\n", 1, 17, "null"),
        ("recovery_items:\n", 1, 1, "後面沒有值"),
        ("recovery_items: 紅色藥水\n", 1, 17, "清單"),
        ("lock_map: 3\n", 1, 11, "欄位: 值"),
        ("goal: { kill_counts: [瘋兔] }\n", 1, 22, "對照表"),
        ("lock_map: { center: [1] }\n", 1, 21, "至少要有 2 項"),
        ("lock_map: { center: [1, 2, 3] }\n", 1, 21, "最多只能有 2 項"),
        ("break_schedule: [{ start: '25:00', end: '01:00' }]\n", 1, 27, "HH:MM"),
        ("attack_skills:\n  - level: 3\n", 2, 5, "少了必要的「skill」"),
        ("attack_skills:\n  - skill: 1.5\n", 2, 12, "名稱或數字編號"),
        ("attack_skills:\n  - skill: ''\n", 2, 12, "名稱或數字編號"),
        ("character: { name: 123 }\n", 1, 20, "引號"),
        ("recovry_items: []\n", 1, 1, "你是不是指「recovery_items」"),
        ("attack_skills:\n  - skill: 箭雨\n    min_safe_hit: 3\n", 3, 5, "你是不是指「min_safe_hits」"),
    ],
)
def test_the_exact_place_and_a_chinese_message(
    one_problem: OneProblem, text: str, line: int, column: int, part: str
) -> None:
    problem = one_problem(text)
    assert at(problem) == ("control/config.yaml", line, column), str(problem)
    assert part in problem.message
    # Nothing of pydantic's English is left.
    assert not any(word in problem.message.lower() for word in ("input", "should", "valid", "type"))


@pytest.mark.parametrize(
    ("text", "line", "part"),
    [
        ("character: { race: doram, hair_style: 7 }\n", 1, "喵族"),
        ("character: { create_if_missing: true }\n", 1, "name"),
        ("combat:\n  max_distance: 3\n  preferred_distance: 5\n", 3, "理想距離"),
        ("combat:\n  kite_when_closer_than: 3\n", 2, "後退"),
        ("attack_skills:\n  - skill: 箭雨\n    dist_range: [9, 4]\n", 3, "最近"),
        ("party_skills:\n  - skill: 治癒術\n    target_roles: [坦克, 奶媽]\n", 3, "沒有「奶媽」這個職責"),
        ("lock_map:\n  polygon: [[1, 1], [2, 2]]\n", 2, "三個座標"),
        ("recovery_items:\n  - item: 紅色藥水\n    cooldown_sec: 1\n", 2, "什麼時候用"),
        ("sit_auto:\n  hp_exit: 40%\n  hp_enter: 40%\n", 3, "起身"),
        ("town_service:\n  resume_weight_pct: 65\n", 2, "來回跑"),
        ("town_service:\n  return_weight_pct: 90\n", 2, "小於 90"),
        ("town_service:\n  enabled: true\n", 2, "NPC"),
        ("party_follow:\n  enabled: true\n", 2, "leader_name"),
    ],
)
def test_settings_that_do_not_fit_together(one_problem: OneProblem, text: str, line: int, part: str) -> None:
    problem = one_problem(text)
    assert at(problem)[1] == line and part in problem.message


def test_supplies_that_would_never_be_enough(folders: Folders) -> None:
    folders.write({"control/items.yaml": "supplies:\n  箭矢: { min: 200, keep: 100 }\n"})
    (problem,) = folders.problems()
    assert at(problem) == ("control/items.yaml", 2, 9)


def test_a_refused_load_leaves_the_old_profile_as_it_was(folders: Folders) -> None:
    folders.write({"control/config.yaml": "goal: { max_minutes: 10 }\n"})
    loader = folders.loader()
    before = loader.load(None)
    digest = before.digest()
    folders.write({"control/config.yaml": "goal: { max_minutes: ten }\n"})
    folders.problems()
    assert before.digest() == digest and before.settings.config.goal.max_minutes == 10
    folders.write({"control/config.yaml": "goal: { max_minutes: 20 }\n"})
    assert loader.load(None).settings.config.goal.max_minutes == 20


def test_an_errand_in_town_without_its_npc_is_told(folders: Folders) -> None:
    town = "enabled: true, storage_npc: prontera 151 29, auto_storage: true, auto_repair: true"
    folders.write({"control/config.yaml": f"town_service: {{ {town} }}\n"})
    (warning,) = folders.loader().load(None).warnings
    assert "repair_npc" in warning.message and at(warning)[:2] == ("control/config.yaml", 1)
