"""What the planner remembers from frame to frame.

It learns only from the contexts it is given, never from its own proposals: whether an intent was sent shows in the
tickets. So observe mode, active mode and a replay remember the same things for the same frames.
"""

from __future__ import annotations

from collections.abc import Sequence
from dataclasses import dataclass, field

from ro_agent.behavior.job_quest.state import Lesson, Offers, QuestMemory
from ro_agent.behavior.sights import Sights
from ro_agent.behavior.town.state import TownMemory, Trip, place_of
from ro_agent.engine import events
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.reasons import cause_of, explain
from ro_agent.engine.ticket_book import ATTACK_QUIET_MS as ASK_AGAIN_MS
from ro_agent.engine.types import ActionKind, Cell, Epochs, Frame, GameEvent, Ticket, TicketState, Unit, UnitKind
from ro_agent.rules.geometry import square_distance
from ro_agent.rules.resources import Reservations, item_key

CASTS = (ActionKind.CAST_UNIT, ActionKind.CAST_GROUND)
#: Sent or on its way; the answer is still expected.
WAITING = frozenset({TicketState.PROPOSED, TicketState.QUEUED, TicketState.APPROACHING, TicketState.SENT})

#: The use happened, or may have.
SPENT = frozenset(TicketState) - {TicketState.REJECTED, TicketState.CANCELLED}

# How long something that was refused is left alone.
REFUSED_MS = 2_000
GIVE_UP_MS = 30_000
# Asked to walk up to a monster for so long without leaving the cell. Asked less often than the gap: not in a row.
STILL_MS, STILL_GAP_MS = 4_000, 3_000
#: Fly wings: the free one of beginners first. Both do what the first level of teleport does.
WINGS = (12323, 601)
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
_PASSING_REASONS = ("TargetLost", "OutOfRange", "NoPath", "Busy", "Sitting", "StaleEpoch")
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
# Out of potions so often within minutes: more time goes into the way than into the hunt (behavior.routes).
TOO_OFTEN_DRY = 2
# What we struck is ours for this long out of sight; and for how long what lies where it fell goes before a new fight.
PREY_MS, KILL_MS = 5_000, 20_000
# After a confirmed skill, how long the next one of a combo still counts.
COMBO_WINDOW_MS = 1_500
# A path is cut into this many steps; shorter after each failure (263 §10).
STEP_SIZES = (14, 7, 3, 1)
# How many misses a cast that the server does not answer counts for: each takes two seconds.
UNANSWERED = 3


@dataclass(slots=True)
class Patrol:
    index: int = 0
    # Place in STEP_SIZES.
    shrink: int = 0
    # Waypoints given up in a row.
    failures: int = 0
    # When the last lack of progress was counted.
    stalled_ms: int = 0
    # Just come here, on foot or through the air: the round goes on with the nearest point.
    landed: bool = True
    # Without a round: where we are going, and where we have been or were going, oldest first.
    roam: Cell | None = None
    roamed: list[Cell] = field(default_factory=list)
    # Where the game would not go: no ground, or the end of the map.
    walls: list[Cell] = field(default_factory=list)


@dataclass(slots=True)
class Approach:
    """Going up to a monster from a cell that we do not get away from."""

    target: str
    cell: Cell
    since_ms: int
    seen_ms: int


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
class Training:
    """behavior.routes."""

    # The step in use, with the level and the deaths when it was begun or the last level gained.
    stage: str | None = None
    level: int = 0
    deaths: int = 0
    # How often since then the potions were gone soon after we came, or one of the party that we lead fell.
    dry: int = 0
    # The step whose settings were asked for, and when.
    wanted: str | None = None
    asked_ms: int | None = None
    # Its settings could not be had: until when the old ones do.
    refused_until_ms: int = 0
    # Steps that are too hard below this level, and how often each has turned out to be.
    too_hard: dict[str, int] = field(default_factory=dict)
    setbacks: dict[str, int] = field(default_factory=dict)
    # The step in use costs more than it brings, and the money would soon be gone.
    loses: bool = False
    # Those of the route that were left because they cost more than they brought.
    costly: set[str] = field(default_factory=set)
    # From when on a map that the player has named is tried again, with money and without a new level.
    again_ms: dict[str, int] = field(default_factory=dict)


