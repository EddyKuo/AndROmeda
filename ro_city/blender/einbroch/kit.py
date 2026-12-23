"""Parts for Einbroch: riveted steel plates, pipes with flanges, steel sections, windows, ladders and hazard paint.

Units and directions are builder.py's: walk cells, z up, fronts to the south. A wall part is drawn in the
x-z plane, facing -y on the line y = 0; put it in place with wall_frame() or builder.turn().
The pictures are graded from Poly Haven photographs by grade_einbroch.py, coloured like the old pictures.
"""
import math
import random

from mathutils import Matrix, Vector

import builder

builder.MATERIALS.update({
    "ein_wall": (4, 0.7), "ein_peel": (4, 0.75), "ein_iron": (3, 0.6), "ein_pipe": (3, 0.7), "ein_rust": (3, 0.9),
    "ein_corrugated": (3, 0.6), "ein_tread": (2, 0.55), "ein_planks": (3, 0.95), "ein_hazard": (2, 0.8),
    "lattice_ein_window": (1, 0.2), "lattice_ein_wide": (1, 0.2), "lattice_ein_lamp": (1, 0.3),
})
builder.PLAIN.update({
    "ein_dark": ((0.018, 0.019, 0.021), 0.9, 0.2), "ein_bolt": ((0.20, 0.21, 0.22), 0.45, 0.7),
    "ein_brass": ((0.42, 0.30, 0.12), 0.4, 0.8), "ein_glow": ((0.95, 0.80, 0.45), 0.4, 0.0),
    "ein_soil": ((0.075, 0.058, 0.045), 0.95, 0.0),
})
builder.BEVEL.update({"ein_wall": 0.03, "ein_iron": 0.025, "ein_peel": 0.03, "ein_planks": 0.03})
builder.GRIME.update({"ein_wall": 0.3, "ein_peel": 0.3, "ein_iron": 0.25, "ein_corrugated": 0.25, "ein_planks": 0.3})

UP = Vector((0, 0, 1))


def wall_frame(a, c, z=0.0):
    """The frame of a wall from a to c (x, y) seen from outside with a on the left: its x runs a to c, -y looks out."""
    (ax, ay), (cx, cy) = a, c
    angle = math.degrees(math.atan2(cy - ay, cx - ax))
    return builder.turn(angle, ax, ay, z)


def patch(b, mat, points, uvs=None):
    """A face without its doubled corners, or none if nothing is left."""
    points, kept = [Vector(p) for p in points], []
    for i, p in enumerate(points):
        if (p - points[i - 1]).length > 1e-4:
            kept.append(i)
    if len(kept) > 2:
        b.face(mat, [points[i] for i in kept], [uvs[i] for i in kept] if uvs else None)


def tube(b, mat, path, radii, n=10, side=(1, 0, 0), caps=True, wrap=1.0):
    """A round bar along any path. radii: one, or one for each point."""
    path = [Vector(p) for p in path]
    radii = radii if isinstance(radii, list) else [radii] * len(path)
    size = builder.MATERIALS.get(mat, (1, 1))[0]
    side, rings, runs = Vector(side), [], [0.0]
    for i, p in enumerate(path):
        ahead = (path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]).normalized()
        flat = side - ahead * side.dot(ahead)
        if flat.length < 0.05:
            flat = ahead.orthogonal()
        side = flat.normalized()
        up = ahead.cross(side)
        r = radii[i]
        rings.append([p + (side * math.cos(2 * math.pi * k / n) + up * math.sin(2 * math.pi * k / n)) * r for k in range(n)])
        if i:
            runs.append(runs[-1] + (p - path[i - 1]).length / size)
    around = wrap * 2 * math.pi * max(radii) / size
    for i in range(len(path) - 1):
        for k in range(n):
            j = (k + 1) % n
            u0, u1 = k * around / n, (k + 1) * around / n
            patch(b, mat, [rings[i][k], rings[i][j], rings[i + 1][j], rings[i + 1][k]],
                  [(u0, runs[i]), (u1, runs[i]), (u1, runs[i + 1]), (u0, runs[i + 1])])
    if caps:
        patch(b, mat, rings[0][::-1])
        patch(b, mat, rings[-1])
    return rings


def bend(a, corner, c, r, steps=4):
    """Points of a path that goes from a to c by way of corner, rounded there with radius r."""
    a, corner, c = Vector(a), Vector(corner), Vector(c)
    u, v = (a - corner).normalized(), (c - corner).normalized()
    r = min(r, (a - corner).length * 0.9, (c - corner).length * 0.9)
    p, q = corner + u * r, corner + v * r
    out = []
    for k in range(steps + 1):
        t = k / steps
        out.append(p * (1 - t) ** 2 + corner * 2 * t * (1 - t) + q * t * t)
    return out


def path_through(points, r, steps=4):
    """A path through the points with every inner corner rounded."""
    points = [Vector(p) for p in points]
    out = [points[0]]
    for a, corner, c in zip(points, points[1:], points[2:]):
        out += bend(a, corner, c, r, steps)
    out.append(points[-1])
    return out


