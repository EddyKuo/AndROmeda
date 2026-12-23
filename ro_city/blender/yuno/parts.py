"""Carved parts for Yuno: mouldings drawn as profiles, tracery, plates with an outline, round roof tiles.

A face part is drawn in the frame of builder.py's walls: x along the face, z up, the face at y = 0 looking to -y.
"""
import math
import random

from mathutils import Matrix, Vector

import builder


def run(b, x0, x1, profile, ends=None, mitre=(0.0, 0.0)):
    """A length of moulded wall face: profile is (depth, z, material of the piece above it) from the foot up, depth
    standing out to -y. ends: material of the flat ends, closed at depth 0. mitre: how much longer the face gets at
    its left and right end for each cell of depth, to meet a face that turns away there."""
    low, high = (lambda d: x0 - mitre[0] * d), (lambda d: x1 + mitre[1] * d)
    for (d0, z0, mat), (d1, z1, _) in zip(profile, profile[1:]):
        size, step = builder.MATERIALS[builder.ALIAS.get(mat, (mat,))[0]][0], math.hypot(d1 - d0, z1 - z0)
        v = z0 / size
        points = [(low(d0), -d0, z0), (high(d0), -d0, z0), (high(d1), -d1, z1), (low(d1), -d1, z1)]
        b.face(mat, points, [(p[0] / size, v + (step / size if i > 1 else 0)) for i, p in enumerate(points)])
    if ends:
        side = [(-d, z) for d, z, _ in profile]
        foot, top = profile[0][1], profile[-1][1]
        b.face(ends, [(x1, 0, foot), (x1, 0, top)] + [(high(-y), y, z) for y, z in reversed(side) if y < 0])
        b.face(ends, [(x0, 0, top), (x0, 0, foot)] + [(low(-y), y, z) for y, z in side if y < 0])


def prism(b, corners, profile):
    """A pillar over any convex ground plan (corners counter-clockwise from above, round the origin): profile is
    (scale, z, material of the piece above it) upwards."""
    n = len(corners)
    for (s0, z0, mat), (s1, z1, _) in zip(profile, profile[1:]):
        size, along = builder.MATERIALS[builder.ALIAS.get(mat, (mat,))[0]][0], 0.0
        step = math.hypot(z1 - z0, (s1 - s0) * 0.5) / size
        for i in range(n):
            (px, py), (qx, qy) = corners[i], corners[(i + 1) % n]
            wide = math.hypot(qx - px, qy - py) / size
            b.face(mat, [(px * s0, py * s0, z0), (qx * s0, qy * s0, z0), (qx * s1, qy * s1, z1), (px * s1, py * s1, z1)],
                   [(along, z0 / size), (along + wide, z0 / size), (along + wide, z0 / size + step), (along, z0 / size + step)])
            along += wide


def on_faces(b, corners, draw, scale=1.0):
    """Runs draw(width) in the frame of each side of such a plan."""
    for (px, py), (qx, qy) in zip(corners, corners[1:] + corners[:1]):
        with b.within(builder.turn(math.degrees(math.atan2(qy - py, qx - px)), (px + qx) / 2 * scale, (py + qy) / 2 * scale)):
            draw(math.hypot(qx - px, qy - py) * scale)


def beside(line, off):
    """The line shifted by `off` to its left, corners kept."""
    line = [Vector(p) for p in line]
    out = []
    for i, p in enumerate(line):
        ways = [(q - r).normalized() for r, q in zip(line[max(i - 1, 0):i + 1], line[max(i - 1, 0) + 1:i + 2])]
        sides = [Vector((-w.y, w.x)) for w in ways]
        middle = sum(sides, Vector((0, 0))).normalized()
        out.append(tuple(p + middle * (off / max(0.4, middle.dot(sides[0])))))
    return out


def tracery(b, mat, line, half, front, back):
    """A square moulding along a line of (x, z) on the face: `half` its half width, from y = front to y = back."""
    sides = [(Vector(p), Vector(q)) for p, q in zip(beside(line, half), beside(line, -half))]
    for (l0, r0), (l1, r1) in zip(sides, sides[1:]):
        b.face(mat, [(r0.x, front, r0.y), (r1.x, front, r1.y), (l1.x, front, l1.y), (l0.x, front, l0.y)])
        b.face(mat, [(l0.x, front, l0.y), (l1.x, front, l1.y), (l1.x, back, l1.y), (l0.x, back, l0.y)])
        b.face(mat, [(r1.x, front, r1.y), (r0.x, front, r0.y), (r0.x, back, r0.y), (r1.x, back, r1.y)])


