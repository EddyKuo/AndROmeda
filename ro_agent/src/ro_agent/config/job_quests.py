"""The official quests for the second jobs, and for the first ones that want more than a talk: presets/job_quests.json,
made by tools/datagen/build_agent_jobs.py from ro_agent/job_quests/*.yaml. ``job_change`` with such a job and without an
``npc`` turns them on (265 §5.8).

A quest is a list of steps. Which one is due shows in the quest log, the bag and the map, first match first, so a run
can stop anywhere and go on. For materials a plan is loaded once more under a name of its own, like the steps of a
training route: ``全自動＠弓箭單人練功7＋轉職獵人4002：瑪哪樹枝1``. The planner's side is behavior/job_quest.
"""

from __future__ import annotations

import json
from collections.abc import Container, Mapping
from dataclasses import dataclass, field
from functools import lru_cache
from pathlib import Path
from typing import Any

from ro_agent.config.models import JobChange
from ro_agent.config.routes import MARK, WITH
from ro_agent.rules import job_tree
from ro_agent.rules.first_jobs import first_job
from ro_agent.rules.job_tree import REBIRTH

NAME = "job_quests.json"
LABEL = f"presets/{NAME}"
# Those that teach a skill, made by tools/datagen/build_agent_skill_quests.py from ro_agent/skill_quests/*.yaml.
SKILLS_NAME = "skill_quests.json"
# Behind the step of the route, in the name of a profile for hunting materials.
GATHER = f"{WITH}轉職"
# The same for a quest that is done for its experience (presets/exp_quests.json) or for a skill (skill_quests.json).
TASK = f"{WITH}任務"
# Instead of the number of a hunting place.
IN_SHOP = "（買）"


@dataclass(frozen=True, slots=True)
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
    not_map: str = ""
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


@dataclass(frozen=True, slots=True)
class Input:
    """What to type when the NPC asks for a number or a word."""

    value: int | str
    ask: str = ""
    ask_en: str = ""


@dataclass(frozen=True, slots=True)
class Told:
    """Words of an NPC that show which step is next."""

    zh: str
    en: str
    order: int


@dataclass(frozen=True, slots=True)
class HuntingPlace:
    map: str
    map_name: str
    hunt: tuple[tuple[int, str], ...]
    bosses: tuple[int, ...]
    waypoints: tuple[tuple[int, int], ...]


@dataclass(frozen=True, slots=True)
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

    @property
    def place(self) -> str:
        """As ``town_service.shop_npc`` has it, or ``more_shops`` when there is a menu."""
        return f"{self.map} {self.x} {self.y}" + (f" {self.menu}" if self.menu else "")


# From so much HP on, of so few, a hunt is a fight of its own.
FOE_HP, FEW_FOES = 100_000, 3


@dataclass(frozen=True, slots=True)
class Material:
    # An item; or with ``quest`` a monster, of which so many are to be killed as that quest counts them.
    item: int
    name: str
    count: int
    places: tuple[HuntingPlace, ...] = ()
    shop: Shop | None = None
    # What the player has to do, when it is neither found nor sold.
    text: str = ""
    quest: int = 0
    # Of a monster: what one of them has.
    hp: int = 0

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


@dataclass(frozen=True, slots=True)
class QuestStep:
    when: When
    # talk, gather, warp, trial, use, wait, cast
    do: str
    # Any of them will do, or ``in_turn``: another one after each talk that changed nothing.
    npcs: tuple[tuple[str, int, int], ...] = ()
    in_turn: bool = False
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
    # Of a trial: what behavior/job_quest/arena, course, dance, errand, harvest or seek reads.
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
    # Of those behind a counter, where the client's navigation finds no way to: the nearest cell to stand on.
    stands: Mapping[tuple[str, int, int], tuple[int, int]] = field(default_factory=dict)
    # Of a talk: he is out of sight until somebody treads here; and for how long he may stay away.
    comes_out: tuple[int, int] | None = None
    away_ms: int = 0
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
    # And one that is lost with poor gear: so much one piece of it may cost (behavior/job_quest/readiness.py).
    gear_up: int = 0
    # Of a talk: so many pages at most, where the usual number is not enough. 0: the usual one.
    pages: int = 0
    # A board with a sign on every square, each in a room of its own: x1, y1, x2, y2, the sign to walk into
    # there, and where to step off it.
    signs: tuple[tuple[int, int, int, int, int, int, int, int], ...] = ()


