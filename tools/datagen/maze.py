"""The way through a private map that is cut into many small floors, joined by doors that lead one way (Mistwood Maze:
78 floors, 105 doors, 13 of them shut by a tree until its gardener has fallen).

The file of the quest says only what is to be done there, in which order. Which doors lead from one of these acts to the
next is read out of the script of the instance and written down as acts of their own, so the game sees an ordinary
``tour``. With them goes the floor each act is on, and the cells of the floors: whoever wakes up on another one goes on
with the first act of that floor (behavior/job_quest/tour.py).

In the script:

* a door: ``1@mist,113,40,0  warp  a2_a7  1,1,1@mist,90,81``, or named in ``links`` when a script of its own does it.
  ``warp2(DISABLED)`` is one that the script opens when the floor before it is empty: until then stepping on it does
  nothing, and the tour goes back to the first act of that floor;
* a shut one: its name in ``disablenpc instance_npcname("...")``, and at the same cell a tree (any NPC) whose block calls
  out the keepers: ``monster instance_mapname("1@mist"),249,120,"Tom",2136,1``.
"""

from __future__ import annotations

import re
from collections import deque
from collections.abc import Callable, Iterable
from dataclasses import dataclass
from typing import Any

Cell = tuple[int, int]
Floor = frozenset[Cell]
# Points of a round are so far apart at most; what is nearer than 14 cells is seen from there (tour.SEEN_CELLS).
SPACING = 12
# A door takes whoever is within one cell of it, and one more to be sure.
CLEAR = 3
# So near to where a door leads one has come through it.
ARRIVED = 4


@dataclass(frozen=True)
class Door:
    cell: Cell
    to: Cell
    name: str = ""
    # Who has to fall before it can be opened: where each is called out, and which monster.
    keepers: tuple[tuple[Cell, int], ...] = ()


def doors_of(script: str, place: str, links: Iterable[Iterable[int]] = ()) -> list[Door]:
    where = re.escape(place)
    shut = set(re.findall(r'disablenpc instance_npcname\("([^"]+)"\)', script))
    found = [Door((x, y), (a, b)) for x, y, a, b in links]
    for x, y, name, a, b in re.findall(
        rf"(?m)^{where},(\d+),(\d+),\d+\twarp2?(?:\(DISABLED\))?\t(\S+)\t\d+,\d+,{where},(\d+),(\d+)", script
    ):
        keepers: list[tuple[Cell, int]] = []
        if name in shut:
            block = re.search(rf"(?ms)^{where},{x},{y},\d+\tscript\t.*?^\}}", script)
            called = r'monster [^,]+?,(\d+),(\d+),"[^"]*",(\d+),1,'
            keepers = [((int(k), int(m)), int(mob)) for k, m, mob in re.findall(called, block[0] if block else "")]
        found.append(Door((int(x), int(y)), (int(a), int(b)), name, tuple(keepers)))
    return found


