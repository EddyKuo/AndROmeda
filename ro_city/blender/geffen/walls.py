"""The city wall round Geffen: its two lengths, the six-sided watchtowers, the guard posts and the steps.

Measures are the originals' (originals.py describe): a length of wall is 8 cells long, 2 thick and 8 high
(8.4 without merlons); the steps keep every tread where the original has it, because people walk on them.
"""
import math
import random

from mathutils import Matrix, Vector

import builder
from builder import turn
from prontera.castle import corbel_table, flat, mixed, pane, side, tone
from prontera.kit import drum, holed, on_drum, ring, round_roof, tiles

from . import PICTURES, stands_for
from .look import LILAC, aged

PICTURES.update({
    # The carved rose in the floor of the watchtowers' open storey.
    "gef_rose_floor": ("gedam03_04", 0.0, 0.0, 1.0, 1.0, 0, 2),
})
builder.MATERIALS["gef_rose_floor"] = (1, 0.9)

HALF = 4.0  # half a length of wall


def stones_along(b, points, high, out, seed, mat="gef_lilac", tint=LILAC, long=0.62):
    """A band of single stones that follows a line on the wall (x, z), each its own shade, standing out by `out`."""
    rng = random.Random(seed)
    for (x0, z0), (x1, z1) in zip(points, points[1:]):
        span = math.hypot(x1 - x0, z1 - z0)
        n = max(1, round(span / long))
        for i in range(n):
            a, c = i / n, (i + 1) / n
            p = Vector((x0 + (x1 - x0) * a, -out / 2, z0 + (z1 - z0) * a))
            q = Vector((x0 + (x1 - x0) * c, -out / 2, z0 + (z1 - z0) * c))
            gap = (q - p).normalized() * 0.03
            with tone(b, mixed(tint, rng.uniform(0.74, 1.04))):
                b.beam(mat, p + gap + Vector((0, 0, high / 2)), q - gap + Vector((0, 0, high / 2)), out, high)


def wall_side(b, high, seed):
    """One face of a length of wall, from x -4 to 4, looking south from y = 0. high: where the wall's top is."""
    k = high / 8.0
    flat(b, "gef_wall", -HALF, HALF, 0.62, high)
    with tone(b, mixed(LILAC, 0.92)):
        b.box("gef_lilac", (-HALF, -0.12, 0.14), (HALF, 0.02, 0.64), top=True)
    with tone(b, 0.8):
        b.box("gef_trim", (-HALF, -0.18, 0.0), (HALF, 0.02, 0.16))
    # The band of rough stones that sags across the lower wall, as the original's picture draws it.
    band = [(-HALF, 3.35 * k), (-2.55, 1.85 * k), (2.55, 1.85 * k), (HALF, 3.35 * k)]
    stones_along(b, band, 0.42, 0.14, seed)
    with tone(b, 0.55):
        for (x0, z0), (x1, z1) in zip(band, band[1:]):
            b.beam("gef_trim", (x0, -0.05, z0 + 0.5), (x1, -0.05, z1 + 0.5), 0.1, 0.07)
    for x in (-1.62, 1.62):
        pane(b, x - 0.2, x + 0.2, 5.55 * k, 6.25 * k, glass="lattice_dark", frame="gef_lilac", tint=LILAC, cross=1, size=0.1)
    for x in (-3.55, 3.55):  # the small vents near the foot
        pane(b, x - 0.13, x + 0.13, 0.78, 1.18, glass="dark", frame="gef_lilac", tint=LILAC, cross=0, size=0.08)
    with tone(b, 0.9):
        b.box("gef_lilac", (-HALF, -0.1, 6.92 * k), (HALF, 0.02, 7.05 * k), bottom=True)
    corbel_table(b, -HALF, HALF, 7.05 * k, high - 7.05 * k - 0.14, 8, 0.24, mat="gef_lilac", tint=LILAC)
    with tone(b, 0.85):
        b.box("gef_trim", (-HALF, -0.32, high - 0.14), (HALF, 0.02, high + 0.02), bottom=True)


