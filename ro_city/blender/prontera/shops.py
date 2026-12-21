"""The shops and halls round the central square, one of a kind each."""
import math
import random

from mathutils import Matrix, Vector

import builder
from builder import turn

from . import PICTURES, stands_for
from .kit import corbels, drum, head_line, holed, on_drum, ridge, ring, roof, round_roof, tiles, window

PICTURES.update({
    "pron_shop_gable": ("wepon-wall-6", 0, 0, 1, 1, 0, 1.2),
    "pron_shop_lion": ("wepon-wall-1", 0.452, 0.55, 0.552, 0.93, 0, 1),
    "pron_shop_lion_small": ("wepon-wall", 0.455, 0.195, 0.555, 0.297, 0, 1),
    "pron_shop_shield": ("wepon-wall-4", 0.055, 0.035, 0.485, 0.315, 0, 0.6),
    "pron_shop_frieze": ("wepon-roof", 0, 0.005, 1, 0.125, 0, 1),
    "pron_shop_fans": ("pron-tl1", 0.893, 0.25, 0.99, 1, 1, 1),
    "pron_shop_tube": ("pron-tl4", 0.737, 0, 0.993, 1, 0, 0.6),
    "pron_shop_copper": ("pron-tl4", 0.737, 0.31, 0.993, 0.6, 0, 0.5),
    "pron_shop_lens": ("pron-tl4", 0.435, 0.015, 0.71, 0.292, 0, 0),
    "pron_shop_potion": ("pron-tl3", 0.19, 0.383, 0.32, 0.535, 0, 1),
    "pron_shop_painted": ("pron-tl3", 0, 0.222, 0.55, 0.262, 0, 0.5),
    "pron_shop_vine": ("jop-roof", 0, 0.03, 1, 0.135, 0, 1.2),
    "pron_shop_vine_green": ("jop-roof-1", 0, 0.02, 1, 0.108, 0, 1.2),
    "pron_shop_eaves": ("jop-roof", 0, 0.845, 1, 1, 0, 1),
    "pron_shop_gilding": ("jop-roof-1", 0, 0.53, 1, 0.85, 0, 1),
    "pron_shop_smoke_hole": ("jop-open", 0, 0, 1, 1, 0, 0.8),
    "lattice_pron_shop_green": ("jop-wall", 0.092, 0.375, 0.225, 0.62, 0, 0.6),
    "lattice_pron_shop_small": ("jop-wall-3", 0.51, 0.165, 0.655, 0.42, 0, 0.6),
    "lattice_pron_shop_knight": ("pron-nai-1", 0.345, 0.275, 0.685, 0.5, 0, 0.5),
    "lattice_pron_shop_slit": ("pron-nai-wall-2", 0.30, 0.583, 0.42, 0.713, 0, 0.5),
})
builder.MATERIALS.update({name: (1, 0.9) for name in PICTURES if "pron_shop_" in name})
builder.MATERIALS.update({"pron_shop_copper": (3, 0.5), "pron_shop_tube": (1, 0.5), "pron_shop_lens": (1, 0.15)})
builder.PLAIN.update({
    "pron_gilt": ((0.40, 0.27, 0.10), 0.6, 0.3), "pron_shutter_rose": ((0.26, 0.14, 0.11), 0.85, 0),
    "pron_rose_wood": ((0.36, 0.20, 0.14), 0.85, 0), "pron_red_paint": ((0.22, 0.05, 0.04), 0.85, 0),
})
BROWN = (0.64, 0.43, 0.30)   # the cream brick's tint where the original has brown brick
YELLOW = (0.98, 0.78, 0.44)  # and the castle stone's where it is yellow


# --- shared parts ---------------------------------------------------------

def facing(angle, out, x=0.0, y=0.0):
    """The frame of a wall: angle 0 south, 90 east, 180 north, 270 west."""
    return turn(angle, x, y) @ Matrix.Translation((0, -out, 0))


def leaning(angle, low, high, x=0.0, y=0.0):
    """The frame of a wall that leans. low, high: (distance from the middle, z) at its foot and its top."""
    (o0, z0), (o1, z1) = low, high
    k = (o0 - o1) / (z1 - z0)
    return turn(angle, x, y) @ Matrix(((1, 0, 0, 0), (0, 1, k, -o0 - k * z0), (0, 0, 1, 0), (0, 0, 0, 1)))


def rail(b, x0, x1, z, high=0.4, out=0.12, mat="timber"):
    b.box(mat, (x0, -out, z - high / 2), (x1, 0.04, z + high / 2), bottom=True)


def post(b, x, z0, z1, wide=0.4, out=0.14, mat="timber"):
    b.box(mat, (x - wide / 2, -out, z0), (x + wide / 2, 0.04, z1), bottom=True, grain="turn")


def tinted(b, tint, draw):
    """Runs draw() with the brick or stone in another shade."""
    saved, b.tint = b.tint, tint
    draw()
    b.tint = saved


def pane(b, glass, a, c, low, high, arched=False, y=0.0):
    """One picture over a whole window opening."""
    rim = [(a, low), *head_line(a, c, high, arched), (c, low)]
    b.face(glass, [(p, y, z) for p, z in reversed(rim)], [((p - a) / (c - a), (z - low) / (high - low)) for p, z in reversed(rim)])


def glazed(b, wall, x0, x1, z0, z1, windows, deep=0.18):
    """A wall with windows. windows: (middle, half width, sill, head, kind).

    kind: "stone" an arched window in a stone surround, "slit" a small one with bars, or a picture in a plain frame.
    """
    holed(b, wall, x0, x1, z0, z1, [(m - h, m + h, low, high, kind in ("stone", "slit")) for m, h, low, high, kind in windows],
          deep + 0.04)
    for m, h, low, high, kind in windows:
        if kind == "stone":
            window(b, m - h, m + h, low, high, True, "lattice_glass", "white_wood", deep=deep, sill=False, thick=0.09)
            surround(b, m, h, low, high)
        elif kind == "slit":
            window(b, m - h, m + h, low, high, True, "lattice_dark", "iron", deep=deep, sill=False, bars=1, thick=0.05)
        else:
            pane(b, kind, m - h, m + h, low, high, y=deep)
            wooden_frame(b, m, h, low, high)


def wooden_frame(b, m, h, low, high, size=0.17, mat="pron_rose_wood"):
    """Four boards and a sill round a square window."""
    for s in (-1, 1):
        post(b, m + s * (h + size / 2), low, high, size, 0.1, mat)
    rail(b, m - h - size, m + h + size, high + size / 2, size, 0.12, mat)
    rail(b, m - h - size * 1.7, m + h + size * 1.7, low - size / 2, size, 0.2, mat)


def surround(b, m, h, low, high, mat="carved", size=0.24, stones=7):
    """Jambs, imposts, an arch of wedge stones and a sill; the opening is arched."""
    spring = high - h
    for s in (-1, 1):
        x = m + s * (h + size / 2)
        b.box(mat, (x - size / 2, -0.14, low), (x + size / 2, 0.04, spring), top=False)
        b.box(mat, (x - size * 0.7, -0.2, spring - 0.12), (x + size * 0.7, 0.04, spring + 0.12), bottom=True)
    arch(b, mat, m, spring, h, h + size, stones)
    b.box(mat, (m - h - size * 1.5, -0.26, low - 0.2), (m + h + size * 1.5, 0.04, low), bottom=True)
    b.box(mat, (m - 0.12, -0.24, high - 0.02), (m + 0.12, 0.04, high + size + 0.12), bottom=True)


def arch(b, mat, m, z, inner, outer, stones, out=0.14):
    """Wedge stones in a half circle, each a shade of its own."""
    rng = random.Random(stones * 13 + round(m * 10))
    saved = b.tint
    base = saved if isinstance(saved, tuple) else (saved,) * 3
    for i in range(stones):
        tone = rng.uniform(0.78, 1.1)
        b.tint = tuple(t * tone for t in base)
        a0, a1 = (math.pi * (i + k) / stones for k in (0.03, 0.97))
        p = [(m + r * math.cos(a), z + r * math.sin(a)) for r, a in ((inner, a0), (outer, a0), (outer, a1), (inner, a1))]
        b.face(mat, [(x, -out, q) for x, q in p])
        for (x0, q0), (x1, q1) in zip(p, p[1:] + p[:1]):
            b.face(mat, [(x0, -out, q0), (x0, 0.04, q0), (x1, 0.04, q1), (x1, -out, q1)])
    b.tint = saved


def medallion(b, mat, x, y, z, rx, rz, bulge=0.2, n=20, crop=1.0, rings=3):
    """A domed disc that faces south and shows one picture; crop: the share of the picture's width it takes."""
    def at(k, i):
        a, r = 2 * math.pi * i / n, k / rings
        c, s = r * math.cos(a), r * math.sin(a)
        return (x + rx * c, y - bulge * (1 - r * r), z + rz * s), (0.5 + c * crop / 2, 0.5 + s * crop / 2)
    for k in range(rings):
        for i in range(n):
            corners = [at(k, i), at(k + 1, i), at(k + 1, i + 1), at(k, i + 1)]
            corners = corners[:3] if k == 0 else corners
            b.face(mat, [p for p, _ in corners], [q for _, q in corners])


def hoop(b, mat, x, y, z, rx, rz, size=0.1, n=20):
    """A round moulding in the x-z plane, about a medallion."""
    for i in range(n):
        p, q = ((x + rx * math.cos(a), y, z + rz * math.sin(a)) for a in (2 * math.pi * i / n, 2 * math.pi * (i + 1.03) / n))
        b.beam(mat, p, q, size * 1.6, size * 1.6)


def band(b, mat, a, c, low, high, repeat):
    """A strip of ornament beside the line from a to c, the outside on its right. low, high: (out, up) of its two edges."""
    a, c = Vector(a), Vector(c)
    along = (c - a).normalized()
    up = Vector((0, 0, 1))
    out = along.cross(up)
    n = max(1, math.ceil((c - a).length / repeat - 1e-6))
    for i in range(n):
        p, q = a.lerp(c, i / n), a.lerp(c, (i + 1) / n)
        b.quad(mat, p + out * low[0] + up * low[1], q + out * low[0] + up * low[1], q + out * high[0] + up * high[1],
               p + out * high[0] + up * high[1], u=(0, (q - p).length / repeat))


