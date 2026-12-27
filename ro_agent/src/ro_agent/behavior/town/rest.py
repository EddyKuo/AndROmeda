"""break_schedule: the hours without hunting. The time of day comes with the frame, so a replay rests too."""

from __future__ import annotations

from ro_agent.behavior.movement import walk
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.types import ActionKind, Priority
from ro_agent.rules.geometry import square_distance

DAY = 24 * 60
DAYS = "一二三四五六日"


def _minutes(text: str) -> int:
    hours, _, minutes = text.partition(":")
    return int(hours) * 60 + int(minutes)


def current(profile: LoadedProfile, local_minute: int | None) -> int | None:
    """Which break it is now. One that starts and ends at the same time is no break. What lasts until the morning
    belongs to the day on which it began."""
    if local_minute is None:
        return None
    day, minute = divmod(local_minute, DAY)
    for index, one in enumerate(profile.settings.config.break_schedule):
        start, end = _minutes(one.start), _minutes(one.end)
        inside = start <= minute < end if start <= end else minute >= start or minute < end
        began = day - 1 if start > end and minute < end else day
        if inside and (not one.days or DAYS[began % 7] in one.days):
            return index
    return None


def sit(s: Situation, index: int) -> Outcome:
    s.memory.town.resting = True
    text = f"休息時段，到 {s.config.break_schedule[index].end} 為止"
    if s.me.sitting is not False or s.memory.why_suspended("sit") is not None or s.waiting(ActionKind.SET_SITTING):
        return Hold(text)
    source = s.where("break_schedule", index)
    return s.intent(ActionKind.SET_SITTING, {"sitting": True}, Priority.RECOVERY, "坐下休息", text, source)


def in_the_field(s: Situation) -> Outcome:
    """No town to rest in: walk to the retreat point if there is one, and sit down there."""
    index = current(s.profile, s.frame.local_minute)
    if index is None:
        if s.config.break_schedule and s.frame.local_minute is None:
            s.skip("休息時段", "不知道本地時間", s.where("break_schedule"))
        return None
    if s.attackers or not s.safe:
        return None
    point = s.config.lock_map.retreat_point
    if point is not None and s.me.cell is not None and square_distance(s.me.cell, (point[0], point[1])) > 2:
        why = f"休息時段，到 {s.config.break_schedule[index].end} 為止"
        source = s.where("lock_map", "retreat_point")
        out = walk(s, (point[0], point[1]), Priority.MOVE, "走到撤退點休息", why, source)
        if not isinstance(out, Halt):
            return out
    return sit(s, index)
