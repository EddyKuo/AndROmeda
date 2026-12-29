"""Where the client listens and the token for it: from stdin, a file, or the clients that run now (262 §2, 266 §2).

A token is good for one connection. It is never shown: not in a repr, an error or a log.
"""

from __future__ import annotations

import asyncio
import contextlib
import json
import os
import sys
import time
from collections.abc import Awaitable, Callable, Mapping, Sequence
from dataclasses import dataclass, field
from pathlib import Path
from typing import IO, Any

from ro_agent import PLUGIN_ID
from ro_agent.rules.error_words import error_text
from ro_agent.whole_file import write_whole

MAX_BYTES = 64 * 1024
# How often a file is looked at that a new way in is to come in.
LOOK_SEC = 0.1
# A file that is there but cannot be read for longer than this will not get better.
UNREADABLE_SEC = 2.0
# How often a window that lets nobody in is looked at again.
LOOK_AGAIN_SEC = 1.0
# A window whose file cannot be found for this long is closed. A single look may just meet the client writing it.
GONE_SEC = 2.0
# The game writes about itself up to twice a second and gives a plugin 1.5 s to say goodbye: what the file says of the
# connection that just ended is not yet news.
SETTLE_SEC = 4.0
# How long a game that does not answer may take before the player is told how long it has been; then each hour.
TELL_SEC = (300, 600, 1200, 1800)
# A game whose window has not answered for this long will not come back. Loading a large map takes seconds.
HUNG_SEC = 600.0
# Between two looks no more than this counts: the computer may have slept.
LONGEST_LOOK_SEC = 10.0


class ConnectError(Exception):
    """For the player. Never quotes what was read."""


class ConnectRefused(ConnectError):
    """The player said no in the client."""


@dataclass(frozen=True, slots=True)
class Details:
    port: int
    token: str = field(repr=False)


def parse(raw: bytes, where: str) -> Details:
    problem = f"{where}的連線資訊不正確"
    data = _object(raw, problem)
    if data.get("refused") is True:
        raise ConnectRefused("你在遊戲裡拒絕了這個外掛，ro-agent 不會連線")
    port, token = data.get("port"), data.get("token")
    if not isinstance(port, int) or isinstance(port, bool) or not 0 < port < 65536:
        raise ConnectError(f"{problem}：沒有連接埠")
    if not isinstance(token, str) or not token:
        raise ConnectError(f"{problem}：沒有通行碼")
    return Details(port, token)


def _object(raw: bytes, problem: str) -> dict[str, Any]:
    if len(raw) > MAX_BYTES:
        raise ConnectError(f"{problem}：太長")
    try:
        data = json.loads(raw)
    except ValueError:
        # Without "from": the decoder's error holds the text.
        raise ConnectError(f"{problem}：內容不完整或格式不對") from None
    if not isinstance(data, dict):
        raise ConnectError(f"{problem}：內容的格式不對")
    return data


def read_stdin(stream: IO[bytes] | None = None) -> Details:
    """The one line the client writes to a plugin it starts. Blocks."""
    stream = sys.stdin.buffer if stream is None else stream
    raw = stream.readline(MAX_BYTES + 1)
    if not raw.strip():
        raise ConnectError("標準輸入沒有連線資訊。--host-stdin 是給遊戲啟動外掛用的，自己執行請改用 --attach")
    return parse(raw, "標準輸入")


def read_file(path: Path) -> Details:
    try:
        with path.open("rb") as file:
            raw = file.read(MAX_BYTES + 1)
    except OSError as error:
        raise ConnectError(f"讀不到連線檔：{path}（{error_text(error)}）") from None
    return parse(raw, f"連線檔 {path.name} ")


# --- clients that run now ----------------------------------------------------------------------


@dataclass(frozen=True, slots=True)
class Instance:
    pid: int
    # Where the port and token are; None: this client is taken, or does not let a program attach.
    connect_file: Path | None
    attached: bool = False
    tag: str | None = None
    server: str | None = None
    character: str | None = None
    job: str | None = None
    level: int | None = None
    map: str | None = None
    # The game started a ro-agent of its own, and that one is in charge.
    own_copy: bool = False

    @property
    def free(self) -> bool:
        return self.connect_file is not None and not self.attached

    @property
    def label(self) -> str:
        who = self.character or "還沒選角色"
        about = [self.job, None if self.level is None else f"Lv.{self.level}", self.map, self.server]
        rest = "　".join(text for text in about if text)
        tag = f"　[{self.tag}]" if self.tag else ""
        return f"{who}　{rest}{tag}　PID {self.pid}" if rest else f"{who}{tag}　PID {self.pid}"


