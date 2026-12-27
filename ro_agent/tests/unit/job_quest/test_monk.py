"""The monk's quest, where it does not go as its file alone tells (npc/jobs/2-2/monk.txt): the pledge with its real
menus, laps that nobody counts for us, a maze that leaves no mark in the quest log, and a potion one must not own."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import dataclass, field, replace
from pathlib import Path

import pytest
from course_world import CourseWorld, Run
from quest_world import PRESETS

from ro_agent.behavior.job_quest.dialog import pick
from ro_agent.behavior.job_quest.progress import within
from ro_agent.config.job_quests import QuestStep, read
from ro_agent.engine.types import ActionKind, Cell, DialogState, JsonValue, Quest
from ro_agent.sources.mock_town import Npc, Page, Script, TownWorld

MONK = read(PRESETS)["武道家"]
GREEN_POTION = 506
# The real number is nine, and one more; the way is the same each time.
LAPS = 3
TRAPPED = (387, 387)
GUARD = (53, 245, 65, 249)


def index_of(do: str, number: int, place: str = "") -> int:
    return next(
        at
        for at, step in enumerate(MONK.steps)
        if step.do == do and number in step.when.quests and (not place or step.when.map == place)
    )


RUN, LAST_LAP, MAZE = index_of("trial", 3028), index_of("trial", 3029), index_of("trial", 3031)
TOMOON = next(at for at, step in enumerate(MONK.steps) if step.when.quests == (3031,) and not step.when.map)
MASTER = index_of("talk", 3032)
PLEDGE: QuestStep = MONK.steps[index_of("talk", 3025)]

# --- the pledge ----------------------------------------------------------------------------------

LATIN = ("In nomine Patris, et Filii", "et Spiritus Sancti.")
POEMS = (
    (
        "I seek the path",
        "of enlightenment.",
        "We monks",
        "shall hold true",
        "to what we believe",
        "and will help protect others",
        "through the teachings",
        "we learn through our lives.",
        *LATIN,
    ),
    (
        "I commit myself to",
        "veritas and aequitas.",
        "I will follow my path",
        "to enlightenment and purity.",
        "I will protect my",
        "brothers with my life.",
        "Evil shall never be",
        "victorious while I breathe.",
        *LATIN,
    ),
    (
        "And shepherds we shall be,",
        "for thee my lord for thee.",
        "Power hath descended forth",
        "from the hand",
        "so our feet may swiftly carry",
        "out thy command. And we shall",
        "flow a river forth to thee and",
        "teeming with souls shall it ever be",
        *LATIN,
    ),
)
# The ten menus of each poem: which line stands where. The right one is the line with the number of the menu.
MENUS = (
    "3256840791 2803157649 4203178569 3028194756 1023567849 0651398427 7890142356 7860234519 0123495678 0123456789",
    "2130475689 2453679018 2109638457 1624735890 7035689214 3210547698 1657234890 7341526809 0214356879 0123456789",
    "1025364798 7648920135 0123798456 1024365879 0124346879 1203465789 1768920435 7801234569 2108437659 0123546789",
)
ZH = {answer.en: answer.zh for answer in PLEDGE.answers}


@pytest.mark.parametrize("poem", range(3))
@pytest.mark.parametrize("translated", [True, False])
def test_the_pledge_is_said_line_by_line(poem: int, translated: bool) -> None:
    lines, menus = POEMS[poem], MENUS[poem].split()

    def shown(line: str) -> str:
        return ZH[line] if translated else line

    # The client keeps the page before a menu, and what is said after a menu comes below it; what the server wrote is
    # kept only since the last answer.
    window, server = f"[道武俠]\n{shown(lines[-1])}", lines[-1]
    for number, menu in enumerate(menus):
        options = [lines[int(digit)] for digit in menu]
        dialog = DialogState(
            open=True,
            kind="menu",
            step=number,
            text=window,
            server_text=server,
            options=tuple(shown(option) for option in options),
            server_options=tuple(options),
        )
        chosen = pick(PLEDGE.answers, dialog)
        assert chosen is not None and options[chosen] == lines[number], (number, options)
        # Where it stands twice only the upper one counts.
        assert chosen == menu.index(str(number))
        window, server = f"{window}\n[小初]\n{shown(lines[number])}", f"[小初]\n{lines[number]}"


def test_he_is_told_that_we_are_ready() -> None:
    dialog = DialogState(open=True, kind="menu", text="準備好了嗎？", options=("不是。", "是。"))
    assert pick(PLEDGE.answers, dialog) == 1


# --- the way -------------------------------------------------------------------------------------


def guard(world: TownWorld) -> Script:
    """Calls out to everybody who comes near: to strangers in two pages, to the others in one."""
    if world.quests:
        yield Page("close", "期待你成為武道家。")
        return
    yield Page("next", "竟敢踏進這棟神聖的建築！！！")
    yield Page("close", "離開這裡！！！")


@dataclass
class MonkWorld(CourseWorld):
    laps: int = 0
    passed: bool = False
    # A trap on the way, once.
    snare: bool = False
    by_the_guard: bool = False
    # Sent away again: by whom.
    sent_back: list[str] = field(default_factory=list)
    leaving: bool = False
    drunk: int = 0

    def begin_trial(self, at: int, room: int = 0) -> None:
        if at == RUN and room:
            self.laps += 1
            if self.laps < LAPS:
                room = 0
        super().begin_trial(at, room)

    def fail(self, why: str) -> None:
        if self.trial not in (RUN, LAST_LAP):
            super().fail(why)
            return
        # The run goes on, from the start.
        self.ended.append(why)
        self.there_ms = None
        self.enter("monk_test", TRAPPED, expected=False)

    def go_on(self, at: int) -> None:
        if at == MAZE:
            self.passed = True
        if at == TOMOON and not self.passed:
            self.sent_back.append("maze")
            self.leaving = True
            return
        if at == MASTER and self.has(GREEN_POTION):
            self.sent_back.append("potion")
            return
        super().go_on(at)
        if at == TOMOON:
            # And two of our own.
            self.give(GREEN_POTION, 2)

    def advance(self, tick_ms: int) -> None:
        if self.snare and self.trial == RUN and self.me.cell is not None and self.me.cell[0] < 100:
            self.snare = False
            self.me = replace(self.me, cell=(39, 388))
        super().advance(tick_ms)
        if self.leaving and self._page is None:
            self.leaving = False
            self.enter("monk_test", (88, 74), expected=False)
        near = self.me.map == "prt_monk" and self.me.cell is not None and within(GUARD, self.me.cell)
        if near and not self.by_the_guard and self._page is None:
            self.talk_to(Npc(699, "道虎布", "prt_monk", (59, 247), guard))
        self.by_the_guard = near

    def _carry_out(self, kind: ActionKind, args: dict[str, JsonValue]) -> bool:
        if kind is ActionKind.USE_ITEM and args["item_id"] == GREEN_POTION:
            assert args["amount"] == 1
            self.drunk += 1
        return super()._carry_out(kind, args)


def at(number: int, place: str, cell: Cell) -> Callable[[CourseWorld], None]:
    def change(world: CourseWorld) -> None:
        world.quests = [Quest(number, "轉職")]
        world.me = replace(world.me, map=place, cell=cell)

    return change


async def test_from_the_guard_to_the_new_job(tmp_path: Path) -> None:
    run = Run(tmp_path, "monk", world=MonkWorld)
    world = run.world
    assert isinstance(world, MonkWorld)
    world.snare = True
    await run.until(run.changed, 60_000)
    # Nobody else trod on a trap, and the last lap leads out.
    assert world.laps == LAPS and world.ended == ["trap", "passed", "passed", "passed"]
    assert not world.sent_back
    assert world.drunk == 3


async def test_who_has_not_been_through_the_maze_is_sent_back_there(tmp_path: Path) -> None:
    """Dead or thrown out in the maze: the quest log says the same as after it."""
    run = Run(tmp_path, "monk", change=at(3031, "prt_monk", (194, 168)), world=MonkWorld)
    world = run.world
    assert isinstance(world, MonkWorld)
    await run.until(run.changed)
    assert world.sent_back == ["maze"] and world.passed


async def test_mushrooms_are_given_up_for_the_run(tmp_path: Path) -> None:
    run = Run(tmp_path, "monk", change=at(3027, "prt_monk", (194, 168)), world=MonkWorld, bring=False)
    await run.until(lambda: run.world.quests[0].quest_id == 3028)
    assert run.world.said == ["忍耐力－採香菇", "是。"]
    await run.until(lambda: run.world.trial == RUN)


async def test_mushrooms_already_picked_are_the_players(tmp_path: Path) -> None:
    def picked(world: CourseWorld) -> None:
        at(3027, "prt_monk", (194, 168))(world)
        world.give(1069, 4)

    run = Run(tmp_path, "monk", change=picked, world=MonkWorld, bring=False)
    await run.until(lambda: any("你已經開始採香菇了" in reason for reason in run.reasons))
    assert run.world.has(1069) == 4
