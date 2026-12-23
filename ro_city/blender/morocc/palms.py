"""The date palms: a ringed trunk that leans a little, and a crown of long fronds that arch out and hang.

Each frond is the original's own frond picture (mo-tree-leaf) on a bent strip folded along its rib, so that it
reads as a leaf from the game's camera and not as a flat card. The tall palm (야자수01) has the original's
yellower leaves and a few dead fronds hanging under its crown; the short one (야자수02) is greener.
"""
import math
import random

from mathutils import Vector

import builder
import plants

from . import LEAVES, PICTURES, stands_for

UP = Vector((0, 0, 1))
LEAVES.update({"moc_frond": ("mo-tree-leaf", (1.0, 1.0, 1.0)), "moc_frond_dry": ("mo-tree-leaf", (1.12, 1.04, 0.72))})
PICTURES.update({"moc_bark_ring": ("moro_tree1_03", 0.0, 0.0, 1.0, 1.0, 0, 2),
                 "moc_bark_scale": ("mo-tree", 0.0, 0.0, 1.0, 1.0, 0, 2)})
builder.CUT_OUT.update({"moc_frond", "moc_frond_dry"})
builder.MATERIALS.update({"moc_frond": (1, 0.8), "moc_frond_dry": (1, 0.85), "moc_bark_ring": (4.0, 1), "moc_bark_scale": (3.0, 1)})

# name: trunk height, lean, foot and top radius, frond length and width, leaf, bark, fronds in the crown
KINDS = {
    "야자수01": (12.0, 0.9, 0.5, 0.3, 4.6, 1.8, "moc_frond_dry", "moc_bark_ring", 18),
    "야자수02": (8.3, 0.7, 0.45, 0.28, 3.7, 1.6, "moc_frond", "moc_bark_scale", 15),
}


def frond(p, mat, base, azimuth, rise, droop, length, width, centre, light, tint=(1, 1, 1), steps=8):
    """One frond from base: leaving at `rise` radians above level towards azimuth, bending down by `droop` along it."""
    rng = p.rng
    out = Vector((math.cos(azimuth), math.sin(azimuth), 0))
    side = Vector((-out.y, out.x, 0))
    twist = rng.uniform(-0.25, 0.25)
    rows, at = [], Vector(base)
    for i in range(steps + 1):
        t = i / steps
        angle = rise - droop * t ** 1.4
        heading = (out * math.cos(angle) + UP * math.sin(angle)).normalized()
        if i:
            at = at + heading * length / steps
        half = width / 2 * math.sin(math.pi * min(1.0, 0.12 + t * 0.95)) ** 0.6
        across = (side * math.cos(twist * t) + heading.cross(side).normalized() * math.sin(twist * t)).normalized()
        fold = UP * half * 0.22  # the leaflets stand up from the rib in a V
        rows.append((at - across * half + fold, at, at + across * half + fold, t))
    for (l0, c0, r0, t0), (l1, c1, r1, t1) in zip(rows, rows[1:]):
        for (a0, b0, a1, b1, u0, u1) in ((l0, c0, l1, c1, 0.0, 0.5), (c0, r0, c1, r1, 0.5, 1.0)):
            corners = [a0, b0, b1, a1]
            normals = [((q - centre).normalized() + UP * 0.9).normalized() for q in corners]
            k = light * rng.uniform(0.92, 1.0)
            p.faces.append((mat, corners, [(u0, t0), (u1, t0), (u1, t1), (u0, t1)], normals,
                            (tint[0], tint[1], tint[2], k * (0.75 + 0.25 * min(1.0, t0 * 2)))))


def palm(p, name):
    height, lean, foot, top, length, width, leaf, bark, count = KINDS[name]
    rng = p.rng = random.Random(f"{name}/{getattr(p, 'variant', 0)}")
    height *= rng.uniform(0.94, 1.04)
    a = rng.uniform(0, 2 * math.pi)
    lean *= rng.uniform(0.7, 1.2)
    path = []
    for i in range(9):
        t = i / 8
        bend = lean * t ** 1.8  # straight at the foot, leaning towards the top as palms do
        path.append((math.cos(a) * bend, math.sin(a) * bend, height * t - (0.4 if i == 0 else 0)))
    radii = [foot * (1.25 if i == 0 else 1.0) + (top - foot) * (i / 8) ** 0.7 for i in range(9)]
    p.limb(bark, path, radii, sides=9, light=0.9)
    crown = Vector(path[-1])
    centre = crown + UP * 0.4
    # The knob the fronds grow from, in the trunk's bark.
    p.limb(bark, [crown - UP * 0.3, crown + UP * 0.35, crown + UP * 0.55], [top * 1.15, top * 0.9, 0.05], sides=9, light=0.8)
    turn = rng.uniform(0, 2 * math.pi)
    for k in range(count):
        tier = k % 3  # 0 high and young, 1 level, 2 old and hanging
        az = turn + k * 2.39996 + rng.uniform(-0.15, 0.15)
        rise = (0.95, 0.45, 0.1)[tier] + rng.uniform(-0.12, 0.12)
        droop = (0.7, 1.15, 1.45)[tier] + rng.uniform(-0.15, 0.15)
        size = (0.8, 1.0, 1.02)[tier] * rng.uniform(0.9, 1.08)
        light = (1.0, 0.85, 0.62)[tier]
        frond(p, leaf, crown + UP * rng.uniform(0.0, 0.35), az, rise, droop, length * size, width * size, centre, light)
    if name == "야자수01":  # dead fronds folded down along the trunk under the crown
        for k in range(3):
            az = turn + 1.1 + k * 2.1 + rng.uniform(-0.3, 0.3)
            frond(p, leaf, crown - UP * 0.2, az, -0.9, 0.5, length * 0.7, width * 0.55, centre, 0.55,
                  tint=(0.62, 0.42, 0.24))


for _name in KINDS:
    def _make(p, name=_name):
        palm(p, name)
    _make.__name__ = f"palm_{_name}"
    stands_for(_name, plant=True)(plants.kinds(3)(_make))
