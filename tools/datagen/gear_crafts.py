"""What somebody makes for a career: an NPC (ro_agent/gear_goals/crafts/*.yaml) or a smith himself (produce_db.txt); and
what somebody has for other things than Zeny (gear_goals/exchanges/*.yaml, the shops of npc/barters.yml).
For build_agent_gear_goals.py; the engine of the job quests does it, so a file is written as one of those.

A file has the talk with the NPC in its steps, and in the last step what to gather. For a material without ``from`` and
``shop`` the cheapest shop and the best places to hunt for it are found here. Checked besides what is checked of every
quest (build_agent_jobs.py): that the NPC gives the piece, and takes just what the first step has in the bag.
"""

from __future__ import annotations

import re
from collections.abc import Iterator
from functools import cached_property
from pathlib import Path
from typing import TYPE_CHECKING, Any

import yaml
from build_agent_jobs import MOST_PLACES, OPEN, Job
from quest_files import strange, with_job
from rank_hunting_spots import body, is_boss

if TYPE_CHECKING:
    from build_agent_gear_goals import Book

# The hammer for weapons of each level: what is used to forge (item_db_usable.yml, ``produce``), its price at the smithy
# of Geffen (npc/merchants/refine.txt), and the line of the menu there as the server and as the translated game say it.
HAMMERS = {
    1: (613, 1_000, "Iron Hammer - 1000 zeny", "鋼鐵錘子 - 1000 Zeny"),
    2: (614, 3_000, "Golden Hammer - 3000 zeny", "黃金錘子 - 3000 Zeny"),
    3: (615, 5_000, "Oridecon Hammer - 5000 zeny", "神之金屬錘子 - 5000 Zeny"),
}
SMITHY = {"map": "geffen_in", "x": 110, "y": 172}, "geffen", "npc/merchants/refine.txt"
# Lines of a script around the one that gives a piece where it takes something for it, at the most.
NEAR = 30
# Whoever comes for a material fights monsters up to so many levels above the one from which the piece is wanted.
ABOVE = 5
# A place has to have so many of the monsters, as in build_agent_jobs.py.
FEWEST = 10


class Craft(Job):
    """One file."""

    def __init__(self, book: Book, data: dict[str, Any]) -> None:
        super().__init__(book.src, data | {"quest_ids": []})
        self.book = book

    def made(self) -> dict[str, Any]:
        """The steps, and what is needed for them."""
        d = self.data
        hunts = {
            item["item"]: item.get("from") or self.places(item["item"]) if not _is_told(item) else None
            for step in d["steps"]
            for item in step.get("items", ())
        }
        steps = []
        for number, step in enumerate(d["steps"]):
            items = [self.found(item, hunts[item["item"]]) for item in step.get("items", ())]
            steps.append(self.step(number, step | ({"items": items, "zeny": self.fee} if items else {})))
        self.check()
        parts = [part for step in steps for part in map(self.book.part, step.get("items", ()))]
        ids = with_job(d["jobs"], []) if d.get("jobs") else []
        about = {"zeny": self.fee, "parts": parts} | ({"jobs": ids} if ids else {})
        return {"steps": steps, "needs": about, "level": d.get("base_level", 0)}

    @cached_property
    def fee(self) -> int:
        return int(self.data.get("zeny") or 0)

    def found(self, item: dict[str, Any], places: list[dict[str, Any]] | None) -> dict[str, Any]:
        if places is None:
            return item
        shops = [] if item["item"] in self.data.get("only_hunt", ()) else self.book.sellers(item["item"])
        shop = None
        if shops:
            at = shops[0]["at"]
            shop = {"map": at[0], "x": at[1], "y": at[2], "town": shops[0]["town"]}
            shop |= {"menu": shops[0]["menu"]} if "menu" in shops[0] else {}
        if not shop and not places:
            self.bad(f"{item['item']} {self.src.item(item['item'])}: {self.book.who_drops(item['item'])}")
        return item | {"from": places, "shop": shop}

    def places(self, item: int) -> list[dict[str, Any]]:
        return self.book.grounds(item, int(self.data.get("base_level", 0)) + ABOVE)

    def check(self) -> None:
        """What the NPC gives and takes. The answers lead there: that is for whoever writes the file to see to."""
        d, first = self.data, self.data["steps"][0]
        item, wanted = d["item"], {int(i): int(n) for i, n in (first["when"].get("has") or {}).items()}
        gathered = {row["item"]: row["count"] for step in d["steps"] for row in step.get("items", ())}
        if gathered != wanted:
            self.bad(f"the first step has {wanted}, and what is gathered is {gathered}")
        if name := first.get("barter"):
            taken = self.book.barters.get(name, {}).get(item)
            if taken != (wanted, self.fee):
                self.bad(f"the shop {name!r} takes {taken} for {item}")
            return
        npc = first["npc"]
        start = rf"(?m)^(?={npc['map']},{npc['x']},{npc['y']},)"
        part = re.split(r"(?m)^\}", [*re.split(start, self.script), ""][1])[0]
        if first.get("cost", 0) != self.fee:
            self.bad(f"the talk costs {first.get('cost', 0)}, and the file says {self.fee} Zeny")
        if not any(self._takes(lines) == (wanted, self.fee) for lines in _deals(part, item)):
            self.bad(f"nobody at {npc} gives {item} for {wanted} and {self.fee} Zeny")

    def _takes(self, lines: str) -> tuple[dict[int, int], int]:
        taken = {
            int(what) if what.isdigit() else self.src.item_ids.get(what.strip('"'), 0): int(count)
            for what, count in re.findall(r'delitem\s*\(?\s*("?\w+"?)\s*,\s*(\d+)', lines)
        }
        paid = re.search(r"Zeny\s*(?:-=|,\s*Zeny\s*-|=\s*Zeny\s*-)\s*(\d+)", lines)
        return taken, int(paid[1]) if paid else 0


