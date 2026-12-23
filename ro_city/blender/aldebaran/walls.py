"""The town wall: arched stretches of wall under scale roofs, the hexagonal towers in it, and the four gates.

Each model keeps the original's outline (originals.py describe): the same corners, heights and roof lines.
"""
import math

from mathutils import Vector

from . import stands_for
from .kit import (arch_frame, curved_slope, medallion, oriented, prism, pyramid, rib, ring_band, rng_for, slope, toned, hex_ring,
                  grown)

# The stretch of wall (알데바란입구담01): its wall top and ridge from the high end (-x) to the low end (+x).
WALL_X = (-2.57, -0.86, 0.86, 2.57)
WALL_TOP = (4.84, 4.57, 3.91, 2.53)
WALL_RIDGE = (6.65, 6.34, 5.65, 4.23)
WALL_FACE, WALL_RIDGE_Y = 1.18, 0.22


def top_at(x, heights=WALL_TOP):
    for (x0, z0), (x1, z1) in zip(zip(WALL_X, heights), zip(WALL_X[1:], heights[1:])):
        if x <= x1 + 1e-6:
            return z0 + (z1 - z0) * (x - x0) / (x1 - x0)
    return heights[-1]


@stands_for("알데바란입구담01")
def wall_stretch(b):
    """Half of an arch of wall between two towers: plinth, string course, three blind arches, a roundel at the high end,
    a sage band under the eave, and a steep roof of fish-scale slates that falls from the high end to the tower."""
    rng = rng_for(b, "wall")
    x0, x1 = WALL_X[0], WALL_X[-1]
    # The plinth and string course reach the original's face; the wall above stands back, so that nothing comes out
    # into the cells people walk in (check_city).
    toned(b, 0.86, lambda: b.box("ald_stone", (x0, -WALL_FACE + 0.06, 0), (x1, WALL_FACE - 0.06, 0.72)))
    b.box("ald_trim", (x0, -WALL_FACE, 0.72), (x1, WALL_FACE, 0.92), bottom=True)
    band = 0.42
    for s in (1, -1):
        y = -(WALL_FACE - 0.16) * s
        out = (0, -s, 0)
        # The wall face from the string course up to the eave band.
        line = [(x, top_at(x) - band) for x in WALL_X]
        oriented(b, "ald_stone", [(x0, y, 0.92), (x1, y, 0.92)] + [(x, y, z) for x, z in reversed(line)], out)
        # The band under the eave, standing out, with its underside.
        for (xa, za), (xc, zc) in zip(line, line[1:]):
            front = y - 0.1 * s
            oriented(b, "ald_trim", [(xa, front, za), (xc, front, zc), (xc, front, zc + band), (xa, front, za + band)], out)
            oriented(b, "ald_trim", [(xa, y, za), (xc, y, zc), (xc, front, zc), (xa, front, za)], (0, 0, -1))
        # Three blind arches on the string course, a little darker inside; a roundel high up at the tall end.
        for k, m in enumerate((-1.55, 0.0, 1.55)):
            r = 0.62
            arch_frame(b, m - r, m + r, 0.92, y, 0.17, 0.09 * s, n=8)
            inner = [(m - (r - 0.17) * math.cos(math.pi * i / 8),
                      0.92 + (r - 0.17) * math.sin(math.pi * i / 8)) for i in range(9)]
            toned(b, 0.62, lambda inner=inner: oriented(b, "ald_stone", [(px, y - 0.012 * s, pz) for px, pz in inner], out))
        medallion(b, -1.75, 3.25, 0.46, y, 0.1 * s)
    # The roof: each slope from just past the wall top up to the ridge, its courses following the curve.
    for s in (1, -1):
        def at(i, share):
            y_top, y_ridge = WALL_FACE + 0.16, WALL_RIDGE_Y
            z_top = WALL_TOP[i] - 0.1
            return (WALL_X[i], -s * (y_ridge + (y_top - y_ridge) * share), WALL_RIDGE[i] + (z_top - WALL_RIDGE[i]) * share)
        order = range(4) if s == 1 else range(3, -1, -1)
        curved_slope(b, [at(i, 1) for i in order], [at(i, 0) for i in order], seed=rng.randrange(1000) + s)
    for i in range(3):
        rib(b, (WALL_X[i], 0, WALL_RIDGE[i] - 0.05), (WALL_X[i + 1], 0, WALL_RIDGE[i + 1] - 0.05), 0.56, 0.22)
    # Closed ends, so that no light shows through where the next stretch or a tower stands.
    for x, toward, k in ((x0, (-1, 0, 0), 0), (x1, (1, 0, 0), -1)):
        section = [(-WALL_FACE, 0), (WALL_FACE, 0), (WALL_FACE, WALL_TOP[k]), (WALL_RIDGE_Y, WALL_RIDGE[k]),
                   (-WALL_RIDGE_Y, WALL_RIDGE[k]), (-WALL_FACE, WALL_TOP[k])]
        oriented(b, "ald_stone", [(x, y, z) for y, z in section], toward)


