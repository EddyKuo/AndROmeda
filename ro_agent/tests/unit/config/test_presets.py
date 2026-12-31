"""The files that come with the program, checked against the packaged tables."""

from __future__ import annotations

import json
import re
from pathlib import Path

import pytest
from ruamel.yaml import YAML
from settings_folders import PRESETS, Folders

from ro_agent.config import schema
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.catalog_build import switched_on
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.profile import ConfigError, LoadedProfile

# The job ids of each route, first job to fourth (264 §2 and §3). Baby and mounted variants are left out.
ROUTES = {
    "novice_basic": {0},
    "swordman_melee": {1, 7, 4008},
    "dragon_knight": {1, 7, 4008, 4054, 4060, 4252},
    "imperial_guard": {1, 14, 4015, 4066, 4073, 4258},
    "mage_bolter": {2, 9, 4010},
    "arch_mage": {2, 9, 4010, 4055, 4061, 4255},
    "elemental_master": {2, 16, 4017, 4067, 4074, 4261},
    "bow_ranged": {3, 11, 4012, 4056, 4062, 4257},
    "troubadour_trouvere": {3, 19, 20, 4020, 4021, 4068, 4069, 4075, 4076, 4263, 4264},
    "acolyte_support": {4, 8, 4009},
    "cardinal_party": {4, 8, 4009, 4057, 4063, 4256},
    "inquisitor_combo": {4, 15, 4016, 4070, 4077, 4262},
    "merchant_melee": {5, 10, 4011},
    "meister": {5, 10, 4011, 4058, 4064, 4253},
    "biolo": {5, 18, 4019, 4071, 4078, 4259},
    "thief_assassin": {6, 12, 4013},
    "shadow_cross": {6, 12, 4013, 4059, 4065, 4254},
    "abyss_chaser": {6, 17, 4018, 4072, 4079, 4260},
    "hyper_novice": {0, 23, 4190, 4307},
    "taekwon_sky_emperor": {4046, 4047, 4239, 4302},
    "soul_ascetic": {4046, 4049, 4240, 4303},
    "ninja_shinkiro_shiranui": {25, 4211, 4212, 4304, 4305},
    "night_watch": {24, 4215, 4306},
    "spirit_handler": {4218, 4308},
    # One for each style that fights in its own way (routes.json).
    "acolyte_battle": {4, 8, 4009, 4057, 4063, 4256},
    "acolyte_exorcist": {4, 8, 4009, 4057, 4063, 4256},
    "assassin_breaker": {6, 12, 4013, 4065},
    "assassin_burst": {6, 12, 4013, 4059, 4065, 4254},
    "assassin_dual": {6, 12, 4013, 4059, 4065, 4254},
    "bard_sonic": {3, 19, 20, 4020, 4021, 4068, 4069, 4075, 4076, 4263, 4264},
    "biolo_acid": {5, 18, 4019, 4071, 4078, 4259},
    "biolo_cannon": {5, 18, 4019, 4071, 4078, 4259},
    "bow_shower": {3, 11, 4012, 4056, 4062, 4257},
    "chaser_dagger": {6, 17, 4018, 4072, 4079, 4260},
    "chaser_magic": {6, 17, 4018, 4072, 4079, 4260},
    "dragon_knight_breath": {1, 7, 4008, 4054, 4060, 4252},
    "dragon_knight_spear": {1, 7, 4008, 4054, 4060, 4252},
    "gunslinger_gatling": {24, 4215, 4306},
    "gunslinger_shotgun": {24, 4215, 4306},
    "hunter_falcon": {3, 11, 4012, 4056, 4062, 4257},
    "hunter_trap": {3, 11, 4012, 4056, 4062, 4257},
    "hyper_novice_magic": {23, 4190, 4307},
    "imperial_guard_cross": {1, 14, 4015, 4066, 4073, 4258},
    "imperial_guard_shield": {1, 14, 4015, 4066, 4073, 4258},
    "mage_fire": {2, 9, 4010, 4055, 4061, 4255},
    "mage_ice": {2, 9, 4010, 4055, 4061, 4255},
    "mage_soul": {2, 9, 4010, 4055, 4061, 4255},
    "meister_mech": {5, 10, 4011, 4058, 4064, 4253},
    "monk_asura": {4, 15, 4016, 4070, 4077, 4262},
    "monk_combo": {4, 15, 4016, 4070, 4077, 4262},
    "ninja_magic": {25, 4211, 4212, 4304, 4305},
    "ninja_melee": {25, 4211, 4212, 4304, 4305},
    "party_tank": {1, 7, 14, 4008, 4015, 4054, 4060, 4066, 4073, 4252, 4258},
    "sage_elemental": {2, 16, 4017, 4067, 4074, 4261},
    "sage_fist": {2, 16, 4017, 4067, 4074, 4261},
    "song_support": {3, 19, 20, 4020, 4021, 4068, 4069, 4075, 4076, 4263, 4264},
    "soul_spirit": {4046, 4049, 4240, 4303},
    "soul_support": {4046, 4049, 4240, 4303},
    "spirit_handler_magic": {4218, 4308},
    "spirit_handler_support": {4218, 4308},
    "taekwon_moon": {4046, 4047, 4239, 4302},
}
RULES = ("attack_skills", "buffs", "party_skills", "combo_skills", "status_cure_skills")
ALL_FILES = sorted(PRESETS.rglob("*.yaml"))


