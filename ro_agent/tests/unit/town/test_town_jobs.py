"""Changing job through the controller: only to what is written down, and on with what follows."""

from __future__ import annotations

from dataclasses import replace
from pathlib import Path
from typing import Any

import pytest
from town_fakes import Town

from ro_agent.behavior.memory import Memory
from ro_agent.behavior.planner import RulePlanner
from ro_agent.behavior.situation import PlanContext, Situation
from ro_agent.behavior.town import goods, next_job, travel, why_go
from ro_agent.config import job_quests
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.controller import Controller
from ro_agent.engine.ports import Command, CommandKind
from ro_agent.engine.reasons import GAME_GONE
from ro_agent.engine.types import ActionKind, Intent, Mode, RunState, SkillState, SkillTarget, SourceKind, TicketState
from ro_agent.rules import job_tree
from ro_agent.sources.mock_town import (
    ARROW,
    FALCHION,
    FIELD,
    MAIN_GAUCHE,
    SPARE_BOW,
    TOWN,
    Npc,
    Page,
    Script,
    TownWorld,
    demo_profile,
    new_item,
)
from ro_agent.sources.mock_upkeep import Upkeep
from ro_agent.sources.mock_world import JELLOPY
from ro_agent.telemetry.format import load_recording
from ro_agent.telemetry.recorder import JsonlRecorder, RunInfo
from ro_agent.telemetry.replay_runner import ReplayParts, ReplayRun, Verdict

PRESETS = Path(__file__).resolve().parents[3] / "presets"
OFF = {"enabled": False}
GUILD, PYRAMID, DOJO = "izlude_in", "moc_prydb1", "payon_in01"
TAEKWON = 4046


def become(world: TownWorld, job: int, gift: int | None = None) -> None:
    world.me = replace(world.me, job_id=job, job_level=1)
    if gift is not None:
        world.give(gift, 1)


def swordman(world: TownWorld) -> Script:
    yield Page("next", "[劍士公會服務人員]\n這裡是劍士公會。")
    picked = yield Page("menu", "", ("請介紹劍士這個職業。", "我想成為劍士。", "沒事。"))
    if picked != 1:
        yield Page("close", "再見。")
        return
    if world.skills[0].level < 9:
        yield Page("close", "很遺憾。")
        return
    yield Page("next", "都沒問題。")
    if (yield Page("menu", "", ("是的，我要。", "我再考慮看看。"))) == 0:
        yield Page("next", "恭喜！")
        become(world, 1, FALCHION)
        yield Page("close", "再次恭喜。")


def guide(world: TownWorld) -> Script:
    yield Page("next", "哦？")
    yield Page("menu", "", ("我想成為盜賊。", "沒事。"))
    yield Page("menu", "", ("是。", "不是。", "那你呢？"))
    yield Page("menu", "", ("是的，我要。", "不要。"))
    world.applied = True  # type: ignore[attr-defined]
    yield Page("close", "去找旁邊那個人。")


def guildsman(world: TownWorld) -> Script:
    if getattr(world, "applied", False):
        yield Page("next", "很好。")
        become(world, 6, MAIN_GAUCHE)
    yield Page("close", "走吧。")


def refuses(world: TownWorld) -> Script:
    yield Page("menu", "", ("請介紹劍士這個職業。", "我想成為劍士。", "沒事。"))
    yield Page("close", "[劍士]\n今天不收人。")


def phoenix(world: TownWorld) -> Script:
    """Three talks: rathena npc/re/jobs/1-1e/taekwon.txt."""
    done = getattr(world, "asked", 0)
    if world.me.job_id == TAEKWON:
        yield Page("close", "加油。")
        return
    yield Page("next", "我是跆拳道的師父。")
    if done == 0:
        yield Page("menu", "要加入嗎？", ("好，我願意加入。", "不了，謝謝。"))
    elif done == 1:
        yield Page("menu", "遇到困難呢？", ("正面迎擊。", "想辦法避開。", "重新整隊，分析問題。"))
        last = ("堅持自己是對的", "不理會不同的意見", "接受差異，並從中學習")
        yield Page("menu", "意見不同呢？", last)
    elif (yield Page("menu", "準備好了嗎？", ("是。", "否。"))) == 0:
        become(world, TAEKWON)
    world.asked = done + 1  # type: ignore[attr-defined]
    yield Page("close", "好。")


def to_be_taekwon(base: int = 20, asked: int = 0) -> Any:
    def change(world: TownWorld) -> None:
        novice()(world)
        world.links[TOWN][DOJO] = (60, 20)
        world.links[DOJO] = {TOWN: (150, 60)}
        world.npcs.append(Npc(605, "跆拳師父", DOJO, (62, 10), phoenix))
        world.me = replace(world.me, base_level=base)
        world.asked = asked  # type: ignore[attr-defined]

    return change


