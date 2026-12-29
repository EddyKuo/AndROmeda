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

* data/luafiles514/lua files/datainfo/enumvar.lub and
  addrandomoptionnametable.lub in the GRF (NameTable_VAR, by option id; the
  ids are those of rathena db/re/item_randomopt_db.yml): the text of a random
  option, %d for its value and %% for a percent sign.

twRO 2026 stores iteminfo_new.lub text as UTF-8 and the other lub files as
CP950; ro_lub_dump hands non-ASCII strings over as hex. Output lines (tab
separated, text fields with \\t, \\n and \\\\ escaped; description lines
joined with \\n):

Items twRO has no Chinese name for get ours (tools/twro_text/own_names.py), also those that iteminfo_new.lub does
not have at all: their row has no resource name, and slots from rathena's db/re/item_db_*.yml. An item without any
description gets one made from its script there (tools/twro_text/item_texts.py), with the names of skills, statuses,
items and monsters from the tables built before (appearance_db.json, twro_text.tsv).

    item     <id> <slots> <name> <resource> <description> <unid name> <unid resource> <unid description>
    map      <map> <notify enter 0|1> <background> <main title> <sub title> <display name>
    airship  start|end|item <map or item id>
    process  <item id> <material lines>
    option   <option id> <text with %d and %%>

usage: build_ui_partials.py --lub-tool ro_lub_dump.exe --system assets/twro/System
       [--rathena upstream/rathena --tables dist/data/tables]
       [--grf-tool ro_grf_tool.exe --grf data.grf] > ui_partials.tsv
