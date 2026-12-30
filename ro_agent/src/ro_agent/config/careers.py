"""The scripts of the twenty careers: presets/careers/<fourth job>.yaml, made by tools/datagen/build_agent_careers.py.

Each file is a piece of 設定.yaml as the player would write it, with three plans: "盧恩龍爵" is the way from novice
to the fourth job, "盧恩龍爵-單地圖練功" and "盧恩龍爵-單地圖打寶" are one map for experience or for money
(config.one_map). They are plans like those of presets/profiles, only that three stand in a file.
"""

from __future__ import annotations

import re
from dataclasses import dataclass
from functools import lru_cache
from pathlib import Path

from ro_agent.config.ladder import WORDS
from ro_agent.rules import job_tree

FOLDER = "careers"
# Behind the name of the career. The first one is the whole way.
KINDS = ("", *WORDS)
# What each of them does, for people.
ABOUT = {
    "": "一路練到四轉，中途的每一次轉職都自己去做，等級到了自己換地圖",
    "單地圖練功": "只待在一張地圖練等，等級過了才換下一張，該轉職時會自己去轉",
    "單地圖打寶": "只待在一張地圖賺錢，不轉職、不接任務",
}


@dataclass(frozen=True, slots=True)
class Career:
    # The fourth job.
    name: str
    file: Path

    @property
    def way(self) -> tuple[str, ...]:
        """All the jobs, from the first one that has a guild of its own, or the one that one is made as."""
        way = job_tree.way(self.name)
        job = job_tree.find(self.name)
        assert job is not None
        return way if way[0] != self.name else (job.after[0], *way)

    @property
    def plans(self) -> tuple[str, ...]:
        return tuple(plan_name(self.name, kind) for kind in KINDS)


def plan_name(career: str, kind: str) -> str:
    return f"{career}-{kind}" if kind else career


@lru_cache(maxsize=4)
def read(presets: Path) -> tuple[Career, ...]:
    """In the order of the tree of the jobs, so those that begin alike stand together."""
    files = {path.stem: path for path in (presets / FOLDER).glob("*.yaml")}
    jobs = (job for job in job_tree.JOBS if job.tier == job_tree.FOURTH)
    return tuple(Career(job.name, files[job.name]) for job in jobs if job.name in files)


def find(presets: Path, plan: str) -> Career | None:
    """The career that has the plan of this name."""
    return next((career for career in read(presets) if plan in career.plans), None)


def only_style(text: str, style: str) -> str:
    """The plan without the chapters of ``styles`` for the other ways to fight: who plays has chosen one."""
    rows, found, inside, keep = text.splitlines(), list[str](), False, True
    for row in rows:
        if row and not row.startswith((" ", "#")):
            inside, keep = row.startswith("styles:"), True
        elif inside and (begin := re.match(r"  (\S.*?):$", row)):
            keep = begin[1] == style
        if keep:
            found.append(row)
    return "\n".join(found).rstrip() + "\n"


def body(career: Career, plan: str) -> str:
    """The plan as in a file of its own."""
    rows = career.file.read_text(encoding="utf-8").splitlines()
    at = rows.index(f"  {plan}:") + 1
    found = []
    for row in rows[at:]:
        if row and not row.startswith("    "):
            break
        found.append(row[4:])
    return "\n".join(found).rstrip() + "\n"
