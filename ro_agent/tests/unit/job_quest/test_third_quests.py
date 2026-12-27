"""What the way to a third job asks for beyond the usual."""

from __future__ import annotations

import json
from dataclasses import replace
from pathlib import Path
from types import SimpleNamespace
from typing import Any

import pytest
from course_world import CourseWorld, Run
from quest_world import PRESETS

from ro_agent.behavior.job_quest import run as quest_run
from ro_agent.behavior.job_quest.beset import KEEP_WINGS
from ro_agent.behavior.job_quest.dialog import type_in
from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.town import departure, goods, potions
from ro_agent.config import job_quests
from ro_agent.config.job_quests import Input
from ro_agent.config.models import ConfigFile, TeleportSearch
from ro_agent.config.route_layer import quest_layers
from ro_agent.config.yaml_reader import to_data
from ro_agent.engine.types import DialogState, Quest
from ro_agent.rules.potions import KINDS
from ro_agent.sources.mock_world import Monster

DIMIK = 1669


def in_the_core(world: CourseWorld) -> None:
    world.quests = [Quest(10094, "轉職")]
    world.enter("jupe_core2", (149, 288), expected=False)
    world.add(Monster(900, DIMIK, "迪靡克", (146, 286), hp=200, bite=(1, 3), angry=True))


async def test_on_a_way_full_of_monsters_they_are_fought_as_they_come(tmp_path: Path) -> None:
    run = Run(tmp_path, "mechanic", 0, in_the_core)
    await run.until(lambda: any(quest.quest_id == 10095 for quest in run.world.quests))
    assert not run.world.monsters
    begun = next(i for i, reason in enumerate(run.reasons) if "先打掉追來的怪" in reason)
    # Once begun it is ended before we walk on.
    assert sum("NPC 在那裡" in reason for reason in run.reasons[begun:]) == 1, run.reasons
    assert any("先打掉追來的怪" in reason for reason in run.reasons)


async def test_with_wings_to_spare_a_long_way_is_flown(tmp_path: Path) -> None:
    def with_wings(world: CourseWorld) -> None:
        in_the_core(world)
        world.give(601, 20)

    run = Run(tmp_path, "mechanic", 0, with_wings)
    await run.until(lambda: any(quest.quest_id == 10095 for quest in run.world.quests))
    assert any("用飛的碰運氣" in reason for reason in run.reasons)
    assert run.world.has(601) >= KEEP_WINGS


async def test_a_few_steps_from_the_goal_nobody_is_fought(tmp_path: Path) -> None:
    def nearly_there(world: CourseWorld) -> None:
        in_the_core(world)
        _, x, y = next(step for step in world.quest.steps if step.when.quests == (10094,)).npcs[0]
        world.enter("jupe_core2", (x + 6, y), expected=False)
        world.monsters.clear()
        world.add(Monster(900, DIMIK, "迪靡克", (x + 7, y), hp=200, bite=(1, 3), angry=True))

    run = Run(tmp_path, "mechanic", 0, nearly_there)
    await run.until(lambda: any(quest.quest_id == 10095 for quest in run.world.quests))
    assert not any("先打掉追來的怪" in reason for reason in run.reasons)


def test_a_number_shown_some_pages_ago_tells_what_to_write() -> None:
    inputs = [Input("IPOFTUZ", "EFDFJWF", "EFDFJWF"), Input("JQPGUVA", "FGEGKXG", "FGEGKXG")]
    window = DialogState(True, "1:1", "箱子", 9, "text", "HONESTY\n還有一些字母")
    assert type_in(inputs, window) is None
    assert type_in(inputs, window, "DECEIVE\n2\nFGEGKXG\nHONESTY\n") == "JQPGUVA"


def test_what_a_quest_wants_killed_is_no_reason_to_fly() -> None:
    quest = next(q for q in job_quests.read(PRESETS).values() if q.name == "魅影追蹤者")
    step = next(step for step in quest.steps if step.do == "gather")
    wanted = step.items[0]
    layers = {name: json.dumps(to_data(tree)) for name, tree in quest_layers(step, wanted, wanted.places[0]).items()}
    assert '"threat_weight": 0' in layers["monsters"]
    # A champion of the map, with ten times the HP: seen, and off.
    assert "2831" in layers["monsters"] and "on_sight" in layers["monsters"]
    # 190,800 HP: SP for that many blows.
    assert wanted.foe == 2076 and "11624" in layers["items"]
    others = [item for q in job_quests.read(PRESETS).values() for step in q.steps for item in step.items if item.foe]
    assert {item.foe for item in others} == {2076, 2077, 2078}


