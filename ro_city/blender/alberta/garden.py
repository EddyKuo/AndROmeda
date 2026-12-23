"""Alberta's palms (나무07): a scaled trunk and broad drooping fronds.

The original is a straight trunk with eight long and eight short leaves fanned at its top, all drawn
with the original's own leaf and trunk pictures; so are these, but the leaves are bent blades with a
raised rib, hang lower towards their tips and are lit as one crown.
"""
import math
import random

from mathutils import Vector

import builder
from plants import kinds

from . import LEAVES, PICTURES, stands_for

LEAVES["al_palm_leaf"] = ("ge_tree1_01", (1.0, 0.97, 0.92))
PICTURES["al_palm_bark"] = ("ge_tree1_04", 0.0, 0.0, 1.0, 1.0, 0, 2)
builder.CUT_OUT.add("al_palm_leaf")
builder.MATERIALS["al_palm_leaf"] = (1, 0.8)
builder.MATERIALS["al_palm_bark"] = (6.7, 1)
UP = Vector((0, 0, 1))


def frond(p, base, heading, length, width, rise, droop, twist, light, rng, segments=7):
    """One leaf: a blade from base along heading (radians), rising then hanging; its midrib stands up a little."""
    along = Vector((math.cos(heading), math.sin(heading), 0))
    side = Vector((-along.y, along.x, 0))
    spine, edges = [], []
    for i in range(segments + 1):
        t = i / segments
        point = base + along * (length * t) + UP * (rise * math.sin(math.pi * 0.5 * t) - droop * t * t)
        half = width * 0.5 * math.sin(math.pi * min(1.0, 0.12 + t)) ** 0.7 * (1 - 0.15 * t)
        roll = twist * t
        across = side * math.cos(roll) + UP * math.sin(roll)
        spine.append(point + UP * 0.06 * (1 - t))
        edges.append((point - across * half, point + across * half, half))
    for i in range(segments):
        v0, v1 = i / segments, (i + 1) / segments
        for k in (0, 1):  # the two halves of the blade, either side of the rib
            a0, a1 = edges[i][k], edges[i + 1][k]
            s0, s1 = spine[i], spine[i + 1]
            u = 0.0 if k == 0 else 1.0
            points = [a0, a1, s1, s0] if k == 0 else [s0, s1, a1, a0]
            uvs = [(u, v0), (u, v1), (0.5, v1), (0.5, v0)] if k == 0 else [(0.5, v0), (0.5, v1), (u, v1), (u, v0)]
            normal = (UP * 0.8 + along * 0.3 + (base - Vector((0, 0, base.z))) * 0.0).normalized()
            normals = [(normal + (q - base) * (0.25 / length)).normalized() for q in points]
            shade = light * rng.uniform(0.85, 1.0) * (0.78 + 0.22 * (1 - v0))
            p.faces.append(("al_palm_leaf", points, uvs, normals, (1, 1, rng.uniform(0.9, 1.0), shade)))


@stands_for("나무07", plant=True)
@kinds(3)
def palm(p):
    """Trunk 6.7 high, leaning a little; eight long fronds and eight short ones above them."""
    rng = random.Random(f"palm{getattr(p, 'variant', 0)}")
    p.rng = random.Random(f"palm-cards{getattr(p, 'variant', 0)}")
    lean = Vector((rng.uniform(-0.35, 0.35), rng.uniform(-0.5, 0.1), 0))
    top = 6.75
    path = [Vector((0, 0, -0.4))] + [lean * (z / top) ** 2 + Vector((0, 0, z)) for z in (0.0, 1.6, 3.2, 4.6, 5.8, top)]
    radii = [0.5, 0.48, 0.40, 0.35, 0.32, 0.30, 0.28]
    p.limb("al_palm_bark", path, radii, sides=9, light=0.75)
    crown = path[-1]
    p.limb("al_palm_bark", [crown - Vector((0, 0, 0.1)), crown + Vector((0, 0, 0.35))], [0.34, 0.22], sides=9, light=0.7)
    start = rng.uniform(0, 2 * math.pi)
    for i in range(8):  # the long fronds, fanned all round, hanging
        heading = start + i * math.tau / 8 + rng.uniform(-0.2, 0.2)
        frond(p, crown + Vector((0, 0, 0.15)), heading, rng.uniform(3.5, 4.0), rng.uniform(1.6, 1.9), rng.uniform(0.3, 0.6),
              rng.uniform(1.6, 2.3), rng.uniform(-0.35, 0.35), 0.82, rng)
    for i in range(8):  # the young fronds: shorter, standing up
        heading = start + (i + 0.5) * math.tau / 8 + rng.uniform(-0.3, 0.3)
        frond(p, crown + Vector((0, 0, 0.3)), heading, rng.uniform(2.1, 2.6), rng.uniform(1.1, 1.35), rng.uniform(0.7, 1.0),
              rng.uniform(0.4, 0.9), rng.uniform(-0.3, 0.3), 0.95, rng, segments=5)
