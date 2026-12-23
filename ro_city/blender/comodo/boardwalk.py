"""The boardwalks over the shallow water and the piles beside them.

해변가_나무판1 is a square of decking 8 by 8 with its top at 0.46; 해변가_나무판2 a ten-cell landing with two corners
cut off. The originals are one slab with planks drawn on it. Here each plank is laid on its own: boards half a cell
wide across the walk, joined end to end at staggered places, their edges worn round, a little gap between them and
each a little higher or lower than the next, with two nail heads at its ends; a dark floor under the gaps (so the
cells under them stay at the deck's height), joists along the open sides and a fascia board over them. The planks
are one board each of a photograph of old weathered decking (cmd_planks, grade_comodo.py), coloured like the
original's planks.

해변가_나무기둥1, the piles that stand in the water along the walks, are driftwood logs: a slightly crooked,
uneven turned trunk, its top cut and bleached, two turns of rope near its head, within the original's footprint.
"""
import math
import random

from mathutils import Vector

import builder

from . import stands_for

builder.MATERIALS.update({"cmd_planks": (4, 0.9), "cmd_pile": (2.5, 1)})
builder.PLAIN.setdefault("cmd_pile_end", ((0.40, 0.35, 0.28), 1, 0))
builder.PLAIN.setdefault("cmd_nail", ((0.06, 0.05, 0.045), 0.6, 0.4))
builder.PLAIN.setdefault("cmd_under", ((0.025, 0.02, 0.016), 1, 0))
builder.PLAIN.setdefault("cmd_rope", ((0.33, 0.26, 0.16), 1, 0))
builder.BEVEL.update({"cmd_planks": 0.03})
builder.GRIME.update({"cmd_pile": 0.35})

TOP = 0.46        # the original decks' top
BOARD = 0.5       # width of a board
GAP = 0.05
THICK = 0.08
UNDER = TOP - 0.022  # the dark floor in the gaps, high: a cell's middle over a gap still finds the floor at the
# boards, and one just under the boards' top (a ray from 0.7 above the server's floor) passes as on the original


def _clip(polygon, a, b):
    """The part of a convex polygon (xy) on the left of the line a -> b."""
    out = []
    for p, q in zip(polygon, polygon[1:] + polygon[:1]):
        dp = (b[0] - a[0]) * (p[1] - a[1]) - (b[1] - a[1]) * (p[0] - a[0])
        dq = (b[0] - a[0]) * (q[1] - a[1]) - (b[1] - a[1]) * (q[0] - a[0])
        if dp >= 0:
            out.append(p)
        if (dp >= 0) != (dq >= 0):
            t = dp / (dp - dq)
            out.append((p[0] + (q[0] - p[0]) * t, p[1] + (q[1] - p[1]) * t))
    return out


def _within(rect, outline):
    for a, b in zip(outline, outline[1:] + outline[:1]):
        rect = _clip(rect, a, b)
        if len(rect) < 3:
            return []
    return rect


def _inset(polygon, w):
    """A convex polygon moved in by w on every side."""
    n = len(polygon)
    lines = []
    for i in range(n):
        a, b = Vector((*polygon[i], 0)), Vector((*polygon[(i + 1) % n], 0))
        d = (b - a).normalized()
        inward = Vector((-d.y, d.x, 0))
        lines.append((a + inward * w, d))
    out = []
    for i in range(n):
        (p1, d1), (p2, d2) = lines[i - 1], lines[i]
        det = d1.x * d2.y - d1.y * d2.x
        if abs(det) < 1e-6:
            out.append((p2.x, p2.y))
            continue
        t = ((p2.x - p1.x) * d2.y - (p2.y - p1.y) * d2.x) / det
        out.append((p1.x + d1.x * t, p1.y + d1.y * t))
    return out


def board(b, shape, top, u0, v0, scale):
    """One plank of outline `shape` (xy, counter-clockwise), its top at `top`, worn round on its upper edges.
    Its picture: the photograph's board at u0, read along v from v0 (cells / scale)."""
    w = 0.025
    inner = _inset(shape, w)
    low = top - THICK
    xs = [p[0] for p in shape]
    x0 = min(xs)

    def uv(p):
        return (u0 + (p[1] % BOARD) / BOARD * 0.11, v0 + (p[0] - x0) / scale)
    b.face("cmd_planks", [(x, y, top) for x, y in inner], [uv(p) for p in inner])
    n = len(shape)
    saved = b.tint
    for i in range(n):
        j = (i + 1) % n
        a, c, ai, ci = shape[i], shape[j], inner[i], inner[j]
        b.tint = tuple(t * 1.08 for t in saved) if isinstance(saved, tuple) else saved * 1.08
        b.face("cmd_planks", [(*a, top - w), (*c, top - w), (*ci, top), (*ai, top)], [uv(a), uv(c), uv(ci), uv(ai)])
        b.tint = saved
        side = [(*a, low), (*c, low), (*c, top - w), (*a, top - w)]
        b.face("cmd_planks", side, [uv(a), uv(c), (uv(c)[0] + 0.01, uv(c)[1]), (uv(a)[0] + 0.01, uv(a)[1])])