# Moves all that the client keeps for the user; the client reads it too (ro_client/src/app/preferences.cpp).
DATA_DIR = "RO_CLIENT_DATA_DIR"


def settings_root(environment: Mapping[str, str] | None = None) -> Path:
    """Where the client keeps what is the user's."""
    environment = os.environ if environment is None else environment
    if chosen := environment.get(DATA_DIR):
        return Path(chosen)
    if appdata := environment.get("APPDATA"):
        root = Path(appdata)
    else:
        # inference: SDL's preference folder on the other systems, as the client uses it.
        root = Path.home() / ("Library/Application Support" if sys.platform == "darwin" else ".local/share")
    return root / "ro-research" / "ro_client"


def own_config_folder(plugin: str, environment: Mapping[str, str] | None = None) -> Path:
    """The player's own settings for a plugin, the ``config_dir`` a client tells it."""
    return settings_root(environment) / "plugins" / plugin / "config"


def instances_folder(environment: Mapping[str, str] | None = None) -> Path:
    """The same place whatever settings a client runs with, so that several are found together."""
    return settings_root(environment) / "runtime" / "instances"


def find_instances(folder: Path, alive: Callable[[int], bool] | None = None) -> list[Instance]:
    """Files of clients that ended without tidying up are passed over, and so is what cannot be read."""
    try:
        paths = sorted(p for p in folder.iterdir() if p.suffix == ".json")
    except OSError:
        return []
    found = []
    for path in paths:
        try:
            with path.open("rb") as file:
                instance = _instance(_object(file.read(MAX_BYTES + 1), path.name))
        except (OSError, ConnectError):
            continue
        if instance is not None and (_wrote(instance.pid, path) if alive is None else alive(instance.pid)):
            found.append(instance)
    return found


def _wrote(pid: int, path: Path) -> bool:
    """It runs, and did so when the file was written. Windows gives a number out again: after a crash the game of
    then was another program, and we waited for a window that is not there."""
    if not is_alive(pid) or (since := started_at(pid)) is None:
        return is_alive(pid)
    try:
        return since <= path.stat().st_mtime + CLOCK_SEC
    except OSError:
        return False


def _instance(data: Mapping[str, Any]) -> Instance | None:
    def text(key: str) -> str | None:
        value = data.get(key)
        return value if isinstance(value, str) and value else None

    pid, level, job, own = data.get("hostPid"), data.get("level"), data.get("job"), data.get("ownPlugins")
    if not isinstance(pid, int) or isinstance(pid, bool) or pid <= 0:
        return None
    file = text("connectFile")
    return Instance(
        pid=pid,
        connect_file=Path(file) if file and Path(file).is_absolute() else None,
        attached=data.get("attached") is True,
        tag=text("instanceTag"),
        server=text("server"),
        character=text("characterName"),
        job=str(job) if isinstance(job, str | int) and job != "" else None,
        level=level if isinstance(level, int) else None,
        map=text("map"),
        own_copy=isinstance(own, list) and PLUGIN_ID in own,
    )


# So much may lie between the clock of the files and that of the processes.
CLOCK_SEC = 2.0

# The command is the client's (plugin_ui_window.cpp).
OFFER = "在遊戲裡輸入 /plugin attach ro-agent"

BROKEN = "和遊戲的連線斷了，正在等遊戲重新開放連線，接上後會自己繼續"
TAKEN = "遊戲還沒放開上一條連線（可能在載入，或另一個 ro-agent 連著），正在等，放開後會自己接上"
HUNG = "遊戲視窗沒有回應，正在等它恢復"
OWN_COPY = "遊戲自己開的 ro-agent 正在操作。在這裡按 F1 就由這個視窗接手"
CLOSED = "ro-agent 在遊戲裡停止了，正在等。在遊戲按「開始」，或在這裡按 F1，就會接回來"


def choose_instance(
    found: Sequence[Instance],
    *,
    pid: int | None = None,
    character: str | None = None,
    tag: str | None = None,
    ask: Callable[[Sequence[Instance]], Instance | None] | None = None,
) -> Instance:
    """One client, or ConnectError. Never guesses: with several, ``ask`` the player."""
    named = [i for i in found if pid in (None, i.pid) and character in (None, i.character) and tag in (None, i.tag)]
    free = [i for i in named if i.free]
    # One that is taken or lets nobody in is worth waiting for: wait_until_free().
    if len(free) == 1 or (not free and len(named) == 1):
        return (free or named)[0]
    if free:
        chosen = ask(free) if ask is not None else None
        if chosen is not None:
            return chosen
        raise ConnectError("有好幾個遊戲視窗，請用 --attach PID、--character 或 --instance 指定：" + _list(free))
    if named:
        raise ConnectError("這幾個遊戲視窗都沒有在等連線，請用 --attach PID 或 --character 指定：" + _list(named))
    if found:
        raise ConnectError("沒有符合條件的遊戲視窗。現在開著的有：" + _list(found))
    raise ConnectError("找不到開著的遊戲。請先開啟遊戲，或改用 --launch")


