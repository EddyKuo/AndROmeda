"""The city wall round the floating islands, its hexagonal turrets and the kerbstones.

The originals are boxes with the carving painted on (sage_wall, sage_pole, sage_blck). Here every moulding of those
pictures is a real one at the height where the picture shows it, the stones between them are a photograph's, and the
carvings (crest, lilies, interlaced band, blind arches, cross) are the original's own with relief (grade_yuno.py), cut
to their outline and standing out of the wall. Sizes are the originals', measured with originals.py describe.
"""
import math
import random

import builder
from prontera import kit

from . import look, parts, stands_for

TOP = 4.9  # the wall's top; the finials reach 6.0 as the original's
# Where the original's pictures lie on its models: sage_wall's u along 7.86 cells, v from the foot (0.997) to the top.
LONG, HIGH = 7.86, 4.9 / 0.628
CREST = (0.355, 0.555, 0.645, 0.85)  # the parts of sage_wall that grade_yuno.py cuts out
LILY = (0.265, 0.42, 0.345, 0.53)
CREST_LINE = [(0.500, 0.563), (0.533, 0.568), (0.565, 0.580), (0.592, 0.603), (0.611, 0.635), (0.621, 0.665), (0.623, 0.700),
              (0.620, 0.726), (0.638, 0.733), (0.638, 0.756), (0.622, 0.782), (0.606, 0.800), (0.585, 0.800), (0.566, 0.815),
              (0.545, 0.832), (0.520, 0.844), (0.500, 0.847)]
LILY_LINE = [(0.306, 0.425), (0.316, 0.432), (0.332, 0.429), (0.333, 0.440), (0.318, 0.457), (0.320, 0.470), (0.336, 0.476),
             (0.341, 0.488), (0.334, 0.502), (0.318, 0.508), (0.315, 0.522), (0.306, 0.528)]
FINIALS = (0.085, 0.25, 0.415, 0.58, 0.745, 0.905)


def whole(half, middle):
    """The outline of a carving from its right half."""
    return half + [(2 * middle - u, v) for u, v in reversed(half) if abs(u - middle) > 1e-6]


def finial(b, x, z, lean=0.0):
    """A bronze spike on a ball, its foot between two scrolls."""
    m = "yuno_bronze"
    b.box(m, (x - 0.27, -0.045, z), (x + 0.27, 0.045, z + 0.05))
    b.lathe(m, [(0.08, z + 0.07), (0.065, z + 0.30), (0.20, z + 0.40), (0.17, z + 0.47), (0.035, z + 0.55), (0.035, z + 0.65),
                (0.12, z + 0.69), (0.03, z + 1.10 + lean), (0.0, z + 1.12 + lean)], 6, x, 0, False)
    for side in (-1, 1):
        parts.hoop(b, m, x + side * 0.20, z + 0.21, 0.12, 0.11, 0.022)


