"""What a job may be called wherever a player or a preset names one."""

from __future__ import annotations

from pathlib import Path

import pytest

from ro_agent.config import builds, job_quests
from ro_agent.rules import job_names, job_tree
from ro_agent.rules.first_jobs import first_job

PRESETS = Path(__file__).parents[3] / "presets"


@pytest.mark.parametrize(
    ("text", "name"),
    [
        ("Dragon Knight", "盧恩龍爵"),
        ("dragon_knight", "盧恩龍爵"),
        ("DragonKnight", "盧恩龍爵"),
        (" 盧恩龍爵 ", "盧恩龍爵"),
        ("Hyper Novice", "終極初學者"),
        ("Super_Novice_E", "擴充型超級初學者"),
        ("神槍手", "槍手"),
        ("Gunslinger", "槍手"),
        ("跆拳少年少女", "跆拳"),
        ("武僧", "武道家"),
        ("打醬油", "打醬油"),
    ],
)
def test_a_job_has_one_name(text: str, name: str) -> None:
    assert job_names.canonical(text) == name
    known = job_tree.find(text)
    assert (known.name if known else name) == name


def test_the_way_from_job_to_job_uses_these_names() -> None:
    for job in job_tree.JOBS:
        if job.name != job_tree.REBIRTH:
            assert job_names.canonical(job.constant) == job.name
            assert job_names.ids(job.name) in (job.ids, job.every)


def test_every_job_is_known_by_its_english_name_too() -> None:
    for job, english in job_names.ENGLISH.items():
        assert job_names.canonical(english) == job_names.canonical(job_names.NAMES[job])
        assert job in job_names.ids(english)
    named = {job_names.canonical(name) for name in job_names.ENGLISH.values()}
    assert named == {job_names.canonical(name) for name in job_names.NAMES.values()}


@pytest.mark.parametrize(
    ("job_id", "sex", "name"),
    [
        (11, None, "神射手"),
        (4012, None, "遊俠"),
        (4062, None, "風鷹狩獵者"),
        # Never born anew: there is no fourth job for it.
        (4056, None, None),
        (4257, None, None),
        (3, "male", "獵人"),
        (4252, None, None),
        (None, None, None),
    ],
)
def test_what_comes_after_a_job(job_id: int | None, sex: str | None, name: str | None) -> None:
    found = job_tree.next_of(job_id, sex)
    assert (found.name if found else None) == name


def test_what_players_write_for_the_night_watch() -> None:
    assert job_names.canonical("夜行者") == job_names.canonical("Night Watch") == "夜行使"


def test_the_numbers_of_a_job() -> None:
    assert job_names.ids("盧恩騎士") == {4054, 4060, 4080, 4081, 4096, 4109}
    assert job_names.ids("Star Emperor") == {4239, 4241, 4243, 4244}
    assert job_names.ids("打醬油") == frozenset()


def test_babies_are_called_what_they_will_be() -> None:
    babies = {4031: "祭司", 4045: "超級初學者", 4097: "咒術士", 4112: "機械工匠", 4191: "擴充型超級初學者"}
    babies |= {4220: "召喚師", 4222: "忍者", 4229: "叛亂者", 4238: "拳聖", 4242: "獵靈士"}
    assert {number: job_names.name(number) for number in babies} == babies


def test_the_presets_use_these_names() -> None:
    for name, quest in job_quests.read(PRESETS).items():
        if name == job_tree.REBIRTH:
            # A step on the way, not what a job is called.
            continue
        assert job_names.canonical(name) == name
        assert quest.ids <= (first.ids if (first := first_job(name)) else job_names.ids(name))
    for job in builds.read(PRESETS):
        assert job.name.partition("（")[0] == job_names.name(job.ids[0])
