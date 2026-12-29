#!/usr/bin/env python3
"""Builds ro_server's free teleport NPC outside Prontera's south gate (ro_server only, not twRO or rAthena).

  python tools/datagen/build_warper_npc.py --world-info build/world_info.tsv
  python tools/datagen/build_warper_npc.py --world-info build/world_info.tsv --check

Writes ro_server/data/import/npc/warper_tw.txt, a script in the rAthena script
dialect, with every town, field and dungeon the server loads, and beside it
ro_agent/src/ro_agent/behavior/town/warper_table.py: which of its menu entries
lead to which map, for ro-agent.

Sources (read at build time):

* world_info.tsv (tools/datagen/build_world_info.py, twRO navi_map_tw.lub):
  the twRO Chinese map names, and the arrival cells of the twRO navi links.
  A map without a twRO name is skipped (twRO lacks it).
* rathena conf/maps_athena.conf and db/map_cache.dat, db/re/map_cache.dat:
  the maps ro_server loads (MapCatalog) and their cells (MapCache, types 1
  and 5 are not walkable, map_gat2cell).
* rathena npc/scripts_mapflags.conf, npc/re/scripts_mapflags.conf: the
  "town" mapflag files list the towns.
* rathena npc/re/scripts_monsters.conf: the spawn files under mobs/fields
  and mobs/dungeons sort the other maps into 野外 and 迷宮; one spawn file
  is one region (fields) or one dungeon (dungeons).
* rathena src/map/atcommand.cpp @go table: the town cells; for other maps
  the warp destinations and savepoints in the NPC files npc/re/scripts_main.conf
  loads: the cells players usually arrive on; and the warp and OnTouch areas,
  which a destination must stay clear of (npc_touch_area_allnpc at LoadEnd).

Skipped: instances (name with @), guild castles and guild dungeons, maps
without a twRO name, maps not loaded by ro_server, and the extra spawn
lists (championmobs, towns.txt, prt_cas).
"""
from __future__ import annotations

import argparse
import re
import struct
import sys
import textwrap
import zlib
from collections import Counter, defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / 'ro_server' / 'data' / 'import' / 'npc' / 'warper_tw.txt'
TABLE = ROOT / 'ro_agent' / 'src' / 'ro_agent' / 'behavior' / 'town' / 'warper_table.py'
RATHENA = ROOT / 'upstream' / 'rathena'

# Where the NPC stands: prt_fild08 just outside Prontera's south gate. Players from the gate land on 170,375
# (npc/warps/cities/prontera.txt:24 prt001 -> prt_fild08,170,375); the way back, prtf004 at 170,378 (3,2),
# covers 167..173 x 376..380 (npc/re/warps/fields/prontera_fild.txt:69). 166,372 is the first walkable cell west of
# the path out of the gate (152..165 there are cliff cells), off every warp and clear of the NPCs at 159,371 and 175,374.
NPC_MAP, NPC_X, NPC_Y, NPC_DIR = 'prt_fild08', 166, 372, 4
NPC_NAME = '免費傳送師#tw_warper'
NPC_SPRITE = '4_M_TELEPORTER'  # twRO data.grf: data/sprite/npc/4_m_teleporter.spr

# Towns in neither @go nor the "town" mapflag that twRO's minimap lists as towns (System/Towninfo.lub mapNPCInfoTable).
EXTRA_TOWNS = ['harboro1']
# Same town, other channels or copies.
SKIP_TOWNS = {'izlude_a', 'izlude_b', 'izlude_c', 'izlude_d', 'prontera1'}
# Spawn lists that are not one field region or one dungeon.
# Where the name of the map says something else than its busiest entrance: "in front of the tower of Thanatos" is where
# one comes out of it (npc/warps/dungeons/tha_t.txt), and not the far end, with 120 cells of Novus in between.
CELLS = {'hu_fild01': (140, 158)}
SKIP_MOB_FILES = {'championmobs', 'towns', 'prt_cas', 'gld_dunSE', 'gld_re', 'int_land'}
PAGE = 35  # entries per menu page (plus 上一頁 / 下一頁 / 回上一層 / 離開)


def read_world_info(path: Path):
    names: dict[str, str] = {}
    arrivals: dict[str, Counter] = defaultdict(Counter)
    for line in path.read_text(encoding='utf-8').splitlines():
        w = line.split('\t')
        if w[0] == 'map' and len(w) >= 3 and w[2].strip():
            names[w[1]] = ' '.join(w[2].split())
        elif w[0] == 'link' and len(w) >= 12 and w[10].isdigit() and w[11].isdigit():
            arrivals[w[9]][(int(w[10]), int(w[11]))] += 1
    return names, arrivals