def _list(found: Sequence[Instance]) -> str:
    return "".join(f"\n  {i.label}" for i in found)


def started_at(pid: int) -> float | None:
    """When the program with this number began, as ``time.time`` counts. None: Windows does not say."""
    if sys.platform != "win32":
        return None
    import ctypes
    from ctypes import wintypes

    query = 0x1000
    kernel = ctypes.WinDLL("kernel32")
    kernel.OpenProcess.restype = wintypes.HANDLE
    times = [wintypes.FILETIME() for _ in range(4)]
    kernel.GetProcessTimes.argtypes = (wintypes.HANDLE, *(ctypes.POINTER(wintypes.FILETIME),) * 4)
    kernel.CloseHandle.argtypes = (wintypes.HANDLE,)
    if not (handle := kernel.OpenProcess(query, False, pid)):
        return None
    try:
        if not kernel.GetProcessTimes(handle, *(ctypes.byref(each) for each in times)):
            return None
    finally:
        kernel.CloseHandle(handle)
    # Tenths of a microsecond since 1601.
    ticks: int = (times[0].dwHighDateTime << 32) | times[0].dwLowDateTime
    return ticks / 10_000_000 - 11_644_473_600


def is_alive(pid: int) -> bool:
    if sys.platform != "win32":
        try:
            os.kill(pid, 0)
        except ProcessLookupError:
            return False
        except PermissionError:
            return True
        return True
    import ctypes

    # os.kill would end the process on Windows.
    query, still_active = 0x1000, 259
    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    kernel.OpenProcess.restype = ctypes.c_void_p
    kernel.GetExitCodeProcess.argtypes = (ctypes.c_void_p, ctypes.POINTER(ctypes.c_ulong))
    kernel.CloseHandle.argtypes = (ctypes.c_void_p,)
    handle = kernel.OpenProcess(query, False, pid)
    if not handle:
        access_denied = 5
        return ctypes.get_last_error() == access_denied
    try:
        code = ctypes.c_ulong()
        return bool(kernel.GetExitCodeProcess(handle, ctypes.byref(code))) and code.value == still_active
    finally:
        kernel.CloseHandle(handle)


def is_hung(pid: int) -> bool:
    """What Windows calls "not responding": a window of this program has not taken a message for 5 seconds."""
    if sys.platform != "win32":
        return False
    import ctypes
    from ctypes import wintypes

    user = ctypes.WinDLL("user32")
    user.GetWindowThreadProcessId.argtypes = (wintypes.HWND, ctypes.POINTER(wintypes.DWORD))
    user.IsHungAppWindow.argtypes = (wintypes.HWND,)
    found = False

    def look(window: int, _: int) -> bool:
        nonlocal found
        owner = wintypes.DWORD()
        user.GetWindowThreadProcessId(window, ctypes.byref(owner))
        found = found or (owner.value == pid and bool(user.IsHungAppWindow(window)))
        return not found

    user.EnumWindows(ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)(look), 0)
    return found


def how_long(seconds: float) -> str:
    """In steps, because each new text is a row in the log. Nothing while it is not long yet."""
    if seconds >= 3600:
        return f"（已經等了 {int(seconds // 3600)} 小時）"
    passed = [step for step in TELL_SEC if step <= seconds]
    return f"（已經等了 {passed[-1] // 60} 分鐘）" if passed else ""


class TokenFile:
    """A file that the client writes anew after each connection (262 §4), and each way in that it held, once."""

    def __init__(self, path: Path, running: Callable[[], bool] = lambda: True) -> None:
        """``running``: whether the client that writes it is still there. An attach file does not tell who that is."""
        self._path, self._running = path, running
        self._used: Details | None = None

    async def next(self, wait_sec: float | None = None, *, must_exist: bool = False) -> Details | None:
        """The way in that was not used yet. None: the client has ended, or none came within ``wait_sec``.
        ``must_exist``: the file was there already, so that without it there is nothing to wait for.

        Raises ConnectRefused when the player said no, ConnectError when the file stays as it cannot be read."""
        now = asyncio.get_running_loop().time
        end = None if wait_sec is None else now() + wait_sec
        unreadable_since: float | None = None
        while self._running():
            if must_exist or self._path.exists():
                try:
                    # Half written is not possible: the client renames it into place.
                    details = read_file(self._path)
                except ConnectRefused:
                    raise
                except ConnectError:
                    # Windows lets nobody open it at the moment it is put there.
                    unreadable_since = now() if unreadable_since is None else unreadable_since
                    if now() - unreadable_since >= UNREADABLE_SEC:
                        raise
                else:
                    unreadable_since = None
                    if details != self._used:
                        self._used = details
                        return details
            if end is not None and now() >= end:
                break
            await asyncio.sleep(LOOK_SEC)
        return None


