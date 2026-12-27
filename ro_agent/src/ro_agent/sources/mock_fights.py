"""Situations for what one map asks for: flying, dying, friends, a boss, skills that will not go off, upkeep."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

from ro_agent.engine.types import BagItem, HelperState, PetState, SkillState, SkillTarget
from ro_agent.sources.mock_boss import KYRIE, STORM_GUST, Boss, Spell
from ro_agent.sources.mock_party import BLESSING, EFST_BLESSING, HEAL, REVIVE, Friend, Party
from ro_agent.sources.mock_scenarios import (
    ARROWS,
    BLUE,
    LUNATIC,
    MAP,
    PORING,
    WHITE,
    Scenario,
    demo_profile,
    hunter,
)
from ro_agent.sources.mock_upkeep import Upkeep
from ro_agent.sources.mock_world import (
    ARROW,
    BLUE_POTION,
    DOUBLE_STRAFE,
    FLY_WING,
    TELEPORT,
    WHITE_POTION,
    MockWorld,
    Monster,
)

KNIGHT, PRIEST, HUNTER = 7, 8, 11
BAPHOMET, BAPHOMET_JR = 1039, 1101
APPLE_JUICE, PET_FOOD, JUNK, BLUE_GEMSTONE = 531, 537, 909, 717
NEXT_MAP = "prt_fild07"

NAMES: dict[tuple[str, int | str], int] = {
    ("skill", "瞬間移動"): TELEPORT,
    ("skill", "治癒術"): HEAL,
    ("skill", "復活術"): REVIVE,
    ("skill", "天使之賜福"): BLESSING,
    ("skill", "霸邪之陣"): KYRIE,
    ("skill", "暴風雪"): STORM_GUST,
    ("status", "天使之賜福"): EFST_BLESSING,
    ("item", "蒼蠅翅膀"): FLY_WING,
    ("item", "蘋果汁"): APPLE_JUICE,
    ("item", "寵物飼料"): PET_FOOD,
    ("monster", "巴風特"): BAPHOMET,
    ("monster", "小巴風特"): BAPHOMET_JR,
}


def _spell(skill_id: int, name: str, target: SkillTarget, sp: int, level: int = 5) -> SkillState:
    return SkillState(skill_id, level, target, name, sp, 0, 0, range_cells=9, cast_ms=0, ready_at_ms=0)


def _start(world: MockWorld, *more: tuple[int, str, int, str, int], hp: int = 1000, sp: int = 1000) -> None:
    hunter(world, hp=hp, sp=sp, bag=[WHITE, BLUE, ARROWS, *more], ammo=ARROW)


def _crowd(world: MockWorld, *, bite: tuple[int, int], angry_at_ms: int) -> None:
    for number, cell in enumerate(((165, 185), (156, 181), (163, 190), (157, 189))):
        world.add(Monster(110 + number, LUNATIC, "瘋兔", cell, hp=400, bite=bite))

    def anger(w: MockWorld) -> None:
        for monster in w.monsters:
            monster.angry = True

    world.script = [(angry_at_ms, anger)]
    world.respawn = False


# --- flying and dying --------------------------------------------------------------------------


def _surrounded(world: MockWorld) -> None:
    # Enough SP for one flight with the skill, then a wing.
    _start(world, (FLY_WING, "蒼蠅翅膀", 2, "usable", 5), sp=15)
    world.bag = [stack for stack in world.bag if stack.item_id != BLUE_POTION]
    world.skills.append(_spell(TELEPORT, "瞬間移動", SkillTarget.SELF, 10, 2))
    _crowd(world, bite=(6, 12), angry_at_ms=1_000)
    world.script.append((9_000, world.script[0][1]))


def _death(world: MockWorld) -> None:
    _start(world)
    _crowd(world, bite=(500, 600), angry_at_ms=1_000)


# --- friends -----------------------------------------------------------------------------------


def _support_book(world: MockWorld) -> None:
    world.skills += [
        _spell(HEAL, "治癒術", SkillTarget.FRIEND, 40),
        _spell(REVIVE, "復活術", SkillTarget.FRIEND, 60, 3),
        _spell(BLESSING, "天使之賜福", SkillTarget.FRIEND, 60),
    ]


def _party_world(world: MockWorld) -> Party:
    _start(world, (BLUE_GEMSTONE, "藍色魔力礦石", 10, "material", 3))  # for the raising
    _support_book(world)
    party = Party(
        [
            Friend(1, "隊長", KNIGHT, (163, 185), MAP, leader=True, fights=True),
            Friend(2, "小補", PRIEST, (158, 187), MAP),
        ]
    )
    world.extras.append(party)
    world.sight = 14
    return party


def _friends(world: MockWorld) -> None:
    party = _party_world(world)
    leader, healer = party.friends
    leader.hp, healer.hp = 550, 80
    world.add(Monster(110, LUNATIC, "瘋兔", (162, 189), hp=300, bite=(20, 30), prey=healer.key))
    world.add(Monster(111, PORING, "波利", (166, 185), hp=300))

    def walk(w: MockWorld) -> None:
        leader.goal = (185, 185)

    world.script = [(12_000, walk)]


def _leader_gone(world: MockWorld) -> None:
    party = _party_world(world)
    leader = party.friends[0]

    def leave(w: MockWorld) -> None:
        leader.map, leader.cell = NEXT_MAP, (160, 188)

    def vanish(w: MockWorld) -> None:
        leader.online = False

    world.script = [(3_000, leave), (12_000, vanish)]


# --- a boss ------------------------------------------------------------------------------------


def _boss_world(world: MockWorld, *spells: Spell) -> tuple[Boss, Party]:
    _start(world)
    world.skills.append(_spell(KYRIE, "霸邪之陣", SkillTarget.FRIEND, 30))
    world.sight, world.respawn = 14, False
    monster = world.add(Monster(110, BAPHOMET, "巴風特", (167, 185), hp=4_000, bite=(20, 40)))
    boss = Boss(monster, list(spells))
    party = Party(
        [
            Friend(1, "坦克", KNIGHT, (166, 186), MAP, hp=9_000, max_hp=9_000, fights=True),
            Friend(2, "小補", PRIEST, (158, 187), MAP),
        ]
    )
    monster.prey = party.friends[0].key
    world.extras += [boss, party]
    return boss, party


def _boss(world: MockWorld) -> None:
    # The first leaves time to walk out, the second does not.
    _, party = _boss_world(world, Spell(3_000, 4_000), Spell(12_000, 700))
    small = Monster(120, BAPHOMET_JR, "小巴風特", (155, 192), hp=150, bite=(10, 15), prey=party.friends[1].key)

    def join(w: MockWorld) -> None:
        w.add(small)

    world.script = [(1_500, join)]


def _boss_vanishes(world: MockWorld) -> None:
    boss, _ = _boss_world(world)
    world.script = [(4_000, lambda w: boss.slip_away(w, (185, 200)))]


def _healer_down(world: MockWorld) -> None:
    _, party = _boss_world(world)
    healer = party.friends[1]

    def fall(w: MockWorld) -> None:
        healer.hp = 0

    def rise(w: MockWorld) -> None:
        healer.hp = 500

    world.script = [(3_000, fall), (15_000, rise), (25_000, fall)]


# --- skills that will not go off ------------------------------------------------------------------


def _skills(world: MockWorld) -> None:
    _start(world, sp=290)
    world.skills[0] = replace(world.skills[0], sp_cost=30)
    world.skills[1] = replace(world.skills[1], level=0, upgradable=True)
    world.delays = {DOUBLE_STRAFE: (3_000, 1_000)}
    for number, cell in enumerate(((165, 185), (156, 180), (163, 191))):
        world.add(Monster(110 + number, PORING, "波利", cell, hp=300))


# --- upkeep ------------------------------------------------------------------------------------


def _upkeep(world: MockWorld) -> None:
    _start(
        world,
        (APPLE_JUICE, "蘋果汁", 3, "usable", 4),
        (PET_FOOD, "寵物飼料", 5, "usable", 1),
        (JUNK, "傑勒比結晶", 300, "material", 10),
    )
    world.bag[0] = replace(world.bag[0], amount=2)
    world.skills[0] = replace(world.skills[0], level=3, upgradable=True)
    stats = {"str": (1, 0, 2), "agi": (30, 5, 4), "dex": (40, 8, 5)}
    world.me = replace(world.me, stats=stats, status_points=14, skill_points=2, weight=20_000)
    potions = BagItem(1, WHITE_POTION, 200, f"{WHITE_POTION}-0", "白色藥水", "healing", 150)
    world.extras.append(
        Upkeep(
            pet=PetState("波利", 27, 500, APPLE_JUICE),
            homunculus=HelperState("700:1", "莉芙", 20, 900, 1000, 200, 200, True, False, PET_FOOD),
            cart=[potions],
        )
    )
    world.add(Monster(110, PORING, "波利", (172, 192)))


# --- the list ----------------------------------------------------------------------------------

_FLY: dict[str, Any] = {"teleport_auto": {"enabled": True, "min_threat_weight": 1.5}}
_HELP: dict[str, Any] = {
    "party_skills": [
        {"skill": "復活術", "target_dead": True, "only_when_safe": True},
        {"skill": "治癒術", "target_hp_below": "65%", "sp_above": "10%"},
        {"skill": "天使之賜福", "target_status_missing": ["天使之賜福"], "sp_above": "30%"},
    ],
    "party_follow": {
        "enabled": True,
        "leader_name": "隊長",
        "protect_members": ["小補"],
        "lost_leader_wait_sec": 5,
    },
}
_BOSS: dict[str, Any] = {
    "lock_map": {"map": MAP, "waypoints": [[175, 195], [160, 185]]},
    "encounter": {"boss": "巴風特", "allow_maps": [MAP], "rally_point": [140, 185]},
    "summon_rules": [{"monsters": ["小巴風特"], "when_threatening_support": True, "override_priority": "highest"}],
    "danger_casts": [{"skills": ["暴風雪"], "response": "evade_or_defend", "defend_skills": ["霸邪之陣"]}],
}
_UPKEEP: dict[str, Any] = {
    "companions": {
        "pet": {"auto_feed": True, "feed_hunger_below": 25},
        "homunculus": {"auto_feed": True, "feed_hunger_below": 18},
    },
    "growth_plan": {
        "enabled": True,
        "stat_targets": [{"stat": "dex", "until": 42}, {"stat": "agi", "until": 60}],
        "skill_targets": [{"skill": "二連矢", "level": 5}],
    },
}
_CART = {
    "cart": {
        "enabled": True,
        "refill_to_bag": {"白色藥水": {"bag_min": 5, "bag_keep": 20}},
        "put_loot_when_bag_weight_above": 48,
    }
}


def _profile(name: str, **more: Any) -> Any:
    return demo_profile(name, names=NAMES, **more)


FIGHTS: tuple[Scenario, ...] = (
    Scenario("surrounded", "被圍：先用瞬間移動，SP 不夠再用蒼蠅翅膀", _surrounded, _profile("被圍就飛", **_FLY)),
    Scenario("death", "死亡：回儲存點復活後走回練功圖", _death, _profile("死亡後續行", safety={"on_death": "respawn"})),
    Scenario("party", "隊伍：補血、祝福、保護補師、跟隨隊長", _friends, _profile("隊伍輔助", **_HELP)),
    Scenario("leader-gone", "隊長換圖後離線：跟過去，等不到就暫停", _leader_gone, _profile("跟隨隊長", **_HELP)),
    Scenario("boss", "打王：走出暴風雪，來不及就防禦，先清小怪", _boss, _profile("巴風特團", **_BOSS)),
    Scenario("boss-vanishes", "王瞬移：到最後看到的地方找", _boss_vanishes, _profile("巴風特團（找王）", **_BOSS)),
    Scenario("healer-down", "補師倒下：退到集合點重整", _healer_down, _profile("巴風特團（重整）", **_BOSS)),
    Scenario(
        "skills",
        "技能放不出來：未學、冷卻中、SP 不足時改用普攻",
        _skills,
        _profile("技能條件", buffs=[{"skill": "心神凝聚", "when_status_missing": ["心神凝聚"]}]),
    ),
    Scenario("upkeep", "照料：餵寵物、手推車補給、配點", _upkeep, _profile("照料", items=_CART, **_UPKEEP)),
)
