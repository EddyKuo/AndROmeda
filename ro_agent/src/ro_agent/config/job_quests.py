"""The official quests for the second jobs, and for the first ones that want more than a talk: presets/job_quests.json,
made by tools/datagen/build_agent_jobs.py from ro_agent/job_quests/*.yaml. ``job_change`` with such a job and without an
``npc`` turns them on (265 §5.8).

A quest is a list of steps. Which one is due shows in the quest log, the bag and the map, first match first, so a run
can stop anywhere and go on. For materials a plan is loaded once more under a name of its own, like the steps of a
training route: ``全自動＠弓箭單人練功7＋轉職獵人4002：瑪哪樹枝1``. The planner's side is behavior/job_quest.
"""

from __future__ import annotations

import json
from collections.abc import Container, Iterable, Mapping, Sequence
from dataclasses import dataclass, field, replace
from functools import lru_cache
from pathlib import Path
from typing import Any

from ro_agent.config.models import JobChange
from ro_agent.config.plan_name import GATHER, TASK, PlanName
from ro_agent.rules import job_tree, map_names
from ro_agent.rules.first_jobs import first_job
from ro_agent.rules.job_tree import REBIRTH
from ro_agent.rules.refining import PLAIN, ROUGH

NAME = "job_quests.json"
LABEL = f"presets/{NAME}"
# Those that teach a skill, made by tools/datagen/build_agent_skill_quests.py from ro_agent/skill_quests/*.yaml.
SKILLS_NAME = "skill_quests.json"
# AC_MAKINGARROW, the one of them that ``items.craft_arrows`` turns on.
CRAFTING = 147
# Those of the Eden Group with a story of their own, made by tools/datagen/build_agent_eden_quests.py from
# ro_agent/eden_quests/*.yaml. Its hunts are in exp_quests.json.
CHAINS_NAME = "eden_quests.json"
EDEN = "eden"
# The stories of the episodes piece by piece, made by tools/datagen/build_agent_story_quests.py from
# ro_agent/story_quests/*.yaml: ``JobQuest.family``, and the ``Chain.kind`` that they all have.
STORIES_NAME = "story_quests.json"
STORY, CHAPTER = "story", "chapter"
# ``QuestStep.then`` of a talk after which nothing is left to do.
FINISHED = 99
# Instead of the number of a hunting place.
IN_SHOP = "（買）"
# Potions for the way to somebody who has us put away all the others (``Bare``).
BOTTLES = 10


# What build_agent_exp_quests.py calls the material of a quest that only wants monsters beaten.
ANY = "怪物"


# What is made of a row of a file is made by name: one field more in the middle, and by their places a step of another
# quest would have to be done without any Zeny.
@dataclass(frozen=True, slots=True, kw_only=True)
class When:
    """All that is written must hold."""

    no_quest: bool = False
    # One of these is in the quest log.
    quests: tuple[int, ...] = ()
    has: tuple[tuple[int, int], ...] = ()
    has_any: tuple[tuple[int, int], ...] = ()
    lacks: tuple[tuple[int, int], ...] = ()
    zeny: int = 0
    map: str = ""
    not_map: tuple[str, ...] = ()
    # x1, y1, x2, y2: in one of them.
    areas: tuple[tuple[int, int, int, int], ...] = ()
    # Of steps that the quest log does not tell apart: which of them is next, as remembered. 0: not known.
    orders: tuple[int, ...] = ()
    # One of these was said in the last talk. Forgotten when the agent is started anew.
    heard: tuple[str, ...] = ()
    # The quest log says the same for several ways. This step is on the one that began with this quest, so it holds as
    # long as that may be ours (behavior/job_quest/progress.may_be). 0: nothing to guess.
    guess: int = 0
    # This is on, or not on (EFST id): a trial that lasts as long as a disguise does. 0: whatever it is.
    status: int = 0
    not_status: int = 0
    # One of this item in the bag has been refined to this at least.
    refined: tuple[tuple[int, int], ...] = ()
    # Of one of ``quests`` with a time of its own: "running" as long as that lasts, "over" afterwards.
    timer: str = ""
    # Those of ``quests`` that are in the log count kills, and all of these have been made.
    hunted: bool = False
    base_level: int = 0
    # A hired soldier is with us.
    mercenary: bool = False
    # Its shop was left without it so often that we do not go again. 0: whatever it was.
    sold_out: int = 0


