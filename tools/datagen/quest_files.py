"""What may be written in the files of quests (ro_agent/job_quests, eden_quests, story_quests, exp_quests,
skill_quests), for the builders.

A builder that does not know a field leaves it out, and the quest is another one: without ``penniless`` nobody brings the
Zeny to the bank before the rebirth. So every field is in one of two lists here: those that something reads (a builder,
or the test world of ro_agent/tests/unit/job_quest/course_world.py), and those that only say something to people. A field
in neither is a mistake. Whoever teaches a builder a new field writes it down here.

No imports but Python's own and ro_agent's, so ro_agent/tests/unit/job_quest/test_quest_files.py can use it too.
"""

from __future__ import annotations

import sys
from collections.abc import Iterable, Iterator
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "ro_agent" / "src"))

from ro_agent.rules.job_tree import JOBS, line_of

# Of these the job tree has only the others: a novice is nobody's next job.
NOVICES = {"Novice": 0, "Novice_High": 4001}


@dataclass(frozen=True)
class Row:
    """The fields of one kind of mapping. ``inside``: what kind the mappings in a field are, themselves or in a list."""

    read: str
    notes: str = ""
    inside: dict[str, str] = field(default_factory=dict)

    @property
    def names(self) -> set[str]:
        return {*self.read.split(), *self.notes.split(), *self.inside}


SPOKEN = Row("zh en")
WALK = {"npc": "npc", "answers": "answer", "inputs": "input"}
STEP = Row(
    "when do nearest_town retry cost order wait_s well_pct fight_back on_foot reach wear stand hint in_turn nearest strips"
    " stock_up passed hurry pages page_s resumes_s gear_up signs take_off away_s back light unburdened penniless arms by_hand zeny skill water"
    " trial_data smash party silent weapon_level"
    # The test world.
    " takes repeat name",
    "source route unseen how trial needs on_fail never area monsters exit path fail way exit_back text ways npcs",
    {
        **WALK,
        "when": "when",
        "also": "npc",
        "told": "told",
        "next": "next",
        "next_until_passed": "next",
        "needs_room": "room",
        "items": "item",
        "use": "used",
        "stops": "stop",
        "bare": "bare",
        "at": "npc",
        "chat_room": "chat_room",
        "gives": "given",
        "turns": "turns",
        "tells": "spoken",
        # Of ``do: instance``.
        "create": "answer",
        "enter": "answer",
        "through": "npc",
    },
)
WHEN = Row(
    "no_quest quest quest_any has has_any lacks refined order map not_map zeny guess status not_status area areas timer"
    " hunted sold_out",
    inside={"region": "region", "heard": "spoken"},
)
ANSWER = Row("zh en ask ask_en nth skill times made", "note set source index with", {"by_turns": "answer"})
WISHES = {"prefer": "wish"}

# In every folder.
COMMON = {
    "when": WHEN,
    "step": STEP,
    "npc": Row("map x y name touch far elsewhere comes_out on_foot_from roams warps", "head unit speaker"),
    "answer": ANSWER,
    "input": Row("kind value ask ask_en free own_name shown guess in_turn", "how"),
    "told": Row("zh en order"),
    "spoken": SPOKEN,
    "next": Row(
        "order map job quest quest_any no_quest hunted at area keep one_by_one with",
        "has quest_done lacks mercenary",
        {"region": "region"},
    ),
    "region": Row("map x y"),
    "room": Row("slots weight"),
    "item": Row(
        "item count kill quest tally by_hand save_up", "name note how keep", {"from": "source", "shop": "shop"}
    ),
    "source": Row(
        "monster map x y start wearing few fly also chance_pct calls_by",
            "name amount level hp element chance_at_base55 lv"
    ),
    "shop": Row("map x y menu town market", "price note also name way npc zeny"),
    "used": Row("item"),
    "stop": Row("nearest_town stand pages", "route source", WALK | {"also": "npc"}),
    "bare": Row("hands weight keep bottles", inside={"kafra": "region"}),
    "chat_room": Row("name name_en map stand", "x y limit starts_with"),
    "given": Row("item count refine if", "name"),
    "turns": Row("status for_s"),
    "reward": Row("item if", "count note item_any"),
}

