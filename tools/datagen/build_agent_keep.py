#!/usr/bin/env python3
"""Builds what ro-agent knows about storing and selling from ro_agent/loot/groups.yaml, which is written by hand:

  ro_agent/src/ro_agent/rules/keep_table.py   groups of items that a plan can name, such as "@精煉材料"
  ro_agent/presets/keep_list.txt              the same for players, becomes 範本/存賣清單.txt

  python tools/datagen/build_agent_keep.py --rathena upstream/rathena --tables dist/data/tables
  python tools/datagen/build_agent_keep.py --rathena upstream/rathena --tables dist/data/tables --check

Every name has to belong to its number, no card may be there, no item in two groups, and each has to drop from a monster
or be sold in a shop. Read at build time: item_db_*.yml, mob_db.yml and the shops of rAthena, item_db.yml of ro_server,
agent_catalog.tsv for the names. Only numbers and names are taken over.
"""

from __future__ import annotations

import argparse
import re
import sys
import textwrap
from collections.abc import Iterator, Mapping
from dataclasses import dataclass
from pathlib import Path
from typing import Any

import yaml
from build_agent_bows import ROOT
from build_agent_worth import IMPORT
from rank_hunting_spots import body

SOURCE = ROOT / "ro_agent" / "loot" / "groups.yaml"
TABLE = ROOT / "ro_agent" / "src" / "ro_agent" / "rules" / "keep_table.py"
LIST = ROOT / "ro_agent" / "presets" / "keep_list.txt"
NAME = re.compile(r"[\u4e00-\u9fff]{2,6}")
ITEM = re.compile(r"(.+) #(\d+)")
SHOP = re.compile(r"\t(?:shop|marketshop|itemshop|pointshop)\t[^\t]*\t(.*)")
HEAD = """存倉和賣掉的分組

這份清單只給你看，改了沒有作用。要改哪些東西存倉、哪些賣掉，在設定檔裡用「@組名」，例如 "@寶石"。
每一行是：物品　商店收購價　存倉時最多留幾個（沒寫就是全部都留）。
卡片不會賣，所以沒有列。沒有列到的雜物是 @others，沒有列到的裝備是 @equipment。
"""


@dataclass(frozen=True)
class Item:
    number: int
    name: str
    # 0: all of them.
    most: int


@dataclass(frozen=True)
class Group:
    name: str
    store: bool
    about: str
    parts: tuple[tuple[str, tuple[Item, ...]], ...]

    @property
    def items(self) -> list[Item]:
        return sorted((item for _, items in self.parts for item in items), key=lambda item: item.number)


