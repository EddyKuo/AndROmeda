#!/usr/bin/env python3
"""Item bonus coverage: for every bonus rathena's pc_bonus .. pc_bonus5 handle, whether ro_server parses it
(Status/BonusPort.cs) and whether the fields it fills are read anywhere, next to where rathena reads them.

  python ro_server/tools/gate/bonus_coverage.py            write docs/4-status/42-coverage/425-server-item-bonus-coverage.md
  python ro_server/tools/gate/bonus_coverage.py --check    exit 1 when that file is out of date (nothing written)
  python ro_server/tools/gate/bonus_coverage.py --json F   also write the rows as JSON

Sources, all read at run time:
  upstream/rathena/src/map/pc.cpp                pc_bonus, pc_bonus2 .. pc_bonus5: the case SP_* blocks and the sd fields
                                                 each one writes (helpers such as pc_bonus_subele are followed)
  upstream/rathena/src/map/script_constants.hpp  bonus names (bAddRace -> SP_ADDRACE)
  upstream/rathena/src/map/*.cpp                 where those fields are read (pre-renewal #ifdef branches dropped)
  upstream/rathena/db/re/item_db_*.yml           how many items use each bonus in their Script, and item_combos.yml
  build/appearance_db.json                        twRO item ids (from iteminfo_new.lub); without it every item counts
  ro_server/src/RoServer.Core/Status/BonusPort.cs  Bonus, Bonus2 .. Bonus5: the case SpType.SP_* blocks and the fields
  ro_server/src/RoServer.Core/Data/BonusState.cs  the BonusState fields (declarations only; not counted as reads)
  ro_server/src/**/*.cs                          where those fields are read

A field occurrence is a write when an assignment (=, +=, |= ...), ++/--, .Add( / .Clear( / push_back / emplace_back
follows it, or when it is the first argument of a pc_bonus_* / ItemBonusAdd / AddFlagged / AddRegen / AddVanish
helper; every other occurrence outside the bonus functions is a read. A bonus is
  read      ro_server parses it and every field it fills is read somewhere outside BonusPort.cs and BonusState.cs (a read in
            readparam, PlayerParamsPort.cs, only counts when rathena reads the field in pc_readparam alone)
  partial   some of its fields are read
  unread    parsed, but none of its fields is read
  missing   rathena handles it, BonusPort.cs has no case for it
This is a heuristic on the source text: a read in the wrong place (a status calculation instead of the damage
formula) still counts, so look at the listed files before calling a bonus done.

Run by tools/gate/gs4_coverage.py (G-S4), which ratchets the read count in baseline.json "bonusCoverage".
"""
from __future__ import annotations

import argparse
import datetime
import glob
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
SERVER = os.path.dirname(os.path.dirname(HERE))
ROOT = os.path.dirname(SERVER)
RATHENA = os.path.join(ROOT, "upstream", "rathena")
MAP = os.path.join(RATHENA, "src", "map")
PC_CPP = os.path.join(MAP, "pc.cpp")
CONSTANTS = os.path.join(MAP, "script_constants.hpp")
ITEM_DBS = [os.path.join(RATHENA, "db", "re", f) for f in ("item_db_equip.yml", "item_db_etc.yml", "item_db_usable.yml")]
COMBOS = os.path.join(RATHENA, "db", "re", "item_combos.yml")
TWRO_ITEMS = os.path.join(ROOT, "build", "appearance_db.json")
SRC = os.path.join(SERVER, "src")
BONUS_PORT = os.path.join(SRC, "RoServer.Core", "Status", "BonusPort.cs")
# the BonusState fields BonusPort.cs fills are declared here (moved out of BonusPort.cs in Wave 4)
BONUS_STATE_SUFFIX = "Data/BonusState.cs"
DOC = os.path.join(ROOT, "docs", "4-status", "42-coverage", "425-server-item-bonus-coverage.md")

