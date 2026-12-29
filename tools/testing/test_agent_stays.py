"""Self-test of agent_stays.py and of what fit_agent_grounds.py keeps of it: what counts as a stay on a map.

usage: python tools/testing/test_agent_stays.py
"""

from __future__ import annotations

import json
import os
import sys
import tempfile
import unittest
from pathlib import Path
from typing import Any
from unittest import mock

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import agent_stays

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "datagen"))
try:
    import fit_agent_grounds as fit
except ImportError:  # no PyYAML
    fit = None  # type: ignore[assignment]

OTTER = 1323


class Hunt:
    """A recording, a frame each second."""

    def __init__(self) -> None:
        self.watch, self.now = agent_stays.Watch("run", "20261229-040000"), 1_000
        self.watch.profile({"snapshot": {"name": "全自動＠弓箭單人練功4", "settings": {"config": {"build": "自動"}}}})
        me = {"map": "cmd_fild04", "job_id": 11, "base_level": 80, "job_level": 50, "hp": 4000, "max_hp": 4000}
        otter = {"key": "m1", "kind": "monster", "class_id": OTTER}
        self.frame(self=me | {"alive": True, "stats": {"dex": [80, 10, 2]}}, units=[otter])

    def frame(self, seconds: int = 1, /, **changed: Any) -> None:
        for _ in range(seconds):
            self.now += 1_000
            self.watch.frame({"now_ms": self.now, **changed})

    def kills(self, count: int) -> None:
        for _ in range(count):
            self.frame(events=[{"type": "DamageObserved", "data": {"source": "self", "target": "m1", "amount": 9}}])
            self.frame(4, events=[])
            self.frame(events=[{"type": "Death", "key": "m1", "data": {"by": "self"}}])

    def stays(self) -> list[agent_stays.Stay]:
        self.watch.finish()
        return self.watch.done


class Stays(unittest.TestCase):
    def test_it_knows_how_many_were_still_after_us_when_we_got_away(self) -> None:
        for away in ({"map": "pay_fild08"}, {"cell": [150, 20]}, {"alive": False}):
            with self.subTest(away):
                hunt = Hunt()
                hunt.frame(self={"cell": [20, 20]})
                hunt.kills(1)
                hunt.frame(self={"cell": [22, 21]}, units={"set": [{"key": "m1", "attacking_us": True}]})
                hunt.frame(self=away)
                hunt.frame(30, self={"map": "prontera"}, units=[])
                other = {"key": "m2", "kind": "monster", "class_id": OTTER}
                hunt.frame(self={"map": "pay_fild08", "alive": True}, units=[other])
                hunt.frame(events=[{"type": "DamageObserved", "data": {"source": "self", "target": "m2", "amount": 9}}])
                first, *_, last = hunt.stays()
                self.assertEqual((first.behind, last.behind), (0, 1))
                self.assertGreater(last.begun_s, first.begun_s + 30)

    def test_it_begins_with_the_first_blow_and_ends_with_the_map(self) -> None:
        hunt = Hunt()
        hunt.frame(100)
        hunt.kills(3)
        hunt.frame(self={"map": "prontera"})
        hunt.frame(100)
        (stay,) = hunt.stays()
        self.assertEqual((stay.map, stay.kills, stay.level), ("cmd_fild04", {OTTER: 3}, 80))
        self.assertLess(stay.seconds, 20)

    def test_only_what_goes_counts_as_lost(self) -> None:
        hunt = Hunt()
        hunt.kills(1)
        for hp in (3500, 3900, 3000):
            hunt.frame(self={"hp": hp})
        hunt.frame(self={"hp": 0, "alive": False})
        (stay,) = hunt.stays()
        self.assertEqual((stay.lost, stay.deaths, stay.lowest), (500 + 900 + 3000, 1, 0.0))

    def test_time_without_data_is_no_hunting(self) -> None:
        hunt = Hunt()
        hunt.kills(1)
        hunt.now += 600_000
        hunt.kills(1)
        self.assertLess(hunt.stays()[0].seconds, 20)


@unittest.skipIf(fit is None, "needs PyYAML")
class Kept(unittest.TestCase):
    def kept(self, before: str, *, crowd: int = 0, **how: Any) -> list[dict[str, Any]]:
        hunt = Hunt()
        hunt.kills(12)
        if crowd:
            hunt.frame(units=[{"key": f"m{n}", "class_id": OTTER, "attacking_us": True} for n in range(crowd)])
            hunt.frame(self={"map": "prontera"}, units=[])
            hunt.frame(self={"map": "cmd_fild04"}, units=[{"key": "m1", "kind": "monster", "class_id": OTTER}])
            hunt.kills(12)
        with tempfile.TemporaryDirectory() as folder:
            new, kept = Path(folder) / "new.jsonl", Path(folder) / "kept.jsonl"
            rows = [agent_stays.asdict(stay) for stay in hunt.stays()]
            new.write_text("".join(json.dumps(row) + "\n" for row in rows), encoding="utf-8")
            kept.write_text(before, encoding="utf-8")
            with mock.patch.object(fit, "KEPT", kept):
                fit.take([new], **how)
            return [json.loads(line) for line in kept.read_text(encoding="utf-8").splitlines()]

    def test_new_ones_take_the_place_of_the_old_ones_or_are_added(self) -> None:
        old = '{"map":"pay_dun00"}\n'
        self.assertEqual([row["map"] for row in self.kept(old)], ["cmd_fild04"])
        self.assertEqual({row["map"] for row in self.kept(old, more=True)}, {"cmd_fild04", "pay_dun00"})

    def test_what_came_after_many_were_left_behind_is_a_row_of_its_own(self) -> None:
        self.assertEqual([row.get("fresh") for row in self.kept("", crowd=2)], [1])
        self.assertEqual({row.get("fresh"): sum(row["kills"].values()) for row in self.kept("", crowd=3)}, {1: 12, None: 12})

    def test_the_state_of_the_server_is_noted(self) -> None:
        self.assertNotIn("mobs", self.kept("")[0])
        for many in (1, 3):
            self.assertEqual(self.kept("", mobs=many)[0]["mobs"], many)


if __name__ == "__main__":
    unittest.main()
