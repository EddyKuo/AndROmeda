"""Parts for the western towns: timber frames, small roof tiles, castle stone.

Units and directions are builder.py's: walk cells, z up, fronts to the south.
A wall part faces -y on the line y = 0; put it in place with builder.turn()
and Matrix.Translation, or with walls.around().
"""
import math
import random

from mathutils import Matrix, Vector, noise

import builder
from builder import turn

builder.MATERIALS.update({
    "cream_brick": (4, 1), "castle_stone": (5, 1), "church_stone": (5, 1), "timber": (3, 0.95), "lime_wall": (4, 1),
    "roof_brown": (2, 0.9), "roof_orange": (2, 0.9), "roof_slate": (2, 0.75), "roof_copper": (2, 0.6), "carved": (3, 1),
    "lattice_glass": (1, 0.25), "lattice_green": (1, 0.25), "lattice_dark": (1, 0.25),
})
builder.PLAIN.update({
    "lead": ((0.10, 0.11, 0.12), 0.6, 0.4), "shutter_green": ((0.05, 0.14, 0.08), 0.8, 0),
    "shutter_cream": ((0.55, 0.45, 0.28), 0.8, 0), "cloth_green": ((0.05, 0.24, 0.09), 1, 0),
    "cloth_white": ((0.75, 0.72, 0.64), 1, 0), "cloth_yellow": ((0.72, 0.48, 0.12), 1, 0),
    "cloth_orange": ((0.66, 0.22, 0.10), 1, 0), "verdigris": ((0.10, 0.30, 0.28), 0.6, 0.3),
    "white_wood": ((0.50, 0.47, 0.40), 0.8, 0), "shutter_blue": ((0.10, 0.15, 0.20), 0.8, 0),
    "bench_green": ((0.02, 0.16, 0.07), 0.5, 0.2), "marble": ((0.62, 0.58, 0.50), 0.6, 0),
})

TILE = 0.46  # cells a roof tile is wide

# Roofs of real tiles (grade_west.py): a picture made of rows of tiles, each course of a roof shows one row.
# name: (rows in the picture, its width in rows, tiles in one row across the picture or 0 if not known)
ROOF_ATLAS = {"roof_clay": (8, 8.0, 12), "roof_slate": (24, 29.06, 0)}
builder.MATERIALS.update({"roof_clay": (2, 0.95)})
# The brown and orange roofs are the same clay, tinted (grade_west.py makes it as bright as the brighter of the two).
# The old tiles were darkened at random, on average to about 0.8 of the picture; so are these. The last factor
# was measured on screen: the photo's clay looks redder than the old picture at the same mean colour.
_SCREEN = (0.88, 0.96, 0.98)
builder.ALIAS.update({"roof_brown": ("roof_clay", tuple(a * b for a, b in zip((0.80 * 116 / 152, 0.80 * 84 / 88, 0.80), _SCREEN))),
                      "roof_orange": ("roof_clay", tuple(a * b for a, b in zip((0.84, 0.84 * 84 / 88, 0.84 * 46 / 62), _SCREEN)))})
builder.RELIEF.update({"castle_stone": 0.6})
# Worn, rounded edges on stone and timber.
builder.BEVEL.update({"castle_stone": 0.07, "carved": 0.05, "marble": 0.05, "cream_brick": 0.06, "church_stone": 0.07,
                      "stone": 0.06, "lime_wall": 0.05, "timber": 0.035, "blocks": 0.06})


# --- roofs ----------------------------------------------------------------

def tiles(b, mat, corners, width=TILE, course=0.42, thick=0.07, seed=1, under="timber"):
    """Tiles in courses over one flat slope.

    corners: a convex outline, counter-clockwise from outside, its first two
    points the eave. A roof with a picture of real tiles (ROOF_ATLAS) gets one
    row of them in each course; others get every tile on its own.
    """
    real = builder.ALIAS.get(mat, (mat,))[0]
    if real in ROOF_ATLAS:
        return courses(b, mat, ROOF_ATLAS[real], corners, course, thick * 1.2, seed, under)
    return tile_by_tile(b, mat, corners, width, course, thick, seed, under)


