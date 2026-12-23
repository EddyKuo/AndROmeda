"""Rachel's street lamp (라헬/가로등02, 32 in the town): a white marble post with a red band, a carved capital and a
gilt cross-arm with two amber lanterns hanging from it.

Sizes are the original's (originals.py describe): the post up to 6.0 and 0.4 out at its foot, the arm from -1.4 to
1.4 at 4.7 to 5.0, hooks from 4.7 down to 4.2, the lanterns 0.85 out from the post between 3.0 and 4.3. The colours
are its picture's (rachel_light01): white marble, a red-brown band with gold rims, amber glass in brown ribs.
"""
import math

import builder
from prontera import kit
from prontera.props import tube

from . import R, stands_for

builder.PLAIN["rc_red"] = ((0.19, 0.05, 0.035), 0.55, 0.0)
RED = "rc_red"  # the band and the lanterns' caps
AMBER = (1.0, 0.72, 0.38)
GLASS = "lattice_pron_lamp"  # panes round a flame: survey.cpp makes them a lamp that burns behind glass


def lantern(b, x, z0, z1):
    """Six amber panes that bulge out at the middle between brown ribs, a red cap and foot, a flame inside."""
    sides = 6
    mid = z0 + (z1 - z0) * 0.45
    rings = [(0.11, z0 + 0.12), (0.22, mid), (0.15, z1 - 0.14)]
    kit.drum(b, RED, sides, [(0.06, z0), (0.13, z0 + 0.04), (0.13, z0 + 0.12)], x, 0)
    for (r0, h0), (r1, h1) in zip(rings, rings[1:]):
        low, top = kit.ring(sides, r0, None, x, 0), kit.ring(sides, r1, None, x, 0)
        saved, b.tint = b.tint, AMBER
        for i in range(sides):
            j = (i + 1) % sides
            b.quad(GLASS, (*low[i], h0), (*low[j], h0), (*top[j], h1), (*top[i], h1))
        b.tint = saved
    for i in range(sides):
        a = math.radians(-90 - 180 / sides + 360 * i / sides)
        tube(b, RED, [(x + r * 1.04 * math.cos(a), r * 1.04 * math.sin(a), h) for r, h in rings], 0.025, 4, caps=False)
    kit.drum(b, RED, sides, [(0.15, z1 - 0.14), (0.2, z1 - 0.1), (0.2, z1 - 0.04), (0.1, z1)], x, 0)
    b.box("flame", (x - 0.05, -0.05, z0 + 0.18), (x + 0.05, 0.05, mid + 0.1))


@stands_for(R + "가로등02.rsm", symmetric=True)
def street_lamp(b):
    # The post: a fluted marble foot, the red band with gold rims, the shaft, a carved capital and a bulb.
    kit.drum(b, "marble", 4, [(0.40, 0.0), (0.40, 0.62), (0.34, 0.70), (0.3, 0.82)])
    b.lathe("gold", [(0.21, 0.82), (0.21, 0.88)], 10, caps=False)
    b.lathe(RED, [(0.2, 0.88), (0.18, 2.75)], 10, caps=False)
    b.lathe("gold", [(0.19, 2.75), (0.19, 2.82)], 10, caps=False)
    b.lathe("marble", [(0.16, 2.82), (0.13, 4.95)], 10, caps=False)
    b.lathe("marble", [(0.13, 4.95), (0.2, 5.05), (0.3, 5.35), (0.3, 5.45), (0.22, 5.5)], 8, caps=True)
    b.lathe("gold", [(0.12, 5.5), (0.09, 5.58), (0.12, 5.64)], 8, caps=False)
    b.lathe("marble", [(0.12, 5.64), (0.22, 5.72), (0.24, 5.84), (0.18, 5.97), (0.07, 6.05), (0.0, 6.08)], 8, caps=False)  # the bulb
    # The gilt arm, curled up at its ends, and the hooks.
    tube(b, "gold", [(-1.4, 0, 5.0), (-1.3, 0, 4.82), (-0.6, 0, 4.85), (0.6, 0, 4.85), (1.3, 0, 4.82), (1.4, 0, 5.0)], 0.05, 6)
    for x in (-0.85, 0.85):
        tube(b, "gold", [(x, 0, 4.82), (x, 0, 4.2)], 0.02, 4)
        lantern(b, x, 3.45, 4.2)
