"""What ``route``, ``party`` and the map of a plan bring along, as layers of settings: how to fight on this step of the
training route, what the town has to sell for it, where the quest is that something is fetched for (265 §5.10, §5.17).
"""

from __future__ import annotations

from collections.abc import Callable, Sequence
from dataclasses import dataclass
from pathlib import Path
from typing import Any

from pydantic import BaseModel, ValidationError

from ro_agent.config import (
    builds,
    exp_quests,
    gear_goals,
    job_quests,
    ladder,
    maps,
    one_map,
    route_layer,
    routes,
)
from ro_agent.config.merge import Layer, Rank
from ro_agent.config.models import JobQuests, RouteSupplies
from ro_agent.config.own_styles import OwnWay
from ro_agent.config.plan_name import PlanName
from ro_agent.config.profile import STEP_IS_GONE, Problem
from ro_agent.config.resolver import OTHERS
from ro_agent.config.towns import Town
from ro_agent.config.tree import Entry, Map, Node, Scalar, find, plain, step

# The tables that say what goes into these layers, by where they stand in their section.
TABLES: dict[type[BaseModel], str] = {JobQuests: "job_quests", RouteSupplies: "route_supplies"}


@dataclass(frozen=True, slots=True)
class Added:
    # Where it is from, for the player to look it up.
    path: Path
    label: str
    layer: Layer


