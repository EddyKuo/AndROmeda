#!/usr/bin/env python3
"""Finds English text of ro_client that a player can see (ctest ro_client_text).

Everything on the screen is Traditional Chinese (docs/3-features/34-text/344-client-text.md). This reads the C++ source,
takes every string literal, throws away what a player cannot see - comparisons, map keys, file names, shaders, log lines -
and reports the rest when it still holds an English word that is not on the list of allowed words.

  python tools/testing/client_text_scan.py [ROOT]            # exit code 1 when something is found
  python tools/testing/client_text_scan.py --all             # also what an exception let through, with its reason

The exceptions are in client_text_ok.tsv beside this file, each with its reason. A literal inside a call that puts text
on the screen (SHOWS) is reported even in a file whose other text no player sees. An exception nobody needs any more is
an error too, so the list stays short.
"""
from __future__ import annotations

import argparse
import re
import sys
from collections import Counter
from dataclasses import dataclass, field
from pathlib import Path

HERE = Path(__file__).resolve().parent
SOURCES = ('.cpp', '.hpp', '.inc')
HAN = re.compile(r'[㐀-鿿]')

# ---- the source ------------------------------------------------------------------------------------------------------

TOKEN = re.compile(
    r'''(?P<space>\s+|//(?:[^\\\n]|\\.|\\\n)*|/\*.*?\*/)
      |(?P<raw>(?:u8|u|U|L)?R"(?P<tag>[^()\\\s]{0,16})\((?P<rawtext>.*?)\)(?P=tag)")
      |(?P<text>(?:u8|u|U|L)?"(?P<plain>(?:[^"\\\n]|\\.)*)")
      |(?P<char>'(?:[^'\\\n]|\\.)+')
      |(?P<name>[A-Za-z_]\w*)
      |(?P<number>\.?\d(?:'?[\w.])*)
      |(?P<mark>::|->|<<=?|>>=?|[=!<>]=|&&|\|\||\+\+|--|[+\-*/%&|^]=|.)''', re.S | re.X)

# Calls that put their text before the player: windows (ui/ui.hpp, ui/ui_panel.hpp, login/login_ui.hpp), the chat box and
# the notices.
SHOWS = {'begin', 'button', 'chat_line', 'chat_lines.push_back', 'notices.push_back', 'notices_.push_back', 'popups.push_back', 'show', 'frame_title', 'label', 'label_right', 'menu', 'notice', 'render',
         'say', 'set_status', 'switch_row', 'text_at', 'text_left', 'text_right', 'tooltip', 'window', 'wrap', 'heading',
         'system', 'system_line'}

# Calls whose text nobody sees: look-ups, files, comparisons, logs, the developer's traces.
CODE = {'compare', 'contains', 'count', 'ends_with', 'erase', 'erase_prefix', 'exists', 'fail', 'find', 'find_first_not_of',
        'find_first_of', 'find_last_of', 'fopen', 'get_bool', 'get_double', 'get_float', 'get_int', 'getenv', 'glGetUniformLocation',
        'glBindAttribLocation', 'has', 'log', 'note_missing', 'open_file', 'read', 'read_file', 'regex', 'replace_extension', 'rfind',
        'runtime_error', 'invalid_argument', 'logic_error', 'SDL_SetHint', 'SDL_Log', 'set_from_csv', 'sscanf', 'starts_with', 'static_assert', 'strcmp',
        'strftime', 'trace', 'trace_', 'uniform', 'texture', 'strstr', 'ofstream', 'ifstream', 'path', 'SDL_GetPrefPath',
        'SDL_getenv', 'assert', 'at', 'reading', 'uniform_location', 'location', 'control', 'hovered', 'note', 'note_', 'ShotError',
        'error_reply', 'container_changed', 'set_from', 'http_post', 'number', 'value', 'get', 'rand', 'running', 'hold', 'start',
        'field', 'on_missing', 'control_asset_missing', 'tell_once', 'drop_link', 'window_slots', 'shown_windows', 'miss', 'compile',
        'candidates', 'add', 'login_error'}
