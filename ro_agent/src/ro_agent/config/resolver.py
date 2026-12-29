"""Finds out what every name in the settings means (265 §4.1, 266 §8), in batches, before anything is merged."""

from __future__ import annotations

import re
from collections.abc import Iterable, Mapping, Sequence
from dataclasses import dataclass

from ro_agent.config.profile import Catalog, NameTable, Problem, Resolved
from ro_agent.config.values import Ref
from ro_agent.config.walk import NameUse, as_number
from ro_agent.engine.types import SourceRef
from ro_agent.rules import effects, map_names
from ro_agent.rules.keep_table import GROUPS

# 266 §8: the host's default limit.
MAX_BATCH = 128
OTHERS = "@others"
GEAR = "@equipment"
# In these a name that several things share means all of them. An item must be told exactly: it could be sold.
SHARED_NAMES = frozenset({"monster"})
DOMAIN_LABELS = {"item": "物品", "monster": "怪物", "skill": "技能", "status": "狀態", "map": "地圖"}

NUMBERED = re.compile(r"^(.*?)\s*#([0-9]{1,18})$", re.DOTALL)
_RANGE = re.compile(r"^([0-9]{1,18})\.\.([0-9]{1,18})$")


@dataclass(frozen=True, slots=True)
class PlacedName:
    """A name and where it was written."""

    use: NameUse
    source: SourceRef
    path: str


class CatalogChanged(Exception):
    """The tables were replaced half way: results from two versions must not be mixed."""


def as_range(ref: Ref) -> tuple[int, int] | None:
    match = _RANGE.match(ref) if isinstance(ref, str) else None
    return (int(match[1]), int(match[2])) if match else None


def ident(
    domain: str, ref: Ref, names: Mapping[tuple[str, Ref], Resolved]
) -> tuple[str, Ref] | tuple[str, frozenset[int]]:
    """The same for two spellings of one thing, if both are known. A shared name is the set of all it means."""
    entry = names.get((domain, ref))
    if entry and entry.id is not None:
        return domain, entry.id
    if entry and entry.status == "resolved" and entry.ids:
        return domain, frozenset(entry.ids)
    return domain, as_number(ref)


def look_up(catalog: Catalog, wanted: Iterable[tuple[str, Ref]]) -> tuple[dict[tuple[str, Ref], Resolved], str]:
    """Results by (domain, name as written), and the version they all come from."""
    refs = list(dict.fromkeys(wanted))
    for _ in range(2):
        try:
            return _look_up(catalog, refs)
        except CatalogChanged:
            continue
    raise CatalogChanged


def add_givers(
    catalog: Catalog, table: dict[tuple[str, Ref], Resolved], refs: Iterable[tuple[str, Ref]], version: str
) -> None:
    """A status may be called by the name of an item that gives it: 覺醒藥水 for what shows after one was drunk."""
    for word, ids in effects.STATUS_WORDS.items():
        if ("status", word) in refs:
            table["status", word] = Resolved("resolved", name=word, ids=ids)
    lost = [ref for domain, ref in refs if domain == "status" and isinstance(ref, str) and _is_lost(table, ref)]
    if not lost:
        return
    items, seen = look_up(catalog, [("item", ref) for ref in lost])
    if seen != version:
        raise CatalogChanged
    for ref in lost:
        item = items["item", ref]
        given = tuple(dict.fromkeys(s for i in (item.id, *item.ids) for s in effects.statuses_of(i)))
        if given:
            table["status", ref] = Resolved("resolved", name=item.name or ref, ids=given)


def _is_lost(table: Mapping[tuple[str, Ref], Resolved], ref: Ref) -> bool:
    found = table.get(("status", ref))
    return found is not None and found.id is None and not found.ids


def _look_up(catalog: Catalog, refs: Sequence[tuple[str, Ref]]) -> tuple[dict[tuple[str, Ref], Resolved], str]:
    version = catalog.version
    # "棉襯衫 #2302" is looked up as 2302; the words are then compared with what that number is.
    numbered = {key: m for key in refs if isinstance(key[1], str) and (m := NUMBERED.match(key[1]))}
    queries: dict[tuple[str, Ref], None] = {}
    for key in refs:
        if key in numbered:
            queries[(key[0], int(numbered[key][2]))] = None
            if words := numbered[key][1].strip():
                queries[(key[0], words)] = None
        else:
            queries[(key[0], as_number(key[1]))] = None
    answers: dict[tuple[str, Ref], Resolved] = {}
    for domain in dict.fromkeys(domain for domain, _ in queries):
        batch = [ref for d, ref in queries if d == domain]
        for start in range(0, len(batch), MAX_BATCH):
            part = batch[start : start + MAX_BATCH]
            results = catalog.resolve(domain, part)
            if catalog.version != version:
                raise CatalogChanged
            answers.update(zip(((domain, ref) for ref in part), results, strict=True))
    found = {}
    for key in refs:
        domain, ref = key
        if key in numbered:
            words = numbered[key][1].strip()
            by_id = answers[(domain, int(numbered[key][2]))]
            found[key] = _keep_number(_agree(by_id, words, answers.get((domain, words))), numbered[key][2], words)
        else:
            answer = answers[(domain, as_number(ref))]
            if answer.status == "ambiguous" and domain in SHARED_NAMES and answer.ids:
                answer = Resolved("resolved", name=str(ref), ids=answer.ids)
            found[key] = _keep_number(answer, as_number(ref))
    return found, version


