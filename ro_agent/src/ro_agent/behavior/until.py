"""How long what is remembered lives. Every field of a memory says it: ``field(default=None, metadata=until("map"))``.

The word is what ends it at the latest. Much goes earlier by itself: a time is over, a monster is out of sight. So a new
field needs one decision, which event makes it untrue, and no list elsewhere to be written into: ``forget`` goes by the
word.

- ``frame``: what the last frame showed. The next one replaces it, and nothing has to forget it.
- ``landing``: we stand elsewhere, on the same map too. Who is near, and what we were doing to them.
- ``map``: another map or another login. What is true of the whole map.
- ``pause``: the run stands still, or goes on with other settings. What waits for something, and what was asked for.
- ``settings``: it goes on with other settings. What was reckoned by the old ones.
- ``fall``: we die. What was to be done after the death before.
- ``falls``: the run pauses because we died too often.
- ``trip``: the next trip to town begins, or this one is over.
- ``step``: the quest goes on to its next step.
- ``quest``: the quest is over, or is given up.
- ``stop``: the player has pressed stop, and may move things by hand now. Whoever starts again wants to see it tried.
- ``part``: we begin or cease to train with the party, or take another part in it.
- ``party``: the settings know no party with us any more.
- ``life``: we are born again, at Base 1.
- ``character``: somebody else is played. What was used and when, what we have learned about a monster or a skill.
- ``parts``: a memory in the memory; each of its fields says it for itself.
- ``itself``: no one word is true of it. Whoever clears it says when.
"""

from __future__ import annotations

from dataclasses import MISSING, Field, fields
from typing import TYPE_CHECKING, Any, Literal

if TYPE_CHECKING:
    from _typeshed import DataclassInstance

type Mark = Literal[
    "frame",
    "landing",
    "map",
    "pause",
    "settings",
    "fall",
    "falls",
    "trip",
    "step",
    "quest",
    "stop",
    "part",
    "party",
    "life",
    "character",
    "parts",
    "itself",
]


def until(*marks: Mark) -> dict[str, frozenset[Mark]]:
    """More than one: whichever comes first."""
    return {"until": frozenset(marks)}


# What ends with it, itself included.
ENDS: dict[Mark, frozenset[Mark]] = {
    "landing": frozenset({"landing"}),
    "map": frozenset({"landing", "map"}),
    "pause": frozenset({"landing", "map", "pause"}),
    "settings": frozenset({"landing", "map", "pause", "settings"}),
    "fall": frozenset({"landing", "map", "fall"}),
    "falls": frozenset({"landing", "map", "pause", "falls"}),
    "trip": frozenset({"trip"}),
    "step": frozenset({"step"}),
    "stop": frozenset({"landing", "map", "pause", "step", "quest", "stop"}),
    "part": frozenset({"part"}),
    "party": frozenset({"part", "party"}),
    "life": frozenset({"life"}),
}


def forget(memory: DataclassInstance, event: Mark) -> None:
    """Whatever ends with this event is as it was in the beginning."""
    over = ENDS[event]
    for each in fields(memory):
        marks = each.metadata["until"]
        if "parts" in marks:
            forget(getattr(memory, each.name), event)
        elif marks & over:
            setattr(memory, each.name, _beginning(each))


def _beginning(each: Field[Any]) -> Any:
    return each.default if each.default_factory is MISSING else each.default_factory()