def nails(b, x, y0, y1, top):
    """Two nail heads across the board at x."""
    for y in (y0 + 0.13, y1 - 0.13):
        s = 0.035
        b.face("cmd_nail", [(x - s, y - s, top + 0.004), (x + s, y - s, top + 0.004), (x + s, y + s, top + 0.004), (x - s, y + s, top + 0.004)])


def deck(b, outline, sides, seed, joists):
    """Planks across the walk (along x) within the convex outline; fascia and joists along the sides listed
    (pairs of outline corners), an open end being where the next deck goes on."""
    rng = random.Random(seed)
    planked = outline
    ys = [p[1] for p in planked]
    xs = [p[0] for p in planked]
    # The joints between rows lie a quarter board off the deck's whole cells: decks stand on whole or half
    # cells, and a joint under a cell's middle lets the walk check (and a dropped coin) fall through.
    y = min(ys) - BOARD / 2
    while y < max(ys) - 0.05:
        # The first and last rows reach the open ends, where the next deck's boards go on without a gap.
        y0 = max(y, min(ys)) + (GAP / 2 if y > min(ys) else 0)
        y1 = min(y + BOARD, max(ys)) - (GAP / 2 if y + BOARD < max(ys) - 0.05 else 0)
        y += BOARD
        # One or two boards in each row, their joint wandering from row to row.
        cuts = [min(xs), max(xs)]
        if rng.random() < 0.7:
            cuts.insert(1, round(rng.uniform(min(xs) + 2.2, max(xs) - 2.2) - 0.25) + 0.25)  # off the cells' middles too
        for k in range(len(cuts) - 1):
            x0, x1 = cuts[k] + (GAP / 2 if k else 0), cuts[k + 1] - (GAP / 2 if k + 1 < len(cuts) - 1 else 0)
            shape = _within([(x0, y0), (x1, y0), (x1, y1), (x0, y1)], planked)
            if len(shape) < 3 or abs(sum(a[0] * c[1] - c[0] * a[1] for a, c in zip(shape, shape[1:] + shape[:1]))) < 0.05:
                continue
            top = TOP + rng.uniform(-0.015, 0.0)
            k_ = rng.uniform(0.74, 1.0)
            grey = rng.uniform(0.0, 0.12)  # some boards greyer, bleached by the sun
            b.tint = (k_ * (1 - grey), k_ * (1 - grey * 0.6), k_ * (1 + grey * 0.2))
            board(b, shape, top, rng.randrange(8) / 8 + 0.005, rng.uniform(0, 1), 4.0)
            b.tint = 1.0
            sx = [p[0] for p in shape]
            for x in (min(sx) + 0.15, max(sx) - 0.15):
                if rng.random() < 0.85:
                    nails(b, x, y0, y1, top)
    cx, cy = sum(xs) / len(xs), sum(ys) / len(ys)
    b.face("cmd_under", [(cx + (x - cx) * 1.01, cy + (y_ - cy) * 1.01, UNDER) for x, y_ in outline])
    for i, j in sides:
        a, c = Vector((*outline[i], 0)), Vector((*outline[j], 0))
        along = (c - a).normalized()
        inward = Vector((-along.y, along.x, 0))
        length = (c - a).length
        # The fascia: one board standing on its edge along the side, flush with the original's side.
        b.tint = rng.uniform(0.8, 0.92)
        p = [a + inward * 0.0, c + inward * 0.0, c + inward * 0.09, a + inward * 0.09]
        lo, hi = TOP - 0.34, TOP - 0.02
        b.face("cmd_planks", [(*p[0].xy, lo), (*p[1].xy, lo), (*p[1].xy, hi), (*p[0].xy, hi)],
               [(0.25, 0), (0.25, length / 4), (0.36, length / 4), (0.36, 0)])
        b.face("cmd_planks", [(*p[0].xy, hi), (*p[1].xy, hi), (*p[2].xy, hi), (*p[3].xy, hi)])
        b.tint = 0.7
        if joists:  # a joist under the boards, behind the fascia
            q = [a + inward * 0.12, c + inward * 0.12, c + inward * 0.32, a + inward * 0.32]
            b.face("cmd_planks", [(*q[0].xy, 0.0), (*q[1].xy, 0.0), (*q[1].xy, TOP - THICK), (*q[0].xy, TOP - THICK)],
                   [(0.5, 0), (0.5, length / 4), (0.61, length / 4), (0.61, 0)])
        b.tint = 1.0


