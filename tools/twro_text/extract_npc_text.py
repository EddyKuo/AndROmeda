#!/usr/bin/env python3
"""Extracts the dialogue of rathena NPC scripts as rows to translate.

ro_client shows NPC dialogue a page at a time: the lines said (`mes`) since
the last next / close / menu are looked up as one block in twro_text.tsv
(ro_client/src/locale/twro_text.hpp). This tool writes those blocks as they appear
in a script, one row each, for a translator to fill in:

    say <TAB> English lines (joined by \\n) <TAB> Chinese (empty: to translate)
    menu <TAB> English option <TAB> Chinese

* A block is a run of `mes` statements with nothing else between them; any
  other statement (next, close, if, a label, a case...) ends it, and so
  does a line that is only a variable (`mes .@text$;`). At run time
  blocks that follow each other without a page break are found one after
  the other (TwroText::dialogue), so a block cut by an `if` still matches.
* A part of a line that is not a string literal (a player name, a number, a
  variable) becomes {*}; the Chinese puts {*} where it goes, in order.
* Menu options: the string literals of select(), prompt(), menu and
  setarray ...$ (rathena builds Kafra menus with setarray), split at ':'.
* Terms: the place names passed to F_Navi("name", "map,x,y") (guides).
  F_Navi returns a <NAVI>[name]... link the client shows as "[name]", which
  fills a {*}; ro_client translates such fills through the term rows.

Rows already in the output file keep their Chinese; new rows are appended
with an empty Chinese cell, so the tool can be run again after a script
changes. Rows with an empty Chinese cell are skipped by build_twro_text.py.
A row already in another .tsv beside OUT is not added again (the client
merges all of them), so a long script can be split over several files.

usage: extract_npc_text.py OUT.tsv SCRIPT.txt [SCRIPT.txt...]
"""

from __future__ import annotations

import os
import re
import sys


def statements(src: str):
    """Yields (text, ends_with) pieces split at ; { } outside strings and comments."""
    out, i, n = [], 0, len(src)
    buf = []
    while i < n:
        c = src[i]
        if c == '"':
            j = i + 1
            while j < n and src[j] != '"':
                j += 2 if src[j] == "\\" else 1
            buf.append(src[i:j + 1])
            i = j + 1
            continue
        if src.startswith("//", i):
            j = src.find("\n", i)
            i = n if j < 0 else j
            continue
        if src.startswith("/*", i):
            j = src.find("*/", i + 2)
            i = n if j < 0 else j + 2
            continue
        if c in ";{}":
            text = "".join(buf).strip()
            if text:
                out.append(text)
            out.append(c)
            buf = []
            i += 1
            continue
        buf.append(c)
        i += 1
    if "".join(buf).strip():
        out.append("".join(buf).strip())
    return out


STRING = re.compile(r'"((?:[^"\\]|\\.)*)"')


def unquote(s: str) -> str:
    # A TAB inside a string (rathena/npc/cities/splendide.txt:422) would split
    # the row: the client sees it as whitespace, so a space keeps the key.
    return s.replace('\\"', '"').replace("\\\\", "\\").replace("\t", " ")


def split_top(expr: str, sep: str) -> list[str]:
    """Splits at `sep` outside strings and parentheses."""
    parts, depth, cur, i = [], 0, [], 0
    while i < len(expr):
        c = expr[i]
        if c == '"':
            m = STRING.match(expr, i)
            if m:
                cur.append(m.group(0))
                i = m.end()
                continue
        if c in "([":
            depth += 1
        elif c in ")]":
            depth -= 1
        if c == sep and depth == 0:
            parts.append("".join(cur).strip())
            cur = []
        else:
            cur.append(c)
        i += 1
    parts.append("".join(cur).strip())
    return parts


def template(expr: str) -> str | None:
    """A mes argument: literals kept, anything else {*}; None when no literal."""
    out, literal = [], False
    for token in split_top(expr, "+"):
        m = STRING.fullmatch(token.strip())
        if m:
            out.append(unquote(m.group(1)))
            literal = True
        elif not out or out[-1] != "{*}":
            out.append("{*}")
    return "".join(out) if literal else None


MES = re.compile(r"(?:^|[\s)])mes\s+(.*)$", re.S)
MENU_CALL = re.compile(r"\b(?:select|prompt)\s*\((.*)\)", re.S)


def menu_options(stmt: str) -> list[str]:
    found = []
    sources = []
    m = MENU_CALL.search(stmt)
    if m:
        sources.append(m.group(1))
    if re.match(r"^(?:.*\s)?menu\s", stmt, re.S):
        sources.append(stmt)
    if re.match(r"^(?:.*\s)?setarray\s+\S+\$", stmt, re.S):
        sources.append(stmt)
    for src in sources:
        for lit in STRING.findall(src):
            for option in unquote(lit).split(":"):
                option = option.strip()
                if option and re.search(r"[A-Za-z]", option):
                    found.append(option)
    return found


def extract(path: str):
    with open(path, encoding="utf-8", errors="replace") as f:
        src = f.read()
    rows, block = [], []

    def flush():
        if block:
            rows.append(("say", "\\n".join(block)))
            block.clear()

    for stmt in statements(src):
        m = MES.search(stmt) if stmt not in ";{}" else None
        if m:
            # A control prefix (if (...), case 1:, a label) before mes ends the block.
            prefix = stmt[: m.start(1)].rsplit("mes", 1)[0].strip()
            if prefix:
                flush()
            for arg in split_top(m.group(1), ","):
                line = template(arg)
                if line is not None:
                    block.append(line)
                else:
                    flush()  # only a variable: the lines around it are looked up on their own
            continue
        if stmt == ";":
            continue  # the end of a mes statement keeps the block going
        flush()
        if stmt not in ";{}":
            for option in menu_options(stmt):
                rows.append(("menu", option))
    flush()
    for m in re.finditer(r'F_Navi\(\s*"((?:[^"\\]|\\.)*)"\s*,', src):
        rows.append(("term", unquote(m.group(1))))
    return rows


