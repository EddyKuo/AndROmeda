"""What is remembered about a job quest. Losing it is no harm: it is about the last minutes only."""

from __future__ import annotations

from dataclasses import dataclass, field

from ro_agent.behavior.town.places import Place
from ro_agent.behavior.town.state import Trip
from ro_agent.config.job_quests import QuestStep
from ro_agent.engine.types import Cell


@dataclass(slots=True)
class QuestTalk:
    # None: the NPC spoke to us.
    npc: str | None
    since_ms: int
    # The last sign of life: an answer, or a page that changed.
    last_ms: int
    # The step whose answers hold.
    about: QuestStep
    label: str
    step: int | None = None
    # The page that has been answered.
    answered: int | None = None
    turns: int = 0
    # The tickets those turns are.
    counted: set[str] = field(default_factory=set)
    opened: bool = False
    # Somebody else on the way, who called out as we came by.
    stranger: bool = False
    text: str = ""
    # The order that the NPC's words have shown.
    told: int = 0
    # All of its pages, in both languages.
    heard: str = ""
    # What was chosen, and how often.
    picked: dict[str, int] = field(default_factory=dict)


@dataclass(slots=True)
class Arena:
    inside: bool = False
    entered_ms: int = 0
    # Left again without having passed, times in a row.
    fails: int = 0
    # Keys of those to be killed: where last seen, and which of them are dead.
    named: dict[str, Cell] = field(default_factory=dict)
    killed: set[str] = field(default_factory=set)
    # Places in ``seen_at`` where there is none any more, and since when we look at one.
    visited: set[int] = field(default_factory=set)
    look: tuple[int, int] | None = None
    attack_ms: int = 0
    # Which of the places in ``then`` is next, since when we stand on it, and whether to step off it once.
    then: int = 0
    on_it_ms: int | None = None
    step_off: bool = False
    # When we last asked to be let into the room.
    asked_ms: int | None = None
    # Since when we get our breath back before it, and whether that is done.
    rest_ms: int | None = None
    rested: bool = False


@dataclass(slots=True)
class Course:
    # The room we are in, since when, and which leg of its way is next.
    room: int = -1
    entered_ms: int = 0
    leg: int = 0
    # Where we were in the last frame, and where the walk that is going on ends.
    last: Cell | None = None
    to: Cell | None = None
    # Since when we stand at the end of the leg.
    there_ms: int | None = None
    # The monster we are at, and how often the door at the end did not open.
    target: str | None = None
    doors: int = 0
    # How often all the legs have been walked, where that is done again and again.
    rounds: int = 0
    # Keys of those that may hide and have not been seen to die.
    hiders: set[str] = field(default_factory=set)
    # Of plants that never move, by number: those that have fallen (ranger).
    cleared: set[int] = field(default_factory=set)
    # Sitting down between two fights for the SP of the next one.
    breathing: bool = False
    # In a corner that they have to come to: since when none of them is near.
    apart_ms: int | None = None
    # Since when we stand in it.
    rest_ms: int | None = None
    # When the way to us was last shut with ice.
    wall_ms: int | None = None
    # And when all of it was put up.
    ice_ms: int | None = None
    nova_ms: int | None = None
    # When the last thing was used that keeps blows off.
    shield_ms: int | None = None
    # No way to the corner.
    shut_out: bool = False
    # And with fire, by the cell in the middle.
    fires: dict[Cell, int] = field(default_factory=dict)
    # When each wall of the outer ring was last cast.
    rings: dict[int, int] = field(default_factory=dict)
    # Things that cast a skill (gems.py): when each kind was last used; of the last one when that was, whether its
    # spell has begun, and how many in a row have done nothing. And whom we have met here, which tells the waves apart.
    gems: dict[int, int] = field(default_factory=dict)
    gem_ms: int | None = None
    gem_begun: bool = False
    gem_tries: int = 0
    met: set[str] = field(default_factory=set)


@dataclass(slots=True)
class Harvest:
    # When the machine was last set going, and since when we stand at the way out.
    started_ms: int | None = None
    there_ms: int | None = None


@dataclass(slots=True)
class Seek:
    # Which of the places is next, and since when we look round there.
    at: int = 0
    there_ms: int | None = None
    # Keys of those with the right name.
    named: set[str] = field(default_factory=set)


