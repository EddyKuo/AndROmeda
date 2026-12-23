"""Street lamps, crates, the container, pipes, ducts, chimneys, steel trusses and iron plates.

Each keeps the original's size, place and turn (sizes in the docstrings are the original's, in cells)."""
import math

from mathutils import Vector

import builder

from . import PICTURES, stands_for
from .kit import flange, ladder, lattice_panel, path_through, prism, seeded, stud, tube

# The yellow glass of the street lamp's head, as the original draws it.
PICTURES["ein_lamp_panel"] = ("st_obga", 0.0, 0.43, 0.115, 0.67, 0, 1)


# --- street lamp ----------------------------------------------------------------------------------------------

@stands_for("가로등")
def street_lamp(b):
    """The bent iron street lamp: a bolted foot (1.2 by 1.14), a post that leans back and bends forward over a hooded
    head 4.6 up, its glass looking down and to the front (-y), as the original's."""
    rng = seeded(b)
    b.box("ein_iron", (-0.61, -0.30, 0.0), (0.59, 0.84, 0.14))
    for x in (-0.48, 0.46):
        for y in (-0.17, 0.71):
            stud(b, "ein_bolt", (x, y, 0.14), (0, 0, 1), 0.05, 0.04)
    b.box("ein_iron", (-0.27, 0.02, 0.14), (0.25, 0.52, 0.42))
    post = path_through([(0, 0.27, 0.3), (0, 0.27, 2.2), (0, 0.62, 3.9), (0, 0.66, 4.55), (0, 0.15, 4.84), (0, -0.25, 4.62)], 0.45, 4)
    radii = [0.17 - 0.06 * k / (len(post) - 1) for k in range(len(post))]
    tube(b, "ein_iron", post, radii, 8)
    for z in (0.5, 1.2):
        tube(b, "ein_iron", [(0, 0.27, z), (0, 0.27, z + 0.08)], 0.2, 8)
    # The hood: a sloping lid over a box, its glass underneath.
    w = 0.5
    back, front = 0.12, -0.86
    top_b, top_f, low_b, low_f = 4.58, 4.46, 4.02, 3.76
    b.face("ein_iron", [(-w, front, top_f), (w, front, top_f), (w, back, top_b), (-w, back, top_b)])
    b.face("ein_iron", [(-w - 0.12, front - 0.1, top_f - 0.02), (w + 0.12, front - 0.1, top_f - 0.02), (w + 0.12, back + 0.05, top_b + 0.03),
                        (-w - 0.12, back + 0.05, top_b + 0.03)])
    for s in (-1, 1):
        x = s * w
        side = [(x, back, low_b), (x, front, low_f), (x, front, top_f), (x, back, top_b)]
        b.face("ein_iron", side[::-1] if s > 0 else side)
    b.face("ein_iron", [(w, back, low_b), (-w, back, low_b), (-w, back, top_b), (w, back, top_b)])
    b.face("ein_iron", [(-w, front, low_f), (w, front, low_f), (w, front, top_f), (-w, front, top_f)])
    inset = 0.06
    b.face("lattice_ein_lamp", [(-w + inset, back - inset, low_b + 0.02), (w - inset, back - inset, low_b + 0.02),
                                (w - inset, front + inset, low_f + 0.02), (-w + inset, front + inset, low_f + 0.02)])
    b.face("lattice_ein_lamp", [(-w + inset, front - 0.005, low_f + 0.08), (w - inset, front - 0.005, low_f + 0.08),
                                (w - inset, front - 0.005, low_f + 0.3), (-w + inset, front - 0.005, low_f + 0.3)])
    b.box("flame", (-0.12, -0.45, 4.0), (0.12, -0.25, 4.14))
    for x in (-w, w):
        stud(b, "ein_bolt", (x * 1.01, -0.4, 4.3), (math.copysign(1, x), 0, 0), 0.04)
    del rng


# --- crates and the container ---------------------------------------------------------------------------------