def novice(level: int = 10, basic: int = 9, talk: Any = swordman) -> Any:
    def change(world: TownWorld) -> None:
        world.links[TOWN] |= {GUILD: (70, 170), PYRAMID: (40, 120)}
        world.links |= {GUILD: {TOWN: (150, 60)}, PYRAMID: {TOWN: (150, 60)}}
        world.npcs += [
            Npc(601, "劍士公會服務人員", GUILD, (74, 172), talk),
            Npc(602, "盜賊公會服務人員", PYRAMID, (39, 129), guide),
            Npc(603, "盜賊公會服務人員", PYRAMID, (42, 133), guildsman),
        ]
        world.me = replace(world.me, job_id=0, job_level=level)
        world.skills = [SkillState(1, basic, SkillTarget.PASSIVE, "基本技能", 0, 0, 0)]

    return change


def plan(*changes: dict[str, Any], **more: Any) -> LoadedProfile:
    return demo_profile(town_service=OFF, job_change=list(changes), **more)


def hunting_as(town: Town, job: int) -> Any:
    return lambda: town.world.me.job_id == job and town.world.me.map == FIELD and town.controller.view().errand is None


class Shelf:
    """A loader with these profiles."""

    def __init__(self, **profiles: LoadedProfile) -> None:
        self.profiles = {name: replace(profile, name=name) for name, profile in profiles.items()}
        self.asked: list[str | None] = []
        self.wrong: dict[str, Exception] = {}

    def load(self, name: str | None) -> LoadedProfile:
        self.asked.append(name)
        if name in self.wrong:
            raise self.wrong[name]
        if name not in self.profiles:
            raise OSError("沒有這個檔案")
        return self.profiles[name]

    def names(self) -> tuple[str, ...]:
        return tuple(self.profiles)


async def test_a_novice_becomes_a_swordman_and_hunts_on() -> None:
    # A goal of job level 10 is for the job it ends with: it must not stop the novice.
    town = await Town(novice(), profile=plan({"to": "劍士"}, goal={"job_level": 10})).begin()
    await town.until(hunting_as(town, 1))
    assert town.state is RunState.RUNNING, town.why
    assert [args["text"] for args in town.did(ActionKind.DIALOG_CHOOSE)] == ["我想成為劍士。", "是的，我要。"]
    worn = [item.item_id for item in town.world.bag if item.equipped]
    assert FALCHION in worn
    town.world.me = replace(town.world.me, job_level=10)
    await town.until(lambda: False)
    assert "Job 等級到 10" in town.why


async def test_who_has_the_rebirth_first_in_the_plan_goes_on_from_it() -> None:
    def reborn(world: TownWorld) -> None:
        novice()(world)
        world.me = replace(world.me, job_id=4001)

    way = [{"to": name} for name, _ in job_tree.filled([("轉生", False), ("騎士領主", False)])]
    town = await Town(reborn, profile=plan(*way)).begin()
    # Of the names of the game only this one is known to the made-up guild.
    await town.until(lambda: town.world.me.job_id in (1, 4002))


@pytest.mark.parametrize("entry", [{"to": "盧恩龍爵"}, {"to": "盧恩龍爵", "from_job": "盧恩騎士"}])
def test_a_third_job_without_the_rebirth_is_told_why_it_ends_there(entry: dict[str, Any]) -> None:
    """Said was only that nothing led on from a rune knight, from which the usual way leads on; and with from_job they
    went to the guild that takes nobody of them."""

    settings = replace(plan(entry), job_quests=job_quests.read(PRESETS))
    frame = Town(novice()).world.frame(1)
    for job, ends in ((4054, True), (4060, False)):
        me = replace(frame.self, job_id=job, job_name="盧恩騎士", base_level=200, job_level=70)
        s = Situation(PlanContext(replace(frame, self=me), settings, (), Mode.ACTIVE), Memory(), (), None, True)
        assert (next_job.ripe(s) is None) is ends
        assert any("沒有轉生過，不能四轉" in skip.reason for skip in s.skipped) is ends


async def test_who_is_ready_at_the_end_of_the_registration_goes_to_the_guild_at_once() -> None:
    """Seen live: Job 10 came at the academy, whose trip has no other errand; the change that nobody had tried counted
    as failed, and the novice hunted on for five minutes."""

    def reception(world: TownWorld) -> Script:
        world.me = replace(world.me, job_level=10)
        yield Page("close", "請好好使用。")

    def change(world: TownWorld) -> None:
        novice(level=1)(world)
        world.links[TOWN] |= {"iz_ac01": (125, 57)}
        world.links |= {"iz_ac01": {TOWN: (99, 29)}}
        world.npcs.append(Npc(701, "學院接待員", "iz_ac01", (100, 39), reception))

    profile = demo_profile(job_change=[{"to": "劍士"}], server_features={"novice_academy": True})
    town = await Town(change, profile=profile).begin()
    kills = town.controller.view().stats.kills
    await town.until(lambda: town.world.me.job_id == 1)
    assert town.world.me.job_level is not None and town.controller.view().stats.kills == kills


