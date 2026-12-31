"""What every map is called in Chinese (tables/map_names.json)."""

from __future__ import annotations

from ro_agent.rules.tables import read

# A line for each map: "<code> <name>".
ROWS: str = "".join(f"{code} {name}\n" for code, name in read("map_names")["names"].items())
