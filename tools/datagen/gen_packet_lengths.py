"""Generates the packet length table ro_client uses (protocol/packet_lengths_20260219.txt) from rathena's headers.

rathena decides every length at compile time, so this compiles small programs against its headers with
PACKETVER fixed, the same way rathena's own map, char and login servers are built:

1. packet_db: clif_packetdb.hpp + clif_shuffle.hpp, with the registration macros swapped for a recorder.
2. Struct packets: every HEADER_x active at this PACKETVER (map packets.hpp and common/packets.hpp, one pass
   each because they clash), sized by sizeof(PACKET_x). A struct with a length member (packetLength,
   PacketLength, packetLen, packetSize, length) is variable length (-1).
3. Old-style map headers (enum packet_headers in packets_struct.hpp), sized by the struct clif.cpp sends them as.
4. Packets written by hand (WFIFOW(fd,0) = 0x08e2) in clif.cpp, char_clif.cpp and loginclif.cpp as this
   PACKETVER preprocesses them, sized by the WFIFOSET or clif_send after them.

Merge: a struct's size beats packet_db (packet_db keeps legacy placeholders such as 0x01D7 = 11 while the
struct sends 15), packet_db beats the hand-written pass.

The method, the merge order and the regular expressions follow rustnarok-client tools/packet-lengths
(run.sh, gen.cpp, old_headers.py, raw_headers.py; MIT, upstream/rustnarok-client/LICENSE-MIT), ported from
bash + g++ to Python + MSVC (cl /EP output is spaced differently, so the hand-written pass normalises spaces
first).

Needs MSVC (cl): run from a Developer prompt, or the script finds vcvars64.bat with vswhere.

Usage:
  python tools/datagen/gen_packet_lengths.py [--rathena DIR] [--packetver 20260219] [--out FILE] [--check]
--check regenerates into the work folder and exits 1 if the checked-in file differs.
"""
from __future__ import annotations

import argparse
import os
import re
import shutil
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
# RO_UPSTREAM: a folder holding the reference repos (rathena, roBrowserLegacy, ...),
# for a worktree whose own upstream/ is empty.
DEFAULT_RATHENA_CANDIDATES = [ROOT / "upstream" / "rathena"] + \
    ([Path(os.environ["RO_UPSTREAM"]) / "rathena"] if os.environ.get("RO_UPSTREAM") else [])

# Struct members that mark a variable-length packet (rathena names it differently per struct).
LENGTH_MEMBERS = ["packetLength", "PacketLength", "packetLen", "packetSize", "length"]


def die(message: str) -> None:
    print(f"gen_packet_lengths: {message}", file=sys.stderr)
    sys.exit(2)


# --- MSVC -------------------------------------------------------------------------------------------------

def msvc_environment() -> dict[str, str]:
    if shutil.which("cl"):
        return dict(os.environ)
    vswhere = Path(os.environ.get("ProgramFiles(x86)", r"C:\Program Files (x86)")) / \
        "Microsoft Visual Studio/Installer/vswhere.exe"
    candidates: list[Path] = []
    if vswhere.is_file():
        found = subprocess.run([str(vswhere), "-latest", "-products", "*", "-find",
                                r"VC\Auxiliary\Build\vcvars64.bat"], capture_output=True, text=True)
        candidates += [Path(line) for line in found.stdout.splitlines() if line.strip()]
    for edition in ("BuildTools", "Community", "Professional", "Enterprise"):
        for base in (r"C:\Program Files (x86)", r"C:\Program Files"):
            candidates.append(Path(base) / "Microsoft Visual Studio/2022" / edition /
                              "VC/Auxiliary/Build/vcvars64.bat")
    for vcvars in candidates:
        if vcvars.is_file():
            out = subprocess.run(f'"{vcvars}" >nul && set', shell=True, capture_output=True, text=True,
                                 encoding="mbcs" if os.name == "nt" else "utf-8", errors="replace")
            env = {}
            for line in out.stdout.splitlines():
                key, sep, value = line.partition("=")
                if sep:
                    env[key] = value
            if "INCLUDE" in env:
                return env
    die("MSVC (cl) not found: run from a Developer prompt")
    return {}


