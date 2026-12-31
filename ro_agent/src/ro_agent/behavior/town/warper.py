"""免費傳送師 of ro_server (server_features.tw_warper): free trips to towns, fields and dungeons."""

from __future__ import annotations

import functools
from collections.abc import Sequence

from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town.places import Place
from ro_agent.behavior.town.talk import Chooser, plain
from ro_agent.behavior.town.warper_table import REGIONS
from ro_agent.rules.one_way_table import PORTALS
from ro_agent.rules.ways_out import portals_from

PLACE = Place("prt_fild08", (166, 372))
#: From here the walk to the warper is short. Elsewhere the client's own route is taken.
NEAR = frozenset({"prontera", "prt_in", "prt_fild08", "izlude", "izlude_in"})
NEXT_PAGE = "下一頁"
TOWNS = "城鎮"


def serves(s: Situation) -> bool:
    """He is there, and we are old enough to be taken to other towns (items.gear.other_towns_from_level)."""
    from_level = s.profile.settings.items.gear.other_towns_from_level
    return s.config.server_features.tw_warper and 0 < from_level <= (s.me.base_level or 0)


def is_near_home(s: Situation) -> bool:
    """A wing brings us to where he stands."""
    home = s.config.town_service.save_map
    return home is not None and s.label("map", home).casefold() in NEAR


def is_shorter(here: str, goal: str) -> bool:
    """On foot to him and by him to the goal, and not all of the way on foot. Seen live: with 706 Zeny and no wing from
    Geffen to the cave of Payon, thirteen portals, and he stands seven away."""
    far = portals_from(here.casefold())
    him, there = far.get(PLACE.map), far.get(goal.casefold())
    return him is not None and (there is None or him + 1 < there)


def way_to(map_name: str) -> tuple[str, str] | None:
    """(kind of place, region)."""
    for kind, regions in REGIONS.items():
        for region, maps in regions:
            if map_name.casefold() in maps.split():
                return kind, region
    return None


@functools.lru_cache(maxsize=64)
def town_of(map_name: str) -> str:
    """The town around a house, for his menu has no houses. The map itself if he goes there, or knows no such town."""
    goal = map_name.casefold()
    if way_to(goal) is None:
        towns = [out for out in PORTALS.get(goal, ()) if (way := way_to(out)) is not None and way[0] == TOWNS]
        return towns[0] if towns else map_name
    return map_name


def chooser(map_name: str) -> Chooser:
    way = way_to(map_name)

    def choose(options: Sequence[str], menus: int) -> int | None:
        if way is None:
            return None
        texts = [plain(option) for option in options]
        kind, region = way
        # The map itself, but not the entry that repeats the last trip: that one names no map.
        for index, text in enumerate(texts):
            if text.endswith(f"（{map_name.casefold()}）"):
                return index
        for wanted in (region, kind, NEXT_PAGE):
            if wanted and wanted in texts:
                # "下一頁" only on pages of places, and never round and round: MAX_TURNS ends that.
                return texts.index(wanted)
        return None

    return choose
