#!/usr/bin/env python3
"""Generates the C++ and C# packet codecs from protocol/packets.yaml.

  python tools/datagen/gen_packets.py            write the generated files
  python tools/datagen/gen_packets.py --check    exit 1 if they are out of date

Writes ro_core/include/ro/packets_gen.hpp and ro_core/src/packets_gen.cpp: one
struct per packet, encode() and decode() for both directions, and the length
table. Also writes ro_server/src/RoServer.Protocol/Generated/Packets.g.cs, the
same codecs for the C# server (docs/2-dev/22-server/227-csharp-server-prd.md M0-2). Every struct's fields must add up to its size and every fixed packet's
fields to its length, or generation stops. Format of the table: the comment
at the top of protocol/packets.yaml. Plan: docs/9-archive/91-plans/914-ro-server-plan.md §3.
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
CSHARP = ROOT / 'ro_server' / 'src' / 'RoServer.Protocol' / 'Generated' / 'Packets.g.cs'
VECTORS = ROOT / 'protocol' / 'vectors'

INTS = {'u8': ('std::uint8_t', 1), 'u16': ('std::uint16_t', 2), 'u32': ('std::uint32_t', 4),
        'i8': ('std::int8_t', 1), 'i16': ('std::int16_t', 2), 'i32': ('std::int32_t', 4), 'i64': ('std::int64_t', 8),
        'u64': ('std::uint64_t', 8)}


STRUCT_SIZES: dict[str, int] = {}


class Field:
    def __init__(self, raw: dict, where: str):
        self.name = raw['name']
        self.member = self.name  # the C++ member name (see check_field_names)
        parts = str(raw['type']).split()
        self.kind = parts[0]
        self.arg = parts[1] if len(parts) > 1 else None
        self.count = int(parts[2]) if len(parts) > 2 and self.kind == 'array' else None
        # `text FIELD` / `list STRUCT FIELD`: the byte or entry count is the earlier integer FIELD (M0-1);
        # without it the text or list runs to the end of the packet.
        self.count_field = None
        self.count_of = None  # set on the integer field that counts another one
        self.bits = None      # [(name, width)] for an integer split into bit fields
        if self.kind in ('struct', 'array'):
            if self.arg not in STRUCT_SIZES:
                sys.exit(f'{where}: unknown or later-declared struct {self.arg!r}')
            one = STRUCT_SIZES[self.arg]  # None: a struct with a counted text or list inside
            if self.kind == 'struct':
                self.cpp, self.size = camel(self.arg), one
            else:
                if not self.count:
                    sys.exit(f'{where}: array needs a count: array STRUCT N')
                self.cpp, self.size = f'std::array<{camel(self.arg)}, {self.count}>', None if one is None else one * self.count
        elif self.kind in INTS:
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
            self.count_field = self.arg
        elif self.kind == 'list':
            if self.arg not in STRUCT_SIZES:
                sys.exit(f'{where}: unknown or later-declared struct {self.arg!r}')
            self.cpp, self.size = f'std::vector<{camel(self.arg)}>', None
            self.count_field = parts[2] if len(parts) > 2 else None
        else:
            sys.exit(f'{where}: unknown type {raw["type"]!r}')
        if 'bits' in raw:
            if self.kind not in ('u8', 'u16', 'u32', 'u64'):
                sys.exit(f'{where}: {self.name}: bits need an unsigned integer')
            self.bits = []
            for b in raw['bits']:
                name, _, width = str(b).partition(':')
                self.bits.append((name.strip(), int(width)))
            if sum(w for _, w in self.bits) != self.size * 8:
                sys.exit(f'{where}: {self.name}: bit widths add up to {sum(w for _, w in self.bits)}, '
                         f'the field has {self.size * 8}')

    @property
    def elem_dynamic(self) -> bool:
        """A list or array whose entries differ in length."""
        return self.kind in ('list', 'array', 'struct') and STRUCT_SIZES.get(self.arg, 0) is None

    @property
    def plain_tail(self) -> bool:
        """The old tail kinds: text or a list of fixed entries to the end of the packet."""
        return self.kind in ('text', 'list') and self.count_field is None and not self.elem_dynamic


def needs_cursor(fields: list) -> bool:
    """Fields whose offsets depend on the data: counted text/lists or entries of different length (M0-1)."""
    return any(f.count_field or f.elem_dynamic for f in fields)


def link_counts(owner: str, fields: list) -> None:
    """Each `text F` / `list S F` points at an earlier integer F, which the encoders then write from the data."""
    seen = {}
    for f in fields:
        if f.count_field:
            c = seen.get(f.count_field)
            if c is None or c.kind not in INTS:
                sys.exit(f'{owner}: {f.name} is counted by {f.count_field!r}, which must be an earlier integer field')
            if c.count_of is not None:
                sys.exit(f'{owner}: {c.name} counts two fields')
            c.count_of = f
        seen[f.name] = f


# Static members the generated structs have (struct_decl extra): a field may not reuse these names.
PACKET_MEMBERS = {'id', 'length', 'name'}
STRUCT_MEMBERS = {'size'}
# C++ keywords a rathena field name can be (e.g. `class`): the C++ member gets the same trailing underscore.
CPP_KEYWORDS = {'class', 'delete', 'default', 'new', 'operator', 'private', 'public', 'protected', 'register',
                'template', 'this', 'union', 'switch', 'case', 'char', 'int', 'long', 'short', 'signed', 'unsigned',
                'bool', 'float', 'double', 'auto', 'const', 'static', 'struct', 'enum', 'typename', 'virtual',
                'friend', 'inline', 'namespace', 'using', 'return', 'goto', 'do', 'for', 'while', 'if', 'else',
                'break', 'continue', 'true', 'false', 'void', 'volatile', 'explicit', 'export', 'extern', 'mutable',
                'sizeof', 'typedef', 'typeid', 'try', 'catch', 'throw', 'and', 'or', 'not', 'xor'}


def check_field_names(owner: str, fields: list, members: set[str]) -> None:
    """
    Fails on a field name used twice. A field named like a generated static member (rathena's own field is often
    `name` or `id`) keeps its name in the spec and in C#, where the id is PacketId; the C++ member gets a trailing
    underscore so it does not collide with `static constexpr ... name` (MSVC C2373).
    """
    seen = set()
    for f in fields:
        if f.name in seen:
            sys.exit(f'{owner}: field {f.name!r} appears twice; give one of them another name')
        seen.add(f.name)
        if f.name in members or f.name in CPP_KEYWORDS:
            f.member = f.name + '_'


def camel(name: str) -> str:
    return ''.join(p[:1].upper() + p[1:].lower() for p in name.split('_') if p)


def load():
    spec = yaml.safe_load(SPEC.read_text(encoding='utf-8'))
    structs = {}
    for name, raw in spec['structs'].items():
        fields = [Field(f, name) for f in raw['fields']]
        check_field_names(name, fields, STRUCT_MEMBERS)
        link_counts(name, fields)
        if raw['size'] == 'variable':
            # Entries of different length (M0-1), e.g. a quest with its own hunting list.
            if any(f.plain_tail for f in fields):
                sys.exit(f'struct {name}: a text or list inside a struct needs a count field')
            if not needs_cursor(fields):
                sys.exit(f'struct {name}: size variable, but every field has a fixed size')
            size = None
        else:
            if any(f.size is None for f in fields):
                sys.exit(f'struct {name}: a counted text or list makes the size variable (size: variable)')
            total = sum(f.size for f in fields)
            if total != raw['size']:
                sys.exit(f'struct {name}: fields add up to {total}, declared {raw["size"]}')
            size = raw['size']
        structs[name] = {'name': name, 'size': size, 'fields': fields, 'source': raw['source']}
        STRUCT_SIZES[name] = size
    packets, ids = [], {}
    for raw in spec['packets']:
        name = raw['name']
        fields = [Field(f, name) for f in raw['fields']]
        link_counts(name, fields)
        variable = raw['length'] == -1
        headerless = raw['id'] == 'none'  # the char server's bare 4-byte account id (M0-1)
        if headerless and variable:
            sys.exit(f'{name}: a packet without an id has a fixed length')
        head = 0 if headerless else 4 if variable else 2
        fixed = head + sum(f.size for f in fields if f.size is not None)
        tails = [f for f in fields if f.plain_tail]
        if tails and (not variable or fields[-1] is not tails[0] or len(tails) > 1):
            sys.exit(f'{name}: text/list must be the one last field of a variable packet')
        if not variable and any(f.size is None for f in fields):
            sys.exit(f'{name}: a counted text or list needs a variable packet (length -1)')
        # entries of different length with no count run to the end of the packet (ZC_ACK_MAIL_LIST3): only as the
        # last field of a variable packet, where the end is known
        if any(f.kind == 'list' and f.count_field is None and f.elem_dynamic and (not variable or f is not fields[-1])
               for f in fields):
            sys.exit(f'{name}: a list of entries of different length needs a count field, or must be the last field')
        for f in tails:
            if f.kind == 'list' and f.arg not in structs:
                sys.exit(f'{name}: unknown struct {f.arg}')
        if not variable and fixed != raw['length']:
            sys.exit(f'{name}: fields add up to {fixed} bytes, declared length {raw["length"]}')
        layout_of = raw.get('layout_of')
        if headerless:
            raw = {**raw, 'id': None}
        elif layout_of is not None:
            # Another layout sent under an id an earlier packet already has (rathena keeps two structs for one
            # header, e.g. 0x07fd ZC_BROADCASTING_SPECIAL_ITEM_OBTAIN for a monster's item or a box's). Both get
            # their own codec; the id tables (lengths, decoders) keep the first one, so a received packet still
            # decodes as that one.
            first = next((q for q in packets if q['name'] == layout_of), None)
            if first is None:
                sys.exit(f'{name}: layout_of {layout_of!r} must name an earlier packet')
            if first.get('layout_of'):
                sys.exit(f'{name}: layout_of {layout_of!r} is itself another layout; name the first one')
            if (first['id'], first['length'], first['dir'], first['server']) != (raw['id'], raw['length'], raw['dir'], raw['server']):
                sys.exit(f'{name}: id, length, dir and server must be the same as {layout_of}')
        elif raw['id'] in ids:
            sys.exit(f'{name}: id 0x{raw["id"]:04x} already used by {ids[raw["id"]]}')
        else:
            ids[raw['id']] = name
        check_field_names(name, fields, PACKET_MEMBERS)
        if raw['dir'] not in ('c2s', 's2c'):
            sys.exit(f'{name}: dir must be c2s or s2c')
        custom = raw.get('custom')
        if custom not in (None, 'ro_server'):
            sys.exit(f'{name}: custom must be ro_server')
        packets.append({'name': name, 'id': raw['id'], 'length': raw['length'], 'dir': raw['dir'],
                        'server': raw['server'], 'source': raw['source'], 'fields': fields, 'min': fixed,
                        'layout_of': layout_of, 'custom': custom})
    return structs, packets


def struct_decl(cname: str, fields: list[Field], extra: list[str]) -> list[str]:
    out = [f'struct {cname} {{'] + [f'    {e}' for e in extra]
    for f in fields:
        init = '{}' if f.kind in INTS else ''
        out.append(f'    {f.cpp} {f.member}{init};')
    for f in fields:
        if f.bits:
            out += ['    ' + l for l in cpp_bits(f)]
    out.append(f'    bool operator==(const {cname}&) const = default;')
    out.append('};')
    return out


def write_fields(fields: list[Field], var: str, at: str) -> list[str]:
    """Lines that write var's fields starting at offset expression `at` into Out o."""
    lines, offset = [], 0
    for f in fields:
        pos = f'{at} + {offset}' if at != '0' else str(offset)
        if f.kind in INTS:
            lines.append(f'o.put<{f.cpp}>({pos}, {var}.{f.member});')
        elif f.kind == 'str':
            lines.append(f'o.text({pos}, {f.size}, {var}.{f.member}, "{f.name}");')
        elif f.kind == 'bytes':
            lines.append(f'o.raw({pos}, {var}.{f.member});')
        elif f.kind == 'ip':
            lines.append(f'o.ip({pos}, {var}.{f.member});')
        elif f.kind == 'pos':
            lines.append(f'o.pos({pos}, {var}.{f.member});')
        elif f.kind == 'pos2':
            lines.append(f'o.pos2({pos}, {var}.{f.member});')
        elif f.kind == 'struct':
            lines.append(f'put_{camel(f.arg)}(o, {pos}, {var}.{f.member});')
        elif f.kind == 'array':
            lines.append(f'for (std::size_t i = 0; i < {f.count}; ++i) '
                         f'put_{camel(f.arg)}(o, {pos} + i * {camel(f.arg)}::size, {var}.{f.member}[i]);')
        if f.size:
            offset += f.size
    return lines