def read_conf_files(rathena: Path, conf: str) -> list[Path]:
    out = []
    for line in (rathena / conf).read_text(encoding='latin-1').splitlines():
        m = re.match(r'\s*npc:\s*(\S+)', line)
        if m:
            out.append(rathena / m.group(1))
    return out


def read_map_cache(rathena: Path) -> dict[str, tuple[int, int, bytes]]:
    maps: dict[str, tuple[int, int, bytes]] = {}
    for rel in ('db/map_cache.dat', 'db/re/map_cache.dat', 'db/import/map_cache.dat'):  # later files replace (MapCache.Load)
        p = rathena / rel
        if not p.exists():
            continue
        data = p.read_bytes()
        count = struct.unpack_from('<H', data, 4)[0]
        o = 8
        for _ in range(count):
            name = data[o:o + 12].split(b'\0')[0].decode('ascii')
            xs, ys, ln = struct.unpack_from('<hhi', data, o + 12)
            o += 20
            if xs > 0 and ys > 0:
                maps[name] = (xs, ys, zlib.decompress(data[o:o + ln]))
            o += ln
    return maps


def loaded_maps(rathena: Path, cache) -> set[str]:
    names = set()
    for line in (rathena / 'conf' / 'maps_athena.conf').read_text(encoding='latin-1').splitlines():
        m = re.match(r'\s*map:\s*(\S+)', line)
        if m and m.group(1) in cache:
            names.add(m.group(1))
    return names


def loaded_npc_files(rathena: Path) -> list[Path]:
    """The npc: files that npc/re/scripts_main.conf reaches (import: followed; delnpc: ignored)."""
    out: list[Path] = []

    def read(conf: str, depth=0):
        p = rathena / conf
        if depth > 10 or not p.exists():
            return
        for line in p.read_text(encoding='latin-1').splitlines():
            m = re.match(r'\s*(npc|import):\s*(\S+)', line)
            if not m:
                continue
            if m.group(1) == 'import':
                read(m.group(2), depth + 1)
            elif (rathena / m.group(2)) not in out:
                out.append(rathena / m.group(2))

    read('npc/re/scripts_main.conf')
    # ro_server's own lists (NpcFileList.AddImport): every *.conf in ro_server/data/import/npc, relative to data/import
    imp = ROOT / 'ro_server' / 'data' / 'import'
    for conf in sorted((imp / 'npc').glob('*.conf')):
        for line in conf.read_text(encoding='utf-8').splitlines():
            m = re.match(r'\s*npc:\s*(\S+)', line)
            if m and (imp / m.group(1)).resolve() != OUT.resolve():
                out.append((imp / m.group(1)).resolve())
    return out


SPAN = re.compile(r'^(?:script|duplicate\([^)]*\))$')


def scan_npcs(rathena: Path):
    """Warp destinations, savepoints and the trigger areas (warps, OnTouch spans) per map, from the loaded NPC files."""
    dests: dict[str, Counter] = defaultdict(Counter)
    saves: dict[str, Counter] = defaultdict(Counter)
    areas: dict[str, list[tuple[int, int, int, int]]] = defaultdict(list)
    for p in loaded_npc_files(rathena):
        if not p.exists():
            continue
        text = p.read_text(encoding='latin-1')
        for m in re.finditer(r'savepoint\s+"([\w@-]+)"\s*,\s*(\d+)\s*,\s*(\d+)', text):
            saves[m.group(1)][(int(m.group(2)), int(m.group(3)))] += 1
        for line in text.splitlines():
            w = line.split('\t')
            if len(w) < 4:
                continue
            head = w[0].split(',')
            if len(head) < 3 or not head[1].strip().isdigit() or not head[2].strip().isdigit():
                continue
            mp, x, y, kind = head[0].strip(), int(head[1]), int(head[2]), w[1].strip()
            if kind in ('warp', 'warp2'):
                a = w[3].split(',')
                if len(a) >= 5 and a[0].strip().isdigit() and a[1].strip().isdigit():
                    xs, ys = int(a[0]), int(a[1])
                    areas[mp].append((x - xs, y - ys, x + xs, y + ys))
                    tx, ty = a[3].strip(), a[4].strip().split()[0] if a[4].strip() else ''
                    if tx.isdigit() and ty.isdigit():
                        dests[a[2].strip()][(int(tx), int(ty))] += 1
            elif SPAN.match(kind):
                a = w[3].split(',')
                if len(a) >= 3 and a[1].strip().isdigit() and a[2].strip().rstrip('{').strip().isdigit():
                    xs, ys = int(a[1]), int(a[2].strip().rstrip('{').strip())
                    areas[mp].append((x - xs, y - ys, x + xs, y + ys))
    return dests, saves, areas


