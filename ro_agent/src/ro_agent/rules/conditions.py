"""Checks the conditions of one rule and says, in Traditional Chinese, which one stands in the way (265 §4.2).

The conditions written in a rule must all be True. One that is False or None (cannot be told) stops the rule.
"""

from __future__ import annotations

from collections.abc import Iterator, Mapping
from dataclasses import dataclass, field

from ro_agent.config.models import Conditions, OwnConditions, RecoveryItem, SkillRule
from ro_agent.config.profile import LoadedProfile, NameTable
from ro_agent.config.values import Amount
from ro_agent.engine.types import Frame, SkillState, SourceRef, Unit
from ro_agent.rules.geometry import square_distance
from ro_agent.rules.logic import Truth, all_of, negate
from ro_agent.rules.names import has_status, is_any, labels
from ro_agent.rules.resources import Reservations
from ro_agent.rules.roles import canonical

RESOURCE_LABELS = {"hp": "HP", "sp": "SP", "ap": "AP", "zeny": "Zeny"}


@dataclass(frozen=True, slots=True)
class Hits:
    """What an area skill would hit at its best place."""

    safe: int
    # A monster that must not be hit; the skill is refused then.
    forbidden: str | None = None


@dataclass(frozen=True, slots=True)
class Facts:
    """Everything a rule may ask about."""

    frame: Frame
    names: NameTable
    reservations: Reservations = field(default_factory=Reservations)
    target: Unit | None = None
    skill: SkillState | None = None
    # What firing the rule costs, by resource.
    cost: Mapping[str, int | None] = field(default_factory=dict)
    # What must be left for emergencies, by resource, whatever the rule says.
    rescue: Mapping[str, int] = field(default_factory=dict)
    hits: Hits | None = None
    aggressives: int = 0
    # There is something to strike, or it strikes us.
    fighting: bool = False
    # Nothing dangerous close by.
    safe: Truth = None
    # When this rule was last used; None: never.
    last_used_ms: int | None = None
    # What the target is in the party for; None: not known.
    role: str | None = None


@dataclass(frozen=True, slots=True)
class Check:
    """One condition: ``name`` is its key in the settings."""

    name: str
    value: Truth
    # Why it does not hold; only read when it is not True.
    text: str


@dataclass(frozen=True, slots=True)
class Verdict:
    value: Truth
    reason: str = ""
    source: SourceRef | None = None

    @property
    def fires(self) -> bool:
        return self.value is True


def judge(checks: Iterator[Check], profile: LoadedProfile, *path: str | int) -> Verdict:
    """All together. The reason is the first False one, else the first that cannot be told."""
    seen = list(checks)
    value = all_of(check.value for check in seen)
    if value is True:
        return Verdict(True)
    blocking = next(check for check in seen if check.value is value)
    return Verdict(value, blocking.text, profile.where(*path, blocking.name))


def percent(current: int | None, maximum: int | None) -> str:
    if current is None:
        return "未知"
    return f"{current * 100 // maximum}%" if maximum else str(current)


def shown(current: int | None, maximum: int | None, limit: Amount) -> str:
    """The current value the way the limit is written: 42% beside 45%, 420 beside 500."""
    if current is None:
        return "未知"
    if not limit.percent:
        return f"{current:,}"
    return percent(current, maximum) if maximum else "未知（上限不明）"


def check_conditions(rule: Conditions, facts: Facts) -> Iterator[Check]:
    yield from _own_resources(rule, facts)
    yield from _left_over(rule, facts)
    yield from _own_state(rule, facts)
    yield from _around(rule, facts)
    yield from _hits(rule, facts)
    yield from _target(rule, facts)
    yield from _timing(rule.cooldown_sec, facts)
    if rule.max_cast_sec is not None:
        # Only the server knows how long a cast takes, and says so when it begins: not to try would be never to know.
        cast = (facts.skill.cast_ms if facts.skill else None) or 0
        text = f"詠唱要 {cast / 1000:g} 秒，超過 {rule.max_cast_sec:g} 秒"
        yield Check("max_cast_sec", cast <= rule.max_cast_sec * 1000, text)


