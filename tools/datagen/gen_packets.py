#!/usr/bin/env python3
"""Generates the C++ packet codecs from protocol/packets.yaml.

  python tools/datagen/gen_packets.py            write the generated files
  python tools/datagen/gen_packets.py --check    exit 1 if they are out of date

Writes ro_core/include/ro/packets_gen.hpp and ro_core/src/packets_gen.cpp: one
struct per packet, encode() and decode() for both directions, and the length
table. Every struct's fields must add up to its size and every fixed packet's
fields to its length, or generation stops. Format of the table: the comment
at the top of protocol/packets.yaml. Plan: docs/development/ro-server-plan.md §3.
"""
from __future__ import annotations

import argparse
import sys
from pathlib import Path

import yaml

ROOT = Path(__file__).resolve().parents[2]
SPEC = ROOT / 'protocol' / 'packets.yaml'
HEADER = ROOT / 'ro_core' / 'include' / 'ro' / 'packets_gen.hpp'
SOURCE = ROOT / 'ro_core' / 'src' / 'packets_gen.cpp'

INTS = {'u8': ('std::uint8_t', 1), 'u16': ('std::uint16_t', 2), 'u32': ('std::uint32_t', 4),
        'i16': ('std::int16_t', 2), 'i32': ('std::int32_t', 4), 'i64': ('std::int64_t', 8)}


class Field:
    def __init__(self, raw: dict, where: str):
        self.name = raw['name']
        parts = str(raw['type']).split()
        self.kind = parts[0]
        self.arg = parts[1] if len(parts) > 1 else None
        if self.kind in INTS:
            self.cpp, self.size = INTS[self.kind]
        elif self.kind == 'str':
            self.cpp, self.size = 'std::string', int(self.arg)
        elif self.kind == 'bytes':
            self.cpp, self.size = f'std::array<std::uint8_t, {int(self.arg)}>', int(self.arg)
        elif self.kind == 'ip':
            self.cpp, self.size = 'std::string', 4
        elif self.kind == 'pos':
            self.cpp, self.size = 'Pos', 3
        elif self.kind == 'pos2':
            self.cpp, self.size = 'Pos2', 6
        elif self.kind == 'text':
            self.cpp, self.size = 'std::string', None
        elif self.kind == 'list':
            self.cpp, self.size = f'std::vector<{camel(self.arg)}>', None
        else:
            sys.exit(f'{where}: unknown type {raw["type"]!r}')


def camel(name: str) -> str:
    return ''.join(p[:1].upper() + p[1:].lower() for p in name.split('_') if p)


def load():
    spec = yaml.safe_load(SPEC.read_text(encoding='utf-8'))
    structs = {}
    for name, raw in spec['structs'].items():
        fields = [Field(f, name) for f in raw['fields']]
        total = sum(f.size for f in fields)
        if total != raw['size']:
            sys.exit(f'struct {name}: fields add up to {total}, declared {raw["size"]}')
        structs[name] = {'name': name, 'size': raw['size'], 'fields': fields, 'source': raw['source']}
    packets, ids = [], {}
    for raw in spec['packets']:
        name = raw['name']
        fields = [Field(f, name) for f in raw['fields']]
        variable = raw['length'] == -1
        head = 4 if variable else 2
        fixed = head + sum(f.size for f in fields if f.size is not None)
        tails = [f for f in fields if f.size is None]
        if tails and (not variable or fields[-1] is not tails[0] or len(tails) > 1):
            sys.exit(f'{name}: text/list must be the one last field of a variable packet')
        for f in tails:
            if f.kind == 'list' and f.arg not in structs:
                sys.exit(f'{name}: unknown struct {f.arg}')
        if not variable and fixed != raw['length']:
            sys.exit(f'{name}: fields add up to {fixed} bytes, declared length {raw["length"]}')
        if raw['id'] in ids:
            sys.exit(f'{name}: id 0x{raw["id"]:04x} already used by {ids[raw["id"]]}')
        ids[raw['id']] = name
        if raw['dir'] not in ('c2s', 's2c'):
            sys.exit(f'{name}: dir must be c2s or s2c')
        packets.append({'name': name, 'id': raw['id'], 'length': raw['length'], 'dir': raw['dir'],
                        'server': raw['server'], 'source': raw['source'], 'fields': fields, 'min': fixed})
    return structs, packets


def struct_decl(cname: str, fields: list[Field], extra: list[str]) -> list[str]:
    out = [f'struct {cname} {{'] + [f'    {e}' for e in extra]
    for f in fields:
        init = '{}' if f.kind in INTS else ''
        out.append(f'    {f.cpp} {f.name}{init};')
    out.append(f'    bool operator==(const {cname}&) const = default;')
    out.append('};')
    return out


