"""The rangers: with an empty bag to an instructor, then three tests by the clock (npc/re/jobs/3-1/ranger.txt)."""

from __future__ import annotations

from dataclasses import replace
from functools import partial
from pathlib import Path
from types import SimpleNamespace
from typing import Any, cast

import pytest
from course_world import PLAN, PRESETS, CourseWorld, Run, person

from ro_agent.behavior.job_quest import bare, ranger
from ro_agent.behavior.job_quest.floor import Floor
from ro_agent.behavior.job_quest.progress import within
from ro_agent.behavior.job_quest.state import Course, QuestMemory
from ro_agent.behavior.memory import Mend
from ro_agent.behavior.planner import RulePlanner
from ro_agent.config.job_quests import read
from ro_agent.engine.types import ActionKind, Cell, Frame, HelperState, JsonValue, Quest, SkillState, SkillTarget
from ro_agent.rules.geometry import square_distance
from ro_agent.sources.mock_town import BOW, CATEGORIES, FIELD, NAMES, WEIGHTS, Npc, Page, Script
from ro_agent.sources.mock_world import ARROW, Monster

SNIPER = 4012
TEST_BOW, ARROWS, PAPERS, BOMBS, POTIONS, FLUTE = 1703, 1750, 6156, 12258, 569, 12380
WOLF = "900:1"
STAFF = {(111, 56): "羅斯特", (251, 49): "佛里茲"}


class RangerWorld(CourseWorld):
    """The tests in short: three with the right name, a plant beside the way, two eggs."""

    test: int = -1
    right: int = 0
    wrong: int = 0
    wolf: bool = False
    begun: bool = False
    tired: int = 0
    heaviest: int = 0
    plants: tuple[tuple[int, int], ...] = ()
    shot: bool = False

    def rooms(self) -> list[dict[str, Any]]:
        return next(list(s.trial["rooms"]) for s in self.quest.steps if s.kind == "ranger" and s.trial["rooms"])

    def advance(self, tick_ms: int) -> None:
        super().advance(tick_ms)
        here = {quest.quest_id for quest in self.quests}
        if 8257 in here and self.me.map == "tur_dun01" and not self.has(7064) and self._attacking is None:
            # What the hunt is for; how one hunts is tested elsewhere.
            self.give(7064, 1)
        if self.me.map == "job3_rang01" and self.in_room and 8259 in here:
            self._go_to(0, (45, 48))
        if self.test < 0 or self.me.cell is None:
            return
        room, cell = self.rooms()[self.test], self.me.cell
        if self.test == 0 and not self.monsters:
            if self.right >= 3:
                self._go_to(1, (113, 58))
            else:
                self.add(Monster(800 + self.right + 10 * self.wrong, 1031, "波利", (44, 58), hp=10, bite=(0, 0)))
                self.add(Monster(850 + self.right + 10 * self.wrong, 1002, "Poporing", (45, 58), hp=10, bite=(0, 0)))
        elif self.test == 1 and square_distance(cell, tuple(room["goal"])) <= 1:
            assert not self.has(BOMBS), "he sends us away with a bomb left"
            assert self.has(PAPERS)
            self._take(PAPERS, self.has(PAPERS))
            self._go_to(2, (250, 49))
        elif self.test == 2 and self.begun and not self.monsters:
            if self.right >= 2:
                self.test = -1
                self.ended.append("passed")
                self.enter("job3_rang01", (89, 38), expected=False)
            else:
                self.add(Monster(870 + self.right, 1047, "Egg Bomb", (246, 42), hp=10, bite=(0, 0)))

    def _go_to(self, test: int, cell: Cell) -> None:
        self.enter("job3_rang02", cell, expected=False)
        self.test, self.right, self.monsters = test, 0, []
        if test == 1:
            self.add(Monster(860, 1020, "Mandragora", (116, 45), hp=10, bite=(0, 0)))
            self.add(Monster(861, 1500, "Parasite", (115, 23), hp=10, bite=(0, 0)))

    def _hit(self, monster: Monster, damage: int) -> None:
        super()._hit(monster, damage)
        if self.test == 1 and self.me.cell is not None:
            self.plants += ((monster.unit_id, square_distance(self.me.cell, monster.cell)),)
        if self.test == 0 and monster.hp <= 0:
            self.right += monster.name == "波利"
            self.wrong += monster.name != "波利"
            self.monsters = []

    def _why_refused(self, intent: Any) -> str | None:
        self.shot = self.shot or (self.test == 1 and intent.kind is ActionKind.CAST_UNIT)
        if intent.kind in (ActionKind.UNEQUIP, ActionKind.COMPANION_ATTACK):
            return None
        if intent.kind is ActionKind.USE_ITEM and self._storage_open:
            return "NoEffect: the server refuses it"
        return super()._why_refused(intent)

    def _carry_out(self, kind: ActionKind, args: dict[str, JsonValue]) -> bool:
        match kind:
            case ActionKind.UNEQUIP:
                self.bag = [replace(i, equipped=False) if i.index == args["index"] else i for i in self.bag]
            case ActionKind.COMPANION_ATTACK:
                assert args["which"] == "mercenary" and self.wolf
                self.monsters = [m for m in self.monsters if self.key_of(m) != args["target"]]
                self.right += 1
            case ActionKind.USE_ITEM if args["item_id"] in (BOMBS, FLUTE):
                self._take(cast(int, args["item_id"]), 1)
                self.wolf = self.wolf or args["item_id"] == FLUTE
            case _:
                return super()._carry_out(kind, args)
        self.done.append((kind, dict(args)))
        return True

    def key_of(self, monster: Monster) -> str:
        return next(u.key for u in super().frame(0).units if u.key.split(":")[0] == str(monster.unit_id))

    def frame(self, index: int) -> Frame:
        seen = super().frame(index)
        return replace(seen, mercenary=HelperState(WOLF, alive=True) if self.wolf else None)


