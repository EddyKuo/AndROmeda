"""One map to stay on, or some, lowest first: presets/maps.json, made by tools/datagen/build_agent_maps.py from
ro_agent/maps/maps.yaml and from what the server has.

``route: pay_fild02`` in the settings, or a list of maps, makes a training route (config.routes) of them for every job.
How to fight, and with which ammunition, comes from the job's own route: the step for 弓箭手 on that map is called
"弓箭單人練功＋pay_fild02", as the step of a boss is.
"""

from __future__ import annotations

import json
from collections.abc import Callable, Collection, Mapping, Sequence
from dataclasses import dataclass
from functools import lru_cache
from itertools import pairwise
from pathlib import Path
from typing import Any

from ro_agent.config.plan_name import WITH
from ro_agent.config.problem import Problem
from ro_agent.config.routes import Named, Route, Stage, Step, Training, ammo_at
from ro_agent.config.tree import Map, Node, Scalar, Seq, step, to_data
from ro_agent.engine.types import SourceRef
from ro_agent.rules import map_names, room_table

NAME = "maps.json"
LABEL = f"presets/{NAME}"
# No level is above it.
TOP = 276
# In percent of the map: with less in reach we say so.
LITTLE = 50
WHY_NOT = {
    "far": "免費傳送師不去那裡",
    "boss": "那裡只有王",
    "empty": "那裡沒有可以打的怪",
}


@dataclass(frozen=True, slots=True, kw_only=True)
class Ground:
    map: str
    name: str
    # Where it fits; only used to order several maps.
    low: int
    high: int
    home: str
    bosses: tuple[int, ...]
    # The best one first.
    arrows: tuple[int, ...]
    # To be stored, not sold.
    keep: Named
    # Plain things that drop there, for the shop.
    loot: tuple[int, ...]
    # How much of it can be walked to, in percent.
    share: int
    waypoints: tuple[tuple[int, int], ...]
    # From here on only what has been written by hand (ro_agent/maps/maps.yaml).
    title: str = ""
    purpose: str = ""
    who: tuple[str, ...] = ()
    element: str = ""
    hunt: Named = ()
    avoid: Named = ()
    sell: Named = ()
    note: str = ""

    @property
    def text(self) -> str:
        return map_names.told(self.map)


@dataclass(frozen=True, slots=True)
class Grounds:
    known: Mapping[str, Ground]
    # Of arrows: id to name and weight.
    arrows: Mapping[int, tuple[str, int]]
    # Maps that are known but cannot be had, and why (WHY_NOT).
    without: Mapping[str, str]

    @property
    def scripts(self) -> tuple[Ground, ...]:
        return tuple(ground for ground in self.known.values() if ground.title)

    def find(self, text: str) -> list[Ground]:
        """By the code of the map, by the title of its script or by the name of the map. Many maps share a name."""
        wanted = _bare(text)
        if (ground := self.known.get(wanted)) is not None:
            return [ground]
        return [g for g in self.known.values() if wanted == _bare(g.title)] or [
            g for g in self.known.values() if wanted == _bare(g.name)
        ]

    def is_map(self, text: str) -> bool:
        """Also one that cannot be had: then it is told why."""
        return bool(self.find(text)) or text.strip().casefold() in self.without


def _bare(text: str) -> str:
    return "".join(text.split()).casefold()


@lru_cache(maxsize=4)
def read(presets: Path) -> Grounds:
    file = presets / NAME
    if not file.is_file():
        return Grounds({}, {}, {})
    data = json.loads(file.read_text(encoding="utf-8"))
    arrows = {int(id_): (name, weight) for id_, (name, weight) in data["arrows"].items()}
    return Grounds({row["map"]: _ground(row) for row in data["maps"]}, arrows, data["without"])


def _ground(row: Mapping[str, Any]) -> Ground:
    def named(key: str) -> Named:
        return tuple((id_, name) for id_, name in row.get(key, ()))

    low, high = row["levels"]
    return Ground(
        map=row["map"],
        name=row["name"],
        low=low,
        high=high,
        home=row["home"],
        bosses=tuple(row["bosses"]),
        arrows=tuple(row["arrows"]),
        keep=named("keep"),
        loot=tuple(row["loot"]),
        share=row["ground"],
        waypoints=tuple((x, y) for x, y in row["waypoints"]),
        title=row.get("title", ""),
        purpose=row.get("purpose", ""),
        who=tuple(row.get("who", ())),
        element=row.get("element", ""),
        hunt=named("hunt"),
        avoid=named("avoid"),
        sell=named("sell"),
        note=row.get("note", ""),
    )


# --- what the player writes ----------------------------------------------------------------------


@dataclass(frozen=True, slots=True)
class Choice:
    """A map of the player's, from which level on."""

    ground: Ground
    low: int
    high: int
    at: SourceRef


def choose(grounds: Grounds, node: Node, problems: list[Problem]) -> tuple[Choice, ...]:
    """``route`` as one map or a list of them. What is wrong is told, and nothing is chosen then."""
    before = len(problems)
    rows = node.items if isinstance(node, Seq) else [node]
    if not rows:
        problems.append(Problem("route 的清單是空的，至少要寫一張地圖，例如 [pay_fild02]", node.at, "config.route"))
    found = [choice for row in rows if (choice := _choice(grounds, row, problems)) is not None]
    for one, other in pairwise(found):
        if one.ground is other.ground:
            problems.append(Problem(f"{other.ground.text}寫了兩次", other.at, "config.route"))
        elif other.low <= one.low:
            text = (
                f"route 的地圖要由低到高寫：{one.ground.text}從 {one.low} 級開始，"
                f"後面的{other.ground.text}從 {other.low} 級開始。"
                f"換一下順序，或自己寫等級，例如 {{ map: {other.ground.map}, levels: [{one.high}, {one.high + 15}] }}"
            )
            problems.append(Problem(text, other.at, "config.route"))
    return tuple(found) if len(problems) == before else ()


