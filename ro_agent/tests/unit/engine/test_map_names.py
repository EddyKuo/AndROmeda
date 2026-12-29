"""A map has one name for the client and several in the settings. All of them are compared in one way."""

from __future__ import annotations

from dataclasses import replace

import pytest
from engine_fakes import me, profile
from fight_fakes import situation

from ro_agent.behavior.monsters import on_fight_map, on_lock_map
from ro_agent.behavior.town.places import same_map
from ro_agent.config.profile import LoadedProfile, NameTable, Resolved

NAMES = NameTable({("map", "普隆德拉原野"): Resolved("resolved", name="prt_fild08")}, "test")


def _hunting_on(name: str) -> LoadedProfile:
    boss = {"boss": "巴風特", "allow_maps": [name]}
    return replace(profile({"lock_map": {"map": name}, "encounter": boss}), names=NAMES)


@pytest.mark.parametrize("seen", ["prt_fild08", "Prt_Fild08", "prt_fild08.gat"])
@pytest.mark.parametrize("written", ["prt_fild08", "PRT_FILD08", "prt_fild08.gat", "普隆德拉原野"])
def test_however_it_is_written_it_is_that_map(seen: str, written: str) -> None:
    plan = _hunting_on(written)
    assert same_map(NAMES, seen, written) and on_lock_map(seen, plan) and on_fight_map(seen, plan)
    for other in ("prt_fild07", "prontera"):
        assert not same_map(NAMES, other, written)
        assert not on_lock_map(other, plan) and not on_fight_map(other, plan)


def test_the_map_we_are_on_is_named_as_in_our_tables() -> None:
    assert situation(profile(), own=me(map="Prontera.gat")).here == "prontera"
    # Between two maps.
    assert situation(profile(), own=me(map=None)).here == ""