@dataclass(frozen=True, slots=True)
class Leave:
    """Who carries us out of the place of the change, when no way leads out of it on foot."""

    npc: tuple[str, int, int]
    # Map, and its entry in the menu.
    towns: tuple[tuple[str, Answer], ...]


@dataclass(frozen=True, slots=True)
class Reward:
    """What makes a quest worth doing again and again (behavior/job_quest/offers.py)."""

    # Where its monsters are.
    map: str
    # From and up to which Base level.
    levels: tuple[int, int]
    base: int
    job: int
    # The quest that is in the log until it can be had again.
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


@dataclass(frozen=True, slots=True)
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
    # Not for a job, but for this skill.
    skill: int = 0
    # As read, for a snapshot.
    data: Mapping[str, Any] = field(default_factory=dict, repr=False, compare=False)

    @property
    def goal(self) -> str:
        """For people."""
        if self.reward is not None:
            return f"經驗任務「{self.name}」"
        if self.skill:
            return f"學會技能「{self.name}」"
        return self.name if self.name == REBIRTH else f"轉職成{self.name}"

    @property
    def aside(self) -> bool:
        """We can do without it: where it does not work out, the training goes on."""
        return self.reward is not None or self.skill > 0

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


def from_data(row: Mapping[str, Any]) -> JobQuest:
    weapon = row["weapon"] or {"item": 0, "weaker": ()}
    return JobQuest(
        row["job"],
        # As everywhere else in the settings, however the file calls it.
        known.name
        if not row.keys() & {"exp", "skill"} and (known := job_tree.find(row["job"])) is not None
        else row["name"],
        frozenset(row["ids"]),
        frozenset(row["from"]),
        row["zeny"],
        row.get("base_level", 0),
        tuple(_material({"from": (), **item}) for item in row.get("awaits", ())),
        frozenset(row["quests"]),
        frozenset(row["keep"]),
        weapon["item"],
        frozenset(weapon["weaker"]),
        tuple(_step(step) for step in row["steps"]),
        row.get("sex", ""),
        row.get("job_level", 0),
        {int(job): level for job, level in row.get("last_levels", {}).items()},
        _leave(row["leave"]) if "leave" in row else None,
        {item: (level, places) for item, level, places in row.get("gifts", ())},
        row.get("fare_home", 0),
        _reward(row["exp"]) if "exp" in row else None,
        row.get("slow", ""),
        row.get("not_reborn", ""),
        row.get("skill", 0),
        row,
    )


def _reward(row: Mapping[str, Any]) -> Reward:
    return Reward(
        row["map"],
        (row["levels"][0], row["levels"][1]),
        row["base"],
        row["job"],
        row["again"],
        row["way_min"],
        tuple((level, exp, amount) for level, exp, amount in row["mobs"]),
        tuple(row["elements"]),
        tuple((hp, attack) for hp, attack in row["bodies"]),
        row.get("flat", False),
    )


def _leave(row: Mapping[str, Any]) -> Leave:
    place, x, y = row["npc"]
    return Leave((place, x, y), tuple((to, Answer(zh, en)) for to, zh, en in row["towns"]))


def _bare(told: Any) -> Bare:
    if told is True:
        return Bare()
    place = told.get("kafra")
    keep = tuple(told.get("keep", ()))
    return Bare(told.get("hands", False), told.get("weight", 0), tuple(place) if place else None, keep)


