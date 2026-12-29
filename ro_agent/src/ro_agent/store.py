"""Where the start menu keeps what the player has chosen.

``home.SettingsFile`` is one way: all of it is in 設定.yaml, in ro-agent's own folder. ``Choices`` is the other, for a
checkout and for a program that lies in the game's plugins: there each thing has a file of its own in the client's
settings folder.
"""

from __future__ import annotations

import contextlib
import json
import re
from collections.abc import Iterator, Mapping
from pathlib import Path
from typing import TYPE_CHECKING, Any, Protocol

from ro_agent.config.credentials import FILE_NAME, Credentials, load_credentials, save_credentials
from ro_agent.config.private_file import is_private
from ro_agent.whole_file import write_whole

if TYPE_CHECKING:
    from ro_agent.home import Home


class Store(Protocol):
    @property
    def home(self) -> Home | None:
        """None: there is no 設定.yaml."""
        ...

    @property
    def config_dir(self) -> Path | None:
        """The folder with the settings, where there is no 設定.yaml."""
        ...

    @property
    def start(self) -> str:
        """The plan that a double click begins with. Empty: the menu."""
        ...

    def get(self, name: str, plan: str | None = None) -> Any:
        """The plan's own value, or else the one for all."""
        ...

    def put(self, name: str, value: Any, plan: str | None = None) -> None: ...

    def goes_by_itself(self, plan: str) -> bool:
        """The player has said there that it begins without another word."""
        ...

    # --- the game ---

    def client(self, plan: str | None = None) -> Path | None:
        """Where the game is, if that is written down."""
        ...

    def way_to(self, client: Path) -> str:
        """As it is best written down."""
        ...

    # --- the account ---

    def credentials(self, plan: str | None) -> Credentials:
        """The environment comes first. Raises ConfigError."""
        ...

    def account_place(self, plan: str | None) -> Path | None:
        """Where the account is written that this plan logs in with, never what it is."""
        ...

    def put_account(self, values: Mapping[str, str], plan: str | None = None) -> Path:
        """Gives the file that has it now. Only this user of the computer can read that."""
        ...

    def look_after_account(self, plan: str) -> str:
        """What the player has to know about who else can read it. Empty: nothing."""
        ...

    # --- plans ---

    def add_plan(self, name: str, text: str, presets: Path) -> str:
        """``text``: a shipped plan, filled in. Gives where it stands now, in words that go on behind its name."""
        ...

    def rows_of(self, plan: str) -> list[tuple[int, str]]:
        """The lines of a plan that was added, with their numbers in the file."""
        ...

    def head_of(self, plan: str) -> list[str]:
        """The lines that a plan of the player's begins with. Empty when they cannot be read."""
        ...

    def to_open(self) -> tuple[str, Path]:
        """What the player changes by hand, a file or a folder, and what to call it."""
        ...


class Choices:
    """What the menu remembers lies in the plugin's state folder: no account, and never a permission."""

    home = None
    start = ""

    def __init__(self, path: Path, config_dir: Path) -> None:
        self._path, self._config_dir = path, config_dir
        self._plans = config_dir / "profiles"
        try:
            data = json.loads(path.read_text(encoding="utf-8"))
        except (OSError, ValueError):
            data = {}
        self._data: dict[str, Any] = data if isinstance(data, dict) else {}

    @property
    def config_dir(self) -> Path:
        return self._config_dir

    def get(self, name: str, plan: str | None = None) -> Any:
        plans = self._data.get("plans")
        own = plans.get(plan) if isinstance(plans, dict) and plan is not None else None
        return own[name] if isinstance(own, dict) and name in own else self._data.get(name)

    def put(self, name: str, value: Any, plan: str | None = None) -> None:
        place = self._data if plan is None else self._data.setdefault("plans", {}).setdefault(plan, {})
        place[name] = value
        write_whole(self._path, json.dumps(self._data, ensure_ascii=False, indent=1) + "\n")

    def goes_by_itself(self, plan: str) -> bool:
        return False

    def client(self, plan: str | None = None) -> Path | None:
        kept = self.get("client", plan)
        return Path(kept) if kept else None

    def way_to(self, client: Path) -> str:
        return str(client)

    def credentials(self, plan: str | None) -> Credentials:
        return load_credentials(self._config_dir, plan)

    def account_place(self, plan: str | None) -> Path | None:
        return next(self._accounts(plan), None)

    def _accounts(self, plan: str | None) -> Iterator[Path]:
        """The plan's own comes before the one for all."""
        return (path for path in dict.fromkeys((self._secrets(plan), self._secrets(None))) if path.is_file())

    def _secrets(self, plan: str | None) -> Path:
        return self._config_dir / FILE_NAME if plan is None else self._plans / plan / FILE_NAME

    def put_account(self, values: Mapping[str, str], plan: str | None = None) -> Path:
        path = self._secrets(plan)
        given = {name: value or None for name, value in values.items()}
        save_credentials(path, Credentials(**given))
        return path

    def look_after_account(self, plan: str) -> str:
        path = self.account_place(plan)
        with contextlib.suppress(OSError):
            if path is not None and not is_private(path):
                return f"提醒：這台電腦的其他使用者也讀得到 {path}。重新輸入一次帳號就會改成只有你能讀。"
        return ""

    def add_plan(self, name: str, text: str, presets: Path) -> str:
        # The editor finds the hints for the fields from the player's folder too.
        schemas = (presets.parent / "schemas").as_uri()
        write_whole(self._file(name), re.sub(r"\$schema=\S*/schemas/", lambda _: f"$schema={schemas}/", text, count=1))
        return f"：{self._file(name)}"

    def _file(self, plan: str) -> Path:
        return self._plans / f"{plan}.yaml"

    def rows_of(self, plan: str) -> list[tuple[int, str]]:
        return list(enumerate(self._file(plan).read_text(encoding="utf-8").splitlines(), 1))

    def head_of(self, plan: str) -> list[str]:
        return lines_of(self._file(plan))

    def to_open(self) -> tuple[str, Path]:
        self._plans.mkdir(parents=True, exist_ok=True)
        return "方案", self._plans


def lines_of(file: Path) -> list[str]:
    """Empty when it cannot be read."""
    try:
        return file.read_text(encoding="utf-8-sig").splitlines()
    except (OSError, UnicodeDecodeError):
        return []
