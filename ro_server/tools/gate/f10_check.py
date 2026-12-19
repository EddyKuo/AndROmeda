#!/usr/bin/env python3
"""F10 check for the local gate (docs/2-dev/22-server/227-csharp-server-prd.md §4.4 F10, §9.6).

rAthena is never copied into ro_server: ro_server/rathena must be a directory
link to upstream/rathena, and no file that would be committed under ro_server/
may be an rAthena file or carry a large block of one.

  python ro_server/tools/gate/f10_check.py [--cache-dir DIR] [--baseline FILE] [--json OUT]

Checks
  link     ro_server/rathena is a junction or symlink that resolves to upstream/rathena
  copy     a ro_server file with the same bytes as an upstream/rathena file
           (only upstream files of the same size are hashed, so this is cheap)
  block    WINDOW or more consecutive non-trivial lines identical to a run of lines
           in an upstream/rathena text file. Upstream window hashes are cached per
           upstream commit in --cache-dir, so a re-run reads one file. Blocks in
           files F4 allows to hold ported code (src/RoServer.Scripting/Rathena/,
           *Port*.cs) are listed but do not fail.
  format   a file over FORMAT_KB that looks like an rAthena db/conf/npc/sql file

Files checked: `git ls-files -co --exclude-standard ro_server`, without obj/ and bin/.
Reviewed exceptions: "f10Allow" in the baseline, [{"path": ..., "check": ..., "reason": ...}].
Exit 0 when nothing fails, 1 otherwise. Written for ro_server.
"""
from __future__ import annotations

import argparse
import array
import bisect
import hashlib
import json
import os
import re
import stat
import subprocess
import sys
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
SERVER = ROOT / 'ro_server'
UPSTREAM = ROOT / 'upstream' / 'rathena'
WINDOW = 12          # consecutive non-trivial lines that count as a copied block
MIN_COPY_BYTES = 256  # smaller identical files (licence stubs, empty configs) are not interesting
FORMAT_KB = 64
TEXT_EXT = {'.txt', '.yml', '.yaml', '.conf', '.cpp', '.hpp', '.h', '.c', '.sql', '.lua', '.py', '.md',
            '.cs', '.json', '.jsonl', '.patch', '.props', '.xml', '.ini', '.sh', '.bat', '.cmake', ''}
CACHE_VERSION = 2

SIGNATURES = [
    ('rAthena YAML db (Header/Type)', re.compile(rb'^Header:\s*\r?\n\s+Type:\s*\w+', re.M)),
    ('rAthena NPC script lines', re.compile(rb'^[\w@#\-]+,\d+,\d+(,\d+)?\t(script|warp|shop|cashshop|itemshop|pointshop|duplicate\([^)]*\)|monster|boss_monster|mapflag)\t', re.M)),
    ('rAthena floating NPC', re.compile(rb'^-\t(script|shop|cashshop|itemshop|pointshop)\t', re.M)),
    ('rAthena header comment', re.compile(rb'rAthena (Dev Teams|Script|Documentation)|Athena Dev Teams', re.I)),
    ('MySQL DDL (rAthena sql-files)', re.compile(rb'CREATE TABLE IF NOT EXISTS `\w+`', re.I)),
]


def git_files(repo: Path, *args: str) -> list[str]:
    out = subprocess.run(['git', '-C', str(repo), 'ls-files', '-z', *args], capture_output=True, check=True).stdout
    return [p for p in out.decode('utf-8', 'surrogateescape').split('\0') if p]


def git_head(repo: Path) -> str:
    return subprocess.run(['git', '-C', str(repo), 'rev-parse', 'HEAD'], capture_output=True, text=True, check=True).stdout.strip()


def is_link(p: Path) -> bool:
    try:
        st = os.lstat(p)
    except FileNotFoundError:
        return False
    if stat.S_ISLNK(st.st_mode):
        return True
    attrs = getattr(st, 'st_file_attributes', 0)
    return bool(attrs & getattr(stat, 'FILE_ATTRIBUTE_REPARSE_POINT', 0x400))


def meaningful(raw: bytes) -> list[tuple[int, int]]:
    """(line number, 64-bit hash) of every non-trivial line, whitespace collapsed."""
    out = []
    for no, line in enumerate(raw.split(b'\n'), 1):
        s = b' '.join(line.split())
        if len(s) < 8 or not re.search(rb'[A-Za-z0-9]{3}', s):
            continue
        out.append((no, int.from_bytes(hashlib.blake2b(s, digest_size=8).digest(), 'little')))
    return out


def windows(lines: list[tuple[int, int]]):
    hs = [h for _, h in lines]
    for i in range(len(hs) - WINDOW + 1):
        yield i, hash(tuple(hs[i:i + WINDOW])) & 0xFFFFFFFFFFFFFFFF


def is_text(raw: bytes) -> bool:
    return b'\0' not in raw[:8192]


def upstream_windows(files: list[str], cache_dir: Path) -> array.array:
    key = f'{git_head(UPSTREAM)}-w{WINDOW}-v{CACHE_VERSION}-py{sys.version_info[0]}{sys.version_info[1]}'
    cache = cache_dir / f'f10-upstream-{key}.bin'
    if cache.exists():
        a = array.array('Q')
        a.frombytes(cache.read_bytes())
        return a
    hashes: set[int] = set()
    for rel in files:
        p = UPSTREAM / rel
        if Path(rel).suffix.lower() not in TEXT_EXT:
            continue
        try:
            raw = p.read_bytes()
        except OSError:
            continue
        if not is_text(raw):
            continue
        hashes.update(h for _, h in windows(meaningful(raw)))
    a = array.array('Q', sorted(hashes))
    cache_dir.mkdir(parents=True, exist_ok=True)
    tmp = cache.with_suffix('.tmp')
    tmp.write_bytes(a.tobytes())
    tmp.replace(cache)
    return a