def stones(b, corners, rows, gap=0.05, out=0.12, per=1.1, seed=1, mat="castle_stone", tint=YELLOW):
    """Rough blocks that stand out of a flat four-sided face, which lies dark behind them."""
    p = [Vector(c) for c in corners]
    normal = (p[1] - p[0]).cross(p[3] - p[0]).normalized()
    tinted(b, 0.35, lambda: b.face(mat, p))
    rng = random.Random(seed)

    def at(u, v, lift):
        return p[0].lerp(p[1], u).lerp(p[3].lerp(p[2], u), v) + normal * lift
    wide = ((p[1] - p[0]).length + (p[2] - p[3]).length) / 2
    tall = (p[3] - p[0]).length
    for row in range(rows):
        n = max(1, round(wide / per + rng.uniform(-0.3, 0.3)))
        cuts = [0] + sorted((i + rng.uniform(-0.22, 0.22)) / n for i in range(1, n)) + [1]
        for u0, u1 in zip(cuts, cuts[1:]):
            g, h, k = gap / wide, gap / tall, rng.uniform(0.6, 1.2) * out
            v0, v1, u0, u1 = row / rows + h, (row + 1) / rows - h, u0 + g, u1 - g
            foot = [at(u0, v0, 0), at(u1, v0, 0), at(u1, v1, 0), at(u0, v1, 0)]
            top = [at(u0 + g, v0 + h, k), at(u1 - g, v0 + h, k), at(u1 - g, v1 - h, k), at(u0 + g, v1 - h, k)]
            tone = rng.uniform(0.72, 1.12)
            b.tint = tuple(t * tone for t in tint)
            b.face(mat, top)
            for i in range(4):
                b.face(mat, [foot[i], foot[(i + 1) % 4], top[(i + 1) % 4], top[i]])
    b.tint = 1.0


def weathered(b, first, seed=1, brown=0.6):
    """Breaks the orange of the roof tiles laid since face number `first`: the original's are brick coloured, some nearly black."""
    rng = random.Random(seed)
    for i in range(first, len(b.faces)):
        mat, points, uvs, tint = b.faces[i]
        if mat == "roof_orange":
            tint = tint if isinstance(tint, tuple) else (tint,) * 3
            pick = rng.random()
            mat = "roof_brown" if pick < brown else mat
            shade = 0.5 if pick < 0.05 else 1.0
            mix = (1.22, 0.86, 0.68) if mat == "roof_brown" else (0.66, 0.74, 0.95)
            b.faces[i] = (mat, points, uvs, tuple((0.3 + 0.65 * t) * m * shade for t, m in zip(tint, mix)))


def turned(b, mat, profile, n, repeats=1):
    """A body turned round the z axis with a picture wound about it. profile: (radius, z, how far up the picture)."""
    for (r0, z0, v0), (r1, z1, v1) in zip(profile, profile[1:]):
        for i in range(n):
            a0, a1 = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n
            u0 = (i * repeats / n) % 2
            u1 = u0 + repeats / n
            # Every second repeat is turned over, so the picture's two edges meet themselves.
            u0, u1 = (2 - u0, 2 - u1) if u0 >= 1 - 1e-6 else (u0, u1)
            b.face(mat, [(r0 * math.cos(a0), r0 * math.sin(a0), z0), (r0 * math.cos(a1), r0 * math.sin(a1), z0),
                         (r1 * math.cos(a1), r1 * math.sin(a1), z1), (r1 * math.cos(a0), r1 * math.sin(a0), z1)],
                   [(u0, v0), (u1, v0), (u1, v1), (u0, v1)])


def plank_door(b, a, c, z0, z1, y, tone=0.45):
    """An old door at the back of a deep opening, in its shadow; y is the wall behind it."""
    b.tint = tone
    n = max(3, round((c - a) / 0.55))
    for i in range(n):
        x0, x1 = a + (c - a) * i / n, a + (c - a) * (i + 1) / n
        b.box("timber", (x0 + 0.015, y - 0.1, z0), (x1 - 0.015, y, z1), top=False, grain="turn")
    b.face("dark", [(a, y - 0.02, z0), (c, y - 0.02, z0), (c, y - 0.02, z1), (a, y - 0.02, z1)])
    b.tint = 1.0
    for z in (z0 + (z1 - z0) * 0.2, z0 + (z1 - z0) * 0.75):
        b.box("iron", (a, y - 0.14, z - 0.08), (c, y - 0.1, z + 0.08), bottom=True)


def stack(b, x, y, z0, z1, w0, w1, d0=None, d1=None, mat="cream_brick"):
    """A tapered chimney, open at the top. w, d: half sizes at the foot and at the top."""
    d0, d1 = d0 or w0, d1 or w1
    foot, top = ([(x - w, y - d, z), (x + w, y - d, z), (x + w, y + d, z), (x - w, y + d, z)]
                 for w, d, z in ((w0, d0, z0), (w1, d1, z1 - 0.4)))
    for i in range(4):
        j = (i + 1) % 4
        b.face(mat, [foot[i], foot[j], top[j], top[i]])
    w, d, k = w1 + 0.14, d1 + 0.14, 0.42
    b.box(mat, (x - w, y - d, z1 - 0.42), (x + w, y + d, z1 - 0.05), bottom=True, top=False)
    for low, high in (((-w, -d), (w, -d + k)), ((-w, d - k), (w, d)), ((-w, -d + k), (-w + k, d - k)), ((w - k, -d + k), (w, d - k))):
        b.box("carved", (x + low[0], y + low[1], z1 - 0.05), (x + high[0], y + high[1], z1))
    b.face("dark", [(x - w, y - d, z1 - 0.04), (x + w, y - d, z1 - 0.04), (x + w, y + d, z1 - 0.04), (x - w, y + d, z1 - 0.04)])


# --- the weapon shop ------------------------------------------------------

def emblem_point(u, t, lift=0.0, north=True):
    """Where a spot of the gable's picture (shares from its top left) lies on the great gable, `lift` cells out of it."""
    x, z = (0.5 - u) * 19.2, (1 - t) * 25.0
    if not north:
        return (-x, 8.7 - lift, z)
    side = abs(x)
    flat = min(12 - 0.0922 * z, 10.7 - 0.1944 * (z - 14.1), 14.8 - 0.5 * side - 0.0922 * z, 15.836 - 0.1854 * side - 0.2906 * z)
    return (x, flat + lift, z)


def emblem_face(b, spots, lift, north=True):
    """A piece of the picture, its outline counter-clockwise as one sees it (u to the right, t down)."""
    lifts = lift if isinstance(lift, (list, tuple)) else [lift] * len(spots)
    b.face("pron_shop_gable", [emblem_point(u, t, k, north) for (u, t), k in zip(spots, lifts)], [(u, 1 - t) for u, t in spots])


def emblem_piece(b, spots, lift=0.3, open_at=()):
    """A raised piece of the emblem; open_at: the edges that get no side because another piece joins there."""
    edges = list(zip(spots, spots[1:] + spots[:1]))
    if sum(u0 * t1 - u1 * t0 for (u0, t0), (u1, t1) in edges) > 0:  # t runs down, so this is clockwise to the eye
        edges = [(q, p) for p, q in edges]
        spots = spots[::-1]
    emblem_face(b, spots, lift)
    b.tint = 0.75
    for i, (p, q) in enumerate(edges):
        if i not in open_at:
            emblem_face(b, [p, p, q, q], [lift, 0, 0, lift])
    b.tint = 1.0


def mirrored(spots, middle=0.505):
    return [(2 * middle - u, t) for u, t in spots]


def great_gable(b):
    """The painted gable behind the weapon shop: a gilt frame, a ring of beads, a diamond and the lily, all carved."""
    peak, shoulder, knee, toe, corner = (0.5, 0.004), (0.963, 0.30), (0.792, 0.436), (0.792, 1.0), (1.0, 1.0)
    shoulder2, knee2, toe2, corner2 = (mirrored([p], 0.5)[0] for p in (shoulder, knee, toe, corner))
    for shape in ([knee2, toe2, toe, knee], [knee2, knee, peak], [knee, toe, corner, shoulder], [knee, shoulder, peak],
                  [shoulder2, corner2, toe2, knee2], [shoulder2, knee2, peak]):
        emblem_face(b, shape, 0)
    emblem_face(b, [shoulder2, corner2, corner, shoulder, peak], 0, north=False)
    rim = [(-9.38, 9.35, 0), (-8.7, 8.95, 17.3), (0, 8.75, 24.6), (8.7, 8.95, 17.3), (9.38, 9.35, 0)]
    for i, (p, q) in enumerate(zip(rim, rim[1:])):  # the frame, as thick as the gable
        b.beam("pron_gilt", p, q, 1.35 if i in (0, 3) else 0.85, 0.5)
    b.lathe("pron_gilt", [(0.2, 24.5), (0.42, 24.9), (0.2, 25.3), (0, 25.4)], 8, 0, 8.75, False)
    beads(b, True)
    beads(b, False)
    middle, outer, inner = (0.503, 0.54), 0.316, 0.272  # the diamond's bars, in pieces that follow the bend of the gable
    for su, st in ((1, -1), (-1, -1), (-1, 1), (1, 1)):
        for k in range(4):
            spots = [(middle[0] + su * d * f, middle[1] + st * d * (1 - f))
                     for d, f in ((outer, k / 4), (outer, (k + 1) / 4), (inner, (k + 1) / 4), (inner, k / 4))]
            emblem_piece(b, spots, 0.22, (1, 3))
    lily(b)


def beads(b, north):
    """The ring of beads; on the side of the roof only as far as it shows."""
    n = 88
    for i in range(n):
        a0, a1 = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n
        if not north and math.sin(a0) < 0.1:
            continue
        crest = (0.26, 0.52) if i % 2 else (0.52, 0.26)
        lines = [(0.328, (0, 0)), (0.338, (0.22, 0.22)), (0.362, crest), (0.386, (0.22, 0.22)), (0.396, (0, 0))]
        for (r0, l0), (r1, l1) in zip(lines, lines[1:]):
            spots = [(0.495 + r * math.cos(a), 0.54 - r * math.sin(a)) for r, a in ((r0, a0), (r1, a0), (r1, a1), (r0, a1))]
            emblem_face(b, spots, [l0[0], l1[0], l1[1], l0[1]], north)