def gothic(x0, x1, spring, top, n=8):
    """The line of a pointed arch from its left springing over the point to the right one."""
    half, rise, middle = (x1 - x0) / 2, top - spring, (x0 + x1) / 2
    big = (half * half + rise * rise) / (2 * half)
    left = [(big - math.sqrt(max(0.0, big * big - z * z)), z) for z in (rise * i / (n // 2) for i in range(n // 2 + 1))]
    return [(x0 + d, spring + z) for d, z in left] + [(2 * middle - x0 - d, spring + z) for d, z in reversed(left[:-1])]


def plate(b, mat, outline, box, place, front, back, side):
    """A piece cut out along the outline of a carving and set on the face: the picture on its front, `side` round it.

    outline: (u, v) in the original's picture, v down; box: the part of that picture `mat` shows (left, top, right,
    bottom); place(u, v) -> (x, z).
    """
    left, top, right, bottom = box
    points = [(*place(u, v), ((u - left) / (right - left), (bottom - v) / (bottom - top))) for u, v in outline]
    if sum(a[0] * c[1] - c[0] * a[1] for a, c in zip(points, points[1:] + points[:1])) < 0:
        points.reverse()
    b.face(mat, [(x, front, z) for x, z, _ in points], [uv for _, _, uv in points])
    for (ax, az, _), (cx, cz, _) in zip(points, points[1:] + points[:1]):
        b.face(side, [(cx, front, cz), (ax, front, az), (ax, back, az), (cx, back, cz)])


def scales(b, mat, sides, profile, wide, course, start=0.0, seed=1, tones=(0.10, 0.42)):
    """Round-ended tiles in staggered courses on a pointed roof over a regular polygon; profile as kit.round_roof's.
    Every tile is a piece of its own; under them lies the plain slope, dark, so that no gap shows."""
    rng = random.Random(seed)
    odd = 0

    def corner(i, r, z):
        a = math.radians(start + 360 * i / sides)
        return Vector((r * math.cos(a), r * math.sin(a), z))
    for (r0, z0), (r1, z1) in zip(profile, profile[1:]):
        for i in range(sides):
            a, c, e, f = corner(i, r0, z0), corner(i + 1, r0, z0), corner(i + 1, r1, z1), corner(i, r1, z1)
            b.tint = 0.06
            b.face(mat, [a, c, e, f] if r1 > 0.01 else [a, c, e])
            foot, head = (a + c) / 2, (e + f) / 2
            across, up = (c - a).normalized(), (head - foot).normalized()
            out, long = across.cross(up), (head - foot).length
            low, high = (c - a).length, (e - f).length
            rows = max(1, round(long / course))
            step = long / rows
            for row in range(rows):
                v = step * row
                width = low + (high - low) * (v + step * 0.4) / long
                n = max(1, round(width / wide + (0.5 if (row + odd) % 2 else 0)))
                w = width / n
                for k in range(n):
                    x = -width / 2 + w * (k + 0.5)
                    lift, drop = rng.uniform(0.025, 0.045), rng.uniform(0, 0.015)
                    reach = min(step * 1.05, long - v)

                    def at(side, height):
                        rise = 0.012 + lift * (1 - (height + 0.35 * step) / (1.4 * step))
                        return foot + across * (x + side * w * 0.49) + up * (v + height) + out * rise
                    shape = [at(-0.45, -0.32 * step - drop), at(0.45, -0.32 * step - drop), at(0.92, -0.05 * step), at(1, 0.3 * step),
                             at(0.9, reach), at(-0.9, reach), at(-1, 0.3 * step), at(-0.92, -0.05 * step)]
                    tone = tones[0] + (tones[1] - tones[0]) * rng.random() ** 2.2
                    b.tint = (tone, tone * rng.uniform(0.84, 1.0), tone * rng.uniform(0.66, 1.0))
                    b.face(mat, shape)
                    # lighter at the worn lower edge, dark under the course above, as the original's
                    place, points, uvs, tint = b.faces.pop()
                    shade = (1.5, 1.5, 1.3, 0.9, 0.3, 0.3, 0.9, 1.3)
                    b.faces.append((place, points, uvs, [tuple(t * k for t in tint) for k in shade]))
                    b.tint = tuple(t * 0.25 for t in b.tint)
                    b.face(mat, [shape[0] - out * 0.05, shape[1] - out * 0.05, shape[1], shape[0]])
        odd += round((corner(0, r0, z0) - corner(0, r1, z1)).length / course)
    b.tint = 1.0


def hoop(b, mat, x, z, rx, rz, half, n=6):
    """A flat ring in the x-z plane round (x, z), `half` thick to every side, square in section."""
    turns = [(math.cos(2 * math.pi * k / n), math.sin(2 * math.pi * k / n)) for k in range(n + 1)]
    ring = [[(x + (rx + o) * c, y, z + (rz + o) * s) for o, y in ((half, -half), (half, half), (-half, half), (-half, -half))]
            for c, s in turns]
    for p, q in zip(ring, ring[1:]):
        for i in range(4):
            j = (i + 1) % 4
            b.face(mat, [p[i], q[i], q[j], p[j]])


def mirrored(b):
    """The frame of the other face of the same wall."""
    return b.within(Matrix.Rotation(math.pi, 4, "Z"))
