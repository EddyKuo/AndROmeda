"""What the way to a third job asks for beyond the usual."""

from __future__ import annotations

import json
from dataclasses import replace
from pathlib import Path
from types import SimpleNamespace
from typing import Any, cast

import pytest
from course_world import CourseWorld, Run
from quest_world import PRESETS

from ro_agent.behavior import planner
from ro_agent.behavior.job_quest import gather
from ro_agent.behavior.job_quest import run as quest_run
from ro_agent.behavior.job_quest.beset import KEEP_WINGS
from ro_agent.behavior.job_quest.dialog import type_in
from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.rests import Rests
from ro_agent.behavior.situation import Hold
from ro_agent.behavior.town import departure, goods, potions
from ro_agent.config import job_quests
from ro_agent.config.job_quests import Input, QuestStep, When
from ro_agent.config.models import ConfigFile, JobQuests, Supply, TeleportSearch
from ro_agent.config.route_layer import is_a_round, quest_layers
from ro_agent.config.routes import MONEY
from ro_agent.config.tree import to_data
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


def test_fifty_in_ten_minutes_are_looked_for_by_wing() -> None:
    """Seen live: 24 of fifty yellow novus, seven times over, with two to four minutes of each ten on foot from one to
    the next. Nobody else has a hunt of so many against the clock."""
    quests = job_quests.read(PRESETS)
    timed = [(q.name, step) for q in quests.values() for step in q.steps if step.hurry]
    assert {name for name, _ in timed} == {"浪姬舞者"}
    step = timed[0][1]
    wanted = step.items[0]
    data = {name: to_data(tree) for name, tree in quest_layers(step, wanted, wanted.places[0]).items()}
    search = data["config"]["teleport_search"]
    assert wanted.count == 50 and search["use_wings"] and search["after_sec"] == 1
    assert data["config"]["loot"] == {"mode": "none"} and data["monsters"]["default_policy"] == "retaliate"
    slow = replace(step, hurry=False)
    assert "teleport_search" not in to_data(quest_layers(slow, wanted, wanted.places[0])["config"])
    assert is_a_round(slow, wanted) and not is_a_round(step, wanted), "whoever else strikes is left behind"
    # The sea anemones in the sewer of Rock Ridge: all twenty in one corner.
    corner = replace(wanted.places[0], waypoints=((50, 259),))
    assert to_data(quest_layers(slow, wanted, corner)["config"])["teleport_search"] == {"enabled": False}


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
        view = run.controller.view()
        if not names or names[-1] != view.profile_name:
            names.append(view.profile_name)
        return len(run.reasons) > 90

    await run.until(hunting)
    told = list(dict.fromkeys(run.reasons))
    # Said by the quest while we stand there, by the trip's end when it is over: either way we go and hunt.
    assert [reason for reason in told if "先打怪賺錢" in reason or "前往練功地圖" in reason], told[:30]
    assert not [reason for reason in told if "ice_dun02" in reason]
    assert len(names) <= 3, names
    # And for whom it is: the wings for the search are not sold meanwhile.
    memory = run.controller._planner._memory.quest
    assert (memory.foe, memory.saves_for) == (None, 2077)


@pytest.mark.parametrize("begins", [("prontera", (156, 187)), ("nif_fild01", (180, 180))])
async def test_without_a_zeny_the_monsters_of_the_quest_wait(
    tmp_path: Path, begins: tuple[str, tuple[int, int]]
) -> None:
    """Also when we stand among them already: seen live, a champion was brought there with 1 Zeny and no potion."""

    def poor(world: CourseWorld) -> None:
        world.quests = [Quest(3208, "測驗")]
        world.enter(*begins, expected=False)
        for item_id in {item.item_id for item in world.bag} & KINDS.keys():
            world._take(item_id, world.has(item_id))
        world.me = replace(world.me, zeny=9)

    run = Run(tmp_path, "rune_knight", 0, poor)
    await run.until(lambda: "要 30,000 Zeny，先打怪賺錢" in (run.controller.view().errand or ""))
    await run.until(lambda: len(run.reasons) > 40)
    assert not any("nif_fild01" in reason for reason in run.reasons[5:]), run.reasons


