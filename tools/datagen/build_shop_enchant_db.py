#!/usr/bin/env python3
"""Builds shop_enchant_db.tsv for ro_client's enchant, item reform and
Laphine windows (ro_client/src/windows/shop_enchant_db.hpp).

roBrowserLegacy reads these client tables (src/DB/Bootstrap/DBLoadPlan.js,
src/DB/Items/ItemDatabase.js):

* data/luafiles514/lua files/datainfo/lapineddukddakbox.lub
  (tblLapineDdukddakBox.sources: Laphine synthesis boxes, LaphineSys.js);
* data/luafiles514/lua files/datainfo/lapineupgradebox.lub
  (tblLapineUpgradeBox.targets: Laphine upgrade boxes, LaphineUpg.js);
* data/luafiles514/lua files/itemreform/itemreformsystem.lub
  (ReformInfo, ReformItemList: ItemReform.js);
* data/luafiles514/lua files/enchant/enchantlist_f.lub + enchantlist.lub
  (Table[enchant id]: Enchant.js). enchantlist_f.lub needs the globals the
  game client defines (ItemDatabase.js loadEnchantListFile: MAX_SLOT_NUM 4,
  MAX_MATERIAL_NUM 10, MAX_REFINE_LEVEL 20, MAX_GRADE_LEVEL 4, IS_CLIENT,
  C_GetSlotCount, MessageBox).

The tables name items by AegisName; --item-db files (rathena
db/re/item_db_*.yml) give their IDs. Texts are CP950 (twRO) and written as
UTF-8 with tabs and newlines escaped as \\t and \\n. Output lines (TAB
separated), first field the kind:

    lapsys      box need_count refine_min refine_max text
    lapsys_src  box item count
    lapupg      box need_count refine_min refine_max option_min no_cards text
    lapupg_tgt  box item
    reform      key base result refine_min refine_max option_min empty_socket change_refine keep_cards keep_grade
    reform_mat  key item count
    reform_info key text
    reform_list opener key
    enchant     group min_refine min_grade random_options reset reset_rate reset_zeny caution
    enchant_order   group slot
    enchant_target  group item
    enchant_reset_mat group item count
    enchant_slot    group slot zeny success_rate
    enchant_slot_mat group slot item count
    enchant_bonus   group slot grade bonus
    enchant_rate    group slot grade item rate
    enchant_perfect group slot item zeny
    enchant_perfect_mat group slot item material count
    enchant_upgrade group slot item result zeny
    enchant_upgrade_mat group slot item material count

usage: build_shop_enchant_db.py --lub-tool ro_lub_dump.exe --grf data.grf --item-db a.yml [--item-db b.yml ...] > shop_enchant_db.tsv
(--lub-tool needs an absolute path on Windows; it must accept --number.)
"""

import argparse
import json
import os
import re
import subprocess
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))  # sibling modules, also under python -I
from lub_json import decode, pairs

LUA = "data/luafiles514/lua files/"
CODEC = "cp950"  # twRO text


def tbl(value):
    """ro_lub_dump writes Lua tables as lists of [key, value] pairs; non-ASCII
    keys arrive as {"bytes_hex": ...} and are decoded so they can be dict
    keys (a dict key raised TypeError: unhashable type)."""
    return pairs(value, CODEC)


def seq(value):
    return [v for _, v in sorted(tbl(value).items(), key=lambda kv: kv[0] if isinstance(kv[0], (int, float)) else 0)]


def raw(value):
    """A lub string decoded but not escaped (for AegisName lookups)."""
    value = decode(value, CODEC)
    return value if isinstance(value, str) else ""


def text(value):
    """A lub string escaped for one TSV field."""
    return raw(value).replace("\\", "\\\\").replace("\t", "\\t").replace("\r", "").replace("\n", "\\n")


def num(value, default=0):
    if isinstance(value, bool):
        return 1 if value else 0
    if isinstance(value, (int, float)):
        return int(value)
    return default


def load_aegis(files):
    ids = {}
    for path in files:
        current = None
        with open(path, encoding="utf-8") as f:
            for line in f:
                m = re.match(r"\s*- Id: (\d+)", line)
                if m:
                    current = int(m.group(1))
                    continue
                # YAML allows the name quoted and a trailing # comment.
                m = re.match(r"""\s+AegisName:\s*(?:"([^"]*)"|'([^']*)'|([^\s#]+))""", line)
                if m and current is not None:
                    ids.setdefault(next(g for g in m.groups() if g is not None), current)
                    current = None
    return ids


