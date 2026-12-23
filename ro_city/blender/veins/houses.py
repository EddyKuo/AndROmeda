"""Veins' small houses: the plaster and sandstone boxes (민가박스02, 민가박스01), the domed house (민가돔) and the
dome with a vaulted hall (민가01).

Measures are the originals' (originals.py describe); where a window was painted on the original's picture
(des_min500, des_min03, des_min01) it is a real opening here, in the same place.
"""
import math

from mathutils import Matrix, Vector

import builder
from builder import turn

from . import stands_for
from .look import tone

LIT = "lattice_ven_room"  # a window lit by night
DARK = "dark"


def out_face(b, mat, points, toward, uvs=None):
    """A face that looks along `toward` (in the frame in use), whichever way its corners were given."""
    v = [Vector(p) for p in points]
    normal = Vector()
    for i in range(len(v)):  # Newell's normal: right for any flat polygon
        p, q = v[i], v[(i + 1) % len(v)]
        normal += Vector(((p.y - q.y) * (p.z + q.z), (p.z - q.z) * (p.x + q.x), (p.x - q.x) * (p.y + q.y)))
    if normal.dot(Vector(toward)) < 0:
        points = points[::-1]
        uvs = uvs[::-1] if uvs else uvs
    b.face(mat, points, uvs)


# --- walls with openings -------------------------------------------------------

def opening(a, c, low, high, cut):
    """The outline of an opening from its left foot round its head to its right foot; cut: the upper corners cut off
    (the plaster boxes' windows)."""
    head = [(a, high - cut), (a + cut, high), (c - cut, high), (c, high - cut)] if cut else [(a, high), (c, high)]
    return [(a, low), *head, (c, low)]


def reveal(b, mat, rim, deep, back, middle):
    """The sides of an opening going `deep` into a wall that faces -y, a little darker, and what closes it there."""
    with tone(b, 0.68):
        for (p, pz), (q, qz) in zip(rim, rim[1:] + rim[:1]):
            m = Vector(((p + q) / 2, 0, (pz + qz) / 2))
            out_face(b, mat, [(p, 0, pz), (q, 0, qz), (q, deep, qz), (p, deep, pz)], Vector((middle[0], 0, middle[1])) - m)
    low = min(z for _, z in rim)
    a = min(x for x, _ in rim)
    out_face(b, back, [(p, deep, pz) for p, pz in rim], (0, -1, 0), [(p - a, pz - low) for p, pz in rim])


def wall(b, mat, x0, x1, z0, z1, holes=(), deep=0.4, back=DARK):
    """A wall facing -y on y = 0 with openings (from x, to x, sill, head, corner cut), each `deep` into the wall."""
    at = x0
    for a, c, low, high, cut in sorted(holes):
        rim = opening(a, c, low, high, cut)
        if a > at + 1e-4:
            b.face(mat, [(at, 0, z0), (a, 0, z0), (a, 0, z1), (at, 0, z1)])
        if low > z0 + 1e-4:
            b.face(mat, [(a, 0, z0), (c, 0, z0), (c, 0, low), (a, 0, low)])
        head = rim[1:-1]
        for (p, pz), (q, qz) in zip(head, head[1:]):
            out_face(b, mat, [(p, 0, pz), (q, 0, qz), (q, 0, z1), (p, 0, z1)], (0, -1, 0))
        reveal(b, mat, rim, deep, back, ((a + c) / 2, (low + high) / 2))
        at = c
    if x1 > at + 1e-4:
        b.face(mat, [(at, 0, z0), (x1, 0, z0), (x1, 0, z1), (at, 0, z1)])