class Compiler:
    def __init__(self, rathena: Path, work: Path, packetver: int):
        self.env = msvc_environment()
        self.cl = shutil.which("cl", path=self.env.get("PATH") or self.env.get("Path")) or "cl"
        self.work = work
        src = rathena / "src"
        third = rathena / "3rdparty"
        self.flags = ["/nologo", "/std:c++17", "/EHsc", "/w", "/utf-8", f"/I{work}", f"/I{src / 'map'}",
                      f"/I{src / 'common'}", f"/I{src}", f"/I{third / 'libconfig'}",
                      f"/I{third / 'rapidyaml/src'}", f"/I{third / 'rapidyaml/ext/c4core/src'}",
                      f"/I{third / 'mysql/include'}", f"/I{third / 'pcre/include'}", f"/I{third / 'zlib/include'}",
                      f"/I{third}", f"/DPACKETVER={packetver}", "/DWIN32", "/D_WIN32", "/DHAS_TLS"]

    def run(self, args: list[str], check: bool = True) -> subprocess.CompletedProcess:
        result = subprocess.run([self.cl, *self.flags, *args], cwd=self.work, env=self.env, capture_output=True,
                                text=True, encoding="mbcs" if os.name == "nt" else "utf-8", errors="replace")
        if check and result.returncode != 0:
            die("cl failed:\n" + (result.stdout + result.stderr)[-4000:])
        return result

    def preprocess(self, source: Path) -> str:
        # /EP: preprocess to stdout without #line directives.
        result = subprocess.run([self.cl, *self.flags, "/EP", str(source)], cwd=self.work, env=self.env,
                                capture_output=True)
        if result.returncode != 0:
            die(f"preprocessing {source} failed:\n" + result.stderr.decode("mbcs", "replace")[-4000:])
        return result.stdout.decode("latin-1")

    def build_and_run(self, source: Path) -> str:
        exe = source.with_suffix(".exe")
        self.run([str(source), f"/Fe:{exe}", f"/Fo:{source.with_suffix('.obj')}"])
        return subprocess.run([str(exe)], capture_output=True, text=True, check=True).stdout


def parse_pairs(text: str) -> dict[int, int]:
    pairs = {}
    for line in text.splitlines():
        parts = line.split()
        if len(parts) == 2 and parts[0].startswith("0x"):
            pairs[int(parts[0], 16)] = int(parts[1])
    return pairs


# --- 1. packet_db -----------------------------------------------------------------------------------------

def packet_db_pass(cc: Compiler, rathena: Path) -> tuple[dict[int, int], set[int]]:
    """packet_db lengths, and the IDs whose last registration has a parse function (sent by the client)."""
    for name in ("clif_packetdb.hpp", "clif_shuffle.hpp"):
        text = (rathena / "src/map" / name).read_text(encoding="latin-1")
        text = re.sub(r"(?m)^[ \t]*#define packet\(cmd,length\).*$",
                      "#define packet(cmd,length) add_packet(cmd,length,0)", text)
        text = re.sub(r"(?m)^[ \t]*#define parseable_packet\(cmd,length,func,\.\.\.\).*$",
                      "#define parseable_packet(cmd,length,func,...) add_packet(cmd,length,1)", text)
        text = re.sub(r"(?m)^(#(ifndef|define|endif).*CLIF_(PACKETDB|SHUFFLE)_HPP.*)$", r"// \1", text)
        (cc.work / name).write_text(text, encoding="latin-1")
    source = cc.work / "gen_db.cpp"
    source.write_text(
        "// Prints rathena's packet_db (id length parsed; -1 = variable) for the PACKETVER it is compiled with.\n"
        "#include <cstdio>\n#include <map>\n#include \"packets.hpp\"\n"
        "static std::map<int, std::pair<int, int>> lengths;\n"
        "static void add_packet(int command, int length, int parsed) { lengths[command] = {(short)length, parsed}; }\n"
        "int main() {\n#include \"clif_packetdb.hpp\"\n#include \"clif_shuffle.hpp\"\n"
        "\tfor (auto& [command, entry] : lengths)\n"
        "\t\tstd::printf(\"0x%04X %d %d\\n\", command, entry.first, entry.second);\n}\n",
        encoding="latin-1")
    lengths: dict[int, int] = {}
    parsed: set[int] = set()
    for line in cc.build_and_run(source).splitlines():
        parts = line.split()
        if len(parts) == 3:
            lengths[int(parts[0], 16)] = int(parts[1])
            if parts[2] == "1":
                parsed.add(int(parts[0], 16))
    return lengths, parsed


