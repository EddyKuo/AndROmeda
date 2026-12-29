"""Merges settings trees (265 §2): mappings by key and deep, lists replaced whole, the last scalar wins.

A monster's name can mean several monsters. A rule for one of them ("波利 #1002") starts from the rule for the name
and holds for that one; a rule for the name in a later file still changes what earlier files said of the one.

Three settings protect the player and are merged the strict way instead, over the files that set them:

* ``monsters.ignore_list``: all lists are added together, the presets' too. A ban is never lost by writing a list,
  only by naming it in ``monsters.ignore_remove``, which takes it out of what the files before had.
* ``goal.max_zeny_spent``: the smallest limit; 0 means "no limit", so any other number is stricter.
* ``town_service.min_zeny_reserve``: the largest reserve.

For the two numbers the preset's value is only a starting value: it counts when the player's files say nothing.
Otherwise nobody could ever spend more than the preset. Among the player's own files (control/ and the profile) the
stricter one holds, with a warning at the one that lost. Within one file, 設定.yaml, a plan's own number simply holds.

Cells belong to a map: a file that names another ``lock_map.map`` leaves behind the centre, waypoints and other places
that the files before it wrote for the old one. Who follows a party leader hunts where the leader is: the preset's
hunting map and its cells count for nothing then, unless a file names a map.

Everything else is an ordinary setting, and the last file wins: return and resume weight (65, 60, 58 gives 58), HP and
SP gates, supplies, free slots, death and time goals. ``keep_at_least`` and ``min_*_after`` are parts of a rule in a
list, and a list is always taken whole from one file.
"""

from __future__ import annotations

from collections.abc import Hashable, Mapping, Sequence, Set
from dataclasses import dataclass
from enum import IntEnum

from ro_agent.config.profile import Problem, Resolved
from ro_agent.config.resolver import as_range, ident
from ro_agent.config.tree import Entry, Map, Node, Scalar, Seq, find, plain, with_entry, without
from ro_agent.config.values import Ref
from ro_agent.engine.types import SourceRef


class Rank(IntEnum):
    """265 §2, low to high. The panel's settings for one run are no file."""

    PRESET = 1
    JOB = 2
    ENCOUNTER = 3
    # The step of the training route in use (config.routes).
    ROUTE = 4
    # What ``home`` stands for: no file either.
    HOME = 5
    PLAYER = 6
    PROFILE = 7
    # Where to get the material that a job quest asks for now (config.job_quests).
    QUEST = 8


# The settings of lock_map that are cells of its map.
_PLACES = frozenset({"center", "radius", "polygon", "waypoints", "avoid_zones", "retreat_point"})


@dataclass(frozen=True, slots=True)
class Layer:
    rank: Rank
    # The name of a field of Settings. Job and encounter files go into "config".
    section: str
    root: Map


def merge(low: Node | None, high: Node) -> Node:
    if not isinstance(high, Map):
        return high
    # Always new mappings and entries: the layers stay as they were read.
    entries = dict(low.entries) if isinstance(low, Map) else {}
    keys = _first_keys(entries)
    # Shared names first, so that a rule for one of the monsters has the last word within a file.
    for key, entry in sorted(high.entries.items(), key=lambda item: _shared(item[1].ident) is None):
        if members := _shared(entry.ident):
            for other, old in list(entries.items()):
                if _is_one_of(old.ident, members):
                    if isinstance(entry.value, Map):
                        entries[other] = Entry(old.at, merge(old.value, entry.value), old.ident)
                    else:
                        del entries[other]
            keys = _first_keys(entries)
        # The same monster in another spelling is the same rule; the key it had first is kept.
        same = keys.get(entry.ident, key)
        was = entries.get(same)
        base = was or _shared_with(entry.ident, entries)
        entries[same] = Entry(entry.at, merge(base.value if base else None, entry.value), entry.ident)
        if was is None or was.ident == entry.ident:
            keys[entry.ident] = same
        else:
            keys = _first_keys(entries)
    return Map(entries, high.at)