FACE = 0.8


def wall_body(b, high, seed):
    # The faces stand a little inside the original's, so that the plinth and vents at a walker's height stay
    # where the original's flat wall was (check_city.py); the walk on top keeps the original's width.
    for angle in (0, 180):
        with side(b, angle, FACE):
            wall_side(b, high, seed + angle)
    for angle in (90, 270):  # the ends, seen only where the wall stops at a tower
        with side(b, angle, HALF):
            flat(b, "gef_wall", -FACE, FACE, 0.0, high)


@stands_for("성벽01", symmetric=True)
@aged
def wall_merlons(b):
    """A length of wall with three merlons on its walk."""
    wall_body(b, 8.0, 1)
    with tone(b, 0.82):
        b.face("gef_wall", [(-HALF, -1.0, 8.0), (HALF, -1.0, 8.0), (HALF, 1.0, 8.0), (-HALF, 1.0, 8.0)])
    rng = random.Random(5)
    for x0, x1 in ((-3.3, -2.0), (-0.68, 0.68), (2.03, 3.37)):
        with tone(b, rng.uniform(0.9, 1.02)):
            b.box("gef_wall", (x0, -0.7, 8.0), (x1, 0.7, 9.52), top=False)
        with tone(b, mixed(LILAC, 0.85)):
            b.box("gef_lilac", (x0 - 0.07, -0.77, 9.5), (x1 + 0.07, 0.77, 9.7), bottom=True)


@stands_for("성벽02", symmetric=True)
@aged
def wall_plain(b):
    """A length of wall without merlons, a little higher, its top paved and edged with lilac stone."""
    wall_body(b, 8.4, 2)
    with tone(b, 0.8):
        b.face("gef_wall", [(-HALF, -0.78, 8.42), (HALF, -0.78, 8.42), (HALF, 0.78, 8.42), (-HALF, 0.78, 8.42)])
    for s in (-1, 1):
        with tone(b, mixed(LILAC, 0.8)):
            b.box("gef_lilac", (-HALF, min(s * 0.78, s * 1.04), 8.4), (HALF, max(s * 0.78, s * 1.04), 8.55))


# --- the watchtower -----------------------------------------------------------

SIX = 0  # the six-sided towers have a corner to the east, as the original's


def lilac_ring(b, r, z0, z1, out=0.1, shade=1.0):
    with tone(b, mixed(LILAC, shade)):
        drum(b, "gef_lilac", 6, [(r + out, z0), (r + out, z1)], start=SIX, cap=False)