# --- 2. struct packets ------------------------------------------------------------------------------------

TRAITS = "".join(
    f"template<typename T, typename = void> struct has_{m} : std::false_type {{}};\n"
    f"template<typename T> struct has_{m}<T, std::void_t<decltype(&T::{m})>> : std::true_type {{}};\n"
    for m in LENGTH_MEMBERS)
VARIABLE = " || ".join(f"has_{m}<type>::value" for m in LENGTH_MEMBERS)


def sizing_program(include: str, entries: list[tuple[str, str]]) -> str:
    lines = ["#include <cstdio>", "#include <type_traits>", include, TRAITS,
             f"#define ENTRY(id, type) std::printf(\"0x%04X %d\\n\", (int)(uint16)(id), "
             f"{VARIABLE} ? -1 : (int)sizeof(type));", "int main() {"]
    lines += [f"ENTRY({ident}, {struct})" for ident, struct in entries]
    lines.append("}")
    return "\n".join(lines) + "\n"


def compile_sizes(cc: Compiler, tag: str, include: str, entries: list[tuple[str, str]]) -> dict[int, int]:
    """Compiles the sizing program, dropping entries whose struct does not exist until it builds."""
    source = cc.work / f"gen_{tag}.cpp"
    for _ in range(50):
        source.write_text(sizing_program(include, entries), encoding="latin-1")
        result = cc.run([str(source), f"/Fe:{source.with_suffix('.exe')}", f"/Fo:{source.with_suffix('.obj')}"],
                        check=False)
        if result.returncode == 0:
            return parse_pairs(subprocess.run([str(source.with_suffix(".exe"))], capture_output=True, text=True,
                                              check=True).stdout)
        bad_lines = {int(m) for m in re.findall(rf"gen_{tag}\.cpp\((\d+)\)", result.stdout)}
        first_entry_line = sizing_program(include, []).count("\n")  # 1-based line of the first ENTRY
        drop = {line - first_entry_line for line in bad_lines if line >= first_entry_line}
        drop = {i for i in drop if 0 <= i < len(entries)}
        if not drop:
            die(f"{tag}: cl failed outside the entries:\n" + result.stdout[-4000:])
        entries = [e for i, e in enumerate(entries) if i not in drop]
    die(f"{tag}: too many rounds")
    return {}


def struct_pass(cc: Compiler, tag: str, include: str) -> tuple[dict[int, int], str]:
    probe = cc.work / f"pp_{tag}.cpp"
    probe.write_text(include + "\n", encoding="latin-1")
    text = cc.preprocess(probe)
    names = sorted(set(re.findall(r"const\s+int16\s+HEADER_(\w+)\s*=\s*(?:0x[0-9a-fA-F]+|\d+)", text)))
    structs = set(re.findall(r"\bstruct\s+PACKET_(\w+)\s*[{:]", text))
    entries = [(f"HEADER_{n}", f"PACKET_{n}") for n in names if n in structs]
    return compile_sizes(cc, tag, include, entries), text


# --- 3. old-style map headers -----------------------------------------------------------------------------

