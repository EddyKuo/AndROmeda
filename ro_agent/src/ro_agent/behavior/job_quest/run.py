"""Whose turn it is while a job quest goes on (the planner's step, and what it asks about)."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import dataclass, replace
from enum import Enum
from typing import Final, Literal

from ro_agent.behavior import growth, mend, recovery, routes
from ro_agent.behavior.job_quest import (
    arena,
    bare,
    beset,
    cast,
    chains,
    choice,
    course,
    dance,
    dialog,
    errand,
    exchange,
    forging,
    gather,
    harvest,
    leave,
    lessons,
    offers,
    own_party,
    pieces,
    progress,
    race,
    ranger,
    readiness,
    seek,
    smash,
    tour,
    using,
    way,
    wear,
)
from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import areas, departure, goals, goods, jobs, potions, talk, travel, way_out
from ro_agent.behavior.town.places import Place
from ro_agent.behavior.town.state import HOSTED
from ro_agent.behavior.until import forget
from ro_agent.config import job_quests
from ro_agent.config.job_quests import JobQuest, QuestStep, When
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, Intent, Priority, Unit
from ro_agent.rules import gates
from ro_agent.rules.bag import BAG_SLOTS
from ro_agent.rules.geometry import square_distance

# What a talk has changed shows in the quest log, the bag or the job within this time.
SETTLE_MS = 2_500
# On a warp that does nothing, and how far to step off it. So near to it one simply walks: the client's navigation is
# for the way from door to door, and does not know what a warp back into the same room means.
WARP_MS, OFF_CELLS, WALK_CELLS = 4_000, 4, 20
# A place that is open takes us at once, so whoever was driven off after this has tried it.
TRIED_MS = 1_000
# So near to somebody who stands among monsters we get well before the talk.
BESIDE_CELLS = 8
# HP enough for a short talk among monsters.
WELL_PCT = 50
# For less than this nobody goes to the hunting ground and back.
WORTH_MS = 300_000
# A script that takes us on by itself does so within a few seconds.
TAKEN_ON_MS = 60_000
# By the kind of the trial.
TRIALS = {
    "arena": arena.step,
    "course": course.step,
    "dance": dance.step,
    "errand": errand.step,
    "harvest": harvest.step,
    "seek": seek.step,
    "ranger": ranger.step,
    "tour": tour.step,
}
# Sent back so often to a step that seemed to be done, and the player is asked.
MAX_SENT_BACK = 4
# It did not work out so often in a row: left alone for so long, each time longer. Until then two minutes were waited.
TRIES, PUT_OFF_MS, MOST_PUT_OFF_MS = 4, 1_800_000, 7_200_000
# So many deaths on the way to one talk put the quest off in the same way.
MOST_FALLS = 3


class _Go(Enum):
    ON = "on"


# What a check says that has nothing against the step: the next one is asked. None is the others' turn.
GO_ON: Final = _Go.ON
type Checked = Outcome | Literal[_Go.ON]


@dataclass(frozen=True, slots=True)
class Due:
    """What the quest wants done now. What we remember of it is in ``s.memory.quest``, which may be another one after
    any of the checks."""

    quest: JobQuest
    step: QuestStep

    @property
    def name(self) -> str:
        return self.quest.goal


def step(s: Situation) -> Outcome:
    """None: there is no quest to do now, or it is the others' turn: to hunt for what it asks for, or in town."""
    out = _step(s)
    if isinstance(out, Halt) and not dialog.is_open(s) and (way := way_out.instead(s, out)) is not None:
        # Out of here first, and then on with it. Seen live: in the hall of the Eden Group without a wing, whose door
        # the client does not know, a parcel was taken and given up in the same second.
        return way
    if isinstance(out, Halt) and not dialog.is_open(s) and (name := _leave_it(s)):
        # The training goes on without it.
        s.memory.quest = QuestMemory()
        return Hold(f"{name}先不做：{out.reason}")
    if isinstance(out, Halt) and out.code == "quest_swings" and s.quest is not None and s.config.safety.keep_going:
        return _later(s, s.quest, out.reason)
    return out


def _leave_it(s: Situation) -> str:
    """What we can do without: the quest for a skill, or for experience. Empty: we are at none."""
    if name := lessons.give_up(s) or pieces.give_up(s) or chains.give_up(s):
        choice.drop(s)
        return name
    if name := offers.give_up(s):
        choice.drop(s)
        return f"經驗任務「{name}」"
    return ""


def put_off(s: Situation, halt: Halt) -> Outcome:
    """The same for the quest of a job, once waiting has not helped a few times: the hunt goes on, and it is tried again
    later. None: not yet. Seen live: 267 seconds in town for skill points that only the player can spend."""
    quest, tried = s.quest, s.memory.setback
    if quest is None or not s.config.safety.keep_going or dialog.is_open(s):
        return None
    if tried is None or tried.count < TRIES or tried.until_ms is not None:
        return None
    if quest.aside:
        # Its own stops have been seen to (``step``); this one came from outside.
        s.memory.quest, s.memory.setback = QuestMemory(map=s.me.map), None
        return Hold(f"{_leave_it(s)}先不做：{halt.reason}")
    return _later(s, quest, halt.reason)


def _later(s: Situation, quest: JobQuest, why: str) -> Hold:
    rests = s.memory.quest_rests
    wait_ms = min(PUT_OFF_MS * 2 ** (rests.once_more(quest.job) - 1), MOST_PUT_OFF_MS)
    rests.put_off(quest.job, until_ms=s.now + wait_ms, why=why)
    s.memory.quest, s.memory.setback = QuestMemory(map=s.me.map), None
    choice.drop(s)
    return Hold(f"{quest.goal}先不做，回去練功，晚一點再試：{why}")