def crate(b, x0, y0, z0, s, crossed, tone=1.0, cut=0.0):
    """A wooden crate, s on a side, its edges bound in rusty iron with bolts; crossed boards on two sides if asked."""
    saved = b.tint
    b.tint = tone
    m = 0.09  # the bolts and the boards stand out of the box: keep them inside the original's
    x0, y0, s = x0 + m, y0 + m, s - 2 * m
    x1, y1, z1 = x0 + s, y0 + s, z0 + s + m
    inset = 0.06
    b.box("ein_planks", (x0 + inset, y0 + inset, z0), (x1 - inset, y1 - inset, z1 - inset))
    band = max(0.12, s * 0.055)
    t = 0.03
    for (a, c) in (((x0, y0), (x0 + band, y0 + band)), ((x1 - band, y0), (x1, y0 + band)), ((x1 - band, y1 - band), (x1, y1)),
                   ((x0, y1 - band), (x0 + band, y1))):
        b.box("ein_rust", (a[0], a[1], z0), (c[0], c[1], z1))
    for z in (z0, z1 - band):
        b.box("ein_rust", (x0 + band, y0, z), (x1 - band, y0 + band, z + band))
        b.box("ein_rust", (x0 + band, y1 - band, z), (x1 - band, y1, z + band))
        b.box("ein_rust", (x0, y0 + band, z), (x0 + band, y1 - band, z + band))
        b.box("ein_rust", (x1 - band, y0 + band, z), (x1, y1 - band, z + band))
    # Planks across the middle of each side and, if asked, an X of boards.
    mid = (z0 + z1) / 2
    for frame in ((x0, y0, 0), (x1, y0, 90), (x1, y1, 180), (x0, y1, 270)):
        with b.within(builder.turn(frame[2], frame[0], frame[1], 0)):
            b.box("ein_rust", (band, -t, mid - band / 2), (s - band, 0.0, mid + band / 2))
            if crossed:
                for zz in (z0, mid):
                    _brace(b, band, s - band, zz + band, zz + (s / 2) - band / 2)
            for xx in (band / 2, s - band / 2):
                for zz in (z0 + band / 2, mid, z1 - band / 2):
                    stud(b, "ein_bolt", (xx, -0.005, zz), (0, -1, 0), 0.04)
    b.tint = saved


def _brace(b, x0, x1, z0, z1, w=0.22):
    for a, c in (((x0, z0), (x1, z1)), ((x0, z1), (x1, z0))):
        b.beam("ein_planks", (a[0], -0.035, a[1]), (c[0], -0.035, c[1]), 0.06, w)


@stands_for("박스02", symmetric=True)
def crate_crossed(b):
    """A crate 3.5 on a side with crossed boards."""
    crate(b, -1.75, -1.75, 0.0, 3.5, True)


@stands_for("박스04", symmetric=True)
def crate_plain(b):
    """A crate 3.5 on a side."""
    crate(b, -1.75, -1.75, 0.0, 3.5, False)


@stands_for("박스03", symmetric=True)
def crate_stack(b):
    """Eight crates in a cube 7 on a side, as the original's picture shows them."""
    rng = seeded(b)
    for i in range(2):
        for j in range(2):
            for k in range(2):
                shift = 0.0 if k == 0 else rng.uniform(-0.05, 0.05)
                crate(b, -3.5 + i * 3.5 + max(0.0, shift), -3.5 + j * 3.5 + max(0.0, -shift), k * 3.5, 3.5, rng.random() < 0.4,
                      rng.uniform(0.85, 1.08))


@stands_for("박스01", symmetric=True)
def container(b):
    """A long steel box of corrugated sheet, 4.4 by 1 and 1.1 high, in an iron frame."""
    x0, x1, y0, y1, z1 = -2.2, 2.2, -0.5, 0.5, 1.1
    f = 0.07
    b.box("ein_corrugated", (x0 + f, y0 + 0.02, 0.0), (x1 - f, y1 - 0.02, z1 - f), grain="turn")
    for (a, c) in (((x0, y0), (x0 + f, y0 + f)), ((x1 - f, y0), (x1, y0 + f)), ((x1 - f, y1 - f), (x1, y1)), ((x0, y1 - f), (x0 + f, y1))):
        b.box("ein_iron", (a[0], a[1], 0.0), (c[0], c[1], z1))
    for y in ((y0, y0 + f), (y1 - f, y1)):
        b.box("ein_iron", (x0, y[0], z1 - f), (x1, y[1], z1))
        b.box("ein_iron", (x0, y[0], 0.0), (x1, y[1], f))
    for x in ((x0, x0 + f), (x1 - f, x1)):
        b.box("ein_iron", (x[0], y0, z1 - f), (x[1], y1, z1))
    for x in (-0.8, 0.8):
        b.box("ein_iron", (x - 0.04, y0 - 0.01, 0.0), (x + 0.04, y1 + 0.01, z1 - 0.02))


# --- pipes -------------------------------------------------------------------------------------------------------

