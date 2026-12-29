"""Matching what the settings call something with what is in the frame."""

from __future__ import annotations

from collections.abc import Mapping, Sequence

from ro_agent.config.profile import NameTable
from ro_agent.config.values import Ref
from ro_agent.rules.logic import Truth, any_of


def id_of(names: NameTable, domain: str, ref: Ref) -> int | None:
    """A number in the settings stands for itself, looked up or not."""
    found = names.id(domain, ref)
    return ref if found is None and isinstance(ref, int) else found


def is_one(names: NameTable, domain: str, ref: Ref, wanted: int | None) -> Truth:
    return names.matches(domain, ref, wanted)


def counted(names: NameTable, domain: str, prefix: str, ref: Ref, counters: Mapping[str, int]) -> int:
    """The sum of the counters ("kills:1002") of everything that ``ref`` means."""
    return sum(
        amount
        for name, amount in counters.items()
        if name.startswith(prefix) and is_one(names, domain, ref, int(name.removeprefix(prefix)))
    )


def is_any(names: NameTable, domain: str, refs: Sequence[Ref], wanted: int | None) -> Truth:
    return any_of(is_one(names, domain, ref, wanted) for ref in refs)


def has_status(names: NameTable, refs: Sequence[Ref], active: tuple[int, ...] | None) -> Truth:
    """Is any of these statuses on?"""

    def one(ref: Ref) -> Truth:
        wanted = names.ids("status", ref)
        return None if active is None or not wanted else any(id_ in active for id_ in wanted)

    return any_of(one(ref) for ref in refs)


def labels(names: NameTable, domain: str, refs: Sequence[Ref]) -> str:
    return "、".join(names.label(domain, ref) for ref in refs)


def visible(name: str) -> str:
    """The name of an NPC as the game shows it: what stands behind "#" is for the scripts of the server."""
    return name.partition("#")[0].strip()


def map_key(name: str | None) -> str:
    return (name or "").casefold().removesuffix(".gat")