def _step(s: Situation) -> Outcome:
    if s.memory.town.way_out is not None:
        # None of its people can be reached from here. The money for the way is earned first.
        return None
    _arrive(s)
    quest = s.quest
    if (answer := _talks_on(s, quest)) is not GO_ON:
        return answer
    if (out := leave.money_back(s)) is not None:
        return out
    if quest is None:
        q = s.memory.quest
        return _over(s, q) or _look_in_the_storage(s, q)
    if progress.unread(s):
        return Hold(f"{quest.goal}：讀不到任務或背包")
    if s.memory.town.trip is not None or s.memory.town.job is not None or not _has_a_ground(s):
        return None
    due = _find(s, quest)
    if not isinstance(due, Due):
        return due
    for check in CHECKS:
        if (answer := check(s, due)) is not GO_ON:
            return answer
    return _lead(s, s.memory.quest, due.step, due.name)


def _arrive(s: Situation) -> None:
    q = s.memory.quest
    if q.map == s.me.map:
        return
    # Its people are not here. But somebody may have sent us here with his last word.
    if q.talk is not None and not dialog.is_open(s) and not dialog.ended(s, q):
        # Before we saw its window close.
        dialog.carried_off(q)
    q.map, q.talk = s.me.map, None


def _talks_on(s: Situation, quest: JobQuest | None) -> Checked:
    """Also when the job has changed already: the last page is still open."""
    q = s.memory.quest
    if q.talk is None or not _ours(s):
        return GO_ON
    q.led_ms = s.now
    out = dialog.go_on(s, q, q.talk.about, q.talk.label)
    if quest is not None:
        progress.keep_receipt(s, quest)
    return out


def _find(s: Situation, quest: JobQuest) -> Due | Outcome:
    """The step that is due, and what the last talk was worth."""
    if s.memory.quest.job not in ("", quest.job):
        # Another one than before.
        s.memory.quest = QuestMemory(map=s.me.map)
    q, name = s.memory.quest, quest.goal
    about, ours = (None, False) if q.talk is None else (q.talk.about, q.talk.ours)
    if not _leads_on(s, quest) and (out := dialog.resumes(s, q)) is not None:
        return out
    # Before the bag is looked at: what has just been handed over is not missing. It forgets the talk.
    ended = about if dialog.ended(s, q) else None
    if ended is None and dialog.is_closing(s, q):
        # The log has changed already, and what the talk was worth is not known before its window has gone.
        return Hold(f"{name}：等待對話關閉")
    progress.read_log(s, quest)
    progress.keep_receipt(s, quest)
    found = progress.next_step(s, quest)
    if found is None:
        return _lost(s, quest)
    index, step = found
    if (q.job, q.index) != (quest.job, index):
        _advance(s, q, quest, index)
    if ended is not None:
        _count(s, q, step, ended, ours)
    return Due(quest, step)


def _leads_on(s: Situation, quest: JobQuest) -> bool:
    """The log asks for another step than the one we were at, so there is nothing more to wait for. Seen live: the
    manager of the mansion was asked for his next window for ever, and each time said once more where to go."""
    q = s.memory.quest
    if q.job != quest.job or q.index is None or progress.unread(s):
        return False
    found = progress.next_step(s, quest)
    return found is None or found[0] != q.index


def _lost(s: Situation, quest: JobQuest) -> Outcome:
    """None of its steps fits."""
    q, name = s.memory.quest, quest.goal
    if pieces.is_over(s) or chains.is_over(s):
        s.memory.quest = QuestMemory(map=s.me.map)
        choice.drop(s)
        return Hold(f"{name}：做完了")
    if q.wrong:
        # All over again, should the player want to go on.
        q.wrong, q.came_from = set(), frozenset()
        return Halt("quest_stuck", f"{name}：可能的 NPC 都問過了，沒有人認得我們，最後一位說「{q.said}」")
    return Halt("quest_stuck", f"{name}：不知道任務進行到哪裡，請看任務視窗")


def _comes_of_it(s: Situation, due: Due) -> Checked:
    """A mercenary comes a moment after his scroll is gone from the bag. Until then it looks as if none had been hired,
    and whoever sells them does not ask: he would be paid 7,000 Zeny again."""
    q, step = s.memory.quest, due.step
    if q.used_ms is None or step.do == "use" or areas.in_a_fight(s):
        return GO_ON
    if s.now - q.used_ms < errand.COMES_MS:
        return Hold(f"{due.name}：等用掉的東西生效")
    q.used_ms = None
    if step.cost:
        return Halt("quest_stuck", f"{due.name}：東西用掉了卻沒有效果，不再付 {step.cost:,} Zeny 買一次")
    return GO_ON


def _provides(s: Situation, due: Due) -> Checked:
    """A few potions for the way of whoever goes there with nothing."""
    q = s.memory.quest
    if not due.step.light or _ours(s) or (out := bare.provide(s, q, due.step, due.name)) is None:
        return GO_ON
    q.label = due.name
    return out


def _gears_up(s: Situation, due: Due) -> Checked:
    q, step = s.memory.quest, due.step
    readiness.look(s, step)
    if not step.gear_up or _ours(s):
        return GO_ON
    if readiness.saves(s, q, due.name):
        return None
    return GO_ON if (out := readiness.shop(s, q, due.name)) is None else out


def _gets_ready(s: Situation, due: Due) -> Checked:
    q, quest, step, name = s.memory.quest, due.quest, due.step, due.name
    out = _restock(s, q, quest, step, name) or _before(s, q, quest, step, name)
    return GO_ON if out is None else out


