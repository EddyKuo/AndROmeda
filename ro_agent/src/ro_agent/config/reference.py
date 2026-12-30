"""範本/全部選項.yaml: every setting there is, with what it does and what it is when nobody writes it.

Made from the models and the presets, so it cannot fall behind them. Used as it is, it changes nothing but that what
drops on its map is sold: what a job file decides, and what has no value until somebody writes one, stands in a comment.
"""

from __future__ import annotations

import json
import re
import unicodedata
from collections.abc import Iterator
from pathlib import Path
from typing import Any, get_args, get_origin

from pydantic import BaseModel

from ro_agent.config.book import Book
from ro_agent.config.loader import PLAYER_FILE, SECTIONS
from ro_agent.config.merge import merge
from ro_agent.config.models import EncounterFile, JobFile
from ro_agent.config.tree import Entry, Map, to_data
from ro_agent.config.values import Amount
from ro_agent.config.walk import child_hint, model_of, rows_of
from ro_agent.config.yaml_reader import read_file
from ro_agent.engine.types import SourceRef
from ro_agent.rules.potions import KINDS

NAME = "全部選項.yaml"
WIDTH = 100
# So many entries of a long table are enough to show how it goes.
MOST_ENTRIES = 12
SHOWN_ENTRIES = 5
CHAPTERS: tuple[tuple[str, tuple[str, ...]], ...] = (
    ("遊戲和帳號", ("start", "client", "server", "game_args", "auto_reload", "account")),
    ("可以做什麼、花多少", ("ask_in_game", "deny", "spending")),
    (
        "角色和目標",
        (
            "mode",
            "character",
            "goal",
            "break_schedule",
            "job_change",
            "route",
            "exp_quests",
            "eden_quests",
            "story_quests",
            "job_quests",
            "build",
            "growth_plan",
            "styles",
            "quest_goals",
        ),
    ),
    (
        "在哪裡打、打什麼",
        ("kill_steal", "lock_map", "fallback_areas", "teleport_search", "monsters", "loot", "leave_map"),
    ),
    ("保命", ("auto_use", "auto_use_defaults", "recovery_items", "sit_auto", "teleport_auto", "safety")),
    ("回城、買賣和物品", ("home", "town_service", "when_poor", "items")),
    ("職業打法", tuple(JobFile.model_fields)),
    ("隊伍和夥伴", ("party", "party_follow", "companions")),
    ("首領戰", tuple(name for name in EncounterFile.model_fields if name != "includes")),
)
_OTHER = "其他"
# How a description begins of what hardly anybody will want to change, and of what has a better word by now.
FINE, OLD = "〔微調〕", "〔舊寫法〕"
# A job or encounter file decides these; written here they would go before it.
_BY_JOB = (JobFile.model_fields.keys() | EncounterFile.model_fields.keys()) - {"includes"}

_HEAD = """# yaml-language-server: $schema=../../schemas/settings.schema.json
# ============================================================================
# 「設定.yaml」可以寫的全部選項。這個檔案只是拿來查的，程式不會讀它。
#
# 冒號後面是沒寫時的值，只要把想改的那幾行抄到「設定.yaml」。有往右縮排的，要連上面那一行一起抄。
# 標著〔微調〕的一般不用看，也不用改。舊檔案裡的寫法放在最後一章，還可以用，新的設定請寫前面那些。
# 清單裡的每一條都可以加上 off: true＝暫時不用這一條，不必刪掉。
# 前面有「#」的沒有預設值，或由 includes 的打法檔決定，要用時把「#」拿掉、填上值。
# 除了 start 和 plans，每一項都可以寫在最外層（所有方案共用），也可以寫在某個方案裡（只有那個方案用）。
# ============================================================================
"""


def render(presets: Path) -> str:
    writer = _Writer(_presets(presets))
    rows = [_HEAD]
    named = {name for _, names in CHAPTERS for name in names}
    rest = tuple(name for name in Book.model_fields if name not in named)
    for title, names in (*CHAPTERS, (_OTHER, rest)):
        rows.append(f"\n# ---------- {title} ----------")
        for name in names:
            rows += ["", *writer.field(Book, name, (name,), 0, hidden=name in _BY_JOB)]
    rows.append("\n# ---------- 舊寫法 ----------")
    rows += writer.old()
    return "\n".join(rows) + "\n"


