#!/usr/bin/env python3
"""Behaviour baseline for the ro_client refactor (docs/9-archive/94-client-features/refactor.md).

Runs ro_client through fixed scenarios, keeps every screenshot and a filtered
--trace log, and compares two such runs.

  python tools/testing/refactor_baseline.py record OUT_DIR [--exe PATH] [--online]
         [--only NAME[,NAME]] [--packet-lengths FILE]
  python tools/testing/refactor_baseline.py compare BASE_DIR NEW_DIR [--report FILE]

record runs the offline scenarios (and with --online the online scenario, account
--user, default tester4) from
the repository root (the client looks up assets/twro and build/*.tsv there).
compare diffs the filtered traces line by line and the screenshots pixel by
pixel (see THRESHOLDS); exit code 0 when every scenario is within them.

Needs Pillow (PIL) for the screenshots.
"""
from __future__ import annotations

import argparse
import difflib
import json
import os
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]  # tools/testing/ -> repo root
DEFAULT_EXE = ROOT / 'build' / 'ro_client' / 'Release' / 'ro_client.exe'
DEFAULT_LENGTHS = ROOT / 'protocol/packet_lengths_20260219.txt'  # tools/datagen/gen_packet_lengths.py

COMMON = ['--mute', '--no-bgm', '--no-prefs', '--trace', '--appearance', 'build/appearance_db.json']

# name -> (arguments, screenshots the run leaves, online?)
# Offline windows are not drawn (the window block needs the label font, which
# only --online loads), so the window steps run in the online scenario.
SCENARIOS = {
    'prontera': (['--map', 'prontera', '--cell', '156,191', '--map-time', '0', '--screenshot', '{out}/prontera.bmp',
                  '--screenshot-frame', '60'], ['prontera.bmp'], False),
    'prt_fild08': (['--map', 'prt_fild08', '--cell', '170,375', '--map-time', '0', '--screenshot',
                    '{out}/prt_fild08.bmp', '--screenshot-frame', '60'], ['prt_fild08.bmp'], False),
    'effect17': (['--map', 'prontera', '--cell', '156,191', '--map-time', '0', '--effect-test', '17',
                  '--screenshot', '{out}/effect17.bmp', '--screenshot-frame', '40'], ['effect17.bmp'], False),
    'effect315': (['--map', 'prontera', '--cell', '156,191', '--map-time', '0', '--effect-test', '315',
                   '--screenshot', '{out}/effect315.bmp', '--screenshot-frame', '40'], ['effect315.bmp'], False),
    'effect_cell': (['--map', 'prt_fild08', '--cell', '170,375', '--map-time', '0', '--effect-test', 'ef_trap_01',
                     '--effect-cell', '172,375', '--screenshot', '{out}/effect_cell.bmp', '--screenshot-frame', '40'],
                    ['effect_cell.bmp'], False),
    # Lutie's built-in snow (weather.cpp enter_map "xmas") and a --ui-test
    # script that takes two shots and quits.
    'xmas_snow': (['--map', 'xmas', '--map-time', '0', '--ui-test',
                   'wait 1500;shot {out}/xmas_1.bmp;wait 1000;shot {out}/xmas_2.bmp;quit'],
                  ['xmas_1.bmp', 'xmas_2.bmp'], False),
    # Offline mouse walk (mouse_walk.hpp --walk-test): one click on the
    # ground, the shot once the hero stands still and the camera caught up.
    # The mouse is moved to the click point first: the game cursor is drawn
    # where the mouse is, so without it the real mouse shows up in the shot.
    'walk': (['--map', 'prontera', '--cell', '156,191', '--map-time', '0', '--walk-test', 'click 760,300',
              '--ui-test', 'move 760 300;wait 5000;shot {out}/walk.bmp;quit'], ['walk.bmp'], False),
    # tester4 (Tester4, char 150003): log in, open windows, /weather rain,
    # shots. Nothing moves and nothing is sent that changes the database.
    # The first step moves the mouse onto the window. It was added because
    # the cash shop / roulette buttons stayed where a 1024-wide window would
    # put them until a mouse move (refactor.md §10.7 item 2, fixed in
    # bugfix.md §3); it stays so the game cursor is drawn at a fixed place.
    'online_tester4': (['--online', '--user', '{user}', '--password', '{password}', '--packet-lengths', '{lengths}',
                        '--chrome-time', '0',  # window neon outline held still
                        '--inventory', '--status', '--skills', '--ui-test',
                        'move 1100 700;wait 4000;shot {out}/online_1.bmp;open quest;open option;open emotion;wait 800;'
                        'shot {out}/online_2.bmp;key Alt+E;key Alt+A;say /weather rain;wait 2500;shot {out}/online_3.bmp;quit'],
                       ['online_1.bmp', 'online_2.bmp', 'online_3.bmp'], True),
}

