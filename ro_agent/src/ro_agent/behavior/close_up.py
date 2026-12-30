"""A caster with a monster beside it: which casts a blow would break off, and where a Fire Wall goes.

The server breaks a cast off at every blow that does damage (rathena status_damage, unit_skillcastcancel), and no spell
of the mages is safe from it. So a cast has the time between two blows, and no more. Many skills of the others go on all
the same (``STEADY``).
"""

from __future__ import annotations

from collections.abc import Sequence

from ro_agent.behavior.memory import FIRE_WALL
from ro_agent.behavior.monsters import Assessed
from ro_agent.behavior.situation import Situation
from ro_agent.engine import events
from ro_agent.engine.types import Cell, SkillState, Unit
from ro_agent.rules.conditions import Check
from ro_agent.rules.effects import SAFETY_WALL, UNSHAKEN_CARDS, UNSHAKEN_GEAR
from ro_agent.rules.geometry import line, square_distance, towards
from ro_agent.rules.needs_table import STEADY
from ro_agent.rules.one_a_blow import ONE_A_BLOW

# EFST_BODYSTATE_STONECURSE, _FREEZING and _SLEEP: they strike no more until they are hit.
_STILL = frozenset({875, 876, 878})
# EFST_TUNAPARTY: a shield that takes the damage. The blow still breaks a cast off (rathena battle_damage calls
# status_fix_damage for a damage of nothing too), but no damage is seen of it.
SHIELD = 919
# As long as one blow is all that was seen: most monsters strike once in one to one and a half seconds.
USUAL_GAP_MS = 1_200
# With more than so many around it even one of 30 HP is left (holds_on).
MOST_AROUND = 6
# From the blow that broke a cast off until the next one is under way (memory.INTERRUPTED_MS and the way there).
LATE_MS = 350
# Whoever is as near as this is or will be beside us before a wall further off stands.
BESIDE = 3
# From the cast until the game shows the flames.
SHOWS_MS = 1_500
# A step back is over after STEP_MS; whoever is close again within CAUGHT_MS of its beginning is as quick as we are.
STEP_MS, CAUGHT_MS = 600, 2_500
# So long it is taken to be so. Then once more: we or it may have been slowed down, or a corner have stopped us.
KEEPS_UP_MS = 600_000
# A blow that lands so soon after the first step was already struck; one until HEELS_MS means that it came along with
# us. So many more steps with such a blow than without one, and a shooter stays where it is.
SET_OFF_MS, HEELS_MS, ON_OUR_HEELS = 300, 1_500, 2


def gap_ms(s: Situation) -> int | None:
    """The time between two blows on us now. None: nothing strikes us."""
    behind_shield = SHIELD in (s.me.statuses or ())
    if (
        s.sheltered
        or not (s.memory.hits or behind_shield)
        or not s.attackers
        or all(set(m.unit.statuses or ()) & _STILL for m in s.attackers)
    ):
        return None
    times = sorted({at for at, _ in s.memory.hits})
    if len(times) < 2:
        return USUAL_GAP_MS
    return (times[-1] - times[0]) // (len(times) - 1)


def awake_one(s: Situation, target: Assessed) -> Assessed:
    """Whom to cast at: while the target is frozen or asleep, the one beside us that still strikes. Seen live: seven
    casts at a frozen otter broken off in a row by the other one."""
    me = s.me.cell
    if me is None or not set(target.unit.statuses or ()) & _STILL:
        return target
    awake = [m for m in s.attackers if not set(m.unit.statuses or ()) & _STILL]
    near = [m for m in awake if square_distance(me, m.unit.cell) <= BESIDE]
    return min(near, key=lambda m: (square_distance(me, m.unit.cell), m.unit.key), default=target)


def breaks_off(s: Situation, skill: SkillState | None, gap: int | None) -> Check | None:
    """The cast would take longer than the blows leave time for. How long it takes is known from the last one.

    Seen live: with three about him a lord knight gave his SP for Bash, 27 % of damage for each. Bowling Bash with 45 %
    and more waited, as if a blow broke it off, which none does."""
    if gap is None or skill is None or skill.skill_id in STEADY:
        return None
    if not skill.cast_ms or skill.cast_ms + LATE_MS <= gap or _unshaken(s):
        return None
    text = f"怪在打你，每 {gap / 1000:.1f} 秒一下，詠唱 {skill.cast_ms / 1000:.1f} 秒會被打斷"
    return Check("skill", False, text)


def _unshaken(s: Situation) -> bool:
    """What we wear lets no blow break a cast off."""
    return any(
        b.equipped and (b.item_id in UNSHAKEN_GEAR or not UNSHAKEN_CARDS.isdisjoint(b.cards or ())) for b in s.frame.bag
    )


def wants_shelter(s: Situation) -> Check:
    """Safety Wall leaves no status on us, only itself on the ground. The server refuses a second one on that cell, and
    it is gone after one blow more than its level."""
    last = s.memory.last_used.get(f"skill:{SAFETY_WALL}")
    if last is not None and s.now - last < SHOWS_MS and not s.sheltered:
        return Check("skill", False, "剛放過暗之障壁，還沒看到")
    return Check("skill", not s.sheltered, "已經站在暗之障壁裡")


