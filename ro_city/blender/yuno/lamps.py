"""Yuno's street lamp: a stone pier, a leaning stone shaft with three spurs, a square glass lantern at its end and a
brass crescent moon round it (유노_가로등).

The original (sagelamp_01, sagelamp_02): the pier and shaft in x -0.6..0.6, y -1.4..2.3 up to 6.2; the lantern in
y -2.3..-1.4 from 5.1 to 7.2 with a spike under it and a finial over it; the spurs on the shaft's back at
y 2.2, 1.2, 0.5; the crescent upright in the plane x = 0, y -2.6..-0.2, 4.6..7.8. Its two small swinging pieces are
left out. The lantern's panes are the original's own picture (grade_yuno.py's lattice_yuno_lamp): named
"lattice_..._lamp", they burn as a glass lamp at night (city.cpp).
"""
from mathutils import Vector

from prontera.kit import drum

from . import look  # noqa: F401
from . import stands_for


def wedge(b, mat, front, back, x):
    """A block x either side of the plane x = 0 between a front edge ((y, z), (y, z)) and a back edge."""
    (y0, z0), (y3, z3) = front
    (y1, z1), (y2, z2) = back
    b.face(mat, [(-x, y0, z0), (x, y0, z0), (x, y3, z3), (-x, y3, z3)])
    b.face(mat, [(x, y1, z1), (-x, y1, z1), (-x, y2, z2), (x, y2, z2)])
    b.face(mat, [(-x, y3, z3), (x, y3, z3), (x, y2, z2), (-x, y2, z2)])
    b.face(mat, [(x, y0, z0), (x, y1, z1), (x, y2, z2), (x, y3, z3)])
    b.face(mat, [(-x, y3, z3), (-x, y2, z2), (-x, y1, z1), (-x, y0, z0)])


def shaft(b, path, widths):
    """A square stone shaft along (y, z) points in the plane x = 0, as thick as `widths` at them."""
    points = [Vector((0, y, z)) for y, z in path]
    rings = []
    for i, (p, w) in enumerate(zip(points, widths)):
        way = (points[min(i + 1, len(points) - 1)] - points[max(i - 1, 0)]).normalized()
        side = Vector((0, -way.z, way.y))  # in the y-z plane, square to the shaft
        h = w / 2
        rings.append([p + Vector((x, 0, 0)) + side * s for x, s in ((-h, -h), (h, -h), (h, h), (-h, h))])
    for low, high in zip(rings, rings[1:]):
        for i in range(4):
            j = (i + 1) % 4
            b.face("yuno_ashlar", [high[i], high[j], low[j], low[i]])
    b.face("yuno_ashlar", rings[-1][::-1])


def spur(b, y, z, size, out):
    """A small stone fin on the shaft's back, pointing `out` (y, z)."""
    base = Vector((0, y, z))
    tip = base + Vector((0, *out)).normalized() * size * 1.1
    h = size * 0.22
    foot = [base + Vector(v) for v in ((-h, -0.15, -0.1), (h, -0.15, -0.1), (h, 0.15, -0.25), (-h, 0.15, -0.25))]
    for i in range(4):
        b.face("yuno_ashlar", [foot[i], foot[(i + 1) % 4], tip])


@stands_for("유노_가로등", symmetric=True)
def moon_lamp(b):
    # The pier, as the original's: narrower at the foot, 1.2 by 1.2 from 0.74 up to 3.2, a band and a sloping top.
    b.box("yuno_ashlar", (-0.42, 1.25, -0.3), (0.42, 2.05, 0.3))
    wedge(b, "yuno_ashlar", ((1.25, 0.3), (1.04, 0.74)), ((2.05, 0.3), (2.26, 0.74)), 0.5)
    b.box("yuno_stone", (-0.6, 1.04, 0.74), (0.6, 2.26, 2.95), top=False, bottom=False)
    b.box("yuno_ashlar", (-0.64, 1.0, 2.95), (0.64, 2.3, 3.12), bottom=True)
    wedge(b, "yuno_ashlar", ((1.04, 3.12), (1.04, 3.24)), ((2.26, 3.12), (2.26, 3.6)), 0.6)
    # The shaft rises from the pier and bends forward over to the lantern, three spurs on its back.
    shaft(b, [(1.6, 3.3), (1.85, 4.2), (1.55, 5.0), (0.85, 5.85), (-0.1, 6.5), (-1.0, 6.85), (-1.5, 6.9)],
          [0.5, 0.45, 0.41, 0.36, 0.32, 0.28, 0.26])
    for y, z, size, out in ((1.85, 4.55, 0.5, (1, 0.5)), (1.05, 5.75, 0.42, (0.8, 0.9)), (0.15, 6.55, 0.36, (0.4, 1))):
        spur(b, y, z, size, out)
    # The lantern: four panes of the original's glass widening upwards, an iron frame, a cap and a spike.
    y, z0, z1 = -1.85, 5.15, 6.75
    drum(b, "yuno_iron", 4, [(0.2, z0 - 0.1), (0.36, z0 - 0.02), (0.36, z0 + 0.06)], 0, y)
    square = [(-1, -1), (1, -1), (1, 1), (-1, 1)]
    for i in range(4):
        (ax, ay), (cx, cy) = square[i], square[(i + 1) % 4]
        low = [(ax * 0.3, y + ay * 0.3, z0 + 0.06), (cx * 0.3, y + cy * 0.3, z0 + 0.06)]
        high = [(cx * 0.4, y + cy * 0.4, z1), (ax * 0.4, y + ay * 0.4, z1)]
        b.quad("lattice_yuno_lamp", *low, *high)
        b.beam("yuno_iron", (ax * 0.31, y + ay * 0.31, z0), (ax * 0.41, y + ay * 0.41, z1), 0.06, 0.06)
    b.box("flame", (-0.07, y - 0.07, z0 + 0.15), (0.07, y + 0.07, z0 + 0.8))
    drum(b, "yuno_iron", 4, [(0.4, z1 - 0.03), (0.52, z1 + 0.04), (0.52, z1 + 0.13), (0.3, z1 + 0.32), (0.08, z1 + 0.42)], 0, y)
    b.lathe("yuno_brass", [(0.05, z1 + 0.4), (0.09, z1 + 0.5), (0.04, z1 + 0.62), (0.0, z1 + 0.85)], 6, 0, y, False)
    b.lathe("yuno_brass", [(0.0, z0 - 0.6), (0.07, z0 - 0.3), (0.12, z0 - 0.18), (0.16, z0 - 0.1)], 6, 0, y, False)
    # The crescent behind it, both faces.
    b.quad("yuno_moon", (0.02, -0.2, 4.6), (0.02, -2.6, 4.6), (0.02, -2.6, 7.8), (0.02, -0.2, 7.8), u=(1, 0))
    b.quad("yuno_moon", (-0.02, -2.6, 4.6), (-0.02, -0.2, 4.6), (-0.02, -0.2, 7.8), (-0.02, -2.6, 7.8))
