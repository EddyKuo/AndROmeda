"""The way to fight as the player has written it: ``styles`` of a plan, over the tables of the program (265 §5.36).

    build: 弓箭
    styles:
      弓箭:
        maps: { 弓箭手、獵人: [{ levels: [40, 61], map: pay_dun00 }] }
        points: { 獵人: { stats: [{ dex: 90 }] } }
        gear: [{ level: 60, slot: 武器, item: 獵弓 }]

The scripts of the careers (presets/careers) have all of this as the program would choose it. So everything is compared
with the tables here, and what says the same is no word of the player's: a script that nobody has changed plays exactly
as one without these chapters. The chapter that ``build`` names is the only one that is looked at.
"""

from __future__ import annotations

from collections.abc import Collection, Iterable, Iterator, Mapping, Sequence
from dataclasses import dataclass, field, replace
from functools import lru_cache
from itertools import pairwise
from pathlib import Path
from typing import Any

from ro_agent.config import builds, gear_goals, maps, one_map, routes
from ro_agent.config.ladder import Ladders, Rung, ladder
from ro_agent.config.maps import Grounds
from ro_agent.config.models import GearRow, OwnStyle, StyleMap
from ro_agent.config.profile import NameTable, Problem
from ro_agent.config.routes import Named, Route, Step
from ro_agent.config.style_words import AND, SLOTS, in_full
from ro_agent.config.towns import Towns
from ro_agent.config.tree import Entry, Map, Node, Scalar, Seq, plain, step, to_data
from ro_agent.config.values import Ref
from ro_agent.engine.types import SourceRef
from ro_agent.rules import grounds as reckoned
from ro_agent.rules import job_tree, map_names
from ro_agent.rules.gear_table import GEAR, LINE_OF, LINES

KEY = "styles"
Shot = tuple[tuple[int, str, int], ...]
# What a row may change of a step.
Change = Mapping[str, Any]


@dataclass(slots=True)
class Written:
    """Every chapter of a plan by its name, as far as the files have been read; the last word on a name counts."""

    chapters: dict[str, tuple[Entry, Path, str]] = field(default_factory=dict)

    def take(self, tree: Map, path: Path, label: str) -> None:
        entry = tree.entries.get(KEY)
        if entry is not None and isinstance(entry.value, Map):
            self.chapters |= {str(name): (one, path, label) for name, one in entry.value.entries.items()}


def last_word(roots: Iterable[Map], name: str) -> Node | None:
    found = [entry.value for root in roots if (entry := root.entries.get(name)) is not None]
    return found[-1] if found else None


def last_job(node: Node | None) -> str:
    """The end of ``job_change``, short or as a list."""
    if isinstance(node, Seq):
        row = node.items[-1] if node.items else None
        to = step(row, "to") if isinstance(row, Map) else None
        node = to[0] if to is not None else row
    return str(plain(node) or "") if isinstance(node, Scalar) else ""


def choose(written: Written, build: str, last: Collection[int], known: tuple[builds.Job, ...]) -> str | None:
    """The chapter that ``build`` means. ``自動`` is the first style of the last job; without a last job the only
    chapter there is."""
    wanted = build.strip().casefold()
    if not wanted or builds.is_auto(build):
        styles = next((job.styles for job in known if not set(last).isdisjoint(job.ids)), ())
        names = {styles[0].name.casefold(), styles[0].key.casefold()} if styles else set()
        if not styles and len(written.chapters) == 1:
            return next(iter(written.chapters))
    else:
        names = {wanted}
        names |= {s.name.casefold() for job in known for s in job.styles if wanted == s.key.casefold()}
    return next((name for name in written.chapters if name.strip().casefold() in names), None)


