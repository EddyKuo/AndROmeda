#!/usr/bin/env python3
"""Builds every table ro_client and ro_studio read, in the right order. Needs Python 3.10 or newer and nothing else.

  python tools/datagen/build_tables.py --check          what is found, what is missing; writes nothing
  python tools/datagen/build_tables.py                  all tables
  python tools/datagen/build_tables.py --only quest_db.tsv --only pet_db.tsv

Works in the source tree (writes build/) and in an installed dist/ (writes data/tables/). It looks for
  the game files     --twro, then `grf` in ro_client.ini, then assets/twro/
  the reference data --upstream, then upstream/ (rathena, Hercules, roBrowserLegacy, rustnarok-client)
in the folder itself and the three above it. A table is replaced only after the new one is finished; a table that comes
out empty or less than half as long as before is not used (--force takes it anyway).
What each table is for: docs/2-dev/25-programs/257-data-generators-design.md section 2.
"""
import argparse
import os
import shutil
import subprocess
import sys
import tempfile
import time
from pathlib import Path

TOOLS = Path(__file__).resolve().parents[1]
ROOT = TOOLS.parent
INSTALLED = (ROOT / "ro_client.exe").is_file() or (ROOT / "ro_client").is_file()
EXE = ".exe" if os.name == "nt" else ""
# Made on the way and read by a later step only; not kept beside the tables of a release.
BETWEEN = ("skill_list.tsv",)


def up(name: str) -> Path | None:
    """A folder of this name in ROOT or one of the three folders above it."""
    return next((base / name for base in (ROOT, *list(ROOT.parents)[:3]) if (base / name).is_dir()), None)


def ini_folder(key: str) -> Path | None:
    """What ro_client.ini says; a relative path counts from its folder, as in ro_core/src/data_files.cpp."""
    file = ROOT / "ro_client.ini"
    if not file.is_file():
        return None
    for line in file.read_text(encoding="utf-8-sig", errors="replace").splitlines():
        name, _, value = line.partition("=")
        if name.strip() == key and value.strip():
            return ROOT / value.strip()
    return None


def program(name: str) -> Path:
    places = (TOOLS / "bin", ROOT / "build/tools/Release", ROOT / "build/tools")
    return next((p / (name + EXE) for p in places if (p / (name + EXE)).is_file()), places[0] / (name + EXE))


