"""What the planner remembers from frame to frame.

It learns only from the contexts it is given, never from its own proposals: whether an intent was sent shows in the
tickets. So observe mode, active mode and a replay remember the same things for the same frames. What a ticket does not
tell, such as whom a step led away from, is noted beside the proposal and counts once its ticket is seen (Asked).
"""

from __future__ import annotations

from collections.abc import Callable, Iterable, Sequence
from dataclasses import dataclass, field

from ro_agent.behavior.job_quest.state import Chains, Lesson, Offers, Pieces, QuestMemory
from ro_agent.behavior.rests import Rests
from ro_agent.behavior.sights import Sights
from ro_agent.behavior.steal import THEFTS, Pockets
from ro_agent.behavior.town.state import TownMemory, Trip, place_of
from ro_agent.behavior.until import ENDS, Mark, forget, until
from ro_agent.config.job_quests import JobQuest
from ro_agent.engine import events
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.reasons import cause_of, explain
from ro_agent.engine.ticket_book import ATTACK_QUIET_MS as ASK_AGAIN_MS
from ro_agent.engine.types import (
    ActionKind,
    Cell,
    Epochs,
    Frame,
    GameEvent,
    JsonValue,
    Ticket,
    TicketState,
    Unit,
    UnitKind,
)
from ro_agent.rules.bag import FLY_WING, FREE_FLY_WING
from ro_agent.rules.geometry import square_distance
from ro_agent.rules.needs_table import AT_ONCE
from ro_agent.rules.resources import Reservations, item_key

CASTS = (ActionKind.CAST_UNIT, ActionKind.CAST_GROUND)
#: What a skill did is reckoned from the last casts, about so many.
CASTS_KEPT = 16
#: Sent or on its way; the answer is still expected.
WAITING = frozenset({TicketState.PROPOSED, TicketState.QUEUED, TicketState.APPROACHING, TicketState.SENT})

#: The use happened, or may have.
SPENT = frozenset(TicketState) - {TicketState.REJECTED, TicketState.CANCELLED}

# How long something that was refused is left alone.
REFUSED_MS = 2_000
MOST_BOOST_MS = 60_000
GIVE_UP_MS = 30_000
# So many blows of one skill in a row that a kind of monster took nothing from, when none ever did: a spell always hits,
# so that is its element. An arrow may just have missed, which is why it is tried again after a while.
VAIN_BLOWS = 6
VAIN_MS = 300_000
# What only a long way round leads to: from another corner it may be near.
FAR_ROUND_MS = 10_000
# Asked to walk up to a monster for so long without leaving the cell. Asked less often than the gap: not in a row.
STILL_MS, STILL_GAP_MS = 4_000, 3_000
#: Fly wings: the free one of beginners first. Both do what the first level of teleport does.
WINGS = (FREE_FLY_WING, FLY_WING)
# What was refused, to how long it is left alone the first time and at most; the time doubles with each refusal in a
# row. Anything else: REFUSED_MS every time.
_BACKOFF_MS = {
    "skill:": (REFUSED_MS, 60_000),
    "ammo:": (REFUSED_MS, 60_000),
    "fly:": (30_000, 300_000),
    "equip:": (30_000, 300_000),
    "feed:": (10_000, 300_000),
    "rest:": (300_000, 900_000),
    "grow:": (10_000, 300_000),
    "cart:": (30_000, 300_000),
    "companion": (10_000, 60_000),
    "respawn": (3_000, 10_000),
    "navigate": (5_000, 60_000),
    "way:": (300_000, 1_800_000),
    "dismount": (5_000, 60_000),
    # The game writes three lines into the chat each time.
    "party:share": (300_000, 900_000),
    # Who is not ready yet says no.
    "party:": (60_000, 60_000),
}
# The host's words for a map where neither the skill nor a wing works.
NO_FLIGHTS = "no teleport on this map"
# The host's words for the cause USESKILL_FAIL_THIS_WEAPON: true until something else is in our hands.
WRONG_WEAPON = "ServerRefused: cause 6"
# Causes of the server (engine.reasons.CAUSES) that stay true until something else is worn, bought or fetched, or the
# map changes. 0 says nothing more than no: it may be the map, a state or the target.
LASTING_CAUSES = frozenset(
    {3, 7, 8, 13, 25, 33, 34, 35, 37, 57, 71, 72, 77, 78, 84, 87, 90, 91, 92, 93, 95, *range(104, 111)}
)
NO_CAUSE = "ServerRefused: cause 0"
# So often in a row for the same such reason, and a skill is left alone this long.
SAME_REFUSALS = 3
BACKSTAB = "skill:212"
# So long a cell behind a monster counts as a wall, and after so many in a row it must be something else.
NO_ROOM_MS, NO_ROOM_REFUSALS = 60_000, 8
STUCK_MS, UNTOLD_MS = 600_000, 180_000
# EQP_HAND_R | EQP_HAND_L.
HAND_SLOTS = 2 | 32
FIRE_WALL = 18
type Hands = tuple[tuple[int, int], ...]
# A blow broke the cast off: the next one may well succeed.
INTERRUPTED_MS = 300
# Broken off so many times in a row: under this fire it takes too long, so something else has its turn, for
# longer each time.
BROKEN_CASTS = 3
BROKEN_MS, MOST_BROKEN_MS = 2_000, 10_000
# A cell that cannot be walked to is left out this long when stepping back.
NO_WAY_BACK_MS = 10_000
# The game's word for a way longer than we allow (max_steps).
_FAR_ROUND = "NoPath: too far round"
# So many cells in a row that cannot be stepped back to: fight a moment first.
BLOCKED_STEPS = 4
# Of a step that was refused: the map was being loaded, the link or the control was not there. The way may be fine.
_NOT_THE_WAY = ("NotReady", "NotSent", "LeaseLost", "LinkLost", "RateLimited", "StaleEpoch", "StaleRevision")
# The player has the chat line or a box open, or is steering: the game takes nothing from us until that is over. It says
# nothing about the way, the skill or the item.
PLAYER_BUSY = "ManualInput"
# So long until the game is asked again.
PLAYER_BUSY_MS = 1_000
# Between two items (rathena, item_use_interval), and some for the way there.
ITEM_GAP_MS = 150
# These say something about the moment, not about the skill.
_PASSING_REASONS = ("TargetLost", "OutOfRange", "NoPath", "Busy", "Sitting", "StaleEpoch", "StaleRevision")
# The map or the bag had changed since it was decided, or the line was busy: it was never asked of the server.
_VOIDED = ("StaleEpoch", "StaleRevision", "RateLimited", "NotSent")
# What stays true whatever map we are on and whatever is planned next.
_LASTING = ("item:", *(name for name in _BACKOFF_MS if name != "fly:"))
# These do not end a standing attack.
_HANDS_FREE = frozenset(
    {
        ActionKind.USE_ITEM,
        ActionKind.EQUIP_AMMO,
        ActionKind.CART_PUT,
        ActionKind.CART_TAKE,
        ActionKind.ALLOCATE_STAT,
        ActionKind.ALLOCATE_SKILL,
        ActionKind.PET_FEED,
        ActionKind.HOMUNCULUS_FEED,
        ActionKind.HOMUNCULUS_REST,
        ActionKind.COMPANION_ATTACK,
    }
)
# Damage taken longer ago than this says nothing about the next blow.
HIT_MEMORY_MS = 5_000
# No blow of ours seen for this long: the attack is taken to have stopped. Within reach, with nothing to walk first,
# ASK_AGAIN_MS is enough.
ATTACK_QUIET_MS = 3_000
# An attack asked for again and again from one cell without a blow, not even a miss: it is left.
IN_VAIN_MS = 8_000
# So long nobody else is in sight before a hurt one that the quest wants is taken for left behind.
ALONE_MS = 2_000
# So often a monster gets HP back without having come below its least before it is let be.
HEALED_TIMES = 8
# Out of potions so often within minutes: more time goes into the way than into the hunt (behavior.routes).
TOO_OFTEN_DRY = 2
# What we struck is ours for this long out of sight; and for how long what lies where it fell goes before a new fight.
PREY_MS, KILL_MS = 5_000, 20_000
# After a confirmed skill, how long the next one of a combo still counts.
COMBO_WINDOW_MS = 1_500
# So long after we walked out of the sight of a boss we do not walk back to where it was.
SHUNNED_MS = 60_000
# A path is cut into this many steps; shorter after each failure (263 §10).
STEP_SIZES = (14, 7, 3, 1)
# How many misses a cast that the server does not answer counts for: each takes two seconds.
UNANSWERED = 3
# So long after a cast without an answer a plain blow goes first.
DEAF_MS = 3_000
# The damage of a skill on the ground shows a moment after the skill itself.
SHOWS_MS = 1_000