@dataclass(frozen=True, slots=True)
class Answer:
    zh: str
    en: str
    # Part of the question, when the same words mean something else elsewhere.
    ask: str = ""
    ask_en: str = ""
    # The same words stand more than once in its menu, and only this one of them (1: the first) is right. 0: only once.
    nth: int = 0
    # Only for whoever has learnt this skill; another answer has to do for the others. 0: for all.
    skill: int = 0
    # Taken so often in one talk, and from then on no longer. 0: always.
    times: int = 0
    # Only for these jobs. Empty: for all.
    jobs: tuple[int, ...] = ()
    # Only when one of this item is in the bag that has nothing in its slots. 0: always.
    plain: int = 0
    # Only when this item is in the bag. 0: always.
    has: int = 0


@dataclass(frozen=True, slots=True)
class Input:
    """What to type when the NPC asks for a number or a word."""

    # ``<name>``: what we are called. ``<guess>``: see ``behavior/job_quest/cipher.py``.
    value: int | str
    ask: str = ""
    ask_en: str = ""
    # Not ``value`` but the first number that is shown after ``ask``.
    shown: bool = False
    # Only as the how manieth that is typed in one talk, counted from 1. 0: whenever it is asked for.
    nth: int = 0


@dataclass(frozen=True, slots=True)
class Told:
    """Words of an NPC that show which step is next."""

    zh: str
    en: str
    order: int


@dataclass(frozen=True, slots=True, kw_only=True)
class HuntingPlace:
    map: str
    map_name: str
    hunt: tuple[tuple[int, str], ...]
    bosses: tuple[int, ...]
    waypoints: tuple[tuple[int, int], ...]
    # They are few among many others: only they are looked for, by flying on, and the others are struck back at.
    fly: bool = False

    @property
    def text(self) -> str:
        return map_names.told(self.map)


@dataclass(frozen=True, slots=True, kw_only=True)
class Shop:
    map: str
    x: int
    y: int
    price: int
    # As for a step's people: the free warper goes there, and from these maps one walks.
    town: str
    near: tuple[str, ...]
    # Which entry of the dealer's menu opens it, from 1 on; 0: there is no menu.
    menu: int = 0
    # Of the market of the Eden Group: whom to speak to until we are in it, first match first.
    way_in: tuple[QuestStep, ...] = ()

    @property
    def place(self) -> str:
        """As ``town_service.shop_npc`` has it, or ``more_shops`` when there is a menu."""
        return f"{self.map} {self.x} {self.y}" + (f" {self.menu}" if self.menu else "")


# From so much HP on, of so few, a hunt is a fight of its own.
FOE_HP, FEW_FOES = 100_000, 3


@dataclass(frozen=True, slots=True, kw_only=True)
class Material:
    # An item; or with ``quest`` a monster, of which so many are to be killed as that quest counts them.
    item: int
    name: str
    count: int
    places: tuple[HuntingPlace, ...] = ()
    shop: Shop | None = None
    # What the player has to do, when it is neither found nor sold.
    text: str = ""
    # It is so rare that the money for the shop is earned sooner. Only when the shop has none is it hunted for.
    save_up: bool = False
    quest: int = 0
    # Of a monster: what one of them has.
    hp: int = 0
    # The quest does not count them: we do, from the beginning of the hunt on. Then it goes on with ``QuestStep.then``.
    tally: bool = False

    @property
    def foe(self) -> int | None:
        """A monster that takes all that a character has: minutes of blows, SP and a bag full of potions."""
        return self.item if self.quest and self.hp * self.count >= FOE_HP and self.count <= FEW_FOES else None


@dataclass(frozen=True, slots=True)
class Bare:
    """What somebody has us put away before he speaks to us. Without anything said: all of it."""

    # What is held in the hands stays there.
    hands: bool = False
    # So much may be carried, in tenths of what a player reads.
    weight: int = 0
    # The storage beside him, instead of the one of the settings.
    kafra: tuple[str, int, int] | None = None
    # These go last, like the potions: what comes after him needs them.
    keep: tuple[int, ...] = ()
    # Potions for the way there, at most. 0 where nothing hits us: each takes a second to empty in front of him.
    bottles: int = BOTTLES


