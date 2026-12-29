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
from typing import IO, TYPE_CHECKING

from ro_agent import PLUGIN_ID, policy
from ro_agent.config.credentials import without_secrets
from ro_agent.connect import (
    ConnectError,
    Details,
    TokenFile,
    find_instances,
    instances_folder,
    settings_root,
)
from ro_agent.rules.error_words import error_text

if TYPE_CHECKING:
    from ro_agent.home import Home

DEFAULT_PORT = "6900"
CLIENT = "ro_client.exe" if sys.platform == "win32" else "ro_client"
FOLDER = "ro-agent-"
OLD_SEC = 24 * 3600
# A game that is being closed tells us first and ends a moment later.
ENDING_SEC = 1.5
# A window's name: ours is a folder too, and more bytes than this the game does not take (client_options.cpp).
NAME_LETTERS, NAME_BYTES = 40, 64
# What we set ourselves, and what would put an account on a command line that every program can read.
_OURS = (
    "--prefs",
    "--no-prefs",
    "--instance",
    "--no-plugins",
    "--skill-sweep",
    "--effect-sweep",
    "--ui-test",
    "--pincode-ui-test",
    "--pincode-console",
    # Which screen follows a lost connection: only the game logging in again by itself leads back to us.
    "--on-disconnect",
)
_ACCOUNT = (
    "--user",
    "--password",
    "--pincode",
    "--new-pincode",
    "--login-script",
    "--resume-script",
    "--on-disconnect-script",
)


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


def make_plan(
    client: Path,
    plugins: Path,
    instance: str,
    *,
    plan: str | None = None,
    home: Home | None = None,
    server: str = "",
    game_args: Sequence[str] = (),
    again: bool = True,
    typed: Sequence[str] = (),
    allow_active: bool = False,
    own_prefs: bool = True,
    work: Path | None = None,
) -> LaunchPlan:
    """The one place where the game's command line is made up, for the start menu and for ``--launch``.

    ``typed``: what the player wrote behind ``--``. Raises ConnectError with what to tell them.
    """
    words = list(game_args)
    if server:
        try:
            host, port = parse_server(server)
        except ValueError as error:
            raise ConnectError(f"伺服器位址「{server}」不能用：{error}") from None
        words = ["--host", host, "--port", str(port), *words]
    if not again:
        # The game itself logs in again after a lost connection.
        words.append("--no-reconnect")
    # The game takes the last one of two that are the same.
    extra, name, root = check_extra([*words, *typed]), check_instance(instance), settings_root()
    told = None
    if home is not None:
        told = policy_file(root, name)
        policy.write(told, home.settings, plan)
    prefs = prepare_prefs(root, name) if own_prefs else None
    return LaunchPlan(client, plugins, name, prefs, allow_active, extra, work, told)


def parse_server(text: str) -> tuple[str, int]:
    """``host`` or ``host:port``. Raises ValueError with what to tell the player."""
    host, colon, number = text.strip().rpartition(":")
    if not colon:
        host, number = number, DEFAULT_PORT
    if not re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9.-]*", host):
        raise ValueError("位址只能有英文、數字、點和減號，例如 127.0.0.1:6900")
    if not number.isdecimal() or not 0 < int(number) < 65536:
        raise ValueError("冒號後面的連接埠要是 1 到 65535 的數字，例如 127.0.0.1:6900")
    return host, int(number)


def plugin_folder(asked: Path | None, program: Path) -> Path:
    """The folder that holds ro-agent/plugin.json: the one asked for, or that which our own folder lies in."""
    folder = (asked or program.parent).resolve()
    if not (folder / PLUGIN_ID / "plugin.json").is_file():
        raise ConnectError(
            f"{folder} 裡沒有 {PLUGIN_ID}/plugin.json，請重新安裝整個 ro-agent 資料夾，或用 --plugin-dir 指定外掛資料夾"
        )
    return folder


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
            raise ConnectError(
                f"{name} 不能寫在命令列，別的程式看得到。請寫在「設定.yaml」的帳號那一段（account）或環境變數"
            )
        if name in _OURS or name.startswith("--plugin"):
            raise ConnectError(f"{name} 由 ro-agent 自己決定，不能另外指定")
    return tuple(extra)


def check_instance(name: str) -> str:
    if not re.fullmatch(r"[\w-][\w .-]*", name) or name != name.strip(" ."):
        raise ConnectError(f"視窗名稱「{name}」不能用，請用文字、數字、減號或底線")
    if len(name) > NAME_LETTERS or len(name.encode()) > NAME_BYTES:
        raise ConnectError(f"視窗名稱「{name}」太長，中文最多 {NAME_BYTES // 3} 個字，英文和數字最多 {NAME_LETTERS} 個")
    return name


def take_settings_along(settings_root: Path, before: str, instance: str) -> None:
    """The window of a plan was called ``before`` once: its settings are the new one's too. They are copied, for they
    may be those of another plan as well. An OSError is not passed over: the player would begin without them."""
    old, new = (settings_root / "instances" / name for name in (before, instance))
    if before == instance or new.exists() or not old.is_dir():
        return
    # Whole or not at all. No window can have a name with a dot in front.
    half = new.with_name(f".{instance}.{os.getpid()}.tmp")
    try:
        shutil.copytree(old, half)
        half.rename(new)
    finally:
        shutil.rmtree(half, ignore_errors=True)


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
        self._tokens = TokenFile(self._ipc_file, lambda: self.running)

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
                raise ConnectError(f"無法啟動遊戲：{error_text(error)}") from None

    async def next_details(self, wait_sec: float | None = None) -> Details | None:
        """See ``TokenFile.next``."""
        return await self._tokens.next(wait_sec)

    def _last_words(self) -> str:
        code = None if self._process is None else self._process.poll()
        head = "" if code is None else f"，已經結束（代碼 {code}）"
        with contextlib.suppress(OSError):
            lines = self._log.read_bytes()[-4096:].decode("utf-8", errors="replace").splitlines()
            return head + "".join(f"\n  {line}" for line in lines[-5:])
        return head

    def end(self) -> None:
        """For a game that hangs. It has ended with a code that is not 0, as after a crash."""
        if self._process is not None and self._process.poll() is None:
            self._process.terminate()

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
