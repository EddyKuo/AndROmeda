"""What an hour on a map brings and costs, and how dangerous it is, reckoned for one character. Pure: no game, no file.

The numbers of the monsters and maps are in ``grounds_table`` (made by tools/datagen/build_agent_grounds.py); how it is
reckoned, and how far off it is, is told in docs/1-guide/15-agent-routes/152. The builder makes its tables with these
same functions, so what the documents say and what ro-agent does cannot drift apart. All rates are those of the game
itself, x1.

``best`` answers where to go, ``danger`` how dangerous one map is, both for a character as it is now. Both are asked
again and again: what was reckoned is kept, for a character rounded to steps of about a tenth.
"""

from __future__ import annotations

import math
from collections.abc import Collection, Iterable, Mapping, Sequence
from dataclasses import dataclass, field, replace
from functools import lru_cache
from typing import TYPE_CHECKING, Final, NamedTuple

if TYPE_CHECKING:
    from ro_agent.rules.gear_table import Gear

EXP, MONEY, SAFETY = "exp", "money", "safety"

# --- measured (152 §4; tools/datagen/fit_agent_grounds.py says it again from the recordings) ------------------------

#: Between two fights, whatever the map: aiming, waiting for what drops, picking it up.
EXTRA_SEC: Final = 2.5
#: On foot to the next one: seconds, times the root of the cells that there are for each monster. The recordings
#: show no less of it for who shoots.
WALK_SEC: Final = 0.115
#: In a circle of so many cells those that attack first notice us, and no more than so many at once.
NOTICED: Final = 250.0
MOST_AT_ONCE: Final = 5.0
#: One blow that hits several finds them only where they stand close: cells around us that count.
NEAR: Final = 38.0
#: Of those that notice us so many strike at any time, on the way and while we pick up as well. Until 2026-12-29 it was
#: 0.4 and twice the deaths, from recordings in which the server still counted every monster that we had got away from.
OTHERS: Final = 0.3
#: Deaths an hour: so many where a hundredth of the HP goes in a second of a bad moment, and how fast it rises.
DEATHS_AT, DEATHS_RISE = 0.08, 1.5
#: So many potions, drunk in that moment, count as HP. For who is young each of them is half of the whole bar.
DRUNK: Final = 2.0
#: The better part of what falls is picked up.
PICKED_UP: Final = 0.9

# --- the rest ------------------------------------------------------------------------------------------------------

#: More deaths an hour than this: not a ground for this character.
DEADLY: Final = 2.0
#: What strikes from further than so many cells shoots, and so do we.
SHOOTS: Final = 4
#: A visit to the town: wing home, storage, shop, warper, and on foot from where that sets one down.
IN_TOWN_SEC: Final = 120.0
TRIP_ZENY: Final = 1_000
#: Fly wings for each hour of hunting, and what one costs.
WINGS_H, WING_ZENY = 10.0, 250
#: Zeny an hour that one earns somewhere at the least.
LEAST_EARNED: Final = 2_000.0
#: Of the experience so much at the most is taken off for deaths: how often one dies is not known well enough to say
#: that a ground takes more than it gives.
MOST_LOST: Final = 0.5
#: The way back from a death, and what has to be done again: seconds.
DEATH_SEC: Final = 180.0


class Foe(NamedTuple):
    """A kind of monster, as grounds_table has it."""

    id: int
    level: int
    hp: int
    defence: int
    magic_defence: int
    element: str
    element_level: int
    #: Of a plain blow before our defence, and of a spell before our magic defence.
    blow: int
    spell: int
    #: Mean of one of its attacks in plain blows, and in spells of its magic attack: its skills are in there.
    blows: float
    spells: float
    #: Seconds between two attacks, and for each cell that it walks.
    every: float
    step: float
    hit: int
    range: int
    #: It attacks first; it helps its kind.
    first: bool
    helps: bool
    exp: int
    job_exp: int
    #: What a shop pays for what falls from one of them, and its weight as the game counts it, in tenths.
    zeny: float
    weight: float


class Ground(NamedTuple):
    """A map to hunt on."""

    name: str
    cells: int
    #: Base level that its gate asks for.
    level: int
    #: The difference of level takes nothing here.
    flat: bool
    #: Kind, how many of them, seconds until a dead one is back.
    foes: tuple[tuple[int, int, float], ...]
    #: MVPs and mini bosses that walk about there.
    bosses: tuple[int, ...] = ()


