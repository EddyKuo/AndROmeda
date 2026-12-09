#!/usr/bin/env python3
"""Checks translated rows in tools/twro_text/tables/*.tsv the way ro_client reads them.

For every row with a Chinese cell (say, menu, term, talk, sys, name, mobname):
  - the same number of {*} as the English (ro_client/src/locale/twro_text.cpp fills
    them in order);
  - the same number of ^RRGGBB colour codes;
  - the Chinese is not left as the English, unless the row is marked
    "{keep}" on purpose (a language the scripts make up, a word players type);
  - no Simplified-only characters (a short list of common ones; the client
    shows Traditional Chinese, Taiwan wording: docs/development/ro-client-features/twro-text-all.md);
  - no TAB or stray newline inside a cell.
Empty Chinese is counted, not an error (still to translate), unless --strict.

usage: twro_text_check.py [--strict] FILE.tsv...
exit status 1 when any row fails.
"""

from __future__ import annotations

import re
import sys

sys.stdout.reconfigure(encoding="utf-8", errors="replace")

SIMPLIFIED = set(
    "这们说时来对会为发还进过门间东车从让给问应开关题实现动学习长头爱战级经验钱买卖务认识银场边岛龙鸟马鱼带装备点处气换号码输机帮组队获饭师样吗将军队这个"
    "钟钥锁杀伤疗药剂护剑枪弹灵复苏宝贝礼币赏奖励领导获胜败负赢输赛业产艺术区县乡镇号头发颜脸觉谢请让谁谈话读写书报纸画图"
)
COLOR = re.compile(r"\^[0-9A-Fa-f]{6}")


def check(path: str, strict: bool) -> tuple[int, int, int]:
    bad = empty = done = 0
    for n, line in enumerate(open(path, encoding="utf-8"), 1):
        line = line.rstrip("\r\n")
        if not line or line.startswith("#"):
            continue
        c = line.split("\t")
        if c[0] == "mobname":
            if len(c) != 4:
                print(f"{path}:{n}: mobname needs 4 cells, has {len(c)}")
                bad += 1
                continue
            english, chinese = c[2], c[3]
        elif c[0] in ("say", "menu", "term", "talk", "sys", "name"):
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
        if chinese == english and re.search(r"[A-Za-z]{3}", english):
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
    files = [a for a in args if a != "--strict"]
    if not files:
        sys.exit(__doc__)
    total_bad = total_empty = total_done = 0
    for path in files:
        bad, empty, done = check(path, strict)
        total_bad += bad
        total_empty += empty
        total_done += done
    print(f"{len(files)} files: {total_done} translated, {total_empty} empty, {total_bad} problems")
    sys.exit(1 if total_bad else 0)


if __name__ == "__main__":
    main()