def courses(b, mat, atlas, corners, course, thick, seed, under):
    """Each course one strip of the picture's rows, its lower edge standing proud of the course below."""
    rows_in, across, count = atlas
    p = [Vector(c) for c in corners]
    side = (p[1] - p[0]).normalized()
    out = side.cross(p[-1] - p[0]).normalized()
    up = out.cross(side)
    flat = [((q - p[0]).dot(side), (q - p[0]).dot(up)) for q in p]
    top = max(v for _, v in flat)
    rows = max(1, round(top / course))
    high = top / rows
    wide = high * across  # cells one width of the picture covers
    tile = wide / count if count else 1.2
    rng = random.Random(seed * 7919 + round(top * 100))
    first = rng.randrange(rows_in)
    start = rng.randrange(count) / count if count else rng.random()
    kept = b.tint
    saved = b.tint if isinstance(b.tint, tuple) else (b.tint,) * 3

    def reach(v):
        found = []
        for (u0, v0), (u1, v1) in zip(flat, flat[1:] + flat[:1]):
            if abs(v1 - v0) < 1e-6:
                if abs(v - v0) < 1e-4:
                    found += [u0, u1]
            elif min(v0, v1) - 1e-6 <= v <= max(v0, v1) + 1e-6:
                found.append(u0 + (u1 - u0) * (v - v0) / (v1 - v0))
        return (min(found), max(found)) if found else (0, 0)

    def at(u, v, lift):
        return p[0] + side * u + up * v + out * lift

    for row in range(rows):
        v0, v1 = high * row, high * (row + 1)
        (a0, c0), (a1, c1) = reach(v0 + 1e-5), reach(v1 - 1e-5)
        j = (first + row) % rows_in
        shift = start + (rng.randrange(count) / count if count else 0)  # whole tiles, so the joints stay staggered
        band = (j / rows_in, (j + 1) / rows_in)
        lift = thick * rng.uniform(0.9, 1.15)
        # Cut at tile joints into lengths of about a cell and a half, so that tones can change along the course.
        inner_low, inner_high = max(a0, a1), min(c0, c1)
        step = tile * max(1, round(1.5 / tile))
        cuts = [min(a0, a1)]
        x = math.floor(inner_low / step) * step + step
        while x < inner_high - 0.05:
            if x > inner_low + 0.05:
                cuts.append(x)
            x += step
        cuts.append(max(c0, c1))
        for x0, x1 in zip(cuts, cuts[1:]):
            l0, r0, l1, r1 = max(x0, a0), min(x1, c0), max(x0, a1), min(x1, c1)
            if r0 - l0 < 0.01 and r1 - l1 < 0.01:
                continue
            r0, r1 = max(l0, r0), max(l1, r1)
            # Broad changes of age over the roof, darker patches where soot and lichen sit.
            soot = noise.noise(Vector((x0 * 0.3, v0 * 0.4, seed * 3.7)))
            tone = rng.uniform(0.94, 1.04) * (0.94 + 0.16 * soot) * (0.80 if soot > 0.3 else 1.0)
            b.tint = tuple(t * tone * k for t, k in zip(saved, (1, rng.uniform(0.97, 1.02), rng.uniform(0.95, 1.03))))

            def uv(u, v):
                return ((u / wide) + shift, band[0] + (band[1] - band[0]) * min(1, max(0, (v - v0) / high)))

            spots = [(l0, v0, lift), (r0, v0, lift), (r1, v1, 0.01), (l1, v1, 0.01)]
            if r1 - l1 < 0.01:
                spots = spots[:3]
            elif r0 - l0 < 0.01:
                spots = [spots[0], spots[2], spots[3]]
            b.face(mat, [at(*q) for q in spots], [uv(q[0], q[1]) for q in spots])
            if r0 - l0 >= 0.01:  # the lower edge of the course, in its own shadow
                b.tint = tuple(0.5 * t for t in b.tint)
                b.face(mat, [at(l0, v0, -0.02), at(r0, v0, -0.02), at(r0, v0, lift), at(l0, v0, lift)],
                       [uv(l0, v0), uv(r0, v0), (r0 / wide + shift, band[0] + 0.04 / rows_in), (l0 / wide + shift, band[0] + 0.04 / rows_in)])
    b.tint = kept
    if under:
        b.face(under, [q - out * 0.1 for q in reversed(p)])
        # A board along the eave, as thick as the tiles and the boarding under them.
        a, c = reach(1e-5)
        b.face(under, [at(a, 0, -0.16), at(c, 0, -0.16), at(c, 0, -0.02), at(a, 0, -0.02)])