@dataclass(frozen=True, slots=True, kw_only=True)
class QuestStep:
    when: When
    # talk, gather, warp, trial, use, wait, cast, make, smash
    do: str
    # Any of them will do, or ``in_turn``: another one after each talk that changed nothing.
    npcs: tuple[tuple[str, int, int], ...] = ()
    in_turn: bool = False
    # Of those the nearest first, and whom we have just dealt with last.
    nearest: bool = False
    # The free warper goes there, and from these maps one walks to the NPC.
    town: str = ""
    near: tuple[str, ...] = ()
    # Those fields of it that lie more than one map away from where the warper sets one down.
    far: tuple[str, ...] = ()
    # Not spoken to but walked into: he speaks up himself.
    touch: bool = False
    answers: tuple[Answer, ...] = ()
    # So many talks that change nothing, and it is given up; and how long to wait between two of them.
    tries: int = 5
    wait_ms: int = 0
    # Item ids to be worn before we speak, or while we hunt.
    wear: tuple[int, ...] = ()
    # Of a talk with something that has to be broken: what is in the right hand must be a weapon of this level, no less
    # and no more (rathena getequipweaponlv). 0: whatever it is.
    weapon_level: int = 0
    # Nobody speaks to a rider: off the Peco or the dragon first.
    on_foot: bool = False
    # Before we speak everything is taken off and stored, for we may weigh nothing (behavior/job_quest/bare.py).
    bare: Bare | None = None
    # Done with nothing but what the quest has given: no trip to town, nothing else picked up or put on.
    light: bool = False
    # The arrows it has given.
    arms: tuple[int, ...] = ()
    # Of gathering: its name among the steps, and what is wanted.
    key: str = ""
    items: tuple[Material, ...] = ()
    # Of gathering: what the talk after it costs. The others hunt until there is enough.
    zeny: int = 0
    # Of a talk: the ``When.orders`` that holds when it is over, unless ``told`` knows better.
    then: int = 0
    told: tuple[Told, ...] = ()
    # Of a trial: what behavior/job_quest/arena, course, dance, errand, harvest, seek or tour reads (a maze is a tour).
    kind: str = ""
    trial: Mapping[str, Any] = field(default_factory=dict)
    inputs: tuple[Input, ...] = ()
    # Of a warp: so near to its cell it works.
    reach: int = 1
    # Of a use: items that must be gone from the bag before the next talk.
    use: tuple[int, ...] = ()
    # What to tell the player about a step that is theirs, or about a talk that leads nowhere.
    text: str = ""
    # Of a talk with several people, one after the other: nothing that we see tells how many have been spoken to. Only
    # their people, towns and answers count. After the last one the first has another turn.
    stops: tuple[QuestStep, ...] = ()
    # Slots and weight that must be free for what this step or one after it gives.
    room: tuple[int, int] = (0, 0)
    # Of a warp, or of whoever is walked into: where to step off to when nothing happens. None: a little to the south.
    back: tuple[int, int] | None = None
    # No mount, falcon or cart; and no Zeny.
    unburdened: bool = False
    penniless: bool = False
    # What the talk costs. A payment in a talk is not refused by the game: it pauses the plugin afterwards.
    cost: int = 0
    # Where to stand to speak with somebody who cannot be come near to.
    stand: tuple[int, int] | None = None
    # Of the NPC's own map the parts from which one walks to him (x1, y1, x2, y2). Empty: from all of it.
    rooms: tuple[tuple[int, int, int, int], ...] = ()
    # Of a talk: item ids that must not be worn, for he wants to see them in the bag.
    take_off: tuple[int, ...] = ()
    # Of a cast: the skill of our own to use on the cell of ``npcs``.
    skill: int = 0
    # Forged by ourselves, or had for other things at a shop: the item; and the hammer that is used for it.
    makes: int = 0
    tool: int = 0
    # Of a talk that opens such a shop (behavior/job_quest/exchange.py): what it takes for the item, beside ``zeny``.
    trades: tuple[tuple[int, int], ...] = ()
    # The class of what is broken (behavior/job_quest/smash.py); ``text`` is its name.
    smash: int = 0
    # Of those behind a counter, where the client's navigation finds no way to: the nearest cell to stand on.
    stands: Mapping[tuple[str, int, int], tuple[int, int]] = field(default_factory=dict)
    # Of a talk: he is out of sight until somebody treads here; and for how long he may stay away.
    comes_out: tuple[int, int] | None = None
    away_ms: int = 0
    # He walks about: what he looks like (class), and how many cells from his place he may be.
    roams: tuple[int, int] | None = None
    # He stands among monsters: so much HP we want before we speak to him.
    well_pct: int = 0
    # He takes all of our gear off, so what we wear is to be remembered.
    strips: bool = False
    # Whoever comes at us on the way there is fought, on the NPC's own map.
    fight_back: bool = False
    # Behind this talk waits a fight that takes all the potions there are.
    stock_up: bool = False
    # The trial is behind us, what is left is talk: no trip for potions any more.
    passed: bool = False
    # Of a talk with something that has no words: a rock to dig at, or fish. A bar fills up, and then there is something
    # in the bag or not. So long after the click it is over.
    silent_ms: int = 0
    # Of a hunt: the quest gives it only a few minutes.
    hurry: bool = False
    # And one that is lost with poor gear: so much one piece of it may cost (behavior/job_quest/readiness.py).
    gear_up: int = 0
    # Of a talk: so many pages at most, where the usual number is not enough. 0: the usual one.
    pages: int = 0
    # And somebody who keeps us waiting for the next page: he goes on over his head meanwhile. 0: the usual time.
    page_ms: int = 0
    # Somebody whose window closes in the middle of what he has to say: the next one opens within this time.
    resumes_ms: int = 0
    # A board with a sign on every square, each in a room of its own: x1, y1, x2, y2, the sign to walk into
    # there, and where to step off it.
    signs: tuple[tuple[int, int, int, int, int, int, int, int], ...] = ()
    # Of a talk with whoever opens a private instance: he speaks only to the leader of a party.
    party: bool = False


