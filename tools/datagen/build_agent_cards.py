#!/usr/bin/env python3
"""Builds what ro-agent knows of cards from ro_agent/loot/cards.yaml, which is written by hand: those that it puts into
its own gear when it has them (items.cards, docs/2-dev/26-agent/265 §5.29).

  ro_agent/src/ro_agent/rules/card_table.py   for the program, and where every card there is can go
  ro_agent/presets/card_list.txt              for players, becomes 範本/卡片清單.txt

  python tools/datagen/build_agent_cards.py --rathena upstream/rathena --tables dist/data/tables
  python tools/datagen/build_agent_cards.py --rathena upstream/rathena --tables dist/data/tables --check

Every name has to belong to its number, each has to be a card that goes where it is listed, and an ordinary monster has
to drop it: what only a boss has is not put anywhere without the player's word. Read at build time: item_db_*.yml and
mob_db.yml of rAthena, agent_catalog.tsv for the names. Only numbers and names are taken over.
"""

from __future__ import annotations

import argparse
import re
import sys
import textwrap
from collections.abc import Iterable, Iterator, Mapping
from functools import reduce
from operator import or_
from pathlib import Path
from typing import Any, NamedTuple

import yaml
from agent_items import items, numbers
from agent_stamps import finish, watch
from build_agent_bows import ROOT
from build_agent_gear import BITS
from rank_hunting_spots import body

SOURCE = ROOT / "ro_agent" / "loot" / "cards.yaml"
OUT = ROOT / "ro_agent" / "src" / "ro_agent" / "rules" / "card_table.py"
LIST = ROOT / "ro_agent" / "presets" / "card_list.txt"
HEAD = """自動插的卡片

這份清單只給你看，改了沒有作用。items.cards.enabled 是 true 時，背包和倉庫裡有這些卡片，回城就會插進身上裝備的空洞。
同一個部位寫在前面的先插。想多插別的寫在 prefer，不想插的寫在 never：

  items:
    cards: { enabled: true, prefer: [海葵卡片], never: [白蟻卡片] }

插上去就拿不下來。王的卡片和只對某種怪有用的卡片都不在這裡，不會自己插。
"""
SHOWN = {
    "right_hand": "武器",
    "armor": "鎧甲",
    "left_hand": "盾牌",
    "garment": "披肩",
    "shoes": "鞋子",
    "head": "頭飾",
    "accessory": "飾品",
}
WHO = {"melee": "近戰", "shoot": "弓和槍", "magic": "法術"}
ITEM = re.compile(r"(.+) #(\d+)")
WAYS = ("melee", "shoot", "magic")
# As the places are called in the file and in rAthena.
PLACES: Mapping[str, tuple[str, ...]] = {
    "right_hand": ("Right_Hand",),
    "armor": ("Armor",),
    "left_hand": ("Left_Hand",),
    "garment": ("Garment",),
    "shoes": ("Shoes",),
    "head": ("Head_Low", "Head_Mid", "Head_Top"),
    "accessory": ("Both_Accessory",),
}

# EQP_ACC_R and EQP_ACC_L of rAthena.
SIDES = {"Right_Accessory": 8, "Left_Accessory": 128, "Both_Accessory": 8 | 128}


class Card(NamedTuple):
    number: int
    name: str
    place: str
    ways: tuple[str, ...]
    hp: int
    why: str


def read(source: Path) -> list[Card]:
    found = []
    for place, rows in yaml.safe_load(source.read_text(encoding="utf-8")).items():
        for row in rows:
            if (match := ITEM.fullmatch(row["card"])) is None:
                raise ValueError(f"not a name and a number: {row['card']}")
            ways = tuple(row.get("for", WAYS))
            found.append(Card(int(match[2]), match[1], place, ways, row.get("hp", 0), row["why"]))
    return found


def names_in(tables: Path) -> dict[int, str]:
    lines = (tables / "agent_catalog.tsv").read_text(encoding="utf-8").splitlines()
    cells = (line.split("\t") for line in lines)
    return {int(row[1]): row[3].strip() for row in cells if row[0] == "item"}


