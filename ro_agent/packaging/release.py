"""A built plugin folder: its list of files, putting it into a ro-agent folder, and going back to the one before.

    python packaging/release.py check PLUGIN_FOLDER
    python packaging/release.py install PLUGIN_FOLDER HOME_FOLDER
    python packaging/release.py rollback HOME_FOLDER

HOME_FOLDER is laid out as ro_agent.home tells and is made when it is missing. Only the program, the templates, the
starter and the readme in it are ever replaced: the settings, plans, accounts and records are the player's. Files that
somebody put into the program's folder itself are carried over.
"""

from __future__ import annotations

import argparse
import contextlib
import hashlib
import json
import shutil
import sys
from collections.abc import Sequence
from pathlib import Path

from ro_agent.home import SETTINGS, Home, prepare

PLUGIN_ID = "ro-agent"
LIST = "files.json"


class ReleaseError(Exception):
    """For the person at the keyboard. Nothing was changed, unless it says so."""


def files_in(folder: Path) -> dict[str, Path]:
    return {path.relative_to(folder).as_posix(): path for path in sorted(folder.rglob("*")) if path.is_file()}


def digest(path: Path) -> str:
    with path.open("rb") as file:
        return hashlib.file_digest(file, "sha256").hexdigest()


def write_list(folder: Path, version: str) -> None:
    files = {name: digest(path) for name, path in files_in(folder).items() if name != LIST}
    text = json.dumps({"version": version, "files": files}, ensure_ascii=False, indent=1)
    (folder / LIST).write_text(text + "\n", encoding="utf-8", newline="\n")


def read_list(folder: Path) -> dict[str, str]:
    try:
        files = json.loads((folder / LIST).read_text(encoding="utf-8"))["files"]
        return {str(name): str(value) for name, value in files.items()}
    except (OSError, ValueError, KeyError, TypeError, AttributeError):
        raise ReleaseError(f"{folder} 不是完整的 ro-agent 發行資料夾（讀不到 {LIST}）") from None


def differences(folder: Path) -> tuple[list[str], list[str]]:
    """Files of the release that are missing or changed, and files that are not part of it."""
    listed, there = read_list(folder), files_in(folder)
    broken = [name for name, value in listed.items() if name not in there or digest(there[name]) != value]
    return broken, [name for name in there if name not in listed and name != LIST]


def _is_foreign(home: Home) -> bool:
    """Somebody else's folder, where nothing of ours belongs."""
    if not home.folder.is_dir():
        return home.folder.exists()
    ours = home.settings.exists() or (home.plugins / PLUGIN_ID).exists()
    return not ours and any(home.folder.iterdir())


def install(release: Path, folder: Path) -> list[str]:
    """Gives what there is to tell. The version before stays in program/.previous."""
    release, home = release.resolve(), Home(folder.resolve())
    broken, _ = differences(release)
    if broken:
        raise ReleaseError(f"發行資料夾不完整：{'、'.join(broken[:5])}")
    if _is_foreign(home):
        raise ReleaseError(
            f"{home.folder} 裡面有別的東西，又不是 ro-agent 資料夾（沒有 {SETTINGS}）。請指定新的或空的資料夾"
        )
    plugins = home.plugins
    target, before, new = plugins / PLUGIN_ID, plugins / ".previous" / PLUGIN_ID, plugins / ".new" / PLUGIN_ID
    if release.is_relative_to(plugins) or plugins.is_relative_to(release):
        raise ReleaseError(f"來源和 {plugins} 互相包含，請從別的地方安裝")
    told: list[str] = []
    changed, extra = differences(target) if target.exists() else ([], [])
    shutil.rmtree(new.parent, ignore_errors=True)
    try:
        shutil.copytree(release, new)
        for name in extra:
            if not (new / name).exists():
                (new / name).parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(target / name, new / name)
                told.append(f"保留你放的檔案：{name}")
        if target.exists():
            aside = _aside(before)
            older = [(before, aside)] if before.exists() else []
            # Fails as a whole while the program runs: Windows does not move a folder with an open file.
            _move([*older, (target, before), (new, target)], target)
            shutil.rmtree(aside, ignore_errors=True)
        else:
            _move([(new, target)], target)
    finally:
        shutil.rmtree(new.parent, ignore_errors=True)
        # Goes only when it is empty: what a failed first install leaves must not look like somebody else's folder.
        with contextlib.suppress(OSError):
            plugins.rmdir()
    _renew(home)
    told += [
        f"你改過隨附的 {name}，新版用回原本的內容，舊的在 {before}" for name in changed if (before / name).exists()
    ]
    return told


