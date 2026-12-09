#!/usr/bin/env python3
"""Writes the files still to translate for twro-text-all, and what translators need beside them.

docs/development/ro-client-features/twro-text-all.md explains the round.
Rows already translated in an existing file are kept (same rule as
extract_npc_text.py): re-running only adds new English.

Writes into tools/twro_text/tables/ (the table's sources, three or four columns):
  talk_NN.tsv        talk <TAB> English <TAB> Chinese  (npctalk, announce, ...;
                     extract_npc_text.extract_talk over every loaded script)
  sys_map_msg.tsv    sys <TAB> English <TAB> Chinese   (conf/msg_conf/map_msg.conf,
                     printf fields as {*})
  npc_names.tsv      name <TAB> English <TAB> Chinese  (visible NPC names the
                     map/cell table misses; tools/twro_text/twro_text_gaps.py)
  mob_names.tsv      mobname <TAB> id <TAB> English <TAB> Chinese
and the context translators read into build/twro_gaps/:
  map_msg_ref.tsv    id, English, rathena's own Simplified Chinese
                     (map_msg_chn.conf) to start from
  npc_names_context.tsv  name, NPC count, maps, sprites, scripts, the
                     Chinese names twRO gives NPCs of that English name
  mob_names_context.tsv  id, AegisName, name, level, maps, the twRO card name

usage: twro_text_prepare.py --rathena upstream/rathena --table build/twro_text.tsv
                            --appearance build/appearance_db.json --gaps build/twro_gaps
                            [--custom server/npc] [--batch 700]
"""

from __future__ import annotations

import argparse
import glob
import json
import os
import re
import sys
from collections import Counter, defaultdict

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import extract_npc_text as ex  # noqa: E402
import twro_text_gaps as gaps  # noqa: E402

DIALOGUE = os.path.join(HERE, "tables")


def read_existing(path: str, cols: int) -> tuple[list[str], dict[tuple, str]]:
    header, rows = [], {}
    if os.path.exists(path):
        for line in open(path, encoding="utf-8"):
            line = line.rstrip("\r\n")
            if line.startswith("#"):
                header.append(line)
                continue
            c = line.split("\t")
            if len(c) == cols:
                rows[tuple(c[:-1])] = c[-1]
    return header, rows


def write(path: str, header: list[str], keys: list[tuple], done: dict[tuple, str]):
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        for line in header:
            f.write(line + "\n")
        for key in keys:
            f.write("\t".join(key) + "\t" + done.get(key, "") + "\n")


def known_rows() -> set[tuple[str, str]]:
    """(kind, English) already in a file other than the ones written here."""
    out = set()
    for path in glob.glob(os.path.join(DIALOGUE, "*.tsv")):
        base = os.path.basename(path)
        if base.startswith(("talk_", "sys_", "npc_names", "mob_names")):
            continue
        for line in open(path, encoding="utf-8"):
            c = line.rstrip("\r\n").split("\t")
            if len(c) == 3 and not line.startswith("#"):
                out.add((c[0], c[1]))
    return out


def talk_files(scripts: list[str], root: str, batch: int):
    # Already translated talk rows, wherever they are now.
    done: dict[tuple, str] = {}
    for path in glob.glob(os.path.join(DIALOGUE, "talk_*.tsv")):
        done.update(read_existing(path, 3)[1])
    seen, order, source = set(), [], {}
    for script in scripts:
        rel = os.path.relpath(script, root).replace("\\", "/")
        for key in ex.extract_talk(script):
            if key in seen:
                continue
            seen.add(key)
            order.append(key)
            source[key] = rel
    for path in glob.glob(os.path.join(DIALOGUE, "talk_*.tsv")):
        os.remove(path)
    n = 0
    for at in range(0, len(order), batch):
        n += 1
        chunk = order[at:at + batch]
        scripts_in = sorted({source[k] for k in chunk})
        header = ["# twro-text-all: npctalk / unittalk / mapannounce / announce / areaannounce / "
                  "dispbottom / message / showscript / waitingroom text (tools/twro_text/twro_text_prepare.py)"]
        header += [f"# source: {s}" for s in scripts_in]
        write(os.path.join(DIALOGUE, f"talk_{n:02d}.tsv"), header, chunk, done)
    todo = sum(1 for k in order if not done.get(k))
    print(f"talk: {len(order)} rows in {n} files ({todo} to translate)", file=sys.stderr)