def tower_body(b, low, high, z_band, z_top, seed, slits=True):
    """A polygonal tower: plinth, shaft of ashlar, a sage band, a wider belt of stone with a frieze of little arches."""
    ring_band(b, low, 0, 0.6, out=0.0, mat="ald_stone")  # the plinth on the original's outline, the shaft set back
    low = grown(low, -0.08)
    prism(b, "ald_stone", low, 0.6, z_band)
    ring_band(b, low, z_band - 0.36, 0.36, out=0.1)
    toned(b, 1.12, lambda: prism(b, "ald_trim", high, z_band, z_top))  # the carved belt, sage as drawn
    ring_band(b, high, z_top - 0.3, 0.3, out=0.1)
    ring_band(b, high, z_band, 0.18, out=0.06)
    centre = Vector((sum(x for x, _ in high) / len(high), sum(y for _, y in high) / len(high)))
    for (ax, ay), (cx, cy) in zip(high, high[1:] + high[:1]):
        a, c = Vector((ax, ay)), Vector((cx, cy))
        long = (c - a).length
        along = (c - a) / long
        normal = Vector((along.y, -along.x))
        if normal.dot((a + c) / 2 - centre) < 0:
            normal = -normal
        # Two little arches per face, as the old picture's frieze.
        for k in range(2):
            m = a + along * long * (0.28 + 0.44 * k)
            r = min(0.34, long * 0.17)
            pts = []
            for i in range(9):
                t = 3.14159265 * i / 8
                p = m + along * (-r * math.cos(t))
                pts.append((p.x + normal.x * 0.06, p.y + normal.y * 0.06, z_band + 0.3 + r * math.sin(t)))
            oriented(b, "ald_trim", pts, (normal.x, normal.y, 0))
    if slits:
        for (ax, ay), (cx, cy) in zip(low, low[1:] + low[:1]):
            a, c = Vector((ax, ay)), Vector((cx, cy))
            m = (a + c) / 2
            along = (c - a).normalized()
            normal = Vector((along.y, -along.x))
            if normal.dot(m - Vector((sum(x for x, _ in low) / len(low), sum(y for _, y in low) / len(low)))) < 0:
                normal = -normal
            p = m + normal * 0.02
            w = 0.09
            oriented(b, "dark", [(p.x - along.x * w, p.y - along.y * w, z_band - 1.9), (p.x + along.x * w, p.y + along.y * w, z_band - 1.9),
                                 (p.x + along.x * w, p.y + along.y * w, z_band - 1.0), (p.x - along.x * w, p.y - along.y * w, z_band - 1.0)],
                     (normal.x, normal.y, 0))


@stands_for("알데바란입구담03", symmetric=True)
def wall_tower(b):
    """The hexagonal tower between stretches of wall: 2.0 to its corners, a belt of 2.2 from 4.9 to 6.6, a scale roof to 10.8."""
    low, high = hex_ring(2.0), hex_ring(2.2)
    tower_body(b, low, high, 4.9, 6.6, 3)
    pyramid(b, high, 6.6, (0, 0, 10.8), seed=rng_for(b, "roof").randrange(1000), eave=0.32)


@stands_for("알데바란입구담02")
def corner_tower(b):
    """The tower set into a corner of the wall: a stretched hexagon whose roof leans back to the wall's side (-x)."""
    low = [(2.1, -1.0), (2.1, 1.0), (0.4, 2.0), (-1.4, 1.0), (-1.4, -1.0), (0.4, -2.0)]
    high = [(2.3, -1.1), (2.3, 1.1), (0.4, 2.2), (-1.5, 1.1), (-1.5, -1.1), (0.4, -2.2)]
    tower_body(b, low, high, 4.9, 6.6, 5)
    pyramid(b, high, 6.6, (-1.5, 0, 10.8), seed=rng_for(b, "roof").randrange(1000), eave=0.3)
    # The round window in the steep stone side under the roof (alde_entrance07's lit window), in a sage frame.
    ring = [(0.42 * math.cos(2 * math.pi * k / 12), 0.42 * math.sin(2 * math.pi * k / 12)) for k in range(12)]
    oriented(b, "ald_trim", [(-1.74, y * 1.25, 8.1 + z * 1.25) for y, z in ring], (-1, 0, 0))
    oriented(b, "lattice_glass", [(-1.77, y, 8.1 + z) for y, z in ring], (-1, 0, 0),
             [(0.5 + y, 0.5 + z) for y, z in ring])


