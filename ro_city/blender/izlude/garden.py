"""Izlude's street trees (리히타르젠/나무01, 나무02): a bare trunk under a cone of leafy boughs, widest low down.

Built like Prontera's street tree (prontera/garden.py: boughs with twig cards of CC0 leaves, pron_tree_leaves), but
with the originals' shape: their leaf cards lie in tiers that narrow upwards (나무01: 2.0 across at 2.9, 1.1 at 5.5). They share a file name with other towns' trees, so they are keyed by path.
"""
import math
import random

from mathutils import Vector

from prontera.garden import at_height_path, spray, tree_vary

from . import stands_for

UP = Vector((0, 0, 1))


def round_reach(t):
    """How far the crown reaches out at a share t of its height: a cone, rounded off at its foot."""
    t = max(0.0, min(1.0, t))
    return min(1.0, 0.7 + 3.0 * t) * (1.0 - 0.92 * t) ** 1.2


def ball_tree(p, height, low, reach, seed, boughs):
    variant = getattr(p, "variant", 0)
    p.rng = rng = random.Random(seed + variant)
    height *= rng.uniform(0.96, 1.03)
    reach *= rng.uniform(0.94, 1.04)
    lean = Vector((rng.uniform(-0.2, 0.2), rng.uniform(-0.2, 0.2), 0))
    trunk = [Vector((0, 0, -0.3))] + [Vector((0, 0, z)) + lean * (z / height) ** 1.5 for z in
                                     (0.3, low * 0.6, low, low + (height - low) * 0.35, low + (height - low) * 0.65, height - 0.6)]
    p.limb("bark", trunk, [0.36, 0.27, 0.23, 0.2, 0.15, 0.09, 0.03], 8, 0.7)
    middle = low + (height - low) * 0.45

    def crown_normal(at):
        out = at - Vector((lean.x * 0.5, lean.y * 0.5, middle))
        out.z *= 0.8
        return (out.normalized() + UP * 0.3).normalized()

    def crown_light(at, outward):
        t = max(0.0, min(1.0, (at.z - low) / (height - low)))
        r = max(0.3, reach * round_reach(t))
        deep = min(1.0, Vector((at.x, at.y, 0)).length / r)
        return 0.55 + 0.4 * deep ** 1.3 * (0.75 + 0.25 * outward) + 0.1 * t

    for k in range(boughs):
        t = (k + rng.uniform(0.1, 0.9)) / boughs
        z = low + 0.2 + (height - low - 1.0) * t ** 0.85
        a = k * 2.39996 + rng.uniform(-0.25, 0.25)
        out = Vector((math.cos(a), math.sin(a), 0))
        length = reach * round_reach((z - low) / (height - low)) * rng.uniform(0.8, 1.0) + 0.25
        rise = rng.uniform(0.0, 0.25) + 0.45 * t  # the low boughs reach out flat, as the original's tiers
        root = at_height_path(trunk, z)
        path = [root, root + out * length * 0.5 + UP * (length * rise * 0.4), root + out * length + UP * (length * rise * 0.5)]
        p.limb("bark", path, [0.1 - 0.04 * t, 0.05 - 0.02 * t, 0.015], 5, 0.55)
        cards = max(5, round(5 + 9 * length / reach))
        for i in range(cards):
            share = 0.3 + 0.7 * (i + rng.uniform(0, 0.8)) / cards
            base = path[0].lerp(path[1], share * 2) if share < 0.5 else path[1].lerp(path[2], share * 2 - 1)
            way = (out * rng.uniform(0.4, 1.0) + UP * rng.uniform(0.0, 0.9) + Vector((rng.uniform(-0.6, 0.6), rng.uniform(-0.6, 0.6), 0))).normalized()
            facing = (UP * rng.uniform(0.5, 1.2) + out * rng.uniform(-0.2, 0.7) + Vector((rng.uniform(-0.5, 0.5), rng.uniform(-0.5, 0.5), 0))).normalized()
            size = rng.uniform(1.3, 1.8) * (0.45 + 0.55 * round_reach(t))  # smaller cards up the cone
            at = base + way * size * 0.5
            spray(p, "pron_tree_leaves", base - way * 0.12, way, facing, size, crown_normal(at), crown_light(at, share), rng)
    for k in range(5):  # the point
        a = k * 2.39996
        base = at_height_path(trunk, height - 1.3 + 0.15 * k)
        way = (UP * 2.5 + Vector((math.cos(a), math.sin(a), 0)) * rng.uniform(0.3, 0.6)).normalized()
        size = rng.uniform(0.7, 0.9)
        spray(p, "pron_tree_leaves", base, way, Vector((math.cos(a + 1.5), math.sin(a + 1.5), 0.3)), size,
              crown_normal(base + way * size * 0.5), 0.92, rng)
    for k in range(16):  # darker leaves inside, so that the crown is not seen through
        t = rng.uniform(0.1, 0.8)
        z = low + 0.3 + (height - low - 1.2) * t
        a = rng.uniform(0, 2 * math.pi)
        out = Vector((math.cos(a), math.sin(a), 0))
        base = Vector((lean.x * z / height, lean.y * z / height, z)) + out * reach * round_reach(t) * rng.uniform(0.2, 0.5)
        if round_reach(t) < 0.45:
            continue
        spray(p, "pron_tree_leaves", base - UP * 0.3, (out + UP * rng.uniform(0.2, 0.8)).normalized(), (UP + out * 0.3).normalized(),
              rng.uniform(1.6, 2.1), crown_normal(base), crown_light(base, 0.0), rng, 1.1)


@stands_for("data/model/리히타르젠/나무02.rsm", plant=True)
def round_tree(p):
    """The broad one, 6.6 across and 6.4 high, its tiers from 1.5 up."""
    ball_tree(p, 6.4, 1.5, 3.2, 610, 26)


@stands_for("data/model/리히타르젠/나무01.rsm", plant=True)
def slim_tree(p):
    """The narrower one, 4.4 across and 6.4 high, its tiers from 1.8 up."""
    ball_tree(p, 6.4, 1.8, 2.2, 640, 20)


round_tree.variants = slim_tree.variants = 3
round_tree.vary = slim_tree.vary = tree_vary