async def test_without_the_money_for_the_potions_we_hunt_elsewhere_first(tmp_path: Path) -> None:
    """Seen live: back to the shadow with 21 red potions; and the two settings taking turns ten times a second."""

    def poor(world: CourseWorld) -> None:
        world.quests = [Quest(7171, "幻影"), Quest(7168, "SEED")]
        world.enter("prontera", (156, 187), expected=False)
        for item_id in {item.item_id for item in world.bag} & KINDS.keys():
            world._take(item_id, world.has(item_id))
        world.me = replace(world.me, zeny=1_000)

    run = Run(tmp_path, "shadow_chaser", 0, poor)
    names: list[str] = []

    def hunting() -> bool:
        name = run.controller.view().profile_name
        if not names or names[-1] != name:
            names.append(name)
        return len(run.reasons) > 90

    await run.until(hunting)
    assert any("先打怪賺錢" in reason for reason in run.reasons), run.reasons
    assert not any("ice_dun02" in reason for reason in run.reasons), run.reasons
    assert len(names) <= 3, names


async def test_without_a_zeny_the_monsters_of_the_quest_wait(tmp_path: Path) -> None:
    def poor(world: CourseWorld) -> None:
        world.quests = [Quest(3208, "測驗")]
        world.enter("prontera", (156, 187), expected=False)
        for item_id in {item.item_id for item in world.bag} & KINDS.keys():
            world._take(item_id, world.has(item_id))
        world.me = replace(world.me, zeny=9)

    run = Run(tmp_path, "rune_knight", 0, poor)
    await run.until(lambda: "要 30000 Zeny，先打怪賺錢" in (run.controller.view().errand or ""))
    await run.until(lambda: len(run.reasons) > 40)
    assert not any("nif_fild01" in reason for reason in run.reasons), run.reasons


@pytest.mark.parametrize(("hp", "stays"), [(400, True), (1_000, False)])
async def test_a_shadow_that_is_already_hurt_is_not_left_for_money(tmp_path: Path, hp: int, stays: bool) -> None:
    """Seen live: after a new login a rogue went to earn money beside one with 44 % of its HP."""

    def beside(world: CourseWorld) -> None:
        world.quests = [Quest(7171, "幻影"), Quest(7168, "SEED")]
        world.enter("ice_dun02", (150, 280), expected=False)
        world.add(Monster(900, 2077, "皮影魔", (152, 280), hp=hp, max_hp=1_000))
        world.me = replace(world.me, zeny=1_000)

    run = Run(tmp_path, "shadow_chaser", 0, beside)
    await run.until(lambda: len(run.reasons) > 25 or not run.world.monsters)
    assert any("不在練功地圖" in reason for reason in run.reasons) is not stays, run.reasons
    assert any("皮影魔" in reason for reason in run.reasons) is stays, run.reasons


async def test_all_that_the_shadow_takes_is_bought_before_the_way_to_its_flame(tmp_path: Path) -> None:
    """Seen live: with 60 SP, 5 wings and 198,000 Zeny a rogue died three times on that way."""

    def told(world: CourseWorld) -> None:
        world.quests = [Quest(7163, "暗號")]
        world.enter("prontera", (156, 187), expected=False)
        world.me = replace(world.me, zeny=500_000)

    run = Run(tmp_path, "shadow_chaser", 0, told)
    await run.until(lambda: run.world.me.map == "tur_dun03")
    assert any("先準備打風魔巫師" in reason for reason in run.reasons), run.reasons
    assert sum("準備回城：先回城準備" in reason for reason in run.reasons) == 1, run.reasons
    await run.until(lambda: any(quest.quest_id == 7164 for quest in run.world.quests))
    assert not any("換回平常的設定" in reason for reason in run.reasons), run.reasons


@pytest.mark.parametrize(("zeny", "buys"), [(1_230, False), (60_000, True)])
async def test_for_the_way_back_to_the_flame_there_are_wings(tmp_path: Path, zeny: int, buys: bool) -> None:
    """Seen live: the shadow was dead, and with 5 wings a rogue died on the way back again and again."""

    def won(world: CourseWorld) -> None:
        world.quests = [Quest(7164, "幻影", complete=True)]
        world.enter("prontera", (156, 187), expected=False)
        world._take(601, world.has(601))
        world.me = replace(world.me, zeny=zeny)

    run = Run(tmp_path, "shadow_chaser", 0, won)
    await run.until(lambda: run.world.me.map == "tur_dun03" or len(run.reasons) > 150)
    assert (run.world.me.map == "tur_dun03") is buys, run.reasons
    if buys:
        assert run.world.has(601) >= 20
    else:
        # Off to earn the money first.
        assert any("前往練功地圖" in reason for reason in run.reasons), run.reasons


