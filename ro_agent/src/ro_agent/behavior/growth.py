"""Spending status and skill points along the written plan: of a status all that can be paid at once (265 §5.7).

A reset is not among the actions at all. Changing job is a trip of its own (town.jobs).
"""

from __future__ import annotations

from dataclasses import dataclass

from ro_agent.behavior.situation import Hold, Outcome, Situation
from ro_agent.config.builds import Build
from ro_agent.engine.reasons import has_no_answer
from ro_agent.engine.types import ActionKind, Intent, Priority, SourceRef
from ro_agent.rules import job_tree
from ro_agent.rules.first_jobs import NOVICES
from ro_agent.rules.names import id_of

BASIC = ("str", "agi", "vit", "int", "dex", "luk")
# The new value shows a moment after the answer.
SETTLE_MS = 1_500
# The game sends one point after the other, each with an answer; so many of them are asked for in one go.
MOST_AT_ONCE = 20
# A plan that is far behind is not finished first: about ten points.
LAST_POINTS_MS = 15_000
# After the first look at a character in a game that was started anew: by then all of its values are there.
FRESH_MS = 20_000
# So many points left do not wait for a quiet moment. Seen live: a Wanderer who fought without a pause kept 49 and 2.
MANY = {"stat": 30, "trait": 7, "skill": 2}

# The ids from here on are of the fourth jobs (rathena skill.hpp, DK_SERVANTWEAPON).
FOURTH_SKILLS = 5201


@dataclass(frozen=True, slots=True)
class _Skill:
    id: int | None
    name: str
    level: int
    source: SourceRef | None


def _build(s: Situation) -> Build | None:
    """That of the job. A novice who is to change job spends the points for the job to come: they stay spent."""
    builds, job_id = s.profile.builds, s.me.job_id
    if job_id in NOVICES and builds:
        for change in s.config.job_change:
            known = job_tree.find(change.to)
            if known is not None and known.tier == job_tree.FIRST:
                ids = known.high if job_id == job_tree.HIGH_NOVICE and known.high else known.ids
                return next((builds[i] for i in sorted(ids) if i in builds), None)
    return builds.get(job_id) if job_id is not None else None


def _stats(s: Situation) -> list[tuple[str, int, SourceRef | None]]:
    """What the player has written, else what the build of the job says."""
    plan, build = s.config.growth_plan, _build(s)
    if plan.enabled and plan.stat_targets:
        where = [s.where("growth_plan", "stat_targets", i) for i in range(len(plan.stat_targets))]
        return [(target.stat, target.until, at) for target, at in zip(plan.stat_targets, where, strict=True)]
    return [(stat, until, s.where("build")) for stat, until in build.stats] if build is not None else []


def _skills(s: Situation) -> tuple[list[_Skill], bool]:
    """The same for the skills, and whether the order is the player's own."""
    plan, build = s.config.growth_plan, _build(s)
    if plan.enabled and plan.skill_targets:
        return [
            _Skill(
                id_of(s.profile.names, "skill", goal.skill),
                s.label("skill", goal.skill),
                goal.level,
                s.where("growth_plan", "skill_targets", i),
            )
            for i, goal in enumerate(plan.skill_targets)
        ], True
    rows = list(build.skills) if build is not None else []
    if (job := job_tree.of(s.me.job_id)) is not None and job.tier == job_tree.FOURTH:
        # Who spent points another way before has gaps far back. Seen live: an arch mage filled those with ice wall.
        rows.sort(key=lambda row: row[0] < FOURTH_SKILLS)
    return [_Skill(skill_id, name, level, s.where("build")) for skill_id, level, name in rows], False


def _wanted(s: Situation) -> bool:
    return s.config.growth_plan.enabled or bool(s.profile.builds)


def _many(s: Situation) -> bool:
    me = s.me
    return (
        (me.status_points or 0) >= MANY["stat"]
        or (me.trait_points or 0) >= MANY["trait"]
        or (me.skill_points or 0) >= MANY["skill"]
    )


def grow(s: Situation) -> Outcome:
    # In the middle of a fight only what may turn it: with bare stats nothing we strike at falls.
    if not _wanted(s) or not (s.safe or _many(s)) or s.waiting(ActionKind.ALLOCATE_STAT, ActionKind.ALLOCATE_SKILL):
        # The game refuses a second one until the first is settled, and what is refused rests for a while: seen live,
        # "49 points left, please spend them yourself" in the middle of spending them.
        return None
    _find_out(s)
    return _stat(s) or _skill(s)