@dataclass(frozen=True, slots=True)
class Leave:
    """Who carries us out of the place of the change, when no way leads out of it on foot."""

    npc: tuple[str, int, int]
    # Map, and its entry in the menu.
    towns: tuple[tuple[str, Answer], ...]


@dataclass(frozen=True, slots=True, kw_only=True)
class Reward:
    """What makes a quest worth doing again and again (behavior/job_quest/offers.py)."""

    # Where its monsters are.
    map: str
    # From and up to which Base level.
    levels: tuple[int, int]
    base: int
    job: int
    # The quest that is in the log until it can be had again. 0: at once.
    again: int
    # What going there and back takes, more or less.
    way_min: int
    # What counts: level, experience, how many live there.
    mobs: tuple[tuple[int, int, int], ...]
    # The element of each of them, as the settings name it.
    elements: tuple[str, ...] = ()
    # What each of them can take, and the force of its blows before our defence: HP and attack.
    bodies: tuple[tuple[int, int], ...] = ()
    # The difference of level cuts nothing there.
    flat: bool = False
    # Brought to whoever takes it back: item, how many, and in how many of a hundred kills one falls.
    brings: tuple[tuple[int, int, float], ...] = ()
    # Of these quests only one can be had at a time.
    shares: frozenset[int] = frozenset()
    # Its giver has nothing for us before these pieces of a story are over.
    after: tuple[str, ...] = ()


@dataclass(frozen=True, slots=True, kw_only=True)
class Chain:
    """One of the Eden Group that is more than a hunt, or a piece of a story (behavior/job_quest/chains.py). A client is
    not told of quests that are over (rathena quest.cpp quest_update_status): what somebody says shows it, and it is
    written down."""

    # gear: courses that give equipment; lesson: the tutorials; story: opens other quests; daily: again and again;
    # craft: again and again, for something else than experience; token: once or again and again, for what a piece of
    # the gear list is paid with; chapter: a piece of a story.
    kind: str
    # From and up to which Base level it can be begun.
    levels: tuple[int, int]
    base: int = 0
    # Until this is out of the log it cannot be had again. 0: at once.
    again: int = 0
    # Words of somebody that show that it is over; and items that nobody has who has not finished it: one of them.
    finished: tuple[str, ...] = ()
    proof: tuple[int, ...] = ()
    # One of these in the log shows that it is over: a quest that stays there for good, or of a later piece.
    logged: tuple[int, ...] = ()
    # It is over for now when none of these in the bag has empty slots.
    carded: tuple[int, ...] = ()
    # Item and how many: without them there is nothing to begin with.
    needs: tuple[tuple[int, int], ...] = ()
    # Of those with the same word here only one can be done.
    group: str = ""
    # The gear that it gives, for all jobs together.
    gifts: tuple[int, ...] = ()
    # Nobody has it for us before these are over.
    after: tuple[str, ...] = ()
    # Of a ``token``: the item, and how many each time.
    brings: tuple[int, int] = (0, 0)
    # Of a piece of a story: which one, as the player names it, and what it opens, for people.
    chapter: str = ""
    opens: tuple[str, ...] = ()
    # The pieces before leave these in the log for it: that is no beginning yet.
    left: frozenset[int] = frozenset()

    @property
    def repeats(self) -> bool:
        return self.kind in ("daily", "craft") or (self.kind == "token" and self.again > 0)


