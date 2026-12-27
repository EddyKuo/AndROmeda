"""The towns that come with the program: ``home: payon`` in the settings stands for all of its people (265 §3).

``presets/towns.json`` is made from what ro_server loads, by tools/datagen/build_agent_towns.py.
"""

from __future__ import annotations

import json
from collections.abc import Callable, Collection, Mapping
from dataclasses import dataclass
from pathlib import Path
from typing import Self

FILE = "towns.json"
# What there is to wear in these shops; made by tools/datagen/build_agent_gear.py.
GEAR_FILE = "gear.json"


@dataclass(frozen=True, slots=True)
class Town:
    map: str
    name: str
    # Places as the settings write them, "payon 181 104". Empty: there is nobody.
    storage: str
    repair: str
    # Place of a shop to its goods: item id to price. The ones that are easy to reach first. A place with a fourth part
    # has a menu before the shop, which only sells.
    shops: Mapping[str, Mapping[int, int]]

    @property
    def label(self) -> str:
        return f"{self.map}（{self.name}）"

    def shops_for(self, wanted: Collection[int]) -> list[str]:
        """The one that sells most of it, then those for what is still missing. At least one, to sell to."""
        left, found = set(wanted), list[str]()
        while self.shops and (left or not found):
            # The first one must also buy what we have. max takes the first of those that are alike.
            some = [place for place in self.shops if found or len(place.split()) == 3] or list(self.shops)
            best = max(some, key=lambda place: len(self.shops[place].keys() & left))
            if found and not self.shops[best].keys() & left:
                break
            found.append(best)
            left -= self.shops[best].keys()
        return found

    def goods(self, place: str) -> Mapping[int, int] | None:
        """None: not a shop that is known here."""
        return self.shops.get(" ".join(place.split()))


@dataclass(frozen=True, slots=True)
class Towns:
    known: Mapping[str, Town]
    # Weapons and armour that some shop sells.
    gear: frozenset[int] = frozenset()

    def armouries_but(self, home: Town, weapons: Mapping[int, tuple[str, int]]) -> dict[str, list[str]]:
        """Town to its shops with the strongest weapon of some kind, as far as the shops of ``home`` have none like it.
        ``weapons``: item to its kind and power. Of towns that are alike the first."""

        def strongest(town: Town) -> dict[str, tuple[int, str]]:
            found: dict[str, tuple[int, str]] = {}
            for place, sold in town.shops.items():
                for kind, power in (weapons[item] for item in sold if item in weapons):
                    if power > found.get(kind, (0, ""))[0]:
                        found[kind] = (power, place)
            return found

        ours, best = strongest(home), dict[str, tuple[int, str, str]]()
        for town in self.known.values():
            for kind, (power, place) in strongest(town).items():
                if power > max(ours.get(kind, (0, ""))[0], best.get(kind, (0, "", ""))[0]):
                    best[kind] = (power, town.map, place)
        found: dict[str, list[str]] = {}
        for _, name, place in best.values():
            if place not in found.setdefault(name, []):
                found[name].append(place)
        return found

    def sold_in(self, shops: Mapping[str, list[str]]) -> dict[str, dict[str, Mapping[int, int]]]:
        """The same with the goods of each shop."""
        return {town: {place: self.known[town].shops[place] for place in places} for town, places in shops.items()}

    @classmethod
    def read(cls, presets: Path) -> Self:
        """Without the file no town is known."""
        path, gear = presets / FILE, presets / GEAR_FILE
        data = json.loads(path.read_text(encoding="utf-8")) if path.is_file() else {}
        worn = json.loads(gear.read_text(encoding="utf-8"))["items"] if gear.is_file() else {}
        known = {}
        for name, row in data.items():
            shops = {place: {int(id_): price for id_, price in goods.items()} for place, goods in row["shops"].items()}
            known[name] = Town(name, row["name"], row["storage"], row["repair"], shops)
        return cls(known, frozenset(map(int, worn)))

    def find(self, text: str) -> Town | None:
        """By the code of the map or by the name; a part of the name will do if only one town has it."""
        wanted = "".join(text.split()).casefold()
        if (town := self.known.get(wanted)) is not None:
            return town
        ways: tuple[Callable[[list[str]], bool], ...] = (
            lambda parts: "".join(parts) == wanted,
            lambda parts: bool(parts) and parts[-1] == wanted,
            lambda parts: wanted in "".join(parts),
        )
        for fits in ways:
            found = [town for town in self.known.values() if fits(town.name.casefold().split())]
            if len(found) == 1:
                return found[0]
        return None

    @property
    def labels(self) -> str:
        return "、".join(town.label for town in self.known.values())