@dataclass(slots=True)
class Throw:
    """A skill on the ground or around ourselves. Its ticket does not say which monster it was meant for."""

    target: str
    since_ms: int
    # When a blow of it would have shown, once the skill went off with the monster in it; and how many misses it is.
    due_ms: int | None = None
    counts: int = 1


@dataclass(slots=True)
class Patrol:
    index: int = field(default=0, metadata=until("character"))
    # Place in STEP_SIZES.
    shrink: int = field(default=0, metadata=until("landing"))
    # Waypoints given up in a row.
    failures: int = field(default=0, metadata=until("landing"))
    # When the last lack of progress was counted.
    stalled_ms: int = field(default=0, metadata=until("landing"))
    # Just come here, on foot or through the air: the round goes on with the nearest point.
    landed: bool = field(default=True, metadata=until("landing"))
    # Without a round: where we are going, the stops on the way here, the last one at the end, and the parts of the map
    # (movement.PART_CELLS) that we have been in.
    roam: Cell | None = field(default=None, metadata=until("landing"))
    roamed: list[Cell] = field(default_factory=list, metadata=until("landing"))
    looked: set[Cell] = field(default_factory=set, metadata=until("landing"))
    # From which corner of the map to which one the game found no way (movement.CORNER_CELLS).
    no_way: set[tuple[Cell, Cell]] = field(default_factory=set, metadata=until("landing"))
    # Where the game would not go: no ground, or the end of the map.
    walls: list[Cell] = field(default_factory=list, metadata=until("landing"))
    # Out of the sight of a boss: where to, and how many ways in a row the game refused.
    away: Cell | None = field(default=None, metadata=until("landing"))
    turned: int = field(default=0, metadata=until("landing"))


@dataclass(slots=True)
class Approach:
    """Going up to a monster from a cell that we do not get away from."""

    target: str
    cell: Cell
    since_ms: int
    seen_ms: int
    # Steps in a row that led nowhere. Those of the round are counted by themselves (Patrol).
    refused: int = 0

    def leads_nowhere(self, now: int) -> bool:
        """Every way there was tried; or no step was refused, and still nothing has moved us for a while.

        The host may have us one cell away from where the server does. The server then has nothing to walk, and the
        step ends as if somebody stood in the way.
        """
        return self.refused >= len(STEP_SIZES) or now - self.since_ms >= STILL_MS


@dataclass(slots=True)
class Setback:
    """Something that would end the run is tried again (behavior.setbacks)."""

    seen_ms: int
    # How many in a row, and until when to wait; None: the next try is on.
    count: int = 0
    until_ms: int | None = None


@dataclass(slots=True)
class Mend:
    """Getting the HP back after a death (behavior.mend)."""

    # Since when we have only waited; when the last healing skill went out.
    wait_ms: int | None = None
    cast_ms: int | None = None
    # The storage has been asked for potions (job_quest.bare).
    asked: bool = False
    # The storage and the shops have been asked once more on this trip, for want of a potion.
    shopped: bool = False


@dataclass(slots=True)
class TrainingMemory:
    """behavior.routes."""

    # The step in use, with the level when it was begun or the last one gained, and how often we had died of it when it
    # was begun or last found too hard.
    stage: str | None = field(default=None, metadata=until("character"))
    level: int = field(default=0, metadata=until("character"))
    deaths: int = field(default=0, metadata=until("character"))
    # Our own Base level in the last frame.
    base: int = field(default=0, metadata=until("frame"))
    # When we died, by the step that it counts for (routes.see_deaths). The step that a death on this map would count
    # for now, and how many deaths of the run have been looked at.
    died: dict[str, list[int]] = field(default_factory=dict, metadata=until("character"))
    at: tuple[str, str] | None = field(default=None, metadata=until("frame"))
    seen_deaths: int = field(default=0, metadata=until("frame"))
    # How often since then the potions were gone soon after we came, or one of the party that we lead fell.
    dry: int = field(default=0, metadata=until("character"))
    # The step whose settings were asked for, and when.
    wanted: str | None = field(default=None, metadata=until("pause"))
    asked_ms: int | None = field(default=None, metadata=until("character"))
    # Its settings could not be had: until when the old ones do.
    refused_until_ms: int = field(default=0, metadata=until("stop"))
    # Steps that are too hard below some level, and how often each has turned out to be. The time is that from when on a
    # map that the player has named is tried again, with money and without a new level.
    rests: Rests[str] = field(default_factory=Rests, metadata=until("life"))
    # The step in use costs more than it brings, and the money would soon be gone.
    loses: bool = field(default=False, metadata=until("character"))
    # Those of the route that were left because they cost more than they brought.
    costly: set[str] = field(default_factory=set, metadata=until("life"))
    # Of the ground for money in use: so long hunted there, with so many kills of the run before that, and when last
    # looked at. And until when those are left alone that others had hunted empty (behavior.earning).
    hunted_ms: int = field(default=0, metadata=until("character"))
    kills_before: int = field(default=0, metadata=until("character"))
    looked_ms: int = field(default=0, metadata=until("frame"))
    empty: dict[str, int] = field(default_factory=dict, metadata=until("character"))


@dataclass(slots=True)
class Company:
    """The party of the settings (behavior.company)."""

    # Our part while the party trains together (config.routes.PARTS); None: each for themselves.
    part: str | None = field(default=None, metadata=until("part"))
    # When the ones we go by were last online and in the party with us.
    seen_ms: int | None = field(default=None, metadata=until("party"))
    # Nobody came to the meeting, or the leader did not move on: each for themselves until then.
    alone_until_ms: int = field(default=0, metadata=until("party"))
    # We have been to town since we take part.
    met: bool = field(default=False, metadata=until("part"))
    # Of the leader: under way or in the field since the last meeting, and since when.
    away: bool = field(default=False, metadata=until("part"))
    away_ms: int = field(default=0, metadata=until("part"))
    # The trip to town that the next meeting belongs to.
    trip: Trip | None = field(default=None, metadata=until("part"))
    # Since when we stand at the meeting place; or who follows: since when the leader has been in town.
    waiting_ms: int | None = field(default=None, metadata=until("part", "pause"))
    # The lowest level in the party when the map was last chosen; None: to be chosen at the next meeting.
    level: int | None = field(default=None, metadata=until("part"))
    # Where each of the others stands, and since when.
    stood: dict[str, tuple[Cell | None, int]] = field(default_factory=dict, metadata=until("part"))
    # Set out with us and not seen in the field yet; seen in the field with us; did not come to the last meeting.
    expected: set[str] = field(default_factory=set, metadata=until("part"))
    beside: set[str] = field(default_factory=set, metadata=until("part"))
    missed: set[str] = field(default_factory=set, metadata=until("part"))
    # Since when we wait for one of them in the field, and until when we do not any more.
    slow: dict[str, int] = field(default_factory=dict, metadata=until("part", "pause"))
    excused: dict[str, int] = field(default_factory=dict, metadata=until("part"))
    # Lying dead near us.
    down: set[str] = field(default_factory=set, metadata=until("part"))
    # Of the leader: whom we go to meet, and since when. Of the others: since when we wait to be met, whether we have
    # been beside the leader since we came to this map.
    fetched: dict[str, int] = field(default_factory=dict, metadata=until("part", "pause"))
    landed_ms: int | None = field(default=None, metadata=until("part", "pause"))
    joined: bool = field(default=False, metadata=until("part"))
    # The fight that brings nothing: what would show that it does (company._wins_nothing), since when that has not
    # changed, and when we were last bitten.
    struggle: tuple[object, int, int] | None = field(default=None, metadata=until("part", "pause"))
    # The ground behind a gate that everybody has to talk their own way through, and since when we are at it.
    story: tuple[str, int] | None = field(default=None, metadata=until("part"))
    # Whom the raiser stays with, and since when.
    fallen: dict[str, int] = field(default_factory=dict, metadata=until("part", "pause"))
    # Since when the leader is on a map where the party has no business: changing the job, most likely.
    strayed_ms: int | None = field(default=None, metadata=until("party"))
    # The levels were too far apart to share; the level of the leader when we left them for that reason.
    apart: bool = field(default=False, metadata=until("party"))
    left_at: int | None = field(default=None, metadata=until("party"))
    left_ms: int | None = field(default=None, metadata=until("party"))


