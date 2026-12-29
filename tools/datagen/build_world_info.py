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
* With --rathena: the warp / warp2 lines of the NPC scripts rathena loads in
  Renewal (npc/re/scripts_main.conf, the file list of build_map_npcs.py),
  added as type 200 links where twRO's Navi_Link has no portal between the
  same two maps within WARP_NEAR cells (rathena_link_rows). twRO's table
  lacks some walking portals rathena has (ein_fild07 191,42 -> ein_fild10,
  warps/fields/ein_fild.txt:31; the Juperos and Verus dungeons), so GPS
  could not plan through them. The files are read at build time.
  Rows: id from RATHENA_LINK_ID up, sprite 99999 (as twRO's
  portals), label the warp's name, display "rathena".

Text from the lub files is CP950 (twRO); ro_lub_dump hands it over as hex.
Output lines (tab separated, text fields with \\t, \\n and \\\\ escaped):

    world   <picture> <name> <ep_from> <ep_to>
    sect    <picture> <map> <name> <left> <top> <width> <height> <ep_from> <ep_to> <type> <index>
    map     <map> <display name> <type> <width> <height>
    link    <map> <id> <type> <sprite> <label> <display> <x> <y> <to map> <to x> <to y> [<from area> <to area>]
            (with --gat-grf: the walkable area of the source and the arrival
            cell, region_of; -1 unknown. ro_client reads files without them.)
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
       --system assets/twro/System --robrowser roBrowserLegacy [--rathena upstream/rathena]
       [--gat-grf data0.grf --gat-grf event.grf --gat-grf data.grf] > world_info.tsv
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


# Names in twRO's Navi_Npc and Navi_Link that have lost their characters ("?? ???"): ours, by the row's id, for the people
# who stand on the server too (the same names as in tools/twro_text/tables/npc_plates.tsv).
NAVI_NAMES = {
    "13943": "杜爾", "21671": "拉馮泰", "21710": "入口管理員", "21711": "入口管理員", "21712": "首都警備兵", "21713": "首都警備兵",
    "21910": "裁縫大師", "22147": "烏塔波亞", "22379": "風車主人的助手", "22527": "調查員", "26969": "堆積的破布",
    "27284": "鯷魚漁船船長", "27312": "捕鯷魚船員",
}


def readable(kind, row):
    """The row with a name to read, or None: an NPC of whom only question marks are left is no help in the list."""
    name = str(row.get(5, ""))
    if ours := NAVI_NAMES.get(str(text(row.get(2, "")))):
        return {**row, 5: ours}
    return None if kind == "npc" and re.search(r"\?{3}|^\?+$|\ufffd", name) else row


def navigation(args):
    lines = []
    for kind, key, width in (("map", "Navi_Map", 5), ("link", "Navi_Link", 11), ("npc", "Navi_Npc", 8),
                             ("mob", "Navi_Mob", 8)):
        rows = table(lub(args.lub_tool, "--grf", args.grf, NAVI.format(kind))).get(key, {})
        for _, row in sorted(rows.items(), key=sort_key):
            if not isinstance(row, dict):
                continue
            row = {**row, 5: text(row.get(5, ""))}
            if kind in ("npc", "link") and (row := readable(kind, row)) is None:
                continue
            lines.append("\t".join([kind] + [esc(text(row.get(i, ""))) for i in range(1, width + 1)]))
    return lines


# A rathena warp is "already there" when twRO has a portal between the same
# maps whose cell is at most this far off (推論: twRO's Navi_Link cells are a
# few cells off rathena's warp cells, e.g. gef_dun00 105,167 against 107,169;
# 5 adds 157 of rathena's 4082 Renewal warps, 0 would add 400 near copies).
WARP_NEAR = 5
WARP_SAME = 2  # as near as this it is the same door
RATHENA_LINK_ID = 1_000_000  # twRO's Navi_Link ids end at 30350 (2026-12 GRF)


def rathena_warps(rathena, extra=None):
    """(map, x, y, to map, to x, to y, name) of every warp / warp2 line in the
    scripts rathena loads for Renewal, and of ro_server's own in extra (npc.cpp npc_parse_warp: <map>,<x>,<y>,
    <dir> TAB warp TAB <name> TAB <xs>,<ys>,<to map>,<to x>,<to y>)."""
    import build_map_npcs as npcs
    out = []
    for path in npcs.npc_files(rathena, extra):
        with open(path, encoding="latin-1") as f:
            text = f.read()
        for w1, w2, w3, w4, _ in npcs.top_level(text):
            if w2.strip().lower() not in ("warp", "warp2"):
                continue
            place = npcs.placement(w1)
            fields = [field.strip() for field in w4.split(",")]
            if place and len(fields) >= 5 and fields[3].isdigit() and fields[4].isdigit():
                out.append((*place, fields[2], int(fields[3]), int(fields[4]), npcs.split_name(w3)[0]))
    return out