def go_table(rathena: Path) -> dict[str, tuple[int, int]]:
    """@go's towns and cells (src/map/atcommand.cpp ACMD_FUNC(go) data[]; MAP_* in src/common/mapindex.hpp).
    The first row of a map wins: the RENEWAL one comes first in its #ifdef."""
    consts = dict(re.findall(r'#define\s+(MAP_\w+)\s+"([\w@-]+)"', (rathena / 'src/common/mapindex.hpp').read_text(encoding='latin-1')))
    src = (rathena / 'src/map/atcommand.cpp').read_text(encoding='latin-1')
    body = src[src.index('ACMD_FUNC(go)'):]
    body = body[:body.index('};')]
    out: dict[str, tuple[int, int]] = {}
    for c, x, y in re.findall(r'\{\s*(MAP_\w+)\s*,\s*(\d+)\s*,\s*(\d+)\s*\}', body):
        if c in consts and c not in ('MAP_JAIL', 'MAP_NOVICE'):
            out.setdefault(consts[c], (int(x), int(y)))
    return out


def town_list(rathena: Path, go: dict[str, tuple[int, int]]) -> list[str]:
    towns = list(go)
    for conf in ('npc/scripts_mapflags.conf', 'npc/re/scripts_mapflags.conf'):
        for f in read_conf_files(rathena, conf):
            if f.name != 'town.txt':
                continue
            for line in f.read_text(encoding='latin-1').splitlines():
                w = line.split('\t')
                if len(w) >= 3 and w[1] == 'mapflag' and w[2].strip() == 'town' and w[0] not in towns:
                    towns.append(w[0])
    return towns + [t for t in EXTRA_TOWNS if t not in towns]


def mob_groups(rathena: Path) -> tuple[list[tuple[str, list[str]]], list[tuple[str, list[str]]]]:
    fields, dungeons = [], []
    for f in read_conf_files(rathena, 'npc/re/scripts_monsters.conf'):
        if f.stem in SKIP_MOB_FILES or not f.exists():
            continue
        maps = []
        for line in f.read_text(encoding='latin-1').splitlines():
            m = re.match(r'^([\w-]+),\d+,\d+(?:,\d+,\d+)?\t(?:boss_)?monster\t', line)
            if m and m.group(1) not in maps:
                maps.append(m.group(1))
        (dungeons if f.parent.name == 'dungeons' else fields).append((f.stem, maps))
    return fields, dungeons


def largest_part(xs, ys, gat):
    left = {at for at, kind in enumerate(gat) if kind not in (1, 5)}
    best: set[int] = set()
    while len(left) > len(best):
        todo = [left.pop()]
        part = set(todo)
        while todo:
            at = todo.pop()
            x = at % xs
            near = [at - xs, at + xs, *([at - 1] if x else []), *([at + 1] if x < xs - 1 else [])]
            found = [to for to in near if to in left]
            left.difference_update(found)
            part.update(found)
            todo += found
        best = max(best, part, key=len)
    return best


def pick_cell(name, cache, areas, candidates):
    xs, ys, gat = cache[name]

    def ok(x, y):
        if not (0 <= x < xs and 0 <= y < ys) or gat[x + y * xs] in (1, 5):
            return False
        return not any(x0 - 1 <= x <= x1 + 1 and y0 - 1 <= y <= y1 + 1 for x0, y0, x1, y1 in areas.get(name, ()))

    # A field may have an island (hu_fild05, the Abyss Lake, where a quest sets one down): nobody walks off it. The
    # rooms of a dungeon are apart from each other as they should be.
    main, field = largest_part(xs, ys, gat), '_fild' in name
    for c in candidates:
        for (x, y), _ in sorted(c.items(), key=lambda kv: (-kv[1], kv[0])):
            if ok(x, y) and (not field or x + y * xs in main):
                return x, y
    cx, cy = xs // 2, ys // 2
    for r in range(max(xs, ys)):
        for dy in range(-r, r + 1):
            for dx in range(-r, r + 1):
                if max(abs(dx), abs(dy)) == r and ok(cx + dx, cy + dy) and (not field or cx + dx + (cy + dy) * xs in main):
                    return cx + dx, cy + dy
    return None


