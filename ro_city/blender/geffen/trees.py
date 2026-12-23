"""Geffen's street tree (나무07): a banana plant, a ringed green stem under a crown of broad leaves.

The original stands 7.8 high: its stem to 6.7, eight long leaves (ge_tree1_01) arching out to 3.7 and down to 3.9,
and eight short ones (ge_tree1_02) standing up in the middle. Here every leaf is the original's own picture, cut out
where it is empty, on a leaf that is folded along its rib and bends as it goes; the stem is ringed.
"""
import math
import random

from mathutils import Matrix, Vector

import builder
from plants import UP, vary

from . import LEAVES, stands_for

LEAVES["gef_leaf"] = ("ge_tree1_01", (1.0, 1.06, 0.98))
LEAVES["gef_leaf_young"] = ("ge_tree1_02", (1.02, 1.04, 1.0))
builder.CUT_OUT.update(LEAVES)
STEM = (0.72, 0.95, 0.55)  # the bark, greened to the original's stem


def stalk(p, path, radii, light):
    first = len(p.faces)
    p.limb("bark", path, radii, 8, light)
    for k in range(first, len(p.faces)):
        mat, points, uvs, normals, (r, g, b, lit) = p.faces[k]
        p.faces[k] = (mat, points, uvs, normals, (r * STEM[0], g * STEM[1], b * STEM[2], lit))


def leaf(p, mat, foot, heading, rise, length, wide, droop, light, rng, segments=5, twist=0.0):
    """A leaf from its foot out along heading (radians), first rising at `rise` and bending down by `droop` towards
    its tip; folded along its rib, so it has a little depth from any side. Its picture runs up the leaf."""
    out = Vector((math.cos(heading), math.sin(heading), 0))
    side = Vector((-out.y, out.x, 0))
    points, at, angle = [], Vector(foot), rise
    step = length / segments
    for k in range(segments + 1):
        points.append(at.copy())
        at = at + (out * math.cos(angle) + UP * math.sin(angle)) * step
        angle -= droop / segments
    for k in range(segments):
        t0, t1 = k / segments, (k + 1) / segments
        w0 = wide * math.sin(math.pi * min(0.96, 0.08 + t0)) ** 0.7 / 2
        w1 = wide * math.sin(math.pi * min(0.96, 0.08 + t1)) ** 0.7 / 2
        p0, p1 = points[k], points[k + 1]
        fold0, fold1 = UP * (w0 * 0.28), UP * (w1 * 0.28)  # the halves rise from the rib
        rib = (p1 - p0).normalized()
        tilt = Matrix.Rotation(twist * (t0 + t1) / 2, 3, rib)
        s0, s1 = tilt @ (side * w0), tilt @ (side * w1)
        normal = (rib.cross(side).normalized() * -1 if rib.cross(side).z < 0 else rib.cross(side).normalized())
        normal = (normal + out * 0.35).normalized()
        tone = rng.uniform(0.9, 1.0)
        for half, (a0, a1) in ((0, (-s0, -s1)), (1, (s0, s1))):
            u_edge = 0.0 if half == 0 else 1.0
            corners = [p0, p1, p1 + a1 + fold1, p0 + a0 + fold0] if half == 0 else [p0 + a0 + fold0, p1 + a1 + fold1, p1, p0]
            uvs = ([(0.5, t0), (0.5, t1), (u_edge, t1), (u_edge, t0)] if half == 0 else [(u_edge, t0), (u_edge, t1), (0.5, t1), (0.5, t0)])
            p.faces.append((mat, corners, uvs, [normal] * 4, (tone, tone, tone * rng.uniform(0.94, 1.0), light)))


@stands_for("나무07", plant=True)
def banana(p):
    variant = getattr(p, "variant", 0)
    p.rng = rng = random.Random(70 + variant)
    top = 6.6 * rng.uniform(0.96, 1.03)
    lean = Vector((rng.uniform(-0.25, 0.25), rng.uniform(-0.35, 0.0), 0))
    stem = [Vector((0, 0, z)) + lean * (max(0.0, z) / top) ** 1.6 for z in (-0.3, 0.3, 1.2, 2.5, 3.8, 5.0, 6.0, top)]
    radii = [0.5, 0.42, 0.36, 0.34, 0.32, 0.3, 0.3, 0.26]
    stalk(p, stem, radii, 0.75)
    # The rings of old leaf stalks: a short fat ring every so often.
    for z in (1.0, 1.9, 2.8, 3.7, 4.6, 5.4, 6.1):
        at = stem[0].lerp(stem[-1], (z + 0.3) / (top + 0.3))
        r = 0.36 - 0.1 * z / top
        stalk(p, [at - Vector((0, 0, 0.06)), at + Vector((0, 0, 0.1))], [r * 1.18, r * 1.05], 0.55)
    crown = stem[-1]
    turn = rng.uniform(0, 2 * math.pi)
    for k in range(8):  # the long leaves, all round, falling away
        a = turn + 2 * math.pi * k / 8 + rng.uniform(-0.25, 0.25)
        foot = crown + Vector((math.cos(a) * 0.15, math.sin(a) * 0.15, rng.uniform(-0.5, 0.1)))
        leaf(p, "gef_leaf", foot, a, rng.uniform(0.6, 1.0), rng.uniform(3.4, 4.0), rng.uniform(1.35, 1.6), rng.uniform(1.1, 1.6),
             0.85 + 0.15 * rng.random(), rng, segments=5, twist=rng.uniform(-0.35, 0.35))
    for k in range(6):  # the young ones, standing up in the middle
        a = turn + 0.4 + 2 * math.pi * k / 6 + rng.uniform(-0.3, 0.3)
        leaf(p, "gef_leaf_young", crown + Vector((0, 0, 0.1)), a, rng.uniform(1.0, 1.25), rng.uniform(1.6, 2.2), rng.uniform(0.9, 1.1),
             rng.uniform(0.3, 0.6), 1.0, rng, segments=3)


banana.variants = 4
banana.vary = vary
