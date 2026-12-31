"""What is written short in the settings, written out in the merged tree before it is checked (265 §3).

* ``home: payon`` stands for the people of that town. It is a layer of its own, below all that the player writes.
* ``items.each`` has one row for each thing. A row becomes a supply, a word in ``sell_whitelist`` or in
  ``pickup.skip_items``; ``"@others"`` is all that is not named, ``"@equipment"`` the gear that is not
  worn. A row goes before those lists, whoever wrote them.
* ``kill_steal: true`` is ``lock_map: {respect_other_parties: false}``.
* ``off: true`` takes a rule out of its list.

Everything made here keeps the place of the line it comes from, so that a mistake is told there.
"""

from __future__ import annotations

from collections.abc import Collection, Container, Hashable, Mapping, Sequence
from dataclasses import dataclass, field
from types import MappingProxyType

from ro_agent.config.merge import Layer, Rank
from ro_agent.config.models import ItemsFile
from ro_agent.config.profile import Problem, Resolved
from ro_agent.config.resolver import GEAR, OTHERS, ident
from ro_agent.config.towns import Town
from ro_agent.config.tree import Entry, Map, Node, Scalar, Seq, chapter, items_of, plain, step, without
from ro_agent.config.values import Ref
from ro_agent.engine.types import SourceRef
from ro_agent.rules import needs
from ro_agent.rules.boost_table import SPEED, SYRUP
from ro_agent.rules.keep_table import GROUPS
from ro_agent.rules.pharmacist import FLASK
from ro_agent.rules.potions import FOUND, KINDS

Names = Mapping[tuple[str, Ref], Resolved]
# The scripts that come with the program for one map (config.maps, config.routes).
_SCRIPTS = ("presets/maps.json", "presets/routes.json")
# 放大鏡, for items.identify.
GLASS = 611
_NUMBERS = ("min", "keep", "buy_to", "max_price")


def own_potions_first(merged: Map, names: Names) -> Map:
    """HP potions that the player has written amounts for are bought as written: no choosing then. Those of the
    presets are left out, so that there is something to choose; what the player says of the others stays."""
    items = chapter(merged, "items")
    if not _chooses_potions(items):
        return merged
    supplies = chapter(items, "supplies")
    # Not what is only found: such a row says how many herbs a job quest asks for.
    ours = {key: entry for key, entry in supplies.entries.items() if _id(key, names) in KINDS.keys() - FOUND}
    if any(not e.at.file.startswith("presets/") and _number(e.value, "buy_to") for e in ours.values()):
        off = {"enabled": Entry(items.at, Scalar(False, items.at), "enabled")}
        name, value = "potions", Map(chapter(items, "potions").entries | off, items.at)
    else:
        name = "supplies"
        value = without(supplies, *(key for key, entry in ours.items() if _is_ours(entry.at)))
    entries = (
        items.entries | {name: Entry(items.entries[name].at, value, name)} if name in items.entries else items.entries
    )
    return Map(merged.entries | {"items": Entry(items.at, Map(entries, items.at), "items")}, merged.at)


def _chooses_potions(items: Map) -> bool:
    return _is_on(items, "potions")


def _is_on(items: Map, part: str) -> bool:
    on = step(chapter(items, part), "enabled")
    return on is not None and isinstance(on[0], Scalar) and on[0].value is True


def without_off(node: Node) -> Node:
    """Only rules have the word, and each file has been checked already."""
    if isinstance(node, Map):
        return Map({key: Entry(e.at, without_off(e.value), e.ident) for key, e in node.entries.items()}, node.at)
    if isinstance(node, Seq):
        return Seq([without_off(item) for item in node.items if not _is_off(item)], node.at)
    return node


def _is_off(node: Node) -> bool:
    found = step(node, "off") if isinstance(node, Map) else None
    return found is not None and isinstance(found[0], Scalar) and found[0].value is True


def write_out_switch(config: Map) -> None:
    """``exp_quests: true`` as ``exp_quests: {enabled: true}``, so that the numbers of the file below stay.
    Any other word too: then the player is told that it has to be true or false."""
    for name in ("exp_quests", "eden_quests", "story_quests"):
        entry = config.entries.get(name)
        if entry is not None and isinstance(entry.value, Scalar):
            at = entry.value.at
            entry.value = Map({"enabled": Entry(at, entry.value, "enabled")}, at)
    stories = chapter(config, "story_quests")
    if (named := stories.entries.get("chapters")) is not None and "enabled" not in stories.entries:
        # Whoever says which ones wants them done.
        stories.entries["enabled"] = Entry(named.at, Scalar(True, named.at), "enabled")


