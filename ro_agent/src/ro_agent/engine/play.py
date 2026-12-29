"""How the endless round goes, for the console: which part of it now, what it earns, what it carries and needs.

Nothing here is decided from: the planner's own numbers, put into words once a second at most.
"""

from __future__ import annotations

from dataclasses import dataclass
from enum import StrEnum

from ro_agent.engine.types import SourceRef


class Stage(StrEnum):
    # The round, in its order.
    SUPPLY = "supply"
    TRAVEL = "travel"
    HUNT = "hunt"
    RETURN = "return"
    STORE = "store"
    SELL = "sell"
    # What comes in between.
    REPAIR = "repair"
    ERRAND = "errand"
    REST = "rest"


#: The parts that every round has.
ROUND = (Stage.SUPPLY, Stage.TRAVEL, Stage.HUNT, Stage.RETURN, Stage.STORE, Stage.SELL)


class Fate(StrEnum):
    SELL = "sell"
    STORE = "store"
    KEEP = "keep"
    WORN = "worn"


@dataclass(frozen=True, slots=True)
class Stock:
    """One kind of supplies: how many there are, how many there should be at least, and with how many we set out."""

    item_id: int
    name: str
    have: int
    least: int = 0
    wanted: int = 0


@dataclass(frozen=True, slots=True)
class Planned:
    """One thing in the bag, and what the next trip does with it."""

    # Place in the bag: the same name may stand there twice.
    index: int
    name: str
    amount: int
    fate: Fate
    # How many of them.
    moves: int
    why: str


@dataclass(frozen=True, slots=True)
class Aim:
    """Something that the character is on the way to, for people: the next job, the next map, a better weapon."""

    # One or two words: 「轉職」.
    name: str
    # What it is: 「轉職成騎士」.
    text: str
    # How far it is. ``top`` 0: there is no number to it.
    now: int = 0
    top: int = 0
    # What the numbers count: 「Job」, 「Zeny」.
    unit: str = ""


@dataclass(frozen=True, slots=True)
class Survey:
    """What the planner knows of the round, as of one frame."""

    # None: not known, or no run.
    stage: Stage | None = None
    # More about the stage, for people.
    doing: str = ""
    stocks: tuple[Stock, ...] = ()
    # None: the bag could not be read.
    bag: tuple[Planned, ...] | None = None
    # At this share of the weight limit it goes home; None: it does not.
    home_weight_pct: int | None = None
    # Whether it goes home when a stock falls below its least. False: only the player can bring more.
    home_for_stock: bool = True
    # What comes next, the nearest first.
    aims: tuple[Aim, ...] = ()


@dataclass(frozen=True, slots=True)
class Minute:
    """One minute of play. Pauses are left out."""

    base_exp: int = 0
    job_exp: int = 0
    kills: int = 0
    # What the purse held when it was over; None: not known.
    zeny: int | None = None


@dataclass(frozen=True, slots=True)
class Moved:
    item_id: int
    # "picked", "sold", "stored", "bought", "taken"
    how: str
    amount: int


@dataclass(frozen=True, slots=True)
class Killed:
    class_id: int
    # Only to be shown: it may be known later than the kill.
    name: str
    amount: int


@dataclass(frozen=True, slots=True)
class Play:
    survey: Survey = Survey()
    # How long the stage goes on.
    stage_ms: int = 0
    # Rounds that came back to the hunting ground.
    rounds: int = 0
    # Oldest first; the last one is not over yet.
    minutes: tuple[Minute, ...] = ()
    moved: tuple[Moved, ...] = ()
    # What the purse holds more or less than when the run began; None: not known.
    zeny_change: int | None = None
    # Our kills by the kind of monster, the most first.
    killed: tuple[Killed, ...] = ()


@dataclass(frozen=True, slots=True)
class SettingRow:
    """One value of the settings in use."""

    path: tuple[str, ...]
    value: str
    # None: nobody wrote it, it is the default.
    source: SourceRef | None = None
    # What it is for, as in the reference of the settings.
    about: str = ""
