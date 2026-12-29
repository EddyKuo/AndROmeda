"""A YAML file as a tree that remembers where everything was written, and the ways to look into it and to change it.

What changes a tree makes a new one: the files that were read are kept, and many plans share them.
"""

from __future__ import annotations

from collections.abc import Hashable, Iterator, Mapping, Sequence
from dataclasses import dataclass
from typing import Any

from ro_agent.engine.types import SourceRef


@dataclass(slots=True)
class Scalar:
    value: str | int | float | bool | None
    at: SourceRef
    size: int = 1


@dataclass(slots=True)
class Seq:
    items: list[Node]
    at: SourceRef
    size: int = 1


@dataclass(slots=True)
class Entry:
    # Where the key is.
    at: SourceRef
    value: Node
    # What the key means. Two spellings of one monster have the same one; the resolver fills it in.
    ident: Hashable
    # The key of a number letter by letter, where that says more: 007. Empty: as the number is usually written.
    written: str = ""


@dataclass(slots=True)
class Map:
    entries: dict[str | int, Entry]
    at: SourceRef
    size: int = 1


Node = Scalar | Seq | Map


def to_data(node: Node) -> Any:
    if isinstance(node, Scalar):
        return node.value
    if isinstance(node, Seq):
        return [to_data(item) for item in node.items]
    return {key: to_data(entry.value) for key, entry in node.entries.items()}


def step(node: Node, part: str | int) -> tuple[Node, SourceRef] | None:
    """The child at ``part``, and where its key (or the item itself) is."""
    if isinstance(node, Map) and part in node.entries:
        entry = node.entries[part]
        return entry.value, entry.at
    if isinstance(node, Seq) and isinstance(part, int) and 0 <= part < len(node.items):
        return node.items[part], node.items[part].at
    return None


def places(node: Node, path: str = "") -> Iterator[tuple[str, SourceRef]]:
    """Dotted path to place, for everything below ``node``."""
    children: list[tuple[str | int, SourceRef, Node]] = (
        [(key, entry.at, entry.value) for key, entry in node.entries.items()]
        if isinstance(node, Map)
        else [(index, item.at, item) for index, item in enumerate(node.items)]
        if isinstance(node, Seq)
        else []
    )
    for part, at, child in children:
        here = f"{path}.{part}" if path else str(part)
        yield here, at
        yield from places(child, here)


def find(root: Map, path: Sequence[str | int]) -> Entry | None:
    """What is written at the end of this way, or None."""
    node: Node = root
    for part in path[:-1]:
        if (child := step(node, part)) is None:
            return None
        node = child[0]
    return node.entries.get(path[-1]) if isinstance(node, Map) else None


def chapter(node: Map, name: str | int) -> Map:
    """An empty one where there is none."""
    entry = node.entries.get(name)
    return entry.value if entry is not None and isinstance(entry.value, Map) else Map({}, node.at)


def items_of(node: Map, name: str) -> list[Node]:
    """The items of the list under this name."""
    entry = node.entries.get(name)
    return list(entry.value.items) if entry is not None and isinstance(entry.value, Seq) else []


def plain(node: Node) -> str | int | float | bool | None:
    """A single value. None for a list or a chapter too."""
    return node.value if isinstance(node, Scalar) else None


def with_entry(node: Map, name: str, value: Node) -> Map:
    """With ``value`` under this name, in the place where the old one was written."""
    old = node.entries.get(name)
    return Map(node.entries | {name: Entry(value.at if old is None else old.at, value, name)}, node.at)


def without(node: Map, *names: str | int) -> Map:
    return Map({name: entry for name, entry in node.entries.items() if name not in names}, node.at)


def tree_of(data: Mapping[Any, Any], at: SourceRef) -> Map:
    """Settings as if they were read from a file."""
    return Map({key: Entry(at, _node(value, at), key) for key, value in data.items()}, at)


def _node(data: Any, at: SourceRef) -> Node:
    if isinstance(data, Mapping):
        return tree_of(data, at)
    if isinstance(data, list):
        return Seq([_node(item, at) for item in data], at)
    return Scalar(data, at)
