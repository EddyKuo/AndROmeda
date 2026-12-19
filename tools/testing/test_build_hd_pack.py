#!/usr/bin/env python3
"""Self-test of the pure parts of tools/hd/build_hd_pack.py (no GPU, model
or game files): the cut-out rim (--rim), its cache key and the 2x halving.

  python tools/testing/test_build_hd_pack.py

Needs numpy, scipy and Pillow; exits 77 (ctest SKIP_RETURN_CODE) without them.
"""
from __future__ import annotations

import sys
from pathlib import Path

try:
    import numpy as np
    import scipy  # noqa: F401 - rim_darken needs scipy.ndimage
    import PIL  # noqa: F401
except ImportError as missing:
    print(f'skipped: {missing}')
    sys.exit(77)

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'hd'))
import build_hd_pack as hd  # noqa: E402

failures = 0


def check(cond: bool, what: str) -> None:
    global failures
    if not cond:
        failures += 1
        print('FAIL', what)


def rim() -> None:
    # A 1-source-texel-wide hidden column in a 4x texture (16 x 16 HD texels,
    # columns 8..11 hidden). The edge (factor 0.5) lies between columns 7
    # and 8; a texel centre d HD texels in gets 0.5 + 0.5 * d / 2 with
    # width 0.5 source texel (2 HD texels).
    rgb = np.full((16, 16, 3), 200, np.uint8)
    alpha = np.full((16, 16), 255, np.uint8)
    alpha[:, 8:12] = 0
    out = hd.rim_darken(rgb, alpha, 4, 0.5)
    check(out[5, 7, 0] == 125, f'texel next to the edge 0.625: {out[5, 7, 0]}')
    check(out[5, 6, 0] == 175, f'next texel 0.875: {out[5, 6, 0]}')
    check(out[5, 5, 0] == 200 and out[5, 0, 0] == 200, 'full colour half a source texel in')
    check(out[5, 12, 0] == 125 and out[5, 15, 0] == 200, 'both sides of the gap')
    check((out[0] == out[15]).all(), 'same on every row of a straight edge')
    # A wider rim reaches further in.
    wide = hd.rim_darken(rgb, alpha, 4, 1.0)
    check(wide[5, 7, 0] == 112 and wide[5, 4, 0] < 200 and wide[5, 3, 0] == 200,
          f'width 1.0 reaches 4 HD texels: {wide[5, 3:8, 0]}')
    # Off, opaque and fully hidden textures are unchanged.
    check(hd.rim_darken(rgb, alpha, 4, 0.0) is rgb, 'rim 0 is off')
    check(hd.rim_darken(rgb, None, 4, 0.5) is rgb, 'no alpha')
    check(hd.rim_darken(rgb, np.full((16, 16), 255, np.uint8), 4, 0.5) is rgb, 'all visible')
    check(hd.rim_darken(rgb, np.zeros((16, 16), np.uint8), 4, 0.5) is rgb, 'all hidden')
    # The rim survives the 2x halving (box filter) as a darker edge column.
    half, half_alpha = hd.halve(out, alpha)
    check(half.shape == (8, 8, 3) and half_alpha.shape == (8, 8), 'halved size')
    check(half[2, 3, 0] < half[2, 1, 0], 'halved rim still darker')


def keys() -> None:
    alpha = np.zeros((4, 4), np.uint8)
    check(hd.rim_width('data/texture/a.bmp', alpha, 0.5) == 0.5, 'keyed BMP gets the rim')
    check(hd.rim_width('data/texture/A.BMP', alpha, 0.5) == 0.5, 'extension case')
    check(hd.rim_width('data/texture/a.tga', alpha, 0.5) == 0.0, 'TGA keeps its own colours: no rim')
    check(hd.rim_width('data/texture/a.bmp', None, 0.5) == 0.0, 'opaque: no rim')
    base = hd.cache_settings('m', 8, 'reflect', 'model', '90', 2.0, 4, 0.0)
    check(base == f'v{hd.PIPELINE_VERSION}|m|8|reflect|model|90|2.0', f'opaque key unchanged by --rim: {base}')
    check(hd.cache_settings('m', 8, 'reflect', 'model', '90', 2.0, 4, 0.5) != base, 'rim in the key')
    check(hd.cache_settings('m', 8, 'reflect', 'model', '90', 2.0, 4, 0.5)
          != hd.cache_settings('m', 8, 'reflect', 'model', '90', 2.0, 4, 1.0), 'rim width in the key')
    check(hd.cache_settings('m', 8, 'reflect', 'model', '90', 2.0, 2, 0.0) == base + '|x2', '2x suffix')
    check(hd.cache_settings('g', 8, 'wrap', 'model', '90', 2.0, 4, 0.0) != base, 'model in the key')


rim()
keys()
if failures:
    print(f'{failures} failure(s)')
    sys.exit(1)
print('ok')
