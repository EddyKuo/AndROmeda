"""A Peco Peco or a falcon is fetched when the plan is made for one, and from nobody else's breeder."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import replace
from types import SimpleNamespace
from typing import Any

import pytest
from town_fakes import Town

from ro_agent.behavior.rests import Rests
from ro_agent.behavior.town import steeds
from ro_agent.config.models import ConfigFile
from ro_agent.engine.types import ActionKind, RunState, SkillState, SkillTarget
from ro_agent.sources.mock_town import FIELD, Npc, Page, Script, TownWorld, demo_profile

KNIGHT, HUNTER = 7, 11
RIDING, CAVALIER, FALCONRY, BLITZ_BEAT = 63, 64, 127, 129
FEE = 2_500


def breeder(entry: str, given: Callable[[TownWorld], None], *, refuses: bool = False) -> Callable[[TownWorld], Script]:
    def talk(world: TownWorld) -> Script:
        yield Page("next", "[管理兵]\n歡迎。")
        if (yield Page("menu", "", (entry, "取消"))) == 0:
            if refuses:
                yield Page("close", "[管理兵]\n你不能租。")
                return
            world._pay(FEE)
            given(world)
        yield Page("close", "[管理兵]\n祝你有美好的一天。")

    return talk


def _mount(world: TownWorld) -> None:
    world.me = replace(world.me, mounts=("騎乘",))


def _bird(world: TownWorld) -> None:
    world.me = replace(world.me, falcon=True)


def _rider(job: int, skills: dict[int, int], *npcs: Npc) -> Callable[[TownWorld], None]:
    def change(world: TownWorld) -> None:
        world.me = replace(world.me, job_id=job, mounts=(), falcon=False, zeny=60_000)
        world.skills += [SkillState(i, level, SkillTarget.PASSIVE, str(i), 0, 0, 0) for i, level in skills.items()]
        world.npcs += npcs

    return change


def _peco(**more: bool) -> Npc:
    return Npc(601, "大嘴鳥 管理兵", "prontera", (55, 350), breeder("租大嘴鳥", _mount, **more))


async def test_a_knight_who_rides_as_well_as_he_walks_gets_a_peco() -> None:
    town = await Town(_rider(KNIGHT, {RIDING: 1, CAVALIER: 5}, _peco())).begin()
    await town.until(lambda: "騎乘" in (town.world.me.mounts or ()))
    assert town.state is RunState.RUNNING, town.why


async def test_it_is_fetched_before_setting_out() -> None:
    def change(world: TownWorld) -> None:
        _rider(KNIGHT, {RIDING: 1, CAVALIER: 5}, _peco())(world)
        world.me = replace(world.me, map="prontera", cell=(156, 180))

    town = await Town(change).begin()
    await town.until(lambda: "騎乘" in (town.world.me.mounts or ()))
    assert {frame.self.map for frame in town.tape.frames if frame.self.map} <= {"prontera", "prt_in"}


async def test_a_hunter_gets_a_falcon_in_the_house_of_another_town() -> None:
    bird = Npc(602, "獵鷹管理員", "hu_in01", (381, 304), breeder("租獵鷹", _bird))

    def change(world: TownWorld) -> None:
        _rider(HUNTER, {FALCONRY: 1, BLITZ_BEAT: 5}, bird)(world)
        world.links["prontera"] = {**world.links.get("prontera", {}), "hu_in01": (370, 300)}
        world.links["hu_in01"] = {"prontera": (156, 180)}
        world.give(602, 3)

    town = await Town(change).begin()
    await town.until(lambda: town.world.me.falcon is True)
    assert town.state is RunState.RUNNING, town.why


def _hunter(zeny: int, skills: dict[int, int], mounts: tuple[str, ...] = ()) -> Any:
    """Said for the player, too: seen by the owner, a hunter without a falcon and not a word about it."""
    said: list[str] = []
    town = SimpleNamespace(job=None, unrented=Rests())
    return SimpleNamespace(
        me=SimpleNamespace(job_id=HUNTER, mounts=mounts, falcon=False, warg=False, zeny=zeny),
        now=0,
        memory=SimpleNamespace(quest=SimpleNamespace(job="", job_name=""), town=town),
        frame=SimpleNamespace(
            skills=[SkillState(i, level, SkillTarget.PASSIVE, str(i), 0, 0, 0) for i, level in skills.items()], bag=()
        ),
        config=ConfigFile(),
        skip=lambda label, reason, _source=None: said.append(f"{label}：{reason}"),
        said=said,
    )


def test_falconry_alone_is_enough_for_a_falcon(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(steeds.goods, "budget", lambda s: s.me.zeny)
    assert steeds.wanted(_hunter(5_000, {FALCONRY: 1})) is steeds.FALCON
    # It flies beside whatever one rides.
    assert steeds.wanted(_hunter(5_000, {FALCONRY: 1}, ("商城坐騎",))) is steeds.FALCON
    assert steeds.wanted(_hunter(5_000, {FALCONRY: 1}, ("騎狼",))) is None


def test_the_player_is_told_why_there_is_no_falcon_yet(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(steeds.goods, "budget", lambda s: s.me.zeny)
    poor, ignorant = _hunter(4_999, {FALCONRY: 1}), _hunter(60_000, {BLITZ_BEAT: 5})
    assert steeds.wanted(poor) is None and "4,999" in poor.said[0] and "5,000" in poor.said[0]
    assert steeds.wanted(ignorant) is None and "馴鷹術" in ignorant.said[0]


async def test_the_way_back_from_there_is_bought_before_setting_out() -> None:
    """Seen live: a hunter without a wing walked home from Hugel for minutes."""
    bird = Npc(602, "獵鷹管理員", "hu_in01", (381, 304), breeder("租獵鷹", _bird))

    def change(world: TownWorld) -> None:
        _rider(HUNTER, {FALCONRY: 1, BLITZ_BEAT: 5}, bird)(world)
        world.links["prontera"] = {**world.links.get("prontera", {}), "hu_in01": (370, 300)}
        world.links["hu_in01"] = {"prontera": (156, 180)}
        world.prices[602] = 1_000

    items = {"supplies": {"蝴蝶翅膀": {"min": 1, "keep": 1, "buy_to": 1}}, "sell_whitelist": ["傑勒比結晶"]}
    profile = demo_profile(items, town_service={"save_map": "prontera"})
    town = await Town(change, profile=profile).begin()
    await town.until(lambda: town.world.me.falcon is True)
    assert town.world.has(602) >= 1
    await town.until(lambda: town.world.me.map == FIELD)
    assert any(i.kind is ActionKind.USE_ITEM and i.args["item_id"] == 602 for _, i in town.tape.sent)
    assert town.state is RunState.RUNNING, town.why


@pytest.mark.parametrize(
    ("job", "skills"),
    [
        (KNIGHT, {RIDING: 1, CAVALIER: 4}),
        (KNIGHT, {CAVALIER: 5}),
        (HUNTER, {BLITZ_BEAT: 5}),
        (HUNTER, {RIDING: 1, CAVALIER: 5}),
    ],
    ids=["strikes slower on it", "cannot ride", "cannot keep a bird", "not his beast"],
)
async def test_nobody_goes_for_one_that_is_of_no_use(job: int, skills: dict[int, int]) -> None:
    town = await Town(_rider(job, skills, _peco())).begin()
    for _ in range(300):
        await town.controller.step()
    assert not town.world.me.mounts and town.world.me.falcon is False
    assert not any("租" in intent.label for _, intent in town.tape.sent)


async def test_a_client_that_does_not_tell_of_falcons_sends_nobody_to_hugel() -> None:
    def change(world: TownWorld) -> None:
        _rider(HUNTER, {FALCONRY: 1, BLITZ_BEAT: 5})(world)
        world.me = replace(world.me, falcon=None)

    town = await Town(change).begin()
    for _ in range(300):
        await town.controller.step()
    assert not any("租" in intent.label for _, intent in town.tape.sent)


async def test_a_breeder_who_refuses_is_not_asked_again_at_once() -> None:
    town = await Town(_rider(KNIGHT, {RIDING: 1, CAVALIER: 5}, _peco(refuses=True))).begin()
    for _ in range(1200):
        await town.controller.step()
    talks = [i for _, i in town.tape.sent if i.kind is ActionKind.DIALOG_TALK and i.label == "租大嘴鳥"]
    assert town.state is RunState.RUNNING, town.why
    assert len(talks) == 1


def test_a_hunting_quest_is_no_reason_to_go_on_foot() -> None:
    """Seen live: a rune knight came through the town again and again without the dragon that costs nothing."""
    skills = [SkillState(i, level, SkillTarget.PASSIVE, str(i), 0, 0, 0) for i, level in ((63, 1), (2007, 5))]
    quest = SimpleNamespace(job="exp:3447", job_name="hunt")
    s: Any = SimpleNamespace(
        me=SimpleNamespace(job_id=4060, mounts=(), falcon=False),
        now=0,
        memory=SimpleNamespace(quest=quest, town=SimpleNamespace(job=None, unrented=Rests())),
        profile=SimpleNamespace(is_aside=lambda name: name == "hunt"),
        frame=SimpleNamespace(skills=skills),
        config=ConfigFile(),
    )
    assert (steed := steeds.lacks(s)) is not None and steed.rental.thing == "飛龍"
    quest.job_name = "another job"
    assert steeds.lacks(s) is None
