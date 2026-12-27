"""Names for the FakeHost: what the shipped tables say, as the game would answer (266 §8)."""

from __future__ import annotations

from typing import Any

from ro_agent.config.catalog import JsonCatalog


class DemoNames:
    """In place of ``FakeHost.names``. ``other``: where the game knows better than the tables."""

    def __init__(self, other: dict[tuple[str, int | str], dict[str, Any]] | None = None) -> None:
        self._demo, self._other = JsonCatalog.demo(), other or {}

    def get(self, asked: tuple[str, int | str], default: object) -> dict[str, Any]:
        if asked in self._other:
            return self._other[asked]
        found = self._demo.resolve(asked[0], [asked[1]])[0]
        answer: dict[str, Any] = {"status": found.status if found.status != "unsupported" else "not_found"}
        if found.id is not None:
            answer |= {"id": found.id, "name": found.name}
        if found.ids:
            answer["candidates"], answer["ids"] = list(found.candidates), list(found.ids)
        return answer
