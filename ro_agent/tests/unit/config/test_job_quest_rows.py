"""Nothing of what the generator writes about a job quest is lost on the way in. Seen live: a key that nobody had read
ended a trial with a KeyError, among monsters."""

import json
from pathlib import Path
from typing import Any

from ro_agent.config import job_quests

PRESETS = Path(__file__).parents[3] / "presets" / "job_quests.json"
# Which test of several it belongs to: the test world asks for that.
FOR_OTHERS = {"order"}


class Watched(dict[str, Any]):
    def __init__(self, row: dict[str, Any]) -> None:
        super().__init__(row)
        self.read: set[str] = set()

    def get(self, key: str, default: Any = None) -> Any:
        self.read.add(key)
        return super().get(key, default)

    def __getitem__(self, key: str) -> Any:
        self.read.add(key)
        return super().__getitem__(key)

    def __contains__(self, key: object) -> bool:
        self.read.add(str(key))
        return super().__contains__(key)


def test_every_key_of_a_step_is_read() -> None:
    missed: dict[str, set[str]] = {}
    for job in json.loads(PRESETS.read_text(encoding="utf-8"))["jobs"]:
        for step in job["steps"]:
            row = Watched(step)
            job_quests._step(row)
            if left := set(row) - row.read - FOR_OTHERS:
                missed.setdefault(str(job.get("name")), set()).update(left)
    assert missed == {}