def write_out_kill_steal(config: Map) -> None:
    """Into the ``lock_map`` of the same file, so that among several files the last one counts, whichever of the two it
    has. For a file that has been checked."""
    entry = config.entries.get("kill_steal")
    if entry is None or not isinstance(entry.value, Scalar) or not isinstance(entry.value.value, bool):
        return
    del config.entries["kill_steal"]
    name, area = "respect_other_parties", chapter(config, "lock_map")
    rows = area.entries | {name: Entry(entry.at, Scalar(not entry.value.value, entry.value.at), name)}
    old = config.entries.get("lock_map")
    at = entry.at if old is None else old.at
    config.entries["lock_map"] = Entry(at, Map(rows, at if old is None else area.at), "lock_map")


def write_out_words(items: Map) -> None:
    """``熊掌: sell`` as ``熊掌: {do: sell}``, so that a later file can change one part of a row."""
    each = items.entries.get("each")
    for entry in each.value.entries.values() if each and isinstance(each.value, Map) else ():
        if isinstance(entry.value, Scalar) and isinstance(entry.value.value, str):
            at = entry.value.at
            entry.value = Map({"do": Entry(at, entry.value, "do")}, at)


# --- home ----------------------------------------------------------------------------------------


def home_layer(
    town: Town,
    wanted: Sequence[int],
    at: SourceRef,
    besides: Sequence[int] = (),
    *,
    gear: Collection[int] = (),
    afar: Mapping[str, Mapping[str, Mapping[int, int]]] = MappingProxyType({}),
) -> Layer:
    """``gear``: what there is to wear in the shops, when it is to be bought. It chooses no shop for the supplies.
    ``afar``: by town the shops with better weapons, and their goods."""
    shop, *more = town.shops_for(wanted) or [""]
    for item_id in besides:
        # These choose no shop: another one is only added when those we go to have none.
        if item_id not in wanted and not any(item_id in town.shops.get(place, {}) for place in (shop, *more)):
            more += [place for place, sold in town.shops.items() if item_id in sold][:1]
    wanted = [*wanted, *besides]
    values: dict[str, str | bool] = {
        "enabled": True,
        "save_map": town.map,
        "storage_npc": town.storage,
        "shop_npc": shop,
        "repair_npc": town.repair,
        "auto_storage": True,
        "auto_sell_whitelist": True,
    }
    rows: dict[str | int, Entry] = {name: Entry(at, Scalar(value, at), name) for name, value in values.items()}
    rows["more_shops"] = Entry(at, Seq([Scalar(place, at) for place in more], at), "more_shops")
    armouries = [place for place, sold in town.shops.items() if sold.keys() & set(gear)]
    rows["gear_shops"] = Entry(at, Seq([Scalar(place, at) for place in armouries], at), "gear_shops")
    # Only what matters: whether to go to that shop, and which potion is worth its price.
    dealers, matters = {shop, *more}, {*wanted, *gear}
    places = [place for place in dict.fromkeys((shop, *more, *armouries)) if place]
    # A shop that we only visit for gear tells nothing about the price of the supplies.
    known = {
        place: {i: p for i, p in town.shops[place].items() if i in (matters if place in dealers else gear)}
        for place in places
    }
    for shops in afar.values():
        known |= {place: {i: p for i, p in sold.items() if i in gear} for place, sold in shops.items()}
    armouries_afar = {name: Seq([Scalar(place, at) for place in shops], at) for name, shops in afar.items()}
    rows["far_armouries"] = Entry(
        at, Map({name: Entry(at, places, name) for name, places in armouries_afar.items()}, at), "far_armouries"
    )
    rows["goods"] = Entry(at, _table(known, at), "goods")
    service = Map(rows, at)
    return Layer(Rank.HOME, "config", Map({"town_service": Entry(at, service, "town_service")}, at))


def _table(data: Mapping[str, Mapping[int, int]], at: SourceRef) -> Map:
    rows = {
        place: Map({id_: Entry(at, Scalar(price, at), str(id_)) for id_, price in goods.items()}, at)
        for place, goods in data.items()
    }
    return Map({place: Entry(at, goods, place) for place, goods in rows.items()}, at)