@pytest.fixture(scope="module")
def loader(demo: JsonCatalog) -> FileProfileLoader:
    return FileProfileLoader(PRESETS, None, demo)


def skills_of(profile: LoadedProfile) -> list[tuple[str, int]]:
    found = []
    for rules in RULES:
        for rule in getattr(profile.settings.config, rules):
            for ref in (rule.skill, getattr(rule, "after_skill", None)):
                if ref is not None:
                    id_ = profile.names.id("skill", ref)
                    assert id_ is not None
                    found.append((str(ref), id_))
    return found


PARTY = ("坦克帶隊", "組隊補師", "組隊輸出", "組隊補助")


def test_the_jobs_of_265(loader: FileProfileLoader) -> None:
    assert set(loader.names()) - set(loader.shipped_names()) == set(ROUTES)


def test_the_ready_made_profiles_are_careful(loader: FileProfileLoader) -> None:
    assert set(loader.shipped_names()) == {
        "新手練功",
        "遠程獵人",
        "瞬移找怪",
        "單地圖練功",
        "單地圖打寶",
        "全自動",
        "自動組隊",
        "存錢",
        "收集材料",
        "採藥草",
        *PARTY,
    }
    for name in ("新手練功", "遠程獵人", "瞬移找怪"):
        profile = loader.load(name)
        config, items = profile.settings.config, profile.settings.items
        # They play on until they are stopped; who falls again and again is stopped before that.
        assert (config.mode, config.safety.on_death, config.goal.max_deaths) == ("active", "respawn", 0)
        assert config.goal.max_minutes == 0
        # Limits on spending stand in one place only, 設定.yaml's spending.
        text = (PRESETS / "profiles" / f"{name}.yaml").read_text(encoding="utf-8")
        assert "max_zeny_spent" not in text and "min_zeny_reserve" not in text
        assert config.safety.retry_times > 0
        assert not config.character.name and not config.character.create_if_missing
        assert not config.teleport_search.use_wings
        assert config.town_service.enabled == (name == "遠程獵人")
        if config.town_service.enabled:
            assert (config.town_service.return_weight_pct, config.town_service.resume_weight_pct) == (69, 60)
            assert config.town_service.shop_npc == "izlude_in 57 110"
            assert all(supply.max_price for supply in items.supplies.values() if supply.buy_to)
        # Every place on the map is the profile's own: a place of the packaged map means nothing on another one.
        for key in ("center", "radius", "waypoints", "retreat_point"):
            source = profile.where("config", "lock_map", key)
            assert source is not None and source.file == f"presets/profiles/{name}.yaml"
    assert loader.load("坦克帶隊").training is not None
    for name in PARTY[1:]:
        with pytest.raises(ConfigError, match="leader_name"):
            loader.load(name)


