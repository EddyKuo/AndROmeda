#!/usr/bin/env python3
"""Reckons what an hour on each map brings and costs, for every way to fight and every ten levels, at the rates of the
game itself (x1): docs/1-guide/15-agent-routes/152.

  python tools/datagen/build_agent_grounds.py --rathena upstream/rathena --tables dist/data/tables
  python tools/datagen/build_agent_grounds.py --rathena upstream/rathena --tables dist/data/tables --check

How it is reckoned stands in one place, ro_agent/src/ro_agent/rules/grounds.py: ro-agent asks the same functions while
it plays. Here they get the normal character of each route (ground_fighters.py) and the monsters (ground_nature.py).
Written are

* ro_agent/src/ro_agent/rules/grounds_table.py: monsters, maps and the normal characters, for ro-agent;
* ro_agent/presets/grounds.json: the best maps for each route and every ten levels, for the other generators and people;
* docs/1-guide/15-agent-routes/152-map-yields: the same as tables, the hours and Zeny of whole careers, and how far off
  all this is (ground_measured.py).
"""

from __future__ import annotations

import argparse
import json
import sys
from concurrent.futures import ProcessPoolExecutor
from dataclasses import astuple, fields, replace
from pathlib import Path
from typing import Any

from agent_stamps import finish, watch
from ground_careers import careers
from ground_fighters import Normal, step_at
from ground_measured import page
from ground_nature import ROOT, Nature

from ro_agent.rules.grounds import DEADLY, EXP, MONEY, SAFETY, Book, Fighter, Yield, rank, reckon

OUT = ROOT / "ro_agent" / "presets" / "grounds.json"
TABLE = ROOT / "ro_agent" / "src" / "ro_agent" / "rules" / "grounds_table.py"
DOCS = ROOT / "docs" / "1-guide" / "15-agent-routes"
#: From which level each band begins.
BANDS = (1, *range(10, 280, 10))
#: So many of each aim are written down.
MOST = 5
#: Another map has to be so much better before one moves there.
WORTH_A_MOVE = 1.15
AIMS = (EXP, MONEY)
#: Routes that are no way to fight of their own: where who has nothing earns the first money.
ASIDE = ("castaway", "earner", "saver")


def middle(at: int) -> int:
    """The level that a band is reckoned at."""
    low = BANDS[at]
    high = BANDS[at + 1] if at + 1 < len(BANDS) else 276
    return (low + high - 1) // 2


def levels(route: dict[str, Any]) -> tuple[int, int]:
    return route["steps"][0]["levels"][0], route["steps"][-1]["levels"][1]


# --- the work, in several processes ----------------------------------------------------------------------------------

_book: Book


def _begin(book: Book) -> None:
    global _book
    _book = book


def _one(work: tuple[str, int, Fighter, tuple[str, ...]]) -> tuple[str, int, dict[str, list[Yield]], list[Yield]]:
    """The best of each aim, and the maps that the route names."""
    key, at, who, named = work
    found = dict(zip(AIMS, rank(_book, who, *AIMS), strict=True))
    mine = [hour for name in named if name in _book.grounds and (hour := reckon(_book, _book.grounds[name], who))]
    # The least dangerous of those that still bring something.
    worth = [hour for hour in found[EXP] if hour.exp_h >= 0.25 * found[EXP][0].exp_h] if found[EXP] else []
    found[SAFETY] = sorted(worth, key=lambda hour: (round(hour.danger, 2), -hour.exp_h))[:MOST]
    return key, at, {aim: hours[: 3 * MOST] for aim, hours in found.items()}, mine


# --- writing ---------------------------------------------------------------------------------------------------------


def number(value: float) -> str:
    text = f"{value:.4g}" if abs(value) < 1000 else str(round(value))
    return text[1:] if text.startswith("0.") else text


def literal(value: Any) -> str:
    if isinstance(value, bool):
        return "1" if value else "0"
    if isinstance(value, float):
        return number(value)
    if isinstance(value, tuple):
        inner = ",".join(literal(v) for v in value)
        return f"({inner},)" if len(value) == 1 else f"({inner})"
    return repr(value) if not isinstance(value, str) else json.dumps(value, ensure_ascii=False)


def table(book: Book) -> str:
    foes = "\n".join(literal(tuple(foe)) + "," for _, foe in sorted(book.foes.items()))
    grounds = "\n".join(literal(tuple(ground)) + "," for _, ground in sorted(book.grounds.items()))
    normal = "\n".join(
        f'"{key}": (\n' + "\n".join(f"({low}, {literal(astuple(who))})," for low, who in rows) + "\n),"
        for key, rows in sorted(book.normal.items())
    )
    return f'''"""Made by tools/datagen/build_agent_grounds.py. Not to be changed by hand."""

# fmt: off
# ruff: noqa: E501
from __future__ import annotations

# As the fields of rules.grounds.Foe.
FOES = (
{foes}
)
# As the fields of Ground.
GROUNDS = (
{grounds}
)
ELEMENTS = {{
{chr(10).join(f"{literal(key)}: {rate}," for key, rate in sorted(book.elements.items()))}
}}
PENALTY = {literal_dict(book.penalty)}
# Each route: from which level on, and the fields of Fighter ({", ".join(f.name for f in fields(Fighter))}).
NORMAL = {{
{normal}
}}
'''


