"""Flying away, or on to where the monsters are: the skill or a wing, whichever is wanted first and can be had (263 §7,
265 §5.1)."""

from __future__ import annotations

from collections.abc import Container

from ro_agent.behavior.memory import CASTS, WINGS, Memory, is_flight
from ro_agent.behavior.monsters import on_lock_map
from ro_agent.behavior.movement import MAX_FAILURES, leave, on_the_way, stand_up
from ro_agent.behavior.situation import Hold, Outcome, Situation
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, Intent, Priority, SourceRef
from ro_agent.rules.bag import FLY_WING, FREE_FLY_WING, WING_ZENY
from ro_agent.rules.names import map_key
from ro_agent.rules.resources import item_key

TELEPORT = 26
LABEL = "瞬間移動"
NO_FLIGHTS_HERE = "這張地圖不能瞬移"
# The answer and the new place may come in either order, this far apart.
LANDING_MS = 3_000
# From the wings that are to be kept, one is taken so often when there is no way to walk.
FROM_THE_KEPT_MS = 60_000
# Or when nothing was found for so long: then all of it lies behind walls. Seen live: a minstrel in one hall of the
# pyramid that he had emptied, up and down for twenty minutes with ten wings in the bag.
EMPTY_MS = 180_000
# Who is around where we came down shows within this time.
LOOK_MS = 1_000
# So long the foe of a quest is struck with others around it, or until there are ``boss_crowd``, or until so many times
# our HP (``boss_lost_hp_times``) has gone in the last five seconds: a syrup every second is still cheaper than to find
# it again, which took 20 to 30 wings and up to a minute. Whoever is about to fall flies anyway (recovery.flee).
# With so little HP left it is ended where it stands.
CROWD_OF_TWO, CROWDED_MS, NEARLY_DEAD = 2, 120_000, 0.1
# A fly wing is used for the search when walking on would cost more than it does, and at the latest after
# ``teleport_search.longest_walk_sec``; as long as nobody knows what a minute brings after this part of it.
NOT_KNOWN = 0.4
KNOWN_AFTER_MIN = 5.0


def get_away(s: Situation, code: str, why: str, source: SourceRef | None, *, fly: bool) -> Outcome:
    """Fly if that is allowed and can be done, else walk to the retreat point or hand over."""
    out = fly_off(s, why, source) if fly else None
    return leave(s, code, why) if out is None else out


def fly_off(s: Situation, why: str, source: SourceRef | None) -> Outcome:
    """None: there is no way to fly now. What was refused or is not settled is never sent again in its place."""
    if s.flying:
        return Hold(f"等待瞬間移動的結果：{why}")
    if s.memory.no_flights():
        s.skip(LABEL, NO_FLIGHTS_HERE, source)
        return None
    ways = (_by_skill, _by_wing) if s.config.teleport_auto.prefer_skill else (_by_wing, _by_skill)
    for way in ways:
        out = way(s, why, source)
        if out is not None:
            # Neither works while sitting.
            return stand_up(s, f"{why}，先起身才能瞬移", Priority.DANGER) if s.me.sitting else out
    return None


def wing_on(s: Situation, why: str, keep: int) -> Outcome:
    """By a fly wing in the hope of landing nearer to where we want to be; ``keep`` of them are for getting away. Then
    by the skill. Seen live: a high priest with 1,800 SP walked through the temple of Odin, for she had seven wings."""
    if s.flying:
        return Hold(f"等待瞬間移動的結果：{why}")
    if s.memory.no_flights():
        return None
    out = _by_wing(s, why, None, Priority.MOVE, keep) or _by_skill(s, why, None, Priority.MOVE)
    return stand_up(s, f"{why}，先起身才能瞬移", Priority.MOVE) if out is not None and s.me.sitting else out