def _falls_too_often(s: Situation, due: Due) -> Checked:
    """Seen live: a lord knight who had just been reborn spent 60,000 Zeny on three ways through the castle of Glastheim
    and died on each. The quests that are no job's have rules of their own for it."""
    q, died = s.memory.quest, s.context.counters.get("deaths", 0)
    if q.fell is None or q.fell[0] != q.index:
        q.fell = q.index, died
    if due.step.do != "talk" or due.quest.aside or not s.config.safety.keep_going or died - q.fell[1] < MOST_FALLS:
        return GO_ON
    return _later(s, due.quest, f"路上倒下 {MOST_FALLS} 次，先升級、存錢和換裝備")


def _strips(s: Situation, due: Due) -> Checked:
    q = s.memory.quest
    if not due.step.bare or (out := bare.strip(s, q, due.step, due.name)) is None:
        return GO_ON
    q.label = due.name
    return out


def _goes_to_its_ground(s: Situation, due: Due) -> Checked:
    """Of a quest for experience: with the settings for its monsters, and by way of the town."""
    q, quest = s.memory.quest, due.quest
    if quest.reward is None or _ours(s) or not _on_its_ground(quest, due.step):
        return GO_ON
    hunt = _hunt(quest, due.step)
    if (settings := _for_its_ground(s, quest, due.step)) != s.profile.name:
        fighting = s.attackers and areas.on_ground(s)
        return None if fighting else gather.ask_for(s, q, settings, f"{due.name}：換上去那裡打怪的設定")
    q.wanted = None
    if not areas.on_ground(s):
        # The points first: seen live, a ranger went among the monsters with none of his skills learned.
        return growth.grow(s) or _set_out(s, q, hunt, due.name)
    q.fetched = hunt.key
    return GO_ON


def _gathers(s: Situation, due: Due) -> Checked:
    q, quest, step = s.memory.quest, due.quest, due.step
    if step.do != "gather":
        return GO_ON
    out = gather.step(s, q, quest, step)
    # What we can do without has limits of its own.
    if quest.aside or areas.in_a_fight(s) or not (why := gather.in_vain(s, q, step)):
        return out
    q.vain_ms = 0
    return _later(s, quest, why) if s.config.safety.keep_going else Halt("quest_stuck", f"{due.name}：{why}")


def _waits(s: Situation, due: Due) -> Checked:
    return _wait(s, s.memory.quest, due.step, due.name) if due.step.do == "wait" else GO_ON


def _arms_us(s: Situation, due: Due) -> Checked:
    if _ours(s):
        # With his window open we stand before him already.
        return GO_ON
    busy, out = gather.arm(s, s.memory.quest, due.quest, due.step)
    return out if busy else GO_ON


def _has_it_all(s: Situation, due: Due) -> Checked:
    """Before the last trip to town. Seen live: a swordman had bought his rosary, and the trip with the settings for it
    went to the church once more, 90 seconds."""
    if due.step.do in ("gather", "wait"):
        return GO_ON
    q, gathers = s.memory.quest, due.quest.reward is None and job_quests.is_gathering(s.profile.name)
    if not gathers or q.foe is not None or _ours(s) or areas.in_a_fight(s):
        return GO_ON
    # Or the next trip buys once more what has just been handed over, and in that shop instead of ours.
    usual = job_quests.without_gathering(s.profile.name)
    return gather.ask_for(s, q, usual, f"{due.name}：材料齊了，換回平常的設定")


def _saves_for_a_wing(s: Situation, due: Due) -> Checked:
    q, step = s.memory.quest, due.step
    if step.do != "talk" or step.bare or _ours(s) or not way.saving(s, _whom(s, q, step)):
        return GO_ON
    q.label = f"{due.name}：錢不夠買蝴蝶翅膀，先打怪賺錢"
    return None


def _ends_the_fight(s: Situation, due: Due) -> Checked:
    step = due.step
    among_them = (
        step.do == "talk" and step.fight_back and bool(step.npcs) and (s.me.map == step.npcs[0][0] or beset.is_held(s))
    )
    if step.do == "smash" or not areas.in_a_fight(s) or among_them or _ours(s) or _quick_word(s, due.quest, step):
        return GO_ON
    # Finish this fight first. Not where the way itself is fought (beset): with the settings for the foe on, the others
    # would look for it before the quest is ours. Seen live: 150,000 damage that did not count.
    return None


def _is_beset(s: Situation, due: Due) -> Checked:
    """From here on we have the lead."""
    q, step = s.memory.quest, due.step
    q.led_ms = s.now
    if not step.npcs or dialog.is_open(s):
        return GO_ON
    if s.me.map != step.npcs[0][0]:
        out = beset.fight_back(s, due.name) if step.fight_back and beset.is_held(s) else None
        if out is None:
            return GO_ON
        q.label = due.name
        return out
    # He takes his time, or something has a bar to run, and each blow ends that. So first whoever is on us. Seen live:
    # eleven tries at one rock among nepenthes, none of which got to the end, and forty potions.
    takes_time = step.well_pct or step.silent_ms
    if (not takes_time and beset.beside(s, q, step)) or not step.fight_back:
        return GO_ON
    out = beset.fly_nearer(s, q, step, due.name) or beset.fight_back(s, due.name, near=beset.near(s, step))
    if out is None:
        return GO_ON
    if q.talk is not None and not q.talk.opened:
        # A blow ends what takes its time, and the fight does so for sure: he is asked anew.
        q.talk = None
    q.label = due.name
    return out


# One after the other, until one of them has an answer. Each stands where it does for a reason that is told there.
CHECKS: tuple[Callable[[Situation, Due], Checked], ...] = (
    _comes_of_it,
    _provides,
    _falls_too_often,
    _gears_up,
    _has_it_all,
    _gets_ready,
    _strips,
    _goes_to_its_ground,
    _gathers,
    _waits,
    _arms_us,
    _saves_for_a_wing,
    _ends_the_fight,
    _is_beset,
)


