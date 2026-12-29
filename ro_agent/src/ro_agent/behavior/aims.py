"""What the character is on the way to, for the console: the next job, the next map, what it saves for.

A package with a goal of its own (refining, gear, a material) adds a function to ``AIMS``. They only look: a replay
without a console has to come to the same decisions.
"""

from __future__ import annotations

from collections.abc import Callable, Iterator

from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import forge, gear_goals, goods, next_job, stock
from ro_agent.config.job_quests import is_gathering
from ro_agent.config.plan_name import PlanName
from ro_agent.config.routes import LEAD, part_of
from ro_agent.engine.play import Aim
from ro_agent.rules import map_names
from ro_agent.rules.names import counted


def ahead(s: Situation) -> tuple[Aim, ...]:
    return tuple(aim for find in AIMS for aim in find(s))


def _job(s: Situation) -> Iterator[Aim]:
    """The next job with the levels that are missing, and the last one of the plan."""
    at = next_job.following(s)
    if at is None:
        return
    entry, last = s.config.job_change[at], s.config.job_change[-1]
    text = f"轉職成{entry.to}" if entry.to != "轉生" else "轉生"
    if last.to != entry.to:
        text += f"，最後到{last.to}"
    job, base = next_job.level_of(s, entry), next_job.base_level_of(s, entry)
    if (s.me.job_level or 0) < job:
        yield Aim("轉職", text, s.me.job_level or 0, job, "Job")
    elif (s.me.base_level or 0) < base:
        yield Aim("轉職", text, s.me.base_level or 0, base, "Base")
    else:
        yield Aim("轉職", f"{text}，等級到了")
    if short := progress.missing(s):
        zeny = s.me.zeny or 0
        yield Aim("存錢", "轉職任務要用", zeny, zeny + short, "Zeny")


def _ground(s: Situation) -> Iterator[Aim]:
    """The map after this one."""
    plan, base = s.profile.training, s.me.base_level
    if plan is None or plan.named or base is None or is_gathering(s.profile.name):
        return
    part, _ = part_of(PlanName.parse(s.profile.name).stage)
    stages = plan.of_job(s.me.job_id or 0, leads=part == LEAD)
    here = s.config.lock_map.map
    for stage in stages:
        if stage.low > base and stage.map != here:
            yield Aim("下張地圖", stage.text, base, stage.low, "Base")
            return


def _refining(s: Situation) -> Iterator[Aim]:
    """What the smith is to do next to what is worn."""
    if (found := forge.below_its_goal(s)) is not None:
        item, goal = found
        yield Aim("精煉", f"{goods.name_of(s, item)} +{item.refine or 0} → +{goal}")


# What is done with the materials of a piece; else somebody makes it for us.
MADE = {"forge": "自己打造", "barter": "去換"}


def _gear(s: Situation) -> Iterator[Aim]:
    """The piece of the list of our career that is come by next, and how; else why the first of them has to wait."""
    if "bag" in s.frame.unread:
        return
    plans = gear_goals.plans(s)
    ready = next((plan for plan in plans if plan.way is not None or plan.earned_by), None)
    if ready is None:
        yield from (Aim("裝備", f"想要{plan.goal.name}，{plan.why}") for plan in plans[:1] if plan.why)
        return
    name, way = ready.goal.name, ready.way
    if way is None:
        yield from (
            Aim("裝備", f"{name}，做任務拿{s.label('item', part.item)}", there, part.count, "個")
            for part, there in gear_goals.to_earn(s, ready.goal)[:1]
        )
    elif way.kind == "buy":
        if (shop := gear_goals.shop_of(s, way)) is not None:
            to = f"去{map_names.told(town)}" if (town := gear_goals.town_of(s, shop)) else ""
            yield Aim("裝備", f"{to}買{name}", s.me.zeny or 0, shop.price, "Zeny")
    elif way.kind == "quest":
        yield Aim("裝備", f"{name}，做伊甸園任務「{way.quest}」")
    elif way.needs is not None:
        yield Aim("裝備", f"{name}，收集材料{MADE.get(way.kind, '請人做')}")
    elif ready.lack is not None:
        there = goods.have(s, way.gives[0] if way.gives is not None else ready.lack.ore)
        yield Aim("裝備", f"打怪拿{way.piece}，精煉{name}用", there, ready.count, "個")
    else:
        # Its name tells where, too.
        yield Aim("裝備", f"打怪拿{way.piece}")


def _goal(s: Situation) -> Iterator[Aim]:
    """Where the player wants the run to end."""
    goal, me = s.config.goal, s.me
    if goal.base_level and next_job.following(s) is None:
        yield Aim("目標", "練到這個等級就停", me.base_level or 0, goal.base_level, "Base")
    if goal.job_level and next_job.following(s) is None:
        yield Aim("目標", "練到這個等級就停", me.job_level or 0, goal.job_level, "Job")
    if goal.zeny:
        yield Aim("目標", "存到這麼多就停", stock.zeny(s), goal.zeny, "Zeny")
    for ref, amount in goal.stock.items():
        if amount > 0:
            yield Aim("目標", f"備齊{s.label('item', ref)}", stock.owned(s, ref), amount, "個")
    names, count = s.profile.names, s.context.counters
    for domain, prefix, goals, verb, unit in (
        ("monster", "kills:", goal.kill_counts, "打倒", "隻"),
        ("item", "collected:", goal.collect_items, "撿到", "個"),
    ):
        for ref, amount in goals.items():
            if amount > 0:
                yield Aim(
                    "目標", f"{verb}{s.label(domain, ref)}", counted(names, domain, prefix, ref, count), amount, unit
                )


AIMS: tuple[Callable[[Situation], Iterator[Aim]], ...] = (_job, _gear, _refining, _ground, _goal)