@dataclass(slots=True)
class QuestMemory:
    # The job, and the step being done.
    job: str = ""
    job_name: str = ""
    index: int | None = None
    # For people.
    label: str = ""
    # When we last had the lead, so that a change of map is ours.
    led_ms: int | None = None
    map: str | None = None
    talk: QuestTalk | None = None
    # Which of the steps comes next that the quest log does not tell apart. 0: not known, so somebody has to be asked.
    order: int = 0
    # How often somebody's words have sent us back to a step that seemed to be done.
    sent_back: int = 0
    # Talks that changed nothing, when the last one ended, and what was said.
    tries: int = 0
    told_ms: int | None = None
    # A trip has been made to have room for what this step gives.
    emptied: bool = False
    # What was said of the potions when we last went home for more, and our last death before that trip.
    restocked: str | None = None
    restocked_fall: int | None = None
    # The quest whose monsters we are after, when there is a clock on it.
    hurry: int | None = None
    # The monster we are after, when it has so much HP that this is a fight of its own (Material.foe).
    foe: int | None = None
    # The money for the potions of such a hunt has run out, and is earned elsewhere first.
    broke: bool = False
    # The kinds of which a few are still to be beaten on a whole map.
    sought: frozenset[int] = frozenset()
    # The one of these that we have been to. Its damage stays, so for another visit less will do.
    begun: int | None = None
    # The share of its HP that it had left, and when we saw that.
    foe_left: tuple[float, int] | None = None
    # So many fly wings are bought for the way back to whoever sent us after it (gather.arm).
    wings_back: int = 0
    # Since when others stand around it.
    crowded_ms: int | None = None
    # So much Zeny is being earned elsewhere before this step can go on.
    earning: int = 0
    # We have been home for the potions of the trial that comes next, and so often for its gear.
    stocked: bool = False
    geared: int = 0
    said: str = ""
    # All that was said in the last talk; and whom we went to for it, and after how many that changed nothing.
    heard: str = ""
    asked: tuple[tuple[str, int, int], int] | None = None
    # Where we are going on foot from near by, and when we last looked.
    on_foot: tuple[Place, int] | None = None
    # The bag has been seen to before the start; the step whose materials were looked for in the storage.
    tidied: bool = False
    fetched: str = ""
    # The item and the map that we have set out for. Not the settings: the training route changes their name.
    ground: tuple[int, str] | None = None
    # Item id to how often its shop was left without it.
    unsold: dict[int, int] = field(default_factory=dict)
    # The storage was seen to for what only the player can give us.
    looked: bool = False
    # While everything goes into the storage (bare.strip): what the storage errand notes.
    stripping: Trip | None = None
    # The step for whose way potions were taken out of the storage without a death before (bare.provide).
    provided: int | None = None
    # Flew off with potions still to empty before a talk: they are drunk where nobody follows (bare.provide).
    shed: bool = False
    # When something was put on that a talk asks for.
    dressed_ms: int | None = None
    # We have asked to be carried out of the place of the change, and so many of these talks have led nowhere.
    leaving: bool = False
    not_left: int = 0
    # When the weapon given at the end was put on.
    worn_ms: int | None = None
    # The step for whose way a wing was looked for in the shops.
    outfitted: int | None = None
    # So many of them the rest of the quest takes.
    wings: int = 0
    # The step on whose long way we turned back to fly home, and the map that was on.
    turned: int | None = None
    turning: str | None = None
    # The step for whose price a better ground was looked for.
    earner: int | None = None
    # When we were last a few steps from whom we go to through a place full of monsters.
    beside_ms: int | None = None
    # Fly wings used up to come nearer to the one of this step.
    flights: int = 0
    # Since when the others hunt for the money for that wing, and the step for which that took too long.
    saving_ms: int | None = None
    saved_enough: int | None = None
    # The quests in the log, and those that were there before them. Both empty after a start of the program.
    log: frozenset[int] = frozenset()
    came_from: frozenset[int] = frozenset()
    # Ways (``When.guess``) on which nobody knew us.
    wrong: set[int] = field(default_factory=set)
    # Settings asked for, and when.
    wanted: str | None = None
    asked_ms: int = 0
    # Item id to the place in use for it. How many we had, and the time gone since without another one.
    place: dict[int, int] = field(default_factory=dict)
    hunting: tuple[int, int] = (0, 0)
    fruitless_ms: int = 0
    seen_ms: int | None = None
    # Step number to how often its trial was begun.
    trials: dict[int, int] = field(default_factory=dict)
    arena: Arena = field(default_factory=Arena)
    course: Course = field(default_factory=Course)
    harvest: Harvest = field(default_factory=Harvest)
    seek: Seek = field(default_factory=Seek)

    def reset(self) -> None:
        """What was going on is looked at again."""
        self.talk = self.told_ms = self.seen_ms = None
        self.tries = 0


@dataclass(slots=True)
class Pace:
    """What a ground gives, by the table of the monsters."""

    ms: int = 0
    exp: float = 0.0
    # Zeny for the potions drunk there.
    drunk: int = 0

    @property
    def rate(self) -> float:
        """A minute."""
        return self.exp * 60_000 / self.ms if self.ms else 0.0

    @property
    def costs(self) -> float:
        """Zeny a minute."""
        return self.drunk * 60_000 / self.ms if self.ms else 0.0


@dataclass(slots=True)
class Lesson:
    """The quest for a skill (behavior/job_quest/lessons.py)."""

    # The one that we are at, when this was last looked at, and what came of it.
    name: str = ""
    seen_ms: int = -1
    found: str = ""
    # So long at it, and how often we had died before.
    ms: int = 0
    deaths: int = 0
    # Left alone until then.
    closed_ms: int = 0


@dataclass(slots=True)
class Offers:
    """The quests done for their experience (behavior/job_quest/offers.py)."""

    # The one that we do. When this was last looked at, and what came of it.
    name: str = ""
    seen_ms: int = -1
    found: str = ""
    # Our own ground (the step of the route, or the plan) and what it gives; the same of the quest.
    ground: str = ""
    # The monsters hunted there.
    prey: tuple[int, ...] = ()
    own: Pace = field(default_factory=Pace)
    task: Pace = field(default_factory=Pace)
    # What the potions in the bag cost when we last looked.
    potions: int = 0
    # It is in our log: ``task`` counts from then on.
    taken: bool = False
    # So many of each monster had been killed, and so often had we died, when we last looked; how often each quest was
    # too hard.
    killed: dict[str, int] = field(default_factory=dict)
    deaths: int = 0
    died: dict[str, int] = field(default_factory=dict)
    # Level and experience as last seen. What the bar has shown for the hunts, and what the table says of them.
    had: tuple[int, int] | None = None
    shown: float = 0.0
    table: float = 0.0
    # Before a reward: level and experience; what is due, and when it was handed in. By how much more the server gives
    # for quests than for monsters.
    before: tuple[int, int] | None = None
    due: int = 1
    handed_ms: int | None = None
    bonus: float = 1.0
    # Those left alone: until when, and below which level.
    closed: dict[str, int] = field(default_factory=dict)
    too_hard: dict[str, int] = field(default_factory=dict)