# twro-text-all: what scripts say outside the dialogue window, and which
# argument is the text (rathena doc/script_commands.txt):
#   npctalk "<message>"{, "<npc name>"{, <flag>}}
#   unittalk <unit id>, "<message>"{, <flag>}
#   mapannounce "<map>", "<message>", <flag>...
#   announce "<message>", <flag>...
#   areaannounce "<map>", <x1>, <y1>, <x2>, <y2>, "<message>", <flag>...
#   dispbottom "<message>"{, <color>{, <char id>}}
#   message "<char name>", "<message>"
#   showscript "<message>"{, <GID>, <flag>}
#   waitingroom "<title>", <limit>...
TALK_ARG = {"npctalk": 0, "unittalk": 1, "mapannounce": 1, "announce": 0, "areaannounce": 5,
            "dispbottom": 0, "message": 1, "showscript": 0, "waitingroom": 0}
TALK = re.compile(r"(?:^|[\s)}:])(" + "|".join(TALK_ARG) + r")\b\s*(.*)$", re.S)
PRINTF = re.compile(r"%[-+ 0#]*\d*(?:\.\d+)?[hlLqjzt]*[diouxXeEfgGcspa]")


def talk_template(expr: str) -> str | None:
    """Like template(), but a sprintf("format", ...) argument keeps its format
    with each %s / %d as {*} (scripts build many announcements that way)."""
    out, literal = [], False
    for token in split_top(expr, "+"):
        token = token.strip()
        m = STRING.fullmatch(token)
        sp = re.fullmatch(r"sprintf\s*\((.*)\)", token, re.S)
        piece = None
        if m:
            piece = unquote(m.group(1))
        elif sp:
            args = split_top(sp.group(1), ",")
            fm = STRING.fullmatch(args[0].strip()) if args else None
            if fm:
                piece = PRINTF.sub("{*}", unquote(fm.group(1)).replace("%%", "\x00")).replace("\x00", "%")
        if piece is not None:
            out.append(piece)
            literal = True
        elif not out or out[-1] != "{*}":
            out.append("{*}")
    if not literal:
        return None
    text = "".join(out)
    while "{*}{*}" in text:
        text = text.replace("{*}{*}", "{*}")
    return text


def extract_talk(path: str) -> list[tuple[str, str]]:
    with open(path, encoding="utf-8", errors="replace") as f:
        src = f.read()
    rows = []
    for stmt in statements(src):
        if stmt in ";{}":
            continue
        m = TALK.search(stmt)
        if not m:
            continue
        args = m.group(2).strip()
        if args.startswith("(") and args.endswith(")"):
            args = args[1:-1]
        parts = split_top(args, ",")
        at = TALK_ARG[m.group(1)]
        if at >= len(parts):
            continue
        line = talk_template(parts[at])
        if line and has_word(line):
            rows.append(("talk", line))
    return rows


def has_word(english: str) -> bool:
    r"""A letter outside {*}, \n and ^RRGGBB. Rows without one ("[{*}]\n{*}.")
    would match any line of that shape, so they are not written (ro_client
    ignores them too)."""
    rest = re.sub(r"\^[0-9A-Fa-f]{6}", "", english.replace("{*}", "").replace(r"\n", ""))
    return any(c.isalpha() for c in rest)


def main():
    if len(sys.argv) < 3:
        sys.exit(__doc__)
    out, scripts = sys.argv[1], sys.argv[2:]
    existing: dict[tuple[str, str], str] = {}
    order: list[tuple[str, str]] = []
    header: list[str] = []
    if os.path.exists(out):
        with open(out, encoding="utf-8") as f:
            for line in f:
                line = line.rstrip("\r\n")
                if line.startswith("#"):
                    header.append(line)
                    continue
                cells = line.split("\t")
                if len(cells) == 3 and cells[0] in ("say", "menu", "term") and (
                        cells[0] == "term" or "{*}" not in cells[1] or has_word(cells[1])):
                    key = (cells[0], cells[1])
                    if key not in existing:
                        order.append(key)
                    existing[key] = cells[2]
    elsewhere: set[tuple[str, str]] = set()
    folder = os.path.dirname(os.path.abspath(out))
    for other in os.listdir(folder):
        path = os.path.join(folder, other)
        if other.endswith(".tsv") and os.path.abspath(path) != os.path.abspath(out):
            with open(path, encoding="utf-8") as f:
                for line in f:
                    cells = line.rstrip("\r\n").split("\t")
                    if len(cells) == 3 and not line.startswith("#"):
                        elsewhere.add((cells[0], cells[1]))
    added = 0
    for script in scripts:
        name = "# source: " + script.replace("\\", "/")
        if name not in header:
            header.append(name)
        for key in extract(script):
            if key not in existing and key not in elsewhere and (key[0] == "term" or "{*}" not in key[1] or has_word(key[1])):
                existing[key] = ""
                order.append(key)
                added += 1
    with open(out, "w", encoding="utf-8", newline="\n") as f:
        for line in header:
            f.write(line + "\n")
        for key in order:
            f.write(f"{key[0]}\t{key[1]}\t{existing[key]}\n")
    todo = sum(1 for k in order if not existing[k])
    print(f"{out}: {len(order)} rows ({added} new, {todo} to translate)", file=sys.stderr)


if __name__ == "__main__":
    main()
