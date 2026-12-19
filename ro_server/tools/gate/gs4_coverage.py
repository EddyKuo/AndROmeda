#!/usr/bin/env python3
"""G-S4 (docs/2-dev/22-server/227-csharp-server-prd.md §9.4 V4, §9.6): which script commands the NPC scripts use are covered by a
G-S3 conformance case and which by unit tests.

Input: the V1 report of `ro_server --script-check --script-mode strict --json FILE` (G-S1 writes one into the gate
work folder; without --script-check this script runs the built server itself). For every command the scripts use:
  uses         how often rathena's NPC scripts call it (the report's "uses")
  adapted      whether ro_server has an adapter for it
  conformance  a tests/script_conformance/*.txt case names it in its "//! command:" header (G-S3 compares it with rathena)
  exercised    a conformance case calls it in its script without naming it (counted apart, not as covered)
  unit         a test in tests/RoServer.Scripting.Tests or tests/RoServer.Integration.Tests has it in an NPC script
               (a C# string literal with ";" or "{" in it where the name is followed by "(", a space or ";";
               a heuristic, so a command named in a sentence of an assertion message may count). Three commands
               are never written by name, the script compiler emits them (rathena script.cpp parse_syntax and
               parse_variable): jump_zero for if/while/for, setr for "x = ...", getelementofarray for "x[i]";
               those count by that syntax (SYNTAX below)

Writes gs4-coverage.json and gs4-coverage.md (the table, most used first) to --work. The gate fails when the number of
used commands with a conformance case, with unit tests, or with either, falls below "scriptCoverage" in
tools/gate/baseline.json; --update-baseline stores the current numbers.

This is the command-level part of V4. Two more parts ride on the same gate:
  - skill units (PRD M6-3): tools/gate/unit_coverage.py rewrites docs/4-status/42-coverage/424-server-skill-units-coverage.md (which of rathena's
    skill unit types ro_server handles); the handled count may not fall below "unitCoverage" in baseline.json
  - item bonuses: tools/gate/bonus_coverage.py rewrites docs/4-status/42-coverage/425-server-item-bonus-coverage.md (which of rathena's pc_bonus
    types ro_server parses and reads); the read count may not fall below "bonusCoverage" in baseline.json
  - branch coverage (PRD M3-8), with --branch: tools/gate/branch_coverage.py runs the Scripting, GameApi and
    Integration tests under coverlet and reports branch coverage of the script interpreter, the command adapters and
    the Game API implementation (RoServer.Core.Api); each percentage may not fall more than BRANCH_SLACK points below
    "branchCoverage" in baseline.json (new code without tests lowers it a little, which is the point, but the runs
    are not exactly repeatable: timing-dependent tests take other branches)
  - NPC coverage (PRD V4), with --npc: tools/gate/npc_coverage.py starts ro_server with RO_SCRIPT_COVERAGE, lets the
    dialog crawler (ro_diff crawl) click every NPC of the six first-job towns and reports which source lines of which
    NPC ran and which way each jump_zero went; the totals may not fall more than npc_coverage.SLACK points below
    "npcCoverage" in baseline.json (tens of minutes)

  python ro_server/tools/gate/gs4_coverage.py [--script-check FILE] [--work DIR] [--update-baseline] [--top 20] [--branch] [--npc]

Exit: 0 passed, 1 below the baseline, 3 skipped (server not built and no report given).
"""
import argparse
import datetime
import glob
import json
import os
import re
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
SERVER = os.path.dirname(os.path.dirname(HERE))
ROOT = os.path.dirname(SERVER)
BASELINE = os.path.join(HERE, "baseline.json")
CASES = os.path.join(SERVER, "tests", "script_conformance")
TEST_DIRS = [os.path.join(SERVER, "tests", "RoServer.Scripting.Tests"), os.path.join(SERVER, "tests", "RoServer.Integration.Tests")]
EXE = os.path.join(ROOT, "build", "ro_server", "bin", "RoServer.Host", "Debug", "net10.0", "ro_server" + (".exe" if os.name == "nt" else ""))
KEYS = ("conformance", "unit", "either")
BRANCH_SLACK = 1.0  # percentage points
sys.path.insert(0, HERE)
import unit_coverage  # noqa: E402
import bonus_coverage  # noqa: E402
import branch_coverage  # noqa: E402

