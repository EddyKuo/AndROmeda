"""Comodo's broad-leaved trees, grown again from the original's own leaf and bark pictures.

The originals are a trunk and a handful of flat leaf cards that the map swings about. Here each leaf is the same
picture on a strip bent along its length and folded along its rib, leaving the trunk upwards, arching out and
hanging at its tip, so that it reads as a leaf from the game's camera and not as a card; the trunk is a tapering
limb in the original's bark. Sizes, heights and the number of leaves follow the originals:

  해변마을 나무01  a tall trunk (14) with eight leaves at its head and six about halfway up     (tree_01, tree_02)
  해변마을 나무02  a tall trunk with four leaves at its head and four big ones spread at its foot (tree3_1, tree3_4)
  해변마을 나무03  a crooked trunk with four bare boughs, yellow leaves and a star of fronds on top (tree4_*)
  나무07          a short banana plant: a banded stem, eight broad leaves and nine young ones   (ge_tree1_*)
"""
import math
import random

from mathutils import Vector

import builder
import plants

from . import LEAVES, PICTURES, stands_for

UP = Vector((0, 0, 1))
LEAVES.update({
    "cmd_leaf_tall": ("tree_02", (1.0, 1.0, 1.0)),
    "cmd_leaf_green": ("tree3_4", (1.0, 1.0, 1.0)),
    "cmd_leaf_yellow": ("tree4_2", (1.0, 1.0, 1.0)),
    "cmd_leaf_star": ("tree4_4", (1.0, 1.0, 1.0)),
    "cmd_leaf_banana": ("ge_tree1_01", (1.0, 1.0, 1.0)),
    "cmd_leaf_young": ("ge_tree1_02", (1.0, 1.0, 1.0)),
})
# The trunks' pictures without the band of roots and grass drawn at their foot.
PICTURES.update({
    "cmd_bark_tall": ("tree_01", 0.0, 0.0, 1.0, 0.86, 0, 2),
    "cmd_bark_green": ("tree3_1", 0.0, 0.0, 1.0, 0.92, 0, 2),
    "cmd_bark_bough": ("tree4_1", 0.0, 0.0, 1.0, 0.92, 0, 2),
    "cmd_bark_banana": ("ge_tree1_04", 0.0, 0.0, 1.0, 1.0, 1, 1),
    "cmd_pod": ("tree4_3", 0.0, 0.0, 1.0, 1.0, 0, 1),
})
builder.CUT_OUT.update({"cmd_leaf_tall", "cmd_leaf_green", "cmd_leaf_yellow", "cmd_leaf_star", "cmd_leaf_banana",
                        "cmd_leaf_young"})
builder.MATERIALS.update({
    "cmd_leaf_tall": (1, 0.75), "cmd_leaf_green": (1, 0.75), "cmd_leaf_yellow": (1, 0.8), "cmd_leaf_star": (1, 0.85),
    "cmd_leaf_banana": (1, 0.7), "cmd_leaf_young": (1, 0.7),
    "cmd_pod": (1, 0.9), "cmd_bark_tall": (5.5, 1), "cmd_bark_green": (5.5, 1), "cmd_bark_bough": (3.5, 1), "cmd_bark_banana": (2.0, 0.9),
})


def leaf(p, mat, base, azimuth, rise, droop, length, width, centre, light, fold=0.22, steps=6, tint=(1, 1, 1)):
    """One leaf from base: leaving at `rise` radians above level towards azimuth, bending down by `droop` along it.
    The picture's foot (the stalk) is at the base, its tip at the leaf's end."""
    rng = p.rng
    out = Vector((math.cos(azimuth), math.sin(azimuth), 0))
    side = Vector((-out.y, out.x, 0))
    twist = rng.uniform(-0.3, 0.3)
    rows, at = [], Vector(base)
    for i in range(steps + 1):
        t = i / steps
        angle = rise - droop * t ** 1.3
        heading = (out * math.cos(angle) + UP * math.sin(angle)).normalized()
        if i:
            at = at + heading * length / steps
        across = (side * math.cos(twist * t) + heading.cross(side).normalized() * math.sin(twist * t)).normalized()
        half = width / 2
        lift = heading.cross(across).normalized() * half * fold  # the halves stand up from the rib in a V
        if lift.z < 0:
            lift = -lift
        rows.append((at - across * half + lift, at, at + across * half + lift, t))
    for (l0, c0, r0, t0), (l1, c1, r1, t1) in zip(rows, rows[1:]):
        for (a0, b0, a1, b1, u0, u1) in ((l0, c0, l1, c1, 0.0, 0.5), (c0, r0, c1, r1, 0.5, 1.0)):
            corners = [a0, b0, b1, a1]
            normals = [((q - centre).normalized() + UP * 0.8).normalized() for q in corners]
            k = light * rng.uniform(0.9, 1.0)
            p.faces.append((mat, corners, [(u0, t0), (u1, t0), (u1, t1), (u0, t1)], normals,
                            (tint[0], tint[1], tint[2], k * (0.72 + 0.28 * min(1.0, t0 * 2.5)))))


