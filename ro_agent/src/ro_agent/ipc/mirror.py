"""Our copy of what the host shows, kept in step by revisions and event numbers (266 §5). No I/O.

A reply is taken whole or not at all: on anything that does not fit, ``Gap`` is raised and nothing has changed.
"""

from __future__ import annotations

from collections.abc import Iterable, Mapping, Sequence
from dataclasses import dataclass, field
from typing import Any

from ro_agent.ipc.errors import Gap
from ro_agent.ipc.protocol import EventMessage, SectionReply, SyncReply, TicketSummary

#: Sections that come record by record. A record is replaced whole.
KEYED = frozenset({"status", "units", "ground_items", "hazards", "bag", "cart", "skills", "party", "quests", "storage"})
MAX_PAGES = 256


@dataclass(frozen=True, slots=True)
class Copy:
    revision: int
    # None: the host had nothing to show.
    data: Mapping[str, Any] | None


@dataclass(frozen=True, slots=True)
class News:
    events: Sequence[EventMessage] = ()
    tickets: Sequence[TicketSummary] = ()


@dataclass(slots=True)
class Mirror:
    stream_id: str = ""
    session_epoch: int = 0
    map_epoch: int = 0
    access_epoch: int = 0
    event_seq: int = 0
    now_ms: int | None = None
    wanted: tuple[str, ...] = ()
    sections: dict[str, Copy] = field(default_factory=dict)

    def known_revisions(self) -> dict[str, int]:
        return {name: copy.revision for name, copy in self.sections.items() if copy.data is not None}

    def value(self, section: str, field: str) -> str | None:
        """A short text, None when there is none."""
        copy = self.sections.get(section)
        found = None if copy is None or copy.data is None else copy.data.get(field)
        return found if isinstance(found, str) else None

    def begin(self, reply: SyncReply, wanted: Sequence[str]) -> News:
        """A snapshot: nothing from before counts."""
        fresh = _replace_all(reply, wanted)
        self._set(reply, wanted, fresh)
        return News(reply.events, reply.tickets)

    def apply(self, reply: SyncReply, asked_after: int, wanted: Sequence[str]) -> News:
        """The answer to a poll that asked for events after ``asked_after``."""
        if (reply.session_epoch, reply.map_epoch, reply.access_epoch) != (
            self.session_epoch,
            self.map_epoch,
            self.access_epoch,
        ):
            raise Gap("another session, map or access")
        if asked_after != self.event_seq:
            raise Gap("an answer to an older question")
        events = _in_step(reply.events, asked_after, reply.event_seq)
        if reply.stream_id != self.stream_id:
            # Only the set of sections changed: everything comes anew, the events go on.
            fresh = _replace_all(reply, wanted)
        else:
            fresh = {name: self._next(name, section) for name, section in reply.sections.items() if name in wanted}
            # Left out: nothing to show now.
            fresh |= {name: Copy(0, None) for name in wanted if name not in fresh}
        self._set(reply, wanted, fresh)
        return News(events, reply.tickets)

    def _set(self, reply: SyncReply, wanted: Sequence[str], sections: dict[str, Copy]) -> None:
        self.stream_id = reply.stream_id
        self.session_epoch, self.map_epoch = reply.session_epoch, reply.map_epoch
        self.access_epoch, self.event_seq = reply.access_epoch, reply.event_seq
        self.now_ms, self.wanted, self.sections = reply.now_ms, tuple(wanted), sections

    def _next(self, name: str, section: SectionReply) -> Copy:
        old = self.sections.get(name)
        if section.mode == "full":
            return Copy(section.revision, section.data)
        if old is None or old.data is None:
            raise Gap(f"{name}: a change of something we do not have")
        if section.mode == "unchanged":
            if section.revision != old.revision:
                raise Gap(f"{name}: unchanged, but not since our revision")
            return old
        if name not in KEYED or section.base_revision != old.revision or section.revision < old.revision:
            raise Gap(f"{name}: a change of another revision")
        data = {key: value for key, value in old.data.items() if key not in set(section.removed)}
        data.update(section.upsert)
        return Copy(section.revision, data)


def _replace_all(reply: SyncReply, wanted: Sequence[str]) -> dict[str, Copy]:
    fresh = {name: Copy(0, None) for name in wanted}
    for name, section in reply.sections.items():
        if name not in fresh:
            continue
        if section.mode != "full":
            raise Gap(f"{name}: not whole in a new stream")
        fresh[name] = Copy(section.revision, section.data)
    return fresh


def _in_step(events: Iterable[EventMessage], after: int, end: int) -> list[EventMessage]:
    """The events after ``after``, each once. A hole means some are lost for good."""
    if end < after:
        raise Gap("the events went back")
    fresh: list[EventMessage] = []
    last = after
    for event in events:
        if event.seq <= last:
            continue
        if event.seq != last + 1:
            raise Gap("events are missing")
        last = event.seq
        fresh.append(event)
    if last != end:
        raise Gap("events are missing")
    return fresh


class Pages:
    """Puts a reply in several pages together. It is handed on only when it is whole."""

    def __init__(self, first: SyncReply) -> None:
        self._first = first
        self._sections = dict(first.sections)
        self._events = list(first.events)
        self._tickets = list(first.tickets)
        self._count = 1
        self._seen: set[str | int] = set()
        self.cursor = first.next_cursor
        if self.cursor is not None and first.snapshot_id is None:
            raise Gap("pages of a snapshot without a name")

    @property
    def snapshot_id(self) -> str:
        return self._first.snapshot_id or ""

    def add(self, page: SyncReply) -> None:
        first, self._count = self._first, self._count + 1
        same = ("stream_id", "session_epoch", "map_epoch", "access_epoch", "frame", "event_seq")
        if any(getattr(page, name) != getattr(first, name) for name in same):
            raise Gap("a page of something else")
        if page.snapshot_id not in (None, first.snapshot_id):
            raise Gap("a page of another snapshot")
        if self._count > MAX_PAGES or (page.next_cursor is not None and page.next_cursor in self._seen):
            raise Gap("pages without end")
        for name, section in page.sections.items():
            have = self._sections.get(name)
            self._sections[name] = section if have is None else _join(name, have, section)
        self._events += page.events
        self._tickets += page.tickets
        self.cursor = page.next_cursor
        if self.cursor is not None:
            self._seen.add(self.cursor)

    def whole(self) -> SyncReply:
        return self._first.model_copy(
            update={"sections": self._sections, "events": self._events, "tickets": self._tickets, "next_cursor": None}
        )


def _join(name: str, a: SectionReply, b: SectionReply) -> SectionReply:
    if (a.mode, a.revision, a.base_revision) != (b.mode, b.revision, b.base_revision):
        raise Gap(f"{name}: pages of different revisions")
    return a.model_copy(
        update={
            "data": None if a.data is None and b.data is None else {**(a.data or {}), **(b.data or {})},
            "removed": [*a.removed, *b.removed],
            "upsert": {**a.upsert, **b.upsert},
        }
    )
