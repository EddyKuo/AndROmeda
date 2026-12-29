"""What refining costs and what it is worth (rules.refining)."""

from __future__ import annotations

import random
from collections.abc import Mapping

import pytest

from ro_agent.rules import refining
from ro_agent.rules.gear_table import GEAR
from ro_agent.rules.refining import BLESSING, ELUNIUM, EMVERETARCON, FOUND_ZENY, ORE_ZENY, ORIDECON, PHRACON
from ro_agent.rules.refining_table import DEALERS, EXCHANGES, FIXED, REFINERS, SECOND

# A sword of each level that can be refined (db/re/item_db_equip.yml), a coat, and one of the second level.
SWORD, SCIMITAR, FLAMBERGE, EXCALIBUR = 1101, 1113, 1129, 1137
COAT, LATER = 2301, 15282
PRICES = refining.all_prices({**ORE_ZENY, **FOUND_ZENY})
ENRICHED_ORIDECON = 7620


def played(item: int, start: int, goal: int, prices: Mapping[int, float], piece: float, runs: int) -> tuple[float, ...]:
    """The same with dice, step by step as the server does it (ro_server Items/Refine.cs): Zeny, tries, broken."""
    cost = refining.expected(item, 0, goal, prices, piece=piece)
    assert cost is not None
    dice, paid, tries, broken = random.Random(7), 0.0, 0, 0
    for _ in range(runs):
        at = start
        while at < goal:
            choice = cost.choices[at]
            tries += 1
            paid += choice.way.fee + prices[choice.way.material] + choice.blessings * prices.get(BLESSING, 0)
            if choice.way.chance > dice.randrange(10_000):
                at += 1
            elif choice.blessings:
                pass
            elif choice.way.breaks > dice.randrange(10_000):
                at, broken, paid = 0, broken + 1, paid + piece
            else:
                at = max(0, at - choice.way.down)
    return paid / runs, tries / runs, broken / runs


def test_the_safe_limits_are_those_that_players_know() -> None:
    limits = [refining.safe_limit(item) for item in (SWORD, SCIMITAR, FLAMBERGE, EXCALIBUR, COAT, LATER)]
    assert [GEAR[item].weapon_level for item in (SWORD, SCIMITAR, FLAMBERGE, EXCALIBUR)] == [1, 2, 3, 4]
    assert limits == [7, 6, 5, 4, 4, 3]


def test_up_to_the_safe_limit_it_is_the_fee_and_one_ore_for_each_step() -> None:
    cost = refining.expected(SWORD, 0, 7, PRICES)
    assert cost is not None and (cost.fees, cost.zeny, cost.ores) == (350, 1_750, {PHRACON: 7})
    cost = refining.expected(SCIMITAR, 2, 6, PRICES)
    assert cost is not None and (cost.fees, cost.zeny, cost.ores) == (800, 4_800, {EMVERETARCON: 4})
    cost = refining.expected(FLAMBERGE, 0, 5, PRICES)
    assert cost is not None and (cost.fees, cost.ores, cost.broken) == (25_000, {ORIDECON: 5}, 0)
    cost = refining.expected(COAT, 0, 4, PRICES)
    assert cost is not None and (cost.fees, cost.ores) == (8_000, {ELUNIUM: 4})


def test_one_risky_step_with_pencil_and_paper() -> None:
    # Seven sure steps and one of 60 %: 8 tries for each time that we come to it, 1 / 0.6 times.
    cost = refining.expected(SWORD, 0, 8, PRICES, piece=1_000)
    assert cost is not None
    assert cost.tries == pytest.approx(8 / 0.6) and cost.broken == pytest.approx(0.4 / 0.6)
    assert cost.zeny == pytest.approx(8 / 0.6 * 250 + 0.4 / 0.6 * 1_000)


@pytest.mark.parametrize(
    ("item", "start", "goal", "more"),
    [
        (SWORD, 0, 9, {}),
        (FLAMBERGE, 3, 7, {}),
        (COAT, 0, 7, {}),
        # A blessing for each try at +8 and up, and an ore that seldom fails.
        (COAT, 4, 9, {BLESSING: 5_000}),
        (EXCALIBUR, 4, 7, {ENRICHED_ORIDECON: 30_000}),
        # Down by one, and never broken.
        (EXCALIBUR, 5, 8, {6240: 1_000}),
    ],
)
def test_the_reckoning_is_what_the_dice_say(item: int, start: int, goal: int, more: dict[int, float]) -> None:
    prices, piece = PRICES | more, 40_000
    cost = refining.expected(item, start, goal, prices, piece=piece)
    assert cost is not None
    zeny, tries, broken = played(item, start, goal, prices, piece, runs=6_000)
    assert cost.zeny == pytest.approx(zeny, rel=0.06)
    assert cost.tries == pytest.approx(tries, rel=0.06)
    assert cost.broken == pytest.approx(broken, rel=0.08, abs=0.02)


