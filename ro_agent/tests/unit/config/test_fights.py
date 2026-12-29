"""Every skill that a build is made for is used by the settings of its route, and what they use can be cast there
(docs/2-dev/26-agent/265 §4.6). What is left out on purpose stands here with the reason."""

from __future__ import annotations

import functools
import json
from pathlib import Path
from types import SimpleNamespace
from typing import Any, NamedTuple

from ruamel.yaml import YAML
from settings_folders import PRESETS

from ro_agent.behavior import outfit
from ro_agent.config import routes, towns
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.profile import LoadedProfile
from ro_agent.rules import needs
from ro_agent.rules.gear_styles import STYLES, weapon_of
from ro_agent.rules.gear_table import LINE_OF, SKILL_KINDS
from ro_agent.rules.needs_table import AMMO

BUILDS = PRESETS.parent / "builds"
KINDS: dict[str, tuple[int, str]] = json.loads((Path(__file__).parent / "skill_kinds.json").read_text(encoding="utf-8"))
LISTS = ("buffs", "status_cure_skills", "party_skills", "combo_skills", "attack_skills")

LEFT_OUT_FOR: dict[str, str] = {
    "for others, or for a party": """AB_CANTO AB_CHEAL AB_CLEARANCE AB_CLEMENTIA AB_LAUDAAGNUS AB_LAUDARAMUS
        AB_PRAEFATIO AB_SECRAMENT AL_ANGELUS BA_APPLEIDUN BA_ASSASSINCROSS BA_POEMBRAGI BD_ENCORE CD_ARGUTUS_TELUM
        CD_BENEDICTUM CD_COMPETENTIA CD_DILECTIO_HEAL CD_MEDIALE_VOTUM CD_PRESENS_ACIES CD_REPARATIO DC_FORTUNEKISS
        DC_HUMMING DC_SERVICEFORYOU EM_ACTIVITY_BURN EM_INCREASING_ACTIVITY HP_BASILICA LG_HESPERUSLIT MI_ECHOSONG
        MI_HARMONIZE MI_RUSH_WINDMILL PF_SOULCHANGE PR_GLORIA PR_IMPOSITIO PR_LEXAETERNA PR_SANCTUARY PR_SUFFRAGIUM
        SA_DISPELL SH_BLESSING_OF_MYSTICAL_CREATURES SL_KAIZEL SL_KAUPE SOA_TALISMAN_OF_PROTECTION
        SOA_TALISMAN_OF_WARRIOR SOA_TOTEM_OF_TUTELARY SO_WARMER SP_KAUTE SP_SOULUNITY TR_JAWAII_SERENADE
        TR_MUSICAL_INTERLUDE TR_PRON_MARCH WA_MOONLIT_SERENADE WA_SWING_DANCE WA_SYMPHONY_OF_LOVER WM_GREAT_ECHO
        WM_UNLIMITED_HUMMING_VOICE WS_WEAPONREFINE""",
    "each cast costs hundreds of Zeny, or thousands": """MC_MAMMONITE SU_BUNCHOFSHRIMP WS_CARTTERMINATION
        WS_OVERTHRUSTMAX""",
    "takes something, or a weapon, that no shop sells": """AM_ACIDTERROR AM_DEMONSTRATION BO_ACIDIFIED_ZONE_FIRE
        BO_ACIDIFIED_ZONE_GROUND BO_ACIDIFIED_ZONE_WATER BO_ACIDIFIED_ZONE_WIND BO_WOODENWARRIOR CR_ACIDDEMONSTRATION
        CR_SLIMPITCHER EM_SUMMON_ELEMENTAL_DILUVIO EM_SUMMON_ELEMENTAL_PROCELLA GN_CRAZYWEED GN_DEMONIC_FIRE
        GN_FIRE_EXPANSION GN_HELLS_PLANT GN_SPORE_EXPLOSION GN_THORNS_TRAP GN_WALLOFTHORN GS_GROUNDDRIFT
        NC_COLDSLOWER NC_FLAMELAUNCHER NC_PILEBUNKER NC_SELFDESTRUCTION NJ_HUUMA PF_SPIDERWEB
        RL_D_TAIL RL_H_MINE SA_FLAMELAUNCHER SA_FROSTWEAPON SO_SUMMON_VENTUS SO_WIND_INSIGNIA
        WM_FRIGG_SONG""",
    "makes things and does not fight": "AM_PHARMACY GN_CHANGEMATERIAL GN_MIX_COOKING GN_S_PHARMACY",
    "only out of hiding, or hides us": "AS_GRIMTOOTH KO_YAMIKUMO RA_CAMOUFLAGE RG_RAID",
    "pushes the monsters away, holds them, or carries us off": """CR_SHIELDCHARGE GC_DARKILLUSION KN_SPEARSTAB
        NJ_TATAMIGAESHI PF_SOULBURN RG_INTIMIDATE SO_ARRULLO SO_VACUUM_EXTREME WZ_FROSTNOVA""",
    "a wall or a field, and we do not stand still": "HT_ANKLESNARE SA_LANDPROTECTOR SO_FIREWALK",
    # rathena src/map/skills/*/*.cpp, calculateSkillRatio.
    "hits less than what the same build learns besides": """GC_COUNTERSLASH GC_PHANTOMMENACE GC_VENOMPRESSURE
        GS_BULLSEYE GS_DISARM GS_PIERCINGSHOT GS_TRACKING HW_GRAVITATION HW_MAGICCRASHER
        KN_AUTOCOUNTER KN_SPEARBOOMERANG LG_MOONSLASHER LG_PINPOINTATTACK LG_RAGEBURST LK_HEADCRUSH RA_WUGBITE
        RK_PHANTOMTHRUST SKE_NOON_BLAST SP_SOULCURSE SR_EARTHSHAKER SR_GENTLETOUCH_QUIET SR_WINDMILL
        WL_EARTHSTRAIN WZ_SIGHTRASHER""",
    "for the rifle, which no build of ours holds": """NW_SPIRAL_SHOOTING RL_AM_BLAST RL_HAMMER_OF_GOD
        RL_MASS_SPIRAL""",
    "spends what serves us longer: servants, spheres, spirits, balls that take five casts": """DK_SERVANT_W_DEMOL
        DK_SERVANT_W_PHANTOM EM_ELEMENTAL_BUSTER KO_KAIHOU KO_ZENKAI RL_QD_SHOT WL_RELEASE WL_SUMMONBL WL_SUMMONFB
        WL_SUMMONSTONE WL_SUMMONWB WL_TETRAVORTEX""",
    "cannot be cast by an agent (rules/needs.py), or only while something else is": """SA_AUTOSPELL
        SC_AUTOSHADOWSPELL SC_REPRODUCE SJ_NOVAEXPLOSING
        SJ_STAREMPEROR""",
    "poisons the weapon, and the undead shrug that off": "AS_ENCHANTPOISON",
    "a weapon we do not hold with this build, or a skill that only leads to another": """RA_DETONATOR RA_WUGMASTERY
        SHC_DANCING_KNIFE SO_CLOUD_KILL WS_MELTDOWN""",
}
#: Skills that a build is made for and the settings of its route leave out, and attacks that no settings use at all.
LEFT_OUT = {name: why for why, names in LEFT_OUT_FOR.items() for name in names.split()}


