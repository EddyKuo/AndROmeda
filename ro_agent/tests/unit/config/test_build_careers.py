"""Every style played on paper from novice to the last job, by the rules of the server: a point that cannot be spent
keeps the character from changing job, and one that is wrong stays wrong.

build_rules.json is written by tools/datagen/build_agent_builds.py out of rathena's tables."""

from __future__ import annotations

import json
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any

import pytest

from ro_agent.behavior.growth import BASIC, stat_price
from ro_agent.config import builds

PRESETS = Path(__file__).parents[3] / "presets"
JOBS = builds.read(PRESETS)
RULES: dict[str, Any] = json.loads((Path(__file__).parent / "build_rules.json").read_text(encoding="utf-8"))
QUEST = frozenset(RULES["quest"])

# Everybody reaches Job 50 before the second job. (job, last job level, base level then)
Stage = tuple[str, int, int]
REBIRTH: Stage = ("", 0, 0)
FAMILIES = {
    ("swordman", "knight", "lord_knight"): ("rune_knight", "dragon_knight"),
    ("swordman", "crusader", "paladin"): ("royal_guard", "imperial_guard"),
    ("mage", "wizard", "high_wizard"): ("warlock", "arch_mage"),
    ("mage", "sage", "professor"): ("sorcerer", "elemental_master"),
    ("merchant", "blacksmith", "whitesmith"): ("mechanic", "meister"),
    ("merchant", "alchemist", "creator"): ("genetic", "biolo"),
    ("archer", "hunter", "sniper"): ("ranger", "windhawk"),
    ("archer", "bard", "clown"): ("minstrel", "troubadour"),
    ("archer", "dancer", "gypsy"): ("wanderer", "trouvere"),
    ("acolyte", "priest", "high_priest"): ("arch_bishop", "cardinal"),
    ("acolyte", "monk", "champion"): ("sura", "inquisitor"),
    ("thief", "assassin", "assassin_cross"): ("guillotine_cross", "shadow_cross"),
    ("thief", "rogue", "stalker"): ("shadow_chaser", "abyss_chaser"),
}
CAREERS: list[tuple[Stage, ...]] = [
    (("novice", 10, 45), ("supernovice", 99, 99), ("super_novice_e", 70, 200), ("hyper_novice", 60, 275)),
    (
        ("novice", 10, 20),
        ("taekwon", 50, 60),
        ("star_gladiator", 50, 99),
        ("star_emperor", 70, 200),
        ("sky_emperor", 60, 275),
    ),
    (
        ("novice", 10, 20),
        ("taekwon", 50, 60),
        ("soul_linker", 50, 99),
        ("soul_reaper", 70, 200),
        ("soul_ascetic", 60, 275),
    ),
    (("novice", 10, 20), ("ninja", 70, 99), ("kagerou", 70, 200), ("shinkiro", 60, 275)),
    (("novice", 10, 20), ("ninja", 70, 99), ("oboro", 70, 200), ("shiranui", 60, 275)),
    (("novice", 10, 30), ("gunslinger", 70, 99), ("rebellion", 70, 200), ("night_watch", 60, 275)),
    (("summoner", 60, 200), ("spirit_handler", 60, 275)),
]
for (first, second, top), (third, fourth) in FAMILIES.items():
    begin: tuple[Stage, ...] = (("novice", 10, 12), (first, 50, 60), (second, 50, 99))
    again: tuple[Stage, ...] = (("novice_high", 10, 12), (f"{first}_high", 50, 60), (top, 70, 99))
    CAREERS.append((*begin, REBIRTH, *again, (f"{third}_t", 70, 200), (fourth, 60, 275)))
    CAREERS.append((*begin, (third, 70, 200)))


def job_id(job: str) -> int:
    return int(RULES["jobs"][job]["id"])


def book(job: str) -> dict[int, tuple[list[Any], str]]:
    """The skills one with this job may spend points on, and the job each comes from."""
    return {
        int(skill): (rule, owner)
        for owner in RULES["jobs"][job]["chain"]
        for skill, rule in RULES["jobs"][owner]["skills"].items()
        if owner == job or not rule[3]
    }