class OwnWay:
    """One chapter, with the tables of the program to compare it with. ``at``: where it is written."""

    def __init__(
        self,
        name: str,
        at: Map,
        names: NameTable,
        presets: Path,
        last: Collection[int],
        problems: list[Problem],
        warnings: list[Problem],
        *,
        has_build: bool,
    ) -> None:
        self.name, self.at, self.names, self.presets = name, at, names, presets
        # False: ``build`` is empty, and the points are for the player to spend.
        self.has_build = has_build
        self.chapter = OwnStyle.model_validate(to_data(at))
        self.last = frozenset(last)
        self.problems, self.warnings = problems, warnings
        # What the rows change of the steps on a single map, by the key of the route and the map.
        self.changes: dict[tuple[str, str], Change] = {}
        # For people: what goes otherwise than by itself.
        self.told: list[str] = []

    @property
    def build(self) -> str:
        """The word for config.builds.pick."""
        return self.chapter.like.strip() or self.name

    def where(self, *path: str | int) -> SourceRef:
        node: Node = self.at
        at = self.at.at
        for part in path:
            if (child := step(node, part)) is None:
                break
            node, at = child
        return at

    def path(self, *path: str | int) -> str:
        return ".".join(map(str, ("config", KEY, self.name, *path)))

    def _wrong(self, text: str, *path: str | int) -> None:
        self.problems.append(Problem(text, self.where(*path), self.path(*path)))

    def _jobs(self, words: str, *path: str | int) -> frozenset[int]:
        found: set[int] = set()
        for word in _words(words):
            job = job_tree.find(word)
            if job is None:
                self._wrong(f"不認得職業「{word}」。幾個職業用頓號隔開，例如 弓箭手、獵人", *path)
                continue
            found |= job.every
        return frozenset(found)

    # --- points ------------------------------------------------------------------------------

    def with_points(self, found: Mapping[int, builds.Build], known: tuple[builds.Job, ...]) -> dict[int, builds.Build]:
        made = dict(found)
        if self.chapter.points and not found:
            text = "有寫 points，但是 build 是空白，不會自動點。要自動點就把 build 寫成這一章的名字"
            self.warnings.append(Problem(text, self.where("points"), self.path("points")))
            return made
        # "魔法師" is the one after the rebirth too, unless "進階魔法師" has a chapter of its own.
        forms = {job.name: frozenset(job.ids) for job in known}
        apart = {word: forms[word] for words in self.chapter.points for word in _words(words) if word in forms}
        for words, points in self.chapter.points.items():
            exact = {id_ for word in _words(words) for id_ in apart.get(word, ())}
            rest = AND.join(word for word in _words(words) if job_tree.find(word) or word not in forms)
            named = {id_ for ids in apart.values() for id_ in ids}
            ids = exact | (self._jobs(rest, "points", words) - named)
            for job in known:
                if ids.isdisjoint(job.ids) or (old := found.get(job.ids[0])) is None:
                    continue
                stats = _in_a_row(points.stats)
                skills = [
                    (id_, level, name)
                    for ref, level in _in_a_row(points.skills)
                    for id_, name in self._called("skill", [ref], {i: n for i, _, n in old.skills})
                ]
                new = builds.Build(
                    old.style,
                    old.stats if points.stats is None else tuple(stats),
                    old.skills if points.skills is None else tuple(skills),
                )
                if new != old:
                    what = ["素質"] if new.stats != old.stats else []
                    what += ["技能"] if new.skills != old.skills else []
                    self.told.append(f"{job.name}的{'和'.join(what)}照你寫的點")
                    made |= dict.fromkeys(job.ids, new)
        return made

    def _called(self, domain: str, refs: Sequence[Ref], known: Mapping[int, str]) -> list[tuple[int, str]]:
        """Numbers and names. What the tables of the game do not know is told elsewhere, and left out."""
        ids = [(ref, id_) for ref in refs for id_ in self.names.ids(domain, ref)]
        return [(id_, known.get(id_) or self.names.label(domain, ref).partition(" #")[0]) for ref, id_ in ids]

    # --- maps --------------------------------------------------------------------------------

    def with_maps(
        self, known: tuple[Route, ...], word: str, styles: Mapping[int, builds.Build], ladders: Ladders, aim: str
    ) -> tuple[tuple[Route, ...], Ladders]:
        """The routes, or for a single map (``aim``) the ladders, with what the player has changed. Who shares a route
        with jobs that are not named gets one of the same kind for himself."""
        ways, grounds = routes.pick(known, word, styles), maps.read(self.presets)
        others = {id_ for number in self.last if (job := job_tree.of(number)) for j in _way_to(job) for id_ in j.every}
        made, rungs_of = list(known), dict(ladders)
        for words, rows in self.chapter.maps.items():
            ids = self._jobs(words, "maps", words)
            places = [self._place(grounds, row, words, at) for at, row in enumerate(rows)]
            if self._overlap(rows, words) or any(place is None for place in places):
                continue
            table = [(row, place) for row, place in zip(rows, places, strict=True) if place is not None]
            own: dict[Route, set[int]] = {}
            for id_ in ids:
                if way := next((route for route in ways.get(id_, ()) if route.mode == "solo"), None):
                    own.setdefault(way, set()).add(id_)
            for way, mine in own.items():
                asked = _Asked(way, table, words)
                if aim:
                    before = ladder(way, aim, ladders)
                    after, changes = self._rungs(asked, before, aim, grounds)
                    if after == before and not changes:
                        continue
                    new = self._put(made, way, mine, others, way.steps)
                    rungs_of[new.key, aim] = after
                    self.changes |= {(new.key, map_): change for map_, change in changes.items()}
                elif (steps := self._steps(asked, grounds)) != way.steps:
                    self._put(made, way, mine, others, steps)
                else:
                    continue
                self.told.append(f"{words}的地圖照你寫的走")
        same = len(made) == len(known) and all(a is b for a, b in zip(made, known, strict=True))
        return (known if same else tuple(made)), (ladders if rungs_of == ladders else rungs_of)

    def _place(self, grounds: Grounds, row: StyleMap, words: str, at: int) -> str | None:
        """The code of the map."""
        some = grounds.find(row.map)
        if len(some) == 1:
            return some[0].map
        self._wrong(maps.not_one(grounds, row.map, some), "maps", words, at, "map")
        return None

    def _overlap(self, rows: Sequence[StyleMap], words: str) -> bool:
        places = sorted(range(len(rows)), key=lambda at: rows[at].levels)
        for one, other in pairwise(places):
            (low, high), (then, end) = rows[one].levels, rows[other].levels
            if then < high:
                text = f"等級重疊了：[{low}, {high}] 和 [{then}, {end}]。前一張的後面那個數字，就是下一張的前面那個"
                self._wrong(text, "maps", words, other, "levels")
                return True
        return False

    @staticmethod
    def _put(made: list[Route], way: Route, mine: set[int], others: set[int], steps: tuple[Step, ...]) -> Route:
        at = next(n for n, route in enumerate(made) if route.key == way.key)
        rest = {job for job in made[at].jobs if job in others or not others} - mine
        if not rest:
            made[at] = replace(made[at], steps=steps)
            return made[at]
        number = sum(route.key.startswith(way.key + routes.OWN) for route in made) + 1
        first = job_tree.of(min(mine))
        new = replace(
            way,
            key=f"{way.key}{routes.OWN}{number}",
            name=f"{way.name}（{first.name if first else number}）",
            jobs=tuple(sorted(mine)),
            steps=steps,
        )
        made[at] = replace(made[at], jobs=tuple(job for job in made[at].jobs if job not in mine))
        made.insert(at, new)
        return new

    def _steps(self, asked: _Asked, grounds: Grounds) -> tuple[Step, ...]:
        found = []
        for at, (row, place) in enumerate(asked.rows):
            low, high = row.levels
            same = [one for one in asked.way.steps if one.map == place]
            usual = (
                max(same, key=lambda one: min(one.high, high) - max(one.low, low))
                if same
                else maps.step_on(grounds, grounds.known[place], asked.way, None)
            )
            change = self._change(asked, at, usual, grounds)
            is_usual = not change and (usual.low, usual.high) == (low, high)
            found.append(usual if is_usual else replace(usual, low=low, high=high, **change))
        left = _left([(one.low, one.high, one) for one in asked.way.steps], [row.levels for row, _ in asked.rows])
        found += [one if (one.low, one.high) == (a, b) else replace(one, low=a, high=b) for a, b, one in left]
        return tuple(sorted(found, key=lambda one: one.low))

    def _rungs(
        self, asked: _Asked, before: tuple[Rung, ...], aim: str, grounds: Grounds
    ) -> tuple[tuple[Rung, ...], dict[str, Change]]:
        found, changes = [], dict[str, Change]()
        for at, (row, place) in enumerate(asked.rows):
            low, high = row.levels
            found.append(Rung(low, high, place))
            if change := self._change(asked, at, one_map.usual_step(grounds, asked.way, place, aim), grounds):
                changes[place] = change
        left = _left([(rung.low, rung.high, rung) for rung in before], [row.levels for row, _ in asked.rows])
        found += [replace(rung, low=low, high=high) for low, high, rung in left]
        return tuple(sorted(found, key=lambda rung: rung.low)), changes

    def _change(self, asked: _Asked, at: int, usual: Step, grounds: Grounds) -> dict[str, Any]:
        """What the row has otherwise than the program."""
        row, change = asked.rows[at][0], dict[str, Any]()
        for name, refs, old in (("hunt", row.monsters, usual.hunt), ("avoid", row.avoid, usual.avoid)):
            if refs is None:
                continue
            new = tuple(self._called("monster", refs, dict(old)))
            if _ids(new) != _ids(old):
                change[name] = self._that_live_there(new, usual.map, asked, at, "monsters" if name == "hunt" else name)
        if row.arrows is not None and (shot := self._shot(row.arrows, asked, at, usual, grounds)) != usual.ammo:
            change["ammo"] = shot
        return change

    def _that_live_there(self, wanted: Named, place: str, asked: _Asked, at: int, name: str) -> Named:
        """Nobody waits for a monster of the map that stood in this row before."""
        ground = reckoned.book().grounds.get(place)
        if ground is None:
            return wanted
        there = {foe for foe, *_ in ground.foes} | set(ground.bosses)
        if gone := [called for id_, called in wanted if id_ not in there]:
            text = f"{map_names.told(place)}沒有{AND.join(gone)}，這幾個字不會用"
            path = ("maps", asked.words, at, name)
            self.warnings.append(Problem(text, self.where(*path), self.path(*path)))
        return tuple((id_, called) for id_, called in wanted if id_ in there)

    def _shot(self, refs: Sequence[Ref], asked: _Asked, at: int, usual: Step, grounds: Grounds) -> Shot:
        known = {id_: (id_, *row) for id_, row in grounds.arrows.items()} | _shots(self.presets)
        known |= {row[0]: row for row in usual.ammo}
        found = []
        for ref in refs:
            ids = self.names.ids("item", ref)
            if not ids:
                continue
            if ids[0] not in known:
                self._wrong(f"「{ref}」不是箭或子彈，或是商店沒有賣", "maps", asked.words, at, "arrows")
                continue
            found.append(known[ids[0]])
        return tuple(found)

    def on_the_map(self, found: tuple[Route, Step] | None) -> tuple[Route, Step] | None:
        """A step on a single map with what its row changes."""
        if found is None or not (change := self.changes.get((found[0].key, found[1].map))):
            return found
        return found[0], replace(found[1], **change)

    # --- gear --------------------------------------------------------------------------------

    def with_gear(self, known: gear_goals.GearGoals, names: Collection[str], towns: Towns) -> gear_goals.GearGoals:
        """``names``: the careers that the plan may lead to."""
        rows = [(at, row) for at, row in enumerate(self.chapter.gear) if not row.off]
        if not rows:
            return known
        careers = dict(known.careers)
        for name in names:
            careers[name] = self._career(careers[name], rows, _Market(known, towns))
        return known if careers == dict(known.careers) else replace(known, careers=careers)

    def _career(self, career: gear_goals.Career, rows: list[tuple[int, GearRow]], market: _Market) -> gear_goals.Career:
        style = self.build
        goals: list[Mapping[str, Any]] = list(career.data["goals"])
        ours = [goal for goal in goals if not goal.get("styles") or style in goal["styles"]]
        changed = []
        for slot in dict.fromkeys(SLOTS[row.slot] for _, row in rows):
            there = [goal for goal in ours if goal["slot"] == slot]
            asked = [(at, row) for at, row in rows if SLOTS[row.slot] == slot]
            new = [goal for at, row in asked for goal in self._goal(row, at, there, career, market)]
            if sorted(map(_said, new), key=repr) != sorted(map(_said, there), key=repr):
                changed.append((slot, new))
        if not changed:
            return career
        # The list of that place is the player's now, whatever the jobs before call their ways.
        gone = {slot for slot, _ in changed}
        goals = [goal for goal in goals if goal["slot"] not in gone]
        goals += [{**goal, "styles": []} for _, new in changed for goal in new]
        words = {bits: word for word, bits in SLOTS.items()}
        self.told.append(f"裝備目標的{AND.join(words[slot] for slot, _ in changed)}照你寫的")
        return gear_goals.career_from({**career.data, "goals": sorted(goals, key=lambda goal: goal["from"])})

    def _goal(
        self, row: GearRow, at: int, there: list[Mapping[str, Any]], career: gear_goals.Career, market: _Market
    ) -> Iterator[Mapping[str, Any]]:
        ids = self.names.ids("item", row.item)
        if not ids:
            return
        same = [goal for goal in there if goal["item"] in ids]
        usual = min(same, key=lambda goal: abs(goal["from"] - row.level), default=None)
        if usual is None:
            usual = market.goal(ids[0], self._called("item", [row.item], {})[0][1], career)
        path = ("gear", at, "item")
        if usual is None or not usual["slots"] & SLOTS[row.slot]:
            self._wrong(f"「{row.item}」不是可以穿在{row.slot}的裝備，或是這個職業不能用", *path)
            return
        if not usual["get"]:
            text = f"不知道「{usual['name']}」要從哪裡拿，拿到了才會穿"
            self.warnings.append(Problem(text, self.where(*path), self.path(*path)))
        cards = [[id_, name] for id_, name in self._called("item", row.cards, dict(map(tuple, usual.get("cards", ()))))]
        made = {**usual, "from": row.level, "slot": SLOTS[row.slot], "until": row.until}
        made |= {"refine": row.refine, "cards": cards}
        if usual.get("wear_at", 0) > row.refine:
            made["wear_at"] = row.refine
        if cards != [list(card) for card in usual.get("cards", ())]:
            made.pop("card_from", None)
        yield {key: value for key, value in made.items() if value or key in _ALWAYS}


