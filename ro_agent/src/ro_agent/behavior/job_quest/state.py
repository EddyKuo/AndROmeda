"""What is remembered about a job quest. Losing it is no harm: it is about the last minutes only. What has been paid for
and shows nowhere is kept elsewhere (``Memory.paid``)."""

from __future__ import annotations

from dataclasses import dataclass, field

from ro_agent.behavior.rests import Rests
from ro_agent.behavior.town.places import Place
from ro_agent.behavior.town.state import Trip
from ro_agent.behavior.until import until
from ro_agent.config.job_quests import QuestStep
from ro_agent.engine.types import Cell

# A new map this soon after we had the lead is where the quest has taken us.
OURS_MS = 6_000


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
    # Since when its window is closed, and whether he was spoken to since: he goes on by himself (``resumes_ms``).
    closed_ms: int | None = None
    called: bool = False
    # We have begun it; else a window opened by itself.
    ours: bool = False
    # Somebody else on the way, who called out as we came by.
    stranger: bool = False
    text: str = ""
    # The order that the NPC's words have shown.
    told: int = 0
    # All of its pages, in both languages.
    heard: str = ""
    # What was chosen, and how often.
    picked: dict[str, int] = field(default_factory=dict)
    # How many numbers and words have been typed.
    typed: int = 0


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
    # Since when we have not moved on that walk.
    halted_ms: int = 0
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
    # When the last thing was used that keeps blows off, and the last Safety Wall was begun.
    shield_ms: int | None = None
    shelter_ms: int | None = None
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
    # Since when we want to speak to the machine, when it was last set going, and since when we stand at the way out.
    asked_ms: int | None = None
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
class Tour:
    """Of a whole instance (tour.py)."""

    # Which act is next; -1: it is not known yet. And how often we have come to the end of the list.
    at: int = -1
    rounds: int = 0
    # Since when we are at this act.
    since_ms: int = 0
    # Of this act: talks that are over, and when the last one was; which of its people or points is next.
    talks: int = 0
    told_ms: int | None = None
    leg: int = 0
    # There is nothing left to do for it.
    passed: bool = False
    # Of a round: whether somebody was fought on it, since when all of it is walked, what had been killed before it.
    fought: bool = False
    empty_ms: int | None = None
    killed: int | None = None
    # It is walked once more, because somebody fell on it: whoever was led away or driven off still stands somewhere.
    again: bool = False
    # It is walked and not over: the corners beside it are looked into (``strays``). Seen live: the last
    # of 162 guards stood 40 cells off the way, and the door stayed shut.
    strayed: bool = False
    # Of a door: since when we stand on it, and how often it did not work.
    there_ms: int | None = None
    steps: int = 0
    # Where no way led on, and since when.
    held: tuple[Cell, int] | None = None
    # Until then no other way is tried: the server says no each time.
    still_ms: int = 0
    # Whom we fight, with how much HP, since when that has not changed; and whom we have left for it.
    beaten: tuple[str, int | None] | None = None
    beaten_ms: int = 0
    given_up: set[str] = field(default_factory=set)
    course: Course = field(default_factory=Course)