@dataclass(slots=True)
class Company:
    """The party of the settings (behavior.company)."""

    # Our part while the party trains together (config.routes.PARTS); None: each for themselves.
    part: str | None = None
    # When the ones we go by were last online and in the party with us.
    seen_ms: int | None = None
    # Nobody came to the meeting, or the leader did not move on: each for themselves until then.
    alone_until_ms: int = 0
    # We have been to town since we take part.
    met: bool = False
    # Of the leader: under way or in the field since the last meeting, and since when.
    away: bool = False
    away_ms: int = 0
    # The trip to town that the next meeting belongs to.
    trip: Trip | None = None
    # Since when we stand at the meeting place; or who follows: since when the leader has been in town.
    waiting_ms: int | None = None
    # The lowest level in the party when the map was last chosen; None: to be chosen at the next meeting.
    level: int | None = None
    # Where each of the others stands, and since when.
    stood: dict[str, tuple[Cell | None, int]] = field(default_factory=dict)
    # Set out with us and not seen in the field yet; seen in the field with us; did not come to the last meeting.
    expected: set[str] = field(default_factory=set)
    beside: set[str] = field(default_factory=set)
    missed: set[str] = field(default_factory=set)
    # Since when we wait for one of them in the field, and until when we do not any more.
    slow: dict[str, int] = field(default_factory=dict)
    excused: dict[str, int] = field(default_factory=dict)
    # Lying dead near us.
    down: set[str] = field(default_factory=set)
    # Of the leader: whom we go to meet, and since when. Of the others: since when we wait to be met, whether we have
    # been beside the leader since we came to this map.
    fetched: dict[str, int] = field(default_factory=dict)
    landed_ms: int | None = None
    joined: bool = False
    # The fight that brings nothing: our experience, since when it has not changed, and when we were last bitten.
    struggle: tuple[int, int, int] | None = None
    # The ground behind a gate that everybody has to talk their own way through, and since when we are at it.
    story: tuple[str, int] | None = None
    # Whom the raiser stays with, and since when.
    fallen: dict[str, int] = field(default_factory=dict)
    # Since when the leader is on a map where the party has no business: changing the job, most likely.
    strayed_ms: int | None = None
    # The levels were too far apart to share; the level of the leader when we left them for that reason.
    apart: bool = False
    left_at: int | None = None
    left_ms: int | None = None