@dataclass(frozen=True, slots=True)
class Asked:
    """An operation the last decision asked for, and what is to be remembered once it is out. It may not go out: we only
    watch, or the one before it is not settled."""

    kind: ActionKind
    args: dict[str, JsonValue]
    # The operations there were already.
    before: frozenset[str]
    notes: tuple[Callable[[Memory], None], ...]

    def is_answered_by(self, ticket: Ticket) -> bool:
        return ticket.kind is self.kind and ticket.operation_id not in self.before and ticket.args == self.args


@dataclass(slots=True)
class Hatred:
    """Whom a star gladiator hates, and who lives here (behavior.hatred)."""

    map: str | None = field(default=None, metadata=until("life"))
    # By kind, on this map: the star of its size, the most HP seen, how many of them we went for.
    foes: dict[int, tuple[int, int, int]] = field(default_factory=dict, metadata=until("life"))
    counted: str | None = field(default=None, metadata=until("life"))
    # By star. ``clean``: a star that is not in here is free, for we have wiped all of them out ourselves.
    hated: dict[int, int] = field(default_factory=dict, metadata=until("life"))
    clean: bool = field(default=False, metadata=until("life"))
    wiped_ms: int | None = field(default=None, metadata=until("life"))
    tries: dict[int, int] = field(default_factory=dict, metadata=until("life"))
    # A cast on its way: the star (0: the record), the kind, and when.
    asked: tuple[int, int, int] | None = field(default=None, metadata=until("life"))