def read_fields(fields: list[Field], var: str, at: str) -> list[str]:
    lines, offset = [], 0
    for f in fields:
        pos = f'{at} + {offset}' if at != '0' else str(offset)
        if f.kind in INTS:
            lines.append(f'{var}.{f.member} = in.get<{f.cpp}>({pos});')
        elif f.kind == 'str':
            lines.append(f'{var}.{f.member} = in.text({pos}, {f.size});')
        elif f.kind == 'bytes':
            lines.append(f'in.raw({pos}, {var}.{f.member});')
        elif f.kind == 'ip':
            lines.append(f'{var}.{f.member} = in.ip({pos});')
        elif f.kind == 'pos':
            lines.append(f'{var}.{f.member} = in.pos({pos});')
        elif f.kind == 'pos2':
            lines.append(f'{var}.{f.member} = in.pos2({pos});')
        elif f.kind == 'struct':
            lines.append(f'{var}.{f.member} = get_{camel(f.arg)}(in, {pos});')
        elif f.kind == 'array':
            lines.append(f'for (std::size_t i = 0; i < {f.count}; ++i) '
                         f'{var}.{f.member}[i] = get_{camel(f.arg)}(in, {pos} + i * {camel(f.arg)}::size);')
        if f.size:
            offset += f.size
    return lines


