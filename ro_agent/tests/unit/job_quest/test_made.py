"""What somebody makes for the list of gear (config/gear_goals.py), from the settings of the player to the piece on the
head or in the hand: an NPC for materials and a fee, and a blacksmith with his own hammer, who fails now and then."""

from __future__ import annotations

from collections.abc import Callable, Sequence
from dataclasses import dataclass, replace
from pathlib import Path
from typing import Any

import pytest
from quest_world import PRESETS, warper

from ro_agent.behavior import wishes
from ro_agent.behavior.job_quest.gather import CHANGES
from ro_agent.behavior.planner import RulePlanner
from ro_agent.config import gear_goals
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.loader import FileProfileLoader
from ro_agent.engine.controller import Controller
from ro_agent.engine.ports import Command, CommandKind
from ro_agent.engine.types import ActionKind, Mode, RunState, SkillState, SkillTarget
from ro_agent.sources.mock import MockSink, MockSource
from ro_agent.sources.mock_scenarios import Scenario
from ro_agent.sources.mock_town import (
    CATEGORIES,
    FIELD,
    INDOORS,
    JELLOPY,
    KAFRA,
    NAMES,
    PLACES,
    TOWN,
    WARPER,
    WEIGHTS,
    WING,
    Npc,
    Page,
    Script,
    TownWorld,
    kafra,
    new_item,
)
from ro_agent.sources.mock_town import standard as town_with_fields

BLACKSMITH, RED_POTION = 10, 501
STEEL, IRON, HAMMER, MASK, KNIFE = 999, 998, 613, 2292, 1201
CARD = 4092
FORGING, SHOUT = 98, 155
OLD, SMITHY = (176, 140), (180, 140)
MASK_FEE, HAMMER_FEE = 2_000, 1_000
COUNTERS = (152, 326), (151, 29)
WORDS = {STEEL: "鋼鐵", IRON: "鐵", HAMMER: "鋼鐵錘子", MASK: "鋼鐵面具", KNIFE: "短刀", CARD: "邪骸礦工卡片"}
PLACE = {"map": "mjo_dun03", "map_name": "妙勒尼廢礦 3樓", "hunt": [[1169, "邪骸礦工"]], "bosses": []}
PLACE |= {"waypoints": [[60, 60], [100, 60]]}
HUNT = {"map": "mjo_dun03", "mobs": [[1169, 44, 1151, 77, 78, 200]], "kills_h": 479}
PLAN = """plans:
  打鐵:
    mode: active
    home: 普隆德拉
    route: 自動
    server_features: {{ tw_warper: true, drop_rate: 100 }}
    town_service: {{ gear_shops: [] }}
    items: {{ gear: {{ enabled: true, other_towns_from_level: 0 }}, equipment: sell, craft: {{ {craft} }} }}
"""


def gather(has: dict[int, int]) -> dict[str, Any]:
    items = [{"item": i, "name": WORDS.get(i, "傑勒比結晶"), "count": n, "from": [PLACE]} for i, n in has.items()]
    return {"when": {}, "do": "gather", "key": "1", "items": items}


def talk(at: tuple[int, int], has: dict[int, int], fee: int, *answers: str) -> dict[str, Any]:
    about = {"when": {"has": {str(i): n for i, n in has.items()}}, "do": "talk", "cost": fee, "touch": False}
    where = {"npcs": [[INDOORS, *at]], "town": TOWN, "near": [INDOORS, TOWN]}
    return about | where | {"answers": [[text, "", "", ""] for text in answers]}


def listed(item: int, slot: int, steps: list[dict[str, Any]], needs: dict[str, Any]) -> gear_goals.GearGoals:
    """A career that wants this one piece."""
    name = f"{WORDS[item]}（那一家）"
    row = {"job": f"piece:{name}", "name": name, "ids": [], "from": [], "zeny": needs["zeny"], "quests": []}
    piece = row | {"keep": [], "weapon": None, "piece": item, "steps": steps}
    way = {"kind": "forge" if "skill" in needs else "craft", "piece": name, "needs": needs}
    goal = {"from": 50, "slot": slot, "slots": slot, "item": item, "name": WORDS[item], "level": 1}
    goal |= {"jobs": [BLACKSMITH], "weapon": slot == 2, "get": [way]}
    career = {"name": "機甲神匠", "ids": [0, 5, BLACKSMITH], "styles": [], "goals": [goal]}
    return gear_goals.GearGoals.from_data({"careers": [career], "pieces": [piece], "penalty": []})


