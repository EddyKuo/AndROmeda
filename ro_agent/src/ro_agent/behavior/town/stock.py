"""What is to be owned in the end (``goal.zeny``, ``goal.stock``): how much of it is there, and which things are kept.

Unlike ``goal.collect_items`` it does not matter where it came from or in which run: what counts is what is there.
"""

from __future__ import annotations

from collections.abc import Mapping

from ro_agent.behavior.situation import Situation
from ro_agent.config.profile import LoadedProfile
from ro_agent.config.values import Ref
from ro_agent.engine.types import Frame
from ro_agent.rules import plant_table
from ro_agent.rules.names import is_any, is_one


def is_wanted(s: Situation, item_id: int) -> bool:
    """To be picked up, stored and never sold. A name that could not be looked up may be this very thing."""
    refs = [ref for ref, amount in s.config.goal.stock.items() if amount > 0]
    return bool(refs) and is_any(s.profile.names, "item", refs, item_id) is not False


def owned(s: Situation, ref: Ref) -> int:
    """In the bag, in the cart, and in the storage as it was when it was last open in this run."""
    return _held(ref, s.frame, s.profile, s.memory.town.stored)


def _held(ref: Ref, frame: Frame, profile: LoadedProfile, stored: Mapping[int, int]) -> int:
    held = [(item.item_id, item.amount) for item in (*frame.bag, *(frame.cart or ()))]
    held += stored.items()
    return sum(amount for item_id, amount in held if is_one(profile.names, "item", ref, item_id))


def plants(frame: Frame, profile: LoadedProfile, stored: Mapping[int, int]) -> frozenset[int]:
    """The kinds of plants that drop what is still missing. Each takes its seven to twenty blows, so one whose herb is
    there already is not worth them."""
    goal = profile.settings.config.goal.stock
    missing = [ref for ref, amount in goal.items() if _held(ref, frame, profile, stored) < amount]
    if not missing:
        return frozenset()
    return frozenset(
        plant
        for plant, items in plant_table.DROPS.items()
        if any(is_any(profile.names, "item", missing, item) for item in items)
    )


def zeny(s: Situation) -> int:
    """In the purse and in the bank. What the bank has is known once it was asked, or when we paid it in ourselves."""
    bank = s.memory.town.bank.ours if s.me.bank is None else s.me.bank
    return (s.me.zeny or 0) + bank


def over_the_goal(s: Situation) -> int | None:
    """What may still be spent once there is as much as wanted. None: that is not so yet, or no such goal."""
    goal = s.config.goal.zeny
    return zeny(s) - goal if 0 < goal <= zeny(s) else None


def reached(s: Situation) -> str | None:
    goal, money = s.config.goal, zeny(s)
    if 0 < goal.zeny <= money:
        return f"擁有 {money:,} Zeny"
    wanted = {ref: amount for ref, amount in goal.stock.items() if amount > 0}
    if wanted and all(owned(s, ref) >= amount for ref, amount in wanted.items()):
        return "持有 " + "、".join(f"{s.label('item', ref)} {amount}" for ref, amount in wanted.items())
    return None


def progress(s: Situation) -> str | None:
    """How far it is, for people. None: no such goal."""
    goal = s.config.goal
    parts = [f"Zeny {zeny(s):,}／{goal.zeny:,}"] if goal.zeny else []
    parts += [f"{s.label('item', ref)} {owned(s, ref)}／{amount}" for ref, amount in goal.stock.items() if amount > 0]
    return "、".join(parts) or None
