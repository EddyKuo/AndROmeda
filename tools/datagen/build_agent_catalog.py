#!/usr/bin/env python3
"""Builds agent_catalog.tsv for the plugin host's read side
(ro_client/src/game_api/agent_catalog.hpp, docs/2-dev/26-agent/266 section 8, 13).

What a plugin asks for and no table of the client has: a monster's race, size
and level, an item's weight, slots and price, a skill's HP and AP cost and
splash (or the reach of its ground unit), the food of pets and homunculi,
which skill a ground unit type belongs
to; and the names of everything in one place, so that a name in a control file
means the same here and in ro_agent's own offline catalog
(ro_agent/src/ro_agent/config/catalog_build.py, which this follows).

The facts come from the server's own tables (rathena db/re, db/import
overrides), the Chinese names from the project's tables in --tables:
appearance_db.json (skills, status icons), skill_list.tsv, twro_text.tsv (mob rows), ui_partials.tsv (item rows) and
world_info.tsv (map rows). What twRO has no Chinese for is called by our own names (tools/twro_text/own_names.py).
A status is called what twRO writes over its icon first, then what the skill that gives it is called.
A name in a control file must mean one skill and one status, so a monster's "暴風雪" is written "暴風雪(魔物)" here, a
mercenary's "二連矢(傭兵)", and the second status of one name "撒水祈福(2)"; the client shows them as twRO does. When a table nothing is made: a catalog without
its names looks like a whole one, and what the settings name in Chinese is then
not found. --allow-missing makes it all the same.

Output lines (tab separated, "?" unknown, lists by level with commas):
  version  <12 hex digits of the content>
  item     id aegis name category weight slots price
  mob      id aegis name level race size element element_level boss
  skill    id aegis name target max_level range hp_cost ap_cost splash
  status   efst symbol name            (several rows: several names; the first is the one to show)
  map      key name
  petfood  monster item
  homfood  homunculus class item
  unit     ground unit type skill      (only where one skill has the type)

usage: build_agent_catalog.py --rathena upstream/rathena --tables build > build/agent_catalog.tsv
(not dist/data/tables: skill_list.tsv is not installed there)
"""

import argparse
import hashlib
import json
import pathlib
import re
import sys
import unicodedata

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parents[1] / "twro_text"))
import own_names  # noqa: E402

MOB_FILES = ["db/re/mob_db.yml", "db/import/mob_db.yml"]
SKILL_FILES = ["db/re/skill_db.yml", "db/import/skill_db.yml"]
ELEMENTS = ["Neutral", "Water", "Earth", "Fire", "Wind", "Poison", "Holy", "Dark", "Ghost", "Undead"]
RACES = ["Formless", "Undead", "Brute", "Plant", "Insect", "Fish", "Demon", "Demihuman", "Angel", "Dragon",
         "Player_Human", "Player_Doram"]
SIZES = ["Small", "Medium", "Large"]
TABLES = ["appearance_db.json", "skill_list.tsv", "twro_text.tsv", "ui_partials.tsv", "world_info.tsv"]
CATEGORIES = {
    "healing": "healing", "usable": "usable", "delayconsume": "usable", "cash": "usable", "etc": "material",
    "armor": "equipment", "weapon": "equipment", "shadowgear": "equipment", "petarmor": "equipment",
    "card": "card", "ammo": "ammo", "petegg": "other",
}
TARGETS = {"Passive": "passive", "Attack": "enemy", "Ground": "ground", "Self": "self", "Support": "friend"}
# States no skill of a player is named after, by their usual names (catalog_build.py STATES).
STATES = {
    "石化": "EFST_BODYSTATE_STONECURSE", "冰凍": "EFST_BODYSTATE_FREEZING", "昏迷": "EFST_BODYSTATE_STUN",
    "睡眠": "EFST_BODYSTATE_SLEEP", "中毒": "EFST_HEALTHSTATE_POISON", "詛咒": "EFST_HEALTHSTATE_CURSE",
    "沉默": "EFST_HEALTHSTATE_SILENCE", "混亂": "EFST_HEALTHSTATE_CONFUSION", "黑暗": "EFST_HEALTHSTATE_BLIND",
    "出血": "EFST_HEALTHSTATE_BLOODING", "過熱": "EFST_OVERHEAT",
}


def index_of(names, value, default):
    folded = [name.lower() for name in names]
    return folded.index(value.lower()) if value else default  # an unknown name stops the build


