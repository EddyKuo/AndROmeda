#!/usr/bin/env python3
"""Builds item_delay_db.tsv for ro_client's item cooldown fan
(ro_client/src/skills/cooldowns.hpp).

rathena has no packet that tells the client an item is cooling down
(src/map/pc.cpp pc_itemcd_check / pc_itemcd_add), so the client reads each
item's reuse delay from the server's own item database: the `Delay:` block
of db/re/item_db_*.yml (Duration in ms, optional Status; see the header of
db/re/item_db_usable.yml). Import files (db/import/item_db.yml) override.

Output lines (tab separated): item ID, Duration ms, Status or "".

usage: build_item_delays.py --rathena upstream/rathena > build/item_delay_db.tsv
"""

import argparse
import pathlib
import re
import sys

FILES = ["db/re/item_db_usable.yml", "db/re/item_db_equip.yml", "db/re/item_db_etc.yml",
         "db/import/item_db.yml"]


def read(path, delays):
    item = None
    in_delay = False
    for line in path.read_text(encoding="utf-8", errors="replace").splitlines():
        if m := re.match(r"^  - Id: (\d+)", line):
            item = int(m.group(1))
            in_delay = False
            continue
        if item is None:
            continue
        if re.match(r"^    Delay:\s*$", line):
            in_delay = True
            delays[item] = [0, ""]
            continue
        if in_delay:
            if m := re.match(r"^      Duration: (\d+)", line):
                delays[item][0] = int(m.group(1))
            elif m := re.match(r"^      Status: (\S+)", line):
                delays[item][1] = m.group(1)
            elif not line.startswith("      "):
                in_delay = False


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--rathena", required=True)
    args = parser.parse_args()
    delays = {}
    for name in FILES:
        path = pathlib.Path(args.rathena) / name
        if path.exists():
            read(path, delays)
    out = sys.stdout
    out.write("# item_id\tduration_ms\tstatus (tools/datagen/build_item_delays.py)\n")
    for item, (ms, status) in sorted(delays.items()):
        if ms > 0:
            out.write(f"{item}\t{ms}\t{status}\n")
    print(f"{sum(1 for ms, _ in delays.values() if ms > 0)} item delays", file=sys.stderr)


if __name__ == "__main__":
    main()
