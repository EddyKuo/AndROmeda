"""Walls, columns, bases, stairs, railings and what hangs on them."""
import math

from mathutils import Matrix, Vector

from builder import MATERIALS, turn

# style: timber, window leaves, frieze, what the wall stands on
STYLES = {
    "palace": ("red_wood", "lattice_red", "beam", "blocks"),
    "tower": ("red_wood", "lattice_steps", "beam", "grey_brick"),
    "shop": ("brown_wood", "lattice_brown_steps", "brown_wood", "grey_brick"),
    "house": ("brown_wood", "lattice_brown", "brown_wood", "grey_brick"),
}


def column(b, mat, x, y, z0, z1, radius, base=True):
    if base:
        b.lathe("stone", [(radius * 1.5, z0), (radius * 1.6, z0 + radius * 0.5), (radius * 1.15, z0 + radius * 0.9)], 12, x, y)
        z0 += radius * 0.9
    b.lathe(mat, [(radius, z0), (radius, (z0 + z1) / 2), (radius * 0.94, z1)], 12, x, y, False)


def platform(b, w, d, h, mat="blocks", top="paving", lip=0.25):
    """A stone base: coursed sides, a lip, a paved top."""
    hw, hd = w / 2, d / 2
    b.box(mat, (-hw, -hd, -1.2), (hw, hd, h - 0.28), top=False)
    b.box("stone", (-hw - lip, -hd - lip, h - 0.28), (hw + lip, hd + lip, h), bottom=True, top=False)
    b.face(top, [(-hw - lip, -hd - lip, h), (hw + lip, -hd - lip, h), (hw + lip, hd + lip, h), (-hw - lip, hd + lip, h)])


def prism(b, mat, outline, front, back, worn=0.05, both=False):
    """A shape in the x-z plane, solid from y = front to y = back; the edges of its front (or of both its faces)
    are cut off at 45 degrees, `worn` wide, and a little lighter."""
    if sum(ax * bz - bx * az for (ax, az), (bx, bz) in zip(outline, outline[1:] + outline[:1])) < 0:
        outline = outline[::-1]  # counter-clockwise seen from the south
    inner, n = [], len(outline)
    for i in range(n):
        p, q, r = (Vector(outline[k % n]) for k in (i - 1, i, i + 1))
        d, e = (q - p).normalized(), (r - q).normalized()
        d, e = Vector((-d.y, d.x)), Vector((-e.y, e.x))
        move = (d + e) / max(0.35, 1 + d.dot(e)) * worn
        inner.append((q.x + move.x, q.y + move.y))
    saved = b.tint
    b.face(mat, [(x, front, z) for x, z in inner])
    if both:
        b.face(mat, [(x, back, z) for x, z in reversed(inner)])
    end = back - worn if both else back
    for i in range(n):
        j = (i + 1) % n
        (ax, az), (bx, bz), (cx, cz), (dx, dz) = outline[i], outline[j], inner[i], inner[j]
        b.face(mat, [(ax, front + worn, az), (ax, end, az), (bx, end, bz), (bx, front + worn, bz)])
        b.tint = tuple(t * 1.1 for t in saved) if isinstance(saved, tuple) else saved * 1.1
        b.face(mat, [(cx, front, cz), (ax, front + worn, az), (bx, front + worn, bz), (dx, front, dz)])
        if both:
            b.face(mat, [(ax, end, az), (cx, back, cz), (dx, back, dz), (bx, end, bz)])
        b.tint = saved


def hewn(x0, x1, z0, z1, rng, cut=0.07):
    """The outline of a roughly squared stone that fills a rectangle."""
    a, c, d, e = (rng.uniform(0.5, 1.6) * cut for _ in range(4))
    f, g, h, i = (rng.uniform(0.5, 1.6) * cut for _ in range(4))
    return [(x0 + a, z0), (x1 - c, z0), (x1, z0 + f), (x1, z1 - g), (x1 - d, z1), (x0 + e, z1), (x0, z1 - h), (x0, z0 + i)]


def stone_courses(b, mat, z0, z1, spans, rng, tone, high=0.5, wide=(0.5, 0.95), joint=0.07, out=0.08, worn=0.045, cut=0.07):
    """Squared stones laid in courses, standing `out` from the mortar at y = 0 and facing -y.

    spans(low, high)  the (from x, to x) a course at that height may fill
    tone(rng)         the colour of one stone
    """
    count = max(1, round((z1 - z0) / high))
    marks = [z0 + (z1 - z0) * (k + (rng.uniform(-0.12, 0.12) if 0 < k < count else 0)) / count for k in range(count + 1)]
    for low, top in zip(marks, marks[1:]):
        for x, end in spans(low, top):
            while end - x > 0.12:
                w = rng.uniform(*wide)
                if end - x - w < wide[0] * 0.7:
                    w = end - x
                b.tint = tone(rng)
                prism(b, mat, hewn(x + joint / 2, x + w - joint / 2, low + joint / 2, top - joint / 2, rng, cut),
                      -out * rng.uniform(0.75, 1.15), 0.0, worn)
                x += w
    b.tint = 1.0