def records(path, key="Id"):
    """The top fields of each record of a rathena YAML table; reading them whole takes minutes. Deeper lines are
    kept under "_lines" for the few nested fields."""
    record = None
    for line in path.read_text(encoding="utf-8", errors="replace").splitlines():
        line = re.sub(r"\s+#.*$", "", line)
        if match := re.match(rf"^  - ({key}): *(.*?)\s*$", line):
            if record:
                yield record
            record = {match[1]: match[2].strip("\"'"), "_lines": []}
        elif record is None:
            continue
        elif match := re.match(r"^    (\w+): *(.*?)\s*$", line):
            record[match[1]] = match[2].strip("\"'")
            record["_lines"].append(line)
        else:
            record["_lines"].append(line)
    if record:
        yield record


def merged(root, files, key="Id"):
    out = {}
    for name in files:
        path = root / name
        if path.exists():
            for record in records(path, key):
                old = out.setdefault(record[key], {"_lines": []})
                lines = old["_lines"] + record["_lines"]
                old.update(record)
                old["_lines"] = lines
    return out


def leveled(lines, field, indent, value_key):
    """One field that is a number or a list of {Level, <value_key>}: the values by level, [] when absent."""
    pad = " " * indent
    for at, line in enumerate(lines):
        if not (match := re.match(rf"^{pad}{field}: *(-?\d*)\s*$", line)):
            continue
        if match[1]:
            return [int(match[1])]
        by_level, level = {}, 0
        for inner in lines[at + 1:]:
            if len(inner) - len(inner.lstrip()) <= indent:
                break
            if found := re.search(r"Level: *(\d+)", inner):
                level = int(found[1])
            elif found := re.search(rf"{value_key}: *(-?\d+)", inner):
                by_level[level] = int(found[1])
        return [by_level.get(i, 0) for i in range(1, max(by_level, default=0) + 1)]
    return []


def splash_of(lines):
    """Cells the skill reaches around its middle, by level. One that lays down a ground unit has no SplashArea: its
    unit has a layout (a square of so many cells to each side) and each of its cells hits so far around itself."""
    splash = leveled(lines, "SplashArea", 4, "Area")
    if splash:
        return splash
    layout, reach = leveled(lines, "Layout", 6, "Size"), leveled(lines, "Range", 6, "Size")
    levels = max(len(layout), len(reach))
    both = [[max(0, v[min(i, len(v) - 1)]) if v else 0 for i in range(levels)] for v in (layout, reach)]
    return [a + b for a, b in zip(*both)]


def as_list(values):
    return ",".join(map(str, values)) if values else "0"


def table(path, kind=None):
    if not path.exists():
        print(f"{path}: missing, its names are left out", file=sys.stderr)
        return
    for line in path.read_text(encoding="utf-8").splitlines():
        cells = line.split("\t")
        if kind is None or cells[0] == kind:
            yield cells


def enum_values(path, name, prefix):
    text = path.read_text(encoding="utf-8", errors="replace").split(name, 1)[1].split("};", 1)[0]
    text = re.sub(r"/\*.*?\*/", "", re.sub(r"//.*", "", text), flags=re.DOTALL)
    if re.search(r"^\s*#", text, re.MULTILINE):
        raise SystemExit(f"{path}: {name} has #if lines; this reader would count wrong")
    values, last = {}, -1
    # Names without the prefix count too: XXX_EFST_WORLDSTORE_ACTIVE takes a number like the others.
    for symbol, value in re.findall(r"\b([A-Za-z_]\w*)\s*(?:=\s*(-?\w+))?\s*(?=,|$)", text, re.MULTILINE):
        last = int(value, 0) if value else last + 1
        if symbol.startswith(prefix):
            values[symbol] = last
    return values


def clean(text):
    return re.sub(r"\s+", " ", text).strip()


def plain(title):
    """A name of the client's skill and status tables without the English behind it: "霸體(Endure)"."""
    title = re.sub(r"\s*\([^()]*[A-Za-z][^()]*\)\s*$", "", clean(title))
    title = re.sub(r"\($", "", title)
    return (title if "(" in title else title.removesuffix(")")).strip()


def shown_names(tables):
    """Skill and status names as the client shows them, by number."""
    path = tables / "appearance_db.json"
    if not path.exists():
        return {}, {}
    data = json.loads(path.read_text(encoding="utf-8"))
    return tuple({row["id"]: own_names.better(plain(row["name"]), None) for row in data.get(kind, [])}
                 for kind in ("skills", "statuses"))


