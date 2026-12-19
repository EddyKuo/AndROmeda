#!/usr/bin/env python3
"""Self-test of refactor_baseline.py compare (no client needed).

Builds small fake runs in a temp folder and checks that compare fails when a
scenario is missing, crashed, timed out or lost a screenshot, and passes
when both runs match (docs/9-archive/92-reviews/921-full-review-2026-12-06.md T2).

  python tools/testing/test_refactor_baseline.py
"""
from __future__ import annotations

import json
import subprocess
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
SCRIPT = HERE / 'refactor_baseline.py'


def make_run(folder: Path, scenarios: dict[str, dict]) -> None:
    """scenarios: name -> {'exit': code, 'shots': [...], 'trace': [...]}"""
    from PIL import Image
    folder.mkdir(parents=True)
    summary = {}
    for name, info in scenarios.items():
        out = folder / name
        out.mkdir()
        (out / 'trace.txt').write_text('\n'.join(info.get('trace', ['line'])) + '\n', encoding='utf-8')
        for shot in info['shots']:
            Image.new('RGB', (8, 8), info.get('colour', (10, 20, 30))).save(out / shot)
        summary[name] = {'exit': info['exit'], 'shots': info['shots']}
    (folder / 'summary.json').write_text(json.dumps(summary), encoding='utf-8')


def compare(base: Path, new: Path) -> int:
    return subprocess.run([sys.executable, str(SCRIPT), 'compare', str(base), str(new)],
                          capture_output=True).returncode


def main() -> int:
    good = {'prontera': {'exit': 0, 'shots': ['prontera.bmp']},
            'walk': {'exit': 0, 'shots': ['walk.bmp']}}
    cases = {
        'identical runs pass': (good, good, 0),
        'scenario missing in new fails': (good, {'prontera': good['prontera']}, 1),
        'crash in new fails': (good, {**good, 'walk': {'exit': 3, 'shots': ['walk.bmp']}}, 1),
        'timeout in new fails': (good, {**good, 'walk': {'exit': 'timeout', 'shots': ['walk.bmp']}}, 1),
        'missing screenshot fails': (good, {**good, 'walk': {'exit': 0, 'shots': []}}, 1),
        'trace differs fails': (good, {**good, 'walk': {'exit': 0, 'shots': ['walk.bmp'], 'trace': ['other']}}, 1),
        'picture differs fails': (good, {**good, 'walk': {'exit': 0, 'shots': ['walk.bmp'], 'colour': (250, 0, 0)}}, 1),
        'empty base fails': ({}, good, 1),
    }
    failures = 0
    for title, (base, new, want) in cases.items():
        with tempfile.TemporaryDirectory() as tmp:
            make_run(Path(tmp) / 'base', base)
            make_run(Path(tmp) / 'new', new)
            got = compare(Path(tmp) / 'base', Path(tmp) / 'new')
        verdict = 'ok' if got == want else 'FAIL'
        failures += verdict == 'FAIL'
        print(f'{verdict}: {title} (exit {got}, want {want})')
    unknown = subprocess.run([sys.executable, str(SCRIPT), 'record', str(Path(tempfile.gettempdir()) / 'rb_unknown'),
                              '--only', 'no_such_scenario'], capture_output=True).returncode
    print(f'{"ok" if unknown == 2 else "FAIL"}: unknown --only is refused (exit {unknown}, want 2)')
    failures += unknown != 2
    return 1 if failures else 0


if __name__ == '__main__':
    sys.exit(main())
