"""The swordsman guild on the western island: a timbered hall between two half-octagon wings and two great swords.

Shapes and heights follow the original (검사길드). The gate with the knight on horseback stays the original's picture;
walls, timbers, windows, the wings' tiles, the boards of the middle roof and the swords are made.
"""
import math
import random

from mathutils import Matrix, Vector

import builder
from prontera import kit  # noqa: F401  (stone, tiles, bevels)

from . import PICTURES, stands_for

PICTURES.update({
    "iz_guild_gate": ("pron-swman1", 0.08, 0.16, 0.61, 1.0, 0, 2),   # the porch's face: arch, knight, crests
    "iz_guild_front": ("pron-swman1", 0.0, 0.0, 0.68, 0.48, 0, 2),   # the stone slope over it, up to the chimney
})
builder.MATERIALS.update({"iz_guild_gate": (1, 0.95), "iz_guild_front": (1, 0.95)})
builder.PLAIN.update({
    "iz_blade": ((0.66, 0.67, 0.68), 0.38, 0.6), "iz_hilt_gold": ((0.44, 0.215, 0.004), 0.6, 0),  # no metal: it would mirror the pale sky
    "iz_grip": ((0.075, 0.032, 0.028), 0.75, 0), "iz_grip_edge": ((0.17, 0.075, 0.065), 0.7, 0),
    "iz_rivet": ((0.26, 0.14, 0.05), 0.5, 0.2),
})

PLASTER = (1.02, 0.95, 0.80)
TIMBER = (0.62, 0.48, 0.40)
BOARDS = (1.35, 1.40, 1.45)
EAVE = 4.33


def toned(color, k):
    return tuple(c * k for c in color)


def mirrored(points, s):
    """Points of a face on the east side, for side s: mirrored and turned round on the west."""
    return points if s > 0 else [(-p[0], *p[1:]) for p in reversed(points)]


def edge_frame(p, q):
    """The frame of a wall from p to q (x, y): local x along it, local -y outwards (the outside is on the right)."""
    angle = math.atan2(q[1] - p[1], q[0] - p[0])
    return Matrix.Translation((*p, 0)) @ Matrix.Rotation(angle, 4, "Z")


def timbered(b, length, high, windows=True):
    """One wall facing -y on y = 0 from x = 0 to length: plaster in a timber frame, a small window in each bay."""
    b.tint = PLASTER
    b.face("lime_wall", [(0, 0, 0), (length, 0, 0), (length, 0, high), (0, 0, high)])
    b.tint = TIMBER
    t = 0.22
    for z in (0.0, 1.35, high - t):
        b.box("timber", (0, -0.12, z), (length, 0.0, z + t), top=z > 0)
    bays = max(1, round(length / 2.4))
    width = length / bays
    for k in range(bays + 1):
        x = min(max(k * width - t / 2, 0), length - t)
        b.box("timber", (x, -0.12, 0), (x + t, 0.0, high), top=False)
    for k in range(bays):
        x0, x1 = k * width + t / 2, (k + 1) * width - t / 2
        mid = (x0 + x1) / 2
        if windows and x1 - x0 > 1.5:
            w, z0, z1 = min(0.5, (x1 - x0) * 0.25), 1.9, 3.3
            b.tint = 1.0
            b.face("lattice_glass", [(mid - w, 0.10, z0), (mid + w, 0.10, z0), (mid + w, 0.10, z1), (mid - w, 0.10, z1)],
                   [(0, 0), (1, 0), (1, 1), (0, 1)])
            b.tint = TIMBER
            for x in (mid - w - 0.14, mid + w):
                b.box("timber", (x, -0.10, z0), (x + 0.14, 0.10, z1))
            b.box("timber", (mid - w - 0.22, -0.18, z0 - 0.16), (mid + w + 0.22, 0.10, z0))
            b.box("timber", (mid - w - 0.18, -0.12, z1), (mid + w + 0.18, 0.10, z1 + 0.16))
        else:
            b.beam("timber", (x0, -0.06, 1.35 + t), (x1, -0.06, high - t), 0.18, 0.12)
    b.tint = 1.0


def wall_run(b, outline, high, windows=True):
    for p, q in zip(outline, outline[1:]):
        with b.within(edge_frame(p, q)):
            timbered(b, (Vector(q) - Vector(p)).length, high, windows)