@stands_for("알데바란입구")
def gate(b):
    """A gate tower: a stretched hexagon (sides at x -2.0 and 2.8, points at y +-2.75) with a vaulted passage along x,
    an arcade belt with the town's name over the outer arch (+x), a scale roof to 14.2 and a gabled dormer at the back."""
    low = [(2.8, -1.4), (2.8, 1.4), (0.4, 2.8), (-2.0, 1.4), (-2.0, -1.4), (0.4, -2.7)]
    belt = [(2.9, -1.45), (2.9, 1.5), (0.4, 2.9), (-2.1, 1.5), (-2.1, -1.45), (0.4, -2.85)]
    # The shaft, cut through by the passage: the four slanting faces with a plinth, then the two ends round the arch.
    y0, y1, spring, crown = -1.3, 1.4, 3.8, 4.3
    arch = [(y0 + (y1 - y0) * (1 - math.cos(math.pi * i / 10)) / 2, spring + (crown - spring) * math.sin(math.pi * i / 10)) for i in range(11)]
    for (ax, ay), (cx, cy) in zip(low, low[1:] + low[:1]):
        outward = Vector((cy - ay, -(cx - ax), 0))
        if abs(ax - cx) > 1e-3:
            oriented(b, "ald_stone", [(ax, ay, 0.6), (cx, cy, 0.6), (cx, cy, 6.7), (ax, ay, 6.7)], outward)
            toned(b, 0.86, lambda: oriented(b, "ald_stone", [(ax, ay, 0), (cx, cy, 0), (cx, cy, 0.6), (ax, ay, 0.6)], outward))
            continue
        x = ax
        toward = (1 if x > 0 else -1, 0, 0)
        ya, yc = sorted((ay, cy))
        oriented(b, "ald_stone", [(x, ya, 0), (x, y0, 0), (x, y0, spring), (x, ya, spring)], toward)
        oriented(b, "ald_stone", [(x, y1, 0), (x, yc, 0), (x, yc, spring), (x, y1, spring)], toward)
        oriented(b, "ald_stone", [(x, ya, spring), *[(x, py, pz) for py, pz in arch], (x, yc, spring), (x, yc, 6.7), (x, ya, 6.7)], toward)
        out = toward[0] * 0.08
        for (pa, za), (pc, zc) in zip(arch, arch[1:]):  # the arch's carved frame
            oriented(b, "ald_trim", [(x + out, pa, za), (x + out, pc, zc), (x + out, pc, zc + 0.3), (x + out, pa, za + 0.3)], toward)
        for py in (y0, y1):  # the jambs, flush with the end (the cells before the gate are walked)
            lip = toward[0] * 0.015
            b.box("ald_trim", (min(x, x + lip), py - 0.15, 0), (max(x, x + lip), py + 0.15, spring))
    # The passage: two walls and a barrel vault, darker inside.
    def passage():
        for y, toward in ((y0, (0, 1, 0)), (y1, (0, -1, 0))):
            oriented(b, "ald_stone", [(-2.0, y, 0), (2.8, y, 0), (2.8, y, spring), (-2.0, y, spring)], toward)
        arch = [(y0 + (y1 - y0) * (1 - math.cos(math.pi * i / 10)) / 2, spring + (crown - spring) * math.sin(math.pi * i / 10)) for i in range(11)]
        for (pa, za), (pc, zc) in zip(arch, arch[1:]):
            oriented(b, "ald_stone", [(-2.0, pa, za), (2.8, pa, za), (2.8, pc, zc), (-2.0, pc, zc)], (0, -(pa + pc) / 2 + (y0 + y1) / 2, -1))
    toned(b, 0.7, passage)
    ring_band(b, low, 6.35, 0.35, out=0.1)
    # The arcade belt: stone with a row of round-headed openings on every face, dark behind.
    prism(b, "ald_stone", belt, 6.7, 8.5)
    centre = Vector((0.4, 0.05))
    for (ax, ay), (cx, cy) in zip(belt, belt[1:] + belt[:1]):
        a, c = Vector((ax, ay)), Vector((cx, cy))
        long = (c - a).length
        along = (c - a) / long
        normal = Vector((along.y, -along.x))
        if normal.dot((a + c) / 2 - centre) < 0:
            normal = -normal
        n = 2
        for k in range(n):
            m = a + along * long * (k + 0.5) / n
            r = min(0.42, long / n * 0.3)
            pts = [(m + along * (-r)), (m + along * r)]
            shape = [(pts[0].x, pts[0].y, 7.1), (pts[1].x, pts[1].y, 7.1)]
            for i in range(9):
                t = math.pi * i / 8
                p = m + along * (r * math.cos(t))
                shape.append((p.x, p.y, 7.9 + r * math.sin(t)))
            lift = Vector((normal.x, normal.y, 0)) * 0.02
            oriented(b, "lattice_glass", [tuple(Vector(q) + lift) for q in shape], (normal.x, normal.y, 0))
            frame = [tuple(Vector(q) + lift * 3) for q in shape[2:]]
            for p, q in zip(frame, frame[1:]):
                b.beam("ald_trim", p, q, 0.12, 0.12)
    ring_band(b, belt, 8.5, 0.7, out=0.12)
    # The town's name over the outer arch, from the game's own picture.
    banner(b, 2.8, -1.85, 1.85, 4.55, 1.16)
    eaves = [(3.1, -1.6), (3.1, 1.6), (0.4, 3.2), (-2.4, 1.6), (-2.4, -1.6), (0.4, -3.2)]
    pyramid(b, eaves, 9.2, (0.4, 0, 14.2), seed=rng_for(b, "roof").randrange(1000), eave=0.15, finial=0.0)
    # The dormer at the back, with its own small gable of scales.
    prism(b, "ald_stone", [(-0.7, -0.8), (-0.7, 0.9), (-2.4, 0.9), (-2.4, -0.8)][::-1], 9.0, 11.4)
    oriented(b, "ald_stone", [(-2.4, -0.8, 11.4), (-2.4, 0.9, 11.4), (-2.4, 0.05, 11.9)], (-1, 0, 0))
    oriented(b, "lattice_glass", [(-2.42, -0.35, 9.7), (-2.42, 0.45, 9.7), (-2.42, 0.45, 10.9), (-2.42, -0.35, 10.9)], (-1, 0, 0),
             [(0, 0), (1, 0), (1, 1.5), (0, 1.5)])
    for s in (1, -1):
        ya, yr = (-0.95 if s > 0 else 1.05), 0.05
        eave = [(-0.7, ya, 11.3), (-2.5, ya, 11.3)] if s > 0 else [(-2.5, ya, 11.3), (-0.7, ya, 11.3)]
        top = [(-2.5, yr, 11.95), (-0.7, yr, 11.95)] if s > 0 else [(-0.7, yr, 11.95), (-2.5, yr, 11.95)]
        slope(b, eave[::-1] + top[::-1] if s > 0 else eave + top, seed=7 + s)
    rib(b, (-2.5, 0.05, 11.95), (-0.6, 0.05, 11.95), 0.2, 0.14)


