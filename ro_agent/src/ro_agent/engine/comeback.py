"""A run that has paused by itself goes on by itself (safety.keep_going), as OpenKore does.

Only what the player asked for stays as it is: their own pause or stop, the emergency stop, a goal that is reached,
an answer of "no" to the game's question, and a connection that a person has ended.
"""

from __future__ import annotations

from dataclasses import dataclass
from typing import Final

from ro_agent.engine.state_store import CONTROL_EXPIRED, touched, who_ended_it, who_took_control
from ro_agent.engine.types import Frame

#: The world has settled again: a new login, a map that somebody else brought us to, other permissions.
SOON_MS: Final = 3_000
SOON: Final = frozenset(
    {
        "disconnected",
        "session_changed",
        "reconnected",
        "access_changed",
        "map_changed",
        "host_paused",
        "wrong_map",
        "death",
    }
)
#: The player's hand on the mouse: after safety.resume_after_sec without it.
BY_HAND: Final = "manual_takeover"
#: Whatever else ended the run is looked at again after this.
LATER_MS: Final = 30_000
#: For good, until the player says otherwise.
STAYS: Final = frozenset(
    {
        "manual",
        "emergency",
        "goal_reached",
        "leader_lost",
        "control_expired",
        "elsewhere",
        "kicked",
        "storage_full",
        "cannot_stay",
    }
)
#: A window that the player has left open counts as their hand for this many times as long.
WINDOW_TIMES: Final = 4
MOST_MS: Final = 300_000


@dataclass(slots=True)
class Comeback:
    code: str
    # Until then nothing is done; None: the wait begins with the next frame that allows it.
    until_ms: int | None
    wait_ms: int
    hand_ms: int
    character: str | None

    @classmethod
    def after(cls, code: str, frame: Frame, hand_sec: int) -> Comeback | None:
        if code in STAYS or ended_by_player(frame):
            return None
        hand = hand_sec * 1000
        wait = hand if code == BY_HAND else SOON_MS if code in SOON else LATER_MS
        return cls(code, None, wait, hand, frame.self.name)

    def see(self, frame: Frame, may_be_dead: bool) -> bool | None:
        """True: go on now. False: not yet. None: never, the player has ended it."""
        taken = who_took_control(frame)
        if ended_by_player(frame):
            return None
        if touched(frame) and (taken is None or taken.code in (BY_HAND, "session_changed")):
            self.code, self.wait_ms, self.until_ms = BY_HAND, max(self.wait_ms, self.hand_ms), None
        if not frame.connected or frame.scene == "login":
            self.until_ms = None
            return False
        if not frame.complete:
            # A busy computer: this is the last whole state once more, and says nothing about the wait.
            return False
        if frame.ready is False:
            # A map that comes up. What is left of the wait is long enough, but it has to settle.
            if self.until_ms is not None:
                self.until_ms = max(self.until_ms, frame.now_ms + min(SOON_MS, self.wait_ms))
            return False
        if self.character and frame.self.name and frame.self.name != self.character:
            return None
        if frame.self.alive is False and not may_be_dead:
            self.until_ms = None
            return False
        if frame.self.alive is None:
            return False
        if self.until_ms is None:
            self.until_ms = frame.now_ms + self.wait_ms * (WINDOW_TIMES if _window(frame) else 1)
        elif not _window(frame):
            self.until_ms = min(self.until_ms, frame.now_ms + self.wait_ms)
        return frame.now_ms >= self.until_ms

    def refused(self) -> None:
        """Asked in vain: again later, and later each time."""
        self.until_ms, self.wait_ms = None, min(MOST_MS, 2 * self.wait_ms)

    def seconds(self, now_ms: int) -> int | None:
        return None if self.until_ms is None else max(0, -(-(self.until_ms - now_ms) // 1000))


def ended_by_player(frame: Frame) -> bool:
    """Not so when the control is only told to be back: we hand it over ourselves with every pause, and the game says so
    a frame later."""
    if who_ended_it(frame) is not None:
        return True
    taken = who_took_control(frame)
    return taken is not None and taken.code in STAYS and taken.code != CONTROL_EXPIRED


def _window(frame: Frame) -> bool:
    """Something the player may be reading or trading in."""
    # A list for the magnifier or for making arrows that was left open: the planner closes it.
    pick, make = frame.item_pick, frame.make_list
    ours = (pick is not None and pick.kind == "identify") or (make is not None and make.kind == "arrow")
    if frame.blocking_window is not None and not ours:
        return True
    return any(w is not None and w.open for w in (frame.dialog, frame.shop, frame.storage))
