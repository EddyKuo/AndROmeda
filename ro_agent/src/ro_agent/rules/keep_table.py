"""What is stored and what is sold, in groups that a plan can name (tables/keep.json, made from loot/groups.yaml)."""

from __future__ import annotations

from collections.abc import Mapping

from ro_agent.rules.tables import read

_TABLE = read("keep")

# Group, as a plan names it with an @ before it, to item id to how many are worth keeping when it is stored (0: all).
# An item is in one group only. Cards are in none.
GROUPS: Mapping[str, Mapping[int, int]] = {
    name: {int(item): most for item, most in items.items()} for name, items in _TABLE["groups"].items()
}
# What it is, and why it is kept or sold.
ABOUT: Mapping[str, str] = _TABLE["about"]
# What becomes of them when the plan says nothing.
STORE: tuple[str, ...] = tuple(_TABLE["store"])
SELL: tuple[str, ...] = tuple(_TABLE["sell"])