def _keep_number(answer: Resolved, number: Ref, name: str = "") -> Resolved:
    """A number the tables do not cover still says which one is meant; it only stays unchecked."""
    if answer.status != "unsupported" or answer.id is not None or not str(number).isdecimal():
        return answer
    return Resolved("unsupported", int(number), name or None)


def _agree(by_id: Resolved, words: str, by_words: Resolved | None) -> Resolved:
    if by_id.status != "resolved" or by_words is None or by_id.name is None:
        return by_id
    if by_words.status == "resolved" and by_words.id == by_id.id:
        return by_id
    if by_words.status == "ambiguous" and by_id.id in by_words.ids:
        return by_id
    if re.sub(r"\s", "", words) == re.sub(r"\s|\[\d\]$", "", by_id.name):
        return by_id
    return Resolved("mismatch", by_id.id, by_id.name)


def special_problem(use: NameUse) -> str | None:
    """What is wrong with a range or ``@others``; "" if it is fine and needs no look up; None for a plain name."""
    ref = use.ref
    if ref == effects.FAST and (use.domain == "status" or (use.domain == "item" and "auto_use" in use.path)):
        return ""
    if isinstance(ref, str) and ref.startswith("@") and use.domain == "item" and "auto_use" in use.path:
        known = "、".join(f'"@{name}"' for name in effects.EDIBLE)
        return "" if effects.is_group(ref) else f"auto_use 不能用「{ref}」，可以寫的分類有 {known}"
    if isinstance(ref, str) and ref.startswith("@"):
        if ref not in (OTHERS, GEAR) and ref[1:] not in GROUPS:
            known = "、".join(f"@{name}" for name in GROUPS)
            return f'不認得「{ref}」，可以寫的有 "{OTHERS}"（其他所有的）、"{GEAR}"（沒穿的裝備）和這些分類：{known}'
        items = use.domain == "item" and use.is_key and "each" in use.path
        if ref != OTHERS:
            return "" if items else f'"{ref}" 只能寫在 items 的 each'
        monsters = use.domain == "monster" and "priority_order" in use.path
        return "" if monsters or items else f'"{OTHERS}" 只能寫在 monsters 的 priority_order 或 items 的 each'
    if isinstance(ref, str) and use.domain == "monster" and ".." in ref:
        limits = as_range(ref)
        if limits is None:
            return f'範圍「{ref}」要寫成 "6001..6046"'
        if use.path[-1] == "boss":
            return "boss 只能寫一隻怪，不能寫範圍"
        return "" if limits[0] <= limits[1] else f"範圍「{ref}」的前面要小於後面"
    return None


def problem_of(placed: PlacedName, entry: Resolved) -> Problem | None:
    use = placed.use
    kind = DOMAIN_LABELS.get(use.domain, use.domain)
    # A comment starts at " #", so a name with a number only works in quotes.
    if entry.status == "ambiguous":
        choices = "、".join(entry.candidates)
        text = f"有好幾個{kind}都叫「{use.ref}」，請連引號一起改寫成其中一個：{choices}"
    elif entry.status == "mismatch":
        text = f"「{use.ref}」的編號和名稱不合：{entry.id} 號是「{entry.name}」"
    elif entry.status == "not_found":
        what = f"沒有編號 {use.ref} 的{kind}" if isinstance(as_number(use.ref), int) else f"找不到{kind}「{use.ref}」"
        text = what + _did_you_mean(entry)
    else:
        return None
    return Problem(text, placed.source, placed.path)


def _did_you_mean(entry: Resolved) -> str:
    return f"，你是不是指 {'、'.join(entry.candidates)}？" if entry.candidates else ""


def pending_warnings(names: Iterable[PlacedName], table: NameTable) -> list[Problem]:
    """One 待查 warning for each kind of name, and one for each name that looks like a slip."""
    waiting: dict[str, dict[Ref, PlacedName]] = {}
    warnings = []
    for placed in names:
        use = placed.use
        entry = table.entries.get((use.domain, use.ref))
        if isinstance(use.ref, int) and placed.source.file.endswith(".json"):
            # Numbers in what our own tools made are right (presets/routes.json and maps.json).
            continue
        if use.domain == "map" and map_names.name(str(use.ref)) is not None:
            # We have a table of all maps ourselves.
            continue
        if entry is None or entry.status != "unsupported" or use.ref in waiting.get(use.domain, {}):
            continue
        waiting.setdefault(use.domain, {})[use.ref] = placed
        if entry.candidates:
            kind = DOMAIN_LABELS.get(use.domain, use.domain)
            text = f"待查：目錄裡沒有{kind}「{use.ref}」" + _did_you_mean(entry)
            warnings.append(Problem(text, placed.source, placed.path))
    for domain, refs in waiting.items():
        first = next(iter(refs.values()))
        some = "、".join(str(ref) for ref in list(refs)[:5]) + ("…" if len(refs) > 5 else "")
        text = f"待查：{len(refs)} 個{DOMAIN_LABELS.get(domain, domain)}名稱還沒核對（{some}），連上遊戲後才能確認"
        warnings.append(Problem(text, first.source, first.path))
    return warnings
