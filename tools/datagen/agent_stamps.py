"""What the generated files of ro_agent were made from (agent_stamps.json), so that a stale one is noticed at once.

Every build_agent_*.py writes and checks its files with ``finish``. That also notes the digest of everything in Git that
the generator has read, of its own code and of what it wrote, and the commit of rAthena. ``stale`` compares the notes
with the files of today; it needs neither rAthena nor the tables in build/, and takes less than a second.
ro_agent/tests/unit/config/test_generated_data.py runs it.

It cannot see a change of the tables in build/ (names from the game files, agent_catalog.tsv) nor local changes inside
of upstream/rathena: check_agent_data.py makes everything anew and compares.
"""

from __future__ import annotations

import hashlib
import json
import subprocess
import sys
from collections.abc import Iterable, Mapping
from pathlib import Path
from typing import Any

ROOT = Path(__file__).resolve().parents[2]
STAMPS = Path(__file__).with_name("agent_stamps.json")
RATHENA = "upstream/rathena"
#: Estimates over all that the others make. One more point of STR in a build moves them by a hair, and they take some
#: minutes: so they may be older than their sources, and are made anew with ``check_agent_data.py --fix --all`` before
#: a release. What was written may not be changed by hand here either.
LATER = frozenset({"build_agent_grounds.py", "build_agent_one_map.py"})

BY_HAND = "is not what the generator wrote"

_opened: set[Path] = set()
_listed: set[Path] = set()


def digest(text: bytes) -> str:
    # Git gives the same file other line ends on another computer.
    return hashlib.sha256(text.replace(b"\r\n", b"\n")).hexdigest()[:16]


def _name(path: Path) -> str:
    return path.relative_to(ROOT).as_posix()


# --- while a generator runs --------------------------------------------------------------------------------------


def watch() -> None:
    """From here on every file that is opened and every folder that is listed below ROOT is noted. A generator calls it
    before it reads anything, so nobody has to keep a list of what each one reads."""

    def hear(event: str, args: tuple[Any, ...]) -> None:
        if event not in ("open", "os.listdir", "os.scandir") or not isinstance(args[0], str | Path):
            return
        path = Path(args[0])
        if path.is_absolute() and path.is_relative_to(ROOT):
            (_opened if event == "open" else _listed).add(path)

    sys.addaudithook(hear)


def _in_git(root: Path) -> set[Path]:
    """What is in Git, or will be with the next commit."""
    command = ["git", "ls-files", "-z", "--cached", "--others", "--exclude-standard"]
    done = subprocess.run(command, cwd=root, capture_output=True, check=True)
    return {root / name for name in done.stdout.decode("utf-8").split("\0") if name}


def _tables_of(modules: Iterable[Path]) -> set[Path]:
    """rules/x_table.py reads rules/tables/x.json while it is imported, and that is before ``watch`` hears of it. Who
    imports the module needs the numbers."""
    names = ((path, path.stem.removesuffix("_table")) for path in modules if path.stem.endswith("_table"))
    return {table for path, name in names if (table := path.parent / "tables" / f"{name}.json").is_file()}


def _stamp(made: Mapping[Path, str], partly: Iterable[Path], rathena: Path) -> dict[str, Any]:
    ours = _in_git(ROOT)
    modules = {Path(m.__file__).resolve() for m in list(sys.modules.values()) if getattr(m, "__file__", None)}
    read = {path for path in _opened if path.suffix not in (".py", ".pyc")} & ours
    # A hand-written file that is new belongs to it as much as one that is changed.
    folders = {f"{_name(path.parent)}/*{path.suffix}" for path in read if path.parent in _listed}
    read |= {path for folder in folders for path in ROOT.glob(folder)} & ours
    read |= _tables_of(modules) & ours
    read |= {path for path in modules & ours if path.name not in ("__init__.py", Path(__file__).name)}
    commit = subprocess.run(["git", "rev-parse", "HEAD"], cwd=rathena, capture_output=True, check=True).stdout
    return {
        "rathena": commit.decode().strip(),
        "folders": sorted(folders),
        "from": {_name(path): digest(path.read_bytes()) for path in sorted(read - {*made, *partly, STAMPS})},
        "made": {_name(path): digest(text.encode()) for path, text in sorted(made.items())},
    }


