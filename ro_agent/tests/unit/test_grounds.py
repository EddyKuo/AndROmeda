"""What an hour on a map brings and how dangerous it is (rules.grounds), on made-up maps and on those of the game."""

from __future__ import annotations

import json
import math
import time
from dataclasses import replace
from itertools import pairwise
from pathlib import Path

import pytest

from ro_agent.rules import grounds
from ro_agent.rules.gear_table import GEAR
from ro_agent.rules.grounds import EXP, MONEY, SAFETY, Book, Fighter, Foe, Ground, Yield, reckon

MAPS = Path(__file__).parents[2] / "presets" / "maps.json"
# rathena db/re/level_penalty.yml, a few of its steps.
PENALTY = {"exp": ((16, 40), (10, 140), (-6, 95), (-21, 50), (-31, 10)), "drop": ((16, 50), (-31, 50))}


def foe(number: int, **more: object) -> Foe:
    usual = Foe(
        id=number, level=50, hp=1000, defence=0, magic_defence=0, element="Neutral", element_level=1, blow=300,
        spell=100, blows=1.0, spells=0.0, every=1.0, step=0.2, hit=300, range=1, first=False, helps=False, exp=500,
        job_exp=400, zeny=50.0, weight=100.0,
    )  # fmt: skip
    return usual._replace(**more)  # type: ignore[arg-type]


CALM = foe(1)
WILD = foe(2, first=True, exp=800)
RICH = foe(3, exp=10, zeny=900.0)
STONE = foe(4, element="Ghost")
FOES = {each.id: each for each in (CALM, WILD, RICH, STONE)}


def ground(name: str, *foes: tuple[int, int], **more: object) -> Ground:
    here = Ground(name, 20_000, 1, False, tuple((mob, count, 5.0) for mob, count in foes))
    return here._replace(**more)  # type: ignore[arg-type]


def book(*maps: Ground) -> Book:
    return Book({each.name: each for each in maps}, FOES, {("Neutral", "Ghost", 1): 0}, PENALTY)


KNIGHT = Fighter(level=50, hp=5000, dps=500.0, defence=50, soft=40, flee=150)


def hour(where: Ground, who: Fighter = KNIGHT, aim: str = EXP, **more: object) -> Yield:
    found = reckon(book(where), where, who, aim, **more)  # type: ignore[arg-type]
    assert found is not None
    return found


def test_who_hits_harder_kills_more_and_loses_less() -> None:
    here = ground("field", (1, 80))
    weak, strong = hour(here), hour(here, replace(KNIGHT, dps=2000.0))
    assert strong.kills_h > weak.kills_h and strong.exp_h > weak.exp_h
    assert strong.lost_h / strong.kills_h < weak.lost_h / weak.kills_h
    assert weak.exp_h == pytest.approx(weak.kills_h * CALM.exp) and weak.job_h == pytest.approx(weak.kills_h * 400)


def test_more_monsters_on_the_same_ground_are_found_sooner() -> None:
    assert hour(ground("full", (1, 160))).kills_h > hour(ground("empty", (1, 20))).kills_h


def test_no_map_of_which_only_a_corner_can_be_reached() -> None:
    """A thief of the test runs was to go to treasure_n1: the warper sets one down on an island of a hundredth."""
    maps = json.loads(MAPS.read_text(encoding="utf-8"))["maps"]
    corners = {row["map"] for row in maps if row["ground"] < 50}
    assert "treasure_n1" in corners
    assert not corners & grounds.book().grounds.keys()


def test_no_more_are_killed_than_come_back() -> None:
    few = ground("few", (1, 2), foes=((1, 2, 60.0),))
    assert hour(few, replace(KNIGHT, dps=1e6)).kills_h <= 120


@pytest.mark.parametrize("worse", [{"hp": 1000}, {"defence": 0}, {"soft": 0}])
def test_danger_goes_by_what_we_can_stand(worse: dict[str, int]) -> None:
    here = ground("wild", (2, 60))
    assert hour(here, replace(KNIGHT, **worse)).danger > hour(here).danger  # type: ignore[arg-type]