class StepLayers:
    """``layers``: the files of the plan, for ``of_quest`` with what ``of_route`` has found. What is wrong goes into
    ``problems`` and ``warnings``."""

    def __init__(
        self,
        presets: Path,
        name: PlanName,
        home_of: Callable[[Map], Town | None],
        problems: list[Problem],
        warnings: list[Problem],
    ) -> None:
        self.presets = presets
        self.name, self.stage, self.gathering = name.plan or str(name), name.stage or None, name.sought
        # Everything about the step but how it is called is told without the part in the party before it.
        self.part, step_name = routes.part_of(name.stage)
        self.step_name = step_name if self.stage else None
        self.route: str | None = None
        # The maps that ``route`` names instead of a route.
        self.choices: tuple[maps.Choice, ...] = ()
        # What for, if it is a single map (config.one_map).
        self.aim = ""
        # The last word on ``party``. None: there is none, or this plan has ``party: null``.
        self.party: Entry | None = None
        self.layers: Sequence[Layer] = ()
        # What the player has written under ``styles``, and the tables with it.
        self.own: OwnWay | None = None
        self.known, self.ladders = routes.read(presets), ladder.read(presets)
        self.problems, self.warnings = problems, warnings
        self._home_of = home_of

    def of_route(self) -> list[Added] | None:
        """The step of the training route, below what the player writes. None: nothing is known of it."""
        known, grounds = self.known, maps.read(self.presets)
        written: Node | None = None
        for file in self.layers:
            entry = file.root.entries.get("route") if file.section == "config" else None
            if entry is not None:
                written, at = entry.value, entry.at
                self.route = str(written.value or "").strip() if isinstance(written, Scalar) else "maps"
            if file.section == "config" and (of_party := file.root.entries.get("party")) is not None:
                gone_from_it = isinstance(of_party.value, Scalar) and of_party.value.value is None
                self.party = None if gone_from_it else of_party
        by_party = self.party is not None and not self.route
        if self.party is not None and by_party:
            self.route, at = builds.AUTO[0], self.party.at
        if not self.route:
            if self.stage is not None:
                text = f"方案「{self.name}」沒有寫 route，不能用「{self.stage}」"
                self.problems.append(Problem(text, path=STEP_IS_GONE))
            return self._of_ground(grounds)
        if self.problems:
            # Its shape may be wrong too.
            return None
        if isinstance(written, Scalar):
            self.aim = ladder.aim_of(self.route)
        elif isinstance(written, Map):
            aim = step(written, "aim")
            self.aim = str(plain(aim[0])) if aim and isinstance(aim[0], Scalar) else routes.FOR_EXP
        named = written is not None and not (isinstance(written, Scalar) and routes.is_known(known, self.route))
        if named and written is not None and not (isinstance(written, Scalar) and self.aim):
            if not isinstance(written, Scalar) or grounds.is_map(self.route):
                self.choices = maps.choose(grounds, written, self.problems)
                self.warnings += maps.warnings(self.choices)
                if not self.choices:
                    return None
        for file in self.layers:
            own_map = find(file.root, ("lock_map", "map")) if file.section == "config" else None
            if own_map is not None and file.rank >= Rank.PLAYER and by_party:
                text = "有寫 party 就會自己選練功地圖，不能再寫 lock_map 的 map。這個方案不組隊的話，加一行 party: null"
                self.problems.append(Problem(text, own_map.at, "config.party"))
            elif own_map is not None and file.rank >= Rank.PLAYER:
                text = "route 會自己選練功地圖，不能再寫 lock_map 的 map。兩個留一個就好"
                self.problems.append(Problem(text, at, "config.route"))
            if self.party and file.rank >= Rank.PLAYER and _is_on(file, "party_follow", "enabled"):
                text = "party 會自己跟著隊長，不能再打開 party_follow。兩個留一個就好"
                self.problems.append(Problem(text, self.party.at, "config.party"))
        known = self._with_own_maps()
        found = None
        if self.step_name is not None:
            if self.aim:
                found = one_map.step_of(grounds, known, self.step_name, self.aim, self._sold_at_home())
                found = found if self.own is None else self.own.on_the_map(found)
            else:
                found = maps.step_of(grounds, self.choices, known, self.step_name, self._sold_at_home())
            found = found or routes.step_of(known, self.step_name)
        if self.stage is not None and (found is None or (self.part and self.party is None)):
            self.problems.append(Problem(f"沒有「{self.stage}」這一段練功路線", at, STEP_IS_GONE))
            return None
        told = [f for f in self.layers if f.section == "config" and find(f.root, ("party_follow", "enabled"))]
        follows = self.part in (routes.HEAL, routes.FIGHT) or bool(told and _is_on(told[-1], "party_follow", "enabled"))
        ground = grounds.known.get(found[1].map) if found and not self._says_what_to_sell() else None
        found_layers = [
            route_layer.layers(
                *(found or (None, None)), follows=follows, ground=ground, carried=self._said(RouteSupplies, "items")
            )
        ]
        if self.aim:
            found_layers.append(route_layer.aim_layers(self.aim))
        if self.part is not None and self.party is not None:
            leader = step(self.party.value, "leader")
            name = plain(leader[0]) if leader and isinstance(leader[0], Scalar) else ""
            stones = self._said(RouteSupplies, "items").healer_gemstones
            key = found[0].key if found else ""
            found_layers.append(route_layer.party_layers(self.part, str(name), key, stones))
        path = self.presets / routes.NAME
        return [
            Added(path, route_layer.LABEL, Layer(Rank.ROUTE, section, tree))
            for layers in found_layers
            for section, tree in layers.items()
        ]

    def _with_own_maps(self) -> tuple[routes.Route, ...]:
        """The routes, and ``ladders`` with them, as ``styles`` of the plan changes them."""
        own = self.own
        if own is None or not own.chapter.maps or not self.route:
            return self.known
        if self.choices:
            text = "route 已經寫了要去的地圖，styles 裡的 maps 不會用。要用就把 route 改成 自動"
            self.warnings.append(Problem(text, own.where("maps"), own.path("maps")))
            return self.known
        known, word = builds.read(self.presets), builds.AUTO[0]
        styles = builds.pick(known, own.build, own.last)[0] if own.has_build else builds.pick(known, word)[0]
        self.known, self.ladders = own.with_maps(
            self.known, word if self.aim else self.route, styles, self.ladders, self.aim
        )
        return self.known

    def of_quest(self) -> list[Added]:
        """Where to hunt for what a job quest asks for: that goes over all that the player writes."""
        if not self.gathering:
            return []
        presets = self.presets
        aside = {**exp_quests.read(presets).known, **job_quests.read_for_skills(presets)}
        aside |= {**job_quests.read_chains(presets), **job_quests.read_stories(presets)}
        aside |= gear_goals.read(presets).pieces
        found = job_quests.find({**job_quests.read(presets), **aside}, self.gathering)
        if found is None:
            self.problems.append(Problem(f"沒有「{self.gathering}」這項轉職材料", path=STEP_IS_GONE))
            return []
        place = found[2]
        ground = maps.read(presets).known.get(place.map) if place is not None else None
        layers = route_layer.quest_layers(*found, ground, self._said(JobQuests, "config"))
        path = presets / job_quests.NAME
        return [Added(path, job_quests.LABEL, Layer(Rank.QUEST, section, tree)) for section, tree in layers.items()]

    def _of_ground(self, grounds: maps.Grounds) -> list[Added] | None:
        """A plan without a route gets what is known of its map: what to sell, the bosses, points to walk round."""
        own = [file.root for file in self.layers if file.section == "config" and file.rank >= Rank.PLAYER]
        named = [entry.value for root in own if (entry := find(root, ("lock_map", "map")))]
        usual = [entry.value for file in self.layers if (entry := find(file.root, ("lock_map", "map")))]
        if not named or not isinstance(named[-1], Scalar) or not isinstance(usual[0], Scalar):
            return None
        some = grounds.find(str(named[-1].value or ""))
        if len(some) != 1:
            return None
        # The one of the presets has its area there.
        places = some[0].map == usual[0].value or any(
            find(root, ("lock_map", place)) for root in own for place in ("center", "polygon", "waypoints")
        )
        bosses = not any(file.rank == Rank.ENCOUNTER for file in self.layers)
        found = route_layer.ground_layers(some[0], places=not places, bosses=bosses, loot=not self._says_what_to_sell())
        path = self.presets / maps.NAME
        return [Added(path, maps.LABEL, Layer(Rank.ROUTE, section, tree)) for section, tree in found.items()]

    def _says_what_to_sell(self) -> bool:
        """Of all things: then nothing is sold because of the map. With the rest to be stored what the map drops is sold
        all the same, for it is named and the rest is not. Every template has that word, and seen live a wizard sold
        nothing at all for twenty minutes."""
        own = [file.root for file in self.layers if file.section == "items" and file.rank >= Rank.PLAYER]
        words = [step(entry.value, "do") for root in own if (entry := find(root, ("each", OTHERS)))]
        keeps = any(word and isinstance(word[0], Scalar) and word[0].value == "keep" for word in words)
        return keeps or any("sell_whitelist" in root.entries for root in own)

    def _sold_at_home(self) -> set[int] | None:
        """What the town sells that the player has chosen, if any."""
        own = [file.root for file in self.layers if file.rank >= Rank.PLAYER and "home" in file.root.entries]
        town = self._home_of(own[-1]) if own else None
        return {item for goods in town.shops.values() for item in goods} if town else None

    def _said[M: BaseModel](self, kind: type[M], section: str) -> M:
        """A table of the settings that is needed before the files are put together: the last word on each part of it.
        What is wrong is told when all of it is checked; until then the usual holds."""
        name, found = TABLES[kind], dict[str, Any]()
        for _, _, table in sorted(
            (file.rank, at, node[0])
            for at, file in enumerate(self.layers)
            if file.section == section and (node := step(file.root, name)) and isinstance(node[0], Map)
        ):
            found |= {str(key): plain(entry.value) for key, entry in table.entries.items()}
        try:
            return kind(**{key: value for key, value in found.items() if value is not None})
        except ValidationError:
            return kind()


def _is_on(layer: Layer, *path: str) -> bool:
    entry = find(layer.root, path)
    return entry is not None and plain(entry.value) is True
