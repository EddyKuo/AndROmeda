"""The street trees of Lighthalzen (리히타르젠/나무01, 나무02): a straight trunk under a round, dense crown.

The leaves are Prontera's photographed sprays (make_plants.py, pron_tree_leaves), tinted to the original's dark
olive (lt_tree02); the bark is the shared bark photograph. Three variants of each, turned and sized a little in
every place (vary), the same in every build.
"""
import math
import random

from mathutils import Matrix, Vector

import builder

from . import stands_for

UP = Vector((0, 0, 1))
LEAVES = "pron_tree_leaves"
builder.CUT_OUT.add(LEAVES)  # Prontera's garden says so too, but it may load after these are made
SPRAYS = [((k % 2) * 0.5, 0.5 - (k // 2) * 0.5) for k in range(4)]
OLIVE = (0.80, 0.86, 0.62)  # the photographed leaves times this come near lt_tree02


def spray(p, base, along, facing, size, normal, light, rng, tint):
    along = along.normalized()
    side = along.cross(facing)
    if side.length < 1e-3:
        side = along.cross(Vector((1, 0, 0)))
    side = side.normalized() * size / 2
    tip = along * size
    points = [base - side, base + side, base + side + tip, base - side + tip]
    u, v = rng.choice(SPRAYS)
    e = 0.004
    uvs = [(u + e, v + e), (u + 0.5 - e, v + e), (u + 0.5 - e, v + 0.5 - e), (u + e, v + 0.5 - e)]
    normals = [(normal + (q - base - tip * 0.5) * (0.35 / size)).normalized() for q in points]
    t = rng.uniform(0.86, 1.0)
    p.faces.append((LEAVES, points, uvs, normals, (t * tint[0], t * tint[1], t * tint[2] * rng.uniform(0.92, 1.0), light)))


def round_tree(p, height, reach, low, seed, boughs=26):
    """A broadleaf with a crown like an egg on its end: widest a little below its middle."""
    rng = random.Random(seed)
    lean = Vector((rng.uniform(-0.12, 0.12), rng.uniform(-0.12, 0.12), 0))
    trunk = [Vector((0, 0, -0.3))] + [Vector((0, 0, z)) + lean * (z / height) ** 1.5 for z in (0.6, 1.6, low + 0.4, low + 1.6, height * 0.75, height - 0.6)]
    p.limb("bark", trunk, [0.32, 0.25, 0.22, 0.19, 0.15, 0.09, 0.03], 8, 0.7)
    middle = low + (height - low) * 0.45

    def width(t):  # share of the crown's height -> share of its reach
        return max(0.05, math.sin(math.pi * min(1.0, max(0.0, t)) ** 0.85))

    def crown_normal(at):
        out = at - Vector((lean.x * 0.5, lean.y * 0.5, middle))
        out.z *= 0.7
        return (out.normalized() + UP * 0.35).normalized()

    def crown_light(at, outward):
        t = (at.z - low) / (height - low)
        r = max(0.3, reach * width(t))
        deep = min(1.0, Vector((at.x, at.y, 0)).length / r)
        return 0.55 + 0.4 * deep ** 1.3 * (0.75 + 0.25 * outward) + 0.1 * max(0.0, min(1.0, t))

    for k in range(boughs):
        t = (k + rng.uniform(0.1, 0.9)) / boughs
        z = low + (height - low) * (0.05 + 0.75 * t)
        a = k * 2.39996 + rng.uniform(-0.3, 0.3)
        out = Vector((math.cos(a), math.sin(a), 0))
        length = reach * width((z - low) / (height - low) + 0.1) * rng.uniform(0.8, 1.0)
        root = trunk[3].lerp(trunk[5], min(1.0, (z - low) / (height - low)))
        tip = root + out * length + UP * (length * (0.35 + 0.5 * t))
        mid = root.lerp(tip, 0.5) + UP * 0.25
        p.limb("bark", [root, mid, tip], [0.09 - 0.04 * t, 0.05, 0.015], 4, 0.55)
        for i in range(7):
            share = 0.35 + 0.65 * (i + rng.uniform(0, 0.8)) / 7
            base = root.lerp(mid, share * 2) if share < 0.5 else mid.lerp(tip, share * 2 - 1)
            way = (out * rng.uniform(0.4, 1.0) + UP * rng.uniform(0.2, 1.0) + Vector((rng.uniform(-0.6, 0.6), rng.uniform(-0.6, 0.6), 0))).normalized()
            facing = (UP * rng.uniform(0.5, 1.2) + out * rng.uniform(-0.2, 0.6)).normalized()
            size = rng.uniform(1.3, 1.8)
            at = base + way * size * 0.5
            spray(p, base - way * 0.15, way, facing, size, crown_normal(at), crown_light(at, share), rng, OLIVE)
    for k in range(6):  # the top
        a = k * 2.39996
        base = Vector((lean.x, lean.y, 0)) * 0.9 + Vector((0, 0, height - 1.5 + 0.15 * k))
        way = (UP * 1.4 + Vector((math.cos(a), math.sin(a), 0)) * rng.uniform(0.4, 0.8)).normalized()
        spray(p, base, way, Vector((math.cos(a + 1.5), math.sin(a + 1.5), 0.3)), rng.uniform(1.3, 1.7), crown_normal(base + way), 0.92, rng, OLIVE)
    for k in range(18):  # inside, so that the sky does not show through
        t = rng.uniform(0.1, 0.85)
        z = low + 0.3 + (height - low - 1.2) * t
        a = rng.uniform(0, 2 * math.pi)
        out = Vector((math.cos(a), math.sin(a), 0))
        base = Vector((lean.x * z / height, lean.y * z / height, z)) + out * reach * width(t) * rng.uniform(0.2, 0.5)
        spray(p, base - UP * 0.3, (out + UP * rng.uniform(0.2, 0.8)).normalized(), (UP + out * 0.3).normalized(), rng.uniform(1.7, 2.2),
              crown_normal(base), crown_light(base, 0.0), rng, OLIVE)


def vary(seed):
    rng = random.Random(seed)
    return Matrix.Rotation(rng.uniform(0, 2 * math.pi), 4, "Z") @ Matrix.Scale(rng.uniform(0.93, 1.06), 4)


@stands_for("나무01", plant=True, folder="리히타르젠")
def small_street_tree(p):
    """나무01: 6.4 high, 4.5 across, leaves from about 2.2 up."""
    round_tree(p, 6.4, 1.7, 2.1, 40 + getattr(p, "variant", 0))


@stands_for("나무02", plant=True, folder="리히타르젠")
def street_tree(p):
    """나무02: 6.4 high, 6.6 across."""
    round_tree(p, 6.5, 2.5, 2.0, 70 + getattr(p, "variant", 0), boughs=32)


for _tree in (small_street_tree, street_tree):
    _tree.variants = 3
    _tree.vary = vary


# -- the clipped hedges of the headquarters' gardens (풀02, 풀03, 풀05; cc_castle30/31) --------------------------
HEDGE_L = [(-2.7, 0.7), (0.0, 0.7), (0.0, -3.2), (2.7, -3.2), (2.7, 1.6), (1.1, 3.2), (-2.7, 3.2)]  # the original's outline
HEDGE_L_TOP = [[(-2.7, 0.7), (0.0, 0.7), (0.0, 3.2), (-2.7, 3.2)],
               [(0.0, -3.2), (2.7, -3.2), (2.7, 1.6), (1.1, 3.2), (0.0, 3.2)]]
LEAFY = (0.72, 0.86, 0.55)


def clipped(p, outline, tops, height, seed, spacing=0.5):
    """A hedge clipped to `outline` (counter-clockwise, x, y) and `height`: a dark core under leaf sprays laid flat
    on every face, so that it reads as a mass of leaves and not as a painted box."""
    rng = random.Random(seed)
    dark = "lhz_hedge_dark"
    n = len(outline)
    for i in range(n):
        (x0, y0), (x1, y1) = outline[i], outline[(i + 1) % n]
        out = Vector((y1 - y0, x0 - x1, 0)).normalized()
        quad = [Vector((x0, y0, 0)), Vector((x1, y1, 0)), Vector((x1, y1, height)), Vector((x0, y0, height))]
        p.faces.append((dark, quad, [(0, 0), (1, 0), (1, 1), (0, 1)], [out] * 4, (1, 1, 1, 0.5)))
        run = (Vector((x1, y1, 0)) - Vector((x0, y0, 0))).length
        for _ in range(int(run * height / spacing ** 2) + 1):
            t, z = rng.uniform(0.03, 0.97), rng.uniform(0.15, height - 0.05)
            at = Vector((x0 + (x1 - x0) * t, y0 + (y1 - y0) * t, z)) + out * rng.uniform(0.03, 0.12)
            way = (UP * rng.uniform(0.3, 1.0) + Vector((x1 - x0, y1 - y0, 0)).normalized() * rng.uniform(-0.8, 0.8)).normalized()
            spray(p, at - way * 0.45, way, out, rng.uniform(0.9, 1.15), (out + UP * 0.3).normalized(), 0.5 + 0.45 * z / height, rng, LEAFY)
    for top in tops:
        poly = [Vector((x, y, height)) for x, y in top]
        p.faces.append((dark, poly, [(0, 0)] * len(poly), [UP] * len(poly), (1, 1, 1, 0.6)))
        xs, ys = [q.x for q in poly], [q.y for q in poly]
        x = min(xs) + spacing * 0.5
        while x < max(xs):
            y = min(ys) + spacing * 0.5
            while y < max(ys):
                if inside(top, x, y):
                    at = Vector((x + rng.uniform(-0.2, 0.2), y + rng.uniform(-0.2, 0.2), height + rng.uniform(0.02, 0.1)))
                    way = Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), 0.25)).normalized()
                    spray(p, at - way * 0.4, way, UP, rng.uniform(0.85, 1.1), UP, 0.95, rng, LEAFY)
                y += spacing
            x += spacing


def inside(poly, x, y):
    """Is (x, y) in the convex polygon `poly` (counter-clockwise)?"""
    n = len(poly)
    return all((poly[(i + 1) % n][0] - poly[i][0]) * (y - poly[i][1]) - (poly[(i + 1) % n][1] - poly[i][1]) * (x - poly[i][0]) >= 0
               for i in range(n))


@stands_for("풀02", "풀05", plant=True, folder="리히타르젠")
def hedge_corner(p):
    """풀02 and 풀05: the L-shaped hedge with a cut corner, 1.9 high."""
    clipped(p, HEDGE_L, HEDGE_L_TOP, 1.9, 5 if getattr(p, "model", "") == "풀02" else 6)


@stands_for("풀03", plant=True, folder="리히타르젠")
def hedge_column(p):
    """풀03: a six-sided column of hedge 3 high, its top drawn up into a low point."""
    ring6 = [(math.cos(math.pi * k / 3), math.sin(math.pi * k / 3)) for k in range(6)]
    clipped(p, ring6, [ring6], 3.1, 7, spacing=0.45)