def why_not_in(window: Instance | None) -> str:
    """What a window that lets nobody in waits for, for the player."""
    if window is None or window.free:
        return BROKEN
    if window.attached:
        return TAKEN
    return OWN_COPY if window.own_copy else CLOSED


def ask_for_place(pid: int) -> None:
    """Asks the game to let us in. It does so when it was started from outside, or its own copy runs; else not."""
    with contextlib.suppress(OSError):
        write_whole(instances_folder() / f"{pid}.attach", json.dumps({"plugin": PLUGIN_ID}))


def window_of(pid: int) -> Instance | None:
    return next((i for i in find_instances(instances_folder()) if i.pid == pid), None)


async def wait_until_free(window: Instance, tell: Callable[[str], None]) -> Instance:
    """Until the window lets us in, however long that takes. Raises ConnectError when the game is closed."""
    told: str | None = None
    seen = time.monotonic()
    while not window.free:
        if window.attached:
            text = TAKEN
        else:
            await asyncio.to_thread(ask_for_place, window.pid)
            text = "遊戲自己開的 ro-agent 正在操作，請它讓位給這個視窗…" if window.own_copy else "請遊戲開放連線…"
            text += f"（一直沒有反應的話，{OFFER}）"
        if text != told:
            told = text
            tell(text)
        await asyncio.sleep(LOOK_AGAIN_SEC)
        now = await asyncio.to_thread(window_of, window.pid)
        if now is not None:
            window, seen = now, time.monotonic()
        elif time.monotonic() - seen >= GONE_SEC:
            raise ConnectError("那個遊戲視窗已經關掉了，請重新開始")
    return window


class WayBack:
    """Gives every new way in to one client for as long as that client runs, and says meanwhile what it waits for."""

    def __init__(
        self,
        look: Callable[[float], Awaitable[Details | None]],
        running: Callable[[], bool] | None = None,
        pid: int | None = None,
    ) -> None:
        self._look, self._running = look, running
        # Known from the greeting at the latest. Without it there is nobody to wait for.
        self.pid = pid
        self.waiting = BROKEN
        # Ending a game that hangs, so that it is started again. Only for one that is ours and was to go on playing.
        self.may_end: Callable[[], bool] = lambda: False
        self.end: Callable[[], object] = lambda: None

    @property
    def running(self) -> bool:
        if self._running is not None:
            return self._running()
        return self.pid is not None and is_alive(self.pid)

    async def next(self) -> Details | None:
        """None: the game is closed. Raises ConnectRefused when the player said no."""
        self.waiting = BROKEN
        since = last = time.monotonic()
        hung_sec = 0.0
        while True:
            try:
                details = await self._look(LOOK_AGAIN_SEC)
            except ConnectRefused:
                raise
            except ConnectError:
                # Somebody holds the file, a virus scanner for one. It is no reason to give up.
                details = None
                await asyncio.sleep(LOOK_AGAIN_SEC)
            if details is not None:
                return details
            if not self.running:
                return None
            if self.pid is None or time.monotonic() - since < SETTLE_SEC:
                continue
            why = why_not_in(await asyncio.to_thread(window_of, self.pid))
            hung = why in (BROKEN, TAKEN) and await asyncio.to_thread(is_hung, self.pid)
            now, before = time.monotonic(), last
            last = now
            hung_sec = hung_sec + min(now - before, LONGEST_LOOK_SEC) if hung else 0.0
            if hung_sec >= HUNG_SEC and self.may_end():
                self.end()
                return None
            if hung:
                why = HUNG
                why += "，一直沒有回應就關掉它重新啟動" if self.may_end() else "。一直這樣的話，請自己關掉遊戲再開始"
            # The other two wait for the player, who knows.
            self.waiting = why + how_long(now - since) if hung or why in (BROKEN, TAKEN) else why

    def ask(self) -> None:
        """The player wants this window to be the one in charge."""
        if self.pid is not None:
            ask_for_place(self.pid)