FUNCS = ["pc_bonus", "pc_bonus2", "pc_bonus3", "pc_bonus4", "pc_bonus5"]
PORT_FUNCS = ["Bonus", "Bonus2", "Bonus3", "Bonus4", "Bonus5"]
DEFINED = {"RENEWAL", "RENEWAL_CAST", "RENEWAL_ASPD"}
# rathena files whose reads the table names first (the task's "equivalent place"); other map files are listed after
MAIN_FILES = ["battle.cpp", "status.cpp", "skill.cpp", "pc.cpp"]
# sd members a bonus case only reads (the lr flag, the weapon type) or that are not bonus storage
RA_IGNORE = {"state.lr_flag", "status.weapon", "weapontype1", "weapontype2", "inventory_data", "bl", "status.class_",
             "class_", "status", "battle_status", "base_status", "state", "bonus", "indexed_bonus", "special_state",
             "regen", "right_weapon", "left_weapon", "current_item_id", "autospell_onskill_last_tick",
             "inventory", "equip_index", "state.autobonus", "skill_id_old", "skill_lv_old", "itemid"}
RA_WRITE_HELPERS = re.compile(r"\b(pc_bonus_\w+|memset|std::fill)\s*\([^;()]*$")
WRITE_AFTER = re.compile(r"^\s*(?:\[[^\]]*\]\s*)*(?:\.\w+\s*)?(?:(?:[-+*/|&^]|<<|>>)?=(?!=)|\+\+|--|\.(?:push_back|emplace_back|clear|Add|Clear|insert|erase)\s*\()")


def read(path):
    return open(path, encoding="utf-8", errors="replace").read()


def strip_comments_c(text):
    """Comments blanked, line breaks kept (so line numbers still match)."""
    def blank(m):
        return re.sub(r"[^\n]", " ", m.group(0))
    text = re.sub(r"/\*.*?\*/", blank, text, flags=re.S)
    text = re.sub(r'"(?:\\.|[^"\\\n])*"', blank, text)
    return re.sub(r"//[^\n]*", blank, text)


def renewal_only(text):
    """Lines of pre-renewal #if branches blanked (RENEWAL, RENEWAL_CAST, RENEWAL_ASPD count as defined)."""
    out, stack = [], []  # stack of (known, active_branch_taken, currently_active)
    for line in text.split("\n"):
        s = line.strip()
        m = re.match(r"#\s*(ifdef|ifndef|if|elif|else|endif)\b\s*(.*)", s)
        if m:
            kw, arg = m.group(1), m.group(2).strip()
            parent = all(a for _, a in stack)
            if kw in ("ifdef", "ifndef"):
                name = arg.split()[0] if arg else ""
                if name in DEFINED:
                    act = (kw == "ifdef")
                    stack.append((True, act))
                elif name.startswith("PRERE"):
                    stack.append((True, kw == "ifndef"))
                else:
                    stack.append((False, True))
            elif kw == "if":
                stack.append((False, True))
            elif kw in ("else", "elif") and stack:
                known, act = stack[-1]
                stack[-1] = (known, (not act) if known else True)
            elif kw == "endif" and stack:
                stack.pop()
            out.append("")
            continue
        out.append(line if all(a for _, a in stack) else "")
    return "\n".join(out)


def is_write(text_after, text_before):
    return bool(WRITE_AFTER.match(text_after)) or bool(RA_WRITE_HELPERS.search(text_before)) or \
        bool(re.search(r"\b(ItemBonusAdd|AddFlagged|AddRegen|AddVanish|AddDropList|Array\.Clear|Array\.Fill)\s*\([^;()]*$", text_before))


# ---------------------------------------------------------------- rathena
def function_bodies(text, names):
    """{name: (start_line, end_line, body)} of the top-level functions `void name(`."""
    out = {}
    lines = text.split("\n")
    for name in names:
        m = re.search(rf"^(?:static\s+)?void\s+{name}\s*\(", text, re.M)
        if not m:
            continue
        start = text.count("\n", 0, m.start())
        depth, seen, end = 0, False, start
        for i in range(start, len(lines)):
            depth += lines[i].count("{") - lines[i].count("}")
            if "{" in lines[i]:
                seen = True
            if seen and depth == 0:
                end = i
                break
        out[name] = (start + 1, end + 1, "\n".join(lines[start:end + 1]))
    return out