def search(s: Situation) -> Outcome:
    """Nothing to fight around here: fly on, and look again from where that ends."""
    rule, since = s.config.teleport_search, s.memory.searching_ms
    if not rule.enabled or since is None or not on_lock_map(s.me.map, s.profile):
        return None
    label, source = "瞬移找怪", s.where("teleport_search", "enabled")
    if s.config.party_follow.enabled:
        s.skip(label, "正在跟隨隊長", source)
        return None
    if s.memory.no_flights():
        s.skip(label, NO_FLIGHTS_HERE, source)
        return None
    if s.flying:
        return Hold("等待瞬間移動的結果：找怪")
    looked = s.now - max(since, s.memory.flew_ms or 0)
    stuck = s.memory.patrol.failures >= MAX_FAILURES
    if s.memory.quest.sought and _knows_where(s) and not stuck:
        return None
    patience = rule.after_sec if _flies_for_nothing(s) else max(rule.after_sec, _a_wing_pays_after(s))
    if (looked < rule.after_sec * 1000 or s.foe_is_here) and not stuck:
        # The foe of a quest is no target yet while we make sure whose it is. Seen live: after two minutes of flights a
        # rogue came down beside its shadow, looked at it for two seconds and flew on.
        return None
    why = "附近沒有路可走" if stuck else f"{looked // 1000} 秒沒有可打的目標"
    out = None
    free = (skill := s.learned(TELEPORT)) is not None and skill.sp_cost == 0
    if not free and rule.keep_sp is not None and rule.keep_sp.below(s.me.sp, s.me.max_sp) is not False:
        s.skip(label, f"SP 低於 {rule.keep_sp} 或未知，先不用技能", s.where("teleport_search", "keep_sp"))
    else:
        out = _by_skill(s, why, source, Priority.MOVE)
    if out is None and (rule.use_wings or rule.free_wings):
        # They are kept for getting away, and walled in is what we have to get away from. Only now and then, or a map on
        # which no waypoint can be walked to would cost us all of them.
        flew = s.memory.flew_ms
        walled_in = stuck or s.now - since >= EMPTY_MS
        spare = walled_in and (flew is None or s.now - flew >= FROM_THE_KEPT_MS)
        which = WINGS if rule.use_wings else (FREE_FLY_WING,)
        if stuck or looked >= patience * 1000:
            out = _by_wing(s, why, source, Priority.MOVE, 0 if spare else s.wings_kept, which)
        else:
            s.skip(label, f"一支翅膀比多走幾步貴，走 {patience:.0f} 秒找不到再飛", source)
    # Waiting helps against a delay and, while it comes back, too little SP; not against a result that is not known.
    dry = skill is not None and (s.me.sp or 0) < (skill.sp_cost or 0) and s.no_regen
    waits = skill is not None and not dry and s.memory.why_suspended("fly:skill") is None
    if out is None and stuck and waits and s.locked(ActionKind.TELEPORT, *CASTS) is None:
        return Hold(f"{why}，等 SP 與冷卻夠了再瞬移")
    return stand_up(s, f"{why}，先起身才能瞬移", Priority.MOVE) if out is not None and s.me.sitting else out


def _flies_for_nothing(s: Situation) -> bool:
    return any(item.item_id == FREE_FLY_WING and item.amount > 0 for item in s.frame.bag)


def _a_wing_pays_after(s: Situation) -> float:
    """Seconds on foot that cost as much as a wing, by what this hunt brings in. Seen live at normal rates: a hunter of
    level 70 flew on after three seconds each time, 29 wings for 7,250 Zeny while the loot brought 9,300."""
    quest, source = s.memory.quest, s.where("teleport_search", "after_sec")
    if quest.foe is not None or quest.sought or (source is not None and not source.file.startswith("presets/control/")):
        return 0.0
    longest = s.config.teleport_search.longest_walk_sec
    if (s.me.zeny or 0) >= s.config.teleport_search.no_saving_above:
        # Time counts for more.
        return 0.0
    balance = s.memory.town.balance
    if balance.minutes < KNOWN_AFTER_MIN:
        return NOT_KNOWN * longest
    return min(longest, WING_ZENY[FLY_WING] * 60 * balance.minutes / max(1.0, balance.brought))