def lily(b):
    """The raised lily, its outlines traced from the picture."""
    blade = [(0.505, 0.293), (0.537, 0.325), (0.550, 0.36), (0.543, 0.40), (0.533, 0.434)]
    emblem_piece(b, blade + mirrored(blade[:0:-1]), 0.34, (4,))
    stem = [(0.533, 0.434), (0.523, 0.48), (0.517, 0.645)]
    emblem_piece(b, stem + mirrored(stem[::-1]), 0.34, (5,))
    petal = [(0.521, 0.645), (0.521, 0.575), (0.533, 0.52), (0.56, 0.48), (0.60, 0.46), (0.64, 0.465), (0.678, 0.49), (0.692, 0.53),
             (0.685, 0.572), (0.66, 0.602), (0.612, 0.614), (0.606, 0.604), (0.624, 0.58), (0.615, 0.553), (0.588, 0.546), (0.563, 0.56),
             (0.546, 0.60), (0.54, 0.645)]
    hook = [(0.524, 0.675), (0.528, 0.71), (0.548, 0.727), (0.57, 0.72), (0.581, 0.702), (0.592, 0.71), (0.583, 0.737), (0.563, 0.751),
            (0.538, 0.748), (0.524, 0.735)]
    for piece in (petal, hook):
        emblem_piece(b, piece, 0.28)
        emblem_piece(b, mirrored(piece), 0.28)
    emblem_piece(b, [(0.434, 0.645), (0.576, 0.645), (0.576, 0.676), (0.434, 0.676)], 0.36)
    tail = [(0.52, 0.676), (0.517, 0.74), (0.533, 0.765), (0.53, 0.79)]
    emblem_piece(b, [*tail, (0.505, 0.827), *mirrored(tail[::-1])], 0.3)
    for u in (0.456, 0.554):
        emblem_piece(b, [(u + 0.018 * math.cos(a * math.pi / 4), 0.452 + 0.018 * math.sin(a * math.pi / 4)) for a in range(8)], 0.25)


def horned_beam(b):
    """The curved beam over the porch: a timber trough full of yellow stones, its ends bent up like horns."""
    low = [(-8.3, 15.1), (-7.6, 12.6), (-6.4, 10.85), (-4.6, 9.95), (-2.4, 9.5), (0, 9.4), (2.2, 9.5), (4.4, 9.95), (6.1, 10.8),
           (7.4, 12.6), (8.1, 15.1)]
    top = [(-5.7, 15.1), (-5.4, 13.7), (-4.7, 12.7), (-3.5, 12.15), (-2.2, 11.9), (-0.1, 11.85), (2, 11.9), (3.3, 12.1), (4.4, 12.6),
           (5.2, 13.6), (5.6, 15.1)]

    def front(q, out=0.0):
        return Vector((q[0], -11.2 + 0.25 * max(0, q[1] - 12.5) - out, q[1]))

    def back(q, out=0.0):
        return Vector((q[0], -9.0 - 0.2 * max(0, q[1] - 12.5) + out, q[1]))
    for i, (p, q, r, s) in enumerate(zip(low, low[1:], top[1:], top)):
        if i in (4, 5):  # the lion hides these
            b.face("timber", [front(p), front(q), front(r), front(s)])
        else:
            stones(b, [front(p), front(q), front(r), front(s)], 2, per=1.2, seed=i)
        b.face("timber", [back(q), back(p), back(s), back(r)])
        b.face("timber", [back(p), back(q), front(q), front(p)])
        stones(b, [front(s), front(r), back(r), back(s)], 2, per=1.2, seed=i + 20)
        for line, out in ((front, 0.12), (back, 0.06)):
            b.beam("timber", line(p, out), line(q, out), 0.36, 0.46)
            b.beam("timber", line(s, out), line(r, out), 0.36, 0.46)
    for i in (0, -1):
        for line in (front, back):
            b.beam("timber", line(low[i]), line(top[i]), 0.5, 0.4)
        for q in (low[i], top[i]):
            b.beam("timber", front(q), back(q), 0.4, 0.4)
    for i in (2, 8):
        b.beam("timber", front(low[i], 0.1), front(top[i], 0.1), 0.3, 0.34)
    medallion(b, "pron_shop_lion", -0.1, -11.45, 10.65, 1.5, 1.35, 0.3, 20, 0.98)


def shield_pillar(b):
    """The square pillar of yellow stone with two bronze bosses under a slate cap."""
    c, front, back = -0.15, -11.1, -8.95

    def half(z):
        return 1.48 + 0.44 * min(1, (z - 11.9) / 4.2)
    levels = [11.9, 14.0, 16.1, 19.2, 22.2]
    for i, (z0, z1) in enumerate(zip(levels, levels[1:])):
        p = [(c + s * half(z), y, z) for z in (z0, z1) for s, y in ((-1, front), (1, front), (1, back), (-1, back))]
        for k, side in enumerate(((0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7))):
            stones(b, [p[j] for j in side], round((z1 - z0) / 0.75), per=1.15, seed=i * 4 + k + 50)
    b.box("iron", (c - 0.32, front - 0.24, 12), (c + 0.32, front, 22.2), top=False)
    b.box("steel", (c - 0.12, front - 0.32, 12), (c + 0.12, front, 22.2), top=False)
    for z in (21.1, 15.4):
        medallion(b, "pron_shop_shield", c, front - 0.3, z, 1.5, 1.55, 0.45, 24, 0.97, 4)
        hoop(b, "steel", c, front - 0.25, z, 1.5, 1.55, 0.11, 24)
        hoop(b, "pron_gilt", c, front - 0.52, z, 0.98, 1.02, 0.045, 24)
    b.box("steel", (c - 2.05, front - 0.15, 22.1), (c + 2.05, back + 0.12, 22.4), bottom=True)
    low, high, y = front - 0.08, back + 0.06, (front + back) / 2
    b.tint = (0.62, 0.50, 0.62)  # nearer to the original's violet slate
    b.box("roof_slate", (c - 1.98, low, 22.4), (c + 1.98, high, 23.1), top=False)
    b.face("roof_slate", [(c - 1.98, low, 23.1), (c + 1.98, low, 23.1), (c + 1.5, y, 23.5), (c - 1.5, y, 23.5)])
    b.face("roof_slate", [(c + 1.98, high, 23.1), (c - 1.98, high, 23.1), (c - 1.5, y, 23.5), (c + 1.5, y, 23.5)])
    b.face("roof_slate", [(c + 1.98, low, 23.1), (c + 1.98, high, 23.1), (c + 1.5, y, 23.5)])
    b.face("roof_slate", [(c - 1.98, high, 23.1), (c - 1.98, low, 23.1), (c - 1.5, y, 23.5)])
    b.tint = 1.0


def weapon_porch(b):
    """The porch: brick between timbers, and a door between double columns under a pediment."""
    x0, x1, a, c, y = -5.85, 5.7, -2.2, 1.92, -11.75
    outline = [(x0, 7.2), (-2.5, 9.45), (2.35, 9.45), (x1, 7.2)]
    for shape in ([(x0, 0), (a, 0), (a, 9.45), (-2.5, 9.45), (x0, 7.2)], [(c, 0), (x1, 0), (x1, 7.2), (2.35, 9.45), (c, 9.45)],
                  [(a, 4.7), (c, 4.7), (c, 9.45), (a, 9.45)]):
        b.face("cream_brick", [(x, y, z) for x, z in shape])
    for x, s in ((x0, -1), (x1, 1)):
        wall = [(x, y, 0), (x, -8.5, 0), (x, -8.5, 7.2), (x, y, 7.2)]
        b.face("cream_brick", wall if s > 0 else wall[::-1])
        for at in (y + 0.2, -8.75):
            b.box("timber", (x - 0.2, at - 0.22, 0), (x + 0.2, at + 0.22, 7.2), top=False, grain="turn")
        for z in (0.25, 7.0):
            b.box("timber", (x - 0.14, y, z - 0.25), (x + 0.14, -8.5, z + 0.25), bottom=True)
        tinted(b, BROWN, lambda: b.box("cream_brick", (x - 0.04, y, 0.5), (x + 0.04, -8.5, 2.0)))
    for p, q in zip(outline[::-1], outline[-2::-1]):  # its stone roof, shut in by timber
        b.face("cream_brick", [(q[0], y, q[1]), (p[0], y, p[1]), (p[0], -8.5, p[1]), (q[0], -8.5, q[1])])
        for at in (y - 0.12, -8.75):
            b.beam("timber", (p[0], at, p[1]), (q[0], at, q[1]), 0.5, 0.55)
    for x in (-2.5, 2.35):
        b.beam("timber", (x, y, 9.5), (x, -8.6, 9.5), 0.4, 0.3)
    for x in (a - 0.45, c + 0.45):
        post_at(b, x, y, 7.4, 9.2)
    for p, q in ((-5.6, -4.6), (4.4, 5.45)):
        tinted(b, BROWN, lambda: b.box("cream_brick", (p, y - 0.05, 0.4), (q, y, 1.9)))
        b.box("timber", (p, y - 0.14, 0), (q, y, 0.4))
    back = -7.35  # the way in is as deep as the original's
    for x, s in ((a, 1), (c, -1)):
        wall = [(x, back, 0), (x, y, 0), (x, y, 4.7), (x, back, 4.7)]
        b.face("lime_wall", wall if s < 0 else wall[::-1])
        for at in (-8.6, -10.2):
            b.box("timber", (x - 0.03, at - 0.16, 0), (x + 0.03, at + 0.16, 4.7), top=False, grain="turn")
    b.face("timber", [(a, back, 4.7), (c, back, 4.7), (c, y, 4.7), (a, y, 4.7)])
    b.face("castle_stone", [(a, y - 0.2, 0.03), (c, y - 0.2, 0.03), (c, back, 0.03), (a, back, 0.03)])
    plank_door(b, a, c, 0, 4.7, back)
    weapon_door(b, (a + c) / 2, y)


def post_at(b, x, y, z0, z1, wide=0.44):
    b.box("timber", (x - wide / 2, y - 0.12, z0), (x + wide / 2, y, z1), bottom=True, grain="turn")


