#!/usr/bin/env python3
"""Skill unit coverage (PRD M6-3): which of rathena's skill unit types (enum e_skill_unit_id, skill.hpp) ro_server
handles, written as a table the skill work can tick off.

  python ro_server/tools/gate/unit_coverage.py            write docs/4-status/42-coverage/424-server-skill-units-coverage.md
  python ro_server/tools/gate/unit_coverage.py --check    exit 1 when that file is out of date (nothing written)
  python ro_server/tools/gate/unit_coverage.py --json F   also write the rows as JSON

Sources, all read at run time:
  upstream/rathena/src/map/skill.hpp     enum e_skill_unit_id: every UNT_* with its number (UNT_MAX left out)
  upstream/rathena/db/re/skill_db.yml    which skills place which unit (Unit: Id / AlternateId)
  ro_server/src/**/*.cs                  Unt* constants (`UntSafetyWall = 0x7e`) and where they are used

A unit counts as handled when ro_server declares a constant with its number and uses that constant somewhere
besides the declaration (a case in SkillUnits.OnPlace / OnTimer, a check in a job file ...). A unit no constant
names, but whose placing skill the ro_server skill code references by name (SkillIds.X), is listed as "placed": the
group is created from skill_db, and its cells may act through code keyed by the skill id (for example
SageSkills.FieldStatus for Volcano), so look before porting it again. Everything else is "missing". The rule is a
heuristic on the source text; a unit handled some other way shows up as placed or missing.

Run by tools/gate/gs4_coverage.py (G-S4), which ratchets the handled count in baseline.json "unitCoverage".
"""
from __future__ import annotations

import argparse
import datetime
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
SERVER = os.path.dirname(os.path.dirname(HERE))
ROOT = os.path.dirname(SERVER)
RATHENA = os.path.join(ROOT, "upstream", "rathena")
SKILL_HPP = os.path.join(RATHENA, "src", "map", "skill.hpp")
SKILL_DB = os.path.join(RATHENA, "db", "re", "skill_db.yml")
SRC = os.path.join(SERVER, "src")
DOC = os.path.join(ROOT, "docs", "4-status", "42-coverage", "424-server-skill-units-coverage.md")


def unit_enum():
    """[(name, number, comment)] of enum e_skill_unit_id in declaration order."""
    text = open(SKILL_HPP, encoding="utf-8", errors="replace").read()
    body = re.search(r"^enum e_skill_unit_id[^{]*\{(.*?)\n\};", text, re.S | re.M).group(1)
    units, value = [], -1
    for line in body.splitlines():
        m = re.match(r"\s*(UNT_\w+)\s*(?:=\s*(0x[0-9a-fA-F]+|\d+))?\s*,?\s*(?://\s*(.*))?$", line)
        if not m:
            continue
        name, num, comment = m.group(1), m.group(2), (m.group(3) or "").strip()
        value = int(num, 0) if num else value + 1
        if name != "UNT_MAX":
            units.append((name, value, comment))
    return units


def placing_skills():
    """UNT_* name -> [skill names] that place it (Unit: Id or AlternateId in skill_db.yml)."""
    out: dict[str, list[str]] = {}
    skill, in_unit = None, False
    for line in open(SKILL_DB, encoding="utf-8", errors="replace"):
        if re.match(r"  - Id:", line):
            skill, in_unit = None, False
            continue
        m = re.match(r"    Name: (\S+)", line)
        if m:
            skill = m.group(1)
            continue
        if re.match(r"    Unit:\s*$", line):
            in_unit = True
            continue
        if in_unit and re.match(r"    \S", line):
            in_unit = False
        m = re.match(r"      (Id|AlternateId): (\S+)", line) if in_unit else None
        if m and skill:
            out.setdefault("UNT_" + m.group(2).upper(), []).append(skill)
    return out


def sources():
    for base, dirs, files in os.walk(SRC):
        dirs[:] = [d for d in dirs if d not in ("obj", "bin")]
        for f in files:
            if f.endswith(".cs") and not f.endswith(".g.cs"):
                path = os.path.join(base, f)
                yield os.path.relpath(path, ROOT).replace("\\", "/"), open(path, encoding="utf-8", errors="replace").read()


def code_only(text):
    """The text with // and /* */ comments blanked, so a comment naming a unit or skill does not count."""
    text = re.sub(r"/\*.*?\*/", lambda m: " " * len(m.group(0)), text, flags=re.S)
    return re.sub(r"//[^\n]*", "", text)