# Of the kinds of ``Chain`` that are not the Eden Group's.
_WHOSE = {"token": "", CHAPTER: "劇情"}


@dataclass(frozen=True, slots=True, kw_only=True)
class JobQuest:
    job: str
    name: str
    ids: frozenset[int]
    before: frozenset[int]
    # To begin with it: what it costs, and how strong one has to be for its materials.
    zeny: int
    base_level: int
    # Neither found nor sold, and asked for on the way: without them it is not begun.
    awaits: tuple[Material, ...]
    quests: frozenset[int]
    # Never sold, stored or dropped while the quest goes on.
    keep: frozenset[int]
    # The weapon given at the end (0: none), and those of its kind that hit less hard.
    weapon: int
    weaker: frozenset[int]
    steps: tuple[QuestStep, ...]
    # male or female, when the guild takes no others.
    sex: str = ""
    # When to begin with it, if the player does not say. 0: as with every second job.
    job_level: int = 0
    # Of a third job: the last job level of each job it takes, by its id.
    last_levels: Mapping[int, int] = field(default_factory=dict)
    leave: Leave | None = None
    # Gear that comes with the job, by its item: from which Base on it is worn, and where.
    gifts: Mapping[int, tuple[int, int]] = field(default_factory=dict)
    # The quest moves the save point to a town far from home: with so much a Kafra there brings us back.
    fare_home: int = 0
    # Not for a job, but for experience.
    reward: Reward | None = None
    # Said before the start: what takes long, and why not to come here without the rebirth.
    slow: str = ""
    not_reborn: str = ""
    # Not for a job, but for this skill. Whoever is to be born anew learns it for nothing then, so from this Base on it
    # is no longer worth the way. 0: as the rule for all has it.
    skill: int = 0
    until: int = 0
    # Nor that: for this piece of gear (config/gear_goals.py).
    piece: int = 0
    # Who gives it, as the file of its family says; and what makes it one of ``eden_quests`` or ``story_quests``.
    family: str = ""
    chain: Chain | None = None
    # As read, for a snapshot.
    data: Mapping[str, Any] = field(default_factory=dict, repr=False, compare=False)

    @property
    def goal(self) -> str:
        """For people."""
        if self.reward is not None:
            return f"經驗任務「{self.name}」"
        if self.skill:
            return f"學會技能「{self.name}」"
        if self.piece in PLAIN | ROUGH:
            return f"收集精煉用的「{self.name}」"
        if self.piece:
            return f"取得裝備「{self.name}」"
        if self.chain is not None:
            whose = "劇情" if self.family == STORY else _WHOSE.get(self.chain.kind, "伊甸園")
            return f"{whose}任務「{self.name}」"
        return self.name if self.name == REBIRTH else f"轉職成{self.name}"

    @property
    def aside(self) -> bool:
        """We can do without it: where it does not work out, the training goes on."""
        return self.reward is not None or self.skill > 0 or self.piece > 0 or self.chain is not None

    def gathering(self, key: str) -> QuestStep | None:
        return next((step for step in self.steps if step.do == "gather" and step.key == key), None)


@dataclass(frozen=True, slots=True)
class ByHand:
    """A job whose quest the player has to do: whom to see first, and what to bring."""

    name: str
    npc: str
    place: str
    town: str
    bring: str


@lru_cache(maxsize=4)
def read_by_hand(presets: Path) -> Mapping[str, ByHand]:
    """By the name the player writes."""
    file = presets / NAME
    rows = json.loads(file.read_text(encoding="utf-8")).get("by_hand", ()) if file.is_file() else ()
    jobs = [ByHand(job_tree.official(r["name"]), r["npc"], r["place"], r["town"], r["bring"]) for r in rows]
    return {job.name: job for job in jobs}


SEXES = {"male": "男性", "female": "女性"}


def is_automatic(change: JobChange, quests: Container[str]) -> bool:
    """Whether we go for this job. ``quests``: the names of those whose quest we can do."""
    return bool(change.npc) or first_job(change.to) is not None or job_tree.official(change.to) in quests


@lru_cache(maxsize=4)
def read(presets: Path) -> Mapping[str, JobQuest]:
    """By the name the player writes."""
    file = presets / NAME
    if not file.is_file():
        return {}
    rows = json.loads(file.read_text(encoding="utf-8"))["jobs"]
    return {quest.name: quest for quest in map(from_data, rows)}


@lru_cache(maxsize=4)
def read_for_skills(presets: Path) -> Mapping[str, JobQuest]:
    """By the name of the skill."""
    file = presets / SKILLS_NAME
    rows = json.loads(file.read_text(encoding="utf-8"))["quests"] if file.is_file() else ()
    return {quest.name: quest for quest in map(from_data, rows)}


