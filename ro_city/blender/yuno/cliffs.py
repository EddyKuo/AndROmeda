"""The rock under the edge of Yuno's floating islands.

The originals (유노_절벽2, 절벽3) are a coarse net of rock faces (sage_gr01), five rows from the foot (z 0) to the
lid's edge (z ~10), under a lid of the dry leafy ground (sage_gr) that people walk on. Here each cell of that net is
cut finer and pushed in and out by noise in layers, so that ledges run along the face and cracks go down; the lid's
edge and the foot stay where they were, and the lid is the original's own, point for point, with the ground's
picture (grade_yuno.py's yuno_cap), so the walking floor does not move. The outer face looks to +x (절벽3) or to
+x -y (절벽2, a corner piece), as the originals'.
"""
from mathutils import Vector, noise

import builder

from . import look  # noqa: F401
from . import stands_for

builder.MATERIALS.update({"yuno_cap": (5, 1)})

# The originals' nets, row by row from the foot up, measured with tools/dump_faces.py.
LONG = [
    [(-0.74, -8, 0), (-1.41, -4.2, 0), (-1.25, -0.2, 0), (-1.55, 4.31, 0), (-0.74, 8, 0)],
    [(0.94, -8, 2.52), (0.71, -4, 2.74), (1.59, 0, 2.43), (0.79, 4.16, 2.59), (0.94, 8, 2.52)],
    [(2.70, -8, 5.04), (2.33, -4.09, 4.84), (2.95, -0.1, 5.31), (3.24, 4, 4.95), (2.70, 8, 5.04)],
    [(3.83, -8, 7.56), (4.06, -3.89, 8.0), (3.41, 0, 7.93), (4.18, 3.85, 8.04), (3.83, 8, 7.56)],
    [(3.38, -8, 10.03), (3.08, -4, 9.84), (3.35, 0, 10.03), (3.20, 4, 9.64), (3.38, 8, 10.03)],
]
LONG_LID = [
    [(3.38, -8, 10.03), (3.08, -4, 9.84), (0.39, -4, 10.48), (0.67, -8, 10.53)],
    [(3.08, -4, 9.84), (3.35, 0, 10.03), (0.22, 0, 10.28), (0.39, -4, 10.48)],
    [(3.35, 0, 10.03), (3.20, 4, 9.64), (0.36, 4, 10.53), (0.22, 0, 10.28)],
    [(3.20, 4, 9.64), (3.38, 8, 10.03), (0.67, 8, 10.53), (0.36, 4, 10.53)],
    [(0.67, -8, 10.53), (0.39, -4, 10.48), (-4.18, -4, 10.77), (-4.18, -8, 10.77)],
    [(0.39, -4, 10.48), (0.22, 0, 10.28), (-4.18, 0, 10.77), (-4.18, -4, 10.77)],
    [(0.22, 0, 10.28), (0.36, 4, 10.53), (-4.18, 4, 10.77), (-4.18, 0, 10.77)],
    [(0.36, 4, 10.53), (0.67, 8, 10.53), (-4.18, 8, 10.77), (-4.18, 4, 10.77)],
]
CORNER = [
    [(-4, 0.57, 0), (-2.82, 0.41, 0), (-1.96, 1.32, 0), (-0.70, 1.55, 0), (-0.24, 2.55, 0), (-0.57, 4, 0)],
    [(-4, -1.11, 2.52), (-2.29, -2.02, 2.52), (-0.53, -0.96, 2.52), (0.28, 1.22, 2.52), (1.21, 2.10, 2.52), (1.11, 4, 2.52)],
    [(-4, -2.87, 5.04), (-2.10, -2.34, 5.04), (0.35, -1.73, 5.04), (1.32, 0.18, 5.04), (3.28, 1.75, 4.80), (2.87, 4, 5.04)],
    [(-4, -4, 7.56), (-1.56, -2.87, 7.56), (1.35, -3.2, 7.56), (3.20, -1.06, 7.56), (3.84, 1.57, 7.56), (4, 4, 7.56)],
    [(-4, -3.56, 10.06), (-1.35, -3.53, 9.85), (0.87, -2.59, 10.10), (2.77, -0.54, 9.64), (3.39, 1.89, 10.01), (3.56, 4, 10.06)],
]
CORNER_LID = [
    [(-4, -3.56, 10.06), (-2.54, -0.53, 10.53), (-4, -0.85, 10.56)],
    [(-4, -3.56, 10.06), (-1.35, -3.53, 9.85), (-2.54, -0.53, 10.53)],
    [(-1.35, -3.53, 9.85), (-1.13, 0.15, 10.73), (-2.54, -0.53, 10.53)],
    [(-1.35, -3.53, 9.85), (0.87, -2.59, 10.10), (-1.13, 0.15, 10.73)],
    [(0.87, -2.59, 10.10), (-0.06, 1.28, 10.46), (-1.13, 0.15, 10.73)],
    [(0.87, -2.59, 10.10), (2.77, -0.54, 9.64), (-0.06, 1.28, 10.46)],
    [(2.77, -0.54, 9.64), (0.61, 2.71, 10.58), (-0.06, 1.28, 10.46)],
    [(2.77, -0.54, 9.64), (3.39, 1.89, 10.01), (0.61, 2.71, 10.58)],
    [(3.39, 1.89, 10.01), (0.85, 4, 10.56), (0.61, 2.71, 10.58)],
    [(3.39, 1.89, 10.01), (3.56, 4, 10.06), (0.85, 4, 10.56)],
    [(-4, 4, 10.81), (-4, -0.85, 10.56), (-2.54, -0.53, 10.53)],
    [(-4, 4, 10.81), (-2.54, -0.53, 10.53), (-1.13, 0.15, 10.73)],
    [(-4, 4, 10.81), (-1.13, 0.15, 10.73), (-0.06, 1.28, 10.46)],
    [(-4, 4, 10.81), (-0.06, 1.28, 10.46), (0.61, 2.71, 10.58)],
    [(-4, 4, 10.81), (0.61, 2.71, 10.58), (0.85, 4, 10.56)],
]