def side_of_wall(b, w, t, lilies, crest, ends, mitre):
    """One face of a wall w long, its middle line at y = 0, from the foot to the middle of the top. Below head height
    nothing stands out of the original's face (y = -t), so that the cells along the wall stay as free (check_city)."""
    h, back = w / 2, t - 0.05
    trim, base, dark, grey, stone = "yuno_trim", "yuno_trim_base", "yuno_trim_dark", "yuno_trim_grey", "yuno_masonry"
    a, c = -h - mitre[0] * t, h + mitre[1] * t
    b.face(base, [(a, -t, -0.3), (c, -t, -0.3), (c, -t, 0), (a, -t, 0)])
    b.quad("yuno_foot", (a, -t, 0), (c, -t, 0), (c, -t, 0.46), (a, -t, 0.46), u=(0, (c - a) / LONG))
    parts.run(b, -h, h, [
        (t, 0.46, dark), (t - 0.03, 0.50, trim), (t, 0.53, trim), (t, 0.68, trim), (back, 0.73, stone),
        (back, 1.24, dark), (t, 1.27, trim), (t, 1.36, dark), (back, 1.40, "yuno_masonry_brown"),
        (back, 3.08, dark), (t + 0.03, 3.11, trim), (t + 0.03, 3.20, dark), (back, 3.24, stone),
        (back, 4.02, dark), (t + 0.05, 4.05, trim), (t + 0.05, 4.13, dark), (t + 0.01, 4.16, grey), (t + 0.01, 4.48, dark),
        (t + 0.07, 4.51, trim), (t + 0.07, 4.60, dark), (t + 0.03, 4.63, base), (t + 0.10, 4.71, dark), (t + 0.10, 4.74, trim),
        (t + 0.12, 4.78, trim), (t + 0.12, 4.86, trim), (t + 0.08, TOP, base), (t - 0.03, TOP, dark), (t - 0.06, TOP - 0.05, dark),
        (t - 0.09, TOP - 0.05, trim), (t - 0.12, TOP, base), (t - 0.21, TOP, dark), (t - 0.24, TOP - 0.04, "yuno_masonry_brown"), (0.0, TOP - 0.04, stone),
    ], stone if ends else None, mitre)
    for x in (x + (mitre[1] - mitre[0]) / 2 * t for x in lilies):  # in the middle of a face cut aslant
        parts.plate(b, "yuno_lily", whole(LILY_LINE, 0.306), LILY, lambda u, v: (x + (u - 0.306) * LONG, (0.997 - v) * HIGH),
                    -t - 0.06, -t, "yuno_trim_grey")
    if crest:
        parts.plate(b, "yuno_crest", whole(CREST_LINE, 0.5), CREST, lambda u, v: ((u - 0.5) * LONG * crest, (0.997 - v) * HIGH),
                    -t, -back, "yuno_trim_base")


def wall(b, w, t, lilies, crest, finials, mitre=(0.0, 0.0)):
    """Both faces and the finials. mitre: see parts.run, for the face to the south; the other turns the other way."""
    side_of_wall(b, w, t, lilies, crest, mitre == (0.0, 0.0), mitre)
    with parts.mirrored(b):
        side_of_wall(b, w, t, [-x for x in lilies], crest, mitre == (0.0, 0.0), (-mitre[1], -mitre[0]))
    rng = random.Random(round(w * 10))
    for x in finials:
        finial(b, x, TOP - 0.04, rng.uniform(-0.03, 0.03))


@stands_for("유노_성벽3", symmetric=True)
def long_wall(b):
    """7.86 long, a crest in the middle of each face."""
    wall(b, LONG, 0.52, [(u - 0.5) * LONG for u in (0.11, 0.305, 0.5, 0.697, 0.893)], 1.0, [(u - 0.5) * LONG for u in FINIALS])


@stands_for("유노_성벽2", symmetric=True)
def short_wall(b):
    wall(b, 2.02, 0.52, [-0.15], 0, [-0.49, 0.48])


@stands_for("유노_성벽1", symmetric=True)
def bent_wall(b):
    """4 long and 1 thick, bent: the middle 2.1 stands forward (y -0.79..0.24), the two ends turn back by 30 degrees
    to y 0.79, as the original's (it joins the straight walls round a corner). The crest is on the middle."""
    bend = math.atan2(0.55, 0.935)
    with b.within(builder.turn(0, 0, -0.275)):
        wall(b, 2.09, 0.515, [0.0], 0.9, [-0.52, 0.52])
    for side in (-1, 1):
        # from the middle's end (±1.045, -0.275) to the piece's end (±1.98, 0.275), its centre line. Both its
        # ends are cut along y, as the original's, which makes it thinner than the middle.
        with b.within(builder.turn(side * math.degrees(bend), side * 1.5125, 0)):
            slant = side * math.tan(bend)
            wall(b, math.hypot(0.935, 0.55), 0.515 * math.cos(bend), [0.0], 0, [0.0], (slant, -slant))


# --- the turrets ----------------------------------------------------------

