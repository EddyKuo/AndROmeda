"""Checks data against a model and says what is wrong in Traditional Chinese, at the exact place."""

from __future__ import annotations

from collections.abc import Mapping
from difflib import get_close_matches
from typing import Any

from pydantic import BaseModel, ValidationError

from ro_agent.config.models import AutoUse
from ro_agent.config.profile import LoadedProfile, Problem
from ro_agent.config.tree import Map, Node, Scalar, step, to_data
from ro_agent.config.walk import Path, child_hint, model_of
from ro_agent.engine.types import SourceRef


def check(model: type[BaseModel], root: Map, prefix: Path = ()) -> list[Problem]:
    try:
        model.model_validate(to_data(root))
    except ValidationError as error:
        # A value that fits no arm of a union gives one error for each arm: say it once.
        found: dict[Path, list[tuple[Mapping[str, Any], int]]] = {}
        for item in error.errors(include_url=False):
            path, _, _ = _locate(root, item["loc"])
            found.setdefault(path, []).append((item, len(path)))
        return [_problem(model, root, path, items, prefix) for path, items in found.items()]
    return []


# Of config.models.RouteName.
_TAGS = ("name", "maps", "row", "one")


def _locate(root: Node, loc: tuple[int | str, ...]) -> tuple[Path, Node, SourceRef]:
    """As far along ``loc`` as the file goes; the rest names an arm of a union or a missing field. Of a union whose
    arms are told apart beforehand (Tag) the arm stands in the middle."""
    node, at, path = root, root.at, []
    for part in loc:
        if (child := step(node, part)) is None:
            if part in _TAGS:
                continue
            break
        node, at = child
        path.append(part)
    return tuple(path), node, at


def _problem(
    model: type[BaseModel], root: Map, path: Path, items: list[tuple[Mapping[str, Any], int]], prefix: Path
) -> Problem:
    _, node, key_at = _locate(root, path)
    item, used = items[0]
    kind, ctx = item["type"], item.get("ctx") or {}
    rest = item["loc"][used:]
    # The place of the value itself, except where the key is what is wrong.
    at = node.at
    if kind == "extra_forbidden":
        at, message = key_at, _unknown_field(model, path)
    elif "[key]" in rest:
        at, message = key_at, f"「{path[-1]}」不能當名稱，要寫名稱或數字編號"
    elif kind == "missing":
        message = f"少了必要的「{rest[-1] if rest else ''}」"
        path = (*path, *rest[-1:])
    elif isinstance(node, Scalar) and node.value is None:
        message = "這裡不能是空的（null）；不需要就刪掉這一行"
    elif len(items) > 1:
        message = _union_message(items)
    else:
        message = _message(kind, ctx)
    return Problem(message + _shown(node, kind), at, LoadedProfile.path_of(*prefix, *path))


def _shown(node: Node, kind: str) -> str:
    if kind in ("extra_forbidden", "missing") or not isinstance(node, Scalar) or node.value is None:
        return ""
    value = {True: "true", False: "false"}[node.value] if isinstance(node.value, bool) else str(node.value)
    return f"（目前寫的是「{value if len(value) <= 40 else value[:40] + '…'}」）"


def _unknown_field(model: type[BaseModel], path: Path) -> str:
    name = str(path[-1])
    parent: Any = model
    for part in path[:-1]:
        parent = child_hint(parent, part)
    owner = model_of(parent)
    known = list(owner.model_fields) if owner else []
    close = get_close_matches(name, known, n=1, cutoff=0.6)
    if owner is AutoUse and not close:
        return f"不認得的欄位「{name}」，可以寫的有：{'、'.join(known)}"
    return f"不認得的欄位「{name}」" + (f"，你是不是指「{close[0]}」？" if close else "，請檢查拼字與縮排")


def _union_message(items: list[tuple[Mapping[str, Any], int]]) -> str:
    kinds = {item["type"] for item, _ in items}
    if kinds <= {"int_type", "string_type", "string_too_short", "int_from_float"}:
        return "要寫名稱或數字編號"
    return _message(items[0][0]["type"], items[0][0].get("ctx") or {})


def _message(kind: str, ctx: Mapping[str, Any]) -> str:
    if kind == "value_error":
        # Our own validators already speak Chinese.
        return str(ctx.get("error", "這個值不合規定"))
    if kind == "literal_error":
        return f"只能寫 {ctx.get('expected', '').replace(' or ', '、').replace(', ', '、').replace(chr(39), '')}"
    if kind in ("greater_than_equal", "greater_than"):
        return f"不可小於 {ctx.get('ge', ctx.get('gt'))}"
    if kind in ("less_than_equal", "less_than"):
        return f"不可大於 {ctx.get('le', ctx.get('lt'))}"
    if kind == "too_short":
        return f"至少要有 {ctx.get('min_length')} 項"
    if kind == "too_long":
        return f"最多只能有 {ctx.get('max_length')} 項"
    return _FIXED.get(kind, "這個值不合規定，寫法看「範本」的「怎麼寫設定.md」")


_FIXED = {
    "int_type": "要寫整數，不加引號、小數點或 %",
    "int_from_float": "要寫整數，不加引號、小數點或 %",
    "float_type": "要寫數字，不加引號或 %",
    "finite_number": "要寫一般的數字",
    "string_type": "要寫文字；如果本來就是一串數字，請加引號",
    "string_too_short": "不能是空白文字",
    "string_pattern_mismatch": '格式不對，時間要寫成 "HH:MM"，例如 "23:30"',
    "bool_type": "只能寫 true 或 false",
    "list_type": "要寫成清單：每項一行、前面加「- 」，或寫成 [甲, 乙]；空清單寫 []",
    "dict_type": "要寫成「名稱: 值」的對照表；空的寫 {}",
    "model_type": "要寫成「欄位: 值」，並往右縮排",
    "model_attributes_type": "要寫成「欄位: 值」，並往右縮排",
}