def stairs(b, w, y, h, depth=None, cheeks=True, steps=None):
    """Steps down to the south from (y, h) to the ground; steps: (y of the edge, height) from the top, else even ones."""
    count = max(2, round(h / 0.4))
    depth = depth or count * 0.62
    steps = steps or [(y - depth * (i + 1) / count, h * (count - i) / (count + 1)) for i in range(count)]
    for (edge, top), back in zip(steps, [y] + [s[0] for s in steps]):
        b.box("stone", (-w / 2, edge, -1.0), (w / 2, back, top))
    if not cheeks:
        return
    for s in (-1, 1):
        x0, x1 = sorted((s * w / 2, s * (w / 2 + 0.5)))
        end = y - depth - 0.2
        b.face("stone", [(x0, end, 0.12), (x1, end, 0.12), (x1, y, h + 0.05), (x0, y, h + 0.05)])
        b.face("stone", [(x0, y, -1), (x0, end, -1), (x0, end, 0.12), (x0, y, h + 0.05)])
        b.face("stone", [(x1, end, -1), (x1, y, -1), (x1, y, h + 0.05), (x1, end, 0.12)])
        b.face("stone", [(x0, end, -1), (x1, end, -1), (x1, end, 0.12), (x0, end, 0.12)])


def bracket(b, x, y, z, size=0.42):
    """A dougong cluster: a block, arms both ways, a longer arm above."""
    s = size
    b.box("red_wood", (x - s * 0.3, y - s * 0.3, z), (x + s * 0.3, y + s * 0.2, z + s * 0.4), bottom=True)
    b.box("beam", (x - s * 0.9, y - s * 0.5, z + s * 0.4), (x + s * 0.9, y + s * 0.1, z + s * 0.7), bottom=True)
    b.box("red_wood", (x - s * 0.25, y - s * 1.1, z + s * 0.4), (x + s * 0.25, y, z + s * 0.75), bottom=True)
    b.box("beam", (x - s * 1.2, y - s * 1.1, z + s * 0.8), (x + s * 1.2, y - s * 0.6, z + s * 1.1), bottom=True)


def doorway(b, wood, lattice, a, c, z0, top, deep=0.9):
    """An open door between x = a and c, `deep` into the wall, its leaves folded in out of the walkers' way."""
    b.quad("dark", (a, deep, z0), (c, deep, z0), (c, deep, top), (a, deep, top))
    b.quad(wood, (a, 0, z0), (a, deep, z0), (a, deep, top), (a, 0, top))
    b.quad(wood, (c, deep, z0), (c, 0, z0), (c, 0, top), (c, deep, top))
    b.face("stone", [(a, -0.1, z0 + 0.03), (c, -0.1, z0 + 0.03), (c, deep, z0 + 0.03), (a, deep, z0 + 0.03)])
    lintel = min(0.4, (top - z0) * 0.1)
    b.box(wood, (a - 0.1, -0.12, top - lintel), (c + 0.1, 0.1, top), bottom=True)
    leaf = min((c - a) * 0.42, deep * 0.95)
    for s, at in ((-1, a), (1, c)):
        with b.within(turn(s * 100, at - s * 0.05, 0.02, 0)):
            p, q = sorted((0, s * leaf))
            for y, (l, r) in ((-0.05, (p, q)), (0.05, (q, p))):
                b.quad(lattice, (l, y, z0 + 0.05), (r, y, z0 + 0.05), (r, y, top - lintel), (l, y, top - lintel))


