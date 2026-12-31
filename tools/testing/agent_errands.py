"""Does an errand of ro-agent stay chosen once its own settings are in force? Nothing is played: no server, no client.

    PYTHONUTF8=1 python tools/testing/agent_errands.py [JOB_IDS...] [--old]

For an errand (a card or a piece of gear to hunt, a lesson, a chapter of a story, a hunt for experience) ro-agent goes
on under settings of its own: the plan's, and what has to be gathered. If the errand is not chosen any more under those,
the usual settings come back, choose it again, and so on for ever, twice a second, with the character standing in town
(docs 283 section 9.19). So for each job, at some levels, rich and poor, dressed and not: what is chosen under the usual
settings has to be chosen under the errand's own too.

--old puts the mistake of 2026-12-29 back, to see that this finds it. Needs ro-agent's own Python (pydantic, PyYAML)
with pytest, for the made-up world is that of its tests.
"""

from __future__ import annotations

import argparse
import sys
import tempfile
import traceback
from collections import Counter
from collections.abc import Callable
from concurrent.futures import ProcessPoolExecutor
from dataclasses import dataclass, field, replace
from pathlib import Path
from typing import Any

AGENT = Path(__file__).resolve().parents[2] / "ro_agent"
TESTS = AGENT / "tests"
SECOND = (7, 8, 9, 10, 11, 12, 14, 15, 16, 17, 18, 19, 20)
THIRD = (4060, 4061, 4062, 4063, 4064, 4065, 4073, 4074, 4075, 4076, 4077, 4078, 4079)
OTHERS = (23, 24, 25, 4046, 4047, 4049, 4190, 4211, 4212, 4215, 4218, 4239, 4240)
LEVELS: dict[int, tuple[int, ...]] = {
    **dict.fromkeys(SECOND, (45, 60, 80, 95)),
    **dict.fromkeys(range(4008, 4022), (80, 95)),
    **dict.fromkeys(THIRD, (105, 125, 145, 160, 175, 190)),
    **dict.fromkeys(range(4252, 4265), (205, 225, 245)),
    **dict.fromkeys(OTHERS, (60, 95, 110, 145, 190)),
    **dict.fromkeys(range(4302, 4309), (205, 240)),
}
POOR, RICH = 60_000, 3_000_000
EVERYTHING = """\
    exp_quests: true
    eden_quests: true
    story_quests: true
    items: { gear: { goal_max_hours: 100, goal_max_hours_third: 300 } }
"""


@dataclass
class Found:
    checked: Counter[str] = field(default_factory=Counter)
    # What it was, and what was chosen under its own settings.
    lost: list[tuple[Any, ...]] = field(default_factory=list)


def check_job(job: int, old: bool) -> Found:
    sys.path[:0] = [str(TESTS / "unit" / "job_quest"), str(TESTS / "unit" / "town"), str(TESTS / "unit")]
    sys.path[:0] = [str(TESTS), str(AGENT / "src")]
    from ro_agent.behavior import wishes
    from ro_agent.behavior.town import gear_goals

    # However long it takes and whatever is worn soon: here only the choice counts.
    gear_goals.most_ms = lambda s, way: 10**12
    gear_goals._coming = lambda s: frozenset()
    if old:
        wishes._is_of_the_errand = lambda s, ref: False
    found = Found()
    look = Look(job, found)
    for level in LEVELS[job]:
        for zeny in (POOR, RICH):
            try:
                look.at(level, zeny)
            except Exception:  # One level that cannot be set up must not hide the others.
                found.lost.append(("error", job, level, zeny, traceback.format_exc()[-400:]))
    return found