# ``trial_data``, by its ``kind``. What they mean stands in build_agent_jobs.py, at the function of that name.
WAIT = Row("box stand room map saves")
WISH = Row("skill hits level against alone")
TOUR = {
    "act": Row(
        "text speaks silent round strays treads picks item waits chat back order kills wait_s comes_s resumes_s near cells"
        " carries room",
        inside={"answers": "answer", "until": "until"},
    ),
    "until": Row("out at log no_log count after_s gone leaves"),
    "answer": Row(f"{ANSWER.read} built", ANSWER.notes, ANSWER.inside),
}
TRIALS: dict[str, dict[str, Row]] = {
    "errand": {
        "trial": Row("kind map start out guards sees", "limit_s", {"acts": "act"}),
        "act": Row(
            "use dismiss kill to near then gives speaks treads calls carries begun last cloaked text", inside=WISHES
        ),
        "wish": WISH,
    },
    "course": {
        "trial": Row("kind map out", inside={"waits": "wait", "rooms": "room"}),
        "wait": WAIT,
        "room": Row(
            "box start limit_s saves save_s avoid spawns waves round buffs hides",
            inside={
                "legs": "leg",
                "far": "far",
                "mana": "drink",
                "shields": "drink",
                "nook": "nook",
                "gems": "gem",
                **WISHES,
            },
        ),
        "leg": Row("to near clear hold_s guard"),
        "far": Row("cells from"),
        "drink": Row("item below against"),
        "nook": Row("to ice cells fire from", inside={"ring": "ring"}),
        "ring": Row("at cells"),
        "gem": Row("item against spread hits every_s keep ground at"),
        "wish": WISH,
    },
    "arena": {
        "trial": Row(
            "kind trap_boxes traps also_avoid",
            "never_kill never_kill_names legs to_switch to_exit",
            {
                "waiting": "waiting",
                "arena": "arena",
                "kill": "named",
                "targets": "target",
                "exit": "exit",
                "switch": "exit",
            },
        ),
        "waiting": Row("box saves", "arrive guide guide_touch"),
        "arena": Row("box limit_ms start", "reopen_ms"),
        "named": Row("name_zh name_en count"),
        "target": Row("at", "monster id looks_like hp decoys_within_2"),
        "exit": Row("at near", "touch"),
    },
    "dance": {
        "trial": Row("kind map stage start pass out squares half", inside={"waits": "wait", "dance": "beat"}),
        "wait": WAIT,
        "beat": Row("zh go before until", "say"),
    },
    "seek": {
        "trial": Row("kind map box places", inside={"kill": "named"}),
        "named": Row("name_zh name_en"),
    },
    "tour": {"trial": Row("kind map start kills never shuns stays", inside={"acts": "act"}), **TOUR},
    "maze": {
        "trial": Row("kind map script start links text kills never", inside={"opens": "answer", "acts": "act"}),
        **TOUR,
        "act": Row(f"{TOUR['act'].read} cell", inside=TOUR["act"].inside),
    },
    "harvest": {"trial": Row("kind map box item enough want again_s stand door status leave_s")},
    "ranger": {
        "trial": Row("kind map", inside={"waits": "wait", "rooms": "room"}),
        "wait": WAIT,
        "room": Row(
            "test box stand kill staff errand_s limit_s bombs papers potion way plants shoot flute eggs",
        ),
    },
}

