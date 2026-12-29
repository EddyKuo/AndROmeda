"""From novice to the fourth job by one name in the settings: which job comes next, at what level, and by what quest."""

from __future__ import annotations

from collections.abc import Iterator
from dataclasses import replace
from functools import partial
from typing import Any

import pytest
from town_fakes import Town

from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import PlanContext, Situation
from ro_agent.behavior.town import next_job, outfitting
from ro_agent.config.job_quests import JobQuest, Material, QuestStep, When
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.types import Mode, RunState, SkillState, SkillTarget
from ro_agent.rules import job_tree
from ro_agent.rules.first_jobs import first_job
from ro_agent.sources.mock_town import FIELD, TOWN, Npc, Page, Script, TownWorld, demo_profile

FOURTH = [job.name for job in job_tree.JOBS if job.tier == job_tree.FOURTH]
OFF = {"enabled": False}
GUILD_CELL = (100, 100)
FRAME = Town().world.frame(1)


def quest_of(job: job_tree.Job) -> JobQuest:
    """One talk in town. As in the scripts: a third job takes the plain second one as well as the reborn one."""
    before = job_tree.before(job.name)
    step = QuestStep(when=When(no_quest=True), do="talk", npcs=((TOWN, *GUILD_CELL),), town=TOWN, near=(TOWN,))
    return JobQuest(
        job=job.constant,
        name=job.name,
        ids=job.ids,
        before=before,
        zeny=0,
        base_level=0,
        awaits=(),
        quests=frozenset(),
        keep=frozenset(),
        weapon=0,
        weaker=frozenset(),
        steps=(step,),
        sex=job.sex,
    )


def plan(last: str, without: tuple[str, ...] = (), **more: Any) -> LoadedProfile:
    names = [name for name, _ in job_tree.filled([(last, False)])]
    made = demo_profile(town_service=OFF, job_change=[{"to": name} for name in names], **more)
    known = [job for name in names if first_job(name) is None and (job := job_tree.find(name)) and name not in without]
    return replace(made, job_quests={job.name: quest_of(job) for job in known})


def seen(profile: LoadedProfile, job: int, base: int, level: int, sex: str = "male") -> Situation:
    frame = FRAME
    frame = replace(frame, self=replace(frame.self, job_id=job, base_level=base, job_level=level, sex=sex))
    return Situation(PlanContext(frame, profile, (), Mode.ACTIVE), Memory(), [], None, True, ())


def steps(last: str, profile: LoadedProfile, job: int) -> Iterator[tuple[str, int, int]]:
    """What we become one after the other, and at which Base and Job level."""
    sex = known.sex if (known := job_tree.find(last)) else ""
    while True:
        rows = [(base, level) for base in (1, 20, 99, 200) for level in (1, 10, 50, 60, 70, 99)]
        fits = [row for row in rows if next_job.ripe(seen(profile, job, *row, sex or "male")) is not None]
        if not fits:
            return
        at = next_job.ripe(seen(profile, job, *fits[0], sex or "male"))
        assert at is not None
        to = job_tree.find(profile.settings.config.job_change[at].to)
        assert to is not None
        yield to.name, *fits[0]
        now = job_tree.of(job)
        reborn = job == job_tree.HIGH_NOVICE or (now is not None and now.tier == job_tree.TOP_SECOND)
        job = min(to.high if reborn and to.high else to.ids)


@pytest.mark.parametrize("last", FOURTH)
def test_every_fourth_job_is_reached(last: str) -> None:
    summoner = last == "魂靈師"
    found = list(steps(last, plan(last), 4218 if summoner else 0))
    assert found[-1][0] == last and found[-1][1] == 200
    way = [name for name, _, _ in found]
    if job_tree.REBIRTH in way:
        # The guild of the first job is seen twice.
        assert len(way) == 7 and way[0] == way[3], way


def test_the_levels_of_the_usual_way() -> None:
    assert list(steps("風鷹狩獵者", plan("風鷹狩獵者"), 0)) == [
        ("弓箭手", 1, 10),
        ("獵人", 1, 50),
        ("轉生", 99, 50),
        ("弓箭手", 1, 10),
        ("神射手", 1, 50),
        ("遊俠", 99, 70),
        ("風鷹狩獵者", 200, 70),
    ]


@pytest.mark.parametrize(("job", "next_one"), [(11, "轉生"), (4012, "遊俠"), (4062, "風鷹狩獵者")])
def test_who_has_come_part_of_the_way_goes_on_from_there(job: int, next_one: str) -> None:
    assert next(steps("風鷹狩獵者", plan("風鷹狩獵者"), job))[0] == next_one


def test_who_is_on_another_way_changes_nothing() -> None:
    assert not list(steps("風鷹狩獵者", plan("風鷹狩獵者"), 7))
    # A ranger who was never reborn goes no further, in any version of the game.
    s = seen(plan("風鷹狩獵者"), 4056, 200, 70)
    assert next_job.following(s) is None and any("沒有轉生過，不能四轉" in skip.reason for skip in s.skipped)