def tile_by_tile(b, mat, corners, width=TILE, course=0.42, thick=0.07, seed=1, under="timber"):
    """Small flat tiles in staggered courses; every tile is its own, so no two look the same."""
    p = [Vector(c) for c in corners]
    across = (p[1] - p[0]).normalized()
    out = across.cross(p[-1] - p[0]).normalized()
    up = out.cross(across)
    flat = [((q - p[0]).dot(across), (q - p[0]).dot(up)) for q in p]
    top = max(v for _, v in flat)
    rows = max(1, round(top / course))
    rng = random.Random(seed * 7919 + round(top * 100))

    def reach(v):
        """From where to where the slope runs at the height v."""
        found = []
        for (u0, v0), (u1, v1) in zip(flat, flat[1:] + flat[:1]):
            if abs(v1 - v0) < 1e-6:
                if abs(v - v0) < 1e-4:
                    found += [u0, u1]
            elif min(v0, v1) - 1e-6 <= v <= max(v0, v1) + 1e-6:
                found.append(u0 + (u1 - u0) * (v - v0) / (v1 - v0))
        return (min(found), max(found)) if found else (0, 0)

    def at(u, v, lift):
        return p[0] + across * u + up * v + out * lift

    for row in range(rows):
        v0, v1 = top * row / rows, top * (row + 1) / rows
        (a0, c0), (a1, c1) = reach(v0 + 1e-5), reach(v1 - 1e-5)
        low, high = min(a0, a1), max(c0, c1)
        n = max(1, round((high - low) / width))
        step = (high - low) / n
        old = 0.94 + 0.06 * math.sin(row * 1.7 + seed)
        for i in range(-1, n + 1):
            x0 = low + (i + 0.5 * (row % 2)) * step
            x1 = x0 + step
            l0, r0, l1, r1 = max(x0, a0), min(x1, c0), max(x0, a1), min(x1, c1)
            if r0 - l0 < 0.02 and r1 - l1 < 0.02:
                continue
            r0, r1 = max(l0, r0), max(l1, r1)
            lift, drop = thick * rng.uniform(0.85, 1.35), rng.uniform(0, 0.035)
            tone = old * rng.choice((0.66, 0.78, 0.86, 0.92, 0.98, 1.05, 1.14))
            soot = noise.noise(Vector((x0 * 0.75, v0 * 0.95, seed * 3.7))) + 0.22 * noise.noise(Vector((x0 * 3.1, v0 * 3.3, seed)))
            if soot > 0.30:  # patches of blackened tiles
                tone *= 0.30 if soot > 0.36 else 0.5
            b.tint = (tone, tone * rng.uniform(0.90, 1.04), tone * rng.uniform(0.82, 1.06))
            foot = [at(l0, v0 - drop, lift), at(r0, v0 - drop, lift)]
            uv = [(q[0] / 2 + i * 0.37 + row * 0.21, q[1] / 2 + row * 0.13) for q in ((l0, v0), (r0, v0), (r1, v1), (l1, v1))]
            if r0 - l0 < 0.02:
                b.face(mat, [foot[0], at(r1, v1, 0.01), at(l1, v1, 0.01)], [uv[0], uv[2], uv[3]])
                continue
            if r1 - l1 < 0.02:
                b.face(mat, [*foot, at(r1, v1, 0.01)], uv[:3])
            else:
                b.face(mat, [*foot, at(r1, v1, 0.01), at(l1, v1, 0.01)], uv)
            b.tint = tuple(0.55 * t for t in b.tint)
            b.face(mat, [at(l0, v0 - drop, -0.02), at(r0, v0 - drop, -0.02), foot[1], foot[0]])
    b.tint = 1.0
    if under:
        b.face(under, [q - out * 0.1 for q in reversed(p)])


def ridge(b, mat, a, c, size=0.24):
    """Round ridge tiles in a row from a to c, also for hips."""
    a, c = Vector(a), Vector(c)
    n = max(1, round((c - a).length / 0.8))
    shape = [(-size, -size * 0.55, 0), (-size * 0.72, size * 0.35, 0.1), (0, size * 0.75, 0.2), (size * 0.72, size * 0.35, 0.3),
             (size, -size * 0.55, 0.4)]
    for i in range(n):
        b.tint = random.Random(i * 31 + n).uniform(0.75, 1.1)
        p, q = a.lerp(c, i / n), a.lerp(c, (i + 1) / n)
        b.sweep(mat, [p + Vector((0, 0, 0.03)), q], shape)
    b.tint = 1.0