class Fighter(NamedTuple):
    job: int
    build: dict[str, Any]
    route: routes.Route
    profile: LoadedProfile
    learned: frozenset[int]

    def __str__(self) -> str:
        return f"{self.job} {self.build['style']} ({self.route.key})"

    def used(self, *lists: str) -> frozenset[int]:
        config, names = self.profile.settings.config, self.profile.names
        found = [names.id("skill", rule.skill) for name in lists or LISTS for rule in getattr(config, name)]
        return frozenset(skill for skill in found if skill is not None)


@functools.cache
def profile_of(script: str) -> LoadedProfile:
    return FileProfileLoader(PRESETS, None, JsonCatalog.demo()).load(Path(script).stem)


@functools.cache
def fighters() -> tuple[Fighter, ...]:
    """Each build of each job with the route that the agent takes for it."""
    rows = json.loads((PRESETS / "builds.json").read_text(encoding="utf-8"))["jobs"]
    solo = [route for route in routes.read(PRESETS) if route.mode == "solo"]
    found = []
    for file in sorted(BUILDS.glob("*.yaml")):
        for build in YAML(typ="safe").load(file.read_text(encoding="utf-8"))["builds"]:
            steps = {(KINDS[name][0], int(level)) for name, level in map(str.split, build["skills"])}
            jobs = {
                row["ids"][0]
                for row in rows
                for key, style, name, told, _, skills in row["styles"]
                # Without the few that a quest teaches.
                if (key, style, name) == (build["key"], build["style"], build["name"])
                and told.startswith(build["for"])
                and len(taken := {(i, level) for i, level, _ in skills}) + 2 >= len(steps)
                and taken <= steps
            }
            assert jobs, f"{file.name}: {build['jobs']} {build['key']}"
            for job in sorted(jobs):
                mine = [r for r in solo if job in r.jobs and not r.key.startswith(("castaway", "earner"))]
                route = next((r for r in mine if build["style"] in r.styles), None)
                route = route or next((r for r in mine if not r.styles), mine[0])
                learned = frozenset(skill for skill, _ in steps)
                found.append(Fighter(job, build, route, profile_of(route.script), learned))
    return tuple(found)


