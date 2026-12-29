#!/usr/bin/env python3
"""Finds the texts of ro_server that reach a player and have no Chinese row (ctest ro_server_text).

The server speaks English, as rathena does; the client translates by the table (docs/3-features/34-text/342-twro-text-all.md).
map_msg.conf has a row for each of its messages, but a text written in the C# source is easily forgotten. This takes every
string literal inside a call that puts a line before a player (SPEAKS), and every literal of the GM commands, and looks for
a row in tools/twro_text/tables/*.tsv.

  python tools/twro_text/server_text_scan.py                          # exit code 1 when a text has no row
  python tools/twro_text/server_text_scan.py --rathena upstream/rathena   # also the help of the GM commands, the names of
                                                                          # the instances and of the clans
"""
from __future__ import annotations

import argparse
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SPEAKS = ('Display', 'DisplayMessage', 'DisplayColor', 'ShowMessage', 'MessageColor', 'SendMessage', 'Announce', 'Say', 'Tell',
          'Latin1', 'Latin1.GetBytes', 'lines.Add', 'CommandResult.Fail', 'CommandResult.Ok')
ALL_OF = 'RoServer.Modules.Gm'  # here every text is an answer to a command

# Texts that need no row: (part of the text, why).
FINE = [
    ('Achievement Reward', 'a letter: server_words::letter() of the client has its words'),
    ('(no message)', 'the same'),
    ('yyyy-MM-dd', 'a format of a date'),
    ('rate: x{*}', 'sys_ro_server.tsv has a row for each command, with the word that stands before it'),
    ('<1-{*}> (1 is the normal rate)', 'the same'),
    (' |', 'a flag in a line of @mapinfo, written as @mapflag takes it'),
]

OPEN = re.compile(r'(\$@|@\$|\$|@)?"')
WORD = re.compile(r'[A-Za-z]{2,}')


def skip_text(s: str, i: int) -> tuple[list[str], int]:
    """The literal that starts at s[i] ('$', '@' or '"'): its wordings with {*} for each value, and where it ends."""
    m = OPEN.match(s, i)
    flags, i = m[1] or '', m.end()
    out = ['']

    def add(parts):
        nonlocal out
        out = [a + b for a in out for b in parts][:16]

    while i < len(s):
        c = s[i]
        if c == '"':
            if '@' in flags and s[i + 1:i + 2] == '"':
                add(['"'])
                i += 2
                continue
            return out, i + 1
        if c == '\\' and '@' not in flags:
            add([{'n': '\n', 't': '\t', '0': '', '"': '"', '\\': '\\', "'": "'"}.get(s[i + 1], '')])
            i += 2
        elif c in '{}' and '$' in flags:
            if s[i + 1:i + 2] == c:
                add([c])
                i += 2
                continue
            depth, i, inner = 1, i + 1, []
            choice = False
            while i < len(s) and depth:
                if OPEN.match(s, i):
                    words, i = skip_text(s, i)
                    inner += words
                    continue
                if s[i] == "'" and (char := re.compile(r"'(?:\\.[^']*|[^'\\])'").match(s, i)):
                    i = char.end()
                    continue
                choice = choice or s[i] == '?'
                depth += {'{': 1, '}': -1}.get(s[i], 0)
                i += 1
            # {(on ? "On" : "Off")} is two wordings; every other value is {*}
            add(inner if choice and inner and all(inner) else ['{*}'])
        else:
            add([c])
            i += 1
    return out, i


def literals(s: str):
    """(offset, the code of its statement before it, wordings) of every literal outside comments."""
    i, start = 0, 0
    skip = re.compile(r"//[^\n]*|/\*.*?\*/|'(?:\\.[^']*|[^'\\])'|\[[A-Z]\w*\([^\n]*\)\]", re.S)
    while i < len(s):
        if m := OPEN.match(s, i):
            words, end = skip_text(s, i)
            yield i, s[start:i], words
            i = end
        elif m := skip.match(s, i):
            i = m.end()
        else:
            if s[i] in ';{}':
                start = i + 1
            i += 1


def inside_call(before: str) -> bool:
    """Is the literal an argument (at any depth) of a call in SPEAKS?"""
    stack, plain = [], re.sub(r'"(?:[^"\\]|\\.)*"', '""', before)
    for m in re.finditer(r'([\w.]*)\(|\)', plain):
        if m[0] == ')':
            stack and stack.pop()
        else:
            stack.append(m[1])
    return any(name == one or name.endswith('.' + one) for name in stack for one in SPEAKS)


def server_texts(source: Path):
    for path in sorted(source.rglob('*.cs')):
        rel = path.relative_to(source).as_posix()
        if '/obj/' in rel or '/bin/' in rel:
            continue
        text = path.read_text(encoding='utf-8-sig')
        everything = rel.startswith(ALL_OF)
        for at, before, words in literals(text):
            if re.search(r'(\bthrow\b|Exception\(|\b[lL]og\w*[?.(])[^;]*$', before):
                continue
            if everything or inside_call(before):
                line = text.count('\n', 0, at) + 1
                for one in words:
                    yield f'{rel}:{line}', one