def _find_out(s: Situation) -> None:
    """A point on its way when the game went down: nobody will ever answer for it, and all later ones would wait. What
    the character has in the new game tells. (Of other orders: behavior/orphans.py.)"""
    town = s.memory.town
    for kind in (ActionKind.ALLOCATE_STAT, ActionKind.ALLOCATE_SKILL):
        lost = s.locked(kind)
        if lost is None or not has_no_answer(lost.reason):
            continue
        if s.now - max(town.session_ms, lost.updated_ms) < FRESH_MS:
            continue
        what = str(lost.args.get("stat") or lost.args.get("skill_id"))
        before, now = s.memory.grown.get(what), _value(s, what)
        if before is not None and now is not None:
            town.bank.proofs[lost.operation_id] = now > before[0]


def _value(s: Situation, what: str) -> int | None:
    if s.me.stats is not None and what in s.me.stats:
        return s.me.stats[what][0]
    return next((skill.level for skill in s.frame.skills if str(skill.skill_id) == what), None)


def _tell_unspent(s: Situation) -> None:
    """Seen live: with a plan that had no ``build`` a wizard kept 885 and 88 points and struck with bare hands for
    seventeen minutes, and nobody said why. Who may not spend them, or spends them by hand, wants it so."""
    kinds = (("素質點", "stat", s.me.status_points), ("技能點", "skill", s.me.skill_points))
    left = [
        name for name, kind, n in kinds if (n or 0) >= MANY[kind] and f"act.allocate.{kind}" not in s.profile.denied
    ]
    if left:
        how = "這個方案沒有選流派，不會自動點。加一行「build: 自動」就照流派點；想自己點，不用理這一行"
        s.skip("配點", f"還有很多{'和'.join(left)}沒用。{how}", loud=True)


def first_of_all(s: Situation) -> Outcome:
    """Many points at once are spent where we stand, before we set out: with bare stats the first monster kills us."""
    if not _wanted(s):
        _tell_unspent(s)
        return None
    # Not in the middle of a talk or a trade: these have steps to answer.
    windows = (s.frame.dialog, s.frame.shop, s.frame.storage)
    if s.safe and s.waiting(ActionKind.ALLOCATE_STAT, ActionKind.ALLOCATE_SKILL):
        # Until it is settled the client refuses to set out.
        return Hold("等配點的結果", yields=True)
    if not s.safe or not _many(s) or any(window is not None and window.open for window in windows):
        return None
    return grow(s)


def last_points(s: Situation, needed: bool = False) -> Outcome:
    """The points of the last level, when that level ends the run: a novice needs the tenth one to change job.
    ``needed``: nothing goes on without them, so they may take their time."""
    if not _wanted(s) or not s.safe:
        return None
    memory = s.memory
    memory.last_points_ms = s.now if memory.last_points_ms is None else memory.last_points_ms
    if not needed and s.now - memory.last_points_ms >= LAST_POINTS_MS:
        return None
    if (out := grow(s) or (_leftover(s) if needed else None)) is not None:
        return out
    # The news of the points can come a little after that of the level, and the next one waits for the last.
    spent = max((at for what, at in memory.last_used.items() if what.startswith("grow:")), default=None)
    since = memory.last_points_ms if spent is None else max(spent, memory.last_points_ms)
    busy = s.waiting(ActionKind.ALLOCATE_STAT) or s.waiting(ActionKind.ALLOCATE_SKILL)
    return Hold("先配完剩下的點數") if busy or s.now - since < SETTLE_MS else None


def _stat(s: Situation) -> Outcome:
    stats = s.me.stats
    # Traits have points of their own, so the order holds among the basic stats and among the traits.
    waiting: set[bool] = set()
    for stat, until, source in _stats(s):
        label = f"素質 {stat.upper()} {until}"
        trait = stat not in BASIC
        if trait in waiting:
            continue
        points = s.me.trait_points if trait else s.me.status_points
        if stats is None or stat not in stats or points is None:
            s.skip(label, "還沒有特性素質（四轉才有）" if trait and stats else "素質或剩餘點數未知", source)
            waiting.add(trait)
            continue
        base, _, price = stats[stat]
        if base >= until:
            continue
        # A trait always costs one; ro_server before 2026-12-26 said 0 until the first was raised.
        price = max(price, 1) if trait else price
        # The order is the player's: a later one does not go first because it is cheaper.
        if price <= 0 or points < price:
            s.skip(label, f"目前 {base}，下一點要 {price} 點，剩 {points} 點", source)
            waiting.add(trait)
            continue
        if _not_now(s, ActionKind.ALLOCATE_STAT, stat, label, (base, points)):
            return None
        raise_by = _affordable(base, until, price, points)
        reason = f"{base} → {base + raise_by}，目標 {until}，剩 {points} 點"
        args = {"stat": stat, "amount": raise_by}
        out = s.intent(ActionKind.ALLOCATE_STAT, args, Priority.SUPPORT, f"配素質 {stat.upper()}", reason, source)
        return _spends(s, out, stat, (base, points))
    return None