def weapon_door(b, m, y):
    """Door posts, double columns, a beam and a pediment with the lion."""
    for s in (-1, 1):
        edge = m + s * 2.06
        b.box("timber", (min(edge, edge + s * 0.5), y - 0.24, 0), (max(edge, edge + s * 0.5), y + 0.2, 5.0), top=False, grain="turn")
        for k in (0.92, 1.68):
            at = edge + s * k
            b.box("marble", (at - 0.36, y - 0.27, 0), (at + 0.36, y, 0.35))
            b.lathe("marble", [(0.33, 0.35), (0.26, 0.5), (0.25, 3.0), (0.22, 5.35), (0.33, 5.6)], 10, at, y - 0.02, False)
            b.box("marble", (at - 0.36, y - 0.36, 5.6), (at + 0.36, y, 5.8), bottom=True)
    b.box("marble", (m - 2.2, y - 0.2, 4.7), (m + 2.2, y, 4.86), bottom=True)
    b.box("shutter_green", (m - 2.5, y - 0.16, 4.95), (m + 2.5, y, 5.45), bottom=True)
    for i in range(-4, 5):
        b.box("timber", (m + i * 0.55 - 0.03, y - 0.2, 4.95), (m + i * 0.55 + 0.03, y, 5.45))
    for wide, deep, z0, z1 in ((4.1, 0.45, 5.8, 6.05), (4.3, 0.6, 6.05, 6.25), (4.55, 0.75, 6.25, 6.4)):
        b.box("marble", (m - wide, y - deep, z0), (m + wide, y, z1), bottom=True)
    b.box("timber", (m - 4.7, y - 0.85, 6.4), (m + 4.7, y, 6.85), bottom=True)
    b.face("dark", [(m - 4.4, y - 0.2, 6.85), (m + 4.4, y - 0.2, 6.85), (m, y - 0.2, 8.5)])
    for s in (-1, 1):
        b.beam("timber", (m + s * 4.85, y - 0.45, 6.9), (m, y - 0.45, 8.65), 0.85, 0.45)
        b.beam("shutter_green", (m + s * 3.6, y - 0.3, 6.95), (m, y - 0.3, 8.2), 0.2, 0.2)
    medallion(b, "pron_shop_lion_small", m, y - 0.35, 7.45, 0.62, 0.62, 0.22, 14, 0.94)


def weapon_front(b):
    """The gable wall over and beside the porch: bent corner posts, brick and two small windows."""
    half = [(9.0, 0), (9.0, 4.1), (7.85, 8.1), (7.5, 11.0)]
    with b.within(facing(0, 8.6)):
        for (w0, z0), (w1, z1) in zip(half, half[1:]):
            b.tint = BROWN if z0 == 0 else 1.0
            gap = 2.6 if z0 < 5 else 0  # the way in through the porch
            for s in (-1, 1):
                wall = [(s * gap, 0, z0), (s * w0, 0, z0), (s * w1, 0, z1), (s * gap, 0, z1)]
                b.face("cream_brick", wall if s > 0 else wall[::-1])
            b.tint = 1.0
            for s in (-1, 1):
                b.beam("timber", (s * (w0 - 0.25), -0.06, z0), (s * (w1 - 0.25), -0.06, z1), 0.24, 0.5)
        arc = [(8.2, 11.8), (6.9, 13.7), (5.4, 15.0), (2.8, 16.4)]
        b.face("cream_brick", [(x, 0, z) for x, z in [(-7.5, 11.0), (7.5, 11.0), *arc, (0, 17.1), *mirrored(arc[::-1], 0)]])
        rail(b, -7.8, 7.8, 11.6, 0.45)
        for x0, x1 in ((-8.8, -5.5), (5.5, 8.8)):
            for z in (0.2, 4.2):
                rail(b, x0, x1, z, 0.45)
        for s in (-1, 1):
            b.beam("timber", (s * 7.4, -0.08, 8.8), (s * 2.4, -0.08, 12.4), 0.2, 0.42)
            m = s * 3.9 - 0.1
            window(b, m - 0.45, m + 0.45, 13.2, 14.9, True, "lattice_dark", "iron", y=-0.14, deep=0.1, sill=False, bars=1, thick=0.06)
            surround(b, m, 0.45, 13.2, 14.9, size=0.16, stones=5)


def weapon_side(b, angle):
    """A long wall: brown brick, then cream brick that leans in between bent posts, with two stone windows."""
    middle, top = (9.0, 4.1), (7.85, 8.1)
    way = -1 if angle == 270 else 1
    posts = [way * x for x in (-8.35, -0.95, 1.15, 8.2)]
    with b.within(facing(angle, 9.0)):
        tinted(b, BROWN, lambda: holed(b, "cream_brick", -8.6, 8.6, 0, 4.1))
        rail(b, -8.6, 8.6, 0.25, 0.5, 0.06)
        rail(b, -8.6, 8.6, 4.1, 0.55)
        for x in (posts[0], posts[-1]):
            post(b, x, 0, 4.1, 0.5, 0.07)
    with b.within(leaning(angle, middle, top)):
        glazed(b, "cream_brick", -8.6, 8.6, 4.1, 8.1,
               [(way * m, h, z0, z1, kind) for m, h, z0, z1, kind in ((-4.7, 0.95, 4.75, 7.45, "stone"), (4.8, 0.95, 4.75, 7.45, "stone"),
                                                                      (-2.15, 0.3, 6.2, 7.35, "slit"), (2.4, 0.3, 6.2, 7.35, "slit"))])
        for x in posts:
            post(b, x, 4.1, 8.1, 0.5)
    with b.within(leaning(angle, top, (7.5, 11.2))):
        holed(b, "cream_brick", -8.6, 8.6, 8.1, 11.2)
        rail(b, -8.6, 8.6, 9.3, 0.45)
        for x in posts:
            post(b, x, 8.1, 11.2, 0.5)
        corbels(b, (-8.2, 0), (8.2, 0), 10.2, "timber", 1.35, 0.8, 0.7)


@stands_for("무기점")
def weapon_shop(b):
    """A hall under a curved roof; the great gable with the lily stands behind it."""
    for angle in (90, 270):
        weapon_side(b, angle)
    weapon_front(b)
    weapon_porch(b)
    horned_beam(b)
    shield_pillar(b)
    half = [(9.15, 11.1), (7.75, 13.2), (5.6, 15.15), (2.95, 16.6), (0, 17.35)]
    with b.within(turn(90)):
        roof(b, -9.0, 8.7, mirrored(half, 0) + half[-2::-1], "roof_brown", seed=3, top=False)
        for s in (-1, 1):
            b.beam("timber", (-9.0, s * 8.85, 10.85), (8.7, s * 8.85, 10.85), 0.5, 0.35)
    for x, south, north in ((9.2, -9.1, 8.7), (-9.2, 8.7, -9.1)):  # carved and gilt strips along the eaves and the ridge
        a, c = (x, south, 0), (x, north, 0)
        band(b, "pron_shop_frieze", a, c, (0.03, 10.72), (0.03, 11.3), 10)
        band(b, "pron_shop_frieze", a, c, (0.05, 11.3), (-0.6, 12.2), 16)
        a, c = (0, south, 0), (0, north, 0)
        band(b, "pron_shop_frieze", a, c, (1.15, 17.0), (1.0, 17.4), 10)
        band(b, "pron_shop_frieze", a, c, (1.0, 17.4), (0.2, 17.65), 16)
    b.beam("pron_gilt", (0, -9.15, 17.66), (0, 8.7, 17.66), 0.4, 0.24)
    b.face("timber", [(-1.15, -9.1, 17.0), (1.15, -9.1, 17.0), (1.0, -9.1, 17.4), (0, -9.1, 17.65), (-1.0, -9.1, 17.4)])
    stack(b, -4.45, 0.35, 14.2, 20.8, 1.75, 1.35)
    great_gable(b)


# --- the item shop --------------------------------------------------------

OCTAGON, MIDDLE = 8.6, 1.9  # the item shop's corner radius, and how far north its middle lies


def lozenges(b, x0, x1, z0, z1, n):
    """Crossed laths that leave a row of diamonds."""
    for i in range(n):
        a, c = x0 + (x1 - x0) * i / n, x0 + (x1 - x0) * (i + 1) / n
        b.beam("timber", (a, -0.03, z0), (c, -0.03, z1), 0.1, 0.13)
        b.beam("timber", (a, -0.04, z1), (c, -0.04, z0), 0.1, 0.13)


def item_wall(b, half, kind):
    """One of the eight walls. kind: "arched" blue windows or "shuttered" green ones, "door" for the side with the porch."""
    tinted(b, BROWN, lambda: holed(b, "cream_brick", -half, half, 0, 1.2))
    places = (-half * 0.47, half * 0.47)
    if kind == "shuttered":
        windows = [(x, 0.5, 2.75, 4.3, "shuttered") for x in places]
    else:
        windows = [(x, 0.52, 2.65, 4.75, "stone") for x in places if kind != "door"] + [(s * 2.95, 0.17, 3.45, 4.3, "slit") for s in (-1, 1)]
    if kind == "shuttered":
        holed(b, "lime_wall", -half, half, 1.2, 7.6, [(x - h, x + h, low, high) for x, h, low, high, _ in windows], 0.2)
        for x, h, low, high, _ in windows:
            window(b, x - h, x + h, low, high, glass="lattice_green", deep=0.16, bars=1, thick=0.09, frame="white_wood",
                   shutters="pron_shutter_rose")
            rail(b, x - h - 0.2, x + h + 0.2, high + 0.12, 0.2, 0.16, "pron_shutter_rose")
            rail(b, x - h - 0.2, x + h + 0.2, low - 0.12, 0.18, 0.2, "pron_shutter_rose")
    else:
        glazed(b, "lime_wall", -half, half, 1.2, 7.6, windows)
    post(b, -half + 0.12, 1.2, 7.1, 0.34, 0.1)
    post(b, half - 0.12, 1.2, 7.1, 0.34, 0.1)
    if kind != "door":
        post(b, 0, 1.2, 7.1, 0.36, 0.1)
    for z, high, out in ((1.32, 0.34, 0.08), (1.72, 0.34, 0.08), (5.0, 0.2, 0.14), (5.42, 0.16, 0.14), (6.28, 0.3, 0.12), (7.0, 0.3, 0.14)):
        rail(b, -half, half, z, high, out)
    for x0, x1 in ((-half + 0.3, places[0] - 0.95), (places[0] + 0.95, places[1] - 0.95), (places[1] + 0.95, half - 0.3)):
        if kind != "door" or x1 < -2.4 or x0 > 2.4:
            rail(b, x0, x1, 2.5, 0.26, 0.08)
    n = 2
    for i in range(n):
        b.quad("pron_shop_painted", (-half + i * half, -0.1, 5.08), (-half + (i + 1) * half, -0.1, 5.08), (-half + (i + 1) * half, -0.1, 5.36),
               (-half + i * half, -0.1, 5.36))
    for s in (-1, 1):
        lozenges(b, min(s * 0.18, s * (half - 0.3)), max(s * 0.18, s * (half - 0.3)), 5.5, 6.14, 5)
    corbels(b, (-half + 0.3, 0), (half - 0.3, 0), 6.42, "carved", 0.52, 0.2, 0.46)


