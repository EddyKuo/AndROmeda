"""Where the running game and the tables that come with the program mean different things by one name.

The game is right. The difference is told because ``--validate`` and the mock went by the tables.
"""

from __future__ import annotations

from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.profile import Catalog, LoadedProfile, Resolved
from ro_agent.config.resolver import DOMAIN_LABELS, look_up


def name_differences(profile: LoadedProfile, tables: Catalog | None = None) -> tuple[str, ...]:
    """``profile`` was loaded with the names of the game. What the tables do not cover is no difference."""
    entries = profile.names.entries
    known, _ = look_up(tables if tables is not None else JsonCatalog.demo(), entries)
    found = []
    for (domain, ref), game in entries.items():
        ours = known[(domain, ref)]
        if game.status != "resolved" or ours.status != "resolved" or not _ids(game) or _ids(game) == _ids(ours):
            continue
        # A map has no number in the game: its key is its name.
        kind = DOMAIN_LABELS.get(domain, domain)
        found.append(f"{kind}「{ref}」在遊戲裡是 {_numbers(game)}，隨附的表是 {_numbers(ours)}，以遊戲為準")
    return tuple(found)


def _ids(answer: Resolved) -> frozenset[int]:
    return frozenset(answer.ids or (() if answer.id is None else (answer.id,)))


def _numbers(answer: Resolved) -> str:
    return "、".join(f"#{number}" for number in sorted(_ids(answer)))
