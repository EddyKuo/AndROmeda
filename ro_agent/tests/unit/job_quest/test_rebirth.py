"""The rebirth: nothing in the bag, no Zeny, no mount, no falcon, no cart (npc/jobs/valkyrie.txt), and
all of it is there again afterwards. The way there is a maze whose exits lead somewhere else each time."""

from __future__ import annotations

from dataclasses import dataclass, replace
from pathlib import Path

from course_world import CourseWorld, Run
from quest_world import PRESETS

from ro_agent.behavior.planner import RulePlanner
from ro_agent.engine.types import ActionKind, BagItem, Cell, Quest
from ro_agent.sources.mock_town import ARROW, BOW, CATEGORIES, FIELD, JELLOPY, PLACES, WEIGHTS
from ro_agent.telemetry.purse import PurseFile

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


def run(folder: Path, change: object = None, purse: PurseFile | None = None) -> Run:
    for item_id, place in GIFTS.items():
        CATEGORIES[item_id], PLACES[item_id] = "equipment", place
    return Run(folder, "rebirth", 0, change, world=Juno, purse=purse)  # type: ignore[arg-type]


async def test_all_is_left_behind_and_the_money_comes_back(tmp_path: Path) -> None:
    def loaded(world: CourseWorld) -> None:
        assert isinstance(world, Juno)
        world.me = replace(world.me, zeny=DONATION + 60_000, mounts=("riding",), falcon=True)
        world.has_cart, world.cart = True, [BagItem(5, JELLOPY, 30, "909-0", "傑勒比結晶", "material", 1)]

    r = run(tmp_path, loaded)
    world = r.world
    assert isinstance(world, Juno)
    held = {item.item_id for item in world.bag if item.equipped}
    assert held
    await r.until(r.changed)
    assert not world.sent_away and world.me.job_id == 4001
    assert world.bank > 50_000 and held <= {item.item_id for item in world.stored}
    kinds = [kind for kind, _ in world.done]
    # The bag is empty before we set out, and the purse is emptied last.
    assert kinds.index(ActionKind.STORAGE_PUT) < kinds.index(ActionKind.DISMOUNT)
    assert kinds.index(ActionKind.DISMOUNT) < kinds.index(ActionKind.BANK_DEPOSIT)
    await r.until(lambda: world.bank == 0 and world.me.map == FIELD)


async def test_the_savings_of_the_account_are_not_touched(tmp_path: Path) -> None:
    def rich(world: CourseWorld) -> None:
        world.bank = 7_000_000

    r = run(tmp_path, rich)
    await r.until(r.changed)
    await r.until(lambda: any(kind is ActionKind.BANK_WITHDRAW for kind, _ in r.world.done))
    assert r.world.bank == 7_000_000


async def test_a_new_start_on_the_way_still_brings_the_money_back(tmp_path: Path) -> None:
    def rich(world: CourseWorld) -> None:
        world.bank = 7_000_000
        world.me = replace(world.me, zeny=DONATION + 60_000)

    purse = PurseFile(tmp_path, lambda: "here:7900")
    r = run(tmp_path, rich, purse)
    await r.until(lambda: any(kind is ActionKind.BANK_DEPOSIT for kind, _ in r.world.done))
    await r.until(lambda: r.world.me.map != "prontera" and purse.load(r.world.me.name or "") > 0)
    # All that the program had in mind is gone, as after a new start.
    r.controller._planner = RulePlanner(PurseFile(tmp_path, lambda: "here:7900"))
    await r.until(r.changed)
    await r.until(lambda: r.world.bank == 7_000_000)
    await r.until(lambda: purse.load(r.world.me.name or "") == 0)


def test_the_purse_keeps_servers_and_characters_apart(tmp_path: Path) -> None:
    here, there = (PurseFile(tmp_path, lambda at=at: at) for at in ("a:1", "b:1"))  # type: ignore[misc]
    here.save("甲", 500)
    here.save("乙", 7)
    assert (here.load("甲"), here.load("乙"), there.load("甲")) == (500, 7, 0)
    here.save("甲", 0)
    assert (here.load("甲"), here.load("乙")) == (0, 7)
    (tmp_path / "bank.json").write_text("{half", encoding="utf-8")
    assert here.load("乙") == 0


async def test_what_no_storage_takes_is_told_by_name(tmp_path: Path) -> None:
    r = run(tmp_path, lambda world: world.not_stored.add(BOW))
    await r.until(lambda: any("坎普茲弓" in reason and "存不進倉庫" in reason for reason in r.reasons))
    assert r.world.has(BOW) == 1 and not r.changed()


async def test_the_clothes_of_the_academy_are_sold_for_nobody_else_takes_them(tmp_path: Path) -> None:
    """Seen live: a knight with 1,300,000 Zeny stood before the storage with four of them, each weighing next to
    nothing, and tried for ever."""

    def outworn(world: CourseWorld) -> None:
        for at, item_id in enumerate((2352, 2112, 2510)):
            CATEGORIES[item_id], WEIGHTS[item_id] = "equipment", 1
            more = {"identified": True, "refine": 0, "cards": (), "options": (), "damaged": False}
            world.bag.append(BagItem(90 + at, item_id, 1, f"{item_id}-0", str(item_id), "equipment", 1, **more))
            world.not_stored.add(item_id)
            world.pays[item_id] = 0
            world.me = replace(world.me, weight=(world.me.weight or 0) + 1)

    r = run(tmp_path, outworn)
    await r.until(r.changed)
    assert not any("存不進倉庫" in reason for reason in r.reasons)


async def test_the_fee_for_the_storage_does_not_send_us_back_to_the_hunt(tmp_path: Path) -> None:
    """Just enough: 1,288,000 Zeny, and the Kafra takes 40 of them before the quest is begun."""

    def just_enough(world: CourseWorld) -> None:
        world.me = replace(world.me, zeny=1_288_000)

    r = run(tmp_path, just_enough)
    await r.until(r.changed, 4_000)


async def test_nobody_begins_without_the_money(tmp_path: Path) -> None:
    def poor(world: CourseWorld) -> None:
        world.me = replace(world.me, zeny=DONATION - 1)

    r = run(tmp_path, poor)
    await r.until(lambda: r.world.me.map == FIELD and r.world._attacking is not None)
    assert not r.world.said


async def test_whoever_has_read_the_book_goes_on_from_there(tmp_path: Path) -> None:
    """Started anew in the middle, with a full bag and hardly any money."""

    def half(world: CourseWorld) -> None:
        world.quests = [Quest(1000, "進階")]
        world.me = replace(world.me, zeny=500)
        world.give(ARROW, 100)

    r = run(tmp_path, half)
    await r.until(r.changed)
    assert isinstance(r.world, Juno) and not r.world.sent_away and not r.world.said


def test_the_valkyrie_takes_every_plain_second_job() -> None:
    from ro_agent.config.job_quests import read

    quest = read(PRESETS)["轉生"]
    assert {7, 8, 9, 10, 11, 12, 14, 15, 16, 17, 18, 19, 20} <= quest.before and not {4008, 23, 24} & quest.before
    assert quest.base_level == 99 and quest.job_level == 50