def ra_field_refs(code):
    """Normalized sd field names a piece of pc.cpp writes, in order."""
    fields = []
    for m in re.finditer(r"\b(?:sd|wd)->(?:(?:right_weapon|left_weapon|bonus|indexed_bonus|special_state|regen|state)\.\w+|\w+)", code):
        owner, path = m.group(0).split("->", 1)
        after = code[m.end():m.end() + 40]
        before = code[max(0, m.start() - 60):m.start()]
        if not is_write(after, before):
            continue
        if owner == "wd":
            path = "weapon_data." + path.split(".")[0]
        else:
            parts = path.split(".")
            if parts[0] in ("right_weapon", "left_weapon") and len(parts) > 1:
                path = "weapon_data." + parts[1]
            elif parts[0] in ("bonus", "indexed_bonus", "special_state") and len(parts) > 1:
                path = parts[0] + "." + parts[1]
            elif parts[0] == "regen" and len(parts) > 1:
                path = "regen." + parts[1]
            elif parts[0] == "state" and len(parts) > 1:
                path = "state." + parts[1]
            else:
                path = parts[0]
        if path in RA_IGNORE:
            continue
        if path not in fields:
            fields.append(path)
    for m in re.finditer(r"\bstatus->(\w+)", code):
        after = code[m.end():m.end() + 40]
        if WRITE_AFTER.match(after) and "status." + m.group(1) not in fields:
            fields.append("status." + m.group(1))
    return fields


def split_cases(body, prefix):
    """[(case names, block text, first line offset)] of a switch over SP_* (cases sharing a block are grouped)."""
    out = []
    pat = re.compile(rf"\bcase\s+{prefix}(SP_\w+)\s*:")
    marks = list(pat.finditer(body))
    i = 0
    while i < len(marks):
        names = [marks[i].group(1)]
        j = i
        while j + 1 < len(marks) and not body[marks[j].end():marks[j + 1].start()].strip():
            j += 1
            names.append(marks[j].group(1))
        end = marks[j + 1].start() if j + 1 < len(marks) else len(body)
        dflt = re.search(r"\bdefault\s*:", body[marks[j].end():end])
        if dflt and j + 1 == len(marks):
            end = marks[j].end() + dflt.start()
        out.append((names, body[marks[j].end():end], body.count("\n", 0, marks[i].start())))
        i = j + 1
    return out


def rathena_cases():
    """{(arity, SP_X): {"fields": [...], "line": n}} for pc_bonus .. pc_bonus5."""
    raw = read(PC_CPP)
    text = renewal_only(strip_comments_c(raw))
    helpers = function_bodies(text, ["pc_bonus_addele", "pc_bonus_subele", "pc_bonus_subrace"])
    helper_fields = {n: ra_field_refs(b) for n, (_, _, b) in helpers.items()}
    bodies = function_bodies(text, FUNCS)
    out, ranges = {}, [(s, e) for s, e, _ in helpers.values()]
    for arity, name in enumerate(FUNCS, 1):
        start, end, body = bodies[name]
        ranges.append((start, end))
        for names, block, off in split_cases(body, ""):
            fields = ra_field_refs(block)
            for h, hf in helper_fields.items():
                if re.search(rf"\b{h}\s*\(\s*sd\b", block):
                    fields += [f for f in hf if f not in fields]
            for sp in names:
                out[(arity, sp)] = {"fields": fields, "line": start + off}
    # the item_bonus/addeff/autospell/drop helpers that take the vector: their first argument is already captured
    for n in ("pc_bonus_autospell", "pc_bonus_autospell_onskill", "pc_bonus_addeff", "pc_bonus_addeff_onskill",
              "pc_bonus_item_drop", "pc_bonus_regen", "pc_bonus_itembonus", "pc_bonus_addvanish"):
        b = function_bodies(text, [n]).get(n)
        if b:
            ranges.append((b[0], b[1]))
    return out, ranges


