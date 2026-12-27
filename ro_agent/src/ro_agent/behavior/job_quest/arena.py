"""A trial in an arena with hidden traps: only monsters of one name may be killed, and only the name tells them apart.

Everything else the planner does would be wrong here: chasing, stepping back, picking up, flying off. So this has the
lead from the waiting room to the way out, and lets nobody else have a turn.
"""

from __future__ import annotations

from collections.abc import Mapping
from functools import lru_cache
from typing import Any

from ro_agent.behavior import combat, recovery
from ro_agent.behavior.job_quest.floor import Floor, nearest, reaches
from ro_agent.behavior.job_quest.progress import within
from ro_agent.behavior.job_quest.state import Arena, QuestMemory
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.config.job_quests import QuestStep
from ro_agent.engine import events
from ro_agent.engine.types import ActionKind, Cell, Intent, Priority, Unit, UnitKind
from ro_agent.rules.geometry import square_distance

# So many ways refused in a row, and something is in the way.
MAX_REFUSALS = 10
# Between two tries to be let into the room.
ASK_AGAIN_MS = 5_000
# A blow every other second at the least, or it is ordered anew.
BLOW_MS = 6_000
# Our weapon is taken to reach this much less far: a monster takes a step before the arrow leaves.
MARGIN = 1
# How long to look at an empty place, how far from it its monster may have gone, and from how far off to look when the
# weapon does not reach that far.
LOOK_MS, STRAY_CELLS, LOOK_CELLS = 1_500, 6, 8
# On the switch or in the way out, and nothing happens: step off and on again.
ON_IT_MS = 5_000
OFF_CELLS = 4
# Where nobody can sit we wait for so long before the trial, to drink.
DRINK_MS = 15_000
# HP come by potion as long as more than this are left for the trial itself.
SPARE_POTIONS = 15


def step(s: Situation, q: QuestMemory, name: str, step: QuestStep) -> Outcome:
    me, trial = s.me.cell, step.trial
    if me is None:
        return Hold(f"{name}：自己的位置未知")
    drink = recovery.use_recovery_item(s)
    if isinstance(drink, Intent):
        return drink
    if within(tuple(trial["wait"]["box"]), me):
        return wait(s, q, name, trial["wait"], me)
    if s.me.sitting:
        return stand_up(s, name)
    if within(tuple(trial["arena"]["box"]), me):
        return _fight(s, q, name, trial["arena"], me)
    return Halt("quest_stuck", f"{name}：在試煉場裡，但不在候考區也不在考場（{me[0]}, {me[1]}）")


def answered(q: QuestMemory) -> None:
    """A talk has ended: in the arena only the switch talks."""
    if q.arena.inside:
        q.arena.then, q.arena.on_it_ms, q.arena.step_off = 1, None, False


def stand_up(s: Situation, name: str) -> Outcome:
    if s.waiting(ActionKind.SET_SITTING):
        return Hold(f"{name}：等待起身")
    return s.intent(ActionKind.SET_SITTING, {"sitting": False}, Priority.MOVE, "起身", name, None)


def wait(s: Situation, q: QuestMemory, name: str, room: Mapping[str, Any], me: Cell) -> Outcome:
    a = q.arena
    if room.get("saves", True):
        saved_here(s)
    if a.inside:
        a.inside, a.fails, a.asked_ms = False, a.fails + 1, None
        a.rest_ms, a.rested = None, False
        if a.fails >= s.config.job_quests.max_fails:
            fails, a.fails = a.fails, 0
            return Halt("quest_failed", f"{name}：試煉連續 {fails} 次沒有過")
    label = f"{name}：第 {a.fails + 1} 次試煉"
    if s.frame.in_room:
        return Hold(f"{label}，在等候室等輪到")
    if (out := _rest(s, a, label)) is not None:
        return out
    if isinstance(arrows := combat.ammo(s), Intent):
        return arrows
    if s.waiting(ActionKind.EQUIP_AMMO, ActionKind.MOVE_TO, ActionKind.ROOM_ENTER) or s.me.moving:
        return Hold(f"{label}，走去等候室")
    stand = (room["stand"][0], room["stand"][1])
    if square_distance(me, stand) > 1:
        return go(s, stand, label, "等候室在那裡")
    if a.asked_ms is not None and s.now - a.asked_ms < ASK_AGAIN_MS:
        return Hold(f"{label}，等待進入等候室")
    found = next((r for r in s.frame.rooms or () if r.title.strip() in room["room"]), None)
    if found is None:
        return Hold(f"{label}，還沒看到等候室")
    a.asked_ms = s.now
    return s.intent(ActionKind.ROOM_ENTER, {"room": found.room_id}, Priority.SUPPORT, label, "進入等候室", None)