def test_what_must_not_break_is_only_refined_with_what_does_not_break_it() -> None:
    assert refining.expected(FLAMBERGE, 5, 6, PRICES) is None
    blessed = refining.expected(COAT, 7, 8, PRICES | {BLESSING: 5_000})
    assert blessed is not None and blessed.broken == 0 and blessed.choices[0].blessings == 1
    down = refining.expected(FLAMBERGE, 5, 6, PRICES | {6240: 1_000})
    assert down is not None and down.broken == 0 and down.choices[0].way.down == 1


def test_no_way_back_up_is_no_way() -> None:
    # HD ore from +7 on (its steps lead down by one), and nothing for the steps below.
    assert refining.expected(EXCALIBUR, 4, 6, {6240: 1_000}) is not None
    assert refining.expected(EXCALIBUR, 10, 11, {6224: 80_000}, piece=1_000_000) is None
    assert refining.expected(SWORD, 0, 1, {}) is None
    assert refining.expected(SWORD, 3, 3, PRICES) is None


def test_the_cheapest_ore_is_chosen_for_each_step() -> None:
    # A fee of 20,000 or of 2,000: the better ore is worth 18,000 more even where nothing can go wrong.
    dear = refining.expected(EXCALIBUR, 0, 4, PRICES | {ENRICHED_ORIDECON: 30_000})
    cheap = refining.expected(EXCALIBUR, 0, 4, PRICES | {ENRICHED_ORIDECON: 20_000})
    assert dear is not None and cheap is not None
    assert set(dear.ores) == {ORIDECON} and set(cheap.ores) == {ENRICHED_ORIDECON}


def test_what_it_adds() -> None:
    assert [refining.adds(item, 4) for item in (SWORD, SCIMITAR, FLAMBERGE, EXCALIBUR, COAT)] == [8, 12, 20, 28, 4]
    # Over the safe limit a blow gets something on top: at +8 one to three.
    assert refining.adds(SWORD, 8) == 16 + 2
    assert refining.adds(COAT, 0) == 0 and refining.adds(99, 7) == 0


def test_ore_that_is_made_of_other_ore_has_its_price() -> None:
    assert PRICES[6224] == 3 * PRICES[ORIDECON] + 50_000
    assert all(item not in PRICES for item in (6240, ENRICHED_ORIDECON, BLESSING))


def test_worth() -> None:
    # A tenth more attack: fights are a part of the time, so less than a tenth more of them.
    assert 0.03 < refining.quicker(100, 10) < 0.1
    assert refining.quicker(0, 10) == refining.quicker(100, 0) == 0
    # The first points of defence keep off the most.
    assert refining.spared(0, 10) > refining.spared(200, 10) > 0
    about = {"attack": 100, "defence": 50, "brought": 60_000, "drunk": 20_000}
    attack = refining.zeny_an_hour(more_attack=20, more_defence=0, **about)
    defence = refining.zeny_an_hour(more_attack=0, more_defence=20, **about)
    assert attack > defence > 0


def test_how_far_it_pays() -> None:
    worth = {8: 10_000.0, 9: 12_000.0, 10: 15_000.0}
    assert refining.highest_that_pays(SWORD, 7, 10, PRICES, 1_000, worth) == 8
    assert refining.highest_that_pays(SWORD, 7, 10, PRICES, 1_000, dict.fromkeys(worth, 100.0)) == 7
    # Nobody may break the only one.
    assert refining.highest_that_pays(SWORD, 7, 10, PRICES, None, worth) == 7


def test_a_point_from_the_smith_or_from_the_shop() -> None:
    # 250 Zeny for 2 points, or 20,000 for 40.
    assert not refining.is_dearer(250, 2, 20_000, 40)
    assert refining.is_dearer(30_000, 7, 20_000, 40)
    assert refining.is_dearer(1, 0, 20_000, 40)


def test_the_table() -> None:
    assert REFINERS["prontera"] == "prt_in 63 60" and DEALERS["prontera"].place == "prt_in 63 69"
    assert DEALERS["prontera"].goods == {PHRACON: 200, EMVERETARCON: 1_000}
    assert set(DEALERS) == set(REFINERS)
    assert EXCHANGES[ELUNIUM][0].needs == {757: 5} and EXCHANGES[ELUNIUM][0].zeny == 0
    assert LATER in SECOND and not FIXED & SECOND
    # The gear of the Eden Group.
    assert {2560, 15009} <= FIXED and not refining.steps_of(2560)