def check_recovery(rule: RecoveryItem, facts: Facts) -> Iterator[Check]:
    """The part of a recovery item that asks whether it is wanted, not whether it can be had."""
    me = facts.frame.self
    yield from _own_resources(rule, facts)
    if rule.ap_below is not None:
        yield _below("ap_below", "AP", rule.ap_below, me.ap, me.max_ap)
    yield from _own_state(rule, facts)
    yield from _around(rule, facts)
    if not (is_refill(rule) or rule.when_status_active or rule.when_status_missing):
        yield Check("item", False, "沒有寫使用條件")


def is_refill(rule: RecoveryItem) -> bool:
    return bool(rule.hp_below or rule.sp_below or rule.ap_below)


def keeps_up(rule: RecoveryItem) -> bool:
    """For a status that is to stay on: such a one is taken when nothing is more urgent (behavior.boosts)."""
    return bool(rule.when_status_missing) and not is_refill(rule) and not rule.when_status_active


def _below(key: str, label: str, limit: Amount, now: int | None, maximum: int | None) -> Check:
    value = limit.below(now, maximum)
    seen = shown(now, maximum, limit)
    return Check(key, value, f"{label} {seen}，沒有低於 {limit}" if value is False else f"{label} 或上限未知")


def _above(key: str, label: str, limit: Amount, now: int | None, maximum: int | None) -> Check:
    value = limit.above(now, maximum)
    seen = shown(now, maximum, limit)
    return Check(key, value, f"{label} {seen}，沒有高於 {limit}" if value is False else f"{label} 或上限未知")


def _status_active(refs: list[str | int], facts: Facts) -> Check:
    value = has_status(facts.names, refs, facts.frame.self.statuses)
    text = labels(facts.names, "status", refs)
    return Check("when_status_active", value, f"沒有{text}狀態" if value is False else f"無法確認是否有{text}狀態")


def _own_resources(rule: OwnConditions, facts: Facts) -> Iterator[Check]:
    me = facts.frame.self
    if rule.hp_below is not None:
        yield _below("hp_below", "HP", rule.hp_below, me.hp, me.max_hp)
    if rule.hp_above is not None:
        yield _above("hp_above", "HP", rule.hp_above, me.hp, me.max_hp)
    if rule.sp_below is not None:
        yield _below("sp_below", "SP", rule.sp_below, me.sp, me.max_sp)
    if rule.sp_above is not None:
        yield _above("sp_above", "SP", rule.sp_above, me.sp, me.max_sp)
    if rule.ap_above is not None:
        yield _above("ap_above", "AP", rule.ap_above, me.ap, me.max_ap)


def _left_over(rule: Conditions, facts: Facts) -> Iterator[Check]:
    me = facts.frame.self
    for resource, limit, maximum in (
        ("hp", rule.min_hp_after, me.max_hp),
        ("sp", rule.min_sp_after, me.max_sp),
        ("ap", rule.min_ap_after, me.max_ap),
    ):
        yield from _after(resource, limit, maximum, facts)


def _after(resource: str, limit: Amount | None, maximum: int | None, facts: Facts) -> Iterator[Check]:
    """seen - other reservations - real cost >= max(what the rule keeps, what emergencies keep)."""
    rescue = facts.rescue.get(resource, 0)
    key, label = f"min_{resource}_after", RESOURCE_LABELS[resource]
    cost = facts.cost.get(resource, 0)
    if limit is None and rescue == 0 and cost == 0:
        return
    kept = 0 if limit is None else limit.reserve(maximum)
    have = facts.reservations.available(facts.frame, resource)
    if kept is None or have is None or cost is None:
        what = "消耗" if cost is None else "上限" if have is not None else "現值或未決預留"
        yield Check(key, None, f"{label} {what}未知，算不出施放後剩多少")
        return
    left, need = have - cost, max(kept, rescue)
    skill = facts.skill.name if facts.skill and facts.skill.name else ""
    if left < 0:
        yield Check(key, False, f"{skill}要 {cost} {label}，扣掉未決預留只剩 {have}")
        return
    note = f"（{limit}）" if limit is not None and limit.percent and kept >= rescue else ""
    yield Check(key, left >= need, f"{skill}後僅剩 {left} {label}，要保留 {need}{note}")