def trunk(p, mat, height, lean, foot, top, sides=8, steps=8, crook=0.0):
    """A trunk that leans a little more towards its head; returns its path."""
    rng = p.rng
    a = rng.uniform(0, 2 * math.pi)
    path = []
    for i in range(steps + 1):
        t = i / steps
        bend = lean * t ** 1.7
        wobble = crook * math.sin(t * 7.0 + a) * t
        path.append((math.cos(a) * bend + wobble * math.sin(a), math.sin(a) * bend - wobble * math.cos(a),
                     height * t - (0.35 if i == 0 else 0)))
    radii = [foot * (1.3 if i == 0 else 1.0) + (top - foot) * (i / steps) ** 0.8 for i in range(steps + 1)]
    p.limb(mat, path, radii, sides=sides, light=0.85)
    return [Vector(q) for q in path]


def tier(p, mat, at, centre, count, length, width, rise, droop, light, turn, spread=0.2, size=(0.88, 1.08)):
    """count leaves round one point, each turned a golden angle on from the last."""
    rng = p.rng
    for k in range(count):
        az = turn + k * 2.39996 + rng.uniform(-spread, spread)
        s = rng.uniform(*size)
        leaf(p, mat, at + UP * rng.uniform(-0.15, 0.2), az, rise + rng.uniform(-0.15, 0.15), droop + rng.uniform(-0.15, 0.2),
             length * s, width * s, centre, light)


def tall(p):
    """해변마을 나무01: 14 high; eight leaves at the head, six at 6.3."""
    p.rng = rng = random.Random(f"tall/{getattr(p, 'variant', 0)}")
    h = 13.6 * rng.uniform(0.95, 1.04)
    path = trunk(p, "cmd_bark_tall", h, rng.uniform(0.5, 1.0), 0.85, 0.48)
    head = path[-1]
    turn = rng.uniform(0, 6.3)
    tier(p, "cmd_leaf_tall", head, head + UP * 0.6, 11, 5.0, 2.8, 0.85, 1.35, 1.0, turn)
    mid = plants.at_height([q[:] for q in path], h * 0.47)
    tier(p, "cmd_leaf_tall", mid, mid + UP * 0.4, 7, 4.6, 2.5, 0.55, 1.2, 0.78, turn + 1.0)
    p.limb("cmd_bark_tall", [head - UP * 0.2, head + UP * 0.35, head + UP * 0.6], [0.52, 0.38, 0.05], sides=8, light=0.8)


def green(p):
    """해변마을 나무02: a tall trunk with four leaves at its head and four great ones spread at its foot."""
    p.rng = rng = random.Random(f"green/{getattr(p, 'variant', 0)}")
    h = 13.2 * rng.uniform(0.95, 1.04)
    path = trunk(p, "cmd_bark_green", h, rng.uniform(0.8, 1.4), 0.85, 0.5, crook=0.12)
    head = path[-1]
    turn = rng.uniform(0, 6.3)
    tier(p, "cmd_leaf_green", head, head + UP * 0.5, 8, 4.8, 2.7, 0.9, 1.3, 1.0, turn)
    foot = Vector((0, 0, 0.25))
    tier(p, "cmd_leaf_green", foot, foot + UP * 1.5, 4, 5.6, 2.8, 0.95, 1.35, 0.85, turn + 0.6, spread=0.3)
    p.limb("cmd_bark_green", [head - UP * 0.2, head + UP * 0.3, head + UP * 0.55], [0.54, 0.4, 0.05], sides=8, light=0.8)