def _on_its_ground(quest: JobQuest, step: QuestStep) -> bool:
    """Whether a step of a quest for experience is done where its monsters are."""
    assert quest.reward is not None
    return step.do == "gather" or (step.do == "talk" and step.npcs[0][0] == quest.reward.map)


def _quick_word(s: Situation, quest: JobQuest, step: QuestStep) -> bool:
    """Beside whoever gives a quest for experience, and well enough for the second that it takes: where he stands
    there is always another monster, and whoever fights them first is led away from him."""
    me, hp = s.me.cell, s.me.hp
    if quest.reward is None or step.do != "talk" or me is None or hp is None or not s.me.max_hp:
        return False
    if step.silent_ms:
        # A bar, and the first blow ends it.
        return False
    near = any(s.me.map == place and square_distance(me, (x, y)) <= BESIDE_CELLS for place, x, y in step.npcs)
    return near and hp * 100 >= WELL_PCT * s.me.max_hp


def _hunt(quest: JobQuest, step: QuestStep) -> QuestStep:
    """Its settings are for the talks as well: whoever gives the quest stands among the monsters."""
    return step if step.do == "gather" else next(step for step in quest.steps if step.do == "gather")


def _for_its_ground(s: Situation, quest: JobQuest, step: QuestStep) -> str:
    """The settings to be there with: of the monster that is still missing, as ``gather.step`` has it. Seen live: a rune
    knight had beaten the ten of the first kind and not yet the ten of the second, and changed between the settings of
    the two twice a second, for the rest of the hour."""
    q, hunt = s.memory.quest, _hunt(quest, step)
    if step is not hunt and any(gather.settings(s, q, quest, hunt, item) == s.profile.name for item in hunt.items):
        return s.profile.name
    return gather.settings(s, q, quest, hunt, gather.wanted(s, q, hunt) or hunt.items[0])


def _set_out(s: Situation, q: QuestMemory, hunt: QuestStep, name: str) -> Outcome:
    """By way of the town, as to any new ground. None: we have been there since, so the others find the way back."""
    if q.fetched == hunt.key or not s.config.town_service.enabled:
        return None
    q.fetched = hunt.key
    gate = gates.on_the_way(s.me.map, hunt.items[0].places[0].map)
    if gate is not None and gate.map == s.here:
        # We stand before the way in: whoever gives the quest is on this side of it.
        return None
    return departure.start(s, "route", f"整補後去{hunt.items[0].places[0].text}做{name}")


def bare_step(s: Situation) -> Outcome:
    """Before whatever else would put something on, fetch it or pay for it, when we are to arrive with nothing."""
    return step(s) if leave.due(s) else None


def _wait(s: Situation, q: QuestMemory, step: QuestStep, name: str) -> Outcome:
    """The time of a quest has to pass. For a longer one the others hunt. Or the script is about to take us on. That may
    be in a field: whoever is struck there drinks and flees meanwhile."""
    if not step.when.timer:
        q.label, c = name, q.course
        c.there_ms = s.now if c.there_ms is None else c.there_ms
        if s.now - c.there_ms < TAKEN_ON_MS or not departure.can_request(s, "route"):
            return Hold(name, yields=True)
        # It has forgotten us.
        return departure.start(s, "route", f"{name}：等不到，自己回去")
    left = progress.time_left(s, step.when.quests)
    q.label = f"{name}：還要等 {left // 60_000 + 1} 分鐘"
    if job_quests.is_gathering(s.profile.name):
        return gather.ask_for(s, q, job_quests.without_gathering(s.profile.name), f"{q.label}，換回平常的設定")
    if areas.on_ground(s):
        return None
    if left < WORTH_MS or not s.config.town_service.enabled or not departure.can_request(s, "route"):
        return Hold(q.label, yields=True)
    return departure.start(s, "route", f"{q.label}，先去練功")


def _look_in_the_storage(s: Situation, q: QuestMemory) -> Outcome:
    """Once, for what the quest cannot be begun without; later trips look as well."""
    if q.looked or not s.safe or s.memory.town.trip is not None or s.memory.town.job is not None:
        return None
    short = progress.awaited(s)
    if not short or not _has_a_ground(s) or not departure.can_request(s, "route"):
        return None
    q.looked = True
    return departure.start(s, "route", f"先看倉庫有沒有{'、'.join(item.name for item in short)}")


def _advance(s: Situation, q: QuestMemory, quest: JobQuest, index: int) -> None:
    """It has gone on: whatever was refused before is nothing to this step."""
    last = quest.steps[q.index] if q.job == quest.job and q.index is not None else None
    if quest.steps[index].do == "trial":
        q.wrong.clear()
        if last is not None and last.when.guess:
            # So that was the right way in.
            q.came_from = frozenset({last.when.guess})
    elif last is not None and last.do == "talk" and last.when.has:
        # Something has been handed in. Whoever knew nothing of it may be asked again.
        q.wrong.clear()
    forget(q, "step")
    q.job, q.job_name, q.index = quest.job, quest.name, index
    s.memory.town.failures, s.memory.town.tried, s.memory.town.arrived = {}, set(), None
    s.memory.town.mute.clear()
    if q.asked is not None:
        # Whoever has just helped us is the first to be asked about the rest.
        q.asked = q.asked[0], 0
    if quest.steps[index].do == "trial":
        q.trials[index] = q.trials.get(index, 0) + 1


def _has_a_ground(s: Situation) -> bool:
    """Which step of the training route it is comes first: it has the settings for the way."""
    return s.profile.training is None or s.profile.training.current is not None