def saved_here(s: Situation) -> None:
    """Whoever leads the trial has made this the save point."""
    s.memory.town.saved_elsewhere, s.memory.town.save_asked = True, False


def _rest(s: Situation, a: Arena, label: str) -> Outcome:
    """Inside there is no time to sit down, and a mage without SP cannot do anything. None: on our feet again."""
    if s.waiting(ActionKind.SET_SITTING):
        return Hold(f"{label}，等待坐下或起身")
    rule = s.config.job_quests
    if (drink := recovery.fill_up(s, rule.rest_until_pct, SPARE_POTIONS)) is not None:
        return drink
    bars = [(s.me.hp, s.me.max_hp), *([(s.me.sp, s.me.max_sp)] if recovery.sits_for_sp(s) else [])]
    full = all(now is None or not most or now * 100 >= rule.rest_until_pct * most for now, most in bars)
    late = a.rest_ms is not None and s.now - a.rest_ms >= rule.rest_min * 60_000
    tired = bool(s.me.max_hp) and (s.me.hp or 0) * 100 < rule.rest_until_pct * (s.me.max_hp or 0)
    if tired and not a.rested and recovery.why_not_rest(s) is not None:
        # With too much in the bag nothing comes back by itself, and between two potions there is a pause.
        a.rest_ms = s.now if a.rest_ms is None else a.rest_ms
        if s.now - a.rest_ms < DRINK_MS:
            return Hold(f"{label}，進場前先喝藥水（HP {s.me.hp}/{s.me.max_hp}）")
    if a.rested or full or late or recovery.why_not_rest(s) is not None:
        a.rested = True
        return stand_up(s, label) if s.me.sitting else None
    a.rest_ms = s.now if a.rest_ms is None else a.rest_ms
    text = "、".join(f"{what} {now}/{most}" for what, (now, most) in zip(("HP", "SP"), bars, strict=False))
    if s.me.sitting:
        return Hold(f"{label}，進場前先休息（{text}）")
    if s.waiting(ActionKind.MOVE_TO) or s.me.moving:
        return Hold(f"{label}，走動中")
    return s.intent(
        ActionKind.SET_SITTING, {"sitting": True}, Priority.RECOVERY, label, f"進場前先休息（{text}）", None
    )


def _fight(s: Situation, q: QuestMemory, name: str, arena: Mapping[str, Any], me: Cell) -> Outcome:
    a, floor = q.arena, _floor(arena)
    if not a.inside:
        a.inside, a.entered_ms, a.named, a.killed, a.visited = True, s.now, {}, set(), set()
        a.look, a.attack_ms, a.then, a.on_it_ms, a.step_off = None, 0, 0, None, False
    left = max(0, arena["limit_ms"] - (s.now - a.entered_ms)) // 1000
    here = _see(s, q, arena["kill"])
    label = f"{name}：試煉 {len(a.killed)}/{arena['count']}，剩 {left} 秒"
    if len(a.killed) >= arena["count"] or a.then or (not here and len(a.visited) == len(arena["seen_at"])):
        return _leave(s, q, floor, arena["then"], me, label)
    reach = max(1, (s.me.attack_range or 1) - MARGIN)
    near = [unit for unit in here if reaches(me, unit.cell, reach) and floor.sees(me, unit.cell)]
    on = s.me.attack_target
    if on is not None and on not in {unit.key for unit in near}:
        # The client would run after it, over whatever lies there.
        if s.waiting(ActionKind.STOP_ATTACK):
            return Hold(f"{label}，停止攻擊")
        return s.intent(ActionKind.STOP_ATTACK, {}, Priority.DANGER, label, "目標不在射程內，不能追", None)
    if s.waiting(ActionKind.MOVE_TO, ActionKind.STOP_ATTACK, ActionKind.EQUIP_AMMO) or s.me.moving:
        return Hold(f"{label}，走動中")
    if near:
        return _shoot(s, q, near, me, label)
    goals = [unit.cell for unit in here]
    if not goals:
        reach = max(reach, LOOK_CELLS)
        _look_round(s, q, arena["seen_at"], me, reach, floor)
        goals = [(x, y) for at, (x, y) in enumerate(arena["seen_at"]) if at not in a.visited]
        if a.look is not None:
            return Hold(f"{label}，看看這裡還有沒有")
    way = floor.way(me, lambda cell: any(reaches(cell, goal, reach) and floor.sees(cell, goal) for goal in goals))
    if way is None:
        return Hold(f"{label}，沒有不踩陷阱的路，等怪物走動")
    return go(s, way[0], label, "找下一隻") if way else Hold(f"{label}，等待目標")