def wall_between(s: Situation, cell: Cell) -> bool:
    """A wall of ours burns between us and that cell."""
    me = s.me.cell
    flames = {h.cell for h in s.frame.hazards or () if h.owner == events.SELF and h.skill_id in (None, FIRE_WALL)}
    return me is not None and any(at in flames for at in line(me, cell))


def holds_on(s: Situation) -> bool:
    """We are at one that the quest wants and that loses one HP a blow, and the others around it can be borne until it
    falls: whoever leaves gets nothing for the blows. Seen live: a ranger flew from the fourth monster beside two boxes
    of 30 HP that were down to 13 and 10, with half of the time gone into steps back, and had no box in four minutes."""
    begun = any(
        m.passed_over is None
        and m.unit.class_id in ONE_A_BLOW
        and m.unit.class_id in s.memory.quest.sought
        and m.unit.key in s.memory.struck_ms
        for m in s.monsters
    )
    lost = sum(amount for _, amount in s.memory.hits)
    return begun and len(s.attackers) <= MOST_AROUND and lost * 2 < (s.me.hp or 0)


def stays(s: Situation, close: Sequence[Assessed]) -> str | None:
    """Why we do not step back from these. A shot is not broken off by a blow, a cast is: a caster who steps back from
    what is quicker has it beside him again before the next spell is through."""
    if any(wall_between(s, m.unit.cell) for m in close):
        return "火牆擋在中間，不用退"
    if holds_on(s):
        return "任務要的怪一下只扣 1，先打完牠"
    if s.config.combat.basic_attack_fallback:
        _count_the_heels(s, close)
        return _too_quick(s, close)
    for one in close:
        before = s.memory.stepped_from.get(one.unit.key)
        if before is None or one.unit.class_id is None or before[1] == s.me.cell:
            # A step that was refused was none: we stand where we stood, and so does the monster.
            continue
        if STEP_MS <= s.now - before[0] <= CAUGHT_MS:
            s.memory.keeps_up[one.unit.class_id] = s.now + KEEPS_UP_MS
    return _too_quick(s, close)


def _count_the_heels(s: Situation, close: Sequence[Assessed]) -> None:
    """A shooter loses a second with each step, and that is worth it as long as nothing strikes meanwhile. Seen live:
    zombies struck 0.03 times a second on the way; a yellow novus, which goes a cell in 100 ms, 1.1 times and more, and
    of the ten minutes that a gypsy has for fifty of them 150 seconds went into steps back."""
    memory = s.memory
    for one in close:
        before, kind = memory.stepped_from.get(one.unit.key), one.unit.class_id
        if before is None or kind is None or before[1] == s.me.cell:
            continue
        along = SET_OFF_MS <= memory.struck_by.get(one.unit.key, 0) - before[0] <= HEELS_MS
        if not along and s.now - before[0] < HEELS_MS:
            # Beside us again, but it has not struck yet.
            continue
        del memory.stepped_from[one.unit.key]
        count = max(0, memory.on_our_heels.get(kind, 0) + (1 if along else -1))
        memory.on_our_heels[kind] = 0 if count >= ON_OUR_HEELS else count
        if count >= ON_OUR_HEELS:
            memory.keeps_up[kind] = s.now + KEEPS_UP_MS


def _too_quick(s: Situation, close: Sequence[Assessed]) -> str | None:
    quick = next((m for m in close if s.now < s.memory.keeps_up.get(m.unit.class_id or 0, 0)), None)
    return None if quick is None else f"{quick.label}跟得上，退開也沒有用"


def wall_cell(s: Situation, target: Unit) -> tuple[Cell, Check | None]:
    """Where the wall goes against this monster, and why not, if not."""
    me, monster, heading = s.me.cell, target.cell, target.heading
    if me is None:
        return monster, Check("skill", None, "自己的位置未知")
    apart = square_distance(me, monster)
    cell = towards(me, monster, 1 if apart <= BESIDE else 2)
    coming = heading is not None and square_distance(me, heading) < apart
    if apart == 0:
        return cell, Check("skill", False, "怪和我們站在同一格")
    if not coming and apart > BESIDE:
        return cell, Check("skill", False, "怪沒有走過來，不用擋")
    felled = s.memory.felled_by.get(target.class_id or 0)
    enough = next((k for k in s.frame.skills if k.skill_id == felled), None)
    if enough is not None and (apart > BESIDE or breaks_off(s, enough, gap_ms(s)) is None):
        return cell, Check("skill", False, "一招就倒，不用擋")
    last = s.memory.last_used.get(f"skill:{FIRE_WALL}")
    if last is not None and s.now - last < SHOWS_MS:
        return cell, Check("skill", False, "剛放過火牆，還沒看到火")
    if wall_between(s, monster):
        return cell, Check("skill", False, "火牆還在中間")
    return cell, None