def _before(s: Situation, q: QuestMemory, quest: JobQuest, step: QuestStep, name: str) -> Outcome:
    """Points spent, the bag seen to, on our feet."""
    if (short := _too_full(s, step)) is not None:
        if not q.emptied and s.config.town_service.enabled and departure.can_request(s, "job"):
            q.emptied = True
            return departure.start(s, "job", f"{name}：{short}，先回城存倉")
        return Halt("job_not_ready", f"{name}：{short}，請清出來再繼續，不然會拿不到")
    if step.do != "trial" and s.me.skill_points and not quest.aside:
        # The guild sends away whoever has any left.
        if (points := growth.last_points(s, needed=True)) is not None:
            return points
        text = f"{name}前要把技能點用完，還有 {s.me.skill_points} 點沒有設定要點什麼；請自己點完，再繼續"
        return Halt("job_not_ready", text)
    if step.do == "trial" or not _begins(step) or quest.aside:
        return None if step.do == "trial" else _get_well(s, wait=not step.light)
    if (wrong := jobs.not_ready(s, quest.name)) is not None:
        return wrong
    text = f"Job {s.me.job_level}，可以{name}"
    if not q.tidied:
        if not s.safe:
            return None
        if (last := goals.last_blow(s, text)) is not None:
            return last
        q.tidied = True
        if s.config.town_service.enabled and not step.bare:
            return departure.start(s, "job", text)
    return _get_well(s)


def _restock(s: Situation, q: QuestMemory, quest: JobQuest, step: QuestStep, name: str) -> Outcome:
    """Of a quest with fighting on the way, or after a death: potions first. Nobody else looks after them on a quest."""
    if step.do in ("gather", "trial") or step.light or step.passed or not s.safe or _ours(s):
        return None
    if step.when.map and s.me.map == step.when.map:
        # Who goes home begins anew. Seen live: a thief had two of the three tests of the assassins behind it, walked
        # home from the desert for potions, and did both again.
        return None
    if step.bare and (s.memory.mend is None or bare.has_potion(s)):
        # With an empty bag only after a death, when not even the few for the way are left: what is too much goes into
        # the storage again before the way.
        return None
    fall = s.memory.falls[-1] if s.memory.falls else None
    lacking = step.stock_up and (goods.out_of_wings_for_the_way(s) or goods.is_low_on_ammo(s))
    if (
        step.stock_up
        # Once, and again after a death. Seen live: a mastersmith went back into Juperos ten times without a wing.
        and (not q.stocked or fall != q.stocked_fall)
        and s.me.map != step.npcs[0][0]
        and (lacking or (potions.wants_more(s) and potions.worth_a_trip(s, goods.budget(s))))
        and departure.can_request(s, "no_supply", departure.POTIONS)
    ):
        q.stocked_fall = fall
        q.stocked = True
        return departure.start(s, "no_supply", f"{name}，下一關要打很久，先補滿")
    if step.fight_back and step.npcs and s.me.map == step.npcs[0][0] and beset.near(s, step):
        # Seen live: a lord knight flew home for more twenty cells before the man who would have taken him in, with
        # potions for 122,000 HP in the bag, and came back to 120 cells of raydrics. Where nothing strikes, as beside
        # the lady who lets one into the trial, the way back is only long: nobody goes in with an empty bag.
        return None
    trial = any(other.do == "trial" for other in quest.steps)
    fights = trial or s.memory.mend is not None or any(other.fight_back for other in quest.steps)
    if not fights or not (q.tidied or not _begins(step)):
        return None
    # As many as the trial takes are bought at the step that says so, not on the way to one before it.
    trial = trial and not any(other.stock_up for other in quest.steps[(q.index or 0) + 1 :])
    why = potions.short(s, goods.budget(s), trial=trial)
    # The same as after the last trip: another one will not help either, unless we have died since. Seen live: a
    # whitesmith drank its 51 syrups, died, read "enough for 0 HP" as before that trip, and went back to the Dimiks with
    # 2 HP, twice. Without the death as the reason, whoever drinks the potions on the way would go home for ever.
    if why is None or (why == q.restocked and fall == q.restocked_fall):
        return None
    if not departure.can_request(s, "no_supply", departure.POTIONS):
        return None
    q.restocked, q.restocked_fall = why, fall
    return departure.start(s, "no_supply", f"{name}，{why}")


def _begins(step: QuestStep) -> bool:
    """Nothing done yet. Some quests have no entry in the log half way either: then the place, the bag or what we
    remember tells."""
    when = step.when
    return when.no_quest and not (when.orders or when.has or when.has_any or when.areas or when.map)


def _whom(s: Situation, q: QuestMemory, step: QuestStep) -> QuestStep:
    """Of a step with several people: the one whose turn it is. After a pause it is the first again, which does no
    harm: whoever is told twice answers all the same. Of a board: the sign of the square we stand on."""
    if step.signs and s.me.map == step.npcs[0][0] and (me := s.me.cell) is not None:
        for *box, x, y, off_x, off_y in step.signs:
            if progress.within((box[0], box[1], box[2], box[3]), me):
                return replace(step, npcs=((step.npcs[0][0], x, y),), back=(off_x, off_y))
    return step.stops[q.tries % len(step.stops)] if step.stops else step


def _too_full(s: Situation, step: QuestStep) -> str | None:
    """What does not fit into the bag falls to the floor, and the quest is stuck for good without it."""
    slots, weight = step.room
    if slots > BAG_SLOTS - len(s.frame.bag):
        return f"等一下會拿到東西，背包要空 {slots} 格"
    # Who carries too much already is not even given what weighs nothing.
    if (slots or weight) and s.me.max_weight and (s.me.weight or 0) + weight > s.me.max_weight:
        return f"等一下會拿到東西，負重{f'要空 {weight // 10}' if weight else '已經超過上限'}"
    return None


