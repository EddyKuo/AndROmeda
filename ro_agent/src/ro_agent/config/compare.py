"""Where the running game and the tables that come with the program mean different things by one name.

The game is right. The difference is told because ``--validate`` and the mock went by the tables.
"""

from __future__ import annotations

from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.profile import Catalog, LoadedProfile, Resolved
from ro_agent.config.resolver import DOMAIN_LABELS, look_up

MOST_NAMES = 8


def name_differences(profile: LoadedProfile, tables: Catalog | None = None) -> tuple[str, ...]:
    """``profile`` was loaded with the names of the game. What the tables do not cover is no difference."""
    entries = profile.names.entries
    known, _ = look_up(tables if tables is not None else JsonCatalog.demo(), entries)
    found: dict[str, list[str]] = {}
    for (domain, ref), game in entries.items():
        ours = known[(domain, ref)]
        if game.status != "resolved" or ours.status != "resolved" or not _ids(game) or _ids(game) == _ids(ours):
            continue
        # A map has no number in the game: its key is its name.
        found.setdefault(DOMAIN_LABELS.get(domain, domain), []).append(f"「{profile.names.label(domain, ref)}」")
    # One line for each kind: the numbers say nothing to a player, and there were sixteen lines at each start.
    return tuple(
        f"{len(names)} 個{kind}名稱，遊戲裡指的和程式附的表不一樣，照遊戲的做：{''.join(names[:MOST_NAMES])}"
        f"{'等' if len(names) > MOST_NAMES else ''}"
        for kind, names in found.items()
    )


def _ids(answer: Resolved) -> frozenset[int]:
    return frozenset(answer.ids or (() if answer.id is None else (answer.id,)))
