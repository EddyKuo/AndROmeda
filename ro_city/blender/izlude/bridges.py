"""The stone bridges between Izlude's islands: a deck on one tall pier that spreads into carved corbels.

The originals are flat pictures: a balustrade drawn on a plane, the scrolls of the corbel drawn on the pier.
Here the balusters are turned, the handrail and plinth have mouldings, the pier is coursed stone and only the
scrolls stay the original's picture. Deck tops, rails and the pier keep the originals' heights and lines.
"""
import math
import random

import builder
from prontera import kit  # noqa: F401  (the stone and the bevels)

from . import PICTURES, stands_for

PICTURES.update({
    # The scrolls between two slanting bands, with the dentils over them, on the side of the pier's head.
    "iz_corbel": ("iz_rookie_02", 0.0, 0.25, 1.0, 0.69, 0, 2),
})
builder.MATERIALS.update({"iz_corbel": (1, 0.95)})

PIER = (0.58, 0.56, 0.56)    # castle_stone toned to the originals' grey-brown pier
DECK = (1.08, 1.07, 1.12)    # blocks toned to the pale deck
RAIL = (0.90, 0.86, 0.84)    # carved toned to the balustrade
BALUSTER = [(0.17, 0.0), (0.17, 0.10), (0.12, 0.15), (0.13, 0.24), (0.23, 0.48), (0.24, 0.60), (0.17, 0.84),
            (0.09, 1.02), (0.10, 1.12), (0.16, 1.17), (0.16, 1.24)]  # its height 1.24, shaped like the drawn ones


def shaded(color, k):
    return tuple(c * k for c in color)