STREAMS = {'cerr', 'cout', 'clog', 'log', 'log_', 'trace', 'printf', 'fprintf', 'puts', 'fputs'}


# An exception's own text put on the screen: those are written in English (network_text::in_chinese translates them).
WHAT = 'an exception, by what()'


@dataclass
class Literal:
    path: str
    line: int
    text: str
    calls: tuple[str, ...]          # the calls it stands in, the innermost first
    before: str                     # the token in front of it
    after: str                      # the token behind it
    head: tuple[str, ...]           # the names the statement begins with
    raw: bool = False
    why: str = ''                   # what let it through
    words: list[str] = field(default_factory=list)


def literals(path: str, source: str) -> list[Literal]:
    """Every string literal, neighbours joined, with the calls around it."""
    tokens: list[tuple[str, str, int]] = []
    line = 1
    for match in TOKEN.finditer(source):
        kind = match.lastgroup or ''
        value = match.group()
        if match.group('raw'):
            tokens.append(('raw', match.group('rawtext'), line))
        elif match.group('text'):
            tokens.append(('text', match.group('plain'), line))
        elif kind != 'space':
            tokens.append((kind, value, line))
        line += value.count('\n')
    found: list[Literal] = []
    stack: list[tuple[str, str, tuple[str, ...]]] = []  # the bracket, the name in front of it, the statement around it
    head: tuple[str, ...] = ()
    i = 0
    while i < len(tokens):
        kind, value, at = tokens[i]
        if kind == 'mark' and value == '#' and (i == 0 or tokens[i - 1][2] < at):  # a preprocessor line
            while i < len(tokens) and tokens[i][2] == at:
                i += 1
            continue
        if kind in ('text', 'raw'):
            start = i
            parts = [value]
            while i + 1 < len(tokens) and tokens[i + 1][0] in ('text', 'raw'):
                i += 1
                parts.append(tokens[i][1])
            text = ''.join(parts)
            calls = []
            for bracket, name, _ in reversed(stack):
                if bracket == 'block':
                    break
                if name:
                    calls.append(name)
            found.append(Literal(path, at, text if kind == 'raw' else unescape(text), tuple(calls),
                                 tokens[start - 1][1] if start else '', tokens[i + 1][1] if i + 1 < len(tokens) else '',
                                 head, kind == 'raw'))
        elif kind == 'mark' and value in '([{':
            name = tokens[i - 1][1] if i and tokens[i - 1][0] == 'name' else ''
            if name in ('push_back', 'emplace_back', 'push') and i > 2 and tokens[i - 2][1] in ('.', '->'):
                name = tokens[i - 3][1] + '.' + name  # traces_.push_back(
            if value == '{' and i and (tokens[i - 1][1] in (')', ';', '{', '}', 'else', 'do', 'try', 'const', 'noexcept',
                                                           'override', 'mutable', ':', ']') and not listing(tokens, i, stack)):
                stack.append(('block', '', head))
                head = ()
            else:
                stack.append((value, '[]' if value == '[' else name, head))
        elif kind == 'mark' and value in ')]}':
            if stack:
                bracket, _, outer = stack.pop()
                head = () if bracket == 'block' else outer
        elif kind == 'mark' and value == ';':
            if not stack or stack[-1][0] == 'block':
                head = ()
        elif kind == 'name' and len(head) < 6:
            head += (value,)
        if value == 'what' and i + 1 < len(tokens) and i and tokens[i - 1][1] in ('.', '->') and tokens[i + 1][1] == '(':
            calls = tuple(name for bracket, name, _ in reversed(stack) if bracket != 'block' and name)
            if any(call in SHOWS for call in calls[:2]) and 'in_chinese' not in calls:
                found.append(Literal(path, at, WHAT, calls, '', '', head))
        i += 1
    return found