def folded(name):
    """Two names that ro-agent takes for one (ro_agent/src/ro_agent/config/catalog.py, fold)."""
    return re.sub(r"\s+", "", unicodedata.normalize("NFKC", name)).casefold()


def apart(name, mark, taken):
    """The name, with a mark and if need be a number behind it when it is taken already; it is taken afterwards."""
    tries = [name, f"{name}({mark})" if mark else f"{name}(2)"]
    while folded(tries[-1]) in taken:
        tries.append(f"{name}({mark}{len(tries)})" if mark else f"{name}({len(tries) + 1})")
    found = next(text for text in tries if folded(text) not in taken)
    taken.add(folded(found))
    return found


def skill_marks(aegis):
    """Whose skill it is that has the name of a player's: a monster's, a mercenary's, or a part of the skill itself."""
    owner = aegis.split("_")[0]
    return "魔物" if owner == "NPC" else "傭兵" if owner in ("MER", "MA", "MS", "ML") else "連動"


def name_skills(skills, listed, titles):
    """Skill number -> name. ``listed``: those players learn (skill_list.tsv), which keep their names as they are."""
    names = {number: own_names.better(name, titles.get(number)) for number, name in listed.items()}
    taken = {folded(name) for name in names.values() if name}
    left = [(skill_marks(aegis), number) for number, aegis in skills.items() if not names.get(number) and titles.get(number)]
    for mark, number in sorted(left, key=lambda one: (one[0] != "連動", one[1])):
        names[number] = apart(titles[number], mark, taken)
    return names


def status_rows(numbers, titles, by_skill, ours):
    """(number, symbol, name) of every status: first twRO's title of its icon, then the skills that give it and the
    usual words for the states, then ours when nothing else is Chinese."""
    rows = []
    owners = {}
    for symbol, names in by_skill.items():
        for name in names:
            owners.setdefault(folded(name), set()).add(symbol)
    taken = set()
    for symbol, number in numbers.items():
        if number < 0:  # EFST_BLANK: no status
            continue
        names, title = by_skill.get(symbol, []), titles.get(number, "")
        if not own_names.CHINESE.search(title) and not names:
            title = ours.get(number, title)
        if title and symbol not in owners.get(folded(title), ()):
            names = [apart(title, "", taken | owners.keys()), *names]
            taken.add(folded(names[0]))
        elif title:
            names = [title, *names]
        names = list(dict.fromkeys(names)) or [""]
        rows += [(number, symbol, name) for name in names]
    return sorted(rows, key=lambda row: row[0])


