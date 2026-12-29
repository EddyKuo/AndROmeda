"""Which map at which level, for who wants only one (config.one_map). Pure, so that the generators can ask it too.

``usual`` is what has been walked and measured. presets/one_map.json is made from it, with what an hour on each map
brings to each way to fight (tools/datagen/build_agent_one_map.py), and leaves out what is deadly or does not pay."""

from __future__ import annotations

import json
from collections.abc import Mapping
from dataclasses import dataclass, replace
from functools import lru_cache
from pathlib import Path

from ro_agent.config.routes import FOR_EXP, FOR_MONEY, Route

NAME = "one_map.json"
WORDS = {f"單地圖{aim}": aim for aim in (FOR_EXP, FOR_MONEY)}
# Above every level there is.
TOP = 276
# A map that is the best one for fewer levels than this is passed over.
WORTH_A_MOVE = 10


@dataclass(frozen=True, slots=True)
class Rung:
    """From which Base level on it is this map, and up to which."""

    low: int
    high: int
    map: str


# By the key of the route and the aim.
type Ladders = Mapping[tuple[str, str], tuple[Rung, ...]]


# For what shops sell without much refining, and measured (docs/2-dev/28-agent-testing/results/farm-plans.md): a knight
# 82 without refining drinks 25,000 Zeny an hour more among the otters than they bring, a hunter 85 earns 53,000 there.
_FARMS_TO_STRIKE = (
    Rung(1, 20, "pay_fild02"),
    Rung(20, 100, "pay_dun00"),
    Rung(100, 200, "cmd_fild04"),
    Rung(200, TOP, "yuno_fild02"),
)
_FARMS_TO_SHOOT = (
    Rung(1, 20, "pay_fild02"),
    Rung(20, 75, "pay_dun00"),
    Rung(75, 200, "cmd_fild04"),
    Rung(200, TOP, "yuno_fild02"),
)
_FARMS_TO_CAST = (
    Rung(1, 20, "pay_fild02"),
    Rung(20, 100, "pay_dun00"),
    Rung(100, 130, "cmd_fild04"),
    Rung(130, TOP, "yuno_fild06"),
)
# The routes of those who live by spells.
_CASTERS = frozenset(
    {
        *("mage_fire", "mage_ice", "mage_soul", "sage_elemental", "acolyte_exorcist", "rogue_magic", "ninja_magic"),
        *("soul_magic", "soul_spirit", "soul_support", "summoner_magic", "summoner_support", "super_novice_magic"),
    }
)
# Where everyone begins. Who is not up to the first map of the route yet stays there.
BEGINNING = Rung(1, 12, "prt_fild08")
_NOVICE = "novice"


def aim_of(route: str) -> str:
    """Of ``route`` as the player wrote it; empty: it is something else."""
    return WORDS.get("".join(route.split()), "")


@lru_cache(maxsize=4)
def read(presets: Path) -> Ladders:
    file = presets / NAME
    rows = json.loads(file.read_text(encoding="utf-8")) if file.is_file() else []
    return {(key, aim): tuple(Rung(*rung) for rung in rungs) for key, aim, rungs in rows}


def ladder(way: Route, aim: str, chosen: Ladders) -> tuple[Rung, ...]:
    """``chosen``: what ``read`` has found. A way that it does not know goes by ``usual``."""
    return chosen.get((way.key, aim)) or usual(way, aim)


def usual(way: Route, aim: str) -> tuple[Rung, ...]:
    """One map after the other from the first level to the last, without a gap. Whoever wants to stay on one map does
    not leave it for a few levels: those go to the one before, which is the easier one."""
    if aim == FOR_MONEY and way.key != _NOVICE:
        farms = _farms(way)
        return (BEGINNING, replace(farms[0], low=BEGINNING.high), *farms[1:])
    first = way.steps[0]
    found = [replace(BEGINNING, high=first.low)] if first.low > 1 else []
    for step in way.steps:
        if found and (found[-1].map == step.map or step.high - step.low < WORTH_A_MOVE):
            found[-1] = replace(found[-1], high=step.high)
        else:
            found.append(Rung(step.low if found else 1, step.high, step.map))
    found[-1] = replace(found[-1], high=TOP)
    return tuple(found)


def _farms(way: Route) -> tuple[Rung, ...]:
    if way.key in _CASTERS:
        return _FARMS_TO_CAST
    # A cannon comes later: until then its owner strikes.
    return _FARMS_TO_SHOOT if way.steps[0].ammo else _FARMS_TO_STRIKE
