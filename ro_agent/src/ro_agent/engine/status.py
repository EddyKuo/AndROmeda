"""The state of a run and the reason for it, in the words that people are told, and the log of all that was said."""

from __future__ import annotations

from collections import deque
from collections.abc import Callable

from ro_agent.engine.ports import Recorder
from ro_agent.engine.types import RunState
from ro_agent.engine.view import Deed, LogLine
from ro_agent.engine.words import STATES

LOG_LINES = 200


class Status:
    """``now_ms``: for the log. ``recorded_ms``: the time of the frames, which a recording goes by."""

    def __init__(self, recorder: Recorder, now_ms: Callable[[], int], recorded_ms: Callable[[], int]) -> None:
        self._recorder, self._now_ms, self._recorded_ms = recorder, now_ms, recorded_ms
        self._log: deque[LogLine] = deque(maxlen=LOG_LINES)
        self.state = RunState.DISABLED
        self._reason, self._promise = "尚未啟動", ""

    @property
    def log(self) -> tuple[LogLine, ...]:
        return tuple(self._log)

    @property
    def reason(self) -> str:
        """With what is promised for later, if anything."""
        return f"{self._reason}｜{self._promise}" if self._promise else self._reason

    def because(self, reason: str) -> None:
        """Another reason for the same state. Whatever was promised with the old one is gone with it."""
        self._reason, self._promise = reason, ""

    def promise(self, text: str | None) -> None:
        self._promise = text or ""

    def become(self, state: RunState, reason: str) -> None:
        self.state = state
        self.because(reason)
        self.say("狀態", f"{STATES[state]}：{reason}")
        self.record()

    def record(self) -> None:
        self._recorder.state(self.state, self.reason, self._recorded_ms())

    def say(self, category: str, text: str, deed: Deed | None = None) -> None:
        self._log.append(LogLine(self._now_ms(), category, text, deed))
