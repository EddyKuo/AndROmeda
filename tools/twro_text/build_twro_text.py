#!/usr/bin/env python3
"""Builds twro_text.tsv: twRO Chinese names (and dialogue) for ro_client.

The server (rathena) sends English monster and NPC names and English NPC
dialogue. ro_client swaps them for twRO's Chinese text with this table,
written beside appearance_db.json:

    mob <TAB> monster class ID <TAB> Chinese name
    npc <TAB> map <TAB> x <TAB> y <TAB> English name <TAB> Chinese name
    say <TAB> English lines (joined by \\n) <TAB> Chinese lines (joined by \\n)
    menu <TAB> English option <TAB> Chinese option
    term <TAB> English term <TAB> Chinese term (what fills a {*}, e.g. a place)
    noun <TAB> English item or monster name <TAB> Chinese name (what fills a {*})

Sources:

* Monster names: twRO's navigation table
  data/luafiles514/lua files/navigation/navi_mob_tw.lub (Navi_Mob rows:
  1 map, 2 id, 3 type, 4 ?, 5 name in CP950, 6 AegisName, 7 level, 8 ?),
  joined to rathena db/re/mob_db.yml by AegisName for the class ID.
* NPC names: navi_npc_tw.lub (Navi_Npc rows: 1 map, 5 name, 6 unique name,
  7 x, 8 y) joined to the NPCs in rathena's npc/ scripts by map and the
  nearest cell (at most --npc-distance cells away). The key keeps rathena's
  map, cell and visible name (before '#'), which is what the client gets.
* Item names (--appearance): twRO's names in appearance_db.json, joined to
  rathena's item_db by ID; the monster names above by mob_db's English name.
  Where several things have one English name, a name of twRO's goes before one
  of ours (own_names.py).
* Dialogue: hand-made translations in tools/twro_text/tables/*.tsv (say / menu
  rows, same format as above), copied as they are.

Monsters twRO does not have are called by our own names (tables/mob_names.tsv
and own_mobs.tsv; the owner asked for all of them on 2026-12-29).

usage: build_twro_text.py --lub-tool ro_lub_dump.exe --grf data.grf --grf data0.grf
       --rathena rathena --out build/twro_text.tsv [--report missing.tsv]
"""

from __future__ import annotations

import argparse
import glob
import json
import os
import re
import subprocess
import sys

import own_names
import script_text
import twro_text_gaps

NAVI = "data/luafiles514/lua files/navigation/"
HERE = os.path.dirname(os.path.abspath(__file__))


def text(value) -> str:
    if isinstance(value, dict):
        return bytes.fromhex(value["bytes_hex"]).decode("cp950", "replace").strip()
    return str(value).strip()


def navi_rows(lub_tool: str, grfs: list[str], name: str, key: str) -> list[dict[int, object]]:
    for grf in grfs:
        try:
            out = subprocess.run([lub_tool, "--grf", grf, NAVI + name], capture_output=True, encoding="utf-8")
        except OSError as e:
            sys.exit(f"cannot run {lub_tool}: {e}")
        if out.returncode == 0 and out.stdout.strip().startswith("{"):
            table = json.loads(out.stdout)[key]
            return [{int(k): v for k, v in row} for _i, row in table]
    sys.exit(f"{NAVI + name} not found in {grfs}")


def mob_ids(rathena: str) -> dict[str, int]:
    ids: dict[str, int] = {}
    current = None
    with open(os.path.join(rathena, "db", "re", "mob_db.yml"), encoding="utf-8") as f:
        for line in f:
            m = re.match(r"^\s+- Id:\s*(\d+)", line)
            if m:
                current = int(m.group(1))
                continue
            m = re.match(r"^\s+AegisName:\s*(\S+)", line)
            if m and current is not None:
                ids.setdefault(m.group(1), current)
                current = None
    return ids