def steps(twro: Path, upstream: Path, server_data: Path, work: Path):
    """table -> (tables it reads, files it reads, command, the command writes the file itself)"""
    grf, lub = program("ro_grf_tool"), program("ro_lub_dump")
    data, data0, event, system = twro / "data.grf", twro / "data0.grf", twro / "event.grf", twro / "System"
    rathena, browser = upstream / "rathena", upstream / "roBrowserLegacy"
    effects = upstream / "rustnarok-client/src/fx/effects.txt"
    items = [rathena / f"db/re/item_db_{kind}.yml" for kind in ("equip", "etc", "usable")]
    hercules = upstream / "Hercules/db/re/item_db.conf"
    datagen, text, db = TOOLS / "datagen", TOOLS / "twro_text", browser / "src/DB"
    own = text / "own_names.py"  # what twRO has no Chinese for

    def many(option, values):
        return [part for value in values for part in (option, value)]

    return {
        "quest_db.tsv": ((), (lub, system / "OngoingQuestInfoList_True.lub", datagen / "own_quests.tsv"),
                         [datagen / "build_quest_db.py", "--lub-tool", lub, system / "OngoingQuestInfoList_True.lub"], False),
        "hat_effect_db.tsv": ((), (lub, data), [datagen / "build_hat_effects.py", "--lub-tool", lub, "--grf", data], False),
        "pet_db.tsv": ((), (lub, data, system / "PetEvolutionCln.lub"),
                       [datagen / "build_pet_db.py", "--lub-tool", lub, "--grf", data, "--evolution", system / "PetEvolutionCln.lub"], False),
        "shop_enchant_db.tsv": ((), (lub, data, *items),
                                [datagen / "build_shop_enchant_db.py", "--lub-tool", lub, "--grf", data, *many("--item-db", items)], False),
        "item_delay_db.tsv": ((), (items[0],), [datagen / "build_item_delays.py", "--rathena", rathena], False),
        "mob_element_db.tsv": ((), (rathena / "db/re/mob_db.yml",), [datagen / "build_mob_elements.py", "--rathena", rathena], False),
        "world_info.tsv": ((), (lub, grf, data, data0, event, system / "Towninfo.lub", db / "Map/WorldMap.js", rathena / "npc",
                             server_data / "npc"),
                           [datagen / "build_world_info.py", "--lub-tool", lub, "--grf-tool", grf, "--grf", data, "--system", system,
                            "--robrowser", browser, "--rathena", rathena, "--import", server_data,
                            *many("--gat-grf", (data0, event, data))], False),
        "server_cells.tsv": ((), (grf, data, data0, event, rathena / "db/map_cache.dat"),
                             [datagen / "build_server_cells.py", "--grf-tool", grf, "--rathena", rathena,
                              *many("--gat-grf", (data0, event, data))], False),
        "map_npcs.tsv": ((), (rathena / "npc/re/scripts_main.conf", server_data / "npc"),
                         [datagen / "build_map_npcs.py", "--rathena", rathena, "--import", server_data, "--out", work / "map_npcs.tsv"], True),
        "appearance_db.json": ((), (lub, grf, data, data0, system / "iteminfo_new.lub", db / "Jobs", items[0], hercules, effects, own),
                               [datagen / "build_appearance.py", "--grf-tool", grf, "--lub-tool", lub, "--tables", data, "--job", "0:초보자",
                                "--job-reference", db / "Jobs", "--status-reference", db / "Status", "--effect-reference", db,
                                "--skill-effect-extra", effects, "--status-effect-extra", effects, "--item-info", system / "iteminfo_new.lub",
                                "--item-db", items[0], "--item-db", hercules, data0, data], False),
        "twro_text.tsv": (("appearance_db.json",), (lub, data, data0, rathena / "npc", text / "tables"),
                          [text / "build_twro_text.py", "--lub-tool", lub, "--grf", data, "--grf", data0, "--rathena", rathena,
                           "--appearance", work / "appearance_db.json", "--out", work / "twro_text.tsv"], True),
        "ui_partials.tsv": (("appearance_db.json", "twro_text.tsv"), (lub, grf, data, system / "iteminfo_new.lub", *items, own),
                            [datagen / "build_ui_partials.py", "--lub-tool", lub, "--system", system, "--grf-tool", grf, "--grf", data,
                             "--rathena", rathena, "--tables", work], False),
        "skill_list.tsv": (("appearance_db.json",), (rathena / "db/re/skill_db.yml",),
                           [TOOLS / "testing/skill_sweep_list.py", "--appearance", work / "appearance_db.json", "--rathena", rathena,
                            "--tsv", work / "skill_list.tsv"], True),
        "agent_catalog.tsv": (("appearance_db.json", "skill_list.tsv", "twro_text.tsv", "ui_partials.tsv", "world_info.tsv"), (rathena / "db/re/mob_db.yml", own),
                              [datagen / "build_agent_catalog.py", "--rathena", rathena, "--tables", work], False),
        "mob_drops.tsv": (("agent_catalog.tsv",), (rathena / "db/re/mob_db.yml", rathena / "npc/re/scripts_main.conf", server_data / "npc"),
                          [datagen / "build_mob_drops.py", "--rathena", rathena, "--import", server_data,
                           "--catalog", work / "agent_catalog.tsv"], False),
    }


def lines(path: Path) -> int:
    with path.open("rb") as file:
        return sum(block.count(b"\n") for block in iter(lambda: file.read(1 << 20), b""))


def suspicious(new: Path, old: Path) -> str:
    """Why the new table is not to be used, or nothing."""
    if not new.is_file() or new.stat().st_size == 0:
        return "it came out empty"
    if old.is_file() and new.stat().st_size * 2 < old.stat().st_size:
        return f"it is only {new.stat().st_size:,} bytes, the one there has {old.stat().st_size:,}"
    return ""


