"""Reads one YAML 1.2 file into a tree that remembers where everything was written (265 §6.1).

The tree is built from ruamel's event stream rather than its own constructor, so size, depth, tags, aliases and
duplicate keys are all checked before any data exists, and every problem in the file is found, not only the first.
"""

from __future__ import annotations

import pickle
import re
from collections import OrderedDict
from collections.abc import Hashable, Iterator
from copy import deepcopy
from dataclasses import dataclass
from pathlib import Path
from typing import Any

from ruamel.yaml import YAML
from ruamel.yaml.error import MarkedYAMLError, YAMLError
from ruamel.yaml.events import (
    AliasEvent,
    DocumentStartEvent,
    MappingEndEvent,
    MappingStartEvent,
    ScalarEvent,
    SequenceEndEvent,
    SequenceStartEvent,
)

from ro_agent.config.profile import Problem
from ro_agent.config.walk import as_number
from ro_agent.engine.types import SourceRef

MAX_BYTES = 256 * 1024
MAX_DEPTH = 16
# After aliases are expanded.
MAX_NODES = 20_000
# Files kept as they were read: all plans share many of them, and most are unchanged at a reload.
KEPT_FILES = 128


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


@dataclass(slots=True)
class Map:
    entries: dict[str | int, Entry]
    at: SourceRef
    size: int = 1


Node = Scalar | Seq | Map


@dataclass(slots=True)
class _Open:
    node: Seq | Map
    anchor: str | None
    # A mapping's key that waits for its value; ``bad`` keys take their value and are dropped.
    key: str | int | None = None
    key_at: SourceRef | None = None
    bad: bool = False


_BLANK = object()
_INT = re.compile(r"[-+]?[0-9]+")
_FLOAT = re.compile(r"[-+]?(\.[0-9]+|[0-9]+(\.[0-9]*)?)([eE][-+]?[0-9]+)?")
_SPECIAL = {"null": None, "Null": None, "NULL": None, "~": None}
_BOOL = {"true": True, "True": True, "TRUE": True, "false": False, "False": False, "FALSE": False}
# What YAML allows, less the exotic line breaks that would make the line numbers differ from an editor's.
_BAD_CHAR = re.compile("[^\t\n\r\x20-\x7e\xa0-\u2027\u202a-\ud7ff\ue000-\ufefe\uff00-\ufffd\U00010000-\U0010ffff]")

_SYNTAX = (
    ("mapping values are not allowed", "這裡不能出現「名稱: 值」，請檢查上一行的縮排，或文字裡的冒號有沒有加引號"),
    ("'\\t'", "縮排不能用 Tab，請改用空白"),
    ("could not find expected ':'", "這一行少了冒號「:」，或縮排不對"),
    ("did not find expected", "寫到一半就換了格式，請檢查縮排、括號與逗號"),
    ("but found", "寫到一半就換了格式，請檢查縮排、括號與逗號"),
    ("but got", "寫到一半就換了格式，請檢查縮排、括號與逗號"),
    ("unexpected end of stream", "引號或括號沒有關起來"),
    ("cannot start any token", "這個符號不能放在開頭，文字請加引號"),
    ("escape", "雙引號裡的反斜線寫法不對，請改用單引號"),
)


def read_file(path: Path, label: str, problems: list[Problem]) -> Map | None:
    """The file as a tree, or None after adding to ``problems``."""
    top = SourceRef(label, 1, 1)
    try:
        with path.open("rb") as file:
            raw = file.read(MAX_BYTES + 1)
    except OSError as error:
        problems.append(Problem(f"檔案讀不到：{error.strerror or type(error).__name__}", top))
        return None
    return read_bytes(raw, label, problems)


_kept: OrderedDict[tuple[str, bytes], bytes] = OrderedDict()


def read_bytes(raw: bytes, label: str, problems: list[Problem]) -> Map | None:
    """Pickled, because every caller changes the tree it gets. A file with a problem is read again each time."""
    key = (label, raw)
    if (kept := _kept.get(key)) is not None:
        _kept.move_to_end(key)
        tree: Map = pickle.loads(kept)
        return tree
    found = len(problems)
    root = _read(raw, label, problems)
    if root is not None and len(problems) == found:
        _kept[key] = pickle.dumps(root, pickle.HIGHEST_PROTOCOL)
        if len(_kept) > KEPT_FILES:
            _kept.popitem(last=False)
    return root


