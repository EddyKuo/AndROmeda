#!/usr/bin/env python3
"""Every page and option of the loaded NPC scripts as ro_client shows it.

twro_text_gaps.py looks for texts without a row. This one asks the other way
round: it sends each text through the client's own lookup (ro_twro_text_replay)
and reads what comes out, so it also finds a row that a more general pattern
hides, and a line that a wildcard filled with English.

It prints
  - each line and option that has an English word and no Chinese, but for those
    that a table keeps on purpose ({keep});
  - each menu with two options that the client shows with the same words: the
    player cannot tell them apart.

usage: twro_text_sweep.py --rathena upstream/rathena --table build/twro_text.tsv
           --replay build/ro_client/Release/ro_twro_text_replay.exe
           [--custom ro_server/data/import/npc] [--show N]
Texts that a script puts together from variables stand here with {*}.
What a script only keeps in a variable is looked at as well. Not everything in
there is for the player to read: map codes and the effects of items (bonus ...)
are left out. A piece that has a row of another kind is in order (a broadcast is
a talk row, and this tool asks for say and menu rows only).
exit status 1 when two options look the same.
"""

from __future__ import annotations

import argparse
import re
import subprocess
import sys
import tempfile
from collections import defaultdict
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import extract_npc_text
import script_text
import twro_text_gaps
import twro_text_parts

sys.stdout.reconfigure(encoding="utf-8", errors="replace")

STRING = r'"(?:[^"\\]|\\.)*"'
CALL = re.compile(rf'\b(?:select|prompt)\s*\(((?:[^()"]|{STRING}|\((?:[^()"]|{STRING})*\))*)\)')
COMMENT = re.compile(rf"({STRING})|/\*.*?\*/|//[^\n]*", re.S)
BONUS = re.compile(r"\bbonus\d?\s+b[A-Z]")
CHINESE = re.compile("[\u3400-\u9fff]")


def menus(script: str) -> list[tuple[int, list[str]]]:
    """The menus of a script that have nothing but texts in them: the line and the options."""
    found = []
    script = COMMENT.sub(lambda m: m[1] or "\n" * m[0].count("\n"), script)
    for call in CALL.finditer(script):
        if re.search(r"[^\s,]", re.sub(STRING, "", call[1])):
            continue  # variables: what they hold is not known here
        options = [option.replace('\\"', '"') for text in re.findall(STRING, call[1]) for option in text[1:-1].split(":")]
        found.append((script.count("\n", 0, call.start()) + 1, [option for option in options if option.strip()]))
    return found


def texts(path: str) -> tuple[str, list[tuple[str, str]], list[tuple[str, str]], list[tuple[int, list[str]]]]:
    """What a script says, what it keeps in variables, and its menus."""
    rows = extract_npc_text.extract(path)
    rows = rows[0] if isinstance(rows, tuple) else rows
    said, held = ([(row[0], row[1].replace("\n", "\\n")) for row in found if row[0] in ("say", "menu") and "\t" not in row[1]]
                  for found in (rows, twro_text_parts.scan(path)))
    return path, said, held, menus(script_text.read(path))


def map_codes(rathena: str) -> set[str]:
    lines = Path(rathena, "db", "map_index.txt").read_text(encoding="utf-8", errors="replace").splitlines()
    return {line.split()[0] for line in lines if line.strip() and not line.startswith("//")}


def rows_with_chinese(table: str) -> dict[str, set[str]]:
    """Of which kinds the rows of an English text are."""
    found = defaultdict(set)
    with open(table, encoding="utf-8") as rows:
        for row in (line.rstrip("\r\n").split("\t") for line in rows):
            if len(row) == 3 and CHINESE.search(row[2]):
                found[row[1]].add(row[0])
    return found


def is_code(text: str, maps: set[str]) -> bool:
    """No words for the player: extract_npc_text.py takes every list of texts for a menu."""
    return text in maps or bool(BONUS.search(text))


def twins(options: list[str], shown: dict[str, str]) -> list[tuple[str, list[str]]]:
    """What the client shows for two different options, and the two."""
    same = defaultdict(set)
    for option in options:
        same[shown.get(option, option)].add(option)
    return [(chinese, sorted(english)) for chinese, english in same.items() if len(english) > 1]


def kept(tables: Path) -> set[str]:
    lines = (line.rstrip("\r\n").split("\t") for table in tables.glob("*.tsv") for line in open(table, encoding="utf-8"))
    return {cells[1] for cells in lines if len(cells) == 3 and cells[2] == "{keep}"}


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    for name in ("rathena", "table", "replay"):
        parser.add_argument("--" + name, required=True)
    parser.add_argument("--custom")
    parser.add_argument("--show", type=int, default=40, help="how many of a kind to print")
    args = parser.parse_args()

    scripts = twro_text_gaps.loaded_scripts(args.rathena, args.custom)
    maps, rows = map_codes(args.rathena), rows_with_chinese(args.table)
    pages, choices, where, spoken = {}, {}, [], set()
    with ProcessPoolExecutor(8) as pool:
        for path, said, held, asked in pool.map(texts, scripts, chunksize=8):
            spoken.update(said)
            for kind, text in said + held:
                if not is_code(text, maps):
                    (pages if kind == "say" else choices).setdefault(text, Path(path).name)
            for line, options in asked:
                where.append((f"{Path(path).name}:{line}", options))
                for option in options:
                    choices.setdefault(option, Path(path).name)

    with tempfile.TemporaryDirectory() as folder:
        asked_file, out = Path(folder, "asked.tsv"), Path(folder, "out.tsv")
        asked_file.write_text("".join([f"{page}\t\n" for page in pages] + [f"\t{option}\n" for option in choices]),
                              encoding="utf-8", newline="\n")
        subprocess.run([Path(args.replay).resolve(), "--all", args.table, out, asked_file], check=True)
        looked_up = [line.split("\t") for line in out.read_bytes().decode("utf-8", "replace").split("\n") if line]

    keep = kept(Path(__file__).resolve().parent / "tables")
    left = defaultdict(list)
    shown = {}
    for kind, english, chinese in (row for row in looked_up if len(row) == 3):
        if kind == "menu":
            shown[english] = chinese
        if (kind, english) not in spoken and rows.get(english, set()) - {kind}:
            continue
        plain = re.sub(r"<INFO>.*?</INFO>|<[^>]*>|\^[0-9A-Fa-f]{6}", " ", chinese)
        if re.search("[A-Za-z]{3}", plain) and not CHINESE.search(plain) and english not in keep and chinese not in keep:
            left[kind].append((chinese, (pages if kind == "say" else choices).get(english, "")))
    for kind, lines in left.items():
        print(f"== {kind}: {len(lines)} still in English")
        for chinese, script in lines[:args.show]:
            print(f"  {chinese[:140]}  | {script}")

    seen = {(chinese, *english): place for place, options in reversed(where) for chinese, english in twins(options, shown)}
    for (chinese, *english), place in seen.items():
        print(f"{place}: shown alike as {chinese}: {english}")
    print(f"{len(scripts)} scripts, {len(pages)} pages, {len(choices)} options, {len(where)} menus: "
          f"{sum(map(len, left.values()))} lines in English, {len(seen)} menus with twins")
    return 1 if seen else 0


if __name__ == "__main__":
    sys.exit(main())