def build(rathena, tables):
    from agent_items import asks, items, own  # here: whoever only wants to know how far a skill reaches has no YAML

    rows = []
    skill_titles, status_titles = shown_names(tables)
    listed = {int(c[2]): clean(c[4]) for c in table(tables / "skill_list.tsv") if c[2].isdigit()}
    mob_names = {int(c[1]): clean(c[2]) for c in table(tables / "twro_text.tsv", "mob")}
    item_names = {int(c[1]): clean(c[3]) for c in table(tables / "ui_partials.tsv", "item")}
    map_names = {c[1]: clean(c[2]) for c in table(tables / "world_info.tsv", "map")}

    item_ids = {}
    ours = {r["Id"] for r in own()}
    for number, r in items(rathena).items():
        if number in ours and number not in item_names:
            continue  # an item that only our server has; the client cannot show it either
        category = CATEGORIES[r.get("Type", "Etc").lower()]
        item_ids[r["AegisName"].lower()] = number
        rows.append(("item", number, r["AegisName"], item_names.get(number, ""), category, r.get("Weight", 0),
                     r.get("Slots", 0), asks(r)))

    mobs = merged(rathena, MOB_FILES)
    mob_ids = {}
    for key, r in sorted(mobs.items(), key=lambda pair: int(pair[0])):
        mob_ids[r["AegisName"].lower()] = int(key)
        # mob.cpp get_bosstype: MVP mode or class Boss.
        boss = r.get("Class") == "Boss" or any(re.match(r"^      Mvp: true", line) for line in r["_lines"])
        rows.append(("mob", key, r["AegisName"], mob_names.get(int(key), ""), r.get("Level", 1),
                     index_of(RACES, r.get("Race"), 0), index_of(SIZES, r.get("Size"), 0),
                     index_of(ELEMENTS, r.get("Element"), 0), r.get("ElementLevel", 1), int(boss)))

    unit_types = enum_values(rathena / "src/map/skill.hpp", "enum e_skill_unit_id :", "UNT_")
    skills = merged(rathena, SKILL_FILES)
    skill_names = name_skills({int(key): r["Name"] for key, r in skills.items()}, listed, skill_titles)
    units, statuses = {}, {}
    icons = {r["Status"].lower(): r["Icon"] for r in records(rathena / "db/re/status.yml", "Status") if "Icon" in r}
    for key, r in sorted(skills.items(), key=lambda pair: int(pair[0])):
        lines, name = r["_lines"], skill_names.get(int(key), "")
        costs = {}
        for what in ("Hp", "Ap"):
            rate = leveled(lines, f"{what}RateCost", 6, "Amount")
            costs[what] = "?" if any(rate) else as_list(leveled(lines, f"{what}Cost", 6, "Amount"))
        rows.append(("skill", key, r["Name"], name, TARGETS.get(r.get("TargetType", "Passive"), "?"),
                     r.get("MaxLevel", 1), as_list(leveled(lines, "Range", 4, "Size")), costs["Hp"], costs["Ap"],
                     as_list(splash_of(lines))))
        inside = False
        for line in lines:
            if re.match(r"^    \S", line):
                inside = line.startswith("    Unit:")
            elif inside and (match := re.match(r"^      (?:Alternate)?Id: *(\w+)", line)):
                units.setdefault(unit_types[f"UNT_{match[1].upper()}"], set()).add(int(key))
        icon = icons.get(r.get("Status", "").lower())
        if icon and name and not r["Name"].startswith("NPC_"):  # "抓傷" is no word for bleeding
            statuses.setdefault(icon, []).append((int(key) not in listed, name))

    numbers = enum_values(rathena / "src/map/status.hpp", "enum efst_type", "EFST_")
    for name, icon in STATES.items():
        statuses.setdefault(icon, []).append((True, name))
    # What players learn comes first: it is the name to show where twRO has no title.
    by_skill = {icon: [name for _, name in sorted(names, key=lambda one: one[0])] for icon, names in statuses.items()}
    rows += [("status", *row) for row in status_rows(numbers, status_titles, by_skill, own_names.own("statusname"))]

    keys = []
    for line in (rathena / "db/map_index.txt").read_text(encoding="utf-8").splitlines():
        if line.split() and not line.startswith("//"):
            keys.append(line.split()[0])
    rows += [("map", key, map_names.get(key, "")) for key in dict.fromkeys(keys)]

    for r in merged(rathena, ["db/re/pet_db.yml", "db/import/pet_db.yml"], "Mob").values():
        food = item_ids.get(r.get("FoodItem", "").lower())
        if food and r["Mob"].lower() in mob_ids:
            rows.append(("petfood", mob_ids[r["Mob"].lower()], food))
    classes = enum_values(rathena / "src/map/homunculus.hpp", "enum e_homun_classid :", "MER_")
    for r in merged(rathena, ["db/re/homunculus_db.yml", "db/import/homunculus_db.yml"], "Class").values():
        food = item_ids.get(r.get("Food", "Pet_Food").lower())
        for name in sorted({r["Class"], r.get("EvolutionClass", r["Class"])}):
            if food and f"MER_{name.upper()}" in classes:
                rows.append(("homfood", classes[f"MER_{name.upper()}"], food))
    rows += [("unit", kind, *owners) for kind, owners in sorted(units.items()) if len(owners) == 1]
    return rows


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--rathena", required=True, type=pathlib.Path)
    parser.add_argument("--tables", required=True, type=pathlib.Path)
    parser.add_argument("--allow-missing", action="store_true", help="leave the names of a missing table out")
    args = parser.parse_args()
    missing = [name for name in TABLES if not (args.tables / name).exists()]
    if missing and not args.allow_missing:
        raise SystemExit(f"{args.tables}: no {', '.join(missing)}; nothing is made. Is --tables the build folder?")
    body = "".join("\t".join(map(str, row)) + "\n" for row in build(args.rathena, args.tables))
    digest = hashlib.sha256(body.encode()).hexdigest()[:12]
    out = f"# tools/datagen/build_agent_catalog.py\nversion\t{digest}\n{body}"
    sys.stdout.buffer.write(out.encode())
    print(f"{body.count(chr(10))} rows, version {digest}", file=sys.stderr)


if __name__ == "__main__":
    main()