def box_body(b, mat, half, high, faces, lit=(), lip=0.24):
    """A square house `half` cells from its middle to each wall: its walls (faces: angle -> openings, lit: the angles
    whose windows burn by night), its upright corners worn round, and a flat roof behind a low parapet that stands
    no further out than the walls."""
    cut = 0.14
    for angle in (0, 90, 180, 270):
        with b.within(turn(angle) @ Matrix.Translation((0, -half, 0))):
            wall(b, mat, -half + cut, half - cut, 0.0, high, faces.get(angle, ()), back=LIT if angle in lit else DARK)
            with tone(b, 1.07):  # the worn corner
                out_face(b, mat, [(half - cut, 0, 0), (half, cut, 0), (half, cut, high), (half - cut, 0, high)], (1, -1, 0))
    outer = [(-half + cut, -half), (half - cut, -half), (half, -half + cut), (half, half - cut),
             (half - cut, half), (-half + cut, half), (-half, half - cut), (-half, -half + cut)]
    inner_r = half - 0.32
    inner = [(max(-inner_r, min(inner_r, x)), max(-inner_r, min(inner_r, y))) for x, y in outer]
    top, roof = high + lip, high + 0.12  # the roof is walked on: at the original's top
    for i in range(8):
        j = (i + 1) % 8
        (ax, ay), (cx, cy) = outer[i], outer[j]
        (px, py), (qx, qy) = inner[i], inner[j]
        mid = Vector(((ax + cx) / 2, (ay + cy) / 2, 0))
        out_face(b, mat, [(ax, ay, high), (cx, cy, high), (cx, cy, top), (ax, ay, top)], mid)
        if (px, py) != (qx, qy):
            with tone(b, 0.88):
                out_face(b, mat, [(px, py, roof), (qx, qy, roof), (qx, qy, top), (px, py, top)], -mid)
        with tone(b, 1.1):
            corners = [(ax, ay, top), (cx, cy, top), (qx, qy, top), (px, py, top)] if (px, py) != (qx, qy) else [(ax, ay, top), (cx, cy, top), (px, py, top)]
            out_face(b, mat, corners, (0, 0, 1))
    with tone(b, 0.84):
        out_face(b, mat, [(-inner_r, -inner_r, roof), (inner_r, -inner_r, roof), (inner_r, inner_r, roof), (-inner_r, inner_r, roof)], (0, 0, 1))


def sills(b, mat, holes, out=0.1):
    """A ledge under each window, standing out a little; the windows are all above a walker's head."""
    for a, c, low, high, cut in holes:
        with tone(b, 0.94):
            b.box(mat, (a - 0.1, -out, low - 0.14), (c + 0.1, 0.02, low), bottom=True)


# --- 민가박스01, 민가박스02: the boxes -----------------------------------------------

# Where the original's picture (des_min500) shows the windows: east and west walls, seen from outside, left to right.
SAND_HOLES = [(-2.08, -0.92, 3.65, 4.71, 0.0), (0.80, 1.97, 3.65, 4.71, 0.0)]
PLASTER_HOLES = [(-2.14, -0.53, 3.10, 5.04, 0.32), (0.13, 1.40, 3.10, 4.70, 0.26)]


def box_house(b, mat, holes):
    half, high = 2.97, 5.9  # the roof at 6.0, as the original's, which people walk on
    box_body(b, mat, half, high, {90: holes, 270: holes}, lit=(90,))
    for angle in (90, 270):
        with b.within(turn(angle) @ Matrix.Translation((0, -half, 0))):
            sills(b, mat, holes)


@stands_for("민가박스01")
def sandstone_box(b):
    """A cube of yellow sandstone blocks, two square windows high on the east and west walls."""
    box_house(b, "ven_sand", SAND_HOLES)


@stands_for("민가박스02")
def plaster_box(b):
    """A cube of white lime plaster, two windows with cut corners high on the east and west walls."""
    box_house(b, "ven_plaster", PLASTER_HOLES)


# --- the domes -------------------------------------------------------------------

# The dome over an octagon 5.6 cells from its middle to each side, squat: 5.3 across at 3.5 high, 3.0 at 5.7, its crown
# at 6.6 (민가돔, des_min05). Round here, and inside the original's octagon everywhere, else it blocks cells the
# original leaves free (check_city).
DOME = [(5.5, 0.0), (5.5, 0.35), (5.44, 1.4), (5.28, 2.5), (4.9, 3.5), (4.3, 4.45), (3.6, 5.2), (2.6, 5.85),
        (1.4, 6.3), (0.0, 6.55)]
SIDES = 24
# The porch is a hood over a recess in the dome, open at the front, where walkers may stand (the original's walk map
# has them there): from its door ALONG_DOOR from the dome's middle out to its front ALONG_FRONT, HALF wide each way.
ALONG_DOOR, ALONG_FRONT, HALF, RECESS_TOP = 3.0, 5.6, 1.5, 2.5


def dome_radius(z):
    for (r0, z0), (r1, z1) in zip(DOME, DOME[1:]):
        if z0 <= z <= z1:
            return r0 + (r1 - r0) * (z - z0) / max(z1 - z0, 1e-6)
    return 0.0


def dome_height(r):
    for (r0, z0), (r1, z1) in zip(DOME, DOME[1:]):
        if r1 <= r <= r0:
            return z0 + (z1 - z0) * (r0 - r) / max(r0 - r1, 1e-6)
    return 0.0