def _first_keys(entries: dict[str | int, Entry]) -> dict[Hashable, str | int]:
    """What a key means to the first key that means it. To look through all the entries for each new one takes long."""
    return {entry.ident: key for key, entry in reversed(entries.items())}


def _shared_with(ident: Hashable, entries: Mapping[str | int, Entry]) -> Entry | None:
    """The rule for all monsters of a name, if there is one and this is one of them."""
    if not (isinstance(ident, tuple) and ident[0] == "monster"):
        return None
    return next((entry for entry in entries.values() if _is_one_of(ident, _shared(entry.ident))), None)


def _shared(ident: Hashable) -> frozenset[int] | None:
    """The monsters that a shared name means."""
    return ident[1] if isinstance(ident, tuple) and isinstance(ident[1], frozenset) else None


def _is_one_of(ident: Hashable, members: frozenset[int] | None) -> bool:
    return members is not None and isinstance(ident, tuple) and ident[0] == "monster" and ident[1] in members


def merge_layers(
    layers: Sequence[Layer], names: Mapping[tuple[str, Ref], Resolved], warnings: list[Problem] | None = None
) -> Map:
    """All layers, lowest first, as one tree with the fields of Settings at the top."""
    ordered = sorted(layers, key=lambda layer: layer.rank)
    top = Map({}, SourceRef("", 1))
    for layer in ordered:
        root = layer.root
        if layer.rank in (Rank.JOB, Rank.ENCOUNTER):
            root = without(root, "includes")
        if layer.section == "config":
            top = _on_another_map(top, root, names)
        top_entry = Map({layer.section: Entry(root.at, root, layer.section)}, top.at)
        merged = merge(top, top_entry)
        assert isinstance(merged, Map)
        top = merged
        if layer.section == "config" and layer.rank is Rank.PRESET and goes_with_leader(ordered):
            top = _without_places(top, _PLACES | {"map"})
    noted = warnings if warnings is not None else []
    _add_up_ignored(ordered, top, names, noted)
    _strictest(ordered, top, ("goal", "max_zeny_spent"), True, noted)
    _strictest(ordered, top, ("town_service", "min_zeny_reserve"), False, noted)
    return top


def _on_another_map(top: Map, root: Map, names: Mapping[tuple[str, Ref], Resolved]) -> Map:
    """``top`` without the places of its hunting map when ``root`` chooses another map."""
    old, new = find(top, ("config", "lock_map", "map")), find(root, ("lock_map", "map"))
    if old is None or new is None or _map_ident(old, names) == _map_ident(new, names):
        return top
    return _without_places(top, _PLACES)


def goes_with_leader(layers: Sequence[Layer]) -> bool:
    """Party following is on, and no file but the preset names a hunting map."""
    roots = sorted((layer for layer in layers if layer.section == "config"), key=lambda layer: layer.rank)
    told = [found.value for layer in roots if (found := find(layer.root, ("party_follow", "enabled"))) is not None]
    on = bool(told) and isinstance(told[-1], Scalar) and told[-1].value is True
    named = any(layer.rank is not Rank.PRESET and find(layer.root, ("lock_map", "map")) for layer in roots)
    return on and not named


def _without_places(top: Map, left_out: Set[str]) -> Map:
    config, area = find(top, ("config",)), find(top, ("config", "lock_map"))
    if config is None or area is None or not isinstance(config.value, Map) or not isinstance(area.value, Map):
        return top
    kept = without(area.value, *left_out)
    return with_entry(top, "config", with_entry(config.value, "lock_map", kept))


def _map_ident(entry: Entry, names: Mapping[tuple[str, Ref], Resolved]) -> Hashable:
    value = plain(entry.value)
    if isinstance(value, str) and ("map", value) not in names:
        return "map", value.casefold()
    return ident("map", value, names) if isinstance(value, int | str) else None


Span = tuple[int, int]


@dataclass(slots=True)
class _Ban:
    item: Scalar
    ident: Hashable
    # The numbers it means, None while the name is not known.
    spans: list[Span] | None
    cut: bool = False

    def nodes(self) -> list[Node]:
        if not self.cut:
            return [self.item]
        return [Scalar(low if low == high else f"{low}..{high}", self.item.at) for low, high in self.spans or []]