def staff(cell: Cell, world: RangerWorld) -> Script:
    if cell == (111, 56):
        world.heaviest = world.me.weight or 0
        for item, amount in ((PAPERS, 50), (BOMBS, 3), (POTIONS, 5)):
            world.give(item, amount)
        yield Page("close", "把這些文件交給主管。")
    elif world.wolf:
        world.begun = True
        world.npcs = [npc for npc in world.npcs if npc.cell != cell]
        yield Page("close", "開始！")
    else:
        world.give(FLUTE, 1)
        yield Page("close", "先叫出狼。")


def strict(place: tuple[str, int, int], world: RangerWorld) -> Script:
    """Neither of them talks to somebody who carries too much."""
    known = {quest.quest_id for quest in world.quests}
    if (known & {8254, 8255} and world.me.weight) or (8256 in known and (world.me.weight or 0) > 500):
        yield Page("close", "你帶太多東西了。")
        return
    yield from person(place, world)


def hunter(world: CourseWorld) -> None:
    for item, name, weight, kind in (
        (TEST_BOW, "弓", 0, "equipment"),
        (ARROWS, "箭矢", 1, "ammo"),
        (PAPERS, "公文", 10, "material"),
        (BOMBS, "波利炸彈", 10, "usable"),
        (POTIONS, "新手藥水", 10, "healing"),
        (FLUTE, "笛子", 10, "usable"),
        (12323, "新手蒼蠅翅膀", 0, "usable"),
        (7064, "蜻蜓翅膀", 10, "material"),
    ):
        NAMES[item], WEIGHTS[item], CATEGORIES[item] = name, weight, kind
    world.me = replace(world.me, job_id=SNIPER, base_level=99, job_level=70, attack_range=14)
    world.bag = [item for item in world.bag if item.item_id not in (569, 7064)]
    world.me = replace(world.me, weight=sum(item.amount * WEIGHTS[item.item_id] for item in world.bag))
    world.npcs = [
        replace(npc, talk=partial(strict, (npc.map, *npc.cell))) if npc.map == "tur_dun01" else npc
        for npc in world.npcs
    ]
    world.npcs += [
        Npc(700 + n, name, "job3_rang02", cell, partial(staff, cell)) for n, (cell, name) in enumerate(STAFF.items())
    ]


async def test_from_a_full_bag_to_the_new_job(tmp_path: Path) -> None:
    run = Run(tmp_path, "ranger", 0, hunter, world=RangerWorld)
    world = cast(RangerWorld, run.world)
    assert world.has(BOW) and world.has(ARROW)
    await run.until(lambda: any(quest.quest_id == 8256 for quest in world.quests))
    assert world.has_stored(BOW) == 1 and world.has(BOW) == 0
    # Seen live: 200 cells with nothing on from where the warper sets us down, and dead of it. The ship lands
    # beside him, and nobody drinks ten bottles there.
    assert "烏龜島 -> 10000 Zeny" in world.said and not any("喝掉" in why for why in run.reasons)
    await run.until(run.changed)
    assert world.ended == ["passed"] and not world.wrong
    # The plant that reaches eight cells, from where it does not reach us; the one that does no harm is passed by.
    assert [plant for plant, _ in world.plants] == [861] and world.plants[0][1] > 8
    # No way leads out of there, and with nothing in the bag there is no wing either. Seen live: shut in for good.
    await run.until(lambda: world.me.map == "alberta")
    assert world.said[-1] == "請讓我出去"
    # What was worn comes back.
    await run.until(lambda: any(item.item_id == BOW and item.equipped for item in world.bag))
    await run.until(lambda: world.me.map == FIELD and world._attacking is not None)