@stands_for("해변가_나무판1")
def deck_square(b):
    deck(b, [(-4, -4), (4, -4), (4, 4), (-4, 4)], [(1, 2), (3, 0)], 1, True)


@stands_for("해변가_나무판2")
def deck_landing(b):
    outline = [(-5, -5), (-0.2, -5), (5, 0.2), (5, 5), (-3, 5), (-5, 3)]
    deck(b, outline, [(0, 1), (1, 2), (2, 3), (4, 5)], 2, True)


def pile(b):
    """A driftwood log, 7.6 high, within 0.5 by 0.4 of its middle."""
    rng = random.Random(f"pile/{getattr(b, 'variant', 0)}")
    height = 7.6
    sides, steps = 9, 7
    lean = Vector((rng.uniform(-0.02, 0.02), rng.uniform(-0.02, 0.02), 0))
    radius = [0.27, 0.28, 0.27, 0.27, 0.26, 0.26, 0.25, 0.25]
    for k in range(steps):
        z0, z1 = height * k / steps, height * (k + 1) / steps
        for i in range(sides):
            a0, a1 = 2 * math.pi * i / sides, 2 * math.pi * (i + 1) / sides

            def at(a, k_, z):
                bump = 1 + 0.06 * math.sin(a * 3 + k_ * 1.7 + b.variant_seed)
                r = radius[k_] * bump
                c = lean * (z / height) ** 2 * height
                return (c.x + r * math.cos(a) * 1.0, c.y + r * math.sin(a) * 0.85, z)
            pts = [at(a0, k, z0), at(a1, k, z0), at(a1, k + 1, z1), at(a0, k + 1, z1)]
            u0, u1 = i / sides, (i + 1) / sides
            b.face("cmd_pile", pts, [(u0, z0 / 2.5), (u1, z0 / 2.5), (u1, z1 / 2.5), (u0, z1 / 2.5)])
    # The cut, bleached top, a little slanted.
    c = lean * height
    tilt = rng.uniform(-0.08, 0.08)
    top = [(c.x + radius[-1] * math.cos(a) * (1 + 0.06 * math.sin(a * 3 + 7 * 1.7 + b.variant_seed)),
            c.y + radius[-1] * math.sin(a) * 0.85 * (1 + 0.06 * math.sin(a * 3 + 7 * 1.7 + b.variant_seed)),
            height + tilt * math.cos(a)) for a in (2 * math.pi * i / sides for i in range(sides))]
    b.face("cmd_pile_end", top, [(0.5 + 0.5 * math.cos(2 * math.pi * i / sides), 0.5 + 0.5 * math.sin(2 * math.pi * i / sides))
                                 for i in range(sides)])
    # Two turns of rope a little under the head.
    for z in (height - 0.9, height - 0.72):
        for i in range(sides):
            a0, a1 = 2 * math.pi * i / sides, 2 * math.pi * (i + 1) / sides
            r = radius[-2] + 0.035
            cz = lean * (z / height) ** 2 * height
            ring = []
            for a in (a0, a1):
                ring.append((cz.x + r * math.cos(a), cz.y + r * math.sin(a) * 0.87))
            b.face("cmd_rope", [(*ring[0], z - 0.07), (*ring[1], z - 0.07), (*ring[1], z + 0.07), (*ring[0], z + 0.07)])


def _pile(b):
    b.variant_seed = getattr(b, "variant", 0) * 2.1
    pile(b)


_pile.variants = 3
stands_for("해변가_나무기둥1")(_pile)


def right_way_up():
    """Some decks of the stairs are placed upside down (a negative height scale). The original slab, 0 to 0.455
    high, fills the same room either way; a deck with planks on top and joists below does not, so those are turned
    over within the slab's room: the planks come where the original's upper face is."""
    import bpy
    from mathutils import Matrix
    over = Matrix.Translation((0, 0, 0.455)) @ Matrix.Scale(-1, 4, (0, 0, 1))
    turned = 0
    for obj in bpy.context.scene.objects:
        name = obj.get("ro_source", "").split("/")[-1]
        if name in ("해변가_나무판1.rsm", "해변가_나무판2.rsm") and obj.matrix_world.col[2].z < 0:
            obj.matrix_world = obj.matrix_world @ over
            turned += 1
    print(f"BOARDWALK {turned} upside-down decks turned over", flush=True)
