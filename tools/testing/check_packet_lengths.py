"""Checks ro_client's own packet length table (protocol/packet_lengths_20260219.txt).

  check_packet_lengths.py table ROOT
      The file names its rathena commit, PACKETVER and generator; every line is "0xID LENGTH"; no ID twice;
      IDs ascending; and every packet in protocol/packets.yaml has the same length here.
  check_packet_lengths.py robrowser ROOT [--js FILE]
      Compares the table with roBrowserLegacy's packets2025_len_main.js (the table the client used before),
      prints every difference grouped by kind, and fails unless the differences are exactly the ones listed
      in protocol/packet_lengths_vs_robrowser.tsv. Exits 77 (ctest: skipped) when the .js file is not there.

ctest: ro_packet_lengths, ro_packet_lengths_vs_robrowser. Notes: docs/2-dev/21-client/213-packet-table.md section 7.
"""
from __future__ import annotations

import argparse
import os
import re
import sys
from collections import Counter
from pathlib import Path

PACKETVER = 20260219
SKIP = 77


def table_path(root: Path) -> Path:
    return root / "protocol" / f"packet_lengths_{PACKETVER}.txt"


def read_table(path: Path, errors: list[str]) -> dict[int, int]:
    lengths: dict[int, int] = {}
    header = []
    previous = -1
    for number, line in enumerate(path.read_text(encoding="utf-8").splitlines(), 1):
        if not line.strip():
            continue
        if line.startswith("#"):
            header.append(line)
            continue
        match = re.fullmatch(r"0x([0-9A-F]{4}) (-1|\d+)", line)
        if not match:
            errors.append(f"line {number}: not '0xID LENGTH' (upper-case 4-digit hex): {line!r}")
            continue
        packet, length = int(match.group(1), 16), int(match.group(2))
        if packet in lengths:
            errors.append(f"line {number}: 0x{packet:04X} listed twice ({lengths[packet]} and {length})")
        if packet <= previous:
            errors.append(f"line {number}: 0x{packet:04X} out of order")
        if length != -1 and length < 2:
            errors.append(f"line {number}: 0x{packet:04X} length {length} is shorter than the ID")
        previous = max(previous, packet)
        lengths[packet] = length
    text = "\n".join(header)
    if f"PACKETVER {PACKETVER}" not in text:
        errors.append(f"header does not name PACKETVER {PACKETVER}")
    if not re.search(r"# rathena: [0-9a-f]{40}\b", text):
        errors.append("header does not name the rathena commit")
    if "tools/datagen/gen_packet_lengths.py" not in text:
        errors.append("header does not name the generator")
    return lengths


def check_table(root: Path) -> int:
    errors: list[str] = []
    path = table_path(root)
    lengths = read_table(path, errors)
    # protocol/packets.yaml writes the same lengths a second time (gen_packets.py); they must agree.
    spec = (root / "protocol" / "packets.yaml").read_text(encoding="utf-8")
    checked = 0
    # ro_server's own packets (custom: ro_server, docs/2-dev/22-server/226-custom-packets.md) are not rathena's: they
    # must stay out of the table instead.
    custom = {m.group(1) for block in re.split(r"\n  - name: ", spec)[1:]
              if (m := re.match(r"(\w+)", block)) and re.search(r"^\s+custom: ro_server\s*$", block, re.M)}
    for name, packet, length in re.findall(r"- name: (\w+)\s+id: (0x[0-9a-fA-F]+)[\s\S]*?length: (-?\d+)", spec):
        if name in custom:
            if int(packet, 16) in lengths:
                errors.append(f"packets.yaml {name} 0x{int(packet, 16):04X} is ro_server's own but rathena's table has it")
            continue
        checked += 1
        packet, length = int(packet, 16), int(length)
        if lengths.get(packet) != length:
            errors.append(f"packets.yaml {name} 0x{packet:04X} length {length}, table {lengths.get(packet)}")
    for error in errors:
        print("FAIL", error)
    print(f"{path.name}: {len(lengths)} IDs, {checked} packets.yaml packets compared, {len(errors)} errors")
    return 1 if errors else 0


def read_js(path: Path) -> dict[int, int]:
    lengths = {}
    for line in path.read_text(encoding="utf-8", errors="replace").splitlines():
        match = re.search(r"length_list\[0x([0-9a-fA-F]+)\]\s*=\s*(-?\d+)", line)
        if match:
            lengths[int(match.group(1), 16)] = int(match.group(2))  # later lines win, as the .js does
    return lengths


def check_robrowser(root: Path, js: Path | None) -> int:
    relative = Path("roBrowserLegacy/src/Network/Packets/packets2025_len_main.js")
    # RO_UPSTREAM: a folder holding the reference repos, for a worktree whose upstream/ is empty.
    upstream = os.environ.get("RO_UPSTREAM")
    candidates = [js] if js else [root / "upstream" / relative, root.parent / "ro-research" / "upstream" / relative,
                                  Path(upstream) / relative if upstream else None]
    js = next((p for p in candidates if p and p.is_file()), None)
    if js is None:
        print("SKIP: roBrowserLegacy packets2025_len_main.js not found (pass --js or set RO_UPSTREAM)")
        return SKIP
    errors: list[str] = []
    generated = read_table(table_path(root), errors)
    old = read_js(js)
    actual = {}
    for packet in sorted(set(old) | set(generated)):
        if old.get(packet) != generated.get(packet):
            actual[packet] = (old.get(packet), generated.get(packet))
    expected = {}
    kinds = {}
    for line in (root / "protocol" / "packet_lengths_vs_robrowser.tsv").read_text(encoding="utf-8").splitlines():
        if line.startswith("#") or line.startswith("id\t") or not line.strip():
            continue
        packet, js_length, gen_length, kind = line.split("\t")
        packet = int(packet, 16)
        expected[packet] = (int(js_length) if js_length else None, int(gen_length) if gen_length else None)
        kinds[packet] = kind
    for packet in sorted(set(actual) | set(expected)):
        if actual.get(packet) != expected.get(packet):
            errors.append(f"0x{packet:04X}: robrowser/generated {actual.get(packet)}, listed {expected.get(packet)}")
    for packet, kind in kinds.items():
        if kind not in ("client_sends", "not_sent", "length_field", "robrowser_only"):
            errors.append(f"0x{packet:04X}: unknown kind {kind}")
    by_kind = Counter(kinds.values())
    print(f"{js}: {len(old)} IDs; generated: {len(generated)} IDs; {len(actual)} differ")
    for kind, count in sorted(by_kind.items()):
        print(f"  {kind}: {count}")
    for packet in sorted(actual):
        if kinds.get(packet) in ("length_field",):
            print(f"  0x{packet:04X} robrowser {actual[packet][0]} generated {actual[packet][1]} ({kinds[packet]})")
    for error in errors:
        print("FAIL", error)
    return 1 if errors else 0


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("mode", choices=["table", "robrowser"])
    parser.add_argument("root", type=Path)
    parser.add_argument("--js", type=Path)
    args = parser.parse_args()
    if args.mode == "table":
        return check_table(args.root)
    return check_robrowser(args.root, args.js)


if __name__ == "__main__":
    sys.exit(main())
