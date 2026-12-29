"""The three tests of the rangers, one after the other on one map, by the clock of the server: shoot the one with the
right name; run past plants to somebody with bombs in the bag; have a wolf hit eggs while we cannot move.

What they are made of stands in the quest's file (``trial_data`` of kind ``ranger``; the words are explained in
tools/datagen/build_agent_jobs.py). Nobody else has a turn here, as in the arena."""

from __future__ import annotations

from collections.abc import Mapping
from dataclasses import replace
from typing import Any

from ro_agent.behavior import combat
from ro_agent.behavior.job_quest import arena, dialog
from ro_agent.behavior.job_quest.floor import Floor, nearest
from ro_agent.behavior.job_quest.progress import within
from ro_agent.behavior.job_quest.state import Course, QuestMemory
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town.places import Place, npc_at
from ro_agent.behavior.town.state import count
from ro_agent.config.job_quests import QuestStep
from ro_agent.engine.types import ActionKind, BagItem, Cell, Intent, Priority, Unit, UnitKind
from ro_agent.rules.geometry import square_distance

# A cell on foot takes 150 ms; this is with the corners and what hits us on the way.
CELL_MS = 230
# The next walk begins before this one ends.
EARLY = 4
# Between two bombs or two potions. A bomb goes off three seconds after it was put down, five cells wide.
USE_MS = 250
BLAST = 4
# The staff gives a hundred small potions, more than one can drink on the way: from the first blow on. Seen live: from
# 75 % on a sniper came to the last six plants with 4,093 of 6,219 HP, and fell among them twice.
DRINK_PCT = 97
# A blow ends the walk, and the order for it stays open: after so long on one spot it is given again.
HALTED_MS = 250
# Somebody can be spoken to from here.
NPC_CELLS = 3
BLOW_MS = 1_500
# What is this near would be in sight if it still stood.
IN_SIGHT = 11
# From so far we shoot at most. A plant that is not seen from there after a moment is gone.
SHOT_CELLS = 13
GONE_MS = 600
# Shot at for so long and still not hurt: something is in the way that we do not know of.
UNHURT_MS = 6_000
# The order to the wolf is given again after this.
ORDER_MS = 1_200
STONE_MS = 4_000


def step(s: Situation, q: QuestMemory, name: str, step: QuestStep) -> Outcome:
    me, trial = s.me.cell, step.trial
    if me is None:
        return Hold(f"{name}：自己的位置未知")
    for room in trial.get("waits", ()):
        if within(tuple(room["box"]), me):
            q.course = Course()
            return _armed(s, step, name) or arena.wait(s, q, name, room, me)
    for number, room in enumerate(trial.get("rooms", ())):
        if within(tuple(room["box"]), me):
            if q.course.room != number:
                q.course = Course(room=number, entered_ms=s.now)
            # Seen live: the second and third time she went in with a quarter of her HP, for she had rested once.
            q.arena.rested, q.arena.rest_ms = False, None
            if s.me.sitting:
                return arena.stand_up(s, name)
            return TESTS[room["test"]](s, q, f"{name}：第 {number + 1} 項測驗", step, room, me)
    return Halt("quest_stuck", f"{name}：在試煉場裡，但不在任何一關（{me[0]}, {me[1]}）")


def _armed(s: Situation, step: QuestStep, label: str) -> Outcome:
    """The bow and the arrows that were given."""
    for item_id in (*step.wear, *step.arms):
        ours = [item for item in s.frame.bag if item.item_id == item_id and item.amount > 0]
        ammo = item_id in step.arms
        if not ours or any(item.equipped for item in ours) or (ammo and s.me.ammo_item_id == item_id):
            continue
        kind = ActionKind.EQUIP_AMMO if ammo else ActionKind.EQUIP
        if s.waiting(kind):
            return Hold(f"{label}，裝上{ours[0].name or item_id}")
        best = min(ours, key=lambda item: item.index)
        args = best.args()
        return s.intent(kind, args, Priority.SUPPORT, f"裝上{best.name or item_id}", label, None)
    return None


# --- the first: by name --------------------------------------------------------------------------


