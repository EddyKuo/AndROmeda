"""Any quest of ro_agent/job_quests, played from its own file: whoever a step names has just the menus that the step
answers, wants what the step says one has, and goes on as ``next`` says. So this shows whether the steps of a file fit
together, and whether the agent gets through its trials; what the real script does is checked by the builder.

What lies outside of that is up to the file's own test: subclass ``CourseWorld`` or change it in ``change``."""

from __future__ import annotations

from collections.abc import Callable, Iterable
from dataclasses import dataclass, field, replace
from functools import partial
from pathlib import Path
from typing import Any, cast

from quest_world import PRESETS, warper
from ruamel.yaml import YAML

from ro_agent.behavior.job_quest.floor import Floor
from ro_agent.behavior.job_quest.progress import within
from ro_agent.behavior.keeping import Book
from ro_agent.behavior.planner import RulePlanner
from ro_agent.behavior.town.errands import KAFRAS
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.job_quests import JobQuest, QuestStep, When, read
from ro_agent.config.loader import FileProfileLoader
from ro_agent.engine.controller import Controller
from ro_agent.engine.ports import Command, CommandKind
from ro_agent.engine.types import (
    ActionKind,
    Cell,
    ChatRoom,
    Frame,
    GroundItem,
    HelperState,
    Intent,
    JsonValue,
    Mode,
    Quest,
    QuestObjective,
    RunState,
    SkillState,
    SkillTarget,
    TicketState,
)
from ro_agent.rules import job_tree
from ro_agent.rules.first_jobs import NOVICES
from ro_agent.rules.geometry import square_distance
from ro_agent.sources.mock import MockSink, MockSource
from ro_agent.sources.mock_scenarios import Scenario
from ro_agent.sources.mock_town import (
    ARROW,
    CATEGORIES,
    DEALER,
    FIELD,
    INDOORS,
    KAFRA,
    NAMES,
    RED_POTION,
    TOWN,
    WARPER,
    WEIGHTS,
    WING,
    Npc,
    Page,
    Script,
    TownWorld,
    kafra,
)
from ro_agent.sources.mock_town import standard as town_with_fields
from ro_agent.sources.mock_world import Monster, line

# A quest for a hundred asks here for so many: the monsters are few, and the hunt is the same.
MOST_KILLS = 20
# Whoever hunts at level 200 wants some with him.
FLY_WING = 601

FILES = Path(__file__).parents[3] / "job_quests"


def load(file: str) -> dict[str, Any]:
    return YAML(typ="safe").load((FILES / f"{file}.yaml").read_text(encoding="utf-8")) or {}


def of_part(step: dict[str, Any]) -> list[dict[str, Any]]:
    """``part``: steps that several quests share."""
    if "part" not in step:
        return [step]
    return [each | {"when": step["when"] | each["when"]} for each in load(f"parts/{step['part']}")["steps"]]


def read_file(file: str) -> dict[str, Any]:
    found = load(file)
    if "steps" in found:
        found["steps"] = [each for step in found["steps"] for each in of_part(step)]
    if "like" in found:
        base = read_file(found["like"])
        for step in base["steps"]:
            if (step.get("next") or {}).get("job") == base["job"]:
                step["next"] = {"job": found["job"]}
        found = base | found | {"pre": base.get("pre", {}) | found.get("pre", {})}
    return found


# On the last cell of a way for so long, and one is carried on, as if ``hold_s`` were over.
DOOR_MS = 1_000
HOLD_MS = 5_000

# A quest for a thousand is done here after so many.

PLAN = """
mode: active
home: 普隆德拉
server_features: {{ tw_warper: true }}
lock_map: {{ map: prt_fild08, waypoints: [[155, 190], [175, 180]] }}
job_change: [{{ to: {job} }}]
safety: {{ on_death: respawn, keep_going: true }}
"""


