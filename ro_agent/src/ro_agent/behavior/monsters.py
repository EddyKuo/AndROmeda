"""Which monsters may be hit at all, and how much each matters (263 §6, 265 §5.3)."""

from __future__ import annotations

from collections.abc import Container, Sequence, Set
from dataclasses import dataclass

from ro_agent.behavior.town.places import same_map
from ro_agent.config.models import MonsterRule, Policy
from ro_agent.config.profile import LoadedProfile
from ro_agent.config.values import Ref
from ro_agent.engine.types import NO_WAY, Cell, Frame, SourceRef, Unit, UnitKind
from ro_agent.rules import pits
from ro_agent.rules.conditions import Check, percent, shown
from ro_agent.rules.geometry import in_polygon, square_distance
from ro_agent.rules.logic import Truth
from ro_agent.rules.looters import LOOTERS
from ro_agent.rules.names import counted, is_one, map_key
from ro_agent.rules.one_a_blow import ONE_A_BLOW

# Threat weight that counts as the most there is (the sample teleport limit in 265 §5.1).
FULL_THREAT = 4.0
UNSURE = "無法確認是不是別人的怪"


@dataclass(frozen=True, slots=True)
class Assessed:
    """A living monster and what the settings say about it."""

    unit: Unit
    label: str
    policy: Policy
    weight: float
    rule: MonsterRule | None
    # Its place in the settings, for the reason shown.
    source: SourceRef | None
    # Hitting it, even by an area skill, is refused. None: it may be hit.
    forbidden: str | None
    # Not wanted as a target now, though it may be hit. None: a target.
    passed_over: str | None
    # Not to be woken up either, so no area skill on it: forbidden, or we are not strong enough yet.
    leave_alone: str | None
    # A target as soon as it is known that nobody else is on it: that takes a moment when it comes into sight.
    soon: bool
    # Cells to walk, or in a straight line while the path is not known. None: our cell is not known.
    distance: int | None
    # A plant that has what is gathered.
    gathered: bool = False

    @property
    def wanted(self) -> bool:
        return self.forbidden is None and self.passed_over is None


def assess(
    frame: Frame,
    profile: LoadedProfile,
    given_up: dict[str, str],
    struck: Container[str] = (),
    nobodys: Container[str] = (),
    plants: Container[int | None] = (),
) -> list[Assessed]:
    """``struck``: those that our blows have reached. ``nobodys``: hurt, and nobody is there who fights them.
    ``plants``: the kinds that have what is gathered (town.stock)."""
    found = [
        _assess_one(
            unit,
            frame,
            profile,
            given_up.get(unit.key),
            unit.key in struck,
            unit.key in nobodys,
            unit.class_id in plants,
        )
        for unit in frame.units
        if unit.kind is UnitKind.MONSTER and unit.alive
    ]
    if not any(a.wanted for a in found):
        # Given up, but it stands here and beats us and there is nobody else to fight: better a poor chance than none.
        found = [
            _assess_one(a.unit, frame, profile, None, a.unit.key in struck) if _beats_us(a, given_up) else a
            for a in found
        ]
    return sorted(found, key=lambda a: key_order(a.unit.key))


def _beats_us(monster: Assessed, given_up: dict[str, str]) -> bool:
    unit = monster.unit
    return unit.key in given_up and unit.attacking_us is True and monster.distance is not None and monster.distance <= 1


def key_order(key: str) -> tuple[tuple[int, ...], str]:
    """ "50:79" sorts by number, so the order does not depend on how many digits there are."""
    parts = key.split(":")
    return (tuple(int(p) for p in parts) if all(p.isdigit() for p in parts) else (), key)


