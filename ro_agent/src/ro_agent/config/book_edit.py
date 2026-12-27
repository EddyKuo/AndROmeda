"""Changes single lines of 設定.yaml for the start menu, and leaves the player's comments and columns as they are."""

from __future__ import annotations

import io
import json
import re
from collections.abc import Mapping, Sequence
from copy import deepcopy
from typing import Any

from ruamel.yaml import YAML

from ro_agent.config.book import PLANS, parse_book, plan_trees
from ro_agent.config.profile import ConfigError, Problem
from ro_agent.config.yaml_reader import Map, to_data

_VALUE = r"""(?:"(?:[^"\\]|\\.)*"|'(?:[^']|'')*'|\[[^\]]*\]|[^\s#"'\[{][^#]*?)"""


def put(text: str, path: Sequence[str], value: Any) -> str:
    """``value``: a text, a number, true or false, or a list of texts."""
    tree = _parse(text)
    wanted = _with(to_data(tree), path, value)
    lines = text.splitlines(keepends=True)
    changed = _put_line(lines, tree, path, value)
    if changed is None or not _means(changed, wanted):
        # Written in some other style, such as all in one line.
        changed = _written_anew(text, path, value)
    if not _means(changed, wanted):
        raise ConfigError([Problem(f"改不了 {'.'.join(path)}，請用記事本改")])
    return changed


def add_plan(text: str, name: str, body: str) -> str:
    """``body``: a plan as in a file of its own. It becomes a chapter of ``plans``."""
    tree, plan = _parse(text), _parse(body)
    wanted = to_data(tree)
    wanted[PLANS] = {**(wanted.get(PLANS) or {}), name: to_data(plan)}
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
    plans = plan_trees(tree)
    if name not in plans:
        return range(0)
    lines = text.splitlines()
    first = plans[name].at.line
    ends = [entry.at.line for entry in plans.values() if entry.at.line > first]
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


def _with(data: Any, path: Sequence[str], value: Any) -> Any:
    data = deepcopy(data)
    place = data
    for part in path[:-1]:
        if not isinstance(place.get(part), dict):
            place[part] = {}
        place = place[part]
    place[path[-1]] = value
    return data


def _put_line(lines: list[str], tree: Map, path: Sequence[str], value: Any) -> str | None:
    node = tree
    for at, part in enumerate(path):
        entry = node.entries.get(part)
        if entry is None:
            return _insert(lines, node, path[at:], value, top=at == 0)
        if at == len(path) - 1:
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


def _insert(lines: list[str], node: Map, path: Sequence[str], value: Any, *, top: bool) -> str | None:
    first = min(node.entries.values(), key=lambda entry: (entry.at.line, entry.at.column), default=None)
    deep = 0 if first is None else first.at.column - 1
    rows = [f"{' ' * (deep + 2 * at)}{_key(part)}:" for at, part in enumerate(path)]
    rows[-1] += f" {_text(value)}"
    new = "\n".join(rows) + "\n"
    if first is None or (top and path[0] == PLANS):
        return "".join(lines).rstrip() + "\n\n" + new
    if lines[first.at.line - 1][:deep].strip():
        # In the middle of a line: { a: 1 }.
        return None
    return "".join([*lines[: first.at.line - 1], new, *lines[first.at.line - 1 :]])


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


def _written_anew(text: str, path: Sequence[str], value: Any) -> str:
    yaml = YAML()
    yaml.preserve_quotes = True
    yaml.width = 4096
    yaml.indent(mapping=2, sequence=4, offset=2)
    data = yaml.load(text)
    if data is None:
        data = yaml.load("{}")
    place = data
    for part in path[:-1]:
        if not isinstance(place.get(part), Mapping):
            place[part] = {}
        place = place[part]
    place[path[-1]] = value
    out = io.StringIO()
    yaml.dump(data, out)
    return out.getvalue()