def _renew(home: Home) -> None:
    """The templates and the starter belong to the version that is in place now."""
    try:
        prepare(home, home.plugins / PLUGIN_ID / "presets", renew=True)
    except OSError as error:
        raise ReleaseError(f"程式已經換好，但寫不進 {error.filename}（{error.strerror}），範本可能還是舊的") from None


def _aside(before: Path) -> Path:
    """Where a version lies while two others change places. What an earlier run has left there goes."""
    aside = before.with_name(f"{before.name}.old")
    shutil.rmtree(aside, ignore_errors=True)
    before.parent.mkdir(parents=True, exist_ok=True)
    return aside


def _move(steps: Sequence[tuple[Path, Path]], target: Path) -> None:
    """All of these renames or none of them. Nothing is deleted when one fails: it may be the only version there is."""
    done: list[tuple[Path, Path]] = []
    try:
        for old, new in steps:
            old.replace(new)
            done.append((old, new))
    except OSError as error:
        stuck = []
        for old, new in reversed(done):
            try:
                new.replace(old)
            except OSError:
                stuck.append(f"{new} 要改回 {old}")
        if stuck:
            raise ReleaseError(
                f"換不掉 {target}（{error.strerror}），也搬不回原位。沒有刪掉任何東西，"
                f"請關閉遊戲和 ro-agent，自己依序改回資料夾名稱：{'；'.join(stuck)}"
            ) from None
        raise ReleaseError(f"換不掉 {target}（{error.strerror}）。請先關閉遊戲和 ro-agent 再試一次") from None


def roll_back(folder: Path) -> None:
    """Changes places with the version before, so doing it twice changes nothing."""
    home = Home(folder.resolve())
    target, before = home.plugins / PLUGIN_ID, home.plugins / ".previous" / PLUGIN_ID
    if not before.exists():
        raise ReleaseError("沒有前一版可以退回")
    read_list(before)
    if target.exists():
        aside = _aside(before)
        _move([(target, aside), (before, target), (aside, before)], target)
    else:
        _move([(before, target)], target)
    _renew(home)


def main() -> int:
    parser = argparse.ArgumentParser(description="檢查、安裝或退回 ro-agent 發行資料夾")
    commands = parser.add_subparsers(dest="command", required=True)
    plugin = ("plugin", "PLUGIN_FOLDER", "build.py 產生的發行資料夾")
    home = ("home", "HOME_FOLDER", "玩家的 ro-agent 資料夾，安裝時沒有就建立")
    for name, about, words in (
        ("check", "檢查發行資料夾是否完整", (plugin,)),
        ("install", "安裝或更新，不動玩家的設定、方案、帳號和紀錄", (plugin, home)),
        ("rollback", "換回前一版，再做一次就換回來", (home,)),
    ):
        command = commands.add_parser(name, help=about, description=about)
        for word, shown, meaning in words:
            command.add_argument(word, metavar=shown, type=Path, help=meaning)
    asked = parser.parse_args()
    try:
        if asked.command == "check":
            broken, extra = differences(asked.plugin)
            for name in broken:
                print(f"缺少或不同：{name}")
            for name in extra:
                print(f"不屬於發行內容：{name}")
            return 1 if broken else 0
        if asked.command == "install":
            for row in install(asked.plugin, asked.home):
                print(row)
        else:
            roll_back(asked.home)
    except (ReleaseError, OSError) as error:
        print(error, file=sys.stderr)
        return 1
    print("完成")
    return 0


if __name__ == "__main__":
    sys.exit(main())