def bought(merged: Map, names: Names) -> list[int]:
    """The things to be bought, as far as it is known what they are. ``merged`` has no ``each`` any more."""
    supplies = chapter(chapter(merged, "items"), "supplies")
    items = chapter(merged, "items")
    found = _drunk(merged, names) if _chooses_potions(items) else []
    for key, entry in supplies.entries.items():
        id_ = _id(key, names)
        if id_ is not None and _number(entry.value, "buy_to"):
            found.append(id_)
    return found


def _drunk(merged: Map, names: Names) -> list[int]:
    """The potions to choose from: none that no rule of ``recovery_items`` would ever drink. What has no price here is
    not bought."""
    rules = items_of(chapter(merged, "config"), "recovery_items")
    refs = [_text(found) for rule in rules if (found := step(rule, "item")) is not None]
    drunk = {_id(ref, names) for ref in refs}
    return [id_ for id_ in KINDS if id_ in drunk]


def bought_besides(merged: Map, names: Names) -> list[int]:
    """Only good to have: magnifiers, potions for the fight, what skills use up and the bottles for the old pharmacist
    (``items.identify``, ``boosts``, ``skill_items``, ``craft``)."""
    items = chapter(merged, "items")
    glasses, boosts = _is_on(items, "identify"), _is_on(items, "boosts")
    used = _used_by_skills(merged, names) if _is_on(items, "skill_items") else []
    # On unless it is switched off (config.models.Craft).
    asked = step(chapter(items, "craft"), "old_pharmacist")
    bottles = asked is None or not isinstance(asked[0], Scalar) or asked[0].value is not False
    return [*([GLASS] if glasses else []), *([*SPEED, SYRUP] if boosts else []), *used, *([FLASK] if bottles else [])]


def _used_by_skills(merged: Map, names: Names) -> list[int]:
    config, found = chapter(merged, "config"), set[int]()
    for key in ("attack_skills", "combo_skills", "buffs", "party_skills", "status_cure_skills"):
        for rule in items_of(config, key):
            skill_id = ident("skill", _text(step(rule, "skill")), names)[1]
            found |= needs.used_by(skill_id) if isinstance(skill_id, int) else set()
    return sorted(found)


def buys_gear(merged: Map) -> bool:
    row = chapter(chapter(merged, "items"), "gear")
    on = step(row, "enabled")
    share = step(row, "zeny_pct")
    none = share is not None and isinstance(share[0], Scalar) and share[0].value == 0
    return on is not None and isinstance(on[0], Scalar) and on[0].value is True and not none


def not_sold_there(merged: Map, names: Names, town: Town) -> list[Problem]:
    """Buying it comes to nothing. The presets' own supplies are not the player's mistake."""
    places = shops_of(merged)
    known = [goods for place in places if (goods := town.goods(place)) is not None]
    warnings: list[Problem] = []
    if len(known) < len(places) or not known:
        return warnings
    for key, entry in chapter(chapter(merged, "items"), "supplies").entries.items():
        id_ = _id(key, names)
        sold = any(id_ in goods for goods in known)
        if entry.at.file.startswith("presets/") or id_ is None or sold or not _number(entry.value, "buy_to"):
            continue
        others = [other for other, goods in town.shops.items() if id_ in goods]
        more = f"，城裡賣這個的在 {'、'.join(others[:3])}" if others else "，城裡沒有人賣，要自己先放進倉庫"
        text = f"{town.name}的商店（{'、'.join(places)}）沒有賣「{key}」，買不到{more}"
        warnings.append(Problem(text, entry.at, f"items.supplies.{key}"))
    return warnings


def shops_of(merged: Map) -> list[str]:
    service = chapter(chapter(merged, "config"), "town_service")
    more = [str(node.value) for node in items_of(service, "more_shops") if isinstance(node, Scalar)]
    return [place for place in (_text(step(service, "shop_npc")), *more) if place]


# --- items.each ----------------------------------------------------------------------------------