def ledges(p, seed):
    """How far the rock stands out here, in cells: layered ledges, lumps and some vertical cracks."""
    q = Vector((p.x * 0.35, p.y * 0.35, p.z * 0.9)) + Vector((seed * 7.1, seed * 3.3, 0))
    layer = noise.noise(Vector((p.x * 0.12 + p.y * 0.12 + seed, 0.5, p.z * 1.1)))
    crack = abs(noise.noise(Vector((p.x * 0.7 + p.y * 0.7 + seed, seed, p.z * 0.1))))
    return 0.45 * noise.noise(q) + 0.35 * layer - 0.4 * max(0.0, 0.2 - crack) * 5 + 0.15 * noise.noise(q * 3.1)


def rock(b, net, lid, seed, across=4, up=4):
    """The net's rows cut `across` by `up` and pushed along the face's normal; the top row and the ends stay."""
    rows = [[Vector(p) for p in row] for row in net]
    fine = []  # fine[i][j]: up the face, along it
    for r in range(len(rows) - 1):
        for k in range(up if r < len(rows) - 2 else up + 1):
            t = k / up
            line = []
            for c in range(len(rows[0]) - 1):
                for m in range(across if c < len(rows[0]) - 2 else across + 1):
                    s = m / across
                    low = rows[r][c].lerp(rows[r][c + 1], s)
                    high = rows[r + 1][c].lerp(rows[r + 1][c + 1], s)
                    line.append(low.lerp(high, t))
            fine.append(line)
    height, length = len(fine), len(fine[0])
    pushed = []
    for i, line in enumerate(fine):
        out = []
        for j, p in enumerate(line):
            a = line[max(0, j - 1)]
            c = line[min(length - 1, j + 1)]
            d = fine[min(height - 1, i + 1)][j]
            e = fine[max(0, i - 1)][j]
            normal = (c - a).cross(d - e)
            fixed = i == height - 1 or j == 0 or j == length - 1
            if normal.length < 1e-6 or fixed:
                out.append(p)
                continue
            fade = min(1.0, i / 2) * min(1.0, (height - 1 - i) / 2)
            out.append(p + normal.normalized() * ledges(p, seed) * fade)
        pushed.append(out)
    for i in range(height - 1):
        for j in range(length - 1):
            b.face("yuno_rock", [pushed[i][j], pushed[i][j + 1], pushed[i + 1][j + 1], pushed[i + 1][j]])
    for face in lid:
        b.face("yuno_cap", [Vector(p) for p in face])


@stands_for("유노_절벽3")
def long_cliff(b):
    """16 long, the face to +x."""
    rock(b, LONG, LONG_LID, 3 + 11 * getattr(b, "variant", 0))


@stands_for("유노_절벽2")
def corner_cliff(b):
    """8 by 8, the face round a corner to +x -y."""
    rock(b, CORNER, CORNER_LID, 5 + 11 * getattr(b, "variant", 0), across=3)


long_cliff.variants = corner_cliff.variants = 3