def cpp_bits(f: Field) -> list[str]:
    """Getter and setter per bit field of an integer (rathena `uint32 party : 1;` members, M0-1)."""
    out, shift, suffix = [], 0, 'ull' if f.size == 8 else 'u'
    for name, width in f.bits:
        mask = f'{(1 << width) - 1:#x}{suffix}'
        n = name + '_' if name in CPP_KEYWORDS else name
        out.append(f'[[nodiscard]] constexpr {f.cpp} {n}() const {{ return {f.cpp}(({f.member} >> {shift}) & {mask}); }}')
        out.append(f'constexpr void set_{name}({f.cpp} v) {{ {f.member} = {f.cpp}(({f.member} & ~({mask} << {shift})) '
                   f'| ((v & {mask}) << {shift})); }}')
        shift += width
    return out


def cpp_size(f: Field, var: str) -> str:
    """Bytes field f takes on the wire, as a C++ expression."""
    if f.size is not None:
        return str(f.size)
    m, st = f'{var}.{f.member}', camel(f.arg) if f.arg else ''
    if f.kind == 'text':
        return f'({m}.size() + 1)'
    if f.kind == 'struct':
        return f'size_of_{st}({m})'
    if f.kind == 'array' or f.elem_dynamic:
        return f'sum_sizes({m}, size_of_{st})'
    return f'{m}.size() * {st}::size'


def cpp_write_cursor(fields: list[Field], var: str) -> list[str]:
    """Writes fields at the running offset `at` (counted and variable-length fields, M0-1)."""
    lines = []
    for f in fields:
        m = f'{var}.{f.member}'
        st = camel(f.arg) if f.arg and f.kind in ('struct', 'array', 'list') else ''
        if f.kind in INTS and f.count_of is not None:
            c = f.count_of
            n = f'{var}.{c.member}.size()' + (' + 1' if c.kind == 'text' else '')
            lines.append(f'o.put<{f.cpp}>(at, o.fit<{f.cpp}>({n}, "{f.name}"));')
            lines.append(f'at += {f.size};')
        elif f.size is not None:
            lines += write_fields([f], var, 'at')
            lines.append(f'at += {f.size};')
        elif f.kind == 'text':
            lines.append(f'o.tail_text(at, {m});')
            lines.append(f'at += {m}.size() + 1;')
        elif f.kind == 'list' and not f.elem_dynamic:
            lines.append(f'for (const auto& e : {m}) {{ put_{st}(o, at, e); at += {st}::size; }}')
        elif f.kind == 'struct':
            lines.append(f'at = put_{st}(o, at, {m});')
        else:
            lines.append(f'for (const auto& e : {m}) at = put_{st}(o, at, e);')
    return lines


def cpp_read_cursor(fields: list[Field], var: str) -> list[str]:
    """Reads fields from the running offset `at`, never past `end`."""
    lines, by_name = [], {f.name: f for f in fields}
    for f in fields:
        m = f'{var}.{f.member}'
        st = camel(f.arg) if f.arg and f.kind in ('struct', 'array', 'list') else ''
        n = f'in.count({var}.{by_name[f.count_field].member}, "{f.name}")' if f.count_field else None
        if f.size is not None:
            lines.append(f'in.need(at, {f.size}, end);')
            lines += read_fields([f], var, 'at')
            lines.append(f'at += {f.size};')
        elif f.kind == 'text' and n:
            lines.append(f'{{ const std::size_t n = {n}; in.need(at, n, end); {m} = in.text(at, n); at += n; }}')
        elif f.kind == 'text':
            lines.append(f'{m} = at < end ? in.text(at, end - at) : std::string();')
            lines.append('at = end;')
        elif f.kind == 'list' and f.elem_dynamic and not n:
            lines.append(f'{m}.clear();')
            lines.append(f'while (at < end) at = get_{st}(in, at, end, {m}.emplace_back());')
        elif f.kind == 'list' and n:
            lines.append(f'{m}.clear();')
            if f.elem_dynamic:
                lines.append(f'for (std::size_t i = 0, n = {n}; i < n; ++i) at = get_{st}(in, at, end, {m}.emplace_back());')
            else:
                lines.append(f'for (std::size_t i = 0, n = {n}; i < n; ++i) {{ in.need(at, {st}::size, end); '
                             f'{m}.push_back(get_{st}(in, at)); at += {st}::size; }}')
        elif f.kind == 'list':
            lines.append(f'{m}.clear();')
            lines.append(f'for (; at + {st}::size <= end; at += {st}::size) {m}.push_back(get_{st}(in, at));')
        elif f.kind == 'struct':
            lines.append(f'at = get_{st}(in, at, end, {m});')
        else:
            lines.append(f'for (auto& e : {m}) at = get_{st}(in, at, end, e);')
    return lines


