#!/usr/bin/env python3
"""Builds pet_db.tsv for ro_client's pets (evolution, auto-feed, accessory looks).

roBrowserLegacy src/DB/Pets/PetDatabase.js reads two client tables:

* data/luafiles514/lua files/datainfo/petinfo.lub (PetEggItemID_PetJobID: egg
  item -> pet monster), which needs npcidentity.lub and jobidentity.lub first
  for jobtbl; PetAccActNameTable: accessory -> the .act that replaces the
  pet's own while it wears it;
* System/PetEvolutionCln.lub, whose main() calls
  InsertEvolutionRecipeLGU(base egg, target egg, material, amount) and
  InsertPetAutoFeeding(egg).

ro_lub_dump --record runs main() and returns those calls. Output lines:

    egg <TAB> egg item <TAB> pet job
    evolution <TAB> base egg <TAB> target egg <TAB> material item <TAB> amount
    autofeed <TAB> egg item
    accessory <TAB> accessory item <TAB> act file in data/sprite/몬스터 (UTF-8)

usage: build_pet_db.py --lub-tool ro_lub_dump.exe --grf data.grf --evolution PetEvolutionCln.lub > pet_db.tsv
(--lub-tool needs an absolute path on Windows.)
"""

import argparse
import json
import os
import subprocess
import sys

DATAINFO = "data/luafiles514/lua files/datainfo/"


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--lub-tool", type=os.path.abspath, required=True)
    parser.add_argument("--grf", required=True, help="GRF holding datainfo/petinfo.lub")
    parser.add_argument("--evolution", required=True, help="System/PetEvolutionCln.lub")
    args = parser.parse_args()

    info = json.loads(subprocess.check_output(
        [args.lub_tool, "--grf", args.grf, DATAINFO + "npcidentity.lub", DATAINFO + "jobidentity.lub",
         DATAINFO + "petinfo.lub"], encoding="utf-8"))
    evolution = json.loads(subprocess.check_output(
        [args.lub_tool, "--record", "InsertEvolutionRecipeLGU", "--record", "InsertPetAutoFeeding", args.evolution],
        encoding="utf-8"))

    lines = []
    for egg, job in info.get("PetEggItemID_PetJobID", []):
        lines.append(f"egg\t{int(egg)}\t{int(job)}")
    for call in evolution.get("InsertEvolutionRecipeLGU", []):
        if len(call) >= 4 and all(isinstance(v, (int, float)) for v in call[:4]):
            lines.append("evolution\t" + "\t".join(str(int(v)) for v in call[:4]))
    for call in evolution.get("InsertPetAutoFeeding", []):
        if call and isinstance(call[0], (int, float)):
            lines.append(f"autofeed\t{int(call[0])}")
    for item, act in info.get("PetAccActNameTable", []):
        # ro_lub_dump gives a string that is not UTF-8 as hex; these are cp949 file names.
        name = bytes.fromhex(act["bytes_hex"]).decode("cp949", "replace") if isinstance(act, dict) else act
        if name.lower().endswith(".act") and "\ufffd" not in name:
            lines.append(f"accessory\t{int(item)}\t{name}")
    sys.stdout.buffer.write(("\n".join(lines) + "\n").encode("utf-8"))
    print(f"{len(lines)} lines", file=sys.stderr)


if __name__ == "__main__":
    main()
