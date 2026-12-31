"""Walking: retreat, closing in, stepping back and the round along the waypoints (263 §6.1, §10).

The terrain is not known here. A goal that turns out not to be walkable is refused or shows no progress, and then a
shorter step is tried, the next waypoint, and in the end the run pauses.
"""

from __future__ import annotations

from collections.abc import Sequence
from dataclasses import replace

from ro_agent.behavior import close_up
from ro_agent.behavior.memory import GIVE_UP_MS, STEP_SIZES, Memory, near
from ro_agent.behavior.monsters import Assessed, in_avoid_zone, on_lock_map, outside_area, rally_cell
from ro_agent.behavior.sights import on_the_way_back
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import departure
from ro_agent.behavior.town.places import Place
from ro_agent.behavior.town.state import place_of
from ro_agent.engine.types import NO_WAY, ActionKind, Cell, Intent, Priority, SourceRef
from ro_agent.rules import pits, room_table
from ro_agent.rules.blasts import FULL_SIGHT
from ro_agent.rules.geometry import beyond, in_polygon, line, square_distance, towards
from ro_agent.rules.one_a_blow import ONE_A_BLOW

# Waypoints given up in a row before the run pauses: "at most two new plans" (263 §10).
MAX_FAILURES = 2
# How long a step aside may take.
ASIDE_STEP_MS = 1_000
# A cell to step aside to may be a wall: the next one is tried after this long.
ASIDE_MS = 1_500
# At the rally point: how long to wait for things to get better, and how many tries a fight gets.
REGROUP_MS = 60_000
# A healer who got up at the save point has some maps to walk.
WALK_BACK_MS = 420_000
MAX_REGROUPS = 3
# At the rally point a monster this near has come along.
CASTER_CELLS = 3
# How long a monster is left out when the way to it goes through an avoid zone. Either of us may move.
NO_WAY_MS = 5_000
# After so long without a reason to gather, the next one is a new one.
REGROUP_GAP_MS = 5_000
ZONE_MS = 500
# On open ground a round is walked in steps this long: the game finds the way and goes on without a stop, and its
# answer to a longer walk could come too late (ticket_book.ANSWER_MS). A way round of more than LONG_WAY is left to
# its navigation.
LONG_STEP, LONG_WAY = 40, 60
# So near the end of a step the next one is asked for, so that the character never stands still between two.
NEXT_CELLS = 4
# How long to stay with a monster until the game can tell whether somebody else fights it; it needs 1.5 s.
UNSURE_MS = 2_000
# For so long we try to come near to one of those that a quest wants, before we fly on.
NEARER_MS = 8_000
# Without a round: how far each walk goes, the farthest first, and how many places are kept in mind.
ROAM_CELLS = (32, 20, 10)
# A part of the map so wide has been looked at when we were in it: from its middle all of it is in sight.
PART_CELLS = 16
# When the game finds no way to a cell, it is not asked for the others in a corner so wide from here again.
CORNER_CELLS = 8
ROAMED = 24


# So far from a boss we are not to meet it is not to be seen any more, and one cell is left for its next step.
CLEAR_CELLS = FULL_SIGHT + 1
# So many ways out of its sight may be refused in a row, then we wait before the next ones.
MAX_TURNS, TURN_AGAIN_MS = 12, 10_000


# A portal takes who comes this near its middle: most are 3 to 5 cells wide. Of the wider ones
# all of it is known (rules.wide_portals_table), and what still takes us is learned (TownMemory.exits).
PORTAL_CELLS = 3


def walk(
    s: Situation,
    goal: Cell,
    priority: Priority,
    label: str,
    reason: str,
    source: SourceRef | None,
    stride: int | None = None,
    max_steps: int | None = None,
    onward: bool = False,
) -> Outcome:
    """``onward``: ask for the next step before this one ends."""
    if s.me.cell is None:
        return Hold("自己的位置未知，先不移動")
    if s.memory.patrol.failures >= MAX_FAILURES:
        why = f"連續換了 {MAX_FAILURES} 次路線都走不動，停在 {text(s.me.cell)}"
        return _hit_back(s, why) if s.attackers else Halt("stuck", why)
    if s.me.sitting:
        return stand_up(s, f"要{label}，先起身", priority)
    step = towards(s.me.cell, goal, stride or STEP_SIZES[s.memory.patrol.shrink])
    going = s.waiting(ActionKind.MOVE_TO)
    if going is not None:
        heading = (going.args.get("x", 0), going.args.get("y", 0))
        nearer = square_distance(heading, goal) < square_distance(s.me.cell, goal)
        ending = onward and heading != goal and square_distance(s.me.cell, heading) <= NEXT_CELLS
        if heading == step or (nearer and not ending and s.memory.patrol.stalled_ms <= going.created_ms):
            return Hold(f"{label}：正在走向 {text(heading)}")
    args = {"x": step[0], "y": step[1]} | ({} if max_steps is None else {"max_steps": max_steps})
    return s.once_sent(s.intent(ActionKind.MOVE_TO, args, priority, label, reason, source), _walks_on)