FLOOR = re.compile(r'\s*(地上|地下)?\s*\d*\s*(樓|層)?$')


def common_label(names: list[str]) -> str:
    if len(names) == 1:
        return FLOOR.sub('', names[0])
    p = names[0]
    for n in names[1:]:
        while not n.startswith(p):
            p = p[:-1]
    p = FLOOR.sub('', p.rstrip(' 0123456789-'))
    return p if len(p) >= 2 else FLOOR.sub('', names[0])


def esc(s: str) -> str:
    return s.replace('\\', '\\\\').replace('"', '\\"').replace(':', '：')


def build(world_info: Path, rathena: Path):
    names, links = read_world_info(world_info)
    cache = read_map_cache(rathena)
    loaded = loaded_maps(rathena, cache)
    dests, saves, areas = scan_npcs(rathena)
    go = go_table(rathena)
    skipped: dict[str, list[str]] = defaultdict(list)
    used: set[str] = set()

    def entry(m, town=False):
        if m in used:
            return None
        if '@' in m:
            skipped['instance'].append(m)
            return None
        if m not in loaded:
            skipped['not loaded by ro_server'].append(m)
            return None
        if m not in names:
            skipped['no twRO name'].append(m)
            return None
        cand = [Counter([go[m]]) if m in go else Counter(), saves.get(m, Counter()), dests.get(m, Counter()), links.get(m, Counter())] if town else \
            [Counter([CELLS[m]] if m in CELLS else []), dests.get(m, Counter()), links.get(m, Counter())]
        cell = pick_cell(m, cache, areas, cand)
        if cell is None:
            skipped['no walkable cell'].append(m)
            return None
        used.add(m)
        return m, names[m], cell[0], cell[1]

    towns = [e for t in town_list(rathena, go) if t not in SKIP_TOWNS for e in [entry(t, True)] if e]
    fgroups, dgroups = mob_groups(rathena)

    def groups(raw, suffix):
        out = []
        for stem, maps in raw:
            es = [e for m in maps for e in [entry(m)] if e]
            if not es:
                continue
            if stem in names and stem in [t[0] for t in towns]:
                label = names[stem] + suffix
            else:
                label = common_label([e[1] for e in es])
            order = next((i for i, t in enumerate(towns) if t[0] == stem), len(towns))
            out.append((order, label, stem, es))
        dup = Counter(label for _, label, _, _ in out)
        # town order first, then file order; two spawn files with one name (alde_dun, c_tower) get their file name
        return [(f'{label}（{stem}）' if dup[label] > 1 else label, es) for _, label, stem, es in sorted(out, key=lambda t: t[0])]

    fields = groups(fgroups, '地區')
    dungeons = groups(dgroups, '')
    return towns, fields, dungeons, skipped