def test_a_profile_of_the_player_comes_before_a_shipped_one(folders: Folders, demo: JsonCatalog) -> None:
    folders.write(
        {
            "presets/profiles/甲/config.yaml": "loot: { max_distance: 7 }\n",
            "presets/profiles/甲/items.yaml": "default_excess: keep\n",
            "presets/profiles/乙/config.yaml": "loot: { max_distance: 8 }\n",
            "profiles/甲/config.yaml": "loot: { max_distance: 9 }\n",
        }
    )
    loader = folders.loader(demo)
    assert loader.names() == ("甲", "預設", "乙")
    own, shipped = loader.load("甲").settings, loader.load("乙")
    # As a whole: what the shipped one says about items is not mixed in.
    assert own.config.loot.max_distance == 9 and own.items.default_excess == "store"
    assert shipped.settings.config.loot.max_distance == 8
    where = shipped.where("config", "loot", "max_distance")
    assert where is not None and where.file == "presets/profiles/乙/config.yaml"


def test_the_default_profile(loader: FileProfileLoader) -> None:
    profile = loader.load(None)
    config = profile.settings.config
    assert config.mode == "observe" and config.includes == ["jobs/bow_ranged.yaml"]
    assert not profile.warnings
    assert not config.town_service.enabled and not config.growth_plan.enabled and not config.party_follow.enabled


@pytest.mark.parametrize("job", sorted(ROUTES))
def test_a_job_loads_without_warnings(loader: FileProfileLoader, job: str) -> None:
    profile = loader.load(job)
    config = profile.settings.config
    assert not profile.warnings, [str(w) for w in profile.warnings]
    assert config.mode == "observe"
    assert all(entry.status == "resolved" for entry in profile.names.entries.values())
    # There is something to do: at least one skill and a combat distance of its own.
    assert skills_of(profile)
    assert profile.sources["config.combat.preferred_distance"].file == f"presets/jobs/{job}.yaml"


@pytest.mark.parametrize("job", sorted(ROUTES))
def test_its_skills_belong_to_the_route(
    loader: FileProfileLoader, folders: Folders, demo: JsonCatalog, job: str
) -> None:
    jobs_of = json.loads((Path(__file__).parent / "skill_jobs.json").read_text(encoding="utf-8"))
    profile = loader.load(job)
    combos = {str(rule.after_skill) for rule in profile.settings.config.combo_skills}
    for name, id_ in skills_of(profile):
        kind, jobs = jobs_of[str(id_)]
        assert ROUTES[job] & set(jobs), f"{name} is no skill of this route"
        # A passive skill can start a combo, but it cannot be used.
        assert kind == "active" or name in combos, f"{name} is passive"


# The third and fourth jobs, the ones that fight monsters which a skill of the first jobs hardly hurts.
LATE = {*range(4054, 4080), 4190, 4211, 4212, 4215, 4218, 4239, 4240, *range(4252, 4265), *range(4302, 4309)}
# What a rule may ask of the monster or of the state of the fight, so that it does not always apply.
PICKY = (
    "monsters",
    "target_races",
    "target_sizes",
    "target_hp_above",
    "target_hp_below",
    "target_status_missing",
    "when_status_active",
    "min_aggressives",
)


# song_support plays for the others and leaves the fighting to them.
@pytest.mark.parametrize(
    "job", sorted(job for job, route in ROUTES.items() if route & set(range(4252, 4309)) and job != "song_support")
)
def test_a_fourth_job_can_fight_one_monster_without_an_element(loader: FileProfileLoader, job: str) -> None:
    """Otherwise only the plain attack or a bolt of the first job is left, and one monster takes minutes."""
    jobs_of = json.loads((Path(__file__).parent / "skill_jobs.json").read_text(encoding="utf-8"))
    profile = loader.load(job)
    left = [
        str(rule.skill)
        for rule in profile.settings.config.attack_skills
        if (rule.min_safe_hits or 1) == 1
        and (not rule.target_elements or "無" in rule.target_elements)
        and not any(getattr(rule, name) for name in PICKY)
        and LATE & set(jobs_of[str(profile.names.id("skill", rule.skill))][1])
    ]
    assert left, "only the plain attack or skills of the first jobs"