def facade(b, long, z0, z1, bays, style="palace", door=None, columns=True, radius=0.34, brackets=True, sill=0.0,
           solid=None, solid_bays=(), deep=0.9):
    """One side of a building, facing -y on the line y = 0, from -long/2 to long/2.

    door        index of the bay with an open door
    sill        height of a low wall under the windows
    solid       material for the bays in solid_bays (or "all"), instead of windows
    """
    wood, lattice, frieze, plinth = STYLES[style]
    h = z1 - z0
    band = min(1.0, h * 0.16)
    bay, top = long / bays, z1 - band
    if columns:
        for i in range(bays + 1):
            column(b, wood, -long / 2 + i * bay, -0.1, z0, z1, radius)
    b.box(frieze, (-long / 2, -0.28, top), (long / 2, 0.1, z1), bottom=True)
    if brackets:
        count = max(2, round(long / 1.7))
        for i in range(count + 1):
            bracket(b, -long / 2 + long * i / count, -0.15, z1)
    for i in range(bays):
        x0, x1 = -long / 2 + i * bay, -long / 2 + (i + 1) * bay
        if columns:
            x0, x1 = x0 + radius * 0.8, x1 - radius * 0.8
        if door == i:
            middle, wide = (x0 + x1) / 2, min(x1 - x0, 4.2)
            a, c = middle - wide / 2, middle + wide / 2
            for p, q in ((x0, a), (c, x1)):
                if q - p > 0.05:
                    b.quad(lattice, (p, 0, z0), (q, 0, z0), (q, 0, top), (p, 0, top), (0, max(1, round((q - p) / h / 0.4))))
            doorway(b, wood, lattice, a, c, z0, top, deep)
        elif solid and (solid_bays == "all" or i in solid_bays):
            b.face(solid, [(x0, 0, z0), (x1, 0, z0), (x1, 0, top), (x0, 0, top)])
        elif sill > 0:
            b.face(plinth, [(x0, 0, z0), (x1, 0, z0), (x1, 0, z0 + sill), (x0, 0, z0 + sill)])
            b.box(wood, (x0, -0.1, z0 + sill - 0.08), (x1, 0.05, z0 + sill + 0.08), bottom=True)
            leaves = max(1, round((x1 - x0) / ((top - z0 - sill) * 0.8)))
            b.quad(lattice, (x0, 0, z0 + sill), (x1, 0, z0 + sill), (x1, 0, top), (x0, 0, top), (0, leaves), (0.385, 1))
        else:
            leaves = max(1, round((x1 - x0) / (h * 0.4)))
            b.quad(lattice, (x0, 0, z0), (x1, 0, z0), (x1, 0, top), (x0, 0, top), (0, leaves))


def around(b, w, d, draw):
    """Runs draw(side, length) in the frame of each wall: south, east, north, west."""
    for side, (angle, long, out) in enumerate(((0, w, d / 2), (90, d, w / 2), (180, w, d / 2), (270, d, w / 2))):
        with b.within(turn(angle) @ Matrix.Translation((0, -out, 0))):
            draw(side, long)


def railing(b, a, c, z, h=0.95, wood="red_wood"):
    a, c, up = Vector((*a, z)), Vector((*c, z)), Vector((0, 0, 1))
    n = max(1, round((c - a).length / 1.4))
    for f in (1.0, 0.55, 0.15):
        b.beam(wood, a + up * h * f, c + up * h * f, 0.14, 0.14)
    for i in range(n + 1):
        p = a.lerp(c, i / n)
        b.box(wood, (p.x - 0.1, p.y - 0.1, z), (p.x + 0.1, p.y + 0.1, z + h + 0.16))
        if i < n:
            for k in (1, 2, 3):
                q = a.lerp(c, (i + k / 4) / n)
                b.beam(wood, q + up * h * 0.15, q + up * h * 0.55, 0.08, 0.08)


def stone_railing(b, path, h=1.0, gap=2.2):
    """Posts with rounded heads and panels between them along a path in space."""
    path, up, posts = [Vector(p) for p in path], Vector((0, 0, 1)), []
    for p, q in zip(path, path[1:]):
        n = max(1, round((q - p).length / gap))
        for i in range(n):
            s, e = p.lerp(q, i / n), p.lerp(q, (i + 1) / n)
            posts.append(s)
            b.beam("stone", s + up * h * 0.36, e + up * h * 0.36, 0.16, h * 0.6)
            b.beam("stone", s + up * h * 0.84, e + up * h * 0.84, 0.24, 0.16)
    for p in posts + [path[-1]]:
        b.box("stone", (p.x - 0.18, p.y - 0.18, p.z - 0.1), (p.x + 0.18, p.y + 0.18, p.z + h * 1.05))
        b.lathe("stone", [(0.12, p.z + h * 1.05), (0.2, p.z + h * 1.2), (0.17, p.z + h * 1.36), (0, p.z + h * 1.48)], 8, p.x, p.y)





def board(b, name, x, y, z, w, h, tilt=0.15):
    """A name board facing -y, its top leaning out."""
    mat = f"board_{name}"
    MATERIALS.setdefault(mat, (1, 0.7))
    b.box("brown_wood", (x - w / 2 - 0.08, y - 0.02, z - 0.08), (x + w / 2 + 0.08, y + 0.12, z + h), bottom=True)
    b.quad(mat, (x - w / 2, y - 0.04, z), (x + w / 2, y - 0.04, z), (x + w / 2, y - tilt - 0.1, z + h), (x - w / 2, y - tilt - 0.1, z + h))