R_PIPE = 1.04


@stands_for("gl_파이프1", symmetric=True)
def pipe_straight(b):
    """A straight pipe 4.8 long and about 2.1 thick, lying along x on the ground, a flange at each end."""
    z = R_PIPE
    tube(b, "ein_pipe", [(-2.42, 0, z), (2.42, 0, z)], R_PIPE, 14, caps=False)
    for x in (-2.3, 2.3):
        flange(b, "ein_iron", (x, 0, z), (1, 0, 0), R_PIPE, 0.16, 0.1, 10)
    for x in (-0.8, 0.8):
        rivet_ring(b, x, z, R_PIPE)


def rivet_ring(b, x, z, r, n=12):
    for k in range(n):
        a = 2 * math.pi * (k + 0.5) / n
        stud(b, "ein_bolt", (x, r * math.cos(a), z + r * math.sin(a)), (0, math.cos(a), math.sin(a)), 0.035)


@stands_for("gl_파이프3")
def pipe_elbow(b):
    """A pipe that rises at x = -1.3 and turns to run along x at 5.25 up, to x = 2.34."""
    path = path_through([(-1.3, 0, 0.0), (-1.3, 0, 5.25), (2.34, 0, 5.25)], 1.25, 6)
    tube(b, "ein_pipe", path, R_PIPE, 14, caps=False)
    flange(b, "ein_iron", (-1.3, 0, 0.12), (0, 0, 1), R_PIPE, 0.22, 0.14, 10)
    flange(b, "ein_iron", (-1.3, 0, 3.4), (0, 0, 1), R_PIPE, 0.16, 0.1, 10)
    flange(b, "ein_iron", (2.24, 0, 5.25), (1, 0, 0), R_PIPE, 0.16, 0.1, 10)


@stands_for("gl_파이프4", symmetric=True)
def pipe_collar(b):
    """The collar where two pipes meet: a bolted ring 0.6 thick, about 3 across, its middle 1.48 up."""
    z, r0, r1 = 1.48, 1.12, 1.46
    n = 14
    ring = [(math.cos(2 * math.pi * k / n), math.sin(2 * math.pi * k / n)) for k in range(n)]
    for k in range(n):
        (c0, s0), (c1, s1) = ring[k], ring[(k + 1) % n]
        for x0, x1, ra, rb in ((-0.3, 0.3, r1, r1), (0.3, -0.3, r0, r0)):
            b.face("ein_iron", [(x0, ra * c0, z + ra * s0), (x0, ra * c1, z + ra * s1), (x1, rb * c1, z + rb * s1), (x1, rb * c0, z + rb * s0)])
        for x, sgn in ((-0.3, -1), (0.3, 1)):
            q = [(x, r0 * c0, z + r0 * s0), (x, r0 * c1, z + r0 * s1), (x, r1 * c1, z + r1 * s1), (x, r1 * c0, z + r1 * s0)]
            b.face("ein_iron", q[::-1] if sgn > 0 else q)
    for k in range(10):
        a = 2 * math.pi * (k + 0.5) / 10
        for x, sgn in ((-0.3, -1), (0.3, 1)):
            stud(b, "ein_bolt", (x, 1.29 * math.cos(a), z + 1.29 * math.sin(a)), (sgn, 0, 0), 0.05, 0.05)


# --- ducts and chimneys ---------------------------------------------------------------------------------------------

def duct(b, points, r=0.86, bend_r=0.9, joints=()):
    path = path_through(points, bend_r, 5)
    tube(b, "ein_iron", path, r, 10, caps=True)
    for at, axis in joints:
        flange(b, "ein_iron", at, axis, r, 0.12, 0.07, 8)


@stands_for("굴뚝03", symmetric=True)
def duct_straight(b):
    """A straight duct along y, 6.4 long, its middle 0.8 up."""
    duct(b, [(0, -3.2, 0.8), (0, 3.2, 0.8)], 0.8, joints=[((0, -3.1, 0.8), (0, 1, 0)), ((0, 3.1, 0.8), (0, 1, 0)), ((0, 0, 0.8), (0, 1, 0))])


@stands_for("굴뚝04", symmetric=True)
def duct_step(b):
    """A duct that runs along y at 0.8 up, climbs and goes on at 2.6 up."""
    duct(b, [(0, -3.39, 0.8), (0, -0.6, 0.8), (0, 0.6, 2.58), (0, 3.39, 2.58)], 0.8, 0.8,
         [((0, -3.3, 0.8), (0, 1, 0)), ((0, 3.3, 2.58), (0, 1, 0))])