def _knows_where(s: Situation) -> bool:
    """A single spot to go to: what we want comes out there and nowhere else. Seen live: four came upon us beside a man
    in ice, and after the wing we looked for him all over the map, five wings more, half a minute."""
    return len(s.config.lock_map.waypoints) == 1


def flies_on(s: Situation) -> bool:
    """We look for one or a few of a kind by wing, and none of them is in sight. Without a wing for it we walk and fight
    as ever: a healer with 15 % of the HP and all the SP struck on and did not heal."""
    quest = s.memory.quest
    sought = quest.sought if quest.foe is None else {quest.foe}
    if not sought or not s.can_fly_off or not on_lock_map(s.me.map, s.profile) or _knows_where(s):
        return False
    if s.cannot_use is not None or s.locked(ActionKind.USE_ITEM) is not None:
        return False
    return not _in_sight(s, sought)


def _in_sight(s: Situation, sought: Container[int | None]) -> bool:
    """One of them that has not been given up."""
    given_up = s.memory.given_up()
    return any(unit.class_id in sought and unit.key not in given_up for unit in s.frame.units)


def on_to_the_foe(s: Situation) -> Outcome:
    """There is one on the whole map, and nobody else is worth a blow or a potion before it is found. Seen live: 20
    seconds went into each of those where we came down, and after 95 of them two places had been looked at. The
    same with the last few of a kind: in 14 minutes no zombie rabbit was beaten, and 25,000 Zeny of potions went
    into the headless knights and masks of which there had been enough."""
    quest, search = s.memory.quest, s.config.teleport_search
    sought = quest.sought if quest.foe is None else {quest.foe}
    if not sought or not (s.attackers or s.target) or not search.use_wings or not on_lock_map(s.me.map, s.profile):
        return None
    if _knows_where(s):
        return None
    landed = s.memory.flew_ms
    if _in_sight(s, sought) or (landed is not None and s.now - landed < LOOK_MS):
        return None
    if s.flying:
        return Hold("等待瞬間移動的結果：找怪")
    if s.memory.no_flights():
        return None
    why = "要找的不在這裡，別的怪不理"
    out = _by_wing(s, why, s.where("teleport_search", "enabled"), Priority.MOVE, s.wings_kept)
    return stand_up(s, f"{why}，先起身才能用翅膀", Priority.MOVE) if out is not None and s.me.sitting else out


def from_the_crowd_around_the_foe(s: Situation) -> Outcome:
    """Its damage stays, so it is struck for a while, then found again. Seen live: of 80 seconds beside a shadow with
    two or three snowmen, 60 went into those, and with them 40 potions of 1,500 Zeny. But to leave after a few blows is
    dearer than the potions: it took 17 wings of 250 Zeny and 25 seconds to find it again, for four turtles that cost
    900 HP a second."""
    quest = s.memory.quest
    others = [m for m in s.attackers if m.unit.class_id != quest.foe]
    if not s.foe_is_here or len(others) < CROWD_OF_TWO or not s.can_fly_off or not on_lock_map(s.me.map, s.profile):
        quest.crowded_ms = None
        return None
    quest.crowded_ms = s.now if quest.crowded_ms is None else quest.crowded_ms
    lost, rule = sum(amount for _, amount in s.memory.hits), s.config.job_quests
    bearable = len(others) < rule.boss_crowd and lost < (s.me.max_hp or 0) * rule.boss_lost_hp_times
    if bearable and s.now - quest.crowded_ms < CROWDED_MS:
        return None
    hurt = [m.unit for m in s.monsters if m.unit.class_id == quest.foe and m.unit.hp is not None and m.unit.max_hp]
    if any((unit.hp or 0) < (unit.max_hp or 0) * NEARLY_DEAD for unit in hurt):
        return None
    if s.flying:
        return Hold("等待瞬間移動的結果：找怪", yields=True)
    why = f"旁邊還有 {len(others)} 隻，先飛走，等等再回來打牠"
    out = _by_wing(s, why, s.where("teleport_search", "enabled"), Priority.DANGER, s.wings_kept)
    if out is not None and s.me.sitting:
        return on_the_way(stand_up(s, f"{why}，先起身才能用翅膀", Priority.DANGER))
    return out