# C# string literals: raw ("""..."""), verbatim (@"..."), interpolated or plain ("...").
LITERAL = re.compile(r'"""(.*?)"""|@"((?:[^"]|"")*)"|\$?"((?:\\.|[^"\\\n])*)"', re.S)
WORD = re.compile(r"[A-Za-z_][A-Za-z0-9_]*")
SYNTAX = {
    "jump_zero": re.compile(r"\b(if|while|for)\s*\("),
    "setr": re.compile(r"[\w$'@#.\]]\s*([-+*/%]|<<|>>|&|\||\^)?=(?!=)"),
    "getelementofarray": re.compile(r"[\w$'@#.]\[[^\]]"),
}


def usage(name):
    return SYNTAX.get(name) or re.compile(r"(?<![\w.@$'#])" + re.escape(name) + r"(?=\s*\(|\s|;)")


def conformance_cases():
    """{command: [case file]} from the //! command: headers, and {command: [case file]} called in the case bodies."""
    named, used = {}, {}
    for path in sorted(glob.glob(os.path.join(CASES, "*.txt"))):
        name = os.path.basename(path)
        text = open(path, encoding="utf-8").read()
        for line in text.splitlines():
            if line.startswith("//! command:"):
                for part in line.split(":", 1)[1].split(","):
                    m = WORD.match(part.strip())
                    if m:
                        named.setdefault(m.group(0), []).append(name)
        body = "\n".join(l for l in text.splitlines() if not l.lstrip().startswith("//"))
        for w in set(re.findall(r"(?<![\w.@$'#])([a-z_][a-z0-9_]*)(?=\s*\(|\s|;)", body)) | {k for k, rx in SYNTAX.items() if rx.search(body)}:
            used.setdefault(w, []).append(name)
    return named, used


def unit_test_scripts():
    """Every C# string literal in the script and integration tests that looks like script code."""
    out = []
    for d in TEST_DIRS:
        for path in glob.glob(os.path.join(d, "**", "*.cs"), recursive=True):
            if os.sep + "obj" + os.sep in path or os.sep + "bin" + os.sep in path:
                continue
            text = open(path, encoding="utf-8", errors="replace").read()
            rel = os.path.relpath(path, SERVER).replace("\\", "/")
            for m in LITERAL.finditer(text):
                s = next(g for g in m.groups() if g is not None)
                if ";" in s or "{" in s:
                    out.append((rel, s))
    return out