@pytest.mark.parametrize(
    ("begun", "left", "syrups", "wings", "enough"),
    [
        (None, None, 43, False, False),
        (2076, None, 43, False, True),
        (2076, None, 8, False, False),
        (2076, (0.1, 60_000), 8, False, True),
        (2076, (0.5, 60_000), 8, False, False),
        (2076, (0.1, -600_000), 8, False, False),
        # And without wings it is not found.
        (2076, None, 43, True, False),
    ],
)
def test_for_another_visit_to_a_shadow_less_will_do(
    monkeypatch: pytest.MonkeyPatch,
    begun: int | None,
    left: tuple[float, int] | None,
    syrups: int,
    wings: bool,
    enough: bool,
) -> None:
    """Seen live: with 43 white syrups and a shadow at 80 % a stalker was sent to earn the money for five more."""
    who = SimpleNamespace(max_hp=9_596, level=99, holds=lambda have: syrups * 3_900.0, gets=lambda item_id: 3_900.0)
    monkeypatch.setattr(potions, "drinker", lambda s: who)
    monkeypatch.setattr(potions, "prices", lambda s: {11623: 1_500})
    monkeypatch.setattr(potions, "bag", lambda s: {})
    monkeypatch.setattr(potions, "in_cart", lambda s: {})
    monkeypatch.setattr(potions, "count", lambda bag, item_id: 5)
    s: Any = SimpleNamespace(
        now=100_000,
        config=ConfigFile(teleport_search=TeleportSearch(use_wings=wings)),
        memory=SimpleNamespace(quest=SimpleNamespace(foe=2076, begun=begun, foe_left=left)),
        profile=SimpleNamespace(settings=SimpleNamespace(items=SimpleNamespace(potions=SimpleNamespace(enabled=True)))),
        frame=SimpleNamespace(bag=()),
    )
    assert (potions.missing_for_the_foe(s) == 0) is enough


def test_who_has_drunk_all_potions_goes_for_more_a_second_time(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: a whitesmith died with an empty bag, read what it had read before the last trip, and went back to the
    Dimiks with 2 HP."""
    quest = job_quests.read(PRESETS)["機械工匠"]
    step = next(step for step in quest.steps if step.when.not_map == "jupe_core2")
    q, empty = QuestMemory(), "補血藥水只夠補 0 HP"
    said: list[str | None] = [empty, empty, None, empty, empty, empty]
    monkeypatch.setattr(potions, "short", lambda *_, **__: said.pop(0))
    monkeypatch.setattr(potions, "wants_more", lambda _: False)
    monkeypatch.setattr(quest_run, "_ours", lambda _: False)
    monkeypatch.setattr(goods, "budget", lambda _: 0)
    monkeypatch.setattr(departure, "can_request", lambda *_: True)
    monkeypatch.setattr(departure, "start", lambda _s, _code, why: why)
    memory = SimpleNamespace(mend=None, falls=[])
    s: Any = SimpleNamespace(safe=True, me=SimpleNamespace(map="prontera"), memory=memory)

    def goes() -> bool:
        return quest_run._restock(s, q, quest, step, "機械工匠") is not None

    # Nothing came of the trip; it did, but all is drunk on the way: that would go on for ever.
    assert [goes() for _ in range(4)] == [True, False, False, False]
    memory.falls.append(1_000)
    assert [goes(), goes()] == [True, False]


@pytest.mark.parametrize(
    ("job", "zeny", "flies"), [("機械工匠", 500_000, True), ("機械工匠", 20_000, False), ("盧恩騎士", 500_000, False)]
)
def test_wings_are_bought_for_a_way_through_monsters(
    monkeypatch: pytest.MonkeyPatch, job: str, zeny: int, flies: bool
) -> None:
    quest = job_quests.read(PRESETS)[job]
    monkeypatch.setattr(goods.progress, "current", lambda _: quest)
    monkeypatch.setattr(goods.progress, "due", lambda _: next(step for step in quest.steps if step.stock_up))
    monkeypatch.setattr(goods, "budget", lambda _: zeny)
    s: Any = None
    assert goods._over_their_heads(s) is flies
