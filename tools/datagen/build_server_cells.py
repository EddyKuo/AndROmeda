#!/usr/bin/env python3
"""Builds server_cells.tsv: where the server's ground is not the client's.

The server walks by rathena's db/map_cache.dat and db/re/map_cache.dat, ro_client by the .gat of the game files. A walk
that is planned over a cell the server blocks gets longer on its way round, and the server refuses it without an answer
(rathena unit.cpp unit_walktoxy: over 17 cells, or over 14 with an obstacle between). ro_client reads this table and takes
the server's cells (ro_client/src/world/server_cells.hpp; docs/3-features/35-movement/351-gps.md).

Rows (tabs): "map <name> <width> <height>", then "row <name> <y> <first x> <last x> <type>" with the type of the server
(1 and 5 cannot be walked on). Only cells are listed that one side can walk on and the other cannot. A map whose size
differs is left out and named on stderr.

  python tools/datagen/build_server_cells.py --grf-tool build/tools/Release/ro_grf_tool.exe --rathena upstream/rathena \\
      --gat-grf assets/twro/data0.grf --gat-grf assets/twro/event.grf --gat-grf assets/twro/data.grf > build/server_cells.tsv
"""
import argparse
import os
import subprocess
import sys
import tempfile
from pathlib import Path

from build_warper_npc import read_map_cache
from build_world_info import map_gats

WALLS = (1, 5)  # map_gat2cell


def aliases(grf_tool, grfs):
    """map -> the map whose files it uses (data/resnametable.txt; ro_client map_alias.cpp). The last GRF that has it."""
    found = {}
    for grf in grfs:
        with tempfile.TemporaryDirectory() as folder:
            target = Path(folder) / "names.txt"
            done = subprocess.run([grf_tool, "extract", grf, "data/resnametable.txt", str(target)], capture_output=True, check=False)
            if done.returncode or not target.is_file():
                continue
            found = {}
            for line in target.read_text(encoding="latin-1").lower().splitlines():
                cells = line.split("#")
                if not line.startswith("//") and len(cells) > 2 and cells[0].endswith(".rsw") and cells[1].endswith(".rsw"):
                    found.setdefault(cells[0][:-4], cells[1][:-4])
    return found


def rows(name, width, height, walkable, types):
    """The table's lines for one map, none when both sides agree. walkable: the client's cells, 1 or 0 each."""
    out = []
    for y in range(height):
        run = None
        for x in range(width):
            kind = types[y * width + x]
            if bool(walkable[y * width + x]) == (kind not in WALLS):
                run = None
            elif run and run[2] == kind:
                run[1] = x
            else:
                run = [x, x, kind]
                out.append((y, run))
    if not out:
        return []
    return [f"map\t{name}\t{width}\t{height}", *(f"row\t{name}\t{y}\t{a}\t{b}\t{kind}" for y, (a, b, kind) in out)]


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--grf-tool", type=os.path.abspath, required=True)
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--gat-grf", action="append", required=True, help="GRF with .gat files, in the client's mount order")
    args = parser.parse_args()

    server = read_map_cache(args.rathena)
    files = aliases(args.grf_tool, args.gat_grf)
    source = {name: files.get(name.lower(), name.lower()) for name in server}
    gats = map_gats(args.grf_tool, args.gat_grf, set(source.values()))
    lines, compared = [], 0
    for name, (width, height, types) in sorted(server.items()):
        gat = gats.get(source[name])
        if gat is None:
            continue
        if (gat.width, gat.height) != (width, height):
            print(f"{name}: {gat.width}x{gat.height} here, {width}x{height} on the server: left out", file=sys.stderr)
            continue
        compared += 1
        lines += rows(name, width, height, gat.walkable, types)
    sys.stdout.buffer.write(("\n".join(lines) + "\n").encode("ascii"))
    print(f"{sum(line.startswith('map') for line in lines)} of {compared} maps differ", file=sys.stderr)


if __name__ == "__main__":
    main()
