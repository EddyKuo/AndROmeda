#!/usr/bin/env python3
"""Builds map_npcs.tsv: every NPC and warp the server loads, per map, for
ro_client's minimap (docs/3-features/33-ui/335-minimap-markers.md).

The server only sends the units within sight, so the minimap gets the rest
from the NPC scripts the server reads. The file list is built the way the
servers build it:

* ro_server (ro_server/src/RoServer.Scripting/ScriptCheck.cs Load,
  Rathena/NpcFileList.cs AddImport): every *.conf under <import>/npc, read like
  scripts_main.conf with paths relative to <import>, then the *.txt files in
  <import>/npc not listed yet; then npc/re/scripts_main.conf of rathena.
* rathena (src/map/map.cpp map_reloadnpc_sub, npc.cpp npc_addsrcfile /
  npc_delsrcfile): "npc:", "delnpc:" and "import:" lines; the docker rathena
  reads server/npc/ro_client_test.txt through conf/import/map_conf.txt
  (server/conf/map_conf.txt), the same file ro_server's import conf names.

Each top-level line of a file is split like rathena npc_parsesrcfile
(<w1> TAB <w2> TAB <w3> TAB <w4>) with comments and script bodies skipped:

* script, shop, cashshop, itemshop, pointshop, marketshop on a map: an NPC
  with its sprite (npc_parseview: a number or a constant of src/map/npc.hpp
  enum e_job_types without "JT_", script_constants.hpp export_constant_npc).
* duplicate(<source>): the source's kind (npc_parse_duplicate), its own cell
  and sprite; a duplicated warp leads where the source leads.
* warp / warp2: a warp portal (npc_parse_warp, class JT_WARPNPC 45) and its
  destination.
* A script NPC with sprite 45 (WARPNPC) is a warp too; its destination is the
  first `warp "<map>",<x>,<y>` in its body, when there is one.
* A script that hides itself in OnInit (disablenpc / hideonnpc) is left out
  with its duplicates (starts_hidden; inference: an event may show it later).
* boss_monster: the map's boss (map_getmob_boss looks for the boss_monster
  spawn; clif_bossmapinfo sends md->db->jname), with its mob_db name, so the
  client can find the class for the Convex Mirror message.

Floating NPCs ("-") and classes the client draws nothing for (JT_FAKENPC -1,
JT_HIDDEN_NPC 111, JT_HIDDEN_WARP_NPC 139, 2337, JT_INVISIBLE 32767;
ro_client/src/world/invisible_units.hpp) are left out.

Output lines (tab separated; names as the script bytes, Latin-1 round trip,
so CP949 and UTF-8 names stay what the server sends):

    npc   <map> <x> <y> <class> <name>                  (name without "::unique")
    warp  <map> <x> <y> <to map> <to x> <to y> <name> <rx> <ry>   (to map empty: unknown; it takes away
          whoever comes within rx, ry cells: npc_parse_warp xs, ys, and those of a script NPC)
    boss  <map> <class> <mob_db name>

usage: build_map_npcs.py --rathena upstream/rathena --import ro_server/data/import
       --out build/map_npcs.tsv
"""

from __future__ import annotations

import argparse
import os
import re
import sys

LATIN1 = "latin-1"
SKIP_CLASSES = {-1, 111, 139, 2337, 32767}
WARP_CLASS = 45
SHOPS = {"shop", "cashshop", "itemshop", "pointshop", "marketshop"}


# ---- file list (map_reloadnpc_sub) ---------------------------------------

def conf_lines(path: str):
    """(w1, w2) of a conf file: "//" starts a comment, "w1: w2" (map_config_read)."""
    with open(path, encoding=LATIN1) as f:
        for raw in f:
            line = raw.split("//", 1)[0]
            if ":" not in line:
                continue
            w1, w2 = line.split(":", 1)
            w2 = w2.strip(" \t\r\n").split("\t", 1)[0].rstrip(" ")
            if w1 and w2:
                yield w1.strip(), w2