def _assess_one(
    unit: Unit,
    frame: Frame,
    profile: LoadedProfile,
    given_up: str | None,
    struck: bool,
    nobodys: bool = False,
    gathered: bool = False,
) -> Assessed:
    monsters = profile.settings.monsters
    label = unit.name or (f"不認得的魔物（#{unit.class_id}）" if unit.class_id is not None else "不明魔物")
    ref, rule, rule_known = _rule_of(unit, profile)
    policy: Policy = rule.policy if rule and rule.policy else "attack" if gathered else monsters.default_policy
    weight = rule.threat_weight if rule and rule.threat_weight is not None else monsters.default_threat_weight
    rule_source = profile.where("monsters", "rules", ref) if ref is not None else None
    forbidden, source = _forbidden(unit, policy, rule_known, rule_source, profile, struck, gathered)
    if forbidden == UNSURE and (nobodys or _nobodys(unit, frame)):
        forbidden = source = None
    me = frame.self.cell
    distance = (
        None if me is None else (unit.path_cells if unit.path_cells is not None else square_distance(me, unit.cell))
    )
    passed_over = None
    if forbidden is None:
        passed_over, source = given_up, rule_source
        if passed_over is None:
            passed_over, source = _passed_over(unit, distance, frame, profile, rule, rule_source, gathered)
    leave_alone = forbidden or _too_early(unit, frame, rule)
    soon = (
        forbidden == UNSURE
        and given_up is None
        and _passed_over(unit, distance, frame, profile, rule, rule_source)[0] is None
    )
    return Assessed(
        unit, label, policy, weight, rule, source, forbidden, passed_over, leave_alone, soon, distance, gathered
    )


def _rule_of(unit: Unit, profile: LoadedProfile) -> tuple[Ref | None, MonsterRule | None, bool]:
    """The rule for this monster. The last value is False when a name could not be compared with it."""
    names, rules = profile.names, profile.settings.monsters.rules
    refs = list(rules)
    index = names.narrowest("monster", refs, unit.class_id)
    if index is not None:
        return refs[index], rules[refs[index]], True
    known = unit.class_id is not None
    return None, None, known and all(is_one(names, "monster", ref, unit.class_id) is not None for ref in refs)


def _forbidden(
    unit: Unit,
    policy: Policy,
    rule_known: bool,
    rule_source: SourceRef | None,
    profile: LoadedProfile,
    struck: bool,
    gathered: bool,
) -> tuple[str | None, SourceRef | None]:
    names, monsters, area = profile.names, profile.settings.monsters, profile.settings.config.lock_map
    unsure: tuple[str, SourceRef | None] | None = None
    for index, ref in enumerate(monsters.ignore_list):
        match = is_one(names, "monster", ref, unit.class_id)
        where = profile.where("monsters", "ignore_list", index)
        if match and gathered and where is not None and where.file.startswith("presets/"):
            # That ban is only there because most plants are not worth the blows.
            continue
        if match:
            return "在禁打名單內", where
        if match is None and unsure is None:
            unsure = f"無法確認是不是禁打名單的「{names.label('monster', ref)}」", where
    if unsure is not None:
        return unsure
    if not rule_known:
        return "種類不明，無法核對怪物規則", profile.where("monsters", "rules")
    if policy == "ignore":
        return "設定為不打", rule_source or profile.where("monsters", "default_policy")
    respect = profile.where("config", "lock_map", "respect_other_parties")
    if unit.engaged_by_others and area.respect_other_parties:
        return "別人正在打", respect
    if not unit.attacking_us and not struck:
        # The game forgets who struck us after ten seconds. Frozen or walled off, one with a tenth of its HP left was
        # let go.
        if policy == "retaliate":
            return "設定為只反擊，牠還沒攻擊", rule_source or profile.where("monsters", "default_policy")
        if area.attack_mode != "active":
            why = "攻擊模式為不打怪" if area.attack_mode == "none" else "攻擊模式為只反擊"
            return why, profile.where("config", "lock_map", "attack_mode")
    elif area.attack_mode == "none":
        return "攻擊模式為不打怪", profile.where("config", "lock_map", "attack_mode")
    if unit.engaged_by_others is None and area.respect_other_parties:
        # Last, so that whoever hears this knows that nothing else is against it.
        return UNSURE, respect
    return None, None


