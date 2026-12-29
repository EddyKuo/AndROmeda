#!/usr/bin/env python3
"""Checks translated rows in tools/twro_text/tables/*.tsv the way ro_client reads them.

For every row with a Chinese cell (say, menu, term, talk, sys, name, mobname, and
the itemname, skillname, statusname and itemtext of own_*.tsv):
  - the same number of {*} as the English (ro_client/src/locale/twro_text.cpp fills
    them in order);
  - the same number of ^RRGGBB colour codes;
  - the same tags of the client's markup (<NAVI>, <INFO>, <URL>, <B>, <FONT ...>: MARKUP)
    with the same <INFO> contents: a map, a cell or an item number is no text;
  - the Chinese is not left as the English, unless the row is marked
    "{keep}" on purpose (a language the scripts make up, a word players type);
  - no Simplified-only characters (a short list of common ones; the client
    shows Traditional Chinese, Taiwan wording: docs/3-features/34-text/342-twro-text-all.md);
  - no TAB or stray newline inside a cell;
  - no Chinese answer to a text box stands for two English ones (the first row would win).
Empty Chinese is counted, not an error (still to translate), unless --strict.

Names of our own (own_*.tsv, tools/twro_text/own_names.py) are held to more:
  - every character is in Big5 (CP950), which the Simplified-only ones are not;
  - no English word is left, but for what is an abbreviation or a mark in twRO's
    own names too (LATIN);
  - no ID twice, and no two items, skills or statuses of one name;
  - with --official TABLES (the folder with appearance_db.json and
    agent_catalog.tsv as they are built): none has the name of another item of the
    server, or of another skill or status, that twRO names itself. ro-agent finds
    things by their name, and refuses one that means two. Rows that the tables name
    otherwise are told: twRO has a name by now, or ours changed after the build.

usage: twro_text_check.py [--strict] [--official TABLES] FILE.tsv|FOLDER...
exit status 1 when any row fails.
"""

from __future__ import annotations

import json
import re
import sys
import unicodedata
from pathlib import Path

from own_names import CHINESE

sys.stdout.reconfigure(encoding="utf-8", errors="replace")

SIMPLIFIED = set(
    "这们说时来对会为发还进过门间东车从让给问应开关题实现动学习长头爱战级经验钱买卖务认识银场边岛龙鸟马鱼带装备点处气换号码输机帮组队获饭师样吗将军队这个"
    "钟钥锁杀伤疗药剂护剑枪弹灵复苏宝贝礼币赏奖励领导获胜败负赢输赛业产艺术区县乡镇号头发颜脸觉谢请让谁谈话读写书报纸画图"
)
#: Latin words that stay: twRO writes them so itself, or they are marks, models and names of teams and events.
LATIN = set(
    "Lv HP SP MVP BOSS NPC GM RO ROS ROC RWC RCC RJC RTC RPC RMSC RKC RG RAG ROK ROL OSM PLUS ID EP EX LOVA LT DI YSF TH "
    "ABR STR INT VIT DEX AGI LUK POW SPL STA WIS CON CRT ATK MATK DEF MDEF JOB MS bRO TW KVM IDN VIP VVIP SVIP FA GGH BE "
    "XO GvG GF TE PVP DS PRO ECO DJ RUSH BJ ELEVEN INVEN Festi Snow Flora Winter G-Star RSX THRO SSD UP OS FAW NP THM TLI "
    "TKC TRP TBG TBM RC GC DR RSX EL EN EA".split())
WORD = re.compile(r"[A-Z]-[A-Z][a-z]+|[A-Za-z]{2,}")
ROMAN = re.compile(r"[IVX]+")
OWN = ("itemname", "skillname", "statusname", "itemtext", "itemline")
COLOR = re.compile(r"\^[0-9A-Fa-f]{6}")
#: What the client takes for a tag (ro_client/src/ui/npc_markup.cpp); "<item name>" is a text to translate.
MARKUP = re.compile(r"</?(?:NAVI|INFO|URL|ITEM|ITEML|ITEMLINK|TIPBOX|B|I|U|FONT(?: [^<>]*)?)>", re.I)
INFO = re.compile(r"<INFO>(.*?)</INFO>", re.I | re.S)


