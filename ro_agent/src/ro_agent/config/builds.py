"""How each job spends its points: presets/builds.json, made by tools/datagen/build_agent_builds.py from what players
recommend (ro_agent/builds/*.yaml, with the sources). ``build`` in the settings picks a style by its name."""

from __future__ import annotations

import json
from collections.abc import Collection, Mapping
from dataclasses import dataclass
from functools import lru_cache
from pathlib import Path
from typing import Any

NAME = "builds.json"
AUTO = ("自動", "auto")
SUPPORT = "support"


@dataclass(frozen=True, slots=True)
class Build:
    style: str
    # Stat and the value to reach; the traits of a fourth job after the others.
    stats: tuple[tuple[str, int], ...]
    # Skill id, level to reach and name: the whole way from novice on. What is learnt already is passed over.
    skills: tuple[tuple[int, int, str], ...]

    def to_data(self) -> list[Any]:
        return [self.style, [list(row) for row in self.stats], [list(row) for row in self.skills]]

    @classmethod
    def from_data(cls, data: list[Any]) -> Build:
        style, stats, skills = data
        return cls(style, tuple((s, v) for s, v in stats), tuple((i, level, name) for i, level, name in skills))


@dataclass(frozen=True, slots=True)
class Style:
    key: str
    name: str
    stats_name: str
    use: str
    build: Build


@dataclass(frozen=True, slots=True)
class Job:
    ids: tuple[int, ...]
    name: str
    # The first one is what ``自動`` takes.
    styles: tuple[Style, ...]


@lru_cache(maxsize=4)
def read(presets: Path) -> tuple[Job, ...]:
    file = presets / NAME
    if not file.is_file():
        return ()
    jobs = []
    for row in json.loads(file.read_text(encoding="utf-8"))["jobs"]:
        styles = tuple(
            Style(key, name, stats_name, use, Build.from_data([name, stats, skills]))
            for key, name, stats_name, use, stats, skills in row["styles"]
        )
        jobs.append(Job(tuple(row["ids"]), row["name"], styles))
    return tuple(jobs)


def is_auto(wanted: str) -> bool:
    return wanted.strip().casefold() in AUTO


def pick(jobs: tuple[Job, ...], wanted: str, to: Collection[int] = ()) -> tuple[dict[int, Build], bool]:
    """Job id to its build, and whether any job has the style asked for. ``to``: the numbers of the job the character is
    to end as.

    A job without the style takes the one that style goes on from: what an acolyte spends has to be right for the monk
    to come, and an archer who is to lay traps later begins with 箭雨. Where nothing shows the way, its first one."""
    text = wanted.strip().casefold()
    if not text:
        return {}, True

    last = [job for job in jobs if not set(to).isdisjoint(job.ids)]
    ends = [style for job in last or jobs if (style := _named(job, text)) is not None] or [
        job.styles[0] for job in last
    ]
    found: dict[int, Build] = {}
    for job in jobs:
        style = job.styles[0] if job in last else None
        style = _named(job, text) or style or _begins(job, ends) or job.styles[0]
        found.update(dict.fromkeys(job.ids, style.build))
    return found, is_auto(wanted) or any(_named(job, text) is not None for job in jobs)


def _named(job: Job, text: str) -> Style | None:
    return next((s for s in job.styles if text in (s.key.casefold(), s.name.casefold())), None)


def without_style(jobs: tuple[Job, ...], wanted: str, to: Collection[int]) -> Job | None:
    """The job that the character is to end as, if it does not have the style asked for: ``pick`` takes its first."""
    text = wanted.strip().casefold()
    last = [job for job in jobs if not set(to).isdisjoint(job.ids)]
    if not text or is_auto(wanted) or any(_named(job, text) is not None for job in last):
        return None
    return next(iter(last), None)


def for_party(jobs: tuple[Job, ...], to: Collection[int], helpers: Collection[int]) -> dict[int, Build]:
    """The jobs of ``helpers`` that are to help the others of a party. Empty if the character is to end as a job that
    does not: an acolyte on the way to a monk."""
    last = [job for job in jobs if not set(to).isdisjoint(job.ids)]
    if any(not any(style.key == SUPPORT for style in job.styles) for job in last):
        return {}
    ways = pick(jobs, SUPPORT, to)[0]
    return {number: ways[number] for job in jobs for number in job.ids if number in helpers}


def _begins(job: Job, ends: list[Style]) -> Style | None:
    """The style of the job that one of ``ends`` goes on from: they are written with the same first steps."""

    def shared(style: Style) -> tuple[int, int]:
        return max(
            ((_same(style.build.skills, end.build.skills), _same(style.build.stats, end.build.stats)) for end in ends),
            default=(0, 0),
        )

    best = max(job.styles, key=shared)
    # Every build begins with the basic skill.
    return best if shared(best)[0] > 1 or shared(best)[1] > 1 else None


def _same(one: tuple[object, ...], other: tuple[object, ...]) -> int:
    return next((n for n, (a, b) in enumerate(zip(one, other, strict=False)) if a != b), min(len(one), len(other)))


def style_names(jobs: tuple[Job, ...]) -> list[str]:
    return list(dict.fromkeys(style.name for job in jobs for style in job.styles))


def to_data(builds: Mapping[int, Build]) -> dict[str, list[Any]]:
    return {str(job): build.to_data() for job, build in sorted(builds.items())}


def from_data(data: Mapping[str, list[Any]]) -> dict[int, Build]:
    return {int(job): Build.from_data(row) for job, row in data.items()}