def listing(tokens: list[tuple[str, str, int]], i: int, stack: list[tuple[str, str, tuple[str, ...]]]) -> bool:
    """A brace of an initialiser list, not of a block: it stands in a list, or follows `[] =`-less names like `names[]{`."""
    before = tokens[i - 1][1]
    if before == '{':
        return bool(stack) and stack[-1][0] == '{'
    if before == ']':  # `names[]{`, but not a lambda without parameters
        depth, j = 0, i - 1
        while j >= 0:
            depth += {']': 1, '[': -1}.get(tokens[j][1], 0)
            if not depth:
                break
            j -= 1
        return j > 0 and tokens[j - 1][0] == 'name' and tokens[j - 1][1] not in ('return',)
    return False


def unescape(text: str) -> str:
    def one(match: re.Match[str]) -> str:
        what = match.group(1)
        return {'n': '\n', 't': '\t', 'r': '\r', '0': '\0'}.get(what, what if not what[0] in 'xuU' else '')
    return re.sub(r'\\(x[0-9a-fA-F]+|u[0-9a-fA-F]{4}|.)', one, text, flags=re.S)


# ---- what is English -------------------------------------------------------------------------------------------------

# Parts of a text that are no words: formats, colours, tags, commands, key names, files, addresses.
NOISE = re.compile(
    r'''%[-+ #0-9.*]*(?:hh|h|ll|l|z|j)?[a-zA-Z%]      # %d, %s
      |\^[0-9a-fA-F]{6}                               # a colour in an NPC's text
      |\{[\w:.*]*\}                                   # {*}, {0}
      |(?<![\w/])[/@#][A-Za-z][\w+-]*(?:\s+\w+=)?     # /command, @command
      |</?[A-Za-z]+[^<>]*>                            # <NAVI>
      |https?:\S+
      |\b(?:data|assets|image|collection)/[^\s"]*             # a path in the archive
      |[\w./\\-]*\.(?:tsv|csv|json|txt|bmp|jpg|png|spr|act|lub|lua|wav|mp3|str|tga|xml|rsw|gat|gnd|rsm2?|yml|yaml|ini|cmd|bat|exe|grf|ttf|py|pal|ebm|gif)\b
      |\b0x[0-9a-fA-F]+''', re.X)
WORD = re.compile(r"[A-Za-z][A-Za-z']+")
# A name in the program: snake_case, a.dotted.name, camelCase, TwoHumps, Window.Key, PACKET_NAME. A single capitalised
# word ("Quest") is not one: that is how a button reads.
IDENTIFIER = re.compile(r'_?[a-z0-9]+(?:[_.:+-][a-z0-9]*)*|[a-z]+(?:[A-Z][a-z0-9]*)+|(?:[A-Z][a-z0-9]+){2,}'
                        r'|[_A-Za-z][\w]*(?:\.[A-Za-z]\w*)+\.?|(?:[A-Z]\w*)\.|\.[A-Za-z]\w*|[A-Z0-9]+(?:_[A-Z0-9]+)+')


def words(text: str, allowed: set[str]) -> list[str]:
    return [w for w in WORD.findall(NOISE.sub(' ', text)) if w not in allowed]


# ---- what a player does not see --------------------------------------------------------------------------------------

def hidden(lit: Literal) -> str:
    """Why no player sees this literal, or an empty string."""
    inner = lit.calls[0] if lit.calls else ''
    if any(call in SHOWS for call in lit.calls[:2]) and inner not in CODE and inner != '[]':
        return ''
    if lit.before in ('==', '!=') or lit.after in ('==', '!='):
        return 'compared'
    if inner == '[]':
        return 'a key'
    if inner in CODE:
        return f'in {inner}()'
    if inner.startswith(('trace', 'log', 'sources', 'errors')) and '.' in inner:
        return f'in {inner}()'
    if len(lit.calls) > 1 and inner == 'string' and lit.calls[1].startswith('trace'):
        return f'in {lit.calls[1]}()'
    if lit.raw and re.search(r'#version|gl_Position|uniform |texture\(', lit.text):
        return 'a shader'
    if lit.head[:1] and lit.head[0] in STREAMS or any(name in ('cerr', 'cout', 'clog') for name in lit.head):
        return 'a log line'
    if lit.before == '<<' or lit.after == '<<':
        return 'streamed to a log'
    if 'regex' in lit.head:
        return 'a pattern'
    if lit.head[:1] == ('throw',):
        return 'an exception'
    return ''


