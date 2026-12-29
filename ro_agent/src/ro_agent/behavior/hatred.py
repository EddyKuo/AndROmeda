"""Hatred of the sun, moon and stars (SG_HATE) and its record (SJ_DOCUMENT).

A star gladiator hates one kind of monster under each star: a small one, a medium one of 6,000 HP and more, a large one
of 20,000 and more (rathena pc_set_hate_mob). Against these the three Angers do up to three quarters more damage
(battle_attack_sc_bonus), and on the day of the star the Blessings bring up to twice the experience (mob_dead). The
server never lets go of a choice by itself, but the record of the third job wipes them out. So: on each ground the kind
that takes most of our time is chosen, and with the record it is chosen anew where that is another one.

A rule for the skill without a level switches it on; the level says under which star."""

from __future__ import annotations

from collections.abc import Callable
from typing import Final

from ro_agent.behavior.memory import CASTS, Memory
from ro_agent.behavior.situation import Situation

HATE, DOCUMENT = 434, 2588
# What each star has of it: the Anger and the Blessing. Without either to hate somebody is good for nothing.
_USES: Final = {1: (435, 438), 2: (436, 439), 3: (437, 440)}
STARS: Final = {"小型": 1, "中型": 2, "大型": 3}
LEAST_HP: Final = {1: 0, 2: 6_000, 3: 20_000}
# The record: its level that wipes out the monsters and leaves the maps.
WIPES_HATRED = 2
# So many of a kind on this map before it is known to be what lives here.
ENOUGH = 4
# So often at one star. Without the record a refusal means that it has been taken, and each try costs 100 SP.
TRIES = 3
# So much more of our time another kind must take to be hated in place of one that is here too.
MUCH_MORE = 3
AGAIN_MS = 600_000


def see(s: Situation) -> None:
    """Counts whom we go for, and looks at what came of the last cast."""
    memory, target = s.memory.hatred, s.target
    if memory.map != s.me.map:
        memory.map, memory.foes, memory.counted = s.me.map, {}, None
    if memory.asked is not None and s.waiting(*CASTS) is None:
        chosen, foe, at = memory.asked
        memory.asked = None
        if s.memory.last_used.get(f"skill:{HATE if chosen else DOCUMENT}", -1) >= at:
            if chosen:
                memory.hated[chosen] = foe
            else:
                memory.hated, memory.tries, memory.clean, memory.wiped_ms = {}, {}, True, s.now
    if target is None or target.unit.boss or target.unit.class_id is None:
        return
    unit, kind = target.unit, target.unit.class_id
    star = STARS.get(unit.size or "")
    if star is None:
        return
    _, hp, count = memory.foes.get(kind, (star, 0, 0))
    most = max(hp, unit.max_hp or 0, s.memory.most_hp.get(kind, 0))
    memory.foes[kind] = star, most, count + (unit.key != memory.counted)
    memory.counted = unit.key


def star_for(s: Situation, learned: int) -> int | None:
    """Under which star to hate the target. None: under none, or that is done."""
    if s.target is None or (kind := s.target.unit.class_id) is None:
        return None
    memory, star = s.memory.hatred, STARS.get(s.target.unit.size or "")
    if star is None or not _is_of_use(s, star, learned) or star in memory.hated:
        return None
    if memory.tries.get(star, 0) >= TRIES or _worst(s, star) != kind:
        return None
    return star


def is_out_of_date(s: Situation, learned: int) -> bool:
    """The record is due: another kind takes our time here than the one that is hated, or nobody knows whom."""
    memory = s.memory.hatred
    if memory.wiped_ms is not None and s.now - memory.wiped_ms < AGAIN_MS:
        return False
    for star in STARS.values():
        worst = _worst(s, star) if _is_of_use(s, star, learned) else None
        if worst is None or memory.hated.get(star) == worst or (star not in memory.hated and memory.clean):
            continue
        held = memory.foes.get(memory.hated.get(star, 0))
        if held is None or held[1] * held[2] * MUCH_MORE <= memory.foes[worst][1] * memory.foes[worst][2]:
            return True
    return False


def asked(s: Situation, star: int) -> Callable[[Memory], None]:
    """To be noted when the cast goes out; star 0: the record."""
    kind, now = 0 if s.target is None else s.target.unit.class_id or 0, s.now

    def note(memory: Memory) -> None:
        memory.hatred.asked = star, kind, now
        memory.hatred.tries[star] = memory.hatred.tries.get(star, 0) + 1

    return note


def _is_of_use(s: Situation, star: int, learned: int) -> bool:
    return star <= learned and any(s.learned(skill) is not None for skill in _USES[star])


def _worst(s: Situation, star: int) -> int | None:
    """The kind that takes most blows here: its HP times how many of them we went for."""
    found = {
        kind: hp * count
        for kind, (its, hp, count) in s.memory.hatred.foes.items()
        if its == star and count >= ENOUGH and hp >= max(1, LEAST_HP[star])
    }
    return max(found, key=lambda kind: (found[kind], -kind)) if found else None
