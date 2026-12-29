#!/usr/bin/env python3
"""Tells whether everything that build_agent_*.py make for ro_agent is up to date, by making it anew. With --fix the
generators whose sources have changed are run again.

  python tools/datagen/check_agent_data.py            make all of it and compare (two to five minutes)
  python tools/datagen/check_agent_data.py --quick    only what agent_stamps.py can tell by itself (under a second)
  python tools/datagen/check_agent_data.py --fix      run what --quick finds, in the right order, and write
  python tools/datagen/check_agent_data.py --fix --all    also the estimates that may be older (agent_stamps.py, LATER)

rAthena and the tables are taken from upstream/rathena and build/ of this working tree, or of the main one when this is
a further worktree; --rathena and --tables name other places. agent_catalog.tsv is not looked at: it is not in Git, and
build_tables.py makes it. Exit code 0: up to date (after --fix: now). 1: something is stale or wrong. 2: not checked.
"""

from __future__ import annotations

import argparse
import subprocess
import sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

from agent_stamps import LATER, RATHENA, ROOT, at_once, in_order, read_stamps, stale

HERE = Path(__file__).resolve().parent
CATALOG = "build_agent_catalog.py"


def generators() -> list[str]:
    return sorted(path.name for path in HERE.glob("build_agent_*.py") if path.name != CATALOG)


def found_in(name: str, inside: str) -> Path | None:
    """In this working tree or in the main one, which has the submodules and what was built."""
    common = subprocess.run(
        ["git", "rev-parse", "--path-format=absolute", "--git-common-dir"], cwd=ROOT, capture_output=True, text=True
    )
    trees = [ROOT, *([Path(common.stdout.strip()).parent] if common.returncode == 0 else [])]
    return next((tree / name for tree in trees if (tree / name / inside).exists()), None)


def run(name: str, rathena: Path, tables: Path, *more: str) -> tuple[int, str]:
    options = ["--rathena", str(rathena), *more]
    # Its own help tells: some have their options from a module that they share.
    if "--tables" in _call(name, "--help")[1]:
        options += ["--tables", str(tables)]
    return _call(name, *options)


def _call(name: str, *options: str) -> tuple[int, str]:
    command = [sys.executable, str(HERE / name), *options]
    done = subprocess.run(command, cwd=ROOT, capture_output=True, text=True, encoding="utf-8", errors="replace")
    return done.returncode, (done.stdout + done.stderr).strip()


def quick(*, everything: bool = False) -> dict[str, list[str]]:
    stamps = read_stamps()
    found = stale(stamps) if everything else at_once(stale(stamps))
    return found | {name: ["it has left no notes yet"] for name in generators() if name not in stamps}


def tell(found: dict[str, list[str]]) -> None:
    for name, why in found.items():
        print(f"{name}: {'; '.join(why[:5])}{f'; {len(why) - 5} more' if len(why) > 5 else ''}")


def fix(rathena: Path, tables: Path, *, everything: bool = False) -> int:
    runs: dict[str, int] = {}
    while found := quick(everything=everything):
        stamps = read_stamps()
        # One that is new may come too early the first time; what it reads is then new, and it is run again.
        order = in_order({name: stamp for name, stamp in stamps.items() if name in generators()})
        name = next(name for name in [*order, *generators()] if name in found)
        runs[name] = runs.get(name, 0) + 1
        if runs[name] > 3:
            print(f"{name}: still stale after three runs: {'; '.join(found[name])}")
            return 1
        code, said = run(name, rathena, tables)
        print(f"{name}: {said}", flush=True)
        if code:
            return 1
    print(f"up to date, {len(runs)} run again")
    return 0


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--quick", action="store_true", help="make nothing, only compare the notes")
    parser.add_argument("--fix", action="store_true", help="run the generators again whose sources have changed")
    parser.add_argument("--all", action="store_true", help=f"with --fix or --quick: {', '.join(sorted(LATER))} as well")
    parser.add_argument("--rathena", type=Path, default=found_in(RATHENA, "db/re/skill_db.yml"))
    parser.add_argument("--tables", type=Path, default=found_in("build", "agent_catalog.tsv"))
    parser.add_argument("--jobs", type=int, default=4, help="so many at once (default 4)")
    args = parser.parse_args()
    found = quick(everything=args.all)
    if args.quick or (args.fix and not found):
        tell(found)
        print(f"{len(found)} stale" if found else "up to date, as far as the notes can tell")
        return int(bool(found))
    if args.rathena is None or args.tables is None:
        tell(found)
        print("not made anew: name the folders with --rathena and --tables", file=sys.stderr)
        return 2
    if args.fix:
        return fix(args.rathena, args.tables, everything=args.all)
    bad = 0
    with ThreadPoolExecutor(args.jobs) as pool:
        results = pool.map(lambda name: (name, *run(name, args.rathena, args.tables, "--check")), generators())
        for name, code, said in results:
            print(f"{name}: {said}", flush=True)
            bad += code != 0
    print(f"{bad} stale or wrong; --fix runs what is stale" if bad else "all up to date")
    return int(bad > 0)


if __name__ == "__main__":
    sys.exit(main())