def literal_dict(rows: Any) -> str:
    return "{" + ", ".join(f'"{key}": {literal(value)}' for key, value in rows.items()) + "}"


#: What stands in a row of grounds.json.
COLUMNS = ("map", "exp_h", "job_h", "zeny_h", "cost_h", "net_h", "danger", "kills_h", "trips_h")


def as_row(hour: Yield) -> list[Any]:
    return [
        hour.map, *(short(v) for v in (hour.exp_h, hour.job_h, hour.zeny_h, hour.cost_h, hour.net_h)),
        round(hour.danger, 2), round(hour.kills_h), round(hour.trips_h, 1),
    ]  # fmt: skip


def short(value: float) -> int:
    """Two figures: the third is not known anyway."""
    return int(float(f"{value:.2g}"))


def ledger(nature: Nature, styles: dict[str, Any]) -> str:
    """grounds.json: what is true of a map for all stands once, the rest by route and band."""
    used = sorted({row[0] for style in styles.values() for band in style["bands"].values() for row in band["maps"]})
    book = nature.known
    maps = {
        name: {
            "name": nature.title(name),
            "level": book.grounds[name].level,
            "monsters": [
                [mob, nature.name(mob), book.foes[mob].level, count]
                for mob, count, _ in sorted(book.grounds[name].foes, key=lambda row: -row[1])[:4]
            ],
            "sells": nature.sold_on(name),
        }
        for name in used
    }
    head = {"rates": 1, "columns": COLUMNS, "deadly": DEADLY}
    lines = [f'"{key}": {json.dumps(value, ensure_ascii=False)}' for key, value in head.items()]
    each = [f"{json.dumps(k)}:{json.dumps(v, ensure_ascii=False, separators=(',', ':'))}" for k, v in maps.items()]
    lines.append('"maps": {\n' + ",\n".join(each) + "\n}")
    rows = []
    for key, style in styles.items():
        bands = ",\n".join(
            f"  {json.dumps(low)}:{json.dumps(band, ensure_ascii=False, separators=(',', ':'))}"
            for low, band in style["bands"].items()
        )
        rest = json.dumps({k: v for k, v in style.items() if k != "bands"}, ensure_ascii=False)[1:-1]
        rows.append(f'"{key}": {{{rest}, "bands": {{\n{bands}\n}}}}')
    lines.append('"styles": {\n' + ",\n".join(rows) + "\n}")
    return "{\n" + ",\n".join(lines) + "\n}\n"


def build(rathena: Path, tables: Path, jobs: int) -> dict[Path, str]:
    nature = Nature(rathena, tables)
    normal = Normal(rathena, nature)
    book = nature.known
    keys = [key for key in normal.routes if not key.startswith(ASIDE)]
    work, who_of = [], {}
    for key in keys:
        route = normal.routes[key]
        low, high = levels(route)
        for at, begins in enumerate(BANDS):
            if (at + 1 < len(BANDS) and BANDS[at + 1] <= low) or begins >= high:
                continue
            who = who_of[key, at] = normal.fighter(key, middle(at))
            named = {step_at(route, level)["map"] for level in (max(low, begins), middle(at))}
            work.append((key, at, who, tuple(sorted(named))))
    normals = {
        key: tuple((BANDS[at] if at else 1, who) for (k, at), who in who_of.items() if k == key) for key in keys
    }
    book = nature.known = replace(book, normal=normals)
    found: dict[tuple[str, int], tuple[dict[str, list[Yield]], list[Yield]]] = {}
    with ProcessPoolExecutor(max_workers=jobs, initializer=_begin, initargs=(book,)) as pool:
        for key, at, best, mine in pool.map(_one, work, chunksize=8):
            found[key, at] = best, mine
    styles: dict[str, Any] = {}
    for key in keys:
        bands: dict[str, Any] = {}
        for (k, at), (best, mine) in found.items():
            if k != key:
                continue
            rows = {hour.map: hour for aim in best for hour in best[aim][:MOST]} | {hour.map: hour for hour in mine}
            bands[str(BANDS[at])] = {
                "best": {aim: [hour.map for hour in best[aim][:MOST]] for aim in best},
                "route": [hour.map for hour in mine],
                "maps": [as_row(hour) for _, hour in sorted(rows.items())],
            }
        styles[key] = {"name": normal.routes[key]["name"], "styles": normal.routes[key]["styles"], "bands": bands}
    out = {TABLE: table(book), OUT: ledger(nature, styles)}
    return out | careers(DOCS, nature, normal, found, BANDS) | page(nature, normal, DOCS)


def main() -> int:
    watch()
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--tables", type=Path, required=True, help="the folder with agent_catalog.tsv")
    parser.add_argument("--check", action="store_true", help="write nothing, fail when the files are not up to date")
    parser.add_argument("--jobs", type=int, default=4)
    args = parser.parse_args()
    made = build(args.rathena, args.tables, args.jobs)
    return finish(made, args.rathena, check=args.check, done=f"{len(made)} files")


if __name__ == "__main__":
    sys.exit(main())
