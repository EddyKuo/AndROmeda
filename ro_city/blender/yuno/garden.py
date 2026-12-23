"""Yuno's autumn trees and the low bushes under them.

The originals are a trunk with a few flat discs of painted leaves (schu_tree00..04) and, for the bushes, four big
cards lying on the ground (schu_unbr01..03). Here the trees grow as Prontera's do (prontera/garden.py): a trunk,
boughs and twig-and-leaf cards, in the colours of the three originals (grade_yuno.py): 유노_나무1 brown,
유노_나무2 red maple, 유노_나무3 gold maple. Heights and spreads are the originals'.
"""
import math
import random

from mathutils import Matrix, Vector

from prontera.garden import at_height_path, spray, tree_reach

from . import look  # noqa: F401
from . import stands_for

UP = Vector((0, 0, 1))


def autumn_tree(p, leaves, height, reach, low, seed):
    variant = getattr(p, "variant", 0)
    p.rng = rng = random.Random(seed + variant)
    height *= rng.uniform(0.96, 1.03)
    reach *= rng.uniform(0.94, 1.04)
    lean = Vector((rng.uniform(-0.2, 0.2), rng.uniform(-0.2, 0.2), 0))
    trunk = [Vector((0, 0, -0.4))] + [Vector((0, 0, z)) + lean * (z / height) ** 1.5
                                     + Vector((rng.uniform(-0.06, 0.06), rng.uniform(-0.06, 0.06), 0))
                                     for z in (0.4, low * 0.6, low, low + (height - low) * 0.35, low + (height - low) * 0.65, height - 0.3)]
    p.limb("bark", trunk, [0.42, 0.32, 0.27, 0.23, 0.17, 0.11, 0.04], 8, 0.7)
    middle = low + (height - low) * 0.45

    def crown_normal(at):
        out = at - Vector((lean.x * 0.5, lean.y * 0.5, middle))
        out.z *= 0.6
        return (out.normalized() + UP * 0.45).normalized()

    def crown_light(at, outward):
        t = (at.z - low) / (height - low)
        r = max(0.3, reach * rounded(max(0.0, min(1.0, t))))
        deep = min(1.0, Vector((at.x, at.y, 0)).length / r)
        return 0.56 + 0.4 * deep ** 1.4 * (0.75 + 0.25 * outward) + 0.08 * max(0.0, min(1.0, t))

    def rounded(t):  # a round broad crown, not Prontera's cone
        return max(0.0, math.sin(math.pi * min(1.0, 0.15 + 0.85 * t))) ** 0.7

    boughs = 26
    for k in range(boughs):
        t = (k + rng.uniform(0.1, 0.9)) / boughs
        z = low + (height - 1.0 - low) * t ** 0.9
        a = k * 2.39996 + rng.uniform(-0.25, 0.25)
        out = Vector((math.cos(a), math.sin(a), 0))
        length = reach * rounded(t) * rng.uniform(0.8, 1.0) + 0.3
        rise = rng.uniform(0.2, 0.5) + 0.3 * t
        root = at_height_path(trunk, z)
        tip = root + out * length + UP * (length * rise * 0.5)
        mid = root + out * length * 0.5 + UP * (length * rise * 0.4)
        path = [root, mid, tip]
        p.limb("bark", path, [0.10 - 0.04 * t, 0.055, 0.02], 5, 0.55)
        cards = max(5, round(5 + 9 * length / reach))
        for i in range(cards):
            share = 0.3 + 0.7 * (i + rng.uniform(0, 0.8)) / cards
            base = path[0].lerp(path[1], share * 2) if share < 0.5 else path[1].lerp(path[2], share * 2 - 1)
            way = (out * rng.uniform(0.5, 1.0) + UP * rng.uniform(0.1, 0.8) + Vector((rng.uniform(-0.6, 0.6), rng.uniform(-0.6, 0.6), 0))).normalized()
            facing = (UP * rng.uniform(0.6, 1.2) + out * rng.uniform(-0.2, 0.6) + Vector((rng.uniform(-0.5, 0.5), rng.uniform(-0.5, 0.5), 0))).normalized()
            size = rng.uniform(1.1, 1.6) * (0.75 + 0.35 * (1 - t))
            at = base + way * size * 0.5
            spray(p, leaves, base - way * 0.15, way, facing, size, crown_normal(at), crown_light(at, share), rng)
    for k in range(6):  # the top
        a = k * 2.39996
        base = at_height_path(trunk, height - 1.4 + 0.2 * k)
        way = (UP * 1.4 + Vector((math.cos(a), math.sin(a), 0)) * rng.uniform(0.4, 0.8)).normalized()
        size = rng.uniform(1.3, 1.7)
        spray(p, leaves, base, way, Vector((math.cos(a + 1.5), math.sin(a + 1.5), 0.3)), size, crown_normal(base + way * size * 0.5), 0.9, rng)
    for k in range(18):  # inside, darker, so that the sky does not show through
        t = rng.uniform(0.05, 0.8)
        z = low + 0.4 + (height - low - 1.4) * t
        a = rng.uniform(0, 2 * math.pi)
        out = Vector((math.cos(a), math.sin(a), 0))
        base = Vector((lean.x * z / height, lean.y * z / height, z)) + out * reach * rounded(t) * rng.uniform(0.25, 0.55)
        spray(p, leaves, base - UP * 0.4, (out + UP * rng.uniform(0.2, 0.8)).normalized(), (UP + out * 0.3).normalized(),
              rng.uniform(1.7, 2.3), crown_normal(base), crown_light(base, 0.0), rng, 1.1)


