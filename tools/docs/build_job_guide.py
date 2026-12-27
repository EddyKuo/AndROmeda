#!/usr/bin/env python3
"""Writes the illustrated job change guide, docs/1-guide/11-job-change/112 to 119, and the generated part of 111.

Source: a recording of the job paths played by the real client (tools/mcp/scenarios/job_paths_case.py, WORK/<path>/
steps.jsonl and the pictures), the steps of job_paths.json, the names of build/ui_partials.tsv and the notes below.

  python tools/docs/build_job_guide.py --work F:/tmp/jobshots [--log]

The notes say what the recording cannot: the conditions, and what a player does where the walk uses a GM command.
--log prints the visits with their step numbers instead, to choose what SKIP leaves out (refusals, wrong answers).
"""
import argparse
import json
import os
import re
import shutil
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from build_job_paths import PATHS, ROOT, job_names, npc_names  # noqa: E402
import npc_coverage  # noqa: E402
from job_guide_notes import APART, CONDITIONS, FAMILIES, KEEP, NAMES, NOTES, SKIP, TABLES, TOUCH, TYPED  # noqa: E402

FOLDER = os.path.join(ROOT, "docs", "1-guide", "11-job-change")
IMAGES = os.path.join(ROOT, "docs", "images", "jobs")
BEGIN, END = "<!-- job-guide:begin -->", "<!-- job-guide:end -->"
TITLES = {"novice": "新手", "first": "一轉", "second": "二轉", "rebirth": "轉生", "high-first": "進階一轉",
          "transcendent": "進階二轉", "third": "三轉", "fourth": "四轉"}


def partials():
    items, maps = {}, {}
    with open(os.path.join(ROOT, "build", "ui_partials.tsv"), encoding="utf-8") as f:
        for line in f:
            p = line.rstrip("\r\n").split("\t")
            if p[0] == "item" and len(p) > 3:
                items[int(p[1])] = p[3]
            elif p[0] == "map" and len(p) > 6:
                maps[p[1].removesuffix(".rsw")] = p[6]
    return items, maps