def emit_cpp(structs, packets) -> tuple[str, str]:
    table = [p for p in packets if p['id'] is not None and not p['layout_of']]
    layouts = [p for p in packets if p['layout_of']]
    h = ['// GENERATED by tools/datagen/gen_packets.py from protocol/packets.yaml: do not edit.',
         '// Wire-level packet structs and codecs, both directions (client and server).',
         '#pragma once', '',
         '#include "ro/protocol.hpp"', '',
         '#include <array>', '#include <cstdint>', '#include <optional>', '#include <span>', '#include <string>',
         '#include <string_view>', '#include <vector>', '',
         'namespace ro::protocol::gen {', '',
         '// rathena WBUFPOS: 3 bytes.',
         'struct Pos {', '    std::uint16_t x{}, y{};', '    std::uint8_t dir{};',
         '    bool operator==(const Pos&) const = default;', '};', '',
         '// rathena WBUFPOS2: 6 bytes.',
         'struct Pos2 {', '    std::uint16_t x0{}, y0{}, x1{}, y1{};', '    std::uint8_t sx{}, sy{};',
         '    bool operator==(const Pos2&) const = default;', '};', '']
    for s in structs.values():
        if s['size'] is None:
            h.append(f'// {s["name"]}, variable length ({s["source"]}).')
            h += struct_decl(camel(s['name']), s['fields'], [])
        else:
            h.append(f'// {s["name"]}, {s["size"]} bytes ({s["source"]}).')
            h += struct_decl(camel(s['name']), s['fields'], [f'static constexpr std::size_t size = {s["size"]};'])
        h.append('')
    for p in packets:
        if p['id'] is None:
            h.append(f'// {p["name"]}, no packet id, {p["dir"]} ({p["server"]}), {p["length"]} bytes ({p["source"]}).')
            h += struct_decl(camel(p['name']), p['fields'],
                             [f'static constexpr int length = {p["length"]};',
                              f'static constexpr const char* name = "{p["name"]}";'])
            h.append(f'[[nodiscard]] Bytes encode(const {camel(p["name"])}& packet);')
            h.append(f'void decode(std::span<const std::uint8_t> bytes, {camel(p["name"])}& packet);')
            h.append('')
            continue
        h.append(f'// {p["name"]} 0x{p["id"]:04x}, {p["dir"]} ({p["server"]}), '
                 f'{"variable" if p["length"] == -1 else str(p["length"]) + " bytes"} ({p["source"]}).')
        if p['layout_of']:
            h.append(f'// Another layout of {p["layout_of"]}: not in the packet table, which decodes the id as that one.')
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
          f'inline constexpr std::array<PacketInfo, {len(table)}> packets{{{{']
    for p in table:
        h.append(f'    PacketInfo{{0x{p["id"]:04x}, {p["length"]}, "{p["name"]}", '
                 f'{"true" if p["dir"] == "c2s" else "false"}, "{p["server"]}"}},')
    h.append('}};')
    if layouts:
        h += ['', '// Packets sent under an id the table already has, with another layout (packets.yaml layout_of).',
              f'inline constexpr std::array<const char*, {len(layouts)}> alternate_layouts{{{{']
        h += [f'    "{p["name"]}",' for p in layouts]
        h.append('}};')
    h += ['', '// Adds every packet of the table to lengths.', 'void add_lengths(PacketLengths& lengths);', '',
          '// Decodes bytes as the packet called name and encodes it again (protocol/vectors round trips, M0-2);',
          '// nullopt for a name the table does not have.',
          '[[nodiscard]] std::optional<Bytes> reencode(std::string_view name, std::span<const std::uint8_t> bytes);', '',
          '} // namespace ro::protocol::gen', '']

    c = ['// GENERATED by tools/datagen/gen_packets.py from protocol/packets.yaml: do not edit.',
         '#include "ro/packets_gen.hpp"', '', '#include "packets_gen_io.hpp"', '',
         'namespace ro::protocol::gen {', '',
         '// Wire size of a list or array of entries of different length.',
         'template <class R, class F> static std::size_t sum_sizes(const R& items, F size_of) {',
         '    std::size_t n = 0;', '    for (const auto& e : items) n += size_of(e);', '    return n;', '}', '']
    for s in structs.values():
        cn = camel(s['name'])
        if s['size'] is None:
            fixed = sum(f.size for f in s['fields'] if f.size is not None)
            dyn = [cpp_size(f, 'v') for f in s['fields'] if f.size is None]
            c.append(f'static std::size_t size_of_{cn}(const {cn}& v) {{')
            c.append(f'    return {" + ".join([str(fixed)] + dyn)};')
            c += ['}', '']
            c.append(f'static std::size_t put_{cn}(Out& o, std::size_t at, const {cn}& v) {{')
            c += ['    ' + l for l in cpp_write_cursor(s['fields'], 'v')]
            c += ['    return at;', '}', '']
            c.append(f'static std::size_t get_{cn}(const In& in, std::size_t at, std::size_t end, {cn}& v) {{')
            c += ['    ' + l for l in cpp_read_cursor(s['fields'], 'v')]
            c += ['    return at;', '}', '']
            continue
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
        if needs_cursor(p['fields']):
            dyn = [cpp_size(f, 'packet') for f in p['fields'] if f.size is None]
            c.append(f'Bytes encode(const {cn}& packet) {{')
            c.append(f'    const std::size_t size = {" + ".join([str(p["min"])] + dyn)};')
            c.append(f'    if (size > 0xffff) throw ProtocolError("{p["name"]}: longer than 65535 bytes");')
            c.append(f'    Out o(size, "{p["name"]}");')
            c.append(f'    o.put<std::uint16_t>(0, {cn}::id);')
            c.append('    o.put<std::uint16_t>(2, std::uint16_t(size));')
            c.append('    std::size_t at = 4;')
            c += ['    ' + l for l in cpp_write_cursor(p['fields'], 'packet')]
            c += ['    return o.take();', '}', '']
            c.append(f'void decode(std::span<const std::uint8_t> bytes, {cn}& packet) {{')
            c.append(f'    const In in(bytes, {p["min"]}, "{p["name"]}");')
            c.append('    const std::size_t end = in.length();')
            c.append('    std::size_t at = 4;')
            c += ['    ' + l for l in cpp_read_cursor(p['fields'], 'packet')]
            c += ['}', '']
            continue
        head = 0 if p['id'] is None else 4 if variable else 2
        body = [f for f in p['fields'] if f.size is not None]
        tail = next((f for f in p['fields'] if f.size is None), None)
        # encode
        c.append(f'Bytes encode(const {cn}& packet) {{')
        if variable:
            if tail is None:
                c.append(f'    const std::size_t size = {p["min"]};')
            elif tail.kind == 'text':
                c.append(f'    const std::size_t size = {p["min"]} + packet.{tail.member}.size() + 1;')
            else:
                c.append(f'    const std::size_t size = {p["min"]} + packet.{tail.member}.size() * {camel(tail.arg)}::size;')
            c.append(f'    Out o(size, "{p["name"]}");')
            c.append(f'    o.put<std::uint16_t>(0, {cn}::id);')
            c.append('    o.put<std::uint16_t>(2, std::uint16_t(size));')
        else:
            c.append(f'    Out o({p["length"]}, "{p["name"]}");')
            if p['id'] is not None:
                c.append(f'    o.put<std::uint16_t>(0, {cn}::id);')
        c += ['    ' + l for l in write_fields(body, 'packet', str(head))]
        if tail is not None and tail.kind == 'text':
            c.append(f'    o.tail_text({p["min"]}, packet.{tail.member});')
        elif tail is not None:
            st = camel(tail.arg)
            c.append(f'    for (std::size_t i = 0; i < packet.{tail.member}.size(); ++i) '
                     f'put_{st}(o, {p["min"]} + i * {st}::size, packet.{tail.member}[i]);')
        c += ['    return o.take();', '}', '']
        # decode
        c.append(f'void decode(std::span<const std::uint8_t> bytes, {cn}& packet) {{')
        c.append(f'    const In in(bytes, {p["min"]}, "{p["name"]}");')
        c += ['    ' + l for l in read_fields(body, 'packet', str(head))]
        if tail is not None and tail.kind == 'text':
            c.append(f'    packet.{tail.member} = in.tail_text({p["min"]});')
        elif tail is not None:
            st = camel(tail.arg)
            c.append(f'    packet.{tail.member}.clear();')
            c.append(f'    for (std::size_t at = {p["min"]}; at + {st}::size <= in.length(); at += {st}::size) '
                     f'packet.{tail.member}.push_back(get_{st}(in, at));')
        c += ['}', '']
    c += ['void add_lengths(PacketLengths& lengths) {',
          '    for (const auto& p : packets) lengths.set(p.id, p.length);', '}', '',
          'std::optional<Bytes> reencode(std::string_view name, std::span<const std::uint8_t> bytes) {']
    for p in packets:
        c.append(f'    if (name == "{p["name"]}") return encode(decode_as<{camel(p["name"])}>(bytes));')
    c += ['    return std::nullopt;', '}', '',
          '} // namespace ro::protocol::gen', '']
    return '\n'.join(h), '\n'.join(c)