def bonus_names():
    """{SP_X: bName} from script_constants.hpp."""
    names = {}
    for m in re.finditer(r'export_constant2\(\s*"(b\w+)"\s*,\s*(SP_\w+)\s*\)', read(CONSTANTS)):
        names.setdefault(m.group(2), m.group(1))
    return names


def ra_pattern(field):
    kind, _, name = field.partition(".")
    if kind == "weapon_data":
        return rf"(?:(?:right_weapon|left_weapon)\.{name}\b|\bwd->{name}\b)"
    if kind in ("bonus", "indexed_bonus", "special_state", "regen", "state"):
        return rf"->{kind}\.{name}\b"
    if kind == "status":
        return None
    return rf"\b\w+->{kind}\b(?!\s*\()"


def rathena_reads(fields, skip_ranges):
    """{field: [(file, line)]} of reads in src/map/*.cpp, outside the bonus functions in pc.cpp."""
    files = sorted(glob.glob(os.path.join(MAP, "*.cpp")))
    texts = {os.path.basename(f): renewal_only(strip_comments_c(read(f))) for f in files}
    pats = {f: ra_pattern(f) for f in fields}
    out = {f: [] for f in fields}
    for fname, text in texts.items():
        lines = text.split("\n")
        for field, pat in pats.items():
            if pat is None:
                continue
            rx = re.compile(pat)
            key = field.split(".")[-1]
            for no, line in enumerate(lines, 1):
                if key not in line:
                    continue
                if fname == "pc.cpp" and any(s <= no <= e for s, e in skip_ranges):
                    continue
                for m in rx.finditer(line):
                    if is_write(line[m.end():], line[:m.start()]):
                        continue
                    if re.search(r"\b(?:memset|clear)\b", line):
                        continue
                    out[field].append((fname, no))
                    break
    return out


# ---------------------------------------------------------------- ro_server
def strip_comments_cs(text):
    def blank(m):
        return re.sub(r"[^\n]", " ", m.group(0))
    text = re.sub(r"/\*.*?\*/", blank, text, flags=re.S)
    text = re.sub(r'\$?"(?:\\.|[^"\\\n])*"', blank, text)
    return re.sub(r"//[^\n]*", blank, text)


def port_field_refs(code):
    fields = []
    for m in re.finditer(r"\b(sd|status)\.(?:(RightWeapon|LeftWeapon|Rhw|Lhw)\.(\w+)|(\w+))", code):
        owner, a, b = m.group(1), m.group(2) or m.group(4), m.group(3)
        if owner == "status":
            key = "status." + a
        elif a in ("RightWeapon", "LeftWeapon") and b:
            key = "Weapon." + b
        else:
            key = a
        if key in ("LrFlag", "Unknown", "Weapon.Atk", "CurrentItem") or key.startswith("status.Rhw") or key.startswith("status.Lhw"):
            if not key.startswith("status."):
                continue
        after = code[m.end():m.end() + 40]
        before = code[max(0, m.start() - 60):m.start()]
        if not is_write(after, before) and not re.search(r"\bDefer\s*\(\s*$", before):
            continue
        if key not in fields:
            fields.append(key)
    if re.search(r"\bDefer\s*\(\s*sd\b", code) and "Deferred" not in fields:
        fields.append("Deferred")
    return fields


