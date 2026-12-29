from __future__ import annotations

from collections.abc import Sequence

import pytest
from settings_folders import PRESETS

from ro_agent.config import compare
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.compare import name_differences
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.profile import Resolved
from ro_agent.config.values import Ref


class Game:
    """The names as the game has them: like the tables but for two."""

    version = "game-7"

    def __init__(self, demo: JsonCatalog) -> None:
        self._demo = demo

    def resolve(self, domain: str, refs: Sequence[Ref]) -> list[Resolved]:
        return [self._one(domain, ref, r) for ref, r in zip(refs, self._demo.resolve(domain, refs), strict=True)]

    def _one(self, domain: str, ref: Ref, answer: Resolved) -> Resolved:
        if (domain, ref) == ("item", "白色藥水"):
            return Resolved("resolved", 11503, "白色藥水")
        if (domain, ref) == ("monster", "巴風特"):
            return Resolved("ambiguous", ids=(1039, 9999), candidates=("a", "b"))
        return answer


def test_the_game_is_right_and_the_difference_is_told(demo: JsonCatalog) -> None:
    game = FileProfileLoader(PRESETS, None, Game(demo)).load("bow_ranged")
    assert game.names.catalog_version == "game-7"
    assert game.names.id("item", "白色藥水") == 11503
    told = name_differences(game, demo)
    assert sorted(told) == [
        "1 個怪物名稱，遊戲裡指的和程式附的表不一樣，照遊戲的做：「巴風特」",
        "1 個物品名稱，遊戲裡指的和程式附的表不一樣，照遊戲的做：「白色藥水」",
    ]


def test_the_same_names_make_no_difference(demo: JsonCatalog) -> None:
    assert name_differences(FileProfileLoader(PRESETS, None, demo).load("bow_ranged")) == ()


def test_many_names_are_counted_and_only_some_told(demo: JsonCatalog, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(compare, "MOST_NAMES", 0)
    game = FileProfileLoader(PRESETS, None, Game(demo)).load("bow_ranged")
    assert all(line.startswith("1 個") and line.endswith("照遊戲的做：等") for line in name_differences(game, demo))
