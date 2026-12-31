"""Puts ro_server into an installed folder: <dist>/server/ (docs/1-guide/102-ro-server-quickstart.md section 11).

  python tools/package/install_server.py dist [--rathena upstream/rathena] [--self-contained]

program/     the server (dotnet publish); replaced each time
rathena/     what it reads of rAthena: data, NPC scripts and the source files with the command names; replaced each time
data/import  this project's data; replaced each time, except conf/ and the files that you have put there yourself
conf/, data/import/conf/  settings: only files that are not there yet are written
docker/compose.yml        the database
"""
import argparse
import shutil
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SOURCE = {".cpp", ".hpp", ".h", ".inc"}
TEST_NPCS = ROOT / "server/npc/ro_client_test.txt"  # loaded by the docker rAthena and, in this repo, by ro_server
SHOPS = "costume_shops_tw.txt"
OURS = "installed.txt"  # in data/import: which files came from here, so that the others are known to be the user's
SETTINGS = ('  "PacketLengths": "../data/tables/packet_lengths_20260219.txt",\n'
            '  "McpInfoFile": "run/mcp.json",\n  "McpTraceDir": "run/traces",\n')


def replace(source: Path, to: Path, ignore=None) -> None:
    """Copies the folder, and only then takes the old one away."""
    new, old = to.with_name(to.name + ".new"), to.with_name(to.name + ".old")
    for left in (new, old):
        if left.exists():
            shutil.rmtree(left)
    shutil.copytree(source, new, ignore=ignore)
    if to.exists():
        to.rename(old)  # fails while the server runs from it, with everything still in place
    new.rename(to)
    if old.exists():
        shutil.rmtree(old)


def only_source(folder: str, names: list[str]) -> set[str]:
    return {name for name in names if (Path(folder) / name).is_file() and Path(name).suffix not in SOURCE}


def costume_shops(test_npcs: str) -> str:
    """The free costume shops in the middle of Prontera, without the NPCs beside them that are only for tests."""
    shops = [line for line in test_npcs.splitlines() if line.split("\t")[1:2] == ["shop"]]
    if not shops:
        raise ValueError("no shops among the test NPCs")
    return ("// The free costume shops (docs/1-guide/105-test-shops.md), written by tools/package/install_server.py\n"
            "// from server/npc/ro_client_test.txt. Installing again writes this file anew.\n" + "\n".join(shops) + "\n")


def replace_data(source: Path, to: Path, before: set[str]) -> list[str]:
    """Replaces the folder but keeps what the user has added; `before`: the files that the last installation wrote."""
    ignore = shutil.ignore_patterns("ro_client_test.*", "__pycache__")
    ours = {f"{to.name}/{path.relative_to(source).as_posix()}" for path in source.rglob("*")
            if path.is_file() and not ignore(str(path.parent), [path.name])}
    added = [path for path in to.rglob("*") if path.is_file()
             and f"{to.name}/{path.relative_to(to).as_posix()}" not in ours | before | {f"npc/{SHOPS}"}]
    yours = {path.relative_to(to): path.read_bytes() for path in added}
    replace(source, to, ignore)
    for name, content in yours.items():
        (to / name).parent.mkdir(parents=True, exist_ok=True)
        (to / name).write_bytes(content)
        print(f"kept your {to / name}")
    return sorted(ours)


def install_data(source: Path, to: Path, test_npcs: Path = TEST_NPCS) -> None:
    """db/ and npc/ of data/import, with the free costume shops."""
    to.mkdir(parents=True, exist_ok=True)
    listed = to / OURS
    before = set(listed.read_text(encoding="utf-8").split("\n")) if listed.is_file() else set()
    ours = [name for folder in ("db", "npc") for name in replace_data(source / folder, to / folder, before)]
    if not (to / "npc/ro_client_test.txt").exists():  # put there by hand it has the shops already
        (to / "npc" / SHOPS).write_text(costume_shops(test_npcs.read_text(encoding="utf-8")), encoding="utf-8", newline="\n")
        ours.append(f"npc/{SHOPS}")
    listed.write_text("\n".join(ours) + "\n", encoding="utf-8", newline="\n")


def keep_settings(source: Path, to: Path) -> None:
    for file in sorted(path for path in source.rglob("*") if path.is_file()):
        target = to / file.relative_to(source)
        if not target.exists():
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(file, target)
        elif target.read_bytes() != file.read_bytes():
            print(f"kept your {target}")


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("dist", type=Path)
    ap.add_argument("--rathena", type=Path, default=ROOT / "upstream/rathena")
    ap.add_argument("--self-contained", action="store_true", help="with .NET, for a computer that has none")
    args = ap.parse_args()
    if not (args.rathena / "src/map/script.cpp").is_file():
        print(f"{args.rathena}: no rAthena here (git submodule update --init upstream/rathena)", file=sys.stderr)
        return 2
    server, ours = args.dist.resolve() / "server", ROOT / "ro_server"
    published = ROOT / "build/ro_server/publish"
    if published.exists():
        shutil.rmtree(published)
    command = ["dotnet", "publish", str(ours / "src/RoServer.Host"), "-c", "Release", "-o", str(published),
               "-p:DebugType=None", "-p:DebugSymbols=false", "-r", "win-x64", "--self-contained", str(args.self_contained).lower(),
               # Or ten build workers stay behind, each with a console host.
               "-nodeReuse:false", "-p:UseSharedCompilation=false"]
    if code := subprocess.run(command).returncode:
        return code
    server.mkdir(parents=True, exist_ok=True)
    replace(published, server / "program")
    shutil.copy2(ours / "RoServer.slnx", server)  # how the server knows its folder
    (server / "docker").mkdir(exist_ok=True)
    shutil.copy2(ours / "docker/compose.yml", server / "docker")

    (server / "rathena/src").mkdir(parents=True, exist_ok=True)
    for name in ("db", "conf", "npc"):
        replace(args.rathena / name, server / "rathena" / name)
    for name in ("map", "common", "config", "custom"):
        replace(args.rathena / "src" / name, server / "rathena/src" / name, only_source)
    (server / "rathena/sql-files").mkdir(exist_ok=True)
    shutil.copy2(args.rathena / "sql-files/roulette_default_data.sql", server / "rathena/sql-files")
    shutil.copy2(args.rathena / "LICENSE", server / "rathena")

    keep_settings(ours / "data/import/conf", server / "data/import/conf")
    install_data(ours / "data/import", server / "data/import")
    settings = server / "conf/ro_server.json"
    if settings.exists():
        print(f"kept your {settings}")
    else:
        settings.parent.mkdir(exist_ok=True)
        settings.write_text((ours / "conf/ro_server.json").read_text(encoding="utf-8").replace("{\n", "{\n" + SETTINGS, 1), encoding="utf-8")
    print(f"ro_server is in {server}; check it with: program\\ro_server.exe --script-check")
    return 0


if __name__ == "__main__":
    sys.exit(main())