def board_slope(b, corners, seed, across):
    """Long boards over a flat slope: corners eave-left, eave-right, top-right, top-left (seen from outside);
    `across` boards side by side, each a little apart in tone and lifted off its neighbour."""
    rng = random.Random(seed)
    a, c, d, f = (Vector(p) for p in corners)
    normal = (c - a).cross(f - a).normalized()
    b.tint = toned(BOARDS, 0.35)
    b.face("planks", [p[:] for p in (a, c, d, f)])  # what shows between the boards is a dark roof, not the sea
    for k in range(across):
        t0, t1 = k / across, (k + 1) / across - 0.004
        lift = normal * (0.05 + 0.035 * (k % 2))
        p0, p1 = a.lerp(c, t0) + lift, a.lerp(c, t1) + lift
        q0, q1 = f.lerp(d, t0) + lift, f.lerp(d, t1) + lift
        b.tint = toned(BOARDS, rng.uniform(0.8, 1.08))
        b.face("planks", [p0[:], p1[:], q1[:], q0[:]])
        drop = normal * 0.09
        b.face("planks", [(p0 - drop)[:], (p1 - drop)[:], p1[:], p0[:]])  # the board's end at the eave
    b.tint = 1.0


def smooth(points, n=4):
    """Catmull-Rom through the points, n steps between two."""
    out = []
    for i in range(len(points) - 1):
        p0, p1 = Vector(points[max(i - 1, 0)]), Vector(points[i])
        p2, p3 = Vector(points[i + 1]), Vector(points[min(i + 2, len(points) - 1)])
        for k in range(n):
            t = k / n
            out.append(0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t
                              + (-p0 + 3 * p1 - 3 * p2 + p3) * t ** 3))
    out.append(Vector(points[-1]))
    return out


def slab(b, s, mat, outline, y0, y1, edge):
    """A plate with its outline in (x, z) between y0 and y1, its edges cut off by `edge` and worn bright; s as in sword()."""
    o = [Vector(p) for p in outline]
    if sum(p.x * q.y - q.x * p.y for p, q in zip(o, o[1:] + o[:1])) < 0:
        o.reverse()
    n = len(o)
    inner = []
    for i in range(n):
        d0, d1 = (o[i] - o[i - 1]).normalized(), (o[(i + 1) % n] - o[i]).normalized()
        n0, n1 = Vector((-d0.y, d0.x)), Vector((-d1.y, d1.x))
        inner.append(o[i] + (n0 + n1) * (edge / max(1 + n0.dot(n1), 0.4)))

    def put(points):
        b.face(mat, mirrored([tuple(v) for v in points], s))
    b.tint = 1.0
    put([(p.x, y0, p.y) for p in inner])
    put([(p.x, y1, p.y) for p in reversed(inner)])
    for i in range(n):
        k = (i + 1) % n
        put([(o[i].x, y1 - edge, o[i].y), (o[k].x, y1 - edge, o[k].y), (o[k].x, y0 + edge, o[k].y), (o[i].x, y0 + edge, o[i].y)])
        if edge:
            b.tint = 1.25
            put([(o[i].x, y0 + edge, o[i].y), (o[k].x, y0 + edge, o[k].y), (inner[k].x, y0, inner[k].y), (inner[i].x, y0, inner[i].y)])
            put([(inner[i].x, y1, inner[i].y), (inner[k].x, y1, inner[k].y), (o[k].x, y1 - edge, o[k].y), (o[i].x, y1 - edge, o[i].y)])
            b.tint = 1.0


