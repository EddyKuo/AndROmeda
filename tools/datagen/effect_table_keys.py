"""List every row type and field of roBrowserLegacy EffectTable.js, and compare
with the rows tools/datagen/build_appearance.py kept (build/appearance_db.json) and
the field names the ro_client / ro_core C++ code reads.

usage: python -I tools/datagen/effect_table_keys.py EffectTable.js appearance_db.json SRC_DIR [SRC_DIR...] [--rbl RENDERER_DIR]
"""
import json
import re
import sys
from collections import defaultdict
from pathlib import Path

args = sys.argv[1:]
rbl = None
if "--rbl" in args:
    i = args.index("--rbl")
    rbl = Path(args[i + 1])
    del args[i:i + 2]
table, db_path, *sources = args
text = Path(table).read_text(encoding="latin-1")

# Rows: "\t\t{" ... "\t\t}" inside "\tKEY: [" ... "\t]"; one-line WATERFALL rows.
rows = []  # (effect, type, keys, raw values)
effect = None
row = None
for line in text.splitlines():
    one = re.match(r"^\t(\d+): \[\{(.*)\}\],?", line)
    if one:
        keys = dict(re.findall(r"(\w+):\s*([^,}]+)", one.group(2)))
        rows.append((one.group(1), keys.get("type", "?").strip("'"), keys))
        continue
    m = re.match(r"^\t(\d+|[a-z][a-z0-9_]*|'[^']+'): \[\s*$", line)
    if m:
        effect = m.group(1).strip("'")
        continue
    if effect is None:
        continue
    if re.match(r"^\t\t\{\s*$", line):
        row = {}
        continue
    if re.match(r"^\t\t\},?\s*$", line) and row is not None:
        rows.append((effect, str(row.get("type", "(none)")).strip("'"), row))
        row = None
        continue
    if re.match(r"^\t\],?\s*$", line):
        effect = None
        continue
    if row is not None:
        f = re.match(r"^\t\t\t(\w+)\s*:\s*(.*?)\s*$", line)
        if f:
            row[f.group(1)] = re.sub(r"\s*//.*$", "", f.group(2)).rstrip(",").strip()

db = json.loads(Path(db_path).read_text(encoding="utf-8"))
kept = defaultdict(lambda: defaultdict(int))  # type -> key -> count
kept_rows = defaultdict(int)
for entry in db["effects"]:
    for r in entry["rows"]:
        kept_rows[r.get("type", "(none)")] += 1
        for k in r:
            kept[r.get("type", "(none)")][k] += 1

code = ""
for s in sources:
    for p in Path(s).rglob("*"):
        if p.suffix in (".cpp", ".hpp"):
            code += p.read_text(encoding="utf-8", errors="replace")

js = ""
if rbl:
    for p in rbl.rglob("*.js"):
        if p.name != "EffectTable.js":
            js += p.read_text(encoding="latin-1")

by_type = defaultdict(lambda: defaultdict(list))
types = defaultdict(int)
for eff, typ, keys in rows:
    types[typ] += 1
    for k, v in keys.items():
        by_type[typ][k].append((eff, v))

print("# row types in EffectTable.js: rows / rows kept in appearance_db.json")
for typ, n in sorted(types.items(), key=lambda x: -x[1]):
    print(f"{typ}\t{n}\tkept {kept_rows.get(typ, 0)}")
print()
print("# per type: field, rows using it, kept in json, quoted in C++, used by roBrowserLegacy (effect.KEY / .KEY)")
for typ in sorted(by_type, key=lambda t: -types[t]):
    print(f"## {typ}")
    for k, uses in sorted(by_type[typ].items(), key=lambda x: -len(x[1])):
        # This row type only (the sum over every type credited a field kept for
        # another type), and the whole quoted key: '"pos' alone matched every
        # key that starts with pos.
        in_json = kept.get(typ, {}).get(k, 0)
        in_code = f'"{k}"' in code
        # make_particle (ro_client/src/app/main.cpp) builds the position keys at
        # run time: "pos" + x|y|z + Start, End, Rand, RandDiff, StartRand, ...
        if re.fullmatch(r"pos[xyz](Start|End|Rand|RandDiff|StartRand|EndRand|StartRandMiddle|EndRandMiddle|Smooth)?", k):
            in_code = in_code or 'std::string("pos")' in code
        in_js = bool(re.search(r"\b(effect|Params\.effect|self\.effect|EF_Init_Par|options|params)\.%s\b" % re.escape(k), js)) if js else None
        complex_ = sum(1 for _, v in uses if not re.fullmatch(r"'[^']*'|-?[\d.]+|true|false|\[[-\d.,\s]*\]", v.strip()))
        sample = uses[0][0]
        print(f"{k}\t{len(uses)}\tjson {in_json}\tc++ {'Y' if in_code else '-'}\trbl {'Y' if in_js else '-'}"
              f"\tnon-literal {complex_}\te.g. {sample}")