def port_cases():
    """{(arity, SP_X): {"fields": [...], "line": n}} from BonusPort.cs."""
    text = strip_comments_cs(read(BONUS_PORT))
    out = {}
    for arity, name in enumerate(PORT_FUNCS, 1):
        m = re.search(rf"public static bool {name}\(", text)
        start = text.count("\n", 0, m.start())
        lines = text.split("\n")
        depth, seen, end = 0, False, start
        for i in range(start, len(lines)):
            depth += lines[i].count("{") - lines[i].count("}")
            seen = seen or "{" in lines[i]
            if seen and depth == 0:
                end = i
                break
        body = "\n".join(lines[start:end + 1])
        for names, block, off in split_cases(body, r"SpType\."):
            fields = port_field_refs(block)
            for sp in names:
                out[(arity, sp)] = {"fields": fields, "line": start + off + 1}
    return out


def cs_sources():
    for base, dirs, files in os.walk(SRC):
        dirs[:] = [d for d in dirs if d not in ("obj", "bin")]
        for f in files:
            if f.endswith(".cs") and not f.endswith(".g.cs"):
                path = os.path.join(base, f)
                yield os.path.relpath(path, ROOT).replace("\\", "/"), strip_comments_cs(read(path))


def ambiguous_names(files):
    """BonusState field names that other types also declare (Hp, Sp ...): their reads need a bonus-looking receiver."""
    names = set()
    for path, text in files:
        if path.endswith("Status/BonusPort.cs") or path.endswith(BONUS_STATE_SUFFIX):
            continue
        for m in re.finditer(r"\b(?:public|internal|private)\s+(?:readonly\s+|static\s+)*[\w<>\[\],?() ]+?\s+(\w+)\s*(?:[;={]|,\s*\w)", text):
            names.add(m.group(1))
        for m in re.finditer(r"\b(?:public|internal|private)\s+(?:readonly\s+)?(?:int|bool|long|short|byte)\s+([\w, ]+);", text):
            for n in m.group(1).split(","):
                names.add(n.strip())
    return names


def port_pattern(field, ambiguous):
    if field.startswith("status."):
        return None
    name = field.split(".")[-1]
    # a method call with the same name (BardSkills.DelayRate(...)) is not a read of the field
    if field == "Deferred" or name in ambiguous:
        return rf"(?:\b(?:b|sb|tb|bs|sd|tsd|ssd|bonus|Bonus|tbonus|sbonus)\??|BonusOf\([^()]*\))\.{name}\b(?!\s*\()"
    return rf"\.{name}\b(?!\s*\()"


def port_reads(fields):
    files = list(cs_sources())
    amb = ambiguous_names(files)
    out = {f: [] for f in fields}
    for field in fields:
        pat = port_pattern(field, amb)
        if pat is None:
            continue
        rx = re.compile(pat)
        key = field.split(".")[-1]
        for path, text in files:
            if path.endswith("Status/BonusPort.cs") or path.endswith(BONUS_STATE_SUFFIX) or key not in text:
                continue
            for no, line in enumerate(text.split("\n"), 1):
                if key not in line:
                    continue
                for m in rx.finditer(line):
                    if is_write(line[m.end():], line[:m.start()]):
                        continue
                    out[field].append((path.split("/")[-1], no))
                    break
    return out


# ---------------------------------------------------------------- usage
def twro_ids():
    if not os.path.exists(TWRO_ITEMS):
        return None
    data = json.load(open(TWRO_ITEMS, encoding="utf-8"))
    return {it["id"] for it in data.get("items", [])}


def item_scripts():
    """[(item id, script text)] of the Script fields in item_db_*.yml, and [(item ids, script)] of item_combos.yml."""
    items = []
    for path in ITEM_DBS:
        cur, in_script, buf = None, False, []
        for line in read(path).split("\n"):
            m = re.match(r"  - Id: (\d+)", line)
            if m:
                if cur is not None and buf:
                    items.append((cur, "\n".join(buf)))
                cur, in_script, buf = int(m.group(1)), False, []
                continue
            if re.match(r"    Script: \|", line):
                in_script = True
                continue
            if in_script:
                if line.startswith("      ") or not line.strip():
                    buf.append(line)
                else:
                    in_script = False
        if cur is not None and buf:
            items.append((cur, "\n".join(buf)))
    combos = []
    if os.path.exists(COMBOS):
        text = read(COMBOS)
        for block in re.split(r"\n  - Combos:", text)[1:]:
            ids_names = re.findall(r"^\s+- (\w+)\s*$", block.split("Script:")[0], re.M)
            m = re.search(r"Script: \|\n((?:      .*\n?|\s*\n)*)", block)
            if m:
                combos.append((ids_names, m.group(1)))
    return items, combos


