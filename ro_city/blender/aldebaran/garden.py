"""The plaza trees (알데바란나무): young broad-leaved trees, slim cones of big pale leaves on a straight trunk.

The original stands 6.2 high and 4.1 across, its leaves from about 1.5 up, the twigs and leaves of its pictures
(alde-tree02: a twig with three leaves). This keeps those sizes and those leaves, on real boughs.
"""
import math
import random

from mathutils import Matrix, Vector

import builder

from . import LEAVES, stands_for

UP = Vector((0, 0, 1))
LEAVES["ald_leaves"] = ("alde-tree02", (1.0, 1.0, 0.97))
builder.CUT_OUT.update(LEAVES)


def sprig(p, base, along, facing, size, normal, light, rng):
    """One card of the twig picture: its foot (the picture's middle bottom) at base, reaching along `along`."""
    along = along.normalized()
    side = along.cross(facing)
    if side.length < 1e-3:
        side = along.cross(Vector((1, 0, 0)))
    side = side.normalized() * size / 2
    tip = along * size
    points = [base - side, base + side, base + side + tip, base - side + tip]
    turn = rng.randrange(4)  # the picture is a twig seen from above: any quarter turn will do
    uvs = [(0, 0), (1, 0), (1, 1), (0, 1)]
    uvs = uvs[turn:] + uvs[:turn]
    normals = [(normal + (q - base - tip * 0.5) * (0.35 / size)).normalized() for q in points]
    t = rng.uniform(0.84, 1.0)
    p.faces.append(("ald_leaves", points, uvs, normals, (t, t * rng.uniform(0.97, 1.02), t * rng.uniform(0.92, 1.0), light)))


def along_path(path, z):
    for a, b in zip(path, path[1:]):
        if b.z >= z:
            return a.lerp(b, (z - a.z) / max(b.z - a.z, 1e-6))
    return path[-1].copy()


def reach_at(t):
    """How far the crown reaches at a share t of its height: a slim cone, rounded at the foot."""
    return min(1.0, 0.6 + 2.0 * t) * (1 - t) ** 1.1


@stands_for("알데바란나무", plant=True)
def plaza_tree(p):
    variant = getattr(p, "variant", 0)
    p.rng = rng = random.Random(910 + variant)
    height = 5.6 * rng.uniform(0.96, 1.03)  # its top leaves reach about 6.3
    low, reach = 1.3, 1.65 * rng.uniform(0.95, 1.05)
    lean = Vector((rng.uniform(-0.1, 0.1), rng.uniform(-0.1, 0.1), 0))
    trunk = [Vector((0, 0, -0.3))] + [Vector((0, 0, z)) + lean * (z / height) ** 1.5 for z in (0.3, 1.2, 2.2, 3.3, 4.4, height - 0.4)]
    p.limb("bark", trunk, [0.42, 0.27, 0.21, 0.17, 0.13, 0.09, 0.03], 8, 0.7)
    middle = (low + height) / 2

    def normal_at(at):
        out = at - Vector((0, 0, middle))
        out.z *= 0.5
        return (out.normalized() + UP * 0.4).normalized()

    def light_at(at):
        t = max(0.0, min(1.0, (at.z - low) / (height - low)))
        r = max(0.3, reach * reach_at(t))
        deep = min(1.0, Vector((at.x, at.y, 0)).length / r)
        return 0.55 + 0.38 * deep ** 1.3 + 0.08 * t

    boughs = 16
    for k in range(boughs):
        t = (k + rng.uniform(0.1, 0.9)) / boughs
        z = low + (height - 1.0 - low) * t
        a = k * 2.39996 + rng.uniform(-0.3, 0.3)
        out = Vector((math.cos(a), math.sin(a), 0))
        length = reach * reach_at(t) * rng.uniform(0.85, 1.05) + 0.2
        root = along_path(trunk, z)
        tip = root + out * length + UP * length * rng.uniform(0.5, 0.9)
        bend = root + out * length * 0.5 + UP * length * 0.35
        p.limb("bark", [root, bend, tip], [0.07 - 0.03 * t, 0.04, 0.015], 4, 0.55)
        for i in range(3 + round(2 * length / reach)):
            share = 0.35 + 0.65 * (i + rng.uniform(0, 0.7)) / 6
            base = root.lerp(bend, share * 2) if share < 0.5 else bend.lerp(tip, min(1.0, share * 2 - 1))
            way = (out * rng.uniform(0.4, 1.0) + UP * rng.uniform(0.3, 1.0)
                   + Vector((rng.uniform(-0.6, 0.6), rng.uniform(-0.6, 0.6), 0))).normalized()
            facing = (UP * rng.uniform(0.3, 1.0) + out * rng.uniform(0.0, 0.8)).normalized()
            size = rng.uniform(1.5, 1.9) * (0.8 + 0.35 * (1 - t))
            sprig(p, base - way * 0.1, way, facing, size, normal_at(base + way * size * 0.5), light_at(base + way * size * 0.5), rng)
    # The leader, and darker leaves inside so that the crown is not seen through.
    for k in range(5):
        a = k * 2.39996
        base = along_path(trunk, height - 1.3 + 0.25 * k)
        way = (UP * 1.8 + Vector((math.cos(a), math.sin(a), 0)) * rng.uniform(0.3, 0.6)).normalized()
        sprig(p, base, way, Vector((math.cos(a + 1.5), math.sin(a + 1.5), 0.3)), rng.uniform(0.9, 1.2), normal_at(base + way), 0.9, rng)
    for k in range(14):
        t = rng.uniform(0.05, 0.75)
        z = low + 0.3 + (height - low - 1.2) * t
        a = rng.uniform(0, 2 * math.pi)
        out = Vector((math.cos(a), math.sin(a), 0))
        base = Vector((lean.x * z / height, lean.y * z / height, z)) + out * reach * reach_at(t) * rng.uniform(0.2, 0.5)
        sprig(p, base - UP * 0.3, (out + UP * rng.uniform(0.3, 0.9)).normalized(), (UP + out * 0.3).normalized(),
              rng.uniform(1.3, 1.7), normal_at(base), light_at(base) * 0.85, rng)


plaza_tree.variants = 3


def tree_vary(seed):
    rng = random.Random(seed)
    return Matrix.Rotation(rng.uniform(0, 2 * math.pi), 4, "Z") @ Matrix.Scale(rng.uniform(0.94, 1.06), 4)


plaza_tree.vary = tree_vary