class Script:
    def __init__(self):
        self.lines: list[str] = []
        self.n = 0

    def label(self) -> str:
        self.n += 1
        return f'L_{self.n}'

    def emit(self, s=''):
        self.lines.append(s)

    def menu(self, lab: str, options: list[str], targets: list[str], back: str | None):
        """A menu page: options jump to targets; then 回上一層 (back) and 離開."""
        opts = [esc(o) for o in options] + (['回上一層'] if back else []) + ['離開']
        self.emit(f'{lab}:')
        self.emit(f'\tswitch (select("{":".join(opts)}")) {{')
        for i, t in enumerate(targets, 1):
            self.emit(f'\tcase {i}: goto {t};')
        if back:
            self.emit(f'\tcase {len(targets) + 1}: goto {back};')
        self.emit('\tdefault: goto L_Bye;')
        self.emit('\t}')

    def warp_menu(self, lab: str, entries, back: str):
        """Pages of up to PAGE destinations; picking one warps there."""
        pages = [entries[i:i + PAGE] for i in range(0, len(entries), PAGE)]
        labs = [lab] + [self.label() for _ in pages[1:]]
        for k, page in enumerate(pages):
            opts = [f'{n}（{m}）' for m, n, _, _ in page]
            extra = []
            if k + 1 < len(pages):
                extra.append(('下一頁', labs[k + 1]))
            if k > 0:
                extra.append(('上一頁', labs[k - 1]))
            extra.append(('回上一層', back))
            self.emit(f'{labs[k]}:')
            all_opts = [esc(o) for o in opts] + [o for o, _ in extra] + ['離開']
            self.emit(f'\t.@s = select("{":".join(all_opts)}");')
            for j, (_, t) in enumerate(extra, len(page) + 1):
                self.emit(f'\tif (.@s == {j}) goto {t};')
            self.emit(f'\tif (.@s > {len(page)}) goto L_Bye;')
            self.emit('\tsetarray .@m$, ' + ', '.join(f'"{m}"' for m, _, _, _ in page) + ';')
            self.emit('\tsetarray .@n$, ' + ', '.join(f'"{esc(n)}"' for _, n, _, _ in page) + ';')
            self.emit('\tsetarray .@x, ' + ', '.join(str(x) for _, _, x, _ in page) + ';')
            self.emit('\tsetarray .@y, ' + ', '.join(str(y) for _, _, _, y in page) + ';')
            self.emit('\tcallsub S_Go, .@m$[.@s - 1], .@n$[.@s - 1], .@x[.@s - 1], .@y[.@s - 1];')
            self.emit('\tend;')

    def group_menu(self, lab: str, groups, back: str):
        """Region (or dungeon) list, in pages; each opens its warp menu."""
        sub = [(name, self.label()) for name, _ in groups]
        pages = [sub[i:i + PAGE] for i in range(0, len(sub), PAGE)]
        labs = [lab] + [self.label() for _ in pages[1:]]
        for k, page in enumerate(pages):
            extra = []
            if k + 1 < len(pages):
                extra.append(('下一頁', labs[k + 1]))
            if k > 0:
                extra.append(('上一頁', labs[k - 1]))
            extra.append(('回上一層', back))
            opts = [esc(n) for n, _ in page] + [o for o, _ in extra]
            self.emit(f'{labs[k]}:')
            self.emit(f'\tswitch (select("{":".join(opts)}:離開")) {{')
            for j, (_, t) in enumerate(page + extra, 1):
                self.emit(f'\tcase {j}: goto {t};')
            self.emit('\tdefault: goto L_Bye;')
            self.emit('\t}')
        for (name, l), (_, entries) in zip(sub, groups):
            self.warp_menu(l, entries, lab)


def render(towns, fields, dungeons) -> str:
    s = Script()
    nf = sum(len(e) for _, e in fields)
    nd = sum(len(e) for _, e in dungeons)
    s.emit('//===== ro_server：普隆德拉南門外的免費傳送師 =====================')
    s.emit('//= 由 tools/datagen/build_warper_npc.py 產生，不要手改；改產生器再重跑。')
    s.emit('//= ro_server 自有的便利 NPC，twRO 與 rAthena 都沒有（227-csharp-server-prd.md「刻意不同」）。')
    s.emit(f'//= 城鎮 {len(towns)} 個、野外 {nf} 張（{len(fields)} 區）、迷宮 {nd} 張（{len(dungeons)} 處）。免費。')
    s.emit('//====================================================================')
    s.emit(f'{NPC_MAP},{NPC_X},{NPC_Y},{NPC_DIR}\tscript\t{NPC_NAME}\t{NPC_SPRITE},{{')
    s.emit('\tmes "[免費傳送師]";')
    s.emit('\tmes "你好，我可以免費把你送到各地的城鎮、野外和迷宮。";')
    s.emit('\tmes "要去哪裡呢？";')
    s.emit('L_Main:')
    s.emit('\tif (tw_warp_map$ != "") {')
    s.emit('\t\tswitch (select("城鎮:野外:迷宮:上次傳送（" + tw_warp_name$ + "）:離開")) {')
    s.emit('\t\tcase 1: goto L_Towns;')
    s.emit('\t\tcase 2: goto L_Fields;')
    s.emit('\t\tcase 3: goto L_Dungeons;')
    s.emit('\t\tcase 4: callsub S_Go, tw_warp_map$, tw_warp_name$, tw_warp_x, tw_warp_y; end;')
    s.emit('\t\tdefault: goto L_Bye;')
    s.emit('\t\t}')
    s.emit('\t}')
    s.emit('\tswitch (select("城鎮:野外:迷宮:離開")) {')
    s.emit('\tcase 1: goto L_Towns;')
    s.emit('\tcase 2: goto L_Fields;')
    s.emit('\tcase 3: goto L_Dungeons;')
    s.emit('\tdefault: goto L_Bye;')
    s.emit('\t}')
    s.emit('L_Bye:')
    s.emit('\tmes "路上小心。";')
    s.emit('\tclose;')
    s.emit('')
    s.emit('// getarg(0) map, (1) name shown for 上次傳送, (2) x, (3) y')
    s.emit('S_Go:')
    s.emit('\ttw_warp_map$ = getarg(0);')
    s.emit('\ttw_warp_name$ = getarg(1);')
    s.emit('\ttw_warp_x = getarg(2);')
    s.emit('\ttw_warp_y = getarg(3);')
    s.emit('\twarp getarg(0), getarg(2), getarg(3);')
    s.emit('\tend;')
    s.emit('')
    s.emit('// ---- 城鎮')
    s.warp_menu('L_Towns', towns, 'L_Main')
    s.emit('')
    s.emit('// ---- 野外（依 rAthena npc/re/mobs/fields 的區域）')
    s.group_menu('L_Fields', fields, 'L_Main')
    s.emit('')
    s.emit('// ---- 迷宮（依 rAthena npc/re/mobs/dungeons 的迷宮）')
    s.group_menu('L_Dungeons', dungeons, 'L_Main')
    s.emit('}')
    return '\n'.join(s.lines) + '\n'


