"""The four situations of 267 v0.1, each with settings of its own so that no file is needed; also what others share."""

from __future__ import annotations

from collections.abc import Callable, Mapping
from dataclasses import dataclass
from typing import Any

from ro_agent.config.models import Settings
from ro_agent.config.profile import LoadedProfile, NameTable, Resolved
from ro_agent.engine.types import BagItem, SelfState, SkillState, SkillTarget, SourceRef
from ro_agent.sources.mock_world import (
    ARROW,
    BLUE_POTION,
    CONCENTRATION,
    DOUBLE_STRAFE,
    EFST_CONCENTRATION,
    IRON_ARROW,
    WHITE_POTION,
    MockWorld,
    Monster,
)

PORING, LUNATIC, GREEN_PLANT = 1002, 1063, 1080
MAP = "prt_fild08"
CONFIG, JOB, MONSTERS = "設定.yaml", "presets/jobs/bow_ranged.yaml", "presets/control/monsters.yaml"


@dataclass(frozen=True, slots=True)
class Scenario:
    name: str
    description: str
    build: Callable[[Any], None]
    profile: LoadedProfile
    world: type[MockWorld] = MockWorld


# --- settings ----------------------------------------------------------------------------------

_NAMES: dict[tuple[str, int | str], int] = {
    ("item", "白色藥水"): WHITE_POTION,
    ("item", "藍色藥水"): BLUE_POTION,
    ("item", "箭矢"): ARROW,
    ("item", "鐵箭矢"): IRON_ARROW,
    ("monster", "波利"): PORING,
    ("monster", "瘋兔"): LUNATIC,
    ("monster", "綠草"): GREEN_PLANT,
    ("skill", "二連矢"): DOUBLE_STRAFE,
    ("skill", "心神凝聚"): CONCENTRATION,
    ("status", "心神凝聚"): EFST_CONCENTRATION,
}


def demo_profile(
    name: str,
    *,
    names: Mapping[tuple[str, int | str], int] | None = None,
    monsters: Mapping[str, Any] | None = None,
    items: Mapping[str, Any] | None = None,
    **config: Any,
) -> LoadedProfile:
    """``config`` goes over the common one; ``names`` are known besides the common ones."""
    known = {**_NAMES, **(names or {})}
    settings = {
        "config": {
            "mode": "observe",
            "lock_map": {
                "map": MAP,
                "center": [160, 185],
                "radius": [35, 35],
                "waypoints": [[155, 190], [175, 180], [165, 165], [145, 175]],
            },
            "recovery_items": [
                {"item": "白色藥水", "hp_below": "45%", "cooldown_sec": 0.5},
                {"item": "藍色藥水", "sp_below": "10%", "cooldown_sec": 1.0},
            ],
            "combat": {"preferred_distance": 6, "max_distance": 9, "auto_ammo": ["箭矢", "鐵箭矢"]},
            "attack_skills": [
                {"skill": "二連矢", "use_learned_max": True, "sp_above": "20%", "min_sp_after": "20%"},
            ],
            **config,
        },
        "monsters": {
            "ignore_list": ["綠草"],
            "rules": {"波利": {"threat_weight": 0.5}, "瘋兔": {"threat_weight": 0.5}},
            **(monsters or {}),
        },
        "items": dict(items or {}),
    }
    lines = {
        CONFIG: {
            "config": 1,
            "config.mode": 5,
            "config.lock_map": 9,
            "config.lock_map.map": 10,
            "config.lock_map.center": 11,
            "config.lock_map.radius": 12,
            "config.lock_map.waypoints": 13,
            "config.recovery_items": 22,
            "config.recovery_items.0": 23,
            "config.recovery_items.0.hp_below": 24,
            "config.recovery_items.0.cooldown_sec": 25,
            "config.recovery_items.1": 27,
            "config.recovery_items.1.sp_below": 28,
            "config.recovery_items.1.cooldown_sec": 29,
        },
        JOB: {
            "config.combat": 4,
            "config.combat.preferred_distance": 5,
            "config.combat.max_distance": 6,
            "config.combat.auto_ammo": 7,
            "config.buffs.0": 12,
            "config.buffs.0.when_status_missing": 14,
            "config.attack_skills.0": 36,
            "config.attack_skills.0.sp_above": 38,
            "config.attack_skills.0.min_sp_after": 39,
        },
        MONSTERS: {
            "monsters.ignore_list": 6,
            "monsters.ignore_list.0": 7,
            "monsters.rules.波利": 11,
            "monsters.rules.瘋兔": 14,
        },
    }
    return LoadedProfile(
        name=name,
        settings=Settings.model_validate(settings),
        names=NameTable({key: Resolved("resolved", id_, str(key[1])) for key, id_ in known.items()}, "mock-1"),
        sources={path: SourceRef(file, line, 5) for file, paths in lines.items() for path, line in paths.items()},
    )