def _by_skill(s: Situation, why: str, source: SourceRef | None, priority: Priority = Priority.DANGER) -> Intent | None:
    skill = s.learned(TELEPORT)
    sp, after = s.memory.reservations.available(s.frame, "sp"), s.me.global_ready_at_ms
    problem = None
    if skill is None:
        problem = "沒有學瞬間移動"
    elif (state := s.cannot_cast) is not None:
        # Nobody answers such a spell, and the game goes on asking for five seconds.
        problem = f"{state}，現在不能施法"
    elif s.locked(ActionKind.TELEPORT, *CASTS) is not None:
        problem = "上一次施放的結果不明，對帳前不再用技能"
    elif s.waiting(*CASTS) is not None:
        problem = "上一個技能還沒有結果"
    elif (refused := s.memory.why_suspended("fly:skill")) is not None:
        problem = refused
    elif skill.sp_cost is None or sp is None:
        problem = "SP 或消耗未知"
    elif sp < skill.sp_cost:
        problem = f"SP 剩 {sp:,}，要 {skill.sp_cost:,}"
    elif skill.ready_at_ms is None or skill.ready_at_ms > s.now or (after is not None and after > s.now):
        problem = "冷卻中"
    if problem is not None or skill is None:
        s.skip(LABEL, problem or "", source)
        return None
    return s.intent(
        ActionKind.TELEPORT,
        {"choice": "random"},
        priority,
        LABEL,
        why,
        source,
        {"sp": skill.sp_cost} if skill.sp_cost else {},
    )


def _by_wing(
    s: Situation,
    why: str,
    source: SourceRef | None,
    priority: Priority = Priority.DANGER,
    keep: int = 0,
    which: tuple[int, ...] = WINGS,
) -> Intent | None:
    label = s.label("item", WINGS[-1]) if s.label("item", WINGS[-1]) != str(WINGS[-1]) else "蒼蠅翅膀"
    if (state := s.cannot_use) is not None:
        s.skip(label, f"{state}，現在不能用道具", source)
        return None
    if s.locked(ActionKind.USE_ITEM) is not None:
        s.skip(label, "上一次使用道具的結果不明，對帳前不再用道具", source)
        return None
    if s.waiting(ActionKind.USE_ITEM) is not None:
        s.skip(label, "上一個道具還沒有結果", source)
        return None
    left = 0
    if keep and (have := sum(b.amount for b in s.frame.bag if b.item_id in which)) <= keep:
        s.skip(label, f"剩 {have:,} 個，要保留 {keep:,} 個", source)
        return None
    for item_id in which:
        stacks = [b for b in s.frame.bag if b.item_id == item_id and b.amount > 0]
        left += sum(b.amount for b in stacks)
        ready = [b for b in stacks if b.ready_at_ms is None or b.ready_at_ms <= s.now]
        if not stacks:
            continue
        refused = s.memory.why_suspended(item_key(item_id))
        if refused is not None or not ready:
            s.skip(label, refused or "冷卻中", source)
            continue
        stack = min(ready, key=lambda b: b.index)
        reason = f"{why}，剩 {sum(b.amount for b in stacks):,} 個"
        return s.use(stack, f"{stack.name or label} × 1", reason, source, priority)
    if left == 0:
        s.skip(label, "背包沒有", source)
    return None


def expects(code: str, context: PlanContext, memory: Memory) -> bool:
    """A flight may start the map anew, but never brings us to another one."""
    frame = context.frame
    if code != "map_changed" or map_key(frame.self.map) != map_key(memory.map):
        return False
    lately = memory.flew_ms is not None and frame.now_ms - memory.flew_ms <= LANDING_MS
    return lately or any(is_flight(t) for t in (*context.open_tickets, *frame.tickets))
