"""The rebirth as the server has it, for the tests of the quest and of the money that lies in the bank meanwhile."""

from __future__ import annotations

from dataclasses import dataclass, replace
from pathlib import Path

from course_world import PLAN, CourseWorld, Run

from ro_agent.engine.types import Cell
from ro_agent.sources.mock_town import CATEGORIES, PLACES
from ro_agent.telemetry.characters import CharacterFiles

DONATION = 1_285_000
VALKYRIE = ("valkyrie", 48, 86)
# npc/warps/cities/yuno.txt: the exit of each room to where it may lead.
MAZE: dict[Cell, tuple[Cell, ...]] = {
    (153, 141): ((192, 102), (145, 82)),
    (165, 102): ((192, 102), (145, 82)),
    (136, 71): ((181, 112), (16, 185), (176, 48)),
    (176, 52): ((181, 94), (176, 13), (136, 75)),
}


@dataclass
class Juno(CourseWorld):
    """The purse, the maze and the Valkyrie as the server has them."""

    sent_away: int = 0
    rooms: int = 0

    def go_on(self, at: int) -> None:
        step = self.quest.steps[at]
        me, place = self.me, step.npcs[0]
        if step.cost:
            assert (me.zeny or 0) >= DONATION
            self.me = replace(me, zeny=(me.zeny or 0) - DONATION)
        if place == VALKYRIE:
            burdens = (self.bag, me.zeny, me.weight, me.mounts, me.falcon, self.has_cart, me.skill_points)
            if any(burdens):
                self.sent_away += 1
                self.enter("yuno_in02", (93, 205), expected=False)
                return
        super().go_on(at)
        if place[0] == "yuno_in05" and place[1:] in MAZE:
            self.rooms += 1
            self.enter("yuno_in05", self.random.choice(MAZE[place[1:]]), expected=False)


# What she gives: a knife and a shirt.
GIFTS = {1202: 2, 2302: 16}


def book(folder: Path) -> CharacterFiles:
    return CharacterFiles(folder, lambda: "here:7900")


def run(
    folder: Path,
    change: object = None,
    keep: CharacterFiles | None = None,
    world: type[CourseWorld] = Juno,
    besides: str = "",
) -> Run:
    """``besides``: one more line for the plan."""
    for item_id, place in GIFTS.items():
        CATEGORIES[item_id], PLACES[item_id] = "equipment", place
    plan = f"{PLAN}{besides}\n"
    return Run(folder, "rebirth", 0, change, plan=plan, world=world, book=keep)  # type: ignore[arg-type]
