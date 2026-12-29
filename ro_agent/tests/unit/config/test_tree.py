"""Looking into a tree of settings, and changing it."""

from __future__ import annotations

from ro_agent.config.tree import Scalar, chapter, find, items_of, plain, to_data, tree_of, with_entry, without
from ro_agent.engine.types import SourceRef

HERE, THERE = SourceRef("a.yaml", 3), SourceRef("b.yaml", 7)


def test_what_is_not_there_is_empty() -> None:
    tree = tree_of({"a": {"b": [1, {"c": 2}], "d": None}, 501: "x"}, HERE)
    inner = find(tree, ("a", "b", 1, "c"))
    assert inner is not None and plain(inner.value) == 2 and inner.at == HERE
    assert find(tree, ("a", "b", 2, "c")) is None and find(tree, ("a", "d", "c")) is None and find(tree, ("e",)) is None
    assert to_data(chapter(tree, "a")) == {"b": [1, {"c": 2}], "d": None}
    assert to_data(chapter(tree, 501)) == to_data(chapter(tree, "e")) == {} and chapter(tree, "e").at == HERE
    assert len(items_of(chapter(tree, "a"), "b")) == 2 and items_of(tree, "a") == items_of(tree, "e") == []
    assert plain(tree) is None


def test_a_change_makes_a_new_tree() -> None:
    tree = tree_of({"a": 1, "b": 2}, HERE)
    changed = with_entry(with_entry(tree, "a", Scalar(5, THERE)), "c", Scalar(6, THERE))
    assert to_data(changed) == {"a": 5, "b": 2, "c": 6} and to_data(without(changed, "a", "c")) == {"b": 2}
    assert to_data(tree) == {"a": 1, "b": 2}
    # The line that the player knows it from.
    assert [changed.entries[name].at for name in ("a", "c")] == [HERE, THERE]