TABLE_HEAD = '''"""Which menu entries of 免費傳送師 lead to which map.

Written by tools/datagen/build_warper_npc.py together with the NPC itself (warper_tw.txt): do not edit it by hand.
A map that is not here is not offered by the warper. What the menus really show is compared again when talking.
"""

from __future__ import annotations

# Kind of place to its regions: (menu entry, maps). The towns have no menu of regions.
REGIONS: dict[str, tuple[tuple[str, str], ...]] = {
'''


def render_table(towns, fields, dungeons) -> str:
    """As `ruff format` in ro_agent wants it: at most 120 columns, of which a Chinese character takes two."""
    out = [TABLE_HEAD]
    for kind, groups in (('城鎮', [('', towns)]), ('野外', fields), ('迷宮', dungeons)):
        out.append(f'    "{kind}": (\n')
        for name, entries in groups:
            maps = ' '.join(e[0] for e in entries)
            row = f'        ("{name}", "{maps}"),\n'
            if sum(1 + (ord(c) > 0x2e7f) for c in row) - 1 <= 120:
                out.append(row)
                continue
            out.append(f'        (\n            "{name}",\n')
            lines = [maps] if len(maps) <= 105 else textwrap.wrap(maps, 91)
            out += [f'            "{text} "\n' for text in lines[:-1]] + [f'            "{lines[-1]}",\n']
            out.append('        ),\n')
        out.append('    ),\n')
    out.append('}\n')
    return ''.join(out)


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument('--world-info', required=True, type=Path)
    ap.add_argument('--rathena', type=Path, default=RATHENA)
    ap.add_argument('--out', type=Path, default=OUT)
    ap.add_argument('--table', type=Path, default=TABLE)
    ap.add_argument('--check', action='store_true', help='exit 1 if one of the two files is out of date')
    ap.add_argument('--report', action='store_true', help='print the counts and the skipped maps')
    a = ap.parse_args()
    towns, fields, dungeons, skipped = build(a.world_info, a.rathena)
    text = render(towns, fields, dungeons)
    if a.report:
        print(f'towns {len(towns)}; fields {sum(len(e) for _, e in fields)} in {len(fields)} regions; '
              f'dungeons {sum(len(e) for _, e in dungeons)} in {len(dungeons)}', file=sys.stderr)
        for why, ms in skipped.items():
            print(f'skipped ({why}) {len(ms)}: {" ".join(ms)}', file=sys.stderr)
    files = {a.out: text, a.table: render_table(towns, fields, dungeons)}
    if a.check:
        # a CRLF checkout is fine
        old = [p for p, t in files.items() if not p.exists() or p.read_text(encoding='utf-8').replace('\r\n', '\n') != t]
        for p in old:
            print(f'{p} is out of date: run tools/datagen/build_warper_npc.py', file=sys.stderr)
        return 1 if old else 0
    for p, t in files.items():
        p.write_text(t, encoding='utf-8', newline='\n')
    return 0


if __name__ == '__main__':
    sys.exit(main())