def without_other_ends(nav_lines, warps):
    """nav_lines without the portals that lead elsewhere on the server: a warp of the server within WARP_SAME cells goes
    to another map, and none within WARP_NEAR goes where twRO's does. GPS walked to and fro for ever between prontera
    192,267 (twRO: prt_elib, the new library) and prt_in, where rathena's door leads."""
    here = {}
    for m, x, y, to, *_ in warps:
        here.setdefault(m, []).append((x, y, to))
    kept = []
    for line in nav_lines:
        f = line.split("\t")
        if f[0] == "link" and f[3] == "200":
            near = [(max(abs(x - num(f[7])), abs(y - num(f[8]))), to) for x, y, to in here.get(f[1], ())]
            if any(far <= WARP_SAME for far, _ in near) and not any(far <= WARP_NEAR and to == f[9] for far, to in near):
                print(f"left out: {f[1]} {f[7]},{f[8]} -> {f[9]}, on the server -> "
                      + ", ".join(sorted({to for far, to in near if far <= WARP_SAME})), file=sys.stderr)
                continue
        kept.append(line)
    return kept


def rathena_link_rows(nav_lines, warps):
    """link rows for the rathena warps twRO's Navi_Link lacks: both maps in
    Navi_Map, and no type 200 link of the same two maps within WARP_NEAR
    cells (nor an earlier rathena warp of the same two maps there)."""
    maps, portals = set(), []
    for line in nav_lines:
        f = line.split("\t")
        if f[0] == "map":
            maps.add(f[1])
        elif f[0] == "link" and f[3] == "200":
            portals.append((f[1], num(f[7]), num(f[8]), f[9]))
    rows = []
    for m, x, y, to, tx, ty, name in warps:
        if m not in maps or to not in maps:
            continue
        if any(p[0] == m and p[3] == to and max(abs(p[1] - x), abs(p[2] - y)) <= WARP_NEAR for p in portals):
            continue
        portals.append((m, x, y, to))
        rows.append("\t".join(["link", m, str(RATHENA_LINK_ID + len(rows)), "200", "99999", esc(name), "rathena",
                               str(x), str(y), to, str(tx), str(ty)]))
    return rows


class Gat:
    """A .gat's size and which cells a walk may enter (ro_core gat.cpp
    GatTile::walkable: types 0, 2, 3, 4 and 6), with the walkable area of
    each cell filled in as asked (region_of)."""

    def __init__(self, width, height, walkable):
        self.width, self.height, self.walkable = width, height, walkable
        self.area = [-1] * (width * height)


def parse_gat(data):
    """ro_core gat.cpp GatMap::GatMap: an optional zero byte, "GRAT", version
    1.2 or 1.3, width, height, then 20 bytes a cell (four heights, type)."""
    if data[:1] == b"\0":
        data = data[1:]
    if data[:4] != b"GRAT" or data[4] != 1 or data[5] not in (2, 3):
        raise ValueError("not a GAT 1.2 / 1.3 file")
    width, height = int.from_bytes(data[6:10], "little"), int.from_bytes(data[10:14], "little")
    if width * height * 20 != len(data) - 14:
        raise ValueError("GAT size does not match its cells")
    walkable = bytearray(width * height)
    for i in range(width * height):
        kind = int.from_bytes(data[14 + i * 20 + 16:14 + i * 20 + 20], "little") & 0x7FFFFFFF
        walkable[i] = kind in (0, 2, 3, 4, 6)
    return Gat(width, height, walkable)


def approach(gat, x, y):
    """ro_client navigation.cpp approach(): the cell itself when walkable,
    else the nearest walkable cell within 3 (first found on a tie), or None."""
    if not (0 <= x < gat.width and 0 <= y < gat.height):
        return None
    if gat.walkable[y * gat.width + x]:
        return x, y
    found, nearest = None, None
    for dy in range(-3, 4):
        for dx in range(-3, 4):
            cx, cy = x + dx, y + dy
            if 0 <= cx < gat.width and 0 <= cy < gat.height and gat.walkable[cy * gat.width + cx]:
                d = (dx * dx + dy * dy) ** 0.5
                if nearest is None or d < nearest:
                    found, nearest = (cx, cy), d
    return found


