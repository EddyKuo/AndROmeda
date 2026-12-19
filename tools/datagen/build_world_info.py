#!/usr/bin/env python3
"""Builds world_info.tsv for ro_client's world map, navigation, achievement,
attendance and reputation windows (ro_client/src/windows/world_info_db.hpp).

Sources (the same tables roBrowserLegacy loads, src/DB/Bootstrap/DBLoadPlan.js):

* roBrowserLegacy src/DB/Map/WorldMap.js: world map pictures and the map
  rectangles on them (1280 x 1024 picture coordinates).
* data/luafiles514/lua files/navigation/navi_{map,link,npc,mob}_tw.lub in the
  GRF (roBrowserLegacy reads navi_*_krpri.lub; twRO ships the _tw names).
* System/achievement_list.lub (achievement_tbl).
* System/CheckAttendance.lub (Config, Reward).
* data/contentdata/repute/reputegroupdata.bson and reputeinfodata.bson.
* System/Towninfo.lub (mapNPCInfoTable).

Text from the lub files is CP950 (twRO); ro_lub_dump hands it over as hex.
Output lines (tab separated, text fields with \\t, \\n and \\\\ escaped):

    world   <picture> <name> <ep_from> <ep_to>
    sect    <picture> <map> <name> <left> <top> <width> <height> <ep_from> <ep_to> <type> <index>
    map     <map> <display name> <type> <width> <height>
    link    <map> <id> <type> <sprite> <label> <display> <x> <y> <to map> <to x> <to y>
    npc     <map> <id> <type> <sprite> <name> <label> <x> <y>
    mob     <map> <id> <type> <amount<<16|class> <name> <sprite> <level> <element/size/race>
            (rathena src/map/navi.cpp write_spawn; type 301 = MVP)
    ach     <id> <major> <minor> <score> <title> <summary> <details> <reward item> <reward buff> <reward title> <objectives>
            (objectives: "count:text" joined with \\x1f)
    attcfg  <start yyyymmdd> <end yyyymmdd>
    att     <day> <item> <amount>
    repg    <order> <id> <name> <repute ids, comma separated>
    repi    <id> <name> <visibility> <max negative> <max positive>
    town    <map> <type> <x> <y> <name>
            (System/Towninfo.lub mapNPCInfoTable: the minimap's town icons,
            type 0 tool dealer .. 6 Kafra, 7 stylist; roBrowserLegacy
            MiniMapCommon.js _render, DB/Map/MapLoaders.js loadTownInfoFile)

usage: build_world_info.py --lub-tool ro_lub_dump.exe --grf-tool ro_grf_tool.exe --grf data.grf
       --system assets/twro/System --robrowser roBrowserLegacy > world_info.tsv
(tool paths need to be absolute on Windows.)
"""

import argparse
import importlib.util
import json
import os
import re
import subprocess
import sys
import tempfile
from pathlib import Path

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))  # sibling modules, also under python -I
from lub_json import decode, is_pairs, key as lub_key, sort_key

NAVI = "data/luafiles514/lua files/navigation/navi_{}_tw.lub"
REPUTE = "data/contentdata/repute/{}.bson"
CODEC = "cp950"  # twRO text


def text(value):
    """A lub string: plain, or {"bytes_hex": ...} in CP950."""
    value = decode(value, CODEC)
    if isinstance(value, float) and value.is_integer():
        return str(int(value))
    return "" if value is None else str(value)


def table(value):
    """ro_lub_dump writes a Lua table as a list of [key, value] pairs. Keys
    are decoded first: a non-ASCII key arrives as {"bytes_hex": ...}, which
    cannot be a dict key."""
    if isinstance(value, dict) and "bytes_hex" not in value:
        return {key: table(item) for key, item in value.items()}
    if is_pairs(value):
        return {lub_key(key, CODEC): table(item) for key, item in value}
    return value


def num(value, default=0):
    try:
        return int(value)
    except (TypeError, ValueError):
        return default


def esc(value):
    return str(value).replace("\\", "\\\\").replace("\t", "\\t").replace("\r", "").replace("\n", "\\n")


def lub(tool, *args):
    return json.loads(subprocess.check_output([tool, *args], encoding="utf-8"))


# JavaScript single-character string escapes (ECMA-262 SingleEscapeCharacter);
# "\0" is the NUL character. Others, like \', stand for the character itself.
JS_ESCAPES = {"n": "\n", "t": "\t", "r": "\r", "b": "\b", "f": "\f", "v": "\v", "0": "\0"}