class FileList:
    def __init__(self, rathena: str):
        self.rathena = rathena
        self.files: list[tuple[str, str]] = []  # (path as written, full path)

    def add(self, name: str, base: str) -> None:
        if name.lower() == "clear":
            self.files.clear()
            return
        full = os.path.normpath(os.path.join(base, name))
        if os.path.isfile(full) and all(p != name for p, _ in self.files):
            self.files.append((name, full))

    def remove(self, name: str) -> None:
        if name.lower() == "all":
            self.files.clear()
        else:
            self.files = [(p, f) for p, f in self.files if p != name]

    def read_conf(self, conf: str, base: str | None = None, depth: int = 0) -> None:
        base = base or self.rathena
        path = os.path.join(base, conf)
        if depth > 32 or not os.path.isfile(path):
            return
        for w1, w2 in conf_lines(path):
            key = w1.lower()
            if key == "npc":
                self.add(w2, base)
            elif key == "delnpc":
                self.remove(w2)
            elif key == "import":
                self.read_conf(w2, base, depth + 1)

    def add_import(self, import_root: str) -> None:
        folder = os.path.join(import_root, "npc")
        if not os.path.isdir(folder):
            return
        found = []
        for root, _dirs, names in os.walk(folder):
            found += [os.path.join(root, n) for n in names]
        rel = sorted(os.path.relpath(p, import_root).replace("\\", "/") for p in found)
        for conf in (r for r in rel if r.endswith(".conf")):
            self.read_conf(conf, import_root)
        known = {os.path.normcase(f) for _, f in self.files}
        for txt in (r for r in rel if r.endswith(".txt")):
            if os.path.normcase(os.path.normpath(os.path.join(import_root, txt))) not in known:
                self.add(txt, import_root)


def npc_files(rathena: str, import_root: str | None) -> list[str]:
    files = FileList(rathena)
    if import_root:
        files.add_import(import_root)
    files.read_conf("npc/re/scripts_main.conf")
    return [full for _, full in files.files]


# ---- top-level lines (npc_parsesrcfile) ----------------------------------

def strip_comments(line: str, state: list[bool]) -> str:
    out = []
    in_str = False
    i = 0
    while i < len(line):
        c = line[i]
        if state[0]:
            if c == "*" and line[i + 1:i + 2] == "/":
                state[0] = False
                i += 1
            i += 1
            continue
        if c == '"' and (i == 0 or line[i - 1] != "\\"):
            in_str = not in_str
        if not in_str and c == "/" and i + 1 < len(line):
            if line[i + 1] == "/":
                break
            if line[i + 1] == "*":
                state[0] = True
                i += 2
                continue
        out.append(c)
        i += 1
    return "".join(out)


def braces(text: str) -> int:
    depth = 0
    in_str = False
    for i, c in enumerate(text):
        if c == '"' and (i == 0 or text[i - 1] != "\\"):
            in_str = not in_str
        elif not in_str and c == "{":
            depth += 1
        elif not in_str and c == "}":
            depth -= 1
    return depth


def top_level(text: str):
    """(w1, w2, w3, w4, body) of each top-level line; body is the script text
    for script / function lines (up to the closing brace), else ""."""
    state = [False]
    depth = 0
    current = None
    for raw in text.replace("\r", "").split("\n"):
        line = strip_comments(raw, state)
        if depth > 0:
            current[4].append(line)
            depth += braces(line)
            if depth <= 0:
                w = current
                yield w[0], w[1], w[2], w[3], "\n".join(w[4])
                current = None
            continue
        words = line.split("\t")
        if len(words) < 3 or not words[0] or words[0][0].isspace():
            continue
        w1, w2, w3 = words[0], words[1], words[2]
        w4 = "\t".join(words[3:]) if len(words) > 3 else ""
        if "script" in w2.lower() or w2.lower() == "function":
            depth = max(0, braces(line))
            if depth > 0:
                current = [w1, w2, w3, w4, [w4]]
                continue
        yield w1, w2, w3, w4, ""


# ---- values ----------------------------------------------------------------

def npc_constants(rathena: str) -> dict[str, int]:
    """enum e_job_types of src/map/npc.hpp: "4_M_KAFRA" -> 116 (export_constant_npc drops "JT_")."""
    with open(os.path.join(rathena, "src", "map", "npc.hpp"), encoding="utf-8", errors="replace") as f:
        source = f.read()
    body = source[source.index("enum e_job_types"):]
    body = body[body.index("{") + 1:body.index("};")]
    values: dict[str, int] = {}
    value = -1
    for line in body.split("\n"):
        line = line.split("//", 1)[0].strip().rstrip(",").strip()
        m = re.match(r"(\w+)\s*(?:=\s*(-?\w+))?$", line)
        if not m:
            continue
        if m.group(2) is not None:
            given = m.group(2)
            value = int(given, 0) if re.match(r"-?\d", given) else values[given]
        else:
            value += 1
        values[m.group(1)] = value
    return {name[3:] if name.startswith("JT_") else name: v for name, v in values.items()}


