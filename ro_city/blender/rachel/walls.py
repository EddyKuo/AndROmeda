"""Rachel's town wall and its towers: battered sandstone walls under a pale coping with rounded merlons, and
bottle-shaped octagonal towers under blue-grey onion domes.

Sizes are the originals' (originals.py describe and the corners of their faces):
- 마을외벽04 (117 in the town, 2 x 10 cells, along y) and 마을외벽06 (7, along x, with a gateway through it): the wall is 1.96 thick up to 2.0,
  leans in to 1.36 at 4.0 and stands straight to 6.0; a coping 1.68 thick to 6.36; on it two broad merlons (1.77 wide,
  centred 3.76 from the middle, shoulders at 7.2 and a knob to 7.87) and a small one in the middle (0.86 wide, 7.21).
- 마을외벽02 (31): an octagon 3.8 out to its corners up to 2.0, 3.45 at 4.96, 2.2 at 8.0, 1.73 from 10.94 to 13.15;
  a collar 2.05 out to 13.8; the onion dome out to 2.3 at 14.52 and to its point at 17.49; four slit windows on the
  slanting faces between 8.0 and 10.94.
"""
import math

from mathutils import Matrix

import builder
from prontera import kit  # noqa: F401  (the stone and lime materials and their bevels)

from . import PICTURES, R, stands_for

# The tower's own drawings, cut out of its pictures (take_pictures.py): the blue triangles over a band at the foot of
# the tower (rc_ow002) and the carved band under the dome (rc_ow004).
PICTURES.update({
    "rc_frieze": ("rc_ow002", 0.0, 0.74, 0.62, 0.90, 0, 1),
    "rc_band": ("rc_ow004", 0.0, 0.0, 1.0, 0.1, 0, 1),
})
builder.MATERIALS.update({"rc_frieze": (1, 0.9), "rc_band": (1, 0.9)})

# grade_rachel.py makes rc_wall (castle stone), rc_cap (lime) and rc_dome (stone) in the original pictures' colours
# (rc_ow001 the wall, rc_ow008 the coping, rc_ow007 the domes).
builder.MATERIALS.update({"rc_wall": (5, 1), "rc_cap": (4, 1), "rc_dome": (3, 0.6)})
builder.RELIEF.update({"rc_wall": 0.6})
builder.BEVEL.update({"rc_cap": 0.05})
builder.GRIME.update({"rc_wall": 0.35})

WALL_HALF = 5.0
BODY = [(0.98, 0.0), (0.98, 2.0), (0.68, 4.0), (0.68, 6.0)]  # (half thickness, height), foot to top
# The merlons are open keel arches: the outer line and the opening's, right halves from the foot (6.36) up.
OUTER = [(0.885, 6.36), (0.885, 6.85), (0.80, 7.15), (0.6, 7.42), (0.35, 7.62), (0.12, 7.78), (0.0, 7.87)]
INNER = [(0.5, 6.36), (0.5, 6.85), (0.42, 7.08), (0.26, 7.28), (0.0, 7.42)]


def _arch():
    """The arch's face in the x-z plane: up the outer line, down the inner one."""
    outer = OUTER + [(-x, z) for x, z in reversed(OUTER[:-1])]
    inner = [(-x, z) for x, z in INNER] + [(x, z) for x, z in reversed(INNER[:-1])]
    return outer[::-1] + inner[::-1]


# 마을외벽06 has a gateway through its middle: upright sides 1.6 from the middle up to 2.64, then a pointed arch through
# 1.13 at 3.77 to 4.24 at the top. (x, height of the opening's top) across it:
GATE = [(-1.6, 2.64), (-1.13, 3.77), (-0.6, 4.12), (0.0, 4.24), (0.6, 4.12), (1.13, 3.77), (1.6, 2.64)]


def _half_width(z):
    """How far the wall's face stands from its middle at height z."""
    for (w0, z0), (w1, z1) in zip(BODY, BODY[1:]):
        if z <= z1:
            return w0 + (w1 - w0) * (z - z0) / (z1 - z0)
    return BODY[-1][0]