def js_to_json(source):
    """roBrowserLegacy WorldMap.js (an object literal) as JSON text."""
    out, i, n = [], 0, len(source)
    while i < n:
        c = source[i]
        if source.startswith("//", i):
            i = source.find("\n", i)
            i = n if i < 0 else i
        elif source.startswith("/*", i):
            end = source.find("*/", i + 2)
            if end < 0:  # find() -1 + 2 used to restart at 1 forever
                raise ValueError(f"unclosed /* comment at offset {i}")
            i = end + 2
        elif c in "'\"":
            j, chars = i + 1, []
            while True:
                if j >= n or source[j] in "\r\n":
                    raise ValueError(f"unclosed string at offset {i}")
                if source[j] == c:
                    break
                if source[j] == "\\":
                    j += 1
                    if j >= n:
                        raise ValueError(f"unclosed string at offset {i}")
                    escape = source[j]
                    if escape in JS_ESCAPES:
                        chars.append(JS_ESCAPES[escape])
                    elif escape == "u" and re.fullmatch(r"[0-9a-fA-F]{4}", source[j + 1:j + 5]):
                        chars.append(chr(int(source[j + 1:j + 5], 16)))
                        j += 4
                    elif escape == "x" and re.fullmatch(r"[0-9a-fA-F]{2}", source[j + 1:j + 3]):
                        chars.append(chr(int(source[j + 1:j + 3], 16)))
                        j += 2
                    elif escape == "\r" and source.startswith("\n", j + 1):
                        j += 1  # line continuation
                    elif escape != "\n":
                        chars.append(escape)  # \' \" \\ and any other character stand for themselves
                    j += 1
                    continue
                chars.append(source[j])
                j += 1
            out.append(json.dumps("".join(chars)))
            i = j + 1
        elif c.isalpha() or c == "_":
            j = i
            while j < n and (source[j].isalnum() or source[j] == "_"):
                j += 1
            word = source[i:j]
            out.append(word if word in ("true", "false", "null") else json.dumps(word))
            i = j
        else:
            out.append(c)
            i += 1
    body = "".join(out)
    body = body[body.index("["):body.rindex("]") + 1]
    return re.sub(r",\s*([\]}])", r"\1", body)


def world_maps(robrowser):
    source = (Path(robrowser) / "src/DB/Map/WorldMap.js").read_text(encoding="utf-8")
    lines = []
    for world in json.loads(js_to_json(source)):
        lines.append("\t".join(["world", esc(world["id"]), esc(world.get("name", "")),
                                str(world.get("ep_from", 0)), str(world.get("ep_to", 99))]))
        for s in world.get("maps", []):
            lines.append("\t".join(["sect", esc(world["id"]), esc(s["id"]), esc(s.get("name", "")),
                                    str(s.get("left", 0)), str(s.get("top", 0)), str(s.get("width", 0)),
                                    str(s.get("height", 0)), str(s.get("ep_from", 0)), str(s.get("ep_to", 99)),
                                    str(s.get("type", 0)), str(s.get("index", 0))]))
    return lines


def navigation(args):
    lines = []
    for kind, key, width in (("map", "Navi_Map", 5), ("link", "Navi_Link", 11), ("npc", "Navi_Npc", 8),
                             ("mob", "Navi_Mob", 8)):
        rows = table(lub(args.lub_tool, "--grf", args.grf, NAVI.format(kind))).get(key, {})
        for _, row in sorted(rows.items(), key=sort_key):
            if not isinstance(row, dict):
                continue
            lines.append("\t".join([kind] + [esc(text(row.get(i, ""))) for i in range(1, width + 1)]))
    return lines


def achievements(args):
    data = table(lub(args.lub_tool, str(Path(args.system) / "achievement_list.lub"))).get("achievement_tbl", {})
    lines = []
    for ach_id, info in sorted(data.items(), key=sort_key):
        if not isinstance(info, dict):
            continue
        content = info.get("content", {}) or {}
        reward = info.get("reward", {}) or {}
        objectives = []
        resource = info.get("resource", {}) or {}
        if "text" in resource:
            resource = {1: resource}
        for _, res in sorted((p for p in resource.items() if isinstance(p[0], int)), key=lambda p: p[0]):
            if isinstance(res, dict):
                objectives.append(f"{num(res.get('count'))}:{text(res.get('text', ''))}")
        lines.append("\t".join(["ach", str(ach_id), str(num(info.get("major"))), str(num(info.get("minor"))),
                                str(num(info.get("score"))), esc(text(info.get("title", ""))),
                                esc(text(content.get("summary", ""))), esc(text(content.get("details", ""))),
                                str(num(reward.get("item"))), str(num(reward.get("buff"))),
                                str(num(reward.get("title"))), esc("\x1f".join(objectives))]))
    return lines