async def test_the_way_to_the_guild_over_the_hunting_ground_is_walked_once() -> None:
    """Seen live: on that field the wing brought a high novice home again, and at the guild they turned round to buy the
    next one; so it went on, a thousand Zeny for every round."""

    def change(world: TownWorld) -> None:
        novice()(world)
        world.links[TOWN].pop(GUILD)
        world.links[FIELD][GUILD] = (70, 170)
        world.links[GUILD] = {FIELD: (150, 60)}
        world.me = replace(world.me, map=TOWN, cell=(156, 180), zeny=20_000)
        world.prices[602] = 1_000
        world.give(602, 1)

    supplies = {"蝴蝶翅膀": {"min": 1, "keep": 1, "buy_to": 1}}
    whole_map = {"map": FIELD, "waypoints": [[155, 190], [175, 180]]}
    service, first = {"save_map": TOWN}, [{"to": "劍士"}]
    items = {"supplies": supplies}
    profile = demo_profile(job_change=first, lock_map=whole_map, town_service=service, items=items)
    town = await Town(change, profile=profile).begin()
    await town.until(lambda: town.world.me.job_id == 1)
    assert not [args for args in town.did(ActionKind.USE_ITEM) if args["item_id"] == 602]
    assert [intent.args["map"] for intent in town.sent(ActionKind.NAVIGATE)].count(GUILD) == 1


@pytest.mark.parametrize("asked", [0, 1, 2])
async def test_taekwon_takes_three_talks_and_goes_on_from_any_of_them(asked: int) -> None:
    town = await Town(to_be_taekwon(asked=asked), profile=plan({"to": "跆拳"})).begin()
    await town.until(hunting_as(town, TAEKWON))
    assert town.state is RunState.RUNNING, town.why
    assert len(town.did(ActionKind.DIALOG_TALK)) == 3 - asked


async def test_taekwon_waits_for_base_level_20() -> None:
    town = await Town(to_be_taekwon(base=19), profile=plan({"to": "跆拳少年少女"})).begin()
    for _ in range(300):
        await town.controller.step()
    assert town.state is RunState.RUNNING and town.world.me.map == FIELD
    assert any("Base 19，要到 20" in skipped.reason for skipped in town.last.skipped)


async def test_a_thief_has_two_people_to_see() -> None:
    town = await Town(novice(), profile=plan({"to": "Thief"})).begin()
    await town.until(hunting_as(town, 6))
    assert town.state is RunState.RUNNING, town.why
    assert [args["target"] for args in town.did(ActionKind.DIALOG_TALK)] == ["602:1", "603:1"]


@pytest.mark.parametrize("wings", [0, 1])
async def test_the_warper_leads_to_a_guild_that_cannot_be_walked_to(wings: int) -> None:
    def change(world: TownWorld) -> None:
        novice()(world)
        world.links[TOWN].pop(PYRAMID)
        world.links["moc_ruins"] = {PYRAMID: (100, 185)}
        world.links[PYRAMID] = {"moc_ruins": (60, 161)}
        if wings:
            world.give(602, wings)

    town = await Town(change, profile=plan({"to": "盜賊"}, server_features={"tw_warper": True})).begin()
    await town.until(lambda: town.state is RunState.PAUSED or hunting_as(town, 6)())
    chosen = [args["text"] for args in town.did(ActionKind.DIALOG_CHOOSE)]
    assert chosen[:3] == ["城鎮", "下一頁", "沙漠之都 夢羅克（moc_ruins）"]
    assert town.world.me.job_id == 6
    if wings:
        assert town.state is RunState.RUNNING, town.why
    else:
        assert town.last.halt == "no_route" and town.world.me.map == PYRAMID


@pytest.mark.parametrize("then", ["", "盜賊練功"])
async def test_after_the_warper_the_wing_is_the_way_back(then: str) -> None:
    """The merchant died twice on moc_fild03, on a way that could be walked."""

    def change(world: TownWorld) -> None:
        novice()(world)
        world.links["moc_ruins"] = {PYRAMID: (100, 185)}
        world.links[PYRAMID] = {"moc_ruins": (60, 161), TOWN: (150, 60)}
        world.give(602, 1)

    warper = {"tw_warper": True}
    shelf = Shelf(盜賊練功=plan(mode="active"))
    first = plan({"to": "盜賊", "then": then}, server_features=warper)
    town = await Town(change, profile=first, loader=shelf).begin()
    await town.until(hunting_as(town, 6))
    assert town.controller.view().profile_name == (then or first.name)
    assert not any(b.item_id == 602 for b in town.world.bag)