def test_what_a_build_is_made_for_is_used() -> None:
    missing = {
        f"{name}: {fighter}"
        for fighter in fighters()
        for name in fighter.build["main_skills"]
        if KINDS[name][1] != "passive" and KINDS[name][0] not in fighter.used() and name not in LEFT_OUT
    }
    assert not missing, "\n".join(sorted(missing))


def attacks_of_nobody() -> set[str]:
    learned = frozenset().union(*(fighter.learned for fighter in fighters()))
    used = frozenset().union(*(fighter.used() for fighter in fighters()))
    return {name for name, (skill, kind) in KINDS.items() if kind == "attack" and skill in learned - used}


def test_an_attack_that_is_learned_is_used_by_somebody() -> None:
    assert not (missing := attacks_of_nobody() - LEFT_OUT.keys()), " ".join(sorted(missing))


def test_nothing_is_left_out_that_is_used() -> None:
    main = {
        name
        for fighter in fighters()
        for name in fighter.build["main_skills"]
        if KINDS[name][1] != "passive" and KINDS[name][0] not in fighter.used()
    }
    assert not (stale := LEFT_OUT.keys() - main - attacks_of_nobody()), " ".join(sorted(stale))


def test_no_settings_count_on_what_cannot_be_had() -> None:
    wrong = {
        f"{fighter.route.script}: {fighter.profile.names.label('skill', skill)}: {needs.OUT_OF_REACH[skill]}"
        for fighter in fighters()
        for skill in fighter.used() & needs.OUT_OF_REACH.keys()
    }
    assert not wrong, "\n".join(sorted(wrong))


@functools.cache
def sold() -> frozenset[int]:
    """In the towns that a route has for its home."""
    known = towns.Towns.read(PRESETS).known
    homes = {step.home for fighter in fighters() for step in fighter.route.steps}
    return frozenset(item for home in homes for goods in known[home].shops.values() for item in goods)


# What the monsters leave for these is kept, and without it the rule is passed over (behavior.needs).
AS_LONG_AS_THERE_IS_SOME = {KINDS["SO_SUMMON_VENTUS"][0]}


def test_what_a_skill_uses_up_is_sold() -> None:
    wrong = set()
    for fighter in fighters():
        for skill in fighter.used() & fighter.learned - AS_LONG_AS_THERE_IS_SOME:
            takes = needs.used_by(skill)
            if takes and not takes & sold() and not needs.of(skill).state:
                wrong.add(f"{fighter.route.script}: {fighter.profile.names.label('skill', skill)}: {sorted(takes)}")
    assert not wrong, "\n".join(sorted(wrong))


#: What the skills of a script do to one monster with each SP at their highest level, in per cent of a plain blow
#: (rathena src/map/skills/swordman/*.cpp and HitCount, SpCost of db/re/skill_db.yml; third jobs without Level/100).
WORTH = {
    "dragon_knight": {"RK_SONICWAVE": 127, "RK_WINDCUTTER": 71, "KN_BOWLINGBASH": 45, "SM_BASH": 27},
    "imperial_guard": {"LG_OVERBRAND": 112, "LG_BANISHINGPOINT": 45, "CR_HOLYCROSS": 40, "SM_BASH": 27},
}


#: Who heals the others before all else; and those that were measured both ways, with no difference
#: (docs/2-dev/28-agent-testing/results/careers-final.md §4.4).
HEALERS = {"acolyte_support", "cardinal_party", "acolyte_exorcist", "hyper_novice", "hyper_novice_magic"}


def share_of(share: object) -> float:
    return float(str(share).rstrip("%"))


def test_the_skill_that_does_most_with_the_sp_goes_first() -> None:
    """SP come back so slowly that whatever may be cast at the lowest share of them takes them all: Bowling Bash waited
    for 50 % of the SP, and Bash, half the damage for each SP, for 25 %."""
    for script, worth in WORTH.items():
        profile = profile_of(f"{script}.yaml")
        alone: dict[int, tuple[int, object]] = {}
        for place, rule in enumerate(profile.settings.config.attack_skills):
            skill = profile.names.id("skill", rule.skill)
            if skill is not None and (rule.min_safe_hits or 1) <= 1:
                alone.setdefault(skill, (place, rule.sp_above))
        order = [alone[KINDS[name][0]] for name in sorted(worth, key=lambda name: -worth[name])]
        places = [place for place, _ in order]
        assert places == sorted(places), script
        assert len({str(share) for _, share in order}) == 1, script