@dataclass(slots=True)
class Memory:
    epochs: Epochs | None = field(default=None, metadata=until("frame"))
    asked: Asked | None = field(default=None, metadata=until("landing"))
    reservations: Reservations = field(default_factory=Reservations, metadata=until("character"))
    # "item:<id>" or "skill:<id>" to when it was last asked for.
    last_used: dict[str, int] = field(default_factory=dict, metadata=until("character"))
    # The value and the points left as they were when the last point was asked for (behavior.growth).
    grown: dict[str, tuple[int, int]] = field(default_factory=dict, metadata=until("character"))
    # Potions of speed and what else is taken for a status: how many since it was last seen, and from when on the next
    # one counts (behavior.boosts).
    boosts_unseen: dict[int, tuple[int, int]] = field(default_factory=dict, metadata=until("character"))
    # What was refused, to until when and why: also "unit:<key>", "loot:<key>", "sit", "kite",
    # "cell:<x>:<y>", "ammo:<id>". What begins with one of ``_LASTING`` stays until somebody else is played, and all
    # else, with it the wings, until the next landing. That one ends a "way:" to a place as well.
    suspended: dict[str, tuple[int, str]] = field(default_factory=dict, metadata=until("itself"))
    # How often in a row it was refused, and the last operation counted.
    refusals: dict[str, tuple[int, str]] = field(default_factory=dict, metadata=until("character"))
    # Skills the server does not cast with what was in our hands: the last operation counted, and those hands.
    unfit: dict[str, tuple[str, Hands]] = field(default_factory=dict, metadata=until("character"))
    hands: Hands = field(default=(), metadata=until("frame"))
    # Skills refused again and again for the same reason: how often, and the map and the gear it was with.
    stuck: dict[str, tuple[int, str, object]] = field(default_factory=dict, metadata=until("character"))
    around: object = field(default=None, metadata=until("frame"))
    approach: Approach | None = field(default=None, metadata=until("character"))
    # The last walk asked for was one of those, not a part of the round.
    walks_up: bool = field(default=False, metadata=until("character"))
    # Casts broken off in a row, and when the last began.
    broken: dict[str, tuple[int, int]] = field(default_factory=dict, metadata=until("character"))
    sights: Sights = field(default_factory=Sights, metadata=until("landing"))
    training: TrainingMemory = field(default_factory=TrainingMemory, metadata=until("parts"))
    company: Company = field(default_factory=Company, metadata=until("parts"))
    # The quest that was done in the last look, and what is remembered of it.
    chosen: JobQuest | None = field(default=None, metadata=until("frame"))
    quest: QuestMemory = field(default_factory=QuestMemory, metadata=until("parts"))
    offers: Offers = field(default_factory=Offers, metadata=until("parts"))
    lesson: Lesson = field(default_factory=Lesson, metadata=until("parts"))
    pieces: Pieces = field(default_factory=Pieces, metadata=until("parts"))
    chains: Chains = field(default_factory=Chains, metadata=until("parts"))
    # Job quests that did not work out (job_quest.put_off).
    quest_rests: Rests[str] = field(default_factory=Rests, metadata=until("stop"))
    # The settings that errands have asked for of late, and when (job_quest.gather.ask_for).
    changes: tuple[tuple[str, int], ...] = field(default=(), metadata=until("character"))
    # The step that a job quest had come to when its price was paid, where nothing else shows that it was. Kept on disk
    # (behavior/keeping.py) until the quest is in the log.
    paid: dict[str, int] = field(default_factory=dict, metadata=until("character"))

    # The map of the last frame.
    map: str | None = field(default=None, metadata=until("frame"))
    # The map last seen to let nobody teleport.
    no_flights_on: str | None = field(default=None, metadata=until("character"))
    barred_by: str = field(default="", metadata=until("character"))
    # When we were last seen casting, and the items still listed that were refused because of it.
    casting_ms: int = field(default=-ITEM_GAP_MS - 1, metadata=until("character"))
    over_a_cast: set[str] = field(default_factory=set, metadata=until("character"))
    # Dead, as far as the last frame told.
    down: bool = field(default=False, metadata=until("frame"))
    deaths: list[int] = field(default_factory=list, metadata=until("character"))
    # The same for who waits to be raised, counted anew when the player goes on after a pause for dying.
    falls: list[int] = field(default_factory=list, metadata=until("falls"))
    died_on: str | None = field(default=None, metadata=until("character"))
    respawning: bool = field(default=False, metadata=until("fall"))
    # Since when we stand at the save point after a death, with everything to be made ready again. Set here; cleared by
    # whoever brings us back to the hunting ground.
    refit_since_ms: int | None = field(default=None, metadata=until("fall"))
    # Up again at the save point and not looked after yet; what to tell about it on the way back.
    mend: Mend | None = field(default=None, metadata=until("fall"))
    mend_note: str = field(default="", metadata=until("fall"))
    # When we last flew away.
    flew_ms: int | None = field(default=None, metadata=until("character"))
    # At the rally point: since when, when last, and how many times it came to that.
    regroup_ms: int | None = field(default=None, metadata=until("landing"))
    regroup_seen_ms: int = field(default=0, metadata=until("character"))
    regroups: int = field(default=0, metadata=until("landing"))
    following: bool = field(default=False, metadata=until("landing"))
    # A skill cast on a friend, "skill:<id>@<unit key>", to when and how many times in a row.
    helped: dict[str, tuple[int, int]] = field(default_factory=dict, metadata=until("character"))

    # The bolt last put into our hands with Spell Fist, and when (behavior.spell_fist).
    fist: tuple[int, int] | None = field(default=None, metadata=until("character"))
    hatred: Hatred = field(default_factory=Hatred, metadata=until("parts"))
    target: str | None = field(default=None, metadata=until("landing"))
    challenger: str | None = field(default=None, metadata=until("landing"))
    challenger_seen: int = field(default=0, metadata=until("landing"))
    # The unit our standing attack is on, and the last sign that it goes on.
    attacking: str | None = field(default=None, metadata=until("landing"))
    attack_seen_ms: int = field(default=0, metadata=until("character"))
    attack_created_ms: int = field(default=-1, metadata=until("character"))
    # The unit, our cell and since when we ask to strike it from there and nothing at all comes of it.
    in_vain: tuple[str, Cell, int] | None = field(default=None, metadata=until("landing"))
    misses: dict[str, int] = field(default_factory=dict, metadata=until("landing"))
    # When a blow of ours last came to anything at all at a unit, a miss too; and the last cast that was counted.
    struck_ms: dict[str, int] = field(default_factory=dict, metadata=until("landing"))
    # By kind of monster and skill: so many blows that did nothing, and when the last was; None: it has hurt that kind.
    in_vain_by: dict[tuple[int, int], tuple[int | None, int]] = field(default_factory=dict, metadata=until("character"))
    # What each skill of ours did of late: casts, damage, and when the last cast that counts was asked for.
    power: dict[int, tuple[int, int, int]] = field(default_factory=dict, metadata=until("character"))
    # Casts in a row at one monster that no blow came of, not even a miss.
    idle_casts: tuple[str, int] = field(default=("", 0), metadata=until("character"))
    counted_cast_ms: int = field(default=-1, metadata=until("character"))
    # The monster of the last cast that nobody answered, and when we stopped waiting for it.
    unheard: tuple[str, int] = field(default=("", 0), metadata=until("landing"))
    # By operation, those that hurt at once and are not judged yet; and when the last one was cast.
    throws: dict[str, Throw] = field(default_factory=dict, metadata=until("landing"))
    thrown_ms: int = field(default=-1, metadata=until("character"))
    # Where the last Backstab was to take us, and the cells it was refused for: walls, as far as anybody can tell.
    behind: Cell | None = field(default=None, metadata=until("character"))
    no_room: dict[Cell, int] = field(default_factory=dict, metadata=until("map"))
    last_kill_ms: int | None = field(default=None, metadata=until("landing"))
    # Where what we struck was last seen, and when; where it fell. Kept when it is out of sight: the news of a death
    # and the end of the unit come together.
    prey: dict[str, tuple[Cell, int]] = field(default_factory=dict, metadata=until("landing"))
    # Damage seen at each monster since it was last healed, its HP in the last frame, and the most HP one of a kind was
    # seen to have: dealt that, it is dead, though the news comes a second later.
    dealt: dict[str, int] = field(default_factory=dict, metadata=until("landing"))
    hp_left: dict[str, int] = field(default_factory=dict, metadata=until("landing"))
    # The least HP that we brought each to, and how often it got some back since.
    healed_up: dict[str, tuple[int, int]] = field(default_factory=dict, metadata=until("landing"))
    most_hp: dict[int, int] = field(default_factory=dict, metadata=until("character"))
    # On the way through a place: since when we fight the one that came at us, and the kinds that we did nothing to
    # (job_quest.beset).
    beset_by: tuple[str, int] = field(default=("", 0), metadata=until("landing"))
    too_hard: Rests[int] = field(default_factory=Rests, metadata=until("life"))
    # Kinds that have lost a good part of their HP to us.
    can_hurt: set[int] = field(default_factory=set, metadata=until("life"))
    # Since when nobody can tell whether another player fights a monster that we would take.
    unsure: dict[str, int] = field(default_factory=dict, metadata=until("landing"))
    # Since when one that the quest wants is in sight with no player outside our party there.
    alone_ms: dict[str, int] = field(default_factory=dict, metadata=until("landing"))
    kills: list[tuple[Cell, int]] = field(default_factory=list, metadata=until("landing"))
    # What we were fighting in the last frame; when one of them was last gone from sight.
    fought: frozenset[str] = field(default=frozenset(), metadata=until("landing"))
    gone_ms: int | None = field(default=None, metadata=until("landing"))
    gone_cell: Cell | None = field(default=None, metadata=until("landing"))
    # Whom we stole from, and whom we tried to (behavior.steal).
    pockets: Pockets = field(default_factory=Pockets, metadata=until("landing"))
    # The last confirmed skill and when.
    combo: tuple[int, int] | None = field(default=None, metadata=until("landing"))
    # Damage taken lately: when, how much.
    hits: list[tuple[int, int]] = field(default_factory=list, metadata=until("landing"))
    # Who did it, and when last.
    struck_by: dict[str, int] = field(default_factory=dict, metadata=until("landing"))
    resting: frozenset[str] = field(default=frozenset(), metadata=until("landing"))
    loot_since: dict[str, int] = field(default_factory=dict, metadata=until("landing"))
    # What lies there and had no room in the bag, counted once each (behavior.loot).
    left_lying: set[str] = field(default_factory=set, metadata=until("landing"))
    patrol: Patrol = field(default_factory=Patrol, metadata=until("parts"))
    # The ways off the map as they were last known, and all cells where one of them takes us (movement).
    beside_portals: tuple[tuple[Cell, ...], frozenset[Cell]] = field(
        default=((), frozenset()), metadata=until("character")
    )
    cell: Cell | None = field(default=None, metadata=until("landing"))
    moved_ms: int = field(default=0, metadata=until("character"))
    # Where the last step back from a monster leads.
    retreat: tuple[object, object] | None = field(default=None, metadata=until("landing"))
    # Bosses we walked away from: where each was last seen, and when.
    shunned: dict[str, tuple[Cell, int]] = field(default_factory=dict, metadata=until("map"))
    # The kinds that one spell fells, and which; and what each monster was struck with (walls of fire left out).
    felled_by: dict[int, int] = field(default_factory=dict, metadata=until("life"))
    struck_with: dict[str, tuple[int, list[int]]] = field(default_factory=dict, metadata=until("landing"))
    # Whom we wanted to step back from last, when, and where we stood; and the kinds that were beside us again at once,
    # with until when that counts.
    stepped_from: dict[str, tuple[int, Cell]] = field(default_factory=dict, metadata=until("character"))
    keeps_up: dict[int, int] = field(default_factory=dict, metadata=until("character"))
    # Of the kinds that a shooter steps back from: how often they struck us on the way, less how often they did not.
    on_our_heels: dict[int, int] = field(default_factory=dict, metadata=until("character"))
    # When a goal was first seen to be reached in the middle of a fight.
    goal_ms: int | None = field(default=None, metadata=until("landing"))
    # Since when the points of the last level are being spent (behavior.growth).
    last_points_ms: int | None = field(default=None, metadata=until("pause"))
    # Since when there has been nothing to fight.
    searching_ms: int | None = field(default=None, metadata=until("map"))
    # The player is typing or steering: until when nothing is asked of the game.
    player_until_ms: int = field(default=0, metadata=until("character"))
    setback: Setback | None = field(default=None, metadata=until("stop"))
    # Cleared by TownMemory.reset.
    town: TownMemory = field(default_factory=TownMemory, metadata=until("itself"))

    def forget(self, event: Mark) -> None:
        forget(self, event)
        if "landing" not in ENDS[event]:
            return
        wings = {item_key(wing) for wing in WINGS}
        self.suspended = {k: v for k, v in self.suspended.items() if k.startswith(_LASTING) and k not in wings}
        if event in ("landing", "stop"):
            # There may be a way from here to where there was none. After a stop the player may have walked us there.
            self.suspended = {k: v for k, v in self.suspended.items() if not k.startswith("way:")}

    def observe(self, context: PlanContext) -> None:
        frame = context.frame
        now, seen = frame.now_ms, frame.epochs
        self._see_sent((*context.open_tickets, *frame.tickets))
        self.asked = None
        if self.epochs is not None and (seen.generation, seen.session, seen.map) != (
            self.epochs.generation,
            self.epochs.session,
            self.epochs.map,
        ):
            # Unit keys and cells of another map or login mean nothing here, even when they look the same.
            same_map = seen.session == self.epochs.session and frame.self.map in (None, self.map)
            self.forget("landing" if same_map else "map")
        self.epochs = seen
        self.hands = tuple(sorted((b.index, b.item_id) for b in frame.bag if (b.worn_in or 0) & HAND_SLOTS))
        self._see_around(context)
        self._see_life(context)
        self.town.observe(context, on_quest=self.quest.has_led(now))
        self.reservations.observe(frame, context.open_tickets)
        self.suspended = {k: v for k, v in self.suspended.items() if v[0] > now}
        self.shunned = {k: v for k, v in self.shunned.items() if now - v[1] < SHUNNED_MS}
        in_sight = {unit.key for unit in frame.units}
        self.misses = {k: v for k, v in self.misses.items() if k in in_sight}
        self.struck_ms = {k: v for k, v in self.struck_ms.items() if k in in_sight}
        self._see_healed(frame)
        self.unsure = {k: v for k, v in self.unsure.items() if k in in_sight}
        strangers = any(unit.kind is UnitKind.PLAYER and not unit.party_member for unit in frame.units)
        sought = () if strangers else [unit.key for unit in frame.units if unit.class_id in self.quest.sought]
        self.alone_ms = {key: self.alone_ms.get(key, now) for key in sought}
        for unit in frame.units:
            if unit.kind is UnitKind.MONSTER and unit.class_id is not None and unit.max_hp:
                self.most_hp[unit.class_id] = unit.max_hp
        on_ground = {item.key for item in frame.ground_items}
        self.loot_since = {k: v for k, v in self.loot_since.items() if k in on_ground}
        self.left_lying &= on_ground
        self.sights.observe(context)
        if frame.ready is False and self.flew_ms is not None:
            self.flew_ms = now  # not landed yet
        self._see_movement(context)
        self._see_events(context)
        if frame.self.casting:
            self.casting_ms = now
        self._see_tickets(context)
        self.map = frame.self.map or self.map

    def _see_sent(self, tickets: Iterable[Ticket]) -> None:
        asked = self.asked
        if asked is not None and any(asked.is_answered_by(ticket) for ticket in tickets):
            self.asked = None
            for note in asked.notes:
                note(self)

    def _see_healed(self, frame: Frame) -> None:
        """What it was dealt before it got HP back says nothing about when it falls: it lived on, and we stood beside
        it as if it were dead."""
        left = {unit.key: unit.hp for unit in frame.units if unit.hp is not None}
        healed = {key for key, hp in left.items() if hp > self.hp_left.get(key, hp)}
        in_sight = {unit.key for unit in frame.units} - healed
        self.dealt, self.hp_left = {k: v for k, v in self.dealt.items() if k in in_sight}, left
        self._see_healed_again_and_again(frame, healed)

    def _see_healed_again_and_again(self, frame: Frame, healed: set[str]) -> None:
        """Somebody beside it gives back what we take. Seen live: a box of 30 HP that loses one a blow, next to an
        incarnation of Morocc that heals its friends, was struck for two and a half minutes. Bosses are for whoever
        leads the fight against them."""
        seen, self.healed_up = self.healed_up, {}
        for unit in frame.units:
            if unit.hp is None or unit.key not in self.struck_ms or unit.boss or unit.class_id == self.quest.foe:
                continue
            least, times = seen.get(unit.key, (unit.hp, 0))
            if unit.hp < least:
                least, times = unit.hp, 0
            elif unit.key in healed:
                times += 1
            if times < HEALED_TIMES:
                self.healed_up[unit.key] = (least, times)
            else:
                self.suspend(f"unit:{unit.key}", frame.now_ms + GIVE_UP_MS, f"補血 {times} 次，打不下去，先放棄")

    def _see_around(self, context: PlanContext) -> None:
        """With other gear, on another map or as another job a skill may well work."""
        frame = context.frame
        if "bag" in frame.unread or frame.self.map is None:
            return
        worn = tuple(sorted(b.item_id for b in frame.bag if b.equipped))
        around = frame.self.map, frame.self.job_id, worn, frame.has_cart, frame.self.mounts, frame.self.falcon
        if around != self.around:
            for subject in [subject for subject, (_, _, seen) in self.stuck.items() if seen != around]:
                del self.stuck[subject]
                self.suspended.pop(subject, None)
        self.around = around

    def _see_life(self, context: PlanContext) -> None:
        frame = context.frame
        alive = frame.self.alive
        fell = alive is False or (alive is None and any(events.our_death(e) for e in frame.events))
        if fell and not self.down:
            self.forget("fall")
            self.down = True
            self.deaths.append(frame.now_ms)
            self.falls.append(frame.now_ms)
            self.died_on = frame.self.map or self.map
        if self.down and any(
            t.kind is ActionKind.RESPAWN and t.state in SPENT for t in (*context.open_tickets, *frame.tickets)
        ):
            self.respawning = True
        if self.down and alive is True:
            self.down = False
            if self.respawning:
                self.refit_since_ms = frame.now_ms
                self.mend = Mend()
                # What was done or given up on this trip belongs to the place where we fell. Seen live: a ranger with
                # 490,000 Zeny fell on a trip that had found no way home, got up beside the storage with one HP and
                # waited there for minutes, for the storage and the shops were "done".
                self.town.trip = None

    def _see_movement(self, context: PlanContext) -> None:
        cell, now = context.frame.self.cell, context.frame.now_ms
        if cell is not None and cell != self.cell:
            if self.cell is not None:
                self.patrol.failures = self.patrol.shrink = self.patrol.turned = 0
            self.cell, self.moved_ms = cell, now
        for ticket in context.open_tickets:
            if ticket.kind is ActionKind.MOVE_TO and ticket.state in WAITING:
                since = max(self.moved_ms, ticket.created_ms, self.patrol.stalled_ms)
                if now - since >= context.profile.settings.timeouts.move_unstuck_sec * 1000:
                    self.no_progress(now)

    def no_progress(self, now: int) -> None:
        self.patrol.stalled_ms = now
        if self.walks_up and self.approach is not None and now - self.approach.seen_ms <= STILL_GAP_MS:
            # It is this monster that cannot be walked up to, not we who are stuck.
            self.approach.refused += 1
            return
        self.patrol.shrink += 1
        if self.patrol.shrink >= len(STEP_SIZES):
            self.next_waypoint()
            self.patrol.failures += 1

    def approach_to(self, target: str, cell: Cell, now: int) -> Approach:
        was = self.approach
        if was is None or (was.target, was.cell) != (target, cell) or now - was.seen_ms > STILL_GAP_MS:
            was = self.approach = Approach(target, cell, now, now)
        was.seen_ms = now
        return was

    def next_waypoint(self) -> None:
        self.patrol.index += 1
        self.patrol.shrink = 0

    def engaged(self, key: str) -> bool:
        """We have begun on it: our attack is on it, or a blow of ours came to something."""
        return self.attacking == key or key in self.misses or key in self.struck_ms

    def see_prey(self, frame: Frame) -> None:
        """Once the target of this frame is chosen."""
        here = {unit.key: unit.cell for unit in frame.units if unit.kind is UnitKind.MONSTER and unit.alive}
        for key in sorted(self.fought - here.keys()):
            self.gone_ms = frame.now_ms
            self.gone_cell = self.prey[key][0] if key in self.prey else None
        self.fought = frozenset(key for key in here if self.engaged(key))
        for key, cell in here.items():
            if key in self.fought or key == self.target:
                self.prey[key] = cell, frame.now_ms

    def _see_events(self, context: PlanContext) -> None:
        now = context.frame.now_ms
        self.prey = {key: seen for key, seen in self.prey.items() if now - seen[1] <= PREY_MS}
        self.kills = [(cell, at) for cell, at in self.kills if now - at <= KILL_MS]
        for event in context.frame.events:
            if (taken := events.hit_on_us(event)) > 0:
                self.hits.append((event.at_ms, taken))
                self.struck_by[str(event.data.get("source"))] = event.at_ms
            if (hurt := events.damage_done(event)) is not None:
                self.dealt[hurt[0]] = self.dealt.get(hurt[0], 0) + hurt[1]
            self._see_what_fells(event, context.frame)
            self._see_what_hurts(event, context.frame)
            if (did := events.damage_of_skill(event)) is not None:
                casts, damage, at_ms = self.power.get(did[0], (0, 0, -1))
                self.power[did[0]] = casts, damage + did[1], at_ms
            if (blow := events.our_hit(event)) is not None:
                key, landed = blow
                self.misses[key] = 0 if landed else self.misses.get(key, 0) + 1
                self.struck_ms[key] = now
                if key == self.attacking:
                    self.attack_seen_ms = now
            elif event.type == events.DEATH and event.key in self.prey:
                self.kills.append((self.prey.pop(event.key)[0], now))
                self.last_kill_ms = now
            if (used := events.our_skill(event)) is not None:
                # Some combos start with a blow that nobody asked for.
                self.combo = (used, now)
                self.pockets.see_event(event)
        self.hits = [(at, amount) for at, amount in self.hits if now - at <= HIT_MEMORY_MS]
        self.struck_by = {key: at for key, at in self.struck_by.items() if now - at <= HIT_MEMORY_MS}
        self._see_casts_that_did_nothing(context)
        self._see_throws(context)
        limit = context.profile.settings.config.lock_map.give_up_after_misses
        for key, count in list(self.misses.items()):
            if limit and count >= limit:
                self.suspend(f"unit:{key}", now + GIVE_UP_MS, f"連續 {count} 次沒有命中，先放棄")
                del self.misses[key]

    def _see_what_fells(self, event: GameEvent, frame: Frame) -> None:
        """Whether one spell is enough for a kind, as the last of it showed."""
        blow, skill = events.our_hit(event), event.data.get("skill_id")
        if event.type == events.DEATH and event.key in self.struck_with:
            kind, spells = self.struck_with.pop(event.key)
            if len(spells) == 1 and event.data.get("by") == events.SELF:
                self.felled_by[kind] = spells[0]
        elif blow is not None and blow[1] and isinstance(skill, int) and skill != FIRE_WALL:
            unit = next((u for u in frame.units if u.key == blow[0]), None)
            if unit is None or unit.class_id is None:
                return
            kind, spells = self.struck_with.setdefault(unit.key, (unit.class_id, []))
            spells.append(skill)
            if len(spells) > 1:
                self.felled_by.pop(kind, None)

    def _see_what_hurts(self, event: GameEvent, frame: Frame) -> None:
        """A skill of an element that a kind takes nothing from is cast in vain for ever."""
        blow, skill = events.our_hit(event), event.data.get("skill_id")
        if blow is None or not isinstance(skill, int):
            return
        unit = next((u for u in frame.units if u.key == blow[0]), None)
        if unit is None or unit.class_id is None:
            return
        pair = (unit.class_id, skill)
        count, at_ms = self.in_vain_by.get(pair, (0, -1))
        if blow[1] or count is None:
            # It hurts this kind: whatever misses from now on is only bad luck.
            self.in_vain_by[pair] = (None, event.at_ms)
        elif event.at_ms != at_ms:
            self.in_vain_by[pair] = (count + 1, event.at_ms)
            if count + 1 >= VAIN_BLOWS:
                why = f"對{unit.name or '這種怪'}放了 {count + 1} 次都沒有傷害"
                self.suspend(vain_key(skill, unit.class_id), frame.now_ms + VAIN_MS, why)

    def as_good_as_dead(self, unit: Unit) -> bool:
        """The blows seen add up to all the HP it has; it falls once the server says so."""
        most = unit.max_hp or self.most_hp.get(unit.class_id or 0)
        return bool(most) and self.dealt.get(unit.key, 0) >= (most or 0)

    def _see_casts_that_did_nothing(self, context: PlanContext) -> None:
        """A kick that flies across a gap is cast and never gets there: the server sends no blow, not even a miss.

        And where the server has the monster behind a tree and the client does not, no cast is answered at all.
        """
        monsters = {unit.key for unit in context.frame.units if unit.kind is UnitKind.MONSTER}
        for ticket in sorted(context.frame.tickets, key=lambda t: t.created_ms):
            target = ticket.args.get("target")
            unanswered = ticket.state is TicketState.REJECTED and (ticket.reason or "").startswith("Timeout")
            if unanswered and ticket.kind is ActionKind.CAST_UNIT and isinstance(target, str):
                self.unheard = max(self.unheard, (target, ticket.updated_ms), key=lambda it: it[1])
            if (
                ticket.kind is ActionKind.CAST_UNIT
                and ticket.args.get("skill_id") not in THEFTS
                and (unanswered or ticket.state is TicketState.CONFIRMED)
                and ticket.created_ms > self.counted_cast_ms
                and isinstance(target, str)
                and target in monsters
            ):
                self.counted_cast_ms = ticket.created_ms
                nothing = self.struck_ms.get(target, -1) < ticket.created_ms
                before = self.idle_casts[1] if self.idle_casts[0] == target else 0
                self.idle_casts = (target, before + 1 if nothing else 0)
                if nothing:
                    self.misses[target] = self.misses.get(target, 0) + (UNANSWERED if unanswered else 1)

    def is_deaf(self, target: str, now: int) -> bool:
        """The server let our last cast at this monster go without an answer, and no blow of ours has landed since."""
        key, at_ms = self.unheard
        return key == target and now - at_ms < DEAF_MS and self.struck_ms.get(target, -1) < at_ms

    def _see_throws(self, context: PlanContext) -> None:
        """The same for a skill on the ground or around ourselves: whom it was to hurt is whom we fought as we cast it.

        Seen in a simulated fight: 1200 casts at a monster that is immune. Only what hurts at once counts, and only if
        the monster stood in it as it went off.
        """
        frame, now = context.frame, context.frame.now_ms
        monsters = {unit.key: unit for unit in frame.units if unit.kind is UnitKind.MONSTER}
        for ticket in sorted((*context.open_tickets, *frame.tickets), key=lambda t: t.created_ms):
            if ticket.kind not in CASTS or ticket.args.get("skill_id") not in AT_ONCE:
                continue
            if ticket.kind is ActionKind.CAST_UNIT and ticket.args.get("target") != events.SELF:
                continue
            if ticket.created_ms > self.thrown_ms:
                self.thrown_ms = ticket.created_ms
                if self.target is not None:
                    self.throws[ticket.operation_id] = Throw(self.target, ticket.created_ms)
            throw = self.throws.get(ticket.operation_id)
            if throw is None or throw.due_ms is not None or ticket.state in WAITING:
                continue
            unanswered = ticket.state is TicketState.REJECTED and (ticket.reason or "").startswith("Timeout")
            unit = monsters.get(throw.target)
            if unit and (unanswered or ticket.state is TicketState.CONFIRMED) and _stands_in(ticket, frame, unit):
                throw.due_ms, throw.counts = now + SHOWS_MS, UNANSWERED if unanswered else 1
            else:
                del self.throws[ticket.operation_id]
        for operation, throw in list(self.throws.items()):
            if throw.target in monsters and (throw.due_ms is None or now < throw.due_ms):
                continue
            del self.throws[operation]
            if throw.target in monsters and self.struck_ms.get(throw.target, -1) < throw.since_ms:
                self.misses[throw.target] = self.misses.get(throw.target, 0) + throw.counts

    def see_uses(self, tickets: Sequence[Ticket], now: int) -> None:
        """What was used and what was refused. True whether or not anybody was planning when the answer came."""
        self._see_sent(tickets)
        self._see_cast_over(tickets)
        self.town.see_tickets(tickets, now)
        for ticket in sorted(tickets, key=lambda t: (t.created_ms, t.operation_id)):
            subject = self._subject(ticket)
            if ticket.kind is ActionKind.MOVE_TO:
                self.last_used["move"] = max(ticket.created_ms, self.last_used.get("move", 0))
            if subject is None or not subject.startswith((*_LASTING, "fly:")):
                continue
            if self.pockets.see_refusal(ticket):
                self.last_used[subject] = max(ticket.created_ms, self.last_used.get(subject, 0))
            elif ticket.state is TicketState.REJECTED:
                if self.last_used.get(subject) == ticket.created_ms:
                    # It was not used after all.
                    del self.last_used[subject]
                if not _player_busy(ticket):
                    self._leave_alone(subject, ticket, now)
            elif ticket.state in SPENT:
                if ticket.state is TicketState.CONFIRMED:
                    self._see_cast(ticket)
                    self.refusals.pop(subject, None)
                    self.broken.pop(subject, None)
                    self.stuck.pop(subject, None)
                    self._see_boost(ticket)
                if not subject.startswith("ammo:"):
                    self.last_used[subject] = max(ticket.created_ms, self.last_used.get(subject, 0))
                if ticket.kind is ActionKind.EQUIP and ticket.created_ms >= self.last_used.get("worn", 0):
                    self.last_used["worn"] = ticket.created_ms

    def _see_cast(self, ticket: Ticket) -> None:
        """Half of it is forgotten now and then: we grow, and other monsters come."""
        skill_id = ticket.args.get("skill_id")
        if ticket.kind not in CASTS or not isinstance(skill_id, int):
            return
        casts, damage, at_ms = self.power.get(skill_id, (0, 0, -1))
        if ticket.created_ms > at_ms:
            casts, damage = (casts // 2, damage // 2) if casts >= CASTS_KEPT else (casts, damage)
            self.power[skill_id] = casts + 1, damage, ticket.created_ms

    def per_cast(self, skill_id: int) -> int | None:
        """The damage that one cast did of late; None: it was not cast yet."""
        casts, damage, _ = self.power.get(skill_id, (0, 0, -1))
        return damage // max(casts, 1) if casts or damage else None

    def _see_boost(self, ticket: Ticket) -> None:
        """Counted when it is drunk, not when it is asked for: most of what is refused is still in the bag."""
        item_id = ticket.args.get("item_id")
        if ticket.kind is ActionKind.USE_ITEM and isinstance(item_id, int) and item_id in self.boosts_unseen:
            used, since = self.boosts_unseen[item_id]
            if ticket.created_ms >= since:
                self.boosts_unseen[item_id] = used + 1, ticket.created_ms + 1

    def _subject(self, ticket: Ticket) -> str | None:
        if ticket.kind is ActionKind.NAVIGATE and (place := place_of(ticket)) in self.town.rounds:
            # One point of the round that cannot be reached says nothing about other journeys.
            return f"way:{place}"
        return subject_of(ticket)

    def _leave_alone(self, subject: str, ticket: Ticket, now: int) -> None:
        reason = ticket.reason or "沒有說明"
        if reason.startswith("Dead"):
            # Of us, not of the thing. Seen live: the potion of the last moment was left alone for two seconds, so there
            # was "nothing to drink" after getting up, and with forty of them a wanderer went back with 2 HP, to die.
            return
        if reason.endswith(NO_FLIGHTS):
            # True of the map, not of the wing or the skill: the next map may well allow it.
            # Told of once: the ticket is still listed after a walk to another map.
            if ticket.operation_id != self.barred_by:
                self.no_flights_on, self.barred_by = self.map, ticket.operation_id
            return
        if reason.startswith("Interrupted") and self.fist is not None:
            bolt, at = self.fist
            if subject == f"skill:{bolt}" and ticket.created_ms <= at:
                # We broke it off ourselves: that is what Spell Fist does with it.
                return
        if reason.startswith("Interrupted"):
            times, began = self.broken.get(subject, (0, -1))
            if ticket.created_ms > began:
                times += 1
                self.broken[subject] = times, ticket.created_ms
            wait = INTERRUPTED_MS
            if times >= BROKEN_CASTS:
                wait = min(MOST_BROKEN_MS, BROKEN_MS * 2 ** min(times - BROKEN_CASTS, 8))
            if (until := ticket.updated_ms + wait) > now:
                self.suspend(subject, until, f"剛被拒絕（{_words(reason)}）")
            return
        if reason.partition(" item ")[0] == WRONG_WEAPON:
            # Told of once: the ticket is still listed after other weapons were put on.
            if self.unfit.get(subject, ("",))[0] != ticket.operation_id:
                self.unfit[subject] = ticket.operation_id, self.hands
            return
        if self._too_soon(subject, ticket):
            # Seen live: the wing on the heels of a potion was refused, and then left alone for half a minute.
            if (until := ticket.updated_ms + ITEM_GAP_MS) > now:
                self.suspend(subject, until, "上一個道具剛用完")
            return
        if ticket.operation_id in self.over_a_cast:
            # Seen live: an arch mage among six asked for a wing as her next spell began, had none for half a minute,
            # and died nine seconds later with 35 of them in the bag.
            if (until := ticket.updated_ms + ITEM_GAP_MS) > now:
                self.suspend(subject, until, "正在詠唱，唱完再用")
            return
        if subject == BACKSTAB and reason == NO_CAUSE and self._no_room_behind(subject, ticket, now):
            return
        kind = "fly:" if subject in {item_key(wing) for wing in WINGS} else subject
        vital = subject.startswith("item:") and ticket.args.get("item_id") not in self.boosts_unseen
        if vital and reason.startswith(_VOIDED):
            # The wing before had only just worked, and nothing was used up. The ticket stays listed for a while, so the
            # rest is counted from its end. Seen live: with 200 wings left we stood beside an Owl Duke for ten seconds.
            # A potion asked for as we flew was lost for two seconds, at 3 % HP; and a wing asked for as a potion left
            # the bag for thirty: 991 HP, 58 wings, dead two seconds later; and a warlock among eleven, with 46 wings.
            if (until := ticket.updated_ms + ITEM_GAP_MS) > now:
                self.suspend(subject, until, f"剛被拒絕（{_words(reason)}）")
            return
        first, most = next(
            (times for name, times in _BACKOFF_MS.items() if kind.startswith(name)), (REFUSED_MS, REFUSED_MS)
        )
        if ticket.args.get("item_id") in self.boosts_unseen:
            # Nobody dies without it, and each time it is asked for the healing has to wait for the answer.
            most = MOST_BOOST_MS
        if reason.startswith(_PASSING_REASONS):
            # Seen live: a wing asked for as the map changed was left alone for half a minute, and we died of it.
            first = min(first, REFUSED_MS)
        count, counted = self.refusals.get(subject, (0, ""))
        if counted != ticket.operation_id and not reason.startswith(_PASSING_REASONS):
            count += 1
            self.refusals[subject] = count, ticket.operation_id
            if subject.startswith("skill:") and self._is_stuck(subject, reason, now):
                return
        self.suspend(subject, now + min(most, first * 2 ** min(max(count - 1, 0), 16)), f"剛被拒絕（{_words(reason)}）")

    def _no_room_behind(self, subject: str, ticket: Ticket, now: int) -> bool:
        """Backstab steps to the far side of the monster, and with a wall there it is refused without a reason. From
        another side it works. Seen live: three refusals, then three minutes of plain blows and 40 potions."""
        count, counted = self.refusals.get(subject, (0, ""))
        if self.behind is None or (count >= NO_ROOM_REFUSALS and counted != ticket.operation_id):
            return False
        if counted != ticket.operation_id:
            self.refusals[subject] = count + 1, ticket.operation_id
            self.no_room[self.behind] = now + NO_ROOM_MS
        return True

    def _is_stuck(self, subject: str, reason: str, now: int) -> bool:
        """The third time in a row for a reason that does not pass by itself. Seen live: Auto Guard without a shield,
        and a skill that works on one map only, asked for again and again for the whole run."""
        times, before, _ = self.stuck.get(subject, (0, "", None))
        times = times + 1 if reason == before else 1
        self.stuck[subject] = times, reason, self.around
        cause = cause_of(reason)
        if times < SAME_REFUSALS or (cause not in LASTING_CAUSES and reason != NO_CAUSE):
            return False
        wait = UNTOLD_MS if reason == NO_CAUSE else STUCK_MS
        why = f"連續 {times} 次被拒絕（{_words(reason)}），換裝備、換地圖或 {wait // 60_000} 分鐘後才會再試"
        self.suspended[subject] = now + wait, why
        return True

    def _too_soon(self, subject: str, ticket: Ticket) -> bool:
        """The server refuses whatever is used within a tenth of a second after another item."""
        if ticket.kind is not ActionKind.USE_ITEM or not (ticket.reason or "").startswith("ServerRefused"):
            return False
        others = [used for key, used in self.last_used.items() if key.startswith("item:") and key != subject]
        return any(0 <= ticket.created_ms - used <= 2 * ITEM_GAP_MS for used in others)

    def _see_cast_over(self, tickets: Sequence[Ticket]) -> None:
        """While we cast, the server takes no item that is used up by its skill, such as a wing (rathena, DelayConsume).
        The ticket stays listed after the cast, so it is remembered."""
        self.over_a_cast &= {ticket.operation_id for ticket in tickets}
        casts = [ticket for ticket in tickets if ticket.kind in CASTS]
        for ticket in tickets:
            if ticket.kind is not ActionKind.USE_ITEM or not (ticket.reason or "").startswith("ServerRefused"):
                continue
            if abs(ticket.updated_ms - self.casting_ms) <= ITEM_GAP_MS or any(
                cast.created_ms <= ticket.updated_ms and (cast.state in WAITING or cast.updated_ms >= ticket.created_ms)
                for cast in casts
            ):
                self.over_a_cast.add(ticket.operation_id)

    def refused_times(self, subject: str) -> int:
        """In a row, so far."""
        return self.refusals.get(subject, (0, ""))[0]

    def _see_tickets(self, context: PlanContext) -> None:
        now = context.frame.now_ms
        seen = {t.operation_id: t for t in (*context.open_tickets, *context.frame.tickets)}
        self.see_uses(tuple(seen.values()), now)
        flown = False
        for ticket in sorted(seen.values(), key=lambda t: (t.created_ms, t.operation_id)):
            if ticket.kind is ActionKind.PICK_UP:
                self.loot_since.setdefault(str(ticket.args.get("key")), ticket.created_ms)
            if _player_busy(ticket):
                self.player_until_ms = max(self.player_until_ms, ticket.updated_ms + PLAYER_BUSY_MS)
            elif ticket.state is TicketState.REJECTED:
                self._refused(ticket, self._subject(ticket), now)
            elif ticket.kind in CASTS and ticket.state is TicketState.CONFIRMED:
                self.combo = (ticket.args.get("skill_id", 0), ticket.updated_ms)
            if ticket.kind is ActionKind.CAST_UNIT and ticket.state is TicketState.CONFIRMED:
                self._see_help(ticket)
            flown = flown or (is_flight(ticket) and ticket.state in (TicketState.CONFIRMED, TicketState.DISPATCHED))
            self._follow_attack(ticket, now)
        if flown:
            self.forget("landing")
            self.flew_ms = now

    def _see_help(self, ticket: Ticket) -> None:
        target = ticket.args.get("target")
        if target in (None, events.SELF):
            return
        what = f"skill:{ticket.args.get('skill_id', 0)}@{target}"
        self.helped[what] = ticket.updated_ms, self.helped.get(what, (0, 0))[1] + 1

    def _refused(self, ticket: Ticket, subject: str | None, now: int) -> None:
        if ticket.kind is ActionKind.MOVE_TO:
            if (ticket.reason or "").startswith(_NOT_THE_WAY):
                return
            up = self.approach if self.walks_up else None
            if ticket.reason == _FAR_ROUND and up is not None and now - up.seen_ms <= STILL_GAP_MS:
                # Behind a wall, and from the next cell too. Seen live in a pyramid: 218 of 503 walks up to a monster
                # were refused so, ten in a row, for the round went on meanwhile and each cell counted as a new try.
                self.suspend(f"unit:{up.target}", now + FAR_ROUND_MS, "要繞太遠的路，先放棄")
                return
            self.no_progress(now)
            if (ticket.reason or "").startswith("NoPath"):
                # Another cell may do. The attempt took no time, so it does not count as a step back either.
                self.suspend(f"cell:{ticket.args.get('x')}:{ticket.args.get('y')}", now + NO_WAY_BACK_MS, "走不到")
                if self.last_used.get("move") == ticket.created_ms:
                    del self.last_used["move"]
                if sum(1 for what in self.suspended if what.startswith("cell:")) % BLOCKED_STEPS:
                    return
            self.suspend("kite", now + REFUSED_MS, "上一步退開被拒絕")
        elif subject is not None and not subject.startswith((*_LASTING, "fly:")):
            self.suspend(subject, now + REFUSED_MS, f"剛被拒絕（{_words(ticket.reason)}）")

    def _follow_attack(self, ticket: Ticket, now: int) -> None:
        """Tickets older than the one the attack came from say nothing about it, however long they stay open."""
        created = ticket.created_ms
        if ticket.kind is ActionKind.ATTACK:
            target = ticket.args.get("target")
            if ticket.state in (TicketState.REJECTED, TicketState.CANCELLED):
                if created >= self.attack_created_ms:
                    self.attacking = None
            elif isinstance(target, str) and created > self.attack_created_ms:
                self._see_attack_in_vain(target, now)
                self.attacking, self.attack_created_ms, self.attack_seen_ms = target, created, now
            elif created == self.attack_created_ms and ticket.state is TicketState.CONFIRMED:
                self.attack_seen_ms = now
        elif ticket.kind not in _HANDS_FREE and created > self.attack_created_ms:
            # Walking, casting, sitting and picking up all end a standing attack.
            if ticket.state is not TicketState.REJECTED:
                self.attacking = None

    def _see_attack_in_vain(self, target: str, now: int) -> None:
        """The same blow asked for again from the same cell. The server is silent about what it does not allow."""
        was = self.in_vain
        if (
            self.cell is None
            or was is None
            or was[:2] != (target, self.cell)
            or self.struck_ms.get(target, -1) >= was[2]
        ):
            self.in_vain = None if self.cell is None else (target, self.cell, now)
        elif now - was[2] >= IN_VAIN_MS:
            self.in_vain = None
            self.suspend(f"unit:{target}", now + GIVE_UP_MS, "伺服器沒有理會攻擊，先放棄")

    def suspend(self, what: str, until: int, why: str) -> None:
        if until > self.suspended.get(what, (0, ""))[0]:
            self.suspended[what] = (until, why)

    def why_suspended(self, what: str) -> str | None:
        entry = self.suspended.get(what)
        if entry is None and (unfit := self.unfit.get(what)) is not None and unfit[1] == self.hands:
            return "手上的武器不能用這個技能，換武器後才會再試"
        return entry[1] if entry else None

    def suspended_until(self, what: str) -> int:
        return self.suspended.get(what, (0, ""))[0]

    def no_flights(self) -> bool:
        return self.map is not None and self.no_flights_on == self.map

    def given_up(self) -> dict[str, str]:
        return {k.removeprefix("unit:"): why for k, (_, why) in self.suspended.items() if k.startswith("unit:")}

    def nobodys(self, now: int) -> set[str]:
        """Hurt before we came, and whoever did it has gone. Seen live: a Sonia of 15 HP of 20, left behind by a wing
        of our own; we stood beside it for eight seconds and flew on."""
        return {key for key, since in self.alone_ms.items() if now - since >= ALONE_MS}

    def attack_goes_on(self, key: str, now: int, in_reach: bool = False) -> bool:
        return self.attacking == key and now - self.attack_seen_ms < quiet_ms(in_reach)

    def worst_hit(self) -> int:
        return max((amount for _, amount in self.hits), default=0)


def vain_key(skill_id: int, class_id: int) -> str:
    """Under which name ``Memory.suspend`` keeps a skill from one kind of monster."""
    return f"skill:{skill_id}@{class_id}"


def quiet_ms(in_reach: bool) -> int:
    return ASK_AGAIN_MS if in_reach else ATTACK_QUIET_MS


def _words(reason: str | None) -> str:
    return explain(reason) or "沒有說明"


def subject_of(ticket: Ticket) -> str | None:
    """What a refusal or a cooldown of this ticket is about."""
    args = ticket.args
    match ticket.kind:
        case ActionKind.USE_ITEM:
            return item_key(args.get("item_id", 0))
        case ActionKind.CAST_UNIT | ActionKind.CAST_GROUND:
            return f"skill:{args.get('skill_id', 0)}"
        case ActionKind.EQUIP_AMMO:
            return f"ammo:{args.get('item_id', 0)}"
        case ActionKind.ATTACK:
            return f"unit:{args.get('target')}"
        case ActionKind.PICK_UP:
            return f"loot:{args.get('key')}"
        case ActionKind.SET_SITTING:
            return "sit"
        case ActionKind.TELEPORT:
            return "fly:skill"
        case ActionKind.EQUIP | ActionKind.UNEQUIP:
            return f"equip:{args.get('item_id', 0)}"
        case ActionKind.PET_FEED:
            return "feed:pet"
        case ActionKind.HOMUNCULUS_FEED:
            return "feed:homunculus"
        case ActionKind.HOMUNCULUS_REST:
            return "rest:homunculus"
        case ActionKind.COMPANION_ATTACK:
            return f"companion:{args.get('which')}"
        case ActionKind.ALLOCATE_STAT:
            return f"grow:{args.get('stat')}"
        case ActionKind.ALLOCATE_SKILL:
            return f"grow:{args.get('skill_id', 0)}"
        case ActionKind.CART_PUT | ActionKind.CART_TAKE:
            return f"cart:{args.get('item_id', 0)}"
        case ActionKind.RESPAWN | ActionKind.NAVIGATE | ActionKind.DISMOUNT:
            return ticket.kind.value
        case ActionKind.PARTY_CREATE | ActionKind.PARTY_SHARE | ActionKind.PARTY_ANSWER | ActionKind.PARTY_LEAVE:
            return ticket.kind.value.replace("_", ":")
        case ActionKind.PARTY_INVITE:
            return f"party:invite:{args.get('name')}"
    return None


def is_flight(ticket: Ticket) -> bool:
    """It takes us to another place of the same map."""
    return ticket.kind is ActionKind.TELEPORT or (
        ticket.kind is ActionKind.USE_ITEM and ticket.args.get("item_id") in WINGS
    )


def near(cell: Cell | None, goal: Cell, cells: int = 1) -> bool:
    return cell is not None and square_distance(cell, goal) <= cells


def _stands_in(ticket: Ticket, frame: Frame, unit: Unit) -> bool:
    """Whether a skill on the ground or around ourselves reaches this unit from where it is now."""
    skill = next((each for each in frame.skills if each.skill_id == ticket.args.get("skill_id")), None)
    if skill is None or unit.cell is None:
        return False
    if ticket.kind is ActionKind.CAST_GROUND:
        x, y = ticket.args.get("x"), ticket.args.get("y")
        return isinstance(x, int) and isinstance(y, int) and near(unit.cell, (x, y), skill.splash_cells)
    # The next blow of a combo has no area: it goes to whom the last one struck.
    return near(frame.self.cell, unit.cell, skill.splash_cells or skill.range_cells or 0)


def _player_busy(ticket: Ticket) -> bool:
    return ticket.state is TicketState.REJECTED and (ticket.reason or "").startswith(PLAYER_BUSY)
