"""Which menu entries of 免費傳送師 lead to which map (rules/tables/warper.json).

tools/datagen/build_warper_npc.py writes that file together with the NPC itself (warper_tw.txt).
A map that is not here is not offered by the warper. What the menus really show is compared again when talking.
"""

from __future__ import annotations

from ro_agent.rules.tables import read

# Kind of place to its regions: (menu entry, maps). The towns have no menu of regions.
REGIONS: dict[str, tuple[tuple[str, str], ...]] = {
    kind: tuple((entry, maps) for entry, maps in regions) for kind, regions in read("warper").items() if kind != "made"
}