@lru_cache(maxsize=4)
def read_chains(presets: Path) -> Mapping[str, JobQuest]:
    """By name, in the order in which they are to be done."""
    file = presets / CHAINS_NAME
    rows = json.loads(file.read_text(encoding="utf-8"))["quests"] if file.is_file() else ()
    return {quest.name: quest for quest in map(from_data, rows)}


@lru_cache(maxsize=4)
def read_stories(presets: Path) -> Mapping[str, JobQuest]:
    """By name, chapter by chapter, in the order in which they are to be done."""
    file = presets / STORIES_NAME
    rows = json.loads(file.read_text(encoding="utf-8"))["quests"] if file.is_file() else ()
    return {quest.name: quest for quest in map(from_data, rows)}


def from_data(row: Mapping[str, Any]) -> JobQuest:
    weapon = row["weapon"] or {"item": 0, "weaker": ()}
    return JobQuest(
        job=row["job"],
        # As everywhere else in the settings, however the file calls it.
        name=known.name
        if not row.keys() & {"exp", "skill", "piece", "chain"} and (known := job_tree.find(row["job"])) is not None
        else row["name"],
        ids=frozenset(row["ids"]),
        before=frozenset(row["from"]),
        zeny=row["zeny"],
        base_level=row.get("base_level", 0),
        awaits=tuple(_material({"from": (), **item}) for item in row.get("awaits", ())),
        quests=frozenset(row["quests"]),
        keep=frozenset(row["keep"]),
        weapon=weapon["item"],
        weaker=frozenset(weapon["weaker"]),
        steps=tuple(_step(step) for step in row["steps"]),
        sex=row.get("sex", ""),
        job_level=row.get("job_level", 0),
        last_levels={int(job): level for job, level in row.get("last_levels", {}).items()},
        leave=_leave(row["leave"]) if "leave" in row else None,
        gifts={item: (level, places) for item, level, places in row.get("gifts", ())},
        fare_home=row.get("fare_home", 0),
        reward=_reward(row["exp"]) if "exp" in row else None,
        slow=row.get("slow", ""),
        not_reborn=row.get("not_reborn", ""),
        skill=row.get("skill", 0),
        until=row.get("until", 0),
        piece=row.get("piece", 0),
        family=row.get("family", ""),
        chain=_chain(row["chain"]) if "chain" in row else None,
        data=row,
    )


def _chain(row: Mapping[str, Any]) -> Chain:
    return Chain(
        kind=row["kind"],
        levels=(row["levels"][0], row["levels"][1]),
        base=row.get("base", 0),
        again=row.get("again", 0),
        finished=tuple(row.get("finished", ())),
        proof=tuple(row.get("proof", ())),
        logged=tuple(row.get("logged", ())),
        carded=tuple(row.get("carded", ())),
        needs=tuple((item, count) for item, count in row.get("needs", ())),
        group=row.get("group", ""),
        gifts=tuple(row.get("gifts", ())),
        after=tuple(row.get("after", ())),
        brings=(row["brings"][0], row["brings"][1]) if "brings" in row else (0, 0),
        chapter=row.get("chapter", ""),
        opens=tuple(row.get("opens", ())),
        left=frozenset(row.get("left", ())),
    )


def _reward(row: Mapping[str, Any]) -> Reward:
    return Reward(
        map=row["map"],
        levels=(row["levels"][0], row["levels"][1]),
        base=row["base"],
        job=row["job"],
        again=row["again"],
        way_min=row["way_min"],
        mobs=tuple((level, exp, amount) for level, exp, amount in row["mobs"]),
        elements=tuple(row["elements"]),
        bodies=tuple((hp, attack) for hp, attack in row["bodies"]),
        flat=row.get("flat", False),
        brings=tuple((item, count, chance) for item, count, chance in row.get("brings", ())),
        shares=frozenset(row.get("shares", ())),
        after=tuple(row.get("after", ())),
    )


def _leave(row: Mapping[str, Any]) -> Leave:
    place, x, y = row["npc"]
    return Leave((place, x, y), tuple((to, Answer(zh, en)) for to, zh, en in row["towns"]))


def _bare(told: Any) -> Bare:
    if told is True:
        return Bare()
    place = told.get("kafra")
    keep = tuple(told.get("keep", ()))
    beside = tuple(place) if place else None
    return Bare(told.get("hands", False), told.get("weight", 0), beside, keep, told.get("bottles", BOTTLES))