# ---- the exceptions --------------------------------------------------------------------------------------------------

@dataclass
class Rule:
    kind: str       # word | file | all | text
    where: str      # a path under ro_client/src, or * ; for a word: the word
    what: str       # the text, * for all of the file
    reason: str
    used: int = 0


def read_rules(path: Path) -> list[Rule]:
    rules = []
    for number, row in enumerate(path.read_text(encoding='utf-8').splitlines(), 1):
        if not row.strip() or row.startswith('#'):
            continue
        cells = row.split('\t')
        if len(cells) != 4 or cells[0] not in ('word', 'file', 'all', 'text') or not cells[3].strip():
            raise SystemExit(f'{path}:{number}: kind<TAB>where<TAB>what<TAB>reason, and the reason is not empty')
        rules.append(Rule(*(c.replace('\\n', '\n').replace('\\t', '\t') for c in cells)))
    return rules


def scan(root: Path, rules: list[Rule]) -> tuple[list[Literal], list[Literal]]:
    """What a player can see in English, and what an exception let through."""
    allowed = {r.where: r for r in rules if r.kind == 'word'}
    files = {r.where: r for r in rules if r.kind == 'file'}
    whole = {r.where: r for r in rules if r.kind == 'all'}
    texts = {(r.where, r.what): r for r in rules if r.kind == 'text'}
    bad: list[Literal] = []
    excused: list[Literal] = []
    base = root / 'ro_client' / 'src'
    paths = sorted(p for p in base.rglob('*') if p.suffix in SOURCES)
    if not paths:
        raise SystemExit(f'no source under {base}')
    for path in paths:
        name = path.relative_to(base).as_posix()
        for lit in literals(name, path.read_text(encoding='utf-8')):
            all_words = words(lit.text, set())
            for word in all_words:
                if word in allowed:
                    allowed[word].used += 1
            lit.words = [w for w in all_words if w not in allowed]
            if not lit.words or hidden(lit):
                continue
            shown = any(call in SHOWS for call in lit.calls[:2])
            rule = (texts.get((name, lit.text)) or texts.get(('*', lit.text))
                    or whole.get(name) or whole.get(name.split('/')[0] + '/*'))
            if not rule and not shown:
                if not HAN.search(lit.text) and IDENTIFIER.fullmatch(lit.text):
                    continue  # a name in the program: snake_case, a.dotted.name
                if not HAN.search(lit.text):  # a line in Chinese is there to be read, whatever the file
                    rule = files.get(name) or files.get(name.split('/')[0] + '/*')
            if rule:
                rule.used += 1
                lit.why = rule.reason
                excused.append(lit)
            else:
                bad.append(lit)
    return bad, excused


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('root', nargs='?', type=Path, default=HERE.parents[1])
    parser.add_argument('--ok', type=Path, default=HERE / 'client_text_ok.tsv')
    parser.add_argument('--all', action='store_true', help='also list what an exception let through')
    args = parser.parse_args()
    sys.stdout.reconfigure(encoding='utf-8', errors='replace')
    rules = read_rules(args.ok)
    bad, excused = scan(args.root, rules)
    if args.all:
        for lit in excused:
            print(f'{lit.path}:{lit.line}: ok: {lit.text!r}  ({lit.why})')
    for lit in bad:
        print(f'{lit.path}:{lit.line}: {lit.text!r}  [{" ".join(lit.words)}]  in {"/".join(lit.calls[:3]) or " ".join(lit.head[:3]) or "-"}')
    stale = [r for r in rules if not r.used]
    for rule in stale:
        print(f'{args.ok.name}: no longer needed: {rule.kind} {rule.where} {rule.what!r}')
    print(f'{len(bad)} texts in English, {len(excused)} excused, {len(stale)} exceptions without use')
    if bad:
        print('Counted by file:', ', '.join(f'{k} {n}' for k, n in Counter(b.path for b in bad).most_common(12)))
    return 1 if bad or stale else 0


if __name__ == '__main__':
    sys.exit(main())