def _strip(b, side, xa, xb, za, zb, z0, z1):
    """One slice of a face between x = xa and xb, from the bottom heights za, zb (left, right) up to z1, on the strip of
    BODY from z0 to z1; nothing where the bottom is above the strip."""
    pts = []
    for x, z in ((xa, max(za, z0)), (xb, max(zb, z0))):
        pts.append((x, min(z, z1)))
    if pts[0][1] >= z1 and pts[1][1] >= z1:
        return
    corners = [(pts[0][0], pts[0][1]), (pts[1][0], pts[1][1]), (xb, z1), (xa, z1)]
    out = []
    for x, z in corners:
        if out and abs(out[-1][0] - x) < 1e-6 and abs(out[-1][1] - z) < 1e-6:
            continue
        out.append((x, z))
    if len(out) > 2 and abs(out[0][0] - out[-1][0]) < 1e-6 and abs(out[0][1] - out[-1][1]) < 1e-6:
        out.pop()
    if len(out) < 3:
        return
    points = [(x, side * _half_width(z), z) for x, z in out]
    b.face("rc_wall", points if side < 0 else points[::-1])


def wall_run(b, half=WALL_HALF, gate=False):
    """A stretch of wall along x from -half to half, its faces to -y and +y; with a gateway through it if gate."""
    cuts = [(-half, 0.0)] + (GATE if gate else []) + [(half, 0.0)]
    for side in (-1, 1):
        for (w0, z0), (w1, z1) in zip(BODY, BODY[1:]):
            for (xa, za), (xb, zb) in zip(cuts, cuts[1:]):
                if gate and (xa, xb) in ((-half, -1.6), (1.6, half)):
                    za = zb = 0.0
                _strip(b, side, xa, xb, za, zb, z0, z1)
    if gate:
        # The sides of the gateway and its arched ceiling, through the wall.
        for x in (-1.6, 1.6):
            low, high = [(x, -_half_width(z), z) for z in (0.0, 2.0, 2.64)], [(x, _half_width(z), z) for z in (0.0, 2.0, 2.64)]
            outline = low + high[::-1]
            b.face("rc_wall", outline[::-1] if x < 0 else outline)
        for (xa, za), (xb, zb) in zip(GATE, GATE[1:]):
            wa, wb = _half_width(za), _half_width(zb)
            b.face("rc_wall", [(xa, -wa, za), (xb, -wb, zb), (xb, wb, zb), (xa, wa, za)])
    for end in (-1, 1):
        outline = [(end * half, -w, z) for w, z in BODY] + [(end * half, w, z) for w, z in reversed(BODY)]
        b.face("rc_wall", outline[::-1] if end > 0 else outline)
    b.box("rc_cap", (-half, -0.84, 6.0), (half, 0.84, 6.36))
    for x0, x1 in (((-half, -1.6), (1.6, half)) if gate else ((-half, half),)):
        b.box("rc_cap", (x0, -1.0, 0.0), (x1, 1.0, 0.32))  # the plinth
    for x in (-3.76, 0.0, 3.76):
        with b.within(Matrix.Translation((x, 0, 0))):
            b.extrude("rc_cap", _arch(), 1.5)


@stands_for(R + "마을외벽06.rsm", symmetric=True)
def wall_with_gate(b):
    wall_run(b, gate=True)


@stands_for(R + "마을외벽04.rsm", symmetric=True)
def wall_along_y(b):
    with b.within(builder.turn(90)):
        wall_run(b)


TOWER = [(3.72, 0.32), (3.72, 2.0), (3.45, 4.96), (2.2, 8.0), (1.73, 10.94), (1.73, 13.15)]
DOME = [(2.05, 13.8), (2.24, 14.2), (2.3, 14.52), (2.22, 14.85), (1.92, 15.15), (1.5, 15.55), (1.01, 15.92),
        (0.62, 16.33), (0.3, 16.79), (0.13, 17.15), (0.0, 17.49)]