def part(item: int, count: int, **more: Any) -> dict[str, Any]:
    return {"item": item, "count": count, "hunts": [HUNT]} | more


MASK_OF_STEEL = listed(
    MASK,
    512,
    [talk(OLD, {STEEL: 50}, MASK_FEE, "什麼事？", "嗯……不錯。好吧。"), gather({STEEL: 50})],
    {"zeny": MASK_FEE, "parts": [part(STEEL, 50)]},
)
METALS = {IRON: 1, JELLOPY: 10}
OWN_KNIFE = listed(
    KNIFE,
    2,
    [
        {"when": {"has": {"998": 1, "909": 10, "613": 1}}, "do": "make", "makes": KNIFE, "tool": HAMMER},
        talk(SMITHY, METALS, HAMMER_FEE, "購買鍛造用品", "鋼鐵錘子 - 1000 Zeny"),
        gather(METALS),
    ],
    {
        "zeny": 0,
        "skill": [FORGING, 1],
        "parts": [part(IRON, 1), part(JELLOPY, 10), part(HAMMER, 1, price=HAMMER_FEE, hunts=[])],
    },
)


def knife_with_a_card() -> gear_goals.GearGoals:
    """The one in the hand is what the list wants, and what belongs into its hole falls in the mine."""
    name = f"{WORDS[CARD]}（{PLACE['map_name']}）"
    hunt = {"when": {"lacks": {str(CARD): 1}}} | {k: v for k, v in gather({CARD: 1}).items() if k != "when"}
    piece = {"job": f"piece:{name}", "name": name, "ids": [], "from": [], "zeny": 0, "quests": [], "keep": []}
    piece |= {"weapon": None, "piece": CARD, "steps": [hunt]}
    goal = {"from": 50, "slot": 2, "slots": 2, "item": KNIFE, "name": WORDS[KNIFE], "level": 1, "jobs": [BLACKSMITH]}
    goal |= {"weapon": True, "holes": 1, "cards": [[CARD, WORDS[CARD]]], "get": []}
    goal |= {"card_from": [{"kind": "drop", "from": 50, "piece": name, "most_ms": 7_200_000} | HUNT]}
    career = {"name": "機甲神匠", "ids": [0, 5, BLACKSMITH], "styles": [], "goals": [goal]}
    return gear_goals.GearGoals.from_data({"careers": [career], "pieces": [piece], "penalty": []})


@pytest.fixture(autouse=True)
def known(monkeypatch: pytest.MonkeyPatch) -> None:
    for item_id, name in WORDS.items():
        monkeypatch.setitem(NAMES, item_id, name)
        monkeypatch.setitem(WEIGHTS, item_id, 10)
        kind = "equipment" if item_id in (MASK, KNIFE) else "usable" if item_id == HAMMER else "etc"
        kind = "card" if item_id == CARD else kind
        monkeypatch.setitem(CATEGORIES, item_id, kind)
    monkeypatch.setitem(PLACES, MASK, 512)
    monkeypatch.setitem(PLACES, KNIFE, 2)


@dataclass
class SmithWorld(TownWorld):
    paid: int = 0

    def _pay(self, zeny: int) -> None:
        super()._pay(zeny)
        self.paid += zeny


def old_smith(world: TownWorld) -> Script:
    yield Page("next", "[老鐵匠]\n可是……")
    if (yield Page("menu", "我發明了一樣東西。", ("什麼事？", "……"))) != 0:
        yield Page("close", "[老鐵匠]\n……")
        return
    if (yield Page("menu", "50 個鋼鐵和 2000 Zeny。", ("嗯……不錯。好吧。", "它是怎麼用的？"))) != 0:
        yield Page("close", "[老鐵匠]\n蓋住臉用的。")
        return
    if world.has(STEEL) < 50 or (world.me.zeny or 0) < MASK_FEE:
        yield Page("close", "[老鐵匠]\n你沒有我要的東西。")
        return
    world._take(STEEL, 50)
    world._pay(MASK_FEE)
    world.give(MASK, 1)
    yield Page("close", "[老鐵匠]\n好好用它！")


