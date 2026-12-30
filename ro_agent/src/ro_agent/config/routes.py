"""Where a character trains at which level: presets/routes.json, made by tools/datagen/build_agent_routes.py from
ro_agent/routes/*.yaml. ``route`` in the settings turns it on.

A route has steps, each with a range of Base levels, a map, what to hunt there and what to carry. A plan with ``route``
is loaded once more for the step in use, under a name of its own: ``全自動＠弓箭單人練功3``. What the step says is a
layer below all that the player writes (route_layer). The planner sees the level and the job, and asks for the step
(behavior/routes).
"""

from __future__ import annotations

import json
from collections.abc import Callable, Mapping
from dataclasses import dataclass, field, replace
from functools import lru_cache
from pathlib import Path
from typing import Any

from ro_agent.config.builds import AUTO, Build
from ro_agent.config.plan_name import WITH, PlanName
from ro_agent.rules import map_names
from ro_agent.rules.needs_table import AMMO

NAME = "routes.json"
LABEL = f"presets/{NAME}"
PARTY = ("組隊", "party")
BOSS = "boss"
# "弓箭單人練功・新手區": the first step of the route, on the ground of the novices (the first step of that route).
EASY, NOVICE = "・新手區", "novice"
# "弓箭單人練功・賺旅費": the ground near Morocc, from where no way that is free leads home.
STRANDED, CASTAWAY = "・賺旅費", "castaway"
# "弓箭單人練功・存錢": where the most Zeny is earned, for who only lacks the money for the next job.
EARNING, EARNER = "・存錢", "earner"
# "弓箭單人練功・穩穩存錢": where what lives hits so softly that also who is badly geared earns, though less.
SAFE, SAVER = "・穩穩存錢", "saver"
MONEY = (EARNING, SAFE)
# "弓箭單人練功・pay_fild02・穩穩存錢": the others for money, routes with a key like "saver_pay_fild02". Which of all
# these is the best for the character as it is now, behavior/earning reckons.
DOT, OTHERS = "・", f"{SAVER}_"
# Whose own ground for money is this one has spells for the undead only, so the others are nothing for them.
FOR_THE_UNDEAD = f"{EARNER}_undead"
# What a single map is for (config.one_map), in the words of the settings.
FOR_EXP, FOR_MONEY = "練功", "打寶"
# None of them is a step for a level: behavior/routes goes there when it is needed.
APART = {STRANDED: CASTAWAY, EARNING: EARNER, SAFE: SAVER}
# As one fights at this level on the ground of the earner: what lives there is weak, so cheap arrows and potions do.
EARNER_LEVEL = 50
# One costs 30 Zeny, what falls from a zombie is worth 41. Seen live: two ninjas 99/70 who saved up for the next job
# threw kunai at zombies, and one of them had spent the last Zeny on 109 more. A shuriken for 2 to 12 Zeny kills them
# too.
DEAR = "Kunai"
# Behind the key of a route that only some of its jobs follow, for the player has changed it (config.own_styles).
OWN = "#"
# "隊長・組隊坦克帶路線2": before the step, the part of who trains with the party that the settings name (``party``).
LEAD, HEAL, FIGHT = "lead", "heal", "fight"
PARTS = {LEAD: "隊長・", HEAL: "補師・", FIGHT: "隊員・"}
# Numbers with their names, for the log and for people.
Named = tuple[tuple[int, str], ...]


@dataclass(frozen=True, slots=True, kw_only=True)
class Step:
    low: int
    high: int
    map: str
    map_name: str
    home: str
    # Empty: everything but the bosses.
    hunt: Named
    avoid: Named
    # Never to be met: MVPs and mini bosses that are not hunted.
    bosses: tuple[int, ...]
    ammo: tuple[tuple[int, str, int], ...]
    potions: tuple[tuple[int, str, int], ...]
    waypoints: tuple[tuple[int, int], ...]
    note: str
    # Path of an encounter file.
    encounter: str = ""
    party: tuple[str, ...] = ()
    # Monsters enough, and money is what we are here for: no fly wing goes on the search.
    on_foot: bool = False


# One is only the same as itself. They are read once, and so what is worked out from them can be kept.
@dataclass(frozen=True, slots=True, eq=False)
class Route:
    key: str
    name: str
    mode: str
    jobs: tuple[int, ...]
    # Names of builds; empty: every other one of these jobs.
    styles: tuple[str, ...]
    # Empty for a boss: fought the way the route before it does.
    script: str
    steps: tuple[Step, ...]

    def stage(self, at: int) -> str:
        return self.name if self.mode == BOSS and len(self.steps) == 1 else f"{self.name}{at + 1}"