def _presets(presets: Path) -> dict[str, Any]:
    """What a plan of 設定.yaml begins with, without a job."""
    top = Map({}, SourceRef("", 1))
    paths = [*sorted((presets / "control").glob("*.yaml")), presets / PLAYER_FILE]
    for path in paths:
        tree = read_file(path, path.name, []) if path.is_file() else None
        if tree is None:
            continue
        if path.stem in SECTIONS and path.stem != "config":
            tree = Map({path.stem: Entry(tree.at, tree, path.stem)}, tree.at)
        merged = merge(top, tree)
        assert isinstance(merged, Map)
        top = merged
    data: dict[str, Any] = to_data(top)
    items = data.get("items", {})
    if items.get("potions", {}).get("enabled"):
        # They are chosen then; amounts in the player's own file would end that (shortcuts.own_potions_first).
        for kind in KINDS.values():
            items.get("supplies", {}).pop(kind.name, None)
    return data


class _Writer:
    def __init__(self, preset: dict[str, Any]) -> None:
        self._preset = preset
        # The kinds of rules that have been explained, and where.
        self._told: dict[type[BaseModel], str] = {}
        # Left for the last chapter: the model, the name in it, and the way there.
        self._old: list[tuple[type[BaseModel], str, tuple[str, ...]]] = []

    def old(self) -> Iterator[str]:
        """All of it in comments: ``items`` cannot stand in the file twice."""
        found, self._old = self._old, []
        above: tuple[str, ...] = ()
        for model, name, path in found:
            if path[:-1] != above:
                above = path[:-1]
                yield "#"
                yield f"# {'.'.join(above)} 底下的："
            for row in self.field(model, name, path, 2, hidden=False):
                bare = row.lstrip()
                yield f"#   {bare.removeprefix('# ')}" if bare.startswith("#") else f"# {row}".rstrip()

    def field(
        self, model: type[BaseModel], name: str, path: tuple[str, ...], deep: int, *, hidden: bool
    ) -> Iterator[str]:
        info = model.model_fields[name]
        pad = " " * deep
        yield from _comment(info.description or "", pad)
        mark = f"{pad}# " if hidden else pad
        inner, whole = model_of(info.annotation), None
        if isinstance(info.default, str):
            # A word will do too, and is what holds.
            inner, whole = None, inner
        if inner is not None and not hidden and not _may_be_none(info.annotation):
            yield f"{pad}{name}:"
            for part in self._in_order(inner, path):
                yield from self.field(inner, part, (*path, part), deep + 2, hidden=hidden)
            return
        value = self._value(info, path)
        if value is None:
            yield f"{pad}# {name}:"
        elif inner is not None:
            # Of a chapter that a job file decides, every part stands in the comment.
            yield f"{pad}# {name}:"
            for part in self._in_order(inner, path):
                yield from (f"{pad}#   {row}" for row in self._part(inner, part, (*path, part)))
        else:
            yield from (f"{mark}{row}" for row in _written(name, value))
        rule = model_of(child_hint(info.annotation, 0)) if inner is None else inner if value is None else None
        if rule is not None and name != "plans":
            yield from self._explain(rule, ".".join(path), f"{pad}#")
        if whole is not None:
            yield f"{pad}# 只寫一條、不用清單，就是一直待在那裡。大括號裡可以寫："
            yield from (f"{pad}#   {part}：{each.description}" for part, each in whole.model_fields.items())

    def _in_order(self, model: type[BaseModel], path: tuple[str, ...]) -> list[str]:
        """What hardly anybody changes comes last, and the old words not at all."""
        said = {name: info.description or "" for name, info in model.model_fields.items()}
        self._old += [(model, name, (*path, name)) for name, text in said.items() if text.startswith(OLD)]
        return sorted(
            (n for n, text in said.items() if not text.startswith(OLD)), key=lambda n: said[n].startswith(FINE)
        )

    def _part(self, model: type[BaseModel], name: str, path: tuple[str, ...]) -> Iterator[str]:
        value = self._value(model.model_fields[name], path)
        head = [f"{name}:"] if value is None else list(_written(name, value))
        yield f"{head[0]}   # {model.model_fields[name].description}"
        yield from head[1:]

    def _value(self, info: Any, path: tuple[str, ...]) -> Any:
        found: Any = self._preset
        for part in path:
            if not isinstance(found, dict) or part not in found:
                default = info.get_default(call_default_factory=True)
                if isinstance(default, Amount):
                    return str(default) if default.percent else default.value
                return default.model_dump(mode="json") if isinstance(default, BaseModel) else default
            found = found[part]
        return found

    def _explain(self, rule: type[BaseModel], here: str, mark: str) -> Iterator[str]:
        """The fields of one rule of a list; once for each kind."""
        base = next((told for told in self._told if issubclass(rule, told)), None)
        fields = [n for n in rule.model_fields if n != "off" and (base is None or n not in base.model_fields)]
        if base is not None:
            more = "，另外還有：" if fields else "。"
            yield f"{mark} 每一條可以寫的和 {self._told[base]} 一樣{more}"
        else:
            yield f"{mark} 每一條可以寫："
        self._told.setdefault(rule, here)
        for name in sorted(fields, key=lambda n: not rule.model_fields[n].is_required()):
            info = rule.model_fields[name]
            need = "（一定要寫）" if info.is_required() else ""
            yield f"{mark}   {name}{need}：{info.description}"
        for name in fields:
            inner = rows_of(rule.model_fields[name].annotation)
            if inner is not None and inner not in self._told:
                yield f"{mark}   {name} 裡面："
                yield from self._explain(inner, f"{here}.{name}", f"{mark}  ")
        if mark.startswith(" "):
            yield ""