def save_baseline(baseline):
    with open(BASELINE, "w", encoding="utf-8", newline="\n") as f:
        json.dump(baseline, f, indent=2, ensure_ascii=False)
        f.write("\n")


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--script-check")
    ap.add_argument("--work")
    ap.add_argument("--update-baseline", action="store_true")
    ap.add_argument("--top", type=int, default=20, help="how many of the most used commands without a conformance case to list")
    ap.add_argument("--branch", action="store_true", help="also run the tests under coverlet for branch coverage (minutes)")
    ap.add_argument("--npc", action="store_true", help="also crawl the town NPCs for per-NPC script coverage (PRD V4, tens of minutes)")
    args = ap.parse_args()
    base = os.environ.get("RO_GATE_WORK") or os.path.join(ROOT, "build", "gate")
    work = args.work or base
    os.makedirs(work, exist_ok=True)

    report_path = args.script_check
    if not report_path or not os.path.exists(report_path):
        if not os.path.exists(EXE):
            print(f"SKIP no script-check report and ro_server is not built ({EXE})")
            return 3
        report_path = os.path.join(work, "gs4-script-check.json")
        done = subprocess.run([EXE, "--script-check", "--script-mode", "strict", "--json", report_path], cwd=SERVER,
                              capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=1200)
        if not os.path.exists(report_path):
            print(f"FAIL ro_server --script-check wrote no report (exit {done.returncode}): {(done.stdout + done.stderr).strip()[-300:]}")
            return 1
    check = json.load(open(report_path, encoding="utf-8"))
    commands = sorted(check["commands"], key=lambda c: (-c["uses"], c["name"]))

    named, exercised = conformance_cases()
    scripts = unit_test_scripts()
    rows = []
    for c in commands:
        name = c["name"]
        rx = usage(name)
        files = sorted({f for f, s in scripts if rx.search(s)})
        rows.append({"name": name, "uses": c["uses"], "adapted": c["adapted"], "conformance": named.get(name, []),
                     "exercised": [] if name in named else exercised.get(name, []), "unit": files})
    total_uses = sum(r["uses"] for r in rows) or 1
    now = {
        "commands": len(rows),
        "conformance": sum(1 for r in rows if r["conformance"]),
        "unit": sum(1 for r in rows if r["unit"]),
        "either": sum(1 for r in rows if r["conformance"] or r["unit"]),
        "neither": sum(1 for r in rows if not r["conformance"] and not r["unit"]),
        "usesConformancePct": round(100 * sum(r["uses"] for r in rows if r["conformance"]) / total_uses, 1),
        "usesEitherPct": round(100 * sum(r["uses"] for r in rows if r["conformance"] or r["unit"]) / total_uses, 1),
    }
    todo = [r for r in rows if not r["conformance"] and r["adapted"]][:args.top]

    with open(os.path.join(work, "gs4-coverage.json"), "w", encoding="utf-8") as f:
        json.dump({"summary": now, "scriptCheck": os.path.abspath(report_path), "commands": rows}, f, indent=1, ensure_ascii=False)
    md = [f"# G-S4 script command coverage ({datetime.date.today().isoformat()})", "",
          f"{now['commands']} commands used by NPC scripts; G-S3 conformance case {now['conformance']}, unit tests {now['unit']}, "
          f"either {now['either']}, neither {now['neither']}. Weighted by uses: conformance {now['usesConformancePct']}%, either {now['usesEitherPct']}%.",
          "", "Which lines and branches of the town NPCs ran under the dialog crawler (PRD V4) is npc-coverage/npc-coverage.md "
          "(gs4_coverage.py --npc); branch coverage of the C# that runs scripts is branch-coverage.md (gs4_coverage.py --branch).", "",
          "| command | uses | adapted | G-S3 case | exercised in a case | unit tests |", "| --- | ---: | --- | --- | --- | --- |"]
    for r in rows:
        md.append(f"| {r['name']} | {r['uses']} | {'yes' if r['adapted'] else 'no'} | {', '.join(r['conformance'])} | "
                  f"{', '.join(r['exercised'])} | {', '.join(os.path.basename(u) for u in r['unit'])} |")
    with open(os.path.join(work, "gs4-coverage.md"), "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(md) + "\n")

    print(f"{now['commands']} used commands: conformance {now['conformance']}, unit {now['unit']}, either {now['either']}, neither {now['neither']}; "
          f"uses covered: conformance {now['usesConformancePct']}%, either {now['usesEitherPct']}%")
    print(f"most used adapted commands without a G-S3 case: {', '.join(f'{r['name']} ({r['uses']})' for r in todo)}")

    baseline = json.load(open(BASELINE, encoding="utf-8"))
    old = baseline.get("scriptCoverage")
    if args.update_baseline:
        baseline["scriptCoverage"] = {"recorded": datetime.date.today().isoformat(), **now}
        save_baseline(baseline)
        print("baseline scriptCoverage updated")
        old = baseline["scriptCoverage"]
    summary = f"{now['commands']} used commands: G-S3 case {now['conformance']}, unit tests {now['unit']}, either {now['either']} ({now['usesEitherPct']}% of uses); report {os.path.join(work, 'gs4-coverage.md')}"
    if not old:
        print(f"FAIL {summary}; no baseline yet: review and run with --update-baseline")
        return 1
    worse = [f"{k} {now[k]} < baseline {old[k]}" for k in KEYS if now[k] < old.get(k, 0)]
    better = [f"{k} {now[k]} > baseline {old[k]}" for k in KEYS if now[k] > old.get(k, 0)]

    # skill units (M6-3): rewrite the tick-off table, ratchet the handled count
    units = unit_coverage.rows()
    unit_now = unit_coverage.summary(units)
    with open(unit_coverage.DOC, "w", encoding="utf-8", newline="\n") as f:
        f.write(unit_coverage.markdown(units))
    print(f"skill units: {unit_now['units']} types, handled {unit_now['handled']}, placed {unit_now['placed']}, missing {unit_now['missing']} "
          f"(docs/4-status/42-coverage/424-server-skill-units-coverage.md rewritten)")
    unit_old = baseline.get("unitCoverage")
    if args.update_baseline or not unit_old:
        baseline["unitCoverage"] = {"recorded": datetime.date.today().isoformat(), **unit_now}
        unit_old = baseline["unitCoverage"]
        save_baseline(baseline)
    if unit_now["handled"] < unit_old["handled"]:
        worse.append(f"skill units handled {unit_now['handled']} < baseline {unit_old['handled']}")
    elif unit_now["handled"] > unit_old["handled"]:
        better.append(f"skill units handled {unit_now['handled']} > baseline {unit_old['handled']}")

    # item bonuses: rewrite the coverage table, ratchet the number of bonuses whose fields are read
    bonus_rows, bonus_autob, bonus_tw = bonus_coverage.rows()
    bonus_now = bonus_coverage.summary(bonus_rows)
    with open(bonus_coverage.DOC, "w", encoding="utf-8", newline="\n") as f:
        f.write(bonus_coverage.markdown(bonus_rows, bonus_autob, bonus_tw))
    print(f"item bonuses: {bonus_now['bonuses']} bonuses, read {bonus_now['read']}, partial {bonus_now['partial']}, "
          f"unread {bonus_now['unread']}, missing {bonus_now['missing']} (docs/4-status/42-coverage/425-server-item-bonus-coverage.md rewritten)")
    bonus_old = baseline.get("bonusCoverage")
    if args.update_baseline or not bonus_old:
        baseline["bonusCoverage"] = {"recorded": datetime.date.today().isoformat(), **bonus_now}
        bonus_old = baseline["bonusCoverage"]
        save_baseline(baseline)
    if bonus_now["read"] < bonus_old["read"]:
        worse.append(f"item bonuses read {bonus_now['read']} < baseline {bonus_old['read']}")
    elif bonus_now["read"] > bonus_old["read"]:
        better.append(f"item bonuses read {bonus_now['read']} > baseline {bonus_old['read']}")

    # branch coverage (M3-8), when asked
    if args.branch:
        branch_now, branch_problems = branch_coverage.run(work, log=lambda s: print(s, flush=True))
        for area, s in branch_now.items():
            print(f"branch coverage {area}: {s['covered']}/{s['branches']} ({s['pct']}%) in {s['files']} files")
        worse += [f"branch coverage run: {p}" for p in branch_problems]
        branch_old = baseline.get("branchCoverage")
        if (args.update_baseline or not branch_old) and not branch_problems:
            baseline["branchCoverage"] = {"recorded": datetime.date.today().isoformat(), **{a: s["pct"] for a, s in branch_now.items()}}
            branch_old = baseline["branchCoverage"]
            save_baseline(baseline)
        for area, s in branch_now.items():
            if branch_old and area in branch_old:
                if s["pct"] < branch_old[area] - BRANCH_SLACK:
                    worse.append(f"branch coverage {area} {s['pct']}% < baseline {branch_old[area]}% - {BRANCH_SLACK}")
                elif s["pct"] > branch_old[area] + BRANCH_SLACK:
                    better.append(f"branch coverage {area} {s['pct']}% > baseline {branch_old[area]}%")
    # NPC coverage (V4), when asked
    if args.npc:
        npc = subprocess.run([sys.executable, os.path.join(HERE, "npc_coverage.py"), "--work", os.path.join(work, "npc-coverage"),
                              "--baseline"] + (["--update-baseline"] if args.update_baseline else []),
                             capture_output=True, text=True, encoding="utf-8", errors="replace")
        line = (npc.stdout.strip().splitlines() or ["(no output)"])[-1]
        print(f"npc coverage: {line}")
        if npc.returncode == 1:
            worse.append(f"npc coverage: {line}")
    if worse:
        print(f"FAIL {summary}; below baseline: {', '.join(worse)}")
        return 1
    print(f"PASS {summary}; " + (f"above baseline ({', '.join(better)}): raise it with --update-baseline" if better else "equal to baseline"))
    return 0


if __name__ == "__main__":
    sys.exit(main())
