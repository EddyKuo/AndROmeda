#!/usr/bin/env python3
"""Writes the per-job tables of docs/2-dev/23-story/238-job-paths.md from the walks they describe.

Source: ro_server/tools/gate/npc_walks/job_paths.json (with the walks it uses), the job names of
ro_client/src/locale/job_titles.cpp and the NPC names of build/twro_text.tsv.
The part between the two markers is replaced; everything else in the document is written by hand.

usage: build_job_paths.py [--check]     (--check: exit 1 when the document is out of date)
"""
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
sys.path.insert(0, os.path.join(ROOT, "ro_server", "tools", "gate"))
import npc_coverage  # noqa: E402

DOC = os.path.join(ROOT, "docs", "2-dev", "23-story", "238-job-paths.md")
PATHS = os.path.join(ROOT, "ro_server", "tools", "gate", "npc_walks", "job_paths.json")
BEGIN, END = "<!-- job-paths:begin -->", "<!-- job-paths:end -->"
# jobs the client's title table lacks: id -> English name in tools/twro_text/tables/sys_map_msg.tsv
LATER_JOBS = {4190: "Expanded Super Novice", 4211: "Kagerou", 4212: "Oboro", 4215: "Rebellion", 4239: "Star Emperor",
              4240: "Soul Reaper", 4252: "Dragon Knight", 4253: "Meister", 4254: "Shadow Cross", 4255: "Arch Mage",
              4256: "Cardinal", 4257: "Windhawk", 4258: "Imperial Guard", 4259: "Biolo", 4260: "Abyss Chaser",
              4261: "Elemental Master", 4262: "Inquisitor", 4263: "Troubadour", 4264: "Trouvere", 4302: "Sky Emperor",
              4303: "Soul Ascetic", 4304: "Shinkiro", 4305: "Shiranui", 4306: "Night Watch", 4307: "Hyper Novice",
              4308: "Spirit Handler"}
STAGES = {"novice": "新手", "first": "一轉", "second": "二轉", "rebirth": "轉生", "high-first": "進階一轉",
          "transcendent": "進階二轉", "third": "三轉", "fourth": "四轉"}


def job_names():
    text = open(os.path.join(ROOT, "ro_client", "src", "locale", "job_titles.cpp"), encoding="utf-8").read()
    out = {int(i): n for i, n in re.findall(r'\{(\d+), "([^"]+)"\}', text)}
    with open(os.path.join(ROOT, "tools", "twro_text", "tables", "sys_map_msg.tsv"), encoding="utf-8") as f:
        chinese = {p[1]: p[2] for p in (line.rstrip("\r\n").split("\t") for line in f) if len(p) == 3}
    return {i: chinese[n] for i, n in LATER_JOBS.items()} | out


def npc_names():
    out = {}
    with open(os.path.join(ROOT, "build", "twro_text.tsv"), encoding="utf-8") as f:
        for line in f:
            p = line.rstrip("\r\n").split("\t")
            if p[0] == "npc" and len(p) > 5:
                out[(p[1], p[2], p[3])] = p[5]
    return out


def place(step, names):
    name = names.get((step["map"], str(step["x"]), str(step["y"])), step["npc"]).strip()
    return f"{name}（{step['map']} {step['x']},{step['y']}）"


def render():
    jobs, names = job_names(), npc_names()
    out = []
    for number, (_, walk) in enumerate(npc_coverage.load_walks(PATHS), 1):
        stages, seen, by_gm = [], [], []
        for step in walk["steps"]:
            for c in step.get("commands", []):
                if re.match(r"@job \d+$", c):
                    by_gm.append(c)
            if "npc" in step:
                at = place(step, names)
                if at not in seen:
                    seen.append(at)
            if "stage" in step:
                want = step["expect"]
                how = "、".join(seen)
                if by_gm:
                    how = f"`{by_gm[-1]}`（沒有轉職腳本）"
                elif step["stage"] == "first" and not seen:
                    how = "創角就是這個職業（走查用 `@job` 代替創角）"
                stages.append((STAGES[step["stage"]], want["job"], how))
                seen, by_gm = [], []
        title = jobs.get(stages[-1][1], str(stages[-1][1]))
        out += [f"### 4.{number} {title}", "",
                f"走查：`{walk['name']}`，{len(walk['steps'])} 步" + ("，女性角色" if walk.get("female") else "") + "。", "",
                "| 階段 | 職業（代號） | 依序要找的 NPC |", "| --- | --- | --- |"]
        out += [f"| {s} | {jobs.get(j, '?')}（{j}） | {h} |" for s, j, h in stages] + [""]
    return "\n".join(out)


def main():
    text = open(DOC, encoding="utf-8").read()
    head, rest = text.split(BEGIN)
    _, tail = rest.split(END)
    new = f"{head}{BEGIN}\n\n{render()}\n{END}{tail}"
    if "--check" in sys.argv:
        if new != text:
            print("238-job-paths.md is out of date: run tools/docs/build_job_paths.py")
            return 1
        print("238-job-paths.md is up to date")
        return 0
    with open(DOC, "w", encoding="utf-8", newline="\n") as f:
        f.write(new)
    return 0


if __name__ == "__main__":
    sys.exit(main())