@dataclass(slots=True)
class Memory:
    epochs: Epochs | None = None
    reservations: Reservations = field(default_factory=Reservations)
    # "item:<id>" or "skill:<id>" to when it was last asked for.
    last_used: dict[str, int] = field(default_factory=dict)
    # The value and the points left as they were when the last point was asked for (behavior.growth).
    grown: dict[str, tuple[int, int]] = field(default_factory=dict)
    # Potions of speed drunk since the effect was last seen (behavior.boosts).
    boosts_unseen: dict[int, int] = field(default_factory=dict)
    # What was refused, to until when and why: also "unit:<key>", "loot:<key>", "sit", "kite",
    # "cell:<x>:<y>", "ammo:<id>".
    suspended: dict[str, tuple[int, str]] = field(default_factory=dict)
    # How often in a row it was refused, and the last operation counted.
    refusals: dict[str, tuple[int, str]] = field(default_factory=dict)
    # Skills the server does not cast with what was in our hands: the last operation counted, and those hands.
    unfit: dict[str, tuple[str, Hands]] = field(default_factory=dict)
    hands: Hands = ()
    # Skills refused again and again for the same reason: how often, and the map and the gear it was with.
    stuck: dict[str, tuple[int, str, object]] = field(default_factory=dict)
    around: object = None
    approach: Approach | None = None
    broken: dict[str, tuple[int, int]] = field(default_factory=dict)  # casts broken off in a row, when the last began
    sights: Sights = field(default_factory=Sights)
    training: Training = field(default_factory=Training)
    company: Company = field(default_factory=Company)
    quest: QuestMemory = field(default_factory=QuestMemory)
    offers: Offers = field(default_factory=Offers)
    lesson: Lesson = field(default_factory=Lesson)
    # Job quests that did not work out: how often in a row, and until when they are left alone (job_quest.put_off).
    put_off: dict[str, tuple[int, int]] = field(default_factory=dict)

    # The map of the last frame.
    map: str | None = None
    # The map last seen to let nobody teleport.
    no_flights_on: str | None = None
    barred_by: str = ""
    # Dead, as far as the last frame told.
    down: bool = False
    deaths: list[int] = field(default_factory=list)
    # The same for who waits to be raised, counted anew when the player goes on after a pause for dying.
    falls: list[int] = field(default_factory=list)
    died_on: str | None = None
    respawning: bool = False
    # Since when we stand at the save point after a death, with everything to be made ready again. Set here; cleared by
    # whoever brings us back to the hunting ground.
    refit_since_ms: int | None = None
    # Up again at the save point and not looked after yet; what to tell about it on the way back.
    mend: Mend | None = None
    mend_note: str = ""
    # When we last flew away.
    flew_ms: int | None = None
    # At the rally point: since when, when last, and how many times it came to that.
    regroup_ms: int | None = None
    regroup_seen_ms: int = 0
    regroups: int = 0
    following: bool = False
    # A skill cast on a friend, "skill:<id>@<unit key>", to when and how many times in a row.
    helped: dict[str, tuple[int, int]] = field(default_factory=dict)

    # The bolt last put into our hands with Spell Fist, and when (behavior.spell_fist).
    fist: tuple[int, int] | None = None
    target: str | None = None
    challenger: str | None = None
    challenger_seen: int = 0
    # The unit our standing attack is on, and the last sign that it goes on.
    attacking: str | None = None
    attack_seen_ms: int = 0
    attack_created_ms: int = -1
    # The unit, our cell and since when we ask to strike it from there and nothing at all comes of it.
    in_vain: tuple[str, Cell, int] | None = None
    misses: dict[str, int] = field(default_factory=dict)
    # When a blow of ours last came to anything at all at a unit, a miss too; and the last cast that was counted.
    struck_ms: dict[str, int] = field(default_factory=dict)
    # Casts in a row at one monster that no blow came of, not even a miss.
    idle_casts: tuple[str, int] = ("", 0)
    counted_cast_ms: int = -1
    # Where the last Backstab was to take us, and the cells it was refused for: walls, as far as anybody can tell.
    behind: Cell | None = None
    no_room: dict[Cell, int] = field(default_factory=dict)
    last_kill_ms: int | None = None
    # Where what we struck was last seen, and when; where it fell. Kept when it is out of sight: the news of a death
    # and the end of the unit come together.
    prey: dict[str, tuple[Cell, int]] = field(default_factory=dict)
    # Damage seen at each monster, and the most HP one of a kind was seen to have: dealt that, it is dead, though the
    # news comes a second later.
    dealt: dict[str, int] = field(default_factory=dict)
    most_hp: dict[int, int] = field(default_factory=dict)
    # On the way through a place: since when we fight the one that came at us, and the kinds that we did nothing to
    # (job_quest.beset), with our Base level then.
    beset_by: tuple[str, int] = ("", 0)
    too_hard: dict[int, int] = field(default_factory=dict)
    # Kinds that have lost a good part of their HP to us.
    can_hurt: set[int] = field(default_factory=set)
    # Since when nobody can tell whether another player fights a monster that we would take.
    unsure: dict[str, int] = field(default_factory=dict)
    kills: list[tuple[Cell, int]] = field(default_factory=list)
    # What we were fighting in the last frame; when one of them was last gone from sight.
    fought: frozenset[str] = frozenset()
    gone_ms: int | None = None
    gone_cell: Cell | None = None
    # The last confirmed skill and when.
    combo: tuple[int, int] | None = None
    # Damage taken lately: when, how much.
    hits: list[tuple[int, int]] = field(default_factory=list)
    resting: frozenset[str] = frozenset()
    loot_since: dict[str, int] = field(default_factory=dict)
    # What lies there and had no room in the bag, counted once each (behavior.loot).
    left_lying: set[str] = field(default_factory=set)
    patrol: Patrol = field(default_factory=Patrol)
    cell: Cell | None = None
    moved_ms: int = 0
    # Where the last step back from a monster leads.
    retreat: tuple[object, object] | None = None
    # The kinds that one spell fells, and which; and what each monster was struck with (walls of fire left out).
    felled_by: dict[int, int] = field(default_factory=dict)
    struck_with: dict[str, tuple[int, list[int]]] = field(default_factory=dict)
    # Whom we stepped back from last, and when; and the kinds that were beside us again at once.
    stepped_from: dict[str, int] = field(default_factory=dict)
    keeps_up: set[int] = field(default_factory=set)
    # When a goal was first seen to be reached in the middle of a fight.
    goal_ms: int | None = None
    # Since when the points of the last level are being spent (behavior.growth).
    last_points_ms: int | None = None
    # Since when there has been nothing to fight.
    searching_ms: int | None = None
    # The player is typing or steering: until when nothing is asked of the game.
    player_until_ms: int = 0
    setback: Setback | None = None
    town: TownMemory = field(default_factory=TownMemory)

    def forget_plans(self, landed: bool = False) -> None:
        """Drop what was being done. What was spent and when stays: that is still true.

        ``landed``: elsewhere on the same map. How long this map has had nothing to fight still counts.
        """
        self.target = self.challenger = self.attacking = self.last_kill_ms = self.combo = self.goal_ms = None
        self.challenger_seen = 0
        self.misses, self.struck_ms, self.hits, self.loot_since = {}, {}, [], {}
        self.left_lying = set()
        self.prey, self.kills, self.dealt, self.unsure = {}, [], {}, {}
        self.fought, self.gone_ms, self.gone_cell = frozenset(), None, None
        self.struck_with = {}
        self.resting = frozenset()
        self.patrol = Patrol(index=self.patrol.index)
        self.cell = self.retreat = None
        if not landed:
            self.searching_ms = None
        self.following = False
        self.regroup_ms, self.regroups = None, 0
        self.sights = Sights()
        wings = {item_key(wing) for wing in WINGS}
        self.suspended = {k: v for k, v in self.suspended.items() if k.startswith(_LASTING) and k not in wings}
        if landed:
            # There may be a way from here to where there was none.
            self.suspended = {k: v for k, v in self.suspended.items() if not k.startswith("way:")}

    def observe(self, context: PlanContext) -> None:
        frame = context.frame
        now, seen = frame.now_ms, frame.epochs
        if self.epochs is not None and (seen.generation, seen.session, seen.map) != (
            self.epochs.generation,
            self.epochs.session,
            self.epochs.map,
        ):
            # Unit keys and cells of another map or login mean nothing here, even when they look the same.
            same_map = seen.session == self.epochs.session and frame.self.map in (None, self.map)
            self.forget_plans(landed=same_map)
        self.epochs = seen
        self.hands = tuple(sorted((b.index, b.item_id) for b in frame.bag if (b.equip_slots or 0) & HAND_SLOTS))
        self._see_around(context)
        self._see_life(context)
        self.town.observe(context)
        self.reservations.observe(frame, context.open_tickets)
        self.suspended = {k: v for k, v in self.suspended.items() if v[0] > now}
        in_sight = {unit.key for unit in frame.units}
        self.misses = {k: v for k, v in self.misses.items() if k in in_sight}
        self.struck_ms = {k: v for k, v in self.struck_ms.items() if k in in_sight}
        self.dealt = {k: v for k, v in self.dealt.items() if k in in_sight}
        self.unsure = {k: v for k, v in self.unsure.items() if k in in_sight}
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
        self._see_tickets(context)
        self.map = frame.self.map or self.map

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
            self.forget_plans()
            self.down, self.respawning, self.refit_since_ms = True, False, None
            self.mend, self.mend_note = None, ""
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
                self.patrol.failures = self.patrol.shrink = 0
            self.cell, self.moved_ms = cell, now
        for ticket in context.open_tickets:
            if ticket.kind is ActionKind.MOVE_TO and ticket.state in WAITING:
                since = max(self.moved_ms, ticket.created_ms, self.patrol.stalled_ms)
                if now - since >= context.profile.settings.timeouts.move_unstuck_sec * 1000:
                    self.no_progress(now)

    def no_progress(self, now: int) -> None:
        self.patrol.stalled_ms = now
        self.patrol.shrink += 1
        if self.patrol.shrink >= len(STEP_SIZES):
            self.next_waypoint()
            self.patrol.failures += 1

    def stands_still(self, target: str, cell: Cell, now: int) -> bool:
        """Whether going up to this monster has not moved us for a while, though no step was refused.

        The host may have us one cell away from where the server does. The server then has nothing to walk, and the
        step ends as if somebody stood in the way.
        """
        was = self.approach
        if was is None or (was.target, was.cell) != (target, cell) or now - was.seen_ms > STILL_GAP_MS:
            was = self.approach = Approach(target, cell, now, now)
        was.seen_ms = now
        return now - was.since_ms >= STILL_MS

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
            if (hurt := events.damage_done(event)) is not None:
                self.dealt[hurt[0]] = self.dealt.get(hurt[0], 0) + hurt[1]
            self._see_what_fells(event, context.frame)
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
        self.hits = [(at, amount) for at, amount in self.hits if now - at <= HIT_MEMORY_MS]
        self._see_casts_that_did_nothing(context)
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
            if (
                ticket.kind is ActionKind.CAST_UNIT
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

    def see_uses(self, tickets: Sequence[Ticket], now: int) -> None:
        """What was used and what was refused. True whether or not anybody was planning when the answer came."""
        self.town.see_tickets(tickets, now)
        for ticket in sorted(tickets, key=lambda t: (t.created_ms, t.operation_id)):
            subject = self._subject(ticket)
            if ticket.kind is ActionKind.MOVE_TO:
                self.last_used["move"] = max(ticket.created_ms, self.last_used.get("move", 0))
            if subject is None or not subject.startswith((*_LASTING, "fly:")):
                continue
            if ticket.state is TicketState.REJECTED:
                if self.last_used.get(subject) == ticket.created_ms:
                    # It was not used after all.
                    del self.last_used[subject]
                if not _player_busy(ticket):
                    self._leave_alone(subject, ticket, now)
            elif ticket.state in SPENT:
                if ticket.state is TicketState.CONFIRMED:
                    self.refusals.pop(subject, None)
                    self.broken.pop(subject, None)
                    self.stuck.pop(subject, None)
                if not subject.startswith("ammo:"):
                    self.last_used[subject] = max(ticket.created_ms, self.last_used.get(subject, 0))
                if ticket.kind is ActionKind.EQUIP and ticket.created_ms >= self.last_used.get("worn", 0):
                    self.last_used["worn"] = ticket.created_ms

    def _subject(self, ticket: Ticket) -> str | None:
        if ticket.kind is ActionKind.NAVIGATE and (place := place_of(ticket)) in self.town.rounds:
            # One point of the round that cannot be reached says nothing about other journeys.
            return f"way:{place}"
        return subject_of(ticket)

    def _leave_alone(self, subject: str, ticket: Ticket, now: int) -> None:
        reason = ticket.reason or "沒有說明"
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
        if subject == BACKSTAB and reason == NO_CAUSE and self._no_room_behind(subject, ticket, now):
            return
        kind = "fly:" if subject in {item_key(wing) for wing in WINGS} else subject
        first, most = next(
            (times for name, times in _BACKOFF_MS.items() if kind.startswith(name)), (REFUSED_MS, REFUSED_MS)
        )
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
            self.forget_plans(landed=True)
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

    def no_flights(self) -> bool:
        return self.map is not None and self.no_flights_on == self.map

    def given_up(self) -> dict[str, str]:
        return {k.removeprefix("unit:"): why for k, (_, why) in self.suspended.items() if k.startswith("unit:")}

    def attack_goes_on(self, key: str, now: int, in_reach: bool = False) -> bool:
        return self.attacking == key and now - self.attack_seen_ms < quiet_ms(in_reach)

    def worst_hit(self) -> int:
        return max((amount for _, amount in self.hits), default=0)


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


def _player_busy(ticket: Ticket) -> bool:
    return ticket.state is TicketState.REJECTED and (ticket.reason or "").startswith(PLAYER_BUSY)