def _step(row: Mapping[str, Any]) -> QuestStep:
    return QuestStep(
        when=_when(row["when"]),
        do=row["do"],
        npcs=tuple((npc[0], npc[1], npc[2]) for npc in row.get("npcs", ())),
        in_turn=row.get("in_turn", False),
        nearest=row.get("nearest", False),
        town=row.get("town", ""),
        near=tuple(row.get("near", ())),
        far=tuple(row.get("far", ())),
        touch=row.get("touch", False),
        answers=tuple(answer_of(answer) for answer in row.get("answers", ())),
        tries=row.get("tries", 5),
        wait_ms=row.get("wait_ms", 0),
        wear=tuple(row.get("wear", ())),
        weapon_level=row.get("weapon_level", 0),
        on_foot=row.get("on_foot", False),
        bare=_bare(row["bare"]) if row.get("bare") else None,
        light=row.get("light", False),
        arms=tuple(row.get("arms", ())),
        key=row.get("key", ""),
        items=tuple(_material(item) for item in row.get("items", ())),
        zeny=row.get("zeny", 0),
        then=row.get("then", 0),
        told=tuple(Told(*told) for told in row.get("told", ())),
        kind=row.get("kind", ""),
        trial={
            key: row[key]
            for key in (
                "map",
                "wait",
                "arena",
                "waits",
                "rooms",
                "stage",
                "dance",
                "acts",
                "start",
                "limit_ms",
                "guards",
                "sees",
                "harvest",
                "seek",
                "kills",
                "never",
                "floors",
                "shuns",
                "stays",
            )
            if key in row
        },
        inputs=tuple(Input(*entry) for entry in row.get("inputs", ())),
        reach=row.get("reach", 1),
        use=tuple(row.get("use", ())),
        text=row.get("text", ""),
        stops=tuple(
            _step(
                {"when": {}, "do": row["do"], "in_turn": row.get("in_turn", False), "wear": row.get("wear", ()), **stop}
            )
            for stop in row.get("stops", ())
        ),
        room=tuple(row.get("room", (0, 0))),
        back=tuple(row["back"]) if "back" in row else None,
        unburdened=row.get("unburdened", False),
        penniless=row.get("penniless", False),
        cost=row.get("cost", 0),
        stand=None if "stand" not in row else (row["stand"][0], row["stand"][1]),
        rooms=tuple((box[0], box[1], box[2], box[3]) for box in row.get("rooms_near", ())),
        take_off=tuple(row.get("take_off", ())),
        skill=row.get("skill", 0),
        makes=row.get("makes", 0),
        tool=row.get("tool", 0),
        trades=tuple((item, count) for item, count in row.get("trades", ())),
        smash=row.get("smash", 0),
        stands={(place, x, y): (a, b) for place, x, y, a, b in row.get("stands", ())},
        comes_out=tuple(row["comes_out"]) if "comes_out" in row else None,
        roams=tuple(row["roams"]) if "roams" in row else None,
        away_ms=row.get("away_ms", 0),
        well_pct=row.get("well_pct", 0),
        strips=row.get("strips", False),
        fight_back=row.get("fight_back", False),
        stock_up=row.get("stock_up", False),
        passed=row.get("passed", False),
        silent_ms=row.get("silent_ms", 0),
        hurry=row.get("hurry", False),
        gear_up=row.get("gear_up", 0),
        pages=row.get("pages", 0),
        page_ms=row.get("page_ms", 0),
        resumes_ms=row.get("resumes_ms", 0),
        signs=tuple((s[0], s[1], s[2], s[3], s[4], s[5], s[6], s[7]) for s in row.get("signs", ())),
        party=row.get("party", False),
    )


def answer_of(row: Sequence[Any]) -> Answer:
    if len(row) <= 7:
        return Answer(*row)
    zh, en, ask, ask_en, nth, skill, times, jobs, plain, has = row
    return Answer(zh, en, ask, ask_en, nth, skill, times, tuple(jobs), plain, has)