def usage_counts(names):
    """{(arity, bName): count of twRO items using it}; autobonus counts under (0, 'autobonus') etc."""
    tw = twro_ids()
    items, combos = item_scripts()
    aegis = {}
    for path in ITEM_DBS:
        for m in re.finditer(r"  - Id: (\d+)\n    AegisName: (\S+)", read(path)):
            aegis[m.group(2)] = int(m.group(1))
    counts = {}
    rx = re.compile(r"\b(bonus[2-5]?|autobonus[23]?)\b\s*(b\w+)?")

    def add(script):
        seen = set()
        for m in rx.finditer(script):
            cmd, b = m.group(1), m.group(2)
            if cmd.startswith("autobonus"):
                key = (0, cmd)
            elif b:
                key = (1 if cmd == "bonus" else int(cmd[-1]), b)
            else:
                continue
            if key not in seen:
                seen.add(key)
                counts[key] = counts.get(key, 0) + 1

    n_items = 0
    for iid, script in items:
        if tw is None or iid in tw:
            n_items += 1
            add(script)
    for names_, script in combos:
        ids = [aegis.get(n) for n in names_]
        if tw is None or any(i in tw for i in ids if i):
            add(script)
    return counts, tw is not None, n_items


# ---------------------------------------------------------------- report
READPARAM_CS = "PlayerParamsPort.cs"
_READPARAM = None


def in_readparam(loc):
    """Whether a rathena read (file, line) is inside pc_readparam, which only hands the value to a script."""
    global _READPARAM
    if _READPARAM is None:
        text = renewal_only(strip_comments_c(read(PC_CPP)))
        m = re.search(r"^int64\s+pc_readparam\s*\(", text, re.M)
        _READPARAM = (0, -1)
        if m:
            lines = text.split("\n")
            start = text.count("\n", 0, m.start())
            depth, seen = 0, False
            for i in range(start, len(lines)):
                depth += lines[i].count("{") - lines[i].count("}")
                seen = seen or "{" in lines[i]
                if seen and depth == 0:
                    _READPARAM = (start + 1, i + 1)
                    break
    return loc[0] == "pc.cpp" and _READPARAM[0] <= loc[1] <= _READPARAM[1]