class Look:
    def __init__(self, job: int, found: Found) -> None:
        import test_lessons

        self.lessons_world = test_lessons
        self.job, self.found = job, found
        self.load = test_lessons.loader(Path(tempfile.mkdtemp()), "自動", EVERYTHING)
        self.profiles: dict[str, Any] = {}
        self.where: tuple[Any, ...] = ()

    def profile(self, name: str) -> Any:
        if name not in self.profiles:
            self.profiles[name] = self.load.load(name)
        return self.profiles[name]

    def situation(self, profile: Any) -> Any:
        from ro_agent.behavior.memory import Memory
        from ro_agent.behavior.situation import Situation
        from ro_agent.engine.ports import PlanContext
        from ro_agent.engine.types import Mode

        frame = self.world.frame(1)
        frame = replace(frame, quests=frame.quests or ())
        return Situation(PlanContext(frame, profile, (), Mode.ACTIVE), Memory(), (), None, True)

    def at(self, level: int, zeny: int) -> None:
        from ro_agent.behavior import routes

        world = self.world = self.lessons_world.LessonWorld(1_000_000, 1)
        self.lessons_world.build(world)
        world.enter(self.lessons_world.TOWN, (150, 180), expected=True)
        who = {"job_id": self.job, "base_level": level, "job_level": 50, "zeny": zeny, "max_weight": 60_000}
        world.me = replace(world.me, **who, base_exp_next=1_000, job_exp_next=1_000, max_hp=300 * level, hp=300 * level)
        best = routes._best(self.situation(self.profile("小弓")))
        if best is None:
            self.found.checked["no ground"] += 1
            return
        self.plan = self.profile(self.profile("小弓").training.profile_of(best.name))
        self.dress()
        self.where = (self.job, level, zeny, "dressed")
        self.pieces()
        if zeny == RICH:
            self.cards(level)
        self.lesson()
        world.bag = [item for item in world.bag if not item.equipped]
        self.where = (self.job, level, zeny, "bare")
        self.pieces()
        self.lesson()
        self.chains()
        if zeny == RICH:
            self.offers()

    def worn(self, index: int, goal: Any, refine: int) -> Any:
        from ro_agent.sources.mock_town import NAMES, WEIGHTS, new_item

        NAMES.setdefault(goal.item, goal.name)
        WEIGHTS.setdefault(goal.item, 100)
        item = new_item(index, goal.item, 1)
        looks = {"category": "equipment", "equipped": True, "worn_in": goal.slot, "fits_in": goal.slots, "slots": 4}
        return replace(item, **looks, identified=True, refine=refine, cards=())

    def dress(self) -> None:
        from ro_agent.behavior import wishes

        for goal in wishes.of(self.situation(self.plan)).aims:
            self.world.bag.append(self.worn(200 + len(self.world.bag), goal, max(goal.refine, goal.wear_at)))

    def pieces(self) -> None:
        from ro_agent.behavior.job_quest import pieces
        from ro_agent.behavior.town import gear_goals

        now = self.situation(self.plan)
        for plan in gear_goals.plans(now):
            quest = plan.way and plan.way.piece and now.profile.gear_goals.pieces.get(plan.way.piece)
            if quest:
                self.check("piece", pieces.find, quest)

    def cards(self, level: int) -> None:
        """For each thing on the lists that takes a card: worn, and nothing in it yet."""
        from ro_agent.behavior import wishes
        from ro_agent.behavior.job_quest import pieces
        from ro_agent.behavior.town import gear_goals

        bag, style = self.world.bag, wishes.style
        for career in self.plan.gear_goals.careers.values():
            for goal in career.goals if self.job in career.ids else ():
                if not goal.card_ways or self.job not in goal.jobs or goal.level > level:
                    continue
                refine = max(goal.refine, goal.wear_at, 4)
                self.world.bag = [*(item for item in bag if not item.equipped), self.worn(400, goal, refine)]
                wishes.style = lambda s, only=(goal.styles or ("",))[0]: only
                now = self.situation(self.plan)
                for plan in gear_goals._cards(now):
                    quest = plan.way and plan.way.piece and now.profile.gear_goals.pieces.get(plan.way.piece)
                    if quest:
                        self.check("card", pieces.find, quest)
        self.world.bag, wishes.style = bag, style

    def lesson(self) -> None:
        from ro_agent.behavior.job_quest import lessons

        if (quest := lessons.find(self.situation(self.plan))) is not None:
            self.check("lesson", lessons.find, quest)

    def chains(self) -> None:
        """Each as if it were the only one: which of them comes first is another matter."""
        from ro_agent.behavior.job_quest import chains

        for kind in ("eden_quests", "story_quests"):
            for quest in getattr(self.plan, kind).values():
                other = "story_quests" if kind == "eden_quests" else "eden_quests"

                def only(profile: Any, kind: str = kind, other: str = other, quest: Any = quest) -> Any:
                    return replace(profile, **{other: {}, kind: {quest.name: quest}})

                if chains.find(self.situation(only(self.plan))) is quest:
                    self.check("chain", chains.find, quest, only)

    def offers(self) -> None:
        from ro_agent.behavior.job_quest import offers

        for quest in self.plan.exp_quests.known.values():

            def only(profile: Any, quest: Any = quest) -> Any:
                return replace(profile, exp_quests=replace(profile.exp_quests, known={quest.name: quest}))

            chosen = offers.find(self.situation(only(self.plan)))
            if chosen is not None and chosen.name == quest.name:
                self.check("offer", offers.find, quest, only)

    def check(
        self, kind: str, find: Callable[[Any], Any], quest: Any, only: Callable[[Any], Any] = lambda profile: profile
    ) -> None:
        from ro_agent.behavior.job_quest import gather, progress
        from ro_agent.behavior.job_quest.state import QuestMemory

        now = self.situation(only(self.plan))
        now.quest = quest
        if (coming := progress.next_step(now, quest)) is None:
            return
        step = coming[1]
        if step.do != "gather":
            step = next((s for s in quest.steps if s.do == "gather"), None) if quest.reward is not None else None
        for item in step.items if step else ():
            self.found.checked[kind] += 1
            name = gather.settings(now, QuestMemory(), quest, step, item)
            chosen = find(self.situation(only(self.profile(name))))
            if chosen is None or chosen.name != quest.name:
                self.found.lost.append((kind, *self.where, quest.name, item.name, chosen and chosen.name))


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("jobs", nargs="*", type=int, help="job ids; without any, all of them")
    parser.add_argument("--old", action="store_true", help="with the mistake put back: it has to be found")
    args = parser.parse_args()
    jobs = args.jobs or list(LEVELS)
    if unknown := sorted(set(jobs) - set(LEVELS)):
        parser.error(f"no levels for {unknown}")
    checked: Counter[str] = Counter()
    lost: list[tuple[Any, ...]] = []
    with ProcessPoolExecutor(min(8, len(jobs))) as pool:
        for found in pool.map(check_job, jobs, [args.old] * len(jobs)):
            checked.update(found.checked)
            lost += found.lost
    print(f"checked {dict(checked)}, given up under their own settings: {len(lost)}")
    for one in lost[:40]:
        print(*one)
    return 1 if lost or not sum(checked.values()) else 0


if __name__ == "__main__":
    sys.exit(main())