@dataclass(frozen=True, slots=True)
class Stage:
    low: int
    high: int
    name: str
    # For people: the map and what to hunt.
    text: str
    map: str = ""


@dataclass(frozen=True, slots=True)
class Training:
    """The steps for every job, and the one these settings were loaded for."""

    # The plan as the player wrote it.
    plan: str
    current: str | None = None
    # Job id to the key of its route, and the steps of each route, lowest first.
    by_job: Mapping[int, str] = field(default_factory=dict)
    stages: Mapping[str, tuple[Stage, ...]] = field(default_factory=dict)
    # The same for who leads the party of the settings.
    leading: Mapping[int, str] = field(default_factory=dict)
    # The player has named the maps: they are left only when it does not work there.
    named: bool = False
    # One map, for experience or for money (config.one_map). Empty: neither, one map after the other as the route goes.
    aim: str = ""

    @property
    def stays(self) -> bool:
        """The player has said which map and what for: nothing leads away from it."""
        return self.named and bool(self.aim)

    @property
    def for_money(self) -> bool:
        """The step in use is there for the money alone: what gives experience elsewhere has to wait."""
        return self.aim == FOR_MONEY or (self.current or "").endswith(MONEY)

    def of_job(self, job_id: int, *, leads: bool = False) -> tuple[Stage, ...]:
        return self.stages.get((self.leading if leads else self.by_job).get(job_id, ""), ())

    def profile_of(self, stage: str) -> str:
        return str(PlanName(self.plan, stage))

    def to_data(self) -> dict[str, Any]:
        return {
            "plan": self.plan,
            "current": self.current,
            "jobs": {str(job): key for job, key in sorted(self.by_job.items())},
            **({"leading": {str(job): key for job, key in sorted(self.leading.items())}} if self.leading else {}),
            **({"named": True} if self.named else {}),
            **({"aim": self.aim} if self.aim else {}),
            "stages": {
                key: [[s.low, s.high, s.name, s.text, s.map] for s in rows] for key, rows in self.stages.items()
            },
        }

    @classmethod
    def from_data(cls, data: Mapping[str, Any]) -> Training:
        return cls(
            data["plan"],
            data["current"],
            {int(job): key for job, key in data["jobs"].items()},
            {key: tuple(Stage(*row) for row in rows) for key, rows in data["stages"].items()},
            {int(job): key for job, key in data.get("leading", {}).items()},
            bool(data.get("named")),
            data.get("aim", ""),
        )


@lru_cache(maxsize=4)
def read(presets: Path) -> tuple[Route, ...]:
    file = presets / NAME
    if not file.is_file():
        return ()
    return tuple(_route(row) for row in json.loads(file.read_text(encoding="utf-8"))["routes"])


def _route(row: Mapping[str, Any]) -> Route:
    steps = tuple(
        Step(
            low=s["levels"][0],
            high=s["levels"][1],
            map=s["map"],
            map_name=s["map_name"],
            home=s["home"],
            hunt=tuple((i, name) for i, name in s["hunt"]),
            avoid=tuple((i, name) for i, name in s["avoid"]),
            bosses=tuple(s["bosses"]),
            ammo=tuple((i, name, weight) for i, name, weight in s["ammo"]),
            potions=tuple((i, name, price) for i, name, price in s["potions"]),
            waypoints=tuple((x, y) for x, y in s["waypoints"]),
            note=s["note"],
            encounter=s.get("encounter", ""),
            party=tuple(s.get("party", ())),
        )
        for s in row["steps"]
    )
    return Route(row["key"], row["name"], row["mode"], tuple(row["jobs"]), tuple(row["styles"]), row["script"], steps)


def is_known(routes: tuple[Route, ...], wanted: str) -> bool:
    text = wanted.strip().casefold()
    return text in (*AUTO, *PARTY) or any(_is_called(route, text) for route in routes)


def _is_called(route: Route, text: str) -> bool:
    return text in (route.key.casefold(), route.name.casefold())


def pick(routes: tuple[Route, ...], wanted: str, builds: Mapping[int, Build]) -> Mapping[int, tuple[Route, ...]]:
    """Job id to the routes to follow one after the other, each from its first level on: alone, then with a party or to
    the boss. Of several the one asked for by name goes first, then the one for the job's style, then the one for all
    its styles."""
    styles = frozenset((job, build.style) for job, build in builds.items())
    return _pick(routes, wanted.strip().casefold(), styles)