def _nobodys(unit: Unit, frame: Frame) -> bool:
    """A herb that somebody has begun with and left. Seen live: a man in ice had 71 of his 100 HP left, by our own
    arrows of a minute ago, and was not touched again, for the client no longer knew whose they had been."""
    others = (other for other in frame.units if other.kind is UnitKind.PLAYER)
    return unit.class_id in ONE_A_BLOW and not any(others)


def _passed_over(
    unit: Unit,
    distance: int | None,
    frame: Frame,
    profile: LoadedProfile,
    rule: MonsterRule | None,
    rule_source: SourceRef | None,
    gathered: bool = False,
) -> tuple[str | None, SourceRef | None]:
    area = profile.settings.config.lock_map
    me = frame.self
    if distance is None or me.cell is None:
        return "自己的位置未知", None
    if (outside := outside_area(unit.cell, profile, me.map)) is not None:
        return outside.text, profile.where("config", "lock_map", outside.name)
    # A plant does not run, so the way to it may be as long as the way round a wall.
    most = round(area.max_chase_cells * (area.detour_times if gathered else 1))
    if distance > most:
        far = f"距離 {distance} 格，超過追擊上限 {most} 格"
        why = "沒有路可以走到牠那裡" if distance == NO_WAY else far
        return why, profile.where("config", "lock_map", "max_chase_cells")
    ranged = profile.settings.config.combat.preferred_distance > 1 and square_distance(me.cell, unit.cell) > 1
    if ranged and area.check_line_of_sight and unit.in_sight_line is not True:
        why = "射線未知" if unit.in_sight_line is None else "射線被擋住"
        return why, profile.where("config", "lock_map", "check_line_of_sight")
    early = _too_early(unit, frame, rule)
    return early, None if early is None else rule_source


def _too_early(unit: Unit, frame: Frame, rule: MonsterRule | None) -> str | None:
    """Only about picking a fight: one that already hits us is fought back."""
    if rule is None or unit.attacking_us:
        return None
    return next((text for value, text in _not_ready(rule, frame) if value is not True), None)


def _not_ready(rule: MonsterRule, frame: Frame) -> list[tuple[Truth, str]]:
    me = frame.self
    checks: list[tuple[Truth, str]] = []
    if rule.min_base_level is not None:
        value = None if me.base_level is None else me.base_level >= rule.min_base_level
        checks.append(
            (value, f"Base {'未知' if me.base_level is None else me.base_level}，要 {rule.min_base_level} 以上才打")
        )
    for label, limit, now, maximum in (
        ("HP", rule.min_hp, me.hp, me.max_hp),
        ("SP", rule.min_sp, me.sp, me.max_sp),
    ):
        if limit is not None:
            low = limit.below(now, maximum)
            text = f"{label} {shown(now, maximum, limit)}，要 {limit} 以上才打"
            checks.append((None if low is None else not low, text))
    return checks


def on_lock_map(here: str | None, profile: LoadedProfile) -> bool:
    """The cells of the settings are cells of the hunting map. Not known to be on another one counts as on it."""
    wanted = profile.settings.config.lock_map.map
    return wanted is None or here is None or same_map(profile.names, here, wanted)


def on_fight_map(here: str | None, profile: LoadedProfile) -> bool:
    """Whether the encounter's rules, and its rally point, are for this map."""
    encounter = profile.settings.config.encounter
    if encounter is None:
        return False
    if not encounter.allow_maps:
        return on_lock_map(here, profile)
    return any(same_map(profile.names, here, ref) for ref in encounter.allow_maps)


def rally_cell(here: str | None, profile: LoadedProfile) -> Cell | None:
    encounter = profile.settings.config.encounter
    if encounter is None or encounter.rally_point is None or not on_fight_map(here, profile):
        return None
    return encounter.rally_point[0], encounter.rally_point[1]


