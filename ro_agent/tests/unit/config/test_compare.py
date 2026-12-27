from __future__ import annotations

from collections.abc import Sequence

from settings_folders import PRESETS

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
    assert [text.split("，")[0] for text in sorted(told)] == [
        "怪物「巴風特」在遊戲裡是 #1039、#9999",
        "物品「白色藥水」在遊戲裡是 #11503",
    ]
    assert all("以遊戲為準" in text for text in told)


def test_the_same_names_make_no_difference(demo: JsonCatalog) -> None:
    assert name_differences(FileProfileLoader(PRESETS, None, demo).load("bow_ranged")) == ()