# Screenshot thresholds: a pixel "differs" when any channel moves by more than
# CHANNEL; a shot passes when at most SHARE of its pixels differ. Two runs of
# the unchanged client differ only where things move with the wall clock
# (water, animated models, effect frames, snow and rain flakes: random spawns),
# see docs/9-archive/94-client-features/refactor.md §2 for the measured noise.
CHANNEL = 24
THRESHOLDS = {  # share of differing pixels allowed, per screenshot
    'default': 0.001,
    'xmas_1.bmp': 0.03, 'xmas_2.bmp': 0.03,          # snow flakes are random
    'online_3.bmp': 0.01,                              # rain drops are random: up to 0.616% between runs of one exe (2026-12-08)
    'effect17.bmp': 0.005,                             # its glow follows the clock: up to 0.412% between runs of one exe (2026-12-08)
    'effect315.bmp': 0.003,                            # its particles are random: 0.113% between two runs of one exe (2026-12-08)
    'online_1.bmp': 0.001, 'online_2.bmp': 0.001,     # other players / monsters may move in sight
}

# Trace lines that change from run to run: wall-clock times, frame rates,
# random effect values, socket timing, addresses. Removed before comparing.
DROP = [
    re.compile(p) for p in [
        r'\bfps\b', r'FPS', r'\bms\b', r'tick', r'time', r'clock', r'elapsed', r'random', r'seed',
        r'0x[0-9a-f]{8,}',      # pointers
        r'^(recv|send|<-|->) ', r'^\s*[0-9a-f]{2}( [0-9a-f]{2}){7,}',  # packet dumps
        r'weather:',            # periodic weather description (flake counts are random)
        r'^audio ', r'sound', r'\.wav',  # sounds depend on frame timing
        r'^ui-test: (wait|move)',
        # Server packets whose count depends on timing: two runs of the same
        # exe on 2026-12-08 got one more or one less of these (time sync,
        # ZC_PAR_CHANGE, 0x0b1b, 0x0b73).
        r'^\[map\] <- 0x(007f|00b0|0b1b|0b73) ',
    ]
]
NUMBER_TIME = re.compile(r'\b\d+(\.\d+)?\s*(ms|s)\b')


def filter_trace(text: str) -> list[str]:
    out = []
    for line in text.splitlines():
        if any(p.search(line) for p in DROP):
            continue
        out.append(NUMBER_TIME.sub('<t>', line.rstrip()))
    return out


def record(args) -> int:
    out_root = Path(args.out).resolve()
    out_root.mkdir(parents=True, exist_ok=True)
    names = [n for n in SCENARIOS if (args.online or not SCENARIOS[n][2])]
    if args.only:
        wanted = [n for n in args.only.split(',') if n]
        unknown = [n for n in wanted if n not in SCENARIOS]
        if unknown:
            print(f'unknown scenario(s): {", ".join(unknown)}; known: {", ".join(SCENARIOS)}', file=sys.stderr)
            return 2
        offline_only = [n for n in wanted if SCENARIOS[n][2] and not args.online]
        if offline_only:
            print(f'{", ".join(offline_only)} need --online', file=sys.stderr)
            return 2
        names = [n for n in names if n in wanted]
    failed = []
    env = dict(os.environ, MSYS_NO_PATHCONV='1')
    summary_file = out_root / 'summary.json'
    summary = json.loads(summary_file.read_text(encoding='utf-8')) if summary_file.exists() else {}
    for name in names:
        argv, shots, online = SCENARIOS[name]
        out = out_root / name
        out.mkdir(exist_ok=True)
        for shot in shots:
            (out / shot).unlink(missing_ok=True)
        cmd = [str(args.exe)] + COMMON + [a.format(out=out.as_posix(), lengths=args.packet_lengths, user=args.user,
                                                    password=args.password) for a in argv]
        print('run', name, flush=True)
        try:
            run = subprocess.run(cmd, cwd=ROOT, capture_output=True, timeout=180, env=env)
            code = run.returncode
            err = run.stderr.decode('utf-8', 'replace')
        except subprocess.TimeoutExpired as e:
            code = 'timeout'
            err = (e.stderr or b'').decode('utf-8', 'replace')
        (out / 'stderr.txt').write_text(err, encoding='utf-8')
        normalized = err.replace(out.as_posix(), '<out>').replace(str(out), '<out>')
        (out / 'trace.txt').write_text('\n'.join(filter_trace(normalized)) + '\n', encoding='utf-8')
        summary[name] = {'exit': code, 'shots': [s for s in shots if (out / s).exists()]}
        print(' ', summary[name], flush=True)
        if not run_ok(summary[name], shots):
            failed.append(name)
    summary_file.write_text(json.dumps(summary, indent=1), encoding='utf-8')
    if failed:
        print(f'FAILED runs (crash, timeout or missing screenshot): {", ".join(failed)}', file=sys.stderr)
        return 1
    return 0


