#!/usr/bin/env python3
"""Builds docs/1-guide/15-agent-routes/151-solo-routes/151a-each-route.md: where each solo route of ro-agent goes at
which level, and which monsters it hunts there. Written by hand, that page was of another day than routes.json in 39
of 54 routes.

  python tools/datagen/build_agent_route_pages.py --rathena upstream/rathena
  python tools/datagen/build_agent_route_pages.py --rathena upstream/rathena --check

All of it is read from ro_agent/presets/routes.json.
"""

from __future__ import annotations

import argparse
import json
import sys
from collections.abc import Iterable, Mapping, Sequence
from pathlib import Path
from typing import Any

from agent_stamps import ROOT, finish, watch
from ground_careers import FAMILIES

ROUTES = ROOT / "ro_agent/presets/routes.json"
OUT = ROOT / "docs/1-guide/15-agent-routes/151-solo-routes/151a-each-route.md"
#: Not a way through the levels: where one earns the money for something, and back.
FOR_MONEY = ("earner", "saver", "castaway")
#: Each class that begins as a novice does so on the same maps.
FIRST = "novice"
LAST = 275
#: So many of the monsters are named, those first that the route wants most.
NAMED = 3

HEAD = f"""# 151a 每條路線每段等級去哪張圖

> 這一頁由 `tools/datagen/{Path(__file__).name}` 從 `ro_agent/presets/routes.json` 產生，請不要手改。為什麼選這些圖，見 [151](../151-solo-routes.md)。

寫 `route: 自動` 時，ro-agent 照職業和流派走下面的路線。等級是 Base。「主要打」只列前 {NAMED} 種，弓和槍後面寫的是那張圖先用的彈藥。

下一張圖對現在的角色太危險時會先留在前一張，所以實際換圖的等級可能晚一點。"""


def _steps(route: Mapping[str, Any]) -> list[str]:
    rows = []
    for step in route["steps"]:
        low, high = step["levels"][0], min(step["levels"][1] - 1, LAST)
        hunt = "、".join(name for _, name in step["hunt"][:NAMED])
        ammo = step["ammo"][0][1] if step["ammo"] else ""
        rows.append(f"| {low}–{high} | {step['map_name']}（`{step['map']}`） | {hunt}{f'；{ammo}' if ammo else ''} |")
    return rows


def _table(route: Mapping[str, Any]) -> list[str]:
    return [f"### {route['name']}", "", "| 等級 | 地圖 | 主要打 |", "| ---: | --- | --- |", *_steps(route), ""]


def _together(routes: Iterable[Mapping[str, Any]]) -> list[dict[str, Any]]:
    """Those that go the same way, with one table for all."""
    found: dict[str, dict[str, Any]] = {}
    for route in routes:
        same = found.setdefault("\n".join(_steps(route)), {**route, "name": ""})
        same["name"] += f"{'、' if same['name'] else ''}{route['name']}"
    return list(found.values())


def page(routes: Sequence[Mapping[str, Any]]) -> str:
    solo = [route for route in routes if route["mode"] == "solo" and not route["key"].startswith(FOR_MONEY)]
    lines = [HEAD, "", "## 初心者", "", *_table(next(route for route in solo if route["key"] == FIRST))]
    left = {route["key"] for route in solo} - {FIRST}
    for _, _, title, begins in FAMILIES:
        # The last family has no beginnings of its own: it is all the others.
        members = [route for route in solo if route["key"] in left and (not begins or route["key"].startswith(begins))]
        left -= {route["key"] for route in members}
        lines += [f"## {title}", ""]
        for route in _together(members):
            lines += _table(route)
    assert not left, f"in none of the families of ground_careers.py: {sorted(left)}"
    return "\n".join(lines) + "\n[回 151 單人路線](../151-solo-routes.md)\n"


def main() -> int:
    watch()
    parser = argparse.ArgumentParser(description=f"Builds {OUT.relative_to(ROOT).as_posix()}")
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--check", action="store_true", help="only tell whether the file is up to date")
    args = parser.parse_args()
    text = page(json.loads(ROUTES.read_text(encoding="utf-8"))["routes"])
    if not args.check:
        OUT.parent.mkdir(exist_ok=True)
    return finish({OUT: text}, args.rathena, args.check, f"{OUT.name}: {text.count('### ')} tables")


if __name__ == "__main__":
    sys.exit(main())