def telescope(b):
    """The great telescope on its turning foot; it looks south and up."""
    with b.within(Matrix.Translation((0, MIDDLE, 0))):
        b.lathe("pron_shop_copper", [(1.62, 13.0), (1.62, 14.45)], 16, 0, 0, False, 2)
        b.lathe("pron_gilt", [(1.62, 14.4), (1.76, 14.46), (1.76, 14.58), (1.62, 14.64)], 16, 0, 0, False)
    # It looks round: an eighth of a turn to each side.
    with b.moving("turn", (0, MIDDLE, 14.64), (0, 0, 1), 32, ((0, 0), (0.25, -45), (0.75, 45), (1, 0))):
        with b.within(Matrix.Translation((0, MIDDLE, 0))):
            b.lathe("verdigris", [(1.66, 14.64), (1.66, 15.15)], 16, 0, 0, False)
            b.lathe("pron_gilt", [(1.62, 15.15), (1.76, 15.2), (1.76, 15.32), (1.4, 15.4), (0, 15.45)], 16, 0, 0, False)
            b.lathe("pron_shop_copper", [(1.05, 15.3), (1.15, 15.9), (0.95, 16.6), (0.5, 17.2)], 12, 0, 0.1, True, 2)
            for s in (-1, 1):  # a fork that holds the tube by its pins
                b.box("pron_gilt", (s * 1.75 - 0.14, -0.35, 15.2), (s * 1.75 + 0.14, 0.45, 18.0), bottom=True)
                b.beam("iron", (s * 1.2, 0.05, 17.6), (s * 2.0, 0.05, 17.6), 0.5, 0.5)
        tube = Matrix.Translation((0, -6.5, 21.2)) @ Matrix.Rotation(math.radians(-111.5), 4, "X")  # z runs from the lens to the eye
        long = 15.96

        def radius(s):
            return 2.6 - 1.68 * s / long
        with b.within(tube):
            b.lathe("pron_gilt", [(2.2, 0.4), (2.3, -0.04), (2.5, -0.12), (2.72, -0.04), (2.74, 0.35), (2.56, 0.46)], 24, 0, 0, False)
            profile = [(radius(s), s, s / long) for s in (0.4, 2.0, 3.75)]
            profile += [(radius(s) + out, s, v) for s, out, v in
                        ((3.75, 0.1, 0.235), (3.95, 0.13, 0.247), (5.15, 0.10, 0.322), (5.2, 0.05, 0.33), (6.15, 0.05, 0.388), (6.2, 0.0, 0.39))]
            profile += [(radius(s), s, 0.39 + 0.30 * (s - 6.2) / 5.2) for s in (7.8, 9.6, 11.4)]
            turned(b, "pron_shop_tube", profile, 24, 4)
            collar = [(11.35, 1.4, 0.70), (11.4, 2.02, 0.71), (11.62, 2.1, 0.735), (11.75, 2.0, 0.75), (12.0, 1.97, 0.757), (13.0, 1.82, 0.83),
                      (13.12, 1.9, 0.838), (13.3, 1.9, 0.855), (13.45, 1.78, 0.865), (13.6, 1.84, 0.878), (13.85, 1.8, 0.90), (14.05, 1.66, 0.912),
                      (14.08, 1.05, 0.915)]
            turned(b, "pron_shop_tube", [(r, s, v) for s, r, v in collar], 24, 4)
            turned(b, "pron_shop_tube", [(radius(13.9), 13.9, 0.92), (radius(15.6), 15.6, 0.99)], 24, 4)
            b.lathe("pron_gilt", [(0.95, 15.6), (1.08, 15.66), (1.08, 15.9), (0.8, 15.98), (0.72, 15.85)], 20, 0, 0, False)
            b.face("dark", [(0.74 * math.cos(a), 0.74 * math.sin(a), 15.86) for a in (2 * math.pi * i / 20 for i in range(20))])
            for i in range(12):  # studs on the collar
                a = 2 * math.pi * i / 12
                with b.within(Matrix.Rotation(a, 4, "Z") @ Matrix.Translation((1.9, 0, 12.5)) @ Matrix.Rotation(math.radians(90), 4, "Y")):
                    b.lathe("gold", [(0.09, -0.02), (0.08, 0.06), (0, 0.11)], 6, 0, 0, False)
            with b.within(Matrix.Rotation(math.radians(90), 4, "X")):  # the same frame seen from in front of the lens
                medallion(b, "pron_shop_lens", 0, -0.22, 0, 2.28, 2.28, 0.3, 24, 0.96, 4)
                with b.within(Matrix.Translation((0, 9.72, 0))):  # the finder on top
                    b.lathe("pron_shop_copper", [(0.62, 1.2), (0.62, 2.2)], 12, 0, 0, False)
                    b.lathe("verdigris", [(0.82, 2.0), (0.82, 2.7)], 12, 0, 0, False)
                    b.lathe("pron_gilt", [(0.82, 2.7), (0.9, 2.74), (0.9, 2.88), (0.6, 2.95), (0, 2.97)], 12, 0, 0, False)


def item_porch(b):
    """The porch with the potion over its arch: a little vault of its own, its walls leaning in."""
    outline = [(2.8, 0), (2.1, 6.0), (1.3, 7.2), (0, 7.5)]
    mouth = [(1.7, 0), (1.45, 2.4), (1.3, 3.4), (0.75, 4.05), (0, 4.3)]

    def front(x, z, out=0.0):
        return (x, -10.1 + 0.07 * z - out, z)
    for s in (-1, 1):
        spots = [(s * x, z) for x, z in outline] + [(s * x, z) for x, z in reversed(mouth)]
        b.face("cream_brick", [front(*p) for p in (spots if s > 0 else spots[::-1])])
        for (x0, z0), (x1, z1) in zip(outline, outline[1:]):
            b.beam("timber", front(s * (x0 - 0.2), max(0, z0 - 0.1)), front(s * max(0, x1 - 0.2), z1 - 0.15), 0.26, 0.44)
        for (x0, z0), (x1, z1) in zip(mouth, mouth[1:]):  # the carved rope round the mouth, red and cream
            n = max(1, round(math.hypot(x1 - x0, z1 - z0) / 0.36))
            for i in range(n):
                p, q = ((x0 + (x1 - x0) * k / n + 0.12, z0 + (z1 - z0) * k / n + (0.1 if z0 > 3 else 0)) for k in (i, i + 1))
                b.tint = 0.7
                b.beam("pron_red_paint" if i % 2 else "marble", front(s * p[0], p[1], 0.04), front(s * q[0], q[1], 0.04), 0.2, 0.2)
                b.tint = 1.0
            b.beam("timber", front(s * (x0 + 0.33), z0 + (0.28 if z0 > 3 else 0)), front(s * (x1 + 0.33 * (x1 > 0)), z1 + (0.28 if z1 > 3 else 0)), 0.16, 0.22)
            jamb = [front(s * x0, z0), (s * x0, -5.75, z0), (s * x1, -5.75, z1), front(s * x1, z1)]
            b.face("lime_wall" if z0 < 3 else "timber", jamb if s < 0 else jamb[::-1])
        side = 90 if s > 0 else 270
        with b.within(leaning(side, (2.8, 0), (2.1, 6.0)) @ Matrix.Translation((s * -7.9, 0, 0))):
            tinted(b, 1.0, lambda: glazed(b, "cream_brick", -2.2, 2.2, 0, 6.0, [(0, 0.55, 2.3, 3.9, "lattice_pron_shop_small")]))
            rail(b, -2.2, 2.2, 0.35, 0.6)
            rail(b, -1.95, 1.95, 1.95, 0.3)
            rail(b, -1.95, 1.95, 4.8, 0.3)
            for x in (-1.95, 1.85):
                post(b, x, 0, 6.0, 0.4)
            for k in (-1, 1):
                b.beam("timber", (k * 1.7, -0.05, 1.8), (k * 0.2, -0.05, 0.65), 0.16, 0.3)
            band(b, "pron_shop_frieze", (-2.1, 0, 0), (2.1, 0, 0), (0.13, 5.0), (0.13, 5.3), 5)
    rail_y = -10.1 + 0.07 * 5.2
    b.box("timber", (-1.9, rail_y - 0.12, 4.95), (1.9, rail_y + 0.02, 5.4), bottom=True)
    medallion(b, "pron_shop_potion", 0, rail_y - 0.22, 5.35, 0.78, 0.78, 0.14, 18, 0.9)
    hoop(b, "timber", 0, rail_y - 0.2, 5.35, 0.8, 0.8, 0.09, 18)
    b.face("castle_stone", [(-1.7, -10.1, 0.03), (1.7, -10.1, 0.03), (1.7, -5.75, 0.03), (-1.7, -5.75, 0.03)])
    spots = [(s * x, z) for s, part in ((1, mouth), (-1, mouth[-2::-1])) for x, z in part]
    b.face("dark", [(x, -5.75, z) for x, z in spots])
    plank_door(b, -1.25, 1.25, 0, 3.4, -5.78)
    with b.within(turn(90)):  # along x the roof runs north
        line = [(-2.35, 5.85), (-1.9, 6.75), (-1.1, 7.45), (0, 7.75), (1.1, 7.45), (1.9, 6.75), (2.35, 5.85)]
        roof(b, -10.0, -5.9, line, "roof_orange", seed=5, barge="timber")


def buttress(b, angle):
    """A copper shod foot that runs out from a corner wall."""
    with b.within(turn(angle, 0, MIDDLE) @ Matrix.Translation((0.16, 0, 0))):
        near, knee, far = (7.7, 0.68, 1.1), (8.8, 0.56, 1.1), (11.0, 0.42, 0.2)  # distance, half width, height
        for (d0, w0, h0), (d1, w1, h1) in ((near, knee), (knee, far)):
            b.face("pron_shop_copper", [(-w1, -d1, h1), (w1, -d1, h1), (w0, -d0, h0), (-w0, -d0, h0)])
            b.face("pron_shop_copper", [(w1, -d1, 0), (w0, -d0, 0), (w0, -d0, h0), (w1, -d1, h1)])
            b.face("pron_shop_copper", [(-w0, -d0, 0), (-w1, -d1, 0), (-w1, -d1, h1), (-w0, -d0, h0)])
        b.face("pron_shop_copper", [(-0.42, -11.0, 0), (0.42, -11.0, 0), (0.42, -11.0, 0.2), (-0.42, -11.0, 0.2)])
        b.beam("pron_gilt", (-0.57, -8.8, 1.08), (0.57, -8.8, 1.08), 0.22, 0.12)
        for s in (-1, 1):
            b.beam("pron_gilt", (s * 0.54, -8.8, 0), (s * 0.54, -8.8, 1.1), 0.06, 0.2)
        b.beam("pron_gilt", (-0.44, -10.95, 0.2), (0.44, -10.95, 0.2), 0.12, 0.08)