@dataclass
class Player:
    quests_done: bool = True
    skills: dict[int, int] = field(default_factory=dict)
    stats: dict[str, int] = field(default_factory=lambda: dict.fromkeys(BASIC, 1))
    skill_points: int = 0
    spent: int = 0
    # Points spent before the job at hand: its own skills open only when those of the jobs before are used up.
    gate: int = 0
    status_points: int = 48
    trait_points: int = 0
    base: int = 1
    learned_at: dict[int, int] = field(default_factory=dict)

    def rise(self, base: int) -> None:
        for level in range(self.base + 1, base + 1):
            (stat, trait), (stat_before, trait_before) = RULES["points"][str(level)], RULES["points"][str(level - 1)]
            self.status_points += max(0, stat - stat_before)
            self.trait_points += max(0, trait - trait_before)
        self.base = max(self.base, base)

    def learn(self, build: builds.Build, job: str, job_level: int) -> None:
        known = book(job)
        while self.skill_points and (skill := self._next(build, known, job, job_level)) is not None:
            self.skills[skill] = self.skills.get(skill, 0) + 1
            self.learned_at.setdefault(skill, job_level)
            self.skill_points -= 1
            self.spent += 1

    def _next(self, build: builds.Build, known: dict[int, Any], job: str, job_level: int) -> int | None:
        for skill, until, _ in build.skills:
            if self.skills.get(skill, 0) >= until or skill not in known:
                continue
            (most, base, level, _, needs), owner = known[skill]
            assert until <= most and skill not in QUEST
            ready = all(
                self.skills.get(int(n), 0) >= need or (self.quests_done and int(n) in QUEST)
                for n, need in needs.items()
            )
            if ready and self.base >= base and job_level >= level and (owner != job or self.spent >= self.gate):
                return skill
        return None

    def train(self, build: builds.Build) -> None:
        for trait in (False, True):
            for stat, until in build.stats:
                if (stat not in BASIC) is trait and not self._raise(stat, until, trait):
                    break

    def _raise(self, stat: str, until: int, trait: bool) -> bool:
        while (now := self.stats.get(stat, 0)) < until:
            price = 1 if trait else stat_price(now)
            if (self.trait_points if trait else self.status_points) < price:
                return False
            if trait:
                self.trait_points -= price
            else:
                self.status_points -= price
            self.stats[stat] = now + 1
        return True


def play(career: tuple[Stage, ...], style: str, quests_done: bool = True) -> list[tuple[str, int, Player]]:
    """The points left when each job is over."""
    picked, _ = builds.pick(JOBS, style, (job_id(career[-1][0]),))
    player, over = Player(quests_done), []
    for index, stage in enumerate(career):
        job, last, base = stage
        if stage is REBIRTH:
            player = Player(quests_done, status_points=100)
            continue
        # A novice spends for the job to come.
        build = picked[job_id(career[index + 1][0] if job == "novice" else job)]
        begun, player.gate, player.learned_at = player.base, player.spent, {}
        if player.base == 200:
            player.trait_points += 7
        for level in range(1, last + 1):
            player.rise(begun + round((base - begun) * (level - 1) / (last - 1)))
            player.skill_points += level > 1
            player.learn(build, job, level)
            player.train(build)
        over.append((job, player.skill_points, player))
    return over


def style_names(career: tuple[Stage, ...]) -> list[str]:
    last = job_id(career[-1][0])
    return [style.name for style in next(job for job in JOBS if last in job.ids).styles]


CASES = [pytest.param(c, s, id=f"{c[-1][0]}-{s}") for c in CAREERS for s in ["自動", *style_names(c)]]


@pytest.mark.parametrize(("career", "style"), CASES)
def test_no_point_is_left_when_a_job_is_over(career: tuple[Stage, ...], style: str) -> None:
    done = play(career, style)
    assert {job: left for job, left, _ in done if left} == {}
    player = done[-1][2]
    assert player.trait_points == 0 and all(value <= 110 for s, value in player.stats.items() if s not in BASIC)
    # The next point of the cheapest one costs more than what is left, or nearly.
    assert player.status_points < 40
    assert all(value <= (130 if player.base > 99 else 99) for s, value in player.stats.items() if s in BASIC)


@pytest.mark.parametrize("career", CAREERS, ids=lambda c: c[-1][0])
def test_the_first_skill_of_a_job_comes_soon(career: tuple[Stage, ...]) -> None:
    """Nobody waits half a job for the first thing it is good for."""
    for style in style_names(career):
        for job, _, player in play(career, style):
            own = {int(skill) for skill in RULES["jobs"][job]["skills"]}
            first = min((level for skill, level in player.learned_at.items() if skill in own), default=1)
            assert first <= 15, (style, job, first)
