"""The arrow that belongs to the bow in our hand: with the two together every shot hits half as hard again
(rules/arrow_table.PAIRS). It is shot before what the settings name, for the element of an arrow only helps the weapon,
and what this adds helps all of the blow. Where there are only ghosts the settings' own come first.

One dealer in the whole country has these arrows: behavior/town/far_arrows.py fetches them.
"""

from __future__ import annotations

from collections.abc import Sequence

from ro_agent.behavior.situation import Situation
from ro_agent.config.values import Ref
from ro_agent.rules.arrow_table import ARROWS, GHOSTS, PAIRS
from ro_agent.rules.names import id_of, map_key

# A list of ammunition that is the player's own stays as it is.
OURS = "presets/"


def _pair(s: Situation) -> tuple[int, int] | None:
    if "bag" in s.frame.unread or not s.config.combat.auto_ammo:
        return None
    source = s.where("combat", "auto_ammo")
    if source is not None and not source.file.startswith(OURS):
        return None
    return next((PAIRS[b.item_id] for b in s.frame.bag if b.equipped and b.item_id in PAIRS), None)


def belongs(s: Situation) -> int | None:
    """The arrow of the bow that we shoot with. None: it has none, or the player has written what is to be shot."""
    pair = _pair(s)
    return None if pair is None else pair[0]


def more(s: Situation) -> int:
    """By how many per cent the two hit harder."""
    pair = _pair(s)
    return 0 if pair is None else pair[1]


def refs(s: Situation) -> Sequence[Ref]:
    """What is shot, the first that we have in front."""
    listed = s.config.combat.auto_ammo
    pair = belongs(s)
    if pair is None:
        return listed
    others = [ref for ref in listed if id_of(s.profile.names, "item", ref) != pair]
    return [*others, pair] if map_key(s.me.map) in GHOSTS else [pair, *others]


def arrows(s: Situation) -> list[int]:
    """The arrows among them. Empty: we do not shoot any."""
    ids = (id_of(s.profile.names, "item", ref) for ref in refs(s))
    return [item_id for item_id in ids if item_id in ARROWS and item_id is not None]