JOB = {
    "file": Row(
        "job name from also ready like quest_ids script more_scripts leave never_sell player",
        "needs hard unsure state_rules optional_items",
        {"pre": "pre", "steps": "step", "reward": "reward", "via": "stop"},
    ),
    "pre": Row(
        "job_level base_level sex zeny fare_home slow not_reborn",
        "bring empty_handed equip free_slots note other skill_points",
        {"awaits": "awaited"},
    ),
    "awaited": Row("item count"),
    # A step that stands for those of ``parts/<name>.yaml``.
    "part": Row("part", inside={"when": "when"}),
}
PART = {"file": Row("script", inside={"steps": "step"})}
SKILL = {
    "file": Row(
        "skill name jobs first_job_level base_level until_base_level zeny script more_scripts", inside={"steps": "step"}
    ),
}
# ro_agent/gear_goals/crafts: a piece of gear that an NPC makes.
CRAFT = {
    "file": Row("name item zeny jobs base_level only_hunt script more_scripts", "note", {"steps": "step"}),
    "step": Row(f"{STEP.read} barter", STEP.notes, STEP.inside),
}
# ro_agent/gear_goals/exchanges: somebody who gives pieces for what quests bring.
EXCHANGE = {"file": Row("name script nearest_town base_level shops", "note", {"npc": "npc", "answers": "answer"})}
EDEN = {
    "file": Row(
        "name levels script more_scripts quest_ids join door exp weapons again never_sell zeny kind needs jobs"
        " jobs_only after"
        # Of a file with ``each``.
        " npc town",
        "repeat source note family way_min count hand_in_level",
        {
            "steps": "step",
            "reward": "reward",
            "finished": "spoken",
            "done": "done",
            "answers": "answer",
            "each": "each",
        },
    ),
    "done": Row("has carded quest"),
    "each": Row("visit visited land level until quest again exp", "map", {"answers": "answer"}),
    "when": Row(f"{WHEN.read} base_level mercenary", inside=WHEN.inside),
    "step": Row(f"{STEP.read} jobs jobs_only", STEP.notes, STEP.inside),
    "answer": Row(f"{ANSWER.read} jobs jobs_only plain has built", ANSWER.notes, ANSWER.inside),
}
# ro_agent/story_quests: a piece of a chapter, else as a course of the Eden Group.
STORY = EDEN | {
    "file": Row(f"{EDEN['file'].read} chapter opens gives", EDEN["file"].notes, EDEN["file"].inside),
}
EXP = {
    "file": Row(
        "family name script more_scripts way_min count npc town join door one_at_a_time hand_in_level by_words"
        " wear asks_from asks_level after fight_back",
        "job_exp_by_level",
        {
            "answers": "answer",
            "before": "step",
            "each": "each",
            "hand_in": "hand_in",
            "renew": "hand_in",
            "needs_room": "room",
        },
    ),
    "each": Row(
        "map at npc comes_out level until quest again exp exp_times exp_more count counts calls_by at_once way_min why_not"
        " town after roams wait_s well_pct",
        "gives exp_late hand_in_level",
        {"answers": "answer", "items": "item", "hand_in": "hand_in", "needs_room": "room"},
    ),
    "hand_in": Row("npc town", inside={"answers": "answer", "needs_room": "room"}),
    "step": Row(f"{STEP.read} door", STEP.notes, STEP.inside),
}
# By the folder. ``part``: job_quests/parts.
FOLDERS = {
    name: COMMON | rows
    for name, rows in (
        ("job", JOB),
        ("part", PART),
        ("eden", EDEN),
        ("story", STORY),
        ("exp", EXP),
        ("skill", SKILL),
        ("craft", CRAFT),
        ("exchange", EXCHANGE),
    )
}


def strange(folder: str, data: dict[str, Any]) -> list[str]:
    """The fields of a file that nobody knows, and where."""
    return [f"{where}: nobody reads {names}" for where, names in _strange(FOLDERS[folder], "file", data, "")]


def _strange(rows: dict[str, Row], kind: str, data: dict[str, Any], where: str) -> Iterator[tuple[str, list[str]]]:
    row = rows[kind]
    if names := sorted(str(name) for name in data if name not in row.names):
        yield where or "the file", names
    for name, inner in row.inside.items():
        value = data.get(name)
        # A list of numbers or a single one stands there in a short form.
        for number, one in enumerate(value if isinstance(value, list) else [value]):
            if isinstance(one, dict):
                place = f"{name} {number}" if isinstance(value, list) else name
                known = "part" if inner == "step" and "part" in one and "part" in rows else inner
                yield from _strange(rows, known, one, f"{where}, {place}" if where else place)
    if kind == "step" and (trial := data.get("trial_data")):
        if trial.get("kind") in TRIALS:
            yield from _strange(TRIALS[trial["kind"]], "trial", trial, f"{where}, trial_data")
        else:
            yield f"{where}, trial_data", [f"kind {trial.get('kind')}"]


def unknown_jobs(rows: Iterable[dict[str, Any]]) -> list[str]:
    """What ``jobs`` and ``jobs_only`` name that is no job."""
    known = {job.constant for job in JOBS} | NOVICES.keys()
    named = (name for row in rows for key in ("jobs", "jobs_only") for name in row.get(key, ()))
    return sorted({name for name in named if name not in known})


def with_job(names: list[str], alone: list[str]) -> list[int]:
    """The numbers of these jobs and of all that come after them; of ``alone`` only the jobs themselves."""
    ids = {number for job in JOBS if job.constant in alone for number in job.every}
    ids |= {number for name, number in NOVICES.items() if name in alone}
    for number in (number for job in JOBS for number in job.every):
        if {one.constant for one in line_of(number)} & set(names):
            ids.add(number)
    return sorted(ids)


def who_fits(rows: Iterable[dict[str, Any]]) -> tuple[list[int], list[str]]:
    """Who can go through all of these steps, and what is wrong with what they say of it. Nobody: all can."""
    named = [row for row in rows if "jobs" in row or "jobs_only" in row]
    wrong = [f"no job {name}" for name in unknown_jobs(named)]
    if not named:
        return [], wrong
    fits = set.intersection(*(set(with_job(row.get("jobs", []), row.get("jobs_only", []))) for row in named))
    # An empty list would let everybody go.
    return sorted(fits), wrong or ([] if fits else ["no job can go through all of its steps"])
