#!/usr/bin/env python3
"""Game-content coverage audit for ro_client (docs/4-status/42-coverage/422-mechanics-coverage.md).

Compares the server's content (rathena db/re/skill_db.yml, item_db_*.yml,
src/map/status.hpp EFST list, db/re/status.yml, src/common/mmo.hpp e_job)
with what the client has: the AppearanceDb manifest (build/appearance_db.json,
tools/datagen/build_appearance.py), the item text table (build/ui_partials.tsv,
tools/datagen/build_ui_partials.py), ro_client/src/skills/skill_action_table.inc, and the
files in the GRF archives. Writes a summary (Markdown tables) to
OUT/summary.md and one TSV per check with the IDs that miss something.

usage: audit_mechanics.py --appearance build/appearance_db.json --partials build/ui_partials.tsv
       --skill-action ro_client/src/skills/skill_action_table.inc
       --job-names ro_client/src/windows/status_window.cpp ro_client/src/locale/job_titles.cpp
       --rathena RATHENA --robrowser ROBROWSER/src --grf-tool ro_grf_tool.exe --out DIR ARCHIVE.grf...
"""

import argparse
from collections import Counter, defaultdict
import json
from pathlib import Path
import os
import re
import subprocess
import sys

ITEM_UI = "data/texture/유저인터페이스/item/"
COLLECTION = "data/texture/유저인터페이스/collection/"
EFFECT_TEXTURE = "data/texture/effect/"


def yaml_entries(path):
    """The '  - Id:' entries of a rathena YAML database as dicts.

    Only what this audit reads: scalar keys at indent 4, and for a key with a
    nested block (Locations, Jobs, CastTime per level...) the nested keys at
    indent 6 as a dict (scalar values) or True when the block is a list.
    """
    entries, entry, block = [], None, None
    in_body = False
    for raw in path.read_text(encoding="utf-8").splitlines():
        if raw.startswith("Body:"):
            in_body = True
            continue
        if not in_body or not raw.strip() or raw.lstrip().startswith("#"):
            continue
        if raw.startswith("  - Id:"):
            entry = {"Id": int(raw.split(":", 1)[1].split("#")[0])}
            entries.append(entry)
            block = None
            continue
        if entry is None:
            continue
        indent = len(raw) - len(raw.lstrip())
        text = raw.strip()
        if indent == 4 and ":" in text:
            key, value = (part.strip() for part in text.split(":", 1))
            if value.startswith("#"):
                value = ""
            elif " #" in value:
                value = value.split(" #")[0].strip()
            if value in ("", "|"):
                entry[key] = {}
                block = key
            else:
                entry[key] = value
                block = None
        elif indent >= 6 and block is not None and isinstance(entry.get(block), dict):
            if text.startswith("- "):
                entry[block]["_list"] = True
            elif indent == 6 and ":" in text:
                key, value = (part.strip() for part in text.split(":", 1))
                entry[block][key] = value
    return entries


def enum_values(text, start, prefix, stop=None):
    """name -> value for a C enum body starting at text[start]."""
    values, current = {}, -1
    body = text[text.index("{", start) + 1:text.index("};", start)]
    body = re.sub(r"/\*.*?\*/", "", body, flags=re.S)
    body = re.sub(r"//[^\n]*", "", body)
    for part in body.split(","):
        part = part.strip()
        if not part:
            continue
        if "=" in part:
            name, value = (p.strip() for p in part.split("=", 1))
            try:
                current = int(value, 0)
            except ValueError:
                current = values.get(value, current + 1)
        else:
            name, current = part, current + 1
        if name.startswith(prefix):  # the others only count: XXX_EFST_WORLDSTORE_ACTIVE
            values[name] = current
        if stop and name == stop:
            break
    return values


def grf_files(tool, archives):
    files = set()
    for archive in archives:
        listing = subprocess.run([tool, "list", archive], capture_output=True, check=True).stdout
        for line in listing.decode("utf-8", errors="replace").splitlines():
            files.add(line.strip().replace("\\", "/").lower())
    return files


def read_partials(path):
    items = {}
    for line in path.read_text(encoding="utf-8").splitlines():
        fields = line.split("\t")
        if fields[0] == "item" and len(fields) >= 9:
            items[int(fields[1])] = dict(slots=fields[2], name=fields[3], resource=fields[4], description=fields[5],
                                         unid_name=fields[6], unid_resource=fields[7], unid_description=fields[8])
    return items