def _get_well(s: Situation, *, wait: bool = True) -> Outcome:
    return mend.step(s, wait=wait) if s.memory.mend is not None else None


def _count(s: Situation, q: QuestMemory, step: QuestStep, about: QuestStep, ours: bool) -> None:
    """A talk is over that was about ``about``. One that has led to this step is no try of it."""
    if step.do == "trial":
        arena.answered(q)
        if ours:
            # Seen live: a door in the way speaks up by itself, and whom we were on the way to counted as asked.
            tour.answered(q, s.now)
    elif about == _whom(s, q, step):
        q.tries += 1
        if step.stops:
            # The way to the next one is a new one.
            q.outfitted = q.saved_enough = None


def _lead(s: Situation, q: QuestMemory, step: QuestStep, name: str) -> Outcome:
    q.label = name
    if q.sent_back >= MAX_SENT_BACK:
        q.sent_back = 0
        return Halt("quest_stuck", f"{name}：做過的步驟一直沒有算到，NPC 說「{q.said}」")
    tries, party, others = step.tries * max(1, len(step.stops)), step.party, step.in_turn or bool(step.stops)
    step = _whom(s, q, step)
    if _ours(s) or (step.do == "trial" and dialog.is_open(s)):
        # Nobody else speaks to us in the arena.
        return dialog.go_on(s, q, step, name)
    if step.trades and (out := exchange.step(s, q, step, name)) is not None:
        return out
    if talk.in_the_way(s) and not talk.with_ours(s):
        # The route's own window, or somebody who calls out as we come by. In a moment we know which. Not the warper's
        # menu: seen live, three seconds before it each time, for the way to him had just ended.
        return Hold(f"{name}：有對話視窗開著，先看是不是導航的")
    if step.do == "trial" and q.trials.get(q.index or 0, 0) > s.config.job_quests.max_fails:
        # Those with a waiting room count for themselves how often they are seen there again.
        q.trials.clear()
        return Halt("quest_failed", f"{name}：試煉連續 {s.config.job_quests.max_fails} 次沒有過")
    if step.do == "trial":
        q.stocked = False
        if s.me.map == step.trial["map"]:
            # Whoever fails is carried out, often in the middle of a walk: that was no portal we stepped into.
            s.memory.town.exits.pop(step.trial["map"], None)
        return TRIALS[step.kind](s, q, name, step)
    if step.do == "warp":
        return _pass_through(s, q, step, name)
    if step.do == "use":
        return _use_up(s, q, step, name)
    if step.do == "cast":
        return cast.step(s, q, step, name)
    if step.do == "make":
        return forging.step(s, q, step, name)
    if step.do == "smash":
        return smash.step(s, q, step, name)
    if step.do == "race":
        return race.step(s, q, step, name)
    if step.do != "talk":
        return Halt("quest_by_hand", f"{name}：{step.text or '這一步還不會自己做，請自己做完再繼續'}")
    if party and q.talk is None and (out := own_party.outlast(s, q, name) or own_party.lead(s, name)) is not None:
        return out
    if step.well_pct and q.talk is None and (out := _well(s, step)) is not None:
        return out
    if q.told_ms is not None and s.now - q.told_ms < SETTLE_MS:
        return Hold(f"{name}：等待任務更新", yields=True)
    if q.told_ms is not None and q.tries and s.now - q.told_ms < step.wait_ms:
        seconds = (step.wait_ms - (s.now - q.told_ms)) // 1000 + 1
        return Hold(f"{name}：{seconds} 秒後再問，NPC 說「{q.said}」", yields=True)
    if q.tries >= tries:
        q.tries = 0
        if step.when.guess:
            q.wrong.add(step.when.guess)
            return Hold(f"{name}：這裡沒有我們的事（NPC 說「{q.said}」），換下一個地方")
        hint = f"。{step.text}" if step.text else ""
        return Halt("quest_stuck", f"{name}：和 NPC 說了 {tries} 次都沒有進展，NPC 說「{q.said}」{hint}")
    if step.cost and s.frame.pay_left is not None and s.frame.pay_left < min(step.cost, s.me.zeny or 0):
        left = f"設定.yaml 的花費上限只剩 {s.frame.pay_left:,} Zeny 可以花"
        return Halt("quest_by_hand", f"{name}：要付 {step.cost:,} Zeny，{left}；請調高上限，再繼續")
    if (out := leave.first(s, step, name) or wear.first(s, q, step, name) or wear.off(s, step, name)) is not None:
        return out
    if step.touch and s.me.map == step.npcs[0][0]:
        return _step_in(s, q, step, name)
    if step.silent_ms and (out := dialog.listen(s, q, step, name)) is not None:
        return out
    npc = way.to(s, step, name)
    if isinstance(npc, Halt) and npc.code == "npc_missing" and others:
        # Gone for a while, like a rock that has just been mined. Or not there yet: the door of an instance shows once
        # its guard has opened it, and the first time he only told us the story.
        q.tries, s.memory.town.missing_ms = q.tries + 1, None
        return Hold(f"{name}：這裡沒有，換下一個地方")
    if not isinstance(npc, Unit):
        return npc
    if (out := wear.arm(s, q, step, name)) is not None:
        # Not before: on the way we fight with what is best for that.
        return out
    if step.strips:
        for item in s.frame.bag:
            if item.equipped:
                bare.keep_in_mind(s, item)
    return dialog.begin(s, q, npc, step, name)