@pytest.mark.parametrize(
    ("current", "here", "there", "goes"),
    [
        ("單人練功", "mjo_dun03", False, True),
        ("單人練功・存錢", "mjo_dun03", False, True),
        ("單人練功・存錢", "pay_dun00", True, False),
        ("單人練功・存錢", "prontera", False, False),
    ],
)
def test_to_the_ground_for_money_the_way_leads_by_the_warper(
    monkeypatch: pytest.MonkeyPatch, current: str, here: str, there: bool, goes: bool
) -> None:
    """Seen live: with the settings for money in use already, a professor went from the coal mine to Payon on foot."""
    assert current.endswith(MONEY) is ("・" in current)
    monkeypatch.setattr(gather.areas, "on_ground", lambda s: there)
    monkeypatch.setattr(gather.areas, "in_a_fight", lambda s: False)
    monkeypatch.setattr(gather.state, "wings_home", lambda bag: True)
    monkeypatch.setattr(gather.departure, "start", lambda s, why, label: "home")
    s: Any = SimpleNamespace(
        here=here,
        profile=SimpleNamespace(training=SimpleNamespace(current=current)),
        config=SimpleNamespace(town_service=SimpleNamespace(enabled=True)),
        memory=SimpleNamespace(town=SimpleNamespace(trip=None), company=SimpleNamespace(part=None)),
        frame=SimpleNamespace(bag=()),
    )
    q = QuestMemory(index=3)
    assert gather._to_where_money_is(s, q) == ("home" if goes else None)
    # Once a step, or the two would take turns.
    assert gather._to_where_money_is(s, q) is None


@pytest.mark.parametrize(
    ("wardrobe", "stored", "looks"),
    [(None, {}, True), ((), {}, False), ((), {6692: 3}, True), ((), {3021: 3}, False)],
)
def test_no_way_home_for_what_is_not_in_the_storage(
    wardrobe: tuple[Any, ...] | None, stored: dict[int, int], looks: bool
) -> None:
    """``wardrobe`` None: it has not been open yet. 3021 is no thing but a monster to beat."""
    s: Any = SimpleNamespace(memory=SimpleNamespace(town=SimpleNamespace(wardrobe=wardrobe, stored=stored)))
    items = [SimpleNamespace(item=6692, quest=0), SimpleNamespace(item=3021, quest=1268)]
    step: Any = SimpleNamespace(items=items)
    assert gather._may_be_stored(s, step) is looks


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


def test_the_way_back_to_several_people_leads_to_the_first() -> None:
    """Seen live: with the three kinds of bandits counted, the agent stopped every ten seconds with an IndexError."""
    first = QuestStep(when=When(), do="talk", npcs=(("rockrdg2", 279, 313),))
    step = QuestStep(when=When(quests=(7807,), hunted=True), do="talk", fight_back=True, stops=(first, first))
    s: Any = SimpleNamespace(
        config=SimpleNamespace(town_service=SimpleNamespace(enabled=True)),
        profile=SimpleNamespace(names=SimpleNamespace(label=lambda _, ref: ref)),
        me=SimpleNamespace(map="rockrdg2"),
    )
    q: Any = SimpleNamespace(wings_back=20)
    assert gather.arm(s, q, cast(Any, None), step) == (False, None)
    assert q.wings_back == 0


@pytest.mark.parametrize(
    ("begun", "left", "syrups", "wings", "enough"),
    [
        (None, None, 43, 60, False),
        (2076, None, 43, 60, True),
        (2076, None, 8, 60, False),
        (2076, (0.1, 60_000), 8, 60, True),
        (2076, (0.5, 60_000), 8, 60, False),
        (2076, (0.1, -600_000), 8, 60, False),
        # And without wings it is not found, whatever the plan in use says of them: the one for the foe flies.
        (2076, None, 43, 5, False),
    ],
)
def test_for_another_visit_to_a_shadow_less_will_do(
    monkeypatch: pytest.MonkeyPatch,
    begun: int | None,
    left: tuple[float, int] | None,
    syrups: int,
    wings: int,
    enough: bool,
) -> None:
    """Seen live: with 43 white syrups and a shadow at 80 % a stalker was sent to earn the money for five more."""
    who = SimpleNamespace(
        max_hp=9_596, level=99, holds=lambda have: 3_900.0 * sum(have.values()), gets=lambda item_id: 3_900.0
    )
    monkeypatch.setattr(potions, "drinker", lambda s: who)
    monkeypatch.setattr(potions, "prices", lambda s: {11623: 1_500})
    monkeypatch.setattr(potions, "bag", lambda s: {11623: syrups})
    monkeypatch.setattr(potions, "in_cart", lambda s: {11623: syrups})
    monkeypatch.setattr(potions, "count", lambda bag, item_id: wings if item_id == 601 else 5)
    s: Any = SimpleNamespace(
        now=100_000,
        config=ConfigFile(teleport_search=TeleportSearch(use_wings=False)),
        memory=SimpleNamespace(
            quest=SimpleNamespace(foe=2076, begun=begun, foe_left=left), town=SimpleNamespace(trip=None, stored={})
        ),
        profile=SimpleNamespace(settings=SimpleNamespace(items=SimpleNamespace(potions=SimpleNamespace(enabled=True)))),
        frame=SimpleNamespace(bag=()),
    )
    assert (potions.missing_for_the_foe(s) == 0) is enough