class Maze:
    def __init__(self, doors: list[Door], room_around: Callable[[Cell], Iterable[Cell]]) -> None:
        self.room_around, self.floors, self.known = room_around, list[Floor](), dict[Cell, int]()
        self.doors = [(self.at(door.cell), door, self.at(door.to)) for door in doors]

    def at(self, cell: Cell) -> int:
        """The floor that ``cell`` is on, or is nearest to. -1: none."""
        if cell in self.known:
            return self.known[cell]
        room = frozenset(self.room_around(cell))
        if not room:
            return -1
        number = next((n for n, floor in enumerate(self.floors) if floor == room), len(self.floors))
        if number == len(self.floors):
            self.floors.append(room)
        self.known[cell] = number
        return number

    def way(self, start: int, goal: int, seen: frozenset[int], opened: frozenset[Door]) -> list[Door] | None:
        """Doors from floor to floor, the fewest. A shut one only after its keepers' floors have been seen."""
        begin = start, seen | {start}, opened
        todo = deque([(begin, ())])
        been = {begin}
        while todo:
            (here, been_on, open_), way = todo.popleft()
            if here == goal:
                return list(way)
            for floor, door, to in self.doors:
                if floor != here or to < 0:
                    continue
                now_open = open_
                if door.keepers and door not in open_:
                    if not {self.at(cell) for cell, _ in door.keepers} <= been_on:
                        continue
                    now_open = open_ | {door}
                state = to, been_on | {to}, now_open
                if state not in been:
                    been.add(state)
                    todo.append((state, (*way, door)))
        return None

    def round(self, floor: int, first: Cell) -> list[list[int]]:
        """Points from which all of the floor is seen."""
        left, points, here = set(self.floors[floor]), list[Cell](), first
        while left:
            here = min(left, key=lambda c: (max(abs(c[0] - here[0]), abs(c[1] - here[1])), c))
            points.append(here)
            left = {c for c in left if max(abs(c[0] - here[0]), abs(c[1] - here[1])) > SPACING}
        return [[x, y] for x, y in points]

    def beside(self, floor: int, cell: Cell) -> Cell:
        """The cell itself, or the nearest one that can be stood on."""
        return min(self.floors[floor], key=lambda c: (max(abs(c[0] - cell[0]), abs(c[1] - cell[1])), c))

    def aside(self, floor: int, cell: Cell) -> Cell:
        """Where to stand to cut the tree on ``cell``: its door opens at once, and must not take us along while the tree
        is still speaking. Seen live: the server waited for our last word, and we could neither fight nor walk."""
        doors = [door.cell for _, door, _ in self.doors]
        free = [c for c in self.floors[floor] if all(max(abs(c[0] - x), abs(c[1] - y)) >= CLEAR for x, y in doors)]
        return min(free, key=lambda c: (max(abs(c[0] - cell[0]), abs(c[1] - cell[1])), c), default=self.beside(floor, cell))

    def rows(self, floor: int) -> list[list[int]]:
        """Row, first and last cell of every stretch of it."""
        found: list[list[int]] = []
        for y, x in sorted((y, x) for x, y in self.floors[floor]):
            if found and found[-1][0] == y and found[-1][2] == x - 1:
                found[-1][2] = x
            else:
                found.append([y, x, x])
        return found

    def all_rows(self) -> list[list[list[int]]]:
        return [self.rows(floor) for floor in range(len(self.floors))]

    def acts(self, d: dict[str, Any]) -> tuple[list[dict[str, Any]], list[str]]:
        """What the file asks for, with the doors between, and what cannot be done."""
        acts, wrong, at = list[dict[str, Any]](), list[str](), (d["start"][0], d["start"][1])
        here = self.at(at)
        seen, opened = frozenset({here}), frozenset[Door]()
        for wanted in d["acts"]:
            act = dict(wanted)
            to = act.pop("cell", None) or act.get("treads") or (act.get("speaks") or act["round"])[0]
            way = self.way(here, self.at((to[0], to[1])), seen, opened)
            if way is None:
                wrong.append(f"no way to {to[0]} {to[1]}")
                continue
            for door in way:
                if door.keepers and door not in opened:
                    opened |= {door}
                    self._fells(acts, d["text"], door)
                    tree = {"text": f"{d['text']}：砍樹", "speaks": [[*door.cell]], "answers": d["opens"], "on": here}
                    acts.append(tree | {"back": [*self.aside(here, door.cell)]})
                acts.append(self._through(d["text"], here, door))
                here, at = self.at(door.to), door.to
                seen |= {here}
            if act.get("round") == "all":
                act["round"] = self.round(here, at)
            acts.append(act | {"on": here})
        return acts + self._asides(d["text"], {act["on"] for act in acts}, opened), wrong

    def _through(self, text: str, here: int, door: Door) -> dict[str, Any]:
        cell = [*self.beside(here, door.cell)]
        return {"text": text, "treads": cell, "until": {"at": [*door.to, ARRIVED]}, "carries": [*door.to], "on": here}

    def _fells(self, acts: list[dict[str, Any]], text: str, door: Door) -> None:
        """Whoever keeps this door falls when we first come through his floor. That may be the one we are on."""
        for cell, mob in door.keepers:
            floor = self.at(cell)
            first = next((n for n, act in enumerate(acts) if act["on"] == floor), len(acts))
            if any(act.get("kills") == [mob] and act["on"] == floor for act in acts):
                continue
            acts.insert(first, {"text": f"{text}：打倒園丁", "round": self.round(floor, cell), "kills": [mob], "on": floor})

    def _asides(self, text: str, known: set[int], opened: frozenset[Door]) -> list[dict[str, Any]]:
        """From every other floor the door that leads back to one of ours, for whoever has been pushed there."""
        found = list[dict[str, Any]]()
        while True:
            back = next(
                (
                    (floor, door)
                    for floor, door, to in self.doors
                    if floor >= 0 and floor not in known and to in known and (not door.keepers or door in opened)
                ),
                None,
            )
            if back is None:
                return found
            known = known | {back[0]}
            found.append(self._through(text, *back))
