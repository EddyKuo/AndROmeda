#!/usr/bin/env python3
"""Builds ro_agent/presets/builds.json: for each job the ways to spend its stat and skill points. ro-agent's setting
``build: 自動`` follows it (docs/2-dev/26-agent/265).

  python tools/datagen/build_agent_builds.py --rathena upstream/rathena --tables dist/data/tables
  python tools/datagen/build_agent_builds.py --rathena upstream/rathena --tables dist/data/tables --check

Source: ro_agent/builds/*.yaml, written by hand from players' guides; each entry names its pages. They are checked
here against the rules ro_server runs with (rAthena, read as data at build time: names, numbers, levels, prerequisites):

* mmo.hpp e_job: the numbers of the jobs. Reborn and baby forms of a job take its entry unless they have their own.
* db/re/skill_db.yml, skill_tree.yml: skill numbers, highest levels, what has to be learnt before.
* db/re/statpoint.yml and job_exp.yml: how many points there are at the highest level of a job.
* skill_list.tsv, job_titles.cpp: the Chinese names.

A build that breaks a rule is an error, and nothing is written. The tables of docs/5-research/504 come from here too.
"""

from __future__ import annotations

import argparse
import json
import re
import sys
from pathlib import Path
from typing import Any

import yaml

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "ro_agent" / "builds"
OUT = ROOT / "ro_agent" / "presets" / "builds.json"
# The rules the careers in tests/unit are played by.
TEST_RULES = ROOT / "ro_agent" / "tests" / "unit" / "config" / "build_rules.json"
DOC = ROOT / "docs" / "5-research" / "504-builds-by-job.md"
DOC_FROM, DOC_TO = "<!-- 以下由 build_agent_builds.py 產生 -->\n", "<!-- 產生的部分到此為止 -->\n"
LINES = {
    "swordman_merchant": "劍士、商人",
    "mage_acolyte": "魔法師、服事",
    "archer_thief": "弓箭手、盜賊",
    "expanded": "擴充職業",
}
HEADINGS = ("職業", "流派", "素質的終點", "特性點的順序", "主力技能", "依據")
TITLES = ROOT / "ro_client" / "src" / "locale" / "job_titles.cpp"
BASIC = ("str", "agi", "vit", "int", "dex", "luk")
TRAITS = ("pow", "sta", "wis", "spl", "con", "crt")
# Reborn: 52 more points to begin with (pc.cpp pc_resetstate).
REBORN_POINTS = 52
# The tables spell it in one word; the babies of these are named the other way round.
ODD_NAMES = {
    "baby": "baby_novice",
    "super_novice": "supernovice",
    "super_baby": "baby_supernovice",
    "super_baby_e": "baby_super_novice_e",
}
# Given with the change to a fourth job (conf/battle/player.conf trait_points_job_change).
CHANGE_TRAITS = 7
# Dragon Knight to Trouvere: only who was reborn gets there. The fourth jobs after them come from the extended ones.
FOURTH_REBORN = (4252, 4264)
GUESSED = "（沒找到現成攻略，配點是推估的）"
# The same job on a mount, in its wedding or summer dress and so on is another number with the same tree.
DOUBLES = re.compile(r"^(.*[a-z_])2$")


def jobs_of(rathena: Path) -> dict[str, int]:
    text = (rathena / "src/common/mmo.hpp").read_text(encoding="utf-8")
    body = re.sub(r"//.*", "", text[text.index("enum e_job") :].split("};")[0])
    found, number = {}, -1
    for name, value in re.findall(r"\bJOB_(\w+)\s*(?:=\s*(\d+))?\s*,", body):
        number = int(value) if value else number + 1
        found[ODD_NAMES.get(name.lower(), name.lower())] = number
    return found


def records(path: Path) -> list[dict[str, Any]]:
    return yaml.load(path.read_text(encoding="utf-8"), Loader=getattr(yaml, "CSafeLoader", yaml.SafeLoader))["Body"]