def _may_be_none(hint: Any) -> bool:
    return type(None) in get_args(hint) and get_origin(hint) is not list


def _comment(text: str, pad: str) -> Iterator[str]:
    """Broken after a sentence or a part of one, as Chinese has no spaces."""
    row = ""
    for part in re.findall(r"[^，。；]*[，。；]*", text):
        if row and _width(row + part) > WIDTH:
            yield f"{pad}# {row.strip()}"
            row = ""
        row += part
    if row.strip():
        yield f"{pad}# {row.strip()}"


def _width(text: str) -> int:
    return sum(2 if unicodedata.east_asian_width(c) in "WF" else 1 for c in text)


def _written(name: str, value: Any) -> Iterator[str]:
    """``name: value`` in as few lines as can be read."""
    short = f"{name}: {flow(value)}"
    if _width(short) <= WIDTH or not isinstance(value, list | dict):
        yield short
        return
    yield f"{name}:"
    if isinstance(value, dict):
        rows = [f"  {flow(key)}: {flow(item)}" for key, item in value.items()]
        # The entries that are left out hold all the same: such tables are added up.
        few = rows if len(rows) <= MOST_ENTRIES else rows[:SHOWN_ENTRIES]
        yield from few
        if few != rows:
            yield f"  # 隨附的還有 {len(rows) - len(few)} 條，不寫也有效。寫同一個名稱就會蓋過去"
    else:
        yield from (f"  - {flow(item)}" for item in value)


def flow(value: Any) -> str:
    if isinstance(value, dict):
        return "{ " + ", ".join(f"{flow(k)}: {flow(v)}" for k, v in value.items()) + " }" if value else "{}"
    if isinstance(value, list):
        return "[" + ", ".join(map(flow, value)) + "]"
    if isinstance(value, Amount):
        value = str(value) if value.percent else value.value
    if isinstance(value, str) and re.fullmatch(r"\d+%|[^\W\d]\w*(/\w+\.yaml)?", value):
        if value.casefold() not in ("true", "false", "null"):
            return value
    return json.dumps(value, ensure_ascii=False)