@dataclass(frozen=True, slots=True)
class _Asked:
    way: Route
    # With the codes of their maps.
    rows: list[tuple[StyleMap, str]]
    # The jobs as they are written.
    words: str


class _Market:
    """Where a piece is sold that no list has."""

    def __init__(self, known: gear_goals.GearGoals, towns: Towns) -> None:
        self._known, self._towns = known, towns

    def goal(self, item: int, name: str, career: gear_goals.Career) -> Mapping[str, Any] | None:
        gear = GEAR.get(item)
        if gear is None:
            return None
        lines = {id_: LINE_OF.get(id_) for id_ in sorted(career.ids)}
        jobs = [id_ for id_, line in lines.items() if line and gear.wearers >> LINES.index(line) & 1]
        if not jobs:
            return None
        shops = self._shops(item)
        ways = [{"kind": "buy", "zeny": shops[0]["price"], "shops": shops}] if shops else []
        return {
            **{"slots": gear.slots, "item": item, "name": name, "level": gear.level, "top": gear.until},
            **{"jobs": jobs, "weapon": bool(gear.kind), "holes": gear.holes, "get": ways},
        }

    def _shops(self, item: int) -> list[dict[str, Any]]:
        near = {
            (shop["at"][0], shop["at"][1], shop["at"][2]): (shop["town"], shop["near"])
            for career in self._known.careers.values()
            for goal in career.data["goals"]
            for way in goal["get"]
            for shop in way.get("shops", ())
        }
        found = []
        for town in self._towns.known.values():
            for place, goods in town.shops.items():
                if item not in goods:
                    continue
                map_, x, y, *menu = place.split()
                at = (map_, int(x), int(y))
                called, about = near.get(at, (town.map, list(dict.fromkeys((map_, town.map)))))
                more = {"menu": int(menu[0])} if menu else {}
                found.append({"at": list(at), "price": goods[item], "town": called, "near": about, **more})
        return sorted(found, key=lambda shop: shop["price"])


