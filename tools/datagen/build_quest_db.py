#!/usr/bin/env python3
"""Builds quest_db.tsv for ro_client's quest window.

Reads System/OngoingQuestInfoList_True.lub (the table roBrowserLegacy loads in
src/DB/DBManager.js getQuestInfo: Title, Summary, Description, RewardEXP,
RewardJEXP, NpcSpr, NpcPosX, NpcPosY) through ro_lub_dump and writes one line
per quest:

    id <TAB> title <TAB> summary <TAB> description <TAB> base exp <TAB> job exp <TAB> npc <TAB> x <TAB> y

Description lines are joined with "\\n" (a backslash and an n). Backslashes in
the text are not escaped on purpose: twRO quests 18243-18251 write a literal
"\\n" before <TIPBOX> where a line break is meant (inference from the text),
and ro_client quest_window.cpp unescape turns it into one. Text in
the twRO table is Big5 (CP950, --codec): decoding each string as UTF-8 first
turned the few Big5 strings that also happen to be valid UTF-8 into wrong
characters. Colour codes like ^ff0000 are left for the client to strip.

usage: build_quest_db.py --lub-tool ro_lub_dump.exe LUB [LUB ...] > quest_db.tsv
"""

import argparse
import json
import os
import subprocess
import sys


CODEC = "cp950"


def text(value, codec=CODEC):
    if isinstance(value, dict) and "bytes_hex" in value:
        return bytes.fromhex(value["bytes_hex"]).decode(codec, errors="replace")
    if isinstance(value, bool):
        return str(int(value))
    if isinstance(value, (int, float)):
        return str(int(value)) if int(value) == value else str(value)
    return value if isinstance(value, str) else ""


def clean(value):
    # No "\\" escape: see the module docstring (a literal \n in the text is
    # meant as a line break).
    return value.replace("\t", " ").replace("\r", "").replace("\n", "\\n")


def numeric_key(pair):
    """Lua array order: lua_next walks the table in hash order, not 1, 2, 3."""
    key = pair[0] if isinstance(pair, list) and pair else None
    return (0, key) if isinstance(key, (int, float)) and not isinstance(key, bool) else (1, 0)


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--lub-tool", type=os.path.abspath, required=True)
    parser.add_argument("--codec", default=CODEC, help="code page of the lub text (default cp950, twRO)")
    parser.add_argument("lubs", nargs="+")
    args = parser.parse_args()

    def text_of(value):
        return text(value, args.codec)

    quests = {}
    for lub in args.lubs:
        data = json.loads(subprocess.check_output([args.lub_tool, lub], encoding="utf-8"))
        table = data.get("QuestInfoList")
        if table is None:
            print(f"{lub}: no QuestInfoList table", file=sys.stderr)
            continue
        for key, fields in table:
            if not isinstance(fields, list) or not isinstance(key, (int, float)):
                continue
            values = dict((k, v) for k, v in fields if isinstance(k, str))
            description = values.get("Description", [])
            if isinstance(description, list):
                lines = sorted((p for p in description if isinstance(p, list) and len(p) == 2), key=numeric_key)
                description = "\n".join(text_of(line) for _, line in lines)
            else:
                description = text_of(description)
            quests[int(key)] = [
                text_of(values.get("Title", "")),
                text_of(values.get("Summary", "")),
                description,
                text_of(values.get("RewardEXP", "")),
                text_of(values.get("RewardJEXP", "")),
                text_of(values.get("NpcSpr", "")),
                text_of(values.get("NpcPosX", "")),
                text_of(values.get("NpcPosY", "")),
            ]

    out = sys.stdout.buffer
    for quest_id in sorted(quests):
        line = "\t".join([str(quest_id)] + [clean(v) for v in quests[quest_id]]) + "\n"
        out.write(line.encode("utf-8"))
    print(f"{len(quests)} quests", file=sys.stderr)


if __name__ == "__main__":
    main()