def sword(b, s):
    """A curved sword leaning out over a wing, its edge inwards; s = 1 east, -1 west. Lines of the original."""
    edge = smooth([(10.88, 2.96), (7.47, 5.02), (4.21, 7.33), (2.27, 10.41), (1.99, 13.17), (2.37, 16.63)])
    back = smooth([(11.8, 4.1), (8.93, 6.92), (6.85, 9.4), (5.19, 11.69), (3.85, 14.02), (2.37, 16.63)])
    y, half = 0.36, 0.5
    rows = []
    for i, (e, k) in enumerate(zip(edge, back)):
        th = half * (1 - i / (len(edge) - 1)) ** 0.6
        ridge = e.lerp(k, 0.55)
        rows.append([(e.x, y, e.y), (ridge.x, y - th * 0.55, ridge.y), (k.x, y - th * 0.4, k.y),
                     (k.x, y + th * 0.4, k.y), (ridge.x, y + th * 0.55, ridge.y)])
    b.tint = 1.0
    for r0, r1 in zip(rows, rows[1:]):
        for m in range(5):
            n = (m + 1) % 5
            face = [r0[n], r0[m], r1[m], r1[n]]
            b.face("iz_blade", mirrored(face, s))
    guard = [(12.88, 4.64), (12.26, 5.14), (12.01, 4.37), (10.74, 2.81), (10.04, 2.40), (10.66, 1.90), (11.36, 2.31), (12.63, 3.87)]
    slab(b, s, "iz_hilt_gold", guard, -0.38, 1.10, 0.09)
    for x, z in ((12.36, 4.55), (10.62, 2.36)):  # a rivet in each arm of the guard, on both faces
        ring = [(x + 0.13 * math.cos(k * math.pi / 4), z + 0.13 * math.sin(k * math.pi / 4)) for k in range(8)]
        slab(b, s, "iz_rivet", ring, -0.44, 1.16, 0.04)
    # The grip runs from the pommel p up to the guard: dark red wood in planks between lighter edges, gold at both ends.
    p, q = Vector((15.11, 0.52)), Vector((11.97, 3.065))
    along = (q - p).normalized()
    side = Vector((-along.y, along.x)) * 0.665

    def piece(mat, t0, t1, wide, y0, y1, edge, low=-1.0, high=1.0):
        c0, c1 = p + (q - p) * t0, p + (q - p) * t1
        slab(b, s, mat, [c0 + side * wide * low, c1 + side * wide * low, c1 + side * wide * high, c0 + side * wide * high],
             y0, y1, edge)
    piece("iz_grip", 0.05, 0.85, 0.94, -0.15, 0.89, 0.0)
    for k in range(4):  # planks on the two broad faces, and on the two narrow ones
        for y0, y1 in ((-0.185, -0.1), (0.84, 0.925)):
            piece("iz_grip", 0.08, 0.82, 0.86, y0, y1, 0.02, k / 2 - 0.98, k / 2 - 0.52)
        for low in (-1.02, 0.90):
            piece("iz_grip", 0.08, 0.82, 0.97, -0.08 + 0.235 * k, 0.13 + 0.235 * k, 0.02, low, low + 0.12)
    for low in (-1.03, 0.90):
        for y0, y1 in ((-0.21, -0.09), (0.83, 0.95)):
            piece("iz_grip_edge", 0.07, 0.83, 1.0, y0, y1, 0.03, low, low + 0.13)
    piece("iz_hilt_gold", 0.0, 0.085, 1.08, -0.25, 0.99, 0.05)
    piece("iz_hilt_gold", 0.80, 1.03, 1.08, -0.25, 0.99, 0.06)


def porch(b):
    """The stone porch in front: the gate picture on its pointed face, stone sides, a roof of boards."""
    y0, y1 = -4.25, -2.42
    o = [(-2.2, 0.0), (-1.35, 0.0), (-1.35, 4.01), (1.35, 4.01), (1.35, 0.0), (2.2, 0.0), (2.2, 4.33), (1.69, 6.04),
         (0.0, 6.93), (-1.69, 6.04), (-2.2, 4.33)]
    b.tint = 1.0
    for part in ((0, 1, 2, 9, 10), (2, 3, 8, 9), (3, 4, 5, 6, 7, 8)):
        pts = [o[i] for i in part]
        b.face("iz_guild_gate", [(x, y0, z) for x, z in pts], [((x + 2.2) / 4.4, z / 6.93) for x, z in pts])
    b.tint = (0.85, 0.80, 0.72)
    for s in (-1, 1):
        b.face("castle_stone", mirrored([(2.2, y0, 0), (2.2, y1, 0), (2.2, y1, EAVE), (2.2, y0, EAVE)], s))
        b.face("castle_stone", mirrored([(1.35, y1, 0), (1.35, y0, 0), (1.35, y0, 4.01), (1.35, y1, 4.01)], -s))
    b.face("castle_stone", [(1.35, y0, 4.01), (-1.35, y0, 4.01), (-1.35, y1, 4.01), (1.35, y1, 4.01)])
    b.tint = 0.6
    b.face("dark", [(-1.35, y1 + 0.01, 0), (1.35, y1 + 0.01, 0), (1.35, y1 + 0.01, 4.01), (-1.35, y1 + 0.01, 4.01)])
    b.tint = (0.85, 0.82, 0.76)
    b.box("carved", (-1.6, y0 - 0.25, 0), (1.6, y0 + 0.4, 0.12))
    for s in (-1, 1):
        for (xa, za), (xc, zc), seed in (((2.32, EAVE - 0.05), (1.72, 6.08), 70), ((1.72, 6.08), (0.0, 7.0), 72)):
            corners = [(xa, y0 - 0.15, za), (xa, -0.6, za), (xc, -0.6, zc), (xc, y0 - 0.15, zc)]
            board_slope(b, mirrored(corners, s), seed + s, 5)
    b.tint = 1.0


