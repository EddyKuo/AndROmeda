#!/usr/bin/env python3
"""Builds ui_partials.tsv for ro_client's item information window, map name
banner and Private Airship window (ro_client/src/windows/partials_db.hpp).

Sources (the tables roBrowserLegacy loads, src/DB/Bootstrap/DBLoadPlan.js):

* System/iteminfo_new.lub (tbl): identified / unidentified names, resource
  names, descriptions and slotCount (roBrowserLegacy src/DB/Items/
  ItemDatabase.js; UI/Components/ItemInfo/ItemInfo.js reads
  identifiedDescriptionName / unidentifiedDescriptionName and slotCount).
* System/mapInfo.lub (mapTbl): displayName, notifyEnter, signName
  (mainTitle / subTitle) and backgroundBmp (roBrowserLegacy src/DB/Map/
  MapDatabase.js AddMapDisplayName / AddMapSignName / AddMapBackgroundBmp,
  read by UI/Components/MapName/MapName.js).
* System/PrivateAirplane_True.lub (StartableMap, EndableMap, NeedItem;
  roBrowserLegacy src/DB/Map/MapLoaders.js loadPrivateAirship).
* data/metalprocessitemlist.txt in the GRF ("<item id>#", material lines,
  "#"; roBrowserLegacy DBLoadPlan.js loadTable(..., processitemlist), shown
  by UI/Components/MakeItemSelection/MakeItemSelection.js advance()).

twRO 2026 stores iteminfo_new.lub text as UTF-8 and the other lub files as
CP950; ro_lub_dump hands non-ASCII strings over as hex. Output lines (tab
separated, text fields with \\t, \\n and \\\\ escaped; description lines
joined with \\n):

    item     <id> <slots> <name> <resource> <description> <unid name> <unid resource> <unid description>
    map      <map> <notify enter 0|1> <background> <main title> <sub title> <display name>
    airship  start|end|item <map or item id>
    process  <item id> <material lines>

usage: build_ui_partials.py --lub-tool ro_lub_dump.exe --system assets/twro/System
       [--grf-tool ro_grf_tool.exe --grf data.grf] > ui_partials.tsv
(tool paths need to be absolute on Windows.)
"""

import argparse
import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path


def decode(value, codec="utf-8", fallback="cp950"):
    """A lub string: plain, or {"bytes_hex": ...} in codec (fallback when the
    bytes are not valid in codec; None for no fallback). twRO 2026
    iteminfo_new.lub is UTF-8, resource names included (17036 items break when
    those are read as CP949 only, checked 2026-12-08), so UTF-8 comes first
    and the legacy code page only catches older entries."""
    if isinstance(value, dict) and "bytes_hex" in value:
        raw = bytes.fromhex(value["bytes_hex"])
        try:
            return raw.decode(codec)
        except UnicodeDecodeError:
            return raw.decode(fallback or codec, "replace")
    if isinstance(value, float) and value.is_integer():
        return str(int(value))
    return "" if value is None else str(value)


def esc(value):
    return value.replace("\\", "\\\\").replace("\t", "\\t").replace("\r", "").replace("\n", "\\n")


def dump(tool, path):
    out = subprocess.run([tool, str(path)], capture_output=True, check=True)
    return json.loads(out.stdout.decode("utf-8"))


def lines_of(value):
    """A description: a Lua array of strings ([[1, s], [2, s], ...])."""
    if not isinstance(value, list):
        return ""
    rows = sorted(((k, v) for k, v in value if isinstance(k, (int, float))), key=lambda p: p[0])
    return "\n".join(decode(v) for _, v in rows)


def items(tool, system):
    table = dump(tool, system / "iteminfo_new.lub").get("tbl", [])
    out = []
    for key, fields in table:
        if not isinstance(key, (int, float)) or not isinstance(fields, list):
            continue
        f = dict(fields)
        slots = f.get("slotCount", 0)
        out.append("\t".join([
            "item", str(int(key)), str(int(slots) if isinstance(slots, (int, float)) else 0),
            esc(decode(f.get("identifiedDisplayName"))), esc(decode(f.get("identifiedResourceName"), "utf-8", "cp949")),
            esc(lines_of(f.get("identifiedDescriptionName"))),
            esc(decode(f.get("unidentifiedDisplayName"))), esc(decode(f.get("unidentifiedResourceName"), "utf-8", "cp949")),
            esc(lines_of(f.get("unidentifiedDescriptionName")))]))
    return out


def maps(tool, system):
    out = []
    for name, fields in dump(tool, system / "mapInfo.lub").get("mapTbl", []):
        if not isinstance(fields, list):
            continue
        f = dict(fields)
        sign = dict(f.get("signName") or [])
        out.append("\t".join([
            "map", esc(decode(name)), "1" if f.get("notifyEnter") is True else "0", esc(decode(f.get("backgroundBmp"))),
            esc(decode(sign.get("mainTitle"))), esc(decode(sign.get("subTitle"))), esc(decode(f.get("displayName")))]))
    return out


def airship(tool, system):
    path = system / "PrivateAirplane_True.lub"
    if not path.exists():
        return []
    data = dump(tool, path)
    out = []
    for key, kind in (("StartableMap", "start"), ("EndableMap", "end"), ("NeedItem", "item")):
        rows = sorted(((k, v) for k, v in data.get(key, []) if isinstance(k, (int, float))), key=lambda p: p[0])
        for _, v in rows:
            # NeedItem rows are {item id, AegisName}; the maps are plain names.
            if isinstance(v, list):
                v = dict(v).get(1.0, "")
            out.append("\t".join(["airship", kind, esc(decode(v))]))
    return out


def process_list(grf_tool, grf):
    """data/metalprocessitemlist.txt (CP950): "id#", lines, "#"."""
    with tempfile.TemporaryDirectory() as folder:
        target = Path(folder) / "metal.txt"
        subprocess.run([grf_tool, "extract", grf, "data/metalprocessitemlist.txt", str(target)],
                       capture_output=True, check=True)
        text = target.read_bytes().decode("cp950", "replace")
    out, item, rows = [], None, []
    for raw in text.splitlines():
        line = raw.strip()
        if item is None:
            if line.endswith("#") and line[:-1].isdigit():
                item, rows = line[:-1], []
        elif line == "#":
            out.append("\t".join(["process", item, esc("\n".join(rows))]))
            item = None
        else:
            rows.append(line)
    return out


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--lub-tool", type=os.path.abspath, required=True)
    parser.add_argument("--system", required=True, help="client System folder (iteminfo_new.lub, mapInfo.lub, ...)")
    parser.add_argument("--grf-tool", type=os.path.abspath, help="ro_grf_tool, for data/metalprocessitemlist.txt")
    parser.add_argument("--grf", help="GRF holding data/metalprocessitemlist.txt")
    args = parser.parse_args()
    system = Path(args.system)
    lines = items(args.lub_tool, system) + maps(args.lub_tool, system) + airship(args.lub_tool, system)
    if args.grf_tool and args.grf:
        lines += process_list(args.grf_tool, args.grf)
    sys.stdout.buffer.write(("\n".join(lines) + "\n").encode("utf-8"))
    counts = {}
    for line in lines:
        kind = line.split("\t", 1)[0]
        counts[kind] = counts.get(kind, 0) + 1
    print(" ".join(f"{k}={v}" for k, v in counts.items()), file=sys.stderr)


if __name__ == "__main__":
    os.environ.setdefault("PYTHONDONTWRITEBYTECODE", "1")
    main()