def _choice(grounds: Grounds, row: Node, problems: list[Problem]) -> Choice | None:
    # The shape has been checked (config.models).
    name = step(row, "map") if isinstance(row, Map) else (row, row.at)
    if name is None or not isinstance(name[0], Scalar):
        return None
    text, at = str(name[0].value or "").strip(), name[0].at
    some = grounds.find(text)
    if len(some) != 1:
        problems.append(Problem(not_one(grounds, text, some), at, "config.route"))
        return None
    ground = some[0]
    levels = to_data(found[0]) if isinstance(row, Map) and (found := step(row, "levels")) else None
    low, high = levels or (ground.low, ground.high)
    if low >= high:
        problems.append(Problem(f"levels 要寫 [從幾級, 到幾級]，{low} 沒有比 {high} 小", at, "config.route"))
        return None
    return Choice(ground, low, high, at)


def not_one(grounds: Grounds, text: str, some: Sequence[Ground]) -> str:
    if some:
        names = "、".join(f"{g.map}（{g.title or f'{g.low}–{g.high} 級'}）" for g in some[:8])
        return f"叫「{text}」的地圖有 {len(some)} 張，請寫代號：{names}"
    why = WHY_NOT.get(grounds.without.get(text.casefold(), ""), "沒有這張地圖的資料")
    return (
        f"「{text}」不能直接拿來練功：{why}。遊戲裡打 /where 可以看地圖代號；"
        f"真的要去，就拿掉 route，改寫 lock_map: {{ map: {text}, waypoints: [[X, Y], [X, Y]] }}、home: 補給的城，"
        "和 includes: [職業的打法檔]"
    )


def warnings(choices: Sequence[Choice]) -> list[Problem]:
    """From room to room it flies by itself (behavior.movement), so there is nothing to be told about those maps."""
    return [
        Problem(
            f"{choice.ground.text}被隔成好幾塊，免費傳送師放你下來的那一塊只占 {choice.ground.share}%，"
            "其他地方的怪要用瞬移找怪才打得到",
            choice.at,
            "config.route",
        )
        for choice in choices
        if choice.ground.share < LITTLE and choice.ground.map not in room_table.ROOMS
    ]


# --- as a route ----------------------------------------------------------------------------------


def training(
    plan: str,
    current: str | None,
    choices: Sequence[Choice],
    ways: Mapping[int, tuple[Route, ...]],
    asides: Callable[[Route], list[tuple[str, Step]]],
    *,
    leads: bool,
) -> Training:
    """The same maps for every job, each fought the way of the job's own route (``ways``)."""
    by_job = {job: chain[0] for job, chain in ways.items()}
    keys = {job: way.key for job, way in by_job.items()}
    # Most jobs share theirs with others.
    stages = {way.key: _stages(way, choices, asides(way)) for way in dict.fromkeys(by_job.values())}
    return Training(plan, current, keys, stages, keys if leads else {}, named=True)


def _stages(way: Route, choices: Sequence[Choice], asides: list[tuple[str, Step]]) -> tuple[Stage, ...]:
    """No level without a map: each one lasts until the next begins, the first has none below it and the last no end."""
    lows = [1, *(choice.low for choice in choices[1:]), TOP]
    found = [
        Stage(low, high, f"{way.name}{WITH}{choice.ground.map}", choice.ground.text, choice.ground.map)
        for choice, low, high in zip(choices, lows, lows[1:], strict=False)
    ]
    # For who can neither walk home nor pay for a wing, and who gets poorer on the maps above (behavior/routes).
    found += [Stage(0, 0, way.name + end, map_names.told(step.map), step.map) for end, step in asides]
    return tuple(found)


def step_of(
    grounds: Grounds, choices: Sequence[Choice], known: tuple[Route, ...], stage: str, sold: Collection[int] | None
) -> tuple[Route, Step] | None:
    """The settings' step of that name. ``sold``: what the town of the plan has, if the player chose one."""
    way_name, _, place = stage.partition(WITH)
    way = next((route for route in known if route.name == way_name), None)
    ground = next((choice.ground for choice in choices if choice.ground.map == place), None)
    return None if way is None or ground is None else (way, step_on(grounds, ground, way, sold))


def step_on(grounds: Grounds, ground: Ground, way: Route, sold: Collection[int] | None) -> Step:
    """That map as a step of the job's own route."""
    # By its last level: at its first one a route may still save its money and shoot plain arrows.
    ammo = ammo_at(way, ground.high)
    if any(item in grounds.arrows for item, _, _ in ammo):
        # The arrow that is best here, then the last one of the route: plain ones, for what the first does not hurt.
        best = next((item for item in ground.arrows if sold is None or item in sold), ground.arrows[0])
        ammo = tuple(dict.fromkeys([(best, *grounds.arrows[best]), ammo[-1]]))
    elif sold is not None:
        ammo = tuple(row for row in ammo if row[0] in sold) or ammo
    return Step(
        low=ground.low,
        high=ground.high,
        map=ground.map,
        map_name=ground.name,
        home=ground.home,
        hunt=ground.hunt,
        avoid=ground.avoid,
        bosses=ground.bosses,
        ammo=ammo,
        potions=(),
        waypoints=ground.waypoints,
        note=ground.note,
    )