def robrowser_skill_effect_ids(robrowser):
    """Skill IDs that roBrowserLegacy SkillEffect.js gives at least one effect key or flag."""
    db = robrowser / "DB" / "Skills"
    consts = dict((n, int(v)) for n, v in re.findall(r"^\s*([A-Z0-9_]+):\s*(\d+),",
                                                     (db / "SkillConst.js").read_text(encoding="utf-8"), re.M))
    text = (db / "SkillEffect.js").read_text(encoding="latin-1")
    found = set()
    for statement in re.split(r"\n(?=SkillEffect\[)", text):
        clean = re.sub(r"/\*.*?\*/", "", statement, flags=re.S)
        clean = re.sub(r"//[^\n]*", "", clean)
        head = clean.split("{")[0]
        ids = [consts.get(a) if a else int(b)
               for a, b in re.findall(r"SkillEffect\[\s*(?:SK\.([A-Z0-9_]+)|(\d+))\s*\]\s*=", head)]
        if re.search(r"\b(\w*effectid\w*|hidecast\w+|hiteffectonce)\s*:", clean, re.I):
            found.update(i for i in ids if i is not None)
    return found


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--appearance", type=Path, required=True)
    parser.add_argument("--partials", type=Path, required=True)
    parser.add_argument("--skill-action", type=Path, required=True)
    parser.add_argument("--job-names", type=Path, nargs="+", required=True,
                        help="ro_client/src/windows/status_window.cpp ro_client/src/locale/job_titles.cpp")
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--robrowser", type=Path, required=True, help="roBrowserLegacy/src")
    parser.add_argument("--grf-tool", type=os.path.abspath, required=True)
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("archives", nargs="+")
    args = parser.parse_args()
    args.out.mkdir(parents=True, exist_ok=True)

    db = json.loads(args.appearance.read_text(encoding="utf-8"))
    files = grf_files(args.grf_tool, args.archives)
    partials = read_partials(args.partials)
    summary = []
    lists = {}

    def table(title, header, rows):
        summary.append(f"### {title}\n")
        summary.append("| " + " | ".join(header) + " |")
        summary.append("| " + " | ".join([":--"] + ["--:"] * (len(header) - 1)) + " |")
        for row in rows:
            summary.append("| " + " | ".join(str(cell) for cell in row) + " |")
        summary.append("")

    def write_list(name, header, rows):
        lists[name] = len(rows)
        with (args.out / f"{name}.tsv").open("w", encoding="utf-8", newline="\n") as out:
            out.write("\t".join(header) + "\n")
            for row in rows:
                out.write("\t".join(str(cell) for cell in row) + "\n")

    # ---------------------------------------------------------------- skills
    skills = yaml_entries(args.rathena / "db" / "re" / "skill_db.yml")
    client_skills = {s["id"]: s for s in db.get("skills", [])}
    in_tree = {skill for page in db.get("skill_tree", []) for _, skill in page["slots"]}
    effects_by_skill = {e["id"]: e for e in db.get("skill_effects", [])}
    effect_ids = {str(e["id"]) for e in db.get("effects", [])}
    action_ids = {int(x) for x in re.findall(r"^\{(-?\d+),", args.skill_action.read_text(encoding="utf-8"), re.M)}
    robrowser_effects = robrowser_skill_effect_ids(args.robrowser)

    def kind(skill):
        target = skill.get("TargetType")
        return target if target else "Passive"

    groups = defaultdict(list)
    for skill in skills:
        sid = skill["Id"]
        if sid >= 10000:
            group = "公會 10000+" if sid < 10100 else "其他 10000+"
        elif 8001 <= sid < 8100:
            group = "生命體 8001+"
        elif 8201 <= sid < 8300:
            group = "傭兵 8201+"
        elif 8400 <= sid < 8500:
            group = "生命體 S 8400+"
        elif skill["Name"].startswith("NPC_") or skill["Name"].startswith("MOB_"):
            group = "魔物 NPC_"
        else:
            group = "玩家"
        groups[group].append(skill)

    checks = ["名稱", "說明", "技能樹", "圖示", "命中／施放效果", "施放動作（明列）"]
    rows = []
    missing = {c: [] for c in checks}
    target_counts = Counter()
    cast_rows = Counter()
    for group in sorted(groups, key=lambda g: (g != "玩家", g)):
        counts = Counter()
        for skill in groups[group]:
            sid, aegis = skill["Id"], skill["Name"]
            info = client_skills.get(sid)
            active = kind(skill) != "Passive"
            target_counts[(group, kind(skill))] += 1
            has = {
                "名稱": bool(info and info.get("name")),
                "說明": bool(info and info.get("description")),
                "技能樹": sid in in_tree,
                "圖示": (ITEM_UI + aegis.lower() + ".bmp") in files,
                # A skill with a rathena Unit block shows itself as a ground unit
                # (ZC_SKILL_ENTRY -> skill_units / groundEffectId), counted apart.
                "命中／施放效果": (sid in effects_by_skill or "Unit" in skill) if active else None,
                "施放動作（明列）": (sid in action_ids) if active else None,
            }
            if active and sid not in effects_by_skill and "Unit" in skill:
                cast_rows[group, "只靠地面單位"] += 1
            if "CastTime" in skill or "FixedCastTime" in skill:
                cast_rows[group, "有詠唱"] += 1
                own = sid in effects_by_skill and ("beginCastEffectId" in effects_by_skill[sid]
                                                    or "castAuraEffectId" in effects_by_skill[sid])
                cast_rows[group, "專屬詠唱效果"] += own
            for check, ok in has.items():
                if ok is None:
                    continue
                counts[check, "n"] += 1
                counts[check, "ok"] += ok
                if not ok:
                    missing[check].append((sid, aegis, group, kind(skill), info.get("name", "") if info else ""))
        rows.append([group, len(groups[group])] +
                    [f"{counts[c, 'ok']}/{counts[c, 'n']}" for c in checks])
    total = len(skills)
    table("技能：各檢查項（已有／適用數）", ["分組", "母體"] + checks, rows)
    table("技能：施放方式（rathena TargetType）", ["分組", "Attack", "Ground", "Self", "Support", "Trap", "被動"],
          [[g, *(target_counts[g, k] for k in ("Attack", "Ground", "Self", "Support", "Trap", "Passive"))]
           for g in sorted(groups, key=lambda g: (g != "玩家", g))])
    table("技能：詠唱與地面單位", ["分組", "有詠唱時間", "有專屬詠唱效果", "效果只靠地面單位"],
          [[g, cast_rows[g, "有詠唱"], cast_rows[g, "專屬詠唱效果"], cast_rows[g, "只靠地面單位"]]
           for g in sorted(groups, key=lambda g: (g != "玩家", g))])
    for check, rows_missing in missing.items():
        name = {"名稱": "skill_no_name", "說明": "skill_no_description", "技能樹": "skill_not_in_tree",
                "圖示": "skill_no_icon", "命中／施放效果": "skill_no_effect",
                "施放動作（明列）": "skill_default_action"}[check]
        write_list(name, ["id", "aegis", "group", "target", "client_name"], rows_missing)
    # Effect IDs referenced by skills that the effect table lacks.
    dangling = []
    for sid, entry in sorted(effects_by_skill.items()):
        for key, value in entry.items():
            if isinstance(value, list):
                for effect in value:
                    if str(effect) not in effect_ids and str(effect) not in ("-1", "0"):
                        dangling.append((sid, key, effect))
    # Whether roBrowserLegacy has the effect at all (EffectTable.js top-level
    # keys, ArrowShowerEffects.js names): if not, both clients lack it.
    effect_js = (args.robrowser / "DB" / "Effects" / "EffectTable.js").read_text(encoding="latin-1")
    rb_effects = set(re.findall(r"^	'?([A-Za-z0-9_]+)'?: ", effect_js, re.M))
    rb_effects |= set(re.findall(r"^		(ef_[a-z0-9_]+): ", (args.robrowser / "DB" / "Effects" /
                                                            "ArrowShowerEffects.js").read_text(encoding="utf-8"), re.M))
    dangling = [row + ("roBrowser 有" if str(row[2]) in rb_effects else "roBrowser 也沒有",) for row in dangling]
    write_list("skill_effect_dangling", ["skill", "key", "effect", "robrowser"], dangling)
    unique = {}
    for row in dangling:
        unique[str(row[2])] = row[3]
    summary.append(f"- 引用缺的效果共 {len(unique)} 種：roBrowser 也沒有 "
                   f"{sum(v == 'roBrowser 也沒有' for v in unique.values())} 種，roBrowser 有 "
                   f"{sum(v == 'roBrowser 有' for v in unique.values())} 種"
                   f"（{', '.join(sorted(k for k, v in unique.items() if v == 'roBrowser 有'))}）。")
    rb_missing = sorted(robrowser_effects - set(effects_by_skill))
    write_list("skill_effect_not_imported", ["skill"], [(s,) for s in rb_missing])
    client_only = sorted(set(client_skills) - {s["Id"] for s in skills})
    summary.append(f"- rathena skill_db.yml：{total} 個技能；twRO skillinfolist：{len(client_skills)} 個；"
                   f"client 有但 rathena 沒有：{len(client_only)} 個。")
    summary.append(f"- roBrowserLegacy SkillEffect.js 有效果的技能 {len(robrowser_effects)} 個，"
                   f"appearance_db 收到 {len(effects_by_skill)} 個，沒收進來 {len(rb_missing)} 個。")
    summary.append(f"- 技能效果引用到效果表沒有的 ID：{len(dangling)} 筆。")
    summary.append("")

    # ----------------------------------------------------------------- items
    items = []
    for name in ("item_db_usable.yml", "item_db_equip.yml", "item_db_etc.yml"):
        items += yaml_entries(args.rathena / "db" / "re" / name)
    client_items = {i["id"]: i for i in db.get("items", [])}
    parts = defaultdict(set)
    for part in db.get("parts", []):
        parts[part["slot"]].add(part["id"])
    slot_of = {"Head_Top": "hat_top", "Head_Mid": "hat_middle", "Head_Low": "hat_bottom",
               "Costume_Head_Top": "hat_top", "Costume_Head_Mid": "hat_middle", "Costume_Head_Low": "hat_bottom",
               "Garment": "robe", "Costume_Garment": "robe", "Right_Hand": "weapon", "Both_Hand": "weapon",
               "Left_Hand": "shield"}

    def worn_locations(item):
        """Locations set to true; "Head_Top: false" (rathena YAML allows it)
        is not a location, and "_list" is the reader's own marker."""
        raw = item.get("Locations") if isinstance(item.get("Locations"), dict) else {}
        return {k: v for k, v in raw.items() if k != "_list" and str(v).strip().lower() != "false"}

    def category(item):
        kind_ = item.get("Type", "Etc").lower()
        locations = worn_locations(item)
        locs = list(locations)
        if kind_ == "weapon":
            return "武器"
        if kind_ == "armor":
            if any(l.startswith("Costume_") for l in locs):
                return "時裝"
            if any(l.startswith("Head_") for l in locs):
                return "頭飾"
            if "Left_Hand" in locs:
                return "盾"
            if "Garment" in locs:
                return "披肩"
            if "Shoes" in locs:
                return "鞋子"
            if any(l.endswith("Accessory") or l.startswith("Right_Acc") or l.startswith("Left_Acc")
                   for l in locs):
                return "飾品"
            if "Armor" in locs:
                return "鎧甲"
            return "其他防具"
        if kind_ == "shadowgear":
            return "影子裝備"
        if kind_ == "card":
            return "附魔石" if item.get("SubType") == "Enchant" else "卡片"
        return {"healing": "回復", "usable": "消耗", "delayconsume": "延遲消耗", "cash": "商城消耗",
                "etc": "其他", "ammo": "箭矢／子彈", "petegg": "寵物蛋", "petarmor": "寵物裝備"}.get(kind_, kind_)

    item_checks = ["client 物品表", "名稱", "說明", "圖示", "外觀"]
    by_cat = defaultdict(Counter)
    item_missing = defaultdict(list)
    view_mismatch = []
    for item in items:
        cat = category(item)
        iid = item["Id"]
        info = client_items.get(iid)
        text = partials.get(iid)
        resource = (text or {}).get("resource") or (info or {}).get("resource", "")
        locations = worn_locations(item)
        look_slots = sorted({slot_of[l] for l in locations if l in slot_of})
        view = int(item.get("View", 0) or 0)
        if not view and info and item.get("Type", "").lower() in ("weapon", "armor"):
            view = info.get("view", 0)
        has = {
            "client 物品表": info is not None or text is not None,
            "名稱": bool(text and text["name"]) or bool(info and info.get("name")),
            "說明": bool(text and text["description"]),
            "圖示": bool(resource) and (ITEM_UI + resource.lower() + ".bmp") in files,
            "外觀": (all(view in parts[s] for s in look_slots) if look_slots and view else None),
        }
        # Weapons drawn by type only (no sprite of their own) still show:
        # the type's sprite is keyed by the weapon type ID (View 1..N).
        by_cat[cat]["n"] += 1
        for check, ok in has.items():
            if ok is None:
                continue
            by_cat[cat][check, "n"] += 1
            by_cat[cat][check, "ok"] += ok
            if not ok:
                item_missing[check].append((iid, item.get("AegisName", ""), cat, view,
                                            ",".join(look_slots), (info or {}).get("name", "")))
        if info and item.get("View") and look_slots and int(item["View"]) != info.get("view"):
            view_mismatch.append((iid, item.get("AegisName", ""), cat, item["View"], info.get("view")))
    order = ["回復", "消耗", "延遲消耗", "商城消耗", "其他", "卡片", "附魔石", "箭矢／子彈", "寵物蛋", "寵物裝備",
             "武器", "頭飾", "鎧甲", "盾", "披肩", "鞋子", "飾品", "其他防具", "時裝", "影子裝備"]
    table("物品：各類別（已有／適用數）", ["類別", "母體"] + item_checks,
          [[c, by_cat[c]["n"]] + [(f"{by_cat[c][k, 'ok']}/{by_cat[c][k, 'n']}" if by_cat[c][k, "n"] else "—")
                                  for k in item_checks]
           # Categories missing from order still get a row, so the rows add
           # up to the 合計 line.
           for c in order + sorted(c for c in by_cat if c not in order) if by_cat[c]["n"]] +
          [["合計", len(items)] + [f"{sum(by_cat[c][k, 'ok'] for c in by_cat)}/{sum(by_cat[c][k, 'n'] for c in by_cat)}"
                                  for k in item_checks]])
    for check, rows_missing in item_missing.items():
        name = {"client 物品表": "item_unknown", "名稱": "item_no_name", "說明": "item_no_description",
                "圖示": "item_no_icon", "外觀": "item_no_look"}[check]
        write_list(name, ["id", "aegis", "category", "view", "slots", "client_name"], rows_missing)
    write_list("item_view_mismatch", ["id", "aegis", "category", "rathena_view", "iteminfo_classnum"], view_mismatch)
    summary.append(f"- iteminfo 有、rathena 沒有的物品：{len(set(client_items) - {i['Id'] for i in items})} 個；"
                   f"rathena View 與 iteminfo ClassNum 不同：{len(view_mismatch)} 個。")
    summary.append("")

    # ------------------------------------------------------------- statuses
    status_hpp = (args.rathena / "src" / "map" / "status.hpp").read_text(encoding="utf-8")
    efst = enum_values(status_hpp, status_hpp.index("enum efst_type"), "EFST_", stop="EFST_MAX")
    efst.pop("EFST_MAX", None)
    efst.pop("EFST_BLANK", None)
    used = set(re.findall(r"Icon:\s*(EFST_[A-Z0-9_]+)", (args.rathena / "db" / "re" / "status.yml").read_text(
        encoding="utf-8")))
    client_status = {s["id"]: s for s in db.get("statuses", [])}
    status_rows = []
    status_missing = defaultdict(list)
    for label, names in (("rathena status.yml 會送的 EFST", sorted(used)), ("EFST 列舉全部", sorted(efst))):
        c = Counter()
        for name in names:
            sid = efst.get(name)
            if sid is None:
                continue
            info = client_status.get(sid, {})
            icon = info.get("icon", "")
            has = {"名稱": bool(info.get("name")), "說明": bool(info.get("description")),
                   "圖示檔名": bool(icon), "圖示檔案在 GRF": bool(icon) and (EFFECT_TEXTURE + icon.lower()) in files}
            c["n"] += 1
            for check, ok in has.items():
                c[check] += ok
                if not ok and label.startswith("rathena"):
                    status_missing[check].append((sid, name, info.get("name", ""), icon))
        status_rows.append([label, c["n"], c["名稱"], c["說明"], c["圖示檔名"], c["圖示檔案在 GRF"]])
    table("狀態圖示（EFST）", ["母體", "數量", "有名稱", "有說明", "有圖示檔名", "圖示檔在 GRF"], status_rows)
    for check, rows_missing in status_missing.items():
        name = {"名稱": "status_no_name", "說明": "status_no_description", "圖示檔名": "status_no_icon",
                "圖示檔案在 GRF": "status_icon_file_missing"}[check]
        write_list(name, ["efst", "name", "client_name", "icon"], rows_missing)

    # ------------------------------------------------------------------ jobs
    mmo = (args.rathena / "src" / "common" / "mmo.hpp").read_text(encoding="utf-8")
    jobs = enum_values(mmo, mmo.index("enum e_job {"), "JOB_", stop="JOB_MAX")
    skip = {"JOB_MAX_BASIC", "JOB_MAX", "JOB_SECOND_JOB_START", "JOB_SECOND_JOB_END"}
    jobs = {name: value for name, value in jobs.items() if name not in skip}
    chinese = {int(i) for path in args.job_names
               for i in re.findall(r"\{(\d+),\s*\"", path.read_text(encoding="utf-8"))}
    bodies = defaultdict(set)
    for part in db.get("parts", []):
        if part["slot"] == "body":
            bodies[part["id"]].add(part["variant"])
    titles = {j["id"]: j.get("title", "") for j in db.get("jobs", [])}
    trees = {page["job"] for page in db.get("skill_tree", [])}
    parents = {page["job"]: page.get("parent") for page in db.get("skill_tree", [])}
    job_missing = defaultdict(list)
    c = Counter()

    def tree_of(job):
        seen = set()
        while job is not None and job not in seen:
            if job in trees:
                return True
            seen.add(job)
            job = parents.get(job)
        return False

    for name, jid in sorted(jobs.items(), key=lambda kv: kv[1]):
        has = {"中文名稱": jid in chinese, "職業名稱（中文或 pcjobname）": jid in chinese or bool(titles.get(jid)),
               "身體（男）": "male" in bodies[jid], "身體（女）": "female" in bodies[jid]}
        c["n"] += 1
        for check, ok in has.items():
            c[check] += ok
            if not ok:
                job_missing[check].append((jid, name, titles.get(jid, "")))
    table("職業（rathena e_job）", ["母體", "有中文名稱", "有名稱（中文或 pcjobname 英文）", "身體精靈（男）", "身體精靈（女）"],
          [[c["n"], c["中文名稱"], c["職業名稱（中文或 pcjobname）"], c["身體（男）"], c["身體（女）"]]])
    for check, rows_missing in job_missing.items():
        name = {"中文名稱": "job_no_chinese", "職業名稱（中文或 pcjobname）": "job_no_name",
                "身體（男）": "job_no_body_male", "身體（女）": "job_no_body_female"}[check]
        write_list(name, ["job", "name", "pcjobname"], rows_missing)

    # Level-up effects (Skill.js onSpecialEffect) and their sounds.
    effects = {str(e["id"]): e for e in db.get("effects", [])}
    rows = []
    for effect, label in (("371", "EF_ANGEL（Base 升級）"), ("158", "EF_JOBLVUP（Job 升級）"),
                          ("338", "EF_ANGEL2（轉生）"), ("582", "EF_ANGEL3")):
        entry = effects.get(effect)
        wav = sorted({row.get("wav", "") for row in (entry or {}).get("rows", []) if row.get("wav")})
        rows.append([label, effect, "有" if entry else "沒有", ", ".join(wav) or "—"])
    table("升級特效", ["效果", "ID", "效果表", "音效"], rows)

    summary.append("### 缺漏清單檔案\n")
    for name, count in sorted(lists.items()):
        summary.append(f"- `{name}.tsv`：{count} 筆")
    (args.out / "summary.md").write_text("\n".join(summary) + "\n", encoding="utf-8")
    sys.stdout.write("\n".join(summary) + "\n")


if __name__ == "__main__":
    main()
