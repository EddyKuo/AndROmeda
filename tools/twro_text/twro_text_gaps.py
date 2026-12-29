#!/usr/bin/env python3
"""List what the server can show in English that build/twro_text.tsv does not turn into Chinese.

Reads the NPC scripts rathena actually loads (npc/re/scripts_main.conf and
the files it imports, the way npc_parsesrcfile is fed by map-server's
npc: / import: lines, plus server/npc/*.txt mounted as npc/custom), and
compares them with the table the client loads (ro_client/src/locale/twro_text.cpp).

Gaps written to OUT_DIR (one TSV each):
  npc_names.tsv   visible NPCs (sprite not -1 / HIDDEN_* / FAKE_NPC) whose
                  map, x, y and visible name have no `npc` row
  mob_names.tsv   monsters the scripts spawn with no `mob` row
  talk.tsv        npctalk / unittalk / mapannounce / announce / areaannounce /
                  dispbottom / message / waitingroom strings (nothing
                  translates them yet; extract_npc_text.py only takes mes,
                  menus and F_Navi)
  empty.tsv       rows in tools/twro_text/tables/*.tsv whose Chinese is empty

usage: twro_text_gaps.py --rathena upstream/rathena --table build/twro_text.tsv
                         [--custom server/npc] --out build/twro_gaps
"""

from __future__ import annotations

import argparse
import glob
import os
import re
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import extract_npc_text as ex  # noqa: E402
import script_text  # noqa: E402
from collections import Counter, defaultdict

HERE = os.path.dirname(os.path.abspath(__file__))


def loaded_scripts(rathena: str, custom: str | None) -> list[str]:
    """npc: lines of npc/re/scripts_main.conf and its import: files, in order."""
    seen, out = set(), []

    def conf(rel: str):
        path = os.path.join(rathena, rel)
        if not os.path.exists(path) or rel in seen:
            return
        seen.add(rel)
        for line in open(path, encoding="utf-8", errors="replace"):
            line = line.split("//", 1)[0].strip()
            m = re.match(r"(npc|import|delnpc):\s*(\S+)", line)
            if not m:
                continue
            kind, target = m.groups()
            if kind == "import":
                conf(target)
            elif kind == "npc":
                full = os.path.join(rathena, target)
                if os.path.exists(full) and full not in out:
                    out.append(full)
            elif kind == "delnpc":
                full = os.path.join(rathena, target)
                if full in out:
                    out.remove(full)

    conf("npc/re/scripts_main.conf")
    if custom:
        out += sorted(glob.glob(os.path.join(custom, "*.txt")))
    return out


HEADER = re.compile(
    r"^([A-Za-z0-9_@\-]+),(\d+),(\d+)(?:,\d+)?\t(script(?:\([A-Z]+\))?|shop|cashshop|itemshop|pointshop|marketshop|duplicate\([^)]*\)|warp|warp2|monster|boss_monster|mapflag)\t([^\t]+)\t?(.*)$"
)
# No unit for the client (-1), or a warp, whose name it does not write. CLEAR_NPC (844), HIDDEN_NPC (111) and
# HIDDEN_WARP_NPC (139) are not here: they have no picture, but their names stand in the air (invisible_units.hpp shows_name).
HIDDEN_SPRITES = {"-1", "FAKE_NPC", "WARPNPC", "45"}
# Without a row the client writes no name for these (invisible_units.hpp helper_name): helper_names.tsv lists them, to look
# through for one a player should read.
NO_BODY = {"111", "139", "2337", "HIDDEN_NPC", "HIDDEN_WARP_NPC"}


def visible_name(name: str) -> str:
    # npc_parsename: "Shown#hidden" shows "Shown"; "::unique" is the script name.
    name = name.split("::", 1)[0]
    return name.split("#", 1)[0]