def _own_state(rule: OwnConditions, facts: Facts) -> Iterator[Check]:
    me, names = facts.frame.self, facts.names
    if rule.spirits_at_least is not None:
        value = None if me.spirits is None else me.spirits >= rule.spirits_at_least
        seen = "氣球數未知" if me.spirits is None else f"氣球 {me.spirits} 顆，少於 {rule.spirits_at_least}"
        yield Check("spirits_at_least", value, seen)
    if rule.spirits_below is not None:
        value = None if me.spirits is None else me.spirits < rule.spirits_below
        seen = "氣球數未知" if me.spirits is None else f"氣球已有 {me.spirits} 顆"
        yield Check("spirits_below", value, seen)
    if rule.when_status_active:
        yield _status_active(rule.when_status_active, facts)
    if rule.when_status_missing:
        value = negate(has_status(names, rule.when_status_missing, me.statuses))
        text = labels(names, "status", rule.when_status_missing)
        yield Check("when_status_missing", value, f"已有{text}狀態" if value is False else f"無法確認是否缺{text}狀態")
    if rule.forbid_mount:
        on = None if me.mounts is None else [m for m in rule.forbid_mount if m in me.mounts]
        text = "坐騎狀態未知" if on is None else f"正在使用{'、'.join(on)}"
        yield Check("forbid_mount", None if on is None else not on, text)
    if rule.require_mount:
        value = None if me.mounts is None else any(m in me.mounts for m in rule.require_mount)
        text = "坐騎狀態未知" if value is None else f"需要{'、'.join(rule.require_mount)}"
        yield Check("require_mount", value, text)


def _around(rule: OwnConditions, facts: Facts) -> Iterator[Check]:
    if rule.only_when_safe:
        text = "附近有危險" if facts.safe is False else "無法確認周圍是否安全"
        yield Check("only_when_safe", facts.safe, text)
    if rule.only_when_fighting:
        yield Check("only_when_fighting", facts.fighting, "沒有要打的怪")
    if rule.min_aggressives is not None:
        text = f"只有 {facts.aggressives} 隻在攻擊，少於 {rule.min_aggressives}"
        yield Check("min_aggressives", facts.aggressives >= rule.min_aggressives, text)


def _hits(rule: Conditions, facts: Facts) -> Iterator[Check]:
    if facts.hits is not None and facts.hits.forbidden is not None:
        yield Check("min_safe_hits", False, f"會波及不該打的{facts.hits.forbidden}")
    if rule.min_safe_hits is not None:
        count = None if facts.hits is None else facts.hits.safe
        text = "可命中數未知" if count is None else f"只能命中 {count} 隻，少於 {rule.min_safe_hits}"
        yield Check("min_safe_hits", None if count is None else count >= rule.min_safe_hits, text)


