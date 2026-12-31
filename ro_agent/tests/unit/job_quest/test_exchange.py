"""What is paid with tokens of a quest (gear_goals/exchanges): first the quests that bring them, then a word with the
one who takes them, his shop, and the piece is on; and the plates that have to be broken on the way."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import dataclass, replace
from pathlib import Path
from typing import Any

import pytest
import test_made
from quest_world import PRESETS
from test_eden_quests import at
from test_made import BLACKSMITH, MASK, SMITHY, Run, SmithWorld, known, talk

from ro_agent.behavior.aims import AIMS
from ro_agent.behavior.job_quest import chains, choice, exchange
from ro_agent.behavior.job_quest.state import QuestMemory, QuestTalk
from ro_agent.behavior.situation import Halt
from ro_agent.behavior.town import gear_goals as list_of_gear
from ro_agent.config import gear_goals, job_quests
from ro_agent.config.gear_goals import GearGoals
from ro_agent.config.job_quests import from_data, read_chains
from ro_agent.engine.play import Aim
from ro_agent.engine.types import ActionKind, Cell, Intent, Quest, ShopCost, ShopRow, ShopState, TicketState
from ro_agent.rules.geometry import square_distance
from ro_agent.sources.mock_town import CATEGORIES, INDOORS, NAMES, TOWN, WEIGHTS, Npc, Page, Script, TownWorld
from ro_agent.sources.mock_world import Monster, _Order

__all__ = ["known"]

TOKEN, SHARD, PLATE = 6919, 6935, 3455
CHAINS = read_chains(PRESETS)
BANQUET, SAUCE = CHAINS["王宮宴會"], CHAINS["宴會的醬料"]
FEE, HOUR_MS = 500, 3_600_000


def paid_with(tokens: int, fee: int = 0, quests: tuple[str, ...] = (BANQUET.name, SAUCE.name)) -> GearGoals:
    step = talk(SMITHY, {TOKEN: tokens}, fee, "看看裝備") | {"makes": MASK, "trades": [[TOKEN, tokens]]}
    name = "鋼鐵面具（榮譽商人）"
    row = {"job": f"piece:{name}", "name": name, "ids": [], "from": [], "zeny": fee, "quests": []}
    piece = row | {"keep": [], "weapon": None, "piece": MASK, "steps": [step]}
    part = {"item": TOKEN, "count": tokens, "hunts": [], "quests": list(quests)}
    way = {"kind": "barter", "piece": name, "level": 50, "needs": {"zeny": fee, "parts": [part]}}
    goal = {"from": 50, "slot": 512, "slots": 512, "item": MASK, "name": "鋼鐵面具", "level": 1}
    goal |= {"jobs": [BLACKSMITH], "weapon": False, "get": [way]}
    career = {"name": "機甲神匠", "ids": [0, 5, BLACKSMITH], "styles": [], "goals": [goal]}
    return GearGoals.from_data({"careers": [career], "pieces": [piece], "penalty": []})


@pytest.fixture(autouse=True)
def tokens(monkeypatch: pytest.MonkeyPatch, known: None) -> None:
    for item, name in {TOKEN: "榮譽之證", SHARD: "碟子碎片"}.items():
        monkeypatch.setitem(NAMES, item, name)
        monkeypatch.setitem(WEIGHTS, item, 0)
        monkeypatch.setitem(CATEGORIES, item, "etc")


def shopkeeper(world: TownWorld) -> Script:
    if (yield Page("menu", "[榮譽商人]\n要看什麼？", ("看看裝備", "沒事"))) == 0:
        world.swap_only()
    yield Page("close", "[榮譽商人]\n慢慢挑。")


def counter(*rows: ShopRow) -> Callable[[SmithWorld], None]:
    def change(world: SmithWorld) -> None:
        world.npcs += [Npc(950, "榮譽商人", INDOORS, SMITHY, shopkeeper, barter=rows)]
        world.npcs = [npc for npc in world.npcs if npc.unit_id != 911]

    return change


def row(tokens: int, price: int = 0) -> ShopRow:
    return ShopRow(MASK, price, "鋼鐵面具", row=0, cost=(ShopCost(TOKEN, tokens),))


async def test_the_piece_is_had_once_for_what_it_costs(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(gear_goals, "read", lambda presets: paid_with(10, FEE))
    run = Run(tmp_path, {TOKEN: 12}, counter(row(10, FEE)), craft="npc: false")
    await run.until(lambda: run.wears(MASK))
    assert run.world.has(TOKEN) == 2
    # His window is closed again, and we go on with what we do.
    await run.until(lambda: run.world.now_ms > 400_000)
    assert run.world.has(MASK) == 1 and run.world.has(TOKEN) == 2
    assert [kind for kind, _ in run.world.done].count(ActionKind.BARTER_BUY) == 1


@pytest.mark.parametrize("found", [row(11), row(10, FEE + 1), replace(row(10), item_id=MASK + 1)])
async def test_nothing_is_given_for_another_price_or_thing(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch, found: ShopRow
) -> None:
    monkeypatch.setattr(gear_goals, "read", lambda presets: paid_with(10, FEE))
    run = Run(tmp_path, {TOKEN: 20}, counter(found))
    await run.until(lambda: run.world.now_ms > 400_000)
    assert run.world.has(TOKEN) == 20 and not run.world.has(MASK)
    # Nothing was answered that would have closed his window, so we did (exchange.leftover).
    did = [kind for kind, _ in run.world.done]
    assert ActionKind.SHOP_CLOSE in did and run.world._shop_mode is None


def eden(
    folder: Path, level: int, goals: GearGoals | None, *log: Quest, over: tuple[str, ...] = (), tokens: int = 0
) -> Any:
    def change(world: Any) -> None:
        world.me = replace(world.me, job_id=BLACKSMITH, zeny=1_000_000)
        world.quests = list(log)
        if tokens:
            world.give(TOKEN, tokens)

    s = at(folder, level, change=change)
    s.memory.chains.finished |= set(over)
    if goals is not None:
        # Without the shouting that a merchant learns first.
        ours = {quest.name: quest for quest in (BANQUET, SAUCE)}
        # And without a map of the player's own, which nobody leaves for gear.
        settings, config = s.profile.settings, s.profile.settings.config
        config = config.model_copy(update={"lock_map": config.lock_map.model_copy(update={"map": None})})
        settings = settings.model_copy(update={"config": config})
        profile = replace(s.profile, gear_goals=goals, eden_quests=ours, skill_quests={}, settings=settings)
        s = replace(s, context=replace(s.context, profile=profile))
    return s


@pytest.mark.parametrize(
    ("limits", "allowance", "sent"),
    [
        ({"town_service": {"min_zeny_reserve": 1_000_000 - FEE}}, None, True),
        ({"town_service": {"min_zeny_reserve": 1_000_000 - FEE + 1}}, None, False),
        ({"goal": {"max_zeny_spent": FEE - 1}}, None, False),
        ({}, FEE - 1, False),
    ],
)
def test_a_price_is_paid_only_out_of_what_may_be_spent_now(
    tmp_path: Path, limits: dict[str, Any], allowance: int | None, sent: bool
) -> None:
    """It was reckoned with where the way began, and since then something may have been paid. Made up: none of today's
    pieces costs Zeny."""
    goals = paid_with(10, FEE)
    (piece,) = goals.pieces.values()
    s = eden(tmp_path, 105, goals, tokens=10)
    settings, config = s.profile.settings, s.config
    changed = {name: getattr(config, name).model_copy(update=values) for name, values in limits.items()}
    settings = settings.model_copy(update={"config": config.model_copy(update=changed)})
    window = ShopState(True, "950", 1, "barter", (row(10, FEE),))
    frame, profile = replace(s.frame, shop=window), replace(s.profile, settings=settings)
    s = replace(s, context=replace(s.context, frame=frame, profile=profile))
    s.quest, s.memory.town.allowance = piece, allowance
    out = exchange.step(s, s.memory.quest, piece.steps[0], piece.goal)
    if sent:
        assert isinstance(out, Intent) and out.kind is ActionKind.BARTER_BUY and out.args["max_total"] == FEE
    else:
        assert isinstance(out, Halt) and "要 500 Zeny" in out.reason, out


def test_the_quests_of_the_tokens_are_for_whoever_lacks_tokens(tmp_path: Path) -> None:
    goals = paid_with(10)
    assert (found := chains.find(eden(tmp_path, 105, goals))) is not None and found.name == BANQUET.name
    (plan,) = list_of_gear.plans(eden(tmp_path, 105, goals))
    assert plan.way is None and plan.earned_by == {BANQUET.name, SAUCE.name} and "還差 10 個" in plan.why
    assert chains.find(eden(tmp_path, 105, goals, tokens=10)) is None
    # Too low for it, or nothing on the list.
    assert chains.find(eden(tmp_path, 99, goals)) is None
    assert chains.find(eden(tmp_path, 105, GearGoals({}))) is None


def test_what_is_out_of_reach_for_a_hundred_levels_does_not_keep_us_from_the_palace(tmp_path: Path) -> None:
    listed = paid_with(10)
    (career,) = listed.careers.values()
    (goal,) = career.goals
    # The lava leather: on the list from 175 on, but nobody goes there before 215.
    far = replace(goal, level=60, item=MASK + 1, ways=(replace(goal.ways[0], kind="drop", level=215, needs=None),))
    listed = replace(listed, careers={career.name: replace(career, goals=(goal, far))})
    s = eden(tmp_path, 105, listed)
    assert [plan.goal.item for plan in list_of_gear.plans(s)] == [MASK]
    assert (found := chains.find(s)) is not None and found.name == BANQUET.name


def test_the_palace_comes_before_the_course_of_the_same_level() -> None:
    names = list(CHAINS)
    assert names.index(BANQUET.name) < names.index("高階訓練 異界")


def test_without_the_story_there_are_no_daily_ones(tmp_path: Path) -> None:
    s = eden(tmp_path, 105, paid_with(10))
    # The player has written it into eden_quests.never.
    s = replace(s, context=replace(s.context, profile=replace(s.profile, eden_quests={SAUCE.name: SAUCE})))
    (plan,) = list_of_gear.plans(s)
    assert plan.way is None and not plan.earned_by and chains.find(s) is None
    # It was done before that.
    s.memory.chains.finished.add(BANQUET.name)
    assert chains.find(s) is not None


def test_the_console_tells_how_many_tokens_are_there(tmp_path: Path) -> None:
    def told(tokens: int) -> list[Aim]:
        s = eden(tmp_path, 105, paid_with(10), tokens=tokens)
        return [aim for aims in AIMS for aim in aims(s) if aim.name == "裝備"]

    # The names of things come from the client; there is none here.
    assert told(4) == [Aim("裝備", f"鋼鐵面具，做任務拿{TOKEN}", 4, 10, "個")]
    assert told(10) == [Aim("裝備", "鋼鐵面具，收集材料去換")]


def test_the_daily_ones_come_after_the_story_and_again_after_a_day(tmp_path: Path) -> None:
    goals = paid_with(50)
    found = chains.find(eden(tmp_path, 105, goals, over=(BANQUET.name,)))
    assert found is not None and found.name == SAUCE.name and SAUCE.chain is not None
    waits = Quest(SAUCE.chain.again, "明天再來", True, (), HOUR_MS)
    assert chains.find(eden(tmp_path, 105, goals, waits, over=(BANQUET.name,))) is None
    ready = replace(waits, ends_at_ms=1)
    again = chains.find(eden(tmp_path, 105, goals, ready, over=(BANQUET.name,)))
    assert again is not None and again.name == SAUCE.name


@pytest.mark.parametrize("talking", [True, False])
def test_the_story_is_written_down_before_its_reward_is_spent(tmp_path: Path, talking: bool) -> None:
    s = eden(tmp_path, 105, paid_with(10), tokens=10)
    assert BANQUET.chain is not None
    said = QuestTalk("1:1", s.now, s.now, BANQUET.steps[-1], BANQUET.goal) if talking else None
    s.memory.chosen, s.memory.chains.name = BANQUET, BANQUET.name
    s.memory.quest = QuestMemory(job=BANQUET.job, heard=BANQUET.chain.finished[0], talk=said)
    choice.choose(s)
    assert s.quest is not None and s.quest.piece == (0 if talking else MASK)
    assert (BANQUET.name in s.memory.chains.finished) is not talking


@dataclass
class PlateWorld(SmithWorld):
    """A cook who gives tokens for shards; every second plate has one in it, and they come back after a while."""

    broken: int = 0
    begun: bool = False

    def enter(self, name: str, cell: Cell, *, expected: bool) -> None:
        super().enter(name, cell, expected=expected)
        self.lay()

    def lay(self) -> None:
        for n in range(3 if self.me.map == INDOORS else 0):
            self.add(Monster(800 + 10 * self.broken + n, PLATE, "碟仙惡靈", (184 + n, 146), hp=1, bite=(0, 0)))

    def _begin(self, order: _Order) -> None:
        super()._begin(order)
        target = self._monster(order.intent.args.get("target")) if order.intent.kind is ActionKind.ATTACK else None
        if target is None or target.class_id != PLATE or square_distance(target.cell, self.me.cell or (0, 0)) <= 1:
            return
        # A table stands between: the server says nothing, and nothing happens.
        self._attacking = None
        order.ticket = replace(order.ticket, state=TicketState.SENT)

    def _hit(self, monster: Monster, damage: int) -> None:
        super()._hit(monster, damage)
        if monster.class_id != PLATE:
            return
        self.broken += 1
        if self.broken % 2:
            self.give(SHARD, 1)
        if not any(each.class_id == PLATE for each in self.monsters):
            self.lay()


def cook(world: TownWorld) -> Script:
    if (yield Page("menu", "[王室廚師]\n碟子又飛走了！", ("我來幫忙", "真可憐"))) != 0:
        yield Page("close", "[王室廚師]\n……")
        return
    if world.has(SHARD) >= SHARDS:
        world._take(SHARD, SHARDS)
        world.give(TOKEN, 10)
        yield Page("close", "[王室廚師]\n謝謝，拿去吧。")
        world.quests = [Quest(AGAIN, "明天再來", True, (), world.now_ms + 24 * HOUR_MS)]
        return
    world.quests = [Quest(PLATES, "打破碟子", False, ())]
    yield Page("close", "[王室廚師]\n打破它們，把碎片拿來。")


SHARDS, PLATES, AGAIN = 4, 11426, 11427
OVEN = (184, 134)


def errand() -> dict[str, Any]:
    """As presets/eden_quests.json has them, with fewer shards."""
    row = {"job": "chain:碗盤", "name": "碗盤", "ids": [], "from": [], "zeny": 0, "base_level": 50, "job_level": 0}
    row |= {"quests": [PLATES, AGAIN], "keep": [SHARD], "weapon": None}
    row["chain"] = {"kind": "token", "levels": [50, 275], "again": AGAIN, "brings": [TOKEN, 10]}
    log = {"quests": [PLATES]}
    plates = {"npcs": [[INDOORS, 184, 146]], "town": TOWN, "near": [INDOORS, TOWN], "smash": PLATE, "text": "碟仙惡靈"}
    begin, bring = talk(OVEN, {}, 0, "我來幫忙"), talk(OVEN, {}, 0, "我來幫忙")
    steps = [
        bring | {"when": log | {"has": {str(SHARD): SHARDS}}},
        plates | {"when": log | {"lacks": {str(SHARD): SHARDS}}, "do": "smash"},
        begin | {"when": {"no_quest": True}},
    ]
    return row | {"steps": steps}


async def test_from_the_plates_to_the_piece(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    quest = from_data(errand())
    monkeypatch.setattr(test_made, "SmithWorld", PlateWorld)
    monkeypatch.setattr(gear_goals, "read", lambda presets: paid_with(10, quests=(quest.name,)))
    monkeypatch.setattr(job_quests, "read_chains", lambda presets: {quest.name: quest})

    def change(world: SmithWorld) -> None:
        counter(row(10))(world)
        world.npcs.append(Npc(951, "王室廚師", INDOORS, OVEN, cook))

    run = Run(tmp_path, {}, change)
    await run.until(lambda: run.wears(MASK))
    world = run.world
    assert isinstance(world, PlateWorld)
    # Every one with a plain blow, and no more of them than it took.
    assert world.broken in (2 * SHARDS - 1, 2 * SHARDS) and not world.has(SHARD) and not world.has(TOKEN)
    # What it was for is there: nobody goes again when the day is over.
    world.quests = []
    await run.until(lambda: run.world.now_ms > 600_000)
    assert not world.quests


def test_the_step_with_the_plates_is_read() -> None:
    (step,) = [step for step in CHAINS["宴會的碗盤"].steps if step.do == "smash"]
    assert (step.smash, step.npcs[0][0], step.when.lacks) == (PLATE, "prt_cas", ((SHARD, 15),))