def attendance(args):
    data = table(lub(args.lub_tool, str(Path(args.system) / "CheckAttendance.lub")))
    config = data.get("Config", {}) or {}
    lines = [f"attcfg\t{num(config.get('StartDate'))}\t{num(config.get('EndDate'))}"]
    for _, row in sorted((data.get("Reward", {}) or {}).items(), key=sort_key):
        if isinstance(row, dict):
            lines.append(f"att\t{num(row.get(1))}\t{num(row.get(2))}\t{num(row.get(3))}")
    return lines


def town_rows(data):
    """town rows of Towninfo.lub's mapNPCInfoTable (ro_lub_dump JSON), maps in
    name order, each map's rows in table order."""
    towns = table(data).get("mapNPCInfoTable", {}) or {}
    lines = []
    for map_name, rows in sorted(towns.items(), key=sort_key):
        if not isinstance(rows, dict):
            continue
        for _, row in sorted(rows.items(), key=sort_key):
            if isinstance(row, dict):
                lines.append("\t".join(["town", esc(map_name), str(num(row.get("TYPE"))), str(num(row.get("X"))),
                                        str(num(row.get("Y"))), esc(text(row.get("name", "")))]))
    return lines


def towninfo(args):
    path = Path(args.system) / "Towninfo.lub"
    return town_rows(lub(args.lub_tool, str(path))) if path.is_file() else []


def reputation(args, folder):
    spec = importlib.util.spec_from_file_location("build_appearance", Path(__file__).with_name("build_appearance.py"))
    appearance = importlib.util.module_from_spec(spec)
    sys.dont_write_bytecode = True
    spec.loader.exec_module(appearance)
    lines = []
    for name in ("reputegroupdata", "reputeinfodata"):
        target = Path(folder) / f"{name}.bson"
        subprocess.check_call([args.grf_tool, "extract", args.grf, REPUTE.format(name), str(target)],
                              stdout=subprocess.DEVNULL)
        for doc in appearance.read_bson(target.read_bytes()):
            for order, group in sorted((doc.get("ReputeGroup") or {}).items(), key=lambda p: int(p[0])):
                ids = ",".join(str(int(i)) for i in group.get("ReputeList", []))
                lines.append(f"repg\t{order}\t{esc(group.get('ID', ''))}\t{esc(group.get('Name', ''))}\t{ids}")
            for rep_id, info in sorted((doc.get("reputeInfo") or {}).items(), key=lambda p: int(p[0])):
                lines.append("\t".join(["repi", str(rep_id), esc(info.get("Name", "")),
                                        esc(info.get("Invisible", "")), str(num(info.get("MaxPoint_Negative"))),
                                        str(num(info.get("MaxPoint_Positive")))]))
    return lines


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--lub-tool", type=os.path.abspath, required=True)
    parser.add_argument("--grf-tool", type=os.path.abspath, required=True)
    parser.add_argument("--grf", required=True, help="GRF holding the navigation lub and repute bson files")
    parser.add_argument("--system", required=True, help="client System folder (achievement_list.lub, ...)")
    parser.add_argument("--robrowser", required=True, help="roBrowserLegacy checkout (src/DB/Map/WorldMap.js)")
    args = parser.parse_args()

    lines = world_maps(args.robrowser) + navigation(args) + achievements(args) + attendance(args) + towninfo(args)
    with tempfile.TemporaryDirectory() as folder:
        lines += reputation(args, folder)
    sys.stdout.buffer.write(("\n".join(lines) + "\n").encode("utf-8"))
    counts = {}
    for line in lines:
        counts[line.split("\t", 1)[0]] = counts.get(line.split("\t", 1)[0], 0) + 1
    print(" ".join(f"{k}={v}" for k, v in counts.items()), file=sys.stderr)


if __name__ == "__main__":
    os.environ.setdefault("PYTHONDONTWRITEBYTECODE", "1")
    main()