@pytest.mark.parametrize("job", [0, 1])
async def test_nothing_changes_that_was_not_written_down(job: int) -> None:
    changes = () if job == 0 else ({"to": "盜賊"},)

    def change(world: TownWorld) -> None:
        novice()(world)
        world.me = replace(world.me, job_id=job)

    town = await Town(change, profile=plan(*changes)).begin()
    for _ in range(600):
        await town.controller.step()
    assert town.world.me.job_id == job and not town.sent(ActionKind.DIALOG_TALK)
    assert not [i for i in town.sent(ActionKind.NAVIGATE) if i.args["map"] != FIELD]


async def test_below_the_level_the_hunt_goes_on() -> None:
    town = await Town(novice(level=9), profile=plan({"to": "劍士"})).begin()
    for _ in range(300):
        await town.controller.step()
    assert town.state is RunState.RUNNING and town.world.me.map == FIELD
    assert any("Job 9，要到 10" in skipped.reason for skipped in town.last.skipped)


async def test_without_the_basic_skill_it_says_so_before_leaving() -> None:
    town = await Town(novice(basic=7), profile=plan({"to": "劍士"})).begin()
    await town.until(lambda: False)
    assert (town.state, town.last.halt) == (RunState.PAUSED, "job_not_ready")
    assert "現在是 Lv7" in town.why and town.world.me.map == FIELD


@pytest.mark.parametrize("where", [TOWN, FIELD])
@pytest.mark.parametrize("dex", [1, 14])
async def test_points_that_are_left_are_spent_first_however_long_it_takes(where: str, dex: int) -> None:
    def change(world: TownWorld) -> None:
        novice(basic=0)(world)
        world.skills = [replace(world.skills[0], upgradable=True)]
        world.me = replace(world.me, map=where, cell=(150, 60) if where == TOWN else world.me.cell)
        world.me = replace(world.me, stats={"dex": (1, 0, 2)}, status_points=48, skill_points=9)
        world.extras.append(Upkeep())

    stats, skills = [{"stat": "dex", "until": dex}], [{"skill": 1, "level": 9}]
    growth = {"enabled": True, "stat_targets": stats, "skill_targets": skills}
    town = await Town(change, profile=plan({"to": "劍士"}, growth_plan=growth)).begin()
    await town.until(lambda: town.world.me.job_id == 1)
    assert town.state is RunState.RUNNING, town.why


@pytest.mark.parametrize("arrived", [False, True])
async def test_points_go_on_after_the_game_was_started_anew(arrived: bool) -> None:
    """One order was on its way when the game went down: it was never known what became of it, and 48 points lay there
    until the end of the night."""

    def change(world: TownWorld) -> None:
        novice()(world)
        world.me = replace(world.me, stats={"dex": (1, 0, 2)}, status_points=9)
        world.extras.append(Upkeep())
        world.breaks_at = (ActionKind.ALLOCATE_STAT, "before")

    growth = {"enabled": True, "stat_targets": [{"stat": "dex", "until": 9}], "skill_targets": []}
    town = await Town(change, profile=plan(growth_plan=growth)).begin()
    world, asked = town.world, ActionKind.ALLOCATE_STAT
    await town.until(lambda: not world.connected)
    if arrived:
        world.me = replace(world.me, stats={"dex": (5, 0, 2)}, status_points=1)
    for _ in range(50):
        await town.controller.step()
    # As the new game counts them, the first login has the numbers that it had in the old one.
    world.connected = world._news = True
    world.reconcile(asked, TicketState.UNKNOWN, GAME_GONE)
    await town.controller.step()
    town.go_on()
    for _ in range(100):
        await town.controller.step()
    assert town.state is RunState.RUNNING and len(town.sent(asked)) == 1, "not before it is known what was lost"
    for _ in range(300):
        await town.controller.step()
    assert not town.controller._book.consumption_unknown
    assert len(town.sent(asked)) == (1 if arrived else 5)
    # A level later there are points again.
    world.me = replace(world.me, status_points=(world.me.status_points or 0) + 2)
    for _ in range(50):
        await town.controller.step()
    assert len(town.sent(asked)) == (2 if arrived else 6)