def lines(path: str) -> list[str]:
    return Path(path).read_text(encoding="utf-8").split("\n")


def tags(text: str) -> tuple[list[str], list[str]]:
    """The tags of a text and what its <INFO> say, in any order: a sentence may be turned round in Chinese."""
    return sorted(MARKUP.findall(text)), sorted(INFO.findall(text))


def answer_key(text: str) -> str:
    """As ro_client/src/locale/twro_text.cpp answer_key(): these marks and all ASCII ones do not count."""
    text = unicodedata.normalize("NFKC", re.sub("[　、。〈〉《》「」『』！（），．－：；？～・·…—]", "", text)).lower()
    return "".join(ch for ch in text if ord(ch) > 127 or ch.isalnum())


def answers_twice(paths: list[str]) -> int:
    """Chinese that a player types for two different English answers."""
    bad, seen = 0, {}
    for path in paths:
        for n, line in enumerate(lines(path), 1):
            c = line.rstrip("\r\n").split("\t")
            if c[0] != "answer" or len(c) != 3 or c[2] in ("", "{keep}"):
                continue
            key = answer_key(c[2])
            if seen.setdefault(key, c[1]) != c[1]:
                print(f"{path}:{n}: {c[2]} already stands for {seen[key]}, not for {c[1]}")
                bad += 1
    return bad


def folded(name: str) -> str:
    """Two names that ro-agent takes for one (ro_agent/config/catalog.py)."""
    return re.sub(r"\s+", "", unicodedata.normalize("NFKC", name)).casefold()


def own_problems(kind: str, chinese: str) -> list[str]:
    problems = []
    try:
        chinese.replace("\\n", "").encode("cp950")
    except UnicodeEncodeError as error:
        problems.append(f"not in Big5: {chinese[error.start:error.end]}")
    if kind not in ("itemtext", "itemline"):
        left = [word for word in WORD.findall(chinese) if word not in LATIN and not ROMAN.fullmatch(word)]
        if left:
            problems.append("English left: " + " ".join(left))
    return problems


def twice(paths: list[str]) -> int:
    """IDs and names that our own tables give twice."""
    bad, ids, names = 0, {}, {}
    for path in paths:
        for n, line in enumerate(lines(path), 1):
            c = line.rstrip("\r\n").split("\t")
            if c[0] not in OWN or len(c) != 4 or not c[3]:
                continue
            seen = [(ids, c[1], "ID")] + ([(names, folded(c[3]), "name")] if c[0] not in ("itemtext", "itemline") else [])
            for table, key, what in seen:
                if (c[0], key) in table:
                    print(f"{path}:{n}: {what} {key} is already in {table[c[0], key]}")
                    bad += 1
                table[c[0], key] = f"{path}:{n}"
    return bad


def official(paths: list[str], tables: Path) -> int:
    """Our names that are the name of another thing in the tables as they are built."""
    ours: dict[str, dict[int, str]] = {kind: {} for kind in OWN}
    for path in paths:
        for line in lines(path):
            c = line.rstrip("\r\n").split("\t")
            if c[0] in OWN and len(c) == 4 and c[3]:
                ours[c[0]][int(c[1])] = c[3]
    data = json.loads((tables / "appearance_db.json").read_text(encoding="utf-8"))
    shown = {kind: {row["id"]: row["name"] for row in data[key]}
             for kind, key in (("itemname", "items"), ("skillname", "skills"), ("statusname", "statuses"))}
    # The client also knows items that the server has not; nobody can mean those.
    rows = (line.split("\t", 2) for line in open(tables / "agent_catalog.tsv", encoding="utf-8"))
    served = {int(c[1]) for c in rows if c[0] == "item"}
    shown["itemname"] = {number: name for number, name in shown["itemname"].items() if number in served}
    bad = done = 0
    for kind, names in shown.items():
        theirs = {folded(name): number for number, name in names.items() if name != ours[kind].get(number)}
        for number, name in ours[kind].items():
            if CHINESE.search(names.get(number, "")) and names[number] != name:
                print(f"{kind} {number}: {names[number]} in the tables, {name} in ours")
                done += 1
            elif (other := theirs.get(folded(name))) is not None:
                print(f"{kind} {number}: {name} is already the name of {other}")
                bad += 1
    if done:
        print(f"{done} named otherwise in the tables: twRO has a name by now, or ours changed after the build")
    return bad