def dome_shell(b, toward):
    """The dome turned round its middle, its lower band (up to RECESS_TOP) open where the porch's recess cuts in:
    `toward`, the porch's angle from east, in degrees."""
    low = [p for p in DOME if p[1] <= RECESS_TOP + 1e-6]
    high = [p for p in DOME if p[1] >= RECESS_TOP - 1e-6]
    b.lathe("ven_dome", high, SIDES, caps=False, start=math.radians(toward))
    size = builder.MATERIALS.get("ven_dome", (1, 1))[0]
    run = 0.0
    n = SIDES - 2
    for (r0, z0), (r1, z1) in zip(low, low[1:]):
        e0, e1 = math.asin(HALF / r0), math.asin(HALF / r1)
        step = math.hypot(r1 - r0, z1 - z0) / size
        for i in range(n):
            angles = []
            for e, r in ((e0, r0), (e1, r1)):
                t0 = e + (2 * math.pi - 2 * e) * i / n
                t1 = e + (2 * math.pi - 2 * e) * (i + 1) / n
                angles.append((t0, t1, r))
            (a0, a1, _), (c0, c1, _) = angles
            base = math.radians(toward)
            points = [(r0 * math.cos(base + a0), r0 * math.sin(base + a0), z0), (r0 * math.cos(base + a1), r0 * math.sin(base + a1), z0),
                      (r1 * math.cos(base + c1), r1 * math.sin(base + c1), z1), (r1 * math.cos(base + c0), r1 * math.sin(base + c0), z1)]
            b.face("ven_dome", points, [(i / n, run), ((i + 1) / n, run), ((i + 1) / n, run + step), (i / n, run + step)])
        run += step


def porthole(b, angle, z, r=0.56, lit=False):
    """A round window in the dome, crossed by two iron bars, in a thick plaster rim (des_min03 shows them)."""
    at = Vector((math.cos(math.radians(angle)), math.sin(math.radians(angle)), 0)) * (dome_radius(z) - 0.05)
    with b.within(turn(angle + 90, at.x, at.y)):  # local -y looks out of the dome
        n = 12
        ring = [(math.cos(2 * math.pi * k / n), math.sin(2 * math.pi * k / n)) for k in range(n + 1)]
        for (c0, s0), (c1, s1) in zip(ring, ring[1:]):
            m = Vector(((c0 + c1) / 2, 0, (s0 + s1) / 2))
            with tone(b, 1.06):
                out_face(b, "ven_dome", [(c0 * r, -0.14, z + s0 * r), (c1 * r, -0.14, z + s1 * r),
                                         (c1 * (r + 0.17), 0.02, z + s1 * (r + 0.17)), (c0 * (r + 0.17), 0.02, z + s0 * (r + 0.17))],
                         m + Vector((0, -1.2, 0)))
            with tone(b, 0.6):
                out_face(b, "ven_dome", [(c0 * r, -0.14, z + s0 * r), (c1 * r, -0.14, z + s1 * r), (c1 * r, -0.09, z + s1 * r),
                                         (c0 * r, -0.09, z + s0 * r)], -m)
        # The pane stands just out of the dome's skin (the dome is not cut), so that it shows.
        out_face(b, LIT if lit else DARK, [(c * r, -0.09, z + s * r) for c, s in ring[:-1]], (0, -1, 0),
                 [(0.5 + c * 0.5, 0.5 + s * 0.5) for c, s in ring[:-1]])
        for k in (-1, 1):  # the cross of bars
            d = Vector((math.cos(math.radians(45 * k)), 0, math.sin(math.radians(45 * k)))) * r
            b.beam("ven_iron", Vector((0, -0.12, z)) - d, Vector((0, -0.12, z)) + d, 0.05, 0.05)


def pot(b, x, y, z):
    """The chimney: a six-sided pot of blue-green glaze, wider at its lip, its mouth dark (des_min04)."""
    with b.within(Matrix.Translation((x, y, 0))):
        b.lathe("ven_dome", [(0.9, z - 0.5), (0.9, z + 0.12), (0.7, z + 0.16)], 6, caps=False)
        b.lathe("ven_glaze", [(0.7, z + 0.05), (0.86, z + 0.75), (0.84, z + 1.45), (0.92, z + 2.05), (1.06, z + 2.45), (0.96, z + 2.55)],
                6, caps=False)
        b.lathe("dark", [(0.96, z + 2.55), (0.0, z + 2.25)], 6, caps=False)  # not a window: it stays dark by night