async def test_the_point_of_a_level_on_the_way_is_spent_beside_the_guild_master() -> None:
    """Seen live: basic skill 8 and one point left, and the priest was asked for four minutes."""

    def change(world: TownWorld) -> None:
        novice()(world)
        world.extras.append(Upkeep())

    plans = {"enabled": True, "stat_targets": [], "skill_targets": [{"skill": 1, "level": 9}]}
    town = await Town(change, profile=plan({"to": "劍士"}, growth_plan=plans)).begin()
    await town.until(lambda: town.world.me.map != FIELD)
    town.world.skills = [replace(town.world.skills[0], level=8, upgradable=True)]
    town.world.me = replace(town.world.me, skill_points=1)
    await town.until(lambda: town.world.me.job_id == 1)
    assert town.world.skills[0].level == 9 and town.world.me.skill_points == 0, town.why


async def test_an_npc_that_does_not_do_it_is_not_asked_twice() -> None:
    town = await Town(novice(talk=refuses), profile=plan({"to": "劍士"})).begin()
    await town.until(lambda: False)
    assert (town.state, town.last.halt) == (RunState.PAUSED, "job_unchanged")
    assert len(town.did(ActionKind.DIALOG_TALK)) == 1


async def test_an_unknown_menu_is_the_players() -> None:
    settings = plan({"to": "劍士", "options": ["我要當劍士"]})
    town = await Town(novice(), profile=settings).begin()
    await town.until(lambda: False)
    assert (town.state, town.last.halt) == (RunState.PAUSED, "unknown_dialog")
    assert town.world.me.job_id == 0


async def test_another_job_by_the_npc_the_player_names() -> None:
    def master(world: TownWorld) -> Script:
        yield Page("menu", "要轉成什麼？", ("騎士", "十字軍"))
        world.me = replace(world.me, job_id=7, job_name="騎士", job_level=1)
        yield Page("close", "好了。")

    def change(world: TownWorld) -> None:
        novice()(world)
        world.npcs.append(Npc(604, "轉職大師", TOWN, (100, 100), master))
        world.me = replace(world.me, job_id=1, job_name="劍士", job_level=40)

    knight = {"to": "騎士", "at_job_level": 40, "npc": f"{TOWN} 100 100", "options": ["騎士"]}
    for entries in ([{**knight, "from_job": "劍士"}], [{"to": "劍士"}, knight]):
        town = await Town(change, profile=plan(*entries)).begin()
        await town.until(hunting_as(town, 7))
        assert town.state is RunState.RUNNING, town.why


@pytest.mark.parametrize("more", [{}, {"from_job": "劍士"}])
async def test_a_quest_for_the_player_stops_no_training(more: dict[str, str]) -> None:
    """Nor does it look for the NPC. When the player has done it, the settings meant for the new job come on."""

    def change(world: TownWorld) -> None:
        novice()(world)
        world.me = replace(world.me, job_id=1, job_name="劍士", job_level=50)

    shelf = Shelf(騎士練功=plan(mode="active"))
    entry = {"to": "騎士", "then": "騎士練功", **more}
    town = await Town(change, profile=plan(entry), loader=shelf).begin()
    for _ in range(600):
        await town.controller.step()
        assert town.state is RunState.RUNNING, town.why
    assert not town.sent(ActionKind.DIALOG_TALK) and not shelf.asked
    assert not [i for i in town.sent(ActionKind.NAVIGATE) if i.args["map"] != FIELD]
    told = [skip.reason for decision in town.tape.decisions for skip in decision.skipped if skip.label == "轉職成騎士"]
    assert told and "要自己做" in told[-1]
    town.world.me = replace(town.world.me, job_id=7, job_name="騎士", job_level=1)
    await town.until(lambda: town.controller.view().profile_name == "騎士練功")
    assert town.state is RunState.RUNNING, town.why


async def test_the_other_settings_take_over() -> None:
    shelf = Shelf(劍士練功=plan(mode="active", lock_map={"map": FIELD, "center": [170, 180], "radius": [20, 20]}))
    town = await Town(novice(), profile=plan({"to": "劍士", "then": "劍士練功"}), loader=shelf).begin()
    await town.until(lambda: hunting_as(town, 1)() and town.controller.view().profile_name == "劍士練功")
    assert town.state is RunState.RUNNING, town.why
    assert shelf.asked == ["劍士練功"]
    assert FALCHION in [item.item_id for item in town.world.bag if item.equipped]


async def test_a_character_that_has_changed_already_goes_on_with_the_other_settings() -> None:
    def change(world: TownWorld) -> None:
        novice()(world)
        world.me = replace(world.me, job_id=1, job_level=3)

    shelf = Shelf(劍士練功=plan(mode="active"))
    town = await Town(change, profile=plan({"to": "劍士", "then": "劍士練功"}), loader=shelf).begin()
    await town.until(lambda: town.controller.view().profile_name == "劍士練功")
    assert town.state is RunState.RUNNING and not town.sent(ActionKind.DIALOG_TALK)