def main(argv=None) -> int:
    for stream in (sys.stdout, sys.stderr):
        if hasattr(stream, "reconfigure"):
            stream.reconfigure(encoding="utf-8", errors="replace")
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--twro", type=Path, help="folder with data.grf, data0.grf, event.grf and System/")
    ap.add_argument("--upstream", type=Path, help="folder with the reference projects")
    ap.add_argument("--server-data", type=Path, help="ro_server's data/import (its own NPCs)")
    ap.add_argument("--out", type=Path, help="where the tables go")
    ap.add_argument("--only", action="append", default=[], metavar="TABLE", help="only this table; can be given again")
    ap.add_argument("--check", action="store_true", help="say what is found and missing, build nothing")
    ap.add_argument("--force", action="store_true", help="use a new table even if it looks too short")
    args = ap.parse_args(argv)

    twro = (args.twro or ini_folder("grf") or up("assets/twro") or ROOT / "assets/twro").resolve()
    upstream = (args.upstream or up("upstream") or ROOT / "upstream").resolve()
    server_data = (args.server_data or up("server/data/import") or up("ro_server/data/import") or ROOT / "server/data/import").resolve()
    out = (args.out or ROOT / ("data/tables" if INSTALLED else "build")).resolve()
    print(f"game files      {twro}\nreference data  {upstream}\nserver data     {server_data}\ntables go to    {out}\n")

    failed = []
    with tempfile.TemporaryDirectory(prefix="ro_tables_") as temporary:
        work = Path(temporary)
        plan = steps(twro, upstream, server_data, work)
        unknown = [name for name in args.only if name not in plan]
        if unknown:
            ap.error(f"no such table: {', '.join(unknown)}; there are {', '.join(plan)}")
        wanted = [name for name in plan if not args.only or name in args.only]
        # A step between is not kept, so it has to run again for the table that reads it.
        needed = {source for name in wanted for source in plan[name][0] if source in BETWEEN}
        wanted = [name for name in plan if name in wanted or name in needed]

        missing = {}
        for name in wanted:
            sources, files, _, _ = plan[name]
            gone = [str(path) for path in files if not path.exists()]
            gone += [source for source in sources if source in missing or (source not in wanted and not (out / source).is_file())]
            if gone:
                missing[name] = gone
        for name in wanted:
            print(f"{'MISSING' if name in missing else 'ok     '} {name}" + "".join(f"\n          {path}" for path in missing.get(name, ())))
        if args.check:
            return 1 if missing else 0
        print()

        built = set()
        for name in wanted:
            sources, _, command, writes_itself = plan[name]
            if name in missing or any(source in failed for source in sources):
                failed.append(name)
                print(f"{name}: left out, something it reads is missing")
                continue
            for source in sources:
                if source not in built and not (work / source).exists():
                    shutil.copy2(out / source, work / source)
            print(f"{name}: ", end="", flush=True)
            start = time.monotonic()
            target = work / name
            log = work / "messages.txt"
            with log.open("wb") as messages:
                environment = {**os.environ, "PYTHONUTF8": "1", "PYTHONDONTWRITEBYTECODE": "1"}
                with (open(os.devnull, "wb") if writes_itself else target.open("wb")) as stdout:
                    code = subprocess.run([sys.executable, *map(str, command)], cwd=work, env=environment, stdout=stdout, stderr=messages,
                                          check=False).returncode
            old = out / name
            why = f"the builder ended with code {code}" if code else suspicious(target, old)
            if why and not (args.force and not code and target.is_file()):
                failed.append(name)
                print(f"FAILED, the old one stays: {why}")
                print("".join(f"    {row}\n" for row in log.read_text(encoding="utf-8", errors="replace").splitlines()[-12:]), end="")
                continue
            built.add(name)
            count = f"{target.stat().st_size:,} bytes, {lines(target):,} lines, {time.monotonic() - start:.0f} s"
            if name in BETWEEN:
                print(count)
                continue
            same = old.is_file() and old.read_bytes() == target.read_bytes()
            if not same:
                out.mkdir(parents=True, exist_ok=True)
                fresh = old.with_name(name + ".new")
                shutil.copyfile(target, fresh)
                os.replace(fresh, old)
            print(count + (", same as before" if same else ""))
    print(f"\nfailed: {', '.join(failed)}" if failed else "\nall done; start the game again to use them")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
