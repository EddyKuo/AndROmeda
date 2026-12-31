"""The items that no storage takes (tables/unstorable.json)."""

from __future__ import annotations

from ro_agent.rules.tables import read

# Item ids.
UNSTORABLE: frozenset[int] = frozenset(read("unstorable")["items"])