@stands_for("성벽망루", symmetric=True)
@aged
def watchtower(b):
    """Six sides: a stone shaft with lilac bands, a jutting collar, an open storey of pointed arches and a slate spire."""
    r = 1.92  # the original's 2.1 less what the lilac bands and windows stand out, for those who walk by it
    drum(b, "gef_wall", 6, [(r, 0.0), (r, 5.25)], start=SIX, cap=False)
    lilac_ring(b, r, 0.0, 0.55, 0.12, 0.85)
    lilac_ring(b, r, 1.15, 2.05, 0.05, 1.0)
    for i in range(6):
        def slit(w):
            pane(b, -0.17, 0.17, 1.3, 1.85, glass="lattice_dark", frame="gef_lilac", tint=LILAC, cross=1, size=0.08)
        on_drum(b, 6, r + 0.05, i, slit, start=SIX)
    # The collar: lilac stone over a row of corbels.
    with tone(b, mixed(LILAC, 0.9)):
        drum(b, "gef_lilac", 6, [(r, 4.85), (2.32, 5.2), (2.32, 6.0)], start=SIX, cap=False)
    for i in range(6):
        on_drum(b, 6, r, i, lambda w: corbel_table(b, -w / 2, w / 2, 4.5, 0.42, 3, 0.18, mat="gef_lilac", tint=LILAC), start=SIX)
    # The open storey: six piers between pointed arches, the stone as thick as the original's.
    inner = 1.62
    with tone(b, 0.95):
        b.face("gef_rose_floor", [(*q, 6.01) for q in ring(6, 2.32, SIX)],
               [(0.5 + u / 4.64, 0.5 + v / 4.02) for u, v in ring(6, 2.32, SIX)])
    for i in range(6):
        def open_side(w, rr=1.9):
            a = w / 2 - 0.2  # wide openings: people walk on this floor, close to the piers
            holed(b, "gef_wall", -w / 2, w / 2, 6.0, 10.0, [(-a, a, 6.12, 9.35, "pointed")], deep=0.28, back=None)
        on_drum(b, 6, 1.9, i, open_side, start=SIX)

        def inside(w):
            a = w / 2 - 0.3
            with b.within(Matrix.Translation((0, 0.28, 0)) @ turn(180)):
                holed(b, "gef_wall", -w / 2, w / 2, 6.0, 10.0, [(-a, a, 6.12, 9.35, "pointed")], deep=0.001, back=None)
        on_drum(b, 6, 1.9, i, inside, start=SIX)
    with tone(b, mixed(LILAC, 0.85)):
        drum(b, "gef_lilac", 6, [(1.92, 9.95), (2.08, 10.0), (2.08, 10.18)], start=SIX, cap=True)
    round_roof(b, 6, [(2.12, 10.12), (1.2, 12.0), (0.0, 14.6)], mat="gef_slate", start=SIX, seed=3)
    with tone(b, 0.7):
        b.lathe("gef_iron", [(0.07, 14.5), (0.05, 15.3), (0.0, 15.35)], 6)


# --- the guard post -----------------------------------------------------------

@stands_for("성벽초소")
@aged
def guard_post(b):
    """A small stone house against the wall: gables to the north and south, a slate roof over a lilac plinth."""
    w, d, eave, peak = 2.8, 4.0, 4.0, 5.4
    for angle, long in ((0, w), (90, d), (180, w), (270, d)):
        with side(b, angle, (d if angle in (0, 180) else w) / 2 - 0.16):  # inside the original's walls by what juts out
            flat(b, "gef_wall", -long / 2, long / 2, 0.6, eave)
            with tone(b, mixed(LILAC, 0.88)):
                b.box("gef_lilac", (-long / 2 - 0.08, -0.1, 0.0), (long / 2 + 0.08, 0.02, 0.62))
            with tone(b, 0.75):
                b.box("gef_timber", (-long / 2, -0.12, eave - 0.3), (long / 2, 0.02, eave - 0.1), bottom=True)
            if angle in (0, 180):
                b.face("gef_wall", [(-w / 2, 0, eave), (w / 2, 0, eave), (0, 0, peak)])
                for x in (-w / 2, w / 2):  # timber on the gable's edges
                    b.beam("gef_timber", (x * 0.98, -0.07, eave), (0, -0.07, peak - 0.05), 0.14, 0.18)
                pane(b, -0.3, 0.3, 2.1, 3.0, glass="lattice_dark", frame="gef_timber", tint=0.85, cross=1, size=0.11)
            elif angle == 270:
                holed_door(b)
            else:
                pane(b, -0.25, 0.25, 1.5, 2.2, glass="lattice_dark", frame="gef_timber", tint=0.85, cross=1, size=0.1)
            with tone(b, 0.7):  # timber posts at the corners
                for x in (-long / 2, long / 2 - 0.16):
                    b.box("gef_timber", (x, -0.1, 0.62), (x + 0.16, 0.02, eave - 0.1), top=False)
    for corners in ([(-1.82, 2.12, 3.72), (-1.82, -2.12, 3.72), (0, -2.12, 5.6), (0, 2.12, 5.6)],
                    [(1.82, -2.12, 3.72), (1.82, 2.12, 3.72), (0, 2.12, 5.6), (0, -2.12, 5.6)]):
        tiles(b, "gef_slate", corners, seed=7 + round(corners[0][0]))
    with tone(b, mixed(LILAC, 0.8)):
        b.beam("gef_lilac", (0, -2.16, 5.66), (0, 2.16, 5.66), 0.22, 0.16)