class Rules:
    def __init__(self, rathena: Path, tables: Path) -> None:
        self.jobs = jobs_of(rathena)
        self.tree = {row["Job"].lower(): row for row in records(rathena / "db/re/skill_tree.yml")}
        skills = records(rathena / "db/re/skill_db.yml")
        self.skill_ids = {row["Name"]: row["Id"] for row in skills}
        # Taught by an NPC: no point can be spent on them (skill.cpp INF2_ISQUEST), others may still need them.
        self.taught = {row["Name"] for row in skills if (row.get("Flags") or {}).get("IsQuest")}
        rows = [line.split("\t") for line in (tables / "skill_list.tsv").read_text(encoding="utf-8").splitlines()]
        self.skill_names = {int(c[2]): c[4].strip() for c in rows if len(c) > 4 and c[2].isdigit()}
        titles = re.findall(r'\{(\d+), "([^"]+)"\}', TITLES.read_text(encoding="utf-8"))
        self.titles = {int(number): name for number, name in titles}
        self.points = {row["Level"]: row for row in records(rathena / "db/re/statpoint.yml")}
        self.levels: dict[str, dict[str, int]] = {}
        for row in records(rathena / "db/re/job_exp.yml"):
            for job, on in row["Jobs"].items():
                if on:
                    levels = {key: row[key] for key in ("MaxBaseLevel", "MaxJobLevel") if key in row}
                    self.levels.setdefault(ODD_NAMES.get(job.lower(), job.lower()), {}).update(levels)

    def chain(self, job: str) -> list[str]:
        """The job and the ones it goes on from, lowest first."""
        found: list[str] = []
        for before, on in (self.tree[job].get("Inherit") or {}).items():
            if on:
                found += [name for name in self.chain(before.lower()) if name not in found]
        return [*found, job]

    def skills(self, job: str) -> dict[str, tuple[dict[str, Any], str]]:
        found = {}
        for name in self.chain(job):
            for skill in self.tree[name].get("Tree") or []:
                if name == job or not skill.get("Exclude"):
                    found[skill["Name"]] = (skill, name)
        return found


def price(value: int) -> int:
    """Points to raise a stat by one (pc.hpp PC_STATUS_POINT_COST, Renewal)."""
    return (value - 1) // 10 + 2 if value < 100 else 4 * ((value - 100) // 5) + 16


def steps_of(rows: list[str]) -> list[tuple[str, int]]:
    return [(name, int(value)) for name, value in (row.rsplit(" ", 1) for row in rows)]


def check_stats(rules: Rules, job: str, build: dict[str, Any]) -> list[str]:
    wrong, spent, traits = [], 0, 0
    fourth = bool(build.get("traits"))
    level = rules.levels.get(job, {}).get("MaxBaseLevel", 200)
    cap = 130 if level > 99 else 99
    have = dict.fromkeys((*BASIC, *TRAITS), 0) | dict.fromkeys(BASIC, 1)
    for name, value in steps_of([*build["order"], *build.get("traits", [])]):
        most = 110 if name in TRAITS else cap
        if name not in have or not have[name] < value <= most:
            wrong.append(f"{name} {value}: not above {have.get(name)} or over {most}")
            continue
        for now in range(have[name], value):
            spent += price(now) if name in BASIC else 0
            traits += name in TRAITS
        have[name] = value
    if spent > (points := points_of(rules, job)):
        wrong.append(f"{spent} stat points, there are {points}")
    if fourth and traits > (most := rules.points[max(rules.points)].get("TraitPoints", 0) + CHANGE_TRAITS):
        wrong.append(f"{traits} trait points, there are {most}")
    return wrong


def points_of(rules: Rules, job: str) -> int:
    """Stat points at the highest level of the job. The third jobs are written for both ways, so without the 52 of the
    reborn; their own (``_t``) and the fourth jobs have them."""
    level = rules.levels.get(job, {}).get("MaxBaseLevel", 200)
    number = rules.jobs[job]
    extra = 4001 <= number <= 4022 or job.endswith("_t") or FOURTH_REBORN[0] <= number <= FOURTH_REBORN[1]
    return int(rules.points[min(level, 200)]["Points"]) + (REBORN_POINTS if extra else 0)


def topped_up(rules: Rules, job: str, build: dict[str, Any]) -> list[tuple[str, int]]:
    """The order of the stats, and what is left at the end spent too: the stats of the build first, then the others."""
    order = steps_of(build["order"])
    have = dict.fromkeys(BASIC, 1) | dict(order)
    left = points_of(rules, job) - sum(price(now) for name in BASIC for now in range(1, have[name]))
    cap = 130 if rules.levels.get(job, {}).get("MaxBaseLevel", 200) > 99 else 99
    named = [name.lower() for name in build["name"].split("+")]
    for name in (*named, *(name for name in ("vit", "dex", "agi", "luk", "int", "str") if name not in named)):
        before = have[name]
        while have[name] < cap and price(have[name]) <= left:
            left -= price(have[name])
            have[name] += 1
        if have[name] > before:
            order = [*order, (name, have[name])]
    return order