@dataclass(slots=True)
class QuestMemory:
    # The job, and the step being done.
    job: str = field(default="", metadata=until("quest"))
    job_name: str = field(default="", metadata=until("quest"))
    index: int | None = field(default=None, metadata=until("quest"))
    # The step we are at, and how often we had died when it was begun.
    fell: tuple[int | None, int] | None = field(default=None, metadata=until("quest"))
    # For people.
    label: str = field(default="", metadata=until("quest"))
    # When we last had the lead, so that a change of map is ours.
    led_ms: int | None = field(default=None, metadata=until("quest"))
    map: str | None = field(default=None, metadata=until("quest"))
    talk: QuestTalk | None = field(default=None, metadata=until("pause"))
    # Which of the steps comes next that the quest log does not tell apart. 0: not known, so somebody has to be asked.
    order: int = field(default=0, metadata=until("quest"))
    # How often somebody's words have sent us back to a step that seemed to be done.
    sent_back: int = field(default=0, metadata=until("quest"))
    # Talks that changed nothing, when the last one ended, and what was said.
    tries: int = field(default=0, metadata=until("pause", "step"))
    told_ms: int | None = field(default=None, metadata=until("pause", "step"))
    # How often we have waited at this door for the last instance of our party to end, and since when (own_party).
    waits: int = field(default=0, metadata=until("step"))
    stale_ms: int | None = field(default=None, metadata=until("step"))
    # A trip has been made to have room for what this step gives.
    emptied: bool = field(default=False, metadata=until("step"))
    # What was said of the potions when we last went home for more, and our last death before that trip.
    restocked: str | None = field(default=None, metadata=until("quest"))
    restocked_fall: int | None = field(default=None, metadata=until("quest"))
    # The quest whose monsters we are after, when there is a clock on it.
    hurry: int | None = field(default=None, metadata=until("quest"))
    # The monster we are after, when it has so much HP that this is a fight of its own (Material.foe).
    foe: int | None = field(default=None, metadata=until("step"))
    # The money for the potions of such a hunt has run out, and is earned elsewhere first.
    broke: bool = field(default=False, metadata=until("quest"))
    # The kinds of which a few are still to be beaten on a whole map.
    sought: frozenset[int] = field(default=frozenset(), metadata=until("step"))
    # They live among many stronger ones (``fly`` of a place): potions for that, or first the money for them.
    wild: bool = field(default=False, metadata=until("step"))
    # The one of these that we have been to. Its damage stays, so for another visit less will do.
    begun: int | None = field(default=None, metadata=until("quest"))
    # The share of its HP that it had left, and when we saw that.
    foe_left: tuple[float, int] | None = field(default=None, metadata=until("step"))
    # So many fly wings are bought for the way back to whoever sent us after it (gather.arm).
    wings_back: int = field(default=0, metadata=until("step"))
    # Since when others stand around it.
    crowded_ms: int | None = field(default=None, metadata=until("quest"))
    # So much Zeny is being earned elsewhere before this step can go on.
    earning: int = field(default=0, metadata=until("step"))
    # The foe that this money is for: ``foe`` is empty until then.
    saves_for: int | None = field(default=None, metadata=until("step"))
    # We have been home for the potions of the trial that comes next, and so often for its gear.
    stocked: bool = field(default=False, metadata=until("quest"))
    # The last death before that.
    stocked_fall: int | None = field(default=None, metadata=until("quest"))
    geared: int = field(default=0, metadata=until("quest"))
    said: str = field(default="", metadata=until("quest"))
    # All that was said in the last talk; and whom we went to for it, and after how many that changed nothing.
    heard: str = field(default="", metadata=until("quest"))
    asked: tuple[tuple[str, int, int], int] | None = field(default=None, metadata=until("quest"))
    # ``nearest``: whom we are after, at which try and seen from where; and when each of them was last dealt with.
    near: tuple[str, int, int] | None = field(default=None, metadata=until("step"))
    near_tries: int = field(default=0, metadata=until("step"))
    near_from: tuple[int, int] | None = field(default=None, metadata=until("step"))
    been: dict[tuple[str, int, int], int] = field(default_factory=dict, metadata=until("step"))
    # Where we are going on foot from near by, and when we last looked.
    on_foot: tuple[Place, int] | None = field(default=None, metadata=until("step"))
    # We have stood where somebody comes out who then stands out of sight from there.
    trodden: bool = field(default=False, metadata=until("step"))
    # The door on this map that somebody is to open for us (gates.DOORS), and how many have been tried.
    door: int | None = field(default=None, metadata=until("step"))
    doors: int = field(default=0, metadata=until("step"))
    # The bag has been seen to before the start; the step whose materials were looked for in the storage.
    tidied: bool = field(default=False, metadata=until("quest"))
    fetched: str = field(default="", metadata=until("quest"))
    # The step before whose money the storage was looked into. Seen live: a professor who logged in again with 16 of 15
    # stones in there went off to earn the 150,000 Zeny for them.
    peeked: str = field(default="", metadata=until("quest"))
    # The item and the map that we have set out for. Not the settings: the training route changes their name.
    ground: tuple[int, str] | None = field(default=None, metadata=until("quest"))
    # Item id to how often its shop was left without it since it last sold us some.
    unsold: dict[int, int] = field(default_factory=dict, metadata=until("quest"))
    # The item for which we are in a shop now, and how many of it we had when we came.
    visit: tuple[int, int] | None = field(default=None, metadata=until("quest"))
    # The item for whose shop we have set out, and how often we had died by then. Those with a deadly way to the shop.
    bound: tuple[int, int] | None = field(default=None, metadata=until("quest"))
    deadly: set[int] = field(default_factory=set, metadata=until("quest"))
    # The six of the race that we bet on: luck and HP.
    runners: dict[int, tuple[int, int]] | None = field(default=None, metadata=until("quest", "step"))
    # So many talks on the way into the market of the Eden Group, or for a ticket.
    let_in: int = field(default=0, metadata=until("quest", "step"))
    # The storage was seen to for what only the player can give us.
    looked: bool = field(default=False, metadata=until("quest"))
    # While everything goes into the storage (bare.strip): what the storage errand notes.
    stripping: Trip | None = field(default=None, metadata=until("quest"))
    # The step for whose way potions were taken out of the storage without a death before (bare.provide).
    provided: int | None = field(default=None, metadata=until("quest"))
    # Flew off with potions still to empty before a talk: they are drunk where nobody follows (bare.provide).
    shed: bool = field(default=False, metadata=until("quest"))
    # When something was used up for a step, as long as what it brings may still be on its way.
    used_ms: int | None = field(default=None, metadata=until("quest"))
    # When something was put on that a talk asks for.
    dressed_ms: int | None = field(default=None, metadata=until("quest"))
    # We have asked to be carried out of the place of the change, and so many of these talks have led nowhere.
    leaving: bool = field(default=False, metadata=until("quest"))
    not_left: int = field(default=0, metadata=until("quest"))
    # When the weapon given at the end was put on.
    worn_ms: int | None = field(default=None, metadata=until("quest"))
    # The step for whose way a wing was looked for in the shops.
    outfitted: int | None = field(default=None, metadata=until("quest"))
    # So many of them the rest of the quest takes.
    wings: int = field(default=0, metadata=until("quest"))
    # The step on whose long way we turned back to fly home, and the map that was on.
    turned: int | None = field(default=None, metadata=until("quest"))
    turning: str | None = field(default=None, metadata=until("quest"))
    # The step for whose price a better ground was looked for.
    earner: int | None = field(default=None, metadata=until("quest"))
    # When we were last a few steps from whom we go to through a place full of monsters.
    beside_ms: int | None = field(default=None, metadata=until("quest"))
    # Fly wings used up to come nearer to the one of this step.
    flights: int = field(default=0, metadata=until("step"))
    # Since when the others hunt for the money for that wing, and the step for which that took too long.
    saving_ms: int | None = field(default=None, metadata=until("quest"))
    saved_enough: int | None = field(default=None, metadata=until("quest"))
    # The quests in the log, and those that were there before them. Both empty after a start of the program.
    log: frozenset[int] = field(default=frozenset(), metadata=until("quest"))
    came_from: frozenset[int] = field(default=frozenset(), metadata=until("quest"))
    # Ways (``When.guess``) on which nobody knew us.
    wrong: set[int] = field(default_factory=set, metadata=until("quest"))
    # Settings asked for, and when.
    wanted: str | None = field(default=None, metadata=until("quest"))
    asked_ms: int = field(default=0, metadata=until("quest"))
    # Item id to the place in use for it. How many we had, and the time gone since without another one.
    place: dict[int, int] = field(default_factory=dict, metadata=until("quest"))
    hunting: tuple[int, int] = field(default=(0, 0), metadata=until("quest"))
    fruitless_ms: int = field(default=0, metadata=until("quest"))
    seen_ms: int | None = field(default=None, metadata=until("pause"))
    # So many of the monsters that have it had been killed, and the time gone since without another one.
    fallen: int = field(default=0, metadata=until("quest"))
    vain_ms: int = field(default=0, metadata=until("quest"))
    # Monsters that no quest counts (Material.tally): how many of them had fallen before this hunt.
    tallied: dict[int, int] = field(default_factory=dict, metadata=until("quest"))
    # Step number to how often its trial was begun.
    trials: dict[int, int] = field(default_factory=dict, metadata=until("quest"))
    arena: Arena = field(default_factory=Arena, metadata=until("quest"))
    course: Course = field(default_factory=Course, metadata=until("step"))
    harvest: Harvest = field(default_factory=Harvest, metadata=until("step"))
    seek: Seek = field(default_factory=Seek, metadata=until("step"))
    tour: Tour = field(default_factory=Tour, metadata=until("step"))

    @property
    def in_the_wild(self) -> bool:
        """Not while the money for that hunt is earned elsewhere."""
        return self.wild and not self.earning

    def has_led(self, now: int) -> bool:
        """Whether it has the lead, or had it a moment ago."""
        return self.led_ms is not None and now - self.led_ms <= OURS_MS