CS_INTS = {'u8': ('byte', 'U8'), 'u16': ('ushort', 'U16'), 'u32': ('uint', 'U32'),
           'i8': ('sbyte', 'I8'), 'i16': ('short', 'I16'), 'i32': ('int', 'I32'), 'i64': ('long', 'I64'),
           'u64': ('ulong', 'U64')}


def cs_type(f: Field) -> tuple[str, str]:
    """C# type and default initialiser for a field."""
    if f.kind in CS_INTS:
        return CS_INTS[f.kind][0], ''
    if f.kind in ('str', 'text', 'bytes'):
        return 'byte[]', ' = [];'
    if f.kind == 'ip':
        return 'string', ' = "0.0.0.0";'
    if f.kind == 'pos':
        return 'Pos', ''
    if f.kind == 'pos2':
        return 'Pos2', ''
    if f.kind == 'list':
        return f'List<{camel(f.arg)}>', ' = [];'
    if f.kind == 'struct':
        return camel(f.arg), ' = new();'
    if f.kind == 'array':
        return f'{camel(f.arg)}[]', f' = Enumerable.Range(0, {f.count}).Select(_ => new {camel(f.arg)}()).ToArray();'
    raise ValueError(f.kind)


def cs_write(fields: list[Field], var: str, at: str) -> list[str]:
    lines, offset = [], 0
    for f in fields:
        pos = f'{at} + {offset}'
        if f.kind in CS_INTS:
            lines.append(f'w.{CS_INTS[f.kind][1]}({pos}, {var}.{camel(f.name)});')
        elif f.kind == 'str':
            lines.append(f'w.Text({pos}, {f.size}, {var}.{camel(f.name)}, "{f.name}");')
        elif f.kind == 'bytes':
            lines.append(f'w.Raw({pos}, {f.size}, {var}.{camel(f.name)}, "{f.name}");')
        elif f.kind == 'ip':
            lines.append(f'w.Ip({pos}, {var}.{camel(f.name)});')
        elif f.kind == 'pos':
            lines.append(f'w.Pos({pos}, {var}.{camel(f.name)});')
        elif f.kind == 'pos2':
            lines.append(f'w.Pos2({pos}, {var}.{camel(f.name)});')
        elif f.kind == 'struct':
            lines.append(f'{var}.{camel(f.name)}.Write(w, {pos});')
        elif f.kind == 'array':
            lines.append(f'if ({var}.{camel(f.name)}.Length != {f.count}) '
                         f'throw new ProtocolException("{f.name}: needs {f.count} entries");')
            lines.append(f'for (var i = 0; i < {f.count}; i++) {var}.{camel(f.name)}[i].Write(w, {pos} + i * {camel(f.arg)}.Size);')
        if f.size:
            offset += f.size
    return lines


def cs_read(fields: list[Field], var: str, at: str) -> list[str]:
    lines, offset = [], 0
    for f in fields:
        pos = f'{at} + {offset}'
        if f.kind in CS_INTS:
            lines.append(f'{var}.{camel(f.name)} = r.{CS_INTS[f.kind][1]}({pos});')
        elif f.kind == 'str':
            lines.append(f'{var}.{camel(f.name)} = r.Text({pos}, {f.size});')
        elif f.kind == 'bytes':
            lines.append(f'{var}.{camel(f.name)} = r.Raw({pos}, {f.size});')
        elif f.kind == 'ip':
            lines.append(f'{var}.{camel(f.name)} = r.Ip({pos});')
        elif f.kind == 'pos':
            lines.append(f'{var}.{camel(f.name)} = r.Pos({pos});')
        elif f.kind == 'pos2':
            lines.append(f'{var}.{camel(f.name)} = r.Pos2({pos});')
        elif f.kind == 'struct':
            lines.append(f'{var}.{camel(f.name)} = {camel(f.arg)}.Read(r, {pos});')
        elif f.kind == 'array':
            lines.append(f'for (var i = 0; i < {f.count}; i++) {var}.{camel(f.name)}[i] = {camel(f.arg)}.Read(r, {pos} + i * {camel(f.arg)}.Size);')
        if f.size:
            offset += f.size
    return lines


def cs_fields(fields: list[Field]) -> list[str]:
    out = []
    for f in fields:
        t, init = cs_type(f)
        out.append(f'    public {t} {camel(f.name)} {{ get; set; }}{init}')
    for f in fields:
        if f.bits:
            out += cs_bits(f)
    return out


def cs_bits(f: Field) -> list[str]:
    """A property per bit field of an integer, kept in that integer (M0-1)."""
    t = CS_INTS[f.kind][0]
    base, suffix = ('ulong', 'ul') if f.size == 8 else ('uint', 'u')
    out, shift, owner = [], 0, camel(f.name)
    for name, width in f.bits:
        mask = f'{(1 << width) - 1:#x}{suffix}'
        out.append(f'    public {t} {camel(name)}')
        out.append('    {')
        out.append(f'        get => ({t})((({base}){owner} >> {shift}) & {mask});')
        out.append(f'        set => {owner} = ({t})((({base}){owner} & ~({mask} << {shift})) | ((({base})value & {mask}) << {shift}));')
        out.append('    }')
        shift += width
    return out


def cs_size(f: Field, var: str) -> str:
    if f.size is not None:
        return str(f.size)
    m = f'{var}.{camel(f.name)}'
    if f.kind == 'text':
        return f'({m}.Length + 1)'
    if f.kind == 'struct':
        return f'{m}.WireSize()'
    if f.kind == 'array' or f.elem_dynamic:
        return f'{m}.Sum(e => e.WireSize())'
    return f'{m}.Count * {camel(f.arg)}.Size'


def cs_write_cursor(fields: list[Field], var: str) -> list[str]:
    lines = []
    for f in fields:
        m = f'{var}.{camel(f.name)}'
        st = camel(f.arg) if f.arg and f.kind in ('struct', 'array', 'list') else ''
        if f.kind in CS_INTS and f.count_of is not None:
            c = f.count_of
            n = f'{var}.{camel(c.name)}.' + ('Length + 1' if c.kind == 'text' else 'Count')
            lines.append(f'w.{CS_INTS[f.kind][1]}(at, PacketWriter.Fit<{CS_INTS[f.kind][0]}>({n}, "{f.name}"));')
            lines.append(f'at += {f.size};')
        elif f.size is not None:
            lines += cs_write([f], var, 'at')
            lines.append(f'at += {f.size};')
        elif f.kind == 'text':
            lines.append(f'w.TailText(at, {m});')
            lines.append(f'at += {m}.Length + 1;')
        elif f.kind == 'list' and not f.elem_dynamic:
            lines.append(f'foreach (var e in {m}) {{ e.Write(w, at); at += {st}.Size; }}')
        elif f.kind == 'struct':
            lines.append(f'at = {m}.Write(w, at);')
        else:
            lines.append(f'foreach (var e in {m}) at = e.Write(w, at);')
    return lines


