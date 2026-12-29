"""Changes single lines of 設定.yaml for the start menu, and leaves the player's comments and columns as they are."""

from __future__ import annotations

import io
import json
import re
from collections import Counter
from collections.abc import Mapping, Sequence
from copy import deepcopy
from difflib import SequenceMatcher
from typing import Any

from ruamel.yaml import YAML

from ro_agent.config.book import PLANS, parse_book, plan_key, plan_tree, plan_trees
from ro_agent.config.profile import ConfigError, Problem
from ro_agent.config.tree import Entry, Map, Scalar, Seq, to_data
from ro_agent.config.walk import as_number

Way = Sequence[str | int]

_VALUE = r"""(?:"(?:[^"\\]|\\.)*"|'(?:[^']|'')*'|\[[^\]]*\]|[^\s#"'\[{][^#]*?)"""


def put(text: str, way: Sequence[str], value: Any) -> str:
    """``value``: a text, a number, true or false, or a list of texts."""
    tree = _parse(text)
    path: Way = way
    if len(way) > 1 and way[0] == PLANS and (key := plan_key(tree, way[1])) is not None:
        path = [PLANS, key, *way[2:]]
    wanted = _with(to_data(tree), path, value)
    lines = text.splitlines(keepends=True)
    changed = _put_line(lines, tree, path, value)
    lost = False
    if changed is None or not _means(changed, wanted):
        # Written in some other style, such as all in one line.
        changed = _written_anew(text, path, value)
        lost = bool(_comments(text) - _comments(changed))
    if lost or not _means(changed, wanted):
        raise ConfigError([Problem(f"改不了 {'.'.join(way)}，請用記事本改")])
    return changed


def add_plan(text: str, name: str, body: str) -> str:
    """``body``: a plan as in a file of its own. It becomes a chapter of ``plans``."""
    tree, plan = _parse(text), _parse(body)
    wanted = to_data(tree)
    wanted[PLANS] = {**(wanted.get(PLANS) or {}), as_number(name): to_data(plan)}
    others = plan_trees(tree)
    deep = min((entry.at.column - 1 for entry in others.values()), default=2)
    rows = [f"{' ' * deep}{_key(name)}:"]
    rows += [f"{' ' * (deep + 2)}{row}".rstrip() for row in body.strip("\n").splitlines()]
    chapter = "\n".join(rows) + "\n"
    if PLANS not in tree.entries:
        changed = f"{text.rstrip()}\n\n{PLANS}:\n{chapter}"
    else:
        lines = text.splitlines(keepends=True)
        end = _end_of(lines, tree, PLANS)
        before, after = "".join(lines[:end]).rstrip(), "".join(lines[end:])
        changed = f"{before}\n\n{chapter}" + (f"\n{after}" if after else "")
    if not _means(changed, wanted):
        raise ConfigError([Problem(f"加不進方案「{name}」：請把 plans 改成一行一個方案、往右縮排的寫法")])
    return changed


def plan_lines(text: str, name: str) -> range:
    """The numbers of the lines of a plan's chapter, from 1. Empty when it has none."""
    tree = _parse(text)
    plan = plan_tree(tree, name)
    if plan is None:
        return range(0)
    lines = text.splitlines()
    first = plan.at.line
    ends = [entry.at.line for entry in plan_trees(tree).values() if entry.at.line > first]
    return range(first, min([*ends, _end_of(lines, tree, PLANS) + 1]))


def _parse(text: str) -> Map:
    problems: list[Problem] = []
    tree = parse_book(text.encode(), problems)
    if tree is None:
        raise ConfigError(problems)
    return tree


def _means(text: str, wanted: Any) -> bool:
    problems: list[Problem] = []
    tree = parse_book(text.encode(), problems)
    return tree is not None and to_data(tree) == wanted


def _with(data: Any, path: Way, value: Any) -> Any:
    data = deepcopy(data)
    place = data
    for part in path[:-1]:
        if not isinstance(place.get(part), dict):
            place[part] = {}
        place = place[part]
    place[path[-1]] = value
    return data


def _put_line(lines: list[str], tree: Map, path: Way, value: Any) -> str | None:
    node = tree
    for at, part in enumerate(path):
        entry = node.entries.get(part)
        if entry is None:
            return _insert(lines, node, path[at:], value, top=at == 0)
        if at == len(path) - 1:
            if isinstance(entry.value, Seq) and entry.value.at.line > entry.at.line:
                return _put_rows(lines, entry, entry.value, value)
            row = lines[entry.at.line - 1]
            head = row[: entry.at.column - 1]
            found = re.fullmatch(rf"([^:]+:[ ]*)({_VALUE})?([ ]*(?:#.*)?)(\r?\n?)", row[len(head) :])
            if found is None:
                return None
            lines[entry.at.line - 1] = f"{head}{found[1].rstrip()} {_text(value)}{found[3]}{found[4]}"
            return "".join(lines)
        if not isinstance(entry.value, Map) or not entry.value.entries:
            return None
        node = entry.value
    return None