@dataclass(frozen=True, slots=True)
class Fighter:
    """A character as it is now."""

    level: int
    hp: int
    #: Damage a second on one that has no defence and no element, all that are hit together.
    dps: float
    #: What its status points and its weapon come to (attack_of): with a better weapon than usual ``dps`` grows alike.
    attack: float = 0.0
    #: Cells, and how many one attack hits.
    range: float = 1
    targets: float = 1
    #: Those that it can choose from.
    elements: tuple[str, ...] = ("Neutral",)
    magic: bool = False
    #: Of what it wears, and of its status points.
    defence: int = 0
    soft: int = 0
    magic_defence: int = 0
    magic_soft: int = 0
    flee: int = 100
    #: HP a second that come back without a potion while it hunts: by themselves, or by a skill.
    heals: float = 0.0
    #: Zeny for a HP out of a bottle.
    zeny_for_hp: float = 0.4
    #: HP that one potion gives, and those in all the bottles that it carries on a trip.
    sip: float = 0.0
    bottles: float = 20_000
    #: Zeny for each second of fighting: arrows, bullets, gemstones.
    zeny_for_shots: float = 0.0
    #: Weight that it can fill with loot, in tenths; and how many times the money of others it gets for a monster: a
    #: merchant is paid more, a thief steals a second piece.
    room: float = 10_000
    overcharge: float = 1.0
    #: Base experience that a death takes.
    exp_a_death: float = 0.0
    #: Seconds in which Turn Undead ends any undead, whatever HP it has. Zero: no such skill.
    turns_sec: float = 0.0
    #: The same two prices for who hunts for the money: the cheapest potions and arrows, as ro-agent buys them there.
    cheap_hp: float = 0.25
    cheap_shots: float = 0.0


class Yield(NamedTuple):
    """An hour on a map, trips to the town and deaths and all. Money in Zeny."""

    map: str
    exp_h: float
    job_h: float
    zeny_h: float
    cost_h: float
    net_h: float
    #: Deaths an hour to be expected.
    danger: float
    kills_h: float
    trips_h: float
    #: HP lost in an hour.
    lost_h: float
    #: Which kinds are worth it, those that attack first always with them.
    hunt: tuple[int, ...]


@dataclass(frozen=True, slots=True)
class Book:
    """All grounds and monsters, with the tables that belong to them."""

    grounds: Mapping[str, Ground]
    foes: Mapping[int, Foe]
    #: Element of the attack, that of the monster, its level: percent. What is not here is 100.
    elements: Mapping[tuple[str, str, int], int]
    #: What of it is left when the monster is so many levels above us or below, exp and drops: (difference, percent).
    penalty: Mapping[str, tuple[tuple[int, int], ...]]
    #: The normal character of each route: from which level on, and what it is then.
    normal: Mapping[str, tuple[tuple[int, Fighter], ...]] = field(default_factory=dict)

    def left(self, kind: str, difference: int) -> float:
        """rathena pc.cpp pc_level_penalty_mod: of the steps that are reached the furthest one counts."""
        return _left(self.penalty[kind], difference)


@lru_cache(maxsize=2048)
def _left(steps: tuple[tuple[int, int], ...], difference: int) -> float:
    reached = [
        (abs(step), rate)
        for step, rate in steps
        if (step > 0 and difference >= step) or (step < 0 and difference <= step)
    ]
    return max(reached)[1] / 100 if reached else 1.0


def attack_of(level: int, stats: Mapping[str, int], weapon: int, *, magic: bool, shoots: bool) -> float:
    """rathena battle.cpp, Renewal: attack of the status points twice, and that of the weapon, which grows with the main
    one. Of magic: status.cpp status_base_matk."""
    dex, luck = stats.get("dex", 1), stats.get("luk", 1)
    if magic:
        return level / 4 + stats.get("int", 1) * 1.5 + dex / 5 + luck / 3 + weapon
    main, other = (dex, stats.get("str", 1)) if shoots else (stats.get("str", 1), dex)
    return 2 * (level / 4 + main + other / 5 + luck / 3) + weapon * (1 + main / 200)


def better(attack: float, usual: float) -> float:
    """How many times the damage of the normal character: as its attack is, within bounds."""
    return min(3.0, max(0.25, attack / usual)) if usual > 0 else 1.0


#: Attack for each refine level of a weapon of level 0 to 5, and the levels that a piece of armour needs for the next
#: point of defence more (rathena db/re/refine.yml).
_REFINED_ATTACK: Final = (0, 2, 3, 5, 7, 8)


