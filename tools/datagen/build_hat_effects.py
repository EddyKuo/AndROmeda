#!/usr/bin/env python3
"""Builds hat_effect_db.tsv for ro_client's hat effects (ZC_EQUIPMENT_EFFECT
0x0a3b; ro_client/src/effects/entity_fx.hpp).

Source: data/luafiles514/lua files/hateffectinfo/hateffectids.lub and
hateffectinfo.lub in the GRF, the same files roBrowserLegacy reads
(src/DB/Effects/HatEffectLoader.js loadHatEffectInfo: hatEffectTable[id] =
{resourceFileName, hatEffectID, hatEffectPos, hatEffectPosX, isAttachedHead,
isRenderBeforeCharacter, ...}).

Output lines (tab separated):

    hat <id> <resource file under data/texture/effect/, "/" separated, or ""> <hatEffectPosX>
        <hatEffectPos> <isAttachedHead 0/1> <isRenderBeforeCharacter 0/1> <hatEffectID (EffectTable ID) or 0>

usage: build_hat_effects.py --lub-tool ro_lub_dump.exe --grf data.grf > hat_effect_db.tsv
(the tool path needs to be absolute on Windows.)
"""

import argparse
import json
import subprocess
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))  # sibling modules, also under python -I
from lub_json import decode, pairs, tsv_field

FOLDER = "data/luafiles514/lua files/hateffectinfo/"
# resourceFileName is a path inside the GRF, and GRF paths are CP949 (Korean
# folder names such as 이팩트); twRO only translated display text to CP950.
PATH_CODEC = "cp949"


def text(value, codec=PATH_CODEC):
    """A lub string: plain, or {"bytes_hex": ...} in codec."""
    value = decode(value, codec)
    return "" if value is None else str(value)


def number(value):
    if isinstance(value, bool):
        return int(value)
    if isinstance(value, (int, float)):
        return int(value) if float(value).is_integer() else value
    return 0


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--lub-tool", type=os.path.abspath, required=True)
    parser.add_argument("--grf", required=True)
    args = parser.parse_args()
    dump = json.loads(subprocess.check_output(
        [args.lub_tool, "--grf", args.grf, FOLDER + "hateffectids.lub", FOLDER + "hateffectinfo.lub"],
        encoding="utf-8"))
    # UTF-8 with LF also when stdout is redirected on Windows (cp950, CRLF).
    out = sys.stdout
    out.reconfigure(encoding="utf-8", newline="\n")
    rows = 0
    # ro_lub_dump writes a Lua table as a list of [key, value] pairs.
    for key, fields in sorted(dump.get("hatEffectTable", []), key=lambda pair: number(pair[0])):
        info = pairs(fields, PATH_CODEC)
        resource = text(info.get("resourceFileName")).replace("\\", "/")
        out.write("\t".join(tsv_field(part) for part in (
            "hat", number(key), resource, number(info.get("hatEffectPosX", 0)), number(info.get("hatEffectPos", 0)),
            int(bool(info.get("isAttachedHead"))), int(bool(info.get("isRenderBeforeCharacter"))),
            number(info.get("hatEffectID", 0)))) + "\n")
        rows += 1
    print(f"{rows} hat effects", file=sys.stderr)


if __name__ == "__main__":
    main()