async def test_settings_that_cannot_be_read_stop_the_run() -> None:
    town = await Town(novice(), profile=plan({"to": "劍士", "then": "沒有這個"}), loader=Shelf()).begin()
    await town.until(lambda: False)
    assert (town.state, town.last.halt) == (RunState.PAUSED, "profile_not_loaded")
    assert town.world.me.job_id == 1


async def test_a_stop_in_the_middle_of_the_talk_loses_nothing() -> None:
    shelf = Shelf(劍士練功=plan(mode="active"))
    town = await Town(novice(), profile=plan({"to": "劍士", "then": "劍士練功"}), loader=shelf).begin()
    await town.until(lambda: town.world.me.job_id == 1)
    town.controller.post(Command(CommandKind.PAUSE))
    await town.controller.step()
    assert town.state is RunState.PAUSED
    for _ in range(20):
        await town.controller.step()
    # The player reads the last page and closes it.
    town.world._close_all()
    town.go_on()
    await town.controller.step()
    await town.until(lambda: hunting_as(town, 1)() and town.controller.view().profile_name == "劍士練功")
    assert town.state is RunState.RUNNING, town.why
    assert len(town.did(ActionKind.DIALOG_TALK)) == 1


async def test_the_change_of_settings_replays_the_same(tmp_path: Path) -> None:
    first, then = plan({"to": "劍士", "then": "劍士練功"}, mode="active"), plan(mode="active")
    recorder = JsonlRecorder(tmp_path / "job.jsonl", RunInfo("town", first, SourceKind.MOCK, Mode.ACTIVE, 7))
    town = await Town(novice(), profile=first, loader=Shelf(劍士練功=then), recorder=recorder).begin()
    await town.until(hunting_as(town, 1))
    assert town.controller.view().profile_name == "劍士練功"
    await town.controller.shutdown()
    assert recorder.status.path is not None and recorder.status.complete

    def factory(parts: ReplayParts) -> Controller:
        return Controller(
            source=parts.source,
            sink=parts.sink,
            planner=RulePlanner(),
            profile=parts.profile,
            run_id=parts.run_id,
            loader=parts.loader,
            recorder=parts.recorder,
            mode=parts.mode,
        )

    report = await ReplayRun(load_recording(recorder.status.path), factory).finish()
    assert report.verdict is Verdict.SAME, (report.differences, report.problems, report.violations)


async def test_a_goal_goes_on_with_the_next_plan() -> None:
    shelf = Shelf(下一段=plan(mode="active"))
    first = plan(goal={"base_level": 1, "then": "下一段"})
    town = await Town(novice(), profile=first, loader=shelf).begin()
    await town.until(lambda: town.controller.view().profile_name == "下一段")
    assert town.state is RunState.RUNNING and shelf.asked == ["下一段"], town.why


async def test_a_next_plan_that_cannot_be_read_stops_the_run() -> None:
    town = await Town(novice(), profile=plan(goal={"base_level": 1, "then": "沒有這個"}), loader=Shelf()).begin()
    await town.until(lambda: False)
    assert (town.state, town.last.halt) == (RunState.PAUSED, "profile_not_loaded")


@pytest.mark.parametrize(("zeny", "goes"), [(955, False), (1_100, True)])
async def test_nobody_goes_to_the_thieves_without_the_way_back(zeny: int, goes: bool) -> None:
    """The warper takes one there for nothing. Back it is a wing or the Kafra."""

    def change(world: TownWorld) -> None:
        novice()(world)
        world.links[TOWN].pop(PYRAMID)
        world.links["moc_ruins"] = {PYRAMID: (100, 185)}
        world.links[PYRAMID] = {"moc_ruins": (60, 161)}
        world.bag = [i for i in world.bag if i.equipped]
        world.me = replace(world.me, zeny=zeny, weight=300)
        world.prices[602] = 1_000

    items = {
        "supplies": {"蝴蝶翅膀": {"min": 1, "keep": 1, "buy_to": 1}, "白色藥水": {"min": 5, "keep": 9, "buy_to": 9}}
    }
    more = {"server_features": {"tw_warper": True}, "safety": {"keep_going": True}, "mode": "active"}
    service = {"min_zeny_reserve": 0, "goods": {}, "save_map": TOWN}
    profile = demo_profile(items, town_service=service, job_change=[{"to": "盜賊"}], **more)
    town = await Town(change, profile=profile).begin()
    if goes:
        await town.until(hunting_as(town, 6))
    else:
        await town.until(lambda: bool(town.sent(ActionKind.ATTACK)))
        for _ in range(500):
            await town.controller.step()
        assert town.world.me.map == FIELD and town.world.me.job_id == 0