def dome(b, cx, cy, holes, toward=-45):
    with b.within(Matrix.Translation((cx, cy, 0))):
        dome_shell(b, toward)
        for angle, z, lit in holes:
            porthole(b, angle, z, lit=lit)
        pot(b, 0.05, 2.55, dome_height(2.55))


def porch(b, cx, cy, angle):
    """The domes' doorway: a vaulted hood over a recess in the dome, open at the front, its arched door dark at the
    back, a block of plaster on each side of the opening (민가돔's des_min02 parts). angle: where it looks, from east.
    In the porch's frame the hood looks to -y; the door is ALONG_DOOR from the dome's middle, the front ALONG_FRONT."""
    w, near, far, eave, rise = HALF, -ALONG_DOOR, -ALONG_FRONT, 3.3, 0.8
    door, spring = 0.62, 1.9
    xs = sorted({-w, w} | {round(w * math.cos(math.pi - math.pi * k / 8), 5) for k in range(9)})
    ds = sorted({round(door * math.cos(math.pi - math.pi * k / 6), 5) for k in range(7)} | {-w, w})

    def top(x):
        return eave + rise * math.sqrt(max(0.0, 1 - (x / w) ** 2))

    def head(x):
        return spring + math.sqrt(max(0.0, door * door - x * x))
    side = math.sqrt(DOME[0][0] ** 2 - w * w)  # where the side walls meet the dome's foot
    with b.within(Matrix.Translation((cx, cy, 0)) @ turn(angle + 90)):
        # The back wall with its door, and the recess's ceiling under the dome.
        with b.within(Matrix.Translation((0, near, 0))):
            for p, q in zip(ds, ds[1:]):
                inside = abs((p + q) / 2) < door
                lo_p, lo_q = (head(p), head(q)) if inside else (0.0, 0.0)
                out_face(b, "ven_dome", [(p, 0, lo_p), (q, 0, lo_q), (q, 0, RECESS_TOP + 0.4), (p, 0, RECESS_TOP + 0.4)], (0, -1, 0))
            rim = [(-door, 0.0)] + [(x, head(x)) for x in ds if abs(x) <= door + 1e-6] + [(door, 0.0)]
            out_face(b, DARK, [(x, -0.01, z) for x, z in rim], (0, -1, 0))
        with tone(b, 0.75):
            for s in (-1, 1):  # the recess's sides, inside the dome
                out_face(b, "ven_dome", [(s * w, near, 0.0), (s * w, -side, 0.0), (s * w, -side, top(s * w)), (s * w, near, top(s * w))], (-s, 0, 0))
        # The hood: its sides from the dome out to the front, its vault, and the face over the opening.
        for s in (-1, 1):
            out_face(b, "ven_dome", [(s * w, -side + 0.3, 0.0), (s * w, far, 0.0), (s * w, far, eave), (s * w, -side + 0.3, eave)], (s, 0, 0))
        for p, q in zip(xs, xs[1:]):
            out_face(b, "ven_dome", [(p, far, top(p)), (q, far, top(q)), (q, near, top(q)), (p, near, top(p))], (0, 0, 1))
            with tone(b, 0.6):
                out_face(b, "ven_dome", [(p, far, top(p) - 0.25), (q, far, top(q) - 0.25), (q, near, top(q) - 0.25), (p, near, top(p) - 0.25)], (0, 0, -1))
            out_face(b, "ven_dome", [(p, far, top(p) - 0.25), (q, far, top(q) - 0.25), (q, far, top(q)), (p, far, top(p))], (0, -1, 0))
        for s in (-1, 1):  # the blocks on each side of the opening
            with tone(b, 0.97):
                b.box("ven_dome", (s * 1.55 - 0.25, far - 0.7, 0.0), (s * 1.55 + 0.25, far - 0.05, 1.5))


# Portholes: (angle from east, height, lit by night). Three on the south side, one on the north and one on the west,
# as the original's des_min03 and des_min01 show them; the porch looks south-east.
DOME_HOLES = [(222, 2.0, True), (252, 2.3, False), (282, 1.9, True), (95, 2.2, False), (165, 2.1, True)]


@stands_for("민가돔")
def domed_house(b):
    """A squat plaster dome with round windows, a glazed chimney pot on top and a small porch to the south-east."""
    cx, cy = -0.4, 0.3
    dome(b, cx, cy, DOME_HOLES)
    porch(b, cx, cy, -45)


# --- 민가01: a dome and a vaulted hall ---------------------------------------------

