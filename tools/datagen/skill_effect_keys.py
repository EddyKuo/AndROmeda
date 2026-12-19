"""List the keys of roBrowserLegacy src/DB/Skills/SkillEffect.js and compare
with what tools/datagen/build_appearance.py keeps (build/appearance_db.json), what
the ro_client / ro_core C++ code reads, and what roBrowserLegacy's own code
outside SkillEffect.js reads (SkillEffect[...].key).

usage: python -I tools/datagen/skill_effect_keys.py SkillEffect.js appearance_db.json RBL_SRC_DIR CPP_DIR [CPP_DIR...]
"""
import json
import re
import sys
from collections import Counter
from pathlib import Path

table, db_path, rbl_src, *cpp_dirs = sys.argv[1:]
text = Path(table).read_text(encoding="latin-1")
# Only the table entries, not the header comment. A multi-line entry closes
# with "};" in column 0: dropping that line merged it into the next entry.
body = "\n".join(line for line in text.splitlines()
                 if line.startswith("SkillEffect[") or line.startswith("\t") or line.startswith("}"))
used = Counter()
for entry in re.findall(r"^SkillEffect\[SK\.[A-Z0-9_]+\]\s*=\s*(\{.*?\});", body, re.M | re.S):
    for key in set(re.findall(r"\b([a-zA-Z_]\w*)\s*:", re.sub(r"'[^']*'", "''", entry))):
        used[key] += 1
documented = set(re.findall(r"^\s*\*\s*-\s*(\w+)(?:,\s*(\w+))?:", text, re.M))
documented = {key for pair in documented for key in pair if key}

db = json.loads(Path(db_path).read_text(encoding="utf-8"))
kept = Counter(key for entry in db.get("skill_effects", []) for key in entry if key != "id")

rbl_reads = Counter()
for path in Path(rbl_src).rglob("*.js"):
    if path.name == "SkillEffect.js":
        continue
    source = path.read_text(encoding="utf-8", errors="replace")
    for key in re.findall(r"SkillEffect\[[^\]]+\]\s*(?:&&\s*SkillEffect\[[^\]]+\])?\.(\w+)", source):
        rbl_reads[key] += 1
    if path.name == "EffectManager.js":
        # spamSkillDamage reads its keys through a local: play('damageEffectIdOnCaster', ...).
        for key in re.findall(r"play\('(\w+)'", source):
            rbl_reads[key] += 1

cpp = ""
for directory in cpp_dirs:
    for path in Path(directory).rglob("*"):
        if path.suffix in (".cpp", ".hpp"):
            cpp += path.read_text(encoding="utf-8", errors="replace")

keys = sorted(set(used) | documented | set(kept), key=lambda k: (-used.get(k, 0), k))
print(f"{'key':45} {'entries':>7} {'doc':>4} {'json':>5} {'rbl':>4} {'c++':>4}")
for key in keys:
    read = '"' + key + '"' in cpp
    print(f"{key:45} {used.get(key, 0):7} {'y' if key in documented else '':>4} {kept.get(key, 0):5} "
          f"{rbl_reads.get(key, 0):4} {'y' if read else '':>4}")