# <map>,<x>,<y>[,<dir>]<TAB>script|shop|...|duplicate(X)<TAB><name>[::<unique>]<TAB>
NPC_LINE = re.compile(
    r"^([A-Za-z0-9_@\-]+),(\d+),(\d+)(?:,\d+)?\t(script(?:\([A-Z]+\))?|shop|cashshop|itemshop|pointshop|marketshop|"
    r"duplicate\([^)]*\))\t([^\t]+)\t", re.M)


def english_names(rathena: str, files: str) -> list[tuple[int, str]]:
    """(id, English name) of every row in rathena's db/re files, in ID order."""
    found: dict[int, str] = {}
    for path in sorted(glob.glob(os.path.join(rathena, "db/re", files))):
        row_id = 0
        with open(path, encoding="utf-8") as f:
            for line in f:
                if m := re.match(r"  - Id: (\d+)", line):
                    row_id = int(m.group(1))
                elif m := re.match(r"    Name: (.*?)(?:\s+#.*)?$", line):
                    found.setdefault(row_id, re.sub(r"^([\"'])(.*)\1$", r"\2", m.group(1).strip()).replace("''", "'"))
    return sorted(found.items())


def pet_names(rathena: str) -> list[tuple[int, str]]:
    """(monster id, name a new pet of it gets) of every pet; rathena pet.cpp takes the monster's JapaneseName."""
    with open(os.path.join(rathena, "db/re/pet_db.yml"), encoding="utf-8") as f:
        pets = set(re.findall(r"^  - Mob: (\S+)", f.read(), re.M))
    names = []
    with open(os.path.join(rathena, "db/re/mob_db.yml"), encoding="utf-8") as f:
        for row in re.split(r"^  - Id: ", f.read(), flags=re.M)[1:]:
            cells = dict(re.findall(r"^    (AegisName|Name|JapaneseName): (.*?)(?:\s+#.*)?$", row, re.M))
            if cells.get("AegisName") in pets:
                names.append((int(row.split("\n", 1)[0]), cells.get("JapaneseName", cells["Name"]).strip("\"'")))
    return names


def rathena_npcs(rathena: str, scripts: list[str] | None = None):
    seen = set()
    for path in scripts if scripts is not None else glob.glob(os.path.join(rathena, "npc", "**", "*.txt"), recursive=True):
        body = script_text.read(path)
        for m, x, y, _kind, name in NPC_LINE.findall(body):
            visible = name.split("::")[0].split("#")[0].strip()
            if not visible:
                continue
            key = (m, int(x), int(y), visible)
            if key not in seen:
                seen.add(key)
                yield key


def own_rows(standing: list[tuple[int, int, str]], rows: list[tuple[int, int, str]], limit: int) -> dict[tuple[int, int, str], int | None]:
    """For each NPC of one map that has a twRO row within `limit` cells: the index of its row, or None when the nearest
    row belongs to another NPC, who stands nearer to it and has no nearer one of its own.

    A mailbox 3 cells from the Kafra read "Kafra". "Kafra Shop 2" is no other NPC than "Kafra Shop"."""
    def base(name: str) -> str:
        return re.sub(r"[\s\d#]+$", "", name)

    near = {}
    for x, y, name in standing:
        far = min((abs(a - x) + abs(b - y) for a, b, _ in rows), default=limit + 1)
        if far <= limit:
            near[x, y, name] = far, [i for i, (a, b, _) in enumerate(rows) if abs(a - x) + abs(b - y) == far]
    claims: dict[tuple[int, int], list[tuple[int, str]]] = {}
    for (_, _, name), (far, own) in near.items():
        for i in own:
            claims.setdefault(rows[i][:2], []).append((far, base(name)))
    return {npc: next((i for i in own if not any(d < far and who != base(npc[2]) for d, who in claims[rows[i][:2]])), None)
            for npc, (far, own) in near.items()}


