"""Trees, tree pits, the flower beds round the fountain and the kerbs."""
import math
import random

from mathutils import Matrix, Vector

import builder

from . import LEAVES, kit, stands_for  # noqa: F401  (kit brings the stone)

UP = Vector((0, 0, 1))
LEAVES["pron_leaves"] = ("newtree_02", (1.0, 0.98, 1.0))
LEAVES["pron_flowers"] = ("pron-flo-f", (1.0, 1.0, 1.0))
builder.CUT_OUT.update(LEAVES)
builder.CUT_OUT.update({"pron_tree_leaves", "pron_bed_leaves", "pron_bed_blooms"})  # make_plants.py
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


TREE_SPRAYS = [((k % 2) * 0.5, 0.5 - (k // 2) * 0.5) for k in range(4)]  # lower left corners of the four sprays


def spray(p, mat, base, along, facing, size, normal, light, rng, wide=1.0):
    """One card of a twig with its leaves (pron_tree_leaves): its foot at base, reaching along `along`,
    its face turned as near to `facing` as it can; lit as a surface that faced `normal`."""
    along = along.normalized()
    side = along.cross(facing)
    if side.length < 1e-3:
        side = along.cross(Vector((1, 0, 0)))
    side = side.normalized() * size * wide / 2
    tip = along * size
    points = [base - side, base + side, base + side + tip, base - side + tip]
    u, v = rng.choice(TREE_SPRAYS)
    inset = 0.004
    uvs = [(u + inset, v + inset), (u + 0.5 - inset, v + inset), (u + 0.5 - inset, v + 0.5 - inset), (u + inset, v + 0.5 - inset)]
    normals = [(normal + (q - base - tip * 0.5) * (0.35 / size)).normalized() for q in points]
    t = rng.uniform(0.86, 1.0)
    p.faces.append((mat, points, uvs, normals, (t, t, t * rng.uniform(0.92, 1.0), light)))


def tree_reach(t):
    """How far the crown reaches out at a share t of its height, from its foot (0) to its top (1): a cone, rounded below."""
    return min(1.0, 0.88 + 1.6 * t) * (1 - t) ** 1.05


@stands_for("나무01", plant=True)
def town_tree(p):
    """The street tree: a straight trunk under a cone of leafy boughs, as the original's.

    The original stands 9.1 high and 8.5 across, its leaves from 2.4 up; this keeps those sizes.
    Four variants, each with its own boughs; each placement also turns and grows a little (vary)."""
    variant = getattr(p, "variant", 0)
    p.rng = rng = random.Random(170 + variant)
    height = 9.1 * rng.uniform(0.97, 1.02)
    low, reach = 2.5, 4.0 * rng.uniform(0.95, 1.03)
    lean = Vector((rng.uniform(-0.15, 0.15), rng.uniform(-0.15, 0.15), 0))
    trunk = [Vector((0, 0, -0.4))] + [Vector((0, 0, z)) + lean * (z / height) ** 1.5 + Vector((rng.uniform(-0.05, 0.05), rng.uniform(-0.05, 0.05), 0))
                                     for z in (0.4, 1.4, 2.6, 3.9, 5.2, 6.5, 7.7, height - 0.2)]
    p.limb("bark", trunk, [0.55, 0.40, 0.35, 0.31, 0.26, 0.2, 0.15, 0.1, 0.04], 9, 0.7)
    middle = height * 0.45

    def crown_normal(at):
        out = at - Vector((lean.x * 0.5, lean.y * 0.5, middle))
        out.z *= 0.55
        return (out.normalized() + UP * 0.45).normalized()

    def crown_light(at, outward):
        t = (at.z - low) / (height - low)
        r = max(0.3, reach * tree_reach(max(0.0, min(1.0, t))))
        deep = min(1.0, Vector((at.x, at.y, 0)).length / r)
        return 0.56 + 0.4 * deep ** 1.4 * (0.75 + 0.25 * outward) + 0.08 * max(0.0, min(1.0, t))

    boughs = 34
    for k in range(boughs):
        t = (k + rng.uniform(0.1, 0.9)) / boughs
        z = low + (height - 1.3 - low) * t ** 0.92
        a = k * 2.39996 + rng.uniform(-0.25, 0.25)
        out = Vector((math.cos(a), math.sin(a), 0))
        length = reach * tree_reach((z - low) / (height - low)) * rng.uniform(0.82, 1.0) + 0.3
        rise = rng.uniform(0.15, 0.4) + 0.45 * t
        root = at_height_path(trunk, z)
        tip = root + out * length + UP * (length * rise * 0.55)
        middle_point = root + out * length * 0.5 + UP * (length * rise * 0.42)
        path = [root, middle_point, tip - UP * 0.25 * (1 - t)]
        p.limb("bark", path, [0.13 - 0.06 * t, 0.07 - 0.03 * t, 0.02], 5, 0.55)
        twigs = []
        for share in (0.38, 0.62, 0.84):
            if rng.random() < 0.8:
                foot = path[0].lerp(path[1], share * 2) if share < 0.5 else path[1].lerp(path[2], share * 2 - 1)
                b = a + rng.choice((-1, 1)) * rng.uniform(0.5, 1.0)
                way = Vector((math.cos(b), math.sin(b), rng.uniform(0.2, 0.7))).normalized()
                end = foot + way * length * rng.uniform(0.25, 0.38)
                p.limb("bark", [foot, end], [0.03, 0.01], 3, 0.55)
                twigs.append((foot, end))
        # Leaves on the outer two thirds of the bough and on its twigs.
        cards = max(6, round(6 + 10 * length / reach))
        for i in range(cards):
            share = 0.3 + 0.7 * (i + rng.uniform(0, 0.8)) / cards
            base = path[0].lerp(path[1], share * 2) if share < 0.5 else path[1].lerp(path[2], share * 2 - 1)
            way = (out * rng.uniform(0.5, 1.0) + UP * rng.uniform(0.15, 0.9) + Vector((rng.uniform(-0.6, 0.6), rng.uniform(-0.6, 0.6), 0))).normalized()
            facing = (UP * rng.uniform(0.6, 1.2) + out * rng.uniform(-0.2, 0.6) + Vector((rng.uniform(-0.5, 0.5), rng.uniform(-0.5, 0.5), 0))).normalized()
            size = rng.uniform(1.5, 2.1) * (0.7 + 0.4 * (1 - t))
            at = base + way * size * 0.5
            spray(p, "pron_tree_leaves", base - way * 0.15, way, facing, size, crown_normal(at), crown_light(at, share), rng)
        for foot, end in twigs:
            way = (end - foot).normalized()
            for _ in range(2):
                size = rng.uniform(1.3, 1.8)
                facing = (UP + Vector((rng.uniform(-0.6, 0.6), rng.uniform(-0.6, 0.6), 0))).normalized()
                at = end + way * size * 0.4
                spray(p, "pron_tree_leaves", end - way * size * rng.uniform(0.1, 0.4), (way + Vector((rng.uniform(-0.4, 0.4), rng.uniform(-0.4, 0.4), 0.2))).normalized(),
                      facing, size, crown_normal(at), crown_light(at, 1.0), rng)
    # The leader: sprays that point up round the top of the trunk.
    for k in range(7):
        a = k * 2.39996
        base = at_height_path(trunk, height - 1.6 + 0.25 * k)
        way = (UP * 1.6 + Vector((math.cos(a), math.sin(a), 0)) * rng.uniform(0.3, 0.7)).normalized()
        size = rng.uniform(1.4, 1.8)
        spray(p, "pron_tree_leaves", base, way, Vector((math.cos(a + 1.5), math.sin(a + 1.5), 0.3)), size,
              crown_normal(base + way * size * 0.5), 0.9, rng)
    # Inside, darker leaves so that one does not see through the crown to the sky.
    for k in range(24):
        t = rng.uniform(0.05, 0.8)
        z = low + 0.4 + (height - low - 1.5) * t
        a = rng.uniform(0, 2 * math.pi)
        out = Vector((math.cos(a), math.sin(a), 0))
        r = reach * tree_reach(t) * rng.uniform(0.25, 0.55)
        base = Vector((lean.x * z / height, lean.y * z / height, z)) + out * r
        size = rng.uniform(1.8, 2.4)
        spray(p, "pron_tree_leaves", base - UP * 0.4, (out + UP * rng.uniform(0.2, 0.8)).normalized(), (UP + out * 0.3).normalized(), size,
              crown_normal(base), crown_light(base, 0.0), rng, 1.1)


town_tree.variants = 4


def tree_vary(seed):
    """A turn about the trunk and a little more or less size, the same in every build."""
    rng = random.Random(seed)
    grow = rng.uniform(0.93, 1.06)
    return Matrix.Rotation(rng.uniform(0, 2 * math.pi), 4, "Z") @ Matrix.Scale(grow, 4)


town_tree.vary = tree_vary


def at_height_path(path, z):
    for a, b in zip(path, path[1:]):
        if b.z >= z:
            return a.lerp(b, (z - a.z) / max(b.z - a.z, 1e-6))
    return path[-1].copy()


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
    for _ in range(5):  # and a few low leaves round the trunk
        a = rng.uniform(0, 2 * math.pi)
        sprig(p, Vector((math.cos(a), math.sin(a), 0)) * rng.uniform(0.6, 1.0) + UP * 0.12, rng.uniform(0.6, 0.8), rng.uniform(0.3, 0.45), rng)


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

    # Low leaves over the earth, then blossoms on them, in drifts of colour as the original sheet has them.
    for _ in range(230):
        r, s = math.sqrt(rng.uniform((near + 0.45) ** 2, (far - 0.45) ** 2)), rng.uniform(0.04, 0.96)
        sprig(p, at(r, s, 0.08), rng.uniform(0.75, 1.05), rng.uniform(0.4, 0.7), rng)
    order = DRIFTS[:]
    rng.shuffle(order)
    for _ in range(720):
        r, s = math.sqrt(rng.uniform((near + 0.4) ** 2, (far - 0.4) ** 2)), rng.uniform(0.03, 0.97)
        drift = order[min(len(order) - 1, int((s + 0.06 * math.sin(r * 1.7)) * len(order)))]
        blossom(p, at(r, s, rng.uniform(0.32, 0.72)), rng.uniform(0.2, 0.36), rng.choice(drift), rng)


# Cells of pron_bed_blooms (make_plants.py), row by row from the top: 0 1 pink, 2 3 white, 4 magenta, 5 lilac, 6 7 yellow,
# 8 9 orange, 10 peach, 11 cream, 12 to 15 bunches of pink, white, yellow, peach.
DRIFTS = [[0, 1, 2, 10, 12, 13, 15], [2, 3, 5, 11, 13, 10], [0, 4, 8, 10, 12, 9, 15], [8, 9, 10, 15, 10, 6], [10, 15, 0, 13, 11, 4],
          [10, 6, 7, 14, 15, 9], [10, 15, 11, 1, 8]]


def sprig(p, foot, wide, high, rng):
    """Two crossed cards of low leaves (pron_bed_leaves), leaning out a little."""
    turn = rng.uniform(0, math.pi)
    u, v = rng.choice(TREE_SPRAYS)
    for k in range(2):
        a = turn + k * math.pi / 2
        side = Vector((math.cos(a), math.sin(a), 0)) * wide / 2
        lean = Vector((-math.sin(a), math.cos(a), 0)) * rng.uniform(-0.2, 0.2) * high
        up = UP * high + lean
        points = [foot - side, foot + side, foot + side + up, foot - side + up]
        n = (UP * 1.5 + Vector((-math.sin(a), math.cos(a), 0)) * 0.3).normalized()
        light = rng.uniform(0.65, 0.9)
        p.faces.append(("pron_bed_leaves", points, [(u, v), (u + 0.5, v), (u + 0.5, v + 0.5), (u, v + 0.5)],
                        [(n + (q - foot) * 0.3).normalized() for q in points], (1, 1, 1, light)))


def blossom(p, centre, size, cell, rng):
    """One flower head (pron_bed_blooms), looking up and a little aside."""
    tilt = Vector((rng.uniform(-0.45, 0.45), rng.uniform(-0.45, 0.45), 1)).normalized()
    side = tilt.cross(Vector((math.cos(rng.uniform(0, 6.3)), math.sin(rng.uniform(0, 6.3)), 0.0))).normalized() * size / 2
    other = tilt.cross(side)
    points = [centre - side - other, centre + side - other, centre + side + other, centre - side + other]
    u, v = (cell % 4) / 4, 1 - (cell // 4 + 1) / 4
    e = 0.004
    t = rng.uniform(0.88, 1.0)
    p.faces.append(("pron_bed_blooms", points, [(u + e, v + e), (u + 0.25 - e, v + e), (u + 0.25 - e, v + 0.25 - e), (u + e, v + 0.25 - e)],
                    [(tilt + UP).normalized()] * 4, (t, t, t, rng.uniform(0.85, 1.0))))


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
