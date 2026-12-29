"""When the run is done, and how far the quests are."""

from __future__ import annotations

from collections.abc import Iterator

from ro_agent.behavior.situation import Halt, Hold, Situation
from ro_agent.behavior.town import next_job, state, stock
from ro_agent.config.models import QuestGoal
from ro_agent.config.plan_name import plan_of
from ro_agent.engine.types import Quest
from ro_agent.rules import first_jobs
from ro_agent.rules.names import counted

# The experience and the quest count for a kill come before the news of the death: that kill still belongs to this run.
LAST_KILL_MS = 500
TO_THE_GUILD = (
    "。下一步是轉職：在方案的轉職（job_change）寫上職業，就會自己去轉。"
    "想自己去，輸入 /navi 走到公會，地點寫在「新手練功」方案的開頭"
)


def reached(s: Situation) -> tuple[str, bool] | None:
    """(what has been reached, whether to put things in order in town first)."""
    goal, me, count = s.config.goal, s.me, s.context.counters
    s.memory.town.towards = stock.progress(s)
    minutes = max(0, s.context.active_ms - s.memory.town.rested_ms) // 60_000
    # Meant for the last of the jobs the player has planned: each one begins at level 1 again.
    job_level = 0 if next_job.following(s) is not None else me.job_level or 0
    spent, deaths = count.get("zeny_spent", 0), count.get("deaths", 0)
    simple: list[tuple[bool, str, bool]] = [
        (0 < goal.max_deaths <= deaths, f"已死亡 {deaths} 次", False),
        (0 < goal.base_level <= (me.base_level or 0), f"Base 等級到 {me.base_level}", True),
        (0 < goal.job_level <= job_level, f"Job 等級到 {job_level}{_next_job(s)}", True),
        (0 < goal.max_minutes <= minutes, f"已練 {minutes} 分鐘", True),
        # A run that goes on without pausing only stops buying (goods.budget).
        (0 < goal.max_zeny_spent <= spent and not s.config.safety.retry_times, f"已花 {spent:,} Zeny", False),
    ]
    for done, text, tidy in simple:
        if done:
            return text, tidy
    for domain, prefix, goals, verb in (
        ("monster", "kills:", goal.kill_counts, "擊殺"),
        ("item", "collected:", goal.collect_items, "蒐集"),
    ):
        wanted = {ref: n for ref, n in goals.items() if n > 0}
        if wanted and all(counted(s.profile.names, domain, prefix, ref, count) >= n for ref, n in wanted.items()):
            return f"{verb} " + "、".join(f"{s.label(domain, ref)} {n}" for ref, n in wanted.items()), True
    return (there, True) if (there := stock.reached(s)) is not None else None


def go_on(s: Situation, text: str) -> Hold | Halt | None:
    """With the plan that is to follow this one. None: there is none, the run ends here."""
    town, then = s.memory.town, s.config.goal.then
    if not then or then == plan_of(s.profile.name):
        return None
    if town.next_plan_ms is None:
        town.next_plan_ms = s.now
        return Hold(f"達到目標：{text}，改用方案「{then}」", profile=then)
    if s.now - town.next_plan_ms < state.SWITCH_MS:
        return Hold(f"等待換成方案「{then}」")
    town.next_plan_ms = None
    return Halt("profile_not_loaded", f"達到目標：{text}，但方案「{then}」換不過去，原因在上面的紀錄")


def _next_job(s: Situation) -> str:
    return TO_THE_GUILD if s.me.job_id in first_jobs.NOVICES and (s.me.job_level or 0) >= first_jobs.JOB_LEVEL else ""


def last_blow(s: Situation, text: str) -> Hold | None:
    """The server tells what a kill brought before it tells of the death: wait for that, so that it is counted."""
    memory = s.memory
    if not any(monster.unit.key == memory.attacking for monster in s.monsters):
        memory.goal_ms = None
        return None
    memory.goal_ms = s.now if memory.goal_ms is None else memory.goal_ms
    return Hold(f"{text}，等最後一擊的結果") if s.now - memory.goal_ms < LAST_KILL_MS else None


def quests(s: Situation) -> Iterator[tuple[int, QuestGoal, Quest]]:
    """The quests of quest_goals that the character has, with their place in the list. The others are explained."""
    for index, goal in enumerate(s.config.quest_goals):
        source = s.where("quest_goals", index)
        if s.frame.quests is None:
            s.skip(f"任務「{goal.quest}」", "讀不到任務資料", source)
            continue
        found = [q for q in s.frame.quests if goal.quest in (q.quest_id, str(q.quest_id), q.title)]
        if len(found) != 1:
            s.skip(f"任務「{goal.quest}」", "身上有好幾個同名的任務" if found else "身上沒有這個任務", source)
            continue
        quest = found[0]
        if not quest.complete:
            parts = [f"{o.name or '目標'} {o.count}/{o.need}" for o in quest.objectives]
            text = "進行中" if quest.complete is False else "狀態不明，不回報"
            s.skip(f"任務「{quest.title or goal.quest}」", f"{text}：{'、'.join(parts)}" if parts else text, source)
        yield index, goal, quest


def to_hand_in(s: Situation) -> list[tuple[int, QuestGoal, Quest]]:
    """Finished, to be handed in by us, and not tried before: what became of a try is for the player to see."""
    ready = []
    for index, goal, quest in quests(s):
        label, source = f"任務「{quest.title or goal.quest}」", s.where("quest_goals", index)
        if quest.complete is not True:
            continue
        if not goal.auto_turn_in:
            s.skip(label, "已完成，等玩家回報", source)
        elif quest.quest_id in s.memory.town.handed_in:
            s.skip(label, "已經回報過一次，不重複回報", source)
        else:
            ready.append((index, goal, quest))
    return ready