def _walks_on(memory: Memory) -> None:
    memory.walks_up = False


def _walks_up(memory: Memory) -> None:
    memory.walks_up = True


def on_the_way(out: Outcome) -> Outcome:
    """While we get away there is time for a potion."""
    return replace(out, yields=True) if isinstance(out, Hold) else out


def stand_up(s: Situation, why: str, priority: Priority) -> Outcome:
    if (refused := s.memory.why_suspended("sit")) is not None:
        return Hold(f"無法起身：{refused}")
    if s.waiting(ActionKind.SET_SITTING):
        return Hold("等待起身的結果")
    return s.intent(ActionKind.SET_SITTING, {"sitting": False}, priority, "起身", why, s.where("sit_auto"))


def leave(s: Situation, code: str, why: str, armed: bool = True) -> Outcome:
    """Go to the retreat point; without one, or once there, hand over to the player, but not while something is at us
    that we can hit (``armed``).

    A boss fight has a rally point instead, where the party gathers for the next try; only so many times.
    """
    if code == "no_supply" and (home := departure.request(s, code, why, urgent=True)) is not None:
        return home
    rally = rally_cell(s.me.map, s.profile)
    point = rally or s.config.lock_map.retreat_point
    strikes = armed and bool(s.attackers)
    if point is None:
        if strikes:
            return _hit_back(s, why)
        return Halt(code, f"{why}；沒有設定撤退點，暫停交給玩家")
    if not on_lock_map(s.me.map, s.profile):
        why = f"{why}；不在練功地圖，撤退點用不上"
        return _hit_back(s, why) if strikes else Halt(code, why)
    goal = (point[0], point[1])
    name, key = ("集合點", ("encounter", "rally_point")) if rally else ("撤退點", ("lock_map", "retreat_point"))
    if near(s.me.cell, goal, 2):
        if rally:
            return _regroup(s, code, why, strikes)
        return _hit_back(s, why) if strikes else Halt(code, f"{why}；已在{name}")
    s.memory.regroup_ms = None
    label, source = f"撤退到{name} {text(goal)}" if rally else f"撤退到 {text(goal)}", s.where(*key)
    # No time to try every shorter step at a wall.
    blocked = bool(s.memory.patrol.shrink or s.memory.patrol.failures)
    led = _led_by_the_client(s, Place(s.me.map or "", goal), label, why, source, blocked, Priority.DANGER)
    return led or walk(s, goal, Priority.DANGER, label, why, source)


def is_retreat_clear(s: Situation, seen: Sequence[Assessed]) -> bool:
    """The retreat point is no place to go to while they can see it, nor when the way there leads nearer to them. Seen
    live: three cells away from such a point it was led back to it, again and again."""
    point, me = s.config.lock_map.retreat_point, s.me.cell
    if point is None or me is None:
        return True
    goal, now = (point[0], point[1]), _apart(me, seen)
    return _apart(goal, seen) >= CLEAR_CELLS and all(_apart(cell, seen) >= now for cell in line(me, goal))


def out_of_sight(s: Situation, seen: Sequence[Assessed], why: str, source: SourceRef | None) -> Outcome:
    """On foot away from what we are not to meet, until it is not to be seen any more. None: there is no way that leads
    farther from it. Where it stood is kept clear of for a while (``_is_nearer``), or the round would lead us back."""
    me, memory = s.me.cell, s.memory.patrol
    if me is None:
        return None
    for one in seen:
        s.memory.shunned[one.unit.key] = one.unit.cell, s.now
    goal = memory.away
    refused = goal is not None and s.memory.why_suspended(f"cell:{goal[0]}:{goal[1]}") is not None
    if goal is not None and (refused or memory.shrink or memory.failures):
        # Another way is tried, not a shorter step on the same one.
        memory.walls = [*memory.walls, goal][-2 * ROAMED :]
        memory.shrink = memory.failures = 0
        memory.turned += 1
        goal = None
        if memory.turned >= MAX_TURNS:
            memory.turned = 0
            s.memory.suspend("away", s.now + TURN_AGAIN_MS, "四周都走不過去")
    if goal is None or near(me, goal, 0) or not _leads_away(s, me, goal, seen):
        goal = _way_from(s, me, seen)
    memory.away = goal
    closed = "沒有離牠更遠的路" if goal is None else s.memory.why_suspended("away")
    if goal is None or closed is not None:
        s.skip("走出視野", closed or "", source)
        return None
    far = square_distance(me, goal)
    out = walk(
        s, goal, Priority.DANGER, f"走出{seen[0].label}的視野，到 {text(goal)}", why, source, far, far + far // 2 + 2
    )
    return None if isinstance(out, Halt) else out