# Keys of a goal that are there whatever they say (config.gear_goals.read).
_ALWAYS = ("from", "slot", "slots", "item", "name", "level", "jobs", "get")


def _words(words: str) -> list[str]:
    parts = words.replace(",", AND).replace("，", AND).split(AND)
    return [part.strip() for part in parts if part.strip()]


def _said(goal: Mapping[str, Any]) -> tuple[Any, ...]:
    cards = tuple(card for card, _ in goal.get("cards", ()))
    return goal["from"], goal.get("until", 0), goal["item"], goal.get("refine", 0), cards


def _in_a_row[K](rows: Sequence[Mapping[K, int]] | None) -> list[tuple[K, int]]:
    return [pair for row in rows or () for pair in row.items()]


def _ids(named: Named) -> tuple[int, ...]:
    return tuple(id_ for id_, _ in named)


def _way_to(job: job_tree.Job) -> list[job_tree.Job]:
    return [found for name in job_tree.way(job.name) if (found := job_tree.find(name)) is not None]


def _left[T](table: Iterable[tuple[int, int, T]], taken: Iterable[Sequence[int]]) -> Iterator[tuple[int, int, T]]:
    """What is left of each row when these levels are cut out."""
    cuts = sorted(tuple(levels) for levels in taken)
    for low, high, what in table:
        for begin, end in cuts:
            if end <= low or begin >= high:
                continue
            if begin > low:
                yield low, begin, what
            low = max(low, end)
        if low < high:
            yield low, high, what


