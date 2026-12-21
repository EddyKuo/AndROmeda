"""The cathedral, the library, the merchants' halls and the graves."""
import math
import random

from mathutils import Matrix, Vector

import builder
from builder import turn

from . import PICTURES, stands_for
from .kit import corbels, drum, framed, gable, holed, on_drum, ridge, ring, roof, round_roof, tiles, window

PICTURES.update({
    "lattice_pron_saint_red": ("pron-ch3", 0.092, 0.612, 0.217, 0.934, 0, 1),
    "lattice_pron_saint_horse": ("pron-ch3", 0.372, 0.612, 0.508, 0.934, 0, 1),
    "lattice_pron_saint_green": ("pron-ch3", 0.665, 0.612, 0.798, 0.934, 0, 1),
    "lattice_pron_saint_orange": ("pron-ch4", 0.165, 0.290, 0.413, 0.832, 0, 1),
    "lattice_pron_saint_gold": ("pron-ch4", 0.582, 0.290, 0.843, 0.832, 0, 1),
    "lattice_pron_rose": ("pron-ch9", 0.408, 0.078, 0.648, 0.566, 0, 2),  # its left half
    "pron_tympanum": ("pron-ch9", 0.010, 0.720, 1.0, 0.985, 0, 4),
    "pron_book": ("pron-lib-w3", 0.645, 0.505, 0.995, 0.995, 3, 1),
    "pron_scroll": ("pron-lib-r", 0.520, 0.385, 0.985, 0.500, 0, 3),
    "pron_stripes": ("pron-lib-w2", 0.654, 0.010, 0.716, 0.372, 3, 2),
    "lattice_pron_fan": ("pron-lib-w1", 0.340, 0.340, 0.660, 0.505, 0, 1),
    "lattice_pron_gold": ("pron-lib-r", 0.060, 0.238, 0.252, 0.410, 0, 0.5),
    "pron_dome_low": ("pron-trader1", 0.002, 0.570, 0.155, 0.995, 3, 2),
    "pron_dome_high": ("pron-trader1", 0.490, 0.570, 0.675, 0.995, 3, 2),
    "pron_trade_board": ("pron-tradew3", 0.0, 0.572, 0.275, 0.650, 0, 2),
    "pron_medal": ("pron-tradew1", 0.143, 0.183, 0.259, 0.305, 0, 2),
    "pron_grave_text": ("prontomb01_01", 0.0, 0.368, 0.486, 1.0, 0, 2),
    "pron_grave_back": ("prontomb01_01", 0.514, 0.368, 1.0, 1.0, 0, 2),
    "pron_grave_side": ("prontomb01_01", 0.475, 0.185, 1.0, 0.350, 1, 2),
    "pron_slab_top": ("tomb(stone)up", 0.0, 0.0, 1.0, 1.0, 0, 1),
    "pron_slab_side": ("tomb(side1)", 0.0, 0.0, 1.0, 0.45, 0, 2),
})
builder.MATERIALS.update({name: (1, 0.25 if name.startswith("lattice_") else 0.9) for name in PICTURES
                          if name not in builder.MATERIALS})

# --- openings and mouldings -----------------------------------------------
# A hole is a row of columns from left to right: (x, its lower edge, its upper edge).


def lancet(m, half, low, high, rise, n=4):
    """A gothic window: two arcs that meet."""
    big = (half * half + rise * rise) / (2 * half)
    side = [(half - big + math.sqrt(max(0, big * big - (rise * i / n) ** 2)), high - rise + rise * i / n) for i in range(n + 1)]
    return [(m - x, low, z) for x, z in side] + [(m + x, low, z) for x, z in side[-2::-1]]