@pytest.mark.parametrize("job", sorted(ROUTES))
def test_the_rules_in_comments_work_when_switched_on(folders: Folders, demo: JsonCatalog, job: str) -> None:
    jobs_of = json.loads((Path(__file__).parent / "skill_jobs.json").read_text(encoding="utf-8"))
    text = (PRESETS / f"jobs/{job}.yaml").read_text(encoding="utf-8")
    folders.write({"control/config.yaml": f"includes: [jobs/{job}.yaml]\n", f"jobs/{job}.yaml": switched_on(text)})
    profile = FileProfileLoader(folders.presets, folders.own, demo).load(None)
    assert not profile.warnings, [str(w) for w in profile.warnings]
    for name, id_ in skills_of(profile):
        assert ROUTES[job] & set(jobs_of[str(id_)][1]), name


def test_an_exorcist_heals_the_undead_before_it_turns_them() -> None:
    """Three seconds after Turn Undead no other skill works; Heal wants half a second. Seen live: 11 s per skeleton."""
    rules = YAML(typ="safe").load(PRESETS / "jobs/acolyte_exorcist.yaml")["attack_skills"]
    names = [rule["skill"] for rule in rules if "target_hp_above" not in rule]
    assert names.index("治癒術") < names.index("轉生術")
    # But on those with 20,000 HP a chance of a third to end it at once beats every blow: 66 seconds for each before.
    strong = next(rule for rule in rules if "target_hp_above" in rule)
    assert (strong["skill"], strong["target_hp_above"], strong["target_elements"]) == ("轉生術", 4000, ["不死"])
    assert rules.index(strong) < next(n for n, rule in enumerate(rules) if rule["skill"] == "審判")


def test_baphomet_with_a_local_file(folders: Folders, demo: JsonCatalog) -> None:
    folders.write(
        {
            "profiles/王/config.yaml": (
                "includes: [jobs/bow_ranged.yaml, encounters/baphomet.yaml, encounters/baphomet_local.yaml]\n"
                "lock_map: { map: prt_maze03 }\n"
            ),
            "profiles/王/monsters.yaml": 'rules: { "巴風特 #1039": { policy: attack, teleport: none } }\n',
            "encounters/baphomet_local.yaml": "encounter: { rally_point: [90, 90] }\n",
        }
    )
    profile = FileProfileLoader(PRESETS, folders.own, demo).load("王")
    encounter = profile.settings.config.encounter
    assert encounter and encounter.rally_point == [90, 90] and encounter.boss == "巴風特"
    assert not profile.warnings, [str(w) for w in profile.warnings]
    assert profile.settings.config.danger_casts and profile.settings.config.summon_rules
    assert profile.names.ids("monster", "巴風特") == (1039, 1929)


@pytest.mark.parametrize("job", ["bow_ranged", "biolo", "inquisitor_combo"])
def test_a_snapshot_is_the_same_after_a_round_trip(loader: FileProfileLoader, job: str) -> None:
    profile = loader.load(job)
    again = LoadedProfile.from_snapshot(json.loads(json.dumps(profile.to_snapshot(), ensure_ascii=False)))
    assert again.digest() == profile.digest()
    assert again.settings.monsters == profile.settings.monsters and again.settings.items == profile.settings.items
    assert again.where("config", "attack_skills", 0, "skill") == profile.where("config", "attack_skills", 0, "skill")


def test_number_keys_survive_a_snapshot(folders: Folders) -> None:
    folders.write(
        {
            "control/monsters.yaml": "rules:\n  1063: { policy: ignore }\n",
            "control/items.yaml": "supplies:\n  501: { keep: 5 }\n",
            "control/config.yaml": "goal: { kill_counts: { 1063: 3 } }\n",
        }
    )
    profile = folders.loader().load(None)
    again = LoadedProfile.from_snapshot(json.loads(json.dumps(profile.to_snapshot())))
    assert again.digest() == profile.digest() and again.settings == profile.settings
    assert list(again.settings.monsters.rules) == [1063]