class Exchange(Job):
    """One file: somebody with a shop for each job, where a piece is paid with what quests bring."""

    def __init__(self, book: Book, data: dict[str, Any]) -> None:
        super().__init__(book.src, data | {"quest_ids": []})
        self.book, self.shops = book, data["shops"]
        self.talk = {name: data[name] for name in ("npc", "nearest_town", "answers") if name in data}
        for job, name in self.shops.items():
            if name not in book.barters:
                self.bad(f"{job}: there is no shop {name}")
        self.step(0, {"when": {}, "do": "talk", **self.talk})

    def made(self, item: int, line: list[str]) -> dict[str, Any] | str:
        """As ``Craft.made``, or why nobody of this career gets it there."""
        name = next((shop for job, shop in self.shops.items() if job in line), "")
        if not name:
            return f"{self.data['name']}: nobody of {line} is served"
        found = self.book.barters[name].get(item)
        if found is None:
            return f"{name} does not have it; there are {sorted(self.book.barters[name])}"
        takes, zeny = found
        parts = []
        for number, count in takes.items():
            if not (quests := self.book.earned.get(number)):
                return f"{name} wants {count} {number} {self.src.item(number)}, and no quest brings any"
            parts.append({"item": number, "count": count, "hunts": [], "quests": quests})
        talk = {"when": {"has": takes}, "do": "talk", **self.talk} | ({"cost": zeny} if zeny else {})
        step = self.step(1, talk) | {"makes": item, "trades": sorted([*pair] for pair in takes.items())}
        served = with_job([job for job, shop in self.shops.items() if shop == name], [])
        needs = {"zeny": zeny, "parts": parts, "jobs": served}
        return {"steps": [step], "needs": needs, "level": self.data["base_level"]}


def _is_told(item: dict[str, Any]) -> bool:
    return "from" in item or "shop" in item or "by_hand" in item


def _deals(part: str, item: int) -> Iterator[str]:
    """The lines around each place that gives it: from the last end of a talk or the last gift to the next."""
    lines = [re.sub(r"//.*", "", line) for line in part.split("\n")]
    ends = re.compile(r"\b(getitem2?|close2?|end|case \d+|else)\b")
    for at, line in enumerate(lines):
        if not re.search(rf"getitem2?\s*\(?\s*{item}\s*,", line):
            continue
        first = next((n for n in range(at - 1, max(-1, at - NEAR), -1) if ends.search(lines[n])), at - 1)
        last = next((n for n in range(at + 1, min(len(lines), at + NEAR)) if ends.search(lines[n])), at + 1)
        yield "\n".join(lines[first + 1 : last])