def test_flee_counts_when_they_can_miss_at_all() -> None:
    here = ground("wild", (2, 60))
    assert hour(here, replace(KNIGHT, flee=280)).danger < 0.3 * hour(here).danger


def test_those_that_attack_first_are_more_dangerous_than_the_same_ones_calm() -> None:
    assert hour(ground("wild", (2, 100))).danger > 1.5 * hour(ground("calm", (1, 100))).danger


def test_what_cannot_be_hurt_is_no_ground() -> None:
    stones = ground("stones", (4, 60))
    assert reckon(book(stones), stones, KNIGHT) is None
    assert hour(stones, replace(KNIGHT, elements=("Neutral", "Fire"))).kills_h > 0


def test_for_money_the_rich_ones_are_hunted_and_for_experience_the_others() -> None:
    here = ground("both", (1, 60), (3, 60))
    assert hour(here).hunt == (1,)
    assert 3 in hour(here, aim=MONEY).hunt
    assert hour(here, aim=MONEY).net_h > hour(here).net_h


def test_only_what_is_asked_for_and_what_attacks_first_is_hunted() -> None:
    here = ground("three", (1, 60), (2, 20), (3, 60))
    assert set(hour(here, hunt={3}).hunt) == {2, 3}


def test_so_many_of_one_kind_an_hour() -> None:
    zombie, skeleton = 1015, 1076
    assert grounds.kills_of("no_such_map", KNIGHT, {zombie}) is grounds.kills_of("pay_dun00", KNIGHT, {1002}) is None
    one, both = (grounds.kills_of("pay_dun00", KNIGHT, kinds) for kinds in ({zombie}, {zombie, skeleton}))
    assert one and both and one < both
    assert (grounds.kills_of("pay_dun00", replace(KNIGHT, dps=50.0), {zombie}) or 0) < one


@pytest.mark.parametrize(("above", "left"), [(0, 1.0), (10, 1.4), (15, 1.4), (16, 0.4), (-6, 0.95), (-25, 0.5)])
def test_the_difference_of_level_takes_its_part(above: int, left: float) -> None:
    here = ground("field", (1, 80))
    who = replace(KNIGHT, level=CALM.level - above)
    found = hour(here, who)
    assert found.exp_h / found.kills_h == pytest.approx(CALM.exp * left)
    flat = hour(here._replace(flat=True), who)
    assert flat.exp_h / flat.kills_h == pytest.approx(CALM.exp)


def test_a_merchant_is_paid_more_and_a_small_bag_costs_time() -> None:
    here = ground("field", (1, 80))
    assert hour(here, replace(KNIGHT, overcharge=1.24)).zeny_h > 1.2 * hour(here).zeny_h
    small = hour(here, replace(KNIGHT, room=1000.0))
    assert small.trips_h > hour(here).trips_h and small.kills_h < hour(here).kills_h


def test_turn_undead_does_not_ask_how_many_hp_are_left() -> None:
    priest = replace(KNIGHT, turns_sec=10.0)
    grave, meadow = ground("grave", (1, 80)), ground("meadow", (2, 80))
    tough = Book({}, {1: foe(1, hp=10**6, element="Undead"), 2: foe(2, hp=10**6)}, {}, {"exp": (), "drop": ()})

    def kills(where: Ground, who: Fighter) -> float:
        found = reckon(tough, where, who)
        assert found is not None
        return found.kills_h

    assert kills(grave, priest) > 5 * kills(grave, KNIGHT)
    assert kills(meadow, priest) == kills(meadow, KNIGHT)


def test_what_is_worn_counts_with_its_refining() -> None:
    sword, shield = 1157, 2101
    plain = grounds.worn(GEAR, [(sword, 0), (shield, 0)], magic=False)
    refined = grounds.worn(GEAR, [(sword, 7), (shield, 4)], magic=False)
    assert plain == (GEAR[sword].power, GEAR[shield].power)
    assert refined[0] == plain[0] + 7 * 5 and refined[1] == plain[1] + 4
    assert grounds.worn(GEAR, [(-1, 9)], magic=False) == (0, 0)