@lru_cache(maxsize=2)
def spoken(presets: Path) -> frozenset[tuple[str, str]]:
    """Every name that the scripts of the careers write in full, "波利 #1002". The game may call the thing by another
    one: that is no slip of the player's."""
    steps = [one for route in routes.read(presets) for one in route.steps]
    known = maps.read(presets)
    mobs = [pair for one in steps for pair in (*one.hunt, *one.avoid)]
    mobs += [pair for ground in known.known.values() for pair in (*ground.hunt, *ground.avoid)]
    goals = [goal for career in gear_goals.read(presets).careers.values() for goal in career.goals]
    items = [(id_, name) for one in steps for id_, name, _ in one.ammo]
    items += [(id_, name) for id_, (name, _) in known.arrows.items()]
    items += [pair for goal in goals for pair in ((goal.item, goal.name), *goal.cards)]
    skills = [
        (id_, name) for job in builds.read(presets) for style in job.styles for id_, _, name in style.build.skills
    ]
    every = {"monster": mobs, "item": items, "skill": skills}
    return frozenset((domain, in_full(id_, name)) for domain, pairs in every.items() for id_, name in pairs)


def _shots(presets: Path) -> dict[int, tuple[int, str, int]]:
    """All that some route shoots with."""
    return {row[0]: row for route in routes.read(presets) for one in route.steps for row in one.ammo}