@stands_for(R + "마을외벽02.rsm", symmetric=True)
def wall_tower(b):
    start = math.radians(22.5)
    b.lathe("rc_wall", TOWER, 8, start=start, wraps=5, caps=False)
    b.lathe("rc_cap", [(3.8, 0.0), (3.8, 0.32), (3.72, 0.32)], 8, start=start, caps=False)  # the plinth
    # The frieze of blue triangles round the foot, as drawn on the original, one copy to a face.
    for k in range(8):
        a0, a1 = start + 2 * math.pi * k / 8, start + 2 * math.pi * (k + 1) / 8
        r = 3.735
        b.face("rc_frieze", [(r * math.cos(a0), r * math.sin(a0), 1.27), (r * math.cos(a1), r * math.sin(a1), 1.27),
                             (r * math.cos(a1), r * math.sin(a1), 2.0), (r * math.cos(a0), r * math.sin(a0), 2.0)],
               [(0, 0), (1, 0), (1, 1), (0, 1)])
    b.lathe("rc_cap", [(3.72, 2.0), (3.77, 2.0), (3.77, 2.18), (3.68, 2.18)], 8, start=start, caps=False)  # the band
    b.lathe("rc_cap", [(1.6, 13.11), (2.05, 13.11), (2.05, 13.15)], 8, caps=False)
    for k in range(8):  # the carved band under the dome, round the collar
        a0, a1 = 2 * math.pi * k / 8, 2 * math.pi * (k + 1) / 8
        b.face("rc_band", [(2.05 * math.cos(a0), 2.05 * math.sin(a0), 13.15), (2.05 * math.cos(a1), 2.05 * math.sin(a1), 13.15),
                           (2.05 * math.cos(a1), 2.05 * math.sin(a1), 13.8), (2.05 * math.cos(a0), 2.05 * math.sin(a0), 13.8)],
               [(0.25 * k, 0), (0.25 * k + 0.25, 0), (0.25 * k + 0.25, 1), (0.25 * k, 1)])
    b.lathe("rc_cap", [(2.05, 13.78), (1.9, 13.8)], 8, caps=False)
    b.lathe("rc_cap", [(2.0, 13.6), (2.12, 13.6), (2.12, 13.85), (2.0, 13.85)], 16, caps=False)  # the rim under the dome
    b.lathe("rc_dome", DOME, 16, wraps=4, caps=False)
    b.lathe("rc_cap", [(0.08, 17.3), (0.11, 17.6), (0.0, 17.85)], 8, caps=False)  # the point
    # Ribs down the dome, as the drawn lines of the original.
    for k in range(8):
        a = 2 * math.pi * k / 8
        c, s = math.cos(a), math.sin(a)
        path = [(c * r * 1.012, s * r * 1.012, z) for r, z in DOME[1:-1]]
        b.sweep("rc_cap", path, [(-0.035, 0, 0), (0, 0.03, 0.5), (0.035, 0, 1)], caps=False)
    # Slit windows on the four slanting faces between 8.0 and 10.94.
    for k in range(4):
        a = math.radians(45 + 90 * k)
        ap0, ap1 = 2.2 * math.cos(start), 1.73 * math.cos(start)  # the face's distance from the axis at 8.0 and 10.94
        for z0, z1 in ((8.35, 10.55),):
            t0, t1 = (z0 - 8.0) / 2.94, (z1 - 8.0) / 2.94
            r0, r1 = ap0 + (ap1 - ap0) * t0 + 0.02, ap0 + (ap1 - ap0) * t1 + 0.02
            out, side = (math.cos(a), math.sin(a)), (-math.sin(a), math.cos(a))
            w = 0.22
            pts = [(out[0] * r0 - side[0] * w, out[1] * r0 - side[1] * w, z0), (out[0] * r0 + side[0] * w, out[1] * r0 + side[1] * w, z0),
                   (out[0] * r1 + side[0] * w, out[1] * r1 + side[1] * w, z1 - 0.2), (out[0] * r1, out[1] * r1, z1),
                   (out[0] * r1 - side[0] * w, out[1] * r1 - side[1] * w, z1 - 0.2)]
            b.face("dark", pts)
            sill = 0.07
            b.face("rc_cap", [(out[0] * (r0 + sill) - side[0] * (w + 0.08), out[1] * (r0 + sill) - side[1] * (w + 0.08), z0),
                              (out[0] * (r0 + sill) + side[0] * (w + 0.08), out[1] * (r0 + sill) + side[1] * (w + 0.08), z0),
                              (out[0] * (r0 + 0.01) + side[0] * (w + 0.08), out[1] * (r0 + 0.01) + side[1] * (w + 0.08), z0 + 0.1),
                              (out[0] * (r0 + 0.01) - side[0] * (w + 0.08), out[1] * (r0 + 0.01) - side[1] * (w + 0.08), z0 + 0.1)])