def sys_file(rathena: str, gaps_dir: str):
    def read_conf(path):
        out = {}
        for line in open(path, encoding="utf-8", errors="replace"):
            m = re.match(r"^(\d+):\s?(.*?)\s*$", line.rstrip("\r\n"))
            if m:
                out[int(m.group(1))] = m.group(2)
        return out
    en = read_conf(os.path.join(rathena, "conf", "msg_conf", "map_msg.conf"))
    chn = read_conf(os.path.join(rathena, "conf", "msg_conf", "map_msg_chn.conf"))
    path = os.path.join(DIALOGUE, "sys_map_msg.tsv")
    header, done = read_existing(path, 3)
    if not header:
        header = ["# twro-text-all: rathena conf/msg_conf/map_msg.conf, printf fields as {*} "
                  "(tools/twro_text/twro_text_prepare.py); reference: build/twro_gaps/map_msg_ref.tsv"]
    keys, seen = [], set()
    with open(os.path.join(gaps_dir, "map_msg_ref.tsv"), "w", encoding="utf-8", newline="\n") as ref:
        ref.write("id\tenglish_template\trathena_chn\n")
        for i, text in sorted(en.items()):
            t = ex.PRINTF.sub("{*}", text.replace("%%", "\x00")).replace("\x00", "%")
            if not ex.has_word(t):
                continue
            ref.write(f"{i}\t{t}\t{chn.get(i, '')}\n")
            key = ("sys", t)
            if key not in seen:
                seen.add(key)
                keys.append(key)
    write(path, header, keys, done)
    print(f"sys: {len(keys)} rows ({sum(1 for k in keys if not done.get(k))} to translate)", file=sys.stderr)


def name_file(rathena: str, table: str, scripts: list[str], gaps_dir: str):
    # twRO's Chinese for NPCs of the same English name (the map/cell rows).
    twro = defaultdict(Counter)
    npc_rows = set()
    for line in open(table, encoding="utf-8"):
        c = line.rstrip("\n").split("\t")
        if c[0] == "npc" and len(c) == 6:
            twro[c[4]][c[5]] += 1
            npc_rows.add((c[1], int(c[2]), int(c[3]), c[4]))
    missing = defaultdict(lambda: {"n": 0, "maps": Counter(), "sprites": Counter(), "scripts": Counter()})
    for path in scripts:
        rel = os.path.relpath(path, os.getcwd()).replace("\\", "/")
        for raw in open(path, encoding="utf-8", errors="replace"):
            m = gaps.HEADER.match(raw.strip("\r\n"))
            if not m:
                continue
            mp, x, y, kind, name, rest = m.groups()
            if kind in ("monster", "boss_monster", "warp", "warp2", "mapflag"):
                continue
            sprite = rest.split(",", 1)[0].split("{", 1)[0].strip()
            if sprite in gaps.HIDDEN_SPRITES or not sprite:
                continue
            shown = gaps.visible_name(name)
            if not shown or not re.search(r"[A-Za-z]", shown) or (mp, int(x), int(y), shown) in npc_rows:
                continue
            e = missing[shown]
            e["n"] += 1
            e["maps"][mp] += 1
            e["sprites"][sprite] += 1
            e["scripts"][rel] += 1
    path = os.path.join(DIALOGUE, "npc_names.tsv")
    header, done = read_existing(path, 3)
    if not header:
        header = ["# twro-text-all: NPC names by English name alone, for NPCs not at twRO's cell "
                  "(tools/twro_text/twro_text_prepare.py); context: build/twro_gaps/npc_names_context.tsv"]
    keys = [("name", n) for n in sorted(missing)]
    write(path, header, keys, done)
    with open(os.path.join(gaps_dir, "npc_names_context.tsv"), "w", encoding="utf-8", newline="\n") as f:
        f.write("name\tcount\tmaps\tsprites\tscripts\ttwro_same_name\n")
        for n in sorted(missing):
            e = missing[n]
            top = lambda c: ",".join(k for k, _ in c.most_common(4))
            cand = ";".join(f"{zh}({k})" for zh, k in twro[n].most_common(4))
            f.write(f"{n}\t{e['n']}\t{top(e['maps'])}\t{top(e['sprites'])}\t{top(e['scripts'])}\t{cand}\n")
    print(f"names: {len(keys)} ({sum(1 for k in keys if not done.get(k))} to translate)", file=sys.stderr)


