"""A bounded queue with one thread behind it. The caller never waits."""

from __future__ import annotations

import asyncio
import threading
from collections import deque
from collections.abc import Callable


class BackgroundWriter[T]:
    """``handle`` gets batches in order, then ``finish(drained)`` runs once. Both run on the thread."""

    def __init__(
        self,
        name: str,
        handle: Callable[[list[T]], None],
        finish: Callable[[bool], None],
        *,
        capacity: int,
        batch: int = 256,
    ) -> None:
        if capacity < 1 or batch < 1:
            raise ValueError("capacity and batch must be at least 1")
        self._handle = handle
        self._finish = finish
        self._capacity = capacity
        self._batch = batch
        self._queue: deque[T] = deque()
        self._wake = threading.Condition()
        self._closing = False
        self._abandoned = False
        self._done = threading.Event()
        # What went wrong outside of what ``handle`` deals with itself.
        self.error: BaseException | None = None
        # daemon: a disk that hangs must not keep the program alive.
        threading.Thread(target=self._run, name=name, daemon=True).start()

    @property
    def closing(self) -> bool:
        return self._closing

    @property
    def abandoned(self) -> bool:
        """The limit for closing is over: nobody waits for ``handle`` any longer, so it need not go on trying."""
        return self._abandoned

    def put(self, item: T) -> bool:
        """False: it was not taken, because the queue is full or closed."""
        with self._wake:
            if self._closing or self._done.is_set() or len(self._queue) >= self._capacity:
                return False
            self._queue.append(item)
            self._wake.notify()
            return True

    async def close(self, limit_s: float) -> bool:
        """Write what is queued, for at most ``limit_s``. False: not everything was written. Safe to call again."""
        with self._wake:
            self._closing = True
            self._wake.notify()
        if not await asyncio.to_thread(self._done.wait, limit_s):
            with self._wake:
                self._abandoned = True
                self._queue.clear()
            return False
        return self.error is None and not self._abandoned

    def _run(self) -> None:
        try:
            while batch := self._take():
                self._handle(batch)
        except BaseException as error:
            self.error = error
        finally:
            try:
                self._finish(self.error is None and not self._abandoned)
            except BaseException as error:
                self.error = self.error or error
            finally:
                self._done.set()

    def _take(self) -> list[T]:
        with self._wake:
            while not self._queue and not self._closing:
                self._wake.wait()
            return [self._queue.popleft() for _ in range(min(self._batch, len(self._queue)))]
