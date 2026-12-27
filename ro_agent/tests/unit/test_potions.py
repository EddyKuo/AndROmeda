"""Which potions to buy (rules.potions)."""

from __future__ import annotations

import pytest

from ro_agent.rules.potions import ENOUGH, FEW, KINDS, Drinker, choose

PRICES = {501: 10, 502: 50, 503: 180, 504: 1_200, 11621: 800, 11622: 1_200, 11623: 1_500}


def buy(who: Drinker, zeny: int, room: int = 6_000, have: dict[int, int] | None = None) -> dict[int, int]:
    return choose(who, PRICES, have or {}, room=room, zeny=zeny * 3 // 10, wealth=zeny)


def test_the_poor_buy_what_is_cheap_and_the_rich_what_is_light() -> None:
    who = Drinker(1_600, 68, 8)
    assert set(buy(who, 3_000)) == {501}
    rich = buy(who, 500_000)
    assert 11622 in rich and who.holds(rich) >= ENOUGH * who.max_hp * 0.95
    assert who.holds(rich) > 3 * who.holds(buy(who, 3_000))


def test_the_strong_ones_need_the_level() -> None:
    assert not {11621, 11622, 11623} & set(buy(Drinker(1_600, 59, 8), 5_000_000))


@pytest.mark.parametrize("zeny", [0, 40, 500, 8_000, 90_000, 4_000_000])
@pytest.mark.parametrize("room", [0, 60, 900, 6_000])
@pytest.mark.parametrize("hp", [60, 900, 14_000])
def test_never_more_than_can_be_paid_and_carried(zeny: int, room: int, hp: int) -> None:
    more = buy(Drinker(hp, 90, 20), zeny, room)
    assert sum(PRICES[i] * n for i, n in more.items()) <= zeny * 3 // 10
    assert sum(KINDS[i].weight * n for i, n in more.items()) <= room
    assert len(more) <= 2 and all(n > 0 for n in more.values())
    if zeny * 3 // 10 >= PRICES[501] * FEW and room >= 900:
        assert more


def test_what_is_in_the_bag_counts() -> None:
    who = Drinker(400, 30)
    assert buy(who, 10_000, have={501: 200}) == {}
    assert who.holds(buy(who, 10_000, have={501: 100})) < who.holds(buy(who, 10_000))


def test_vit_and_the_skill_make_them_heal_more() -> None:
    assert Drinker(10_000, 90, 50, 5).gets(501) == pytest.approx(55 * 2.5)
    assert Drinker(200, 90).gets(11623) == 100, "no more than is missing"


def test_the_poor_of_a_high_level_take_many_of_a_weaker_kind() -> None:
    who = Drinker(8_855, 99, 2, 10)
    more = choose(who, PRICES, {}, room=14_000, zeny=2_500, wealth=5_000)
    assert who.holds(more) > who.max_hp, more
    rich = choose(who, PRICES, {}, room=6_000, zeny=22_000, wealth=45_000)
    assert who.holds(rich) > 5 * who.max_hp, "not the cheap and heavy ones only"