# --- with the maps of the game ---


def test_every_route_has_its_normal_character_at_each_level() -> None:
    known = grounds.book()
    assert len(known.grounds) > 300 and len(known.normal) > 45
    for style, rows in known.normal.items():
        lows = [low for low, _ in rows]
        assert lows == sorted(lows)
        for _, who in rows:
            assert who.hp > 0 and who.dps > 0 and who.elements and 0 < who.zeny_for_hp < 20, style
        assert grounds.normal(style, rows[0][0]) is not None
    assert grounds.normal("no such route", 50) is None


@pytest.mark.parametrize("style", ["knight_twohand", "bow", "mage_fire", "acolyte_exorcist", "katar", "smith_axe"])
@pytest.mark.parametrize("level", [15, 35, 65, 85, 120, 180, 230])
def test_the_best_ground_is_open_and_safe(style: str, level: int) -> None:
    for aim in (EXP, MONEY):
        found = grounds.best(style, level, aim, most=5)
        assert found, f"{style} {level} {aim}"
        for each in found:
            assert each.danger <= grounds.DEADLY and grounds.book().grounds[each.map].level <= level
        for one, other in pairwise(found):
            # For experience what it costs counts too, so a dearer one that gives more may come later.
            assert one.net_h >= other.net_h or (aim == EXP and one.exp_h >= other.exp_h)


def test_who_is_badly_dressed_is_sent_somewhere_easier() -> None:
    usual = grounds.normal("katar", 64)
    assert usual is not None
    poor = replace(usual, hp=1467, defence=10, soft=40)
    where = grounds.best("katar", 64, EXP)[0].map
    if grounds.is_too_dangerous(where, poor):
        assert grounds.best("katar", 64, EXP, poor)[0].map != where
    strong = replace(usual, hp=usual.hp * 4, dps=usual.dps * 4, defence=usual.defence * 2, soft=usual.soft * 2)
    assert grounds.best("katar", 64, EXP, strong)[0].exp_h > grounds.best("katar", 64, EXP)[0].exp_h


def test_the_thief_that_died_of_four_blows_is_not_sent_there() -> None:
    """Live, 2026-12-29: thief 64/48, 1,467 HP, defence 58, dead in the first fight on the ground of its level."""
    thief = Fighter(level=64, hp=1467, dps=200.0, defence=58, soft=44, flee=224)
    assert grounds.is_too_dangerous("yuno_fild08", thief)
    assert not grounds.is_too_dangerous("pay_dun00", thief)
    assert grounds.danger("no_such_map", thief) == 0.0


def test_it_is_quick_enough_to_be_asked_all_the_time() -> None:
    who = grounds.normal("bow", 85)
    assert who is not None
    grounds.best("bow", 85, EXP)
    begun = time.perf_counter()
    for more in range(200):
        # A few HP more or less are the same character.
        grounds.best("bow", 85, EXP, replace(who, hp=who.hp + more % 3))
        grounds.danger("cmd_fild04", who)
    assert time.perf_counter() - begun < 0.5


def test_safety_and_hopeless_ones() -> None:
    here = ground("both", (1, 60), (2, 10))
    assert hour(here, aim=SAFETY).danger <= hour(here).danger
    nobody = replace(KNIGHT, dps=0.0)
    assert reckon(book(here), here, nobody) is None and math.isinf(grounds.danger("pay_dun00", nobody))


def test_a_mini_boss_of_which_there_are_many_is_one_of_the_crowd() -> None:
    """Seen live: eleven of the 80 Owl Dukes and 20 Owl Barons of the Thanatos Tower at once. Of the sorrow of Thanatos
    there are two."""
    tower = grounds.book().grounds["tha_t05"]
    assert {1320, 1295} <= {foe for foe, _, _ in tower.foes} and tower.bosses == (1707,)