def flange(b, mat, at, axis, r, wide=0.12, out=0.1, bolts=8, n=12):
    """A collar round a pipe of radius r at `at`, with bolt heads round it."""
    at, axis = Vector(at), Vector(axis).normalized()
    tube(b, mat, [at - axis * wide / 2, at + axis * wide / 2], r + out, n)
    side = axis.orthogonal().normalized()
    other = axis.cross(side)
    for k in range(bolts):
        a = 2 * math.pi * (k + 0.5) / bolts
        p = at + (side * math.cos(a) + other * math.sin(a)) * (r + out * 0.55)
        for s in (-1, 1):
            stud(b, "ein_bolt", p + axis * s * wide / 2, axis * s, 0.035)


def stud(b, mat, at, normal, r=0.04, h=None):
    """A round bolt or rivet head on a face: a low cone, four faces."""
    at, normal = Vector(at), Vector(normal).normalized()
    side = normal.orthogonal().normalized()
    other = normal.cross(side)
    h = r * 0.6 if h is None else h
    ring = [at + (side * math.cos(a) + other * math.sin(a)) * r for a in (0.0, 1.5708, 3.1416, 4.7124)]
    top = at + normal * h
    for i in range(4):
        b.face(mat, [ring[i], ring[(i + 1) % 4], top])


def plated(b, w, h, rng, mat="ein_wall", depth=0.04, across=(1.4, 2.4), down=(1.4, 2.6), rust=0.1, tones=(0.82, 1.12),
           rivets=True, z0=0.0, x0=0.0):
    """A wall of riveted steel plates from (x0, z0), w wide and h high, in the x-z plane facing -y.

    Each plate stands a little proud of the one beside it, its own shade; a few are rust. A dark backing fills the
    seams. Rivets run along the plates' edges."""
    b.face("ein_dark", [(x0, 0.01, z0), (x0 + w, 0.01, z0), (x0 + w, 0.01, z0 + h), (x0, 0.01, z0 + h)])
    cols = max(1, round(w / rng.uniform(*across)))
    rows = max(1, round(h / rng.uniform(*down)))
    xs = [x0 + w * i / cols for i in range(cols + 1)]
    zs = [z0 + h * j / rows for j in range(rows + 1)]
    saved = b.tint
    for i in range(cols):
        for j in range(rows):
            lap = 0.02
            a, c = xs[i] + lap, xs[i + 1] - lap
            e, f = zs[j] + lap, zs[j + 1] - lap
            d = depth * rng.uniform(0.5, 1.0)
            tone = rng.uniform(*tones)
            here = "ein_rust" if rng.random() < rust else mat
            b.tint = _times(saved, tone)
            b.box(here, (a, -d, e), (c, 0.0, f), top=False)
            if rivets and (c - a) > 0.5 and (f - e) > 0.5:
                b.tint = saved
                for x in _spaced(a + 0.12, c - 0.12, 0.45):
                    for z in (e + 0.1, f - 0.1):
                        stud(b, "ein_bolt", (x, -d, z), (0, -1, 0), 0.035)
    b.tint = saved


def _spaced(a, c, step):
    n = max(1, round((c - a) / step))
    return [a + (c - a) * k / n for k in range(n + 1)]


def _times(tint, k):
    return tuple(t * k for t in tint) if isinstance(tint, tuple) else tint * k


def window(b, x, z, w, h, mat="lattice_ein_window", frame="ein_iron", inset=0.12, lip=0.06):
    """A window in a wall facing -y: an iron frame standing out, the glass set back, a sill below."""
    b.face(mat, [(x, inset, z), (x + w, inset, z), (x + w, inset, z + h), (x, inset, z + h)])
    for (a, c, e, f) in ((x - lip, x, z - lip, z + h + lip), (x + w, x + w + lip, z - lip, z + h + lip),
                         (x, x + w, z + h, z + h + lip), (x, x + w, z - lip, z)):
        b.box(frame, (a, -0.06, e), (c, inset, f), top=True)
    b.box(frame, (x - lip * 1.6, -0.16, z - lip - 0.08), (x + w + lip * 1.6, 0.0, z - lip))


def door(b, x, z, w, h, mat="ein_iron", inset=0.15):
    """A steel door set into a wall facing -y, with a frame and two hinges."""
    b.face(mat, [(x, inset, z), (x + w, inset, z), (x + w, inset, z + h), (x, inset, z + h)])
    for (a, c, e, f) in ((x - 0.1, x, z, z + h + 0.1), (x + w, x + w + 0.1, z, z + h + 0.1), (x, x + w, z + h, z + h + 0.1)):
        b.box("ein_iron", (a, -0.08, e), (c, inset, f))
    for k in (0.2, 0.8):
        b.box("ein_bolt", (x + 0.04, inset - 0.05, z + h * k - 0.1), (x + 0.12, inset, z + h * k + 0.1))
    b.box("ein_bolt", (x + w - 0.22, inset - 0.06, z + h * 0.47), (x + w - 0.12, inset, z + h * 0.53))