def check(cards: list[Card], rows: Mapping[int, Any], names: Mapping[int, str], dropped: set[int]) -> Iterator[str]:
    seen: set[tuple[int, str]] = set()
    for card in cards:
        what, row = f"{card.name} #{card.number}", rows.get(card.number, {})
        if names.get(card.number) != card.name:
            yield f"{what}: the catalog has {names.get(card.number)}"
        if card.place not in PLACES or not set(card.ways) <= set(WAYS):
            yield f"{what}: no such place or way of fighting: {card.place}, {card.ways}"
            continue
        goes = {name for name, on in (row.get("Locations") or {}).items() if on}
        if row.get("Type") != "Card" or not goes & set(PLACES[card.place]):
            yield f"{what}: it is no card for {card.place}, but {row.get('Type')} for {sorted(goes)}"
        if card.number not in dropped:
            yield f"{what}: no ordinary monster drops it"
        for way in card.ways:
            if (card.number, way) in seen:
                yield f"{what}: it is there twice for {way}"
            seen.add((card.number, way))


def drops(rathena: Path, ids: Mapping[str, int]) -> set[int]:
    return {
        ids[drop["Item"]]
        for mob in body(rathena / "db/re/mob_db.yml")
        if mob.get("Class") != "Boss" and "MvpExp" not in mob
        for drop in mob.get("Drops") or ()
        if drop["Item"] in ids
    }


def bits(places: Iterable[str]) -> int:
    return reduce(or_, (SIDES.get(name, 0) or BITS[name] for name in places), 0)


def fits(rows: Mapping[int, Any]) -> dict[int, list[int]]:
    """Bits of the places, and all the cards that go there. Enchantments are cards for the databases as well."""
    found: dict[int, list[int]] = {}
    for number, row in rows.items():
        places = [name for name, on in (row.get("Locations") or {}).items() if on]
        if row.get("Type") == "Card" and row.get("SubType") != "Enchant" and places:
            found.setdefault(bits(places), []).append(number)
    return found


def table(cards: list[Card], places: Mapping[int, list[int]]) -> str:
    lines = [
        '"""Made by tools/datagen/build_agent_cards.py from ro_agent/loot/cards.yaml. Not to be changed by hand."""',
        "",
        "# fmt: off",
        "from __future__ import annotations",
        "",
        "from typing import NamedTuple",
        "",
        "",
        "class Card(NamedTuple):",
        "    item_id: int",
        "    name: str",
        "    # Bits of the places where it can go.",
        "    slots: int",
        "    # Of use to who fights like this.",
        "    ways: frozenset[str]",
        "    # From so much max HP on.",
        "    hp: int",
        "    why: str",
        "",
        "",
        "ANY = frozenset({" + ", ".join(f'"{way}"' for way in WAYS) + "})",
        "# Those of one place together, the best first.",
        "CARDS: tuple[Card, ...] = (",
    ]
    for card in cards:
        ways = "frozenset({" + ", ".join(f'"{way}"' for way in sorted(card.ways)) + "})"
        ways = "ANY" if set(card.ways) == set(WAYS) else ways
        slots = bits(PLACES[card.place])
        lines.append(f'    Card({card.number}, "{card.name}", {slots}, {ways}, {card.hp}, "{card.why}"),')
    lines += [")", "", "# Bits of the places, and every card that goes there.", "FITS: dict[int, tuple[int, ...]] = {"]
    for slots, numbers_ in sorted(places.items()):
        lines.append(f"    {slots}: (")
        text = ", ".join(map(str, sorted(numbers_))) + ","
        lines += textwrap.wrap(text, 112, initial_indent=" " * 8, subsequent_indent=" " * 8)
        lines.append("    ),")
    lines += ["}", "PLACES: dict[int, int] = {card: slots for slots, cards in FITS.items() for card in cards}", ""]
    return "\n".join(lines)


def for_players(cards: list[Card]) -> str:
    lines, place = [HEAD], ""
    for card in cards:
        if card.place != place:
            place = card.place
            lines.append(f"\n【{SHOWN[place]}】")
        ways = "" if set(card.ways) == set(WAYS) else f"（{'、'.join(WHO[way] for way in WAYS if way in card.ways)}）"
        lines.append(f"  {card.name}{ways}：{card.why}")
    return "\n".join([*lines, ""])


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--tables", type=Path, required=True)
    parser.add_argument("--check", action="store_true", help="only tell whether the file is up to date")
    args = parser.parse_args()
    watch()
    cards, rows = read(SOURCE), items(args.rathena)
    problems = list(check(cards, rows, names_in(args.tables), drops(args.rathena, numbers(rows))))
    if problems:
        print("\n".join(problems), file=sys.stderr)
        return 1
    made = {OUT: table(cards, fits(rows)), LIST: for_players(cards)}
    return finish(made, args.rathena, args.check, f"{OUT.name}: {len(cards)} rows")


if __name__ == "__main__":
    sys.exit(main())