@pytest.mark.parametrize("path", ALL_FILES, ids=lambda p: p.relative_to(PRESETS).as_posix())
def test_files_are_plain_and_point_at_their_schema(path: Path) -> None:
    raw = path.read_bytes()
    assert b"\r" not in raw and not raw.startswith(b"\xef\xbb\xbf") and raw.endswith(b"\n")
    match = re.match(r"# yaml-language-server: \$schema=(\S+)\n", raw.decode("utf-8"))
    assert match
    wanted = {"jobs": "job", "encounters": "encounter", "profiles": "plan", "careers": "settings"}.get(
        path.parent.name, path.stem
    )
    wanted = "plan" if wanted == "player" else wanted
    assert (path.parent / match[1]).resolve() == (schema.SCHEMA_DIR / f"{wanted}.schema.json").resolve()
    assert (path.parent / match[1]).is_file()


@pytest.mark.parametrize(("job", "skill", "level"), [("chaser_dagger", "致命威脅", 6), ("shadow_cross", "迴旋刀刃", 3)])
def test_what_a_third_job_has_just_learnt_does_not_replace_what_does_more(job: str, skill: str, level: int) -> None:
    """Seen live: Fatal Menace of level 1 missed six times in ten, with 2,360 a blow; Back Stab did 5,300. Up to level 5
    it hits less often than a plain blow. And Rolling Cutter of level 1 or 2 (130 %, 210 %) does less than Meteor
    Assault."""
    rules = YAML(typ="safe").load(PRESETS / f"jobs/{job}.yaml")["attack_skills"]
    assert min(rule.get("learned_at_least", 1) for rule in rules if rule["skill"] == skill) == level


def test_a_chaser_strikes_one_alone_with_fatal_menace_once_that_does_more_for_its_sp() -> None:
    """Measured at Base 180 on the same robot of 154,760 HP: Fatal Menace of level 10 took 20.3 % for 46 SP, Back Stab
    5.5 % for 16, both in 0.65 s. With less than 60 % SP it fell back to Back Stab and stood 15 s before each robot.
    Fatal Menace does (1300 + AGI) % x Base / 100, Back Stab 700 % at any level: for each SP they are even at 143."""
    rules = YAML(typ="safe").load(PRESETS / "jobs/chaser_dagger.yaml")["attack_skills"]
    names = [rule["skill"] for rule in rules]
    full = next(i for i, rule in enumerate(rules) if rule.get("learned_at_least") == 10)
    assert rules[full]["skill"] == "致命威脅" and "min_safe_hits" not in rules[full]
    level, agi = rules[full]["base_level_at_least"], 110
    assert (1300 + agi) * level / 100 / 46 == pytest.approx(700 / 16, rel=0.01)
    assert names.index("偷竊") < full < names.index("背刺")
    assert int(rules[full]["sp_above"].rstrip("%")) < int(rules[names.index("背刺")]["sp_above"].rstrip("%"))


@pytest.mark.parametrize("job", ["shadow_cross", "assassin_burst", "assassin_dual"])
def test_an_assassin_spends_its_sp_where_it_does_most(job: str) -> None:
    """In percent of a plain blow for each SP: Rolling Cutter 90 (450 for 5), Meteor Assault 50 for each one that it
    hits (1400 for 28), Cross Impact 54 for one alone (2150 for 40), Dark Claw 7 (500 for 70)."""
    rules = YAML(typ="safe").load(PRESETS / f"jobs/{job}.yaml")["attack_skills"]
    of = {name: [rule for rule in rules if rule["skill"] == name] for name in ("黑暗瞬間", "十字斬", "致命爪痕")}
    (area,), (single,), (claw,) = of.values()
    assert area["min_safe_hits"] == 2 and rules.index(area) < rules.index(single)
    assert claw["target_hp_above"] >= 100_000
    if job == "shadow_cross":
        several, alone = (rule for rule in rules if rule["skill"] == "迴旋刀刃")
        assert (several["min_safe_hits"], alone["min_safe_hits"]) == (2, 1)
        assert rules.index(several) < rules.index(single) < rules.index(alone)
        assert int(single["sp_above"].rstrip("%")) > 2 * int(alone["sp_above"].rstrip("%"))