def banner(b, x, ya, yc, z, high, thick=0.1, n=12):
    """The bent stone banner with the town's name (board_ald_gate) on a face looking +x: its middle stands
    higher than its ends, as the picture's band does."""
    def bend(u):
        return 0.48 * max(0.0, min(1.0, (0.5 - abs(u - 0.5)) / 0.28))
    front, back = [], []
    for i in range(n + 1):
        u = i / n
        y = ya + (yc - ya) * u
        low, top = z + high * bend(u), z + high * (bend(u) + 0.5)
        front.append(((x + thick, y, low), (x + thick, y, top), (u, bend(u)), (u, bend(u) + 0.5)))
    for (p0, p1, uv0, uv1), (q0, q1, wv0, wv1) in zip(front, front[1:]):
        oriented(b, "board_ald_gate", [p0, q0, q1, p1], (1, 0, 0), [uv0, wv0, wv1, uv1])
        for (a, c) in ((p0, q0), (q1, p1)):  # the edges, in sage stone
            oriented(b, "ald_trim", [a, c, (x, c[1], c[2]), (x, a[1], a[2])], (0, 0, -1 if a is p0 else 1))
    for (p0, p1, *_), side in ((front[0], -1), (front[-1], 1)):
        oriented(b, "ald_trim", [p0, p1, (x, p1[1], p1[2]), (x, p0[1], p0[2])], (0, side, 0))