def outside_area(cell: Cell, profile: LoadedProfile, here: str | None) -> Check | None:
    """None when the cell is inside the hunting ground; the name of the setting it breaks otherwise."""
    area = profile.settings.config.lock_map
    if not on_lock_map(here, profile):
        return None
    # Who flies on to look for monsters has the whole map as the hunting ground.
    limited = not profile.settings.config.teleport_search.enabled
    if limited and area.polygon and not in_polygon(cell, area.polygon):
        return Check("polygon", False, "在活動範圍外")
    if limited and area.center and area.radius:
        if any(abs(cell[i] - area.center[i]) > area.radius[i] for i in (0, 1)):
            return Check("radius", False, "在活動範圍外")
    if in_avoid_zone(cell, profile, here):
        return Check("avoid_zones", False, "在禁入區內")
    return None


def in_avoid_zone(cell: Cell, profile: LoadedProfile, here: str | None) -> bool:
    """What the settings bar, and the gates with a hole in the floor that nobody comes out of."""
    zones = profile.settings.config.lock_map.avoid_zones
    return pits.in_a_gate(map_key(here), cell) or (
        bool(zones)
        and on_lock_map(here, profile)
        and any(square_distance(cell, (zone.center[0], zone.center[1])) <= zone.radius for zone in zones)
    )


def is_safe(monsters: Sequence[Assessed], on_us: Set[str], close_cells: int) -> bool:
    """Nothing hits us, and nothing that is to be cleared first is close (``lock_map.close_cells``)."""
    return not any(
        a.unit.key in on_us or (a.policy == "aggressive_first" and a.distance is not None and a.distance <= close_cells)
        for a in monsters
    )


def score(one: Assessed, all_of_them: Sequence[Assessed], profile: LoadedProfile, kills: dict[str, int]) -> float:
    """263 §6.2: 40 liking + 30 threat + 15 task + 15 quick - 25 path - 35 pulling more, each part 0 to 1."""
    settings = profile.settings
    unit = one.unit
    threat = min(1.0, 0.5 + one.weight / FULL_THREAT) if unit.attacking_us else 0.0
    quick = 1 - unit.hp / unit.max_hp if unit.hp is not None and unit.max_hp else 0.0
    path = min(1.0, (one.distance or 0) / max(1, settings.config.lock_map.max_chase_cells))
    near = sum(
        1
        for other in all_of_them
        if other is not one and not other.unit.attacking_us and square_distance(other.unit.cell, unit.cell) <= 3
    )
    pull = min(1.0, near / max(1, settings.config.lock_map.max_hostiles))
    task = 1.0 if one.gathered else _task(unit, profile, kills)
    total = 40 * _liking(one, profile) + 30 * threat + 15 * task + 15 * quick
    return round(total - 25 * path - 35 * pull, 3)


def _liking(one: Assessed, profile: LoadedProfile) -> float:
    if one.policy == "aggressive_first":
        return 1.0
    if profile.settings.monsters.attack_looters and one.unit.class_id in LOOTERS:
        return 1.0
    order = profile.settings.monsters.priority_order
    if not order:
        return 0.5
    index = profile.names.narrowest("monster", order, one.unit.class_id)
    if index is None:
        index = order.index("@others") if "@others" in order else len(order)
    return 1 - index / len(order)


def _task(unit: Unit, profile: LoadedProfile, kills: dict[str, int]) -> float:
    """1.0 while a kill goal still needs this one."""
    names, goals = profile.names, profile.settings.config.goal.kill_counts
    needed = any(
        is_one(names, "monster", ref, unit.class_id) and counted(names, "monster", "kills:", ref, kills) < wanted
        for ref, wanted in goals.items()
    )
    return 1.0 if needed else 0.0


def describe(one: Assessed) -> str:
    """ "波利（距離 5 格，HP 未知）"."""
    far = "未知" if one.distance is None else f"{one.distance} 格"
    return f"{one.label}（距離 {far}，HP {percent(one.unit.hp, one.unit.max_hp)}）"