@pytest.mark.parametrize(("zeny", "loot", "goes"), [(500, 200, True), (500, 100, False), (1_100, 1, True)])
async def test_the_loot_pays_for_the_wing_and_for_nothing_else_before_it(zeny: int, loot: int, goes: bool) -> None:
    """Seen live: 887 of 1,000 Zeny, and ten green potions were bought for 600 of them."""

    def change(world: TownWorld) -> None:
        novice()(world)
        world.links[TOWN].pop(PYRAMID)
        world.links["moc_ruins"] = {PYRAMID: (100, 185)}
        world.links[PYRAMID] = {"moc_ruins": (60, 161)}
        world.bag = [i for i in world.bag if i.equipped]
        world.me = replace(world.me, zeny=zeny, weight=300)
        world.prices |= {602: 1_000, ARROW: 1, 611: 40}
        world.pays[JELLOPY] = 3
        world.give(JELLOPY, loot)
        world.bag.append(new_item(100, SPARE_BOW, 1, identified=False))

    items = {
        "supplies": {
            "蝴蝶翅膀": {"min": 1, "keep": 1, "buy_to": 1},
            "箭矢": {"min": 1, "keep": 2_000, "buy_to": 2_000},
        },
        "sell_whitelist": ["傑勒比結晶"],
        "identify": {"enabled": True},
    }
    more = {"server_features": {"tw_warper": True}, "safety": {"keep_going": True}, "mode": "active"}
    service = {"min_zeny_reserve": 0, "goods": {}, "save_map": TOWN}
    profile = demo_profile(items, town_service=service, job_change=[{"to": "盜賊"}], **more)
    town = await Town(change, profile=profile).begin()
    if goes:
        await town.until(lambda: town.world.me.job_id == 6)
        assert next(iter(town.did(ActionKind.SHOP_BUY)))["items"][0]["item_id"] == 602
    else:
        await town.until(lambda: bool(town.sent(ActionKind.ATTACK)))
        assert not town.did(ActionKind.SHOP_SELL)


async def test_the_talk_is_ended_before_the_new_job_goes_shopping() -> None:
    """Seen live: the change came one page before the end, the archer wanted arrows at once, and for eight seconds the
    client refused every way out of the guild because of the open window."""

    def guild(world: TownWorld) -> Script:
        yield Page("next", "你是去過英靈殿的人。")
        become(world, 4002)
        world.give(JELLOPY, 10)
        yield Page("close", "保重。")

    def change(world: TownWorld) -> None:
        novice(talk=guild)(world)
        world.me = replace(world.me, job_id=4001)

    town = await Town(change, profile=demo_profile(job_change=[{"to": "劍士"}])).begin()
    await town.until(hunting_as(town, 4002))
    kinds = [kind for kind, _ in town.world.done]
    ended = kinds.index(ActionKind.DIALOG_CLOSE, kinds.index(ActionKind.DIALOG_NEXT))
    assert ActionKind.NAVIGATE not in kinds[kinds.index(ActionKind.DIALOG_NEXT) : ended]
    assert not [row for row in town.world.bag if row.item_id == JELLOPY]


def test_no_wing_is_spent_in_the_town_of_the_warper() -> None:
    """Seen live: from the guild to the shops on foot, then by wing to the save point, and back to the shops for another
    wing, all of it before every way to the training map."""

    def change(world: TownWorld) -> None:
        world.give(602, 1)
        world.me = replace(world.me, map=TOWN, cell=(120, 100))

    settings = demo_profile(town_service={"save_map": TOWN}, server_features={"tw_warper": True})
    memory, frame = Memory(), Town(change, profile=settings).world.frame(1)
    memory.town.far = True
    s = Situation(PlanContext(frame, settings, (), Mode.ACTIVE), memory, (), None, True)
    out = travel.to_ground(s, "整補完成")
    assert isinstance(out, Intent) and out.kind is ActionKind.NAVIGATE