def smithy(world: TownWorld) -> Script:
    if (yield Page("menu", "要什麼？", ("購買鐵砧", "購買鍛造用品", "購買金屬", "精煉原石", "取消"))) != 1:
        yield Page("close", "再見。")
        return
    tools = (
        "攜帶用熔礦爐 - 150 Zeny",
        "鋼鐵錘子 - 1000 Zeny",
        "黃金錘子 - 3000 Zeny",
        "神之金屬錘子 - 5000 Zeny",
        "取消。",
    )
    if (yield Page("menu", "挑吧。", tools)) == 1:
        world._pay(HAMMER_FEE)
        world.give(HAMMER, 1)
    yield Page("close", "謝謝光臨。")


class Run:
    def __init__(
        self,
        folder: Path,
        bag: dict[int, int],
        change: Callable[[SmithWorld], None] = lambda world: None,
        craft: str = "",
        skills: Sequence[int] = (FORGING,),
    ) -> None:
        def made(world: TownWorld) -> None:
            assert isinstance(world, SmithWorld)
            town_with_fields(world)
            world.prices |= {WING: 300, RED_POTION: 10}
            dealer = next(npc for npc in world.npcs if npc.shop)
            counters = [Npc(KAFRA + 5_000 * n, "卡普拉 職員", TOWN, at, kafra) for n, at in enumerate(COUNTERS)]
            smiths = Npc(910, "鐵匠", INDOORS, OLD, old_smith), Npc(911, "Christopher", INDOORS, SMITHY, smithy)
            world.npcs = [*counters, dealer, *smiths, Npc(WARPER, "免費傳送師", FIELD, (166, 372), warper)]
            world.me = replace(world.me, job_id=BLACKSMITH, job_name="鐵匠", base_level=60, job_level=40, zeny=100_000)
            world.me = replace(world.me, hp=5_000, max_hp=5_000, max_weight=30_000)
            world.skills = [SkillState(1, 9, SkillTarget.PASSIVE, "基本技能", 0, 0, 0)]
            world.skills += [SkillState(i, 3, SkillTarget.PASSIVE, "製作短劍", 0, 0, 0) for i in skills]
            # Else the merchant in us goes to learn it first (job_quest/lessons.py).
            world.skills.append(SkillState(SHOUT, 1, SkillTarget.SELF, "大聲吶喊", 0, 0, 0))
            world.bag = [item for item in world.bag if item.category != "equipment"]
            world.bag += [new_item(60 + n, item, count) for n, (item, count) in enumerate(bag.items())]
            world.forges = {HAMMER: {KNIFE: METALS}}
            change(world)

        book = folder / "設定.yaml"
        book.write_text(PLAN.format(craft=craft), encoding="utf-8")
        load = FileProfileLoader(PRESETS, None, JsonCatalog.demo(), None, book)
        self.source = MockSource(Scenario("made", "", made, load.load("打鐵"), SmithWorld), seed=5)
        self.controller = Controller(
            source=self.source,
            sink=MockSink(self.source),
            planner=RulePlanner(),
            profile=self.source.profile,
            run_id="made",
            mode=Mode.ACTIVE,
            loader=load,
        )
        self.reasons: list[str] = []

    @property
    def world(self) -> SmithWorld:
        assert isinstance(self.source.world, SmithWorld)
        return self.source.world

    def wears(self, item_id: int) -> bool:
        return any(item.item_id == item_id and item.equipped for item in self.world.bag)

    async def until(self, done: Callable[[], bool], steps: int = 6_000) -> None:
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
        raise AssertionError((self.world.me.map, self.world.me.cell, self.world.bag, self.reasons[-20:]))