def run_ok(entry: dict, shots: list[str]) -> bool:
    """A run counts only if the client exited with 0 and left every screenshot."""
    return entry.get('exit') == 0 and set(entry.get('shots', [])) >= set(shots)


def image_diff(a: Path, b: Path):
    from PIL import Image, ImageChops
    with Image.open(a) as fa, Image.open(b) as fb:  # close the files (Windows keeps them locked otherwise)
        ia, ib = fa.convert('RGB'), fb.convert('RGB')
    if ia.size != ib.size:
        return 1.0, 255.0
    diff = ImageChops.difference(ia, ib)
    # per pixel: the largest channel difference
    r, g, b2 = diff.split()
    biggest = ImageChops.lighter(ImageChops.lighter(r, g), b2)
    hist = biggest.histogram()
    total = ia.size[0] * ia.size[1]
    over = sum(hist[CHANNEL + 1:])
    mean = sum(i * c for i, c in enumerate(hist)) / total
    return over / total, mean


def compare(args) -> int:
    base, new = Path(args.base), Path(args.new)
    lines, ok = [], True
    sums = {}
    for side, folder in (('base', base), ('new', new)):
        f = folder / 'summary.json'
        sums[side] = json.loads(f.read_text(encoding='utf-8')) if f.exists() else {}
    # The scenarios to compare are the ones the base run recorded. Each of
    # them must exist on both sides and have run cleanly on both sides: a
    # scenario that is missing, crashed or timed out is a failure, never a
    # silent skip (docs/9-archive/92-reviews/921-full-review-2026-12-06.md T2).
    names = [n for n in SCENARIOS if n in sums['base'] or (base / n).exists()]
    if not names:
        lines.append(f'no scenarios recorded in {base}')
        ok = False
    for extra in (n for n in SCENARIOS if n not in names and (n in sums['new'] or (new / n).exists())):
        lines.append(f'{extra}: only in the new run, not compared')
    for name in names:
        _, shots, _ = SCENARIOS[name]
        problems = []
        for side, folder in (('base', base), ('new', new)):
            if not (folder / name / 'trace.txt').exists():
                problems.append(f'missing in {side}')
            elif name in sums[side] and not run_ok(sums[side][name], shots):
                problems.append(f'{side} run failed (exit {sums[side][name].get("exit")})')
            elif name not in sums[side]:
                problems.append(f'not in {side} summary.json')
        if problems:
            lines.append(f'{name}: FAIL, {"; ".join(problems)}')
            ok = False
            continue
        ta = (base / name / 'trace.txt').read_text(encoding='utf-8').splitlines()
        tb = (new / name / 'trace.txt').read_text(encoding='utf-8').splitlines()
        delta = [d for d in difflib.unified_diff(ta, tb, lineterm='', n=0) if d[:1] in '+-' and d[:3] not in ('+++', '---')]
        # Online the packets of different sockets interleave with network
        # timing: the same lines in another order count as the same trace.
        reordered = bool(delta) and sorted(ta) == sorted(tb)
        trace_ok = not delta or reordered
        ok &= trace_ok
        state = 'same' if not delta else 'same lines, order differs (timing)' if reordered else f'{len(delta)} lines differ'
        lines.append(f'{name}: trace {state} ({len(ta)} lines)')
        if reordered:
            delta = []
        for d in delta[:20]:
            lines.append('    ' + d[:160])
        for shot in shots:
            pa, pb = base / name / shot, new / name / shot
            if not pa.exists() or not pb.exists():
                lines.append(f'  {shot}: missing ({pa.exists()}, {pb.exists()})')
                ok = False
                continue
            share, mean = image_diff(pa, pb)
            limit = THRESHOLDS.get(shot, THRESHOLDS['default'])
            good = share <= limit
            ok &= good
            lines.append(f'  {shot}: {share * 100:.3f}% pixels differ > {CHANNEL} (limit {limit * 100:.1f}%), '
                         f'mean {mean:.3f} -> {"ok" if good else "OVER"}')
    report = '\n'.join(lines + [f'result: {"PASS" if ok else "FAIL"}'])
    print(report)
    if args.report:
        Path(args.report).write_text(report + '\n', encoding='utf-8')
    return 0 if ok else 1


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest='command', required=True)
    r = sub.add_parser('record')
    r.add_argument('out')
    r.add_argument('--exe', type=Path, default=DEFAULT_EXE)
    r.add_argument('--online', action='store_true')
    r.add_argument('--only')
    r.add_argument('--packet-lengths', default=str(DEFAULT_LENGTHS))
    r.add_argument('--user', default='tester4', help='account of the online scenario (a test account)')
    r.add_argument('--password', default='tester')
    c = sub.add_parser('compare')
    c.add_argument('base')
    c.add_argument('new')
    c.add_argument('--report')
    args = parser.parse_args()
    return record(args) if args.command == 'record' else compare(args)


if __name__ == '__main__':
    sys.exit(main())