async def test_a_failure_begins_anew_without_a_trip_to_town(tmp_path: Path) -> None:
    def failed(world: CourseWorld) -> None:
        hunter(world)
        world.bag, world.stored = [], []
        world.me = replace(world.me, weight=0)
        for item, amount in ((TEST_BOW, 1), (ARROWS, 200), (POTIONS, 4)):
            world.give(item, amount)
        world.quests = [Quest(8259, "轉職")]

    run = Run(tmp_path, "ranger", 0, failed, world=RangerWorld)
    await run.until(lambda: run.world.me.map == "job3_rang01")
    assert not run.world.has(POTIONS) and not run.world.stored
    assert not within((80, 30, 100, 47), run.world.me.cell or (0, 0))


async def test_after_a_death_a_few_potions_come_along(tmp_path: Path) -> None:
    def died(world: CourseWorld) -> None:
        hunter(world)
        world.bag, world.stored = [], []
        world.me = replace(world.me, weight=0, hp=2)
        world.give(504, 100)
        world.stored, world.bag = world.bag, []
        world.me = replace(world.me, weight=0)
        for item, amount in ((TEST_BOW, 1), (ARROWS, 500)):
            world.give(item, amount)
        world.quests = [Quest(8256, "轉職")]

    run = Run(tmp_path, "ranger", 0, died, world=RangerWorld)
    await run.until(lambda: bool(run.reasons), 5)
    planner = run.controller._planner
    assert isinstance(planner, RulePlanner)
    planner._memory.mend = Mend()
    # It had flown off with too many before.
    await run.until(lambda: planner._memory.quest.index is not None, 5)
    planner._memory.quest.shed = True
    await run.until(lambda: run.world.me.map == "tur_dun01")
    assert run.world.has(504) >= 15
    await run.until(lambda: any(quest.quest_id == 8257 for quest in run.world.quests))
    assert run.world.has_stored(504) == 80 and not run.world.has(504)


async def test_the_plants_are_shot_with_skills_from_further_off_than_the_settings_hunt(tmp_path: Path) -> None:
    """Seen live, twice: 40 seconds of plain arrows at one plant, for no skill was to go further than 9 cells; then
    death among all those that still stood."""
    near = PLAN + "combat: {{max_distance: 5, preferred_distance: 5}}\nattack_skills: [{{skill: 二連矢}}]\n"

    def begins(world: CourseWorld) -> None:
        hunter(world)
        world.bag, world.stored = [], []
        world.me = replace(world.me, weight=0, sp=500, max_sp=500)
        for item, amount in ((TEST_BOW, 1), (ARROWS, 200)):
            world.give(item, amount)
        world.quests = [Quest(8259, "轉職")]
        world.skills = [
            *world.skills,
            SkillState(46, 10, SkillTarget.ENEMY, "二連矢", 12, 0, 0, range_cells=19, ready_at_ms=0),
        ]
        cast(RangerWorld, world)._go_to(1, (113, 58))

    run = Run(tmp_path, "ranger", 0, begins, world=RangerWorld, plan=near)
    world = cast(RangerWorld, run.world)
    await run.until(lambda: world.test != 1)
    assert world.test == 2
    assert world.shot


