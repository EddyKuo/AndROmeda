"""On the way through a place full of monsters: whoever comes at us is fought where we stand. To run on would only
gather them, for each one that has seen us follows, and shoots as it does."""

from __future__ import annotations

from dataclasses import replace

from ro_agent.behavior import combat, escape, recovery
from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.memory import CASTS
from ro_agent.behavior.monsters import Assessed, describe
from ro_agent.behavior.situation import Hold, Outcome, Situation
from ro_agent.behavior.town import fly_on
from ro_agent.config.job_quests import QuestStep
from ro_agent.engine.types import ActionKind, Intent
from ro_agent.rules.geometry import square_distance

# Further than this a wing is worth it: a sixth of a map is nearer, and to fight our way over all of it costs a hundred
# potions. Not for ever, since the place may lie where hardly any flight ends; and some are left for getting away.
FAR_CELLS, MOST_FLIGHTS, KEEP_WINGS = 70, 40, 8
# The same for the way on foot, when the client tells it. Seen live on tur_dun03: 60 cells off, but 290 round the walls,
# and the stalker fought for four minutes on the way. One flight in eight ends nearer (reckoned from the map).
FAR_ON_FOOT = 120
# So near the last steps are quicker than any fight, unless we are about to fall.
BESIDE_CELLS = 10
# Who runs past them all is there in a few seconds from here, and a flight sets us down further off nearly always. Seen
# live: eight flights in five minutes, two of them from thirty cells away.
RUN_CELLS = 40
# Without SP there is no fighting our way there: from this far off, on foot, a wing goes before the next fight. Seen
# live: a stalker, its SP spent on the shadow, struck eight snowmen by hand on the way back to the flame, half a minute
# each. That took 30 of the best potions, as dear as 150 wings, and it had to go home from there.
SPENT_CELLS = 60
# With more than this behind us it is not a matter of a few blows any more.
TRAIL = 6


# On the maps before his own we run past them all, until so many are on us that their blows let us get no further.
HELD = 3


def is_held(s: Situation) -> bool:
    """Seen live: on the field before the tower of Eclage twenty held a windhawk with 97,000 HP on one cell, which only
    drank until it had to go home. Who has begun on one brings it to an end."""
    target = s.memory.target
    return len(s.on_us) >= HELD or (target is not None and target in s.on_us and s.memory.engaged(target))


def beside(s: Situation, q: QuestMemory, step: QuestStep) -> bool:
    """Seen live: two cells from the flame that would have taken us in, three turtles made us fly to the other end."""
    if q.told_ms is not None and q.tries and s.now - q.told_ms < step.wait_ms:
        # He has sent us away for a while. Seen live: the room behind him was taken, and the fifteen that had come
        # along killed an assassin within two seconds.
        return False
    me = s.me.cell
    cells = BESIDE_CELLS if (step.fight_back and not combat.is_spent(s)) or len(s.on_us) > TRAIL else RUN_CELLS
    if me is None or recovery.is_critical(s) or min(square_distance(me, (x, y)) for _, x, y in step.npcs) > cells:
        return False
    q.beside_ms = s.now
    return True


def fly_nearer(s: Situation, q: QuestMemory, step: QuestStep, label: str) -> Outcome:
    """None: near enough, or no wing to spare, so on foot."""
    me, spent = s.me.cell, bool(s.on_us) and combat.is_spent(s)
    if me is None or s.me.casting or (q.flights >= MOST_FLIGHTS and not spent):
        return None
    far, far_on_foot = (RUN_CELLS, SPENT_CELLS) if spent else (FAR_CELLS, FAR_ON_FOOT)
    apart = min(square_distance(me, (x, y)) for _, x, y in step.npcs)
    if apart <= far:
        on_foot = fly_on.leg_cells(s.frame.nav)
        landed = s.memory.flew_ms
        if on_foot is None or on_foot <= far_on_foot or (landed is not None and s.now - landed < fly_on.MEASURED_MS):
            return None
        apart = on_foot
    out = escape.wing_on(s, f"{label}：還差 {apart} 格，滿地都是怪，用飛的碰運氣", KEEP_WINGS)
    q.flights += isinstance(out, Intent)
    return out


# Of these at once no spell gets through: each hit breaks the one that is being cast.
MOBBED = 2


