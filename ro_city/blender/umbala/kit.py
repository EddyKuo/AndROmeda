"""Umbala's parts: boards laid one by one, log posts, and rope (grade_umbala.py makes the pictures).

Units are walk cells, x east, y north, z up, as builder.py. A floor keeps the original's top and outline exactly: the
server's cells stand on them, and a board that reaches a few centimetres further blocks cells that were free.
"""
import math
import random

from mathutils import Vector

import builder

# Cells one repeat of the picture covers, and roughness.
builder.MATERIALS.update({"um_planks": (3.0, 0.9), "um_boards": (3.0, 0.9), "um_pole": (2.0, 0.9), "um_post": (1.5, 0.9),
                          "um_bark": (3.0, 1.0), "um_thatch": (2.5, 1.0), "um_rope": (0.6, 1.0), "um_under": (3.0, 1.0)})
builder.PLAIN["um_vine"] = ((0.06, 0.16, 0.035), 0.8, 0)
builder.ALIAS["um_under"] = ("um_planks", (0.42, 0.40, 0.34))  # the dark boards under the gaps
BOARD_STRIPS = 7  # the boards across um_planks' picture (deck: old_planks_02)


def board(b, mat, corners, z0, z1, rng, strips=BOARD_STRIPS, along=0):
    """One board: four corners (x, y) counter-clockwise seen from above, from z0 to z1. The top shows one board of the
    picture, its grain along the edge corners[along] -> corners[along + 1], at a place of its own along the grain."""
    c = [Vector((x, y, 0)) for x, y in corners]
    size = builder.MATERIALS[mat][0]
    start, end = c[along], c[(along + 1) % 4]
    grain = (end - start).normalized()
    across = Vector((-grain.y, grain.x, 0))
    k = rng.randrange(strips)
    shift = rng.uniform(0, 4)
    u0, u1 = (k + 0.08) / strips, (k + 0.92) / strips
    width = max(1e-3, max((p - start).dot(across) for p in c) - min((p - start).dot(across) for p in c))
    low = min((p - start).dot(across) for p in c)

    def uv(p):
        return (u0 + (u1 - u0) * ((p - start).dot(across) - low) / width, shift + (p - start).dot(grain) / size)
    top = [Vector((p.x, p.y, z1)) for p in c]
    b.face(mat, [t[:] for t in top], [uv(p) for p in c])
    for i in range(4):
        p, q = c[i], c[(i + 1) % 4]
        if (q - p).length < 1e-4:
            continue
        run = (q - p).length / size
        b.face(mat, [(p.x, p.y, z0), (q.x, q.y, z0), (q.x, q.y, z1), (p.x, p.y, z1)],
               [(shift, 0), (shift + run, 0), (shift + run, (z1 - z0) / size), (shift, (z1 - z0) / size)])


def boards(b, x0, x1, y0, y1, top, thick, width, seed, mat="um_planks", gap=0.025, under=True, along_y=False):
    """A floor of boards running along x from x0 to x1 (along y with along_y), laid one after another across; under
    the gaps a dark floor. Nothing reaches past the rectangle or above top."""
    rng = random.Random(seed)
    if along_y:
        if under:
            under_floor(b, x0, x1, y0, y1, top)
        n = max(1, round((x1 - x0) / width))
        step = (x1 - x0) / n
        for i in range(n):
            a, c = x0 + i * step + gap / 2, x0 + (i + 1) * step - gap / 2
            tone = rng.uniform(0.8, 1.05)
            b.tint = (tone * 0.9, tone, tone * 0.78) if rng.random() < 0.25 else (tone, tone * rng.uniform(0.96, 1.0), tone * rng.uniform(0.9, 1.0))
            e0, e1 = y0 + rng.uniform(0, 0.04), y1 - rng.uniform(0, 0.04)
            twist = rng.uniform(-0.015, 0.015)
            board(b, mat, [(c, e0), (c + twist, e1), (a + twist, e1), (a, e0)], top - thick, top - rng.uniform(0, 0.008), rng)
        b.tint = 1.0
        return
    if under:
        under_floor(b, x0, x1, y0, y1, top)
    n = max(1, round((y1 - y0) / width))
    step = (y1 - y0) / n
    for i in range(n):
        a, c = y0 + i * step + gap / 2, y0 + (i + 1) * step - gap / 2
        sink = rng.uniform(0, 0.008)                       # some boards a little lower, worn or warped
        twist = rng.uniform(-0.015, 0.015)
        tone = rng.uniform(0.8, 1.05)
        green = rng.random() < 0.25
        b.tint = (tone * 0.9, tone, tone * 0.78) if green else (tone, tone * rng.uniform(0.96, 1.0), tone * rng.uniform(0.9, 1.0))
        e0, e1 = x0 + rng.uniform(0, 0.04), x1 - rng.uniform(0, 0.04)
        board(b, mat, [(e0, a), (e1, a + twist), (e1, c + twist), (e0, c)], top - thick, top - sink, rng)
    b.tint = 1.0


def under_floor(b, x0, x1, y0, y1, top):
    """One dark face just under the boards, seen through their gaps; flat, so that a ray along the floor never meets it
    and one down through a gap stops at once (check_city)."""
    b.tint = (0.42, 0.40, 0.34)
    z = top - 0.012
    b.face("um_planks", [(x0, y0, z), (x1, y0, z), (x1, y1, z), (x0, y1, z)])
    b.tint = 1.0


def tube(b, mat, path, radius, sides=5, ring_v=1.0):
    """A round rope or rod along a path of points."""
    shape = [(radius * math.cos(2 * math.pi * k / sides), radius * math.sin(2 * math.pi * k / sides), k / sides * ring_v)
             for k in range(sides + 1)]
    b.sweep(mat, [Vector(p) for p in path], shape, caps=False)


def hanging(a, b_, sag, steps=6):
    """Points of a rope hung from a to b_, sagging by sag in the middle."""
    a, b_ = Vector(a), Vector(b_)
    return [a.lerp(b_, t) - Vector((0, 0, sag * 4 * t * (1 - t))) for t in (i / steps for i in range(steps + 1))]


def knot(b, at, radius):
    """A small lump of rope where ropes meet."""
    x, y, z = at
    b.lathe("um_rope", [(0, z - radius), (radius * 0.8, z - radius * 0.6), (radius, z), (radius * 0.8, z + radius * 0.6),
                        (0, z + radius)], n=6, x=x, y=y, caps=False)


def log(b, x, y, z0, z1, radius, sides=8, mat="um_pole", taper=0.9, cap=True, seed=0):
    """An upright log post, a little thinner at the top, with a rounded cut end."""
    r1 = radius * taper
    profile = [(radius, z0), (radius * 0.97, z0 + (z1 - z0) * 0.5), (r1, z1 - r1 * 0.35)]
    if cap:
        profile += [(r1 * 0.75, z1 - r1 * 0.08), (0, z1)]
    b.lathe(mat, profile, n=sides, x=x, y=y, caps=False, start=seed * 0.7)


def lashing(b, x, y, z, radius, turns=3, rope=0.035):
    """Turns of rope round a post at height z; reaches radius + rope at most."""
    r = radius
    for k in range(turns):
        zk = z + (k - (turns - 1) / 2) * rope * 1.9
        b.lathe("um_rope", [(r, zk - rope), (r + rope * 0.7, zk - rope * 0.6), (r + rope, zk),
                            (r + rope * 0.7, zk + rope * 0.6), (r, zk + rope)], n=8, x=x, y=y, caps=False)
