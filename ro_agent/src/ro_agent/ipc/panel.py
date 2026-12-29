"""The panel, the /agent command and the hotkey inside the game (262 §2.1, 266 §11).

Shows the same DashboardView as the console and posts the same Commands. Sends only what has changed, a few times a
second at most. A game that does not allow a panel simply has none.
"""

from __future__ import annotations

import asyncio
import contextlib
import re
from collections.abc import Callable, Sequence
from typing import Any, Final

from ro_agent.engine.ports import Command, CommandKind
from ro_agent.engine.types import Cell, Mode, RunState
from ro_agent.engine.view import DashboardView
from ro_agent.ipc.errors import NOT_FOR_US, IpcError
from ro_agent.ipc.protocol import EventMessage
from ro_agent.ipc.session import LinkState, LiveSession
from ro_agent.rules.error_words import error_text, fault_text

PANEL_ID: Final = "main"
TITLE: Final = "RO Agent"
COMMAND: Final = "agent"
HELP: Final = (
    "/agent 後面加：start（開始）、pause（暫停）、stop（停止）、reload（重載設定）、"
    "observe（只觀察）、active（執行）、profile（換方案，後面寫名稱）"
)
TOGGLE: Final = "toggle"
SETTINGS: Final = "settings"
ORIGIN: Final = "client_panel"
PERIOD_SEC = 0.25
# How long an answer to something the player typed or pressed stays.
NOTICE_SEC = 8.0
MAX_ROWS = 40
MAX_TEXT = 200
# What the client takes (ro_client/src/plugins/plugin_ui.cpp): an option goes back to us as it is, so one that would
# have to be cut or cleaned makes it refuse the whole panel.
MAX_OPTIONS = 64
OPTION_BYTES = 96
_UNSEEN = re.compile(r"[\x00-\x1f\x7f-\x9f\u200b-\u200f\u2028-\u202e\u2060-\u2069\ufeff]")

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
        {"type": "pair", "label": "方案", "value": view.plan},
        {"type": "pair", "label": "操作的是", "value": view.hands},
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


def fits_in_a_list(name: str) -> bool:
    return 0 < len(name.encode()) <= OPTION_BYTES and not _UNSEEN.search(name)


def choices_of(names: Sequence[str], current: str) -> tuple[tuple[str, ...], int]:
    """The plans that the list in the game shows, and how many it leaves out. ``names``: the player's own come first."""
    good = [name for name in dict.fromkeys(names) if fits_in_a_list(name)]
    left_out = len(set(names)) - len(good)
    # The last row of a list that does not hold them all tells so.
    room = MAX_OPTIONS if len(good) <= MAX_OPTIONS and not left_out else MAX_OPTIONS - 1
    shown = good[:room]
    if current in good and current not in shown:
        shown[-1] = current
    return tuple(shown), left_out + len(good) - len(shown)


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
        tell: Callable[[str], object] = lambda _: None,
        period_sec: float = PERIOD_SEC,
    ) -> None:
        self._session, self._post, self._view = session, post, view
        self._profiles, self._rows, self._period = profiles, rows, period_sec
        # Why this run can never play, for the player; None: it can.
        self._locked = locked
        # Opens the player's settings for changing; None: this run reads none.
        self._open_settings = open_settings
        # Into the log.
        self._tell = tell
        self._told: set[str] = set()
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
        # The row that tells of the plans that are not in the list, and the plan in use when it was made.
        self._more: str | None = None
        self._listed_for = ""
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
                    view = self._view()
                    if self._generation != self._session.epochs.generation or self._lacks(view.profile_name):
                        await self._register(view.profile_name)
                    await self._show(view)
            await asyncio.sleep(self._period)

    def _may(self, permission: str, method: str) -> bool:
        granted = self._session.granted
        return self._session.hello.can(method) and (granted is None or permission in granted)

    def _lacks(self, plan: str) -> bool:
        """Another plan was chosen, in the console for one, and the list in the game had no room for it."""
        return self._more is not None and plan != self._listed_for and plan not in self._names and fits_in_a_list(plan)

    def _list_plans(self, current: str) -> None:
        every = tuple(self._profiles())
        self._names, left_out = choices_of(every, current)
        self._more = f"另有 {left_out} 個方案，請在主控台按 F5 選" if left_out else None
        self._listed_for = current
        if bad := [_UNSEEN.sub("?", name) for name in every if not fits_in_a_list(name)]:
            names = "」「".join(bad)
            self._once(f"遊戲裡的面板選不到方案「{names}」：名稱最多 {OPTION_BYTES // 3} 個中文字，不能有看不見的字")

    def _once(self, text: str) -> None:
        if text not in self._told:
            self._told.add(text)
            self._tell(text)

    async def _register(self, current: str) -> None:
        generation = self._session.epochs.generation
        self._list_plans(current)
        controls: list[Row] = [{"id": id_, "type": "button", "label": label} for id_, label in _BUTTONS]
        if self._open_settings is not None:
            controls.append({"id": SETTINGS, "type": "button", "label": "打開設定檔"})
        if self._locked is None:
            controls.append({"id": "active", "type": "toggle", "label": "自動操作"})
        if self._names:
            options = [*self._names, *filter(None, [self._more])]
            controls.append({"id": "profile", "type": "select", "label": "方案", "options": options})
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
            self._once(f"遊戲裡的面板或快捷指令不能用：{error.message}")
            return False
        return True

    async def _show(self, view: DashboardView) -> None:
        if self._has_panel:
            try:
                rows = [_short(row) for row in self._rows(view)][: MAX_ROWS - 2]
            except Exception as error:
                # The panel goes on, or its buttons would show the state of long ago.
                rows = [{"type": "text", "text": f"面板內容出錯：{fault_text(error)}", "tone": "bad"}]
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
                self._say(f"打不開設定檔：{error_text(error)}")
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
        if control == "profile" and value is not None and value == self._more:
            self._say("其他方案請在主控台按 F5 選")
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
