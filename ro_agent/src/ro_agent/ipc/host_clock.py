"""The host's clock as we see it. Everything after the wire is on this one clock, which never goes back."""

from __future__ import annotations

from collections import deque
from collections.abc import Callable

from ro_agent.engine.clock import MonotonicClock

# How many replies the best guess is made from. A quick reply tells most: its number is the least old.
SAMPLES = 64


class HostClock:
    def __init__(self, local_ms: Callable[[], int] | None = None) -> None:
        self._local = local_ms or MonotonicClock().now_ms
        # Host time less local time, as the latest replies had it.
        self._ahead: deque[int] = deque(maxlen=SAMPLES)
        # Added to the host's numbers, so that a restarted host, which counts from zero, goes on where we are.
        self._shift = 0
        self._last = 0
        self._fresh = True

    def restart(self) -> None:
        """Another connection, maybe to another program."""
        self._fresh = True

    def heard(self, host_ms: int) -> None:
        """A reply with this ``nowMs`` has just come in."""
        if self._fresh:
            self._fresh = False
            before = self._last
            self._ahead.clear()
            self._shift = max(0, before - host_ms)
        self._ahead.append(host_ms + self._shift - self._local())

    def to_ours(self, host_ms: int) -> int:
        return host_ms + self._shift

    def now_ms(self) -> int:
        if self._ahead:
            self._last = max(self._last, self._local() + max(self._ahead))
        return self._last