def _way_from(s: Situation, me: Cell, seen: Sequence[Assessed]) -> Cell | None:
    """The cell farthest from all of them, of those around us that may be walked to without coming nearer."""
    walls = s.memory.patrol.walls
    for wary, far in [(w, far) for w in (True, False) for far in STEP_SIZES]:
        cells = [
            cell
            for dx in (-1, -0.5, 0, 0.5, 1)
            for dy in (-1, -0.5, 0, 0.5, 1)
            if max(abs(dx), abs(dy)) == 1
            and min(cell := (me[0] + int(dx * far), me[1] + int(dy * far))) > 0
            and s.memory.why_suspended(f"cell:{cell[0]}:{cell[1]}") is None
            and not (wary and any(square_distance(cell, wall) <= far // 2 for wall in walls))
            and _leads_away(s, me, cell, seen)
        ]
        if cells:
            return max(cells, key=lambda c: (_apart(c, seen), c))
    return None


def _apart(cell: Cell, seen: Sequence[Assessed]) -> int:
    return min(square_distance(cell, one.unit.cell) for one in seen)


def _leads_away(s: Situation, me: Cell, goal: Cell, seen: Sequence[Assessed]) -> bool:
    now = _apart(me, seen)
    if _apart(goal, seen) <= now or any(_apart(cell, seen) < now for cell in line(me, goal)):
        return False
    return not (_on_portal(s, goal) or is_barred(s, goal) or _crosses(s, goal))


def _hit_back(s: Situation, why: str) -> Outcome:
    """To hand over now would leave the character standing there to be beaten. It fights until nothing is at us."""
    s.skip("暫停", f"{why}；沒有更安全的地方，正被攻擊，先還手")
    return None


def _regroup(s: Situation, code: str, why: str, strikes: bool) -> Outcome:
    memory = s.memory
    if code == "danger" and not any(near(s.me.cell, m.unit.cell, CASTER_CELLS) for m in s.attackers):
        # A cast is over in a moment, however many there are, and who casts it over there does not hit us here.
        return Hold(f"在集合點重整：{why}")
    if strikes:
        if code == "healer_dead":
            # Without a healer we keep out of the fight, but we do hit back.
            return None
        return _hit_back(s, f"{why}；在集合點仍被攻擊")
    if memory.regroup_ms is None or s.now - memory.regroup_seen_ms > REGROUP_GAP_MS:
        memory.regroup_ms = s.now
        memory.regroups += 1
    memory.regroup_seen_ms = s.now
    if memory.regroups > MAX_REGROUPS:
        return Halt(code, f"{why}；已重新集合 {MAX_REGROUPS} 次")
    coming = code == "healer_dead" and memory.sights.healer_fell and on_the_way_back(s.frame)
    patience = WALK_BACK_MS if coming else REGROUP_MS
    if s.now - memory.regroup_ms >= patience:
        return Halt(code, f"{why}；在集合點等了 {patience // 1000} 秒沒有好轉")
    return Hold(f"在集合點重整：{why}")


def close_in(s: Situation, target: Assessed, reach: int | None = None) -> Outcome:
    """Up to the distance of the settings, or nearer where the skill ``reach``es no further."""
    if s.me.cell is None:
        return Hold("自己的位置未知，先不移動")
    wanted = min(s.config.combat.preferred_distance, reach or s.config.combat.preferred_distance)
    apart = square_distance(s.me.cell, target.unit.cell)
    approach = s.memory.approach_to(target.unit.key, s.me.cell, s.now)
    if approach.leads_nowhere(s.now):
        why = "走不到，先放棄"
        s.skip(target.label, why, s.where("lock_map", "max_chase_cells"))
        s.memory.suspend(f"unit:{target.unit.key}", s.now + GIVE_UP_MS, why)
        s.memory.approach = None
        return None
    goal = towards(s.me.cell, target.unit.cell, max(1, apart - wanted))
    if approach.refused:
        # The cell in a straight line may be a tree. The one it stands on can be walked on for sure.
        goal = target.unit.cell
    if no_way(s, target, goal):
        return None
    reason = f"距離 {apart} 格，走到 {wanted} 格內"
    source = s.where("combat", "preferred_distance")
    # A monster behind a wall is not worth the long way round: that leads out of the hunting ground and back.
    most = round_about(s, apart)
    return _walk_up(s, goal, f"接近{target.label}", reason, source, most)


def round_about(s: Situation, apart: int = 0) -> int:
    """How many cells the way to a monster may be, trees and corners gone round."""
    area = s.config.lock_map
    return round(area.detour_times * max(area.max_chase_cells, apart))


def has_just_moved(s: Situation) -> bool:
    """After a step back there is time for a shot before the next one."""
    last = s.memory.last_used.get("move")
    return last is not None and s.now - last < s.config.combat.kite_pause_sec * 1000


def round_the_wall(s: Situation, target: Assessed) -> Outcome:
    """Up to a monster a wall hides from us, on foot.

    An attack does nothing there: the server wants a free line and does not say that it has none. Seen live: a thief
    stood three cells from a geographer behind a pillar for five minutes and asked for the same blow every 3 seconds.
    """
    if s.me.cell is None:
        return Hold("自己的位置未知，先不移動")
    approach = s.memory.approach_to(target.unit.key, s.me.cell, s.now)
    if approach.leads_nowhere(s.now):
        why = "隔著牆，走不過去，先放棄"
        s.skip(target.label, why, s.where("lock_map", "max_chase_cells"))
        s.memory.suspend(f"unit:{target.unit.key}", s.now + GIVE_UP_MS, why)
        s.memory.approach = None
        return None
    goal = target.unit.cell
    if no_way(s, target, goal):
        return None
    most = round_about(s, square_distance(s.me.cell, goal))
    source = s.where("lock_map", "check_line_of_sight")
    return _walk_up(s, goal, f"接近{target.label}", "隔著牆，繞過去打", source, most)


def _walk_up(s: Situation, goal: Cell, label: str, reason: str, source: SourceRef | None, most: int) -> Outcome:
    """That the round could not go on says nothing about the way to this monster. Seen in a pit without a way out: nine
    of eleven monsters on open ground were given up the moment they came into sight."""
    s.memory.patrol.failures = s.memory.patrol.shrink = 0
    out = walk(s, goal, Priority.COMBAT, label, reason, source, max_steps=most)
    return s.once_sent(out, _walks_up) if isinstance(out, Intent) and out.kind is ActionKind.MOVE_TO else out


def no_way(s: Situation, target: Assessed, goal: Cell) -> bool:
    if not crosses_avoid_zone(s, goal):
        return False
    if not _crosses(s, goal, lasting=True):
        # A cast that is about to land or ground that burns: over in a moment.
        landing = any(square_distance(goal, centre) <= reach for centre, reach in s.zones)
        why, left_out = "走過去會進到詠唱的落點" if landing else "走過去會穿過地面危險區", ZONE_MS
        if s.portals and not _crosses(s, goal, portals=False):
            why = "走過去會踩到傳點"
        elif s.me.cell is not None and any(_is_nearer(s, s.me.cell, cell) for cell in line(s.me.cell, goal)):
            why = "走過去會被要避開的王看到"
    else:
        why, left_out = "走過去會穿過禁入區", NO_WAY_MS
    s.skip(target.label, why, s.where("lock_map", "avoid_zones"))
    # So that another target gets its turn.
    s.memory.suspend(f"unit:{target.unit.key}", s.now + left_out, why)
    return True


def step_back(s: Situation, target: Assessed) -> Outcome:
    """Keep a ranged character away from what gets too close."""
    limit = s.config.combat.kite_when_closer_than
    me = s.me.cell
    if limit == 0 or me is None or s.hand_to_hand:
        return None
    if s.sheltered:
        s.skip("拉開距離", "站在暗之障壁裡，近的打不到", s.where("combat", "kite_when_closer_than"))
        return None
    if s.stands:
        s.skip("拉開距離", "這裡時間不夠，HP 還夠就站著打", s.where("combat", "kite_when_closer_than"))
        return None
    wanted = max(limit, s.config.combat.preferred_distance)
    after_us = [
        m
        for m in s.monsters
        if (m.unit.key in s.on_us or m is target) and m.unit.hp != 0 and not s.memory.as_good_as_dead(m.unit)
        # A herb does nothing to us. Seen live: ten seconds of a blow and a walk away, a blow and a walk away.
        if m.unit.class_id not in ONE_A_BLOW
    ]
    going = s.waiting(ActionKind.MOVE_TO)
    if (
        going is not None
        and (going.args.get("x"), going.args.get("y")) == s.memory.retreat
        and s.memory.patrol.stalled_ms <= going.created_ms
        and any(square_distance(me, m.unit.cell) < wanted for m in after_us)
    ):
        # To shoot as soon as it is out of reach would end the walk after a cell or two, and it is back at once.
        return Hold("正在拉開距離")
    close = [m for m in after_us if square_distance(me, m.unit.cell) < limit]
    if not close:
        return None
    source = s.where("combat", "kite_when_closer_than")
    nearest = min(square_distance(me, m.unit.cell) for m in close)
    why = s.memory.why_suspended("kite") or close_up.stays(s, close)
    if why is not None:
        s.skip("拉開距離", why, source)
        return None

    def room(cell: Cell) -> int:
        return min(square_distance(cell, m.unit.cell) for m in close)

    if going is not None and s.memory.patrol.stalled_ms > going.created_ms:
        s.memory.suspend("kite", s.now + round(s.config.combat.cornered_sec * 1000), "退不開，留在原地打")
        s.skip("拉開距離", "退不開，留在原地打", source)
        return None
    if going is not None and room((going.args.get("x", 0), going.args.get("y", 0))) >= limit:
        return Hold("正在拉開距離")
    if has_just_moved(s):
        s.skip("拉開距離", "剛退開過，先攻擊", source)
        return None
    # A way that is closed says nothing about the round we walk, and we are fighting, not stuck.
    s.memory.patrol.failures = s.memory.patrol.shrink = 0
    cells = [
        cell
        for steps in range(max(1, limit - nearest), wanted - nearest + 1)
        for dx in (-1, 0, 1)
        for dy in (-1, 0, 1)
        if (dx, dy) != (0, 0)
        and (cell := (me[0] + dx * steps, me[1] + dy * steps))[0] >= 0
        and cell[1] >= 0
        and s.memory.why_suspended(f"cell:{cell[0]}:{cell[1]}") is None
        and outside_area(cell, s.profile, s.me.map) is None
        and not crosses_avoid_zone(s, cell)
    ]
    if (
        not cells
        or room(best := max(cells, key=lambda c: (room(c), -abs(c[0] - me[0]) - abs(c[1] - me[1]), c))) < limit
    ):
        s.skip("拉開距離", "沒有可以退的格子", source)
        return None
    reason = f"{close[0].label}在 {nearest} 格內，少於 {limit} 格"
    out = walk(s, best, Priority.COMBAT, "拉開距離", reason, source)
    if not isinstance(out, Intent):
        # Being stuck while stepping back is no reason to stop: fight where we stand.
        return None if isinstance(out, Halt) else out
    left = {m.unit.key: (s.now, me) for m in close}
    leads_to = (out.args["x"], out.args["y"]) if out.kind is ActionKind.MOVE_TO else None

    def steps_back(memory: Memory) -> None:
        memory.stepped_from, memory.retreat = left, leads_to

    return s.once_sent(out, steps_back)


def off_its_cell(s: Situation, target: Assessed) -> Outcome:
    """One cell aside, for a skill the server refuses to whoever stands where the target stands, or with a wall
    behind it."""
    me = s.me.cell
    if (going := s.waiting(ActionKind.MOVE_TO)) is not None and s.now - going.created_ms < ASIDE_STEP_MS:
        return Hold("正在讓開一格")
    if me is None or s.memory.why_suspended("aside") is not None:
        return None
    its = target.unit.cell
    cells = [
        cell
        for dx, dy in ((0, 1), (1, 0), (0, -1), (-1, 0), (1, 1), (1, -1), (-1, -1), (-1, 1))
        if min(cell := (its[0] + dx, its[1] + dy)) >= 0
        and cell != me
        and all(s.now >= s.memory.no_room.get(place, 0) for place in (cell, beyond(cell, its)))
        and s.memory.why_suspended(f"cell:{cell[0]}:{cell[1]}") is None
        and outside_area(cell, s.profile, s.me.map) is None
        and not crosses_avoid_zone(s, cell)
    ]
    if not cells:
        return None
    # The terrain is not known: another one of them each time, and plain blows in between.
    cell = cells[s.now // ASIDE_MS % len(cells)]
    until = s.now + ASIDE_MS
    args = {"x": cell[0], "y": cell[1]}
    reason = f"{f'和{target.label}站在同一格' if me == its else f'{target.label}背後沒有空位'}，技能放不出來"
    out = s.intent(ActionKind.MOVE_TO, args, Priority.COMBAT, "讓開一格", reason, None)
    return s.once_sent(out, lambda memory: memory.suspend("aside", until, "剛讓開過"))


def _inside(polygon: Sequence[Sequence[int]]) -> list[Cell]:
    """A round within the polygon: halfway from its middle to each corner."""
    cx, cy = (sum(corner[i] for corner in polygon) // len(polygon) for i in (0, 1))
    halfway = [((x + cx) // 2, (y + cy) // 2) for x, y in polygon]
    return [cell for cell in halfway if in_polygon(cell, polygon)]


def patrol(s: Situation) -> Outcome:
    area = s.config.lock_map
    points = [(p[0], p[1]) for p in area.waypoints]
    source = s.where("lock_map", "waypoints")
    if not points and area.center and area.radius:
        # No waypoints written: go round the middle of the hunting ground.
        (cx, cy), (rx, ry) = area.center, (area.radius[0] // 2, area.radius[1] // 2)
        points = [(max(0, cx + dx * rx), max(0, cy + dy * ry)) for dx, dy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        source = s.where("lock_map", "center")
    elif not points and area.polygon:
        points, source = _inside(area.polygon), s.where("lock_map", "polygon")
    elif not points and area.map and not area.center:
        return _roam(s, s.where("lock_map", "map"))
    if not points:
        return Hold("沒有可打的目標，也沒有設定巡邏路點")
    if s.me.cell is None:
        return Hold("自己的位置未知，先不移動")
    memory, town = s.memory.patrol, s.memory.town
    flies = s.config.teleport_search.enabled and not s.memory.no_flights()
    if memory.landed:
        memory.landed = False
        here = s.me.cell
        memory.index = min(
            range(len(points)),
            key=lambda i: (room_table.apart(s.here, here, points[i]), square_distance(here, points[i]), i),
        )
    unreachable = 0
    # A portal in the way is gone round if another point can be had, else risked: a corridor may have no other way.
    for turn in range(2 * len(points)):
        number = memory.index % len(points)
        goal = points[number]
        place = Place(s.me.map or "", goal)
        if near(s.me.cell, goal, 2) or town.arrived == place:
            memory.failures, town.arrived = 0, None
        elif (closed := s.memory.why_suspended(f"way:{place}")) is not None:
            s.skip(f"路點 {number + 1}", f"走不到：{closed}", source)
            unreachable += turn < len(points)
        elif room_table.apart(s.here, s.me.cell, goal):
            s.skip(f"路點 {number + 1}", "在別的房間，沒有路過去", source)
            unreachable += turn < len(points)
        elif (outside := outside_area(goal, s.profile, s.me.map)) is not None and outside.name != "avoid_zones":
            # The next frame would call every monster there out of bounds.
            s.skip(f"路點 {number + 1}", outside.text, s.where("lock_map", outside.name))
        elif _on_portal(s, goal):
            s.skip(f"路點 {number + 1}", "在傳點上，走過去會換地圖", source)
        elif is_barred(s, goal) or _crosses(s, goal, portals=turn < len(points)):
            s.skip(
                f"路點 {number + 1}",
                "在禁入區、地面危險區或要避開的王附近，或路上會穿過（包括傳點）",
                s.where("lock_map", "avoid_zones"),
            )
        else:
            reason = f"沒有可打的目標{_searched(s)}，前往第 {number + 1}／{len(points)} 個路點"
            label = f"巡邏到 {text(goal)}"
            # A flight that looks for monsters gets its turn first (escape.search).
            blocked = memory.failures > 0 or memory.shrink > 0
            led = _led_by_the_client(s, place, label, reason, source, blocked, Priority.MOVE)
            return led or _walk_on(s, goal, label, reason, source)
        s.memory.next_waypoint()
    if unreachable == len(points) and not s.attackers:
        if flies and memory.failures < MAX_FAILURES:
            memory.failures = MAX_FAILURES
            return Hold("巡邏點都走不到，看能不能瞬移離開")
        return Halt("stuck", f"{unreachable} 個巡邏點都走不到，停在 {text(s.me.cell)}")
    if unreachable and len(points) > 1:
        # Only the point we stand on is left: look around until the others are tried again.
        return _roam(s, source)
    return Hold("沒有可打的目標，也沒有別的路點可去")


def _walk_on(s: Situation, goal: Cell, label: str, reason: str, source: SourceRef | None) -> Outcome:
    """In long steps where nothing on the way must be kept out of: only the straight line is looked at for that."""
    if s.memory.patrol.shrink or s.me.cell is None or not _open_ground(s, s.me.cell):
        return walk(s, goal, Priority.MOVE, label, reason, source, onward=True)
    return walk(s, goal, Priority.MOVE, label, reason, source, LONG_STEP, LONG_WAY, onward=True)


def _open_ground(s: Situation, me: Cell) -> bool:
    """Nothing within a long step that the game's own way round a corner could lead through."""
    if s.hazards or s.zones or any(square_distance(me, portal) <= LONG_STEP + PORTAL_CELLS for portal in s.portals):
        return False
    zones = s.config.lock_map.avoid_zones
    if pits.is_near(s.here, me, LONG_STEP):
        return False
    return not any(square_distance(me, (z.center[0], z.center[1])) <= LONG_STEP + z.radius for z in zones)


def _roam(s: Situation, source: SourceRef | None) -> Outcome:
    """Only the map is written: always on to where we have not been, and where there is no such place around us back the
    way we came. What is no ground the game refuses at once."""
    me, memory = s.me.cell, s.memory.patrol
    if me is None:
        return Hold("自己的位置未知，先不移動")
    memory.looked.add(_part(me))
    refused = memory.roam is not None and s.memory.why_suspended(f"cell:{memory.roam[0]}:{memory.roam[1]}") is not None
    if memory.roam is None or near(me, memory.roam, 2) or refused or memory.shrink or _crosses(s, memory.roam):
        if memory.roam is not None and (refused or memory.shrink):
            memory.walls = [*memory.walls, memory.roam][-2 * ROAMED :]
            memory.no_way.add((_part(me, CORNER_CELLS), _part(memory.roam, CORNER_CELLS)))
        memory.roam = _next_ground(s, me)
        # Another way is tried, not a shorter step on the same one.
        memory.shrink = memory.failures = 0
        if memory.roam is None:
            if s.config.teleport_search.enabled and not s.memory.no_flights():
                memory.failures = MAX_FAILURES
                return Hold("四周都走不過去，看能不能瞬移離開")
            why = f"四周都走不過去，停在 {text(me)}"
            return _hit_back(s, why) if s.attackers else Halt("stuck", why)
    goal = memory.roam
    reason = f"沒有可打的目標{_searched(s)}，到沒去過的地方找"
    return _walk_on(s, goal, f"巡邏到 {text(goal)}", reason, source)


def _part(cell: Cell, wide: int = PART_CELLS) -> Cell:
    return cell[0] // wide, cell[1] // wide


def _next_ground(s: Situation, me: Cell) -> Cell | None:
    """Seen live: 340 seconds up and down one long corridor. Of the cells around us the one farthest from where we had
    been was always at its other end, and the way on was behind us."""
    memory = s.memory.patrol
    if (cell := _new_ground(s, me, memory.roamed or [me], new=True)) is not None:
        if not memory.roamed or not near(me, memory.roamed[-1], 2):
            memory.roamed.append(me)
        return cell
    while memory.roamed:
        back = memory.roamed.pop()
        if not near(me, back, 2) and back not in memory.walls and not is_barred(s, back):
            return back
    # All that we could get to has been looked at: once more from here.
    memory.looked = {_part(me)}
    return _new_ground(s, me, [me])


def _new_ground(s: Situation, me: Cell, been: Sequence[Cell], new: bool = False) -> Cell | None:
    """The cell farthest from where we have been, of those around us that may be walked to. ``new``: only where we have
    not looked yet."""
    # Near a place that could not be walked to there is hardly ground either.
    walls, looked, no_way = s.memory.patrol.walls, s.memory.patrol.looked, s.memory.patrol.no_way
    here = _part(me, CORNER_CELLS)
    for portals, wary, far in [(p, w, far) for p in (True, False) for w in (True, False) for far in ROAM_CELLS]:
        cells = [
            cell
            for dx in (-1, -0.5, 0, 0.5, 1)
            for dy in (-1, -0.5, 0, 0.5, 1)
            if max(abs(dx), abs(dy)) == 1
            and min(cell := (me[0] + int(dx * far), me[1] + int(dy * far))) > 0
            and s.memory.why_suspended(f"cell:{cell[0]}:{cell[1]}") is None
            and not (new and (_part(cell) in looked or (here, _part(cell, CORNER_CELLS)) in no_way))
            and not (wary and any(square_distance(cell, wall) <= far // 2 for wall in walls))
            and not _on_portal(s, cell)
            and not is_barred(s, cell)
            and not _crosses(s, cell, portals=portals)
        ]
        if cells:
            return max(cells, key=lambda c: (min(square_distance(c, old) for old in been), c))
    return None


def wait_for_one(s: Situation) -> Outcome:
    """Go up to what will most likely be a target in a moment, instead of past it or away from it."""
    soon = [m for m in s.monsters if m.soon]
    for one in soon:
        s.memory.unsure.setdefault(one.unit.key, s.now)
    soon = [m for m in soon if s.now - s.memory.unsure[m.unit.key] < UNSURE_MS]
    if not soon or s.me.cell is None or s.me.sitting:
        return None
    best = min(soon, key=lambda m: (m.distance or 0, m.unit.key))
    why = f"{best.label}剛出現，等看清楚是不是別人的怪"
    apart, wanted = square_distance(s.me.cell, best.unit.cell), s.config.combat.preferred_distance
    if apart <= wanted or s.memory.patrol.shrink or s.memory.patrol.failures:
        return Hold(why)
    goal = towards(s.me.cell, best.unit.cell, apart - wanted)
    if crosses_avoid_zone(s, goal):
        return Hold(why)
    most = round_about(s)
    out = walk(s, goal, Priority.COMBAT, f"接近{best.label}", why, s.where("combat", "preferred_distance"), None, most)
    return Hold(why) if isinstance(out, Halt) else out


def up_to_the_sought(s: Situation) -> Outcome:
    """One of the few that a quest wants is in sight, but too far for a clear line to it. Seen live: a high wizard came
    down 14 cells from a naga, walked past it for a moment and flew on, and had paid six wings to find it."""
    sought, given_up = s.memory.quest.sought, s.memory.given_up()
    if not sought or s.me.cell is None or s.me.sitting or s.memory.patrol.shrink or s.memory.patrol.failures:
        return None
    near = []
    for m in s.monsters:
        unit = m.unit
        if unit.class_id not in sought or m.wanted or m.distance == NO_WAY or unit.engaged_by_others:
            continue
        if unit.key not in given_up and s.now - s.memory.unsure.setdefault(unit.key, s.now) < NEARER_MS:
            near.append(m)
    if not near:
        return None
    best = min(near, key=lambda m: (m.distance or 0, m.unit.key))
    apart, wanted = square_distance(s.me.cell, best.unit.cell), s.config.combat.preferred_distance
    why = f"轉職要找的，還隔 {apart} 格"
    goal = towards(s.me.cell, best.unit.cell, max(1, apart - wanted))
    if crosses_avoid_zone(s, goal):
        return None
    out = walk(s, goal, Priority.COMBAT, f"接近{best.label}", why, None, None, round_about(s))
    return None if isinstance(out, Halt) else out


def _led_by_the_client(
    s: Situation, place: Place, label: str, reason: str, source: SourceRef | None, blocked: bool, priority: Priority
) -> Outcome:
    """Where a straight line ends at a wall, the client knows the way. None: walk in a straight line."""
    if (going := s.waiting(ActionKind.NAVIGATE)) is not None:
        if place_of(going) == place:
            return Hold(f"{label}：由導航帶路")
        if s.waiting(ActionKind.CANCEL_NAVIGATION) is not None:
            return Hold("等待取消導航")
        return s.intent(ActionKind.CANCEL_NAVIGATION, {}, priority, "取消導航", "換了目的地", source)
    refused = s.memory.why_suspended("navigate") or s.memory.why_suspended(f"way:{place}")
    if not blocked or s.me.sitting or s.locked(ActionKind.NAVIGATE) or refused:
        return None
    if s.me.cell is not None and pits.is_between(s.here, s.me.cell, place.cell):
        # The client knows the walls, but not what is a hole.
        return None

    def is_led(memory: Memory) -> None:
        memory.patrol.shrink = memory.patrol.failures = 0
        memory.town.rounds.add(place)

    args = {"map": place.map, "x": place.cell[0], "y": place.cell[1], "max_zeny": 0}
    out = s.intent(ActionKind.NAVIGATE, args, priority, label, f"{reason}；直線走不過去，改用導航", source)
    return s.once_sent(out, is_led)


def _searched(s: Situation) -> str:
    since = s.memory.searching_ms
    seconds = 0 if since is None else (s.now - since) // 1000
    return f"（已找 {seconds} 秒）" if seconds >= s.config.lock_map.search_sec else ""


def crosses_avoid_zone(s: Situation, goal: Cell) -> bool:
    """Leaving a zone we already stand in is fine; walking into one is not. Ground that hurts counts as a zone."""
    return _crosses(s, goal)


def _on_portal(s: Situation, cell: Cell) -> bool:
    """Asked for each cell of each way, and on a map with wide portals there are a hundred of them."""
    portals, beside = s.memory.beside_portals
    if portals is not s.portals:
        if portals != s.portals:
            around = range(-PORTAL_CELLS, PORTAL_CELLS + 1)
            beside = frozenset((x + dx, y + dy) for x, y in s.portals for dx in around for dy in around)
        s.memory.beside_portals = s.portals, beside
    return cell in beside


def _crosses(s: Situation, goal: Cell, lasting: bool = False, portals: bool = True) -> bool:
    me = s.me.cell
    passing = not lasting and (s.hazards or s.zones or s.memory.shunned or (portals and s.portals))
    holes = s.here in pits.PITS
    if me is None or not (s.config.lock_map.avoid_zones or passing or holes):
        return False
    if holes and pits.leads_into_one(s.here, me, goal):
        return True

    def barred(cell: Cell) -> bool:
        if is_barred(s, cell, lasting) or (portals and not lasting and _on_portal(s, cell)):
            return True
        return not lasting and _is_nearer(s, me, cell)

    inside = barred(me)
    for cell in line(me, goal):
        now_inside = barred(cell)
        if now_inside and not inside:
            return True
        inside = now_inside
    return inside


def _is_nearer(s: Situation, me: Cell, cell: Cell) -> bool:
    """To where a boss was that we walked away from, and so near that it would be in sight. From within, every way that
    does not lead nearer is open."""
    return any(
        square_distance(cell, at) <= CLEAR_CELLS and square_distance(cell, at) < square_distance(me, at)
        for at, _ in s.memory.shunned.values()
    )


def is_barred(s: Situation, cell: Cell, lasting: bool = False) -> bool:
    """``lasting``: only what the settings bar, not what is gone in a moment."""
    return in_avoid_zone(cell, s.profile, s.me.map) or (
        not lasting and (cell in s.hazards or any(square_distance(cell, centre) <= reach for centre, reach in s.zones))
    )


def text(cell: Cell) -> str:
    return f"({cell[0]}, {cell[1]})"