def cs_read_cursor(fields: list[Field], var: str) -> list[str]:
    lines, by_name = [], {f.name: f for f in fields}
    for f in fields:
        m = f'{var}.{camel(f.name)}'
        st = camel(f.arg) if f.arg and f.kind in ('struct', 'array', 'list') else ''
        n = f'r.Count({var}.{camel(by_name[f.count_field].name)}, "{f.name}")' if f.count_field else None
        if f.size is not None:
            lines.append(f'r.Need(at, {f.size}, end);')
            lines += cs_read([f], var, 'at')
            lines.append(f'at += {f.size};')
        elif f.kind == 'text' and n:
            lines.append(f'{{ var n = {n}; r.Need(at, n, end); {m} = r.Text(at, n); at += n; }}')
        elif f.kind == 'text':
            lines.append(f'{m} = at < end ? r.Text(at, end - at) : [];')
            lines.append('at = end;')
        elif f.kind == 'list' and f.elem_dynamic and not n:
            lines.append(f'{m}.Clear();')
            lines.append(f'while (at < end) {m}.Add({st}.Read(r, ref at, end));')
        elif f.kind == 'list' and n:
            lines.append(f'{m}.Clear();')
            if f.elem_dynamic:
                lines.append(f'for (int i = 0, n = {n}; i < n; i++) {m}.Add({st}.Read(r, ref at, end));')
            else:
                lines.append(f'for (int i = 0, n = {n}; i < n; i++) {{ r.Need(at, {st}.Size, end); '
                             f'{m}.Add({st}.Read(r, at)); at += {st}.Size; }}')
        elif f.kind == 'list':
            lines.append(f'for (; at + {st}.Size <= end; at += {st}.Size) {m}.Add({st}.Read(r, at));')
        elif f.kind == 'struct':
            lines.append(f'{m} = {st}.Read(r, ref at, end);')
        else:
            lines.append(f'for (var i = 0; i < {m}.Length; i++) {m}[i] = {st}.Read(r, ref at, end);')
    return lines