def rows():
    names = bonus_names()
    ra, skip = rathena_cases()
    port = port_cases()
    ra_fields = sorted({f for v in ra.values() for f in v["fields"]})
    ra_read = rathena_reads(ra_fields, skip)
    port_fields = sorted({f for v in port.values() for f in v["fields"]})
    port_read = port_reads(port_fields)
    counts, tw, _ = usage_counts(names)
    out = []
    for (arity, sp) in sorted(set(ra) | set(port), key=lambda k: (k[0], k[1])):
        r = ra.get((arity, sp))
        p = port.get((arity, sp))
        bname = names.get(sp, sp)
        rfields = r["fields"] if r else []
        pfields = p["fields"] if p else []
        ra_unread = {norm(f) for f in rfields if not f.startswith("status.") and not ra_read.get(f)}
        moot = [f for f in pfields if not f.startswith("status.") and norm(f) in ra_unread]
        status_only = bool(pfields) and all(f.startswith("status.") or f in moot for f in pfields)
        if p is None:
            status = "missing"
        elif not pfields:
            status = "unread"
        elif status_only:
            status = "read"
        else:
            readable = [f for f in pfields if f not in moot]
            # a read in readparam (pc_readparam / PlayerParamsPort.cs) only counts when rathena reads the bonus nowhere else
            ra_elsewhere = any(not in_readparam(loc) for f in rfields for loc in ra_read.get(f, []))
            hit = [f for f in readable if f.startswith("status.")
                   or any(not (ra_elsewhere and loc[0] == READPARAM_CS) for loc in port_read.get(f, []))]
            status = "read" if len(hit) == len(readable) else ("partial" if hit else "unread")
        ra_locs = []
        for f in rfields:
            ra_locs += ra_read.get(f, [])
        hit_set = set(hit) if p is not None and pfields and not status_only else set(pfields)
        out.append({
            "arity": arity, "sp": sp, "name": bname, "status": status,
            "uses": counts.get((arity, bname), 0),
            "rathenaLine": r["line"] if r else None, "rathenaFields": rfields,
            "rathenaReads": summarize(ra_locs),
            "portLine": p["line"] if p else None, "portFields": pfields,
            "portReads": {f: summarize(port_read.get(f, [])) for f in pfields},
            "portUnread": [f for f in pfields if not f.startswith("status.") and f not in moot and f not in hit_set],
            "moot": moot,
        })
    autob = {k[1]: v for k, v in counts.items() if k[0] == 0}
    return out, autob, tw


def norm(field):
    """Field name without owner, case and underscores: indexed_bonus.magic_addrace and MagicAddRace both give magicaddrace."""
    return field.split(".")[-1].replace("_", "").lower()


def summarize(locs, per_file=4):
    files = {}
    for f, n in locs:
        files.setdefault(f, [])
        if n not in files[f]:
            files[f].append(n)
    order = sorted(files, key=lambda f: (MAIN_FILES.index(f) if f in MAIN_FILES else 99, f))
    return [(f, files[f][:per_file], len(files[f])) for f in order]


def summary(rs):
    s = {"bonuses": len(rs)}
    for k in ("read", "partial", "unread", "missing"):
        s[k] = sum(r["status"] == k for r in rs)
    s["usesRead"] = sum(r["uses"] for r in rs if r["status"] == "read")
    s["usesAll"] = sum(r["uses"] for r in rs)
    return s


def fmt_locs(locs, limit=4):
    parts = []
    for f, lines, total in locs[:limit]:
        more = f" +{total - len(lines)}" if total > len(lines) else ""
        parts.append(f"{f}:{','.join(map(str, lines))}{more}")
    if len(locs) > limit:
        parts.append(f"另 {len(locs) - limit} 檔")
    return "<br>".join(parts) if parts else "—"