def roof(b, x0, x1, profile, mat="roof_brown", seed=1, barge="timber", top=True, under="timber"):
    """A roof along x. profile: (y, z) from the south eave over the top to the north eave.

    Two slopes make a gable roof, more make a gambrel or a curved one.
    barge: the board along the open edges (None leaves it out).
    """
    for i, ((y0, z0), (y1, z1)) in enumerate(zip(profile, profile[1:])):
        if z1 >= z0:
            corners = [(x0, y0, z0), (x1, y0, z0), (x1, y1, z1), (x0, y1, z1)]
        else:
            corners = [(x1, y1, z1), (x0, y1, z1), (x0, y0, z0), (x1, y0, z0)]
        tiles(b, mat, corners, seed=seed * 10 + i, under=under)
        if barge:
            for x in (x0, x1):
                b.beam(barge, (x, y0, z0 - 0.1), (x, y1, z1 - 0.1), 0.16, 0.34)
    if top:
        y, z = max(profile, key=lambda q: q[1])
        ridge(b, mat, (x0 - 0.05, y, z + 0.08), (x1 + 0.05, y, z + 0.08))


def gable_roof(b, w, d, z, rise, over=0.5, mat="roof_brown", seed=1, **more):
    """Over walls w by d whose tops are at z, the ridge along x at z + rise; the eaves hang `over` cells out."""
    drop = rise * over / (d / 2)
    roof(b, -w / 2 - over, w / 2 + over, [(-d / 2 - over, z - drop), (0, z + rise), (d / 2 + over, z - drop)], mat, seed, **more)


def hip_roof(b, w, d, z, rise, over=0.5, inset=None, mat="roof_brown", seed=1):
    """Four slopes; inset: how far the ridge ends lie inside (d/2 + over by default, w == d makes a pyramid)."""
    x, y = w / 2 + over, d / 2 + over
    inset = min(x, y if inset is None else inset)
    z0, z1, r = z - rise * over / (d / 2), z + rise, x - inset
    a, c, e, f, g, h = (-x, -y, z0), (x, -y, z0), (x, y, z0), (-x, y, z0), (-r, 0, z1), (r, 0, z1)
    for i, corners in enumerate(([a, c, h, g], [c, e, h], [e, f, g, h], [f, a, g])):
        tiles(b, mat, corners if r > 0.01 or len(corners) == 3 else corners[:3], seed=seed * 10 + i)
    for p, q in ((a, g), (c, h), (e, h), (f, g)):
        ridge(b, mat, p, q, 0.2)
    if r > 0.01:
        ridge(b, mat, g, h)


def round_roof(b, sides, profile, mat="roof_brown", x=0, y=0, start=None, hips=True, seed=1, width=TILE, course=0.42):
    """A spire, cone or dome over a regular polygon. profile: (radius, z) from the eave up.

    start: the angle of the first corner in degrees; a face looks south by default.
    """
    start = -90 - 180 / sides if start is None else start

    def corner(i, r, z):
        a = math.radians(start + 360 * i / sides)
        return (x + r * math.cos(a), y + r * math.sin(a), z)

    for j, ((r0, z0), (r1, z1)) in enumerate(zip(profile, profile[1:])):
        for i in range(sides):
            low, high = [corner(i, r0, z0), corner(i + 1, r0, z0)], [corner(i + 1, r1, z1), corner(i, r1, z1)]
            tiles(b, mat, low + (high if r1 > 0.02 else high[:1]), width, course, seed=seed * 100 + j * 10 + i,
                  under="timber" if j == 0 else None)
            if hips:
                ridge(b, mat, corner(i, r0, z0), corner(i, r1, z1), 0.13)