def write_fields(fields: list[Field], var: str, at: str) -> list[str]:
    """Lines that write var's fields starting at offset expression `at` into Out o."""
    lines, offset = [], 0
    for f in fields:
        pos = f'{at} + {offset}' if at != '0' else str(offset)
        if f.kind in INTS:
            lines.append(f'o.put<{f.cpp}>({pos}, {var}.{f.name});')
        elif f.kind == 'str':
            lines.append(f'o.text({pos}, {f.size}, {var}.{f.name}, "{f.name}");')
        elif f.kind == 'bytes':
            lines.append(f'o.raw({pos}, {var}.{f.name});')
        elif f.kind == 'ip':
            lines.append(f'o.ip({pos}, {var}.{f.name});')
        elif f.kind == 'pos':
            lines.append(f'o.pos({pos}, {var}.{f.name});')
        elif f.kind == 'pos2':
            lines.append(f'o.pos2({pos}, {var}.{f.name});')
        if f.size:
            offset += f.size
    return lines


def read_fields(fields: list[Field], var: str, at: str) -> list[str]:
    lines, offset = [], 0
    for f in fields:
        pos = f'{at} + {offset}' if at != '0' else str(offset)
        if f.kind in INTS:
            lines.append(f'{var}.{f.name} = in.get<{f.cpp}>({pos});')
        elif f.kind == 'str':
            lines.append(f'{var}.{f.name} = in.text({pos}, {f.size});')
        elif f.kind == 'bytes':
            lines.append(f'in.raw({pos}, {var}.{f.name});')
        elif f.kind == 'ip':
            lines.append(f'{var}.{f.name} = in.ip({pos});')
        elif f.kind == 'pos':
            lines.append(f'{var}.{f.name} = in.pos({pos});')
        elif f.kind == 'pos2':
            lines.append(f'{var}.{f.name} = in.pos2({pos});')
        if f.size:
            offset += f.size
    return lines


