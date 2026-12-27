"""A novice registers at the academy before the first fight, and lives on what it gives."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import replace

import pytest
from town_fakes import Town

from ro_agent.engine.types import Quest, RunState, SkillState, SkillTarget
from ro_agent.rules.potions import Drinker, choose
from ro_agent.sources import mock_town
from ro_agent.sources.mock_town import FIELD, MAIN_GAUCHE, TOWN, Npc, Page, Script, TownWorld, demo_profile

ACADEMY, POTION = "iz_ac01", 569


def reception(world: TownWorld) -> Script:
    asked: int = getattr(world, "asked", 0)
    world.asked = asked + 1  # type: ignore[attr-defined]
    yield Page("next", "歡迎來到學院。")
    if asked or getattr(world, "registered", False):
        yield Page("menu", "", ("", "學院內外有些什麼。", "訓練員位置指引。", "結束對話"))
        yield Page("close", "再見。")
        return
    if (yield Page("menu", "", ("註冊入學", "學院的說明", "訓練員的位置", "結束對話"))) == 0:
        world.give(MAIN_GAUCHE, 1)
        yield Page("next", "請好好使用。")
        yield Page("close", "期待下次見面。")


def novice(job: int = 0, level: int = 1, registered: bool = False) -> Callable[[TownWorld], None]:
    def change(world: TownWorld) -> None:
        world.links[TOWN] |= {ACADEMY: (125, 57)}
        world.links |= {ACADEMY: {TOWN: (99, 29)}}
        world.npcs.append(Npc(701, "學院接待員", ACADEMY, (100, 39), reception))
        world.me = replace(world.me, job_id=job, job_level=level, zeny=0)
        world.skills = [SkillState(1, 0, SkillTarget.PASSIVE, "基本技能", 0, 0, 0)]
        world.registered = registered  # type: ignore[attr-defined]

    return change


async def _hunts(world: Callable[[TownWorld], None], on: bool = True) -> Town:
    town = await Town(world, profile=demo_profile(server_features={"novice_academy": on})).begin()
    kills = town.controller.view().stats.kills
    await town.until(lambda: town.world.me.map == FIELD and town.controller.view().stats.kills >= kills + 2)
    return town


@pytest.mark.parametrize("registered", [False, True])
async def test_a_novice_is_registered_once_and_then_hunts(registered: bool) -> None:
    town = await _hunts(novice(registered=registered))
    assert getattr(town.world, "asked", 0) == 1
    assert (town.world.has(MAIN_GAUCHE) > 0) is not registered


async def test_with_the_last_level_from_the_academy_the_guild_comes_next() -> None:
    """Seen live: six novices came from there with Job 10 and hunted for five minutes before they went to the guild."""

    def lesson(world: TownWorld) -> Script:
        yield Page("next", "歡迎來到學院。")
        world.me = replace(world.me, job_level=10)
        world.skills = [replace(world.skills[0], level=9)]
        yield Page("close", "再見。")

    def guild(world: TownWorld) -> Script:
        yield Page("menu", "", ("請介紹劍士這個職業。", "我想成為劍士。", "沒事。"))
        yield Page("menu", "", ("是的，我要。", "我再考慮看看。"))
        world.me = replace(world.me, job_id=1, job_level=1)
        yield Page("close", "恭喜。")

    def change(world: TownWorld) -> None:
        novice()(world)
        world.me = replace(world.me, weight=500)
        world.npcs[-1] = replace(world.npcs[-1], talk=lesson)
        world.links[TOWN] |= {"izlude_in": (70, 170)}
        world.links |= {"izlude_in": {TOWN: (150, 60)}}
        world.npcs.append(Npc(601, "劍士公會服務人員", "izlude_in", (74, 172), guild))

    settings = demo_profile(server_features={"novice_academy": True}, job_change=[{"to": "劍士"}])
    town = await Town(change, profile=settings).begin()
    await town.until(lambda: town.world.me.job_level == 10)
    since = town.world.now_ms
    await town.until(lambda: town.world.me.job_id == 1)
    assert town.world.now_ms - since < 200_000


@pytest.mark.parametrize(("job", "level", "on"), [(1, 1, True), (0, 10, True), (0, 1, False)])
async def test_who_has_no_use_for_it_does_not_go(job: int, level: int, on: bool) -> None:
    town = await _hunts(novice(job, level), on)
    assert not hasattr(town.world, "asked")


def test_what_was_given_is_not_bought_again() -> None:
    who = Drinker(600, 20)
    assert not choose(who, {501: 10}, {POTION: 300}, room=5_000, zeny=5_000, wealth=5_000)


HELPER_TEXTS = {1201: "短劍", 12323: "初學者蒼蠅翅膀", 12324: "初學者蝴蝶翅膀", 6426: "壞掉的罐頭"}


def helper(world: TownWorld) -> Script:
    """rathena npc/re/jobs/novice/academy.txt, Shop Helper#iz."""
    log = {quest.quest_id for quest in world.quests}
    done: set[int] = world.__dict__.setdefault("lessons_done", set())
    if 1237 not in log | done:
        yield Page("next", "你得學學商店的相關知識。")
        if (yield Page("menu", "", ("我自己學得很好！", "好，我聽！"))) == 1:
            world.quests.append(Quest(1237))
            yield Page("close", "明智的選擇。")
        return
    if 1238 in log and world.has(501):
        world.quests = [Quest(1239)]
        done |= {1237, 1238}
        world.give(12323, 50)
        yield Page("close", "好，1瓶紅色藥水。")
        return
    if 1239 in log and 1240 not in log:
        if (yield Page("menu", "", ("我不想做。", "我會去做。", "關於商店的問題。"))) == 1:
            world.quests = [Quest(1240)]
            world.give(6426, 1)
            yield Page("close", "拿去賣掉。")
        return
    if 1240 in log and not world.has(6426):
        world.quests, world.lessons_done = [], done | {1240}  # type: ignore[attr-defined]
        world.give(12324, 10)
        yield Page("close", "做得好，這是獎勵。")
        return
    if 1240 in done:
        yield Page("next", "還有什麼事嗎？")
        yield Page("menu", "", ("沒有", "有，還有很多。"))
        yield Page("close", "再見。")
        return
    picked = yield Page("menu", "", ("Shop types", "Currency types", "Cash Shop", "Experience training."))
    if picked == 3 and (yield Page("menu", "", ("太麻煩了。", "我會去做。"))) == 1:
        world.quests.append(Quest(1238))
    yield Page("close", "快去快回。")


