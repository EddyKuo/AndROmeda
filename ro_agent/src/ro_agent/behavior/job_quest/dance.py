"""A trial that is a dance: a stage of a few squares, and at each beat all of them but one throw us out.

The beats come by the server's clock, which starts as we are set down on the stage. The client does not pass on what is
called out there, so that moment is all there is to go by. We see it later than it is, never earlier. That is why a
square is left only when its beat is over by our clock: it is then over by the server's too. What the delay costs comes
off the time to walk on, of which the shortest beat leaves twice as much as is needed.
"""

from __future__ import annotations

from collections.abc import Mapping, Sequence
from typing import Any

from ro_agent.behavior.job_quest import arena
from ro_agent.behavior.job_quest.progress import within
from ro_agent.behavior.job_quest.state import Course, QuestMemory
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.config.job_quests import QuestStep
from ro_agent.engine import events
from ro_agent.engine.types import Cell

# After the end of a beat: the server's timers may run a little behind the moment it moved us.
LATE_MS = 200
# Standing still for so long on the way to a square: the order was lost.
STOPPED_MS = 600


def step(s: Situation, q: QuestMemory, name: str, step: QuestStep) -> Outcome:
    me, trial = s.me.cell, step.trial
    if me is None:
        return Hold(f"{name}：自己的位置未知")
    if any(within(tuple(box), me) for box in trial["stage"]):
        if s.me.sitting:
            return arena.stand_up(s, name)
        return _dance(s, q, name, trial["dance"], me)
    for room in trial["waits"]:
        if within(tuple(room["box"]), me):
            q.course = Course()
            # There we may sit until the HP are back. Seen live: down and up again ten times in two seconds.
            return arena.wait(s, q, name, room, me)
    return Halt("quest_stuck", f"{name}：在試煉場裡，但不在等候區也不在舞台（{me[0]}, {me[1]}）")


def _dance(s: Situation, q: QuestMemory, name: str, beats: Sequence[Mapping[str, Any]], me: Cell) -> Outcome:
    c = q.course
    if c.room != 0:
        # Seen in the waiting room again without having passed: that is a failure (arena.wait).
        q.arena.inside, q.arena.asked_ms = True, None
        c = q.course = Course(room=0, entered_ms=_set_down(s))
    danced = s.now - c.entered_ms
    beat = next((beat for beat in beats if danced < beat["until"] + LATE_MS), beats[-1])
    goal = (beat["at"][0], beat["at"][1])
    label = f"{name}：跳舞第 {danced // 1000} 秒，{beat['say']}"
    if me != c.last:
        c.last, c.there_ms = me, s.now
    if me == goal:
        return Hold(f"{label}，站好")
    if c.to == goal and s.now - (c.there_ms or 0) < STOPPED_MS:
        return Hold(f"{label}，走過去")
    # Also when an order for another square is still open: this one takes its place.
    c.to, c.there_ms = goal, s.now
    return arena.go(s, goal, label, "下一拍要站的地方")


def _set_down(s: Situation) -> int:
    """When the stage took us in: as the client was told, not as we came to see it."""
    told = [event.at_ms for event in s.frame.events if event.type == events.MAP_CHANGED]
    return min(s.now, max(told, default=s.now))
