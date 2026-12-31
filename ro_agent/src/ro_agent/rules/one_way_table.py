"""From where one can walk home to Prontera, and from where not (tables/one_way.json). Only portals count that cost
nothing."""

from __future__ import annotations

from collections.abc import Mapping

from ro_agent.rules.tables import read

_TABLE = read("one_way")

# Maps from where no way that is free leads to Prontera.
ONE_WAY: frozenset[str] = frozenset(_TABLE["one_way"])
# From these one can walk to where the money for the way home is earned (ro_agent/routes: castaway).
NEAR_MOROCC: frozenset[str] = frozenset(_TABLE["near_morocc"])
# More than 8 portals away from Prontera (LONG in the generator): a quarter of an hour on foot, and more.
LONG_WALK: frozenset[str] = frozenset(_TABLE["long_walk"])
# Where the portals of each map lead to, whatever lies between them.
PORTALS: Mapping[str, tuple[str, ...]] = {name: tuple(to) for name, to in _TABLE["portals"].items()}
