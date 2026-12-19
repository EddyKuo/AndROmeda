#!/usr/bin/env python3
"""Effect files the client asks for that the twRO archives do not hold
(clientfix C, docs/9-archive/93-logs/935-client-fixes-2026-12-12.md (C)).

The client builds each effect row's file path the way
ro_client/src/render/render_effects.cpp does (SPR: data/sprite/이팩트/<file>
.spr/.act; 3D spriteName: the same folder; absoluteSpriteName: as given;
CYLINDER: data/texture/effect/<textureName>.tga; 3D / 2D / QuadHorn:
data/texture/<file>; STR: data/texture/effect/<file>.str; RSM:
data/model/<file>.rsm) and checks it against the archive listings made by
`ro_grf_tool list` (case-insensitive, '\\' as '/'). For a missing sprite it
looks for the same file name in another data/sprite/ folder, which is what
the client's fallback (ro_client/src/effects/effect_sprite_path.hpp) tries.

  build/tools/Release/ro_grf_tool.exe list assets/twro/data.grf > OUT/list_data.txt   (also data0, event)
  python tools/testing/effect_paths_scan.py --db build/appearance_db.json \
      --list OUT/list_data.txt --list OUT/list_data0.txt --list OUT/list_event.txt --out OUT/effect_paths.tsv

Prints a summary; OUT lists every missing path with its effect IDs and the
counterpart found, if any.
"""
import argparse
import collections
import json
import os

EFFECT_DIR = "data/sprite/이팩트/"


def norm(path):
    return path.replace("\\", "/").lower()


def without_parent_steps(path):
    out = []
    for part in path.split("/"):
        if part == ".." and out:
            out.pop()
        else:
            out.append(part)
    return "/".join(out)


def row_paths(row):
    """The files the client reads for one row (render_effects.cpp)."""
    kind = row.get("type", "")
    paths = []
    if kind == "SPR" and row.get("file"):
        stem = without_parent_steps(EFFECT_DIR + row["file"])
        paths += [stem + ".spr", stem + ".act"]
    elif kind in ("3D", "2D"):
        if row.get("shadowTexture"):
            return []
        if row.get("absoluteSpriteName"):
            stem = without_parent_steps(row["absoluteSpriteName"])
            paths += [stem + ".spr", stem + ".act"]
        elif row.get("spriteName"):
            stem = without_parent_steps(EFFECT_DIR + row["spriteName"])
            paths += [stem + ".spr", stem + ".act"]
        elif row.get("file") and "%d" not in row["file"]:
            paths.append(without_parent_steps("data/texture/" + row["file"]))
    elif kind == "CYLINDER" and row.get("textureName"):
        paths.append(without_parent_steps("data/texture/effect/" + row["textureName"] + ".tga"))
    elif kind == "QuadHorn" and row.get("textureFile"):
        paths.append(without_parent_steps("data/texture/" + row["textureFile"]))
    elif kind == "STR" and row.get("file") and "%d" not in row["file"]:
        paths.append(without_parent_steps("data/texture/effect/" + row["file"] + ".str"))
    elif kind in ("RSM", "RSM2") and row.get("file"):
        paths.append("data/model/" + row["file"].replace("\\", "/") + ".rsm")
    return paths


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--db", required=True)
    parser.add_argument("--list", action="append", required=True)
    parser.add_argument("--out", required=True)
    args = parser.parse_args()
    have = set()
    by_name = collections.defaultdict(list)
    for listing in args.list:
        with open(listing, encoding="utf-8", errors="replace") as f:
            for line in f:
                path = norm(line.strip())
                if not path.startswith("data/"):
                    continue
                have.add(path)
                by_name[path.rsplit("/", 1)[-1]].append(path)
    with open(args.db, encoding="utf-8") as f:
        db = json.load(f)
    missing = collections.defaultdict(set)
    total = set()
    for effect in db["effects"]:
        for row in effect["rows"]:
            for path in row_paths(row):
                total.add(path)
                if norm(path) not in have:
                    missing[path].add(effect["id"])
    fixed = unresolved = 0
    with open(args.out, "w", encoding="utf-8", newline="") as out:
        out.write("path\teffects\tcounterpart\n")
        for path in sorted(missing):
            name = norm(path).rsplit("/", 1)[-1]
            counterpart = ""
            if norm(path).startswith("data/sprite/"):
                found = sorted(p for p in by_name.get(name, []) if p.startswith("data/sprite/"))
                counterpart = ",".join(found)
            fixed += bool(counterpart)
            unresolved += not counterpart
            out.write(f"{path}\t{','.join(sorted(missing[path], key=lambda x: (len(x), x)))}\t{counterpart}\n")
    print(f"{len(total)} effect files, {len(missing)} missing: {fixed} with a counterpart in another "
          f"data/sprite/ folder, {unresolved} without")


if __name__ == "__main__":
    main()