@stands_for("검사길드", symmetric=True)
def swordsman_guild(b):
    # The middle hall's walls: the back, and the fronts beside the porch.
    wall_run(b, [(5.2, 3.76), (-5.2, 3.76)], EAVE)
    for s in (-1, 1):
        run = [(2.2, -2.42), (2.8, -2.42), (2.8, -3.04), (5.2, -3.04)]
        wall_run(b, run if s > 0 else [(-x, y) for x, y in reversed(run)], EAVE, windows=False)
    # The wings: half octagons, timbered, under tiled hip roofs.
    wing = [(5.2, -2.6), (7.5, -2.6), (9.2, -0.9), (9.2, 1.6), (7.5, 3.3), (5.2, 3.3)]
    eave = [(5.2, -3.0), (7.8, -3.0), (9.7, -1.1), (9.7, 1.7), (7.8, 3.7), (5.2, 3.7)]
    top = [(5.2, -0.3), (5.9, -0.3), (6.3, 0.1), (6.3, 0.6), (5.9, 1.0), (5.2, 1.0)]
    for s in (-1, 1):
        flip = (lambda o: o) if s > 0 else (lambda o: [(-x, y) for x, y in reversed(o)])
        wall_run(b, flip(wing), EAVE)
        e, t = flip(eave), flip(top)
        for i in range(len(e) - 1):
            b.tint = 0.3
            b.face("roof_brown", [(*e[i], EAVE - 0.06), (*e[i + 1], EAVE - 0.06), (*t[i + 1], 7.82), (*t[i], 7.82)])  # under the tiles
            b.tint = 1.0
            kit.tiles(b, "roof_brown", [(*e[i], EAVE), (*e[i + 1], EAVE), (*t[i + 1], 7.88), (*t[i], 7.88)], seed=30 + 10 * s + i)
        b.tint = (0.45, 0.33, 0.26)
        b.face("roof_brown", [(*p, 7.9) for p in t])
    # The middle roof: long boards from the eaves to the ridge; plastered gables at both ends.
    board_slope(b, [(5.45, 4.3, EAVE), (-5.45, 4.3, EAVE), (-5.45, 0.36, 9.35), (5.45, 0.36, 9.35)], 60, 20)
    board_slope(b, [(-5.45, -3.6, EAVE), (5.45, -3.6, EAVE), (5.45, 0.36, 9.35), (-5.45, 0.36, 9.35)], 61, 20)
    b.tint = TIMBER
    b.beam("timber", (-5.55, 0.36, 9.45), (5.55, 0.36, 9.45), 0.32, 0.24)
    for s in (-1, 1):
        b.tint = PLASTER
        b.face("lime_wall", mirrored([(5.25, -3.55, EAVE), (5.25, 4.25, EAVE), (5.25, 0.36, 9.35)], s))
        b.tint = TIMBER
        b.beam("timber", (s * 5.32, -3.6, EAVE), (s * 5.32, 0.36, 9.38), 0.22, 0.2)
        b.beam("timber", (s * 5.32, 4.3, EAVE), (s * 5.32, 0.36, 9.38), 0.22, 0.2)
    # The steep stone slope from the porch up to the chimney, the original's picture, closed at its sides.
    b.tint = 1.0
    b.face("iz_guild_front", [(-2.8, -2.42, EAVE), (2.8, -2.42, EAVE), (2.8, 0.45, 8.1), (-2.8, 0.45, 8.1)],
           [(0, 0), (1, 0), (1, 1), (0, 1)])
    b.tint = (0.85, 0.80, 0.72)
    for s in (-1, 1):
        b.face("castle_stone", mirrored([(2.8, -2.42, EAVE), (2.8, 0.45, EAVE), (2.8, 0.45, 8.1)], s))
    porch(b)
    # The chimney, and the stone fin that climbs to it from the porch.
    b.tint = (0.78, 0.58, 0.48)
    b.box("cream_brick", (-0.8, 0.69, 7.25), (0.8, 1.91, 11.33))
    b.tint = (0.55, 0.50, 0.46)
    b.box("carved", (-0.9, 0.59, 11.1), (0.9, 2.01, 11.45))
    b.tint = 0.05
    b.face("dark", [(-0.6, 0.85, 11.46), (0.6, 0.85, 11.46), (0.6, 1.75, 11.46), (-0.6, 1.75, 11.46)])
    b.tint = (0.92, 0.88, 0.80)
    with b.within(Matrix.Rotation(math.pi / 2, 4, "Z")):  # its outline lies in the y-z plane
        b.extrude("castle_stone", [(-2.03, 7.0), (0.7, 7.0), (0.7, 11.22), (-0.98, 10.57), (-1.87, 9.08)], 1.15)
    for s in (-1, 1):
        sword(b, s)
    b.tint = 1.0