def chimney(b, x, y, z0, z1, w=1.2, d=1.2, mat="cream_brick"):
    """A stack with a collar and a pot's dark mouth."""
    b.box(mat, (x - w / 2, y - d / 2, z0), (x + w / 2, y + d / 2, z1 - 0.25), top=False)
    b.box("carved", (x - w / 2 - 0.12, y - d / 2 - 0.12, z1 - 0.3), (x + w / 2 + 0.12, y + d / 2 + 0.12, z1), bottom=True)
    b.box("dark", (x - w * 0.28, y - d * 0.28, z1 - 0.05), (x + w * 0.28, y + d * 0.28, z1 + 0.02))


def dormer(b, x, y, z, w, h, deep, rise=None, glass="lattice_glass", mat="roof_brown"):
    """A small gabled window on a south slope: its front at y, from z up; `deep` runs back into the roof."""
    rise = rise or w * 0.6
    with b.within(Matrix.Translation((x, y, 0))):
        framed(b, -w / 2, w / 2, z, z + h, [("w", 1)], wall="lime_wall", glass=glass, size=0.16)
        for s in (-1, 1):
            side = [(s * w / 2, 0, z), (s * w / 2, deep, z), (s * w / 2, deep, z + h), (s * w / 2, 0, z + h)]
            b.face("lime_wall", side if s > 0 else side[::-1])
        gable(b, w, z + h, [(-w / 2, 0), (0, rise), (w / 2, 0)], "lime_wall", posts=False)
        with b.within(turn(90)):
            o = 0.22
            drop = rise * o / (w / 2)
            roof(b, -o, deep, [(-w / 2 - o, z + h - drop), (0, z + h + rise), (w / 2 + o, z + h - drop)], mat, seed=round(x * 7) + 3)


# --- walls ----------------------------------------------------------------

def holed(b, mat, x0, x1, z0, z1, holes=(), deep=0.35, jamb=None, back="dark"):
    """A wall with openings through its skin. holes: (from x, to x, sill, head[, arched]); none above another.

    Each opening is `deep` cells into the wall and closed by `back` there (None leaves it open).
    An arched head rises half the opening's width below `head`.
    """
    at = x0
    for hole in sorted(holes):
        a, c, low, high = hole[:4]
        arched = len(hole) > 4 and hole[4]
        if a > at + 1e-4:
            b.face(mat, [(at, 0, z0), (a, 0, z0), (a, 0, z1), (at, 0, z1)])
        if low > z0 + 1e-4:
            b.face(mat, [(a, 0, z0), (c, 0, z0), (c, 0, low), (a, 0, low)])
        head = head_line(a, c, high, arched)
        for (p, pz), (q, qz) in zip(head, head[1:]):
            if z1 > min(pz, qz) + 1e-4:
                b.face(mat, [(p, 0, pz), (q, 0, qz), (q, 0, z1), (p, 0, z1)])
        rim = [(a, low), *head, (c, low)]
        for (p, pz), (q, qz) in zip(rim, rim[1:] + rim[:1]):
            b.face(jamb or mat, [(p, 0, pz), (p, deep, pz), (q, deep, qz), (q, 0, qz)])
        if back:
            b.face(back, [(p, deep, pz) for p, pz in reversed(rim)])
        at = c
    if x1 > at + 1e-4:
        b.face(mat, [(at, 0, z0), (x1, 0, z0), (x1, 0, z1), (at, 0, z1)])


