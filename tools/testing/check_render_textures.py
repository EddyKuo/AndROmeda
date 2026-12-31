#!/usr/bin/env python3
"""Fails when a picture is given to the map renderer without asking whether it is still there.

load_world() (ro_client/src/world/world.cpp) makes a new MapRenderer for every
map, and the pictures that add_texture() put into the old one go with it. Code
that adds a picture once, "on first use", draws nothing after the first warp:
that is how the damage numbers were lost on 2026-12-29. So a file that calls
add_texture(KEY, ...) must also ask has_texture(KEY). Checked by ctest
ro_render_textures.

  python tools/testing/check_render_textures.py [ROOT]
"""
from __future__ import annotations

import re
import sys
from pathlib import Path

ADDS = re.compile(r'\badd_texture\s*\(\s*([^,()]+?)\s*,')
ASKS = re.compile(r'\bhas_texture\s*\(\s*([^,()]+?)\s*\)')


def unasked(text: str) -> list[tuple[int, str]]:
    """The line and key of every picture that is added without a question for the same key."""
    lines = [line.split('//', 1)[0] for line in text.splitlines()]
    asked = {key for line in lines for key in ASKS.findall(line)}
    return [(number, key) for number, line in enumerate(lines, 1) for key in ADDS.findall(line) if key not in asked]


def main() -> int:
    root = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).resolve().parents[2]
    source = root / 'ro_client' / 'src'
    # The renderer's own files hold the declaration and the definition.
    files = [path for path in sorted(source.rglob('*.[ch]pp')) if path.stem != 'map_renderer']
    calls, bad = 0, []
    for path in files:
        text = path.read_text(encoding='utf-8')
        calls += len(ADDS.findall(text))
        bad += [f'{path.relative_to(root).as_posix()}:{number}: add_texture({key}) without has_texture({key})'
                for number, key in unasked(text)]
    for line in bad:
        print(line)
    print(f'{calls} pictures added in {len(files)} files, {len(bad)} without a question')
    return 1 if bad or not calls else 0


if __name__ == '__main__':
    sys.exit(main())