def test_the_bottles_are_emptied_where_nobody_follows(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: ten bottles to go beside the instructor, nine blows a second, and dead of it twice."""
    step = cast(Any, SimpleNamespace(do="talk"))
    potion, q, there = SimpleNamespace(amount=10, unit_weight=130), QuestMemory(), [True]
    monkeypatch.setattr(bare, "_potion", lambda s: potion)
    monkeypatch.setattr(bare, "_is_there", lambda s, step: there[0])
    monkeypatch.setattr(bare, "_drink", lambda s, potion, name: "drinks")
    monkeypatch.setattr(bare, "fly_off", lambda s, why, source: "flies")
    monkeypatch.setattr(bare.travel, "close_windows", lambda s: None)

    def does(followers: int, bottles: int = 10) -> Any:
        potion.amount = bottles
        me = SimpleNamespace(hp=6_000, max_hp=6_219)
        memory = SimpleNamespace(town=None, mend=SimpleNamespace(asked=True))
        s = SimpleNamespace(memory=memory, me=me, on_us=["turtle"] * followers, safe=not followers)
        return bare.provide(cast(Any, s), q, step, "遊俠")

    assert does(0) == "drinks" and does(5, bottles=2) == "drinks"
    assert does(5) == "flies"
    there[0] = False
    assert does(1) is None and does(0) == "drinks" and does(0, bottles=2) is None


def test_she_rests_before_each_try(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: into the third with 1,511 of 6,219 HP, for she had rested once before the first."""
    quest = read(PRESETS)["遊俠"]
    step = next(step for step in quest.steps if step.trial.get("rooms"))
    monkeypatch.setitem(ranger.TESTS, "name", lambda *args: None)
    q = QuestMemory()
    q.arena.rested, q.arena.rest_ms = True, 5
    s = SimpleNamespace(me=SimpleNamespace(cell=(45, 48), sitting=False), now=9)
    ranger.step(cast(Any, s), q, "遊俠", step)
    assert (q.arena.rested, q.arena.rest_ms) == (False, None)


def test_the_flytraps_beside_the_way_are_shot_from_where_nothing_reaches() -> None:
    """Seen live: three times dead beside one of the two, 650 to 870 each 0.7 seconds."""
    steps = read(PRESETS)["遊俠"].steps
    room = next(room for step in steps for room in step.trial.get("rooms", ()) if room["test"] == "bombs")
    floor, left = Floor.of(room["floor"]), {(x, y): far for _, x, y, far in room["plants"]}
    assert {(117, 22), (165, 48)} <= {tuple(cell) for cell in room["shoot"]}
    me: Cell = (116, 37)
    for x, y in room["shoot"]:

        def fits(at: Cell, x: int = x, y: int = y) -> bool:
            safe = all(square_distance(at, other) > far for other, far in left.items())
            near = (at[0] - x) ** 2 + (at[1] - y) ** 2 <= ranger.SHOT_CELLS**2
            return safe and near and floor.sees(at, (x, y))

        way = floor.way(me, fits)
        assert way is not None, (x, y)
        me = way[-1] if way else me
        del left[x, y]


async def test_after_a_death_with_no_potion_left_anywhere_some_are_bought(tmp_path: Path) -> None:
    """Seen live: 250,000 Zeny, HP 1, and five minutes of waiting for it to come back."""

    def died(world: CourseWorld) -> None:
        hunter(world)
        world.bag, world.stored = [], []
        world.me = replace(world.me, weight=0, hp=1, zeny=20_000)
        world.quests = [Quest(8254, "轉職")]

    run = Run(tmp_path, "ranger", 0, died, world=RangerWorld)
    await run.until(lambda: bool(run.reasons), 5)
    planner = run.controller._planner
    assert isinstance(planner, RulePlanner)
    planner._memory.mend = Mend()
    await run.until(lambda: any(quest.quest_id == 8255 for quest in run.world.quests))
    assert run.world.me.zeny < 20_000


def test_a_blow_does_not_leave_her_standing_among_the_plants(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: each blow ended the walk, its order stayed open for a second more, and she fell twice at (175, 66)."""
    steps = read(PRESETS)["遊俠"].steps
    room = next(room for step in steps for room in step.trial.get("rooms", ()) if room["test"] == "bombs")
    monkeypatch.setattr(ranger.arena, "go", lambda s, cell, label, why: cell)
    c, floor = Course(), Floor.of(room["floor"])

    def walks(now: int, me: Cell, *, moving: bool) -> bool:
        s = SimpleNamespace(now=now, me=SimpleNamespace(cell=me, moving=moving), waiting=lambda *kinds: "open")
        out = ranger._run(cast(Any, s), c, floor, me, (180, 78), 0, "遊俠", "帶著文件往前跑")
        return isinstance(out, tuple)

    assert walks(1_000, (163, 47), moving=False)
    assert not walks(1_100, (164, 47), moving=True) and not walks(1_300, (165, 48), moving=False)
    assert not walks(1_400, (165, 48), moving=False) and walks(1_600, (165, 48), moving=False)
    assert not walks(1_700, (165, 48), moving=False) and walks(1_900, (165, 48), moving=False)


def test_a_shot_goes_only_where_the_server_draws_its_line() -> None:
    """Seen live at (117, 25): the straight line passes the corner at (122, 21), that of the server does not."""
    rooms = [room for step in read(PRESETS)["遊俠"].steps for room in step.trial.get("rooms", ())]
    floor = Floor.of(next(room["floor"] for room in rooms if room["test"] == "bombs"))
    assert not floor.sees((117, 25), (126, 19)) and not floor.sees((126, 19), (117, 25))
    assert floor.sees((117, 33), (117, 22)) and floor.sees((117, 33), (115, 23))
