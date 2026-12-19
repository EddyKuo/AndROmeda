#!/usr/bin/env python3
"""Run the skill sweep with several clients at once, one job group per
account and map, then merge their rows into one results folder.

Each runner is a separate `skill_sweep.py run` with its own account, spot and
folder (OUT/runners/<user>/); jobs are split so every runner casts about the
same number of skills. Female-only jobs go to the female account; the jobs
with ally skills go to the runner that has the ally. When all runners are
done, their raw.tsv rows, cast times and screenshots are merged into OUT
(the canonical folder, e.g. assets/skill-test/full2) and the report and
results page are written again.

Round 3 (preconditions; docs/4-status/43-testing/434-skill-cases.md): the plan comes from the
cases and the report is skill_sweep.py case-report:
  python tools/testing/skill_sweep_parallel.py --cases tools/skill_cases/cases.json \\
      --out assets/skill-test/round3 --runners 8

Typical use (only what the ledger says needs casting):

  ids=$(python tools/testing/skill_ledger.py --plan build/skill_list.tsv \\
        --results assets/skill-test/full2 \\
        --notes docs/4-status/43-testing/431-skill-ledger-notes.tsv --retest)
  python tools/testing/skill_sweep_parallel.py --out assets/skill-test/full2 --skills "$ids"

Accounts (tester password), characters and spots are in RUNNERS below; the
spots are the middle of 21x21 walkable squares found in each map's GAT, so
area skills of one runner do not reach another.
"""

from __future__ import annotations

import argparse
import csv
import os
import shutil
import subprocess
import sys
import time
from concurrent.futures import ThreadPoolExecutor

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import skill_sweep  # noqa: E402  (read_tsv, raw_key, CAST_TIMES, report)

ROOT = os.path.dirname(os.path.dirname(HERE))  # tools/testing/ -> repo root

# user, char_id, sex, spot (map,x,y): 21x21 walkable around the spot, one map each.
RUNNERS = [
    ("skilltest2", 150009, "M", "prt_fild01,227,167"),
    ("skilltest3", 150011, "M", "prt_fild02,240,101"),
    ("skilltest4", 150012, "M", "prt_fild03,195,147"),
    ("skilltest5", 150013, "M", "prt_fild04,205,131"),
    ("skilltest6", 150014, "M", "prt_fild06,187,172"),
    ("skilltest7", 150015, "M", "prt_fild07,201,201"),
    ("skilltest8", 150016, "M", "prt_fild09,200,200"),
    ("skilltest9", 150017, "F", "prt_fild10,205,128"),
]
# The ally stands two cells west of the first runner (skill_sweep.py --ally-*).
ALLY = ("skillally", 150010, "SkillAlly")
DEFAULT_MARKDOWN = os.path.join(ROOT, "docs", "4-status", "43-testing", "433-skill-sweep-results.md")
FEMALE_JOBS = {"20", "4021", "4069", "4264", "4212", "4305"}


def split_jobs(rows, skills, runners):
    """Give each runner (job, skill set) units, balanced by the number of casts.

    A job's ally and both-way skills go to the runner with the ally; its
    other skills may go to another runner (each runner changes job itself).
    Female-only jobs go to the female account.
    """
    units: dict[tuple[str, bool], list[str]] = {}
    for r in rows:
        if r["first_job_id"] != r["job_id"] or (skills and r["skill_id"] not in skills):
            continue
        # Ally skills, and IsSpirit skills (the ally casts the soul link on the hero).
        # Round-3 cases whose setup drives the ally ("#jobchange \"SkillAlly\" ...") too.
        ally = (r.get("cast_on") in ("ally", "both") or "IsSpirit" in r.get("flags", "")
                or f'"{ALLY[2]}"' in r.get("setup", "") + r.get("cleanup", ""))
        units.setdefault((r["job_id"], ally), []).append(r["skill_id"])
    female = next((i for i, rn in enumerate(runners) if rn[2] == "F"), None)
    male = [i for i in range(len(runners)) if runners[i][2] == "M"]
    assign: dict[int, list[tuple[str, list[str]]]] = {i: [] for i in range(len(runners))}
    total = [0] * len(runners)
    for (job, ally), ids in sorted(units.items(), key=lambda kv: -len(kv[1])):
        if job in FEMALE_JOBS:
            if female is None:
                print(f"skip job {job}: no female account", file=sys.stderr)
                continue
            i = female
        elif ally:
            i = 0  # the runner with the ally
        else:
            i = min(male, key=lambda k: total[k])
        assign[i].append((job, ids))
        total[i] += len(ids)
    return assign, total


def write_plan(rows, skills, path, hero=""):
    """The runner's plan; "{hero}" in a case's setup is the runner's character name."""
    columns = list(rows[0].keys())
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\t".join(columns) + "\n")
        for r in rows:
            if not skills or r["skill_id"] in skills:
                f.write("\t".join((r[c] or "").replace("{hero}", hero) for c in columns) + "\n")


