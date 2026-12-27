"""Starts a client of our own and gets the way to connect to it (262 §2, mode 2).

The client writes port and token to a file of our choosing, so from its first moment it can only be bound to us.
Only this process is ever waited for or ended.
"""

from __future__ import annotations

import asyncio
import contextlib
import os
import re
import shutil
import subprocess
import sys
import tempfile
import time
from collections.abc import Iterable, Sequence
from dataclasses import dataclass
from pathlib import Path
from typing import IO

from ro_agent.config.credentials import without_secrets
from ro_agent.connect import ConnectError, ConnectRefused, Details, find_instances, instances_folder, read_file

PLUGIN_ID = "ro-agent"
CLIENT = "ro_client.exe" if sys.platform == "win32" else "ro_client"
LOOK_SEC = 0.1
FOLDER = "ro-agent-"
OLD_SEC = 24 * 3600
# A game that is being closed tells us first and ends a moment later.
ENDING_SEC = 1.5
# A file that is there but cannot be read for longer than this will not get better.
UNREADABLE_SEC = 2.0
# What we set ourselves, and what would put an account on a command line that every program can read.
_OURS = ("--prefs", "--no-prefs", "--instance", "--no-plugins", "--skill-sweep", "--effect-sweep", "--ui-test")
_ACCOUNT = ("--user", "--password", "--login-script", "--resume-script", "--on-disconnect-script")


@dataclass(frozen=True, slots=True)
class LaunchPlan:
    client: Path
    # The folder that holds ro-agent/plugin.json.
    plugin_dir: Path
    instance: str
    # None: the client runs with --no-prefs.
    prefs: Path | None
    # Only when the player typed --allow-active for this start: never from a file, never by default.
    allow_active: bool = False
    extra: tuple[str, ...] = ()
    # Where the short-lived folder with the token and the client's words is made. None: the system's place for such.
    work: Path | None = None
    # What the player allows, from 設定.yaml (policy.py). None: the game asks, and keeps the answer itself.
    policy: Path | None = None

    def command(self, ipc_file: Path) -> list[str]:
        command = [str(self.client), "--plugin-dir", str(self.plugin_dir), "--plugin", PLUGIN_ID]
        command += ["--plugin-ipc-file", str(ipc_file), "--instance", self.instance]
        command += ["--no-prefs"] if self.prefs is None else ["--prefs", str(self.prefs)]
        if self.policy is not None:
            command += ["--plugin-policy", str(self.policy)]
        if self.allow_active:
            command += ["--plugin-allow-active", PLUGIN_ID]
        if "--online" not in self.extra:
            command.append("--online")
        return [*command, *self.extra]


def find_client(asked: Path | None, program: Path) -> Path:
    """``program``: our own folder. Installed, that is ``<client>/plugins/ro-agent``."""
    if asked is not None:
        path = asked / CLIENT if asked.is_dir() else asked
        if not path.is_file():
            raise ConnectError(f"找不到遊戲程式：{path}")
        return path.resolve()
    path = program.parent.parent / CLIENT
    if not path.is_file():
        raise ConnectError(f"找不到 {CLIENT}，請用 --client 指定它在哪裡")
    return path


def check_extra(extra: Sequence[str]) -> tuple[str, ...]:
    for word in extra:
        name = word.partition("=")[0]
        if name in _ACCOUNT:
            raise ConnectError(f"{name} 不能寫在命令列，別的程式看得到。請寫在「設定.yaml」的 account 或環境變數")
        if name in _OURS or name.startswith("--plugin"):
            raise ConnectError(f"{name} 由 ro-agent 自己決定，不能另外指定")
    return tuple(extra)


def check_instance(name: str) -> str:
    if not re.fullmatch(r"[\w-][\w .-]{0,39}", name) or name != name.strip(" ."):
        raise ConnectError(f"視窗名稱「{name}」不能用，請用文字、數字、減號或底線，最多 40 個字")
    return name


def prepare_prefs(settings_root: Path, instance: str) -> Path:
    """The client's preferences for this window alone. The first time they begin as a copy of the player's."""
    prefs = settings_root / "instances" / instance / "client.ini"
    if not prefs.exists():
        prefs.parent.mkdir(parents=True, exist_ok=True)
        with contextlib.suppress(FileNotFoundError):
            shutil.copyfile(settings_root / "preferences.ini", prefs)
    return prefs


def policy_file(settings_root: Path, instance: str) -> Path:
    """Beside the window's preferences: whoever joins this window later finds it too."""
    return settings_root / "instances" / instance / "client.policy.json"