# What twRO left in English of the things a box takes: the four gloves 24427-24430 for 100237.
SOURCES = {"Magic Piercing Weapon Shadow": "影子魔法系列手套"}


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--lub-tool", type=os.path.abspath, required=True)
    parser.add_argument("--grf", required=True)
    parser.add_argument("--item-db", action="append", default=[])
    args = parser.parse_args()
    aegis = load_aegis(args.item_db)
    missing = set()

    def item(name):
        if isinstance(name, (int, float)):
            return int(name)
        # Look up the decoded name; text() would escape it for TSV first.
        name = raw(name)
        found = aegis.get(name)
        if found is None:
            missing.add(name)
            return 0
        return found

    def dump(*paths, extra=()):
        out = subprocess.check_output([args.lub_tool, "--grf", args.grf, *extra, *paths])
        return json.loads(out.decode("utf-8"))

    lines = []
    put = lambda *fields: lines.append("\t".join(str(f) for f in fields))

    # Laphine synthesis (LaphineSys.js, ItemDatabase.js parseLaphineSys).
    sys_box = tbl(tbl(dump(LUA + "datainfo/lapineddukddakbox.lub").get("tblLapineDdukddakBox")).get("sources"))
    for info in sys_box.values():
        info = tbl(info)
        box = num(info.get("ItemID"))
        put("lapsys", box, num(info.get("NeedCount")), num(info.get("NeedRefineMin")), num(info.get("NeedRefineMax")),
            SOURCES.get(text(info.get("NeedSource_String")), text(info.get("NeedSource_String"))))
        for src in seq(info.get("SourceItems")):
            s = tbl(src)
            put("lapsys_src", box, num(s.get(3.0, s.get(3))) or item(s.get(1.0, s.get(1))), num(s.get(2.0, s.get(2))))

    # Laphine upgrade (LaphineUpg.js).
    upg_box = tbl(tbl(dump(LUA + "datainfo/lapineupgradebox.lub").get("tblLapineUpgradeBox")).get("targets"))
    for info in upg_box.values():
        info = tbl(info)
        box = num(info.get("ItemID"))
        put("lapupg", box, num(info.get("NeedCount")), num(info.get("NeedRefineMin")), num(info.get("NeedRefineMax")),
            num(info.get("NeedOptionNumMin")), num(info.get("NotSocketEnchantItem")), text(info.get("NeedSource_String")))
        for target in seq(info.get("TargetItems")):
            t = tbl(target)
            put("lapupg_tgt", box, num(t.get(2.0, t.get(2))) or item(t.get(1.0, t.get(1))))

    # Item reform (ItemReform.js).
    reform = dump(LUA + "itemreform/itemreformsystem.lub")
    for key, info in tbl(reform.get("ReformInfo")).items():
        info = tbl(info)
        key = num(key)
        put("reform", key, item(info.get("BaseItem")), item(info.get("ResultItem")), num(info.get("NeedRefineMin")),
            num(info.get("NeedRefineMax")), num(info.get("NeedOptionNumMin")), num(info.get("IsEmptySocket")),
            num(info.get("ChangeRefineValue")), num(info.get("PreserveSocketItem")), num(info.get("PreserveGrade")))
        for name, count in tbl(info.get("Material")).items():
            put("reform_mat", key, item(name), num(count))
        for line in seq(info.get("InformationString")):
            put("reform_info", key, text(line))
    for opener, keys in tbl(reform.get("ReformItemList")).items():
        for key in seq(keys):
            put("reform_list", item(opener), num(key))

    # Enchant (Enchant.js, ItemDatabase.js loadEnchantListFile).
    enchant = dump(LUA + "enchant/enchantlist_f.lub", LUA + "enchant/enchantlist.lub",
                   extra=["--number", "MAX_SLOT_NUM", "4", "--number", "MAX_MATERIAL_NUM", "10",
                          "--number", "MAX_REFINE_LEVEL", "20", "--number", "MAX_GRADE_LEVEL", "4",
                          "--number", "IS_CLIENT", "1", "--record", "C_GetSlotCount", "--record", "MessageBox"])
    for group, info in tbl(enchant.get("Table")).items():
        info = tbl(info)
        group = num(group)
        cond = tbl(info.get("Condition"))
        reset = tbl(info.get("Reset"))
        put("enchant", group, num(cond.get("MinRefine")), num(cond.get("MinGrade")),
            num(info.get("bApproveRandomOpt"), 1), num(reset.get("bReset")), num(reset.get("Rate")),
            num(reset.get("Zeny")), text(info.get("CautionMsg")))
        for slot in seq(info.get("SlotOrder")):
            put("enchant_order", group, num(slot))
        for target in seq(info.get("TargetItemTbl")):
            put("enchant_target", group, item(target))
        for name, count in tbl(reset.get("MatTbl")).items():
            put("enchant_reset_mat", group, item(name), num(count))
        for slot, sinfo in tbl(info.get("Slot")).items():
            slot = num(slot)
            sinfo = tbl(sinfo)
            req = tbl(sinfo.get("RequireTbl"))
            put("enchant_slot", group, slot, num(req.get("Zeny")), num(sinfo.get("SuccessRate")))
            for name, count in tbl(req.get("MatTbl")).items():
                put("enchant_slot_mat", group, slot, item(name), num(count))
            for grade, bonus in tbl(sinfo.get("GradeBonusTbl")).items():
                put("enchant_bonus", group, slot, num(grade), num(bonus))
            for grade, rates in tbl(sinfo.get("EnchantRateTbl")).items():
                for name, rate in tbl(rates).items():
                    put("enchant_rate", group, slot, num(grade), item(name), num(rate))
            for name, perfect in tbl(sinfo.get("PerfectECTbl")).items():
                perfect = tbl(perfect)
                put("enchant_perfect", group, slot, item(name), num(perfect.get("Zeny")))
                for mat, count in tbl(perfect.get("MatTbl")).items():
                    put("enchant_perfect_mat", group, slot, item(name), item(mat), num(count))
            for name, upgrade in tbl(sinfo.get("UpgradeECTbl")).items():
                upgrade = tbl(upgrade)
                put("enchant_upgrade", group, slot, item(name), item(upgrade.get("ResultItemDB")), num(upgrade.get("Zeny")))
                for mat, count in tbl(upgrade.get("MatTbl")).items():
                    put("enchant_upgrade_mat", group, slot, item(name), item(mat), num(count))

    sys.stdout.buffer.write(("\n".join(lines) + "\n").encode("utf-8"))
    print(f"{len(lines)} lines, {len(missing)} AegisNames without an ID", file=sys.stderr)
    for name in sorted(str(m) for m in missing)[:20]:
        print(f"  unknown: {name}", file=sys.stderr)


if __name__ == "__main__":
    main()