def _when(row: Mapping[str, Any]) -> When:
    def amounts(name: str) -> tuple[tuple[int, int], ...]:
        return tuple((int(item), count) for item, count in row.get(name, {}).items())

    return When(
        no_quest=row.get("no_quest", False),
        quests=tuple(row.get("quests", ())),
        has=amounts("has"),
        has_any=amounts("has_any"),
        lacks=amounts("lacks"),
        zeny=row.get("zeny", 0),
        map=row.get("map", ""),
        not_map=(away,) if isinstance(away := row.get("not_map", ()), str) else tuple(away),
        areas=tuple((a[0], a[1], a[2], a[3]) for a in row.get("areas", ())),
        orders=tuple(row.get("orders", ())),
        heard=tuple(row.get("heard", ())),
        guess=row.get("guess", 0),
        timer=row.get("timer", ""),
        status=row.get("status", 0),
        not_status=row.get("not_status", 0),
        refined=amounts("refined"),
        hunted=row.get("hunted", False),
        base_level=row.get("base_level", 0),
        mercenary=row.get("mercenary", False),
        sold_out=row.get("sold_out", 0),
    )


def _material(row: Mapping[str, Any]) -> Material:
    shop = row.get("shop")
    return Material(
        item=row["item"],
        name=row["name"],
        count=row["count"],
        places=tuple(
            HuntingPlace(
                map=place["map"],
                map_name=place["map_name"],
                hunt=tuple((mob, name) for mob, name in place["hunt"]),
                bosses=tuple(place["bosses"]),
                waypoints=tuple((x, y) for x, y in place["waypoints"]),
                fly=bool(place.get("fly")),
            )
            for place in row["from"]
        ),
        shop=_shop(shop) if shop else None,
        text=row.get("text", ""),
        save_up=row.get("save_up", False),
        quest=row.get("quest", 0),
        hp=row.get("hp", 0),
        tally=row.get("tally", False),
    )


def _shop(row: Mapping[str, Any]) -> Shop:
    place, x, y = row["at"]
    return Shop(
        map=place,
        x=x,
        y=y,
        price=row["price"],
        town=row["town"],
        near=tuple(row["near"]),
        menu=row.get("menu", 0),
        way_in=tuple(_step(step) for step in row.get("way_in", ())),
    )


# --- the profile for hunting a material ----------------------------------------------------------


def gather_name(profile: str, quest: JobQuest, step: QuestStep, item: Material, place: int | None) -> str:
    """What to load instead of ``profile`` to hunt ``item`` at that one of its places. None: to buy it, or
    only to look for it in the storage when no shop has it either."""
    where = IN_SHOP if place is None else str(_places_before(step, item) + place + 1)
    errand = f"{TASK if quest.aside else GATHER}{quest.name}{step.key}：{item.name}{where}"
    return str(replace(PlanName.parse(profile), errand=errand))


def _places_before(step: QuestStep, item: Material) -> int:
    """Monsters of one name in one step, as the three 草寇 of Rock Ridge, count their places on. Seen live: the third
    kind was looked for where the first one lives, and never found."""
    return sum(len(other.places) for other in step.items[: step.items.index(item)] if other.name == item.name)


def told_errand(name: PlanName, known: Iterable[str]) -> str:
    """For people: 「轉職成獵人：瑪哪樹枝」 for "＋轉職獵人4002：瑪哪樹枝1"."""
    head, _, item = name.sought.rpartition("：")
    quest = max((each for each in known if head.startswith(each)), key=len, default=head.rstrip("0123456789"))
    if name.errand.startswith(GATHER):
        quest = f"轉職成{quest}"
    item = item.removesuffix(IN_SHOP).rstrip("0123456789")
    # A piece of gear is called after itself and the place where it falls.
    return quest if item in ("", ANY) or quest.startswith(f"{item}（") else f"{quest}：{item}"


def without_gathering(profile: str) -> str:
    return str(replace(PlanName.parse(profile), errand=""))


def is_gathering(profile: str) -> bool:
    return bool(PlanName.parse(profile).errand)


def find(known: Mapping[str, JobQuest], text: str) -> tuple[QuestStep, Material, HuntingPlace | None] | None:
    """``text``: PlanName.sought. No place: the shop."""
    # The name of the quest may have one of its own: 莎莉的研究：艾音貝赫礦山3樓.
    head, _, tail = text.rpartition("：")
    # 騎士領主 begins like 騎士.
    names = sorted((name for name in known if head.startswith(name)), key=len)
    quest = known[names[-1]] if names else None
    step = quest.gathering(head.removeprefix(quest.name)) if quest else None
    for item in step.items if step else ():
        where = tail.removeprefix(item.name)
        if step is None or not tail.startswith(item.name):
            continue
        if where == IN_SHOP and (item.shop is not None or not item.places):
            return step, item, None
        if where.isdecimal() and 0 <= (place := int(where) - 1 - _places_before(step, item)) < len(item.places):
            return step, item, item.places[place]
    return None