def _by_name(s: Situation, q: QuestMemory, label: str, step: QuestStep, room: Mapping[str, Any], me: Cell) -> Outcome:
    a = q.arena
    if (out := _armed(s, step, label)) is not None:
        return out
    prey = [u for u in _monsters(s) if (u.name or "").strip() in room["kill"]]
    on = s.me.attack_target
    if not prey:
        if on is not None and not s.waiting(ActionKind.STOP_ATTACK):
            return s.intent(ActionKind.STOP_ATTACK, {}, Priority.DANGER, label, "打錯會扣分", None)
        stand = (room["stand"][0], room["stand"][1])
        if square_distance(me, stand) > 1 and not s.waiting(ActionKind.MOVE_TO) and not s.me.moving:
            return arena.go(s, stand, label, "站到中間")
        return Hold(f"{label}，等{room['kill'][0]}出現")
    cell = nearest(me, [unit.cell for unit in prey])
    target = min((unit for unit in prey if unit.cell == cell), key=lambda unit: unit.key)
    if s.waiting(ActionKind.ATTACK) or (on == target.key and s.now - a.attack_ms < BLOW_MS):
        return Hold(f"{label}，攻擊{target.name}")
    a.attack_ms = s.now
    return s.intent(ActionKind.ATTACK, {"target": target.key}, Priority.COMBAT, label, f"攻擊{target.name}", None)


def _monsters(s: Situation) -> list[Unit]:
    return [u for u in s.frame.units if u.kind is UnitKind.MONSTER and u.alive and u.hp != 0]


# --- the second: past the plants -----------------------------------------------------------------


def _with_bombs(
    s: Situation, q: QuestMemory, label: str, step: QuestStep, room: Mapping[str, Any], me: Cell
) -> Outcome:
    """The time before the errand is taken is for shooting, from where no plant reaches: with the papers in the bag we
    are too heavy to strike. Then all the bombs are dropped at a run and left behind, and we go to the end."""
    c, floor = q.course, Floor.of(room["floor"])
    gone = s.now - c.entered_ms
    label += f"，剩 {max(0, room['limit_ms'] - gone) // 1000} 秒"
    if (out := _armed(s, step, label)) is not None:
        return out
    _see_the_dead(s, c, room, me)
    if not count(s.frame.bag, room["papers"]):
        staff = Place(room["map"], (room["staff"][0], room["staff"][1]))
        back = CELL_MS * square_distance(me, staff.cell)
        npc = npc_at(s.frame, staff)
        begun = npc is not None or c.leg or any(m.unit.class_id in _reaches(room) for m in s.monsters)
        if not begun:
            return Hold(f"{label}，等測驗開始")
        c.leg = 1
        if gone + back < room["errand_ms"] and (out := _thin_out(s, c, floor, room, label, me)) is not None:
            return out
        if s.me.attack_target is not None and not s.waiting(ActionKind.STOP_ATTACK):
            return s.intent(ActionKind.STOP_ATTACK, {}, Priority.DANGER, label, "該去領東西了", None)
        if npc is None or square_distance(me, npc.cell) > NPC_CELLS:
            return _run(s, c, floor, me, staff.cell, NPC_CELLS - 1, label, "回去找工作人員")
        return dialog.begin(s, q, npc, step, label)
    goal = (room["goal"][0], room["goal"][1])
    bombs = _item(s, room["bombs"])
    if bombs is not None or s.now - s.memory.last_used.get(f"item:{room['bombs']}", -USE_MS) < USE_MS:
        if square_distance(me, goal) <= BLAST + 2:
            # Not with any of them left.
            goal = me[0] - BLAST - 2, me[1] - BLAST - 2
    drink = _item(s, room["potion"])
    low = s.me.hp is not None and s.me.max_hp and s.me.hp * 100 < DRINK_PCT * s.me.max_hp
    item = bombs or (drink if low else None)
    if item is not None and (used := _use(s, item, label, moving=item is drink or c.to is not None)) is not None:
        return used
    return _run(s, c, floor, me, goal, 0, label, "帶著文件往前跑")