def region_of(gat, x, y):
    """The walkable area of the cell near (x, y) (approach): the smallest
    y * width + x of the cells joined to it by 4-neighbour steps, as
    ro_client Navigator::walk_region; -1 when there is none."""
    cell = approach(gat, x, y)
    if cell is None:
        return -1
    w, start = gat.width, cell[1] * gat.width + cell[0]
    if gat.area[start] < 0:
        members, stack = [start], [start]
        gat.area[start] = start  # marks it seen; renumbered below
        while stack:
            c = stack.pop()
            cx = c % w
            for n in (c - 1 if cx > 0 else -1, c + 1 if cx + 1 < w else -1, c - w, c + w):
                if 0 <= n < len(gat.area) and gat.area[n] < 0 and gat.walkable[n]:
                    gat.area[n] = start
                    members.append(n)
                    stack.append(n)
        smallest = min(members)
        for c in members:
            gat.area[c] = smallest
    return gat.area[start]


def link_region_rows(nav_lines, gat_of):
    """The link rows with two fields more: the walkable area of the source
    cell and of the arrival cell (region_of), -1 without a .gat. GPS plans
    on (map, area) so it never walks between rooms only a warp joins
    (s_atelier, npc/re/warps/other/s_workshop.txt; 351-gps.md §10.6)."""
    def area(map_name, x, y):
        gat = gat_of(map_name)
        return -1 if gat is None else region_of(gat, num(x), num(y))

    out = []
    for line in nav_lines:
        f = line.split("\t")
        if f[0] == "link" and len(f) >= 12:
            line += f"\t{area(f[1], f[7], f[8])}\t{area(f[9], f[10], f[11])}"
        out.append(line)
    return out


def map_gats(grf_tool, grfs, maps):
    """data/<map>.gat of each map from the GRFs in mount order (the client's:
    the last GRF that has the file wins, client_options.cpp), parsed."""
    from concurrent.futures import ThreadPoolExecutor
    where = {}
    for grf in grfs:
        for path in subprocess.check_output([grf_tool, "list", grf], encoding="utf-8", errors="replace").splitlines():
            low = path.strip().replace("\\", "/").lower()
            if low.startswith("data/") and low.endswith(".gat") and "/" not in low[5:]:
                where[low[5:-4]] = (grf, path.strip())

    def load(map_name):
        if map_name not in where:
            return map_name, None
        grf, path = where[map_name]
        with tempfile.TemporaryDirectory() as folder:
            target = Path(folder) / "map.gat"
            subprocess.check_call([grf_tool, "extract", grf, path, str(target)], stdout=subprocess.DEVNULL)
            try:
                return map_name, parse_gat(target.read_bytes())
            except ValueError as error:
                print(f"{map_name}.gat: {error}", file=sys.stderr)
                return map_name, None

    with ThreadPoolExecutor(max_workers=8) as pool:
        return dict(pool.map(load, sorted({m.lower() for m in maps})))


# Titles of achievements that twRO left in English.
ACHIEVEMENT_TITLES = {"Lucky Fever": "幸運狂熱", "Let's Party~": "來組隊吧～"}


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
                                str(num(info.get("score"))), esc(ACHIEVEMENT_TITLES.get(text(info.get("title", "")), text(info.get("title", "")))),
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
    parser.add_argument("--rathena", help="rathena checkout: adds its Renewal warps twRO's Navi_Link lacks")
    parser.add_argument("--import", dest="extra", help="ro_server/data/import: its own warps too")
    parser.add_argument("--gat-grf", action="append", default=[],
                        help="GRF with the maps' .gat, in the client's mount order (data0.grf first, data.grf last; "
                             "the last one with the file wins): adds each link's walkable areas")
    args = parser.parse_args()

    nav = navigation(args)
    if args.rathena:
        warps = rathena_warps(args.rathena, args.extra)
        nav = without_other_ends(nav, warps)
        nav += rathena_link_rows(nav, warps)
    if args.gat_grf:
        maps = {f[1] for f in (line.split("\t") for line in nav) if f[0] in ("map", "link")}
        gats = map_gats(args.grf_tool, args.gat_grf, maps)
        print(f"gat: {sum(g is not None for g in gats.values())} of {len(gats)} maps", file=sys.stderr)
        if args.rathena:  # ro_client walks on the server's cells (server_cells.tsv), so its areas are theirs
            from build_warper_npc import read_map_cache
            for name, (width, height, types) in read_map_cache(Path(args.rathena)).items():
                gat = gats.get(name.lower())
                if gat is not None and (gat.width, gat.height) == (width, height):
                    gat.walkable = bytearray(kind not in (1, 5) for kind in types)
        nav = link_region_rows(nav, lambda m: gats.get(m.lower()))
    lines = world_maps(args.robrowser) + nav + achievements(args) + attendance(args) + towninfo(args)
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