@dataclass
class CourseWorld(TownWorld):
    """Set ``file`` and ``variant`` before it is used (see ``Run``)."""

    file: str = ""
    # Which one of several quests (``next: {quest_any: …}``) is given out.
    variant: int = 0
    # So many times the first trial throws us out.
    unlucky: int = 0
    # Of several quests one of these is given out, whatever ``variant`` says.
    choose: frozenset[int] = frozenset()
    in_room: bool = False
    # Trials: how many began, and how each ended.
    entered: int = 0
    ended: list[str] = field(default_factory=list)
    # Where we are among steps that the quest log does not tell apart (``When.orders``): a variable of the server's.
    order: int = 0
    # What was picked or typed, in order.
    said: list[str | int] = field(default_factory=list)
    # Of a step with several people: how many have been spoken to.
    stops_done: int = 0
    # Of a trial of errands: which one is next, and the helper that a scroll has called.
    act: int = 0
    helper: HelperState | None = None
    # By the map: where the free warper sets us down.
    set_down: dict[str, tuple[int, int]] = field(default_factory=dict)

    def open_file(self, file: str) -> None:
        self.file = file
        self.raw = read_file(file)
        self.quest: JobQuest = read(PRESETS)[job_name(self.raw)]
        self.trial: int | None = None
        self.room, self.since_ms, self.there_ms = 0, 0, None
        # Which of the things a step ``tells`` it was.
        self.told = ""
        self.waves: list[list[list[int]]] = []
        # Where we came in, how often the warp there has been taken, and whom we have walked into.
        self.came: Cell = (0, 0)
        self.warped = 0
        self.touching: tuple[str, int, int] | None = None
        # Quests given out where each comes once (``next: {quest_any: …, one_by_one: true}``).
        self.dealt: set[int] = set()
        # Whoever is on this step has just seen to it that what he looks for is there.
        self.sought: int | None = None
        self.cursed = False

    # --- which step it is ---

    def step_now(self, npc: Npc | None = None) -> int | None:
        """As the server would have it: the first step that holds here, for that person."""
        for at, step in enumerate(self.quest.steps):
            people = people_of(step)
            talks = step.do == "talk" or step.kind == "harvest"
            if npc is not None and (not talks or (npc.map, *npc.cell) not in people):
                continue
            if self._holds(step.when, anywhere=npc is not None):
                return at
        return None

    def _holds(self, when: When, *, anywhere: bool = False) -> bool:
        numbers = {quest.quest_id for quest in self.quests}
        here, cell = self.me.map, self.me.cell
        return (
            not (when.no_quest and numbers)
            and (not when.quests or bool(numbers & set(when.quests)))
            and (not when.hunted or all(q.complete for q in self.quests if q.quest_id in when.quests))
            and (not when.orders or self.order in when.orders)
            and (anywhere or not when.map or here == when.map)
            and (not when.heard or self.told in when.heard)
            and (not when.not_map or here != when.not_map)
            and (anywhere or not when.areas or (cell is not None and any(within(area, cell) for area in when.areas)))
            and (not when.timer or (self.time_left(when.quests) > 0) == (when.timer == "running"))
            and all(self.has(item) >= amount for item, amount in when.has)
            and (not when.has_any or any(self.has(item) >= amount for item, amount in when.has_any))
            and all(self.has(item) < amount for item, amount in when.lacks)
            and all(any(i.item_id == n and (i.refine or 0) >= at for i in self.bag) for n, at in when.refined)
            and (self.me.zeny or 0) >= when.zeny
            # What the agent has learnt about a shop is nothing that the server knows.
            and (anywhere or not when.sold_out)
            and (not when.status or when.status in (self.me.statuses or ()))
            and (not when.not_status or when.not_status not in (self.me.statuses or ()))
        )

    def time_left(self, numbers: Iterable[int]) -> int:
        ends = [q.ends_at_ms - self.now_ms for q in self.quests if q.quest_id in numbers and q.ends_at_ms is not None]
        return max(0, *ends, 0)

    def go_on(self, at: int) -> None:
        """What the file says is different after this step."""
        raw = self.raw["steps"][at]
        then = self.then(at)
        self.order = then.get("order", self.order)
        self.stops_done = 0
        if raw["do"] == "talk" and raw.get("takes", True):
            for item, amount in (raw["when"].get("has") or {}).items():
                self._take(item, min(amount, self.has(item)))
        for given in raw.get("gives") or ():
            if not given.get("if"):
                self.give(given["item"], given.get("count", 1))
        if turns := raw.get("turns"):
            on = tuple(sorted({*(self.me.statuses or ()), turns["status"]}))
            ends = self.me.status_ends_at_ms | {turns["status"]: self.now_ms + 1_000 * turns["for_s"]}
            self.me = replace(self.me, statuses=on, status_ends_at_ms=ends)
        if then.get("no_quest"):
            self.quests = []
        for given in raw.get("gives") or ():
            if "refine" in given:
                self.bag = [replace(i, refine=given["refine"]) if i.item_id == given["item"] else i for i in self.bag]
        numbers = [then["quest"]] if "quest" in then else list(then.get("quest_any") or ())
        if then.get("one_by_one"):
            numbers = [number for number in numbers if number not in self.dealt][:1]
            self.dealt.update(numbers)
        if numbers:
            chosen = [number for number in numbers if number in self.choose]
            entry = self.entry(chosen[0] if chosen else numbers[self.variant % len(numbers)])
            others = [self.entry(number) for number in then.get("with") or ()]
            self.quests = [*(self.quests if then.get("keep") else ()), entry, *others]
        if number := then.get("hunted"):
            self.quests = [Quest(number, "轉職", True)]
        if then.get("no_quest"):
            self.quests = []
        if "job" in then:
            self.quests = []
            self.me = replace(self.me, job_id=min(self.quest.ids), job_level=1, job_name=self.quest.name)
        region = then.get("region") or {}
        if place := region.get("map") or then.get("map"):
            self.enter(place, self._landing(place, then, region), expected=False)
        elif numbers and self.me.map and self.me.cell:
            # Somebody on the hunting ground itself may send us hunting.
            self._prey(self.me.map, self.me.cell)

    def entry(self, number: int, killed: int = 0) -> Quest:
        """In the quest log, with what it counts."""
        preys = (item for step in self.quest.steps for item in step.items if item.quest == number)
        most = ((item, min(item.count, MOST_KILLS)) for item in list(preys)[:1])
        goals = tuple(QuestObjective(min(killed, need), need, item.item) for item, need in most)
        done = bool(goals) and all(goal.count >= goal.need for goal in goals)
        timed = any(step.when.timer and number in step.when.quests for step in self.quest.steps)
        # Ten minutes to hunt in, as the wanderers have; where one only waits, not for long.
        ends = self.now_ms + (600_000 if goals else 3_000) if timed else None
        return Quest(number, "轉職", done, goals, ends)

    def then(self, at: int) -> dict[str, Any]:
        """``next``; and ``next_until_passed`` as long as no trial has been passed."""
        raw = self.raw["steps"][at]
        first = None if "passed" in self.ended else raw.get("next_until_passed")
        return cast(dict[str, Any], first or raw.get("next") or {})

    def tells(self, at: int) -> str:
        """What the quest log does not show."""
        words = [part["zh"] for part in self.raw["steps"][at].get("tells") or ()]
        if words and self.told not in words:
            self.told = words[self.variant // 2 % len(words)]
        return self.told if words else ""

    def _landing(self, place: str, then: dict[str, Any], region: dict[str, Any]) -> Cell:
        """Where one is set down: as written, else where the trial there begins."""
        if "at" in then:
            return then["at"][0], then["at"][1]
        numbers = {quest.quest_id for quest in self.quests}
        for step in self.quest.steps:
            if step.do == "trial" and step.when.map == place and numbers & set(step.when.quests):
                waits, rooms = waits_of(step), step.trial.get("rooms")
                if waits:
                    return waits[0]["stand"][0] + 3, waits[0]["stand"][1]
                if rooms:
                    return rooms[0]["start"][0], rooms[0]["start"][1]
        area = then.get("area")
        if region:
            return region["x"][0] + 1, region["y"][0] + 1
        if area:
            return area[0] + 1, area[1] + 1
        npc = next((npc for npc in self.npcs if npc.map == place), None)
        return (100, 100) if npc is None else (npc.cell[0] + 3, npc.cell[1])

    # --- trials ---

    def begin_arena(self, at: int) -> None:
        self.entered += 1
        trial, raw = self.quest.steps[at].trial, self.raw["steps"][at]["trial_data"]
        self.enter(trial["map"], tuple(raw["arena"]["start"]), expected=False)
        self.trial, self.room, self.since_ms, self.there_ms = at, 0, self.now_ms, None
        self.respawn = False
        self.monsters, self._graves, self.fallen = [], [], 0
        for n, (x, y) in enumerate(trial["arena"]["seen_at"]):
            self.add(Monster(800 + n, 1002, trial["arena"]["kill"][0], (x, y), hp=60, bite=(0, 0)))
            self.add(Monster(820 + n, 1002, "波利", (x + 1, y), hp=60, bite=(1, 3)))

    def _in_the_arena(self, at: int, step: QuestStep, cell: Cell) -> None:
        arena, enough = step.trial["arena"], self.fallen >= step.trial["arena"]["count"]
        x, y, near = arena["then"][-1]
        if enough and square_distance(cell, (x, y)) <= near:
            self.ended.append("passed")
            self.trial = None
            self.go_on(at)
        elif not enough and Floor.of(arena["floor"]).kind(cell) == "x":
            self.fail("trap")
        elif self.unlucky and self.now_ms - self.since_ms > 1_000:
            self.unlucky -= 1
            self.fail("unlucky")
        elif not enough and self.now_ms - self.since_ms > arena["limit_ms"]:
            self.fail("time")

    def begin_trial(self, at: int, room: int = 0) -> None:
        if self.quest.steps[at].kind == "arena":
            self.begin_arena(at)
            return
        if self.quest.steps[at].kind == "dance":
            self.entered += 1
            self.enter(self.quest.steps[at].trial["map"], tuple(self._dance(at)["start"]), expected=False)
            self.trial, self.since_ms, self.respawn = at, self.now_ms, False
            self.monsters, self._graves = [], []
            return
        if self.quest.steps[at].kind == "errand":
            self.entered += 1
            trial = self.quest.steps[at].trial
            self.enter(trial["map"], tuple(trial["start"]), expected=False)
            self.trial, self.since_ms, self.respawn = at, self.now_ms, False
            self.monsters, self._graves, self.npcs = [], [], [npc for npc in self.npcs if npc.unit_id < 900]
            self._next_act(0)
            return
        rooms = self.quest.steps[at].trial["rooms"]
        if room >= len(rooms):
            self.ended.append("passed")
            self.trial = None
            self.monsters = []
            self.go_on(at)
            return
        trial = self.quest.steps[at].trial
        if not room:
            self.entered += 1
        self.enter(self.quest.steps[at].trial["map"], tuple(rooms[room]["start"]), expected=False)
        # The waiting room may be on another map, and then it is another step with the same trial.
        at = next((n for n, step in enumerate(self.quest.steps) if step.trial == trial and self._holds(step.when)), at)
        self.trial, self.room, self.since_ms, self.there_ms = at, room, self.now_ms, None
        self.respawn = False
        self.monsters, self._graves = [], []
        raw = self.raw["steps"][at]["trial_data"]["rooms"][room]
        self.waves = list(raw.get("waves") or ())
        self._come_up(raw.get("spawns") or ())

    def _come_up(self, spawns: Iterable[list[int]]) -> None:
        for n, (mob, x, y) in enumerate(spawns, start=50 * len(self.waves)):
            self.add(Monster(800 + n, mob, f"怪{mob}", (x, y), hp=60, bite=(1, 3)))

    def fail(self, why: str) -> None:
        """Out, with the quest as it was."""
        self.ended.append(why)
        assert self.trial is not None
        waits = waits_of(self.quest.steps[self.trial])
        place = self.quest.steps[self.trial].trial["map"]
        out = self.raw["steps"][self.trial]["trial_data"].get("out")
        self.trial = None
        if out:
            self.enter(out[0], (out[1], out[2]), expected=False)
        elif waits:
            self.enter(place, (waits[0]["stand"][0] + 3, waits[0]["stand"][1]), expected=False)
        else:
            self.enter(*self.save_point, expected=False)

    def advance(self, tick_ms: int) -> None:
        super().advance(tick_ms)
        cell = self.me.cell
        if self.me.alive is not True or cell is None:
            return
        if self._walked_into(cell):
            return
        at = self.step_now()
        step = None if at is None else self.quest.steps[at]
        if step is None or at is None:
            return
        if step.kind == "harvest" and self.me.map == step.trial["map"]:
            d = step.trial["harvest"]
            if self.has(d["item"]) >= d["enough"] and square_distance(cell, tuple(d["door"])) <= step.reach:
                self.ground = []
                self.go_on(at)
            return
        if step.kind == "seek" and self.me.map == step.trial["map"] and self.sought != at:
            d = step.trial["seek"]
            self.sought, self.respawn, (x, y) = at, False, d["places"][3]
            self.add(Monster(900, 1002, d["names"][1], (x, y), hp=60, bite=(0, 0)))
            self.add(Monster(901, 1002, "Clan Secrets", (x + 1, y), hp=60, bite=(0, 0)))
        if step.kind not in ("course", "arena", "dance", "errand"):
            return
        waits = waits_of(step)
        if self.me.map not in {step.trial["map"], *(wait.get("map") for wait in waits)}:
            return
        if self.trial is None:
            if self.in_room or not waits:
                self.begin_trial(at)
            return
        if self.trial != at:
            return
        if step.kind == "arena":
            self._in_the_arena(at, step, cell)
            return
        if step.kind == "dance":
            self._judge(at, cell)
            return
        if step.kind == "errand":
            self._run_errands(at, cell)
            return
        room, raw = step.trial["rooms"][self.room], self.raw["steps"][at]["trial_data"]["rooms"][self.room]
        if not within(tuple(room["box"]), cell):
            self.fail("outside")
        elif any(within((a, b, c, d), cell) for a, b, c, d in raw.get("avoid") or ()):
            self.fail("trap")
        elif self.unlucky and self.now_ms - self.since_ms > 1_000:
            self.unlucky -= 1
            self.fail("unlucky")
        elif self.now_ms - self.since_ms > room.get("limit_ms", 3_600_000):
            self.fail("time")
        else:
            self._at_the_door(at, room, cell)

    # --- errands ---

    def _acts(self) -> list[dict[str, Any]]:
        assert self.trial is not None
        found: list[dict[str, Any]] = self.quest.steps[self.trial].trial["acts"]
        return found

    def _next_act(self, number: int) -> None:
        """What stands ready for it: the scroll, the monster, or whoever comes out once that has fallen."""
        self.act = number
        act = self._acts()[number]
        if "use" in act and not self.has(act["use"]):
            self.give(act["use"], 1)
        elif "kill" in act and not self.monsters:
            x, y = act.get("then") or act["to"]
            self._come_up([[mob, x, y] for mob in act["kill"]])
        elif act.get("speaks"):
            place = self.quest.steps[self.trial or 0].trial["map"]
            self.npcs.append(Npc(900 + number, "目標", place, tuple(act["to"]), listener))

    def _run_errands(self, at: int, cell: Cell) -> None:
        act = self._acts()[self.act]
        if self.unlucky and self.now_ms - self.since_ms > 1_000:
            self.unlucky -= 1
            self.fail("unlucky")
        elif act.get("treads") and square_distance(cell, tuple(act["to"])) <= act["near"]:
            if self._page is None:
                self._stand_still("NoPath: the server does not walk there", state=TicketState.REJECTED)
                self.talk_to(Npc(990, "目標", self.quest.steps[at].trial["map"], tuple(act["to"]), listener))
        elif "kill" in act and "then" not in act and not self.monsters:
            self._next_act(self.act + 1)
        elif "kill" in act and not self.monsters:
            place, (x, y) = self.quest.steps[at].trial["map"], act["then"]
            self.npcs.append(Npc(900 + self.act, "女神", place, (x, y), listener))
            self._next_act(self.act + 1)
        elif act.get("last") and not act.get("speaks") and square_distance(cell, tuple(act["to"])) <= act["near"]:
            self.ended.append("passed")
            self.trial, self.helper = None, None
            self.go_on(at)
        elif not {"use", "dismiss", "kill", "gives", "speaks", "treads", "last"} & set(act) and (
            square_distance(cell, tuple(act["to"])) <= act["near"]
        ):
            self._next_act(self.act + 1)

    def _dance(self, at: int) -> dict[str, Any]:
        found: dict[str, Any] = self.raw["steps"][at]["trial_data"]
        return found

    def _judge(self, at: int, cell: Cell) -> None:
        """From ``before`` to ``until`` whoever is on another square is thrown out; at the end one has to be in the
        middle row."""
        d, danced = self._dance(at), self.now_ms - self.since_ms
        for beat in d["dance"]:
            apart = square_distance(cell, tuple(d["squares"][beat["go"]]))
            if beat["before"] <= danced < beat["until"] and apart > d["half"]:
                self.fail("step")
                return
        if self.unlucky and danced > 1_000:
            self.unlucky -= 1
            self.fail("unlucky")
        elif danced >= d["dance"][-1]["until"]:
            if not within(tuple(d["pass"]), cell):
                self.fail("side")
                return
            self.ended.append("passed")
            self.trial = None
            self.go_on(at)
            self.enter(d["out"][0], (d["out"][1], d["out"][2]), expected=False)

    def _walked_into(self, cell: Cell) -> bool:
        """A warp, which may have to be taken more than once (``repeat``), or somebody who speaks up himself."""
        found = [
            (at, step, npc)
            for at, step in enumerate(self.quest.steps)
            if (step.do == "warp" or (step.do == "talk" and step.touch)) and self._holds(step.when, anywhere=False)
            for npc in people_of(step)
            if npc[0] == self.me.map and square_distance(cell, (npc[1], npc[2])) <= step.reach
        ]
        at, step, near = found[0] if found else (0, None, None)
        before, self.touching = self.touching, near
        if step is None or near is None or near == before:
            return False
        if step.do == "talk":
            if self._page is None:
                self._stand_still("NoPath: the server does not walk there", state=TicketState.REJECTED)
                self.talk_to(next(npc for npc in self.npcs if (npc.map, *npc.cell) == near))
            return True
        self.warped += 1
        if self.warped < self.raw["steps"][at].get("repeat", 1):
            self.enter(near[0], self.came, expected=False)
        else:
            self.go_on(at)
        return True

    def _at_the_door(self, at: int, room: dict[str, Any], cell: Cell) -> None:
        legs, wanted = room["legs"], [m for m in self.monsters if self._is_wanted(room, m)]
        # Whoever only holds a place does not go after the others.
        killed = not any(leg["clear"] for leg in legs) or not wanted or "guard" in legs[-1]
        if killed and self.waves:
            self._come_up(self.waves.pop(0))
            return
        last = legs[-1]
        # Where nobody has to go to a door it is enough that all are dead.
        there = room.get("round") or square_distance(cell, tuple(last["to"])) <= last["near"]
        if not there or not killed:
            self.there_ms = None
            return
        self.there_ms = self.now_ms if self.there_ms is None else self.there_ms
        if self.now_ms - self.there_ms >= (HOLD_MS if "hold_ms" in last else DOOR_MS):
            self.begin_trial(at, self.room + 1)

    def _hit(self, monster: Monster, damage: int) -> None:
        super()._hit(monster, damage)
        if monster.hp > 0:
            return
        if self.sought is not None and monster.name in self.quest.steps[self.sought].trial["seek"]["names"]:
            self.go_on(self.sought)
        self.quests = [
            # Fifty of them are no more of a test than three.
            replace(
                self.entry(quest.quest_id, quest.objectives[0].count + max(1, quest.objectives[0].need // 3)),
                ends_at_ms=quest.ends_at_ms,
            )
            if any(goal.monster_id == monster.class_id for goal in quest.objectives)
            else quest
            for quest in self.quests
        ]
        if self.trial is None:
            if any(monster.class_id == item.item and item.quest for step in self.quest.steps for item in step.items):
                self.add(replace(monster, unit_id=monster.unit_id + 1, hp=60, angry=False))
            return
        if self.quest.steps[self.trial].kind == "arena":
            arena = self.quest.steps[self.trial].trial["arena"]
            if monster.name != arena["kill"][0]:
                self.fail("wrong")
                return
            self.fallen += 1
            if self.fallen >= arena["count"]:
                self.monsters = []
            return
        if self.quest.steps[self.trial].kind == "errand":
            return
        if not self._is_wanted(self.quest.steps[self.trial].trial["rooms"][self.room], monster):
            self.fail("wrong")

    @staticmethod
    def _is_wanted(room: dict[str, Any], monster: Monster) -> bool:
        return any(leg["clear"] == "all" or monster.class_id in (leg["clear"] or ()) for leg in room["legs"])

    # --- maps, orders, what is seen ---

    def enter(self, name: str, cell: Cell, *, expected: bool) -> None:
        super().enter(name, cell, expected=expected)
        self.in_room, self.touching = False, None
        if cell != self.came:
            self.came, self.warped = cell, 0
        self._prey(name, cell)

    def _prey(self, name: str, cell: Cell) -> None:
        """What a quest wants dead comes up where we are."""
        for item in (item for step in self.quest.steps for item in step.items):
            if any(quest.quest_id == item.quest for quest in self.quests) and name in {p.map for p in item.places}:
                self.add(Monster(900, item.item, item.name, (cell[0] + 5, cell[1]), hp=60, bite=(1, 3)))

    def _walk_to(self, goal: Cell) -> None:
        """Round two sides in a waiting area: straight across may lie what only looks like the same room."""
        super()._walk_to(goal)
        step, cell = self.step_now(), self.me.cell
        waits = () if step is None else self.quest.steps[step].trial.get("waits") or ()
        if cell is not None and self.trial is None and any(within(tuple(wait["box"]), cell) for wait in waits):
            corner = cell[0], goal[1]
            self._path = [*line(cell, corner), *line(corner, goal)]

    def _route(self, goal: str) -> list[tuple[str, Cell]] | None:
        way = super()._route(goal)
        # Nobody has to write down how the maps of a quest hang together: the builder has looked.
        if way is not None:
            return way
        # Of a map that is several houses the way leads into the one where somebody is waiting.
        step = self.step_now()
        doors = () if step is None or not self.quest.steps[step].rooms else self.quest.steps[step].npcs
        return [(goal, next(((x + 3, y) for name, x, y in doors if name == goal), (100, 100)))]

    def _why_refused(self, intent: Intent) -> str | None:
        if refused := super()._why_refused(intent):
            return refused
        if intent.kind is ActionKind.ROOM_ENTER and (self.in_room or not self._rooms()):
            return "TargetLost: no NPC in sight keeps this room"
        if intent.kind in (ActionKind.DIALOG_NUMBER, ActionKind.DIALOG_TEXT):
            if self._page is None or intent.args.get("step") != self._step:
                return "StaleStep"
        if self.in_room and intent.kind in (ActionKind.MOVE_TO, ActionKind.ATTACK):
            return "Busy: in a chat room"
        return None

    def _wear(self, index: int) -> None:
        """What a talk asks for goes where nothing else is worn."""
        item = next((item for item in self.bag if item.index == index), None)
        if item is None or not any(item.item_id in step.wear for step in self.quest.steps):
            super()._wear(index)
            return
        self.bag = [replace(it, equipped=True) if it.index == index else it for it in self.bag]

    def wears(self, item_id: int) -> bool:
        return any(item.item_id == item_id and item.equipped for item in self.bag)

    def _carry_out(self, kind: ActionKind, args: dict[str, JsonValue]) -> bool:
        at = self.step_now()
        step = None if at is None else self.quest.steps[at]
        act = self._acts()[self.act] if self.trial is not None and step and step.kind == "errand" else {}
        match kind:
            case ActionKind.UNEQUIP:
                self.bag = [replace(it, equipped=False) if it.index == args["index"] else it for it in self.bag]
            case ActionKind.USE_ITEM if act.get("use") == args["item_id"]:
                self._take(act["use"], 1)
                self.helper = HelperState("70", "傭兵", hp=5_500, max_hp=5_500, alive=True)
                self._next_act(self.act + 1)
            case ActionKind.MERCENARY_DISMISS:
                self.helper = None
                if "dismiss" in act:
                    self._next_act(self.act + 1)
            case ActionKind.CAST_UNIT | ActionKind.CAST_GROUND if step and step.do == "cast":
                assert at is not None and args["skill_id"] == step.skill and self.me.cell == step.npcs[0][1:]
                for item, amount in self.raw["steps"][at]["when"].get("has", {}).items():
                    self._take(item, amount)
                self.go_on(at)
            case ActionKind.ROOM_ENTER:
                self.in_room = True
            case ActionKind.DIALOG_NUMBER | ActionKind.DIALOG_TEXT:
                self._turn(cast(int, args["value" if kind is ActionKind.DIALOG_NUMBER else "text"]))
            case _:
                return super()._carry_out(kind, args)
        self.done.append((kind, dict(args)))
        return True

    def _rooms(self) -> tuple[ChatRoom, ...]:
        """The waiting rooms in sight."""
        cell = self.me.cell
        waits = [
            (at, wait)
            for at, step in enumerate(self.quest.steps)
            for wait in waits_of(step)
            if self.me.map == wait.get("map", step.trial["map"])
        ]
        return tuple(
            ChatRoom(70 + at, wait["room"][0], 0, 20)
            for at, wait in waits
            if cell is not None and within(tuple(wait["box"]), cell)
        )

    def frame(self, index: int) -> Frame:
        seen = super().frame(index)
        me = replace(seen.self, attack_target=self._attacking)
        return replace(seen, rooms=self._rooms(), in_room=self.in_room, self=me, mercenary=self.helper)


def waits_of(step: QuestStep) -> list[dict[str, Any]]:
    """The waiting rooms of a trial; an arena has one."""
    return [step.trial["wait"]] if step.kind == "arena" else list(step.trial.get("waits") or ())


def people_of(step: QuestStep) -> list[tuple[str, int, int]]:
    """Everybody this step speaks to, the signs of its board too."""
    signs = [(step.npcs[0][0], x, y) for *_, x, y, _off_x, _off_y in step.signs]
    return signs or [place for one in (step, *step.stops) for place in one.npcs]


def listener(world: TownWorld) -> Script:
    """Of a trial of errands: whoever comes out when the monster has fallen. With a helper he does not speak to us,
    if that is what the file says."""
    assert isinstance(world, CourseWorld)
    act = world._acts()[world.act]
    if "calls" in act or "carries" in act or act.get("speaks"):
        yield from _target(world, act)
        return
    if "gives" not in act:
        yield Page("close", "你先把傭兵送走。")
        return
    yield Page("next", "做得好。")
    yield Page("close", "拿去吧。")
    world.give(act["gives"], 1)
    world.npcs = [npc for npc in world.npcs if npc.unit_id < 900]
    world._next_act(world.act + 1)


def person(npc_cell: tuple[str, int, int], world: TownWorld) -> Script:
    """Asks what the step has an answer for, the right answer second."""
    assert isinstance(world, CourseWorld)
    at = world.step_now(Npc(0, "", npc_cell[0], (npc_cell[1], npc_cell[2])))
    # Whoever knows how far we are says it, also when it is not his turn.
    says = {told.order: told.zh for step in world.quest.steps if npc_cell in step.npcs for told in step.told}
    if at is None and world.order in says:
        yield Page("close", f"……{says[world.order]}。")
        return
    if at is None:
        yield Page("close", "現在沒有事要找你。")
        return
    whole = step = world.quest.steps[at]
    if whole.stops:
        # Whoever is told something twice does not mind, but nobody can be left out.
        met = next(n for n, stop in enumerate(whole.stops) if npc_cell in stop.npcs)
        if met > world.stops_done:
            yield Page("close", "你先去問別人。")
            return
        step = whole.stops[met]
    if step.signs:
        # A one on every throw, from square to square to the last.
        yield Page("menu", "骰子？", ("再見", step.answers[-1].zh, "不知道"))
        yield Page("close", "走吧。")
        cursed = Quest(step.when.quests[-1], "詛咒", False, (), world.now_ms + 120_000)
        if (
            waits := next((q for q in world.quests if q.quest_id == cursed.quest_id), None)
        ) is None and not world.cursed:
            # The first sign keeps us for two minutes, and has to be stepped on once more.
            world.cursed, world.quests = True, [*world.quests, cursed]
            return
        if waits is not None and (waits.ends_at_ms or 0) > world.now_ms:
            raise AssertionError("stepped on the sign while it was cursed")
        world.quests = [q for q in world.quests if q is not waits]
        square = 1 + next(n for n, sign in enumerate(step.signs) if (sign[4], sign[5]) == npc_cell[1:])
        if square == len(step.signs):
            world.go_on(at)
        else:
            x1, y1, x2, y2, *sign, _off_x, _off_y = step.signs[square]
            far = max(
                ((x, y) for x in (x1, x2) for y in (y1, y2)), key=lambda c: square_distance(c, (sign[0], sign[1]))
            )
            world.enter(npc_cell[0], far, expected=False)
        return
    if whole.on_foot and world.me.mounts:
        yield Page("close", "請先下坐騎。")
        return
    if not all(world.wears(item) for item in step.wear) or any(world.wears(item) for item in step.take_off):
        yield Page("close", "你沒有戴好。")
        return
    yield Page("next", f"你好。{world.tells(at)}")
    learnt = {0, *(skill.skill_id for skill in world.skills)}
    for answer in (answer for answer in step.answers if answer.skill in learnt):
        text = f"{answer.ask or answer.ask_en}？"
        yield Page("next", text)
        if (yield Page("menu", text, ("再見", answer.zh, "不知道"))) != 1:
            yield Page("close", "那就算了。")
            return
        world.said.append(answer.zh)
    for entry in step.inputs:
        text = f"{entry.ask or entry.ask_en}"
        kind = "number" if isinstance(entry.value, int) else "text"
        given: int | str | None = yield Page(kind, text)
        if given != entry.value:
            yield Page("close", "不對。")
            return
        world.said.append(given)
    if whole.kind == "harvest":
        d = whole.trial["harvest"]
        for n in range(8):
            cell = d["stand"][0] - n, d["stand"][1]
            world.ground += [
                GroundItem(f"drop:{world.now_ms}:{n}:{item}", item, cell, 1, d["name"], True, "material", 1)
                for item in (d["item"], RED_POTION)
            ]
        yield Page("close", "開動了。")
        return
    if whole.stops:
        world.stops_done = max(world.stops_done, met + 1)
        if met + 1 < len(whole.stops):
            yield Page("close", "再去問下一位。")
            return
    # The quest log changes while the last page is still open, unless one is taken elsewhere.
    if "map" in (then := world.then(at)) or "region" in then:
        yield Page("close", "走吧。")
        world.go_on(at)
    else:
        world.go_on(at)
        yield Page("close", says.get(world.order, "好了。"))


def carrier(world: TownWorld) -> Script:
    """Whoever brings one home from where no way leads out; the save point goes along."""
    assert isinstance(world, CourseWorld) and world.quest.leave is not None
    if world.me.job_id not in world.quest.ids:
        yield from person(world.quest.leave.npc, world)
        return
    towns = world.quest.leave.towns
    yield Page("next", "要去哪裡？")
    picked = yield Page("menu", "要去哪裡？", tuple(answer.zh for _, answer in towns))
    assert isinstance(picked, int)
    yield Page("close", "一路順風。")
    world.said.append(towns[picked][1].zh)
    world.enter(towns[picked][0], (155, 180), expected=False)


def _kind(item_id: int) -> str | None:
    """As the game numbers them: gear that is not known for gear would leave the storage and go back for ever."""
    if 1750 <= item_id < 1800:
        return "ammo"
    return "equipment" if 1100 <= item_id < 3000 or 5000 <= item_id < 6000 else None


def standard(world: TownWorld, file: str, variant: int = 0, *, bring: bool = True) -> None:
    """In the field, at the level for it. ``bring``: with all that the way of this variant asks for."""
    assert isinstance(world, CourseWorld)
    world.open_file(file)
    world.variant = variant
    town_with_fields(world)
    quest = world.quest
    wanted = {item.item: item for step in quest.steps for item in step.items if not item.quest}
    asked = {item for step in quest.steps for item, _ in (*step.when.has, *step.when.has_any, *step.when.lacks)}
    given = {row["item"] for step in world.raw["steps"] for row in step.get("gives") or ()}
    given |= {row["item"] for row in world.raw.get("reward") or () if "item" in row}
    for number in (*wanted, *asked, *given, *quest.keep):
        NAMES.setdefault(number, wanted[number].name if number in wanted else f"物品{number}")
        WEIGHTS.setdefault(number, 1)
        if (kind := _kind(number)) is not None:
            CATEGORIES.setdefault(number, kind)
    for table, value in ((NAMES, "蒼蠅翅膀"), (WEIGHTS, 50), (CATEGORIES, "usable")):
        cast(dict[int, Any], table).setdefault(FLY_WING, value)
    world.prices |= {WING: 300, FLY_WING: 60}
    world.npcs = [
        Npc(KAFRA, "卡普拉 職員", TOWN, (152, 326), kafra),
        Npc(KAFRA + 5_000, "卡普拉 職員", TOWN, (151, 29), kafra),
        Npc(DEALER, "道具商人", INDOORS, (126, 76), shop=True, sells=frozenset({WING, FLY_WING, RED_POTION})),
        Npc(WARPER, "免費傳送師", FIELD, (166, 372), warper),
    ]
    beside = dict.fromkeys(step.bare.kafra for step in quest.steps if step.bare and step.bare.kafra)
    for n, (place, x, y) in enumerate(beside):
        world.npcs.append(Npc(590 + n, "卡普拉 職員", place, (x, y), kafra))
    # The last one of them is the gate.
    others = [cell for cell in KAFRAS[TOWN][:-1] if cell != (152, 326)]
    world.npcs += [Npc(580 + n, "卡普拉 職員", TOWN, cell, kafra) for n, cell in enumerate(others)]
    talks = [one for step in quest.steps if step.do == "talk" or step.kind == "harvest" for one in (step, *step.stops)]
    # The warper sets us down in a room from where one walks there.
    world.set_down = {step.town: step.rooms[0][:2] for step in talks if step.rooms and step.town == step.npcs[0][0]}
    people = dict.fromkeys(npc for step in talks for npc in people_of(step))
    for n, (place, x, y) in enumerate(people):
        world.npcs.append(Npc(600 + n, f"人{n}", place, (x, y), partial(person, (place, x, y))))
    if quest.leave is not None:
        place, x, y = quest.leave.npc
        # He may be the one who has changed our job.
        world.npcs = [npc for npc in world.npcs if (npc.map, npc.cell) != (place, (x, y))]
        world.npcs.append(Npc(590, "傳送師", place, (x, y), carrier))
    if any(step.bare for step in quest.steps):
        # Whoever comes out of it with an empty bag needs more from the dealer than a wing.
        NAMES[FLY_WING], WEIGHTS[FLY_WING] = "蒼蠅翅膀", 5
        CATEGORIES[FLY_WING] = "usable"
        world.prices |= {FLY_WING: 60, ARROW: 1}
        dealer = next(npc for npc in world.npcs if npc.unit_id == DEALER)
        dealer.sells = frozenset({WING, RED_POTION, FLY_WING, ARROW})
    shops: dict[tuple[str, int, int, int], set[int]] = {}
    for item in wanted.values():
        if item.shop is not None:
            shops.setdefault((item.shop.map, item.shop.x, item.shop.y, item.shop.menu), set()).add(item.item)
            world.prices[item.item] = item.shop.price
    for n, ((place, x, y, menu), goods) in enumerate(shops.items()):
        dealer = Npc(500 + n, f"商人{n}", place, (x, y), shop=not menu, sells=frozenset(goods))
        world.npcs.append(replace(dealer, entry=menu - 1) if menu else dealer)
    # As the settings lead there (rules.job_tree): to a third job from the reborn second one.
    known = job_tree.find(quest.name)
    assert known is not None, quest.name
    before = quest.before & job_tree.before(quest.name, job_tree.way(quest.name)[:-1]) or quest.before
    world.me = replace(
        world.me,
        job_id=min(before),
        job_level=max(known.job_level, quest.job_level),
        base_level=max(quest.base_level, known.base_level) or 60,
        max_weight=30_000,
        zeny=max(1_000_000, quest.zeny + 5_000),
        skill_points=0,
    )
    # The guilds ask a novice for all of the basic skill.
    novice = NOVICES & before
    world.skills = [SkillState(1, 9, SkillTarget.PASSIVE, "基本技能", 0, 0, 0)] if novice else []
    world.skills += [
        SkillState(step.skill, 1, SkillTarget.SELF, "技能", 0, 0, 0, ready_at_ms=0)
        for step in quest.steps
        if step.skill
    ]
    if bring:
        most: dict[int, int] = {}
        # What comes with the new job comes too late for the quest.
        early = [step for step in world.raw["steps"] if "job" not in (step.get("next") or {})]
        given = {row["item"] for step in early for row in step.get("gives") or ()}
        for step in quest.steps:
            # A step that gathers only what is still lacking.
            needed = dict(step.when.lacks)
            most |= {item.item: item.count for item in step.items if item.item in needed and not item.quest}
            for item_id, amount in (*step.when.has, *step.when.has_any[:1]):
                if item_id not in given:
                    most[item_id] = max(most.get(item_id, 0), amount)
        for item_id, amount in most.items():
            # Twice as much, for what two steps ask for.
            world.give(item_id, 2 * amount)


def job_name(raw: dict[str, Any]) -> str:
    """As the settings have it, whatever the file calls the job."""
    return job_tree.official(raw["job"]) if job_tree.find(raw["job"]) else str(raw["name"])


class Run:
    def __init__(
        self,
        folder: Path,
        file: str,
        variant: int = 0,
        change: Callable[[CourseWorld], None] | None = None,
        *,
        bring: bool = True,
        plan: str = PLAN,
        world: type[CourseWorld] = CourseWorld,
        book: Book | None = None,
    ) -> None:
        name = job_name(read_file(file))
        settings = folder / "設定.yaml"
        lines = "".join(f"    {line}\n" for line in plan.format(job=name).strip().splitlines())
        settings.write_text(f"plans:\n  小初:\n{lines}", encoding="utf-8")
        loader = FileProfileLoader(PRESETS, None, JsonCatalog.demo(), None, settings)

        def build(made: Any) -> None:
            standard(made, file, variant, bring=bring)
            if change is not None:
                change(made)

        self.source = MockSource(Scenario(file, "", build, loader.load("小初"), world), seed=5)
        self.reasons: list[str] = []
        self.steps: list[int] = []
        self.controller = Controller(
            source=self.source,
            sink=MockSink(self.source),
            planner=RulePlanner(book),
            profile=self.source.profile,
            run_id=file,
            mode=Mode.ACTIVE,
            loader=loader,
        )

    @property
    def world(self) -> CourseWorld:
        assert isinstance(self.source.world, CourseWorld)
        return self.source.world

    async def until(self, done: Callable[[], bool], steps: int = 30_000) -> None:
        if self.controller.view().run_state is not RunState.RUNNING:
            await self.controller.start()
            self.controller.post(Command(CommandKind.START, None))
        for _ in range(steps):
            assert await self.controller.step()
            view = self.controller.view()
            reason = view.decision.reason if view.decision else ""
            if not self.reasons or self.reasons[-1] != reason:
                self.reasons.append(reason)
            if done():
                return
            assert view.run_state is RunState.RUNNING, (view.state_reason, self.reasons[-12:])
        world, me = self.world, self.world.me
        raise AssertionError((me.map, me.cell, world.quests, world.ended, world.step_now(), self.reasons[-14:]))

    def changed(self) -> bool:
        return self.world.me.job_id in self.world.quest.ids


def ready() -> list[str]:
    """The files that the agent can do from beginning to end."""
    return [
        path.stem
        for path in sorted(FILES.glob("*.yaml"))
        if path.stem not in ("hunter", "ranger") and read_file(path.stem).get("ready")
    ]


def variants(file: str) -> int:
    """How many different ways its people may send one."""
    raw = read_file(file)
    return max(len((step.get("next") or {}).get("quest_any") or (0,)) for step in raw["steps"])


def steps_of(quest: JobQuest, do: str) -> list[QuestStep]:
    return [step for step in quest.steps if step.do == do]


def _target(world: CourseWorld, act: dict[str, Any]) -> Script:
    """Whoever turns into a monster, a hole in a fence, or the last one, who carries us out."""
    assert world.trial is not None
    at = world.trial
    wanted = [answer.zh for answer in world.quest.steps[at].answers]
    pick = yield Page("menu", "要做什麼？", (*wanted, "離開。")) if wanted else Page("next", "是誰？")
    if wanted and pick not in range(len(wanted)):
        return
    yield Page("close", "好。")
    world.npcs = [npc for npc in world.npcs if npc.unit_id < 900]
    if act.get("last"):
        world.ended.append("passed")
        world.trial, world.helper = None, None
        world.go_on(at)
        return
    if "carries" in act:
        world.enter(world.quest.steps[at].trial["map"], tuple(act["carries"]), expected=False)
    if "calls" in act:
        world._come_up([[act["calls"], *act["to"]]])
    world._next_act(world.act + 1)