def contains(a: array.array, h: int) -> bool:
    i = bisect.bisect_left(a, h)
    return i < len(a) and a[i] == h


def f4_allowed(rel: str) -> bool:
    return rel.startswith('ro_server/src/RoServer.Scripting/Rathena/') or (rel.endswith('.cs') and 'Port' in Path(rel).stem)


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument('--cache-dir', default=str(ROOT / 'build' / 'gate'))
    ap.add_argument('--baseline', default=str(Path(__file__).with_name('baseline.json')))
    ap.add_argument('--json', help='write the findings here')
    args = ap.parse_args()
    t0 = time.monotonic()
    allow = []
    if Path(args.baseline).exists():
        allow = json.loads(Path(args.baseline).read_text(encoding='utf-8')).get('f10Allow', [])

    def allowed(rel: str, check: str) -> str | None:
        for a in allow:
            if a.get('path') == rel and a.get('check') in (check, '*'):
                return a.get('reason', '')
        return None

    fails: list[dict] = []
    notes: list[dict] = []

    # link
    link = SERVER / 'rathena'
    if not link.exists() and not is_link(link):
        fails.append({'check': 'link', 'path': 'ro_server/rathena', 'detail': 'missing; create it with: cmd /c mklink /J ro_server\\rathena upstream\\rathena'})
    elif not is_link(link):
        fails.append({'check': 'link', 'path': 'ro_server/rathena', 'detail': 'is a real directory (a copy), not a junction; F10'})
    elif os.path.realpath(link) != os.path.realpath(UPSTREAM):
        fails.append({'check': 'link', 'path': 'ro_server/rathena', 'detail': f'points to {os.path.realpath(link)}, not upstream/rathena'})

    ours = [p for p in git_files(ROOT, '-co', '--exclude-standard', 'ro_server')
            if '/obj/' not in p and '/bin/' not in p and not p.startswith('ro_server/rathena/')]
    up_files = git_files(UPSTREAM)

    # copy: hash only upstream files whose size matches one of ours
    our_meta = {}
    for rel in ours:
        p = ROOT / rel
        if p.is_file():
            our_meta[rel] = p.stat().st_size
    sizes = {s for s in our_meta.values() if s >= MIN_COPY_BYTES}
    up_by_hash: dict[str, str] = {}
    for rel in up_files:
        try:
            s = (UPSTREAM / rel).stat().st_size
        except OSError:
            continue
        if s in sizes:
            up_by_hash.setdefault(hashlib.sha256((UPSTREAM / rel).read_bytes()).hexdigest(), rel)
    for rel, s in our_meta.items():
        if s in sizes:
            h = hashlib.sha256((ROOT / rel).read_bytes()).hexdigest()
            if h in up_by_hash:
                item = {'check': 'copy', 'path': rel, 'detail': f'same bytes as upstream/rathena/{up_by_hash[h]}'}
                (notes if allowed(rel, 'copy') is not None else fails).append(item)

    # block
    up = upstream_windows(up_files, Path(args.cache_dir))
    blocks = 0
    for rel in our_meta:
        if Path(rel).suffix.lower() not in TEXT_EXT:
            continue
        raw = (ROOT / rel).read_bytes()
        if not is_text(raw):
            continue
        lines = meaningful(raw)
        hit = [i for i, h in windows(lines) if contains(up, h)]
        if not hit:
            continue
        runs, start, prev = [], hit[0], hit[0]
        for i in hit[1:] + [None]:
            if i is not None and i == prev + 1:
                prev = i
                continue
            runs.append((lines[start][0], lines[prev + WINDOW - 1][0], prev - start + WINDOW))
            if i is not None:
                start = prev = i
        for a, b, n in runs:
            blocks += 1
            item = {'check': 'block', 'path': rel, 'detail': f'lines {a}-{b}: {n} non-trivial lines identical to upstream/rathena'}
            if f4_allowed(rel):
                item['detail'] += ' (F4 port file: listed, not failed)'
                notes.append(item)
            elif allowed(rel, 'block') is not None:
                notes.append(item)
            else:
                fails.append(item)

    # format
    for rel, s in our_meta.items():
        if s < FORMAT_KB * 1024 or Path(rel).suffix.lower() not in {'.yml', '.yaml', '.txt', '.conf', '.sql', ''}:
            continue
        raw = (ROOT / rel).read_bytes()
        found = [name for name, rx in SIGNATURES if rx.search(raw)]
        if found:
            item = {'check': 'format', 'path': rel, 'detail': f'{s // 1024} KB and looks like rAthena data ({", ".join(found)})'}
            (notes if allowed(rel, 'format') is not None else fails).append(item)

    result = {
        'passed': not fails, 'files': len(our_meta), 'upstreamFiles': len(up_files), 'upstreamWindows': len(up),
        'window': WINDOW, 'formatKb': FORMAT_KB, 'seconds': round(time.monotonic() - t0, 2), 'fails': fails, 'notes': notes,
    }
    if args.json:
        Path(args.json).write_text(json.dumps(result, indent=1), encoding='utf-8')
    for f in fails:
        print(f"FAIL {f['check']}: {f['path']}: {f['detail']}")
    for n in notes:
        print(f"note {n['check']}: {n['path']}: {n['detail']}")
    print(f"f10: {len(our_meta)} ro_server files vs {len(up_files)} upstream/rathena files "
          f"({len(up)} cached {WINDOW}-line windows); {len(fails)} failures, {len(notes)} notes; {result['seconds']}s")
    return 0 if not fails else 1


if __name__ == '__main__':
    sys.exit(main())
