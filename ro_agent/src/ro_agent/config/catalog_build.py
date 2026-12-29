"""Makes ``demo_catalog.json`` from the project's own tables. For developers; the program never runs it.

    uv run python -m ro_agent.config.catalog_build --dist <ro-research>/build --rathena <ro-research>/upstream/rathena

Sources: skill_list.tsv, twro_text.tsv (mob rows) and ui_partials.tsv (item and map rows) for the Chinese names;
rathena's db/re/*.yml, db/map_index.txt and src/map/status.hpp for symbols and numbers. Nothing is made up here: a
name that none of them has is reported and left out. All skills go in; of the other tables only what the presets name,
with everything of the same name, because a name that means two things must be refused offline as well.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import re
import sys
from collections.abc import Iterator, Sequence
from pathlib import Path
from typing import Any

from ro_agent.config.catalog import JsonCatalog, Row
from ro_agent.config.loader import CATEGORIES, SECTIONS, names_of
from ro_agent.config.models import PlanFile
from ro_agent.config.profile import Problem
from ro_agent.config.resolver import NUMBERED, SHARED_NAMES, special_problem
from ro_agent.config.values import Ref
from ro_agent.config.walk import as_number
from ro_agent.config.yaml_reader import read_bytes

OUTPUT = Path(__file__).with_name("demo_catalog.json")
PRESETS = Path(__file__).parents[3] / "presets"
SKILL_JOBS = Path(__file__).parents[3] / "tests/unit/config/skill_jobs.json"

# States that no skill of a player's own is named after, by their usual names, as the "Opt" states of status.hpp.
STATES = {
    "石化": "EFST_BODYSTATE_STONECURSE",
    "冰凍": "EFST_BODYSTATE_FREEZING",
    "昏迷": "EFST_BODYSTATE_STUN",
    "睡眠": "EFST_BODYSTATE_SLEEP",
    "中毒": "EFST_HEALTHSTATE_POISON",
    "詛咒": "EFST_HEALTHSTATE_CURSE",
    "沉默": "EFST_HEALTHSTATE_SILENCE",
    "混亂": "EFST_HEALTHSTATE_CONFUSION",
    "黑暗": "EFST_HEALTHSTATE_BLIND",
    "出血": "EFST_HEALTHSTATE_BLOODING",
    "過熱": "EFST_OVERHEAT",
}
# Not in a preset, but an example in 265 §4.1 of one name with two items, a map, and what the lesson of the mock world
# is about: wood, and the arrows that it makes.
EXTRA: tuple[tuple[str, Ref], ...] = (("item", "棉襯衫"), ("map", "prt_maze01"), ("item", 1019), ("item", 1755))


def _tsv(path: Path, kind: str | None = None) -> Iterator[list[str]]:
    for line in path.read_text(encoding="utf-8").splitlines():
        cells = line.split("\t")
        if kind is None or cells[0] == kind:
            yield cells


def _records(path: Path) -> Iterator[dict[str, str]]:
    """The top fields of each record of a rathena YAML table; reading them whole takes minutes."""
    record: dict[str, str] = {}
    for line in path.read_text(encoding="utf-8").splitlines():
        if match := re.match(r"^(?:  - |    )(\w+): *(.*?)\s*(?: #.*)?$", line):
            if line.startswith("  - "):
                if record:
                    yield record
                record = {}
            record[match[1]] = match[2].strip("\"'")
    if record:
        yield record


def skills(dist: Path, rathena: Path) -> list[Row]:
    names = {int(c[2]): c[4].strip() for c in _tsv(dist / "skill_list.tsv") if c[2].isdigit()}
    rows = _records(rathena / "db/re/skill_db.yml")
    return [Row(int(r["Id"]), r["Name"], names.get(int(r["Id"]))) for r in rows if "Id" in r and "Name" in r]


def monsters(dist: Path, rathena: Path) -> list[Row]:
    symbols = {int(r["Id"]): r["AegisName"] for r in _records(rathena / "db/re/mob_db.yml") if "AegisName" in r}
    names = {int(c[1]): c[2].strip() for c in _tsv(dist / "twro_text.tsv", "mob")}
    return [Row(id_, symbols.get(id_), names.get(id_)) for id_ in sorted(symbols.keys() | names.keys())]


def items(dist: Path, rathena: Path) -> list[Row]:
    symbols: dict[int, str] = {}
    for part in ("usable", "equip", "etc"):
        for record in _records(rathena / f"db/re/item_db_{part}.yml"):
            if "AegisName" in record:
                symbols[int(record["Id"])] = record["AegisName"]
    named = {int(c[1]): (c[3].strip(), int(c[2])) for c in _tsv(dist / "ui_partials.tsv", "item")}
    ids = sorted(symbols.keys() | named.keys())
    # The client has names for a second fly wing that no server gives out: nobody means that one.
    real = {named[i] for i in symbols if i in named}
    return [Row(i, symbols.get(i), *named.get(i, (None, 0))) for i in ids if i in symbols or named[i] not in real]


def status_numbers(rathena: Path) -> dict[str, int]:
    text = (rathena / "src/map/status.hpp").read_text(encoding="utf-8", errors="replace")
    body = text.split("enum efst_type", 1)[1].split("};", 1)[0]
    body = re.sub(r"/\*.*?\*/", "", re.sub(r"//.*", "", body), flags=re.DOTALL)
    if re.search(r"^\s*#", body, re.MULTILINE):
        raise SystemExit("status.hpp: the EFST list has #if lines; this reader would count wrong")
    numbers: dict[str, int] = {}
    last = -1
    for name, value in re.findall(r"\b(EFST_\w+)\s*(?:=\s*(-?\w+))?\s*,", body):
        last = int(value, 0) if value else last + 1
        numbers[name] = last
    return numbers


def statuses(dist: Path, rathena: Path) -> list[Row]:
    """A status is called what the skill that gives it is called: skill, its Status, that status's Icon, the number."""
    numbers = status_numbers(rathena)
    icons = {r["Status"].lower(): r["Icon"] for r in _records(rathena / "db/re/status.yml") if "Icon" in r}
    names = {c[3]: c[4].strip() for c in _tsv(dist / "skill_list.tsv")}
    found: dict[tuple[str, str], None] = {}
    for record in _records(rathena / "db/re/skill_db.yml"):
        icon, name = icons.get(record.get("Status", "").lower()), names.get(record.get("Name", ""))
        if icon and name and icon in numbers:
            found[(icon, name)] = None
    for name, icon in STATES.items():
        found[(icon, name)] = None
    rows = [Row(numbers[icon], icon, name) for icon, name in found]
    named = {row.aegis for row in rows}
    rows += [Row(number, symbol) for symbol, number in numbers.items() if symbol not in named and number >= 0]
    # Of several names for one status the first is shown: the one of the skill that comes first.
    return sorted(rows, key=lambda row: row.id)


