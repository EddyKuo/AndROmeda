"""The panel, the /agent command and the hotkey inside the game (262 §2.1, 266 §11).

Shows the same DashboardView as the console and posts the same Commands. Sends only what has changed, a few times a
second at most. A game that does not allow a panel simply has none.
"""

from __future__ import annotations

import asyncio
import contextlib
from collections.abc import Callable, Sequence
from typing import Any, Final

from ro_agent.engine.ports import Command, CommandKind
from ro_agent.engine.types import Cell, Mode, RunState
from ro_agent.engine.view import DashboardView
from ro_agent.ipc.errors import NOT_FOR_US, IpcError
from ro_agent.ipc.protocol import EventMessage
from ro_agent.ipc.session import LinkState, LiveSession

PANEL_ID: Final = "main"
TITLE: Final = "RO Agent"
COMMAND: Final = "agent"
HELP: Final = "/agent start｜pause｜stop｜reload｜observe｜active｜profile <方案>"
TOGGLE: Final = "toggle"
SETTINGS: Final = "settings"
ORIGIN: Final = "client_panel"
PERIOD_SEC = 0.25
# How long an answer to something the player typed or pressed stays.
NOTICE_SEC = 8.0
MAX_ROWS = 40
MAX_TEXT = 200

Row = dict[str, Any]
Rows = Callable[[DashboardView], Sequence[Row]]

_SIMPLE = {
    "start": CommandKind.START,
    "pause": CommandKind.PAUSE,
    "stop": CommandKind.STOP,
    "reload": CommandKind.RELOAD,
}
_BUTTONS = (("start", "開始"), ("pause", "暫停"), ("stop", "停止"), ("reload", "重載設定"))


def plain_rows(view: DashboardView) -> list[Row]:
    """A bare panel, until somebody hands in a better one."""
    rows: list[Row] = [
        {"type": "text", "text": view.state_reason, "tone": "good" if view.run_state is RunState.RUNNING else "normal"},
        {"type": "pair", "label": "方案", "value": view.profile_name},
        {"type": "pair", "label": "控制權", "value": view.lease},
    ]
    if view.decision is not None:
        rows.append({"type": "text", "text": view.decision.reason, "tone": "dim"})
    return rows


def marks_of(view: DashboardView) -> list[Row]:
    """What is fought and where the last order points to."""
    marks: list[Row] = []
    if view.target is not None:
        marks.append(_mark(view.target.cell, view.target.name or "目標", "warn"))
    intent = view.decision.intent if view.decision is not None else None
    if intent is not None and isinstance(x := intent.args.get("x"), int) and isinstance(y := intent.args.get("y"), int):
        marks.append(_mark((x, y), intent.label, "normal"))
    return marks


def _mark(cell: Cell, label: str, tone: str) -> Row:
    return {"shape": "cell", "x": cell[0], "y": cell[1], "label": label[:MAX_TEXT], "tone": tone}