@pytest.mark.parametrize(
    ("here", "goal", "wings", "zeny", "goes"),
    [
        ("prontera", "pay_d03_i", 0, 140_000, True),
        ("prontera", "pay_d03_i", 1, 140_000, False),
        ("prontera", "pay_d03_i", 0, 300, False),
        ("prontera", "prt_fild08", 0, 140_000, False),
        ("mjolnir_12", "pay_d03_i", 0, 140_000, False),
    ],
)
def test_nobody_leaves_the_town_for_a_far_ground_without_the_wing_home(
    here: str, goal: str, wings: int, zeny: int, goes: bool
) -> None:
    """Seen live: from the Eden Group straight to the haunted cave of Payon, and four minutes home on foot."""

    def change(world: TownWorld) -> None:
        world.bag = [item for item in world.bag if item.item_id != 602]
        if wings:
            world.give(602, wings)
        world.me = replace(world.me, map=here, cell=(100, 100), zeny=zeny, weight=100)

    items = {"supplies": {"蝴蝶翅膀": {"min": 0, "keep": 5, "buy_to": 5}}}
    more = {"server_features": {"tw_warper": True}, "lock_map": {"map": goal, "waypoints": [[103, 63]]}}
    settings = demo_profile(items, town_service={"save_map": TOWN, "min_zeny_reserve": 0}, **more)
    memory, frame = Memory(), Town(change, profile=settings).world.frame(1)
    s = Situation(PlanContext(frame, settings, (), Mode.ACTIVE), memory, (), None, True)
    assert why_go.look(s, on_ground=False) is None
    assert (memory.town.trip is not None and memory.town.trip.code == why_go.NO_WING) is goes


@pytest.mark.parametrize(
    ("here", "goal", "to"),
    [("gef_fild07", "pay_dun00", "prt_fild08"), ("mjolnir_12", "mjolnir_05", "mjolnir_05")],
)
def test_without_a_wing_the_way_leads_by_the_warper_when_he_is_nearer(here: str, goal: str, to: str) -> None:
    """Seen live: with 706 Zeny on foot from Geffen to the cave of Payon, thirteen maps, past him."""

    def change(world: TownWorld) -> None:
        world.bag = [item for item in world.bag if item.item_id != 602]
        world.me = replace(world.me, map=here, cell=(100, 100))

    ground = {"map": goal, "waypoints": [[103, 63]]}
    settings = demo_profile(town_service={"save_map": TOWN}, server_features={"tw_warper": True}, lock_map=ground)
    memory, frame = Memory(), Town(change, profile=settings).world.frame(1)
    s = Situation(PlanContext(frame, settings, (), Mode.ACTIVE), memory, (), None, True)
    out = travel.to_ground(s, "不在練功地圖")
    assert isinstance(out, Intent) and out.kind is ActionKind.NAVIGATE and out.args["map"] == to


@pytest.mark.parametrize(
    ("home", "goal", "to"),
    [
        # Nobody walks into the nightmare of the pyramid: only the warper goes there.
        ("alberta", "moc_prydn1", "prt_fild08"),
        ("alberta", "pay_fild03", "pay_fild03"),
        (TOWN, "moc_prydn1", "moc_prydn1"),
    ],
)
def test_a_wing_that_leads_to_another_town_is_no_way_to_the_warper(home: str, goal: str, to: str) -> None:
    """Seen live: at home in Alberta, with three wings, a ranger asked the client twenty minutes long, ten times a
    second, for a way on foot that there is not."""

    def change(world: TownWorld) -> None:
        world.give(602, 3)
        world.me = replace(world.me, map="alberta", cell=(100, 100))

    ground = {"map": goal, "waypoints": [[103, 63]]}
    settings = demo_profile(town_service={"save_map": home}, server_features={"tw_warper": True}, lock_map=ground)
    memory, frame = Memory(), Town(change, profile=settings).world.frame(1)
    s = Situation(PlanContext(frame, settings, (), Mode.ACTIVE), memory, (), None, True)
    out = travel.to_ground(s, "整補完成")
    assert isinstance(out, Intent) and out.kind is ActionKind.NAVIGATE and out.args["map"] == to


@pytest.mark.parametrize(
    ("zeny", "minutes", "waits"), [(100, 4, True), (100, 6, False), (900, 6, True), (900, 11, False)]
)
def test_the_wait_for_the_wing_is_longer_when_most_of_it_is_there(zeny: int, minutes: int, waits: bool) -> None:
    """Seen live: after five minutes, with 900 of the 1,000 Zeny, to the guild in Payon and six minutes back on foot."""

    def change(world: TownWorld) -> None:
        novice()(world)
        world.bag = [item for item in world.bag if item.equipped]
        world.me = replace(world.me, zeny=zeny)

    service = {"min_zeny_reserve": 0, "goods": {}, "save_map": TOWN}
    more = {"server_features": {"tw_warper": True}, "job_change": [{"to": "弓箭手"}]}
    settings = demo_profile(
        {"supplies": {"蝴蝶翅膀": {"min": 1, "keep": 1, "buy_to": 1}}}, town_service=service, **more
    )
    memory, frame = Memory(), Town(change, profile=settings).world.frame(1)
    s = Situation(PlanContext(frame, settings, (), Mode.ACTIVE), memory, (), None, True)
    why_go.brings_money(s)
    memory.town.ripe_ms = s.now - minutes * 60_000
    assert goods.guild_is_far(s) is waits
