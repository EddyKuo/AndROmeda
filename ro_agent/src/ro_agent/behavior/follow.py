"""Going with the party leader: near enough, not on top of them, and to the next map (263 §8, 265 §5.6)."""

from __future__ import annotations

from dataclasses import replace

from ro_agent.behavior import company
from ro_agent.behavior.memory import WAITING, Memory, near
from ro_agent.behavior.monsters import Assessed, rally_cell
from ro_agent.behavior.movement import crosses_avoid_zone, has_just_moved, is_barred, stand_up, text, walk
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.stand import stand
from ro_agent.engine.leader import LEADER_LOST, cell_of, is_elsewhere, leader_of
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, Cell, PartyMember, Priority, Ticket
from ro_agent.rules import map_names
from ro_agent.rules.geometry import square_distance, towards
from ro_agent.rules.names import map_key

MAX_REFUSALS = 3
# Farther than this, or with a wall between us, the way is not a straight line: the host finds it.
FAR_CELLS = 25
# The leader has moved on this far from where a journey goes: a new one.
STRAYED_CELLS = 8


def _range(s: Situation) -> tuple[int, int]:
    low, high = s.config.party_follow.distance_range
    return min(low, high), max(low, high)


def _stands(s: Situation) -> bool:
    """First what is at us, unless it does not fall: who heals and who sings is not made to kill it alone."""
    town = s.memory.town
    if not s.attackers:
        return False
    fights, town.stand_ms = stand(town.stand_ms, s.now, s.memory.last_kill_ms, s.config.lock_map.fight_on_the_way_sec)
    return fights


def to_the_leaders_map(s: Situation) -> Outcome:
    """One journey at a time; the host finds the way, and pays nothing for it."""
    follow = s.config.party_follow
    if not follow.enabled:
        return None
    leader = leader_of(s.frame, s.profile)
    going = next((t for t in s.context.open_tickets if t.kind is ActionKind.NAVIGATE and t.state in WAITING), None)
    away = leader is not None and is_elsewhere(leader, s.frame)
    story = leader is not None and s.memory.company.part is not None and company.own_story(s, leader) is not None
    if leader is not None and (away or story) and s.memory.company.part is not None:
        return None if _stands(s) else company.follow_over(s, leader)
    if going is not None:
        if leader is not None and away and map_key(going.args.get("map")) == map_key(leader.map):
            return Hold(f"前往隊長所在的{map_names.told(leader.map)}")
        if leader is not None and not away and _still_there(s, leader, going):
            return Hold(f"走向{leader.name}")
        if s.waiting(ActionKind.CANCEL_NAVIGATION) is not None:
            return Hold("等待取消導航")
        why = "已經跟上或隊長走遠了" if not away else "隊長又換了地圖"
        return s.intent(ActionKind.CANCEL_NAVIGATION, {}, Priority.MOVE, "取消導航", why, s.where("party_follow"))
    if leader is None or not away:
        return None
    fights = s.config.lock_map.attack_mode != "none"
    if (s.attackers and fights) or s.me.casting is not False:
        # First what is at us: the way there is taken from us as soon as something happens.
        # Who does not fight would stand there for ever.
        return None
    if s.locked(ActionKind.NAVIGATE) is not None:
        return Hold("上一次導航的結果不明，先不重送")
    if s.memory.refused_times("navigate") >= MAX_REFUSALS:
        return Halt(LEADER_LOST, f"隊長在{map_names.told(leader.map)}，連續 {MAX_REFUSALS} 次走不過去")
    if (refused := s.memory.why_suspended("navigate")) is not None:
        return Hold(f"隊長在{map_names.told(leader.map)}，稍後再試：{refused}")
    if s.me.sitting:
        return stand_up(s, "隊長換了地圖", Priority.MOVE)
    # On another map the server tells the map alone: 0, 0 is anywhere on it.
    return _travel(
        s, leader, leader.cell or (0, 0), f"隊長在{map_names.told(leader.map)}，自己在{map_names.told(s.me.map)}"
    )