def disc(m, z, r, n=20):
    """A round hole."""
    angles = [math.pi * i / (n // 2) for i in range(n // 2 + 1)]
    return [(m - r * math.cos(a), z - r * math.sin(a), z + r * math.sin(a)) for a in angles]


def oblong(a, c, low, high):
    """A square-cornered hole."""
    return [(a, low, high), (c, low, high)]


def outline(hole):
    """The hole's edge, counter-clockwise seen from the south."""
    lows = [(x, z) for x, z, _ in hole]
    if max(z for _, z in lows) - min(z for _, z in lows) < 1e-6:
        lows = [lows[0], lows[-1]]
    line = lows + [(x, z) for x, _, z in reversed(hole)]
    return [p for i, p in enumerate(line) if math.dist(p, line[i - 1]) > 1e-5]


def arch(hole):
    """Only the upper edge."""
    return [(x, z) for x, _, z in hole]


def head(hole):
    """Up the left side, over the top and down the right side."""
    return [hole[0][:2], *arch(hole), hole[-1][:2]]


def edges_at(hole, x):
    """The lower and upper edge of a hole at any x inside it."""
    for (p, pl, ph), (q, ql, qh) in zip(hole, hole[1:]):
        if p - 1e-6 <= x <= q + 1e-6:
            t = (x - p) / (q - p)
            return pl + (ql - pl) * t, ph + (qh - ph) * t


def reveal(b, mat, hole, deep, start=0.0):
    """The sides of an opening, from y = start back to y = deep."""
    rim = outline(hole)
    for (p, pz), (q, qz) in zip(rim, rim[1:] + rim[:1]):
        b.face(mat, [(q, start, qz), (q, deep, qz), (p, deep, pz), (p, start, pz)])


def plain(b, mat, x0, x1, z0, z1, rim=0.45):
    """A bare piece of wall. A big one gets a rim of its own, so that the shade beside mouldings does not spread over all of it."""
    def stops(p, q):
        return (p, p + rim, q - rim, q) if min(x1 - x0, z1 - z0) > 1.6 else (p, q)
    xs, zs = stops(x0, x1), stops(z0, z1)
    for p, q in zip(xs, xs[1:]):
        for low, high in zip(zs, zs[1:]):
            b.face(mat, [(p, 0, low), (q, 0, low), (q, 0, high), (p, 0, high)])


def pierced(b, mat, x0, x1, z0, z1, holes, deep=0.35, jamb=None):
    """A wall on y = 0 with holes of any shape, none above another, left open at the back."""
    at = x0
    for hole in sorted(holes):
        first, last = hole[0], hole[-1]
        if first[0] > at + 1e-4:
            plain(b, mat, at, first[0], z0, z1)
        flat = all(abs(c[1] - first[1]) < 1e-6 for c in hole)
        if flat and first[1] > z0 + 1e-4:
            plain(b, mat, first[0], last[0], z0, first[1])
        for (p, pl, ph), (q, ql, qh) in zip(hole, hole[1:]):
            if not flat:
                b.face(mat, [(p, 0, z0), (q, 0, z0), (q, 0, ql), (p, 0, pl)])
            b.face(mat, [(p, 0, ph), (q, 0, qh), (q, 0, z1), (p, 0, z1)])
        reveal(b, jamb or mat, hole, deep)
        at = last[0]
    if x1 > at + 1e-4:
        plain(b, mat, at, x1, z0, z1)


def pane(b, mat, hole, y):
    """Glass, or darkness, in a hole; the picture repeats every cell."""
    b.face(mat, [(x, y, z) for x, z in outline(hole)])


def painted(b, mat, rim, y):
    """One whole picture on a flat piece with the edge `rim`."""
    a, c = min(x for x, _ in rim), max(x for x, _ in rim)
    low, high = min(z for _, z in rim), max(z for _, z in rim)
    b.face(mat, [(x, y, z) for x, z in rim], [((x - a) / (c - a), (z - low) / (high - low)) for x, z in rim])


def mould(b, mat, line, width, out, back=0.0, closed=False):
    """A moulding along (x, z) points on a wall facing -y, from y = back to y = -out; its left side looks outwards."""
    n, half = len(line), width / 2
    size = builder.MATERIALS.get(mat, (1, 1))[0]
    sides, run = [], 0.0
    for i in range(n):
        p = Vector(line[i])
        before = (p - Vector(line[i - 1])).normalized() if closed or i else None
        after = (Vector(line[(i + 1) % n]) - p).normalized() if closed or i < n - 1 else None
        before, after = before or after, after or before
        normal = Vector((-before.y - after.y, before.x + after.x)).normalized()
        reach = half / max(0.5, normal.dot(Vector((-after.y, after.x))))
        sides.append((p - normal * reach, p + normal * reach))
    for i in range(n if closed else n - 1):
        (a, d), (c, e) = sides[i], sides[(i + 1) % n]
        end = run + (c - a).length / size
        uv = [(0, run), (0, end), (width / size, end), (width / size, run)]
        b.face(mat, [(a.x, -out, a.y), (c.x, -out, c.y), (e.x, -out, e.y), (d.x, -out, d.y)], uv)
        b.face(mat, [(d.x, -out, d.y), (e.x, -out, e.y), (e.x, back, e.y), (d.x, back, d.y)], uv)
        b.face(mat, [(c.x, -out, c.y), (a.x, -out, a.y), (a.x, back, a.y), (c.x, back, c.y)], uv)
        run = end


def circle(m, z, r, n=16):
    """Clockwise, as mould() wants it."""
    return [(m - r * math.cos(2 * math.pi * i / n), z + r * math.sin(2 * math.pi * i / n)) for i in range(n)]


def wall_at(b, angle, x, y):
    """The frame of a wall whose middle is at (x, y): angle 0 looks south, 90 east, 180 north, 270 west."""
    return b.within(turn(angle, x, y))


def sides_of(w, d):
    """(angle, width, distance from the middle) of the four walls of a block."""
    return (0, w, d / 2), (90, d, w / 2), (180, w, d / 2), (270, d, w / 2)


def course(b, mat, w, d, z, high, out):
    """A band round a block that stands on the middle of the frame."""
    b.box(mat, (-w / 2 - out, -d / 2 - out, z), (w / 2 + out, d / 2 + out, z + high), bottom=z > 0)


def corner_posts(b, mat, w, d, size, z0, z1):
    """Four posts on the corners of a block."""
    for x in (-1, 1):
        for y in (-1, 1):
            p, q = x * w / 2, y * d / 2
            b.box(mat, (min(p, p - x * size), min(q, q - y * size), z0), (max(p, p - x * size), max(q, q - y * size), z1))


def boarded(b, corners, gap=1.15, mat="deck"):
    """A roof of boards with a batten over every joint; corners as for kit.tiles."""
    p = [Vector(c) for c in corners]
    across = (p[1] - p[0]).normalized()
    out = across.cross(p[-1] - p[0]).normalized()
    up = out.cross(across)
    flat = [((q - p[0]).dot(across), (q - p[0]).dot(up)) for q in p]
    left, right = min(u for u, _ in flat), max(u for u, _ in flat)
    n = max(1, round((right - left) / gap))
    rng = random.Random(round(right * 31 + p[0].x * 7))

    def span(u):
        found = []
        for (u0, v0), (u1, v1) in zip(flat, flat[1:] + flat[:1]):
            if abs(u1 - u0) > 1e-6 and min(u0, u1) - 1e-6 <= u <= max(u0, u1) + 1e-6:
                found.append(v0 + (v1 - v0) * (u - u0) / (u1 - u0))
        return min(found), max(found)

    joints = [left + (right - left) * i / n for i in range(n + 1)]
    for u0, u1 in zip(joints, joints[1:]):
        tone = rng.uniform(0.72, 1.0)
        b.tint = (tone, tone * 0.98, tone * 0.92)
        a, c = span(u0 + 1e-4), span(u1 - 1e-4)
        spots = [(u0, a[0]), (u1, c[0]), (u1, c[1]), (u0, a[1])]
        spots = [q for i, q in enumerate(spots) if math.dist(q, spots[i - 1]) > 1e-3]
        shift = rng.random()
        b.face(mat, [p[0] + across * u + up * v for u, v in spots], [(u / 4 + shift, v / 4) for u, v in spots])
    b.tint = 0.6
    for u in joints:
        low, high = span(min(max(u, left + 1e-3), right - 1e-3))
        if high - low > 0.2:
            b.beam(mat, p[0] + across * u + up * low + out * 0.04, p[0] + across * u + up * high + out * 0.04, 0.17, 0.16)
    b.tint = 1.0


def aged(b, first, tint, only=None, calm=1.0):
    """Multiplies the colour of all faces made since `first`, or of those of one material. calm < 1 evens their tones out."""
    for i in range(first, len(b.faces)):
        mat, points, uvs, old = b.faces[i]
        if only in (None, mat):
            old = old if isinstance(old, tuple) else (old, old, old)
            b.faces[i] = (mat, points, uvs, tuple(p ** calm * q for p, q in zip(old, tint)))


def rimmed(b, mats, rim=0.3, least=0.9):
    """Cuts a rim round every larger four-cornered face of these materials, for the same reason as plain()."""
    made = []
    for mat, points, uvs, tint in b.faces:
        sides = [(points[i] - points[i - 1]).length for i in range(len(points))]
        if mat not in mats or len(points) != 4 or min(sides) < least:
            made.append((mat, points, uvs, tint))
            continue
        along, up = rim / max(sides[1], sides[3]), rim / max(sides[0], sides[2])

        def at(corners, s, t):
            p, q, r, o = (Vector(c) for c in corners)
            return p.lerp(q, s).lerp(o.lerp(r, s), t)
        for s0, s1 in ((0, along), (along, 1 - along), (1 - along, 1)):
            for t0, t1 in ((0, up), (up, 1 - up), (1 - up, 1)):
                spots = ((s0, t0), (s1, t0), (s1, t1), (s0, t1))
                made.append((mat, [at(points, *q) for q in spots], [tuple(at(uvs, *q)) for q in spots], tint))
    b.faces = made


# --- the cathedral ---------------------------------------------------------

STONE, TRIM = "castle_stone", "carved"
SAINTS = {"r": "lattice_pron_saint_red", "h": "lattice_pron_saint_horse", "g": "lattice_pron_saint_green"}


def saint_window(b, m, picture):
    """Stained glass between stone mouldings; returns the hole it needs in the wall."""
    hole = lancet(m, 0.68, 0.8, 4.2, 1.1)
    painted(b, picture, outline(hole), 0.28)
    b.tint = 0.62
    mould(b, STONE, head(lancet(m, 1.14, 0.3, 4.85, 1.65)), 0.42, 0.05)
    b.tint = 1.0
    mould(b, TRIM, head(lancet(m, 0.80, 0.5, 4.36, 1.22)), 0.18, 0.1)
    b.box(TRIM, (m - 0.95, -0.1, 0.5), (m + 0.95, 0.28, 0.8))
    for z in (1.4, 2.1, 2.8, 3.4):  # iron bars hold the glass
        b.box("iron", (m - 0.62, 0.2, z - 0.025), (m + 0.62, 0.27, z + 0.025), bottom=True)
    return hole


def casement(b, m, low, high, half=0.5):
    """A plain leaded window under the eaves; returns its hole."""
    hole = oblong(m - half, m + half, low, high)
    pane(b, "lattice_dark", hole, 0.24)
    mould(b, TRIM, head(hole), 0.2, 0.07)
    b.box(TRIM, (m - half - 0.25, -0.16, low - 0.16), (m + half + 0.25, 0.24, low), bottom=True)
    b.box("iron", (m - 0.04, 0.16, low), (m + 0.04, 0.22, high), top=False)
    for i in (1, 2, 3):
        z = low + (high - low) * i / 4
        b.box("iron", (m - half, 0.17, z - 0.025), (m + half, 0.21, z + 0.025), bottom=True)
    return hole


def cornice(b, x0, x1, z, gap=0.62):
    """Brackets under an overhanging course that ends 0.9 above z."""
    b.box(TRIM, (x0, -0.12, z), (x1, 0, z + 0.14), bottom=True)
    corbels(b, (x0, 0), (x1, 0), z + 0.16, gap=gap, out=0.32, high=0.42)
    b.box(TRIM, (x0, -0.36, z + 0.58), (x1, 0, z + 0.9), bottom=True)


def bands(b, x0, x1, *rows):
    """Level mouldings on a wall: (z, how far out, height)."""
    for z, out, high in rows:
        b.box(TRIM, (x0, -out, z), (x1, 0, z + high), bottom=z > 0)


def aisle_wall(b, long, saints, tops):
    """One side of the church: saints below, small windows above. tops: the middles of the small windows."""
    x0, x1 = -long / 2, long / 2
    step = long / len(saints)
    pierced(b, STONE, x0, x1, 0, 5.4, [saint_window(b, x0 + step * (i + 0.5), SAINTS[k]) for i, k in enumerate(saints)])
    pierced(b, STONE, x0, x1, 5.4, 10.8, [casement(b, m, 6.75, 8.85) for m in tops])
    bands(b, x0, x1, (0, 0.1, 0.35), (5.0, 0.12, 0.3), (5.3, 0.26, 0.24), (5.85, 0.14, 0.22))
    for m in [x0 + 0.3, x1 - 0.3] + [(p + q) / 2 for p, q in zip(tops, tops[1:])]:  # flat piers between the small windows
        b.box(TRIM, (m - 0.3, -0.1, 6.07), (m + 0.3, 0, 9.3), top=False)
    cornice(b, x0, x1, 9.3)


def wheel(b, m, z, r, spokes=12, rim=24):
    """A dark round window with stone tracery; returns its hole."""
    hole = disc(m, z, r, rim)
    pane(b, "lattice_dark", hole, 0.3)
    mould(b, TRIM, circle(m, z, r + 0.08, rim), 0.12 + 0.07 * r, 0.12, closed=True)
    mould(b, TRIM, circle(m, z, r * 0.54, 16), 0.08 * r, -0.12, 0.3, closed=True)
    mould(b, TRIM, circle(m, z, r * 0.22, 8), 0.07 * r, -0.12, 0.3, closed=True)
    for i in range(spokes):
        a = 2 * math.pi * (i + 0.5) / spokes
        c, s = math.cos(a), math.sin(a)
        inner = r * (0.22 if i % 2 else 0.54)
        mould(b, TRIM, [(m + c * inner, z + s * inner), (m + c * r, z + s * r)], 0.055 * r, -0.14, 0.3)
    return hole


def tower_window(b, low, high):
    """Four lights and a quatrefoil under one arch; returns its hole."""
    hole = lancet(0, 1.95, low, high, 3.0, 6)
    pane(b, "lattice_dark", hole, 0.4)
    mould(b, TRIM, head(lancet(0, 2.36, low, high + 0.42, 3.4, 6)), 0.2, 0.1)
    mould(b, TRIM, head(lancet(0, 2.06, low, high + 0.12, 3.1, 6)), 0.2, 0.16)
    spring = high - 3.0
    for x, wide in ((0, 0.22), (-0.98, 0.12), (0.98, 0.12)):
        mould(b, TRIM, [(x, low), (x, spring + 0.1)], wide, -0.1, 0.4)
    for m in (-1.46, -0.49, 0.49, 1.46):
        mould(b, TRIM, arch(lancet(m, 0.47, low, spring + 0.35, 0.75, 3)), 0.09, -0.16, 0.4)
    for m in (-0.98, 0.98):
        mould(b, TRIM, arch(lancet(m, 0.97, low, spring + 1.35, 1.4, 4)), 0.13, -0.12, 0.4)
    mould(b, TRIM, circle(0, spring + 1.62, 0.68, 14), 0.13, -0.12, 0.4, closed=True)
    for x, z in ((0.28, 0), (-0.28, 0), (0, 0.28), (0, -0.28)):
        mould(b, TRIM, circle(x, spring + 1.62 + z, 0.27, 7), 0.06, -0.16, 0.4, closed=True)
    return hole


def spire(b, w, d, z0, z1, width=0.66, row=0.62, hip=0.2, crockets=9):
    """Four steep tiled sides with stone hips, worn crockets on them and a finial."""
    x, y = w / 2 + 0.08, d / 2 + 0.08
    feet, tip = [(-x, -y, z0), (x, -y, z0), (x, y, z0), (-x, y, z0)], Vector((0, 0, z1))
    for i in range(4):
        tiles(b, "roof_brown", [feet[i], feet[(i + 1) % 4], tip], width, row, seed=i + 3, under=None)
    for foot in feet:
        ridge(b, TRIM, foot, tip, hip)
        away = Vector((foot[0], foot[1], 0)).normalized()
        for k in range(1, crockets):
            s = hip * 0.6
            with b.within(Matrix.Translation(Vector(foot).lerp(tip, k / crockets) + away * hip * 0.7) @ turn(45)):
                b.box(TRIM, (-s, -s, -s * 0.6), (s, s, s * 1.2), bottom=True)
    b.lathe(TRIM, [(hip * 1.3, z1 - hip * 3), (hip * 2, z1 - hip * 1.6), (hip * 0.8, z1 - hip * 0.6), (hip * 1.2, z1 + hip * 0.4),
                   (0, z1 + hip * 2.2)], 6, caps=False)


def slits(b, z0, z1, middles):
    """Small dark openings under a lintel; returns their holes."""
    holes = [oblong(m - 0.22, m + 0.22, z0, z1) for m in middles]
    for hole in holes:
        pane(b, "dark", hole, 0.4)
        b.box(TRIM, (hole[0][0] - 0.12, -0.08, z1), (hole[1][0] + 0.12, 0, z1 + 0.15), bottom=True)
    return holes


def bell_tower(b, s):
    """One of the two great towers; s: -1 west, 1 east."""
    top, w, d = 22.5, 6.3, 7.2
    with b.within(Matrix.Translation((s * 12.75, 8.1, 0))):
        for angle, wide, far in sides_of(w, d):
            inner = angle == (270 if s > 0 else 90)  # this side stands against the church
            with b.within(turn(angle) @ Matrix.Translation((0, -far + 0.15, 0))):
                x = wide / 2 - 0.1
                pierced(b, STONE, -x, x, 0, 8.4, slits(b, 4.6, 5.3, (-1.2, 1.2)) if angle in (0, 180) else [], 0.4)
                pierced(b, STONE, -x, x, 8.4, 15.9, [] if inner else [tower_window(b, 9.0, 15.0)], 0.4)
                holes = [wheel(b, 0, 18.95, 1.85)] if angle in (0, 180) else slits(b, 18.9, 19.5, (-1.3, 1.3))
                pierced(b, STONE, -x, x, 15.9, top, holes, 0.4)
                if not inner:
                    bands(b, -x, x, (0, 0.15, 0.45), (0.45, 0.1, 0.3))
                corbels(b, (-x + 0.8, 0), (x - 0.8, 0), top - 0.95, gap=0.6, out=0.36, high=0.5)
        for size, z0, z1 in ((0.95, 0, 8.3), (0.82, 8.3, 15.8), (0.7, 15.8, top - 0.4)):  # shafts up the corners
            b.tint = 0.86
            corner_posts(b, STONE, w, d, size, z0, z1)
            b.tint = 1.0
        for x in (-1, 1):
            for y in (-1, 1):
                b.lathe(TRIM, [(0.13, 0.8), (0.13, top - 0.5)], 6, x * (w / 2 - 0.98), y * (d / 2 - 0.06), False)
        for z, out, high in ((8.1, 0.06, 0.2), (8.3, 0.18, 0.2), (15.6, 0.06, 0.2), (15.8, 0.18, 0.2), (top - 0.45, 0.3, 0.2),
                             (top - 0.25, 0.4, 0.25)):
            course(b, TRIM, w, d, z, high, out)
        spire(b, w + 0.3, d + 0.3, top, 37.2, hip=0.22)


def flying_buttress(b, s):
    """The arch that holds the lantern, and the pier it springs from."""
    back = [(13.1, 10.2), (12.0, 12.1), (9.4, 15.1), (6.4, 16.8), (2.9, 18.0)]
    belly = [(2.9, 17.1), (5.4, 15.9), (7.9, 13.9), (9.4, 11.5), (10.1, 9.3), (10.1, 0)]
    with b.within(Matrix.Translation((0, -6.8, 0))):
        b.extrude(STONE, [(s * x, z) for x, z in [(13.1, 0), *back, *belly]], 0.8)
        for angle in (0, 180):  # raised edges on both faces
            with b.within(turn(angle) @ Matrix.Translation((0, -0.4, 0))):
                k = s if angle == 0 else -s
                upper = [(12.95, 0.4), (12.95, 10.1), (11.9, 11.9), (9.35, 14.9), (6.35, 16.6), (3.0, 17.75)]
                under = [(10.25, 0.4), (10.25, 9.3), (9.55, 11.5), (8.0, 14.05), (5.5, 16.05), (3.0, 17.2)]
                for line in (upper, under):
                    mould(b, TRIM, [(k * x, z) for x, z in line][::-k], 0.24, 0.09)
                niche = lancet(k * 11.6, 0.4, 5.4, 6.9, 0.65, 3)
                pane(b, "dark", niche, -0.01)
                mould(b, TRIM, head(niche), 0.14, 0.06)
                eye = disc(k * 10.35, 12.35, 0.4, 10)
                pane(b, "dark", eye, -0.01)
                mould(b, TRIM, circle(k * 10.35, 12.35, 0.42, 10), 0.12, 0.06, closed=True)
        for (x0, z0), (x1, z1) in zip(back, back[1:]):  # the coping
            b.beam(TRIM, (s * x0, 0, z0 + 0.06), (s * x1, 0, z1 + 0.06), 1.15, 0.2)
    w, d = 2.2, 2.5
    with b.within(Matrix.Translation((s * 14.1, -6.75, 0))):
        for angle, wide, far in sides_of(w, d):
            with b.within(turn(angle) @ Matrix.Translation((0, -far + 0.1, 0))):
                x, high, low = wide / 2 - 0.1, [], []
                if angle != (270 if s > 0 else 90):
                    high, low = [lancet(0, 0.42, 6.6, 10.4, 0.8, 3)], [lancet(0, 0.3, 3.0, 4.4, 0.5, 3)]
                    pane(b, "lattice_dark", high[0], 0.25)
                    pane(b, "dark", low[0], 0.25)
                    mould(b, TRIM, head(lancet(0, 0.5, 6.5, 10.5, 0.9, 3)), 0.15, 0.08)
                    mould(b, TRIM, [(0, 6.6), (0, 10.2)], 0.07, -0.12, 0.25)
                    for z in (7.5, 8.4, 9.3):
                        b.box(TRIM, (-0.42, 0.13, z - 0.03), (0.42, 0.25, z + 0.03), bottom=True)
                pierced(b, STONE, -x, x, 0, 5.6, low, 0.25)
                pierced(b, STONE, -x, x, 5.6, 12.4, high, 0.25)
        corner_posts(b, TRIM, w, d, 0.4, 0, 12.0)
        for z, out, high in ((0, 0, 0.4), (5.3, 0.1, 0.25), (5.55, 0.2, 0.2), (11.75, 0.1, 0.25), (12.0, 0.25, 0.4)):
            course(b, TRIM, w, d, z, high, out)
        spire(b, w + 0.2, d + 0.2, 12.4, 18.0, 0.45, 0.45, 0.11, 4)


def lantern(b):
    """The eight-sided drum with stained glass over the nave, its roof and the cross."""
    x, y, r = 0.1, -6.8, 3.3

    def side(wide):
        holes = []
        for m, picture in ((-0.60, "lattice_pron_saint_orange"), (0.60, "lattice_pron_saint_gold")):
            hole = lancet(m, 0.36, 14.75, 19.2, 0.75)
            painted(b, picture, outline(hole), 0.22)
            mould(b, TRIM, head(lancet(m, 0.44, 14.75, 19.36, 0.88)), 0.14, 0.1)
            mould(b, TRIM, arch(lancet(m, 0.57, 17.9, 19.58, 1.0)), 0.09, 0.14)
            holes.append(hole)
        half = wide / 2
        pierced(b, STONE, -half, half, 12.6, 21.6, holes, 0.22)
        mould(b, TRIM, arch(lancet(0, 1.16, 17.9, 20.75, 1.9, 6)), 0.15, 0.13)
        pane(b, "lattice_glass", disc(0, 20.0, 0.24, 8), -0.02)
        mould(b, TRIM, circle(0, 20.0, 0.27, 8), 0.1, 0.08, closed=True)
        b.box(TRIM, (-half, -0.22, 13.5), (half, 0, 13.75), bottom=True)  # the little gallery
        b.box(TRIM, (-half - 0.05, -0.24, 14.5), (half + 0.05, -0.06, 14.68), bottom=True)
        for i in range(5):
            m = wide * ((i + 0.5) / 5 - 0.5)
            b.box(TRIM, (m - 0.05, -0.2, 13.75), (m + 0.05, -0.1, 14.5), top=False)
        corbels(b, (-half + 0.1, 0), (half - 0.1, 0), 20.85, gap=0.45, out=0.28, high=0.35)

    for i in range(8):
        on_drum(b, 8, r, i, side, x, y)
    for px, py in ring(8, r + 0.02, x=x, y=y):
        b.lathe(TRIM, [(0.16, 13.2), (0.16, 17.75), (0.24, 17.85), (0.24, 18.0), (0.14, 18.1), (0.14, 20.9)], 6, px, py, False)
    drum(b, TRIM, 8, [(r, 21.15), (r + 0.4, 21.25), (r + 0.4, 21.5)], x, y, cap=False)
    round_roof(b, 8, [(r + 0.55, 21.4), (r - 0.35, 22.9), (0.22, 29.4)], x=x, y=y, width=0.55, course=0.5)
    b.tint = (1.12, 0.98, 0.74)
    b.lathe(TRIM, [(0.5, 28.6), (0.62, 28.9), (0.34, 29.2)], 8, x, y)
    with b.within(Matrix.Translation((x, y, 0))):
        b.box(TRIM, (-0.28, -0.28, 29.1), (0.28, 0.28, 34.1), bottom=True)
        b.box(TRIM, (-1.75, -0.26, 31.85), (1.75, 0.26, 32.45), bottom=True)
        for px, pz, wide, tall in ((-1.75, 32.15, 0.16, 0.4), (1.75, 32.15, 0.16, 0.4), (0, 34.1, 0.38, 0.14)):  # thicker ends
            b.box(TRIM, (px - wide, -0.34, pz - tall), (px + wide, 0.34, pz + tall), bottom=True)
    b.tint = 1.0


def blind_arcade(b, x0, x1, z, n, high=2.3):
    """Small columns and round arches against a wall."""
    step = (x1 - x0) / n
    spring, r = z + high - step / 2, step / 2 - 0.02
    for i in range(n + 1):
        b.lathe(TRIM, [(0.15, z), (0.10, z + 0.14), (0.09, spring - 0.2), (0.17, spring)], 6, x0 + i * step, -0.1, False)
    for i in range(n):
        mould(b, TRIM, arch(disc(x0 + (i + 0.5) * step, spring, r, 12)), 0.15, 0.16)
    b.box(TRIM, (x0, -0.22, z + high + 0.06), (x1, 0, z + high + 0.22), bottom=True)
    b.box(TRIM, (x0, -0.2, z - 0.25), (x1, 0, z), bottom=True)


def doorway(b):
    """The way in: a passage 2.7 cells deep that ends in darkness; returns its hole."""
    hole = lancet(0, 1.1, 0.0, 4.2, 1.7, 5)
    reveal(b, STONE, hole, 2.6, 0.3)
    b.face("paving", [(-1.1, 0, 0.02), (1.1, 0, 0.02), (1.1, 2.6, 0.02), (-1.1, 2.6, 0.02)])
    pane(b, "dark", hole, 2.6)
    for grow, out in ((0.12, 0.1), (0.34, 0.06), (0.54, 0.1)):
        mould(b, TRIM, head(lancet(0, 1.1 + grow, 0, 4.2 + grow * 1.2, 1.7 + grow, 5)), 0.2, out)
    return hole


def front_gable(b):
    """The upper part of the front with the great rose and two small ones; its edge slopes like the roof."""
    def edge(x):
        return min(13.6, 10.8 + (5.6 - abs(x)) * 2.8 / 3.8)
    rose = disc(0, 10.75, 2.0, 28)
    holes = [rose, wheel(b, -3.35, 9.75, 0.72, 12, 14), wheel(b, 3.35, 9.75, 0.72, 12, 14)]
    stops = sorted({-5.6, 5.6, -1.8, 1.8} | {x for hole in holes for x, _, _ in hole})
    for p, q in zip(stops, stops[1:]):
        hole = next((h for h in holes if h[0][0] < (p + q) / 2 < h[-1][0]), None)
        if hole:
            (pl, ph), (ql, qh) = edges_at(hole, p), edges_at(hole, q)
            b.face(STONE, [(p, 0, 8.0), (q, 0, 8.0), (q, 0, ql), (p, 0, pl)])
            b.face(STONE, [(p, 0, ph), (q, 0, qh), (q, 0, edge(q)), (p, 0, edge(p))])
        else:
            b.face(STONE, [(p, 0, 8.0), (q, 0, 8.0), (q, 0, edge(q)), (p, 0, edge(p))])
    for hole in holes:
        reveal(b, TRIM, hole, 0.3)
    z, r, rim = 10.75, 2.0, outline(rose)
    for s in (-1, 1):  # the picture holds the left half; the right one is its mirror image
        half = sorted(((x, h) for x, h in rim if s * x >= -1e-6), key=lambda q: s * math.atan2(q[1] - z, s * q[0]))
        b.face("lattice_pron_rose", [(x, 0.2, h) for x, h in half], [(1 - abs(x) / r, (h - z + r) / (2 * r)) for x, h in half])
    mould(b, TRIM, circle(0, z, r + 0.1, 28), 0.26, 0.14, closed=True)
    mould(b, TRIM, circle(0, z, 0.42, 14), 0.14, -0.04, 0.2, closed=True)
    for s in (-1, 1):  # dentils under the sloping edge
        mould(b, TRIM, [(s * 5.75, 10.65), (s * 1.75, 13.6)][::-s], 0.34, 0.3)
        for i in range(9):
            t = (i + 0.5) / 9
            x, h = s * (5.4 - 3.6 * t), 10.45 + 2.75 * t
            b.box(TRIM, (x - 0.12, -0.2, h - 0.2), (x + 0.12, 0, h + 0.12), bottom=True)
    mould(b, TRIM, [(-1.85, 13.5), (1.85, 13.5)], 0.34, 0.3)


def pediment(b):
    """The carved triangle on four columns before the door."""
    with b.within(Matrix.Translation((0, -12.45, 0))):
        painted(b, "pron_tympanum", [(-5.35, 5.12), (5.35, 5.12), (0, 8.0)], -0.28)
        b.box(TRIM, (-5.55, -0.38, 4.85), (5.55, 0.35, 5.12), bottom=True)
        for s in (-1, 1):
            line = [(s * 5.55, 5.08), (0, 8.12)][::-s]
            mould(b, TRIM, line, 0.3, 0.38, 0.35)
            mould(b, "timber", [(x, z + 0.2) for x, z in line], 0.12, 0.46, 0.35)
        for x in (-5.05, -1.55, 1.55, 5.05):
            b.lathe(TRIM, [(0.35, 0), (0.35, 0.22), (0.30, 0.3), (0.27, 0.5), (0.24, 4.2), (0.28, 4.3), (0.26, 4.4), (0.40, 4.75)], 10,
                    x, 0, False)
            b.box(TRIM, (x - 0.4, -0.38, 4.7), (x + 0.4, 0.35, 4.88), bottom=True)


def west_front(b):
    """The gabled block before the nave, with the doorway, the roses and the pediment."""
    with wall_at(b, 0, 0, -12.1):
        lights = [lancet(m, 0.3, 2.0, 3.9, 0.5, 3) for m in (-3.95, -2.85, 2.85, 3.95)]
        pierced(b, STONE, -5.6, 5.6, 0, 8.0, [*lights, doorway(b)], 0.3)
        for hole in lights:
            m = hole[0][0] + 0.3
            pane(b, "lattice_dark", hole, 0.3)
            mould(b, TRIM, head(lancet(m, 0.38, 1.95, 4.0, 0.6, 3)), 0.14, 0.08)
            b.box(TRIM, (m - 0.5, -0.1, 1.8), (m + 0.5, 0.3, 2.0), bottom=True)
        blind_arcade(b, -5.4, 5.4, 5.3, 10)
        bands(b, -5.6, -1.75, (0, 0.1, 0.45))
        bands(b, 1.75, 5.6, (0, 0.1, 0.45))
        bands(b, -5.7, 5.7, (8.0, 0.16, 0.25), (8.25, 0.3, 0.22))
        front_gable(b)
    pediment(b)
    for angle, s in ((90, 1), (270, -1)):
        with wall_at(b, angle, s * 5.5, -10.5):
            b.face(STONE, [(-1.7, 0, 0), (1.7, 0, 0), (1.7, 0, 10.8), (-1.7, 0, 10.8)])
            blind_arcade(b, -1.5, 1.5, 5.3, 3)
            bands(b, -1.7, 1.7, (0, 0.1, 0.45), (8.0, 0.16, 0.25), (8.25, 0.3, 0.22))
            cornice(b, -1.7, 1.7, 9.7)
        y0, y1 = (-12.35, -8.8) if s > 0 else (-8.8, -12.35)
        boarded(b, [(s * 5.95, y0, 10.6), (s * 5.95, y1, 10.6), (s * 1.8, y1, 13.62), (s * 1.8, y0, 13.62)], 0.9)
    b.box(TRIM, (-1.85, -12.4, 13.5), (1.85, -8.8, 13.7))


def smoke_stack(b):
    """The tapering stack behind the ridge."""
    with b.within(Matrix.Translation((-0.1, 10.75, 0))):
        low, high = ([(x * w, y * d, z) for x, y in ((-1, -1), (1, -1), (1, 1), (-1, 1))] for w, d, z in ((1.6, 1.35, 11.0), (1.2, 1.2, 17.2)))
        for i in range(4):
            b.face(STONE, [low[i], low[i - 3], high[i - 3], high[i]])
        b.box(TRIM, (-1.4, -1.4, 17.1), (1.4, 1.4, 17.5), bottom=True)
        b.box("dark", (-0.75, -0.75, 17.4), (0.75, 0.75, 17.53))


@stands_for("대성당")
def cathedral(b):
    """The gothic cathedral: nave, bell towers, lantern, flying buttresses and the west front."""
    first = len(b.faces)
    for s, angle in ((1, 90), (-1, 270)):
        with wall_at(b, angle, s * 5.9, -2.3):
            aisle_wall(b, 13.0, "rhrh" if s > 0 else "hrhr", (-3.25, 3.25))
        with wall_at(b, 0, s * 7.7, 4.3):
            aisle_wall(b, 3.4, "g", (0,))
        with wall_at(b, angle, s * 9.4, 8.2):
            b.face(STONE, [(-4, 0, 0), (4, 0, 0), (4, 0, 10.8), (0, 0, 15.8), (-4, 0, 10.8)])
        bell_tower(b, s)
        flying_buttress(b, s)
    with wall_at(b, 180, 0, 12.1):
        aisle_wall(b, 18.8, "rhgghr", (-6.7, -2.4, 2.4, 6.7))
    with wall_at(b, 0, 0, -8.7):
        b.face(STONE, [(-6, 0, 0), (6, 0, 0), (6, 0, 10.8), (0, 0, 16.0), (-6, 0, 10.8)])
        for s in (-1, 1):
            mould(b, TRIM, [(s * 6.4, 10.5), (0, 16.1)][::-s], 0.34, 0.16)
    west_front(b)
    lantern(b)
    smoke_stack(b)
    z, top = 10.5, 16.0
    boarded(b, [(6.35, -8.9, z), (6.35, 3.5, z), (0, 8.2, top), (0, -8.9, top)])
    boarded(b, [(-6.35, 3.5, z), (-6.35, -8.9, z), (0, -8.9, top), (0, 8.2, top)])
    boarded(b, [(-9.6, 3.5, z), (9.6, 3.5, z), (9.6, 8.2, top), (-9.6, 8.2, top)])
    boarded(b, [(9.6, 12.8, z), (-9.6, 12.8, z), (-9.6, 8.2, top), (9.6, 8.2, top)])
    ridge(b, "deck", (0, -4.0, top + 0.1), (0, 8.2, top + 0.1), 0.26)
    ridge(b, "deck", (-9.6, 8.2, top + 0.1), (9.6, 8.2, top + 0.1), 0.26)
    for a, c in (((6.4, -8.8), (6.4, 3.4)), ((-6.4, -8.8), (-6.4, 3.4)), ((-9.6, 12.85), (9.6, 12.85)), ((6.4, 3.45), (9.6, 3.45)),
                 ((-9.6, 3.45), (-6.4, 3.45))):  # pale gutters
        b.beam(TRIM, (*a, z), (*c, z), 0.3, 0.28)
    for mat, tint in ((STONE, (0.95, 0.98, 0.98)), (TRIM, (1.0, 0.94, 0.84)), ("roof_brown", (0.54, 0.62, 0.64)), ("deck", (0.80, 0.92, 0.96)),
                      ("lattice_dark", (0.5, 0.5, 0.5))):
        aged(b, first, tint, mat)


# --- the library -----------------------------------------------------------

VAULT = [(4.4, 5.4), (4.12, 6.2), (3.6, 6.9), (3.0, 7.5), (2.3, 8.0), (1.2, 8.42), (0, 8.6)]  # the hall's round roof: (x, z)


def both_sides(half):
    """From the left foot over the top to the right foot, for a right half that ends at x = 0."""
    return [(-x, z) for x, z in half] + [(x, z) for x, z in half[-2::-1]]


def reach_at(half, z):
    """How far from the middle the outline `half` lies at a height."""
    for (x0, z0), (x1, z1) in zip(half, half[1:]):
        if z0 <= z <= z1:
            return x0 + (x1 - x0) * (z - z0) / (z1 - z0)
    return half[0][0]


def over(b, mat, line, y0, y1, size, lift=0.0, whole=False):
    """Bends a strip of wall or picture over an outline, from y0 to y1. whole: the picture's height spans the strip."""
    run = 0.0
    for (p, pz), (q, qz) in zip(line, line[1:]):
        end = run + math.hypot(q - p, qz - pz) / size
        v0, v1 = (0, 1) if whole else (y0 / size, y1 / size)
        b.face(mat, [(p, y0, pz + lift), (q, y0, qz + lift), (q, y1, qz + lift), (p, y1, pz + lift)], [(run, v0), (end, v0), (end, v1), (run, v1)])
        run = end


def slit(b, m, low, high):
    """A small barred window that lies on the wall."""
    hole = oblong(m - 0.18, m + 0.18, low, high)
    pane(b, "lattice_dark", hole, -0.02)
    mould(b, "timber", [*head(hole), hole[0][:2]], 0.08, 0.06)
    mould(b, "white_wood", [(m, low), (m, high)], 0.04, 0.04)
    for k in (1, 2):
        z = low + (high - low) * k / 3
        mould(b, "white_wood", [(m - 0.18, z), (m + 0.18, z)], 0.04, 0.04)


def bare_patches(b, x0, x1, z0, z1, n, seed):
    """Where the plaster has fallen off and the bricks show."""
    rng = random.Random(seed)
    for _ in range(n):
        m, z, size = rng.uniform(x0, x1), rng.uniform(z0, z1), rng.uniform(0.18, 0.38)
        line = []
        for i in range(9):
            a, r = 2 * math.pi * i / 9, size * rng.uniform(0.6, 1.15)
            line.append((m + 1.5 * r * math.cos(a), -0.015, z + r * math.sin(a)))
        b.face("cream_brick", line)


def reading_tower(b):
    """The six-sided tower behind the hall with its tiled dome and the golden light on top."""
    r, y = 4.4, 2.4

    def wall(i):
        def draw(wide):
            half = wide / 2
            if i < 3:  # the others stand inside the hall
                framed(b, -half, half, 0, 2.2, [("v", 1)])
                framed(b, -half, half, 2.2, 5.0, [("w", 1.1), ("", 0.8)], sill=0.45)
                slit(b, half * 0.48, 3.0, 3.9)
            m = -half * 0.35
            hole = lancet(m, 0.52, 5.85, 7.9, 0.52)
            pierced(b, "lime_wall", -half, half, 5.0, 8.95, [hole], 0.2, TRIM)
            pane(b, "lattice_glass", hole, 0.18)
            mould(b, TRIM, head(hole), 0.24, 0.1)
            mould(b, TRIM, arch(lancet(m, 0.72, 5.85, 8.12, 0.72)), 0.12, 0.16)
            mould(b, "white_wood", [(m, 5.85), (m, 7.85)], 0.07, -0.08, 0.18)
            for z in (6.4, 6.9, 7.35):
                b.box("white_wood", (m - 0.5, 0.09, z - 0.03), (m + 0.5, 0.17, z + 0.03), bottom=True)
            b.box(TRIM, (m - 0.8, -0.2, 5.67), (m + 0.8, 0.18, 5.85), bottom=True)
            bare_patches(b, half * 0.2, half * 0.8, 5.6, 8.0, 3, i + 4)
            corbels(b, (-half + 0.1, 0), (half - 0.1, 0), 8.35, "timber", gap=0.5, out=0.24, high=0.4)
            b.box("timber", (-half - 0.1, -0.28, 8.75), (half + 0.1, 0, 8.95), bottom=True)
        return draw

    for i in (0, 1, 2, 3, 5):
        on_drum(b, 6, r, i, wall(i), 0, y, 0)
    for px, py in ring(6, r, 0, 0, y)[:4]:
        b.lathe("timber", [(0.2, 0), (0.2, 5.0)], 6, px, py, False)
    first = len(b.faces)
    round_roof(b, 6, [(4.6, 8.9), (4.38, 9.8), (4.12, 10.6), (3.75, 11.25), (3.2, 11.9), (2.5, 12.5), (1.8, 12.95)], y=y, start=0, width=0.5,
               course=0.46)
    aged(b, first, (0.88, 0.78, 0.78), None, 0.6)
    b.tint = (0.42, 0.34, 0.30)
    for low, rows in ((8.9, (0.10, 0.30)), (9.25, (0.06, 0.14))):  # mouldings round the foot of the dome
        drum(b, TRIM, 6, [(4.66 - (low - 8.9) * 0.2 + out, low + k * 0.14) for k, out in enumerate((0, rows[0], 0))], 0, y, 0, cap=False)
    drum(b, TRIM, 6, [(1.95, 12.8), (2.0, 12.98), (1.75, 13.05), (1.62, 13.1)], 0, y, 0, cap=False)
    b.tint = 0.75
    drum(b, TRIM, 6, [(1.62, 13.02), (1.62, 13.16), (1.46, 13.2)], 0, y, 0, cap=False)
    b.tint = 1.0
    low, high = ring(6, 1.5, 0, 0, y), ring(6, 1.0, 0, 0, y)
    for i in range(6):
        j = (i + 1) % 6
        b.quad("pron_stripes", (*low[i], 13.12), (*low[j], 13.12), (*high[j], 13.62), (*high[i], 13.62), (0, 0.6))
        b.face("lattice_pron_gold", [(*high[i], 13.62), (*high[j], 13.62), (0, y, 14.05)],
               [(0.5 + p / 2.0, 0.5 + (q - y) / 1.74) for p, q in (high[i], high[j], (0, y))])


def library_porch(b):
    """The gabled entrance with a fan window over the door."""
    half = [(2.95, 3.75), (2.75, 4.7), (2.4, 5.45), (1.25, 6.12), (0, 6.6)]
    with wall_at(b, 0, 0, -5.7):
        door = [(-1.4, 0.2, 3.4), (0, 0.2, 4.2), (1.4, 0.2, 3.4)]
        pierced(b, "cream_brick", -2.5, 2.5, 0, 4.3, [door], 1.5, "timber")
        pane(b, "dark", door, 1.49)
        b.face("cream_brick", [(-2.5, 0, 4.3), (2.5, 0, 4.3), (2.2, 0, 5.4), (0, 0, 6.3), (-2.2, 0, 5.4)])
        mould(b, "timber", [(-1.62, 0), (-1.62, 3.52), (0, 4.46), (1.62, 3.52), (1.62, 0)], 0.3, 0.1)
        mould(b, "white_wood", [(-1.43, 0.2), (-1.43, 3.4), (0, 4.22), (1.43, 3.4), (1.43, 0.2)], 0.1, 0.06, 0.1)
        b.box(TRIM, (-1.47, -0.1, 0), (1.47, 0, 0.2))
        fan = [(0.348, 0.498), (0.352, 0.455), (0.375, 0.405), (0.395, 0.388), (0.435, 0.355), (0.49, 0.345), (0.51, 0.345), (0.565, 0.355),
               (0.605, 0.388), (0.625, 0.405), (0.648, 0.455), (0.652, 0.498), (0.555, 0.498), (0.5, 0.462), (0.445, 0.498)]
        place = [((u - 0.5) * 7.6, 4.28 + (0.5 - v) * 7.6) for u, v in fan]
        b.face("lattice_pron_fan", [(x, -0.03, z) for x, z in reversed(place)], [((u - 0.34) / 0.32, (0.505 - v) / 0.165) for u, v in reversed(fan)])
        mould(b, TRIM, place[:12], 0.12, 0.1)
        for s in (-1, 1):
            b.box("timber", (s * 2.38 - 0.14, -0.06, 0), (s * 2.38 + 0.14, 0, 4.5), grain="turn")
            b.box("timber", (min(s * 1.75, s * 2.3), -0.05, 1.75), (max(s * 1.75, s * 2.3), 0, 2.05), bottom=True)
    for angle, s in ((90, 1), (270, -1)):
        with wall_at(b, angle, s * 2.5, -4.95):
            framed(b, -0.75, 0.75, 0, 4.3, [("", 1)])
            b.box("timber", (-0.75, -0.08, 1.75), (0.75, 0, 2.05), bottom=True)
    first = len(b.faces)
    with b.within(turn(90)):
        roof(b, -6.0, -4.15, both_sides(half), seed=5)
    aged(b, first, (0.90, 0.76, 0.76), None, 0.7)


def open_book(b):
    """The great open book that leans on the hall's roof."""
    page = [(0, -5.14, 8.56), (0.3, -5.30, 8.78), (0.8, -5.36, 8.88), (1.4, -5.34, 8.84), (2.1, -5.25, 8.70), (2.65, -5.07, 8.44), (3.0, -4.9, 8.2)]
    back, down = Vector((0, 3.5, 2.42)), Vector((0, 0.30, -0.55))
    top = [Vector((-x, y, z)) for x, y, z in page[:0:-1]] + [Vector(p) for p in page]
    below = [Vector((p.x, -4.92, 8.22)) + down * 0.62 + Vector((0, 0, abs(p.x) * -0.07)) for p in top]
    for (a, c), (d, e) in zip(zip(top, top[1:]), zip(below, below[1:])):
        b.face("pron_book", [a, c, c + back, a + back], [(0.5 + a.x / 6, 0), (0.5 + c.x / 6, 0), (0.5 + c.x / 6, 1), (0.5 + a.x / 6, 1)])
        for k in range(4):  # the edges of the leaves
            b.tint = ((1.0, 0.94, 0.80), (0.72, 0.66, 0.54))[k % 2]
            a0, c0, a1, c1 = d.lerp(a, k / 4), e.lerp(c, k / 4), d.lerp(a, (k + 1) / 4), e.lerp(c, (k + 1) / 4)
            b.face("paper", [a0, c0, c1, a1])
            b.face("paper", [c0 + back, a0 + back, a1 + back, c1 + back])
        b.tint = 1.0
    for k in range(4):
        b.tint = ((1.0, 0.94, 0.80), (0.72, 0.66, 0.54))[k % 2]
        for flat, high, flip in ((below[-1], top[-1], False), (below[0], top[0], True)):
            p, q = flat.lerp(high, k / 4), flat.lerp(high, (k + 1) / 4)
            side = [p, p + back, q + back, q]
            b.face("paper", side[::-1] if flip else side)
    b.tint = 1.0
    along, thick = back.normalized() * 0.1, down.normalized() * 0.12
    for s in (-1, 1):  # two boards of worn leather
        p, q = Vector((0, below[6].y, below[6].z)), Vector((s * 3.1, below[-1].y, below[-1].z))
        board = [p - along, q - along, q + back + along, p + back + along][::s]
        low = [v + thick for v in board]
        b.face("brown_wood", board)
        b.face("brown_wood", low[::-1])
        for i in range(4):
            b.face("brown_wood", [low[i], low[i - 3], board[i - 3], board[i]])


def book_arm(b, s):
    """One of the two curved piers that carry the book; s: -1 west, 1 east."""
    stages = [[Vector(p) for p in stage] for stage in (
        ((5.6, -6.15, 0), (6.0, -6.15, 0), (6.6, -1.3, 0), (6.2, -1.3, 0)), ((5.3, -4.5, 3.4), (5.7, -4.5, 3.4), (6.2, -1.5, 3.4), (5.8, -1.5, 3.4)),
        ((4.2, -3.5, 6.9), (4.6, -3.6, 6.9), (5.0, -2.1, 6.9), (4.6, -2.0, 6.9)), ((2.8, -3.4, 8.6), (2.8, -3.4, 9.1), (2.8, -3.0, 9.4), (2.8, -2.8, 9.1)))]

    def at(t, i, grow=0.0):
        n = min(int(t), 2)
        f, (p, q) = t - n, (stages[n][i], stages[n + 1][i])
        if n == 0:
            spot = p.lerp(q, f)  # straight where people walk by
        else:
            m0 = (q - stages[n - 1][i]) / 2
            m1 = (stages[min(n + 2, 3)][i] - p) / 2 if n < 2 else q - p
            spot = p * (2 * f ** 3 - 3 * f ** 2 + 1) + m0 * (f ** 3 - 2 * f ** 2 + f) + q * (3 * f ** 2 - 2 * f ** 3) + m1 * (f ** 3 - f ** 2)
        spot += Vector(((1 if i in (1, 2) else -1) * grow, (-1 if i in (0, 1) else 1) * grow, 0))
        return Vector((s * spot.x, spot.y, spot.z))

    def stretch(mat, t0, t1, grow=0.0, size=None, caps=False):
        low, high = ([at(t, i, grow) for i in range(4)] for t in (t0, t1))
        for i in range(4):
            j = (i + 1) % 4
            points = [low[i], low[j], high[j], high[i]]
            uvs = None
            if size and i in (1, 3):
                uvs = [(q.y / size, v) for q, v in zip(points, (0, 0, 1, 1))]
            kind = mat if not size or i in (1, 3) else "lime_wall"
            b.face(kind, points if s > 0 else points[::-1], uvs if s > 0 or not uvs else uvs[::-1])
        if caps:
            b.face(mat, high if s > 0 else high[::-1])
            b.face(mat, low[::-1] if s > 0 else low)

    b.tint = (0.46, 0.33, 0.28)
    stretch("cream_brick", 0, 0.30)
    b.tint = 0.8
    stretch(TRIM, 0.30, 0.37)
    b.tint = 1.0
    for t0, t1 in ((0.37, 0.7), (0.7, 1.0), (1.0, 1.25), (1.6, 1.8), (1.8, 2.0), (2.0, 2.25), (2.25, 2.5), (2.5, 2.75), (2.75, 3.0)):
        stretch("lime_wall", t0, t1)
    stretch("pron_scroll", 1.25, 1.6, 0.01, size=4.2)
    b.tint = 0.8
    stretch(TRIM, 1.22, 1.27, 0.06, caps=True)
    stretch(TRIM, 1.58, 1.63, 0.06, caps=True)
    b.tint = 1.0


@stands_for("도서관")
def library(b):
    """The library: a vaulted hall under an open book, with a domed reading tower behind."""
    line = both_sides(VAULT)
    with wall_at(b, 0, 0, -4.2):
        for s in (-1, 1):
            x0, x1 = sorted((s * 2.5, s * 4.38))
            framed(b, x0, x1, 0, 2.2, [("x", 1)])
            b.tint = (1.05, 1.0, 0.98)
            b.face("cream_brick", [(x0, 0, 2.2), (x1, 0, 2.2), (x1, 0, 5.4), (x0, 0, 5.4)])
            slit(b, s * 3.5, 3.1, 4.1)
        b.face("cream_brick", [(x, 0, z) for x, z in reversed(line)])
        b.tint = 1.0
        mould(b, "timber", [(-4.17, 2.2), *[(x * 0.945, z - 0.2) for x, z in line], (4.17, 2.2)], 0.5, 0.14)
        low, high = reach_at(VAULT, 6.35) - 0.4, reach_at(VAULT, 7.35) - 0.45
        b.face("pron_scroll", [(-low, -0.04, 6.35), (low, -0.04, 6.35), (high, -0.04, 7.35), (-high, -0.04, 7.35)],
               [(0.5 + x / 4.0, v) for x, v in ((-low, 0), (low, 0), (high, 1), (-high, 1))])
        for z, half in ((6.2, low + 0.1), (7.32, high)):
            b.box(TRIM, (-half, -0.14, z), (half, 0, z + 0.16), bottom=True)
        corbels(b, (-low, 0), (low, 0), 5.75, "timber", gap=0.45, out=0.2, high=0.42)
    for angle, s in ((90, 1), (270, -1)):
        with wall_at(b, angle, s * 4.4, -0.9):
            framed(b, -3.3, 3.3, 0, 2.2, [("v", 1), ("v", 1)])
            framed(b, -3.3, 3.3, 2.2, 5.45, [("w", 1.2), ("", 1), ("w.", 1.2), ("", 0.6)], sill=0.5, head=0.75)
            slit(b, -0.6, 3.1, 4.1)
    over(b, "cream_brick", line, -4.22, 2.4, 4)
    over(b, "pron_stripes", line, -4.05, -3.45, 3.4, 0.05, whole=True)
    over(b, "timber", line, -4.36, -4.05, 3, 0.08)
    over(b, "timber", line, -3.45, -3.30, 3, 0.06)
    reading_tower(b)
    library_porch(b)
    open_book(b)
    for s in (-1, 1):
        book_arm(b, s)
    rimmed(b, ("cream_brick", "lime_wall"))
    for mat, tint in (("cream_brick", (0.95, 0.93, 0.88)), ("lime_wall", (0.94, 0.92, 0.88)), ("lattice_glass", (0.62, 0.62, 0.85))):
        aged(b, 0, tint, mat)


# --- the merchants' halls --------------------------------------------------

@stands_for("상인협회02")
def merchants_tower(b):
    """A round tower of eight sides with a balcony over the door and a dome of teal tiles."""
    y = 0.2

    def wall(i):
        def draw(wide):
            half, front = wide / 2, i == 0
            b.tint = (0.93, 0.92, 0.84)
            holed(b, "cream_brick", -half, half, 0, 5.2, [(-1.17, 1.17, 0.3, 3.4)] if front else [(-0.34, 0.34, 1.3, 2.7)] if i == 4 else [],
                  1.6 if front else 0.2, "timber" if front else None, "dark" if front else None)
            holed(b, "cream_brick", -half, half, 5.2, 9.5, [(-0.5, 0.5, 5.4, 8.1, True)] if front else [(-0.55, 0.55, 6.25, 7.75)] if i == 4 else [],
                  0.2, None, None)
            b.tint = (0.80, 0.75, 0.64)
            small = lancet(0, 0.19, 10.0, 11.0, 0.3, 3)
            pierced(b, "cream_brick", -half, half, 9.5, 11.7, [small], 0.16)
            b.tint = 1.0
            pane(b, "lattice_glass", small, 0.15)
            mould(b, "white_wood", head(small), 0.09, 0.06)
            mould(b, "white_wood", [(0, 10.0), (0, 10.95)], 0.05, -0.08, 0.15)
            for z in (10.3, 10.6):
                mould(b, "white_wood", [(-0.18, z), (0.18, z)], 0.05, -0.08, 0.15)
            if front:
                window(b, -0.5, 0.5, 5.4, 8.1, True, frame="white_wood", shutters="shutter_cream", bars=3)
                mould(b, TRIM, arch(lancet(0, 0.68, 5.4, 8.3, 0.68)), 0.16, 0.14)
            if i == 4:
                window(b, -0.55, 0.55, 6.25, 7.75, frame="white_wood", shutters="shutter_cream")
                window(b, -0.34, 0.34, 1.3, 2.7, frame="white_wood")
            edge = half + 0.03
            for z, high in ((0, 0.28), (3.35, 0.36), (5.55, 0.4)):
                if not front:
                    b.box("timber", (-edge, -0.08, z), (edge, 0, z + high), bottom=z > 0)
            b.box(TRIM, (-edge, -0.08, 9.3), (edge, 0, 9.45), bottom=True)
            b.box(TRIM, (-edge - 0.04, -0.16, 9.45), (edge + 0.04, 0, 9.62), bottom=True)
            b.tint = (0.80, 0.72, 0.58)
            corbels(b, (-half + 0.05, 0), (half - 0.05, 0), 11.15, gap=0.36, out=0.18, high=0.42)
            b.tint = 1.0
        return draw

    corners = [(-1.2, -2.4), (1.2, -2.4), (2.6, -0.9), (2.6, 1.3), (1.2, 2.8), (-1.2, 2.8), (-2.6, 1.3), (-2.6, -0.9)]
    for i, (p, q) in enumerate(zip(corners, corners[1:] + corners[:1])):
        with b.within(turn(math.degrees(math.atan2(q[1] - p[1], q[0] - p[0])), (p[0] + q[0]) / 2, (p[1] + q[1]) / 2)):
            wall(i)(math.dist(p, q))
    rimmed(b, ("cream_brick",), 0.15, 0.36)
    merchants_door(b)
    foot = [(3.0, 11.55), (3.0, 11.65), (2.92, 12.3)]
    drum(b, TRIM, 8, [(2.85, 11.5), *foot[:2]], 0, y, cap=False)
    picture_band(b, "pron_dome_low", 8, *foot[1], *foot[2], y)
    shape = [(2.9, 12.25), (2.83, 12.9), (2.67, 13.45), (2.42, 13.95), (2.08, 14.4), (1.72, 14.76)]
    first = len(b.faces)
    round_roof(b, 8, shape, TRIM, y=y, width=0.36, course=0.3, hips=False)
    aged(b, first, (0.31, 0.59, 0.88), TRIM, 0.6)  # pale teal glaze, worn
    crown = [(1.80, 14.74), (1.30, 15.10), (0.80, 15.38), (0.36, 15.75)]
    for k in range(3):
        picture_band(b, "pron_dome_high", 8, *crown[k], *crown[k + 1], y, (k / 3, (k + 1) / 3))
    b.lathe("verdigris", [(0.36, 15.72), (0.24, 15.95), (0.17, 16.2), (0.15, 16.75), (0.30, 16.95), (0.34, 17.15), (0.28, 17.35), (0.13, 17.5),
                          (0.11, 17.7), (0.0, 19.4)], 10, 0, y, False)


def picture_band(b, mat, sides, r0, z0, r1, z1, y, v=(0, 1)):
    """A picture on every face of a ring round a dome."""
    low, high = ring(sides, r0, y=y), ring(sides, r1, y=y)
    for i in range(sides):
        j = (i + 1) % sides
        b.quad(mat, (*low[i], z0), (*low[j], z0), (*high[j], z1), (*high[i], z1), (0.5 * (i % 2), 0.5 * (i % 2) + 0.5), v)


def merchants_door(b):
    """Pilasters, the carved board and the balcony on the tower's south side."""
    with wall_at(b, 0, 0, -2.4):
        b.box(TRIM, (-1.2, -0.06, 0), (1.2, 0.05, 0.3))
        for s in (-1, 1):
            for x, out in ((1.2, 0.05), (1.13, 0.08)):
                b.box(TRIM, (s * x - 0.04, -out, 0.3), (s * x + 0.04, 0.05, 3.4))
        for z, half, out, high in ((3.4, 1.26, 0.14, 0.2), (3.6, 1.33, 0.24, 0.16), (3.76, 1.4, 0.32, 0.12), (4.82, 1.4, 0.3, 0.14)):
            b.box(TRIM, (-half, -out, z), (half, 0.35, z + high), bottom=True)
        b.box(TRIM, (-1.3, -0.2, 3.88), (1.3, 0.35, 4.82))
        b.quad("pron_trade_board", (-1.27, -0.22, 3.95), (1.27, -0.22, 3.95), (1.27, -0.22, 4.78), (-1.27, -0.22, 4.78))
    plan = [(-1.55, -1.85), (-1.55, -2.5), (-0.8, -2.9), (0.8, -2.9), (1.55, -2.5), (1.55, -1.85)]
    b.tint = (1.0, 0.84, 0.74)
    for grow, z0, z1 in ((0.92, 5.0, 5.12), (1.0, 5.12, 5.26)):
        line = [(x * grow, y * grow) for x, y in plan]
        b.face(TRIM, [(*p, z1) for p in line])
        b.face(TRIM, [(*p, z0) for p in reversed(line)])
        for p, q in zip(line, line[1:]):
            b.face(TRIM, [(*p, z0), (*q, z0), (*q, z1), (*p, z1)])
    rail = [(x * 0.96, y * 0.97) for x, y in plan]
    for p, q in zip(rail, rail[1:]):
        b.beam(TRIM, (*p, 6.04), (*q, 6.04), 0.18, 0.12)
        b.beam(TRIM, (*p, 5.32), (*q, 5.32), 0.15, 0.1)
        n = max(2, round(math.dist(p, q) / 0.27))
        for i in range(1, n):
            x, y = (p[k] + (q[k] - p[k]) * i / n for k in (0, 1))
            b.lathe(TRIM, [(0.04, 5.36), (0.085, 5.52), (0.035, 5.74), (0.06, 5.98)], 6, x, y, False)
    for x, y in rail[1:5]:
        b.box(TRIM, (x - 0.09, y - 0.09, 5.26), (x + 0.09, y + 0.09, 6.16))
    b.tint = 1.0


def crowned_window(b, m, low, high, half=0.62):
    """The stone frame of an upper window: two pilasters, a sill on brackets and a curved gable."""
    for s in (-1, 1):
        b.box(TRIM, (m + s * half - 0.09, -0.14, low), (m + s * half + 0.09, 0, high), top=False)
        b.box(TRIM, (m + s * half - 0.08, -0.2, low - 0.32), (m + s * half + 0.08, 0, low - 0.1), bottom=True)
    b.box(TRIM, (m - half - 0.2, -0.24, low - 0.1), (m + half + 0.2, 0, low + 0.04), bottom=True)
    b.box(TRIM, (m - half - 0.22, -0.22, high), (m + half + 0.22, 0, high + 0.12), bottom=True)
    wide = half + 0.18
    bow = [(m + wide * x, high + 0.14 + 0.34 * (1 - x * x)) for x in (-1, -0.6, -0.2, 0.2, 0.6, 1)]
    b.face(TRIM, [(m - wide, -0.1, high + 0.1), (m + wide, -0.1, high + 0.1), *[(x, -0.1, z) for x, z in reversed(bow)]])
    mould(b, TRIM, bow, 0.13, 0.26)


def roof_window(b, x, y):
    """A small gabled window on a steep south slope, its front at y."""
    half, z0, z1, top = 0.6, 6.6, 8.05, 8.62
    with b.within(Matrix.Translation((x, y, 0))):
        holed(b, "cream_brick", -half, half, z0, z1, [(-0.36, 0.36, 7.05, 7.9)], 0.16, None, None)
        window(b, -0.36, 0.36, 7.05, 7.9, frame="white_wood", deep=0.12)
        b.face("cream_brick", [(-half, 0, z1), (half, 0, z1), (0, 0, top)])
        for s in (-1, 1):
            side = [(s * half, 0, z0), (s * half, 1.4, z0), (s * half, 1.4, z1), (s * half, 0, z1)]
            b.face("cream_brick", side[::s])
        with b.within(turn(90)):
            roof(b, -0.14, 1.7, [(-half - 0.14, z1 - 0.08), (0, top + 0.06), (half + 0.14, z1 - 0.08)], seed=round(x * 7) + 20, barge=None, top=False)
            ridge(b, TRIM, (-0.16, 0, top + 0.1), (1.6, 0, top + 0.1), 0.11)
        for s in (-1, 1):
            b.beam("silk_gold", (s * (half + 0.15), -0.14, z1 - 0.1), (s * (half + 0.15), 1.0, z1 - 0.1), 0.06, 0.07)


@stands_for("상인협회01")
def merchants_house(b):
    """Two wings under steep roofs; the door and a stone portrait are in the south gable."""
    floor, eaves, top = 3.1, 6.2, 9.5
    first, grey = len(b.faces), "cream_brick"

    def upper(half, *middles):
        """The wall of the upper storey with crowned windows."""
        framed(b, -half, half, floor, eaves, [("", 1)], grey)
        for m in middles:
            hole = lancet(m, 0.42, 3.85, 5.0, 0.42)
            pane(b, "lattice_glass", hole, -0.03)
            mould(b, "white_wood", head(hole), 0.12, 0.09)
            mould(b, "white_wood", [(m, 3.85), (m, 4.95)], 0.06, 0.07)
            for z in (4.15, 4.45, 4.75):
                mould(b, "white_wood", [(m - 0.4, z), (m + 0.4, z)], 0.05, 0.07)
            crowned_window(b, m, 3.8, 5.1)

    with wall_at(b, 270, -4.6, 0):
        framed(b, -4.8, 4.8, 0, floor, [("w", 1), ("^", 0.9), ("w", 1)], grey, sill=1.0, head=0.7)
        upper(4.8, -3.1, 0, 3.1)
    with wall_at(b, 90, -0.7, -1.7):
        framed(b, -3.1, 3.1, 0, floor, [("w", 1), ("^", 1)], grey, sill=1.0, head=0.7)
        upper(3.1, -1.55, 1.55)
    with wall_at(b, 0, 1.2, 1.4):
        framed(b, -1.9, 1.9, 0, floor, [("w", 1)], grey, sill=1.0, head=0.7)
        upper(1.9, 0)
    with wall_at(b, 180, 1.2, 4.8):
        framed(b, -1.9, 1.9, 0, floor, [("w", 1)], grey, sill=1.0, head=0.7)
        upper(1.9, 0)
    with wall_at(b, 180, -2.65, 4.8):
        framed(b, -1.95, 1.95, 0, floor, [("w", 1)], grey, sill=1.0, head=0.7)
        framed(b, -1.95, 1.95, floor, eaves, [("", 1), ("w", 2), ("", 1)], grey, shutters="shutter_cream")
        gable(b, 3.9, eaves, [(-1.95, 0), (0, top - eaves - 0.1), (1.95, 0)], grey)
    with wall_at(b, 90, 3.1, 3.1):
        framed(b, -1.7, 1.7, 0, floor, [("x", 1), ("x", 1)], grey)
        framed(b, -1.7, 1.7, floor, eaves, [("", 1), ("w", 2), ("", 1)], grey)
        gable(b, 3.4, eaves, [(-1.7, 0), (0, top - eaves - 0.1), (1.7, 0)], grey)
    with wall_at(b, 0, -2.65, -4.8):
        framed(b, -1.95, 1.95, 0, floor + 0.15, [("", 0.72), ("d", 2.46), ("", 0.72)], grey, deep=1.7, head=0.2)
        framed(b, -1.95, 1.95, floor + 0.15, eaves, [("", 1), ("w", 2), ("", 1)], grey, shutters="shutter_cream")
        gable(b, 3.9, eaves, [(-1.95, 0), (0, top - eaves - 0.1), (1.95, 0)], grey, posts=False)
        for s in (-1, 1):
            b.beam("timber", (s * 1.45, -0.04, eaves + 0.2), (s * 0.75, -0.04, eaves + 1.5), 0.16, 0.2)
        painted(b, "pron_medal", outline(disc(0, eaves + 1.3, 0.58, 20)), -0.16)
        mould(b, TRIM, circle(0, eaves + 1.3, 0.62, 20), 0.12, 0.22, closed=True)
    rimmed(b, (grey,))
    aged(b, first, (0.96, 0.93, 0.82), grey)
    aged(b, first, (0.66, 0.68, 0.85), "lattice_glass")
    aged(b, first, (0.92, 0.86, 0.74), "white_wood")
    first = len(b.faces)
    with b.within(turn(90, -2.65, 0)):
        roof(b, -5.0, 5.0, [(-2.2, 5.8), (0, top), (2.2, 5.8)], seed=4, top=False)
    roof(b, -2.6, 3.35, [(1.15, 5.8), (3.1, top), (5.05, 5.8)], seed=6, top=False)
    with b.within(turn(270)):
        for m in (2.1, -2.0):
            roof_window(b, m, -4.2)
    aged(b, first, (0.84, 0.74, 0.64), None, 0.9)
    first = len(b.faces)
    ridge(b, TRIM, (-2.65, -5.05, top + 0.06), (-2.65, 5.05, top + 0.06), 0.2)
    ridge(b, TRIM, (-2.65, 3.1, top + 0.06), (3.4, 3.1, top + 0.06), 0.2)
    aged(b, first, (0.66, 0.62, 0.54))
    b.tint = 0.75
    for a, c in (((-4.87, -5.0), (-4.87, 5.0)), ((-0.43, -5.0), (-0.43, 1.2)), ((-0.43, 1.13), (3.35, 1.13)), ((-0.43, 5.07), (3.35, 5.07))):
        b.beam("silk_gold", (*a, 5.78), (*c, 5.78), 0.12, 0.14)
    b.tint = 1.0


# --- graves ----------------------------------------------------------------

@stands_for("무덤01")
def headstone(b):
    """A cracked headstone with a cross; the writing looks north."""
    bow = [(-0.55, 1.16), (-0.42, 1.28), (-0.24, 1.36), (0, 1.39), (0.24, 1.36), (0.42, 1.28), (0.55, 1.16)]
    line = [(-0.55, 0), (0.55, 0), *bow[::-1]]
    inner = [(x * 0.95, z if z == 0 else z - 0.03) for x, z in line]

    def uv(points):
        return [(0.5 + x / 1.12, z / 1.42) for x, z in points]
    b.face("pron_grave_back", [(x, -0.2, z) for x, z in inner], uv(inner))
    b.face("pron_grave_text", [(x, 0.2, z) for x, z in reversed(inner)], uv(inner[::-1]))  # its picture holds the writing mirrored
    for i in range(len(line)):
        j = (i + 1) % len(line)
        if i == 0:
            continue
        (p, pz), (q, qz), (pi, piz), (qi, qiz) = line[i], line[j], inner[i], inner[j]
        for s in (-1, 1):  # worn edges
            edge = [(pi, s * 0.2, piz), (p, s * 0.165, pz), (q, s * 0.165, qz), (qi, s * 0.2, qiz)]
            b.face("pron_grave_back", edge if s < 0 else edge[::-1], uv([(x, z) for x, _, z in (edge if s < 0 else edge[::-1])]))
        rim = [(p, -0.165, pz), (p, 0.165, pz), (q, 0.165, qz), (q, -0.165, qz)]
        if i in (1, len(line) - 1):
            b.face("pron_grave_side", rim, [(0 if y < 0 else 1, z / 1.2) for _, y, z in rim])
        else:
            b.face("pron_grave_back", rim, [(0.3 + y, 0.55 + x / 4) for x, y, _ in rim])

    def bar(x0, x1, y, z0, z1, blunt=0.022):
        """One beam of the cross, its long edges worn off."""
        tall = z1 - z0 > x1 - x0
        p0, p1 = (x0, x1) if tall else (z0, z1)
        shape = [(p0 + blunt, -y), (p1 - blunt, -y), (p1, -y + blunt), (p1, y - blunt), (p1 - blunt, y), (p0 + blunt, y), (p0, y - blunt),
                 (p0, -y + blunt)]
        shape = shape if tall else shape[::-1]
        low, high = ([(p, q, e) if tall else (e, q, p) for p, q in shape] for e in ((z0, z1) if tall else (x0, x1)))
        for face in [[low[i], low[i - 7], high[i - 7], high[i]] for i in range(8)] + [high, low[::-1]]:
            b.face("pron_grave_back", face, [(0.62 + x * 0.5 + y_ * 0.4, 0.45 + (z - 1.4) * 0.5) for x, y_, z in face])
    bar(-0.085, 0.085, 0.1, 1.36, 2.22)
    bar(-0.37, 0.37, 0.095, 1.84, 2.0)


@stands_for("무덤03")
def tomb_slab(b):
    """A low tomb: a gilded side, a sloping rim with the name plate and a sunken middle."""
    w, d = 0.92, 1.68

    def top(points):
        b.face("pron_slab_top", points, [(0.5 + x / (2 * w), 0.5 + y / (2 * d)) for x, y, _ in points])

    def loop(x, y, z):
        return [(-x, -y, z), (x, -y, z), (x, y, z), (-x, y, z)]
    course(b, TRIM, 2 * w, 2 * d, 0, 0.07, 0.0)
    for angle, wide, far in sides_of(2 * w, 2 * d):
        with b.within(turn(angle) @ Matrix.Translation((0, -far, 0))):
            b.quad("pron_slab_side", (-wide / 2 + 0.03, 0.012, 0.05), (wide / 2 - 0.03, 0.012, 0.05), (wide / 2 - 0.03, 0.012, 0.19), (-wide / 2 + 0.03, 0.012, 0.19),
                   (0, 1 if wide < 2 else 2))
            b.box("silk_gold", (-wide / 2 + 0.02, 0.0, 0.055), (wide / 2 - 0.02, 0.04, 0.07), bottom=True)
            b.box("silk_gold", (-wide / 2 + 0.02, 0.0, 0.168), (wide / 2 - 0.02, 0.04, 0.185), bottom=True)
    rows = [loop(w, d, 0.185), loop(w, d, 0.215), loop(w - 0.02, d - 0.02, 0.232), loop(0.66, 1.18, 0.385), loop(0.63, 1.15, 0.395), loop(0.615, 1.135, 0.36)]
    top(rows[0][::-1])
    for low, high in zip(rows, rows[1:]):
        for i in range(4):
            top([low[i], low[i - 3], high[i - 3], high[i]])
    top(rows[-1])
    slope = (0.385 - 0.232) / (d - 0.02 - 1.18)

    def lifted(x, y, up):
        return (x, y, 0.232 + (y + d - 0.02) * slope + up)
    low, high = ([lifted(x, y, up) for x, y in ((-0.40, -1.62), (0.40, -1.62), (0.40, -1.25), (-0.40, -1.25))] for up in (0, 0.025))
    top(high)
    for i in range(4):
        top([low[i], low[i - 3], high[i - 3], high[i]])