def holed_door(b):
    """An arched plank door with iron bands, in a frame of lilac stones."""
    arc = [(0.48 * math.cos(math.pi * i / 8), 2.1 + 0.48 * math.sin(math.pi * i / 8)) for i in range(9)]
    with tone(b, 0.85):
        b.face("gef_timber", [(-0.48, -0.03, 0.62), (0.48, -0.03, 0.62), *[(x, -0.03, z) for x, z in arc]])
    for z in (0.95, 1.7):
        with tone(b, 0.6):
            b.box("gef_iron", (-0.46, -0.06, z), (0.46, -0.02, z + 0.06))
    rim = [(-0.6, 0.6), *[(0.6 * math.cos(math.pi * (8 - i) / 8), 2.1 + 0.6 * math.sin(math.pi * (8 - i) / 8)) for i in range(9)], (0.6, 0.6)]
    with tone(b, mixed(LILAC, 0.9)):
        for (x0, z0), (x1, z1) in zip(rim, rim[1:]):
            b.beam("gef_lilac", (x0, -0.06, z0), (x1, -0.06, z1), 0.12, 0.18)


# --- the steps ----------------------------------------------------------------

# (from y, to y, top): each tread of the original, where people stand; the first is the ground slab's top.
TREADS = [(-3.0, -1.8, 0.7), (-1.8, -0.3, 1.4), (-0.3, 0.9, 2.0), (0.9, 2.0, 2.6), (2.0, 3.0, 3.1)]


@stands_for("계단", symmetric=True)
@aged
def steps(b):
    """Five broad steps between two sloping walls with a lilac coping, every tread at the original's height."""
    rng = random.Random(9)
    for y0, y1, top in TREADS:
        with tone(b, rng.uniform(0.86, 0.98)):
            b.box("gef_tread", (-3.1, y0, 0.0), (3.1, 3.0, top - 0.12), top=False)
            b.face("gef_tread", [(-3.1, y0, top - 0.12), (3.1, y0, top - 0.12), (3.1, y0, top - 0.06), (-3.1, y0, top - 0.06)])
        # The nosing: a slab a little proud of the riser, rounded at its front.
        with tone(b, mixed(LILAC, rng.uniform(0.8, 0.95))):
            b.box("gef_lilac", (-3.1, y0 - 0.06, top - 0.14), (3.1, y0 + 0.32, top), top=False, bottom=True)
        with tone(b, rng.uniform(0.82, 0.96)):
            b.face("gef_tread", [(-3.1, y0 - 0.06, top), (3.1, y0 - 0.06, top), (3.1, 3.0, top), (-3.1, 3.0, top)])
    for s in (-1, 1):
        x = s * 3.55
        outline = [(-3.0, 0.0), (3.0, 0.0), (3.0, 4.0), (-3.0, 1.0)]
        with b.within(Matrix.Translation((x, 0, 0)) @ turn(90)):
            b.extrude("gef_wall", outline, 0.9)
        with tone(b, mixed(LILAC, 0.9)):
            b.beam("gef_lilac", (x, -3.04, 1.06), (x, 3.0, 4.06), 0.98, 0.16)
            b.box("gef_lilac", (x - 0.5, -3.06, 0.0), (x + 0.5, -2.82, 1.0))
        with tone(b, 0.8):
            b.box("gef_trim", (x - 0.49, -3.0, 0.0), (x + 0.49, 3.0, 0.14), top=False)
