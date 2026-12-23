"""Veins' cacti: the tall one with two arms (선인장, 139 of them) and the round barrel cacti (선인장02, 선인장03).

The original's are a few crossed cards with des_cactus on them; here each stem is ribbed all round, the ribs lighter
than the grooves between them, with short pale spines in rows along the ribs and the stems' tips rounded off.
Sizes and the arms' courses are the originals' (originals.py describe): the trunk 6.6 high, one arm leaving it at
2.2 to the west and reaching 3.2 out at 3.9 high, the other at 3.8 to the east, 3.2 out at 5.9 high.
"""
import math
import random

from mathutils import Matrix, Vector

from . import stands_for

SKIN = "ven_cactus"
RIB, GROOVE = (1.0, 1.0, 1.0), (0.62, 0.64, 0.55)


def frame(direction):
    t = Vector(direction).normalized()
    ref = Vector((0, 0, 1)) if abs(t.z) < 0.9 else Vector((1, 0, 0))
    side = t.cross(ref).normalized()
    return side, side.cross(t).normalized()


def stem(b, path, radii, ribs=10, groove=0.16, tip=True, spines=None):
    """A ribbed stem along path (points from its foot), radii at each point; its tip rounded over in three rings.
    spines: a random.Random to set short spines on every other rib, None for none."""
    path = [Vector(p) for p in path]
    radii = list(radii)
    if tip:  # the rounded tip
        end, last = path[-1], radii[-1]
        ahead = (path[-1] - path[-2]).normalized()
        for k, (f, g) in enumerate(((0.38, 0.92), (0.7, 0.72), (0.92, 0.4))):
            path.append(end + ahead * last * f)
            radii.append(last * g)
    n = ribs * 2
    rings, run, runs = [], 0.0, []
    for i, p in enumerate(path):
        ahead = path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]
        side, up = frame(ahead)
        ring = []
        for k in range(n):
            a = 2 * math.pi * k / n
            r = radii[i] * (1.0 if k % 2 == 0 else 1 - groove)
            ring.append(p + (side * math.cos(a) + up * math.sin(a)) * r)
        rings.append(ring)
        if i:
            run += (p - path[i - 1]).length / 1.6
        runs.append(run)
    for i in range(len(rings) - 1):
        for k in range(n):
            j = (k + 1) % n
            # Round the stem the corners run k, then up, then k + 1: that looks out of the stem.
            corners = [rings[i][k], rings[i + 1][k], rings[i + 1][j], rings[i][j]]
            tk, tj = (RIB if k % 2 == 0 else GROOVE), (RIB if j % 2 == 0 else GROOVE)
            tints = [tk, tk, tj, tj]
            uvs = [(k / n * 2, runs[i]), (k / n * 2, runs[i + 1]), ((k + 1) / n * 2, runs[i + 1]), ((k + 1) / n * 2, runs[i])]
            b.faces.append((SKIN, [b.at @ c for c in corners], uvs, tints))
    tip_point = path[-1] + (path[-1] - path[-2]).normalized() * radii[-1] * 0.5
    for k in range(n):
        j = (k + 1) % n
        b.faces.append((SKIN, [b.at @ rings[-1][j], b.at @ rings[-1][k], b.at @ tip_point],
                        [(1, 0), (0, 0), (0.5, 0.5)], [RIB if j % 2 == 0 else GROOVE, RIB if k % 2 == 0 else GROOVE, GROOVE]))
    if spines:
        for i in range(1, len(rings) - 3):
            for k in range(0, n, 4):
                if spines.random() < 0.55:
                    continue
                base = rings[i][k]
                centre = path[i]
                out = (base - centre).normalized()
                tip_ = base + out * 0.16 + (path[i + 1] - path[i]).normalized() * 0.06
                side = out.cross((path[i + 1] - path[i]).normalized()).normalized() * 0.03
                b.faces.append(("ven_spine", [b.at @ p for p in (base - side, base + side, tip_)], [(0, 0), (1, 0), (0.5, 1)],
                                [(1.0, 1.0, 1.0)] * 3))


def arm(foot, out, rise, reach, end_rise):
    """The course of an arm: leaving the trunk at foot, out along `out` (x) nearly level, then turning up at its end
    (the original's arms are low: x -3.2..-0.2 at 2.2..3.9 high on the west)."""
    x, z = foot
    return [(x, 0.0, z), (x + out * reach * 0.35, 0.0, z + rise * 0.08), (x + out * reach * 0.8, 0.0, z + rise * 0.3),
            (x + out * reach, 0.0, z + rise + end_rise)]


@stands_for("선인장")  # not symmetric: its arms must be on the side the original has them
def saguaro(b):
    rng = random.Random(7)
    trunk = [(0.1, 0.0, -0.2), (0.1, 0.0, 1.5), (0.12, 0.0, 3.2), (0.1, 0.0, 4.9), (0.08, 0.0, 6.25)]  # as high as the original's
    stem(b, trunk, [0.6, 0.58, 0.56, 0.52, 0.46], ribs=11, spines=rng)
    stem(b, arm((-0.42, 2.3), -1, 1.2, 2.28, 0.25), [0.32, 0.3, 0.28, 0.25], ribs=8, spines=rng)
    stem(b, arm((0.42, 3.85), 1, 1.75, 2.38, 0.35), [0.31, 0.29, 0.27, 0.24], ribs=8, spines=rng)


def barrel(b, flower=False):
    """A round cactus 2.1 high, deeply ribbed, its top drawn in; a little oval as the original (2.4 by 2.0 across),
    its spines inside that."""
    rng = random.Random(3 if flower else 2)
    path = [(0, 0, -0.1), (0, 0, 0.3), (0, 0, 0.75), (0, 0, 1.2), (0, 0, 1.55)]
    with b.within(Matrix.Diagonal((1.04, 0.88, 1.0, 1.0))):
        stem(b, path, [0.86, 0.98, 1.02, 0.95, 0.78], ribs=14, groove=0.2, spines=rng)
    if flower:  # a pink flower on top, as 선인장03's card
        top = Vector((0, 0, 2.0))
        for k in range(8):
            a = 2 * math.pi * k / 8
            d = Vector((math.cos(a), math.sin(a), 0))
            s = Vector((-d.y, d.x, 0)) * 0.14
            tip = top + d * 0.55 + Vector((0, 0, 0.18))
            for side in (s, -s):
                b.faces.append(("ven_flower", [b.at @ p for p in (top, top + d * 0.25 + side, tip)], [(0, 0), (1, 0), (0.5, 1)],
                                [(1.0, 1.0, 1.0)] * 3))


@stands_for("선인장02", symmetric=True)
def barrel_cactus(b):
    barrel(b)


@stands_for("선인장03", symmetric=True)
def flowering_barrel(b):
    barrel(b, flower=True)