def mob_file(rathena: str, table: str, appearance: str, scripts: list[str], gaps_dir: str):
    # twRO's own names (navi_mob_tw.lub); rows this file added to the table
    # before (build_twro_text.py turns mobname into mob rows) do not count.
    ours = set()
    mob_path = os.path.join(DIALOGUE, "mob_names.tsv")
    if os.path.exists(mob_path):
        for line in open(mob_path, encoding="utf-8"):
            c = line.split("\t")
            if c[0] == "mobname":
                ours.add(int(c[1]))
    twro_zh = {}
    for line in open(table, encoding="utf-8"):
        c = line.rstrip("\n").split("\t")
        if c[0] == "mob" and int(c[1]) not in ours:
            twro_zh[int(c[1])] = c[2]
    have = set(twro_zh)
    spawned = defaultdict(Counter)
    script_name = {}
    # Spawned by a script line (map,x,y monster ...) or by the monster /
    # areamonster commands (rathena doc/script_commands.txt) instances and
    # events use: monster "<map>",<x>,<y>,"<name>",<mob id>,<amount>...
    command = re.compile(r'\b(?:monster|areamonster)\s*\(?\s*([^;]*?)"((?:[^"\\]|\\.)*)"\s*,\s*(\d{4,5})\s*,')
    for path in scripts:
        src = open(path, encoding="utf-8", errors="replace").read()
        for raw in src.splitlines():
            m = gaps.HEADER.match(raw)
            if m and m.group(4) in ("monster", "boss_monster"):
                mid = re.match(r"\s*(\d+)", m.group(6))
                if mid:
                    spawned[int(mid.group(1))][m.group(1)] += 1
        for m in command.finditer(src):
            mp = re.match(r'\s*"([^"]*)"', m.group(1))
            mid = int(m.group(3))
            spawned[mid][mp.group(1) if mp else "(script)"] += 1
            script_name.setdefault(mid, m.group(2))
    # mob_db: id -> AegisName, Name, Level, card drop (rathena db/re/mob_db.yml).
    info = {}
    cur = None
    for line in open(os.path.join(rathena, "db", "re", "mob_db.yml"), encoding="utf-8"):
        m = re.match(r"\s+- Id: (\d+)", line)
        if m:
            cur = {"id": int(m.group(1)), "drops": []}
            info[cur["id"]] = cur
            continue
        if cur is None:
            continue
        for key in ("AegisName", "Name", "Level"):
            m = re.match(rf"\s+{key}: (.*)", line)
            if m and key not in cur:
                cur[key] = m.group(1).strip()
        m = re.match(r"\s+- Item: (\S+)", line)
        if m:
            cur["drops"].append(m.group(1))
    items = json.load(open(appearance, encoding="utf-8"))["items"]
    zh_by_id = {i["id"]: i.get("name", "") for i in items}
    aegis_item = {}
    for path in ("item_db_etc.yml", "item_db_equip.yml", "item_db_usable.yml"):
        cid = None
        full = os.path.join(rathena, "db", "re", path)
        if not os.path.exists(full):
            continue
        for line in open(full, encoding="utf-8"):
            m = re.match(r"\s+- Id: (\d+)", line)
            if m:
                cid = int(m.group(1))
            m = re.match(r"\s+AegisName: (\S+)", line)
            if m and cid is not None:
                aegis_item[m.group(1)] = cid
    header, done = [], {}
    if os.path.exists(mob_path):
        for line in open(mob_path, encoding="utf-8"):
            line = line.rstrip("\r\n")
            if line.startswith("#"):
                header.append(line)
                continue
            c = line.split("\t")
            if len(c) == 4:
                done[(c[0], c[1], c[2])] = c[3]
    if not header:
        header = ["# twro-text-all: monster names twRO's navi_mob_tw.lub lacks, by mob ID "
                  "(tools/twro_text/twro_text_prepare.py); context: build/twro_gaps/mob_names_context.tsv"]
    # Same English name as a monster twRO names (arena, instance and event
    # copies of field monsters): its Chinese, for the translator to confirm.
    same_name = defaultdict(Counter)
    for mid, zh in twro_zh.items():
        if info.get(mid, {}).get("Name"):
            same_name[info[mid]["Name"].lower()][zh] += 1
    keys = []
    with open(os.path.join(gaps_dir, "mob_names_context.tsv"), "w", encoding="utf-8", newline="\n") as f:
        f.write("id\taegis\tname\tlevel\tmaps\ttwro_card_name\tscript_name\ttwro_same_name\n")
        for mid in sorted(spawned):
            if mid in have:
                continue
            i = info.get(mid, {})
            if not i.get("Name") and mid not in script_name:
                continue
            card = ""
            for d in i.get("drops", []):
                if d.endswith("_Card") and d in aegis_item:
                    card = zh_by_id.get(aegis_item[d], "")
            name = i.get("Name") or script_name[mid]
            same = ";".join(f"{zh}({k})" for zh, k in same_name[name.lower()].most_common(3))
            keys.append(("mobname", str(mid), name))
            f.write(f"{mid}\t{i.get('AegisName', '')}\t{name}\t{i.get('Level', '')}\t"
                    f"{','.join(k for k, _ in spawned[mid].most_common(4))}\t{card}\t"
                    f"{script_name.get(mid, '')}\t{same}\n")
    write(mob_path, header, keys, done)
    print(f"monsters: {len(keys)} ({sum(1 for k in keys if not done.get(k))} to translate)", file=sys.stderr)


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--rathena", required=True)
    ap.add_argument("--table", required=True)
    ap.add_argument("--appearance", required=True)
    ap.add_argument("--gaps", required=True)
    ap.add_argument("--custom")
    ap.add_argument("--batch", type=int, default=700)
    args = ap.parse_args()
    os.makedirs(args.gaps, exist_ok=True)
    scripts = gaps.loaded_scripts(args.rathena, args.custom)
    root = os.getcwd()
    talk_files(scripts, root, args.batch)
    sys_file(args.rathena, args.gaps)
    name_file(args.rathena, args.table, scripts, args.gaps)
    mob_file(args.rathena, args.table, args.appearance, scripts, args.gaps)


if __name__ == "__main__":
    main()