@stands_for("굴뚝05")
def duct_turn(b):
    """A duct that comes in along y at 2.6 up, drops to 0.8 and turns east."""
    duct(b, [(-0.6, -4.49, 2.62), (-0.6, -1.0, 2.62), (-0.6, 0.4, 0.8), (-0.6, 3.6, 0.8), (1.47, 3.6, 0.8)], 0.74, 0.74,
         [((-0.6, -4.4, 2.62), (0, 1, 0)), ((1.4, 3.6, 0.8), (1, 0, 0))])


@stands_for("굴뚝01", symmetric=True)
def tank(b):
    """The round tank 6 across and 12.1 high under a low roof: riveted courses, a band of grilles at 5.3,
    yellow and black stripes under the eave, a ladder, a hatch."""
    rng = seeded(b)
    r, n = 2.97, 20
    ring = [(r * math.cos(2 * math.pi * k / n), r * math.sin(2 * math.pi * k / n)) for k in range(n)]
    courses = [(0.0, 0.35, "ein_iron"), (0.35, 2.6, "ein_wall"), (2.6, 5.0, "ein_wall"), (5.0, 5.75, "ein_dark"),
               (5.75, 8.2, "ein_wall"), (8.2, 10.6, "ein_wall"), (10.6, 11.35, "ein_wall"), (11.35, 12.1, "ein_hazard")]
    for z0, z1, mat in courses:
        saved = b.tint
        b.tint = rng.uniform(0.88, 1.08) if mat == "ein_wall" else 1.0
        prism(b, mat, ring, z0, z1, top=False, u_size=2.0 if mat == "ein_hazard" else None)
        b.tint = saved
    for z in (0.35, 2.6, 5.0, 5.75, 8.2, 10.6, 11.35):
        tube(b, "ein_iron", [(0, 0, z - 0.06), (0, 0, z + 0.06)], r + 0.05, n, caps=False)
    # Grilles in the dark band.
    for k in range(n):
        a = 2 * math.pi * (k + 0.5) / n
        out = Vector((math.cos(a), math.sin(a), 0))
        side = Vector((-out.y, out.x, 0))
        for z in (5.12, 5.38):
            p = out * (r + 0.02)
            b.face("ein_iron", [p - side * 0.38 + Vector((0, 0, z)), p + side * 0.38 + Vector((0, 0, z)),
                                p + side * 0.38 + Vector((0, 0, z + 0.14)), p - side * 0.38 + Vector((0, 0, z + 0.14))])
        for z in (1.4, 3.8, 6.9, 9.4):
            stud(b, "ein_bolt", out * r + Vector((0, 0, z)), out, 0.05)
    # The roof: a low cone with a hatch.
    b.lathe("ein_wall", [(r + 0.12, 12.08), (r + 0.12, 12.2), (2.66, 12.7), (0.9, 12.95), (0.0, 12.98)], n)
    b.box("ein_iron", (-0.6, -0.4, 12.85), (0.6, 0.4, 13.1))
    with b.within(builder.turn(200, 0, 0, 0)):
        ladder(b, 0.0, -r, 0.2, 12.2)
    with b.within(builder.turn(310, 0, 0, 0)):
        b.face("ein_dark", [(-0.55, -r - 0.02, 6.6), (0.55, -r - 0.02, 6.6), (0.55, -r - 0.02, 7.5), (-0.55, -r - 0.02, 7.5)])
        for a, c, e, f in ((-0.65, -0.55, 6.5, 7.6), (0.55, 0.65, 6.5, 7.6), (-0.55, 0.55, 7.5, 7.6), (-0.55, 0.55, 6.5, 6.6)):
            b.box("ein_iron", (a, -r - 0.1, e), (c, -r + 0.05, f))


@stands_for("굴뚝02", symmetric=True)
def stack(b):
    """The tall smokestack: about 3.4 across at the foot, 2.2 at 14, a flared lip at 16; iron hoops on it."""
    profile = [(1.75, 0.0), (1.65, 2.34), (1.58, 11.07), (1.06, 14.0), (1.08, 15.5), (1.37, 15.75), (1.37, 16.0), (1.16, 16.0), (1.1, 15.2)]
    b.lathe("ein_wall", profile, 16, caps=False)
    b.lathe("ein_dark", [(1.1, 15.2), (0.0, 15.2)], 16, caps=False)
    for z, r in ((0.3, 1.76), (2.34, 1.67), (5.2, 1.645), (8.1, 1.62), (11.07, 1.6), (13.9, 1.08)):
        tube(b, "ein_iron", [(0, 0, z - 0.08), (0, 0, z + 0.08)], r + 0.05, 16, caps=False)
    with b.within(builder.turn(180, 0, 0, 0)):
        ladder(b, 0.0, -1.62, 0.3, 14.0)