# --- worlds ------------------------------------------------------------------------------------


def hunter(world: MockWorld, *, hp: int, sp: int, bag: list[tuple[int, str, int, str, int]], ammo: int) -> None:
    world.bag = [
        BagItem(index, item_id, amount, f"{item_id}-0", name, category, weight, equipped=item_id == ammo)
        for index, (item_id, name, amount, category, weight) in enumerate(bag, 2)
    ]
    world.skills = [
        SkillState(DOUBLE_STRAFE, 5, SkillTarget.ENEMY, "二連矢", 12, 0, 0, range_cells=9, cast_ms=0, ready_at_ms=0),
        SkillState(CONCENTRATION, 3, SkillTarget.SELF, "心神凝聚", 35, 0, 0, cast_ms=0, ready_at_ms=0),
    ]
    world.me = SelfState(
        name="示範角色",
        job_id=11,
        job_name="獵人",
        base_level=78,
        job_level=42,
        base_exp=120_000,
        job_exp=80_000,
        hp=hp,
        max_hp=1000,
        sp=sp,
        max_sp=1000,
        ap=0,
        max_ap=0,
        weight=17_200,
        max_weight=40_000,
        zeny=50_000,
        map=MAP,
        cell=(160, 185),
        alive=True,
        sitting=False,
        casting=False,
        spirits=0,
        statuses=(),
        mounts=(),
        weapon_broken=False,
        ammo_item_id=ammo,
    )


WHITE = (WHITE_POTION, "白色藥水", 12, "healing", 150)
BLUE = (BLUE_POTION, "藍色藥水", 5, "healing", 150)
ARROWS = (ARROW, "箭矢", 120, "ammo", 1)


def _low_hp(world: MockWorld) -> None:
    hunter(world, hp=600, sp=210, bag=[WHITE, BLUE, ARROWS], ammo=ARROW)
    poring = world.add(Monster(110, PORING, "波利", (165, 185)))
    world.add(Monster(111, PORING, "波利", (150, 178)))
    # 267 §7: 60% at first, 42% in the third second.
    world.script = [(3_000, lambda w: w.hurt_to(420, poring))]


def _no_arrows(world: MockWorld) -> None:
    arrows = [(ARROW, "箭矢", 3, "ammo", 1), (IRON_ARROW, "鐵箭矢", 4, "ammo", 1)]
    hunter(world, hp=1000, sp=100, bag=[WHITE, BLUE, *arrows], ammo=ARROW)
    for number, cell in enumerate(((165, 185), (156, 180), (163, 191), (170, 178))):
        world.add(Monster(110 + number, PORING, "波利", cell))


def _no_target(world: MockWorld) -> None:
    hunter(world, hp=1000, sp=800, bag=[WHITE, BLUE, ARROWS], ammo=ARROW)
    world.add(Monster(110, GREEN_PLANT, "綠草", (162, 187), hp=5, bite=(0, 0)))
    world.add(Monster(111, LUNATIC, "瘋兔", (168, 182), engaged_by_others=True))
    world.add(Monster(112, PORING, "波利", (152, 181), engaged_by_others=None))


def _manual_takeover(world: MockWorld) -> None:
    hunter(world, hp=900, sp=900, bag=[WHITE, BLUE, ARROWS], ammo=ARROW)
    for number, cell in enumerate(((165, 185), (156, 180), (163, 191))):
        world.add(Monster(110 + number, PORING, "波利", cell, hp=400))
    world.script = [(2_500, lambda w: w.take_over("move", (-1, 0)))]


_BUFF = [{"skill": "心神凝聚", "use_learned_max": True, "sp_above": "25%", "when_status_missing": ["心神凝聚"]}]

ALL: tuple[Scenario, ...] = (
    Scenario("low-hp", "低血量：第 3 秒 HP 從 60% 掉到 42%，要喝水", _low_hp, demo_profile("弓手練功")),
    Scenario("no-arrows", "缺箭：箭矢用完換鐵箭矢，全部用完就暫停", _no_arrows, demo_profile("弓手練功（缺箭）")),
    Scenario(
        "no-target", "無目標：只有不能打的怪，沿路點巡邏", _no_target, demo_profile("弓手練功（找怪）", buffs=_BUFF)
    ),
    Scenario(
        "manual-takeover",
        "手動接管：第 2.5 秒玩家自己走路，立即停手",
        _manual_takeover,
        demo_profile("弓手練功（接管）", buffs=_BUFF),
    ),
)
