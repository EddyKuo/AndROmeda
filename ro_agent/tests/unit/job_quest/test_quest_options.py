"""exp_quests and job_quests: the numbers say by themselves what used to hold, and other ones do something."""

from __future__ import annotations

from dataclasses import replace
from pathlib import Path
from typing import Any

import pytest
from quest_world import PRESETS
from test_exp_quests import FIRST, TaskWorld, _seen

from ro_agent.behavior.job_quest import offers
from ro_agent.behavior.situation import Situation
from ro_agent.config import job_quests
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.models import ConfigFile, ExpQuests
from ro_agent.config.profile import ConfigError, LoadedProfile
from ro_agent.rules.names import id_of

MINUTE = 60_000
OURS = ("lhz_fild01", (1493,), 72, 3_000)


def with_rule(s: Situation, **rule: Any) -> Situation:
    settings = s.profile.settings
    config = settings.config.model_copy(update={"exp_quests": ExpQuests(**rule)})
    profile = replace(s.profile, settings=settings.model_copy(update={"config": config}))
    return replace(s, context=replace(s.context, profile=profile))


def test_the_numbers_of_the_program() -> None:
    assert ExpQuests() == ExpQuests(
        enabled=False,
        from_zeny=30000,
        better_by_pct=10,
        max_min=90,
        levels_above=15,
        max_hit_pct=10,
        potion_zeny_pct=50,
        try_again_hours=6,
        outgrown_levels=10,
    )


def test_one_word_is_enough() -> None:
    for word in (True, False):
        assert ConfigFile.model_validate({"exp_quests": word}).exp_quests == ExpQuests(enabled=word)


async def test_which_quest_is_taken(tmp_path: Path) -> None:
    s, o, reward = await _seen(tmp_path, *OURS)
    assert offers._deadly(s, o, reward) and not offers._deadly(with_rule(s, max_hit_pct=60), o, reward)
    skilled = replace(s.context.frame.self, job_level=50)
    s = replace(s, context=replace(s.context, frame=replace(s.context.frame, self=skilled)))
    assert offers._most_above(s) == 15 and offers._most_above(with_rule(s, levels_above=3)) == 3
    assert offers._later(s) - s.now == 360 * MINUTE
    assert offers._later(with_rule(s, try_again_hours=0.5)) - s.now == 30 * MINUTE


async def test_how_much_more_it_has_to_give(tmp_path: Path) -> None:
    s, o, _ = await _seen(tmp_path, FIRST.reward.map if FIRST.reward else "", (1002,), 72, 9_000)
    o.own.ms, o.own.exp = 10 * MINUTE, 1.0
    many = offers._worth(with_rule(s, better_by_pct=0), o, FIRST)
    assert many > 1.1
    # Our own ground now gives so much that the quest is a twentieth better.
    o.own.exp *= many / 1.05
    first = offers._worth(with_rule(s, better_by_pct=0), o, FIRST)
    assert first > 0
    pays = [offers._worth(with_rule(s, better_by_pct=pct), o, FIRST) > 0 for pct in (0, int(first * 100 - 100) + 1)]
    assert pays == [True, False]


@pytest.mark.parametrize(
    ("drunk", "minutes", "rule", "goes_on"),
    [
        (10_000, 5, {}, False),
        (10_000, 5, {"potion_zeny_pct": 90}, True),
        (0, 20, {}, False),
        (0, 20, {"max_min": 150}, True),
    ],
)
async def test_when_one_is_given_up(
    tmp_path: Path, drunk: int, minutes: int, rule: dict[str, Any], goes_on: bool
) -> None:
    s, o, _ = await _seen(tmp_path, *OURS)
    # One of six, and five more: that takes five times as long.
    own = replace(s.context.frame.self, zeny=80_000, base_level=72)
    s = replace(s, context=replace(s.context, frame=replace(s.context.frame, self=own, quests=(TaskWorld.hunt(1),))))
    o.taken, o.potions, o.task.ms, o.task.drunk = True, 0, minutes * MINUTE, drunk
    assert offers._goes_on(with_rule(s, **rule), o, FIRST) is goes_on


async def test_when_one_is_outgrown(tmp_path: Path) -> None:
    assert FIRST.reward is not None
    s, _, _ = await _seen(tmp_path, FIRST.reward.map, (1002,), FIRST.reward.levels[1] + 11, 9_000)
    assert offers._is_outgrown(s, FIRST) and not offers._is_outgrown(with_rule(s, outgrown_levels=11), FIRST)


# --- the files -----------------------------------------------------------------------------------


def load(folder: Path, text: str, name: str | None) -> LoadedProfile:
    book = folder / "設定.yaml"
    book.write_text(text, encoding="utf-8")
    return FileProfileLoader(PRESETS, None, JsonCatalog.demo(), None, book).load(name)


@pytest.mark.parametrize(("word", "on"), [("true", True), ("false", False)])
def test_the_one_word_of_a_plan_leaves_the_numbers_of_the_player_alone(tmp_path: Path, word: str, on: bool) -> None:
    text = f"exp_quests: {{ max_min: 30 }}\nplans:\n  練功: {{ route: 自動, exp_quests: {word} }}\n"
    found = load(tmp_path, text, "練功")
    assert found.settings.config.exp_quests == ExpQuests(enabled=on, max_min=30)
    assert bool(found.exp_quests.known) is on


def test_the_numbers_of_a_plan_go_over_the_one_word(tmp_path: Path) -> None:
    text = "exp_quests: false\nplans:\n  練功: { route: 自動, exp_quests: { max_min: 30 } }\n"
    assert load(tmp_path, text, "練功").settings.config.exp_quests == ExpQuests(enabled=False, max_min=30)


def test_anything_else_is_told_with_its_line(tmp_path: Path) -> None:
    with pytest.raises(ConfigError) as caught:
        load(tmp_path, "mode: active\nexp_quests: 1\n", None)
    (problem,) = caught.value.problems
    assert problem.source is not None and problem.source.line == 2 and "true 或 false" in str(problem)


def foe_of_a_quest() -> str:
    known = job_quests.read(PRESETS)
    found = ((quest, step, item) for quest in known.values() for step in quest.steps for item in step.items if item.foe)
    return job_quests.gather_name("練功", *next(found), 0)


@pytest.mark.parametrize(
    ("top", "plan", "wings"),
    [
        ("", "", 200),
        ("job_quests: { boss_wings: 50 }\n", "", 50),
        ("job_quests: { boss_wings: 50 }\n", ", job_quests: { boss_wings: 80 }", 80),
    ],
)
def test_the_wings_to_find_the_foe_of_a_quest(tmp_path: Path, top: str, plan: str, wings: int) -> None:
    found = load(tmp_path, f"{top}plans:\n  練功: {{ route: 自動{plan} }}\n", foe_of_a_quest())
    supplies = {id_of(found.names, "item", ref): row for ref, row in found.settings.items.supplies.items()}
    assert supplies[601].buy_to == wings
