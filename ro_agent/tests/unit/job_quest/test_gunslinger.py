"""The gunslinger and the super novice: quests that a novice begins, at a base level that is written in the file."""

from __future__ import annotations

from dataclasses import replace
from pathlib import Path
from types import SimpleNamespace
from typing import Any

import pytest
from course_world import PLAN, CourseWorld, Run
from quest_world import PRESETS

from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.memory import Memory
from ro_agent.config import builds, job_quests, routes
from ro_agent.engine.types import Quest, SelfState
from ro_agent.sources.mock_town import FIELD, JELLOPY, new_item

ZARGON, MILK = 912, 519
GUNSLINGER, SUPER_NOVICE = 24, 23
QUESTS = job_quests.read(PRESETS)


async def test_what_no_monster_has_is_bought(tmp_path: Path) -> None:
    def without(world: CourseWorld) -> None:
        for item in (ZARGON, MILK):
            world._take(item, world.has(item))

    run = Run(tmp_path, "gunslinger", 0, without)
    zeny = run.world.me.zeny or 0
    await run.until(run.changed)
    assert run.world.said == ["我想成為神槍手。", "好啊！"]
    # And the wings, potions and fees of the way.
    assert 3 * 360 + 25 <= zeny - (run.world.me.zeny or 0) <= 2 * QUESTS["槍手"].zeny


@pytest.mark.parametrize("file", ["gunslinger", "super_novice"])
async def test_a_novice_trains_on_until_the_level_for_it(tmp_path: Path, file: str) -> None:
    def too_low(world: CourseWorld) -> None:
        world.me = replace(world.me, base_level=world.quest.base_level - 1)

    run = Run(tmp_path, file, 0, too_low)
    world = run.world
    # Seen before the first blow already: nobody goes to the guild.
    await run.until(lambda: world.now_ms > 60_000 and world._attacking is not None)
    assert not world.said and not world.quests and world.me.job_id == 0
    world.me = replace(world.me, base_level=world.quest.base_level)
    await run.until(lambda: bool(world.quests))


@pytest.mark.parametrize(("base", "zeny", "due"), [(30, 0, True), (30, -1, False), (29, 0, False)])
def test_it_begins_with_the_level_and_the_money(tmp_path: Path, base: int, zeny: int, due: bool) -> None:
    """What the settings keep in the purse comes on top of what the quest costs."""
    reserve = 500
    town = f"town_service: {{{{ min_zeny_reserve: {reserve} }}}}\n"
    profile = Run(tmp_path, "gunslinger", plan=PLAN + town).source.profile
    told: list[str] = []
    s: Any = SimpleNamespace(
        now=0,
        known={},
        quest=None,
        profile=profile,
        config=profile.settings.config,
        memory=Memory(),
        me=SelfState(map=FIELD, job_id=0, job_level=10, base_level=base, zeny=QUESTS["槍手"].zeny + reserve + zeny),
        frame=SimpleNamespace(quests=(), unread=(), bag=()),
        skip=lambda _, why, __: told.append(why),
        where=lambda *_: None,
    )
    assert (progress.for_a_job(s) is not None) is due and bool(told) is not due


async def test_the_basic_skill_comes_first(tmp_path: Path) -> None:
    def unlearnt(world: CourseWorld) -> None:
        world.skills = [replace(world.skills[0], level=8)]

    run = Run(tmp_path, "gunslinger", 0, unlearnt)
    await run.until(lambda: "基本技能要 Lv9，現在是 Lv8" in run.reasons[-1])
    assert run.world.me.map == FIELD and not run.world.quests


async def test_the_joke_at_the_end_is_answered(tmp_path: Path) -> None:
    run = Run(tmp_path, "super_novice")
    await run.until(run.changed)
    assert run.world.said == ["接受他的邀請。", "那是什麼？"]


def test_the_way_there_leads_past_the_monsters_that_a_novice_can_beat() -> None:
    """The levels before the quests, and the forest whose drops both of them want."""
    route = next(r for r in routes.read(PRESETS) if r.key == "novice")
    forest = next(step.map for step in route.steps if step.low <= 20 < step.high)
    for name, item in (("槍手", 1019), ("超級初學者", 907)):
        asked = next(m for step in QUESTS[name].steps for m in step.items if m.item == item)
        assert forest in [place.map for place in asked.places]