def plates(folder: str) -> dict[tuple[str, int, int, str], str]:
    """The `npc` rows of npc_plates.tsv: NPCs for whom twRO's row at that place is certainly somebody else's."""
    found = {}
    with open(os.path.join(folder, "npc_plates.tsv"), encoding="utf-8") as f:
        for line in f:
            cells = line.rstrip("\r\n").split("\t")
            if cells[0] == "npc" and len(cells) == 6:
                found[cells[1], int(cells[2]), int(cells[3]), cells[4]] = cells[5]
    return found


def most_words_first(rows: list[str]) -> list[str]:
    """The client takes the first pattern that fits a sentence. "I am {*}." fits "I am so sorry, {*}." too, and would leave
    the rest in English: a row with more letters of its own goes first, whichever file it comes from."""
    places = [i for i, row in enumerate(rows) if row.startswith(("say\t", "menu\t", "talk\t", "sys\t")) and "{*}" in row.split("\t")[1]]
    ordered = sorted((rows[i] for i in places), key=lambda row: -len(row.split("\t")[1].replace("{*}", "").replace("\\n", " ")))
    out = list(rows)
    for place, row in zip(places, ordered):
        out[place] = row
    return out


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--lub-tool", type=os.path.abspath, required=True, help="ro_lub_dump.exe")
    ap.add_argument("--grf", action="append", required=True)
    ap.add_argument("--rathena", required=True)
    ap.add_argument("--dialogue", default=os.path.join(HERE, "tables"))
    ap.add_argument("--npc-distance", type=int, default=3)
    ap.add_argument("--appearance", help="appearance_db.json: item names for `noun` rows")
    ap.add_argument("--out", required=True)
    ap.add_argument("--report", help="TSV of the rathena monsters and NPCs without a twRO name")
    args = ap.parse_args()

    out: list[str] = []
    missing: list[str] = []

    ids = mob_ids(args.rathena)
    mobs: dict[int, str] = {}
    for row in navi_rows(args.lub_tool, args.grf, "navi_mob_tw.lub", "Navi_Mob"):
        aegis, zh = text(row.get(6, "")), text(row.get(5, ""))
        if aegis in ids and zh:
            mobs.setdefault(ids[aegis], zh)
    for mob_id in sorted(mobs):
        out.append(f"mob\t{mob_id}\t{mobs[mob_id]}")
    for aegis, mob_id in sorted(ids.items(), key=lambda kv: kv[1]):
        if mob_id not in mobs:
            missing.append(f"mob\t{mob_id}\t{aegis}")

    by_map: dict[str, list[tuple[int, int, str]]] = {}
    for row in navi_rows(args.lub_tool, args.grf, "navi_npc_tw.lub", "Navi_Npc"):
        zh = text(row.get(5, ""))
        if zh:
            by_map.setdefault(text(row[1]), []).append((int(float(row[7])), int(float(row[8])), zh))
    npcs = 0
    ours = plates(args.dialogue)
    rows_of: dict[str, dict[tuple[int, int, str], int | None]] = {}
    loaded: dict[str, list[tuple[int, int, str]]] = {}
    for m, x, y, name in rathena_npcs(args.rathena, twro_text_gaps.loaded_scripts(args.rathena, None)):
        loaded.setdefault(m, []).append((x, y, name))
    for m, x, y, name in sorted(rathena_npcs(args.rathena)):
        here = by_map.setdefault(m, [])
        own = rows_of.setdefault(m, own_rows(loaded.get(m, []), here, args.npc_distance))
        if (x, y, name) not in own:  # of a script that the server does not load
            own.update(own_rows([(x, y, name)], here, args.npc_distance))
        row = own.get((x, y, name))
        if zh := ours.get((m, x, y, name)) or (here[row][2] if row is not None else ""):
            out.append(f"npc\t{m}\t{x}\t{y}\t{name}\t{zh}")
            npcs += 1
        else:
            missing.append(f"npc\t{m}\t{x}\t{y}\t{name}")

    dialogue = 0
    speakers: dict[str, dict[str, int]] = {}
    extra_mobs = 0
    mobs_zh = dict(mobs)
    for path in sorted(glob.glob(os.path.join(args.dialogue, "*.tsv"))):
        with open(path, encoding="utf-8") as f:
            for line in f:
                line = line.rstrip("\r\n")
                # Rows still to translate (empty Chinese) are left out.
                # twro-text-all adds talk / sys / name rows (three cells) and
                # foe <English> <Chinese> (a name a script gives one monster),
                # answer <English> <Chinese> (what a text box waits for) and
                # mobname <id> <English> <Chinese> for monsters twRO's
                # navi_mob_tw.lub lacks (its own name stays first). {keep}
                # marks a row left in English on purpose (tools/twro_text/twro_text_check.py).
                if line.startswith("mate\t"):
                    out.append(line)  # a homunculus, an elemental, a mercenary: mates.tsv
                if line.startswith(("say\t", "menu\t", "term\t", "talk\t", "sys\t", "name\t", "foe\t", "answer\t")) and \
                        line.count("\t") == 2 and line.split("\t")[2] not in ("", "{keep}"):
                    out.append(line)
                    dialogue += 1
                    # "[Alberta Guide]\\n...": how the tables write a speaker who is no
                    # NPC by that name, for a page that is translated line by line.
                    kind, english, zh = line.split("\t")
                    who, said = (cell.split("\\n")[0] for cell in (english, zh))
                    if kind == "say" and "{*}" not in who and re.fullmatch(r"\[[^\[\]]+\]", who) and \
                            re.fullmatch(r"\[[^\[\]]+\]", said):
                        count = speakers.setdefault(who[1:-1], {})
                        count[said[1:-1]] = count.get(said[1:-1], 0) + 1
                elif line.startswith("mobname\t") and line.count("\t") == 3:
                    _, mob_id, _, zh = line.split("\t")
                    if zh and zh != "{keep}" and int(mob_id) not in mobs:
                        out.append(f"mob\t{mob_id}\t{zh}")
                        mobs_zh[int(mob_id)] = zh
                        extra_mobs += 1

    nouns: dict[str, str] = {}
    of_ours: list[tuple[str, str]] = []
    if args.appearance:
        with open(args.appearance, encoding="utf-8") as f:
            items = {i["id"]: i["name"] for i in json.load(f)["items"]}
        for kind, names, files in (("itemname", items, "item_db_*.yml"), ("mobname", mobs_zh, "mob_db.yml")):
            own = own_names.own(kind)
            for row_id, english in english_names(args.rathena, files):
                # "藍色藥水[活動專用]": a copy for an event, named as the plain item in English.
                name = names.get(row_id, "").strip()
                zh = re.sub(r"\s*\[[^\]]*專用\]$", "", name)
                if not re.search("[\u4e00-\u9fff]", zh) or not re.search("[A-Za-z]", english):
                    continue
                if name == own.get(row_id):
                    # "(2)" and "(日版)" only tell things of one name apart in a list.
                    of_ours.append((english, re.sub(r"\((?:\d+|[^()]*版)\)$", "", zh)))
                else:
                    nouns.setdefault(english, zh)
    for english, count in speakers.items():
        nouns.setdefault(english, max(count, key=count.get))
    for english, zh in of_ours:
        nouns.setdefault(english, zh)
    out.extend(f"noun\t{english}\t{zh}" for english, zh in nouns.items())

    out.extend(f"mate\t{mob_id}\t{english}\t{mobs_zh[mob_id]}"
               for mob_id, english in pet_names(args.rathena) if mob_id in mobs_zh)

    os.makedirs(os.path.dirname(os.path.abspath(args.out)), exist_ok=True)
    with open(args.out, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(most_words_first(out)) + "\n")
    if args.report:
        with open(args.report, "w", encoding="utf-8", newline="\n") as f:
            f.write("\n".join(missing) + "\n")
    print(f"{args.out}: {len(mobs)} + {extra_mobs} monsters, {npcs} NPCs, {dialogue} dialogue rows, {len(nouns)} item and monster names "
          f"({len(missing)} without a twRO name)", file=sys.stderr)


if __name__ == "__main__":
    main()
