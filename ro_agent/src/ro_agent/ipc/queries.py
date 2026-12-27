"""Questions to the game that change nothing: names, tables, paths, lines of sight, routes, prices (266 §8, §16).

What the planner needs of the map is asked for here before the frame is handed out and written into its units. So the
planner itself asks nobody, and a recording holds all that it knew.
"""

from __future__ import annotations

import asyncio
import json
from collections.abc import Awaitable, Callable, Iterable, Mapping, Sequence
from dataclasses import dataclass, replace
from typing import Any, Protocol

from pydantic import ValidationError

from ro_agent.config.catalog import Row
from ro_agent.config.profile import Resolved
from ro_agent.config.values import Ref
from ro_agent.engine.types import NO_WAY, Cell, Epochs, Unit, UnitKind
from ro_agent.ipc.errors import PROTOCOL, TIMEOUT, IpcError
from ro_agent.ipc.protocol import Hello, In
from ro_agent.rules.geometry import square_distance

NAME_BATCH = 64
CATALOG_BATCH = 64
KEPT = 4096
# No more than this many monsters, the nearest first, are measured in one frame.
MEASURED = 8
SIGHT_CELLS = 18
MAX_NODES = 2_000
# How long a frame may wait for its measurements: the game answers within one or two of its own frames.
MEASURE_SEC = 0.04
IN_FLIGHT = 10
# Walls and doors can come and go while we are on the map.
MAP_KEPT_MS = 10_000
# While a new answer is on its way, one this old for nearly the same two cells still holds.
SAME_FOR_MS = 800
SAME_WITHIN = 2
CATALOG_SEC = 30.0
# So often a question that got no answer in time is put.
CATALOG_TRIES = 4


class Asker(Protocol):
    @property
    def hello(self) -> Hello: ...
    @property
    def granted(self) -> frozenset[str] | None: ...

    epochs: Epochs

    async def call(self, cmd: str, params: dict[str, Any] | None = None) -> dict[str, Any]: ...


class PathReply(In):
    reachable: bool
    cells: list[tuple[int, int]] | None = None
    cost: int | None = None


class LosReply(In):
    clear: bool
    in_range: bool | None = None


class RouteReply(In):
    reachable: bool
    legs: int | list[Any] | None = None
    zeny: int | None = None
    steps: int | list[Any] | None = None


class Candidate(In):
    id: int | str
    name: str | None = None
    aegis: str | None = None


class NameReply(In):
    key: str
    status: str
    id: int | str | None = None
    name: str | None = None
    candidates: list[Candidate | str] | None = None
    # The number of each candidate; the game sends the candidates themselves as text to show.
    ids: list[int | str] | None = None


@dataclass(frozen=True, slots=True)
class _Measured:
    at_ms: int
    ours: Cell
    theirs: Cell
    clear: bool | None
    cells: int | None


_Key = tuple[Any, ...]