def test_a_gunslinger_keeps_to_the_pistol() -> None:
    """The gatling gun is for level 106: until then a build of its own would have nothing to shoot with."""
    known = builds.read(PRESETS)
    assert {job.styles[0].name for job in known if {GUNSLINGER, 4215, 4306} & set(job.ids)} == {"手槍"}


def test_a_novice_can_fight_before_the_magic() -> None:
    build = builds.pick(builds.read(PRESETS), builds.AUTO[0])[0][SUPER_NOVICE]
    names = [name for name, _ in build.stats]
    assert names.index("str") < names.index("int")


@pytest.mark.parametrize(
    ("quests", "zeny", "kept"), [((), 5000, 1300), ((8001,), 5000, 1200), ((), 1201, 0), ((), 900, 0)]
)
def test_the_fare_home_from_a_new_save_point_is_not_spent(
    tmp_path: Path, quests: tuple[int, ...], zeny: int, kept: int
) -> None:
    """Seen live: an assassin with 723 Zeny in Morroc walked home by way of Comodo and Alberta. Before the quest begins
    the storage is still to be paid."""
    profile = Run(tmp_path, "assassin").source.profile
    s: Any = SimpleNamespace(
        now=0,
        known={},
        quest=None,
        profile=profile,
        config=profile.settings.config,
        memory=Memory(),
        me=SelfState(map=FIELD, job_id=6, job_level=50, base_level=60, zeny=zeny),
        frame=SimpleNamespace(quests=tuple(Quest(q) for q in quests), unread=(), bag=()),
        skip=lambda *_: None,
        where=lambda *_: None,
    )
    assert progress.set_aside(s) == kept
    assert (progress.for_a_job(s) is None) is (kept == 0)


@pytest.mark.parametrize(
    ("name", "quests", "metal", "zeny", "kept"),
    [
        ("槍手", (), 0, 9_276, 4_500),
        ("槍手", (), 0, 4_000, 0),
        ("月影忍者", (), 0, 60_548, 31_000),
        ("月影忍者", (), 0, 29_000, 0),
        # On the way to the metal, with it, and too poor for it.
        ("月影忍者", (5132,), 0, 30_000, 25_000),
        ("月影忍者", (5134,), 0, 30_000, 25_000),
        ("月影忍者", (5134,), 25, 30_000, 0),
        ("月影忍者", (5135,), 0, 30_000, 0),
        ("月影忍者", (5134,), 0, 20_000, 0),
        # While the ten Cyfar are hunted for: the metal and the way up the tower come after them.
        ("忍者", (6015,), 0, 5_000, 410),
        ("忍者", (6018,), 0, 5_000, 0),
        # A thousand Lunatics come before the 100,000 for Mister Nudor.
        ("擴充型超級初學者", (5095,), 0, 104_000, 100_000),
        ("擴充型超級初學者", (5100,), 0, 104_000, 0),
    ],
)
def test_what_a_quest_will_want_is_not_spent_on_the_way(
    monkeypatch: pytest.MonkeyPatch, name: str, quests: tuple[int, ...], metal: int, zeny: int, kept: int
) -> None:
    """Seen live: 60,548 Zeny, and 23,270 of them for knives to throw: the ninja had to save for the metal again. A
    gunslinger with 9,276 went round four shops and lacked 109 of 2,000 then."""
    quest = QUESTS[name]
    s: Any = SimpleNamespace(
        memory=Memory(),
        config=SimpleNamespace(town_service=SimpleNamespace(min_zeny_reserve=0)),
        me=SelfState(map=FIELD, zeny=zeny),
        here=FIELD,
        frame=SimpleNamespace(
            quests=tuple(Quest(q) for q in quests),
            unread=(),
            bag=(replace(new_item(1, JELLOPY, metal), item_id=1011),) if metal else (),
        ),
        profile=SimpleNamespace(names=None),
    )
    monkeypatch.setattr(progress, "ripe", lambda s: quest)
    assert progress.set_aside(s) == kept