def barters(rathena: Path) -> dict[str, dict[int, tuple[dict[int, int], int]]]:
    """Name of a barter shop to what it has: item to what it takes for one, and how many Zeny. What wants a refined
    piece is left out."""
    ids = {
        str(row["AegisName"]).casefold(): row["Id"]
        for file in ("equip", "etc", "usable")
        for row in body(rathena / f"db/re/item_db_{file}.yml")
    }
    found: dict[str, dict[int, tuple[dict[int, int], int]]] = {}
    todo = [rathena / "npc/barters.yml"]
    while todo:
        file = todo.pop()
        if not file.is_file():
            continue
        data = yaml.load(file.read_text(encoding="utf-8"), Loader=getattr(yaml, "CSafeLoader", yaml.SafeLoader)) or {}
        for row in (data.get("Footer") or {}).get("Imports") or ():
            if row.get("Mode", "Renewal") == "Renewal":
                todo.append(rathena / row["Path"])
        for shop in data.get("Body") or ():
            for sold in shop.get("Items") or ():
                asked = sold.get("RequiredItems") or ()
                if any(row.get("Refine") for row in asked):
                    continue
                takes = {ids.get(row["Item"].casefold(), 0): row.get("Amount", 1) for row in asked}
                wares = found.setdefault(shop["Name"], {})
                wares[ids.get(str(sold["Item"]).casefold(), 0)] = takes, sold.get("Zeny", 0)
    return found


def forged(book: Book, item: int) -> dict[str, Any] | str:
    """How a blacksmith makes it, or why nobody does. As ``Craft.made``, with the skill."""
    for line in (book.src.rathena / "db/re/produce_db.txt").read_text(encoding="utf-8").splitlines():
        row = [int(cell) for cell in line.split("//")[0].split(",") if cell.strip().isdigit()]
        if len(row) < 7 or row[1] != item or row[2] not in HAMMERS:
            continue
        (hammer, price, *_), skill, least, cells = HAMMERS[row[2]], row[3], row[4], row[5:]
        wanted = dict(zip(cells[::2], cells[1::2], strict=True))
        items, wrong = [], []
        for number, count in wanted.items():
            places = book.grounds(number, 100)
            shop = next(iter(book.sellers(number)), None)
            if not places and shop is None:
                wrong.append(f"{number} {book.src.item(number)}: {book.who_drops(number)}")
            rows = [book.ground(place["map"], place["monster"]) for place in places]
            one = {"item": number, "name": book.src.item(number), "count": count, "from": rows}
            items.append(one | ({"shop": shop} if shop else {}))
        if wrong:
            return "; ".join(wrong)
        has = {str(number): count for number, count in wanted.items()}
        make = {"when": {"has": has | {str(hammer): 1}}, "do": "make", "makes": item, "tool": hammer}
        gather = {"when": {}, "do": "gather", "key": "1", "items": items}
        parts = [*map(book.part, items), {"item": hammer, "count": 1, "price": price, "hunts": []}]
        needs = {"zeny": 0, "parts": parts, "skill": [skill, least]}
        return {"steps": [make, _buy_hammer(book, row[2], has), gather], "needs": needs, "level": 0}
    return "no smith can forge it (produce_db.txt)"


def _buy_hammer(book: Book, level: int, has: dict[str, int]) -> dict[str, Any]:
    """Last of all, with the materials in the bag: nobody drops one worth hunting for, and no shop has it."""
    item, price, english, chinese = HAMMERS[level]
    npc, town, script = SMITHY
    answers = [{"zh": "購買鍛造用品", "en": "Purchase Forging Item"}, {"zh": chinese, "en": english}]
    talk = {"when": {"has": has}, "do": "talk", "npc": npc, "nearest_town": town, "cost": price, "answers": answers}
    shop = Craft(book, {"name": f"hammer {item}", "item": item, "zeny": price, "script": script, "steps": [talk]})
    step = shop.step(1, talk)
    if shop.wrong or shop.left_out:
        book.wrong += [f"hammer {item}: {text}" for text in (*shop.wrong, *shop.left_out)]
    return step


def grounds(book: Book, item: int, level: int) -> Iterator[tuple[float, int, str]]:
    """How many fall in an hour, who has it and where, for whoever fights monsters up to that level."""
    world, ground = book.src.tables.world, book.src.tables.ground
    for mob, row in world.mobs.items():
        if row.get("Level", 1) > level or is_boss(row) or not (chance := book.chance(mob, item)):
            continue
        for place in book.homes(mob):
            number, share = world.spawns[place][mob][0], ground.part(place)[1]
            if number * share >= FEWEST * 100 and share >= OPEN // 2:
                yield chance / 10_000 * book.kills_an_hour(place, {mob}), mob, place


def files(folder: Path, kind: str = "craft") -> Iterator[tuple[Path, dict[str, Any], list[str]]]:
    """And what is written in them that nobody reads."""
    for file in sorted(folder.glob("*.yaml")):
        data = yaml.safe_load(file.read_text(encoding="utf-8"))
        yield file, data, strange(kind, data)


__all__ = ["MOST_PLACES", "Craft", "Exchange", "barters", "files", "forged", "grounds"]
