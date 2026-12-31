"""Self-test of tools/datagen/build_mob_drops.py on a small made-up rathena folder."""
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "datagen"))

import build_mob_drops

ITEMS = "Body:\n  - Id: 510\n    AegisName: Blue_Herb\n  - Id: 714\n    AegisName: Emperium\n  - Id: 608\n    AegisName: Seed\n"
MOBS = """# - Id: 1 in a comment
Body:
  - Id: 1083
    AegisName: SHINING_PLANT
    Name: Shining Plant
    Drops:
      - Item: blue_herb
        Rate: 5000
      - Item: Emperium
        Rate: 5
        StealProtected: true
      - Item: Not_There
        Rate: 5
  - Id: 1511
    AegisName: AMON_RA
    Name: "Amon Ra"
    Level: 69
    MvpExp: 60030
    Modes:
      FixedItemDrop: true
    MvpDrops:
      - Item: Seed
        Rate: 3500
  - Id: 9001
    AegisName: PARTY
    Name: Party
    Class: Event
"""
FILES = {
    "db/re/item_db_etc.yml": ITEMS,
    "db/re/mob_db.yml": MOBS,
    "db/import/mob_db.yml": "Body:\n  - Id: 9001\n    Drops:\n      - Item: Seed\n        Rate: 7\n",
    "db/re/map_drops.yml": "Body:\n  - Map: a_dun\n    GlobalDrops:\n      - Index: 0\n        Item: Seed\n        Rate: 3\n"
                           "    SpecificDrops:\n      - Monster: AMON_RA\n        Drops:\n          - Index: 0\n            Item: Emperium\n            Rate: 25\n",
    "db/re/level_penalty.yml": "Body:\n  - Type: Exp\n    LevelDifferences:\n      - Difference: 16\n        Rate: 40\n"
                               "  - Type: Drop\n    LevelDifferences:\n      - Difference: 16\n        Rate: 50\n      - Difference: -4\n        Rate: 90\n",
    "npc/re/scripts_main.conf": "npc: npc/a.txt\n",
    "npc/a.txt": "a_dun,0,0\tmonster\tShining Plant\t1083,5,5000\na_dun,1,1\tmonster\tShining Plant\t1083,2\n"
                 "//a_dun,0,0\tmonster\tShining Plant\t1083,90,5000\na_dun,0,0\tboss_monster\tAmon Ra\t1511,1,3600000,600000\n"
                 "a_dun,0,0\tmonster\tNobody\t77,1\n",
}


class BuildMobDrops(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        for name, text in FILES.items():
            file = self.root / name
            file.parent.mkdir(parents=True, exist_ok=True)
            file.write_text(text, encoding="utf-8")
        (self.root / "catalog.tsv").write_text("mob\t1083\tSHINING_PLANT\t光芒草\t1\nitem\t510\tBlue_Herb\t藍色藥草\n", encoding="utf-8")

    def test_every_kind_of_row(self):
        out, missing = build_mob_drops.build(self.root, None, self.root / "catalog.tsv")
        self.assertEqual(out[1:], [
            "penalty\t-4\t90", "penalty\t16\t50",
            "mob\t1083\t1\t0\t光芒草", "drop\t1083\t510\t5000\t0", "drop\t1083\t714\t5\t0",
            "mob\t1511\t69\t1\tAmon Ra", "drop\t1511\t608\t3500\t1",
            "mob\t9001\t1\t1\tParty", "drop\t9001\t608\t7\t0",
            "mapdrop\ta_dun\t0\t608\t3", "mapdrop\ta_dun\t1511\t714\t25",
            "spawn\ta_dun\t1083\t7\t5000\t0", "spawn\ta_dun\t1511\t1\t3600000\t1"])
        self.assertEqual(missing, ["Not_There"])


if __name__ == "__main__":
    unittest.main()