def vary(seed):
    rng = random.Random(seed)
    return Matrix.Rotation(rng.uniform(0, 2 * math.pi), 4, "Z") @ Matrix.Scale(rng.uniform(0.93, 1.06), 4)


@stands_for("유노_나무1", plant=True)
def brown_tree(p):
    """7 high and 7 across, its leaves from 2.3 up."""
    autumn_tree(p, "yuno_leaves_brown", 7.0, 2.4, 2.6, 310)


@stands_for("유노_나무2", plant=True)
def red_tree(p):
    """8.7 high, 8 by 6 across."""
    autumn_tree(p, "yuno_leaves_red", 8.7, 2.5, 3.0, 320)


@stands_for("유노_나무3", plant=True)
def gold_tree(p):
    """8.7 high, 7 by 6 across."""
    autumn_tree(p, "yuno_leaves_gold", 8.7, 2.4, 3.0, 330)


for _tree in (brown_tree, red_tree, gold_tree):
    _tree.variants, _tree.vary = 4, vary


def mound(p, leaves, rx, ry, high, seed):
    """Leafy sprays over half an ellipsoid rx by ry and `high` tall, densest on top."""
    p.rng = rng = random.Random(seed + getattr(p, "variant", 0))
    count = max(30, round(rx * ry * 7))
    for i in range(count):
        z = (i + 0.5) / count
        a = i * 2.39996 + rng.uniform(-0.3, 0.3)
        r = math.sqrt(1 - z * z) * rng.uniform(0.35, 1.0)
        at = Vector((r * math.cos(a) * rx, r * math.sin(a) * ry, z * high * rng.uniform(0.75, 1.0)))
        out = Vector((math.cos(a), math.sin(a), 0))
        way = (out * rng.uniform(0.3, 0.9) + UP * rng.uniform(0.4, 1.0)).normalized()
        facing = (UP + out * rng.uniform(-0.3, 0.5) + Vector((rng.uniform(-0.4, 0.4), rng.uniform(-0.4, 0.4), 0))).normalized()
        normal = (Vector((at.x / rx, at.y / ry, at.z / max(high, 0.1))).normalized() + UP * 0.4).normalized()
        light = 0.5 + 0.45 * min(1.0, r) * (0.6 + 0.4 * z)
        size = rng.uniform(1.1, 1.6) * min(1.0, 0.5 + high * 0.4)
        spray(p, leaves, at - way * size * 0.35, way, facing, size, normal, light, rng)


def bush_vary(seed):
    rng = random.Random(seed)
    return Matrix.Scale(rng.uniform(0.92, 1.06), 4)


@stands_for("유노_덤블1", plant=True)
def sage_bush(p):
    """The grey-green bush, 7.8 by 7.9 and 1.9 high."""
    mound(p, "yuno_bush_sage", 3.6, 3.6, 1.8, 410)


@stands_for("유노_덤블2", plant=True)
def rust_bush(p):
    """The rust-brown one, 4.7 across and under a cell high."""
    mound(p, "yuno_bush_rust", 2.2, 2.2, 0.95, 420)


@stands_for("유노_덤불3", plant=True)
def pale_bush(p):
    """The pale one, 9.6 by 8 and 2.1 high."""
    mound(p, "yuno_bush_pale", 4.3, 3.7, 1.9, 430)


for _bush in (sage_bush, rust_bush, pale_bush):
    _bush.variants, _bush.vary = 3, bush_vary