def worn(gear: Mapping[int, Gear], pieces: Iterable[tuple[int, int]], *, magic: bool) -> tuple[int, int]:
    """Attack of the weapon and hard defence of all the rest, refining counted. ``pieces``: item, refine level."""
    attack = defence = 0
    for item, refine in pieces:
        one = gear.get(item)
        if one is None:
            continue
        if one.weapon_level:
            attack = max(attack, (one.magic if magic else one.power) + refine * _REFINED_ATTACK[one.weapon_level])
        else:
            defence += one.power + sum(1 + at // 4 for at in range(refine))
    return attack, defence


def gets_through(book: Book, who: Fighter, foe: Foe) -> float:
    """What is left of our damage behind its element and its defence. Zero: it cannot be hurt."""
    share = max(book.elements.get((e, foe.element, foe.element_level), 100) for e in who.elements) / 100
    if who.magic:
        return share * (1000 + foe.magic_defence) / (1000 + foe.magic_defence * 10)
    return share * (4000 + foe.defence) / (4000 + foe.defence * 10)


def blow(who: Fighter, foe: Foe) -> float:
    """HP that one of its attacks takes on the average, those that miss counted."""
    hits = min(1.0, max(0.05, (foe.hit - who.flee) / 100))
    by_hand = foe.blow * (4000 + who.defence) / (4000 + who.defence * 10) - who.soft
    spell = foe.spell * (1000 + who.magic_defence) / (1000 + who.magic_defence * 10) - who.magic_soft
    return max(1.0, by_hand) * hits * foe.blows + max(0.0, spell) * foe.spells


def reckon(
    book: Book, ground: Ground, who: Fighter, aim: str = EXP, hunt: Collection[int] | None = None
) -> Yield | None:
    """An hour there. ``hunt``: only these, and whatever attacks first. None: of the others those that bring more of
    what is asked for. None as an answer: there is nothing that it could kill."""
    return _of(ground, who, [_Row(book, ground, who, *row) for row in ground.foes], aim, hunt)


def _of(ground: Ground, who: Fighter, rows: list[_Row], aim: str, hunt: Collection[int] | None = None) -> Yield | None:
    comers = _Comers(ground, rows)
    if aim == MONEY:
        who = replace(who, zeny_for_hp=who.cheap_hp, zeny_for_shots=who.cheap_shots)
    must, may = [], []
    for row in rows:
        if math.isinf(row.sec):
            continue
        if row.foe.first or (hunt is not None and row.foe.id in hunt):
            must.append(row)
        elif hunt is None:
            may.append(row)
    may.sort(key=lambda row: -(row.net if aim == MONEY else row.exp) / (row.sec + EXTRA_SEC))
    best = _hour(ground, who, must, comers) if must else None
    chosen = must
    for row in may:
        chosen = [*chosen, row]
        found = _hour(ground, who, chosen, comers)
        if best is None or _value(found, aim) > _value(best, aim):
            best = found
        else:
            # They come in the order of what they bring: from here on it only gets less.
            break
    return best


def _value(found: Yield, aim: str) -> float:
    return found.net_h if aim == MONEY else -found.danger if aim == SAFETY else found.exp_h


class _Row:
    """One kind on a ground, against this character."""

    __slots__ = ("back", "count", "exp", "foe", "hurt", "job", "near", "net", "sec", "weight", "zeny")

    def __init__(self, book: Book, ground: Ground, who: Fighter, mob: int, count: int, back: float) -> None:
        foe = self.foe = book.foes[mob]
        self.count, self.back = count, max(1.0, back)
        through = gets_through(book, who, foe)
        self.sec = foe.hp / (who.dps * through) if through > 0 and who.dps > 0 else math.inf
        if who.turns_sec and foe.element == "Undead":
            self.sec = min(self.sec, who.turns_sec)
        above = foe.level - who.level
        exp, drop = (1.0, 1.0) if ground.flat else (book.left("exp", above), book.left("drop", above))
        self.exp, self.job = foe.exp * exp, foe.job_exp * exp
        self.zeny = foe.zeny * drop * PICKED_UP * who.overcharge
        self.weight = foe.weight * drop * PICKED_UP
        # HP a second while it is beside us; and how long that is before it is dead. What we shoot has to come first.
        self.hurt = blow(who, foe) / foe.every
        comes = max(0.0, who.range - foe.range) * foe.step if who.range > SHOOTS else 0.0
        self.near = max(0.0, self.sec - comes)
        #: For the order of those that are hunted for money.
        self.net = self.zeny - self.hurt * min(self.near, 1e6) * who.cheap_hp


class _Comers:
    """Those that come by themselves while we are at one: they strike as long as we stay."""

    __slots__ = ("hurt", "many")

    def __init__(self, ground: Ground, rows: Iterable[_Row]) -> None:
        first = [row for row in rows if row.foe.first]
        count = sum(row.count for row in first)
        #: How many, and HP a second for each of them.
        self.many = min(MOST_AT_ONCE, NOTICED * count / ground.cells)
        self.hurt = sum(row.count * row.hurt for row in first) / max(1, count)


def _hour(ground: Ground, who: Fighter, chosen: Sequence[_Row], comers: _Comers) -> Yield:
    total = sec = hurt = near = exp = job = zeny = weight = back = 0.0
    for row in chosen:
        count = row.count
        total += count
        sec += count * row.sec
        hurt += count * row.hurt
        near += count * row.hurt * row.near
        exp += count * row.exp
        job += count * row.job
        zeny += count * row.zeny
        weight += count * row.weight
        back += count / row.back
    # How many one attack really hits, of those that it could.
    hit = min(who.targets, 1 + NEAR * total / ground.cells)
    walk = WALK_SEC * math.sqrt(ground.cells / total)
    fight = sec / total * who.targets / hit
    each = fight + (EXTRA_SEC + walk) / hit
    kills = 3600 * min(1 / each, back)
    lost = (near / total + comers.many * comers.hurt * each * OTHERS) * kills
    danger = deaths_an_hour(hurt / total * (1 + comers.many) / (who.hp + DRUNK * who.sip))
    # Trips: the bag is full, or the bottles are empty.
    drunk = max(0.0, lost - who.heals * 3600)
    trips = max(kills * weight / total / max(1.0, who.room), drunk / max(1.0, who.bottles))
    away = 1 / (1 + (trips * IN_TOWN_SEC + min(20.0, danger) * DEATH_SEC) / 3600)
    earned = kills * zeny / total
    cost = drunk * who.zeny_for_hp + kills * fight * who.zeny_for_shots + trips * TRIP_ZENY + WINGS_H * WING_ZENY
    gained = kills * exp / total * away
    return Yield(
        map=ground.name,
        exp_h=gained - min(gained * MOST_LOST, danger * away * who.exp_a_death),
        job_h=kills * job / total * away,
        zeny_h=earned * away,
        cost_h=cost * away,
        net_h=(earned - cost) * away,
        danger=danger,
        kills_h=kills * away,
        trips_h=trips * away,
        lost_h=lost * away,
        hunt=tuple(row.foe.id for row in chosen),
    )


def on_the_map(hour: Yield) -> float:
    """Part of the hour that is left when the trips and the deaths are taken off: what is measured on a map knows
    neither."""
    trips = hour.trips_h * IN_TOWN_SEC / 3600
    return (1 - trips) / (1 + min(20.0, hour.danger) * DEATH_SEC / 3600)


def deaths_an_hour(share: float) -> float:
    """``share``: of all our HP and of the potions of that moment, gone in a second when everything that notices us
    strikes."""
    return DEATHS_AT * math.pow(share / 0.01, DEATHS_RISE)


# --- asked while playing ---------------------------------------------------------------------------------------------


@lru_cache(maxsize=1)
def book() -> Book:
    """That of the game. A quarter of a megabyte, read when it is asked for the first time: many never need it."""
    from ro_agent.rules import grounds_table as table

    foes = {row[0]: Foe(*row) for row in table.FOES}
    grounds = {row[0]: Ground(*row) for row in table.GROUNDS}
    normal = {key: tuple((low, Fighter(*row)) for low, row in rows) for key, rows in table.NORMAL.items()}
    return Book(grounds, foes, table.ELEMENTS, table.PENALTY, normal)


def normal(style: str, level: int) -> Fighter | None:
    """Who follows this route (``style``: its key, as in ro_agent/routes) as it is meant, at this level."""
    rows = book().normal.get(style, ())
    fits = [who for low, who in rows if low <= level]
    return replace(fits[-1], level=level) if fits else replace(rows[0][1], level=level) if rows else None


def danger(ground: str, who: Fighter) -> float:
    """Deaths an hour to be expected of this character there. Zero for a map that is not in the book."""
    here = book().grounds.get(ground)
    return _danger(ground, _rounded(who)) if here is not None else 0.0


def is_too_dangerous(ground: str, who: Fighter) -> bool:
    return danger(ground, who) > DEADLY


@lru_cache(maxsize=512)
def _danger(ground: str, who: Fighter) -> float:
    found = reckon(book(), book().grounds[ground], who)
    return found.danger if found is not None else math.inf


def kills_of(ground: str, who: Fighter, hunt: Collection[int]) -> float | None:
    """So many of these an hour, when nothing is hunted there but them and what attacks first. None: the map is not in
    the book, or none of them is there."""
    return _kills_of(ground, _rounded(who), frozenset(hunt)) if ground in book().grounds else None


@lru_cache(maxsize=512)
def _kills_of(ground: str, who: Fighter, hunt: frozenset[int]) -> float | None:
    here = book().grounds[ground]
    count = {mob: count for mob, count, _ in here.foes}
    if not hunt & count.keys():
        return None
    found = reckon(book(), here, who, hunt=hunt)
    if found is None:
        return 0.0
    return found.kills_h * sum(count[mob] for mob in hunt & {*found.hunt}) / sum(count[mob] for mob in found.hunt)


def for_money(ground: str, who: Fighter) -> Yield | None:
    """An hour there for the sake of the money. None: the map is not in the book, or nothing there can be hurt."""
    return _for_money(ground, _rounded(who)) if ground in book().grounds else None


@lru_cache(maxsize=512)
def _for_money(ground: str, who: Fighter) -> Yield | None:
    return reckon(book(), book().grounds[ground], who, MONEY)


def surely(hour: Yield) -> float:
    """Zeny an hour that can be counted on. The loss of HP, and with it the cost, is known only within a factor of two
    (doc 152 §4): so the cost counts twice."""
    return hour.zeny_h - 2 * hour.cost_h


def best(style: str, level: int, aim: str, fighter: Fighter | None = None, *, most: int = 1) -> tuple[Yield, ...]:
    """The best grounds for this character that are safe enough for it, best first. ``style``: the key of its route.
    ``fighter``: as it is now; None: as is normal for the level."""
    who = fighter or normal(style, level)
    return _best(_rounded(who), aim)[:most] if who is not None else ()


@lru_cache(maxsize=64)
def _best(who: Fighter, aim: str) -> tuple[Yield, ...]:
    return tuple(rank(book(), who, aim)[0][:12])


def rank(book: Book, who: Fighter, *aims: str, deadly: float = DEADLY) -> list[list[Yield]]:
    """For each aim every ground that is open to it and safe enough, best first."""
    found: dict[str, list[Yield]] = {aim: [] for aim in aims}
    for ground in book.grounds.values():
        if ground.level > who.level:
            continue
        rows = [_Row(book, ground, who, *row) for row in ground.foes]
        for aim, hours in found.items():
            hour = _of(ground, who, rows, aim)
            if hour is not None and hour.danger <= deadly:
                hours.append(hour)
    return [_ordered(hours, aim) for aim, hours in found.items()]


def _ordered(hours: list[Yield], aim: str) -> list[Yield]:
    if aim == EXP:
        earns = max((hour.net_h for hour in hours), default=0.0)
        return sorted(hours, key=lambda hour: -paid_for(hour, earns))
    return sorted(hours, key=lambda hour: -_value(hour, aim))


def paid_for(hour: Yield, earns: float) -> float:
    """Experience an hour, when the hours count too in which what it costs is earned elsewhere, at ``earns`` an hour.
    Without it the best ground would always be the one with the most potions, which nobody can pay for."""
    return hour.exp_h / (1 + max(0.0, -hour.net_h) / max(LEAST_EARNED, earns))


def _rounded(who: Fighter) -> Fighter:
    """To steps of about a tenth: a level or a few points more or less change no answer."""

    def about(value: float) -> float:
        return round(1.1 ** round(math.log(value, 1.1)), 2) if value > 0 else value

    return replace(
        who, hp=int(about(who.hp)), dps=about(who.dps), attack=0.0, defence=round(who.defence, -1),
        soft=who.soft // 10 * 10, magic_defence=who.magic_defence // 5 * 5, magic_soft=who.magic_soft // 10 * 10,
        flee=who.flee // 10 * 10, heals=round(who.heals), zeny_for_hp=about(who.zeny_for_hp), sip=about(who.sip),
        bottles=about(who.bottles), exp_a_death=about(who.exp_a_death), zeny_for_shots=about(who.zeny_for_shots),
        room=round(who.room, -3), cheap_hp=about(who.cheap_hp), cheap_shots=about(who.cheap_shots),
    )  # fmt: skip