def _read(raw: bytes, label: str, problems: list[Problem]) -> Map | None:
    top = SourceRef(label, 1, 1)
    if len(raw) > MAX_BYTES:
        problems.append(Problem(f"檔案太大，上限是 {MAX_BYTES // 1024} KiB", top))
        return None
    if raw.startswith((b"\xef\xbb\xbf", b"\xff\xfe", b"\xfe\xff")):
        problems.append(Problem("檔案開頭有 BOM 標記，請在編輯器另存成「UTF-8（無 BOM）」", top))
        return None
    try:
        text = raw.decode("utf-8")
    except UnicodeDecodeError as error:
        before = raw[: error.start].decode("utf-8")
        problems.append(Problem("這裡不是 UTF-8 文字，請把檔案另存成「UTF-8（無 BOM）」", _place(label, before)))
        return None
    if bad := _BAD_CHAR.search(text):
        where = _place(label, text[: bad.start()])
        problems.append(Problem(f"有不該出現的控制字元（U+{ord(bad.group()):04X}），請刪掉", where))
        return None
    builder = _Builder(label, problems)
    found = len(problems)
    try:
        root = builder.build(text)
    except _Stop:
        return None
    except MarkedYAMLError as error:
        mark = error.problem_mark or error.context_mark
        where = SourceRef(label, mark.line + 1, mark.column + 1) if mark else top
        problems.append(Problem(_syntax_message(str(error.problem or error.context or "")), where))
        return None
    except YAMLError:
        problems.append(Problem("YAML 寫法有錯，請檢查縮排、冒號與引號", top))
        return None
    if len(problems) > found:
        return None
    if root is None:
        # Everything is commented out: nothing is overridden.
        return Map({}, top)
    if not isinstance(root, Map):
        problems.append(Problem("檔案最外層要寫成「名稱: 值」", root.at))
        return None
    return root


def _place(label: str, before: str) -> SourceRef:
    lines = re.split(r"\r\n|\r|\n", before)
    return SourceRef(label, len(lines), len(lines[-1]) + 1)


def _syntax_message(problem: str) -> str:
    hint = next((text for part, text in _SYNTAX if part in problem), "請檢查這一行附近的縮排、冒號與引號")
    return f"YAML 寫法有錯：{hint}"


class _Stop(Exception):
    """The file is refused as a whole; the problem is already noted."""