def finish(
    made: Mapping[Path, str], rathena: Path, check: bool, done: str, partly: Mapping[Path, str] | None = None
) -> int:
    """The end of every generator: writes the files, or with ``check`` only tells whether they are as they should be.
    ``partly``: files with a part that is written by hand, so that is not noted. The exit code."""
    name = Path(sys.argv[0]).name
    stamps, stamp = read_stamps(), _stamp(made, partly or (), rathena)
    files = {**made, **(partly or {})}
    if check:
        stale_files = [
            path for path, text in files.items() if not path.is_file() or path.read_text(encoding="utf-8") != text
        ]
        for path in stale_files:
            print(f"stale: {path}")
        if not stale_files and stamps.get(name) != stamp:
            print(f"the files are up to date, but {STAMPS.name} is not: run it once without --check")
            return 1
        if not stale_files:
            print("up to date")
        return int(bool(stale_files))
    for path, text in files.items():
        path.write_text(text, encoding="utf-8", newline="\n")
    stamps[name] = stamp
    text = json.dumps(dict(sorted(stamps.items())), ensure_ascii=False, indent=1) + "\n"
    STAMPS.write_text(text, encoding="utf-8", newline="\n")
    print(done)
    return 0


# --- afterwards --------------------------------------------------------------------------------------------------


def read_stamps() -> dict[str, Any]:
    found: dict[str, Any] = json.loads(STAMPS.read_text(encoding="utf-8")) if STAMPS.is_file() else {}
    return found


def in_order(stamps: Mapping[str, Any]) -> list[str]:
    """Whoever reads what another one makes comes after it."""
    order: list[str] = []

    def put(name: str, waiting: tuple[str, ...] = ()) -> None:
        if name in order:
            return
        assert name not in waiting, f"{name} needs what it makes itself: {waiting}"
        for other, stamp in stamps.items():
            if other != name and stamp["made"].keys() & stamps[name]["from"].keys():
                put(other, (*waiting, name))
        order.append(name)

    for name in stamps:
        put(name)
    return order


def _rathena_now(root: Path) -> str | None:
    """The commit that Git has for the submodule; None: this is no working tree."""
    done = subprocess.run(["git", "ls-files", "-s", RATHENA], cwd=root, capture_output=True, text=True, check=False)
    return done.stdout.split()[1] if done.returncode == 0 and done.stdout else None


def stale(stamps: Mapping[str, Any], root: Path = ROOT) -> dict[str, list[str]]:
    """Generator to why it has to be run again."""
    found: dict[str, list[str]] = {}
    now: dict[str, str | None] = {}
    rathena = _rathena_now(root)

    def digest_of(name: str) -> str | None:
        if name not in now:
            path = root / name
            now[name] = digest(path.read_bytes()) if path.is_file() else None
        return now[name]

    def changed(files: Mapping[str, str]) -> Iterable[str]:
        return (name for name, was in files.items() if digest_of(name) != was)

    for generator, stamp in stamps.items():
        why = [f"{name} is changed" if now[name] else f"{name} is gone" for name in changed(stamp["from"])]
        there = {path.relative_to(root).as_posix() for folder in stamp["folders"] for path in root.glob(folder)}
        there |= {path.relative_to(root).as_posix() for path in _tables_of(root / name for name in stamp["from"])}
        why += [f"{name} is new" for name in sorted(there - stamp["from"].keys() - stamp["made"].keys())]
        why += [f"{name} {BY_HAND}" for name in changed(stamp["made"])]
        if rathena not in (None, stamp["rathena"]):
            why.append(f"{RATHENA} is at another commit")
        if why:
            found[generator] = why
    return found


def at_once(found: Mapping[str, list[str]]) -> dict[str, list[str]]:
    """What of ``stale`` cannot wait: all but the age of LATER."""
    left = {
        name: [reason for reason in why if name not in LATER or reason.endswith(BY_HAND)]
        for name, why in found.items()
    }
    return {name: why for name, why in left.items() if why}