def _bans(layer: Layer, key: str, names: Mapping[tuple[str, Ref], Resolved]) -> list[_Ban]:
    found = find(layer.root, [key]) if layer.section == "monsters" else None
    bans = []
    for item in found.value.items if found and isinstance(found.value, Seq) else ():
        if not isinstance(item, Scalar) or not isinstance(item.value, int | str):
            continue
        mark = ident("monster", item.value, names)
        spans: list[Span] | None = None
        if limits := as_range(item.value):
            spans = [limits]
        elif isinstance(mark[1], frozenset):
            spans = [(id_, id_) for id_ in sorted(mark[1])]
        elif isinstance(mark[1], int):
            spans = [(mark[1], mark[1])]
        bans.append(_Ban(item, mark, spans))
    return bans


def _without(spans: list[Span], taken: list[Span]) -> list[Span]:
    for low, high in taken:
        spans = [part for a, b in spans for part in ((a, min(b, low - 1)), (max(a, high + 1), b)) if part[0] <= part[1]]
    return spans


def _add_up_ignored(
    ordered: Sequence[Layer], top: Map, names: Mapping[tuple[str, Ref], Resolved], warnings: list[Problem]
) -> None:
    """File by file: first take out what ``ignore_remove`` names, then add ``ignore_list``."""
    bans: list[_Ban] = []
    for layer in ordered:
        added = _bans(layer, "ignore_list", names)
        for gone in _bans(layer, "ignore_remove", names):
            left = []
            for ban in bans:
                if ban.ident == gone.ident and not ban.cut:
                    continue
                spans = ban.spans
                if spans is not None and gone.spans is not None and (rest := _without(spans, gone.spans)) != spans:
                    if rest:
                        left.append(_Ban(ban.item, ban.ident, rest, cut=True))
                    continue
                left.append(ban)
            text = None
            if any(ban.ident == gone.ident for ban in added):
                text = f"「{gone.item.value}」在同一個檔案的 ignore_list 裡，仍然不打；要打就從那裡刪掉"
            elif left == bans and layer.rank != Rank.QUEST:
                text = f"「{gone.item.value}」不在前面檔案的禁打名單裡，沒有移除任何項目"
            if text:
                warnings.append(Problem(text, gone.item.at, "monsters.ignore_remove"))
            bans = left
        for ban in added:
            bans = [b for b in bans if not (b.cut and b.ident == ban.ident)]
            if all(b.ident != ban.ident for b in bans):
                bans.append(ban)
    if target := find(top, ["monsters", "ignore_list"]):
        target.value = Seq([node for ban in bans for node in ban.nodes()], target.value.at)


def _strictest(
    ordered: Sequence[Layer], top: Map, path: tuple[str, str], smallest: bool, warnings: list[Problem]
) -> None:
    set_by = [
        (layer.rank, entry)
        for layer in ordered
        if layer.section == "config" and (entry := find(layer.root, path)) and isinstance(entry.value, Scalar)
    ]
    players = [entry for rank, entry in set_by if rank >= Rank.PLAYER]
    if len(players) < 2:
        return

    def strictness(entry: Entry) -> float:
        value = plain(entry.value)
        number = value if isinstance(value, int) else 0
        return -(number or float("inf")) if smallest else number

    best = max(reversed(players), key=strictness)
    last = players[-1]
    if best.at.file == last.at.file or strictness(best) == strictness(last):
        return
    target = find(top, ("config", *path))
    assert target is not None and isinstance(best.value, Scalar) and isinstance(last.value, Scalar)
    target.at, target.value = best.at, best.value
    rule = "支出上限取最小的" if smallest else "保留金額取最大的"
    warnings.append(
        Problem(
            f"這裡寫的 {last.value.value} 沒有採用：{best.at.file} 第 {best.at.line} 行寫了 {best.value.value}，{rule}",
            last.at,
            ".".join(("config", *path)),
        )
    )