def bridge(b, *, long, wide, half_y, pier, neck, head, flare, deck, top, rail, rail_top, post_top, seed):
    """long, wide: half the deck's length (x) and width (y); half_y: the pier's; pier: half the pier's thickness in x up to `neck` (z);
    head: (half thickness, z) where its sides bend; flare: (half width, z) of the scrolled faces at the top;
    deck: underside of the deck, top: where people walk; rail: y of the balustrade; rail_top, post_top: heights."""
    rng = random.Random(seed)
    # The pier: coursed stone, a plinth at the water, a band under the head.
    b.tint = PIER
    b.box("castle_stone", (-pier, -half_y, 0), (pier, half_y, neck), top=False)
    b.tint = tuple(c * 0.85 for c in PIER)
    b.box("castle_stone", (-pier - 0.25, -half_y - 0.25, 0), (pier + 0.25, half_y + 0.25, 1.2))
    b.tint = tuple(c * 1.1 for c in PIER)
    b.box("carved", (-pier - 0.18, -half_y - 0.18, neck - 0.35), (pier + 0.18, half_y + 0.18, neck))
    # The head: its long sides lean out in two pitches to the deck; its ends are the carved faces.
    hx, hz = head
    fx, fz = flare
    b.tint = PIER
    for s in (-1, 1):
        outline = [(s * pier, neck), (s * hx, hz), (s * fx, fz), (s * fx, deck)]
        for (x0, z0), (x1, z1) in zip(outline, outline[1:]):
            points = [(x0, -half_y, z0), (x0, half_y, z0), (x1, half_y, z1), (x1, -half_y, z1)]
            b.face("castle_stone", points if s > 0 else [points[i] for i in (1, 0, 3, 2)])
    for s in (-1, 1):  # the scrolled faces at both ends of the pier
        y = s * half_y
        outline = [(-pier, neck), (pier, neck), (hx, hz), (fx, fz), (fx, deck), (-fx, deck), (-fx, fz), (-hx, hz)]
        uvs = [((x + fx) / (2 * fx), (z - neck) / (deck - neck)) for x, z in outline]
        points = [(x, y, z) for x, z in outline]
        if s > 0:
            points, uvs = points[::-1], uvs[::-1]
        b.tint = 1.0
        b.face("iz_corbel", points, uvs)
        # a moulded band framing the face, standing out a little
        b.tint = tuple(c * 1.05 for c in PIER)
        for (x0, z0), (x1, z1) in ((outline[1], outline[2]), (outline[2], outline[3]), (outline[7], outline[6]), (outline[0], outline[7])):
            b.beam("carved", (x0, y + s * 0.06, z0), (x1, y + s * 0.06, z1), 0.24, 0.12)
    # The deck: a slab with a cornice round it, paved on top.
    b.tint = tuple(c * 1.05 for c in RAIL)
    b.box("carved", (-long, -wide, deck), (long, wide, top - 0.3), bottom=True)
    b.box("carved", (-long, -wide - 0.12, top - 0.3), (long, wide + 0.12, top), top=False)
    rows = 6
    for i in range(rows):  # long stone slabs across, each a shade of its own
        x0, x1 = -long + 2 * long * i / rows, -long + 2 * long * (i + 1) / rows
        b.tint = shaded(DECK, rng.uniform(0.9, 1.06))
        b.face("blocks", [(x0, -wide - 0.12, top), (x1, -wide - 0.12, top), (x1, wide + 0.12, top), (x0, wide + 0.12, top)])
    # The balustrades: plinth, turned balusters, handrail, and a post in the middle of each.
    for s in (-1, 1):
        y = s * rail
        inner, outer = y - s * 0.24, y + s * 0.30
        lo, hi = sorted((inner, outer))
        b.tint = RAIL
        b.box("carved", (-long, lo, top), (long, hi, top + 0.26))
        b.box("carved", (-long, lo - 0.03, rail_top - 0.06), (long, hi + 0.03, rail_top + 0.24), bottom=True)
        b.tint = tuple(c * 1.06 for c in RAIL)
        b.box("carved", (-long, lo + 0.04, rail_top + 0.24), (long, hi - 0.04, rail_top + 0.32))
        tall = rail_top - 0.06 - (top + 0.26)
        profile = [(r, top + 0.26 + h * tall / 1.24) for r, h in BALUSTER]
        for side in (-1, 1):
            start, end = side * 0.85, side * (long - 0.15)
            n = max(2, round(abs(end - start) / 0.68))
            for k in range(n):
                x = start + (end - start) * (k + 0.5) / n
                b.tint = shaded(RAIL, rng.uniform(0.9, 1.05))
                b.lathe("carved", profile, 8, x, y, caps=False)
        b.tint = tuple(c * 0.95 for c in RAIL)
        b.box("carved", (-0.6, lo - 0.08, top), (0.6, hi + 0.08, post_top - 0.25))
        b.tint = tuple(c * 1.08 for c in RAIL)
        b.box("carved", (-0.72, lo - 0.16, post_top - 0.25), (0.72, hi + 0.16, post_top))
        b.box("carved", (-0.70, lo - 0.14, top), (0.70, hi + 0.14, top + 0.35))
    b.tint = 1.0


@stands_for("iz_bridge01", symmetric=True)
def wide_bridge(b):
    """The broad bridges in the middle of the town: 20 by 16, its deck at 19.6."""
    bridge(b, long=10.0, wide=8.0, half_y=7.0, pier=2.0, neck=12.0, head=(4.3, 16.1), flare=(7.3, 18.6), deck=18.8, top=19.6,
           rail=7.66, rail_top=22.4, post_top=23.0, seed=1)


@stands_for("이즈루드다리", symmetric=True)
def narrow_bridge(b):
    """The narrow bridges to the outer islands: 18.8 by 8.6, its deck at 19.1."""
    bridge(b, long=9.4, wide=4.3, half_y=3.5, pier=2.1, neck=12.0, head=(3.8, 15.7), flare=(6.8, 18.0), deck=18.0, top=19.1,
           rail=3.7, rail_top=21.6, post_top=22.3, seed=2)