class Guide:
    def __init__(self, work):
        self.work = work
        self.jobs, self.npcs = job_names(), npc_names()
        self.items, self.maps = partials()
        self.walks = {w["name"]: w for _, w in npc_coverage.load_walks(PATHS)}
        self.rows, self.used, self.shown = {}, set(), set()
        for name in self.walks:
            file = os.path.join(work, name, "steps.jsonl")
            if os.path.isfile(file):
                with open(file, encoding="utf-8") as f:
                    self.rows[name] = [json.loads(line) for line in f]
        self.all_pages, self.all_shots = {}, {}
        for name, rows in self.rows.items():
            for r in rows:
                if "text" in r and r.get("at"):
                    self.all_pages.setdefault(tuple(r["at"]), []).append(r)
                if r.get("shot") and r.get("at"):
                    self.all_shots.setdefault((name, tuple(r["at"])), []).append(r["shot"])

    def stages(self, path):
        """[(stage, job, [visit])]: what the path does up to each stage's check."""
        rows = {}
        for r in self.rows.get(path, []):
            rows.setdefault(r["step"], []).append(r)
        out, visits = [], []
        for i, step in enumerate(self.walks[path]["steps"], 1):
            mine = rows.get(i, [])
            gives = [c.split() for c in step.get("commands", []) if c.startswith("@item ")]
            if "npc" in step or gives:
                visits.append({"path": path, "step": i, "npc": step.get("npc"), "at": [step.get("map"), step.get("x"), step.get("y")],
                               "gives": gives, "kill": step.get("kill", []),
                               "pages": [r for r in mine if "text" in r],
                               "shots": [r["shot"] for r in mine if r.get("shot") and "kill" not in r]})
            if "stage" in step:
                shot = next((r["shot"] for r in mine if r.get("shot")), None)
                out.append((step["stage"], step["expect"]["job"], visits, i, shot, step.get("commands", [])))
                visits = []
        return out

    def npc(self, v):
        m, x, y = v["at"]
        if v["npc"] in NAMES:
            return NAMES[v["npc"]]
        name = self.npcs.get((m, str(x), str(y)), v["npc"]).split("#")[0].strip()
        if name and not re.search(r"[\u4e00-\u9fff]", name):
            # no Chinese name in the table: the one the dialog gives
            for p in self.all_pages.get((m, x, y), []):
                said = re.match(r"\[([^\]]*[\u4e00-\u9fff][^\]]*)\]", p["text"])
                if said:
                    return said[1].strip()
        return name or TOUCH

    def picture(self, path, step, shot, alt, stage=False):
        from PIL import Image
        short = path.removeprefix("path-")
        target = os.path.join(IMAGES, short, f"{step:03d}.webp")
        if target not in self.used:
            self.used.add(target)
            os.makedirs(os.path.dirname(target), exist_ok=True)
            im = Image.open(os.path.join(self.work, path, shot)).convert("RGB")
            box = (0, 0, 820, 500) if stage else (230, 60, 1050, 560) if "touch" in shot else (420, 90, 1240, 590)
            scale = im.width / 1280  # the player records at --ui-scale 2; the boxes are in logical pixels
            im.crop(tuple(round(v * scale) for v in box)).save(target, quality=85, method=6)
        return f"![{alt}](../../images/jobs/{short}/{step:03d}.webp)"

    def choices(self, v):
        """[(question, answer)] of the menus that leave a choice."""
        out, typed = [], list(TYPED.get((v["path"], v["step"]), ()))
        for p in v["pages"]:
            if "answer" not in p or p["answer"] == "cancel":
                continue
            if p["wait"] == "menu" and len([o for o in p["options"] if o]) < 2:
                continue
            lines = [t for t in p["text"].split("\n") if t.strip() and not t.startswith("[")]
            answer = re.sub(r"\^[0-9a-fA-F]{6}", "", p["answer"]).strip()
            if p["wait"] == "text":
                answer = typed.pop(0) if typed else answer
                if not answer:
                    continue  # the walk tried an empty line first
                answer = "輸入" + (answer if answer.startswith("（") else f" `{answer}`")
            out.append((lines[-1].strip() if lines else "", answer))
        return out

    def kept(self, path, visits):
        out, gives = [], []
        for v in visits:
            if v["step"] in SKIP.get(path, ()):
                continue
            if (v["npc"] and not self.choices(v) and len(v["pages"]) == 1 and v["step"] not in KEEP.get(path, ())
                    and not self.npc(v).startswith("（")):
                gives += v["gives"]  # one page and nothing to choose: a reminder of what to do next
                continue
            v = {**v, "gives": gives + v["gives"]}
            gives = []
            if v["npc"] and out and out[-1]["npc"] and out[-1]["at"] == v["at"] and v["pages"] and out[-1]["pages"]:
                a, b = self.choices(out[-1]), self.choices(v)
                if a and b and a[0][0] == b[0][0] and v["step"] not in APART.get(path, ()):
                    v = {**v, "shots": out[-1]["shots"] or v["shots"], "from": out[-1].get("from", out[-1]["step"]),
                         "gives": out[-1]["gives"] + v["gives"]}
                    out[-1] = v  # the same question again: the earlier talk was a refusal or a wrong answer
                    continue
            out.append(v)
        return out

    def talk(self, v):
        c = self.choices(v)
        if not c:
            return ["對話看到最後。"] if v["pages"] else ["踩上去就會觸發。"]
        if len(c) <= 3:
            said = [a if a.startswith("輸入") else f"選「{a}」" for _, a in c]
            return [" → ".join(said) + "。"]
        return ["依序回答：", "", "   | 問題 | 選 |", "   | --- | --- |"] + [
            f"   | {q.replace('|', '/') or '（看畫面）'} | {a.replace('|', '/')} |" for q, a in self.folded(c)]

    @staticmethod
    def folded(rows):
        """The same row, or the same two rows in turn, over and over: written once with the number of times."""
        out, i = [], 0
        while i < len(rows):
            for period in (1, 2):
                n = 1
                while rows[i + n * period:i + (n + 1) * period] == rows[i:i + period]:
                    n += 1
                if n > 2:
                    answers = " → ".join(a for _, a in rows[i:i + period])
                    out.append((rows[i][0], f"{answers}（重複 {n} 次）"))
                    i += n * period
                    break
            else:
                out.append(rows[i])
                i += 1
        return out

    def steps(self, path, visits):
        out, number, last = [], 0, None
        gives = []
        for v in self.kept(path, visits):
            for g in v["gives"]:
                name = self.items.get(int(g[1]), g[1])
                gives.append(f"{name} {g[2] if len(g) > 2 else 1} 個")
            if not v["npc"]:
                continue
            m, x, y = v["at"]
            body = self.talk(v)
            if v["kill"]:
                body = [f"先在附近打倒 {len(v['kill'])} 隻波利，再回來。" + body[0]] + body[1:]
            if gives:
                body = ["身上要有：" + "、".join(dict.fromkeys(gives)) + "。" + body[0]] + body[1:]
                gives = []
            if last == v["at"]:
                if not (body == ["對話看到最後。"] and out[-2:-1] == ["   再找一次：對話看到最後。"]):
                    out += ["   再找一次：" + body[0]] + body[1:] + [""]
            else:
                number += 1
                place = self.maps.get(m, "")
                out += [f"{number}. **{self.npc(v)}**（{place + ' ' if place else ''}`{m}` {x},{y}）", "", "   " + body[0]]
                out += body[1:] + [""]
                shots = self.all_shots.get((path, tuple(v["at"])))
                if shots and tuple(v["at"]) not in self.shown:
                    self.shown.add(tuple(v["at"]))
                    menu = [s for s in shots if "menu" in s]
                    out += ["   " + self.picture(path, v["step"], (menu or shots)[0], self.npc(v)), ""]
            last = v["at"]
        return out

    def section(self, path, stage, level="##"):
        """One stage of one path as Markdown."""
        name, job, visits, number, shot, commands = next(s for s in self.stages(path) if s[0] == stage)
        out = [f"{level} {TITLES[stage]}：{self.jobs.get(job, job)}", ""]
        if CONDITIONS.get(job):
            out += [f"**條件**：{CONDITIONS[job]}", ""]
        for note in NOTES.get(job, []):
            out.append(f"- {note}")
        if NOTES.get(job):
            out.append("")
        if TABLES.get(job):
            out += TABLES[job] + [""]
        body = self.steps(path, visits)
        if any(c.startswith("@job ") for c in commands) or (stage == "fourth" and job not in (4259, 4308)) or job in (4239, 4240):
            out += [f"去普隆德拉南門內的 `prontera` 160,38 找四轉轉職官，跟他說話就能轉職，條件見 [102 §12](../102-ro-server-quickstart.md#12-四轉轉職官)。連到 rAthena 時沒有這位 NPC，由 GM 執行 `@job {job}`。", ""]
        else:
            out += body
        if shot:
            out += [self.picture(path, number, shot, f"轉職成{self.jobs.get(job, job)}", True), ""]
        return out

    def document(self, number, title, intro, shared, paths):
        self.shown = set()  # one picture of an NPC on a page
        out = [f"# {number} {title}的轉職流程", "", intro, "",
               "新手、轉生和每一段共同的規則在 [111](111-job-change-basics.md)。"
               "本頁由 `tools/docs/build_job_guide.py` 產生，要改內容請改產生器。", ""]
        for path, stage in shared:
            out += self.section(path, stage)
        for path in paths:
            stages = self.stages(path)
            chain = " → ".join(self.jobs.get(s[1], str(s[1])) for s in stages if s[0] not in ("novice", "rebirth"))
            last = self.jobs[stages[-1][1]]
            out += [f"## {last}路線", "", chain, ""]
            for s in stages:
                if s[0] in ("novice", "rebirth") or any(st == s[0] for _, st in shared):
                    if s[0] == "rebirth":
                        out += ["### 轉生", "", "照 [111 的轉生](111-job-change-basics.md#3-轉生) 做，變成進階初學者。", ""]
                    continue
                out += self.section(path, s[0], "###")
        return re.sub(r"\n{3,}", "\n\n", "\n".join(out)).rstrip() + "\n\n[回使用說明](../README.md)\n"


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--work", required=True)
    ap.add_argument("--log", action="store_true")
    ap.add_argument("--only", default="")
    args = ap.parse_args()
    g = Guide(args.work)
    if args.log:
        for path in g.walks:
            if path not in g.rows or (args.only and path not in args.only.split(",")):
                continue
            print("=====", path)
            for stage, job, visits, *_ in g.stages(path):
                print("--", stage, job)
                for v in g.kept(path, visits):
                    if v["npc"]:
                        print(f"{v.get('from', '')}>{v['step']}" if "from" in v else v["step"], g.npc(v), v["at"],
                              " / ".join(f"{q[-16:]}=>{a}" for q, a in g.choices(v)) or f"({len(v['pages'])}p)",
                              "|", v["pages"][0]["text"].replace("\n", "")[:40] if v["pages"] else "")
        return 0
    os.makedirs(FOLDER, exist_ok=True)
    # Old pictures go, the folder READMEs stay (docs/images/jobs/**/README.md).
    for root, _dirs, files in os.walk(IMAGES):
        for name in files:
            if name != "README.md":
                os.remove(os.path.join(root, name))
    for number, slug, title, intro, shared, paths in FAMILIES:
        with open(os.path.join(FOLDER, f"{number}-{slug}.md"), "w", encoding="utf-8", newline="\n") as f:
            f.write(g.document(number, title, intro, shared, paths))
    basics = os.path.join(FOLDER, "111-job-change-basics.md")
    with open(basics, encoding="utf-8") as f:
        text = f.read()
    for stage in ("novice", "rebirth"):
        begin, end = BEGIN.replace("begin", "begin " + stage), END.replace("end", "end " + stage)
        head, rest = text.split(begin)
        _, tail = rest.split(end)
        body = g.section("path-dragon-knight", stage)[2:]
        text = head + begin + "\n\n" + re.sub(r"\n{3,}", "\n\n", "\n".join(body)).strip() + "\n\n" + end + tail
    with open(basics, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    return 0


if __name__ == "__main__":
    sys.exit(main())