def _well(s: Situation, step: QuestStep) -> Outcome:
    """Beside him, and nobody on us any more: no potion helps while his window is open."""
    me = s.me.cell
    beside = me is not None and any(
        s.me.map == place and square_distance(me, (x, y)) <= BESIDE_CELLS for place, x, y in step.npcs
    )
    return recovery.fill_up(s, step.well_pct, 0) if beside else None


def _use_up(s: Situation, q: QuestMemory, step: QuestStep, name: str) -> Outcome:
    """Somebody wants none of it left in the bag."""
    item = next((item for item in s.frame.bag if item.item_id in step.use and item.amount > 0), None)
    early = item is not None and item.ready_at_ms is not None and item.ready_at_ms > s.now
    label = "" if item is None else f"使用{item.name or '任務給的東西'}，還有 {item.amount:,} 個"
    out = using.one(s, None if early else item, name, label, name)
    if isinstance(out, Intent) or s.waiting(ActionKind.USE_ITEM):
        q.used_ms = s.now
    return out


def _pass_through(s: Situation, q: QuestMemory, step: QuestStep, name: str) -> Outcome:
    """A portal. What a guard on the other side wants to see (``wear``) is put on before it."""
    ready = leave.first(s, step, name) or _come_near(s, step, name) or wear.first(s, q, step, name)
    return ready or _step_in(s, q, step, name)


def _come_near(s: Situation, step: QuestStep, name: str) -> Outcome:
    """To the map of a warp that is far from here: with the free warper's help. None: we are there."""
    if not step.town or s.me.map == step.npcs[0][0]:
        return None
    way_there = way.to(s, step, name)
    return None if isinstance(way_there, Unit) else way_there


def _step_in(s: Situation, q: QuestMemory, step: QuestStep, name: str) -> Outcome:
    """A way out, or on, that nobody guards, or somebody who speaks up himself: it works by being walked into."""
    c, me = q.course, s.me.cell
    # ``in_turn``: a door that is there only for a while, and the switch that brings it back.
    place, x, y = step.npcs[c.doors % len(step.npcs) if step.in_turn else 0]
    if step.stand is not None:
        # He is in the wall, and hears whoever comes within some cells of it.
        x, y = step.stand
    what = "傳點" if step.do == "warp" else "NPC"
    if (
        s.me.map != place
        and step.town
        and step.do == "warp"
        and (out := way.to_cell(s, step, name, f"走到{what}")) is not None
    ):
        # Far away: by the free warper first.
        return out
    apart = None if me is None or s.me.map != place else square_distance(me, (x, y))
    if apart is not None and apart <= step.reach:
        if step.signs and (left := progress.time_left(s, step.when.quests)):
            # Some signs hold us back for a while. Afterwards one has to step on them once more.
            return Hold(f"{name}：{what}要我們等 {left // 1000 + 1} 秒")
        c.there_ms = s.now if c.there_ms is None else c.there_ms
        if s.now - c.there_ms < WARP_MS:
            return Hold(f"{name}：等{what}反應", yields=True)
        c.there_ms, c.doors = None, c.doors + 1
        if c.doors >= max(step.tries, len(step.npcs) if step.in_turn else 1):
            times, c.doors = c.doors, 0
            return Halt("quest_stuck", f"{name}：走進{what} {times} 次都沒有反應")
        return arena.go(s, step.back or (x, y - OFF_CELLS), name, f"{what}沒有反應，退開再走一次")
    if step.in_turn and c.there_ms is not None and s.now - c.there_ms >= TRIED_MS:
        # Seen live in the temple of Odin: one of five places is open, the crowd there drove us off before the time was
        # up, and we kept coming back to the same one.
        c.there_ms, c.doors = None, c.doors + 1
        return Hold(f"{name}：這裡沒有反應，換下一個地方")
    c.there_ms = None
    if (out := way.on_the_road(s)) is not None:
        return out
    if s.waiting(ActionKind.MOVE_TO, ActionKind.NAVIGATE) or s.me.moving:
        return Hold(f"{name}：走向{what}")
    # Seen live: a wall in between, and the way around it is longer than what the server walks at once.
    refused = s.memory.town.failed
    around = (apart or 0) > OFF_CELLS and refused(ActionKind.MOVE_TO) > 1 and not refused(ActionKind.NAVIGATE)
    # Not among ``signs``: each is in a small room of its own, and all but one of them are refused (the ninjas' dice).
    around = around and not step.signs
    if apart is not None and apart <= WALK_CELLS and not around:
        return arena.go(s, (x, y), name, f"走到{what}")
    return s.intent(
        ActionKind.NAVIGATE, {"map": place, "x": x, "y": y, "max_zeny": 0}, Priority.MOVE, name, f"走到{what}", None
    )


def _ours(s: Situation) -> bool:
    """A window that is not the warper's, nor one the client opened for itself."""
    town, q, window = s.memory.town, s.memory.quest, s.frame.dialog
    if window is None or not window.open or town.talk is not None:
        return False
    if q.talk is not None and window.npc == q.talk.npc:
        return True
    return not s.waiting(*HOSTED) and not talk.in_the_way(s)