class Known:
    """What the databases say of the items."""

    def __init__(self, rathena: Path, tables: Path) -> None:
        self.rathena = rathena
        self.names: dict[int, str] = {}
        for line in (tables / "agent_catalog.tsv").read_text(encoding="utf-8").splitlines():
            cells = line.split("\t")
            if cells[0] == "item":
                self.names[int(cells[1])] = cells[3].strip()
        self.pays: dict[int, int] = {}
        self.cards: set[int] = set()
        numbers: dict[str, int] = {}
        for file in [*(rathena / f"db/re/item_db_{kind}.yml" for kind in ("etc", "equip", "usable")), IMPORT]:
            for item in body(file) if file.is_file() else ():
                number = item["Id"]
                numbers[item["AegisName"]] = number
                if "Sell" in item or "Buy" in item or number not in self.pays:
                    self.pays[number] = item.get("Sell", item.get("Buy", 0) // 2)
                if (item.get("Trade") or {}).get("NoSell"):
                    self.pays[number] = 0
                if item.get("Type") == "Card":
                    self.cards.add(number)
        self.found = {
            numbers[drop["Item"]]
            for mob in body(rathena / "db/re/mob_db.yml")
            for kind in ("Drops", "MvpDrops")
            for drop in mob.get(kind) or ()
            if drop["Item"] in numbers
        }
        for script in (rathena / "npc").rglob("*.txt"):
            for goods in SHOP.findall(script.read_text(encoding="utf-8", errors="replace")):
                self.found |= {int(number) for number in re.findall(r"(\d+):-?\d+", goods)}

    def wrong(self, item: Item) -> Iterator[str]:
        if self.names.get(item.number) != item.name:
            yield f"{item.name} #{item.number}: the catalog has {self.names.get(item.number)}"
        if item.number in self.cards:
            yield f"{item.name} #{item.number}: cards are never sold and do not belong here"
        if item.number not in self.found:
            yield f"{item.name} #{item.number}: no monster drops it and no shop has it"
        if not 0 <= item.most <= 30000:
            yield f"{item.name} #{item.number}: {item.most} is no amount to keep"


def read(source: Path) -> list[Group]:
    data: Mapping[str, Any] = yaml.safe_load(source.read_text(encoding="utf-8"))
    return [
        Group(name, {"store": True, "sell": False}[row["do"]], row["about"], tuple(map(_part, row["parts"])))
        for name, row in data.items()
    ]


def _part(row: Mapping[str, Any]) -> tuple[str, tuple[Item, ...]]:
    items = []
    for entry in row["items"]:
        text, most = next(iter(entry.items())) if isinstance(entry, dict) else (entry, row["most"])
        if (match := ITEM.fullmatch(text)) is None:
            raise ValueError(f"not a name and a number: {text}")
        items.append(Item(int(match[2]), match[1], 0 if most == "all" else int(most)))
    return row["why"], tuple(items)


def check(groups: list[Group], known: Known) -> Iterator[str]:
    where: dict[int, str] = {}
    for group in groups:
        if not NAME.fullmatch(group.name):
            yield f"{group.name}: a group has a Chinese name of two to six characters"
        for item in group.items:
            yield from known.wrong(item)
            if (other := where.setdefault(item.number, group.name)) is not group.name:
                yield f"{item.name} #{item.number}: both in {other} and in {group.name}"
        if len({item.number for item in group.items}) < len(group.items):
            yield f"{group.name}: an item is there twice"


def sources(source: Path, rathena: Path) -> Iterator[str]:
    """The files that the reasons are taken from have to be there."""
    for name, group in yaml.safe_load(source.read_text(encoding="utf-8")).items():
        for part in group["parts"]:
            for text in part["source"]:
                if text.startswith("https://"):
                    continue
                path = rathena / text.removeprefix("rathena:") if text.startswith("rathena:") else ROOT / text
                if not path.exists():
                    yield f"{name}: there is no {text}"


def table(groups: list[Group]) -> str:
    rows = "\n".join(
        f"{group.name}\n" + _lines(" ".join(f"{item.number}:{item.most}" for item in group.items)) for group in groups
    )
    about = "\n".join(f'    "{group.name}": "{group.about}",' for group in groups)
    return f'''"""Made by tools/datagen/build_agent_keep.py from loot/groups.yaml. Not to be changed by hand."""

from __future__ import annotations

from collections.abc import Iterator, Mapping


def _groups(text: str) -> Iterator[tuple[str, dict[int, int]]]:
    """A line with the name, then lines of id:amount."""
    name, items = "", dict[int, int]()
    for word in text.split():
        number, colon, most = word.partition(":")
        if colon:
            items[int(number)] = int(most)
        else:
            if name:
                yield name, items
            name, items = word, {{}}
    yield name, items


# Group, as a plan names it with an @ before it, to item id to how many are worth keeping when it is stored (0: all).
# An item is in one group only. Cards are in none.
GROUPS: Mapping[str, Mapping[int, int]] = dict(
    _groups("""
{rows}
""")
)
# What it is, and why it is kept or sold.
ABOUT: Mapping[str, str] = {{
{about}
}}
# What becomes of them when the plan says nothing.
STORE: tuple[str, ...] = (
{_names(group for group in groups if group.store)}
)
SELL: tuple[str, ...] = (
{_names(group for group in groups if not group.store)}
)
'''


def _names(groups: Iterator[Group]) -> str:
    return "\n".join(f'    "{group.name}",' for group in groups)


def _lines(text: str) -> str:
    return textwrap.fill(text, 116, break_on_hyphens=False)


def listing(groups: list[Group], pays: Mapping[int, int]) -> str:
    rows = [HEAD]
    for title, store in (("預設存倉", True), ("預設賣掉", False)):
        rows.append(f"\n════ {title} ════")
        for group in (group for group in groups if group.store == store):
            rows += [f"\n【@{group.name}】　{len(group.items)} 種", f"  {group.about}"]
            for why, items in group.parts:
                rows.append(f"\n  {why}：")
                for item in items if store else sorted(items, key=lambda item: -pays[item.number]):
                    most = f"　最多留 {item.most}" if item.most else ""
                    rows.append(f"    {item.name}　{f'{pays[item.number]:,} z' if pays[item.number] else '不收'}{most}")
    return "\n".join(rows) + "\n"


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--tables", type=Path, required=True, help="the folder with agent_catalog.tsv")
    parser.add_argument("--check", action="store_true", help="only say whether the files are up to date")
    args = parser.parse_args()
    groups, known = read(SOURCE), Known(args.rathena, args.tables)
    if wrong := [*check(groups, known), *sources(SOURCE, args.rathena)]:
        print("\n".join(f"wrong: {line}" for line in wrong), file=sys.stderr)
        return 1
    files = {TABLE: table(groups), LIST: listing(groups, known.pays)}
    if args.check:
        stale = [path for path, text in files.items() if not path.is_file() or path.read_text(encoding="utf-8") != text]
        print("\n".join(f"{path} is not up to date" for path in stale) or "up to date")
        return 1 if stale else 0
    for path, text in files.items():
        path.write_text(text, encoding="utf-8", newline="\n")
    print("\n".join(f"{'store' if group.store else 'sell '} {group.name} {len(group.items)}" for group in groups))
    return 0


if __name__ == "__main__":
    sys.exit(main())