# To check a plan each of its steps is loaded, up to some hundred, and what these give is the same for all of them.
@lru_cache(maxsize=16)
def _pick(routes: tuple[Route, ...], text: str, styles: frozenset[tuple[int, str]]) -> Mapping[int, tuple[Route, ...]]:
    found: dict[int, tuple[Route, ...]] = {}
    style_of = dict(styles)
    for job in {job for route in routes for job in route.jobs}:
        mine = [route for route in routes if job in route.jobs and not route.key.startswith(tuple(APART.values()))]
        style = style_of.get(job)

        def best(mode: str, mine: list[Route] = mine, style: str | None = style) -> Route | None:
            some = [route for route in mine if route.mode == mode]
            return next((r for fits in (_named, _open, _any) for r in some if fits(r, style)), None)

        alone = best("solo")
        then = next((route for route in mine if _is_called(route, text)), best("party") if text in PARTY else None)
        if then is None or then.mode == "solo":
            chain = [then or alone]
        else:
            chain = [alone, then]
        if known := tuple(route for route in chain if route is not None):
            found[job] = known
    return found


def _named(route: Route, style: str | None) -> bool:
    return style in route.styles


def _open(route: Route, _: str | None) -> bool:
    return not route.styles


def _any(_: Route, __: str | None) -> bool:
    return True


def part_of(stage: str) -> tuple[str | None, str]:
    """The part in the party, if the step has one before it, and the step."""
    return next(
        ((part, stage.removeprefix(mark)) for part, mark in PARTS.items() if stage.startswith(mark)), (None, stage)
    )


def training(
    plan: str,
    current: str | None,
    by_job: Mapping[int, tuple[Route, ...]],
    routes: tuple[Route, ...],
    leading: Mapping[int, tuple[Route, ...]] | None = None,
) -> Training:
    stages: dict[str, tuple[Stage, ...]] = {}

    def keys(chains: Mapping[int, tuple[Route, ...]]) -> dict[int, str]:
        found = {job: "+".join(route.key for route in chain) for job, chain in chains.items()}
        stages.update({found[job]: _stages(routes, chain) for job, chain in chains.items()})
        return found

    return Training(plan, current, keys(by_job), stages, keys(leading or {}))


# Of a step, by its name: is it too hard at this level?
TooHard = Callable[[str, int], bool]


def _never(step: str, level: int) -> bool:
    return False


def fitting(stages: tuple[Stage, ...], level: int, too_hard: TooHard = _never, mark: str = "") -> Stage | None:
    """The step for that level, or one before it as long as that has proved too hard."""
    fits = [at for at, stage in enumerate(stages) if stage.low <= level < stage.high]
    if not fits:
        return None
    at = fits[0]
    while at > 0 and too_hard(mark + stages[at].name, level):
        at -= 1
    return stages[at]


@lru_cache(maxsize=512)
def _stages(routes: tuple[Route, ...], chain: tuple[Route, ...]) -> tuple[Stage, ...]:
    easy, stages = _first_of(routes, NOVICE), []
    for at, route in enumerate(chain):
        end = chain[at + 1].steps[0].low if at + 1 < len(chain) else None
        for number, step in enumerate(route.steps):
            if end is not None and step.low >= end:
                break
            # A boss is fought the way the route before it does.
            name = (
                f"{chain[at - 1].name}{WITH}{route.stage(number)}" if route.mode == BOSS and at else route.stage(number)
            )
            stages.append(
                Stage(step.low, step.high if end is None else min(step.high, end), name, _text(step), step.map)
            )
    if not stages:
        return ()
    # Who is weaker than the first step was made for stays on the ground of the novices up to its level. A route that
    # begins at level 1 has it below that, at no level: for who dies even there.
    if easy is None or chain[0].steps[0].map == easy.map:
        below, first = [], replace(stages[0], low=1)
    else:
        first = stages[0]
        young = (1, first.low) if first.low > 1 else (0, 0)
        below = [Stage(*young, chain[0].name + EASY, _text(easy), easy.map)]
    # At no level either, and behind the last: no step leads there, only behavior/routes when it is needed.
    beyond = [Stage(0, 0, chain[0].name + end, _text(step), step.map) for end, step in _apart(routes, chain[0])]
    return (*below, first, *stages[1:], *beyond)


def ammo_at(route: Route, level: int) -> tuple[tuple[int, str, int], ...]:
    """What this way of fighting shoots with at that level."""
    fits = [step for step in route.steps if step.low <= level < step.high] or route.steps[-1:]
    return fits[0].ammo


def castaway(routes: tuple[Route, ...], way: Route) -> Step | None:
    """Where the money for the way home is earned: for some jobs in a place of their own."""
    own = (r.steps[0] for r in routes if r.key.startswith(CASTAWAY) and set(r.jobs) & set(way.jobs))
    return next(own, None) or _first_of(routes, CASTAWAY)