def _use(s: Situation, item: BagItem, label: str, *, moving: bool) -> Intent | None:
    late = s.now - s.memory.last_used.get(f"item:{item.item_id}", -USE_MS) < USE_MS
    if s.waiting(ActionKind.USE_ITEM) or late or not moving:
        return None
    return s.use(item, f"使用{item.name or item.item_id}，還有 {item.amount:,} 個", label, None)


def _item(s: Situation, item_id: int) -> BagItem | None:
    return next((item for item in s.frame.bag if item.item_id == item_id and item.amount > 0), None)


def _reaches(room: Mapping[str, Any]) -> dict[int, int]:
    """Class to how far it reaches."""
    return {mob: reach for mob, _, _, reach in room["plants"]}


def _see_the_dead(s: Situation, c: Course, room: Mapping[str, Any], me: Cell) -> None:
    """They never move, so where one has stood and none is seen, it has fallen."""
    there = {(m.unit.class_id, m.unit.cell) for m in s.monsters}
    if not c.leg or s.frame.ready is False:
        return
    for at, (mob, x, y, _) in enumerate(room["plants"]):
        if square_distance(me, (x, y)) <= IN_SIGHT and (mob, (x, y)) not in there:
            c.cleared.add(at)


def _thin_out(s: Situation, c: Course, floor: Floor, room: Mapping[str, Any], label: str, me: Cell) -> Outcome:
    """The next plant of those to be shot, from where none of them reaches us. None: no more of them."""
    left = {(x, y): (at, reach) for at, (_, x, y, reach) in enumerate(room["plants"]) if at not in c.cleared}
    cell = next(((x, y) for x, y in room["shoot"] if (x, y) in left), None)
    if cell is None:
        return None
    if s.waiting(ActionKind.MOVE_TO, ActionKind.ATTACK, ActionKind.STOP_ATTACK) or s.me.casting:
        return Hold(f"{label}，清出一條路")
    reach = min(s.me.attack_range or 1, SHOT_CELLS)

    def fits(at: Cell) -> bool:
        safe = all(square_distance(at, other) > far for other, (_, far) in left.items())
        return safe and (at[0] - cell[0]) ** 2 + (at[1] - cell[1]) ** 2 <= reach * reach and floor.sees(at, cell)

    if fits(me):
        if s.me.moving:
            return Hold(f"{label}，清出一條路")
        target = next((m for m in s.monsters if m.unit.cell == cell), None)
        if target is None:
            c.there_ms = s.now if c.there_ms is None else c.there_ms
            if s.now - c.there_ms >= GONE_MS:
                c.there_ms = None
                c.cleared.add(left[cell][0])
            return Hold(f"{label}，等植物出現")
        if s.me.attack_target != target.unit.key or target.unit.hp is not None or c.there_ms is None:
            c.there_ms = s.now
        elif s.now - c.there_ms >= UNHURT_MS:
            c.there_ms = None
            c.cleared.add(left[cell][0])
            return Hold(f"{label}，打不到{target.label}，先不管牠")
        s.target = replace(target, forbidden=None, passed_over=None, leave_alone=None, soon=False)
        s.monsters = [s.target if m.unit.key == target.unit.key else m for m in s.monsters]
        # The settings say how near a hunter likes it. Here no nearer place is safe: seen live, 40 seconds of plain
        # arrows at one plant with all of the SP left.
        s.stand_off = reach
        if (skill := combat.attack_rules(s)) is not None:
            return skill
        a = s.memory.quest.arena
        if s.me.attack_target == target.unit.key and s.now - a.attack_ms < 2 * BLOW_MS:
            return Hold(f"{label}，攻擊{target.label}")
        a.attack_ms = s.now
        return s.intent(ActionKind.ATTACK, {"target": target.unit.key}, Priority.COMBAT, label, "清出一條路", None)
    if s.me.moving:
        return Hold(f"{label}，走動中")
    way = floor.way(me, fits)
    if not way:
        # No such place: this one is left for the run.
        c.cleared.add(left[cell][0])
        return Hold(f"{label}，這一隻繞過去")
    return arena.go(s, way[0], label, f"站到打得到 ({cell[0]}, {cell[1]})、牠們打不到的地方")


