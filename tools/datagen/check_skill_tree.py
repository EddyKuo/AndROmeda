#!/usr/bin/env python3
"""Checks that the skill window's tree pages show, for every job, every
skill rathena lets that job learn (its own and inherited ones).

Pages: build/appearance_db.json `skill_tree` (tools/datagen/build_appearance.py
read_skill_tree), walked the way ro_core AppearanceDb::skill_tree_pages
does (parent by parent, empty pages give no tab).
Skills: rathena db/re/skill_tree.yml (`Tree` of the job and of every job in
its `Inherit`, minus `Exclude: true` entries of inherited jobs), job IDs from
src/common/mmo.hpp `enum e_job`, skill IDs from db/re/skill_db.yml.

A skill learned but on no page still shows: the client adds an "其他" page
for those (ro_client/src/app/client_update.cpp). This lists them per job.

usage: check_skill_tree.py --appearance build/appearance_db.json --rathena rathena --out OUT.tsv
exit 1 when a job has no page at all.
"""

import argparse
import json
import pathlib
import re
import sys


def job_ids(rathena):
    text = (rathena / "src/common/mmo.hpp").read_text(encoding="utf-8")
    body = text[text.index("enum e_job {"):]
    body = body[:body.index("};")]
    ids, at = {}, -1
    for m in re.finditer(r"^\s*(JOB_[A-Z0-9_]+)(?:\s*=\s*(\d+))?\s*,", body, re.M):
        at = int(m.group(2)) if m.group(2) else at + 1
        ids[m.group(1)] = at
    return ids


def skill_ids(rathena):
    ids = {}
    current = None
    for line in (rathena / "db/re/skill_db.yml").read_text(encoding="utf-8").splitlines():
        if m := re.match(r"^  - Id: (\d+)", line):
            current = int(m.group(1))
        elif current is not None and (m := re.match(r"^    Name: (\S+)", line)):
            ids[m.group(1)] = current
            current = None
    return ids


def skill_tree(rathena):
    """Job name -> {"inherit": [names], "tree": [(skill, exclude)]}."""
    jobs, job, part = {}, None, None
    for line in (rathena / "db/re/skill_tree.yml").read_text(encoding="utf-8").splitlines():
        if m := re.match(r"^  - Job: (\S+)", line):
            job = jobs.setdefault(m.group(1), {"inherit": [], "tree": []})
            part = None
        elif job is None:
            continue
        elif re.match(r"^    Inherit:", line):
            part = "inherit"
        elif re.match(r"^    Tree:", line):
            part = "tree"
        elif part == "inherit" and (m := re.match(r"^      (\S+): true", line)):
            job["inherit"].append(m.group(1))
        elif part == "tree" and (m := re.match(r"^      - Name: (\S+)", line)):
            job["tree"].append([m.group(1), False])
        elif part == "tree" and re.match(r"^        Exclude: true", line) and job["tree"]:
            job["tree"][-1][1] = True
    return jobs


def pages(trees, job):
    out, seen, at = [], set(), job
    while at is not None and at in trees and at not in seen and len(seen) < 16:
        seen.add(at)
        if trees[at]["slots"]:
            out.insert(0, at)
        at = trees[at].get("parent")
    return out


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--appearance", required=True)
    parser.add_argument("--rathena", required=True)
    parser.add_argument("--out", required=True)
    args = parser.parse_args()
    rathena = pathlib.Path(args.rathena)
    data = json.loads(pathlib.Path(args.appearance).read_text(encoding="utf-8"))
    trees = {e["job"]: e for e in data["skill_tree"]}
    known_jobs = {j["id"] for j in data["jobs"]}
    jobs, skills, rtree = job_ids(rathena), skill_ids(rathena), skill_tree(rathena)
    rows, no_page, total_missing = [], [], 0
    for name, entry in sorted(rtree.items(), key=lambda kv: jobs.get("JOB_" + kv[0].upper(), 1 << 30)):
        job = jobs.get("JOB_" + name.upper())
        if job is None or job not in known_jobs:
            continue  # not in twRO's job list (decided 2026-12-06: skip what twRO lacks)
        if name.endswith("2") and name[:-1] in rtree:
            continue  # a mount body (JOB_KNIGHT2 ...): the server sends the rider's own job
        learn = {s for s, _ in entry["tree"]}
        for parent in entry["inherit"]:
            learn |= {s for s, exclude in rtree.get(parent, {"tree": []})["tree"] if not exclude}
        shown_pages = pages(trees, job)
        shown = {skill for page in shown_pages for _, skill in trees[page]["slots"]}
        missing = sorted(s for s in learn if skills.get(s) not in shown)
        total_missing += len(missing)
        if not shown_pages:
            no_page.append(f"{job} {name}")
        tabs = ",".join(trees[p]["name"] or str(p) for p in shown_pages)
        rows.append(f"{job}\t{name}\t{tabs}\t{len(learn)}\t{len(learn) - len(missing)}\t{' '.join(missing)}")
    with open(args.out, "w", encoding="utf-8", newline="\n") as out:
        out.write("# job\tname\ttabs\tlearnable\ton_pages\tnot_on_pages (shown on the 其他 page once learned)\n")
        out.write("\n".join(rows) + "\n")
    print(f"{len(rows)} jobs, {len(no_page)} with no page, {total_missing} learnable skills on no page", file=sys.stderr)
    for line in no_page:
        print("no page:", line, file=sys.stderr)
    return 1 if no_page else 0


if __name__ == "__main__":
    sys.exit(main())