def markdown(rs, autob, tw):
    s = summary(rs)
    pct = round(100 * s["usesRead"] / s["usesAll"], 1) if s["usesAll"] else 0
    src = "twRO 的物品（`build/appearance_db.json`，由 `iteminfo_new.lub` 產生）" if tw else "全部物品（找不到 `build/appearance_db.json`，沒過濾 twRO）"
    md = ["# 425 ro_server 物品加成（bonus）涵蓋表", "",
          "> 由 `ro_server/tools/gate/bonus_coverage.py` 產生，不要手改；改了程式就重跑一次。G-S4 閘門會讀同一份結果，`read` 數只能升不能降（`ro_server/tools/gate/baseline.json` 的 `bonusCoverage`）。",
          "",
          f"rathena 的 `pc_bonus`～`pc_bonus5`（`upstream/rathena/src/map/pc.cpp`）加上 ro_server 的 `BonusPort.cs` 共 {s['bonuses']} 種加成："
          f"read {s['read']}、partial {s['partial']}、unread {s['unread']}、missing {s['missing']}。"
          f"以使用次數算，{src}的加成裡有 {pct}% 是 read（{s['usesRead']}／{s['usesAll']}）。",
          "",
          "判定方式：",
          "",
          "- **read**：`BonusPort.cs` 有處理，寫入的每個欄位在 `BonusPort.cs` 以外都有地方讀。",
          "- **partial**：只有部分欄位有人讀。",
          "- **unread**：有解析，但寫入的欄位沒有人讀，裝備上了也沒作用。",
          "- **missing**：rathena 有處理，`BonusPort.cs` 沒有對應的 case。",
          "",
          "判定只看原始碼文字：欄位後面接 `=`、`+=`、`|=`、`.Add(` 之類算寫入，其他出現的地方都算讀取。讀的地方不一定是正確的公式位置，"
          "所以「read」只代表有人用，細節要對照兩邊列出的位置。`status.*` 欄位是直接改能力值（例如 `bStr`、`bDef`），不另外檢查。"
          "`Deferred` 是 autospell、addeff 類：`BonusPort.cs` 先把參數存起來，`Skills/ItemAutoEffects.cs` 再照 rathena 的 helper 整理成清單來用。"
          "只在 `PlayerParamsPort.cs`（`readparam`）讀到的欄位，如果 rathena 在 `pc_readparam` 以外也會讀，就不算 read。",
          "",
          "「物品數」是 rathena `db/re/item_db_*.yml` 的 `Script` 與 `item_combos.yml` 中用到這個加成的物品或套裝數，"
          f"只算 {src}。表格依物品數排序。",
          ""]
    if autob:
        md += ["`autobonus` 類指令不是 `pc_bonus`，另外列出使用數：" + "、".join(f"`{k}` {v}" for k, v in sorted(autob.items())) + "。", ""]
    md += ["| 加成 | 物品數 | 狀態 | rathena case | rathena 讀取位置 | ro_server 欄位 | ro_server 讀取位置 |",
           "| --- | --- | --- | --- | --- | --- | --- |"]
    for r in sorted(rs, key=lambda r: (-r["uses"], r["arity"], r["name"])):
        cmd = "bonus" if r["arity"] == 1 else f"bonus{r['arity']}"
        fields = ", ".join(f"`{f}`" if f in r["portUnread"] else (f + "（rathena 也沒讀）" if f in r["moot"] else f)
                           for f in r["portFields"]) or "—"
        preads = []
        for f, locs in r["portReads"].items():
            if locs:
                preads.append(fmt_locs(locs, 3))
        rline = f"pc.cpp:{r['rathenaLine']}" if r["rathenaLine"] else "—"
        md.append(f"| `{cmd} {r['name']}` | {r['uses']} | {r['status']} | {rline} | {fmt_locs(r['rathenaReads'])} | {fields} | "
                  f"{'<br>'.join(preads) if preads else '—'} |")
    md += ["", "ro_server 欄位加了程式碼格式的，表示沒有人讀。讀取位置是「檔名:行號」，同一檔超過 4 處時只列前 4 處並標出其餘數量。", ""]
    return "\n".join(md)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--check", action="store_true")
    ap.add_argument("--json")
    args = ap.parse_args()
    rs, autob, tw = rows()
    text = markdown(rs, autob, tw)
    s = summary(rs)
    if args.json:
        with open(args.json, "w", encoding="utf-8") as f:
            json.dump({"summary": s, "bonuses": rs, "autobonus": autob, "at": datetime.datetime.now().isoformat(timespec="seconds")},
                      f, indent=1, default=list)
    line = f"{s['bonuses']} bonuses: read {s['read']}, partial {s['partial']}, unread {s['unread']}, missing {s['missing']}; uses read {s['usesRead']}/{s['usesAll']}"
    current = open(DOC, encoding="utf-8").read() if os.path.exists(DOC) else None
    if args.check:
        stale = current != text
        print(line + ("; docs/4-status/42-coverage/425-server-item-bonus-coverage.md is out of date" if stale else ""))
        return 1 if stale else 0
    with open(DOC, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    print(line + "; wrote docs/4-status/42-coverage/425-server-item-bonus-coverage.md")
    return 0


if __name__ == "__main__":
    sys.exit(main())