class LaunchedClient:
    def __init__(self, plan: LaunchPlan) -> None:
        self._plan = plan
        self._work = plan.work or Path(tempfile.gettempdir())
        self._work.mkdir(parents=True, exist_ok=True)
        # Made for us alone: nobody else may read the token.
        self._folder = Path(tempfile.mkdtemp(prefix=FOLDER, dir=self._work))
        self._ipc_file = self._folder / "connect.json"
        self._log = self._folder / "client.log"
        self._process: subprocess.Popen[bytes] | None = None
        self._used: Details | None = None

    @property
    def pid(self) -> int | None:
        return None if self._process is None else self._process.pid

    @property
    def running(self) -> bool:
        return self._process is not None and self._process.poll() is None

    @property
    def exit_code(self) -> int | None:
        """None: it runs, or never did. 0: closed by somebody in the usual way."""
        return None if self._process is None else self._process.poll()

    async def start(self) -> Details:
        """Waits as long as the client runs: the first time, the player has to answer its question about the plugin.

        Raises ConnectError when the client ends, or the player says no.
        """
        await asyncio.to_thread(clear_left_behind, self._work)
        await asyncio.to_thread(self._start)
        details = await self.next_details()
        if details is None:
            raise ConnectError(f"遊戲沒有開放外掛連線{self._last_words()}")
        return details

    def _start(self) -> None:
        with _open_log(self._log) as log:
            try:
                self._process = subprocess.Popen(
                    self._plan.command(self._ipc_file),
                    stdin=subprocess.DEVNULL,
                    stdout=log,
                    stderr=subprocess.STDOUT,
                    env=without_secrets(os.environ),
                    # No console at all: Windows ends everything that shares ours when our window is closed, and an
                    # unseen one of its own would be one more conhost.exe for as long as the game runs.
                    creationflags=getattr(subprocess, "DETACHED_PROCESS", 0),
                )
            except OSError as error:
                raise ConnectError(f"無法啟動遊戲：{error.strerror or type(error).__name__}") from None

    async def next_details(self, wait_sec: float | None = None) -> Details | None:
        """The way in that was not used yet; the client writes a new one after each connection. None: there is none."""
        now = asyncio.get_running_loop().time
        end = None if wait_sec is None else now() + wait_sec
        unreadable_since: float | None = None
        while self.running:
            if self._ipc_file.exists():
                try:
                    # Half written is not possible: the client renames it into place.
                    details = read_file(self._ipc_file)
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

    def _last_words(self) -> str:
        code = None if self._process is None else self._process.poll()
        head = "" if code is None else f"，已經結束（代碼 {code}）"
        with contextlib.suppress(OSError):
            lines = self._log.read_bytes()[-4096:].decode("utf-8", errors="replace").splitlines()
            return head + "".join(f"\n  {line}" for line in lines[-5:])
        return head

    async def close(self, *, end_client: bool = False) -> None:
        """The game stays open unless asked: the player's character is in it."""
        process = self._process
        if end_client and process is not None and process.poll() is None:
            process.terminate()
            with contextlib.suppress(subprocess.TimeoutExpired):
                await asyncio.to_thread(process.wait, 5)
        elif process is not None:
            with contextlib.suppress(subprocess.TimeoutExpired):
                await asyncio.to_thread(process.wait, ENDING_SEC)
        if self.running:
            # The client goes on offering a way in through this folder, for --attach. It removes the file and, once it
            # is empty, the folder at its own end (--plugin-ipc-file).
            with contextlib.suppress(OSError):
                await asyncio.to_thread(self._log.unlink, missing_ok=True)
        else:
            await asyncio.to_thread(shutil.rmtree, self._folder, ignore_errors=True)


def _open_log(path: Path) -> IO[bytes]:
    if sys.platform != "win32":
        return path.open("wb")
    import _winapi
    import msvcrt

    # Shared for deleting, which open() does not do: the client holds it as long as it runs, and we may end first.
    share = 1 | 2 | 4
    create_always, normal = 2, 0x80
    handle = _winapi.CreateFile(str(path), _winapi.GENERIC_WRITE, share, 0, create_always, normal, 0)
    return open(msvcrt.open_osfhandle(handle, os.O_WRONLY | os.O_BINARY), "wb")


def clear_left_behind(folder: Path, live: Iterable[Path | None] | None = None, now: float | None = None) -> None:
    """Folders of runs that were ended by force. Those of the last day stay: their game may still be open."""
    if live is None:
        live = [instance.connect_file for instance in find_instances(instances_folder())]
    used = {file.parent for file in live if file is not None}
    before = (time.time() if now is None else now) - OLD_SEC
    for old in folder.glob(f"{FOLDER}*"):
        with contextlib.suppress(OSError):
            if old in used or old.is_symlink() or not old.is_dir():
                continue
            if max(path.stat().st_mtime for path in (old, *old.iterdir())) < before:
                shutil.rmtree(old, ignore_errors=True)