@stands_for("도구점")
def item_shop(b):
    """An eight sided timber house under a round roof, with a telescope as tall as a house on top."""
    for i in range(8):
        kind = "door" if i == 0 else "shuttered" if i % 2 else "arched"
        on_drum(b, 8, OCTAGON, i, lambda wide: item_wall(b, wide / 2, kind), 0, MIDDLE)
        on_drum(b, 8, OCTAGON + 0.32, i, lambda wide: cornice(b, wide / 2), 0, MIDDLE)
    b.tint = 1.15
    b.lathe("timber", [(OCTAGON, 7.1), (OCTAGON + 0.36, 7.15)], 8, 0, MIDDLE, False, 16, math.radians(22.5))
    b.lathe("timber", [(9.02, 8.02), (9.02, 8.12), (7.35, 8.12), (7.3, 7.5)], 8, 0, MIDDLE, False, 16, math.radians(22.5))
    b.tint = 0.8
    for out in (9.0, 7.5):  # worn edges of the parapet
        b.lathe("carved", [(out + 0.04, 8.1), (out + 0.04, 8.18), (out - 0.16, 8.18), (out - 0.16, 8.1)], 8, 0, MIDDLE, False, 16, math.radians(22.5))
    b.tint = 1.0
    first = len(b.faces)
    round_roof(b, 8, [(8.0, 7.55), (7.35, 9.1), (6.6, 10.6), (5.5, 12.0), (3.6, 13.05), (1.4, 13.75)], "roof_orange", 0, MIDDLE, seed=4)
    item_porch(b)
    weathered(b, first, 8)
    for way in (1, -1):  # the stone arch over the roof that carries the telescope
        line = [(0, MIDDLE - way * d, z) for d, z in ((8.4, 7.9), (7.2, 10.5), (5.9, 12.6), (3.4, 13.75), (0.2, 14.5))]
        b.sweep("timber", line, [(-0.62, -0.9, 0), (-0.62, 0, 0.3), (0.62, 0, 0.7), (0.62, -0.9, 1)])
        for s in (-1, 1):
            for p, q in zip(line, line[1:]):
                b.beam("carved", (p[0] + s * 0.55, p[1], p[2] + 0.03), (q[0] + s * 0.55, q[1], q[2] + 0.03), 0.2, 0.2)
    for angle in (45, 135, 225, 315):
        buttress(b, angle)
    telescope(b)


def cornice(b, half):
    """The painted fans under the parapet, between two mouldings."""
    n = 2
    for i in range(n):
        x0, x1 = -half + 2 * half * i / n, -half + 2 * half * (i + 1) / n
        b.quad("pron_shop_fans", (x0, 0, 7.12), (x1, 0, 7.12), (x1, 0, 8.05), (x0, 0, 8.05), u=(0, 0.75))
    for z, high in ((7.16, 0.14), (8.02, 0.18)):
        rail(b, -half - 0.03, half + 0.03, z, high, 0.07, "timber")


# --- the job agency -------------------------------------------------------

HALL, HALL_Y = 5.86, -0.45  # corner radius of the hall and how far north its middle lies


def looking_up(x, y, z):
    """The frame in which a medallion lies flat with its picture upwards."""
    return Matrix.Translation((x, y, z)) @ Matrix.Rotation(math.radians(-90), 4, "X")


def hall_wall(b, half, kind):
    """One side of the hall. kind: "window", "brace" or "door"."""
    if kind == "window":
        glazed(b, "cream_brick", -half, half, 2.1, 6.0, [(0, 0.92, 3.85, 5.3, "lattice_pron_shop_green")])
        for s in (-1, 1):  # a broad pale frame about the rose one
            post(b, s * 1.27, 3.55, 5.6, 0.3, 0.06, "lime_wall")
        rail(b, -1.42, 1.42, 5.6, 0.24, 0.06, "lime_wall")
    elif kind == "brace":
        holed(b, "cream_brick", -half, half, 2.1, 6.0)
        for s in (-1, 1):
            b.beam("timber", (s * (half - 0.35), -0.05, 3.2), (s * 0.12, -0.05, 5.85), 0.2, 0.36)
    else:
        for s in (-1, 1):
            spots = [(s * 1.5, 2.1), (s * half, 2.1), (s * half, 6.0), (0, 6.0), (0, 5.7), (s * 1.5, 5.0)]
            b.face("cream_brick", [(x, 0, z) for x, z in (spots if s > 0 else spots[::-1])])
            jamb = [(s * 1.5, 0, 2.1), (s * 1.5, 4.55, 2.1), (s * 1.5, 4.55, 5.0), (s * 1.5, 0, 5.0)]
            b.face("cream_brick", jamb if s < 0 else jamb[::-1])
            head = [(s * 1.5, 0, 5.0), (s * 1.5, 4.55, 5.0), (0, 4.55, 5.7), (0, 0, 5.7)]
            b.face("timber", head if s < 0 else head[::-1])
            post(b, s * 1.68, 2.1, 5.2, 0.34, 0.12)
            for y in (0.0, 2.3):
                b.beam("timber", (s * 1.85, y - 0.04, 4.98), (0, y - 0.04, 5.82), 0.24, 0.34)
        b.face("dark", [(x, 4.55, z) for x, z in ((-1.5, 2.1), (1.5, 2.1), (1.5, 5.0), (0, 5.7), (-1.5, 5.0))])
        plank_door(b, -1.3, 1.3, 2.1, 4.9, 4.53)
    holed(b, "lime_wall", -half, half, 6.0, 7.3)
    for s in (-1, 1):
        post(b, s * (half - 0.12), 2.1, 6.2, 0.32, 0.12)
        if kind == "door":
            rail(b, min(s * 1.6, s * half), max(s * 1.6, s * half), 2.98, 0.4)
            rail(b, min(s * 1.6, s * half), max(s * 1.6, s * half), 2.27, 0.34)
    if kind != "door":
        rail(b, -half, half, 2.98, 0.4)
        rail(b, -half, half, 2.27, 0.34)
    rail(b, -half, half, 6.02, 0.42)


def hall_foot(b, half):
    """The lower storey: wooden panels between stout timbers, under the overhang."""
    b.tint = (0.75, 0.52, 0.34)
    b.face("planks", [(-half, 0, 0), (half, 0, 0), (half, 0, 2.1), (-half, 0, 2.1)])
    b.tint = 1.0
    rail(b, -half, half, 0.2, 0.4, 0.08)
    rail(b, -half, half, 1.9, 0.4, 0.12)
    for i in range(5):
        post(b, -half + 0.15 + (2 * half - 0.3) * i / 4, 0.4, 1.75, 0.3 if i % 4 == 0 else 0.22, 0.08)


def hall_eaves(b, half):
    """The carved and painted frieze that flares out under the roof."""
    for i in range(3):  # the ends of the roof beams
        x = -half + 2 * half * (i + 0.5) / 3
        b.tint = 0.5
        b.box("carved", (x - 0.2, -0.36, 8.05), (x + 0.2, 0.3, 8.75), bottom=True)
        b.tint = 1.0
        b.box("timber", (x - 0.16, -0.26, 7.85), (x + 0.16, 0.3, 8.05), bottom=True)


def chimney_tower(b, x, y):
    """A round tower of brick with timber hoops, a tiled cap and a wooden smoke hole."""
    def radius(z):
        return 1.95 - 0.43 * z / 10.6
    b.tint = (0.95, 0.93, 0.90)
    for mat, z0, z1 in (("lime_wall", 0, 2.1), ("cream_brick", 2.1, 9.4), ("lime_wall", 9.4, 10.6)):
        size = builder.MATERIALS[mat][0]
        b.lathe(mat, [(radius(z0), z0), (radius(z1), z1)], 16, x, y, False, round(11 / size))
    b.tint = 1.0
    for z0, z1 in ((0, 0.4), (1.9, 2.3), (2.55, 2.95), (7.2, 7.62), (9.17, 9.6)):
        b.lathe("timber", [(radius(z0), z0), (radius(z0) + 0.07, z0 + 0.02), (radius(z1) + 0.07, z1 - 0.02), (radius(z1), z1)], 16, x, y, False, 4)
    for angle in (0, 180):
        with b.within(facing(angle, radius(8.4) - 0.04, x, y)):
            pane(b, "lattice_pron_shop_small", -0.42, 0.42, 7.95, 8.85, y=-0.04)
            wooden_frame(b, 0, 0.42, 7.95, 8.85, 0.15)
    with b.within(Matrix.Translation((x, y, 0))):
        turned(b, "pron_shop_gilding", [(1.54, 10.55, 0), (1.66, 10.75, 0.35), (1.6, 10.95, 0.65), (1.7, 11.2, 1)], 16, 4)
    round_roof(b, 16, [(1.75, 11.2), (1.6, 11.65), (1.25, 12.08), (0.75, 12.34)], "roof_orange", x, y, hips=False, seed=round(x) + 20,
               width=0.36, course=0.3)
    with b.within(Matrix.Translation((x, y, 0))):
        turned(b, "pron_shop_vine_green", [(1.02, 12.22, 0), (0.98, 12.38, 0.2), (0.62, 12.5, 1)], 16, 2)
    b.lathe("pron_gilt", [(0.6, 12.44), (0.66, 12.56), (0.54, 12.6)], 16, x, y, False)
    with b.within(looking_up(x, y, 12.56)):
        medallion(b, "pron_shop_smoke_hole", 0, 0, 0, 0.6, 0.6, 0, 16, 0.94, 1)


def link(b, frame):
    """The low tiled passage between the hall and a chimney tower; it runs along x in its frame."""
    with b.within(frame):
        long = math.hypot(3.0, 1.15)
        lean = math.degrees(math.atan2(1.15, 3.0))
        for wall in (turn(lean, 4.3, -1.85), turn(180 - lean, 7.3, 0.7)):
            with b.within(wall):
                glazed(b, "lime_wall", 0, long, 0, 2.7, [(long / 2, 0.5, 1.15, 2.0, "lattice_pron_shop_small")], 0.1)
                rail(b, 0, long, 0.2, 0.4, 0.06)
                rail(b, 0, long, 2.55, 0.26, 0.1)
        tiles(b, "roof_orange", [(4.6, -2.45, 2.5), (7.5, -1.45, 2.55), (7.5, 0, 3.65), (4.6, 0, 3.85)], seed=31)
        tiles(b, "roof_orange", [(7.5, 1.45, 2.55), (4.6, 2.45, 2.5), (4.6, 0, 3.85), (7.5, 0, 3.65)], seed=32)
        ridge(b, "roof_brown", (4.6, 0, 3.92), (7.5, 0, 3.72), 0.18)