# --- steel -----------------------------------------------------------------------------------------------------------

@stands_for("철골구조물", symmetric=True)
def truss_box(b):
    """A box truss 13.3 long, 4 deep and 3 high: angle chords, posts and crossed braces on its sides and top."""
    b.tint = (1.12, 0.98, 0.92)  # the red-brown of the old paint
    x0, x1, y0, y1, h = -6.67, 6.67, -2.0, 2.0, 3.0
    bays = 3
    bar = 0.3
    for y in (y0 + bar / 2, y1 - bar / 2):
        lattice_panel(b, "ein_iron", (x0, y), (x1, y), h, bays, bar)
    for k in range(bays + 1):
        x = x0 + (x1 - x0) * k / bays
        x = min(max(x, x0 + bar / 2), x1 - bar / 2)
        for z in (bar / 2, h - bar / 2):
            b.beam("ein_iron", (x, y0 + bar, z), (x, y1 - bar, z), bar, bar)
    for k in range(bays):
        xa, xc = x0 + (x1 - x0) * k / bays, x0 + (x1 - x0) * (k + 1) / bays
        b.beam("ein_iron", (xa, y0 + bar, h - bar / 2), (xc, y1 - bar, h - bar / 2), bar * 0.6, bar * 0.6)
        b.beam("ein_iron", (xa, y1 - bar, h - bar / 2), (xc, y0 + bar, h - bar / 2), bar * 0.6, bar * 0.6)
    b.tint = 1.0


@stands_for("벤치01", symmetric=True)
def bench(b):
    """The park bench 3.2 long: cast-iron ends 1.88 high, a seat of five slats at 0.8, a sloping back of three.
    Everything inside the original's box, its ends 0.04 in from the old end boards."""
    x = 1.57
    for side in (-1, 1):
        sx = side * x
        # The end: a frame of flat iron with a curl, filled with nothing.
        for a, c, w in (((sx, -0.62, 0.0), (sx, -0.5, 0.86), 0.06), ((sx, 0.55, 0.0), (sx, 0.38, 0.86), 0.06),
                        ((sx, -0.6, 0.86), (sx, 0.35, 0.86), 0.06), ((sx, 0.35, 0.86), (sx, 0.62, 1.84), 0.06),
                        ((sx, -0.6, 0.86), (sx, -0.6, 1.12), 0.06)):
            b.beam("ein_iron", a, c, w, 0.06)
        b.box("ein_iron", (sx - 0.03, -0.66, 0.0), (sx + 0.03, -0.46, 0.05))
        b.box("ein_iron", (sx - 0.03, 0.38, 0.0), (sx + 0.03, 0.6, 0.05))
    saved = b.tint
    rng = seeded(b)
    for k in range(5):
        y0 = -0.56 + k * 0.175
        b.tint = rng.uniform(0.85, 1.1)
        b.box("ein_planks", (-x + 0.05, y0, 0.8), (x - 0.05, y0 + 0.15, 0.86))
    for k in range(3):
        t0, t1 = 0.15 + k * 0.28, 0.15 + k * 0.28 + 0.22
        y0, z0 = 0.35 + 0.27 * t0, 0.86 + 0.98 * t0
        y1, z1 = 0.35 + 0.27 * t1, 0.86 + 0.98 * t1
        b.tint = rng.uniform(0.85, 1.1)
        b.face("ein_planks", [(-x + 0.05, y0 - 0.02, z0), (x - 0.05, y0 - 0.02, z0), (x - 0.05, y1 - 0.02, z1), (-x + 0.05, y1 - 0.02, z1)],
               [(0, 0), (3, 0), (3, 0.2), (0, 0.2)])
        b.face("ein_planks", [(-x + 0.05, y1 + 0.03, z1), (x - 0.05, y1 + 0.03, z1), (x - 0.05, y0 + 0.03, z0), (-x + 0.05, y0 + 0.03, z0)],
               [(0, 0), (3, 0), (3, 0.2), (0, 0.2)])
    b.tint = saved