def head_line(a, c, high, arched, n=10, pointed=False):
    """The top edge of an opening from its left to its right side."""
    if not arched:
        return [(a, high), (c, high)]
    r, m = (c - a) / 2, (a + c) / 2
    if arched == "pointed":  # a gothic head: two arcs that meet
        rise, big = r * 1.6, None
        big = (r * r + rise * rise) / (2 * r)
        half = []
        for i in range(n // 2 + 1):
            z = rise * i / (n // 2)
            half.append((r - big + math.sqrt(max(0, big * big - z * z)), high - rise + z))
        return [(m - x, z) for x, z in half] + [(m + x, z) for x, z in reversed(half[:-1])]
    return [(m - r * math.cos(math.pi * i / n), high - r + r * math.sin(math.pi * i / n)) for i in range(n + 1)]


def window(b, a, c, low, high, arched=False, glass="lattice_glass", frame="timber", y=0.0, deep=0.16, bars=None, sill=True,
           shutters=None, thick=0.13):
    """Glass in a frame, for an opening that holed() cut, or on the wall if y is in front of it (-0.05)."""
    head = head_line(a, c, high, arched)
    rim = [(a, low), *head, (c, low)]
    face = [(p, y + deep, pz) for p, pz in reversed(rim)]
    b.face(glass, face, [(p - a, pz - low) for p, _, pz in face])
    line = [Vector((p, y - 0.02, pz)) for p, pz in rim]
    for p, q in zip(line, line[1:]):
        b.beam(frame, p, q, thick * 1.9, thick) if abs(p.x - q.x) < 1e-4 else b.beam(frame, p, q, 0.2, thick)
    if sill:
        b.box(frame if frame != "timber" else "carved", (a - 0.14, y - 0.2, low - 0.12), (c + 0.14, y + deep, low + 0.02), bottom=True)
    n = bars if bars is not None else max(0, round((c - a) / 0.75) - 1)
    for i in range(n):
        x = a + (c - a) * (i + 1) / (n + 1)
        top = min(z for p, z in head if abs(p - x) < (c - a) / 3 + 0.01) if arched else high
        b.box(frame, (x - 0.045, y + deep - 0.07, low), (x + 0.045, y + deep + 0.01, top), top=False)
    if high - low > 1.3:
        z = low + (high - low) * 0.6
        b.box(frame, (a, y + deep - 0.07, z - 0.045), (c, y + deep + 0.01, z + 0.045), bottom=True)
    if shutters:
        leaf = (c - a) * 0.48
        for s, at in ((-1, a), (1, c)):
            p, q = sorted((at + s * 0.1, at + s * (0.1 + leaf)))
            b.box(shutters, (p, y - 0.09, low), (q, y - 0.02, high - (0.0 if not arched else (c - a) / 2)), bottom=True)
            for z in (low + 0.12, (low + high) / 2, high - 0.2 - (0 if not arched else (c - a) / 2)):
                b.box("iron", (p, y - 0.11, z - 0.03), (q, y - 0.08, z + 0.03), bottom=True)


def framed(b, x0, x1, z0, z1, bays, wall="cream_brick", glass="lattice_glass", size=0.26, shutters=None, deep=0.8, sill=0.9,
           head=0.35, arched=False, ends=True, mid=False, frame="white_wood"):
    """One storey of timber frame between heights z0 and z1.

    bays: (what, width) from left to right; the widths are shares. what is any of
      ""   bare wall         "/" "\\"  a brace      "x"  crossed braces      "v" "^"  a pair of braces
      "///"  that many parallel braces at 45 degrees (also "\\\\\\\\")
      "w"  a window          "W"  a wide window that fills the bay           "d"  an open dark doorway
      "D"  an arched doorway  "."  no post on the right
    sill, head: window heights above z0 and below z1. mid: a rail at half height.
    """
    total = sum(width for _, width in bays)
    holes, at = [], x0
    places = []
    for what, width in bays:
        end = at + (x1 - x0) * width / total
        places.append((what, at, end))
        m, wide = (at + end) / 2, end - at
        if "W" in what:
            holes.append((at + size * 0.6, end - size * 0.6, z0 + sill, z1 - head, arched))
        elif "w" in what:
            half = min(wide * 0.30, 0.95)
            holes.append((m - half, m + half, z0 + sill, z1 - head, arched))
        elif "d" in what or "D" in what:
            half = min(wide / 2 - size * 0.5, 1.6)
            holes.append((m - half, m + half, z0, min(z1 - 0.2, z0 + 3.9), "D" in what))
        at = end
    glazed = [h for h in holes if h[2] > z0 + 0.01]
    doors = [h for h in holes if h[2] <= z0 + 0.01]
    # Doors go deeper than windows, so each opening gets its own stretch of wall.
    cuts = sorted([(h, deep) for h in doors] + [(h, 0.2) for h in glazed])
    at = x0
    for i, (h, into) in enumerate(cuts):
        end = (h[1] + cuts[i + 1][0][0]) / 2 if i + 1 < len(cuts) else x1
        holed(b, wall, at, end, z0, z1, [h], into, "timber")
        at = end
    if not cuts:
        holed(b, wall, x0, x1, z0, z1)
    for h in glazed:
        window(b, *h, glass=glass, shutters=shutters, deep=0.16, frame=frame)
    for a, c, low, high, arch_ in doors:
        line = [Vector((p, -0.08, z)) for p, z in [(a, low), *head_line(a, c, high, arch_), (c, low)]]
        for p, q in zip(line, line[1:]):
            b.beam("timber", p, q, 0.3, 0.24)
        b.box("carved", (a - 0.1, -0.25, low - 0.5), (c + 0.1, deep, low + 0.06))
    front, half = -0.1, size / 2

    def bar(p, q, width=size, out=front):
        b.beam("timber", (p[0], out + 0.06, p[1]), (q[0], out + 0.06, q[1]), 0.18, width)

    def post(x):
        b.box("timber", (x - half, front - 0.02, z0), (x + half, 0.06, z1), top=False, grain="turn")

    for z in (z0 + half, z1 - half):  # sill and plate, broken by the doors
        at = x0
        for a, c, low, high, _ in doors if z < z0 + 1 else []:
            if a > at:
                b.box("timber", (at, front, z - half), (a, 0.05, z + half), bottom=True)
            at = c
        b.box("timber", (at, front, z - half), (x1, 0.05, z + half), bottom=True)
    if ends:
        post(x0 + half)
        post(x1 - half)
    for i, (what, a, c) in enumerate(places):
        if i + 1 < len(places) and "." not in what:
            post(c)
        low, high = z0 + size, z1 - size
        a, c = a + half, c - half
        m = (a + c) / 2
        if "x" in what:
            bar((a, low), (c, high)), bar((a, high), (c, low), out=front + 0.01)
        for mark, flip in (("/", False), ("\\", True)):
            n = what.count(mark)
            for k in range(n if n > 1 else 0):  # parallel braces, cut off by the frame
                wide, tall = c - a, high - low
                at0 = (k + 0.5) / n * (wide + tall) - tall  # where this one would meet the sill
                p0 = (max(0, at0), max(0, -at0))
                p1 = (min(wide, at0 + tall), min(tall, wide - at0))
                p, q = ((a + x, low + z) if not flip else (c - x, low + z) for x, z in (p0, p1))
                bar(p, q, size * 0.8)
            if n == 1:
                bar(*(((a, low), (c, high)) if not flip else ((a, high), (c, low))))
        if "v" in what:
            bar((a, high), (m, low)), bar((c, high), (m, low))
        if "^" in what:
            bar((a, low), (m, high)), bar((c, low), (m, high))
        if mid and not any(k in what for k in "wWdD"):
            b.box("timber", (a, front + 0.02, (low + high) / 2 - half * 0.8), (c, 0.05, (low + high) / 2 + half * 0.8), bottom=True)


def gable(b, w, z, outline, wall="cream_brick", posts=True, size=0.24, window_=None, glass="lattice_glass", arched=False):
    """The wall under an open roof end, facing -y. outline: (x, height above z) from left to right over the top.

    posts: a post in the middle, a collar and two braces. window_: (from x, to x, low, high) above z.
    """
    b.face(wall, [(x, 0, z + h) for x, h in [(outline[0][0], 0), *outline, (outline[-1][0], 0)][::-1]][::-1]
           if outline[0][1] > 0 else [(x, 0, z + h) for x, h in reversed(outline)])
    for (p, ph), (q, qh) in zip(outline, outline[1:]):
        b.beam("timber", (p, -0.05, z + ph), (q, -0.05, z + qh), 0.2, size)
    peak = max(outline, key=lambda q: q[1])
    left, right = outline[0][0], outline[-1][0]
    b.beam("timber", (left, -0.06, z + size / 2), (right, -0.06, z + size / 2), 0.2, size)
    if window_:
        a, c, low, high = window_
        window(b, a, c, z + low, z + high, arched, glass, "white_wood", y=-0.14, deep=0.1)
    if posts:
        h = peak[1]
        b.beam("timber", (peak[0], -0.05, z + (window_[3] if window_ else 0)), (peak[0], -0.05, z + h), 0.2, size)
        for s in (-1, 1):
            b.beam("timber", (peak[0] + s * w * 0.14, -0.04, z + size), (peak[0] + s * w * 0.30, -0.04, z + h * 0.40), 0.16, size * 0.85)


# --- stone ----------------------------------------------------------------

def stone_band(b, w, d, z, out=0.15, high=0.3, mat="carved"):
    """A string course round a rectangular body."""
    b.box(mat, (-w / 2 - out, -d / 2 - out, z), (w / 2 + out, d / 2 + out, z + high), bottom=True)


def corbels(b, a, c, z, mat="carved", gap=0.8, out=0.45, high=0.6):
    """Little brackets in a row under a parapet that stands out; from a to c (x, y), the wall on their left."""
    a, c = Vector((*a, z)), Vector((*c, z))
    n = max(1, round((c - a).length / gap))
    angle = math.degrees(math.atan2(c.y - a.y, c.x - a.x))
    for i in range(n):
        p = a.lerp(c, (i + 0.5) / n)
        with b.within(turn(angle, p.x, p.y, p.z)):
            w = gap * 0.24
            b.box(mat, (-w, -out, high * 0.5), (w, 0.02, high), bottom=True, top=False)
            b.box(mat, (-w, -out * 0.55, 0), (w, 0.02, high * 0.5), bottom=True, top=False)


def battlement(b, a, c, z, mat="castle_stone", thick=0.5, low=0.7, high=1.5, tooth=1.2, gap=0.8):
    """A parapet with merlons from a to c (x, y); the outside is on the right."""
    a, c = Vector((*a, z)), Vector((*c, z))
    long = (c - a).length
    n = max(1, round((long + gap) / (tooth + gap)))
    with b.within(turn(math.degrees(math.atan2(c.y - a.y, c.x - a.x)), a.x, a.y, z)):
        b.box(mat, (0, 0, 0), (long, thick, low))
        k = long / (n * (tooth + gap) - gap)
        for i in range(n):
            x = i * (tooth + gap) * k
            b.box(mat, (x, 0, low), (x + tooth * k, thick, high), top=False)
            b.box("carved", (x - 0.06, -0.06, high), (x + tooth * k + 0.06, thick + 0.06, high + 0.14), bottom=True)


def ring(sides, radius, start=None, x=0, y=0):
    """The corners of a regular polygon, counter-clockwise; a face looks south by default."""
    start = -90 - 180 / sides if start is None else start
    return [(x + radius * math.cos(math.radians(start + 360 * i / sides)), y + radius * math.sin(math.radians(start + 360 * i / sides)))
            for i in range(sides)]


def drum(b, mat, sides, profile, x=0, y=0, start=None, cap=True):
    """A polygonal tower body with flat faces. profile: (radius, z) upwards; the picture runs round without a break."""
    size = builder.MATERIALS.get(mat, (1, 1))[0]
    for (r0, z0), (r1, z1) in zip(profile, profile[1:]):
        low, high = ring(sides, r0, start, x, y), ring(sides, r1, start, x, y)
        side = 2 * max(r0, r1) * math.sin(math.pi / sides) / size
        for i in range(sides):
            j = (i + 1) % sides
            rise = math.hypot(r1 - r0, z1 - z0) / size
            v = z0 / size
            b.face(mat, [(*low[i], z0), (*low[j], z0), (*high[j], z1), (*high[i], z1)],
                   [(i * side, v), ((i + 1) * side, v), ((i + 1) * side, v + rise), (i * side, v + rise)])
    if cap:
        r, z = profile[-1]
        b.face(mat, [(*q, z) for q in ring(sides, r, start, x, y)])


def on_drum(b, sides, radius, i, draw, x=0, y=0, start=None):
    """Runs draw(width) in the frame of face i of a drum; face 0 looks south, then counter-clockwise."""
    start = -90 - 180 / sides if start is None else start
    with b.within(turn(start + 90 + (i + 0.5) * 360 / sides, x, y) @ Matrix.Translation((0, -radius * math.cos(math.pi / sides), 0))):
        draw(2 * radius * math.sin(math.pi / sides))


def iron_lamp(b, x, y, z, size=0.5):
    """A glazed lantern that stands on (x, y, z) and burns at night."""
    s = size
    b.box("iron", (x - s * 0.3, y - s * 0.3, z), (x + s * 0.3, y + s * 0.3, z + s * 0.12))
    b.lathe("lattice_glass", [(s * 0.26, z + s * 0.12), (s * 0.40, z + s)], 6, x, y, False)
    b.box("flame", (x - s * 0.09, y - s * 0.09, z + s * 0.2), (x + s * 0.09, y + s * 0.09, z + s * 0.6))
    b.lathe("iron", [(s * 0.5, z + s), (s * 0.12, z + s * 1.4), (0, z + s * 1.65)], 6, x, y, False)