def maps(dist: Path, rathena: Path) -> list[Row]:
    # The number is the one of db/map_index.txt. The label stays the file's name, which is what the game reports.
    rows, last = [], 0
    for line in (rathena / "db/map_index.txt").read_text(encoding="utf-8").splitlines():
        cells = line.split()
        if cells and not line.startswith("//"):
            last = int(cells[1]) if len(cells) > 1 and cells[1].isdigit() else last + 1
            rows.append(Row(last, cells[0]))
    return rows


def full(dist: Path, rathena: Path) -> dict[str, list[Row]]:
    return {
        "skill": skills(dist, rathena),
        "monster": monsters(dist, rathena),
        "item": items(dist, rathena),
        "status": statuses(dist, rathena),
        "map": maps(dist, rathena),
    }


def as_json(tables: dict[str, list[Row]], complete: Sequence[str] = ()) -> dict[str, Any]:
    domains = {
        domain: {"complete": domain in complete, "rows": [[r.id, r.aegis, r.name, r.slots] for r in rows]}
        for domain, rows in tables.items()
    }
    digest = hashlib.sha256(json.dumps(domains, ensure_ascii=False).encode()).hexdigest()[:12]
    return {"version": f"demo-{digest}", "domains": domains}


def switched_on(text: str) -> str:
    """A job file with its rules in comments made real: they are examples to be used, so they must work too."""
    return re.sub(r"^  # (- skill:|  \w+: )", r"  \1", text, flags=re.MULTILINE)