def check_skills(rules: Rules, job: str, build: dict[str, Any]) -> list[str]:
    wrong: list[str] = []
    known, learnt, used = rules.skills(job), dict[str, int](), dict[str, int]()
    for name, level in steps_of(build["skills"]):
        if name not in known or name not in rules.skill_ids:
            wrong.append(f"{name}: not a skill of {job}")
            continue
        skill, owner = known[name]
        if not learnt.get(name, 0) < level <= skill["MaxLevel"]:
            wrong.append(f"{name} {level}: not above {learnt.get(name, 0)} or over {skill['MaxLevel']}")
        for need in skill.get("Requires") or []:
            if learnt.get(need["Name"], 0) < need["Level"]:
                wrong.append(f"{name} {level}: {need['Name']} {need['Level']} has to come first")
        if name not in rules.taught:
            used[owner] = used.get(owner, 0) + max(0, level - learnt.get(name, 0))
        learnt[name] = max(level, learnt.get(name, 0))
    # What the job and those before it give together: points of a stage may go into skills of an earlier one.
    chain = rules.chain(job)
    total = sum(
        rules.levels.get(name, {}).get("MaxJobLevel", 50) - 1 for name in chain if not _reborn_twin(chain, name)
    )
    if sum(used.values()) > total:
        wrong.append(f"{sum(used.values())} skill points, there are {total}: {used}")
    wrong += [
        f"main_skills: {name} is not learnt"
        for name in build.get("main_skills", [])
        if name not in {*learnt, *rules.taught}
    ]
    return wrong


def _reborn_twin(chain: list[str], name: str) -> bool:
    """A sniper was reborn: the hunter's points are gone, only its skills are still there to be learnt."""
    twins = {"knight": "lord_knight", "crusader": "paladin", "wizard": "high_wizard", "sage": "professor"}
    twins |= {"blacksmith": "whitesmith", "alchemist": "creator", "hunter": "sniper", "bard": "clown"}
    twins |= {"dancer": "gypsy", "priest": "high_priest", "monk": "champion", "assassin": "assassin_cross"}
    twins |= {"rogue": "stalker"}
    return twins.get(name) in chain


def build(rathena: Path, tables: Path) -> tuple[str, list[str]]:
    rules, wrong = Rules(rathena, tables), []
    found: dict[str, list[dict[str, Any]]] = {}
    for file in sorted(SOURCE.glob("*.yaml")):
        for entry in yaml.safe_load(file.read_text(encoding="utf-8"))["builds"]:
            for job in entry["jobs"]:
                who = f"{file.name} {job}/{entry['key']}"
                if job not in rules.jobs or job not in rules.tree:
                    wrong.append(f"{who}: no such job")
                    continue
                wrong += [f"{who}: {text}" for text in check_stats(rules, job, entry) + check_skills(rules, job, entry)]
                if not entry.get("sources"):
                    wrong.append(f"{who}: no source")
                found.setdefault(job, []).append(entry)
    for job, entries in found.items():
        if sum(bool(entry.get("default")) for entry in entries) != 1:
            wrong.append(f"{job}: needs one default")
        for field in ("key", "style"):
            if len({entry[field] for entry in entries}) != len(entries):
                wrong.append(f"{job}: two builds with the same {field}")
    if wrong:
        return "", wrong
    rows = []
    for job, entries in sorted(found.items(), key=lambda kv: rules.jobs[kv[0]]):
        ids = [rules.jobs[job]]
        for name, number in rules.jobs.items():
            double = DOUBLES.match(name)
            base = re.sub(r"^baby_", "", double[1] if double else name)
            base = base if base in found else base.removesuffix("_high")
            if name not in found and base == job:
                ids.append(number)
        styles = []
        for entry in sorted(entries, key=lambda e: not e.get("default")):
            # A novice does not stay one: the points are for the job to come.
            order = steps_of(entry["order"]) if job == "novice" else topped_up(rules, job, entry)
            stats = [list(step) for step in [*order, *steps_of(entry.get("traits", []))]]
            skills = [
                [number := rules.skill_ids[name], level, rules.skill_names.get(number, name)]
                for name, level in steps_of(entry["skills"])
                if name not in rules.taught
            ]
            use = entry["for"] + ("" if entry["values"] == "sourced" else GUESSED)
            styles.append([entry["key"], entry["style"], entry["name"], use, stats, skills])
        title = rules.titles.get(rules.jobs[job], rules.tree[job]["Job"].replace("_", " "))
        if job.endswith("_t"):
            title += "（進階職業轉的）"
        rows.append({"ids": sorted(set(ids)), "name": title, "styles": styles})
    lines = ",\n".join(json.dumps(row, ensure_ascii=False, separators=(",", ":")) for row in rows)
    return '{"jobs":[\n' + lines + "\n]}\n", []