def test_who_has_drunk_all_potions_goes_for_more_a_second_time(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: a whitesmith died with an empty bag, read what it had read before the last trip, and went back to the
    Dimiks with 2 HP."""
    quest = job_quests.read(PRESETS)["機械工匠"]
    step = next(step for step in quest.steps if step.when.not_map == ("jupe_core2",))
    q, empty = QuestMemory(), "補血藥水只夠補 0 HP"
    said: list[str | None] = [empty, empty, None, empty, empty, empty]
    monkeypatch.setattr(potions, "short", lambda *_, **__: said.pop(0))
    monkeypatch.setattr(potions, "wants_more", lambda _: False)
    monkeypatch.setattr(goods, "out_of_wings_for_the_way", lambda _: False)
    monkeypatch.setattr(goods, "is_low_on_ammo", lambda _: False)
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
    ("job", "zeny", "wings"),
    [("機械工匠", 500_000, 60), ("盧恩騎士", 47_000, 47), ("機械工匠", 20_000, 20), ("咒術士", 500_000, 0)],
)
def test_wings_are_bought_for_a_way_through_monsters(
    monkeypatch: pytest.MonkeyPatch, job: str, zeny: int, wings: int
) -> None:
    quest = job_quests.read(PRESETS)[job]
    monkeypatch.setattr(goods.progress, "due", lambda _: next(step for step in quest.steps if step.stock_up))
    monkeypatch.setattr(goods, "budget", lambda _: zeny)
    s: Any = SimpleNamespace(quest=quest, config=SimpleNamespace(job_quests=JobQuests()))
    assert goods._over_their_heads(s) == wings
    monkeypatch.setattr(goods, "have", lambda _, item_id: max(0, wings // 3 - 1))
    assert goods.out_of_wings_for_the_way(s) is (wings > 0)
    monkeypatch.setattr(goods, "have", lambda _, item_id: wings // 3)
    assert not goods.out_of_wings_for_the_way(s)


def test_nobody_flies_home_a_few_steps_before_the_talk(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: a lord knight with potions for 122,000 HP turned round 20 cells before the man of the rune knights,
    because the trial after him would take more. That is bought for at the step after this one."""
    quest = job_quests.read(PRESETS)["盧恩騎士"]
    index = next(i for i, step in enumerate(quest.steps) if step.npcs and step.npcs[0][0] == "gl_knt02")
    asked: list[bool] = []

    def short(*_: object, trial: bool) -> str:
        asked.append(trial)
        return "補血藥水只夠補 122544 HP"

    monkeypatch.setattr(potions, "short", short)
    monkeypatch.setattr(potions, "wants_more", lambda _: False)
    monkeypatch.setattr(goods, "out_of_wings_for_the_way", lambda _: False)
    monkeypatch.setattr(goods, "is_low_on_ammo", lambda _: False)
    monkeypatch.setattr(quest_run, "_ours", lambda _: False)
    monkeypatch.setattr(goods, "budget", lambda _: 0)
    monkeypatch.setattr(goods, "out_of_wings_for_the_way", lambda _: False)
    monkeypatch.setattr(goods, "is_low_on_ammo", lambda _: False)
    monkeypatch.setattr(departure, "can_request", lambda *_: True)
    monkeypatch.setattr(departure, "start", lambda _s, _code, why: why)
    q, me = QuestMemory(index=index, tidied=True), SimpleNamespace(map="gl_knt02", cell=(161, 70))
    s: Any = SimpleNamespace(
        safe=True, me=me, memory=SimpleNamespace(mend=None, falls=[]), frame=SimpleNamespace(nav=None)
    )

    def goes() -> bool:
        return quest_run._restock(s, q, quest, quest.steps[index], "盧恩騎士") is not None

    assert not goes()
    me.cell = (161, 250)
    # And from further off only when there is hardly any left, not for want of what the trial takes.
    assert goes() and asked == [False]


def test_a_way_that_kills_three_times_waits_for_better_days(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: 60,000 Zeny for three ways through the castle of Glastheim, and dead on each."""
    quest = job_quests.read(PRESETS)["盧恩騎士"]
    step = next(step for step in quest.steps if step.npcs and step.npcs[0][0] == "gl_knt02")
    monkeypatch.setattr(quest_run.choice, "drop", lambda _: None)
    counters = {"deaths": 5}
    memory = SimpleNamespace(quest=QuestMemory(index=2), quest_rests=Rests[str](), setback=None)
    s: Any = SimpleNamespace(
        now=1_000,
        me=SimpleNamespace(map="prontera"),
        memory=memory,
        context=SimpleNamespace(counters=counters),
        config=SimpleNamespace(safety=SimpleNamespace(keep_going=True)),
    )

    def answer() -> object:
        return quest_run._falls_too_often(s, quest_run.Due(quest, step))

    assert answer() is quest_run.GO_ON
    counters["deaths"] = 7
    assert answer() is quest_run.GO_ON
    counters["deaths"] = 8
    held = answer()
    assert isinstance(held, Hold) and "倒下 3 次" in held.reason
    assert memory.quest_rests.why_not(quest.job, 2_000) and not memory.quest_rests.why_not(quest.job, 1_801_000)


@pytest.mark.parametrize(("arrows", "zeny", "low"), [(499, 50_000, True), (500, 50_000, False), (499, 10, False)])
def test_nobody_goes_into_a_long_fight_with_a_few_arrows(
    monkeypatch: pytest.MonkeyPatch, arrows: int, zeny: int, low: bool
) -> None:
    """Seen live: a ranger was let into Sara's memories without an arrow, flew home from the first guard, and could not
    go in again before the next day."""
    supply = Supply(min=100, buy_to=1_000)
    s: Any = None
    monkeypatch.setattr(goods, "ammo", lambda _: {1750})
    monkeypatch.setattr(goods, "written", lambda _: [(1750, "箭矢", supply), (601, "蒼蠅翅膀", supply)])
    monkeypatch.setattr(goods, "have", lambda _, item_id: arrows if item_id == 1750 else 0)
    monkeypatch.setattr(goods, "pays_for", lambda _, item_id, amount: zeny >= amount)
    assert goods.is_low_on_ammo(s) is low


def test_who_died_on_such_a_way_buys_wings_again(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: the 60 wings were for one way through Juperos, and a mastersmith walked the next ten."""
    quest = job_quests.read(PRESETS)["機械工匠"]
    step = next(step for step in quest.steps if step.stock_up and step.when.quests)
    monkeypatch.setattr(potions, "wants_more", lambda s: False)
    monkeypatch.setattr(potions, "short", lambda *args, **more: None)
    monkeypatch.setattr(goods, "budget", lambda s: 50_000)
    monkeypatch.setattr(goods, "out_of_wings_for_the_way", lambda s: True)
    monkeypatch.setattr(departure, "can_request", lambda *args: True)
    monkeypatch.setattr(departure, "start", lambda s, code, why: why)
    monkeypatch.setattr(quest_run, "_ours", lambda s: False)
    memory = SimpleNamespace(mend=None, falls=[])
    s: Any = SimpleNamespace(me=SimpleNamespace(map="prontera"), memory=memory, safe=True, config=None)
    q = QuestMemory()

    def goes() -> bool:
        return quest_run._restock(s, q, quest, step, "機械工匠") is not None

    assert [goes(), goes()] == [True, False]
    memory.falls.append(1_000)
    assert [goes(), goes()] == [True, False]


async def test_a_machine_runs_once_it_is_spoken_to(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: a gunslinger was still walking when he came to the furnace, so the talk was put off for a moment. It
    counted as started, and he waited for things that no machine threw, round after round."""

    def in_the_foundry(world: CourseWorld) -> None:
        world.quests = [Quest(12342, "轉職")]
        world.bag = [item for item in world.bag if item.item_id not in (6747, 13118)]
        world.enter("job_gun", (117, 41), expected=False)

    really, put_off = planner._last_steps, []

    def last_steps(s: Any) -> bool:
        beside = s.me.map == "job_gun" and s.me.cell is not None and s.me.cell[0] > 158 and s.me.cell[1] < 25
        if beside and len(put_off) < 3:
            put_off.append(s.now)
            return True
        return really(s)

    monkeypatch.setattr(planner, "_last_steps", last_steps)
    run = Run(tmp_path, "rebellion", 0, in_the_foundry)
    await run.until(lambda: run.world.has(6747) > 0, steps=1_500)
    assert put_off, run.reasons
    assert not any("等東西掉下來" in reason for reason in run.reasons), run.reasons