def _step(row: Mapping[str, Any]) -> QuestStep:
    return QuestStep(
        _when(row["when"]),
        row["do"],
        tuple((npc[0], npc[1], npc[2]) for npc in row.get("npcs", ())),
        row.get("in_turn", False),
        row.get("town", ""),
        tuple(row.get("near", ())),
        tuple(row.get("far", ())),
        row.get("touch", False),
        tuple(Answer(*answer) for answer in row.get("answers", ())),
        row.get("tries", 5),
        row.get("wait_ms", 0),
        tuple(row.get("wear", ())),
        row.get("on_foot", False),
        _bare(row["bare"]) if row.get("bare") else None,
        row.get("light", False),
        tuple(row.get("arms", ())),
        row.get("key", ""),
        tuple(_material(item) for item in row.get("items", ())),
        row.get("zeny", 0),
        row.get("then", 0),
        tuple(Told(*told) for told in row.get("told", ())),
        row.get("kind", ""),
        {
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
            )
            if key in row
        },
        tuple(Input(*entry) for entry in row.get("inputs", ())),
        row.get("reach", 1),
        tuple(row.get("use", ())),
        row.get("text", ""),
        tuple(_step({"when": {}, "do": row["do"], **stop}) for stop in row.get("stops", ())),
        tuple(row.get("room", (0, 0))),
        tuple(row["back"]) if "back" in row else None,
        row.get("unburdened", False),
        row.get("penniless", False),
        row.get("cost", 0),
        None if "stand" not in row else (row["stand"][0], row["stand"][1]),
        tuple((box[0], box[1], box[2], box[3]) for box in row.get("rooms_near", ())),
        tuple(row.get("take_off", ())),
        row.get("skill", 0),
        {(place, x, y): (a, b) for place, x, y, a, b in row.get("stands", ())},
        tuple(row["comes_out"]) if "comes_out" in row else None,
        row.get("away_ms", 0),
        row.get("well_pct", 0),
        row.get("strips", False),
        row.get("fight_back", False),
        row.get("stock_up", False),
        passed=row.get("passed", False),
        gear_up=row.get("gear_up", 0),
        pages=row.get("pages", 0),
        signs=tuple((s[0], s[1], s[2], s[3], s[4], s[5], s[6], s[7]) for s in row.get("signs", ())),
    )


def _when(row: Mapping[str, Any]) -> When:
    def amounts(name: str) -> tuple[tuple[int, int], ...]:
        return tuple((int(item), count) for item, count in row.get(name, {}).items())

    return When(
        row.get("no_quest", False),
        tuple(row.get("quests", ())),
        amounts("has"),
        amounts("has_any"),
        amounts("lacks"),
        row.get("zeny", 0),
        row.get("map", ""),
        row.get("not_map", ""),
        tuple((a[0], a[1], a[2], a[3]) for a in row.get("areas", ())),
        tuple(row.get("orders", ())),
        tuple(row.get("heard", ())),
        row.get("guess", 0),
        timer=row.get("timer", ""),
        status=row.get("status", 0),
        not_status=row.get("not_status", 0),
        refined=amounts("refined"),
        hunted=row.get("hunted", False),
    )


def _material(row: Mapping[str, Any]) -> Material:
    shop = row.get("shop")
    return Material(
        row["item"],
        row["name"],
        row["count"],
        tuple(
            HuntingPlace(
                place["map"],
                place["map_name"],
                tuple((mob, name) for mob, name in place["hunt"]),
                tuple(place["bosses"]),
                tuple((x, y) for x, y in place["waypoints"]),
            )
            for place in row["from"]
        ),
        _shop(shop) if shop else None,
        row.get("text", ""),
        row.get("quest", 0),
        row.get("hp", 0),
    )


def _shop(row: Mapping[str, Any]) -> Shop:
    place, x, y = row["at"]
    return Shop(place, x, y, row["price"], row["town"], tuple(row["near"]), row.get("menu", 0))


# --- the profile for hunting a material ----------------------------------------------------------


def gather_name(profile: str, quest: JobQuest, step: QuestStep, item: Material, place: int | None) -> str:
    """What to load instead of ``profile`` to hunt ``item`` at that one of its places. None: to buy it, or
    only to look for it in the storage when no shop has it either."""
    base, where = without_gathering(profile), IN_SHOP if place is None else str(place + 1)
    mark = TASK if quest.aside else GATHER
    return f"{base}{'' if MARK in base else MARK}{mark}{quest.name}{step.key}：{item.name}{where}"


def without_gathering(profile: str) -> str:
    return split(profile)[0].removesuffix(MARK)


def is_gathering(profile: str) -> bool:
    return bool(split(profile)[1])


def split(profile: str) -> tuple[str, str]:
    """What stands before GATHER or TASK, and what behind it."""
    for mark in (GATHER, TASK):
        base, found, text = profile.partition(mark)
        if found:
            return base, text
    return profile, ""


def find(known: Mapping[str, JobQuest], text: str) -> tuple[QuestStep, Material, HuntingPlace | None] | None:
    """``text``: what stands behind GATHER or TASK. No place: the shop."""
    head, _, tail = text.partition("：")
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
        if where.isdecimal() and 0 < int(where) <= len(item.places):
            return step, item, item.places[int(where) - 1]
    return None