def scan():
    """Unt constants: number -> {name, files declaring, files using}; and the skill names the Skills code mentions."""
    consts: dict[int, dict] = {}
    files = list(sources())
    decl = re.compile(r"\b(Unt[A-Z]\w*)\s*=\s*(0x[0-9a-fA-F]+|\d+)\b")
    names: dict[str, int] = {}
    for path, text in files:
        for m in decl.finditer(code_only(text)):
            num = int(m.group(2), 0)
            names[m.group(1)] = num
            consts.setdefault(num, {"names": set(), "declared": set(), "used": set()})
            consts[num]["names"].add(m.group(1))
            consts[num]["declared"].add(path)
    for path, text in files:
        code = code_only(text)
        for name, num in names.items():
            uses = len(re.findall(rf"\b{name}\b", code))
            declared_here = len(re.findall(rf"\b{name}\s*=\s*(?:0x[0-9a-fA-F]+|\d+)", code))
            if uses > declared_here:
                consts[num]["used"].add(path)
    skill_code = "\n".join(code_only(t) for p, t in files if "/RoServer.Core/" in p)
    return consts, skill_code


def rows():
    units = unit_enum()
    placed = placing_skills()
    consts, skill_code = scan()
    out = []
    for name, num, comment in units:
        c = consts.get(num)
        skills = placed.get(name, [])
        referenced = [s for s in skills if re.search(rf"\b{re.escape(s)}\b", skill_code)]
        if c and c["used"]:
            status = "handled"
        elif referenced:
            status = "placed"
        else:
            status = "missing"
        out.append({"unit": name, "id": f"0x{num:02x}", "status": status, "skills": skills, "skillsReferenced": referenced,
                    "constants": sorted(c["names"]) if c else [], "usedIn": sorted(c["used"]) if c else [],
                    "rathenaNote": comment})
    return out


def summary(rs):
    return {"units": len(rs), "handled": sum(r["status"] == "handled" for r in rs),
            "placed": sum(r["status"] == "placed" for r in rs), "missing": sum(r["status"] == "missing" for r in rs)}


def markdown(rs):
    s = summary(rs)
    md = ["# 424 ro_server 技能單元涵蓋表", "",
          "> 由 `ro_server/tools/gate/unit_coverage.py` 產生，不要手改；改了程式就重跑一次。G-S4 閘門會讀同一份結果，`handled` 數只能升不能降（`ro_server/tools/gate/baseline.json` 的 `unitCoverage`）。",
          "",
          f"rathena `enum e_skill_unit_id`（`upstream/rathena/src/map/skill.hpp`）共 {s['units']} 種單元（不含 `UNT_MAX`）：handled {s['handled']}、placed {s['placed']}、missing {s['missing']}。",
          "",
          "判定方式：",
          "",
          "- **handled**：ro_server 有這個編號的 `Unt*` 常數，而且除了宣告之外還有地方用到（例如 `SkillUnits.OnPlace` 的 case）。",
          "- **placed**：沒有常數，但放這個單元的技能在 ro_server 的技能程式裡有出現。單元群組會照 skill_db 建立，格子的效果可能是用技能編號處理的（例如 `SageSkills.FieldStatus` 處理 Volcano）。補之前先查一下。",
          "- **missing**：兩者都沒有。",
          "",
          "這是看原始碼文字的推論，用別的方式處理的單元會被歸成 placed 或 missing。「放這個單元的技能」來自 `db/re/skill_db.yml` 的 `Unit: Id` 與 `AlternateId`。",
          "",
          "| 單元 | 編號 | 狀態 | 放這個單元的技能 | ro_server 常數 | 用到的檔案 | rathena 註解 |",
          "| --- | --- | --- | --- | --- | --- | --- |"]
    for r in rs:
        skills = ", ".join(f"`{x}`" if x in r["skillsReferenced"] else x for x in r["skills"]) or "（skill_db 沒有）"
        used = ", ".join(f"`{u.split('/')[-1]}`" for u in r["usedIn"])
        consts = ", ".join(f"`{c}`" for c in r["constants"])
        note = r["rathenaNote"].replace("|", "\\|")
        md.append(f"| `{r['unit']}` | {r['id']} | {r['status']} | {skills} | {consts} | {used} | {note} |")
    md += ["", "技能名稱加了程式碼格式的，表示 ro_server 的技能程式有用到它。", ""]
    return "\n".join(md)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--check", action="store_true")
    ap.add_argument("--json")
    args = ap.parse_args()
    rs = rows()
    text = markdown(rs)
    s = summary(rs)
    if args.json:
        with open(args.json, "w", encoding="utf-8") as f:
            json.dump({"summary": s, "units": rs, "at": datetime.datetime.now().isoformat(timespec="seconds")}, f, indent=1)
    current = open(DOC, encoding="utf-8").read() if os.path.exists(DOC) else None
    line = f"{s['units']} unit types: handled {s['handled']}, placed {s['placed']}, missing {s['missing']}"
    if args.check:
        stale = current != text
        print(line + ("; docs/4-status/42-coverage/424-server-skill-units-coverage.md is out of date" if stale else ""))
        return 1 if stale else 0
    with open(DOC, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    print(line + "; wrote docs/4-status/42-coverage/424-server-skill-units-coverage.md")
    return 0


if __name__ == "__main__":
    sys.exit(main())