def louvre(b, x, z, w, h, slats=6, inset=0.1):
    """A vent of slanted slats in a wall facing -y."""
    b.face("ein_dark", [(x, inset, z), (x + w, inset, z), (x + w, inset, z + h), (x, inset, z + h)])
    for k in range(slats):
        z1 = z + h * (k + 1) / slats
        z0 = z1 - h / slats * 0.8
        b.face("ein_iron", [(x, -0.02, z0), (x + w, -0.02, z0), (x + w, inset, z1), (x, inset, z1)])
    for a, c in ((x - 0.06, x), (x + w, x + w + 0.06)):
        b.box("ein_iron", (a, -0.06, z - 0.06), (c, inset, z + h + 0.06))
    b.box("ein_iron", (x - 0.06, -0.06, z + h), (x + w + 0.06, inset, z + h + 0.06))
    b.box("ein_iron", (x - 0.06, -0.06, z - 0.06), (x + w + 0.06, inset, z))


def ladder(b, x, y, z0, z1, wide=0.45, out=-1):
    """A steel ladder against a wall at y, its rungs 0.3 apart; out: -1 stands it on the -y side."""
    for s in (-1, 1):
        b.box("ein_iron", (x + s * wide / 2 - 0.03, y + out * 0.25, z0), (x + s * wide / 2 + 0.03, y + out * 0.19, z1))
    z = z0 + 0.3
    while z < z1 - 0.05:
        tube(b, "ein_iron", [(x - wide / 2, y + out * 0.22, z), (x + wide / 2, y + out * 0.22, z)], 0.02, 4, caps=False)
        z += 0.3


def hazard_band(b, x0, x1, z0, z1, out=0.02):
    """A band of yellow and black stripes on a wall facing -y."""
    size = builder.MATERIALS["ein_hazard"][0]
    b.face("ein_hazard", [(x0, -out, z0), (x1, -out, z0), (x1, -out, z1), (x0, -out, z1)],
           [(x0 / size, z0 / size), (x1 / size, z0 / size), (x1 / size, z1 / size), (x0 / size, z1 / size)])


def girder(b, mat, a, c, w=0.2, flange_=0.04):
    """An I-beam from a to c, its web upright."""
    a, c = Vector(a), Vector(c)
    along = (c - a).normalized()
    side = along.cross(UP)
    side = side.normalized() if side.length > 1e-3 else Vector((1, 0, 0))
    up = side.cross(along)
    for s in (-1, 1):  # the flanges
        b.beam(mat, a + up * s * (w / 2 - flange_ / 2), c + up * s * (w / 2 - flange_ / 2), w * 0.8, flange_)
    b.beam(mat, a, c, flange_, w - 2 * flange_)


def lattice_panel(b, mat, a, c, h, bays, bar=0.12, out=0.0):
    """A flat steel truss from a to c (x, y at z = 0) and h high: top and bottom chords, posts and crossed braces."""
    a, c = Vector((*a, 0)), Vector((*c, 0))
    side = (c - a).cross(UP).normalized() * out
    for z in (bar / 2, h - bar / 2):
        b.beam(mat, a + side + UP * z, c + side + UP * z, bar, bar)
    for k in range(bays + 1):
        p = a.lerp(c, k / bays) + side
        b.beam(mat, p + UP * bar, p + UP * (h - bar), bar * 0.8, bar * 0.8)
    for k in range(bays):
        p, q = a.lerp(c, k / bays) + side, a.lerp(c, (k + 1) / bays) + side
        b.beam(mat, p + UP * bar, q + UP * (h - bar), bar * 0.6, bar * 0.6)
        b.beam(mat, q + UP * bar, p + UP * (h - bar), bar * 0.6, bar * 0.6)


def seeded(b, salt=0):
    """A random source that is the same for a model on every build."""
    return random.Random(sum(map(ord, getattr(b, "model", ""))) * 101 + getattr(b, "variant", 0) * 7 + salt)


def octagon(r, n=8, start=None):
    start = math.pi / n if start is None else start
    return [(r * math.cos(start + 2 * math.pi * k / n), r * math.sin(start + 2 * math.pi * k / n)) for k in range(n)]


def prism(b, mat, outline, z0, z1, top=True, bottom=False, u_size=None):
    """Upright walls round an outline (counter-clockwise from above), from z0 to z1."""
    size = u_size or builder.MATERIALS.get(mat, (1, 1))[0]
    run = 0.0
    for (ax, ay), (cx, cy) in zip(outline, outline[1:] + outline[:1]):
        long = math.hypot(cx - ax, cy - ay)
        b.face(mat, [(ax, ay, z0), (cx, cy, z0), (cx, cy, z1), (ax, ay, z1)],
               [(run / size, z0 / size), ((run + long) / size, z0 / size), ((run + long) / size, z1 / size), (run / size, z1 / size)])
        run += long
    if top:
        b.face(mat, [(x, y, z1) for x, y in outline])
    if bottom:
        b.face(mat, [(x, y, z0) for x, y in reversed(outline)])


def matrix_at(x, y, z, angle=0.0):
    return Matrix.Translation((x, y, z)) @ Matrix.Rotation(math.radians(angle), 4, "Z")