@dataclass(slots=True)
class _Table:
    names: Names
    prices: Mapping[int, int]
    supplies: dict[str | int, Entry]
    sell: list[Node]
    skip: list[Node]
    first: list[Node]
    # What prices may rise to when the player names none: in percent of the one in the table.
    price_pct: int
    problems: list[Problem] = field(default_factory=list)

    def row(self, key: str | int, entry: Entry) -> None:
        row, at = entry.value, entry.at
        assert isinstance(row, Map)
        mark = ident("item", key, self.names)
        do = _text(step(row, "do"))
        numbers = {name: found[0] for name in _NUMBERS if (found := step(row, name)) is not None}
        if do in ("sell", "skip") and not _is_ours(row.entries["do"].at):
            # The player wants none of it: how many the step of a route carries counts no more.
            numbers = {name: node for name, node in numbers.items() if not _is_ours(node.at)}
        if not do and not numbers:
            return
        if do == "skip" and numbers:
            text = f"「{key}」寫了 skip（不撿），就不能再寫 {'、'.join(numbers)}"
            self.problems.append(Problem(text, at, f"items.each.{key}"))
            return
        self.sell = self._without(self.sell, mark) + ([Scalar(key, at)] if do == "sell" else [])
        self.skip = self._without(self.skip, mark) + ([Scalar(key, at)] if do == "skip" else [])
        if do == "skip":
            self.first = self._without(self.first, mark)
        old = next((k for k, e in self.supplies.items() if ident("item", k, self.names) == mark), None)
        if not numbers and do in ("sell", "skip"):
            # All of it is to go: what was to be carried of it before counts no more.
            if old is not None:
                del self.supplies[old]
            return
        # Under the key it had, and in its place in the list, as when files are merged.
        self.supplies[key if old is None else old] = Entry(at, self._supply(key, numbers, do, at), mark)

    def _supply(self, key: str | int, numbers: dict[str, Node], do: str, at: SourceRef) -> Map:
        given = {name: node.value for name, node in numbers.items() if isinstance(node, Scalar)}
        least, buy_to = _whole(given.get("min")), _whole(given.get("buy_to"))
        price = 0
        if buy_to and (id_ := _id(key, self.names)) is not None:
            price = -(-self.prices.get(id_, 0) * self.price_pct // 100)
        usual = {"min": 0, "keep": max(least, buy_to), "buy_to": 0, "max_price": price}
        values: dict[str, Node] = {name: numbers.get(name) or Scalar(usual[name], at) for name in _NUMBERS}
        values["excess"] = Scalar("keep" if do == "keep" else "store", at)
        return Map({name: Entry(node.at, node, name) for name, node in values.items()}, at)

    def _without(self, nodes: list[Node], mark: Hashable) -> list[Node]:
        return [node for node in nodes if self._mark(node) != mark]

    def _mark(self, node: Node) -> Hashable:
        value = plain(node)
        return ident("item", value, self.names) if isinstance(value, int | str) else None


def _is_ours(at: SourceRef) -> bool:
    return at.file.startswith("presets/")


def within_reach(merged: Map) -> Map:
    """One ``preferred_distance`` of the player for all jobs: with a sword it is as far as the sword reaches. So it is
    with the distance to step back at, which our files have for another one."""
    combat = chapter(chapter(merged, "config"), "combat")
    for name, limit in (("preferred_distance", "max_distance"), ("kite_when_closer_than", "preferred_distance")):
        far, most = combat.entries.get(name), combat.entries.get(limit)
        if far is None or most is None or _is_ours(far.at) == _is_ours(most.at):
            continue
        if (_whole(plain(far.value)) or 0) > (reach := _whole(plain(most.value)) or 0) > 0:
            combat.entries[name] = Entry(far.at, Scalar(reach, far.at), name)
    return merged


def write_out_items(merged: Map, names: Names, prices: Mapping[int, int], problems: list[Problem]) -> Map:
    """``merged`` with the rows of ``items.each`` put into the lists that the program goes by."""
    items = chapter(merged, "items")
    each = chapter(items, "each")
    if not each.entries:
        return merged
    pickup = chapter(items, "pickup")
    table = _Table(
        names,
        prices,
        dict(chapter(items, "supplies").entries),
        items_of(items, "sell_whitelist"),
        items_of(pickup, "skip_items"),
        items_of(pickup, "priority_items"),
        _number(items, "max_price_pct") or ItemsFile().max_price_pct,
    )
    entries = {key: entry for key, entry in items.entries.items() if key != "each"}

    def put(where: dict[str | int, Entry], name: str, node: Node, at: SourceRef) -> None:
        old = where.get(name)
        where[name] = Entry(at if old is None else old.at, node, name)

    groups = dict(chapter(items, "groups").entries)
    named = {
        str(key): entry for key, entry in each.entries.items() if str(key).startswith("@") and str(key)[1:] in GROUPS
    }
    for key, entry in named.items():
        do = _text(step(entry.value, "do"))
        if do and len(chapter(each, key).entries) == 1:
            groups[key[1:]] = Entry(entry.at, Scalar(do, entry.at), key[1:])
            continue
        text = f'"{key}" 是一整類，只能寫 sell、store、keep 或 skip，不能寫數量'
        problems.append(Problem(text, entry.at, f"items.each.{key}"))
    # What the script of a map sells of such a group is kept: that list was made by the prices alone.
    kept = {id_ for name, e in groups.items() if _text((e.value, e.at)) != "sell" for id_ in GROUPS[str(name)]}
    keeps_all = OTHERS in each.entries and _text(step(each.entries[OTHERS].value, "do")) == "keep"
    # Nor does our own list go before what the player says of the group, or of everything.
    ours = [node for node in table.sell if _is_ours(node.at) and (keeps_all or _names_one_of(node, kept, names))]
    table.sell = [node for node in table.sell if node not in ours]
    for item, entry in each.entries.items():
        if item in named:
            continue
        if entry.at.file in _SCRIPTS and _text(step(entry.value, "do")) == "sell" and _id(item, names) in kept:
            continue
        if item in (OTHERS, GEAR):
            do = _text(step(entry.value, "do"))
            if do not in ("sell", "store", "keep") or len(chapter(each, item).entries) > 1:
                text = f'"{item}" 只能寫 sell、store 或 keep，不能寫數量'
                problems.append(Problem(text, entry.at, f"items.each.{item}"))
                continue
            if item == GEAR:
                entries["equipment"] = Entry(entry.at, Scalar(do, entry.at), "equipment")
                continue
            entries["sell_others"] = Entry(entry.at, Scalar(do == "sell", entry.at), "sell_others")
            excess = Scalar("keep" if do == "keep" else "store", entry.at)
            entries["default_excess"] = Entry(entry.at, excess, "default_excess")
        else:
            table.row(item, entry)
    problems += table.problems
    put(entries, "groups", Map(groups, each.at), each.at)
    put(entries, "supplies", Map(table.supplies, each.at), each.at)
    put(entries, "sell_whitelist", Seq(table.sell, each.at), each.at)
    picks = dict(pickup.entries)
    put(picks, "skip_items", Seq(table.skip, each.at), each.at)
    put(picks, "priority_items", Seq(table.first, each.at), each.at)
    put(entries, "pickup", Map(picks, pickup.at), each.at)
    top = dict(merged.entries)
    put(top, "items", Map(entries, items.at), items.at)
    return Map(top, merged.at)


def _names_one_of(node: Node, ids: Container[int], names: Names) -> bool:
    ref = plain(node)
    return isinstance(ref, int | str) and _id(ref, names) in ids


def written_twice(layers: Sequence[Layer], names: Names) -> list[Problem]:
    """Lines of the player's own lists that a row of ``each`` makes void."""
    own = [layer.root for layer in layers if layer.section == "items" and layer.rank >= Rank.PLAYER]
    rows = {ident("item", key, names): e.at for root in own for key, e in chapter(root, "each").entries.items()}
    warnings = []
    for root in own:
        lines: list[tuple[object, SourceRef, str]] = [
            (key, entry.at, "supplies") for key, entry in chapter(root, "supplies").entries.items()
        ]
        for where, name in ((root, "sell_whitelist"), (chapter(root, "pickup"), "skip_items")):
            lines += [(node.value, node.at, name) for node in items_of(where, name) if isinstance(node, Scalar)]
        for ref, at, name in lines:
            row = rows.get(ident("item", ref, names)) if isinstance(ref, int | str) else None
            if row is not None:
                text = f"這裡寫的「{ref}」沒有採用，以第 {row.line} 行 each 裡的為準"
                warnings.append(Problem(text, at, f"items.{name}"))
    return warnings


# --- the tree --------------------------------------------------------------------------------------


def _text(found: tuple[Node, SourceRef] | None) -> str:
    return str(plain(found[0]) or "") if found is not None else ""


def _whole(value: object) -> int:
    return value if isinstance(value, int) and not isinstance(value, bool) else 0


def _number(node: Node, name: str) -> int:
    found = step(node, name)
    return _whole(plain(found[0])) if found is not None else 0


def _id(ref: Ref, names: Names) -> int | None:
    id_ = ident("item", ref, names)[1]
    return id_ if isinstance(id_, int) else None