def _travel(s: Situation, leader: PartyMember, cell: Cell, why: str) -> Outcome:
    where = leader.map or s.me.map
    return s.intent(
        ActionKind.NAVIGATE,
        {"map": where, "x": cell[0], "y": cell[1], "max_zeny": 0},
        Priority.MOVE,
        f"跟隨{leader.name}到{map_names.told(where)}",
        why,
        s.where("party_follow", "enabled"),
    )


def _still_there(s: Situation, leader: PartyMember, going: Ticket) -> bool:
    """A journey on this map still ends near the leader, and is still needed."""
    cell, me = cell_of(leader, s.frame), s.me.cell
    if cell is None or me is None or map_key(going.args.get("map")) != s.here:
        return False
    goal = (going.args.get("x", 0), going.args.get("y", 0))
    # A long way off, the leader may walk about for a while before another way is worth the stop.
    strayed = max(STRAYED_CELLS, square_distance(me, goal) // 2)
    return square_distance(me, cell) > _range(s)[1] and square_distance(goal, cell) <= strayed


def expects(code: str, context: PlanContext, memory: Memory) -> bool:
    """On the way to the leader we pass through other maps."""
    if code != "map_changed" or not context.profile.settings.config.party_follow.enabled:
        return False
    leader = leader_of(context.frame, context.profile)
    if leader is not None and map_key(leader.map) == map_key(context.frame.self.map):
        # Through the portal at their heels.
        return True
    return any(t.kind is ActionKind.NAVIGATE for t in (*context.open_tickets, *context.frame.tickets))


def _boss_near(s: Situation) -> Cell | None:
    """Where the boss is, for one who follows without fighting."""
    boss = s.memory.sights.boss
    if not s.config.party_follow.enabled or s.config.lock_map.attack_mode != "none":
        return None
    return None if boss is None or boss.lost_ms is not None else boss.cell


def clear_of_the_boss(s: Situation) -> Outcome:
    """The leader is next to the boss, so to go up to the leader is to stand there too. Bosses hit from up to 4 cells
    away with more than a blow. Who does not fight stays out of that."""
    boss, me, away = _boss_near(s), s.me.cell, s.config.party_follow.boss_cells
    label, source = "離王遠一點", s.where("encounter", "boss")
    if boss is None or me is None or square_distance(me, boss) >= away or s.me.casting is not False:
        return None
    if (why := s.memory.why_suspended("clear")) is not None:
        s.skip(label, why, source)
        return None
    leader = leader_of(s.frame, s.profile)
    with_leader = None if leader is None else cell_of(leader, s.frame)
    reach = max(away + 1, _range(s)[1])

    def fits(cell: Cell) -> bool:
        return (
            min(cell) >= 0
            and square_distance(cell, boss) >= away
            and (with_leader is None or square_distance(cell, with_leader) <= reach)
        )

    going = s.waiting(ActionKind.MOVE_TO)
    if going is not None and s.memory.patrol.stalled_ms > going.created_ms:
        s.memory.suspend("clear", s.now + 5_000, "退不開")
        return None
    if going is not None and fits((going.args.get("x", 0), going.args.get("y", 0))):
        return Hold("正在離開王身邊")
    if has_just_moved(s):
        # It comes after us: a heal in between.
        s.skip(label, "剛退開過", source)
        return None
    cells = [
        cell
        for steps in range(1, 2 * away + 1)
        for dx in (-steps, 0, steps)
        for dy in (-steps, 0, steps)
        if fits(cell := (me[0] + dx, me[1] + dy))
        and s.memory.why_suspended(f"cell:{cell[0]}:{cell[1]}") is None
        and not crosses_avoid_zone(s, cell)
    ]
    if not cells:
        s.skip(label, "沒有可以退的格子", source)
        return None
    # The shortest way, and of those the one that ends farthest from the boss.
    best = min(cells, key=lambda c: (square_distance(me, c), -square_distance(c, boss), c))
    s.memory.patrol.failures = s.memory.patrol.shrink = 0
    out = walk(s, best, Priority.MOVE, label, f"王在 {square_distance(me, boss)} 格內", source, stride=2 * away)
    return None if isinstance(out, Halt) else out


def keep_up(s: Situation) -> Outcome:
    """Start when the leader is farther than the range, stop at its near end; never step back from them."""
    follow = s.config.party_follow
    if not follow.enabled:
        return None
    if s.memory.sights.leader_lost_ms is not None:
        return _wait_for_leader(s, s.memory.sights.leader_lost_ms)
    leader = leader_of(s.frame, s.profile)
    cell = None if leader is None else cell_of(leader, s.frame)
    if leader is None or cell is None or s.me.cell is None:
        return None
    low, high = _range(s)
    if _boss_near(s) is not None:
        # Near enough will do: closer to the leader is closer to the boss.
        low = high = max(high, s.config.party_follow.boss_cells + 1)
    apart = square_distance(s.me.cell, cell)
    if apart > high:
        s.memory.following = True
    elif apart <= low:
        s.memory.following = False
    if not s.memory.following:
        return None
    if apart > FAR_CELLS or s.memory.patrol.shrink or s.memory.patrol.failures:
        if (out := _find_the_way(s, leader, cell, apart)) is not None:
            return out
    goal = towards(s.me.cell, cell, max(1, apart - low))
    if crosses_avoid_zone(s, goal):
        s.skip("跟隨隊長", "走過去會經過禁入區或地面危險區", s.where("party_follow"))
        return None
    reason = f"離隊長 {apart} 格，跟到 {low} 格內"
    return walk(s, goal, Priority.MOVE, f"跟隨{leader.name}", reason, s.where("party_follow", "distance_range"))


def _find_the_way(s: Situation, leader: PartyMember, cell: Cell, apart: int) -> Outcome:
    """None: the host cannot; walk in a straight line as before."""
    label, source = "跟隨隊長", s.where("party_follow")
    if s.locked(ActionKind.NAVIGATE) is not None or s.me.cell is None:
        return None
    if (refused := s.memory.why_suspended("navigate")) is not None:
        s.skip(label, f"導航稍後再試：{refused}", source)
        return None
    if is_barred(s, cell):
        s.skip(label, "隊長在禁入區或地面危險區內", source)
        return None
    if s.me.sitting:
        return stand_up(s, "隊長走遠了", Priority.MOVE)
    return _travel(s, leader, cell, f"離隊長 {apart} 格")


def _wait_for_leader(s: Situation, since: int) -> Outcome:
    """At the rally point, or where the leader was last seen."""
    follow = s.config.party_follow
    if s.attackers:
        return None
    goal = rally_cell(s.me.map, s.profile) or s.memory.sights.leader_cell
    waited = s.now - max(since, s.memory.moved_ms)
    if waited >= follow.lost_leader_wait_sec * 1000:
        if s.memory.company.part is not None:
            return company.lost(s)
        return Halt(LEADER_LOST, f"等了 {waited // 1000} 秒還是看不到隊長 {follow.leader_name}")
    if goal is not None and not near(s.me.cell, goal, 1) and not crosses_avoid_zone(s, goal):
        out = walk(s, goal, Priority.MOVE, f"到 {text(goal)} 等隊長", "看不到隊長", s.where("party_follow"))
        if not isinstance(out, Halt):
            return out
    return Hold(f"等隊長回來，已等 {waited // 1000} 秒，最多 {follow.lost_leader_wait_sec} 秒")


def stay(s: Situation) -> Outcome:
    """No round of our own while there is a leader to be with."""
    return Hold("跟著隊長，沒有要打的目標") if s.config.party_follow.enabled else None


def near_the_leader(s: Situation) -> list[Assessed]:
    """Leave out what would take us farther from the leader than allowed: we would only be called back."""
    follow = s.config.party_follow
    leader = leader_of(s.frame, s.profile) if follow.enabled else None
    cell = None if leader is None else cell_of(leader, s.frame)
    me = s.me.cell
    if cell is None or me is None:
        return list(s.monsters)
    _, high = _range(s)
    reach = max(1, s.config.combat.preferred_distance)

    def place(monster: Assessed) -> Cell:
        apart = square_distance(me, monster.unit.cell)
        return towards(me, monster.unit.cell, max(0, apart - reach))

    why, source = f"會離隊長超過 {high} 格", s.where("party_follow", "distance_range")
    return [
        replace(m, passed_over=why, source=source)
        if m.wanted and m.unit.key not in s.on_us and square_distance(place(m), cell) > high
        else m
        for m in s.monsters
    ]