def view(sprite: str, constants: dict[str, int]) -> int | None:
    """npc_parseview: the first field of w4 as a number or a constant."""
    word = sprite.split(",", 1)[0].strip().rstrip("{").strip()
    if re.fullmatch(r"-?\d+", word):
        return int(word)
    return constants.get(word, constants.get(word.removeprefix("JT_")))


def placement(w1: str):
    """<map>,<x>,<y>[,<dir>] -> (map, x, y), or None (floating "-")."""
    parts = w1.split(",")
    if len(parts) < 3 or parts[0] == "-":
        return None
    try:
        return parts[0], int(parts[1]), int(parts[2])
    except ValueError:
        return None


def reach(kind: str, w4: str) -> tuple[int, int]:
    """How far round it a warp takes one away. Without a trigger area it has to be clicked: only its own cell."""
    fields = [field.strip().rstrip("{").strip() for field in w4.split(",")]
    at = 0 if kind in ("warp", "warp2") else 1  # a script: <sprite>,<xs>,<ys>,{
    if len(fields) >= at + 2 and fields[at].isdigit() and fields[at + 1].isdigit():
        return int(fields[at]), int(fields[at + 1])
    return 0, 0


def split_name(w3: str) -> tuple[str, str]:
    """npc_parsename: (name, unique name); the unique name is what duplicate() looks up."""
    if "::" in w3:
        name, unique = w3.split("::", 1)
        return name, unique
    return w3, w3


def starts_hidden(body: str, unique: str) -> bool:
    """Whether the script hides itself in OnInit (disablenpc / hideonnpc with no
    name, strnpcinfo(0) or (3), or its own name) before the first "end;". Its
    duplicates run the same OnInit (npc_parse_duplicate copies the script), so
    they start hidden too. Inference: a later event may show it again, which
    the list cannot know."""
    start = body.find("OnInit:")
    if start < 0:
        return False
    end = body.find("end;", start)
    part = body[start:end if end >= 0 else start + 600]
    own = r'(?:strnpcinfo\s*\(\s*[03]\s*\)|"' + re.escape(unique) + r'")'
    return re.search(r"\b(?:disablenpc|hideonnpc)\s*(?:;|\(?\s*" + own + ")", part) is not None


WARP_CALL = re.compile(r'\bwarp\s*\(?\s*"([^"]+)"\s*,\s*(\d+)\s*,\s*(\d+)')


def mob_names(rathena: str, ids: set[int]) -> dict[int, str]:
    """mob_db.yml JapaneseName, else Name (mob.cpp: jname defaults to name) for ids."""
    names: dict[int, str] = {}
    path = os.path.join(rathena, "db", "re", "mob_db.yml")
    if not ids or not os.path.isfile(path):
        return names
    current = None
    english = japanese = None

    def flush():
        if current in ids:
            names[current] = japanese or english or ""

    with open(path, encoding=LATIN1) as f:
        for line in f:
            m = re.match(r"^\s+- Id:\s*(\d+)", line)
            if m:
                flush()
                current, english, japanese = int(m.group(1)), None, None
                continue
            m = re.match(r"^\s+(Name|JapaneseName):\s*(.*?)\s*$", line)
            if m and current is not None:
                value = m.group(2)
                if len(value) >= 2 and value[0] == value[-1] and value[0] in "\"'":
                    value = value[1:-1]
                if m.group(1) == "Name" and english is None:
                    english = value
                elif m.group(1) == "JapaneseName" and japanese is None:
                    japanese = value
        flush()
    return names


# ---- the list ------------------------------------------------------------