# The hall's cross-section, south to north (y, z): it leans in to a flat top 5 high (des_min06, des_min05).
VAULT = [(-3.2, 0.0), (-3.12, 1.0), (-2.9, 2.0), (-2.5, 3.0), (-1.85, 4.0), (-1.0, 4.75), (-0.6, 4.95), (1.3, 4.95),
         (1.75, 4.75), (2.65, 4.0), (3.3, 3.0), (3.7, 2.0), (3.92, 1.0), (4.0, 0.0)]


def skylight(b, x, y):
    """A six-sided tank on the roof under pale blue glass (des_min07)."""
    with b.within(Matrix.Translation((x, y, 0))):
        b.lathe("ven_dome", [(1.22, 4.8), (1.22, 5.85), (1.06, 5.85)], 6, caps=False)
        with tone(b, 0.7):
            b.lathe("ven_dome", [(1.06, 5.85), (1.06, 5.6)], 6, caps=False)
        b.lathe("ven_glass", [(1.06, 5.6), (0.0, 5.66)], 6, caps=False)


def awning(b, x0, x1):
    """The cloth on two poles along the south wall, over a counter window (des_min08, des_min02)."""
    y_wall, y_out, z_wall, z_out = -2.45, -4.9, 4.2, 3.6
    n = 5
    for k in range(n):
        a, c = x0 + (x1 - x0) * k / n, x0 + (x1 - x0) * (k + 1) / n
        uv = [(k / n, 0), ((k + 1) / n, 0), ((k + 1) / n, 1), (k / n, 1)]
        out_face(b, "ven_canvas", [(a, y_out, z_out), (c, y_out, z_out), (c, y_wall, z_wall), (a, y_wall, z_wall)], (0, -0.2, 1), uv)
        out_face(b, "ven_canvas", [(a, y_out, z_out), (c, y_out, z_out), (c, y_wall, z_wall), (a, y_wall, z_wall)], (0, 0.2, -1), uv)
        out_face(b, "ven_canvas", [(a, y_out, z_out - 0.35), (c, y_out, z_out - 0.35), (c, y_out, z_out), (a, y_out, z_out)], (0, -1, 0))
    for x in (-8.8, -3.25):  # the original's poles (des_min08)
        b.box("ven_wood", (x - 0.1, y_out - 0.1, 0.0), (x + 0.1, y_out + 0.1, z_out + 0.1))


@stands_for("민가01")
def dome_and_hall(b):
    """The dome of 민가돔 on the east, joined to a long vaulted hall on the west with two skylights on its flat top,
    an arched door at its west end and an awning over the counter on its south side."""
    dome(b, 3.1, 0.3, [(240, 2.0, True), (270, 2.3, False), (60, 2.2, True), (95, 2.0, False)])
    porch(b, 3.1, 0.3, -45)
    x0, x1 = -8.4, 0.6  # the west end wall stands at -8.4 (des_min08); walkers pass in front of it
    for (y0, z0), (y1, z1) in zip(VAULT, VAULT[1:]):
        out_face(b, "ven_dome", [(x0, y0, z0), (x1, y0, z0), (x1, y1, z1), (x0, y1, z1)], (0, (y0 + y1) / 2 - 0.4, (z0 + z1) / 2 + 0.5))
    out_face(b, "ven_dome", [(x0, y, z) for y, z in VAULT], (-1, 0, 0))
    # The west door: a dark arched opening in a darker frame, standing a hair out of the end wall.
    with b.within(turn(270, x0, 0.4)):
        with tone(b, 0.62):
            b.box("ven_dome", (-0.85, -0.06, 0.0), (0.85, 0.0, 2.7))
        out_face(b, DARK, [(-0.62, -0.08, 0.0), (0.62, -0.08, 0.0), (0.62, -0.08, 2.1)] +
                 [(0.62 * math.cos(math.pi * k / 6), -0.08, 2.1 + 0.45 * math.sin(math.pi * k / 6)) for k in range(1, 6)] +
                 [(-0.62, -0.08, 2.1)], (0, -1, 0))
    # The counter window under the awning.
    with b.within(Matrix.Translation((0, -3.1, 0))):
        out_face(b, LIT, [(-8.0, -0.02, 1.15), (-5.5, -0.02, 1.15), (-5.5, -0.02, 2.25), (-8.0, -0.02, 2.25)], (0, -1, 0),
                 [(0, 0), (1, 0), (1, 1), (0, 1)])
        with tone(b, 0.9):
            b.box("ven_dome", (-8.15, -0.35, 0.95), (-5.35, 0.1, 1.15))
    awning(b, -9.1, -3.0)
    skylight(b, -6.75, 0.3)
    skylight(b, -2.8, 0.3)