def with_helper(before: Callable[[TownWorld], None]) -> Callable[[TownWorld], None]:
    def change(world: TownWorld) -> None:
        before(world)
        world.links[TOWN] |= {"izlude": (130, 57)}
        world.links |= {"izlude": {TOWN: (99, 29), "izlude_in": (110, 182)}, "izlude_in": {"izlude": (65, 84)}}
        world.npcs.append(Npc(702, "店員", "izlude", (115, 181), helper))
        world.npcs.append(Npc(703, "道具商人", "izlude_in", (57, 110), shop=True))
        world.pays[6426] = 10

    return change


@pytest.mark.parametrize("money", [0, 100])
async def test_the_shop_helper_gives_the_wings(money: int, monkeypatch: pytest.MonkeyPatch) -> None:
    for item_id, name in HELPER_TEXTS.items():
        monkeypatch.setitem(mock_town.NAMES, item_id, name)
        monkeypatch.setitem(mock_town.WEIGHTS, item_id, 0)
    monkeypatch.setitem(mock_town.CATEGORIES, 1201, "equipment")

    def change(world: TownWorld) -> None:
        with_helper(novice())(world)
        world.me = replace(world.me, zeny=money, map="izlude", cell=(120, 200), max_weight=30_000)
        if not money:
            world.give(1201, 1)
            world.pays[1201] = 60

    profile = demo_profile({"equipment": "sell"}, server_features={"novice_academy": True})
    town = await Town(change, profile=profile).begin()
    await town.until(lambda: town.world.has(12324) > 0 and town.world.me.map == FIELD)
    assert town.world.has(12323) == 50
    assert town.controller.view().run_state is RunState.RUNNING