class LiveQueries:
    """Raises IpcError. Answers about the map are kept until the map changes, tables until the catalog does."""

    def __init__(self, link: Asker, now_ms: Callable[[], int]) -> None:
        self._link, self._now = link, now_ms
        self.catalog_version = link.hello.catalog_version
        self._map: tuple[int, int, int] = (0, 0, 0)
        # When it was answered, and the answer.
        self._known: dict[_Key, tuple[int, Any]] = {}
        self._asking: dict[_Key, asyncio.Task[Any]] = {}
        self._rows: dict[tuple[str, int | str], dict[str, Any]] = {}
        self._measured: dict[str, _Measured] = {}

    # --- names and tables ----------------------------------------------------------------------

    async def resolve(self, domain: str, refs: Sequence[Ref]) -> list[Resolved]:
        found: list[Resolved] = []
        for part in _batches(refs, NAME_BATCH, self._room()):
            wanted = [{"key": str(number), "domain": domain, "query": ref} for number, ref in enumerate(part)]
            result = await self._link.call("query.resolve_name", {"requests": wanted})
            self._version(result)
            answers = {row.key: row for row in _rows(NameReply, result.get("results"))}
            found += [
                _resolved(domain, ref, answers.get(str(number)) or NameReply(key="", status="unsupported"))
                for number, ref in enumerate(part)
            ]
        return found

    async def catalog(self, domain: str, ids: Iterable[int | str]) -> dict[int | str, dict[str, Any]]:
        """The rows of 266 §16 by id. An id that the tables do not have is left out."""
        ids = list(dict.fromkeys(ids))
        missing = [id_ for id_ in ids if (domain, id_) not in self._rows]
        for part in _batches(missing, CATALOG_BATCH, self._room()):
            result = await self._link.call("query.catalog", {"domain": domain, "ids": list(part)})
            self._version(result)
            for row in result.get("rows") or ():
                if isinstance(row, dict) and isinstance(row.get("id"), int | str):
                    self._rows[(domain, row["id"])] = row
        return {id_: row for id_ in ids if (row := self._rows.get((domain, id_))) is not None}

    def _version(self, result: Mapping[str, Any]) -> None:
        version = result.get("catalogVersion")
        if isinstance(version, str) and version != self.catalog_version:
            self.catalog_version = version
            self._rows.clear()

    def _room(self) -> int:
        limits = self._link.hello.limits
        return limits.request_bytes - 1024

    # --- the map -------------------------------------------------------------------------------

    async def path(self, start: Cell, goal: Cell, *, avoid_warps: bool = True) -> PathReply:
        params = {"from": list(start), "to": list(goal), "maxNodes": MAX_NODES, "avoidWarps": avoid_warps}
        return await self._of_map(("path", start, goal, avoid_warps), "query.path", params, PathReply)

    async def line_of_sight(self, start: Cell, goal: Cell) -> LosReply:
        params = {"from": list(start), "to": list(goal), "range": max(1, square_distance(start, goal))}
        return await self._of_map(("los", start, goal), "query.los", params, LosReply)

    async def route(self, map_name: str, goal: Cell, max_zeny: int = 0) -> RouteReply:
        """Only looks: nobody starts walking."""
        params = {"map": map_name, "x": goal[0], "y": goal[1], "maxZeny": max_zeny}
        return _reply(RouteReply, await self._link.call("query.route", params))

    async def shop_quote(self, shop_key: str, revision: int, items: Mapping[int, int]) -> dict[str, Any]:
        """``items``: item id to amount. A price, no reservation."""
        lines = [{"itemId": item_id, "amount": amount} for item_id, amount in items.items()]
        return await self._link.call("query.shop_quote", {"shopKey": shop_key, "revision": revision, "items": lines})

    def _on_this_map(self) -> int:
        epochs = self._link.epochs
        here = (epochs.generation, epochs.session, epochs.map)
        if here != self._map:
            self._map = here
            self._known.clear()
            self._measured.clear()
            for task in self._asking.values():
                task.cancel()
            self._asking.clear()
        return epochs.map

    async def _of_map[Reply: In](self, key: _Key, cmd: str, params: dict[str, Any], model: type[Reply]) -> Reply:
        map_epoch = self._on_this_map()
        known: Reply | None = self._fresh(key)
        if known is not None:
            return known

        async def ask() -> Reply:
            return _reply(model, await self._link.call(cmd, {"mapEpoch": map_epoch, **params}))

        return await self._once(key, ask)

    def _fresh(self, key: _Key) -> Any:
        at_ms, answer = self._known.get(key, (0, None))
        return answer if self._now() - at_ms <= MAP_KEPT_MS else None

    async def _once[Reply](self, key: _Key, ask: Callable[[], Awaitable[Reply]]) -> Reply:
        """The same question is asked once, however many wait for it."""
        task: asyncio.Task[Reply] | None = self._asking.get(key)
        if task is None:
            here = self._map

            async def work() -> Reply:
                try:
                    answer = await ask()
                    if self._map == here:
                        # Last again, so that the oldest goes first.
                        self._known.pop(key, None)
                        self._known[key] = self._now(), answer
                        if len(self._known) > KEPT:
                            del self._known[next(iter(self._known))]
                    return answer
                finally:
                    if self._asking.get(key) is asyncio.current_task():
                        del self._asking[key]

            task = asyncio.create_task(work(), name="ro-agent-query")
            task.add_done_callback(_heard)
            self._asking[key] = task
        # Whoever stops waiting does not stop the others.
        return await asyncio.shield(task)

    async def measure(self, units: tuple[Unit, ...], ours: Cell | None) -> tuple[Unit, ...]:
        """The nearest monsters with ``in_sight_line`` and ``path_cells``. What is not known in time stays None."""
        self._on_this_map()
        if ours is None:
            return units
        see, walk = self._may("query.los"), self._may("query.path")
        near = sorted(
            (
                (square_distance(ours, unit.cell), unit.key, unit)
                for unit in units
                if unit.kind is UnitKind.MONSTER and unit.alive
            ),
            key=lambda entry: entry[:2],
        )
        near = [entry for entry in near[:MEASURED] if entry[0] <= SIGHT_CELLS]
        asked: list[asyncio.Task[Any]] = []
        for _, _, unit in near:
            if len(self._asking) + len(asked) >= IN_FLIGHT or unit.cell == ours:
                continue
            if see and self._fresh(("los", ours, unit.cell)) is None:
                asked.append(asyncio.create_task(self._quiet(self.line_of_sight(ours, unit.cell))))
            if walk and self._fresh(("path", ours, unit.cell, True)) is None:
                asked.append(asyncio.create_task(self._quiet(self.path(ours, unit.cell))))
        if asked:
            _, late = await asyncio.wait(asked, timeout=MEASURE_SEC)
            for task in late:
                # The question itself goes on and its answer is there for the next frame.
                task.cancel()
        found = {unit.key: self._look(unit, ours) for _, _, unit in near}
        self._measured = {key: value for key, value in self._measured.items() if key in found}
        return tuple(
            replace(unit, in_sight_line=found[unit.key][0], path_cells=found[unit.key][1])
            if unit.key in found
            else unit
            for unit in units
        )

    def _look(self, unit: Unit, ours: Cell) -> tuple[bool | None, int | None]:
        now, theirs = self._now(), unit.cell
        if theirs == ours:
            return True, 0
        los: LosReply | None = self._fresh(("los", ours, theirs))
        path: PathReply | None = self._fresh(("path", ours, theirs, True))
        clear = None if los is None else los.clear
        cells = None if path is None else _length(path, ours)
        before = self._measured.get(unit.key)
        if (
            before is not None
            and now - before.at_ms <= SAME_FOR_MS
            and square_distance(before.ours, ours) <= SAME_WITHIN
            and square_distance(before.theirs, theirs) <= SAME_WITHIN
        ):
            if clear is None or cells is None:
                return (before.clear if clear is None else clear), (before.cells if cells is None else cells)
        if clear is not None or cells is not None:
            self._measured[unit.key] = _Measured(now, ours, theirs, clear, cells)
        return clear, cells

    def _may(self, method: str) -> bool:
        granted = self._link.granted
        return self._link.hello.can(method) and (granted is None or "query.path" in granted)

    async def _quiet(self, question: Awaitable[Any]) -> None:
        try:
            await question
        except IpcError:
            pass


