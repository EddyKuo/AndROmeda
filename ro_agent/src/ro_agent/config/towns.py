"""The towns that come with the program: ``home: payon`` in the settings stands for all of its people (265 §3).

``presets/towns.json`` is made from what ro_server loads, by tools/datagen/build_agent_towns.py.
"""

from __future__ import annotations

import json
from collections.abc import Callable, Collection, Mapping
from dataclasses import dataclass
from functools import lru_cache
from pathlib import Path

from ro_agent.rules import map_names

FILE = "towns.json"
# What there is to wear in these shops; made by tools/datagen/build_agent_gear.py.
GEAR_FILE = "gear.json"


# Nobody has so much who has just lost the weapon.
DEAR = 100_000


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
        return map_names.told(self.map)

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
        """Town to its shops with the strongest weapon of some kind, as far as the shops of ``home`` have none like it,
        and one that whoever has lost theirs can pay. ``weapons``: item to its kind and power. Of towns that are alike
        the first."""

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
        chosen = [
            *home.shops.values(),
            *(self.known[name].shops[at] for name, places in found.items() for at in places),
        ]
        paid = {weapons[item][0] for sold in chosen for item in sold if item in weapons and sold[item] < DEAR}
        for town in self.known.values():
            for place, sold in town.shops.items():
                # Seen live: a gunslinger without a gun and 300,000 Zeny. The shop at home begins at 1,200,000.
                cheap = {weapons[item][0] for item in sold if item in weapons and sold[item] < DEAR} - paid
                if cheap:
                    found.setdefault(town.map, []).append(place)
                    paid |= cheap
        return found

    def sold_in(self, shops: Mapping[str, list[str]]) -> dict[str, dict[str, Mapping[int, int]]]:
        """The same with the goods of each shop."""
        return {town: {place: self.known[town].shops[place] for place in places} for town, places in shops.items()}

    @staticmethod
    def read(presets: Path) -> Towns:
        """Without the file no town is known."""
        path, gear = presets / FILE, presets / GEAR_FILE
        return _towns(path.read_bytes() if path.is_file() else b"", gear.read_bytes() if gear.is_file() else b"")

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


# By what the files hold, so that a change is seen. To check a plan with a route it is loaded some hundred times.
@lru_cache(maxsize=2)
def _towns(towns: bytes, gear: bytes) -> Towns:
    known = {}
    for name, row in (json.loads(towns) if towns else {}).items():
        shops = {place: {int(id_): price for id_, price in goods.items()} for place, goods in row["shops"].items()}
        known[name] = Town(name, row["name"], row["storage"], row["repair"], shops)
    return Towns(known, frozenset(map(int, json.loads(gear)["items"] if gear else ())))
