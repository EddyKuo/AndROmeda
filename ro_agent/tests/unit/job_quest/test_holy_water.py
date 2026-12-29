"""Holy water, which no shop sells and no monster on our way drops: by a coin of the Eden market, or by a bet that was
won on the monsters of Hugel (ro_agent/job_quests/parts/holy_water.yaml)."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import dataclass, field, replace
from functools import partial
from pathlib import Path

import pytest
from course_world import CourseWorld, Run
from quest_world import PRESETS

from ro_agent.behavior.job_quest import race
from ro_agent.config.job_quests import QuestStep, read
from ro_agent.engine.types import Cell, Quest
from ro_agent.sources.mock_town import NAMES, WEIGHTS, Npc, Page, Script, TownWorld

WATER, ROSARY, COIN, TICKET, MEDAL, BADGE = 523, 2608, 7642, 7514, 7515, 22508
HALL, MARKET, TRACK, HUGEL = "moc_para01", "paramk", "p_track01", "hugel"
# Luck and HP; the third stops least.
RUNNERS = {1: (5, 40), 2: (15, 60), 3: (35, 45), 4: (45, 10), 5: (65, 5), 6: (25, 55)}
SOLD_FOR = 300_000


@dataclass
class HugelWorld(CourseWorld):
    """The race, and the way into the market."""

    # What the race does: which one wins each time.
    winners: list[int] = field(default_factory=lambda: [3])
    # When it began to be open; None: it has never been.
    opened_ms: int = 0
    bets: list[int] = field(default_factory=list)
    entrances: list[int] = field(default_factory=list)

    OPEN_MS, RUN_MS, CLAIM_MS = 60_000, 30_000, 60_000

    def stage(self) -> str:
        since = self.now_ms - self.opened_ms
        if since < self.OPEN_MS:
            return "open"
        if since < self.OPEN_MS + self.RUN_MS:
            return "running"
        return "over"

    def advance(self, tick_ms: int) -> None:
        super().advance(tick_ms)
        if self.now_ms - self.opened_ms >= self.OPEN_MS + self.RUN_MS + self.CLAIM_MS:
            self.opened_ms = self.now_ms
            if self.me.map == TRACK:
                self.enter(HUGEL, (63, 73), expected=False)
        there = {"open": 700, "over": 701}.get(self.stage())
        self.npcs = [npc for npc in self.npcs if npc.unit_id not in (700, 701) or npc.unit_id == there]
        if there and all(npc.unit_id != there for npc in self.npcs):
            cell, talk = ((73, 22), seller) if there == 700 else ((67, 45), giver)
            self.npcs = [*self.npcs, Npc(there, "賽跑", TRACK, cell, talk)]


def seller(world: TownWorld) -> Script:
    assert isinstance(world, HugelWorld)
    yield Page("next", "請從名單中選一隻。")
    picked = yield Page("menu", "請從名單中選一隻。", ("魔物狀態", *(f"魔物{n}" for n in RUNNERS)))
    if picked == 0:
        lines = "\n".join(f"魔物{n} [^CC6600幸運^000000：{a}] [^EE0000HP^000000：{b}]" for n, (a, b) in RUNNERS.items())
        yield Page("close", lines)
        return
    assert isinstance(picked, int) and not world.has(TICKET)
    world.bets.append(picked)
    world.give(TICKET, 1)
    yield Page("close", "請稍候。")


def giver(world: TownWorld) -> Script:
    assert isinstance(world, HugelWorld)
    if not world.has(TICKET):
        yield Page("close", "哈囉。")
        return
    yield Page("next", "你好。")
    if world.bets[-1] != world.winners[(len(world.bets) - 1) % len(world.winners)]:
        yield Page("close", "雖然你上一場比賽\n沒有押中獲勝的魔物，\n但希望你下次好運～")
        return
    if (yield Page("menu", "要兌換嗎？", ("好，麻煩你了。", "不，謝謝。"))) != 0:
        yield Page("close", "真的嗎？")
        return
    if (yield Page("text", "請問你的名字是？")) != world.me.name:
        yield Page("close", "名字不對。")
        return
    yield Page("next", "啊，角色。\n現在輸入你的票券兌換號碼，\n就可以換獎牌。\n你的票券兌換號碼是 ^FF0000417^000000。")
    if (yield Page("number", "")) != 417:
        yield Page("close", "號碼不對。")
        return
    yield Page("close", "請收下獎牌！")
    world._take(TICKET, 1)
    world.give(MEDAL, 4)


def guide(world: TownWorld) -> Script:
    yield Page("menu", "要離開嗎？", ("是", "否"))
    yield Page("close", "再見。")
    world.enter(HUGEL, (63, 73), expected=False)


def eckar(world: TownWorld) -> Script:
    assert isinstance(world, HugelWorld)
    yield Page("next", "歡迎。")
    yield Page("menu", "需要什麼？", ("魔物賽跑說明", "參加魔物賽跑"))
    yield Page("menu", "要參加嗎？", ("好，麻煩你了。", "不，謝謝。"))
    world.entrances.append(world.now_ms)
    if world.stage() == "over":
        yield Page("close", "請稍候。")
        return
    if world.has(TICKET):
        world._take(TICKET, 1)
    fee = 2_000 if world.stage() == "open" else 500
    if fee == 500:
        yield Page("menu", "要進去看嗎？", ("進入", "取消"))
    yield Page("close", "請。")
    world.me = replace(world.me, zeny=(world.me.zeny or 0) - fee)
    world.enter(TRACK, (75, 41), expected=False)


def wayne(world: TownWorld) -> Script:
    yield Page("menu", "你好。", ("兌換神奇的獎牌", "取消"))
    yield Page("menu", "幾個？", ("1 Prize medal", "3 Prize medal", "7 Prize medal"))
    assert (yield Page("menu", "哪一種？", ("1 Royal Jelly", "6 瓶聖水"))) == 1
    yield Page("close", "拿去吧。")
    world._take(MEDAL, 3)
    world.give(WATER, 6)


def joins(world: TownWorld) -> Script:
    yield Page("menu", "你好。", ("加入伊甸園。", "取消。"))
    yield Page("menu", "要加入嗎？", ("好，我要加入。", "不要。"))
    yield Page("text", "你叫什麼名字？")
    world.give(BADGE, 1)
    yield Page("close", "歡迎。")


def carries(answer: str, place: str, cell: Cell, world: TownWorld) -> Script:
    assert world.has(BADGE)
    yield Page("menu", "要去嗎？", ("取消", answer))
    yield Page("close", "走吧。")
    world.enter(place, cell, expected=False)


def prepared(sold: bool, change: Callable[[HugelWorld], None] = lambda _: None) -> Callable[[CourseWorld], None]:
    def build(world: CourseWorld) -> None:
        assert isinstance(world, HugelWorld)
        world.quests = [Quest(3013, "轉職")]
        ways = (WATER, TICKET, MEDAL, COIN, BADGE)
        world.bag = [item for item in world.bag if item.item_id not in ways]
        world.give(ROSARY, 1)
        for number in (TICKET, MEDAL, COIN, BADGE):
            NAMES.setdefault(number, f"物品{number}")
            WEIGHTS.setdefault(number, 1)
        ours = {(HUGEL, (71, 83)), (HUGEL, (58, 72))}
        world.npcs = [npc for npc in world.npcs if (npc.map, npc.cell) not in ours]
        for npc in world.npcs:
            if npc.map == MARKET and not sold:
                npc.sells = frozenset()
        world.npcs += [
            Npc(710, "出口引導員", TRACK, (76, 36), guide),
            Npc(711, "愛卡樂 伊樂伯特", HUGEL, (58, 72), eckar),
            Npc(712, "偉吟", HUGEL, (71, 83), wayne),
            Npc(713, "秘書", HALL, (27, 35), joins),
            Npc(714, "門", HALL, (47, 39), partial(carries, "進去。", HALL, (106, 14))),
            Npc(715, "騙子", HALL, (106, 38), partial(carries, "前往伊甸園市集！", MARKET, (97, 17))),
        ]
        change(world)

    return build


async def test_a_coin_of_the_eden_market_is_changed_for_it(tmp_path: Path) -> None:
    run = Run(tmp_path, "crusader", 0, prepared(sold=True), world=HugelWorld)
    world, walked = run.world, []

    def bought() -> bool:
        if world.me.map != MARKET and run.reasons[-1].startswith(f"和商人交易：前往 {MARKET}"):
            walked.append(run.reasons[-1])
        return world.has(WATER) > 0

    await run.until(bought, 3_000)
    assert world.has(BADGE) and not world.bets and not world.has(COIN)
    # No way leads there. Seen live: two minutes for nothing.
    assert not walked


async def test_without_a_coin_it_is_won_at_the_races(tmp_path: Path) -> None:
    run = Run(tmp_path, "crusader", 0, prepared(sold=False), world=HugelWorld)
    world = run.world
    assert isinstance(world, HugelWorld)
    # The first time another one comes in first.
    world.winners = [1, 3]
    await run.until(lambda: world.has(WATER) > 0, 12_000)
    assert world.bets == [3, 3] and world.has(WATER) == 6


def test_the_one_that_stops_least_is_bet_on() -> None:
    assert race.best(RUNNERS) == 3
    assert race.shown("Monster 1 [Luck: 5] [HP: 40]\nMonster 2 [Luck: 65] [HP: 7]") == {1: (5, 40), 2: (65, 7)}


@pytest.mark.parametrize("job", ["十字軍", "賢者"])
def test_nobody_has_to_bring_it(job: str) -> None:
    quest = read(PRESETS)[job]
    assert not quest.awaits

    def gets(step: QuestStep) -> bool:
        return any(item == WATER for item, _ in step.when.lacks)

    assert [step.do for step in quest.steps if gets(step)] == ["race", "talk", "talk", "talk", "gather"]