def generate(structs, packets) -> tuple[str, str]:
    h = ['// GENERATED by tools/datagen/gen_packets.py from protocol/packets.yaml: do not edit.',
         '// Wire-level packet structs and codecs, both directions (client and server).',
         '#pragma once', '',
         '#include "ro/protocol.hpp"', '',
         '#include <array>', '#include <cstdint>', '#include <span>', '#include <string>', '#include <vector>', '',
         'namespace ro::protocol::gen {', '',
         '// rathena WBUFPOS: 3 bytes.',
         'struct Pos {', '    std::uint16_t x{}, y{};', '    std::uint8_t dir{};',
         '    bool operator==(const Pos&) const = default;', '};', '',
         '// rathena WBUFPOS2: 6 bytes.',
         'struct Pos2 {', '    std::uint16_t x0{}, y0{}, x1{}, y1{};', '    std::uint8_t sx{}, sy{};',
         '    bool operator==(const Pos2&) const = default;', '};', '']
    for s in structs.values():
        h.append(f'// {s["name"]}, {s["size"]} bytes ({s["source"]}).')
        h += struct_decl(camel(s['name']), s['fields'], [f'static constexpr std::size_t size = {s["size"]};'])
        h.append('')
    for p in packets:
        h.append(f'// {p["name"]} 0x{p["id"]:04x}, {p["dir"]} ({p["server"]}), '
                 f'{"variable" if p["length"] == -1 else str(p["length"]) + " bytes"} ({p["source"]}).')
        h += struct_decl(camel(p['name']), p['fields'],
                         [f'static constexpr std::uint16_t id = 0x{p["id"]:04x};',
                          f'static constexpr int length = {p["length"]};',
                          f'static constexpr const char* name = "{p["name"]}";'])
        h.append(f'[[nodiscard]] Bytes encode(const {camel(p["name"])}& packet);')
        h.append(f'void decode(std::span<const std::uint8_t> bytes, {camel(p["name"])}& packet);')
        h.append('')
    h += ['// Decodes into a new T: gen::decode_as<gen::ZcAid>(bytes).',
          'template <class T> [[nodiscard]] T decode_as(std::span<const std::uint8_t> bytes) {',
          '    T packet;', '    decode(bytes, packet);', '    return packet;', '}', '',
          'struct PacketInfo {', '    std::uint16_t id;', '    int length; // -1: variable', '    const char* name;',
          '    bool client_to_server;', '    const char* server;', '};',
          f'inline constexpr std::array<PacketInfo, {len(packets)}> packets{{{{']
    for p in packets:
        h.append(f'    PacketInfo{{0x{p["id"]:04x}, {p["length"]}, "{p["name"]}", '
                 f'{"true" if p["dir"] == "c2s" else "false"}, "{p["server"]}"}},')
    h += ['}};', '', '// Adds every packet of the table to lengths.', 'void add_lengths(PacketLengths& lengths);', '',
          '} // namespace ro::protocol::gen', '']

    c = ['// GENERATED by tools/datagen/gen_packets.py from protocol/packets.yaml: do not edit.',
         '#include "ro/packets_gen.hpp"', '', '#include "packets_gen_io.hpp"', '',
         'namespace ro::protocol::gen {', '']
    for s in structs.values():
        cn = camel(s['name'])
        c.append(f'static void put_{cn}(Out& o, std::size_t at, const {cn}& v) {{')
        c += ['    ' + l for l in write_fields(s['fields'], 'v', 'at')]
        c += ['}', '']
        c.append(f'static {cn} get_{cn}(const In& in, std::size_t at) {{')
        c.append(f'    {cn} v;')
        c += ['    ' + l for l in read_fields(s['fields'], 'v', 'at')]
        c += ['    return v;', '}', '']
    for p in packets:
        cn = camel(p['name'])
        variable = p['length'] == -1
        head = 4 if variable else 2
        body = [f for f in p['fields'] if f.size is not None]
        tail = next((f for f in p['fields'] if f.size is None), None)
        # encode
        c.append(f'Bytes encode(const {cn}& packet) {{')
        if variable:
            if tail is None:
                c.append(f'    const std::size_t size = {p["min"]};')
            elif tail.kind == 'text':
                c.append(f'    const std::size_t size = {p["min"]} + packet.{tail.name}.size() + 1;')
            else:
                c.append(f'    const std::size_t size = {p["min"]} + packet.{tail.name}.size() * {camel(tail.arg)}::size;')
            c.append(f'    Out o(size, "{p["name"]}");')
            c.append(f'    o.put<std::uint16_t>(0, {cn}::id);')
            c.append('    o.put<std::uint16_t>(2, std::uint16_t(size));')
        else:
            c.append(f'    Out o({p["length"]}, "{p["name"]}");')
            c.append(f'    o.put<std::uint16_t>(0, {cn}::id);')
        c += ['    ' + l for l in write_fields(body, 'packet', str(head))]
        if tail is not None and tail.kind == 'text':
            c.append(f'    o.tail_text({p["min"]}, packet.{tail.name});')
        elif tail is not None:
            st = camel(tail.arg)
            c.append(f'    for (std::size_t i = 0; i < packet.{tail.name}.size(); ++i) '
                     f'put_{st}(o, {p["min"]} + i * {st}::size, packet.{tail.name}[i]);')
        c += ['    return o.take();', '}', '']
        # decode
        c.append(f'void decode(std::span<const std::uint8_t> bytes, {cn}& packet) {{')
        c.append(f'    const In in(bytes, {p["min"]}, "{p["name"]}");')
        c += ['    ' + l for l in read_fields(body, 'packet', str(head))]
        if tail is not None and tail.kind == 'text':
            c.append(f'    packet.{tail.name} = in.tail_text({p["min"]});')
        elif tail is not None:
            st = camel(tail.arg)
            c.append(f'    packet.{tail.name}.clear();')
            c.append(f'    for (std::size_t at = {p["min"]}; at + {st}::size <= in.length(); at += {st}::size) '
                     f'packet.{tail.name}.push_back(get_{st}(in, at));')
        c += ['}', '']
    c += ['void add_lengths(PacketLengths& lengths) {',
          '    for (const auto& p : packets) lengths.set(p.id, p.length);', '}', '',
          '} // namespace ro::protocol::gen', '']
    return '\n'.join(h), '\n'.join(c)


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument('--check', action='store_true', help='exit 1 if the generated files are out of date')
    args = ap.parse_args()
    header, source = generate(*load())
    stale = [p for p, text in ((HEADER, header), (SOURCE, source))
             if not p.exists() or p.read_text(encoding='utf-8') != text]
    if args.check:
        for p in stale:
            print(f'out of date: {p.relative_to(ROOT).as_posix()} (run python tools/datagen/gen_packets.py)')
        return 1 if stale else 0
    for p, text in ((HEADER, header), (SOURCE, source)):
        p.write_text(text, encoding='utf-8', newline='\n')
    print(f'wrote {HEADER.relative_to(ROOT).as_posix()}, {SOURCE.relative_to(ROOT).as_posix()}')
    return 0


if __name__ == '__main__':
    sys.exit(main())