def _put_rows(lines: list[str], entry: Entry, old: Seq, value: Any) -> str | None:
    """A list with a line for each: what stays in it keeps its line, and all comments between them stay."""
    rows: dict[Any, str] = {}
    for item in old.items:
        row = lines[item.at.line - 1]
        found = re.fullmatch(rf"([ ]*)-[ ]+{_VALUE}[ ]*(?:#.*)?\r?\n?", row)
        if found is None or not isinstance(item, Scalar) or not isinstance(value, list):
            return None
        rows[item.value] = lines[item.at.line - 1] = row if row.endswith("\n") else f"{row}\n"
        before = f"{found[1]}- "
    if not rows or len(rows) < len(old.items):
        # None in it, or the same one twice.
        return None
    if not value:
        head = lines[entry.at.line - 1]
        lines[entry.at.line - 1] = re.sub(r":(?=[ ]*(?:#.*)?\r?\n?$)", ": []", head, count=1)
    at = [item.at.line - 1 for item in old.items]
    steps = SequenceMatcher(None, list(rows), value, autojunk=False).get_opcodes()
    # From the end on: what is above keeps its number.
    for step, low, high, first, last in reversed(steps):
        if step != "equal":
            new = [rows.get(one, f"{before}{_text(one)}\n") for one in value[first:last]]
            place = at[low] if low < len(at) else at[-1] + 1
            for line in reversed(at[low:high]):
                del lines[line]
            lines[place:place] = new
    return "".join(lines)


def _insert(lines: list[str], node: Map, path: Way, value: Any, *, top: bool) -> str | None:
    first = min(node.entries.values(), key=lambda entry: (entry.at.line, entry.at.column), default=None)
    deep = 0 if first is None else first.at.column - 1
    rows = [f"{' ' * (deep + 2 * at)}{_key(str(part))}:" for at, part in enumerate(path)]
    rows[-1] += f" {_text(value)}"
    new = "\n".join(rows) + "\n"
    if first is None or (top and path[0] == PLANS):
        return "".join(lines).rstrip() + "\n\n" + new
    if lines[first.at.line - 1][:deep].strip():
        # In the middle of a line: { a: 1 }.
        return None
    return "".join([*lines[: first.at.line - 1], new, *lines[first.at.line - 1 :]])


def _comments(text: str) -> Counter[str]:
    quoted = r"\"(?:[^\"\\]|\\.)*\"|'(?:[^']|'')*'"
    found = (re.search(r"(?:^|\s)#(.*)", re.sub(quoted, "''", row)) for row in text.splitlines())
    return Counter(one[1].strip() for one in found if one)


def _end_of(lines: Sequence[str], tree: Map, name: str) -> int:
    """How many lines there are up to the end of this chapter, without the words above the next one."""
    start = tree.entries[name].at.line
    end = min((entry.at.line - 1 for entry in tree.entries.values() if entry.at.line > start), default=len(lines))
    while end < len(lines) and end > start and (not lines[end - 1].strip() or lines[end - 1].startswith("#")):
        end -= 1
    return end


def _key(name: str) -> str:
    return name if re.fullmatch(r"[^\W\d][\w-]*", name) and not _is_word(name) else json.dumps(name, ensure_ascii=False)


def _is_word(name: str) -> bool:
    return name.casefold() in ("true", "false", "null")


def _text(value: Any) -> str:
    # JSON's way to write these is one of YAML's.
    return json.dumps(value, ensure_ascii=False)


def _written_anew(text: str, path: Way, value: Any) -> str:
    yaml = YAML()
    yaml.preserve_quotes = True
    yaml.width = 4096
    yaml.indent(mapping=2, sequence=4, offset=2)
    data = yaml.load(text)
    if data is None:
        data = yaml.load("{}")
    place = data
    for part in path[:-1]:
        # Its own reader leaves "007" a text.
        key = next((key for key in place if as_number(key) == part), part)
        if not isinstance(place.get(key), Mapping):
            place[key] = {}
        place = place[key]
    place[path[-1]] = value
    out = io.StringIO()
    yaml.dump(data, out)
    return out.getvalue()