def collect(files: list[str], constants: dict[str, int]):
    """npc / warp / boss rows (tuples) from the script files, in load order."""
    npcs: list[tuple] = []
    warps: list[tuple] = []
    bosses: list[tuple[str, int]] = []
    sources: dict[str, dict] = {}  # unique name -> {"kind": "npc"|"warp", "to": (map, x, y)}
    for path in files:
        with open(path, encoding=LATIN1) as f:
            text = f.read()
        for w1, w2, w3, w4, body in top_level(text):
            kind = w2.strip().lower()
            if kind in ("monster", "boss_monster"):
                if kind == "boss_monster":
                    m = re.match(r"\s*(\d+)", w4)
                    where = w1.split(",")[0]
                    if m and where:
                        bosses.append((where, int(m.group(1))))
                continue
            name, unique = split_name(w3)
            place = placement(w1)
            if kind in ("warp", "warp2"):
                fields = w4.split(",")
                to = (fields[2].strip(), int(fields[3]), int(fields[4])) if len(fields) >= 5 and \
                    fields[3].strip().isdigit() and fields[4].strip().isdigit() else ("", 0, 0)
                sources[unique] = {"kind": "warp", "to": to, "reach": reach(kind, w4)}
                if place:
                    warps.append((*place, *to, name, *reach(kind, w4)))
                continue
            if kind == "script" or kind in SHOPS:
                cls = view(w4, constants)
                to = ("", 0, 0)
                if cls == WARP_CLASS and body:
                    m = WARP_CALL.search(body)
                    if m:
                        to = (m.group(1), int(m.group(2)), int(m.group(3)))
                hidden = bool(body) and starts_hidden(body, unique)
                sources[unique] = {"kind": "warp" if cls == WARP_CLASS else "npc", "to": to, "hidden": hidden}
                if place is None or cls is None or cls in SKIP_CLASSES or hidden:
                    continue
                if cls == WARP_CLASS:
                    warps.append((*place, *to, name, *reach(kind, w4)))
                else:
                    npcs.append((*place, cls, name))
                continue
            if kind.startswith("duplicate(") and kind.endswith(")"):
                source = sources.get(w2.strip()[10:-1])
                if place is None or source is None:
                    continue
                if source["kind"] == "warp":
                    own = reach("warp", w4) if source.get("reach") else reach(kind, w4)
                    warps.append((*place, *source["to"], name, *(own if any(own) else source.get("reach", own))))
                    sources[unique] = source
                    continue
                cls = view(w4, constants)
                hidden = source.get("hidden", False)
                sources[unique] = {"kind": "warp" if cls == WARP_CLASS else "npc", "to": source["to"],
                                   "hidden": hidden}
                if cls is None or cls in SKIP_CLASSES or hidden:
                    continue
                if cls == WARP_CLASS:
                    warps.append((*place, *source["to"], name, *reach(kind, w4)))
                else:
                    npcs.append((*place, cls, name))
    return npcs, warps, bosses


def clean(text: str) -> str:
    return text.replace("\t", " ").replace("\r", "").replace("\n", " ")


def rows(npcs, warps, bosses, boss_names: dict[int, str]) -> list[str]:
    out = [f"npc\t{m}\t{x}\t{y}\t{cls}\t{clean(name)}" for m, x, y, cls, name in npcs]
    out += [
        f"warp\t{m}\t{x}\t{y}\t{to}\t{tx}\t{ty}\t{clean(name)}\t{rx}\t{ry}"
        for m, x, y, to, tx, ty, name, rx, ry in warps
    ]
    seen = set()
    for m, cls in bosses:
        if (m, cls) not in seen:
            seen.add((m, cls))
            out.append(f"boss\t{m}\t{cls}\t{clean(boss_names.get(cls, ''))}")
    return out


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--rathena", required=True, help="rathena checkout (npc/, db/, src/map/npc.hpp)")
    ap.add_argument("--import", dest="import_root", help="ro_server/data/import (ro_server's own NPC confs)")
    ap.add_argument("--out", required=True)
    args = ap.parse_args()

    files = npc_files(args.rathena, args.import_root)
    if not files:
        sys.exit(f"no NPC files under {args.rathena} (npc/re/scripts_main.conf)")
    npcs, warps, bosses = collect(files, npc_constants(args.rathena))
    lines = rows(npcs, warps, bosses, mob_names(args.rathena, {cls for _, cls in bosses}))
    os.makedirs(os.path.dirname(os.path.abspath(args.out)) or ".", exist_ok=True)
    with open(args.out, "w", encoding=LATIN1, newline="\n") as f:
        f.write("\n".join(lines) + "\n")
    known = sum(1 for w in warps if w[3])
    print(f"{args.out}: {len(files)} files, {len(npcs)} NPCs, {len(warps)} warps ({known} with a destination), "
          f"{len({b for b in bosses})} boss spawns", file=sys.stderr)
    return 0


if __name__ == "__main__":
    sys.exit(main())