def rathena_texts(rathena: Path):
    path = rathena / 'conf/atcommands.yml'
    # The Help of a command is a block of lines ("Help: |"), sent one by one.
    indent = None
    for n, line in enumerate(path.read_text(encoding='utf-8').splitlines(), 1):
        depth = len(line) - len(line.lstrip())
        if indent is not None and line.strip():
            if indent == 0:
                indent = depth if depth > 4 else None
            if indent and depth >= indent:
                yield f'{path.name}:{n}', line[indent:]
                continue
            indent = None
        if re.match(r'\s+Help:\s*\|', line):
            indent = 0
    path = rathena / 'db/re/instance_db.yml'
    for n, line in enumerate(path.read_text(encoding='utf-8').splitlines(), 1):
        if m := re.match(r'\s+Name:\s*(.+?)\s*$', line):
            yield f'{path.name}:{n}', m[1].strip('"\'')
    path = rathena / 'sql-files/main.sql'
    for n, line in enumerate(path.read_text(encoding='utf-8').splitlines(), 1):
        if m := re.match(r"INSERT INTO `clan` VALUES \('?\d+'?,\s*'([^']+)',\s*'([^']+)'", line):
            yield f'{path.name}:{n}', m[1]
            yield f'{path.name}:{n}', m[2]


class Rows:
    def __init__(self, tables):
        self.exact, self.patterns = set(), []
        for path in tables:
            for line in path.read_text(encoding='utf-8').splitlines():
                cells = line.split('\t')
                if len(cells) < 3 or cells[0] not in ('sys', 'talk', 'say', 'menu', 'term', 'name', 'noun') or not cells[-1].strip():
                    continue
                source = re.sub(r'\\(.)', lambda m: '\n' if m[1] == 'n' else m[1], cells[-2])
                self.exact.add(source.strip().lower())
                if '{*}' in source and len(re.sub(r'\{\*\}|\W', '', source)) > 2:
                    self.patterns.append(re.compile('(.*)'.join(map(re.escape, source.strip().split('{*}'))), re.I | re.S))

    def has(self, text: str) -> bool:
        text = text.strip()
        if text.lower() in self.exact:
            return True
        filled = text.replace('{*}', '7')
        # "Release date is: " + date: the value comes after the literal
        return any(one.lower() in self.exact or any(p.fullmatch(one) for p in self.patterns) for one in (filled, filled + ' 7'))


def needs_row(text: str) -> bool:
    plain = re.sub(r'\{\*\}|%\d*\w', '', text)
    # one word alone is a name or a part that another text carries
    return ' ' in text.strip() and len(WORD.findall(plain)) >= 2 and not any(part in text for part, _ in FINE)


def scan(texts, rows):
    seen = set()
    for where, text in texts:
        for line in text.split('\n'):
            line = re.sub(r'%\d*(?:l*[dusx]|\.\d+f)', '{*}', line)
            if needs_row(line) and line not in seen and not rows.has(line):
                seen.add(line)
                yield where, line


# A unit that the code itself names from map_msg.conf: "var name = …Msg(656)); // msg_txt 656: Tomb".
NAMED = re.compile(r'\b[nN]ame = [^;\n]*\bMsg\(\d+\)[^;\n]*;\s*//\s*msg_txt \d+: (.+?)\s*$', re.M)


def names_without_row(source: Path, tables):
    """What stands over a head is looked up in the `name` rows only; the `sys` row of the same message does not count."""
    known = {cells[1] for path in tables for line in path.read_text(encoding='utf-8').splitlines()
             if (cells := line.split('\t'))[0] == 'name' and len(cells) > 2 and cells[2].strip()}
    for path in sorted(source.rglob('*.cs')):
        text = path.read_text(encoding='utf-8-sig')
        for m in NAMED.finditer(text):
            if m[1] not in known:
                yield f'{path.relative_to(source).as_posix()}:{text.count(chr(10), 0, m.start()) + 1}', m[1]


def main() -> int:
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding='utf-8')
    ap = argparse.ArgumentParser(description=__doc__.split('\n', 1)[0])
    ap.add_argument('--source', type=Path, default=ROOT / 'ro_server/src')
    ap.add_argument('--tables', type=Path, default=ROOT / 'tools/twro_text/tables')
    ap.add_argument('--rathena', type=Path)
    a = ap.parse_args()
    tables = sorted(a.tables.glob('*.tsv'))
    rows = Rows(tables)
    texts = list(server_texts(a.source))
    left = [*scan(texts, rows), *names_without_row(a.source, tables)]
    if a.rathena:
        left += scan(rathena_texts(a.rathena), rows)
    for where, text in left:
        print(f'{where}: {text}')
    print(f'{len(left)} texts of the server without a Chinese row ({len(texts)} literals looked at)')
    return 1 if left else 0


if __name__ == '__main__':
    raise SystemExit(main())