@dataclass(slots=True)
class Pace:
    """What a ground gives, by the table of the monsters."""

    ms: int = 0
    exp: float = 0.0
    # Zeny for the potions drunk there.
    drunk: int = 0
    # The potions were gone once with all of it done: we may go back and hand it in.
    spared: bool = False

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

    # The one that we are at, and when this was last looked at.
    name: str = field(default="", metadata=until("character"))
    seen_ms: int = field(default=-1, metadata=until("character"))
    # So long at it, and how often we had died before.
    ms: int = field(default=0, metadata=until("character"))
    deaths: int = field(default=0, metadata=until("stop"))
    rests: Rests[str] = field(default_factory=Rests, metadata=until("character"))


@dataclass(slots=True)
class Pieces:
    """Gear of the list that is hunted for, or made (behavior/job_quest/pieces.py)."""

    # As with ``Lesson``.
    name: str = field(default="", metadata=until("character"))
    seen_ms: int = field(default=-1, metadata=until("character"))
    ms: int = field(default=0, metadata=until("character"))
    deaths: int = field(default=0, metadata=until("stop"))
    # Weapons forged for it that did not turn out well.
    made: int = field(default=0, metadata=until("character"))
    # The shop of whoever wants other things than Zeny, while its window is ours; what was last had there, and when.
    counter: str = field(default="", metadata=until("character"))
    traded: int = field(default=0, metadata=until("character"))
    traded_ms: int = field(default=0, metadata=until("character"))
    # By the name of the way: until when, and below which level it is left alone.
    rests: Rests[str] = field(default_factory=Rests, metadata=until("life"))
    # What we were worth when this was first looked at, with what had been spent and the time played until then: what
    # comes in within an hour tells what is dear (behavior/town/gear_goals.py).
    began: tuple[int, int, int] | None = field(default=None, metadata=until("stop"))