def old_header_pass(cc: Compiler, rathena: Path, map_text: str) -> dict[int, int]:
    # Only enum entries active at this PACKETVER (the enum is conditional too).
    start = map_text.find("enum packet_headers")
    active = set(re.findall(r"\b(\w+)\s*=\s*0x[0-9a-fA-F]+", map_text[start:map_text.index("};", start)])) \
        if start >= 0 else set()
    source = (rathena / "src/map/clif.cpp").read_text(encoding="latin-1")
    headers = (rathena / "src/map/packets_struct.hpp").read_text(encoding="latin-1")
    start = headers.index("enum packet_headers")
    enum = headers[start:headers.index("};", start)]
    pairs: list[tuple[str, str]] = []
    declaration = r"(?:struct\s+)?\b((?:PACKET|packet)_[A-Za-z0-9_]+)\s*[*&]?\s*{}\b"
    for name in sorted(set(re.findall(r"\b([A-Za-z0-9_]+)\s*=\s*0x[0-9a-fA-F]+", enum))):
        if name not in active:
            continue
        assignment = re.search(r"(\w+)\s*(?:\.|->)\s*[Pp]acket[Tt]ype\s*=\s*" + name + r"\b", source)
        if not assignment:
            continue  # never sent: an unused leftover
        found = re.findall(declaration.format(re.escape(assignment.group(1))), source[:assignment.start()])
        if found:
            pairs.append((name, found[-1]))
    # A struct sent with a literal ID (p.PacketType = 0xa1a; as clif_roulette_open does).
    for assignment in re.finditer(r"(\w+)\s*(?:\.|->)\s*[Pp]acket[Tt]ype\s*=\s*(0x[0-9a-fA-F]+)\s*;", source):
        found = re.findall(declaration.format(re.escape(assignment.group(1))), source[:assignment.start()])
        if found:
            pairs.append((assignment.group(2), found[-1]))
    return compile_sizes(cc, "old", '#include "packets.hpp"', pairs)


# --- 4. hand-written packets ------------------------------------------------------------------------------

# After normalise(): no spaces next to punctuation.
WRITE = (r"\(\*\(uint16\*\)\((?:session\[[^\]]+\]->wdata\+session\[[^\]]+\]->wdata_size\+\({0}\)"
         r"|\(\(uint8\*\)\(\([\w.>-]+\)\)\)\+\(\({0}\)\))\)\)=")
HEADER = re.compile(WRITE.format(0) + r"(0x[0-9a-fA-F]+|\d+|[A-Za-z_]\w*);")
FIELD_AT_2 = re.compile(WRITE.format(2))
SEND = re.compile(r"\b(?:WFIFOSET|clif_send)\(([^,]+),([^,)]+)")


def normalise(text: str) -> str:
    """Drops spaces next to punctuation inside a line; keeps indentation (a } in column 0 ends a function)."""
    text = re.sub(r"(?<=\S)[ \t]+(?=[^\w\s])", "", text)
    return re.sub(r"(?<=[^\w\s])[ \t]+(?=\S)", "", text)


def raw_pass(cc: Compiler, rathena: Path) -> tuple[dict[int, int], list[str]]:
    lengths: dict[int, int] = {}
    notes: list[str] = []
    for rel in ("map/clif.cpp", "char/char_clif.cpp", "login/loginclif.cpp"):
        text = normalise(cc.preprocess(rathena / "src" / rel))
        for header in HEADER.finditer(text):
            value = header.group(1)
            if not value[0].isdigit():
                # A variable: the last number given it earlier in the same function (which ends at a } in column 0).
                body = text[text.rfind("\n}", 0, header.start()) + 1:header.start()]
                given = re.findall(r"\b" + value + r"=(0x[0-9a-fA-F]+|\d+);", body)
                if not given:
                    continue
                value = given[-1]
            packet = int(value, 0)
            if packet >= 0x2700:
                continue  # rathena's server-to-server packets
            send = SEND.search(text, header.end())
            size = send.group(2).strip() if send else ""
            if "packet_db[" in size:
                continue
            if size.isdigit():
                lengths.setdefault(packet, int(size))
            elif send and FIELD_AT_2.search(text, header.end(), send.start()):
                lengths.setdefault(packet, -1)
            else:
                notes.append(f"0x{packet:04X}: no length found ({size or 'not sent'}) in {rel}")
    return lengths, notes