def bough(p):
    """해변마을 나무03: a crooked trunk, four bare boughs half way up, yellow leaves and a star of fronds on top."""
    p.rng = rng = random.Random(f"bough/{getattr(p, 'variant', 0)}")
    h = 11.6 * rng.uniform(0.95, 1.04)
    path = trunk(p, "cmd_bark_bough", h, rng.uniform(0.6, 1.2), 0.55, 0.3, crook=0.25)
    head = path[-1]
    turn = rng.uniform(0, 6.3)
    for k in range(4):  # the bare boughs, each with a leaf at its end
        az = turn + k * math.pi / 2 + rng.uniform(-0.3, 0.3)
        start = plants.at_height([q[:] for q in path], h * rng.uniform(0.58, 0.7))
        out = Vector((math.cos(az), math.sin(az), 0))
        end = start + out * rng.uniform(3.6, 4.4) + UP * rng.uniform(-0.6, 0.3)
        mid = start.lerp(end, 0.5) + UP * 0.7
        p.limb("cmd_bark_bough", [start, mid, end], [0.16, 0.1, 0.05], sides=6, light=0.8)
        for k2 in range(2):  # the bunches hanging from the bough
            at = start.lerp(end, (0.97, 0.7)[k2]) + Vector((rng.uniform(-0.1, 0.1), rng.uniform(-0.1, 0.1), 0))
            drop = rng.uniform(0.4, 0.8)
            p.limb("cmd_bark_bough", [at, at - UP * drop], [0.04, 0.03], sides=4, light=0.7)
            pod(p, at - UP * drop, rng.uniform(0.6, 0.75))
    tier(p, "cmd_leaf_yellow", head, head + UP * 0.4, 7, 3.8, 2.2, 0.7, 1.3, 1.0, turn + 0.4)
    star = head + UP * 0.3
    leaf_star(p, star, 1.5, turn)


def pod(p, top, radius):
    """A hanging bunch under a bough: a short drum, green fringe above, brown ribs below (tree4_3)."""
    sides, tall = 8, radius * 2.0
    for k in range(sides):
        a0, a1 = 2 * math.pi * k / sides, 2 * math.pi * (k + 1) / sides
        ring = []
        for a in (a0, a1):
            out = Vector((math.cos(a), math.sin(a), 0))
            ring.append((top + out * radius, top + out * radius * 0.85 - UP * tall, out))
        (t0, b0, n0), (t1, b1, n1) = ring
        u0, u1 = k / sides * 2, (k + 1) / sides * 2
        p.faces.append(("cmd_pod", [b0, b1, t1, t0], [(u0, 0), (u1, 0), (u1, 1), (u0, 1)], [n0, n1, n1, n0], (1, 1, 1, 0.9)))
        p.faces.append(("cmd_pod", [top + UP * 0.12, t0, t1], [(0.5, 0.97), (u0, 0.92), (u1, 0.92)], [UP] * 3, (1, 1, 1, 1.0)))
        p.faces.append(("cmd_pod", [top - UP * (tall + 0.15), b1, b0], [(0.5, 0.05), (u1, 0.1), (u0, 0.1)], [-UP] * 3, (1, 1, 1, 0.6)))


def leaf_star(p, at, radius, turn):
    """The star of narrow fronds on 해변마을 나무03's head: its picture laid as a shallow cone, lit from above."""
    steps = 10
    for k in range(steps):
        a0, a1 = turn + 2 * math.pi * k / steps, turn + 2 * math.pi * (k + 1) / steps
        ring = [at + Vector((math.cos(a) * radius, math.sin(a) * radius, -0.35)) for a in (a0, a1)]
        uv = [(0.5 + 0.5 * math.cos(a - turn), 0.5 + 0.5 * math.sin(a - turn)) for a in (a0, a1)]
        corners = [at + UP * 0.2, ring[0], ring[1]]
        p.faces.append(("cmd_leaf_star", corners, [(0.5, 0.5), uv[0], uv[1]], [UP] * 3, (1, 1, 1, 1.0)))


def banana(p):
    """나무07: a banded stem 6.7 high, eight broad leaves from 4.9 up and nine young ones on top."""
    p.rng = rng = random.Random(f"banana/{getattr(p, 'variant', 0)}")
    h = 6.0 * rng.uniform(0.93, 1.06)
    path = trunk(p, "cmd_bark_banana", h, rng.uniform(0.2, 0.5), 0.42, 0.3, sides=8, steps=6)
    head = path[-1]
    turn = rng.uniform(0, 6.3)
    tier(p, "cmd_leaf_banana", head - UP * 0.3, head + UP * 0.6, 8, 3.7, 1.9, 0.75, 1.25, 0.95, turn)
    tier(p, "cmd_leaf_young", head + UP * 0.1, head + UP * 1.2, 7, 2.3, 1.15, 1.2, 0.9, 1.0, turn + 0.7)


for _names, _maker in (("해변마을 나무01", tall), ("해변마을 나무02", green), ("해변마을 나무03", bough), ("나무07", banana)):
    def _make(p, maker=_maker):
        maker(p)
    _make.__name__ = f"tree_{_maker.__name__}"
    stands_for(_names, plant=True)(plants.kinds(3)(_make))