async def test_an_npc_makes_it_for_what_we_have_and_for_his_fee_once(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch
) -> None:
    monkeypatch.setattr(gear_goals, "read", lambda presets: MASK_OF_STEEL)
    run = Run(tmp_path, {STEEL: 60})
    await run.until(lambda: run.wears(MASK))
    assert run.world.has(STEEL) == 10 and run.world.paid - MASK_FEE in range(0, 1_000)
    await run.until(lambda: run.world.now_ms > 400_000)
    assert run.world.has(MASK) == 1


@pytest.mark.parametrize("craft", ["npc: false", "max_zeny: 1999"])
async def test_it_is_not_made_against_the_will_of_the_player(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch, craft: str
) -> None:
    monkeypatch.setattr(gear_goals, "read", lambda presets: MASK_OF_STEEL)
    run = Run(tmp_path, {STEEL: 60}, craft=craft)
    await run.until(lambda: run.world.now_ms > 300_000)
    assert not run.world.has(MASK)


async def test_a_smith_buys_a_hammer_and_tries_until_it_is_well_made(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch
) -> None:
    monkeypatch.setattr(gear_goals, "read", lambda presets: OWN_KNIFE)
    run = Run(tmp_path, {IRON: 2, JELLOPY: 20}, lambda world: world.forge_ends.append(False))
    await run.until(lambda: run.wears(KNIFE))
    made = [args for kind, args in run.world.done if kind is ActionKind.MAKE]
    assert made == [{"item": KNIFE}] * 2
    assert not run.world.has(IRON) and not run.world.has(HAMMER) and run.world.paid >= 2 * HAMMER_FEE


@pytest.mark.parametrize(("skills", "craft"), [((), ""), ((FORGING,), "forge: false")])
async def test_nobody_forges_who_does_not_know_how_or_may_not(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch, skills: Sequence[int], craft: str
) -> None:
    monkeypatch.setattr(gear_goals, "read", lambda presets: OWN_KNIFE)
    run = Run(tmp_path, {IRON: 2, JELLOPY: 20}, craft=craft, skills=skills)
    await run.until(lambda: run.world.now_ms > 300_000)
    assert not run.world.has(KNIFE) and not run.world.has(HAMMER)


async def test_without_a_list_no_second_hammer_is_paid_for(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(gear_goals, "read", lambda presets: OWN_KNIFE)
    run = Run(tmp_path, {IRON: 2, JELLOPY: 20}, lambda world: setattr(world, "no_bench", True))
    await run.until(lambda: run.world.now_ms > 900_000, 20_000)
    used = [args for kind, args in run.world.done if kind is ActionKind.USE_ITEM and args["item_id"] == HAMMER]
    assert len(used) == 1 and not run.world.has(HAMMER)


def armed(world: SmithWorld) -> None:
    world.bag.append(replace(new_item(90, KNIFE, 1), equipped=True, worn_in=2, slots=1, identified=True))


def called_off(run: Run) -> int:
    """A reason stays the same for as long as nothing else is done."""
    return len([reason for reason in run.reasons if reason == "任務告一段落，換回平常的設定"])


async def test_a_hunt_for_a_card_is_not_called_off_by_its_own_settings(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch
) -> None:
    """Seen live on 2026-12-31: a ranger of 145 stood in Prontera for ever. What the settings of the hunt say to keep
    of the card was taken for the player's word that it is to be left alone. So there was nothing to hunt for, the usual
    settings came back, and with them the wish for the card: twice a second."""
    monkeypatch.setattr(gear_goals, "read", lambda presets: knife_with_a_card())
    run = Run(tmp_path, {}, armed)
    await run.until(lambda: run.world.now_ms > 60_000)
    assert not called_off(run)
    assert WORDS[CARD] in run.controller.view().profile_text


async def test_what_is_wanted_and_not_wanted_by_turns_is_left_alone(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch
) -> None:
    """Whatever the two are that do not agree. Here it is the mistake above, made once more."""
    monkeypatch.setattr(gear_goals, "read", lambda presets: knife_with_a_card())
    monkeypatch.setattr(wishes, "_is_of_the_errand", lambda s, ref: False)
    run = Run(tmp_path, {}, armed)
    await run.until(lambda: run.world.now_ms > 90_000)
    assert called_off(run) == CHANGES
    assert WORDS[CARD] not in run.controller.view().profile_text and run.world.me.map != TOWN
