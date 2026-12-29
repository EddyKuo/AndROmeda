"""One way to put something aside and try it again later (behavior.rests)."""

from __future__ import annotations

from ro_agent.behavior.rests import LATER, Rest, Rests


def test_it_waits_for_a_time_and_for_a_level() -> None:
    rests: Rests[str] = Rests()
    assert not rests.why_not("甲", 0, 1)
    rests.put_off("甲", until_ms=100)
    assert rests.why_not("甲", 99, 1) == LATER and not rests.why_not("甲", 100, 1)
    rests.put_off("甲", level=12, why="太難")
    assert rests.why_not("甲", 100, 11) == "太難" and not rests.why_not("甲", 100, 12)
    assert rests.why_not("甲", 99, 12), "what was said before still holds"
    assert not rests.why_not("甲", 100), "nobody has asked for the level"
    assert (rests.ends(), rests.levels(), rests.levels(above=12)) == ({"甲": 100}, {"甲": 12}, {})


def test_it_counts_how_often() -> None:
    rests: Rests[str] = Rests()
    assert [rests.once_more("甲") for _ in range(3)] == [1, 2, 3]
    assert not rests.why_not("甲", 0, 1)
    rests.put_off("甲", until_ms=5)
    assert rests.about("甲") == Rest(until_ms=5, times=3)
    rests.clear("甲")
    assert rests.about("甲") == Rest() and rests.once_more("甲") == 1