# --- main -------------------------------------------------------------------------------------------------

def rathena_commit(rathena: Path) -> str:
    result = subprocess.run(["git", "-C", str(rathena), "rev-parse", "HEAD"], capture_output=True, text=True)
    return result.stdout.strip() or "unknown"


def generate(rathena: Path, packetver: int, work: Path) -> tuple[str, list[str]]:
    work.mkdir(parents=True, exist_ok=True)
    cc = Compiler(rathena, work, packetver)
    db, parsed = packet_db_pass(cc, rathena)
    structs_map, map_text = struct_pass(cc, "map", '#include "packets.hpp"')
    structs_common, _ = struct_pass(cc, "common", "#include <common/packets.hpp>")
    structs_old = old_header_pass(cc, rathena, map_text)
    raw, notes = raw_pass(cc, rathena)
    merged: dict[int, int] = {}
    merged.update(raw)
    merged.update(db)
    for table in (structs_common, structs_map, structs_old):
        merged.update(table)
    # Where each length came from, for reviewing differences (not checked in).
    sources = (("hand-written", raw), ("packet_db", db), ("login/char struct", structs_common),
               ("map struct", structs_map), ("old-style struct", structs_old))
    with open(work / "provenance.tsv", "w", encoding="utf-8", newline="\n") as file:
        file.write("id\tlength\t" + "\t".join(name for name, _ in sources) + "\tparsed by rathena\n")
        for packet, length in sorted(merged.items()):
            file.write(f"0x{packet:04X}\t{length}\t" +
                       "\t".join(str(table.get(packet, "")) for _, table in sources) +
                       f"\t{'yes' if packet in parsed else ''}\n")
    counts = (f"packet_db {len(db)}, map structs {len(structs_map)}, login/char structs {len(structs_common)}, "
              f"old-style {len(structs_old)}, hand-written {len(raw)}; total {len(merged)}")
    lines = [
        f"# Packet lengths rathena uses for PACKETVER {packetver} (login, char and map servers).",
        "# Format: 0xID LENGTH, one per line; -1 = variable length (uint16 total length at offset 2).",
        f"# rathena: {rathena_commit(rathena)}",
        "# Generator: tools/datagen/gen_packet_lengths.py (method after rustnarok-client tools/packet-lengths, MIT).",
        f"# Sources: {counts}.",
        "# Do not edit: regenerate with python tools/datagen/gen_packet_lengths.py.",
    ]
    lines += [f"0x{packet:04X} {length}" for packet, length in sorted(merged.items())]
    return "\n".join(lines) + "\n", [counts, *notes]


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--rathena", type=Path)
    parser.add_argument("--packetver", type=int, default=20260219)
    parser.add_argument("--out", type=Path)
    parser.add_argument("--work", type=Path, default=ROOT / "build" / "packet_lengths_work")
    parser.add_argument("--check", action="store_true", help="exit 1 if the checked-in file is out of date")
    args = parser.parse_args()
    rathena = args.rathena or next((p for p in DEFAULT_RATHENA_CANDIDATES if (p / "src/map/clif.cpp").is_file()), None)
    if rathena is None:
        die("rathena not found: pass --rathena or set RO_UPSTREAM")
    out = args.out or ROOT / "protocol" / f"packet_lengths_{args.packetver}.txt"
    text, notes = generate(rathena, args.packetver, args.work)
    for note in notes:
        print(note, file=sys.stderr)
    if args.check:
        current = out.read_text(encoding="utf-8") if out.is_file() else ""
        if current != text:
            print(f"{out} is out of date: run gen_packet_lengths.py", file=sys.stderr)
            return 1
        print(f"{out} is up to date")
        return 0
    out.write_text(text, encoding="utf-8", newline="\n")
    print(f"wrote {out}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