def test_without_the_quest_of_the_rebirth_a_hunter_does_not_go_past_it() -> None:
    """The way to a third job from the plain second one is open, but the points of the rebirth would be lost."""
    profile = plan("風鷹狩獵者", without=("轉生",))
    s = seen(profile, 11, 99, 50)
    assert next_job.following(s) is None and any("先繼續練功" in skip.reason for skip in s.skipped)
    # Done by the player, it goes on.
    assert next(steps("風鷹狩獵者", profile, 4001))[0] == "弓箭手"


ROAD = QuestStep(when=When(), do="talk", fight_back=True)


def test_money_is_kept_for_the_next_job_but_not_from_what_wins_its_fight() -> None:
    """Seen live: a rogue with 298,000 Zeny bought a coat and went for the shadows without shield, shoes and hat."""
    profile = plan("遊俠")
    assert outfitting.soon_another(seen(profile, 4012, 99, 70))
    quest = profile.job_quests["遊俠"]
    shadow = QuestStep(
        when=When(), do="gather", items=(Material(item=2077, name="皮影魔", count=1, quest=7171, hp=244_400),)
    )
    fights = replace(profile, job_quests={**profile.job_quests, "遊俠": replace(quest, steps=(*quest.steps, shadow))})
    assert not outfitting.soon_another(seen(fights, 4012, 99, 70))
    # A way through monsters is a fight too: a whitesmith went to the Dimiks with the axe of a novice.
    road = replace(profile, job_quests={**profile.job_quests, "遊俠": replace(quest, steps=(ROAD, *quest.steps))})
    assert not outfitting.soon_another(seen(road, 4012, 99, 70))


@pytest.mark.parametrize(("base", "level", "goes"), [(99, 69, False), (99, 60, True)])
def test_the_player_says_when(base: int, level: int, goes: bool) -> None:
    profile = plan("遊俠")
    if goes:
        entries = [
            change.model_copy(update={"at_job_level": 60}) if change.to == "遊俠" else change
            for change in profile.settings.config.job_change
        ]
        config = profile.settings.config.model_copy(update={"job_change": entries})
        profile = replace(profile, settings=profile.settings.model_copy(update={"config": config}))
    assert (next_job.ripe(seen(profile, 4012, base, level)) is not None) is goes


async def test_one_run_goes_the_whole_way() -> None:
    """The controller, with one NPC in town who does all that has a quest, and the real way to the first guild."""
    profile = plan("風鷹狩獵者")
    order = [job_tree.find(change.to) for change in profile.settings.config.job_change]
    been: list[int] = []

    def become(world: TownWorld, job: int) -> None:
        been.append(job)
        # As strong as the next step asks for, at once.
        world.me = replace(world.me, job_id=job, job_name=str(job), job_level=70, base_level=200)

    def guild(world: TownWorld) -> Script:
        if world.me.job_id == job_tree.HIGH_NOVICE:
            yield Page("next", "恭喜你重生了。")
            become(world, 4004)
        elif (yield Page("menu", "", ("我想成為弓箭手。", "沒事。"))) == 0:
            become(world, 3)
        yield Page("close", "再見。")

    def master(world: TownWorld) -> Script:
        for job in order:
            earlier = [other.name for other in order if other is not None]
            if job is None or first_job(job.name) is not None:
                continue
            if world.me.job_id in job_tree.before(job.name, earlier[: earlier.index(job.name)]):
                yield Page("next", "你準備好了。")
                become(world, min(job.high or job.ids))
                break
        yield Page("close", "好了。")

    def change(world: TownWorld) -> None:
        world.links[TOWN]["payon_in02"] = (70, 170)
        world.links["payon_in02"] = {TOWN: (150, 60)}
        world.npcs += [
            Npc(601, "弓箭手公會服務人員", "payon_in02", (64, 71), guild),
            Npc(602, "轉職大師", TOWN, GUILD_CELL, partial(master)),
        ]
        world.me = replace(world.me, job_id=0, job_level=10, base_level=12)
        world.skills = [SkillState(1, 9, SkillTarget.PASSIVE, "基本技能", 0, 0, 0)]

    town = await Town(change, profile=profile).begin()
    await town.until(lambda: town.world.me.job_id == 4257 and town.world.me.map == FIELD, steps=20_000)
    assert town.state is RunState.RUNNING, town.why
    assert been == [3, 11, 4001, 4004, 4012, 4062, 4257]


@pytest.mark.parametrize("last", [True, False])
def test_who_is_full_and_has_no_job_to_come_is_told_so(last: bool) -> None:
    """Seen live: a sage of 99/50 whose plan names no job hunted on all night, promised the next level all the time."""
    s = seen(demo_profile(town_service=OFF), 16, 99, 50)
    top = (99_999_999, 999_999_999) if last else (99_999_999, 5_000)
    own = replace(s.me, base_exp_next=top[0], job_exp_next=top[1])
    s = replace(s, context=replace(s.context, frame=replace(s.frame, self=own)))
    assert next_job.following(s) is None
    told = [skip for skip in s.skipped if "滿級" in skip.reason]
    assert bool(told) is last and all(skip.loud and "job_change: 智者」（會先去轉生）" in skip.reason for skip in told)
