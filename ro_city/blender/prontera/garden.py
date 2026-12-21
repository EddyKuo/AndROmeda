"""Trees, tree pits, the flower beds round the fountain and the kerbs."""
import math
import random

from mathutils import Vector

import builder

from . import LEAVES, kit, stands_for  # noqa: F401  (kit brings the stone)

UP = Vector((0, 0, 1))
LEAVES["pron_leaves"] = ("newtree_02", (1.0, 0.98, 1.0))
LEAVES["pron_flowers"] = ("pron-flo-f", (1.0, 1.0, 1.0))
builder.CUT_OUT.update(LEAVES)
builder.PLAIN["iron_bar"] = ((0.03, 0.03, 0.035), 0.5, 0.5)
builder.MATERIALS["iron_bar"] = (1, 0.5)


def block(p, mat, low, high, light=1.0, tone=1.0):
    """A box among the plants; bottom left out."""
    (x0, y0, z0), (x1, y1, z1) = low, high
    size = builder.MATERIALS[mat][0]
    q = [Vector(c) for c in ((x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0), (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1))]
    for side, n in (((0, 1, 5, 4), (0, -1, 0)), ((1, 2, 6, 5), (1, 0, 0)), ((2, 3, 7, 6), (0, 1, 0)), ((3, 0, 4, 7), (-1, 0, 0)),
                    ((4, 5, 6, 7), (0, 0, 1))):
        points = [q[i] for i in side]
        uv = [((c.x + c.y * (n[0] != 0)) / size, (c.y if n[2] else c.z) / size) for c in points]
        p.faces.append((mat, points, uv, [Vector(n)] * 4, (tone, tone, tone, light)))