def check(path: str, strict: bool) -> tuple[int, int, int]:
    bad = empty = done = 0
    for n, line in enumerate(lines(path), 1):
        line = line.rstrip("\r\n")
        if not line or line.startswith("#"):
            continue
        c = line.split("\t")
        if c[0] in ("mobname", "mate") or c[0] in OWN:
            if len(c) != 4:
                print(f"{path}:{n}: {c[0]} needs 4 cells, has {len(c)}")
                bad += 1
                continue
            english, chinese = c[2], c[3]
        elif c[0] == "npc":
            if len(c) != 6:
                print(f"{path}:{n}: npc needs 6 cells, has {len(c)}")
                bad += 1
                continue
            english, chinese = c[4], c[5]
        elif c[0] in ("say", "menu", "term", "talk", "sys", "name", "foe", "answer"):
            if len(c) != 3:
                print(f"{path}:{n}: needs 3 cells, has {len(c)}")
                bad += 1
                continue
            english, chinese = c[1], c[2]
        else:
            print(f"{path}:{n}: unknown kind {c[0]!r}")
            bad += 1
            continue
        if not chinese:
            empty += 1
            if strict:
                print(f"{path}:{n}: empty")
                bad += 1
            continue
        done += 1
        problems = []
        if chinese == "{keep}":
            continue
        if c[0] != "term" and english.count("{*}") != chinese.count("{*}"):
            problems.append(f"{{*}} {english.count('{*}')} vs {chinese.count('{*}')}")
        if len(COLOR.findall(english)) != len(COLOR.findall(chinese)):
            problems.append(f"colour codes {len(COLOR.findall(english))} vs {len(COLOR.findall(chinese))}")
        if tags(english) != tags(chinese):
            problems.append("tags or <INFO> differ")
        if c[0] in OWN or path.replace("\\", "/").endswith("/own_mobs.tsv"):
            problems += own_problems(c[0], chinese)
        elif chinese == english and re.search(r"[A-Za-z]{3}", english):
            problems.append("left in English (write {keep} if on purpose)")
        simp = sorted({ch for ch in chinese if ch in SIMPLIFIED})
        if simp:
            problems.append("Simplified characters " + "".join(simp))
        if problems:
            print(f"{path}:{n}: " + "; ".join(problems) + f" | {english[:60]} | {chinese[:60]}")
            bad += 1
    return bad, empty, done


def main():
    args = sys.argv[1:]
    strict = "--strict" in args
    tables = None
    if "--official" in args:
        at = args.index("--official")
        tables = Path(args[at + 1])
        del args[at:at + 2]
    files = [str(file) for a in args if a != "--strict"
             for file in (sorted(Path(a).glob("*.tsv")) if Path(a).is_dir() else [a])]
    if not files:
        sys.exit(__doc__)
    total_bad = total_empty = total_done = 0
    for path in files:
        bad, empty, done = check(path, strict)
        total_bad += bad
        total_empty += empty
        total_done += done
    total_bad += twice(files) + answers_twice(files)
    if tables:
        total_bad += official(files, tables)
    print(f"{len(files)} files: {total_done} translated, {total_empty} empty, {total_bad} problems")
    sys.exit(1 if total_bad else 0)


if __name__ == "__main__":
    main()