def test_what_adds_nothing_to_the_blows_waits_for_spare_sp() -> None:
    """Seen live: among the Jakks under Geffen a swordman gave 28 % of his SP for Endure, 10 of them every 15 seconds,
    which is all that comes back in that time. It only keeps one walking."""
    for script in ("dragon_knight", "dragon_knight_breath", "dragon_knight_spear", "imperial_guard"):
        profile = profile_of(f"{script}.yaml")
        config, endure = profile.settings.config, KINDS["SM_ENDURE"][0]
        waits = next(rule for rule in config.buffs if profile.names.id("skill", rule.skill) == endure)
        attacks = [str(rule.sp_above) for rule in config.attack_skills if rule.sp_above is not None]
        assert float(str(waits.sp_above).rstrip("%")) > min(float(share.rstrip("%")) for share in attacks), script


def test_a_heal_leaves_the_attacks_their_sp() -> None:
    """Seen live: a monk of level 205 felled nothing in a quarter of an hour. Heal had no floor and took every SP that
    came back, 40 at a time for some 700 HP, so that the first attack never saw the 10 % it waits for."""
    heal, looked = KINDS["AL_HEAL"][0], set()
    for path in sorted((PRESETS / "jobs").glob("*.yaml")):
        if path.stem in HEALERS:
            continue
        profile = profile_of(path.name)
        config = profile.settings.config
        floors = [share_of(rule.sp_above) for rule in config.attack_skills if rule.sp_above is not None]
        for rule in config.buffs:
            if profile.names.id("skill", rule.skill) != heal or rule.hp_below is None or rule.only_when_safe:
                continue
            looked.add(path.stem)
            assert rule.sp_above is not None and share_of(rule.sp_above) > min(floors), path.stem
    assert {"monk_asura", "monk_combo", "acolyte_battle"} <= looked


def test_the_weapon_of_the_build_serves_its_main_skills() -> None:
    wrong = set()
    for fighter in fighters():
        styles = STYLES.get(LINE_OF.get(fighter.job, ""), ())
        named = [style for style in styles if style.name == weapon_of(fighter.build["style"], fighter.job)]
        kinds = {kind for style in named or styles for kind in style.kinds}
        for name in fighter.build["main_skills"]:
            wanted = {*SKILL_KINDS.get(KINDS[name][0], ())}
            if wanted and styles and KINDS[name][1] == "attack" and not wanted & kinds:
                wrong.add(f"{fighter}: {name}: {sorted(wanted)}")
    assert not wrong, "\n".join(sorted(wrong))


def in_hand(fighter: Fighter) -> outfit.Fight | None:
    """What the agent wants to hold with everything learned that the build has."""
    config, names = fighter.profile.settings.config, fighter.profile.names
    attacks = [i for rule in config.attack_skills if (i := names.id("skill", rule.skill)) in fighter.learned]
    ammo = fighter.route.steps[-1].ammo
    situation: Any = SimpleNamespace(
        me=SimpleNamespace(job_id=fighter.job, ammo_item_id=ammo[0][0] if ammo else None),
        config=config,
        frame=SimpleNamespace(bag=[], skills=[SimpleNamespace(skill_id=i, level=10) for i in fighter.learned]),
        attack_skills=lambda: [SimpleNamespace(skill_id=i) for i in attacks],
        profile=SimpleNamespace(
            names=names, training=object(), builds={fighter.job: SimpleNamespace(style=fighter.build["style"])}
        ),
    )
    return outfit.fighting(situation)


def test_the_agent_takes_the_weapon_of_its_build_in_hand() -> None:
    """The spear of a crusader whose skills work behind a shield is two-handed when it comes from a shop; a priest that
    hits with the mace was sent for a rod, as it had learned more spells than blows."""
    wrong = set()
    for fighter in fighters():
        named = weapon_of(fighter.build["style"], fighter.job)
        for style in STYLES.get(LINE_OF.get(fighter.job, ""), ()):
            if style.name == named and ((way := in_hand(fighter)) is None or not way.kinds <= {*style.kinds}):
                wrong.add(f"{fighter}: {named}, but {way and sorted(way.kinds)}")
    assert not wrong, "\n".join(sorted(wrong))


def test_the_ammunition_of_its_attacks_is_bought_on_the_way() -> None:
    wrong = set()
    for fighter in fighters():
        attacks = [skill for skill in fighter.used("attack_skills") & fighter.learned if needs.of(skill).ammo]
        for step in fighter.route.steps:
            carried = {AMMO[item] for item, _, _ in step.ammo}
            if carried and attacks and not any({*needs.of(skill).ammo} & carried for skill in attacks):
                wrong.add(f"{fighter} {step.low}: {sorted(carried)}")
        carried = {AMMO[item] for step in fighter.route.steps for item, _, _ in step.ammo}
        for skill in attacks:
            if carried and not {*needs.of(skill).ammo} & carried:
                wrong.add(f"{fighter}: {fighter.profile.names.label('skill', skill)}: {needs.of(skill).ammo}")
    assert not wrong, "\n".join(sorted(wrong))