def _target(rule: Conditions, facts: Facts) -> Iterator[Check]:
    unit, names = facts.target, facts.names
    asked = [
        key
        for key in (
            "monsters",
            "not_monsters",
            "target_elements",
            "target_races",
            "target_sizes",
            "target_hp_above",
            "target_hp_below",
            "target_dead",
            "target_status_missing",
            "target_roles",
            "dist_range",
        )
        if getattr(rule, key) not in (None, [])
    ]
    if not asked:
        return
    if unit is None:
        yield Check(asked[0], False, "沒有目標")
        return
    who = unit.name or "目標"
    if rule.monsters:
        value = is_any(names, "monster", rule.monsters, unit.class_id)
        text = f"{who}不在指定怪物內" if value is False else f"無法確認{who}是不是指定怪物"
        yield Check("monsters", value, text)
    if rule.not_monsters:
        value = negate(is_any(names, "monster", rule.not_monsters, unit.class_id))
        text = f"{who}在排除名單內" if value is False else f"無法確認{who}是否在排除名單"
        yield Check("not_monsters", value, text)
    for key, label, wanted, seen in (
        ("target_elements", "屬性", rule.target_elements, unit.element),
        ("target_races", "種族", rule.target_races, unit.race),
        ("target_sizes", "體型", rule.target_sizes, unit.size),
    ):
        if wanted:
            text = f"{who}{label}未知" if seen is None else f"{who}是{seen}{label}，不是{'、'.join(wanted)}"
            yield Check(key, None if seen is None else seen in wanted, text)
    if rule.target_hp_above is not None:
        yield _above("target_hp_above", f"{who} HP", rule.target_hp_above, unit.hp, unit.max_hp)
    if rule.target_hp_below is not None:
        yield _below("target_hp_below", f"{who} HP", rule.target_hp_below, unit.hp, unit.max_hp)
    if rule.target_dead is not None:
        yield Check("target_dead", unit.alive != rule.target_dead, f"{who}{'還活著' if unit.alive else '已倒下'}")
    if rule.target_status_missing:
        value = negate(has_status(names, rule.target_status_missing, unit.statuses))
        text = labels(names, "status", rule.target_status_missing)
        yield Check(
            "target_status_missing",
            value,
            f"{who}已有{text}狀態" if value is False else f"無法確認{who}是否缺{text}狀態",
        )
    if rule.target_roles:
        roles = [canonical(role) for role in rule.target_roles]
        text = f"{who}的職責未知" if facts.role is None else f"{who}不是{'、'.join(rule.target_roles)}"
        yield Check("target_roles", None if facts.role is None else facts.role in roles, text)
    if rule.dist_range is not None:
        low, high = min(rule.dist_range), max(rule.dist_range)
        cell = facts.frame.self.cell
        far = None if cell is None else square_distance(cell, unit.cell)
        text = "自己的位置未知" if far is None else f"距離 {far} 格，不在 {low}～{high} 格內"
        yield Check("dist_range", None if far is None else low <= far <= high, text)


def _timing(cooldown_sec: float | None, facts: Facts) -> Iterator[Check]:
    if cooldown_sec:
        ready = 0 if facts.last_used_ms is None else facts.last_used_ms + round(cooldown_sec * 1000)
        left = ready - facts.frame.now_ms
        yield Check("cooldown_sec", left <= 0, f"間隔未到，還要 {max(left, 0) / 1000:.1f} 秒")


def check_cooldown(cooldown_sec: float, facts: Facts) -> Iterator[Check]:
    return _timing(cooldown_sec, facts)


def _check_ready(facts: Facts, skill: SkillState) -> Iterator[Check]:
    now, ready = facts.frame.now_ms, skill.ready_at_ms
    text = "冷卻狀態未知" if ready is None else f"冷卻中，還要 {max(ready - now, 0) / 1000:.1f} 秒"
    yield Check("skill", None if ready is None else ready <= now, text)
    after = facts.frame.self.global_ready_at_ms
    if after is not None and after > now:
        yield Check("skill", False, f"技能後延遲，還要 {(after - now) / 1000:.1f} 秒")


def check_skill(rule: SkillRule, facts: Facts, *, timed: bool = True) -> Iterator[Check]:
    """What every skill needs before its own conditions count: learned, right level, off cooldown. Without ``timed`` the
    last is left out: what is said then is whether it could be cast once it is ready."""
    skill = facts.skill
    if skill is None or skill.level <= 0:
        # One that could be learned now is listed with level 0.
        yield Check("skill", False, "未學")
        return
    if rule.level is not None and not rule.use_learned_max and rule.level > skill.level:
        yield Check("level", False, f"設定 {rule.level} 級，只學到 {skill.level} 級")
    if rule.learned_at_least is not None and rule.learned_at_least > skill.level:
        yield Check("learned_at_least", False, f"學到 {rule.learned_at_least} 級才用，現在 {skill.level} 級")
    if rule.base_level_at_least is not None:
        level = facts.frame.self.base_level if facts.frame.self is not None else None
        if level is None or level < rule.base_level_at_least:
            yield Check("base_level_at_least", False, f"Base {rule.base_level_at_least} 級以後才用")
    if timed:
        yield from _check_ready(facts, skill)
    for resource, cost in facts.cost.items():
        if cost is None:
            yield Check("skill", None, f"{RESOURCE_LABELS.get(resource, resource)} 消耗未知")
