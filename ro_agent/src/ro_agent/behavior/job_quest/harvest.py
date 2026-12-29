"""A trial of picking up: a machine throws things about, and enough of one kind have to be brought to the
next room before the time is over.

What it is made of stands in the quest's file (``trial_data`` of kind ``harvest``, explained in
tools/datagen/build_agent_jobs.py). As in the other trials nobody else has a turn: loot would take all that lies there.
"""

from __future__ import annotations

from ro_agent.behavior import recovery
from ro_agent.behavior.job_quest import arena, dialog, way
from ro_agent.behavior.job_quest.progress import within
from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town.state import count
from ro_agent.config.job_quests import QuestStep
from ro_agent.engine.types import ActionKind, Intent, Priority, Unit
from ro_agent.rules.geometry import square_distance

# On the way out and nothing happens: step off it and on again.
DOOR_MS, OFF_CELLS = 4_000, 4
# So near to where we wait is near enough.
NEAR = 2


def step(s: Situation, q: QuestMemory, name: str, step: QuestStep) -> Outcome:
    d, me, h = step.trial["harvest"], s.me.cell, q.harvest
    if me is None:
        return Hold(f"{name}：自己的位置未知")
    if not within(tuple(d["box"]), me):
        return Halt("quest_stuck", f"{name}：在試煉場裡，但不在撿東西的房間（{me[0]}, {me[1]}）")
    drink = recovery.use_recovery_item(s)
    if isinstance(drink, Intent):
        return drink
    if s.me.sitting:
        return arena.stand_up(s, name)
    have, ends = count(s.frame.bag, d["item"]), s.me.status_ends_at_ms.get(d["status"])
    left = None if ends is None else max(0, ends - s.now)
    label = f"{name}：{d['name']} {have}/{d['want']}" + ("" if left is None else f"，剩 {left // 1000} 秒")
    if s.waiting(ActionKind.PICK_UP, ActionKind.MOVE_TO):
        return Hold(f"{label}，等待走動或撿起")
    hurry = left is not None and left < d["leave_ms"]
    if have >= d["want"] or (hurry and have >= d["enough"]):
        return _on(s, q, step, label)
    if lying := [item for item in s.frame.ground_items if item.item_id == d["item"]]:
        best = min(lying, key=lambda item: (square_distance(me, item.cell), item.key))
        args = {"key": best.key, "item_id": best.item_id, "amount": best.amount}
        return s.intent(ActionKind.PICK_UP, args, Priority.LOOT, f"撿{d['name']}", label, None)
    if h.asked_ms is not None and q.told_ms is not None and q.told_ms >= h.asked_ms:
        # What we want is not yet done: the talk may be put off for the last steps of the way (planner). It runs from
        # the moment that somebody has spoken to it.
        h.started_ms, h.asked_ms = q.told_ms, None
    if h.started_ms is None or s.now - h.started_ms >= d["again_ms"]:
        npc = way.to(s, step, label)
        if not isinstance(npc, Unit):
            return npc
        h.asked_ms = s.now if h.asked_ms is None else h.asked_ms
        return dialog.begin(s, q, npc, step, label)
    if square_distance(me, tuple(d["stand"])) > NEAR and not s.me.moving:
        return arena.go(s, (d["stand"][0], d["stand"][1]), label, "站到東西會掉的地方")
    return Hold(f"{label}，等東西掉下來")


def _on(s: Situation, q: QuestMemory, step: QuestStep, label: str) -> Outcome:
    d, me, h = step.trial["harvest"], s.me.cell, q.harvest
    x, y = d["door"]
    assert me is not None
    if square_distance(me, (x, y)) > step.reach:
        h.there_ms = None
        return Hold(f"{label}，走去下一間") if s.me.moving else arena.go(s, (x, y), label, "數量夠了，走去下一間")
    h.there_ms = s.now if h.there_ms is None else h.there_ms
    if s.now - h.there_ms < DOOR_MS:
        return Hold(f"{label}，等傳點反應")
    h.there_ms = None
    return arena.go(s, (d["stand"][0], d["stand"][1]), label, "傳點沒有反應，退開再走一次")
