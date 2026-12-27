"""Self-test of agent_trips.py: what counts as a visit to town, and what the purse says of a hunt.

usage: python tools/testing/test_agent_trips.py
"""

from __future__ import annotations

import os
import sys
import unittest
from typing import Any

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import agent_trips

BLOW = {"type": "DamageObserved", "data": {"source": "self"}}


class Hunt:
    """A recording, a frame each second."""

    def __init__(self) -> None:
        self.watch, self.now = agent_trips.Watch("run", "file"), 1_000
        self.frame(
            self={"map": "pay_dun00", "max_weight": 1000, "weight": 400, "zeny": 500, "alive": True, "base_level": 45}
        )

    def frame(self, seconds: int = 1, /, **changed: Any) -> None:
        for _ in range(seconds):
            self.now += 1_000
            self.watch.feed({"type": "changes", "frame": {"now_ms": self.now, **changed}})

    def says(self, reason: str) -> None:
        self.watch.feed({"type": "decision", "decision": {"reason": reason}})


class Trips(unittest.TestCase):
    def test_a_visit_goes_from_the_last_blow_before_a_shop_to_the_first_one_after(self) -> None:
        hunt = Hunt()
        hunt.frame(60, events=[BLOW])
        hunt.frame(self={"weight": 690})
        hunt.frame(events=[BLOW])
        hunt.says("準備回城：負重 69%，已達回城門檻 69%")
        hunt.frame(20)
        hunt.frame(5, shop={"open": True})
        potion = {"index": 1, "amount": 10, "unit_weight": 10, "category": "healing"}
        hunt.frame(self={"weight": 300, "zeny": 2_500}, bag={"gone": [], "set": [potion]})
        hunt.frame(self={"zeny": 2_200})
        self.assertEqual(hunt.watch.visits, [])
        hunt.frame(events=[BLOW])
        (visit,) = hunt.watch.visits
        self.assertEqual((visit.why, visit.left_pct, visit.back_pct), ("負重 69%，已達回城門檻 69%", 69.0, 30.0))
        self.assertEqual((visit.hunted_s, visit.away_s, visit.back), (62.0, 28.0, {"healing": 10.0}))
        whole = hunt.watch.whole
        self.assertEqual((whole.earned, whole.spent, whole.zeny, whole.level), (2_000, 300, 2_200, 45))

    def test_a_pause_without_a_shop_is_no_visit(self) -> None:
        hunt = Hunt()
        hunt.frame(5, events=[BLOW])
        hunt.frame(50)
        hunt.frame(events=[BLOW])
        self.assertEqual(hunt.watch.visits, [])

    def test_the_recordings_of_a_character_are_added_up(self) -> None:
        first = agent_trips.Run("a", 1800, 10, 1, 900, 100, 800, 45, "pay_dun00")
        # Given 50,000 Zeny between the two: that was not earned.
        second = agent_trips.Run("a", 1800, 20, 0, 200, 0, 51_000, 46, "")
        (both,) = agent_trips.together([first, second])
        self.assertEqual(
            (both.seconds, both.kills, both.deaths, both.zeny, both.ground), (3600, 30, 1, 51_000, "pay_dun00")
        )
        self.assertIn("30 monsters/h, 1 deaths, +1,100 -100 z = +1,000 z/h", agent_trips.purse(both))


if __name__ == "__main__":
    unittest.main()
