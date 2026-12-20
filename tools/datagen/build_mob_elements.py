#!/usr/bin/env python3
"""Builds mob_element_db.tsv for the element icons over monsters' heads
(ro_client/src/world/mob_elements.hpp).

No packet tells the client a monster's element unless somebody casts Sense on
it (ZC_MONSTER_INFO), so it is read from the server's own monster database:
Element and ElementLevel of db/re/mob_db.yml (their defaults, Neutral and 1,
are in the file's header). Import files (db/import/mob_db.yml) override.

Output lines (tab separated): monster ID, element (rathena src/map/map.hpp
e_element: 0 Neutral, 1 Water, 2 Earth, 3 Fire, 4 Wind, 5 Poison, 6 Holy,
7 Dark, 8 Ghost, 9 Undead), element level 1..4.

usage: build_mob_elements.py --rathena upstream/rathena > build/mob_element_db.tsv
"""

import argparse
import pathlib
import re
import sys

FILES = ["db/re/mob_db.yml", "db/import/mob_db.yml"]
ELEMENTS = ["Neutral", "Water", "Earth", "Fire", "Wind", "Poison", "Holy", "Dark", "Ghost", "Undead"]


def read(path, mobs):
    mob = None
    for line in path.read_text(encoding="utf-8", errors="replace").splitlines():
        if m := re.match(r"^  - Id: (\d+)", line):
            mob = mobs.setdefault(int(m.group(1)), [0, 1])
        elif mob is None:
            continue
        elif m := re.match(r"^    Element: (\w+)", line):
            mob[0] = ELEMENTS.index(m.group(1))  # an unknown name stops the build
        elif m := re.match(r"^    ElementLevel: (\d+)", line):
            mob[1] = int(m.group(1))


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--rathena", required=True)
    args = parser.parse_args()
    mobs = {}
    for name in FILES:
        path = pathlib.Path(args.rathena) / name
        if path.exists():
            read(path, mobs)
    sys.stdout.write("# monster_id\telement\tlevel (tools/datagen/build_mob_elements.py)\n")
    for mob, (element, level) in sorted(mobs.items()):
        sys.stdout.write(f"{mob}\t{element}\t{level}\n")
    print(f"{len(mobs)} monsters", file=sys.stderr)


if __name__ == "__main__":
    main()
