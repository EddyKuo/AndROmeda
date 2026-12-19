#!/usr/bin/env python3
"""Branch coverage of the script runtime (PRD M3-8, §9.4 V4 as narrowed on 2026-12-12): coverlet branch metrics for
RoServer.Scripting (the rAthena script interpreter in Rathena/ and Runtime/, the command adapters in Commands/, the C#
content host in ContentHost/ and the item script runner ItemScripts.cs) and the Game API implementation the adapters
call (RoServer.Core, namespace RoServer.Core.Api). Also lists the command adapters none of whose lines ran.

  python ro_server/tools/gate/branch_coverage.py [--work DIR] [--projects Scripting,GameApi,Integration]

Runs `dotnet test --no-build --collect "XPlat Code Coverage"` (coverlet.collector, ro_server/Directory.Build.props)
on the test projects that run scripts, with a runsettings file limiting instrumentation to those two parts, then
merges the Cobertura reports: for each file and line the most branches any one run covered (a lower bound of the
union, since the reports give counts per line, not which branch). Writes branch-coverage.json and .md to the work
folder and prints one line per area. tools/gate/gs4_coverage.py --branch calls run() and ratchets the percentages
in baseline.json "branchCoverage".

This is coverage of the C# that runs scripts, not PRD V4's coverage of the NPC scripts themselves (which lines of which
NPC ran under the dialog crawler): that is npc_coverage.py (gs4_coverage.py --npc).

Exit: 0 written, 1 a test project wrote no coverage report, 3 skipped (not built). Failing tests do not fail this
script (G2 reports them); their coverage still counts.
"""
from __future__ import annotations

import argparse
import glob
import json
import os
import re
import shutil
import subprocess
import sys
import xml.etree.ElementTree as ET

HERE = os.path.dirname(os.path.abspath(__file__))
SERVER = os.path.dirname(os.path.dirname(HERE))
ROOT = os.path.dirname(SERVER)
BIN = os.path.join(ROOT, "build", "ro_server", "bin")

PROJECTS = {"Scripting": "RoServer.Scripting.Tests", "GameApi": "RoServer.GameApi.Tests", "Integration": "RoServer.Integration.Tests"}

# Area -> path prefix under ro_server/src (forward slashes).
AREAS = {
    "interpreter": ("RoServer.Scripting/Rathena/", "RoServer.Scripting/Runtime/"),
    "commands": ("RoServer.Scripting/Commands/",),
    "coreApi": ("RoServer.Core/Api/",),
    # the C# content host (loads RoServer.Content, its NPCs, events and timers) and the item script runner
    "contentHost": ("RoServer.Scripting/ContentHost/", "RoServer.Scripting/ItemScripts.cs"),
}

RUNSETTINGS = """<?xml version="1.0" encoding="utf-8"?>
<RunSettings>
  <DataCollectionRunSettings>
    <DataCollectors>
      <DataCollector friendlyName="XPlat code coverage">
        <Configuration>
          <Format>cobertura</Format>
          <Include>[RoServer.Scripting]*,[RoServer.Core]RoServer.Core.Api.*</Include>
          <ExcludeByFile>**/*.g.cs</ExcludeByFile>
          <ExcludeByAttribute>GeneratedCodeAttribute,CompilerGeneratedAttribute</ExcludeByAttribute>
          <SkipAutoProps>true</SkipAutoProps>
        </Configuration>
      </DataCollector>
    </DataCollectors>
  </DataCollectionRunSettings>
</RunSettings>
"""


def area_of(path):
    p = path.replace("\\", "/")
    i = p.find("/src/")
    rel = p[i + 5:] if i >= 0 else p
    for area, prefixes in AREAS.items():
        if rel.startswith(prefixes):
            return area, rel
    return None, rel


def merge(reports, hits=None):
    """{rel path: {line: (covered, total)}} over all Cobertura files, the best count per line. hits, when given, gets
    {rel path: {line: most hits}} of the lines of every method named Run."""
    lines: dict[str, dict[int, tuple[int, int]]] = {}
    for report in reports:
        root = ET.parse(report).getroot()
        sources = [s.text or "" for s in root.iter("source")]
        for cls in root.iter("class"):
            fname = cls.get("filename", "")
            full = fname if os.path.isabs(fname) or not sources else os.path.join(sources[0], fname)
            area, rel = area_of(full)
            if area is None:
                continue
            per = lines.setdefault(rel, {})
            if hits is not None:  # the lines of IScriptCommand.Run (the constructor and Names run for every command)
                h = hits.setdefault(rel, {})
                for method in cls.iter("method"):
                    if method.get("name") != "Run":
                        continue
                    for ln in method.iter("line"):
                        n = int(ln.get("number"))
                        h[n] = max(h.get(n, 0), int(ln.get("hits", "0")))
            for ln in cls.iter("line"):
                if ln.get("branch") != "True" and ln.get("branch") != "true":
                    continue
                m = re.search(r"\((\d+)/(\d+)\)", ln.get("condition-coverage", ""))
                if not m:
                    continue
                cov, tot = int(m.group(1)), int(m.group(2))
                n = int(ln.get("number"))
                old = per.get(n, (0, 0))
                per[n] = (max(old[0], cov), max(old[1], tot))
    return lines