@stands_for("나무01", plant=True)
def town_tree(p):
    """The round green tree of every street: a short trunk and six tiers of leaves."""
    p.rng = rng = random.Random(17)
    p.limb("bark", [(0, 0, -0.4), (0.03, 0, 0.5), (0.06, 0.05, 2.2), (0, 0.1, 4.6), (0.05, 0, 7.6)], [0.62, 0.45, 0.36, 0.26, 0.08], 9, 0.7)
    for k in range(5):
        a = k * 1.257 + 0.3
        d = Vector((math.cos(a), math.sin(a), 0))
        z = 2.5 + 0.35 * (k % 3)
        p.limb("bark", [UP * z, d * 1.1 + UP * (z + 1.0), d * 2.5 + UP * (z + 1.7)], [0.2, 0.13, 0.04], 6, 0.5)
    for k, (z, r) in enumerate(((3.5, 4.1), (4.7, 3.5), (5.9, 3.2), (6.9, 2.5), (7.8, 1.9), (8.6, 1.1))):
        n = round(5 + r * 2)
        for ring, (share, size, drop) in enumerate(((0.80, 1.9, 0.0), (0.42, 1.8, -0.7))):
            m = n if ring == 0 else max(3, n // 2)
            for i in range(m):  # boughs that hang a little, their tips in the light
                a = 2 * math.pi * (i + 0.5 * (k % 2)) / m + rng.uniform(-0.2, 0.2)
                out = Vector((math.cos(a), math.sin(a), 0))
                far = r * share * rng.uniform(0.86, 1.05)
                face = (out * rng.uniform(0.45, 0.8) + UP + Vector((rng.uniform(-0.25, 0.25), rng.uniform(-0.25, 0.25), 0)))
                p.card("pron_leaves", out * far + UP * (z - drop + rng.uniform(-0.15, 0.2)), size * (0.75 + 0.08 * r) * rng.uniform(0.9, 1.15),
                       face, out * 0.7 + UP * 0.8, (0.62 if ring else 0.80) + 0.04 * k)
    p.crown("pron_leaves", (0, 0, 8.7), (0.5, 0.5, 0.4), 5, 1.2, 0.4, 0.5, 0.8)


@stands_for("나무받침", plant=True, symmetric=True)
def tree_pit(p):
    """Old kerb stones round a square of earth and grass."""
    p.rng = rng = random.Random(5)
    w, rim = 1.53, 0.30
    for i in range(4):
        n = 4
        for k in range(n):
            a, c = -w + (2 * w - rim) * k / n + 0.02, -w + (2 * w - rim) * (k + 1) / n - 0.02
            top = 0.27 + rng.uniform(-0.03, 0.02)
            (x0, y0), (x1, y1) = {0: ((a, -w), (c, -w + rim)), 1: ((w - rim, a), (w, c)), 2: ((-c, w - rim), (-a, w)),
                                  3: ((-w, -c), (-w + rim, -a))}[i]
            block(p, "carved", (x0, y0, -0.3), (x1, y1, top), tone=rng.uniform(0.72, 1.0))
    e = w - rim
    p.faces.append(("moss_ground", [Vector(c) for c in ((-e, -e, 0.17), (e, -e, 0.17), (e, e, 0.17), (-e, e, 0.17))],
                    [(-e / 4, -e / 4), (e / 4, -e / 4), (e / 4, e / 4), (-e / 4, e / 4)], [UP] * 4, (0.85, 0.8, 0.7, 0.75)))
    for _ in range(9):
        x, y, a = rng.uniform(-e, e) * 0.85, rng.uniform(-e, e) * 0.85, rng.uniform(0, math.pi)
        d, at = Vector((math.cos(a), math.sin(a), 0)) * 0.3, Vector((x, y, 0.15))
        p.faces.append(("grass", [at - d, at + d, at + d + UP * 0.4, at - d + UP * 0.4], [(0, 0), (1, 0), (1, 1), (0, 1)], [UP] * 4,
                        (1, 1, 1, 0.9)))


CLUMPS = [(0.02, 0.66, 0.64, 0.96, 1.5), (0.71, 0.74, 0.97, 0.98, 0.8), (0.02, 0.35, 0.46, 0.63, 1.25), (0.54, 0.35, 0.98, 0.63, 1.25),
          (0.05, 0.05, 0.50, 0.25, 1.2), (0.66, 0.04, 0.89, 0.27, 0.7)]  # left, low, right, high on the sheet, width in cells


@stands_for("둥근꽃밭", plant=True)
def flower_bed(p):
    """A quarter ring of flowers round the fountain: stone rim, low iron fence, clumps of blossom."""
    p.rng = rng = random.Random(29)
    middle, near, far = Vector((4, -4, 0)), 3.86, 8.0

    def at(r, share, z=0.0):
        a = math.pi / 2 * (1 + share)
        return middle + Vector((r * math.cos(a), r * math.sin(a), z))

    def stone(r0, r1, s0, s1):
        top, tone = 0.20 + rng.uniform(-0.02, 0.02), rng.uniform(0.72, 1.0)
        low, high = [[at(r, s, z) for r, s in ((r0, s0), (r1, s0), (r1, s1), (r0, s1))] for z in (-0.3, top)]
        quads = [[low[i], low[(i + 1) % 4], high[(i + 1) % 4], high[i]] for i in range(4)] + [high]
        for q in quads:
            n = (q[1] - q[0]).cross(q[2] - q[0]).normalized()
            uv = [((c.x + (c.y if abs(n.x) > 0.5 else 0)) / 3, (c.y if n.z > 0.5 else c.z) / 3) for c in q]
            p.faces.append(("carved", q, uv, [n] * 4, (tone, tone, tone, 1)))

    for r0, r1, n in ((near, near + 0.28, 8), (far - 0.28, far, 14)):
        for i in range(n):
            stone(r0, r1, (i + 0.01) / n, (i + 0.99) / n)
    for s0, s1 in ((0.0, 0.028), (0.972, 1.0)):
        for i in range(4):
            r = near + 0.3 + (far - near - 0.6) * i / 4
            stone(r, r + (far - near - 0.6) / 4 - 0.02, s0, s1)
    for i in range(12):
        q = [at(near, i / 12, 0.10), at(far - 0.1, i / 12, 0.10), at(far - 0.1, (i + 1) / 12, 0.10), at(near, (i + 1) / 12, 0.10)]
        p.faces.append(("grass_ground", q, [(c.x / 5, c.y / 5) for c in q], [UP] * 4, (0.9, 0.95, 0.8, 0.85)))

    def fence(points):
        for q0, q1 in zip(points, points[1:]):
            for z in (0.30, 0.55):
                p.limb("iron_bar", [q0 + UP * z, q1 + UP * z], [0.022, 0.022], 3, 1)
            n = max(1, round((q1 - q0).length / 0.3))
            for i in range(n):
                foot = q0.lerp(q1, i / n)
                p.limb("iron_bar", [foot + UP * 0.15, foot + UP * 0.66], [0.02, 0.012], 3, 1)
    fence([at(near + 0.14, i / 8) for i in range(9)] + [at(far - 0.14, 1 - i / 14) for i in range(15)] + [at(near + 0.14, 0)])

    for _ in range(170):
        r, s = math.sqrt(rng.uniform((near + 0.6) ** 2, (far - 0.6) ** 2)), rng.uniform(0.06, 0.94)
        u0, v0, u1, v1, wide = CLUMPS[rng.choice((0, 1, 2, 2, 3, 3, 4, 5))]
        turn, tilt = rng.uniform(0, 2 * math.pi), rng.uniform(0.25, 0.9)
        wide *= 0.72
        side = Vector((math.cos(turn), math.sin(turn), 0))
        back = Vector((-side.y, side.x, 0)) * math.cos(tilt) + UP * math.sin(tilt)
        high = wide * (v1 - v0) / (u1 - u0)
        c = at(r, s, 0.16)
        points = [c - side * wide / 2, c + side * wide / 2, c + side * wide / 2 + back * high, c - side * wide / 2 + back * high]
        p.faces.append(("pron_flowers", points, [(u0, v0), (u1, v0), (u1, v1), (u0, v1)], [(UP + side * 0.1).normalized()] * 4,
                        (1, 1, 1, rng.uniform(0.75, 1))))


@stands_for("바닥블럭", symmetric=True)
def kerb(b):
    """A row of worn edge stones, 8 long."""
    rng = random.Random(8)
    at = -4.0
    while at < 3.99:
        end = min(4.0, at + rng.uniform(0.7, 1.15))
        if 4.0 - end < 0.5:
            end = 4.0
        b.tint = rng.uniform(0.72, 1.0)
        b.box("carved", (at + 0.015, -0.15, -0.3), (end - 0.015, 0.15, 0.17 + rng.uniform(-0.025, 0.02)))
        at = end
    b.tint = 1.0