(tool paths need to be absolute on Windows.)
"""

import argparse
import json
import os
import re
import subprocess
import sys
import tempfile
from pathlib import Path

sys.path[:0] = [str(Path(__file__).resolve().parents[1] / "twro_text"), str(Path(__file__).resolve().parent)]
import build_agent_catalog as catalog  # noqa: E402
import item_texts  # noqa: E402
import own_names  # noqa: E402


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


def server_texts(rathena, tables):
    """What describes an item by what the server knows of it."""
    database = rathena / "db/re"
    rows = {}
    for kind in ("usable", "equip", "etc"):
        rows |= item_texts.records(database / f"item_db_{kind}.yml")
    shown = json.loads((tables / "appearance_db.json").read_text(encoding="utf-8"))
    skills, statuses = ({**own_names.own(kind), **{number: name for number, name in names.items() if name}}
                        for kind, names in zip(("skillname", "statusname"), catalog.shown_names(tables), strict=True))
    skills |= {row["aegis"]: skills[row["id"]] for row in shown["skills"] if row.get("aegis")}
    for number, symbol in re.findall(r"  - Id: (\d+)\n    Name: (\S+)", (database / "skill_db.yml").read_text(encoding="utf-8")):
        if int(number) in skills:
            skills.setdefault(symbol, skills[int(number)])
    numbers = catalog.enum_values(rathena / "src/map/status.hpp", "enum efst_type", "EFST_")
    icons = re.findall(r"  - Status: (\w+)\n    Icon: (\w+)", (database / "status.yml").read_text(encoding="utf-8"))
    monsters = {int(cells[1]): cells[2] for cells in catalog.table(tables / "twro_text.tsv", "mob")}
    return item_texts.Texts(rows, {row["id"]: row["name"] for row in shown["items"]}, skills, monsters,
                            item_texts.groups(database / "item_group_db.yml"),
                            {f"SC_{status.upper()}": statuses[numbers[icon]] for status, icon in icons if numbers.get(icon) in statuses})


def item_rows(table, names, texts, server=None, lines=None):
    """The rows of all items. ``names``, ``texts`` and ``lines`` (item: [(English, ours)], single lines of twRO's): ours;
    ``server``: the Texts for items nobody has described."""
    out, seen = [], set()

    def described(number, said=""):
        if number in texts and not own_names.CHINESE.search(said):
            return texts[number].replace("\\n", "\n")
        return said if said.strip() or server is None or number not in server.rows else server.of(number)

    for key, fields in table:
        if not isinstance(key, (int, float)) or not isinstance(fields, list):
            continue
        f = dict(fields)
        slots = f.get("slotCount", 0)
        number = int(key)
        seen.add(number)
        said = described(number, lines_of(f.get("identifiedDescriptionName")))
        for english, ours in (lines or {}).get(number, ()):
            if english not in said:
                print(f"item {number}: twRO no longer says {english!r}; the itemline row can go", file=sys.stderr)
            said = said.replace(english, ours)
        out.append("\t".join([
            "item", str(number), str(int(slots) if isinstance(slots, (int, float)) else 0),
            esc(own_names.better(decode(f.get("identifiedDisplayName")), names.get(number))),
            esc(decode(f.get("identifiedResourceName"), "utf-8", "cp949")), esc(said),
            esc(own_names.better(decode(f.get("unidentifiedDisplayName")), names.get(number))), esc(decode(f.get("unidentifiedResourceName"), "utf-8", "cp949")),
            esc(lines_of(f.get("unidentifiedDescriptionName")))]))
    for number in sorted(names.keys() - seen):
        slots = item_texts.number(server.rows.get(number, {}).get("Slots")) if server else 0
        out.append("\t".join(["item", str(number), str(slots), names[number], "", esc(described(number)), "", "", ""]))
    return out


def items(tool, system, server):
    return item_rows(dump(tool, system / "iteminfo_new.lub").get("tbl", []), own_names.own("itemname"),
                     own_names.own("itemtext"), server, {number: [(english, ours)] for number, english, ours in own_names.rows("itemline")})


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


def option_rows(names):
    """NameTable_VAR as `option` rows, without the END that closes the list."""
    texts = {int(k): decode(v, "cp950").strip() for k, v in names if isinstance(k, (int, float))}
    return ["\t".join(["option", str(i), esc(text)]) for i, text in sorted(texts.items()) if text and text != "END"]


def options(lub_tool, grf):
    folder = "data/luafiles514/lua files/datainfo/"
    out = subprocess.run([lub_tool, "--grf", grf, folder + "enumvar.lub", folder + "addrandomoptionnametable.lub"],
                         capture_output=True, check=True)
    return option_rows(json.loads(out.stdout.decode("utf-8")).get("NameTable_VAR", []))


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--lub-tool", type=os.path.abspath, required=True)
    parser.add_argument("--system", required=True, help="client System folder (iteminfo_new.lub, mapInfo.lub, ...)")
    parser.add_argument("--grf-tool", type=os.path.abspath, help="ro_grf_tool, for data/metalprocessitemlist.txt")
    parser.add_argument("--grf", help="GRF holding data/metalprocessitemlist.txt and the texts of the random options")
    parser.add_argument("--rathena", type=Path, help="for the slots and descriptions of items that the client files do not have")
    parser.add_argument("--tables", type=Path, help="with --rathena: where appearance_db.json and twro_text.tsv are")
    args = parser.parse_args()
    system = Path(args.system)
    server = server_texts(args.rathena, args.tables) if args.rathena and args.tables else None
    lines = items(args.lub_tool, system, server) + maps(args.lub_tool, system) + airship(args.lub_tool, system)
    if args.grf_tool and args.grf:
        lines += process_list(args.grf_tool, args.grf)
    if args.grf:
        lines += options(args.lub_tool, args.grf)
    sys.stdout.buffer.write(("\n".join(lines) + "\n").encode("utf-8"))
    counts = {}
    for line in lines:
        kind = line.split("\t", 1)[0]
        counts[kind] = counts.get(kind, 0) + 1
    print(" ".join(f"{k}={v}" for k, v in counts.items()), file=sys.stderr)
    if server:
        print(f"described from the server's scripts: {server.count}, not in full: {len(server.partly)}", file=sys.stderr)


if __name__ == "__main__":
    os.environ.setdefault("PYTHONDONTWRITEBYTECODE", "1")
    main()