def summarise(lines):
    out = {}
    for area in AREAS:
        cov = tot = files = 0
        for rel, per in lines.items():
            if area_of("/src/" + rel)[0] != area:
                continue
            files += 1
            cov += sum(c for c, _ in per.values())
            tot += sum(t for _, t in per.values())
        out[area] = {"files": files, "branches": tot, "covered": cov, "pct": round(100 * cov / tot, 1) if tot else 0.0}
    return out


def never_run_commands(hits):
    """The command adapter files (Commands/) whose Run methods have lines but not one executed."""
    return sorted(rel for rel, per in hits.items()
                  if rel.startswith("RoServer.Scripting/Commands/") and per and not any(per.values()))


def worst_files(lines, area, n=15):
    rows = []
    for rel, per in lines.items():
        if area_of("/src/" + rel)[0] != area:
            continue
        tot = sum(t for _, t in per.values())
        cov = sum(c for c, _ in per.values())
        if tot:
            rows.append((tot - cov, rel, cov, tot))
    rows.sort(reverse=True)
    return rows[:n]


def run(work, projects=("Scripting", "GameApi", "Integration"), log=print):
    """Runs the tests under coverlet and returns (summary, problems)."""
    out = os.path.join(work, "branch-coverage")
    shutil.rmtree(out, ignore_errors=True)
    os.makedirs(out, exist_ok=True)
    settings = os.path.join(out, "coverage.runsettings")
    with open(settings, "w", encoding="utf-8") as f:
        f.write(RUNSETTINGS)
    problems, reports = [], []
    for key in projects:
        proj = PROJECTS[key]
        csproj = os.path.join(SERVER, "tests", proj, proj + ".csproj")
        results = os.path.join(out, key)
        cmd = ["dotnet", "test", csproj, "--no-build", "--nologo", "--settings", settings, "--collect", "XPlat Code Coverage",
               "--results-directory", results]
        done = subprocess.run(cmd, cwd=SERVER, capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=3600)
        found = glob.glob(os.path.join(results, "**", "coverage.cobertura.xml"), recursive=True)
        if done.returncode != 0:  # failing tests are G2's business; the coverage of the run still counts
            log(f"{proj}: some tests failed (dotnet test exit {done.returncode}); G2 reports them")
        if not found:
            problems.append(f"{proj}: no coverage report")
        reports += found
        log(f"{proj}: exit {done.returncode}, {len(found)} report(s)")
    hits: dict[str, dict[int, int]] = {}
    lines = merge(reports, hits)
    summary = summarise(lines)
    unrun = never_run_commands(hits)
    md = ["# Branch coverage of the script runtime", "",
          "coverlet branch metrics, merged over " + ", ".join(PROJECTS[p] for p in projects) + " (per line the best run).", "",
          "| area | files | branches | covered | % |", "| --- | ---: | ---: | ---: | ---: |"]
    for area, s in summary.items():
        md.append(f"| {area} | {s['files']} | {s['branches']} | {s['covered']} | {s['pct']} |")
    for area in AREAS:
        md += ["", f"## {area}: most uncovered branches", "", "| file | covered / branches |", "| --- | ---: |"]
        md += [f"| {rel} | {cov} / {tot} |" for _, rel, cov, tot in worst_files(lines, area)]
    md += ["", f"## Command adapters no test runs ({len(unrun)})", "",
           "Files under RoServer.Scripting/Commands/ whose Run method ran in none of the test projects.", ""]
    md += [f"- {rel}" for rel in unrun]
    with open(os.path.join(work, "branch-coverage.md"), "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(md) + "\n")
    with open(os.path.join(work, "branch-coverage.json"), "w", encoding="utf-8") as f:
        json.dump({"summary": summary, "projects": [PROJECTS[p] for p in projects], "problems": problems, "commandsNeverRun": unrun,
                   "files": {rel: {"covered": sum(c for c, _ in per.values()), "branches": sum(t for _, t in per.values())}
                             for rel, per in sorted(lines.items())}}, f, indent=1)
    return summary, problems


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--work")
    ap.add_argument("--projects", default="Scripting,GameApi,Integration")
    args = ap.parse_args()
    base = os.environ.get("RO_GATE_WORK") or os.path.join(ROOT, "build", "gate")
    work = args.work or base
    os.makedirs(work, exist_ok=True)
    if not os.path.isdir(os.path.join(BIN, "RoServer.Scripting.Tests")):
        print("SKIP the test projects are not built")
        return 3
    summary, problems = run(work, [p for p in args.projects.split(",") if p])
    for area, s in summary.items():
        print(f"{area}: {s['covered']}/{s['branches']} branches ({s['pct']}%) in {s['files']} files")
    print(f"command adapters never run: {len(json.load(open(os.path.join(work, 'branch-coverage.json'), encoding='utf-8'))['commandsNeverRun'])}")
    for p in problems:
        print("problem: " + p)
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