def emit_csharp(structs, packets) -> str:
    table = [p for p in packets if p['id'] is not None and not p['layout_of']]
    layouts = [p for p in packets if p['layout_of']]
    c = ['// GENERATED by tools/datagen/gen_packets.py from protocol/packets.yaml: do not edit.',
         '// Wire-level packet classes and codecs, both directions (docs/2-dev/22-server/227-csharp-server-prd.md M0-2).',
         '#nullable enable', '',
         'namespace RoServer.Protocol;', '']
    for s in structs.values():
        cn = camel(s['name'])
        if s['size'] is None:
            fixed = sum(f.size for f in s['fields'] if f.size is not None)
            dyn = [cs_size(f, 'this') for f in s['fields'] if f.size is None]
            c.append(f'/// <summary>{s["name"]}, variable length ({s["source"]}).</summary>')
            c.append(f'public sealed class {cn}')
            c.append('{')
            c += cs_fields(s['fields'])
            c.append('')
            c.append(f'    internal int WireSize() => {" + ".join([str(fixed)] + dyn)};')
            c.append('')
            c.append('    internal int Write(PacketWriter w, int at)')
            c.append('    {')
            c += ['        ' + l for l in cs_write_cursor(s['fields'], 'this')]
            c.append('        return at;')
            c.append('    }')
            c.append('')
            c.append(f'    internal static {cn} Read(PacketReader r, ref int at, int end)')
            c.append('    {')
            c.append(f'        var v = new {cn}();')
            c += ['        ' + l for l in cs_read_cursor(s['fields'], 'v')]
            c.append('        return v;')
            c.append('    }')
            c.append('}')
            c.append('')
            continue
        c.append(f'/// <summary>{s["name"]}, {s["size"]} bytes ({s["source"]}).</summary>')
        c.append(f'public sealed class {cn}')
        c.append('{')
        c.append(f'    public const int Size = {s["size"]};')
        c += cs_fields(s['fields'])
        c.append('')
        c.append(f'    internal void Write(PacketWriter w, int at)')
        c.append('    {')
        c += ['        ' + l for l in cs_write(s['fields'], 'this', 'at')]
        c.append('    }')
        c.append('')
        c.append(f'    internal static {cn} Read(PacketReader r, int at)')
        c.append('    {')
        c.append(f'        var v = new {cn}();')
        c += ['        ' + l for l in cs_read(s['fields'], 'v', 'at')]
        c.append('        return v;')
        c.append('    }')
        c.append('}')
        c.append('')
    for p in packets:
        cn = camel(p['name'])
        variable = p['length'] == -1
        if p['id'] is None:
            c.append(f'/// <summary>{p["name"]}, no packet id, {p["dir"]} ({p["server"]}), {p["length"]} bytes '
                     f'({p["source"]}).</summary>')
            c.append(f'public sealed class {cn}')
            c.append('{')
            c.append(f'    public const int PacketLength = {p["length"]};')
            c.append(f'    public const string PacketName = "{p["name"]}";')
            c += cs_fields(p['fields'])
            c.append('')
            c.append('    public byte[] Encode()')
            c.append('    {')
            c.append(f'        var w = new PacketWriter({p["length"]}, PacketName);')
            c += ['        ' + l for l in cs_write(p['fields'], 'this', '0')]
            c.append('        return w.Take();')
            c.append('    }')
            c.append('')
            c.append(f'    public static {cn} Decode(ReadOnlySpan<byte> bytes)')
            c.append('    {')
            c.append(f'        var r = new PacketReader(bytes, {p["min"]}, PacketName);')
            c.append(f'        var p = new {cn}();')
            c += ['        ' + l for l in cs_read(p['fields'], 'p', '0')]
            c.append('        return p;')
            c.append('    }')
            c.append('}')
            c.append('')
            continue
        head = 4 if variable else 2
        body = [f for f in p['fields'] if f.size is not None]
        tail = next((f for f in p['fields'] if f.size is None), None)
        cursor = needs_cursor(p['fields'])
        c.append(f'/// <summary>{p["name"]} 0x{p["id"]:04x}, {p["dir"]} ({p["server"]}), '
                 f'{"variable" if variable else str(p["length"]) + " bytes"} ({p["source"]}).</summary>')
        if p['layout_of']:
            c.append(f'/// <remarks>Another layout of {camel(p["layout_of"])}: not in <see cref="PacketTable.All"/> '
                     'or its decoders, which read the id as that one.</remarks>')
        c.append(f'public sealed class {cn} : IPacket')
        c.append('{')
        c.append(f'    public const ushort PacketId = 0x{p["id"]:04x};')
        c.append(f'    public const int PacketLength = {p["length"]};')
        c.append(f'    public const string PacketName = "{p["name"]}";')
        c.append(f'    ushort IPacket.Id => PacketId;')
        c += cs_fields(p['fields'])
        c.append('')
        if cursor:
            dyn = [cs_size(f, 'this') for f in p['fields'] if f.size is None]
            c.append('    public byte[] Encode()')
            c.append('    {')
            c.append(f'        var size = {" + ".join([str(p["min"])] + dyn)};')
            c.append('        if (size > 0xFFFF) throw new ProtocolException($"{PacketName}: {size} bytes, more than 65535");')
            c.append('        var w = new PacketWriter(size, PacketName);')
            c.append('        w.U16(0, PacketId);')
            c.append('        w.U16(2, (ushort)size);')
            c.append('        var at = 4;')
            c += ['        ' + l for l in cs_write_cursor(p['fields'], 'this')]
            c.append('        return w.Take();')
            c.append('    }')
            c.append('')
            c.append(f'    public static {cn} Decode(ReadOnlySpan<byte> bytes)')
            c.append('    {')
            c.append(f'        var r = new PacketReader(bytes, {p["min"]}, PacketName);')
            c.append('        var end = r.Length;')
            c.append(f'        var p = new {cn}();')
            c.append('        var at = 4;')
            c += ['        ' + l for l in cs_read_cursor(p['fields'], 'p')]
            c.append('        return p;')
            c.append('    }')
            c.append('}')
            c.append('')
            continue
        c.append('    public byte[] Encode()')
        c.append('    {')
        if variable:
            if tail is None:
                c.append(f'        var size = {p["min"]};')
            elif tail.kind == 'text':
                c.append(f'        var size = {p["min"]} + {camel(tail.name)}.Length + 1;')
            else:
                c.append(f'        var size = {p["min"]} + {camel(tail.name)}.Count * {camel(tail.arg)}.Size;')
            c.append(f'        var w = new PacketWriter(size, PacketName);')
            c.append('        w.U16(0, PacketId);')
            c.append('        w.U16(2, checked((ushort)size));')
        else:
            c.append(f'        var w = new PacketWriter({p["length"]}, PacketName);')
            c.append('        w.U16(0, PacketId);')
        c += ['        ' + l for l in cs_write(body, 'this', str(head))]
        if tail is not None and tail.kind == 'text':
            c.append(f'        w.TailText({p["min"]}, {camel(tail.name)});')
        elif tail is not None:
            c.append(f'        for (var i = 0; i < {camel(tail.name)}.Count; i++) '
                     f'{camel(tail.name)}[i].Write(w, {p["min"]} + i * {camel(tail.arg)}.Size);')
        c.append('        return w.Take();')
        c.append('    }')
        c.append('')
        c.append(f'    public static {cn} Decode(ReadOnlySpan<byte> bytes)')
        c.append('    {')
        c.append(f'        var r = new PacketReader(bytes, {p["min"]}, PacketName);')
        c.append(f'        var p = new {cn}();')
        c += ['        ' + l for l in cs_read(body, 'p', str(head))]
        if tail is not None and tail.kind == 'text':
            c.append(f'        p.{camel(tail.name)} = r.TailText({p["min"]});')
        elif tail is not None:
            st = camel(tail.arg)
            c.append(f'        for (var at = {p["min"]}; at + {st}.Size <= r.Length; at += {st}.Size) '
                     f'p.{camel(tail.name)}.Add({st}.Read(r, at));')
        c.append('        return p;')
        c.append('    }')
        c.append('}')
        c.append('')
    c.append('/// <summary>Every packet in protocol/packets.yaml.</summary>')
    c.append('public static class PacketTable')
    c.append('{')
    c.append('    public static readonly IReadOnlyList<PacketInfo> All =')
    c.append('    [')
    for p in table:
        c.append(f'        new(0x{p["id"]:04x}, {p["length"]}, "{p["name"]}", '
                 f'{"true" if p["dir"] == "c2s" else "false"}, "{p["server"]}"),')
    c.append('    ];')
    c.append('')
    c.append('    /// <summary>Decoder for every packet id in the table.</summary>')
    c.append('    public static readonly IReadOnlyDictionary<ushort, Func<byte[], IPacket>> Decoders =')
    c.append('        new Dictionary<ushort, Func<byte[], IPacket>>')
    c.append('        {')
    for p in table:
        c.append(f'            [0x{p["id"]:04x}] = b => {camel(p["name"])}.Decode(b),')
    c.append('        };')
    c.append('')
    c.append('    /// <summary>The ids of ro_server\'s own packets (packets.yaml custom: ro_server), not in the rathena length file.</summary>')
    c.append('    public static readonly IReadOnlyList<ushort> RoServerOnly =')
    c.append('    [')
    for p in table:
        if p.get('custom') == 'ro_server':
            c.append(f'        0x{p["id"]:04x},')
    c.append('    ];')
    c.append('')
    c.append('    /// <summary>Packets sent without an id (the char server\'s bare account id), by name.</summary>')
    c.append('    public static readonly IReadOnlyList<string> Headerless =')
    c.append('    [')
    for p in packets:
        if p['id'] is None:
            c.append(f'        "{p["name"]}",')
    c.append('    ];')
    if layouts:
        c.append('')
        c.append('    /// <summary>Packets sent under an id <see cref="All"/> already has, with another layout '
                 '(packets.yaml layout_of).</summary>')
        c.append('    public static readonly IReadOnlyList<PacketInfo> AlternateLayouts =')
        c.append('    [')
        for p in layouts:
            c.append(f'        new(0x{p["id"]:04x}, {p["length"]}, "{p["name"]}", '
                     f'{"true" if p["dir"] == "c2s" else "false"}, "{p["server"]}"),')
        c.append('    ];')
        c.append('')
        c.append('    /// <summary>Decoder for each of <see cref="AlternateLayouts"/>, by name.</summary>')
        c.append('    public static readonly IReadOnlyDictionary<string, Func<byte[], IPacket>> AlternateDecoders =')
        c.append('        new Dictionary<string, Func<byte[], IPacket>>')
        c.append('        {')
        for p in layouts:
            c.append(f'            ["{p["name"]}"] = b => {camel(p["name"])}.Decode(b),')
        c.append('        };')
    c.append('}')
    c.append('')
    return '\n'.join(c)


INT_FMT = {'u8': '<B', 'u16': '<H', 'u32': '<I', 'u64': '<Q', 'i8': '<b', 'i16': '<h', 'i32': '<i', 'i64': '<q'}


