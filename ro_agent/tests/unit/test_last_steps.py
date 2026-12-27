"""Nobody is spoken to while the last steps of a broken off journey are still being walked."""

from __future__ import annotations

from types import SimpleNamespace
from typing import cast

import pytest

from ro_agent.behavior import planner
from ro_agent.behavior.situation import Hold, Situation
from ro_agent.engine.types import ActionKind, Intent


@pytest.mark.parametrize(
    ("kind", "broke_off_ms", "moved_ms", "waits"),
    [
        (ActionKind.DIALOG_TALK, 9_500, 9_900, True),
        (ActionKind.DIALOG_TALK, 9_500, 9_400, False),
        (ActionKind.DIALOG_TALK, None, 9_900, False),
        (ActionKind.DIALOG_TALK, 5_000, 9_900, False),
        (ActionKind.ATTACK, 9_500, 9_900, False),
    ],
)
def test_the_talk_waits_until_we_stand(kind: ActionKind, broke_off_ms: int | None, moved_ms: int, waits: bool) -> None:
    town = SimpleNamespace(broke_off_ms=broke_off_ms, moved_ms=moved_ms)
    s = SimpleNamespace(now=10_000, memory=SimpleNamespace(town=town), waiting=lambda *kinds: None)
    out = object.__new__(Intent)
    object.__setattr__(out, "kind", kind)
    object.__setattr__(out, "label", "轉職")
    assert isinstance(planner._journey_first(cast(Situation, s), out), Hold) is waits