def _see(s: Situation, q: QuestMemory, names: list[str]) -> list[Unit]:
    """Those that are to be killed and still stand, the ones known to be dead left out."""
    a, frame = q.arena, s.frame
    units = [unit for unit in frame.units if unit.kind is UnitKind.MONSTER and (unit.name or "").strip() in names]
    a.named |= {unit.key: unit.cell for unit in units}
    a.killed |= {unit.key for unit in units if not unit.alive}
    for event in frame.events:
        died = event.type == events.DEATH or event.data.get("reason") == "died"
        if died and event.key in a.named:
            a.killed.add(event.key or "")
    return [unit for unit in units if unit.alive and unit.key not in a.killed]


def _shoot(s: Situation, q: QuestMemory, near: list[Unit], me: Cell, label: str) -> Outcome:
    a = q.arena
    if isinstance(arrows := combat.ammo(s), Intent):
        return arrows
    if s.waiting(ActionKind.ATTACK):
        return Hold(f"{label}，等待攻擊")
    a.look = None
    if s.me.attack_target is not None and s.now - a.attack_ms < BLOW_MS:
        return Hold(f"{label}，攻擊中")
    cell = nearest(me, [unit.cell for unit in near])
    unit = min((unit for unit in near if unit.cell == cell), key=lambda unit: unit.key)
    a.attack_ms = s.now
    return s.intent(ActionKind.ATTACK, {"target": unit.key}, Priority.COMBAT, label, f"攻擊{unit.name}", None)


def _look_round(s: Situation, q: QuestMemory, places: list[list[int]], me: Cell, reach: int, floor: Floor) -> None:
    """A place in sight with nothing there is done with, after a moment."""
    a = q.arena
    seen = [
        at
        for at, (x, y) in enumerate(places)
        if at not in a.visited and reaches(me, (x, y), reach) and floor.sees(me, (x, y))
    ]
    # Where one of them fell, or stood when it was last seen, there is no other.
    for cell in (cell for key, cell in a.named.items() if key in a.killed):
        apart, at = min((square_distance(cell, (x, y)), at) for at, (x, y) in enumerate(places))
        if apart <= STRAY_CELLS and at in seen:
            a.visited.add(at)
            seen.remove(at)
    if not seen:
        a.look = None
    elif a.look is None or a.look[0] != seen[0]:
        a.look = seen[0], s.now
    elif s.now - a.look[1] >= LOOK_MS:
        a.visited.add(seen[0])
        a.look = None


def _leave(s: Situation, q: QuestMemory, floor: Floor, then: list[list[int]], me: Cell, label: str) -> Outcome:
    """The switch, then the way out. Both work by being walked into. Some have no switch."""
    a = q.arena
    x, y, tolerance = then[min(a.then, len(then) - 1)]
    what = "去找開關" if a.then == 0 and len(then) > 1 else "走去出口"
    if s.me.attack_target is not None and not s.waiting(ActionKind.STOP_ATTACK):
        return s.intent(ActionKind.STOP_ATTACK, {}, Priority.DANGER, label, "已經打完", None)
    if s.waiting(ActionKind.MOVE_TO, ActionKind.STOP_ATTACK, ActionKind.ATTACK) or s.me.moving:
        return Hold(f"{label}，{what}")
    apart = square_distance(me, (x, y))
    if a.step_off and apart >= OFF_CELLS:
        a.step_off = False
    if apart <= tolerance and not a.step_off:
        a.on_it_ms = s.now if a.on_it_ms is None else a.on_it_ms
        if s.now - a.on_it_ms < ON_IT_MS:
            return Hold(f"{label}，{what}：已經到了，等反應")
        a.step_off = True
        if a.then:
            # It may not be open yet.
            a.then = 0
        elif len(then) == 1:
            # Not all of them have fallen, unless we have counted enough: look round once more.
            a.visited.clear()
    a.on_it_ms = None
    if a.step_off:
        way = floor.way(me, lambda cell: square_distance(cell, (x, y)) >= OFF_CELLS)
    else:
        way = floor.way(me, lambda cell: square_distance(cell, (x, y)) <= tolerance)
    if not way:
        return Hold(f"{label}，{what}：沒有不踩陷阱的路")
    return go(s, way[0], label, what)


def go(s: Situation, cell: Cell, label: str, why: str) -> Outcome:
    if s.memory.town.failed(ActionKind.MOVE_TO) >= MAX_REFUSALS:
        s.memory.town.failures.pop(ActionKind.MOVE_TO)
        return Halt("stuck", f"{label}：走不到 ({cell[0]}, {cell[1]})")
    return s.intent(ActionKind.MOVE_TO, {"x": cell[0], "y": cell[1]}, Priority.MOVE, label, why, None)


def _floor(arena: Mapping[str, Any]) -> Floor:
    data = arena["floor"]
    return _built((data["at"][0], data["at"][1]), tuple(data["rows"]))


@lru_cache(maxsize=4)
def _built(at: Cell, rows: tuple[str, ...]) -> Floor:
    return Floor(at, rows)