def sample(f: Field, seed: int):
    """A deterministic value for field f, different per field (seed)."""
    import struct as _s
    if f.kind in INT_FMT:
        bits = _s.calcsize(INT_FMT[f.kind]) * 8
        signed = f.kind.startswith('i')
        v = (seed * 2654435761) % (1 << bits)
        if signed and v >= 1 << (bits - 1):
            v -= 1 << bits
        return v
    if f.kind == 'str':
        n = min(f.size - 1, 3 + seed % 9)
        return ''.join(chr(ord('a') + (seed + i) % 26) for i in range(n))
    if f.kind == 'bytes':
        return [(seed * 7 + i) % 256 for i in range(f.size)]
    if f.kind == 'ip':
        return f'{seed % 256}.{(seed * 3) % 256}.{(seed * 5) % 256}.{(seed * 7) % 256}'
    if f.kind == 'pos':
        return {'x': (seed * 13) % 1024, 'y': (seed * 29) % 1024, 'dir': seed % 8}
    if f.kind == 'pos2':
        return {'x0': (seed * 13) % 1024, 'y0': (seed * 29) % 1024, 'x1': (seed * 17) % 1024,
                'y1': (seed * 31) % 1024, 'sx': seed % 16, 'sy': (seed * 3) % 16}
    if f.kind == 'text':
        return 'text ' + ''.join(chr(ord('A') + (seed + i) % 26) for i in range(seed % 7 + 1))
    raise ValueError(f.kind)


def pack(f: Field, v) -> bytes:
    """Independent Python encoder (cross-checks the C++ and C# generators)."""
    import struct as _s
    if f.kind in INT_FMT:
        return _s.pack(INT_FMT[f.kind], v)
    if f.kind == 'str':
        return v.encode('ascii').ljust(f.size, b'\0')
    if f.kind == 'bytes':
        return bytes(v)
    if f.kind == 'ip':
        return bytes(int(x) for x in v.split('.'))
    if f.kind == 'pos':
        x, y, d = v['x'], v['y'], v['dir']
        return bytes([(x >> 2) & 0xff, ((x << 6) | ((y >> 4) & 0x3f)) & 0xff, ((y << 4) | (d & 0xf)) & 0xff])
    if f.kind == 'pos2':
        x0, y0, x1, y1, sx, sy = v['x0'], v['y0'], v['x1'], v['y1'], v['sx'], v['sy']
        return bytes([(x0 >> 2) & 0xff, ((x0 << 6) | ((y0 >> 4) & 0x3f)) & 0xff,
                      ((y0 << 4) | ((x1 >> 6) & 0x0f)) & 0xff, ((x1 << 2) | ((y1 >> 8) & 0x03)) & 0xff,
                      y1 & 0xff, ((sx << 4) | (sy & 0x0f)) & 0xff])
    raise ValueError(f.kind)


def sample_pack(f: Field, structs, seed: list[int]):
    """Value and bytes for any fixed-size field, recursing into structs."""
    if f.kind in ('struct', 'array'):
        def one():
            item, raw = {}, b''
            for sf in structs[f.arg]['fields']:
                v, b = sample_pack(sf, structs, seed)
                item[sf.name] = v
                raw += b
            return item, raw
        if f.kind == 'struct':
            return one()
        items, raw = [], b''
        for _ in range(f.count):
            v, b = one()
            items.append(v)
            raw += b
        return items, raw
    seed[0] += 1
    v = sample(f, seed[0])
    return v, pack(f, v)


def sample_fields(fields: list[Field], structs, seed: list[int]):
    """Values and bytes for a field list. Count fields are filled in from what they count (M0-1); the order
    in which the other fields draw from seed is the same as before counted fields existed, so older vectors
    stay byte for byte the same."""
    values, raws = {}, {}
    for f in fields:
        if f.count_of is not None:
            continue
        if f.kind == 'list':
            items, raw = [], b''
            for _ in range(2):
                item, b = sample_fields(structs[f.arg]['fields'], structs, seed)
                items.append(item)
                raw += b
            values[f.name], raws[f.name] = items, raw
        elif f.kind == 'text':
            seed[0] += 1
            values[f.name] = sample(f, seed[0])
            raws[f.name] = values[f.name].encode('ascii') + b'\0'
        elif f.elem_dynamic:
            def one():
                return sample_fields(structs[f.arg]['fields'], structs, seed)
            if f.kind == 'struct':
                values[f.name], raws[f.name] = one()
            else:
                pairs = [one() for _ in range(f.count)]
                values[f.name], raws[f.name] = [v for v, _ in pairs], b''.join(b for _, b in pairs)
        else:
            values[f.name], raws[f.name] = sample_pack(f, structs, seed)
    for f in fields:
        if f.count_of is not None:
            c = f.count_of
            n = len(values[c.name]) + (1 if c.kind == 'text' else 0)
            values[f.name], raws[f.name] = n, pack(f, n)
    return {f.name: values[f.name] for f in fields}, b''.join(raws[f.name] for f in fields)


def vectors(structs, packets) -> dict[str, bytes]:
    """protocol/vectors/NAME.bin (the packet) and NAME.json (its field values) for every packet."""
    import json
    import struct as _s
    out = {}
    for p in packets:
        values, body = sample_fields(p['fields'], structs, [p['id'] if p['id'] is not None else 0x10000])
        if p['id'] is None:
            data = body
            assert len(data) == p['length'], p['name']
        elif p['length'] == -1:
            data = _s.pack('<HH', p['id'], 4 + len(body)) + body
        else:
            data = _s.pack('<H', p['id']) + body
            assert len(data) == p['length'], p['name']
        out[p['name'] + '.bin'] = data
        out[p['name'] + '.json'] = (json.dumps(values, indent=1, sort_keys=True) + '\n').encode('utf-8')
    return out


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument('--check', action='store_true', help='exit 1 if the generated files are out of date')
    args = ap.parse_args()
    structs, packets = load()
    header, source = emit_cpp(structs, packets)
    outputs = ((HEADER, header), (SOURCE, source), (CSHARP, emit_csharp(structs, packets)))
    vecs = vectors(structs, packets)
    stale = [p for p, text in outputs if not p.exists() or p.read_text(encoding='utf-8') != text]
    stale += [VECTORS / n for n, data in vecs.items() if not (VECTORS / n).exists() or (VECTORS / n).read_bytes() != data]
    if args.check:
        for p in stale:
            print(f'out of date: {p.relative_to(ROOT).as_posix()} (run python tools/datagen/gen_packets.py)')
        return 1 if stale else 0
    for p, text in outputs:
        p.parent.mkdir(parents=True, exist_ok=True)
        p.write_text(text, encoding='utf-8', newline='\n')
    VECTORS.mkdir(parents=True, exist_ok=True)
    for n, data in vecs.items():
        (VECTORS / n).write_bytes(data)
    print('wrote ' + ', '.join(p.relative_to(ROOT).as_posix() for p, _ in outputs)
          + f', {len(vecs) // 2} vectors in {VECTORS.relative_to(ROOT).as_posix()}')
    return 0


if __name__ == '__main__':
    sys.exit(main())