def _too_many(s: Situation, prey: list[Assessed]) -> Outcome:
    """Whoever lives by spells flies off, which shakes them all off, and goes on from there. Others can stand it."""
    broken = max((times for times, _ in s.memory.broken.values()), default=0)
    if s.hand_to_hand or s.by_hand or (len(prey) < MOBBED and broken < MOBBED):
        return None
    many = f"{len(prey)} 隻怪在打我們" if len(prey) >= MOBBED else "一直被打斷"
    out = escape.fly_off(s, f"{many}，法術放不出來", None)
    if out is not None and broken:
        s.memory.broken.clear()
    return out


# Whoever still has so much of its HP after so long will not fall; the longer time when its HP does not even show.
WHOLE_PCT, TRY_MS, BLIND_MS = 90, 4_000, 8_000
# After so many levels we try again.
STRONGER = 5


def _too_hard(s: Situation, foe: Assessed) -> bool:
    """Seen live: a high priest on her way through the temple of Odin did 1% a cast to a Skeggiold, for 5,700 a blow.
    She stood and fought each one that came, and died three times."""
    unit, kind = foe.unit, foe.unit.class_id
    if s.memory.beset_by[0] != unit.key:
        s.memory.beset_by = unit.key, s.now
    gone, hurt = s.now - s.memory.beset_by[1], s.memory.can_hurt
    if unit.hp is None or not unit.max_hp:
        whole = gone >= BLIND_MS
    else:
        whole = unit.hp * 100 >= WHOLE_PCT * unit.max_hp
        if not whole and kind is not None:
            hurt.add(kind)
        whole = whole and gone >= (BLIND_MS if kind in hurt else TRY_MS)
    # Of a kind that we have hurt before this one was only missed. Seen live: a rogue out of SP missed one turtle, and
    # flew from all the others after that, once 33 cells from where it had to go.
    if whole and kind is not None and kind not in hurt:
        s.memory.too_hard.put_off(kind, level=(s.me.base_level or 0) + STRONGER)
    return whole or _is_hard(s, foe)


def _is_hard(s: Situation, foe: Assessed) -> bool:
    return bool(s.memory.too_hard.why_not(foe.unit.class_id or 0, s.now, s.me.base_level or 0))


def near(s: Situation, step: QuestStep) -> bool:
    me, on_foot = s.me.cell, fly_on.leg_cells(s.frame.nav)
    if me is None or min(square_distance(me, (x, y)) for _, x, y in step.npcs) > RUN_CELLS:
        return False
    return on_foot is None or on_foot <= FAR_ON_FOOT


def fight_back(s: Situation, label: str, stand: bool = False, near: bool = False) -> Outcome:
    """None: nobody is at us, or nobody we could do anything about, so on with the way. ``stand``: a flight would cost
    more than their blows, so casters stay as well. ``near``: whoever does not fall is run past, not flown from."""
    if s.me.casting or s.waiting(*CASTS) is not None:
        return Hold(f"{label}：等技能放完")
    # The settings are about hunting grounds, and this is none. A boss is run from.
    prey = [
        replace(m, forbidden=None, passed_over=None, leave_alone=None, soon=False)
        for m in s.monsters
        if (m.unit.key in s.on_us or (m.unit.key == s.memory.target and s.memory.engaged(m.unit.key)))
        and m.unit.hp != 0
        and not m.unit.boss
    ]
    if not prey:
        return None
    # Seen live: a rogue with 150 of 540 SP left fought an assaulter by hand for 45 seconds and died of its Sonic Blow.
    # Three Backstabs would have done it.
    s.all_sp = True
    if (out := recovery.on_the_road(s)) is not None:
        return out
    if s.waiting(ActionKind.USE_ITEM, ActionKind.EQUIP_AMMO) is not None:
        return Hold(f"{label}：等待道具的結果")
    if not stand and (out := _too_many(s, prey)) is not None:
        return out
    ours = {m.unit.key: m for m in prey}
    last = ours.get(s.memory.target or "")
    for ready in () if any(_is_hard(s, m) for m in prey) else (combat.buffs, combat.ammo):
        if isinstance(out := ready(s), Intent):
            return out
    s.monsters = [ours.get(m.unit.key, m) for m in s.monsters]
    s.target = last or min(prey, key=lambda m: (m.distance is None, m.distance or 0, m.unit.key))
    s.memory.target = s.target.unit.key
    if _too_hard(s, s.target):
        # Without a way to fly we go on: to stand here only gathers more of them.
        return None if stand or near else escape.fly_off(s, f"{describe(s.target)}打不動", None)
    out = combat.fight(s)
    return replace(out, reason=f"{label}：先打掉追來的怪，{out.reason}") if isinstance(out, Hold) else out
