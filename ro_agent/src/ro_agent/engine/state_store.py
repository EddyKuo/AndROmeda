"""The last frame, and what in a new one takes the run out of our hands."""

from __future__ import annotations

from collections.abc import Callable, Iterator
from dataclasses import dataclass, fields, replace

from ro_agent.engine import events
from ro_agent.engine.types import Epochs, Frame


@dataclass(frozen=True, slots=True)
class Interruption:
    code: str
    reason: str


#: Control is gone and the event that says why has not come yet: a refused heartbeat can be faster.
CONTROL_UNTOLD = "控制權已失效"
_EPOCH_CHANGES = {
    "generation": ("reconnected", "外掛連線已重建"),
    "session": ("session_changed", "角色重新登入或已切換"),
    "map": ("map_changed", "地圖已重建或切換"),
    "access": ("access_changed", "授權範圍已改變"),
    "control": ("manual_takeover", CONTROL_UNTOLD),
}


#: What a planner may have meant to happen. All the others end the run whatever it says.
MAY_BE_EXPECTED = frozenset({"death", "map_changed"})


#: Nobody took the control: the computer was too busy to renew it in time.
CONTROL_EXPIRED = "control_expired"


#: The words of the client (ro_core net.cpp ban_text) for a connection that a person has ended.
_ENDED_BY = {
    "already logged in": Interruption("elsewhere", "帳號在別的地方登入了，不會自動再登入"),
    "by a GM": Interruption("kicked", "被 GM 中斷連線，不會自動繼續"),
}


def who_ended_it(frame: Frame) -> Interruption | None:
    """The connection is gone because somebody wanted that. Coming back would be to fight with a person."""
    told = [str(event.data.get("reason")) for event in frame.events if event.type == events.DISCONNECTED]
    return next((found for words, found in _ENDED_BY.items() if any(words in reason for reason in told)), None)


class StateStore:
    def __init__(self) -> None:
        self.frame: Frame | None = None
        # The epochs the current run was started under.
        self._base: Epochs | None = None
        # The run was started while the map was loading, and that has not ended yet.
        self._arriving = False
        # The last frame shows a world that has been left; only its index still counts.
        self._left = False

    @property
    def next_index(self) -> int:
        return 0 if self.frame is None else self.frame.index + 1

    def accept(self, frame: Frame) -> bool:
        """False: the same frame again, or an older one; nothing is to be done with it."""
        if self.frame is not None and frame.index <= self.frame.index:
            return False
        self.frame, self._left = frame, False
        return True

    def new_run(self) -> None:
        """The next frame sets the epochs this run is good for."""
        self._base = None

    def new_world(self) -> None:
        self._base, self._left = None, True

    def why_not_start(self, may_be_dead: bool = False) -> str | None:
        if self.frame is None or self._left:
            return None
        if not self.frame.connected:
            return "尚未連線"
        return "角色已倒下，復活後才能開始" if self.frame.self.alive is False and not may_be_dead else None

    def interruption(self, frame: Frame, expects: Callable[[str], bool] = lambda code: False) -> Interruption | None:
        """For a frame while running. These end the run whatever the settings say, but for what the planner expects."""
        self._arriving = frame.ready is False and (self._arriving or self._base is None)
        base, self._base = self._base or frame.epochs, frame.epochs
        if self._arriving:
            # The map counts as another one when it is there; it is the one the run was started for.
            base = replace(base, map=frame.epochs.map)
        return next((i for i in _found(base, frame) if i.code not in MAY_BE_EXPECTED or not expects(i.code)), None)


_CONTROL_LOST = {
    "expired": "控制權逾時，已停止操作",
    # In the middle of a run only our own link gives it back: when no decision came for too long (ipc/control.py).
    "released": "決策停頓太久，已交回控制權",
    # The host does not say which: over the spending limit, paused in its window, or a permission taken away.
    "revoked": "遊戲暫停了 ro-agent 或收回權限，原因寫在 RO Agent 面板",
    "emergency": "玩家按了緊急停止",
    "session": "登入狀態已改變，控制權已收回",
    "takeover": "玩家手動操作，交回控制權",
}
#: These are no hand on the mouse, and the difference counts for whether the run may go on by itself.
_LOST_CODES = {
    "expired": CONTROL_EXPIRED,
    "released": CONTROL_EXPIRED,
    "revoked": "host_paused",
    "emergency": "emergency",
    "session": "session_changed",
}
# ManualTakeover.what (266 §14); "other" says nothing more.
_TAKEN_BY = {
    "None": "",
    "other": "",
    "move": "移動",
    "attack": "攻擊",
    "skill": "技能",
    "item": "道具",
    "dialog": "對話",
}


def _planned_move(frame: Frame) -> bool:
    """The last change of map was the host carrying out our own navigation or teleport (266 §14)."""
    moves = [event for event in frame.events if event.type == events.MAP_CHANGED]
    return bool(moves) and all(event.data.get("expected") is True for event in moves)


def who_took_control(frame: Frame) -> Interruption | None:
    told = [str(event.data.get("reason")) for event in frame.events if event.type == events.CONTROL_CHANGED]
    if not told or told[-1] not in _CONTROL_LOST:
        return None
    code = _LOST_CODES.get(told[-1], _EPOCH_CHANGES["control"][0])
    return Interruption(code, _CONTROL_LOST[told[-1]])


def touched(frame: Frame) -> bool:
    """The player steered, or somebody took the control for good. Our own giving it back is neither."""
    if any(event.type in (events.TAKEOVER, events.PLAYER_ACTED) for event in frame.events):
        return True
    return (taken := who_took_control(frame)) is not None and taken.code != CONTROL_EXPIRED


def _found(base: Epochs, frame: Frame) -> Iterator[Interruption]:
    if (ended := who_ended_it(frame)) is not None:
        yield ended
    if not frame.connected:
        yield Interruption("disconnected", "連線中斷")
    for event in frame.events:
        if event.type == events.TAKEOVER:
            told = str(event.data.get("what"))
            what = _TAKEN_BY.get(told, told)
            yield Interruption("manual_takeover", f"玩家手動操作{f'（{what}）' if what else ''}，交回控制權")
    if frame.self.alive is False or any(events.our_death(event) for event in frame.events):
        yield Interruption("death", "角色死亡")
    changed = {f.name for f in fields(Epochs) if getattr(base, f.name) != getattr(frame.epochs, f.name)}
    if "map" in changed and _planned_move(frame):
        changed.discard("map")
    for name, (code, text) in _EPOCH_CHANGES.items():
        if name in changed:
            if name == "control" and (taken := who_took_control(frame)) is not None:
                code, text = taken.code, taken.reason
            where = f"，目前在 {frame.self.map}" if name == "map" and frame.self.map else ""
            yield Interruption(code, text + where)