def rules_for_the_test(rules: Rules) -> str:
    """What tests/unit needs to play the builds level by level: the upstream is not in every worktree. Of each skill
    the most levels, the base and job level it asks for, whether it stays with this job, and the skills before it."""
    ids = rules.skill_ids
    jobs = {}
    for job, number in rules.jobs.items():
        if job not in rules.tree:
            continue
        rows = {
            ids[skill["Name"]]: [
                skill["MaxLevel"],
                skill.get("BaseLevel", 0),
                skill.get("JobLevel", 0),
                int(bool(skill.get("Exclude"))),
                {ids[need["Name"]]: need["Level"] for need in skill.get("Requires") or [] if need["Level"]},
            ]
            for skill in rules.tree[job].get("Tree") or []
            if skill["Name"] in ids and skill["Name"] not in rules.taught
        }
        jobs[job] = {"id": number, "chain": rules.chain(job), "skills": rows}
    points = {n: [row.get("Points", 0), row.get("TraitPoints", 0)] for n, row in sorted(rules.points.items())}
    quest = sorted(ids[name] for name in rules.taught)
    data = {"points": points, "quest": quest, "jobs": jobs}
    return json.dumps(data, ensure_ascii=False, separators=(",", ":")).replace('},"', '},\n"') + "\n"


def doc(rules: Rules) -> str:
    """The document with its tables written anew: a row for each build, with the pages it was taken from."""
    out = []
    for file, line in LINES.items():
        out += [f"### {line}\n", f"| {' | '.join(HEADINGS)} |", "| --- " * len(HEADINGS) + "|"]
        for entry in yaml.safe_load((SOURCE / f"{file}.yaml").read_text(encoding="utf-8"))["builds"]:
            job = entry["jobs"][0]
            ends = dict(steps_of(entry["order"]) if job == "novice" else topped_up(rules, job, entry))
            stats = "、".join(f"{stat.upper()} {ends[stat]}" for stat in sorted(ends, key=lambda stat: -ends[stat]))
            traits = " → ".join(step.upper() for step in entry.get("traits", [])) or "—"
            skills = "、".join(rules.skill_names.get(rules.skill_ids[name], name) for name in entry["main_skills"])
            title = rules.titles.get(rules.jobs[job], job) + ("（進階轉的）" if job.endswith("_t") else "")
            pages = " ".join(f"[{n}]({url})" for n, url in enumerate(entry["sources"], 1))
            kind = "" if entry["values"] == "sourced" else "推論 "
            style = entry["style"] + ("（預設）" if entry.get("default") else "")
            out.append(f"| {title} | {style} | {stats} | {traits} | {skills} | {kind}{pages} |")
        out.append("")
    head, rest = DOC.read_text(encoding="utf-8").split(DOC_FROM)
    return head + DOC_FROM + "\n" + "\n".join(out) + "\n" + DOC_TO + rest.split(DOC_TO)[1]


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--tables", type=Path, required=True, help="the folder with skill_list.tsv")
    parser.add_argument("--check", action="store_true", help="write nothing; fail when builds.json is not up to date")
    args = parser.parse_args()
    text, wrong = build(args.rathena, args.tables)
    for line in wrong:
        print("wrong:", line, file=sys.stderr)
    if wrong:
        return 1
    rules = Rules(args.rathena, args.tables)
    files = {OUT: text, TEST_RULES: rules_for_the_test(rules), DOC: doc(rules)}
    if args.check:
        stale = [file for file, now in files.items() if not file.is_file() or file.read_text(encoding="utf-8") != now]
        print(f"stale: {', '.join(map(str, stale))}" if stale else "up to date")
        return 1 if stale else 0
    for file, now in files.items():
        file.write_text(now, encoding="utf-8", newline="\n")
    print(f"{len(json.loads(text)['jobs'])} jobs, {len(text.encode()) // 1024} KiB")
    return 0


if __name__ == "__main__":
    sys.exit(main())