class LiveCatalog:
    """config.profile.Catalog over the game's own tables. It waits, so load settings off the event loop."""

    def __init__(self, queries: LiveQueries) -> None:
        self._queries = queries
        self._loop = asyncio.get_running_loop()

    @property
    def version(self) -> str:
        return self._queries.catalog_version

    def resolve(self, domain: str, refs: Sequence[Ref]) -> list[Resolved]:
        try:
            here = asyncio.get_running_loop()
        except RuntimeError:
            here = None
        if here is self._loop:
            raise RuntimeError("LiveCatalog waits for the event loop: use asyncio.to_thread(loader.load, name)")
        for left in range(CATALOG_TRIES - 1, -1, -1):
            work = asyncio.run_coroutine_threadsafe(self._queries.resolve(domain, refs), self._loop)
            try:
                return work.result(CATALOG_SEC)
            except TimeoutError:
                work.cancel()
                if not left:
                    raise IpcError(TIMEOUT, "遊戲沒有在時限內查完名稱") from None
            except IpcError as error:
                # A game that is loading a map, or one of six that were started at once. What was answered is kept.
                if error.code != TIMEOUT or not left:
                    raise
        raise AssertionError("the last try returns or raises")


def _length(path: PathReply, ours: Cell) -> int | None:
    if not path.reachable:
        return NO_WAY
    if path.cells is None:
        return None
    # The first cell may be the one we stand on.
    return len(path.cells) - (1 if path.cells and path.cells[0] == ours else 0)


def _resolved(domain: str, ref: Ref, row: NameReply) -> Resolved:
    """A map is told by its key, "prt_fild08": that is its name here, and it has no number."""
    name = row.name or (ref if isinstance(ref, str) else None)
    if row.status == "resolved":
        if isinstance(row.id, int):
            return Resolved("resolved", row.id, name)
        return Resolved("resolved", None, row.id) if domain == "map" and row.id else Resolved("unsupported")
    if row.status not in ("ambiguous", "not_found"):
        return Resolved("unsupported")
    texts, ids = [], {one for one in row.ids or () if isinstance(one, int)}
    for one in row.candidates or ():
        if isinstance(one, Candidate) and isinstance(one.id, int):
            texts.append(Row(one.id, one.aegis, one.name).candidate)
            ids.add(one.id)
        elif isinstance(one, Candidate):
            texts.append(f'"{one.id}"')
        else:
            texts.append(one)
    if row.status == "ambiguous":
        return Resolved("ambiguous", candidates=tuple(texts), ids=tuple(sorted(ids)))
    return Resolved("not_found", candidates=tuple(texts[:3]))


def _batches[Item: int | str](items: Sequence[Item], most: int, room: int) -> Iterable[list[Item]]:
    """By number and by size on the wire, each entry with its own key and domain around it."""
    part: list[Item] = []
    size = 0
    for item in items:
        length = len(json.dumps(item, ensure_ascii=False).encode()) + 64
        if part and (len(part) >= most or size + length > room):
            yield part
            part, size = [], 0
        part.append(item)
        size += length
    if part:
        yield part


def _reply[Reply: In](model: type[Reply], result: Mapping[str, Any]) -> Reply:
    try:
        return model.model_validate(result)
    except ValidationError:
        raise IpcError(PROTOCOL) from None


def _rows[Reply: In](model: type[Reply], rows: object) -> list[Reply]:
    if not isinstance(rows, list):
        raise IpcError(PROTOCOL)
    return [_reply(model, row) for row in rows]


def _heard(task: asyncio.Task[Any]) -> None:
    if not task.cancelled():
        task.exception()