def stat_price(value: int) -> int:
    """From ``value`` to the next one, in renewal."""
    return 2 + (value - 1) // 10 if value < 100 else 16 + 4 * ((value - 100) // 5)


def _skill(s: Situation) -> Outcome:
    points = s.me.skill_points
    goals, own = _skills(s)
    if not own and not points:
        return None
    for goal in goals:
        source, name, skill_id = goal.source, goal.name, goal.id
        label = f"學{name}到 Lv{goal.level}"
        if skill_id is None or points is None:
            s.skip(label, "查不到這個技能" if skill_id is None else "剩餘技能點未知", source)
            return None
        skill = next((k for k in s.frame.skills if k.skill_id == skill_id), None)
        level = skill.level if skill else 0
        if level >= goal.level:
            continue
        if skill is None or skill.upgradable is not True:
            s.skip(label, f"目前 Lv{level}，還不能點（前置技能或職業等級不足，或現在的職業學不到）", source)
            if own:
                return None
            # Points spent by hand before may have closed this way; the rest of the build is still worth having.
            continue
        if points < 1:
            s.skip(label, f"目前 Lv{level}，沒有技能點", source)
            return None
        if _not_now(s, ActionKind.ALLOCATE_SKILL, str(skill_id), label, (level, points)):
            return None
        reason = f"Lv{level} → Lv{level + 1}，目標 Lv{goal.level}，剩 {points} 點"
        args = {"skill_id": skill_id}
        out = s.intent(ActionKind.ALLOCATE_SKILL, args, Priority.SUPPORT, f"學{name}", reason, source)
        return _spends(s, out, str(skill_id), (level, points))
    return None


def _leftover(s: Situation) -> Outcome:
    """Nobody changes job with a skill point left (rathena pc_jobchange, and most of the NPCs ask). The build has no
    use for these: the player has spent some by hand, or a skill of a quest is missing."""
    learns = any(build.skills for build in s.profile.builds.values())
    if not s.me.skill_points or not learns or _skills(s)[1] or s.waiting(ActionKind.ALLOCATE_SKILL) is not None:
        return None
    open_ones = [k for k in s.frame.skills if k.upgradable is True]
    # What has been learned already gains more from a point than something new at Lv1.
    best = max(open_ones, key=lambda k: (k.level > 0, k.level, -k.skill_id), default=None)
    if best is None:
        return None
    name = best.name or s.label("skill", best.skill_id)
    if _not_now(s, ActionKind.ALLOCATE_SKILL, str(best.skill_id), f"學{name}", (best.level, s.me.skill_points)):
        return None
    reason = f"轉職前要用完技能點，流派用不到的還剩 {s.me.skill_points} 點"
    args = {"skill_id": best.skill_id}
    out = s.intent(ActionKind.ALLOCATE_SKILL, args, Priority.SUPPORT, f"學{name}", reason, s.where("build"))
    return _spends(s, out, str(best.skill_id), (best.level, s.me.skill_points))


def _affordable(base: int, until: int, price: int, points: int) -> int:
    """How many can be paid. The next ones never cost less than this one, and a trait always costs one."""
    many = 0
    while many < MOST_AT_ONCE and base + many < until and points >= price:
        points -= price
        many += 1
        price = price if price == 1 else stat_price(base + many)
    return max(1, many)


def _not_now(s: Situation, kind: ActionKind, what: str, label: str, state: tuple[int, int]) -> bool:
    """``state``: the value and the points left, as the game shows them now."""
    # The game takes one of these at a time, and what it refuses is left alone for a while.
    if s.waiting(ActionKind.ALLOCATE_STAT, ActionKind.ALLOCATE_SKILL, ActionKind.USE_ITEM) is not None:
        return True
    if s.locked(kind) is not None:
        s.skip(label, "上一點的結果不明，對帳前不再配點")
        return True
    if (refused := s.memory.why_suspended(f"grow:{what}")) is not None:
        s.skip(label, refused)
        return True
    if s.now - s.memory.last_used.get(f"grow:{what}", -SETTLE_MS) < SETTLE_MS:
        before = s.memory.grown.get(what)
        # Both have moved: that was the last one, there is no need to wait any longer.
        if before is None or before[0] == state[0] or before[1] == state[1]:
            return True
    return False


def _spends(s: Situation, out: Intent, what: str, state: tuple[int, int]) -> Intent:
    """``state``: as for _not_now."""
    return s.once_sent(out, lambda memory: memory.grown.update({what: state}))