@dataclass(slots=True)
class Chains:
    """The quests of the Eden Group that are more than a hunt (behavior/job_quest/chains.py)."""

    # As with ``Lesson``.
    name: str = field(default="", metadata=until("character"))
    seen_ms: int = field(default=-1, metadata=until("character"))
    ms: int = field(default=0, metadata=until("character"))
    deaths: int = field(default=0, metadata=until("stop"))
    # Once and for all.
    finished: set[str] = field(default_factory=set, metadata=until("character"))
    # Left alone until when, and below which level. What only took too long is tried again after a new start.
    rests: Rests[str] = field(default_factory=Rests, metadata=until("life"))
    # Those that go on again and again, and may be done once more from then on. These, ``finished`` and the levels of
    # ``rests`` are kept on disk.
    rested: Rests[str] = field(default_factory=Rests, metadata=until("character"))
    # Now only those that give gear, and these go before the quest for the job.
    arming: bool = field(default=False, metadata=until("character"))
    # Whether the one that repeats has been in the log since we began with it.
    taken: bool = field(default=False, metadata=until("character"))


@dataclass(slots=True)
class Offers:
    """The quests done for their experience (behavior/job_quest/offers.py)."""

    # The one that we do, and when this was last looked at.
    name: str = field(default="", metadata=until("character"))
    seen_ms: int = field(default=-1, metadata=until("character"))
    # Our own ground (the step of the route, or the plan) and what it gives; the same of the quest.
    ground: str = field(default="", metadata=until("character"))
    # The monsters hunted there.
    prey: tuple[int, ...] = field(default=(), metadata=until("character"))
    own: Pace = field(default_factory=Pace, metadata=until("character"))
    task: Pace = field(default_factory=Pace, metadata=until("character"))
    # What the potions in the bag cost when we last looked.
    potions: int = field(default=0, metadata=until("character"))
    # It is in our log: ``task`` counts from then on.
    taken: bool = field(default=False, metadata=until("character"))
    # So many of each monster had been killed, and so often had we died, when we last looked.
    killed: dict[str, int] = field(default_factory=dict, metadata=until("stop"))
    deaths: int = field(default=0, metadata=until("stop"))
    # Level and experience as last seen. What the bar has shown for the hunts, and what the table says of them.
    had: tuple[int, int] | None = field(default=None, metadata=until("character"))
    shown: float = field(default=0.0, metadata=until("character"))
    table: float = field(default=0.0, metadata=until("character"))
    # Before a reward: level and experience; what is due, and when it was handed in. By how much more the server gives
    # for quests than for monsters.
    before: tuple[int, int] | None = field(default=None, metadata=until("character"))
    due: int = field(default=1, metadata=until("character"))
    handed_ms: int | None = field(default=None, metadata=until("character"))
    bonus: float = field(default=1.0, metadata=until("character"))
    # Those left alone, and how often we had to leave each because we died there.
    rests: Rests[str] = field(default_factory=Rests, metadata=until("life"))
