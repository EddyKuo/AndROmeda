"""Self-test of agent_stalls.py: what counts as standing still, and what does not.

usage: python tools/testing/test_agent_stalls.py
"""

from __future__ import annotations

import os
import sys
import unittest
from typing import Any

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import agent_stalls


class Run:
    """A recording, a frame each half second."""

    def __init__(self) -> None:
        self.watch = agent_stalls.Watch("run", "file")
        self.now = 1_000
        self.watch.feed({"type": "state", "state": "running"})
        self.frame(self={"map": "prontera", "cell": [100, 100], "hp": 50, "sp": 50}, scene="map", ready=True)

    def frame(self, /, **changed: Any) -> None:
        frame = {"now_ms": self.now, "observed_ms": self.now, **changed}
        self.watch.feed({"type": "changes", "frame": frame})

    def go_on(self, seconds: float, says: str = "等待", **changed: Any) -> None:
        self.watch.feed({"type": "decision", "decision": {"reason": says}})
        for _ in range(int(seconds * 2)):
            self.now += 500
            self.frame(**changed)

    def walk(self, *cells: tuple[int, int]) -> None:
        for cell in cells:
            self.now += 500
            self.frame(self={"cell": list(cell)})

    def end(self) -> list[agent_stalls.Stretch]:
        self.watch.feed({"type": "state", "state": "paused"})
        return self.watch.found


class Stalls(unittest.TestCase):
    def test_standing_still_is_found_with_its_reason(self) -> None:
        run = Run()
        run.go_on(20, "到不了 prontera；15 秒後再試")
        (found,) = run.end()
        self.assertEqual((found.seconds, found.map, found.cell, found.right), (20.0, "prontera", (100, 100), ""))
        self.assertEqual(found.cause, "到不了 prontera；# 秒後再試")

    def test_who_does_something_does_not_stand_still(self) -> None:
        run = Run()
        for x in range(8):
            run.go_on(3)
            run.walk((101 + 8 * x, 100))
        for kind in ("DamageObserved", "SkillUsed"):
            run.go_on(3)
            run.now += 500
            run.frame(events=[{"type": kind, "data": {"source": "self"}}])
        run.go_on(3)
        run.watch.feed({"type": "submitted", "intent": {"kind": "shop_buy"}})
        run.go_on(3)
        self.assertEqual(run.end(), [])

    def test_a_refused_walk_is_no_sign_of_life(self) -> None:
        run = Run()
        for _ in range(5):
            run.go_on(2)
            run.watch.feed({"type": "submitted", "intent": {"kind": "navigate"}})
        (found,) = run.end()
        self.assertEqual((found.seconds, found.sent), (10.0, {"navigate": 5}))

    def test_time_without_data_is_left_out(self) -> None:
        run = Run()
        run.go_on(3)
        run.now += 30_000
        run.go_on(3)
        self.assertEqual(run.watch.lost_ms, 30_500)
        self.assertEqual([found.seconds for found in run.end()], [5.5])

    def test_a_rest_is_right_as_long_as_it_brings_something(self) -> None:
        run = Run()
        run.go_on(10, "坐下休息中")
        run.frame(self={"hp": 60})
        run.go_on(10, "坐下休息中")
        self.assertEqual([found.right for found in run.end()], ["休息"])
        other = Run()
        other.go_on(20, "坐下休息中")
        self.assertEqual([found.right for found in other.end()], [""])

    def test_a_countdown_is_one_reason(self) -> None:
        run = Run()
        for left in range(20, 0, -1):
            run.go_on(1, f"NPC要我們等 {left} 秒")
        run.go_on(4, "等NPC反應")
        (found,) = run.end()
        self.assertEqual((found.cause, found.right), ("NPC要我們等 # 秒", "任務規定的等待"))

    def test_to_and_fro_is_pacing(self) -> None:
        run = Run()
        for _ in range(20):
            run.walk((102, 100), (104, 100), (102, 100), (100, 100))
        (found,) = run.end()
        self.assertEqual((found.kind, found.seconds), ("pacing", 40.0))


if __name__ == "__main__":
    unittest.main()