class ClientPanel:
    def __init__(
        self,
        session: LiveSession,
        post: Callable[[Command], object],
        view: Callable[[], DashboardView],
        *,
        profiles: Callable[[], Sequence[str]] = tuple,
        locked: str | None = None,
        open_settings: Callable[[], object] | None = None,
        rows: Rows = plain_rows,
        period_sec: float = PERIOD_SEC,
    ) -> None:
        self._session, self._post, self._view = session, post, view
        self._profiles, self._rows, self._period = profiles, rows, period_sec
        # Why this run can never play, for the player; None: it can.
        self._locked = locked
        # Opens the player's settings for changing; None: this run reads none.
        self._open_settings = open_settings
        self._notice: tuple[str, float] | None = None
        # The generation all is registered under; a new one starts with nothing.
        self._generation: int | None = None
        self._has_panel = self._has_marks = False
        self._revision = 0
        self._shown: list[Row] | None = None
        self._marks: tuple[int, list[Row]] | None = None
        # What the buttons are about, and the first revision that showed it.
        self._meaning: object = None
        self._meant_since = 0
        self._names: tuple[str, ...] = ()
        self._task: asyncio.Task[None] | None = None
        self._stop_listening: Callable[[], None] | None = None

    async def start(self) -> None:
        if self._task is None:
            self._stop_listening = self._session.listen(self._heard)
            self._task = asyncio.create_task(self._run(), name="ro-agent-panel")

    async def close(self) -> None:
        if self._stop_listening is not None:
            self._stop_listening()
        if self._task is not None:
            self._task.cancel()
            await asyncio.wait({self._task}, timeout=1.0)

    async def _run(self) -> None:
        while not self._session.ended.is_set():
            if self._session.state is LinkState.READY:
                # Lost link, slow game: the next round tries again.
                with contextlib.suppress(IpcError):
                    if self._generation != self._session.epochs.generation:
                        await self._register()
                    await self._show(self._view())
            await asyncio.sleep(self._period)

    def _may(self, permission: str, method: str) -> bool:
        granted = self._session.granted
        return self._session.hello.can(method) and (granted is None or permission in granted)

    async def _register(self) -> None:
        generation = self._session.epochs.generation
        self._names = tuple(self._profiles())[:64]
        controls: list[Row] = [{"id": id_, "type": "button", "label": label} for id_, label in _BUTTONS]
        if self._open_settings is not None:
            controls.append({"id": SETTINGS, "type": "button", "label": "打開設定檔"})
        if self._locked is None:
            controls.append({"id": "active", "type": "toggle", "label": "自動操作"})
        if self._names:
            controls.append({"id": "profile", "type": "select", "label": "方案", "options": list(self._names)})
        self._shown, self._marks, self._meaning = None, None, None
        self._has_panel = await self._try(
            "ui.panel", "ui.register_panel", {"panelId": PANEL_ID, "title": TITLE, "controls": controls}
        )
        self._has_marks = self._may("ui.map_overlay", "ui.publish_overlay")
        await self._try("command.local", "cmd.register", {"name": COMMAND, "help": HELP})
        await self._try("input.binding", "input.register_action", {"actionId": TOGGLE, "label": "開始／暫停自動操作"})
        self._generation = generation

    async def _try(self, permission: str, method: str, params: Row) -> bool:
        if not self._may(permission, method):
            return False
        try:
            await self._session.call(method, params)
        except IpcError as error:
            if error.open_outcome:
                raise
            return False
        return True

    async def _show(self, view: DashboardView) -> None:
        if self._has_panel:
            try:
                rows = [_short(row) for row in self._rows(view)][: MAX_ROWS - 2]
            except Exception as error:
                # The panel goes on, or its buttons would show the state of long ago.
                rows = [{"type": "text", "text": f"面板內容出錯（{type(error).__name__}）", "tone": "bad"}]
            # High up: the rows below come and go, and a button must not move away from under the mouse.
            switch = () if self._locked is not None else ("active",)
            settings = () if self._open_settings is None else (SETTINGS,)
            rows.insert(
                1, {"type": "controls", "ids": [*(id_ for id_, _ in _BUTTONS), *settings, *switch, *self._select()]}
            )
            if self._notice is not None:
                text, until = self._notice
                if asyncio.get_running_loop().time() < until:
                    rows.insert(2, {"type": "text", "text": text, "tone": "warn"})
                else:
                    self._notice = None
            meaning = (view.run_state, view.mode, view.profile_name)
            if rows != self._shown or meaning != self._meaning:
                self._revision += 1
                if meaning != self._meaning:
                    self._meaning, self._meant_since = meaning, self._revision
                values: Row = {} if self._locked is not None else {"active": view.mode is Mode.ACTIVE}
                if view.profile_name in self._names:
                    values["profile"] = view.profile_name
                params = {"panelId": PANEL_ID, "revision": self._revision, "rows": rows, "values": values}
                self._has_panel = await self._send("ui.update_panel", params)
                self._shown = rows
        if self._has_marks:
            now = (self._session.epochs.map, marks_of(view) if view.run_state is RunState.RUNNING else [])
            if now != self._marks and (now[1] or self._marks is not None):
                params = {"mapEpoch": now[0], "marks": now[1]}
                self._has_marks = await self._send("ui.publish_overlay", params)
                self._marks = now

    def _select(self) -> tuple[str, ...]:
        return ("profile",) if self._names else ()

    async def _send(self, method: str, params: Row) -> bool:
        """False: not for us, do not try again on this connection."""
        try:
            await self._session.call(method, params)
        except IpcError as error:
            if error.code in NOT_FOR_US:
                return False
            if error.open_outcome:
                raise
        return True

    # --- what the player does there ------------------------------------------------------------

    def _heard(self, event: EventMessage) -> None:
        data = event.data or {}
        command: Command | None = None
        if event.type == "UiControlTriggered" and data.get("panelId") == PANEL_ID:
            command = self._control(data.get("controlId"), data.get("value"), data.get("revision"))
            # The game shows a switch as pressed at once. Say again how it stands, for the press may come to nothing.
            self._shown = None
        elif event.type == "LocalCommand" and str(data.get("name", "")).lstrip("/") == COMMAND:
            args = data.get("args")
            command = self._typed([str(arg) for arg in args] if isinstance(args, list) else [])
        elif event.type == "HotkeyTriggered" and data.get("actionId") == TOGGLE:
            running = self._view().run_state is RunState.RUNNING
            command = _command(CommandKind.PAUSE if running else CommandKind.START)
        elif event.type == "Resumed" and self._view().run_state is RunState.PAUSED:
            # "Go on" in the game's own window, after its "pause" took control away from us.
            command = _command(CommandKind.START)
        if command is not None:
            if command.kind is CommandKind.RELOAD:
                # The player may have added a profile: the panel is made anew, with the list as it is now.
                self._generation = None
            self._post(command)

    def _control(self, control: object, value: object, revision: object) -> Command | None:
        if control in ("pause", "stop"):
            # Stopping is right whatever the player was looking at.
            return _command(_SIMPLE[str(control)])
        if control == SETTINGS and self._open_settings is not None:
            try:
                self._open_settings()
            except OSError as error:
                self._say(f"打不開設定檔：{error.strerror or type(error).__name__}")
            return None
        if not isinstance(revision, int) or not self._meant_since <= revision <= self._revision:
            # Pressed on a screen that showed something else.
            self._say("畫面剛更新，請再按一次")
            return None
        if isinstance(control, str) and control in _SIMPLE:
            return _command(_SIMPLE[control])
        if control == "active":
            on = value in (True, "true", "on", "1")
            return _command(CommandKind.SET_MODE, Mode.ACTIVE.value if on else Mode.OBSERVE.value)
        if control == "profile" and value in self._names:
            return _command(CommandKind.SELECT_PROFILE, str(value))
        return None

    def _typed(self, args: list[str]) -> Command | None:
        word = args[0].lower() if args else ""
        if word in _SIMPLE:
            return _command(_SIMPLE[word])
        if word == Mode.ACTIVE.value and self._locked is not None:
            self._say(self._locked)
            return None
        if word in (Mode.ACTIVE.value, Mode.OBSERVE.value):
            return _command(CommandKind.SET_MODE, word)
        if word == "profile" and args[1:]:
            return _command(CommandKind.SELECT_PROFILE, " ".join(args[1:]))
        self._say(f"用法：{HELP}")
        return None

    def _say(self, text: str) -> None:
        self._notice = text, asyncio.get_running_loop().time() + NOTICE_SEC


def _command(kind: CommandKind, arg: str | None = None) -> Command:
    return Command(kind, arg, origin=ORIGIN)


def _short(row: Row) -> Row:
    return {key: value[:MAX_TEXT] if isinstance(value, str) else value for key, value in row.items()}