GLASS = (0.065, 0.11, 0.235, 0.415)  # the parts of sage_pole that grade_yuno.py cuts out
CROSS = (0.80, 0.385, 0.99, 0.745)
CROSS_LINE = [(0.898, 0.390), (0.915, 0.391), (0.918, 0.408), (0.912, 0.428), (0.905, 0.443), (0.932, 0.443), (0.918, 0.506),
              (0.950, 0.499), (0.980, 0.480), (0.980, 0.565), (0.921, 0.541), (0.935, 0.636), (0.926, 0.642), (0.917, 0.742), (0.898, 0.742)]
FACE = 1.66  # a face of the original's shaft, which shows u 0.003..0.294


def tower_window(b, width):
    """A round arch over two pointed lights, a pilaster to each side and a post between them, in one face."""
    left, right, sill, spring = -0.68, 0.68, 3.88, 5.42
    kit.holed(b, "yuno_masonry", -width / 2, width / 2, 3.86, 6.34, [(left, right, sill, spring + 0.68, True)],
              deep=0.15, jamb="yuno_trim_dark", back="yuno_recess")
    for radius, half, front, back, mat in ((0.71, 0.035, -0.06, 0.0, "yuno_trim_grey"), (0.60, 0.03, -0.01, 0.14, "yuno_trim")):
        arch = [(-radius * math.cos(math.pi * k / 10), spring + radius * math.sin(math.pi * k / 10)) for k in range(11)]
        parts.tracery(b, mat, arch, half, front, back)
    glass = look.tower_glass()

    def on_glass(x, z):  # where the original's picture shows this place
        u, v = 0.1485 + x / FACE * 0.291, 1 - z / 6.65
        return (u - GLASS[0]) / (GLASS[2] - GLASS[0]), (GLASS[3] - v) / (GLASS[3] - GLASS[1])
    for x0, x1 in ((-0.47, -0.05), (0.05, 0.47)):
        head = parts.gothic(x0, x1, 5.36, 5.90)
        pane = [(x0, sill), (x1, sill)] + head[::-1]
        b.face(glass, [(x, 0.12, z) for x, z in pane], [on_glass(x, z) for x, z in pane])
        parts.tracery(b, "yuno_trim_grey", head, 0.03, 0.03, 0.13)
    for x0, x1 in ((-0.645, -0.485), (0.485, 0.645)):  # the pilasters: foot, shaft, two-stepped capital
        for low, high, out, mat in ((sill, 4.02, -0.03, "yuno_trim"), (4.02, 4.12, 0.0, "yuno_trim_dark"), (4.12, 5.04, 0.02, "yuno_shaft"),
                                    (5.04, 5.14, 0.0, "yuno_trim_dark"), (5.14, 5.26, -0.03, "yuno_trim"), (5.26, spring, -0.05, "yuno_trim")):
            b.box(mat, (x0, out, low), (x1, 0.15, high), bottom=low > 5)
    b.box("yuno_shaft", (-0.06, 0.02, sill), (0.06, 0.13, 5.30))
    b.box("yuno_trim_grey", (-0.085, 0.0, 5.24), (0.085, 0.13, 5.33), bottom=True)


def turned(b, profile, start=0):
    """kit.drum for a moulded profile of (radius, z, material of the piece above it)."""
    for (r0, z0, mat), (r1, z1, _) in zip(profile, profile[1:]):
        kit.drum(b, mat, 6, [(r0, z0), (r1, z1)], start=start, cap=False)