def _over(s: Situation, q: QuestMemory) -> Outcome:
    """Done, or nothing to do. The settings for hunting a material are not left in use."""
    if (out := _leave(s, q)) is not None:
        return out
    if s.me.job_id is not None and job_quests.is_gathering(s.profile.name) and s.memory.town.trip is None:
        return gather.ask_for(s, q, job_quests.without_gathering(s.profile.name), "任務告一段落，換回平常的設定")
    if q.job and s.memory.town.trip is None and s.profile.is_aside(q.job_name):
        s.memory.quest = QuestMemory()
        known = (s.profile.skill_quests, s.profile.gear_goals.pieces, s.profile.eden_quests, s.profile.story_quests)
        other = next((quests[q.job_name] for quests in known if q.job_name in quests), None)
        if other is not None:
            if not s.config.town_service.enabled or areas.on_ground(s):
                return None
            return departure.start(s, "route", f"{other.goal}告一段落，回去練功")
        if s.config.town_service.enabled and not areas.on_ground(s):
            return departure.start(s, "route", f"經驗任務「{q.job_name}」告一段落，回去練功")
        return None
    if q.job and s.memory.town.trip is None:
        if (out := _wear(s, q)) is not None:
            return out
        if not q.leaving and (out := way.home(s, "轉職完成")) is not None:
            return out
        if (out := routes.next_ground(s, trip=None)) is not None:
            # First the settings of the new job, for it is by them that the trip buys, sells and arms us. By those of an
            # acolyte who casts, a monk has sold the knuckles he had just been given and bought a rod.
            return out
        s.memory.quest = QuestMemory()
        # We stand where the guild has left us, and not at the save point after a death.
        s.memory.refit_since_ms = None
        if s.config.town_service.enabled and not areas.on_ground(s):
            return departure.start(s, "route", "轉職完成，整補後去練功")
    return None


def _leave(s: Situation, q: QuestMemory) -> Outcome:
    """No way leads out of the hall where we have changed. Whoever carries us out makes the town the save point, so it
    is home if that can be had; else a wing, and without one the first of the towns."""
    if (leave := progress.way_out_of_the_hall(s)) is None:
        return None
    q.led_ms = s.now
    about = None if q.talk is None else q.talk.about
    if dialog.ended(s, q) and about is not None and about.npcs == (leave.npc,):
        q.not_left += 1
    if q.told_ms is not None and s.now - q.told_ms < SETTLE_MS:
        return Hold("轉職完成：等對話結束")
    save_map = s.config.town_service.save_map
    home = "" if save_map is None else s.label("map", save_map).casefold()
    answer = next((answer for town, answer in leave.towns if town == home), None)
    if answer is None:
        if (out := way.home(s, "轉職完成")) is not None:
            return out
        answer = leave.towns[0][1]
    q.leaving, label = True, "轉職完成，請人送我們出去"
    name, x, y = leave.npc
    npc = travel.to_npc(s, Place(name, (x, y)), label, None)
    step = QuestStep(when=When(), do="talk", npcs=(leave.npc,), answers=(answer,))
    return dialog.begin(s, q, npc, step, label) if isinstance(npc, Unit) else npc


def _wear(s: Situation, q: QuestMemory) -> Outcome:
    """The weapon the guild has given, when the one in hand is of the same kind and hits less hard."""
    quest = s.profile.job_quests.get(q.job_name)
    if quest is None or not quest.weapon or s.me.job_id not in quest.ids:
        return None
    if any(rule.right_hand is not None and not rule.when_weapon_broken for rule in s.config.equip_rules):
        # The player has said what to hold.
        return None
    held = next((item for item in s.frame.bag if item.equipped and item.item_id in quest.weaker), None)
    given = next((item for item in s.frame.bag if item.item_id == quest.weapon and not item.equipped), None)
    if held is None or given is None or held.refine or held.has_cards:
        return None
    if q.worn_ms is not None:
        # Asked for once. The game may have a reason to refuse.
        return Hold("換上轉職送的武器：等待更新") if s.now - q.worn_ms < SETTLE_MS else None
    q.worn_ms = s.now
    args = given.args()
    label = f"換上{given.name or '轉職送的武器'}"
    return s.intent(ActionKind.EQUIP, args, Priority.SUPPORT, label, f"比{held.name or '手上的'}好", None)


# --- for the others -------------------------------------------------------------------------------


def leads(s: Situation) -> bool:
    """A trip need not go back to the hunting ground: the quest goes on from here."""
    quest = s.quest
    if quest is None or progress.unread(s) or not _has_a_ground(s):
        return False
    found = progress.next_step(s, quest)
    if found is None:
        return False
    q, (_, step) = s.memory.quest, found
    if quest.reward is not None and _on_its_ground(quest, step):
        # The trip leads there, as soon as it has the settings.
        return _for_its_ground(s, quest, step) != s.profile.name
    if step.do == "wait":
        return False
    if step.gear_up and readiness.too_poor(s, q):
        # Seen live: a gypsy risen with 72 Zeny was back from her errands in town 200 times, each time "for the quest",
        # which waited for the money: one round at the storage after the other, and none of them on the way to a hunt.
        return False
    if q.earning > (s.me.zeny or 0):
        # The same for the potions against a foe. Seen live: a stalker risen beside the shadow paid the storage 40 Zeny
        # a second, 700 times.
        return False
    if step.do != "gather":
        return q.saving_ms is None
    item = gather.wanted(s, q, step)
    if item is None or not (item.places or item.shop) or gather.too_poor(s, step, item):
        return False
    return gather.buys(s, q, item) or gather.settings(s, q, quest, step, item) != s.profile.name


def answers(s: Situation) -> bool:
    """The window that is open is for the quest to answer."""
    q = s.memory.quest
    asked = q.talk is not None or q.has_led(s.now) or _leads_now(s)
    return s.memory.town.talk is None and s.memory.town.trip is None and asked


def _leads_now(s: Situation) -> bool:
    quest = s.quest
    found = None if quest is None or progress.unread(s) else progress.next_step(s, quest)
    return found is not None and found[1].do not in ("gather", "wait") and s.memory.quest.saving_ms is None


def expects(code: str, context: PlanContext, memory: Memory) -> bool:
    """For planner.EXPECTATIONS: the people of the quest send us from map to map."""
    return code == "map_changed" and memory.quest.has_led(context.frame.now_ms)
