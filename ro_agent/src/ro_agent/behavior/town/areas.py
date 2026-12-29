"""The hunting ground in use: lock_map, or one of fallback_areas when nothing is left to fight (263 §6.2)."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import rest, warper
from ro_agent.behavior.town.places import Place, same_map
from ro_agent.behavior.town.state import TownMemory
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import Cell
from ro_agent.rules import map_names

# How far to go from where we came in when the settings give no size.
DEFAULT_RADIUS = [30, 30]


# The settings that lock_map and a spare area both have.
_SHARED = ("map", "center", "radius", "waypoints", "avoid_zones", "retreat_point")


def in_use(context: PlanContext, town: TownMemory) -> PlanContext:
    """The context with the settings of the area in use, and without new fights when we are about to leave or rest."""
    profile = context.profile
    config = profile.settings.config
    # The list may have become shorter with new settings.
    area = town.area if 0 <= town.area < len(config.fallback_areas) else -1
    leaving = town.trip is not None and town.trip.leaving
    calm = config.lock_map.attack_mode == "active" and (
        leaving or rest.current(profile, context.frame.local_minute) is not None
    )
    if (way := town.way_out) is not None and way.hunting is not None:
        spot = (way.hunting,)
        if town.view is None or town.view[0] is not profile or town.view[1] != spot:
            town.view = profile, spot, _on_the_spot(profile, way.hunting)
        return replace(context, profile=town.view[2])
    if area < 0 and not calm:
        return context
    entry = town.entry.get(config.fallback_areas[area].map) if area >= 0 else None
    key = (area, calm, entry)
    if town.view is None or town.view[0] is not profile or town.view[1] != key:
        town.view = profile, key, _view(profile, area, calm, entry)
    return replace(context, profile=town.view[2])


def _on_the_spot(profile: LoadedProfile, name: str) -> LoadedProfile:
    """All of the map where we are, until its loot pays the way home (way_out)."""
    config = profile.settings.config
    changes: dict[str, Any] = {"map": name, "center": None, "radius": None, "polygon": [], "waypoints": []}
    changes |= {"avoid_zones": [], "retreat_point": None, "attack_mode": "active"}
    alone = config.party_follow.model_copy(update={"enabled": False})
    here = config.model_copy(update={"lock_map": config.lock_map.model_copy(update=changes), "party_follow": alone})
    return replace(profile, settings=profile.settings.model_copy(update={"config": here}))


def _view(profile: LoadedProfile, area: int, calm: bool, entry: Cell | None) -> LoadedProfile:
    config = profile.settings.config
    changes: dict[str, Any] = {"attack_mode": "retaliate"} if calm else {}
    sources = dict(profile.sources)
    if area >= 0:
        spare = config.fallback_areas[area]
        changes |= {name: getattr(spare, name) for name in _SHARED}
        changes["polygon"] = []
        if spare.center is None and entry is not None:
            changes["center"] = list(entry)
        if spare.radius is None:
            changes["radius"] = DEFAULT_RADIUS
        here = profile.path_of("config", "fallback_areas", area)
        for name in (*_SHARED, "polygon"):
            sources.pop(f"config.lock_map.{name}", None)
        if here in sources:
            sources["config.lock_map"] = sources[here]
        for name in _SHARED:
            if (found := sources.get(f"{here}.{name}")) is not None:
                sources[f"config.lock_map.{name}"] = found
    lock_map = config.lock_map.model_copy(update=changes)
    settings = profile.settings.model_copy(update={"config": config.model_copy(update={"lock_map": lock_map})})
    return replace(profile, settings=settings, sources=sources)


def follows(s: Situation) -> bool:
    """The hunting ground is wherever the leader is; behavior.follow finds the way there."""
    return s.config.party_follow.enabled


def in_a_fight(s: Situation) -> bool:
    """On our ground, with somebody on us who is to be fought first. One whom the settings pass over, such as outside of
    the area that we keep to, is not: nobody would ever end that fight."""
    return any(m.wanted for m in s.attackers) and on_ground(s)


def on_ground(s: Situation) -> bool:
    if follows(s):
        trip = s.memory.town.trip
        if trip is None:
            return s.memory.refit_since_ms is None
        return trip.home is not None and trip.home.map == s.me.map
    wanted = s.config.lock_map.map
    if wanted is not None:
        return same_map(s.profile.names, s.me.map, wanted)
    trip = s.memory.town.trip
    return trip is None or trip.home is None or trip.home.map == s.me.map


def in_field(s: Situation) -> bool:
    """Where wings take us home: on the hunting map, or on the one of the step before this one."""
    trip = s.memory.town.trip
    old = trip is not None and trip.code == "route" and trip.home is not None and trip.home.map == s.me.map
    # Next to the warper there is nothing to go to town for, wherever the run began.
    near = s.here in warper.NEAR
    if near and trip is None and s.memory.company.part is not None and follows(s):
        # Behind the leader every map is ours. Seen live: four of us, a step out of town, each spent a wing to get back.
        return False
    return (old and not near) or on_ground(s)


def ground(s: Situation) -> Place | None:
    """Where to go to hunt; None: no map is known. No cell of it known: 0, 0, which is anywhere on it."""
    area, town = s.config.lock_map, s.memory.town
    if area.map is None:
        return town.trip.home if town.trip is not None else None
    name = s.label("map", area.map)
    points = [*area.waypoints[:1], area.center, area.retreat_point, *area.polygon[:1]]
    cell = next(((p[0], p[1]) for p in points if p is not None), None) or town.entry.get(name)
    return Place(name, cell or (0, 0))


def _reachable(s: Situation) -> list[int]:
    """The spare areas that can still be used. One without any cell is left out: nobody knows where to walk to."""
    found = enumerate(s.config.fallback_areas)
    known = [i for i, area in found if area.center or area.waypoints or area.retreat_point]
    return [i for i in known if i not in s.memory.town.closed]


def move_on(s: Situation) -> Outcome:
    """Nothing to fight for so long that the next area gets its turn. After the last one comes the main one again."""
    areas, town, since = s.config.fallback_areas, s.memory.town, s.memory.searching_ms
    if since is None or not (_reachable(s) or town.closed):
        return None
    order = [*range(town.area + 1, len(areas)), *range(-1, town.area)]
    following = next((i for i in order if i < 0 or i in _reachable(s)), None)
    patience = areas[max(0, town.area if following in (None, -1) else following or 0)].search_timeout_sec * 1000
    if s.now - since < patience:
        return None
    if town.area >= 0 and s.now - (town.area_since_ms or s.now) < areas[town.area].min_stay_sec * 1000:
        return None
    seconds = (s.now - since) // 1000
    if following is None:
        return Halt("no_target", f"已找 {seconds} 秒沒有可打的目標，也沒有別的練功區可去")
    switch(s, following)
    return Hold(f"已找 {seconds} 秒沒有可打的目標，換到{name_of(s, following)}")


def switch(s: Situation, area: int) -> None:
    town = s.memory.town
    town.area, town.area_since_ms = area, None
    town.failures, town.arrived = {}, None


def close(s: Situation) -> int | None:
    """The area in use cannot be reached. Returns the one to try next; None: that was the main one."""
    town = s.memory.town
    if town.area < 0:
        return None
    town.closed.add(town.area)
    following = next((i for i in _reachable(s) if i > town.area), -1)
    switch(s, following)
    return following


def _map_of(s: Situation, area: int) -> str:
    ref = s.config.fallback_areas[area].map
    return map_names.told(None if ref is None else s.label("map", ref))


def name_of(s: Situation, area: int) -> str:
    return "主要練功區" if area < 0 else f"備用練功區{_map_of(s, area)}"