def arch(b, mat, w, h, long, width, height, trim="stone", n=10):
    """A wall block w wide, h high and `long` deep along y, with a round-headed passage along y."""
    r = width / 2
    spring = height - r
    curve = [(-r * math.cos(math.pi * i / n), spring + r * math.sin(math.pi * i / n)) for i in range(n + 1)]
    for s in (-1, 1):
        with b.within(turn(0 if s < 0 else 180)):
            y = -long / 2
            b.face(mat, [(-w / 2, y, -1), (-r, y, -1), (-r, y, spring), (-w / 2, y, spring)])
            b.face(mat, [(r, y, -1), (w / 2, y, -1), (w / 2, y, spring), (r, y, spring)])
            for i, ((x0, z0), (x1, z1)) in enumerate(zip(curve, curve[1:])):
                e0, e1 = -w / 2 + w * i / n, -w / 2 + w * (i + 1) / n
                b.face(mat, [(x0, y, z0), (x1, y, z1), (e1, y, h), (e0, y, h)])
                k = 1.16  # the ring of cut stones round the arch
                o0, o1 = (x0 * k, spring + (z0 - spring) * k), (x1 * k, spring + (z1 - spring) * k)
                b.face(trim, [(x0, y - 0.12, z0), (x1, y - 0.12, z1), (o1[0], y - 0.12, o1[1]), (o0[0], y - 0.12, o0[1])])
                b.face(trim, [(o0[0], y - 0.12, o0[1]), (o1[0], y - 0.12, o1[1]), (o1[0], y, o1[1]), (o0[0], y, o0[1])])
            b.face(mat, [(-w / 2, y, spring), (-r, y, spring), (-w / 2, y, h)])
            b.face(mat, [(r, y, spring), (w / 2, y, spring), (w / 2, y, h)])
            for x0, x1 in ((-r * 1.16, -r), (r, r * 1.16)):
                b.box(trim, (x0, y - 0.12, -1), (x1, y, spring), top=False)
    d = long / 2
    for (x0, z0), (x1, z1) in zip([(-r, -1)] + curve, curve + [(r, -1)]):  # inside the passage
        b.face(mat, [(x0, -d - 0.12, z0), (x0, d + 0.12, z0), (x1, d + 0.12, z1), (x1, -d - 0.12, z1)])
    for s in (-1, 1):
        points = [(s * w / 2, -s * d, -1), (s * w / 2, s * d, -1), (s * w / 2, s * d, h), (s * w / 2, -s * d, h)]
        b.face(mat, points)


def mud_wall(b, x0, x1, top, windows=(), foot=1.2, z0=0.0, gap=2.8):
    """Earth between posts on a stone foot, facing -y on the line y = 0. windows: where their middles are."""
    b.face("ochre_wall", [(x0, 0, z0), (x1, 0, z0), (x1, 0, top), (x0, 0, top)])
    if foot:
        b.box("rubble", (x0, -0.1, z0 - 1), (x1, 0, z0 + foot))
    n = max(1, round((x1 - x0) / gap))
    for i in range(n + 1):
        at = x0 + (x1 - x0) * i / n
        b.box("brown_wood", (at - 0.15, -0.14, z0 + 0.2), (at + 0.15, 0.1, top))
    b.box("brown_wood", (x0, -0.11, top - 0.85), (x1, 0, top - 0.6), bottom=True)
    b.box("brown_wood", (x0, -0.11, z0 + foot), (x1, 0, z0 + foot + 0.16), bottom=True)
    high = top - 0.95
    low = max(z0 + foot + 0.25, high - 1.7)
    for m in windows:
        b.box("brown_wood", (m - 0.95, -0.17, low - 0.12), (m + 0.95, -0.02, high + 0.1), bottom=True)
        b.quad("lattice_brown", (m - 0.8, -0.18, low), (m + 0.8, -0.18, low), (m + 0.8, -0.18, high), (m - 0.8, -0.18, high), (0, 1),
               (0.385, 1))


def mud_house(b, w, d, top, door=None, windows=((), (), (), ()), foot=1.2, z0=0.0, deep=0.9):
    """Four earth walls. door: (side, from x, to x); windows for south, east, north, west, seen from outside."""
    for side, (angle, long, out) in enumerate(((0, w, d / 2), (90, d, w / 2), (180, w, d / 2), (270, d, w / 2))):
        with b.within(turn(angle) @ Matrix.Translation((0, -out, 0))):
            if door and door[0] == side:
                a, c = door[1:]
                mud_wall(b, -long / 2, a, top, [m for m in windows[side] if m < a], foot, z0)
                mud_wall(b, c, long / 2, top, [m for m in windows[side] if m > c], foot, z0)
                lintel = min(top - 0.5, z0 + 4.0)
                b.box("ochre_wall", (a, -0.02, lintel), (c, 0.1, top), bottom=True)
                doorway(b, "brown_wood", "lattice_brown", a, c, z0 + 0.05, lintel, deep)
            else:
                mud_wall(b, -long / 2, long / 2, top, windows[side], foot, z0)
