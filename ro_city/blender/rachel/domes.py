"""Rachel's wooden roof domes (라헬/지붕01, 19 in the town, on the market houses).

The original (rc_wall013) is an octagon: a skirt 4.68 out from 0 to 0.7 with a band of little arches, then the dome
out to 5.25 at 2.19, 4.38 at 3.48, 2.31 at 5.05, 0.7 at 6.84 and to its point at 8.27; weathered grey boards laid
round it, pale ribs down the eight corners. Here the same octagon, with more rings so that the curve is smooth, boards
of a CC0 deck photograph turned grey-beige, round ribs and a turned finial.
"""
import math

import builder
from prontera.props import tube

from . import R, stands_for

# rc_boards: grade_rachel.py, a deck photograph in the original's grey boards.
builder.MATERIALS["rc_boards"] = (3, 0.9)

PROFILE = [(4.68, 0.7), (5.05, 1.25), (5.25, 2.19), (5.0, 2.9), (4.38, 3.48), (3.4, 4.25), (2.31, 5.05), (1.45, 5.9),
           (0.7, 6.84), (0.3, 7.6), (0.0, 8.27)]
START = 0.0  # the corners at 0, 45, 90 ... degrees, as the original's


def _corner(r, z, k):
    a = START + 2 * math.pi * k / 8
    return (r * math.cos(a), r * math.sin(a), z)


def boards(b, mat, profile, n, start):
    """builder.lathe with the picture turned: the boards run round the dome, as the original's."""
    size = builder.MATERIALS[mat][0]
    run = 0.0
    for (r0, z0), (r1, z1) in zip(profile, profile[1:]):
        step = math.hypot(r1 - r0, z1 - z0) / size
        for i in range(n):
            a0, a1 = start + 2 * math.pi * i / n, start + 2 * math.pi * (i + 1) / n
            w0, w1 = 2 * r0 * math.sin(math.pi / n) / size, 2 * r1 * math.sin(math.pi / n) / size
            points = [(r0 * math.cos(a0), r0 * math.sin(a0), z0), (r0 * math.cos(a1), r0 * math.sin(a1), z0),
                      (r1 * math.cos(a1), r1 * math.sin(a1), z1), (r1 * math.cos(a0), r1 * math.sin(a0), z1)]
            uvs = [(run, -w0 / 2), (run, w0 / 2), (run + step, w1 / 2), (run + step, -w1 / 2)]
            if r1 < 1e-5:
                points, uvs = points[:3], uvs[:3]
            b.face(mat, points, uvs)
        run += step


@stands_for(R + "지붕01.rsm", symmetric=True)
def board_dome(b):
    b.lathe("rc_cap", [(4.5, 0.0), (4.68, 0.0), (4.68, 0.7)], 8, start=START, caps=False, wraps=8)
    boards(b, "rc_boards", PROFILE, 8, START)
    for k in range(8):
        tube(b, "rc_cap", [_corner(r * 1.01 + 0.03, z, k) for r, z in PROFILE[:-1]], 0.1, 5, caps=False)
    b.lathe("rc_cap", [(4.74, 0.62), (4.8, 0.7), (4.74, 0.78)], 8, start=START, caps=False)  # the hem
    b.lathe("rc_cap", [(0.1, 8.0), (0.16, 8.2), (0.1, 8.4), (0.0, 8.55)], 8, caps=False)  # the finial