TALK = re.compile(
    r"\b(npctalk|unittalk|mapannounce|announce|areaannounce|dispbottom|message|waitingroom|showscript)\b\s*\(?\s*(.*)",
    re.S,
)
STRING = re.compile(r'"((?:[^"\\]|\\.)*)"')


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--rathena", required=True)
    ap.add_argument("--table", required=True)
    ap.add_argument("--custom")
    ap.add_argument("--dialogue", default=os.path.join(HERE, "tables"))
    ap.add_argument("--out", required=True)
    ap.add_argument("--mapnames", help="twRO data/mapnametable.txt as UTF-8, to split content on twRO's maps from the rest")
    args = ap.parse_args()
    os.makedirs(args.out, exist_ok=True)

    npc_rows, mob_rows, says, menus = set(), set(), set(), set()
    name_rows, chat_rows = set(), set()
    for line in open(args.table, encoding="utf-8"):
        c = line.rstrip("\n").split("\t")
        if c[0] == "npc" and len(c) >= 6:
            npc_rows.add((c[1], int(c[2]), int(c[3]), c[4]))
        elif c[0] == "mob":
            mob_rows.add(int(c[1]))
        elif c[0] == "say":
            says.add(c[1])
        elif c[0] == "menu":
            menus.add(c[1])
        elif c[0] == "name":
            name_rows.add(c[1])
        elif c[0] in ("talk", "sys"):
            chat_rows.add(c[1])
    # Rows left in English on purpose ({keep}) are not in the table but are done.
    for path in glob.glob(os.path.join(args.dialogue, "*.tsv")):
        for line in open(path, encoding="utf-8"):
            c = line.rstrip("\n").split("\t")
            if len(c) == 3 and c[2] == "{keep}":
                (name_rows if c[0] == "name" else chat_rows).add(c[1])
    # twRO's maps (data/mapnametable.txt): content on other maps is not in twRO.
    twro_maps = set()
    if args.mapnames and os.path.exists(args.mapnames):
        for line in open(args.mapnames, encoding="utf-8", errors="replace"):
            m = re.match(r"\s*([^#\s]+)\.rsw#", line)
            if m:
                twro_maps.add(m.group(1).lower())

    scripts = loaded_scripts(args.rathena, args.custom)
    names, helpers, mobs, talks = [], [], Counter(), []
    mob_where = defaultdict(set)
    for path in scripts:
        rel = os.path.relpath(path, os.path.dirname(args.rathena)).replace("\\", "/")
        text = script_text.read(path)
        for raw in text.splitlines():
            m = HEADER.match(raw.strip("\r"))
            if not m:
                continue
            mp, x, y, kind, name, rest = m.groups()
            if kind in ("monster", "boss_monster"):
                mid = re.match(r"\s*(\d+)", rest)
                if mid:
                    mobs[int(mid.group(1))] += 1
                    mob_where[int(mid.group(1))].add(mp)
                continue
            if kind in ("warp", "warp2", "mapflag"):
                continue
            sprite = rest.split(",", 1)[0].split("{", 1)[0].strip()
            if sprite in HIDDEN_SPRITES or not sprite:
                continue
            shown = visible_name(name)
            if not shown or not re.search(r"[A-Za-z]", shown):
                continue
            # ro_client looks a name up by map and cell, then by name alone.
            if (mp, int(x), int(y), shown) not in npc_rows and shown not in name_rows:
                (helpers if sprite in NO_BODY else names).append((mp, x, y, shown, sprite, rel))
        # npctalk / announce / ... text, as extract_npc_text.extract_talk
        # writes it, not yet in a talk / sys / say row.
        for _, s in ex.extract_talk(path):
            if s not in chat_rows and s not in says:
                talks.append(("talk", s, rel))

    for file, rows in (("npc_names.tsv", names), ("helper_names.tsv", helpers)):
        with open(os.path.join(args.out, file), "w", encoding="utf-8") as f:
            f.write("map\tx\ty\tname\tsprite\tscript\n")
            for r in rows:
                f.write("\t".join(map(str, r)) + "\n")
    with open(os.path.join(args.out, "mob_names.tsv"), "w", encoding="utf-8") as f:
        f.write("mob_id\tspawn_lines\tmaps\n")
        for mid, n in sorted(mobs.items()):
            if mid not in mob_rows:
                f.write(f"{mid}\t{n}\t{','.join(sorted(mob_where[mid]))}\n")
    uniq = {}
    for kind, s, rel in talks:
        uniq.setdefault((kind, s), rel)
    with open(os.path.join(args.out, "talk.tsv"), "w", encoding="utf-8") as f:
        f.write("command\ttext\tscript\n")
        for (kind, s), rel in uniq.items():
            f.write(f"{kind}\t{s}\t{rel}\n")
    empty = []
    for path in sorted(glob.glob(os.path.join(args.dialogue, "*.tsv"))):
        for i, line in enumerate(open(path, encoding="utf-8"), 1):
            c = line.rstrip("\n").split("\t")
            if len(c) == 3 and c[0] in ("say", "menu", "term", "talk", "sys", "name") and not c[2].strip():
                empty.append((os.path.basename(path), i, c[0], c[1]))
    with open(os.path.join(args.out, "empty.tsv"), "w", encoding="utf-8") as f:
        f.write("file\tline\tkind\tenglish\n")
        for r in empty:
            f.write("\t".join(map(str, r)) + "\n")

    def in_twro(mp):
        return not twro_maps or mp.lower() in twro_maps
    twro_names = [r for r in names if in_twro(r[0])]
    if twro_maps:
        print(f"twRO maps (mapnametable): {len(twro_maps)}")
        print(f"  NPCs without a Chinese name on twRO maps: {len(twro_names)} ({len({r[3] for r in twro_names})} names)")
    print(f"scripts loaded: {len(scripts)}")
    print(f"visible NPCs without a Chinese name: {len(names)} ({len({r[3] for r in names})} distinct names)")
    print(f"names of scripts' own helpers, not written: {len(helpers)} ({len({r[3] for r in helpers})} distinct names)")
    print(f"spawned monsters without a Chinese name: {sum(1 for m in mobs if m not in mob_rows)} of {len(mobs)}")
    print(f"npctalk/announce/... strings: {len(uniq)}")
    print(f"empty rows in tools/twro_text/tables: {len(empty)}")


if __name__ == "__main__":
    main()