def merge(out, runner_dirs):
    """Append the runners' rows to OUT/raw.tsv (their rows replace OUT's for the same key)."""
    main = skill_sweep.read_tsv(os.path.join(out, "raw.tsv"))
    times = skill_sweep.read_cast_times(out)
    new_rows = []
    for d in runner_dirs:
        rows = skill_sweep.read_tsv(os.path.join(d, "raw.tsv"))
        rtimes = skill_sweep.read_cast_times(d)
        for r in rows:
            for col in ("shot", "crop"):
                if r.get(col):
                    src = os.path.join(d, r[col])
                    if os.path.exists(src):
                        os.makedirs(os.path.dirname(os.path.join(out, r[col])), exist_ok=True)
                        shutil.copy2(src, os.path.join(out, r[col]))
            key = skill_sweep.raw_key(r)
            times[key] = rtimes.get(key, time.strftime("%Y-%m-%dT%H:%M:%S"))
            new_rows.append(r)
    keys = {skill_sweep.raw_key(r) for r in new_rows}
    rows = [r for r in main if skill_sweep.raw_key(r) not in keys] + new_rows
    if not rows:
        return 0
    columns = list(main[0].keys()) if main else list(rows[0].keys())
    with open(os.path.join(out, "raw.tsv"), "w", encoding="utf-8", newline="\n") as f:
        f.write("\t".join(columns) + "\n")
        for r in rows:
            f.write("\t".join(r.get(c) or "" for c in columns) + "\n")
    with open(os.path.join(out, skill_sweep.CAST_TIMES), "w", encoding="utf-8", newline="\n") as f:
        f.write("job_id\tskill_id\ton\tcast_at\n")
        for (job, skill, on), at in sorted(times.items()):
            f.write(f"{job}\t{skill}\t{on}\t{at}\n")
    return len(new_rows)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--plan", default=os.path.join(ROOT, "build", "skill_list.tsv"))
    ap.add_argument("--cases", default="",
                    help="round 3: tools/skill_cases/cases.json; the plan is written from the cases into OUT/plan.tsv")
    ap.add_argument("--select", default="needed", choices=("needed", "all", "nonpass", "retry"),
                    help="with --cases: the cases round 3 needs (default), every runnable active one, or "
                         "round 4's: the not-PASS cases of OUT/cases.tsv without a known client cause")
    ap.add_argument("--map", default="", choices=("", "pvp", "gvg"),
                    help="with --select nonpass: the skill_nocast_db cases of this map kind (give --spot there)")
    ap.add_argument("--spot", default="",
                    help="MAP,X,Y for every runner instead of RUNNERS' fields (one runner: the PvP or GvG "
                         "map for skill_nocast_db skills, e.g. pvp_y_1-2,134,144 or guild_vs1,50,50)")
    ap.add_argument("--out", required=True, help="canonical results folder, e.g. assets/skill-test/full2")
    ap.add_argument("--skills", default="", help="skill IDs to cast (default: every skill of the jobs)")
    ap.add_argument("--jobs", default="", help="only these job IDs")
    ap.add_argument("--runners", type=int, default=len(RUNNERS), help="how many clients at once (max 8)")
    ap.add_argument("--accounts", default="",
                    help="only these RUNNERS accounts, e.g. skilltest2,skilltest5 (others are busy); "
                         "the first one listed gets the ally")
    ap.add_argument("--client", default="", help="ro_client.exe (default: skill_sweep.py's, this checkout's build)")
    ap.add_argument("--packet-lengths", default="", help="passed on to skill_sweep.py run")
    ap.add_argument("--appearance", default="", help="ro_client --appearance (the table to draw with)")
    ap.add_argument("--client-args", default="",
                    help="more ro_client options, space separated (e.g. \"--sweep-motion-shots 2500\" to watch a row longer)")
    ap.add_argument("--server-port", default="",
                    help="login port of another server (ro_server); no rathena DB look-ups then")
    ap.add_argument("--no-ally", action="store_true")
    ap.add_argument("--dry-run", action="store_true", help="print the split and stop")
    ap.add_argument("--markdown", default=DEFAULT_MARKDOWN)
    ap.add_argument("--rathena", default=os.path.join(ROOT, "upstream", "rathena"))
    ap.add_argument("--cwd", default=ROOT)
    args = ap.parse_args()

    if args.cases:
        # Round 3: one plan row per chosen case (case_id, mob, setup, cleanup).
        os.makedirs(args.out, exist_ok=True)
        cases = skill_sweep.load_cases(args.cases)
        chosen = skill_sweep.select_cases(cases, args.select, args.jobs, args.skills,
                                          skill_sweep.previous_verdicts(args.out), args.map)
        args.plan = os.path.join(args.out, "plan.tsv")
        skill_sweep.write_case_plan(cases, chosen, args.plan)
        args.skills = ",".join(sorted({str(c["skill_id"]) for c in chosen}, key=int))
        if args.markdown == DEFAULT_MARKDOWN:
            args.markdown = os.path.join(ROOT, "docs", "4-status", "43-testing", "435-skill-cases-results.md")
        print(f"{len(chosen)} cases -> {args.plan}", file=sys.stderr)
    rows = skill_sweep.read_tsv(args.plan)
    if not rows:
        sys.exit(f"no plan at {args.plan}")
    skills = set(filter(None, args.skills.split(",")))
    if args.jobs:
        wanted = set(args.jobs.split(","))
        rows = [r for r in rows if r["job_id"] in wanted or r["first_job_id"] in wanted]
    if args.accounts:
        wanted_users = [u for u in args.accounts.split(",") if u]
        unknown = [u for u in wanted_users if u not in {r[0] for r in RUNNERS}]
        if unknown:
            sys.exit(f"unknown accounts: {','.join(unknown)}")
        runners = [next(r for r in RUNNERS if r[0] == u) for u in wanted_users][: max(1, args.runners)]
    else:
        runners = RUNNERS[: max(1, min(args.runners, len(RUNNERS)))]
        if not any(r[2] == "F" for r in runners) and len(RUNNERS) > len(runners):
            runners = runners[:-1] + [RUNNERS[-1]]  # keep the female account
    if args.spot:
        runners = [(u, c, sex, args.spot) for u, c, sex, _spot in runners]
    split, total = split_jobs(rows, skills, runners)
    for i, rn in enumerate(runners):
        jobs = sorted({job for job, _ids in split[i]}, key=int)
        print(f"{rn[0]:<11} {rn[3]:<20} {total[i]:>4} casts  jobs {','.join(jobs) or '-'}", file=sys.stderr)
    if args.dry_run:
        return

    os.makedirs(args.out, exist_ok=True)
    stamp = time.strftime("%Y%m%d-%H%M%S")
    dirs = []
    commands = []
    for i, (user, char_id, _sex, spot) in enumerate(runners):
        if not split[i]:
            continue
        d = os.path.join(args.out, "runners", f"{stamp}-{user}")
        os.makedirs(d, exist_ok=True)
        plan_path = os.path.join(d, "plan.tsv")
        mine = {sid for _job, ids in split[i] for sid in ids}
        # Quest skills of the same jobs come along: begin_job sends @questskill
        # only for the plan's IsQuest rows, and later skills may need them
        # (AM_REST needs AM_BIOETHICS).
        jobs_here = {job for job, _ids in split[i]}
        quest = {r["skill_id"] for r in rows if r["job_id"] in jobs_here and "IsQuest" in r.get("flags", "")}
        write_plan(rows, mine | quest, plan_path, "SkillTest" + user.removeprefix("skilltest"))
        cmd = [sys.executable, os.path.join(HERE, "skill_sweep.py"), "run", "--plan", plan_path, "--out", d,
               "--user", user, "--password", "tester", "--char-id", "" if args.server_port else str(char_id),
               "--spot", spot, "--mob-at", "3,0",
               "--cwd", args.cwd, "--rathena", args.rathena, "--jobs", ",".join(sorted({job for job, _ids in split[i]}, key=int))]
        if skills:
            # Only the asked-for skills are cast; the quest rows are in the
            # plan for @questskill alone.
            cmd += ["--skills", ",".join(sorted(mine, key=int))]
        if args.client:
            cmd += ["--client", args.client]
        if args.packet_lengths:
            cmd += ["--packet-lengths", args.packet_lengths]
        if args.server_port:
            cmd += ["--port", args.server_port]
        if i == 0 and not args.no_ally:
            # The ally stands two cells west of the first runner's spot.
            m, x, y = spot.split(",")
            cmd += ["--ally-user", ALLY[0], "--ally-password", "tester", "--ally-char-id", "" if args.server_port else str(ALLY[1]),
                    "--ally-name", ALLY[2], "--ally-spot", f"{m},{int(x) - 2},{y}"]
        extra = (["--appearance", args.appearance] if args.appearance else []) + args.client_args.split()
        if extra:
            cmd += ["--"] + extra
        dirs.append(d)
        commands.append((user, cmd, d))

    def go(job):
        idx, (user, cmd, d) = job
        time.sleep(idx * 6)  # stagger the logins
        with open(os.path.join(d, "runner.log"), "w", encoding="utf-8") as log:
            code = subprocess.run(cmd, stdout=log, stderr=subprocess.STDOUT, cwd=ROOT).returncode
        print(f"{user}: exit {code}", file=sys.stderr)
        return code

    with ThreadPoolExecutor(max_workers=len(commands)) as pool:
        list(pool.map(go, enumerate(commands)))

    merged = merge(args.out, dirs)
    print(f"merged {merged} rows into {args.out}", file=sys.stderr)
    if args.cases:
        skill_sweep.case_report(argparse.Namespace(out=args.out, cases=args.cases, rathena=args.rathena,
                                                   markdown=args.markdown))
    else:
        skill_sweep.report(argparse.Namespace(plan=args.plan, out=args.out, jobs="", rathena=args.rathena,
                                              markdown=args.markdown))


if __name__ == "__main__":
    main()