@stands_for("유노_성탑", symmetric=True)
def turret(b):
    """A six-sided turret: plinth, a band of interlaced arches, plain stone, a tan and a dark string course, a great
    window on each face, a cornice, a terrace, a narrower drum with blind arches, a pointed roof of round brown tiles
    and a carved cross. The original: 3.4 across, the body to 6.65, the drum to 7.46, the roof to 8.66, the cross to 10.1."""
    r = 1.63
    trim, base, dark, stone = "yuno_trim", "yuno_trim_base", "yuno_trim_dark", "yuno_masonry"
    turned(b, [(1.69, -0.3, base), (1.69, 0.0, base)])
    turned(b, [(1.69, 0.36, dark), (1.65, 0.40, trim), (1.69, 0.44, trim), (1.69, 0.54, trim), (r, 0.58, base), (r, 0.6, base)])
    turned(b, [(r, 1.2, dark), (1.68, 1.22, trim), (1.68, 1.32, trim), (r, 1.36, stone), (r, 3.25, dark),
               (1.71, 3.28, trim), (1.71, 3.38, dark), (1.68, 3.40, trim), (1.72, 3.44, trim), (1.72, 3.60, dark),
               (1.69, 3.63, dark), (1.75, 3.67, "yuno_shaft"), (1.75, 3.72, dark), (1.70, 3.75, dark), (1.73, 3.79, "yuno_shaft"),
               (1.73, 3.83, dark), (1.58, 3.88, dark)])
    turned(b, [(r, 6.32, dark), (1.71, 6.35, trim), (1.71, 6.44, dark), (1.68, 6.46, trim), (1.76, 6.52, trim), (1.79, 6.56, trim), (1.79, 6.64, trim),
               (1.75, 6.68, trim), (1.60, 6.68, dark), (1.57, 6.64, stone), (1.25, 6.64, stone)])
    for i in range(6):
        kit.on_drum(b, 6, r, i, lambda width: b.quad("yuno_lace", (-width / 2, 0, 0.6), (width / 2, 0, 0.6), (width / 2, 0, 1.2), (-width / 2, 0, 1.2)), start=0)
        kit.on_drum(b, 6, r, i, lambda width: tower_window(b, width), start=0)
        kit.on_drum(b, 6, 1.69, i, lambda width: b.quad("yuno_foot", (-width / 2, 0, 0), (width / 2, 0, 0), (width / 2, 0, 0.36),
                                                        (-width / 2, 0, 0.36), u=(0.1, 0.32)), start=0)
        third = i % 3 / 3
        kit.on_drum(b, 6, 1.25, i, lambda width: b.quad("yuno_arches", (-width / 2, 0, 6.76), (width / 2, 0, 6.76), (width / 2, 0, 7.36),
                                                        (-width / 2, 0, 7.36), u=(third, third + 1 / 3)), start=0)
        with b.within(builder.turn(60 * i)):  # a post at each corner of the drum
            b.box("yuno_shaft", (1.17, -0.08, 6.7), (1.32, 0.08, 7.38))
    turned(b, [(1.36, 6.64, trim), (1.36, 6.72, trim), (1.32, 6.77, dark), (1.25, 6.77, dark)])
    turned(b, [(1.25, 7.33, dark), (1.33, 7.36, trim), (1.38, 7.40, trim), (1.38, 7.46, trim), (1.2, 7.47, trim)])
    parts.scales(b, "yuno_scale", 6, [(1.31, 7.46), (0.94, 8.25), (0.0, 8.66)], 0.26, 0.165, seed=7)
    for way in (0, 180):  # the cross: the original's two sides, with an edge between them
        with b.within(builder.turn(way)):
            parts.plate(b, "yuno_cross", whole(CROSS_LINE, 0.898), CROSS,
                        lambda u, v: ((u - 0.898) * 4.26, 8.57 + (0.745 - v) * 4.09), -0.06, 0.0, "yuno_iron")


@stands_for("유노_블럭", symmetric=True)
def kerb(b):
    """Five dressed kerbstones, 8 long, 0.6 wide and 0.4 high as the original."""
    rng = random.Random(11)
    n, x = 5, -4.0
    for k in range(n):
        long = 8.0 / n
        b.tint = rng.uniform(0.86, 1.0)
        top = 0.4 + rng.uniform(-0.03, 0.01)
        b.box("yuno_ashlar", (x + 0.012, -0.3, -0.2), (x + long - 0.012, 0.3, top))
        x += long
    b.tint = 1.0