def agency_stairs(b):
    """Ten steps between sloping rails, up to the hall's floor."""
    x0, x1, n = -1.55, 1.5, 10
    for i in range(n):
        y = -8.5 + 2.65 * i / n
        z = 2.1 * (i + 0.8) / n
        tone = random.Random(i).uniform(0.8, 1.0)
        b.tint = (tone, 0.93 * tone, 0.78 * tone)
        b.box("castle_stone", (x0 + 0.55, y, 0), (x1 - 0.55, -5.8, z))
        b.box("carved", (x0 + 0.55, y - 0.05, z - 0.07), (x1 - 0.55, y + 0.3, z + 0.01), bottom=True)
        b.tint = 0.85
        for a, c in ((x0, x0 + 0.55), (x1 - 0.55, x1)):
            b.box("church_stone", (a, y, 0), (c, -5.8, z + 0.03))
    b.tint = 1.0
    b.face("castle_stone", [(x0, -5.9, 2.1), (x1, -5.9, 2.1), (x1, -1.3, 2.1), (x0, -1.3, 2.1)])

    def top(y):
        return 3.4 * (y + 10.1) / 4.3

    def low(y):
        return max(0.0, 2.1 * (y + 8.5) / 2.7)
    for x in (x0 - 0.02, x1 + 0.02):
        b.beam("timber", (x, -10.1, 0.02), (x, -5.75, top(-5.75)), 0.2, 0.24)
        b.beam("timber", (x, -8.5, 0.05), (x, -5.75, low(-5.75) + 0.05), 0.16, 0.26)
        for y in (-9.4, -8.6, -7.85, -7.1, -6.4, -5.8):
            b.box("timber", (x - 0.09, y - 0.1, low(y)), (x + 0.09, y + 0.1, top(y)), top=False, grain="turn")


@stands_for("직업소개소")
def job_agency(b):
    """An eight sided hall on a wooden foot, and three chimney towers tied to it by low tiled passages."""
    kinds = ["door", "window", "brace", "window"] + ["brace", "window"] * 2
    for i, kind in enumerate(kinds):
        on_drum(b, 8, HALL, i, lambda wide: hall_wall(b, wide / 2, kind), 0, HALL_Y)
        on_drum(b, 8, 4.8, i, lambda wide: hall_foot(b, wide / 2), 0, HALL_Y)
        on_drum(b, 8, HALL + 0.2, i, lambda wide: hall_eaves(b, wide / 2), 0, HALL_Y)
    b.face("timber", [(x, y, 2.1) for x, y in reversed(ring(8, HALL, None, 0, HALL_Y))])
    first = len(b.faces)
    start = math.radians(-112.5)
    with b.within(Matrix.Translation((0, HALL_Y, 0)) @ Matrix.Rotation(start, 4, "Z")):
        turned(b, "pron_shop_eaves", [(HALL, 7.2, 0), (6.0, 7.75, 0.3), (6.08, 8.55, 0.8), (6.22, 8.85, 1)], 8, 8)
    b.lathe("timber", [(6.2, 8.82), (6.42, 8.86), (6.42, 9.0)], 8, 0, HALL_Y, False, 12, start)
    round_roof(b, 8, [(6.42, 8.98), (5.5, 10.05), (4.1, 11.0), (2.6, 11.75), (1.2, 12.25)], "roof_orange", 0, HALL_Y, seed=6)
    with b.within(Matrix.Translation((0, HALL_Y, 0))):
        turned(b, "pron_shop_vine", [(2.3, 11.85, 0), (2.25, 12.05, 0.08), (1.2, 12.45, 1)], 24, 2)
        b.tint = (0.95, 0.93, 0.9)
        b.lathe("cream_brick", [(1.22, 12.2), (0.84, 13.85)], 16, 0, 0, False, 2)
        b.lathe("cream_brick", [(0.82, 15.0), (0.6, 16.2)], 16, 0, 0, False, 1)
        b.tint = 1.0
        turned(b, "pron_shop_gilding", [(0.84, 13.8, 0), (1.36, 14.4, 0.8), (1.44, 14.5, 1)], 16, 3)
        turned(b, "pron_shop_gilding", [(0.6, 16.15, 0.5), (0.98, 16.5, 0.9), (1.02, 16.62, 1)], 16, 3)
        b.lathe("pron_gilt", [(1.02, 16.6), (1.0, 16.68), (0.86, 16.66)], 16, 0, 0, False)
    round_roof(b, 16, [(1.46, 14.48), (0.8, 15.12)], "roof_orange", 0, HALL_Y, hips=False, seed=7, width=0.34, course=0.3)
    with b.within(looking_up(0, HALL_Y, 16.62)):
        medallion(b, "pron_shop_smoke_hole", 0, 0, 0, 0.98, 0.98, 0, 16, 0.96, 1)
    for x, y, frame in ((8.87, -0.4, turn(0, 0, -0.35)), (-8.87, -0.4, turn(180, 0, -0.35)), (0.2, 8.25, turn(90, 0.18, -0.35))):
        chimney_tower(b, x, y)
        link(b, frame)
    weathered(b, first, 9)
    agency_stairs(b)


# --- the knights' guild ---------------------------------------------------

def lined(b, x, points, width=0.2, high=0.42, mat="timber"):
    """Beams along a bent line of (y, z) at one x."""
    for (y0, z0), (y1, z1) in zip(points, points[1:]):
        b.beam(mat, (x, y0, z0), (x, y1, z1), width, high)


def flank(b, x, s, points, mat="cream_brick"):
    """A flat wall at x that faces east (s = 1) or west; points: (y, z), counter-clockwise seen from the east."""
    b.face(mat, [(x, y, z) for y, z in (points if s > 0 else points[::-1])])


def teal_window(b, m, h, low, high):
    """Green glass in lead under an arch of yellow stones."""
    pane(b, "lattice_pron_shop_knight", m - h, m + h, low, high, True, y=-0.03)
    tinted(b, YELLOW, lambda: surround(b, m, h, low, high, "castle_stone", 0.3, 7))


def teal_slit(b, m, h, low, high):
    pane(b, "lattice_pron_shop_slit", m - h, m + h, low, high, y=-0.03)
    wooden_frame(b, m, h, low, high, 0.1, "carved")


def dark_slit(b, m, h, low, high):
    window(b, m - h, m + h, low, high, True, "lattice_dark", "iron", y=-0.1, deep=0.07, sill=False, bars=1, thick=0.05)
    tinted(b, 0.7, lambda: surround(b, m, h, low, high, size=0.13, stones=5))


def knights_front(b, half, v_top, rail_z, high):
    """The timbers at the foot of a bay: sill, rail, corner posts and a pair of braces that meet below."""
    rail(b, -half, half, 0.2, 0.4)
    rail(b, -half, half, rail_z, 0.36)
    for s in (-1, 1):
        post(b, s * (half - 0.16), 0, high, 0.32)
        b.beam("timber", (s * (half - 0.4), -0.05, v_top), (s * 0.12, -0.05, 0.45), 0.18, 0.32)


def great_wing(b, s):
    """One of the two tall wings beside the door, its roof bent over like a hull."""
    m, half = s * 4.03, 1.8
    for angle, low, high in ((0, 8.0, 7.2), (180, 7.0, 6.2)):
        with b.within(leaning(angle, (low, 0), (high, 4.5), m)):
            holed(b, "cream_brick", -half, half, 0, 4.5)
            tinted(b, BROWN, lambda: rail(b, -half, half, 0.75, 0.75, 0.01, "cream_brick"))
            knights_front(b, half, 2.6, 2.9, 4.5)
        with b.within(facing(angle, high, m)):
            holed(b, "cream_brick", -half, half, 4.5, 7.0)
            teal_window(b, 0, 0.72, 4.6, 6.2)
            for k in (-1, 1):
                post(b, k * (half - 0.16), 4.5, 7.0, 0.32)
            rail(b, -half, half, 6.82, 0.5, 0.1)
            b.quad("pron_shop_frieze", (-half, -0.13, 6.62), (half, -0.13, 6.62), (half, -0.13, 7.02), (-half, -0.13, 7.02), u=(0, 0.45))
    side = [(-8, 0), (7, 0), (6.2, 4.5), (6.2, 6.8), (5.1, 9.0), (2.9, 11.2), (-3.9, 11.2), (-6.1, 9.0), (-7.2, 6.8), (-7.2, 4.5)]
    for x, way in ((m + half, 1), (m - half, -1)):
        flank(b, x, way, side)
        if way == s:  # the outer flank is tiled above the frieze
            spots = [(-7.2, 6.8), (6.2, 6.8), (5.1, 9.0), (2.9, 11.15), (-3.9, 11.15), (-6.1, 9.0)]
            spots = spots if s > 0 else [spots[1], spots[0], *spots[:1:-1]]
            tiles(b, "roof_brown", [(x, y, z) for y, z in spots], seed=s + 19, under=None)
        edge = x + way * 0.03
        lined(b, edge, [(y + 0.2, z) for y, z in ((-8, 0), (-7.2, 4.5), (-7.2, 6.9))], 0.16)
        lined(b, edge, [(y - 0.2, z) for y, z in ((7, 0), (6.2, 4.5), (6.2, 6.9))], 0.16)
        lined(b, edge, ((-7.8, 0.2), (6.8, 0.2)), 0.1, 0.4)
        lined(b, edge, ((-7.4, 2.9), (6.4, 2.9)), 0.12, 0.36)
        with b.within(turn(90 if way > 0 else 270) @ Matrix.Translation((0, -abs(x) if way * s > 0 else abs(x), 0))):
            for y in (-6.35, 5.35):
                teal_slit(b, way * y, 0.26, 4.6, 5.8)
    hull = [(-7.4, 6.95), (-6.85, 8.1), (-6.1, 9.15), (-5.1, 10.25), (-3.9, 11.1), (-2.3, 11.45), (-0.5, 11.55)]
    roof(b, m - half - 0.04, m + half + 0.04, hull + [(-1.0 - y, z) for y, z in hull[-2::-1]], "roof_brown", seed=11 + s, top=False)