def preset_names(presets: Path) -> dict[tuple[str, Ref], str]:
    """Every name the presets use, rules in comments included, with the first place."""
    found: dict[tuple[str, Ref], str] = {}
    problems: list[Problem] = []
    for path in sorted(presets.rglob("*.yaml")):
        category = path.relative_to(presets).parts[0]
        model = CATEGORIES[category][1] if category in CATEGORIES else SECTIONS.get(path.stem, PlanFile)
        text = switched_on(path.read_text(encoding="utf-8"))
        if tree := read_bytes(text.encode(), path.relative_to(presets).as_posix(), problems):
            for placed in names_of(model, tree):
                if special_problem(placed.use) is None:
                    found.setdefault((placed.use.domain, placed.use.ref), str(placed.source))
    if problems:
        raise SystemExit("\n".join(map(str, problems)))
    return found


def _queries(ref: Ref) -> list[Ref]:
    number = NUMBERED.match(ref) if isinstance(ref, str) else None
    return [int(number[2]), number[1]] if number else [as_number(ref)]


def build(dist: Path, rathena: Path, presets: Path) -> tuple[dict[str, Any], list[str]]:
    """The catalog, and what is wrong with the presets' names."""
    tables = full(dist, rathena)
    everything = JsonCatalog(as_json(tables, tuple(tables)))
    keep: dict[str, dict[Row, None]] = {domain: {} for domain in tables}
    keep["skill"] = dict.fromkeys(tables["skill"])
    keep["status"] = {row: None for row in tables["status"] if row.name in STATES}
    complaints = []
    wanted = preset_names(presets) | dict.fromkeys(EXTRA, "")
    for (domain, ref), place in wanted.items():
        queries = _queries(ref)
        for query in queries:
            rows = everything.rows(domain, query)
            for row in rows:
                keep[domain][row] = None
        answer = everything.resolve(domain, queries[:1])[0]
        shared = answer.status == "ambiguous" and domain in SHARED_NAMES
        if place and answer.status != "resolved" and not shared:
            complaints.append(f"{place}: {domain} {ref}: {answer.status} {'、'.join(answer.candidates)}")
    kept = {domain: [row for row in tables[domain] if row in rows] for domain, rows in keep.items()}
    return as_json(kept, ("skill",)), complaints


def skill_jobs(dist: Path, catalog: dict[str, Any], presets: Path) -> dict[str, list[Any]]:
    """Skill id to its kind and the jobs that have it, for the skills in the presets: the tests check the routes."""
    known = JsonCatalog(catalog)
    refs = [ref for domain, ref in preset_names(presets) if domain == "skill"]
    used = {row.id for ref in refs for row in known.rows("skill", _queries(ref)[0])}
    found: dict[str, list[Any]] = {}
    for cells in _tsv(dist / "skill_list.tsv"):
        if cells[2].isdigit() and int(cells[2]) in used:
            found.setdefault(cells[2], [cells[6], []])[1].append(int(cells[0]))
    return dict(sorted(found.items(), key=lambda item: int(item[0])))


def dump(catalog: dict[str, Any]) -> str:
    """One row on a line, so that a change can be read in a diff."""
    parts = []
    for domain, table in catalog["domains"].items():
        rows = ",\n".join("      " + json.dumps(row, ensure_ascii=False) for row in table["rows"])
        flag = json.dumps(table["complete"])
        parts.append(f'    "{domain}": {{\n     "complete": {flag},\n     "rows": [\n{rows}\n     ]\n    }}')
    inside = ",\n".join(parts)
    return f'{{\n  "version": "{catalog["version"]}",\n  "domains": {{\n{inside}\n  }}\n}}\n'


def main() -> int:
    parser = argparse.ArgumentParser(description="Makes demo_catalog.json")
    parser.add_argument("--dist", type=Path, required=True)
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--presets", type=Path, default=PRESETS)
    parser.add_argument("--out", type=Path, default=OUTPUT)
    parser.add_argument("--jobs-out", type=Path, default=SKILL_JOBS)
    args = parser.parse_args()
    catalog, complaints = build(args.dist, args.rathena, args.presets)
    for line in complaints:
        print(line, file=sys.stderr)
    if complaints:
        return 1
    args.out.write_text(dump(catalog), encoding="utf-8", newline="\n")
    jobs = [f'  "{id_}": {json.dumps(row)}' for id_, row in skill_jobs(args.dist, catalog, args.presets).items()]
    args.jobs_out.write_text("{\n" + ",\n".join(jobs) + "\n}\n", encoding="utf-8", newline="\n")
    print({domain: len(table["rows"]) for domain, table in catalog["domains"].items()}, catalog["version"])
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