@lru_cache(maxsize=512)
def _apart(routes: tuple[Route, ...], way: Route) -> tuple[tuple[str, Step], ...]:
    first = earner(routes, way)
    found = [(STRANDED, castaway(routes, way)), (EARNING, first)]
    if (safe := _first_of(routes, SAVER)) is not None and (first is None or safe.map != first.map):
        found.append((SAFE, safe))
    own = _own_earner(routes, way)
    if own is None or own.key != FOR_THE_UNDEAD:
        found += [(f"{DOT}{step.map}{SAFE}", step) for step in _others(routes).values()]
    return tuple((end, step) for end, step in found if step is not None)


def _others(routes: tuple[Route, ...]) -> dict[str, Step]:
    """By their maps."""
    return {route.steps[0].map: route.steps[0] for route in routes if route.key.startswith(OTHERS)}


def asides(routes: tuple[Route, ...], way: Route) -> list[tuple[str, Step]]:
    """Where to go for a while from maps that the player has named: with nothing left, or when they do not pay."""
    easy = _first_of(routes, NOVICE)
    return [*_apart(routes, way), *([(EASY, easy)] if easy is not None else [])]


def earner(routes: tuple[Route, ...], way: Route) -> Step | None:
    """The one for our own job and way to fight, else the one for all."""
    own = _own_earner(routes, way)
    return own.steps[0] if own is not None else _first_of(routes, EARNER)


def _own_earner(routes: tuple[Route, ...], way: Route) -> Route | None:
    """Two jobs may call their ways the same."""
    found = (route for route in routes if route.key.startswith(f"{EARNER}_"))
    return next((r for r in found if set(r.styles) & set(way.styles) and set(r.jobs) & set(way.jobs)), None)


def _first_of(routes: tuple[Route, ...], key: str) -> Step | None:
    return next((route.steps[0] for route in routes if route.key == key), None)


def _text(step: Step) -> str:
    return map_names.told(step.map)


def told_stage(training: Training | None, name: str) -> str:
    """For people: 「隊長，斐揚洞穴 1樓（pay_dun00）」 for "隊長・組隊坦克帶路線2"."""
    part = next((word for word in PARTS.values() if name.startswith(word)), "")
    stages = () if training is None else [stage for rows in training.stages.values() for stage in rows]
    bare = name.removeprefix(part)
    # Without its number, which says nothing to a player, and with the name of a map beside its code.
    said = named if (named := map_names.spoken(bare)) != bare else bare.rstrip("0123456789")
    text = next((stage.text for stage in stages if stage.name in (name, bare)), said)
    return "，".join(word for word in (part.rstrip("・"), text) if word)


def step_of(routes: tuple[Route, ...], stage: str) -> tuple[Route, Step] | None:
    """How to fight comes from the route, also where the step is one of a boss."""
    end = next((e for e in APART if stage.endswith(e)), EASY)
    if stage.endswith(end):
        name, _, place = stage.removesuffix(end).partition(DOT)
        mine = next((r for r in routes if r.name == name), None)
        if mine is None:
            return None
        if place:
            easy = _others(routes).get(place)
        elif end == STRANDED:
            easy = castaway(routes, mine)
        else:
            easy = earner(routes, mine) if end == EARNING else _first_of(routes, SAVER if end == SAFE else NOVICE)
        if easy is None:
            return None
        own = next((s for s in mine.steps if end in MONEY and s.low <= EARNER_LEVEL < s.high), mine.steps[0])
        cheap = tuple(kind for kind in own.ammo if AMMO.get(kind[0]) != DEAR) if end in MONEY else own.ammo
        return mine, replace(
            own,
            ammo=cheap or own.ammo,
            map=easy.map,
            map_name=easy.map_name,
            home=easy.home,
            hunt=easy.hunt,
            avoid=easy.avoid,
            bosses=easy.bosses,
            waypoints=easy.waypoints,
            note=easy.note,
            encounter="",
            on_foot=end in MONEY,
        )
    way, _, boss = stage.partition(WITH)
    for route in routes:
        for at, step in enumerate(route.steps):
            if boss and route.mode == BOSS and route.stage(at) == boss:
                if (mine := next((r for r in routes if r.name == way), None)) is not None:
                    # A boss is the same for every job, so its step names no ammunition.
                    return mine, replace(step, ammo=step.ammo or ammo_at(mine, step.low))
            elif not boss and route.stage(at) == stage:
                return route, step
    return None