def small_wing(b, s):
    """The lower wing outside it: brick below, tiles above, even on its flank."""
    m, half = s * 6.95, 1.1
    for angle, low, high in ((0, 6.0, 5.4), (180, 5.0, 4.4)):
        with b.within(leaning(angle, (low, 0), (high, 4.5), m)):
            holed(b, "cream_brick", -half, half, 0, 4.5)
            knights_front(b, half, 1.3, 1.5, 4.5)
            dark_slit(b, 0, 0.3, 2.75, 3.75)
            b.quad("pron_shop_frieze", (-half, -0.16, 4.1), (half, -0.16, 4.1), (half, -0.16, 4.5), (-half, -0.16, 4.5), u=(0, 0.28))
    x = s * 8.05
    flank(b, x, s, [(-6, 0), (5, 0), (4.4, 4.5), (-5.4, 4.5)])
    spots = [(-5.4, 4.5), (4.4, 4.5), (4.35, 6.8), (3.8, 7.9), (1.9, 8.7), (-2.9, 8.7), (-4.8, 7.9), (-5.4, 6.8)]
    spots = spots if s > 0 else [spots[1], spots[0], *spots[:1:-1]]
    tiles(b, "roof_brown", [(x, y, z) for y, z in spots], seed=s + 15, under=None)
    with b.within(facing(90 * s % 360, 8.05)):
        for y in (-4.45, -3.3, 2.3, 3.45):
            teal_slit(b, s * y, 0.26, 2.4, 3.6)
        for y in (-3.75, 2.75):
            dark_slit(b, s * y, 0.42, 5.7, 7.2)
        b.quad("pron_shop_frieze", (-5.5 if s > 0 else -4.5, -0.13, 4.1), (4.5 if s > 0 else 5.5, -0.13, 4.1),
               (4.5 if s > 0 else 5.5, -0.13, 4.55), (-5.5 if s > 0 else -4.5, -0.13, 4.55))
        rail(b, -5.8 if s > 0 else -4.8, 4.8 if s > 0 else 5.8, 0.2, 0.4, 0.06)
        rail(b, -5.8 if s > 0 else -4.8, 4.8 if s > 0 else 5.8, 1.15, 0.3, 0.015)
    for sign, corner, top in ((1, -6, -5.4), (-1, 5, 4.4)):
        lined(b, x - s * 0.055, [(corner + sign * 0.15, 0), (top + sign * 0.15, 4.4)], 0.14)
    bent = [(-5.6, 4.5), (-5.52, 6.85), (-4.9, 7.95), (-2.9, 8.72), (-0.5, 8.8)]
    roof(b, s * 6.95 - 1.15, s * 6.95 + 1.15, bent + [(-1.0 - y, z) for y, z in bent[-2::-1]], "roof_brown", seed=17 + s, top=False)


def middle_house(b):
    """The narrow house over the door; it runs far out to the north, over the yard."""
    half = 1.47
    with b.within(facing(0, 6.5)):
        holed(b, "cream_brick", -half, half, 5.6, 7.9)
        for k in (-1, 1):
            post(b, k * (half - 0.15), 5.6, 7.9, 0.3)
            b.beam("timber", (k * (half - 0.35), -0.05, 7.6), (k * 0.1, -0.05, 5.95), 0.18, 0.28)
        rail(b, -half, half, 5.75, 0.3)
        rail(b, -half, half, 7.85, 0.34)
    with b.within(leaning(0, (6.5, 7.9), (5.3, 10.15))):
        holed(b, "cream_brick", -half, half, 7.9, 10.3)
        teal_window(b, 0, 0.62, 8.25, 9.7)
        for k in (-1, 1):
            post(b, k * (half - 0.15), 7.9, 10.3, 0.3)
        b.quad("pron_shop_frieze", (-half, -0.14, 10.02), (half, -0.14, 10.02), (half, -0.14, 10.36), (-half, -0.14, 10.36), u=(0, 0.36))
    side = [(-6.5, 5.6), (4.0, 5.6), (8.0, 10.1), (8.0, 12.3), (-3.4, 12.3), (-5.3, 10.1), (-6.5, 7.9)]
    for s in (-1, 1):
        x = s * half
        flank(b, x, s, side)
        lined(b, x, [(-6.4, 5.7), (-6.4, 7.9), (-5.25, 10.1)], 0.14, 0.3)
        lined(b, x, [(4.0, 5.8), (7.9, 10.2), (7.9, 12.2)], 0.14, 0.3)
        lined(b, x, [(-6.3, 9.0 - 1.1), (5.8, 7.9)], 0.12, 0.34)
        a, c = ((x, -4.4, 0), (x, 8.0, 0))[::s]
        band(b, "pron_shop_frieze", a, c, (0.06, 11.0), (0.06, 11.45), 12)
    b.face("timber", [(-half, 4.0, 5.6), (-half, 8.0, 10.1), (half, 8.0, 10.1), (half, 4.0, 5.6)])
    b.face("timber", [(-half, 4.0, 5.6), (half, 4.0, 5.6), (half, -6.5, 5.6), (-half, -6.5, 5.6)])
    roof(b, -half - 0.12, half + 0.12, [(-5.45, 10.3), (-4.6, 11.35), (-3.4, 12.2), (-1.8, 12.45), (8.1, 12.45), (8.15, 10.05)], "roof_brown",
         seed=23, top=False)
    stack(b, 0, -0.65, 12.2, 16.1, 1.2, 0.95, 1.4, 1.15)


def knights_door(b):
    """The deep doorway between the great wings, the beam over it and the brick slopes above that."""
    with b.within(facing(0, 5.0)):
        holed(b, "cream_brick", -2.25, 2.25, 0, 4.5, [(-1.68, 1.68, 0.1, 3.5)], 4.3, "cream_brick", None)
        for s in (-1, 1):
            post(b, s * 1.9, 0, 4.5, 0.4)
        rail(b, -2.25, 2.25, 3.7, 0.42)
        b.face("castle_stone", [(-1.68, 0, 0.11), (1.68, 0, 0.11), (1.68, 4.3, 0.11), (-1.68, 4.3, 0.11)])
        plank_door(b, -1.68, 1.68, 0.1, 3.5, 4.3)
        for y in (1.4, 2.9):  # frames that hold up the passage
            for s in (-1, 1):
                b.box("timber", (s * 1.68 - 0.06, y - 0.14, 0.1), (s * 1.68 + 0.06, y + 0.14, 3.5), top=False, grain="turn")
            b.box("timber", (-1.68, y - 0.14, 3.3), (1.68, y + 0.14, 3.52), bottom=True)
    with b.within(facing(180, 4.0)):
        holed(b, "cream_brick", -2.25, 2.25, 0, 4.5)
        for s in (-1, 1):
            post(b, s * 1.75, 0, 4.5, 0.36)
        for z in (0.2, 3.2, 4.2):
            rail(b, -2.25, 2.25, z, 0.36)
    b.box("timber", (-2.25, -5.4, 4.45), (2.25, 4.4, 5.6), bottom=True)
    for angle, out in ((0, 5.4), (180, 4.4)):
        with b.within(facing(angle, out)):
            rail(b, -2.25, 2.25, 4.62, 0.3, 0.1)
            b.quad("pron_shop_frieze", (-2.25, -0.08, 4.85), (2.25, -0.08, 4.85), (2.25, -0.08, 5.3), (-2.25, -0.08, 5.3), u=(0, 0.45))
            rail(b, -2.25, 2.25, 5.47, 0.24, 0.12)
    for s in (-1, 1):
        x0, x1 = sorted((s * 1.4, s * 2.3))
        b.face("cream_brick", [(x0, -5.5, 5.6), (x1, -5.5, 5.6), (x1, -3.7, 9.0), (x0, -3.7, 9.0)])
        b.face("cream_brick", [(x0, -3.7, 9.0), (x1, -3.7, 9.0), (x1, 2.8, 9.0), (x0, 2.8, 9.0)])
        b.face("cream_brick", [(x1, 4.4, 5.6), (x0, 4.4, 5.6), (x0, 2.8, 9.0), (x1, 2.8, 9.0)])
        b.beam("timber", (s * 1.85, -5.1, 6.5), (s * 1.85, -4.9, 6.8), 0.8, 0.14)


def knights_tower(b, x, height):
    """A slender round tower; its head stands out on brackets and wears a tall cone."""
    y, n = -0.45, 12
    drum(b, "cream_brick", n, [(1.5, 0), (1.5, 7.9)], x, y, cap=False)
    b.lathe("timber", [(1.5, 0), (1.57, 0.02), (1.57, 0.42), (1.5, 0.45)], 24, x, y, False, 4)
    b.tint = BROWN
    b.lathe("cream_brick", [(1.5, 0.4), (1.53, 0.42), (1.53, 0.95), (1.5, 1.0)], 24, x, y, False, 2)
    b.tint = 1.0
    b.lathe("carved", [(1.5, 7.5), (1.62, 7.56), (1.62, 7.75), (1.55, 7.85), (2.1, 8.5)], 24, x, y, False, 4)
    b.lathe("timber", [(2.1, 8.45), (2.34, 8.5), (2.34, 8.95), (2.22, 9.0)], 24, x, y, False, 6)
    drum(b, "cream_brick", n, [(2.22, 8.9), (2.22, 11.6)], x, y, cap=False)
    for i in range(n):
        on_drum(b, n, 1.62, i, lambda wide: b.box("carved", (-0.16, -0.42, 7.95), (0.16, 0.1, 8.5), bottom=True), x, y)
        if i % 3 == 0:
            on_drum(b, n, 2.22, i, lambda wide: dark_slit(b, 0, 0.36, 9.4, 10.85), x, y)
        for k in (-0.28, 0.28):
            on_drum(b, n, 2.22, i, lambda wide: b.box("carved", (k - 0.13, -0.26, 11.2), (k + 0.13, 0.05, 11.62), bottom=True), x, y)
    b.lathe("timber", [(2.2, 11.5), (2.42, 11.56), (2.45, 11.74)], 24, x, y, False, 6)
    round_roof(b, n, [(2.46, 11.7), (2.2, 12.7), (1.82, 14.6), (0.95, height - 3.0), (0.04, height)], "roof_brown", x, y, hips=False,
               seed=round(x) + 40, course=0.46)
    b.lathe("iron", [(0.12, height - 0.4), (0.1, height + 0.1), (0.2, height + 0.25), (0.04, height + 0.45), (0, height + 1.1)], 8, x, y, False)


@stands_for("기사단")
def knights_guild(b):
    """Five steep narrow houses side by side between two towers."""
    for s in (-1, 1):
        great_wing(b, s)
        small_wing(b, s)
    knights_tower(b, -7.78, 20.7)
    knights_tower(b, 7.78, 20.3)
    knights_door(b)
    middle_house(b)
    for i, (mat, points, uvs, tint) in enumerate(b.faces):  # its brick is browner than the shops'
        if mat == "cream_brick":
            tint = tint if isinstance(tint, tuple) else (tint,) * 3
            b.faces[i] = (mat, points, uvs, (tint[0] * 0.90, tint[1] * 0.80, tint[2] * 0.68))