class _Builder:
    def __init__(self, label: str, problems: list[Problem]) -> None:
        self.label = label
        self.problems = problems
        self.stack: list[_Open] = []
        self.anchors: dict[str, Node] = {}
        self.root: Node | None = None
        self.documents = 0

    def build(self, text: str) -> Node | None:
        events: Iterator[Any] = YAML(typ="safe", pure=True).parse(text)
        for event in events:
            if isinstance(event, DocumentStartEvent):
                self.documents += 1
                if self.documents > 1:
                    self.stop(event, "一個檔案只能有一份設定，請刪掉多出來的「---」")
                if event.version not in (None, (1, 2)):
                    self.stop(event, "只支援 YAML 1.2，請刪掉「%YAML」那一行")
            elif isinstance(event, MappingStartEvent | SequenceStartEvent):
                self.tag(event)
                if len(self.stack) >= MAX_DEPTH:
                    self.stop(event, f"縮排太深，最多 {MAX_DEPTH} 層")
                node: Seq | Map = (
                    Map({}, self.at(event)) if isinstance(event, MappingStartEvent) else Seq([], self.at(event))
                )
                self.stack.append(_Open(node, event.anchor))
            elif isinstance(event, MappingEndEvent | SequenceEndEvent):
                done = self.stack.pop()
                self.add(event, done.node, done.anchor)
            elif isinstance(event, AliasEvent):
                target = self.anchors.get(event.anchor)
                if any(event.anchor == level.anchor for level in self.stack):
                    self.stop(event, f"「*{event.anchor}」引用了包住它自己的內容")
                if target is None:
                    self.stop(event, f"找不到「&{event.anchor}」，無法引用")
                assert target is not None
                self.check_size(event, target.size + sum(level.node.size for level in self.stack))
                self.add(event, deepcopy(target), None)
            elif isinstance(event, ScalarEvent):
                self.tag(event)
                self.scalar(event)
        return self.root

    def at(self, event: Any) -> SourceRef:
        return SourceRef(self.label, event.start_mark.line + 1, event.start_mark.column + 1)

    def note(self, at: SourceRef, message: str) -> None:
        self.problems.append(Problem(message, at))

    def stop(self, event: Any, message: str) -> None:
        self.note(self.at(event), message)
        raise _Stop

    def tag(self, event: Any) -> None:
        if event.tag is not None:
            self.note(self.at(event), f"不支援 YAML 標籤「{event.tag}」，請直接寫值")

    def scalar(self, event: Any) -> None:
        at = self.at(event)
        value: Any = event.value
        plain = event.style is None or event.style == ""
        if plain:
            value = self.plain(event.value, at)
        parent = self.stack[-1] if self.stack else None
        if parent and isinstance(parent.node, Map) and parent.key_at is None:
            self.key(parent, value, at, plain)
            return
        if value is _BLANK:
            if parent is None:
                return
            if isinstance(parent.node, Map):
                assert parent.key_at is not None
                at = parent.key_at
                if not parent.bad:
                    self.note(
                        at,
                        f"「{parent.key}」後面沒有值。不需要就刪掉這一行；空清單寫 []，空的對照表寫 {{}}，"
                        "要取消門檻寫 null",
                    )
            else:
                self.note(at, "清單的「-」後面沒有值，請補上或刪掉")
            value = None
        self.add(event, Scalar(value, at), event.anchor)

    def key(self, parent: _Open, value: Any, at: SourceRef, plain: bool) -> None:
        parent.key_at = at
        parent.bad = True
        if plain and value == "<<":
            self.note(at, "不支援「<<」合併，請直接寫出欄位")
        elif value is _BLANK or isinstance(value, bool | float) or value is None:
            self.note(at, "冒號前面要寫欄位名稱")
        else:
            assert isinstance(parent.node, Map)
            key = as_number(value)
            if first := parent.node.entries.get(key):
                self.note(at, f"「{key}」重複了，第 {first.at.line} 行已經寫過")
            else:
                parent.key = key
                parent.bad = False

    def plain(self, text: str, at: SourceRef) -> Any:
        """The core schema of YAML 1.2: ``off`` and ``yes`` are text, ``010`` is ten."""
        if text == "":
            return _BLANK
        if text in _SPECIAL:
            return None
        if text in _BOOL:
            return _BOOL[text]
        if _INT.fullmatch(text) or re.fullmatch(r"0x[0-9a-fA-F]+|0o[0-7]+", text):
            if len(text) > 18:
                self.note(at, "數字太大")
                return 0
            return int(text, 0) if text[:2] in ("0x", "0o") else int(text)
        if _FLOAT.fullmatch(text):
            return float(text)
        if re.fullmatch(r"[-+]?\.(inf|Inf|INF)|\.(nan|NaN|NAN)", text):
            return float(text.replace(".", ""))
        return text

    def add(self, event: Any, node: Node, anchor: str | None) -> None:
        if anchor:
            self.anchors[anchor] = node
        if not self.stack:
            self.check_size(event, node.size)
            self.root = node
            return
        parent = self.stack[-1]
        if isinstance(parent.node, Seq):
            parent.node.items.append(node)
        elif parent.key_at is None:
            at = self.at(event) if isinstance(event, AliasEvent) else node.at
            self.note(at, "冒號前面要寫欄位名稱，不能是清單或對照表")
            parent.key_at, parent.bad = at, True
            return
        else:
            if not parent.bad:
                assert parent.key is not None
                parent.node.entries[parent.key] = Entry(parent.key_at, node, parent.key)
            parent.key = parent.key_at = None
            parent.bad = False
        parent.node.size += node.size
        self.check_size(event, parent.node.size)

    def check_size(self, event: Any, size: int) -> None:
        if size > MAX_NODES:
            self.stop(event, f"內容展開後太大，最多 {MAX_NODES} 個值")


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
