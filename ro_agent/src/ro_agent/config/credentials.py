"""The account to log in with: from the environment or a private file, and never from the settings (265 §1).

Nothing here may show a value: not in a repr, not in an error, not even the part of a file that is wrong.
"""

from __future__ import annotations

import json
import os
from collections.abc import Mapping
from dataclasses import dataclass, fields
from pathlib import Path

from ro_agent.config import book
from ro_agent.config.profile import ConfigError, Problem
from ro_agent.config.tree import Map, Scalar
from ro_agent.config.yaml_reader import read_file
from ro_agent.engine.types import SourceRef
from ro_agent.whole_file import write_whole

FILE_NAME = "secrets.local.yaml"
# In the folder that held the accounts before 設定.yaml did: the one for every plan without its own.
SHARED = "共用"
ENVIRONMENT = {
    "user": "RO_AGENT_USER",
    "password": "RO_AGENT_PASSWORD",
    "pin": "RO_AGENT_PIN",
    "server": "RO_AGENT_SERVER",
}


@dataclass(frozen=True, slots=True, repr=False)
class Credentials:
    # None: not given.
    user: str | None = None
    password: str | None = None
    pin: str | None = None
    # Which game server: its name, or its number in the list from 0.
    server: str | None = None

    def __repr__(self) -> str:
        given = ", ".join(f.name for f in fields(self) if getattr(self, f.name) is not None)
        return f"Credentials({given or 'nothing'} given)"


def load_credentials(
    config_dir: Path | None,
    profile: str | None,
    environment: Mapping[str, str] | None = None,
    accounts: Path | None = None,
    book_file: Path | None = None,
) -> Credentials:
    """The profile's own, or else the shared one; the environment comes before both, and takes no password or PIN from
    the file of somebody else. ``book_file``: 設定.yaml, which comes before a file of its own. Raises ConfigError."""
    environment = os.environ if environment is None else environment
    given = {name: value for name, variable in ENVIRONMENT.items() if (value := environment.get(variable))}
    names = [profile] if profile else []
    if book_file is not None and (written := _written_in(book.read_whole(book_file), profile, accounts)):
        return _together(written, given)
    if accounts is not None:
        places = [(accounts / f"{name}.yaml", f"{accounts.name}/{name}.yaml") for name in (*names, SHARED)]
    elif config_dir is not None:
        labels = [*(f"profiles/{name}/{FILE_NAME}" for name in names), FILE_NAME]
        places = [(config_dir / label, label) for label in labels]
    else:
        places = []
    for path, label in places:
        if path.is_file():
            return _together(_read(path, label), given)
    return Credentials(**given)


def _together(written: Mapping[str, str], given: Mapping[str, str]) -> Credentials:
    if "user" in given and given["user"] != written.get("user", given["user"]):
        written = {name: value for name, value in written.items() if name == "server"}
    return Credentials(**{**written, **given})


def _written_in(tree: Map, profile: str | None, accounts: Path | None) -> dict[str, str]:
    """The account in 設定.yaml. A plan's own file from before is nearer than what holds for all plans."""
    own = book.plan_tree(tree, profile or "")
    if own is not None and isinstance(own.value, Map) and (values := _account_of(own.value)):
        return values
    if profile and accounts is not None and (accounts / f"{profile}.yaml").is_file():
        return {}
    return _account_of(tree)


def _account_of(chapter: Map) -> dict[str, str]:
    entry = chapter.entries.get(book.ACCOUNT)
    if entry is None:
        return {}
    if not isinstance(entry.value, Map):
        raise ConfigError([Problem("account 下面要寫 user 和 password，往右縮排", entry.at)])
    values = _values(entry.value, book.NAME)
    return values if "user" in values else {}


def save_credentials(path: Path, credentials: Credentials) -> None:
    """Writes the whole file anew, for this user of the computer alone."""
    rows = [
        "# 帳號、密碼和 PIN，沒有加密。請不要分享這個檔案，也不要傳到網路上。每個值都要加引號。",
        "#   user 帳號　password 密碼　pin 選角色時的 PIN 碼，伺服器沒有要求就不用寫",
        "#   server 登入後有好幾個伺服器時要選的那一個的名稱，只有一個就不用寫",
    ]
    for name in ENVIRONMENT:
        value = getattr(credentials, name)
        if value is not None:
            # JSON's way to quote a text is one of YAML's.
            rows.append(f"{name}: {json.dumps(value, ensure_ascii=False)}")
    write_whole(path, "\n".join(rows) + "\n", private=True)


def without_secrets(environment: Mapping[str, str]) -> dict[str, str]:
    """For programs we start: they have no need of the account."""
    ours = {name.casefold() for name in ENVIRONMENT.values()}
    return {name: value for name, value in environment.items() if name.casefold() not in ours}


def _read(path: Path, label: str) -> dict[str, str]:
    found: list[Problem] = []
    tree = read_file(path, label, found)
    if tree is None:
        # The reader's own words can quote the file; tell only the place.
        places = {problem.source for problem in found}
        raise ConfigError([Problem("寫法有錯。帳號、密碼和 PIN 都要加引號，檔案存成 UTF-8", at) for at in places])
    return _values(tree, label)


def _values(tree: Map, label: str) -> dict[str, str]:
    values: dict[str, str] = {}
    problems = []
    for name, entry in tree.entries.items():
        if name not in ENVIRONMENT:
            known = "、".join(ENVIRONMENT)
            problems.append(Problem(f"帳號這裡只能有 {known}", SourceRef(label, entry.at.line, entry.at.column)))
        elif not isinstance(entry.value, Scalar) or not isinstance(entry.value.value, str):
            # 0012 without quotes is the number 12.
            problems.append(Problem(f"「{name}」要寫成加引號的文字", entry.at))
        elif entry.value.value:
            values[str(name)] = entry.value.value
    if problems:
        raise ConfigError(problems)
    return values