def _run(s: Situation, c: Course, floor: Floor, me: Cell, goal: Cell, near: int, label: str, why: str) -> Outcome:
    """Without a stop at the corners."""
    if s.me.moving or s.me.cell != c.last:
        c.last, c.halted_ms = s.me.cell, s.now
    going = s.waiting(ActionKind.MOVE_TO) is not None or s.me.moving
    if s.now - c.halted_ms >= HALTED_MS:
        # Seen live: nine seconds for twenty cells, most of them spent standing where the plants reach.
        c.halted_ms, going = s.now, False
    if going and c.to is not None and square_distance(me, c.to) > EARLY:
        return Hold(f"{label}，{why}")
    if not floor.safe(goal):
        goal = min(
            ((x + floor.at[0], y + floor.at[1]) for y, row in enumerate(floor.rows) for x, _ in enumerate(row)),
            key=lambda cell: (not floor.safe(cell), square_distance(cell, goal), cell),
        )
    way = floor.way(me, lambda cell: square_distance(cell, goal) <= near)
    if way is None:
        return Hold(f"{label}，{why}：找不到路")
    if not way:
        c.to = None
        return Hold(f"{label}，{why}：到了")
    to = way[1] if len(way) > 1 and square_distance(me, way[0]) <= EARLY else way[0]
    if going and to == c.to:
        return Hold(f"{label}，{why}")
    c.to = to
    return arena.go(s, to, label, why)


# --- the third: the wolf -------------------------------------------------------------------------


def _with_the_wolf(
    s: Situation, q: QuestMemory, label: str, step: QuestStep, room: Mapping[str, Any], me: Cell
) -> Outcome:
    c, wolf = q.course, s.frame.mercenary
    there = Place(room["map"], (room["staff"][0], room["staff"][1]))
    npc = npc_at(s.frame, there)
    ours = wolf is not None and wolf.key is not None and wolf.alive is not False
    eggs = [unit for unit in _monsters(s) if unit.class_id in room["eggs"]]
    if eggs and ours:
        return _order(s, c, label, eggs, next((u for u in s.frame.units if wolf and u.key == wolf.key), None))
    if npc is None or c.leg == 2:
        # Whoever has let the test begin is gone, and it takes a while until the first egg.
        return Hold(f"{label}，等蛋出現")
    if square_distance(me, npc.cell) > NPC_CELLS:
        return _wait_or_go(s, label, npc.cell)
    flute = _item(s, room["flute"])
    if not ours and flute is not None:
        return _use(s, flute, label, moving=True) or Hold(f"{label}，等狼出來")
    if q.told_ms is not None and s.now - q.told_ms < STONE_MS:
        return Hold(f"{label}，等測驗開始")
    return dialog.begin(s, q, npc, step, label)


def _wait_or_go(s: Situation, label: str, cell: Cell) -> Outcome:
    if s.waiting(ActionKind.MOVE_TO) or s.me.moving:
        return Hold(f"{label}，走過去")
    return arena.go(s, (cell[0] - 1, cell[1]), label, "走過去")


def _order(s: Situation, c: Course, label: str, eggs: list[Unit], wolf: Unit | None) -> Outcome:
    """The one it is at first; then the nearest, for each of them stands for ten seconds only."""
    keys = {unit.key for unit in eggs}
    if c.target not in keys:
        at = wolf.cell if wolf is not None else s.me.cell or eggs[0].cell
        c.target, c.there_ms = min(eggs, key=lambda unit: (square_distance(at, unit.cell), unit.key)).key, None
    if s.waiting(ActionKind.COMPANION_ATTACK) or (c.there_ms is not None and s.now - c.there_ms < ORDER_MS):
        return Hold(f"{label}，狼去打蛋")
    c.there_ms = s.now
    args = {"which": "mercenary", "target": c.target}
    return s.intent(ActionKind.COMPANION_ATTACK, args, Priority.COMBAT, label, "叫狼去打蛋", None)


TESTS = {"name": _by_name, "bombs": _with_bombs, "wolf": _with_the_wolf}
