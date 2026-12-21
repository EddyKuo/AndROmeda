"""Homes, the storehouse and the inns.

The walls follow the original's pictures timber by timber: places are cells,
read off straight views of the originals. A wall is drawn in its own frame,
x to the right, z up, its skin on y = 0; the skin lies SKIN cells inside the
original's wall and INSET more, so that the timbers end just inside the original.
"""
import math
import random
from contextlib import contextmanager
from typing import NamedTuple

from mathutils import Matrix, Vector

import builder
from builder import turn

from . import PICTURES, kit, stands_for
from .kit import ridge, roof, tiles

SKIN = 0.1   # how far the timbers stand out
INSET = 0.05  # they end this far inside the original's wall, so that no walk cell beside it is touched

PICTURES["pron_inn_frieze"] = ("ho-roof-1", 0.0, 0.012, 1.0, 0.136, 0, 1)
builder.MATERIALS["pron_inn_frieze"] = (1, 0.9)


class Look(NamedTuple):
    """What a house is made of: (material, tint) for each part, and for large stones how often the picture repeats."""
    wood: tuple
    plaster: tuple
    brick: tuple
    foot: tuple
    frame: tuple = ("white_wood", (1.3, 1.35, 1.4))
    leaf: tuple = ("shutter_blue", (1.1, 1.0, 0.8))
    stone: tuple = ("carved", (0.85, 0.75, 0.6))


PLANK_HOUSE = Look(("timber", (0.90, 1.0, 1.1)), ("lime_wall", (0.68, 0.71, 0.82)), ("cream_brick", (0.78, 0.76, 0.74)),
                   ("cream_brick", (0.44, 0.31, 0.19)))
OLD_HOUSE = Look(("timber", (1.0, 1.08, 1.1)), ("lime_wall", (0.80, 0.81, 0.84)), ("cream_brick", (0.50, 0.43, 0.41), 0.8),
                 ("cream_brick", (0.46, 0.38, 0.34)), leaf=("shutter_cream", (0.15, 0.14, 0.18)))
RED_HOUSE = Look(("timber", (1.35, 1.15, 0.90)), ("lime_wall", (0.78, 0.76, 0.76)), ("cream_brick", (0.80, 0.80, 0.78)),
                 ("cream_brick", (0.80, 0.80, 0.78)), leaf=("cloth_red", (0.55, 1.4, 1.5)), stone=("carved", (0.95, 0.68, 0.42)))
STORE = Look(("timber", (0.95, 1.0, 1.0)), ("lime_wall", 1.0), ("cream_brick", (0.70, 0.64, 0.60), 1.3), ("cream_brick", (0.5, 0.4, 0.33)),
             stone=("carved", (1.25, 1.18, 1.02)))
INN = Look(("timber", (0.95, 0.95, 0.95)), ("lime_wall", 1.0), ("castle_stone", (0.84, 0.84, 0.66)), ("castle_stone", (0.72, 0.50, 0.44)),
           leaf=("shutter_cream", (1.3, 1.35, 1.5)), stone=("carved", (0.66, 0.30, 0.17)))
DARK = ("dark", 1.0)


# --- parts ----------------------------------------------------------------

def channels(tint):
    return tint if isinstance(tint, tuple) else (tint,) * 3


def put(b, paint, points, uvs=None, shade=1.0):
    """One face in a paint, a (material, tint)."""
    b.tint = tuple(t * shade for t in channels(paint[1]))
    if uvs is None and len(paint) > 2:
        uvs = [(u * paint[2], v * paint[2]) for u, v in b.flat_uvs(paint[0], points)]
    b.face(paint[0], points, uvs)
    b.tint = 1.0


@contextmanager
def dyed(b, *color):
    """Everything added inside is multiplied by this colour, also what the kit tints by itself."""
    first = len(b.faces)
    yield
    for i in range(first, len(b.faces)):
        mat, points, uvs, tint = b.faces[i]
        b.faces[i] = (mat, points, uvs, tuple(t * c for t, c in zip(channels(tint), color)))


def block(b, paint, low, high, shade=1.0, **more):
    """A box in a paint."""
    with dyed(b, *(t * shade for t in channels(paint[1]))):
        b.box(paint[0], low, high, **more)


def side(b, angle, out):
    """The frame of one wall: angle 0 south, 90 east, 180 north, 270 west; out is the original wall's distance from the middle."""
    return b.within(turn(angle) @ Matrix.Translation((0, SKIN + INSET - out, 0)))


def leaning(b, left, right, top):
    """The frame of a wall that leans: its foot from left to right, and the middle of its upper edge."""
    left, right, top = Vector(left), Vector(right), Vector(top)
    x = (right - left).normalized()
    z = (top - (left + right) / 2).normalized()
    y = z.cross(x)
    return b.within(Matrix.Translation((left + right) / 2) @ Matrix((x, y, z)).transposed().to_4x4())


def bar(b, paint, p, q, width, out=SKIN, back=0.0):
    """A timber on a wall between two points (x, z); it stands `out` cells before the skin. No two look the same."""
    p, q = Vector(p), Vector(q)
    along = q - p
    rng = random.Random(round(p.x * 31 + p.y * 17 + q.x * 7 + q.y * 3, 2))
    width *= rng.uniform(0.94, 1.08)
    n = Vector((-along.y, along.x)).normalized() * width / 2
    corners = [p - n, q - n, q + n, p + n]
    long, plank = along.length / 3, rng.randrange(10) / 10
    u = (plank + 0.008, plank + 0.092)
    shade = rng.uniform(0.82, 1.12)
    put(b, paint, [(c.x, -out, c.y) for c in corners], [(u[0], 0), (u[0], long), (u[1], long), (u[1], 0)], shade)
    for i, (c, d) in enumerate(zip(corners, corners[1:] + corners[:1])):
        run = long if i % 2 == 0 else width / 3
        put(b, paint, [(c.x, -out, c.y), (c.x, back, c.y), (d.x, back, d.y), (d.x, -out, d.y)],
            [(u[0], 0), (u[0] + 0.03, 0), (u[0] + 0.03, run), (u[0], run)], shade * 0.8)


def posts(b, look, z0, z1, *places, width=0.3):
    for x in places:
        bar(b, look.wood, (x, z0), (x, z1), width)


def rails(b, look, x0, x1, *places):
    """Level timbers from x0 to x1; places: (height of the middle, thickness)."""
    for z, high in places:
        bar(b, look.wood, (x0, z), (x1, z), high, SKIN - 0.012)


def braces(b, look, *lines, width=0.26):
    for x0, z0, x1, z1 in lines:
        bar(b, look.wood, (x0, z0), (x1, z1), width, SKIN - 0.03)


def stripes(b, look, shape, start, step, count, slope, width=0.28):
    """Parallel braces cut off by a convex shape of (x, z), counter-clockwise; the first meets the shape's foot at x = start."""
    run = Vector((1, slope)).normalized()
    foot = min(z for _, z in shape)
    for i in range(count):
        origin, low, high = Vector((start + i * step, foot)), -99.0, 99.0
        for p, q in zip(shape, shape[1:] + shape[:1]):
            edge = Vector(q) - Vector(p)
            inward = Vector((-edge.y, edge.x))
            pace, gap = inward.dot(run), inward.dot(origin - Vector(p))
            if abs(pace) < 1e-6:
                if gap < 0:
                    low, high = 1, 0
            elif pace > 0:
                low = max(low, -gap / pace)
            else:
                high = min(high, -gap / pace)
        if high - low > 0.25:
            bar(b, look.wood, origin + run * low, origin + run * high, width, SKIN - 0.03)


def joists(b, look, x0, x1, z, high=0.24, gap=0.6, width=0.26):
    """The sawn ends of the floor beams in a row."""
    n = max(1, round((x1 - x0) / gap))
    for i in range(n):
        x = x0 + (x1 - x0) * (i + 0.5) / n
        block(b, look.wood, (x - width / 2, -SKIN, z - high / 2), (x + width / 2, 0, z + high / 2), 0.75 + 0.1 * (i % 3), bottom=True)


def skin(b, paint, line, z0, holes=()):
    """A wall between z0 and a top edge [(x, z), ...] from left to right, with holes (from x, to x, low, high)."""
    def top(x):
        for (xa, za), (xc, zc) in zip(line, line[1:]):
            if xa - 1e-6 <= x <= xc + 1e-6 and xc - xa > 1e-6:
                return za + (zc - za) * (x - xa) / (xc - xa)
        return line[-1][1]
    first, last = line[0][0], line[-1][0]
    cuts = sorted({first, last, *(x for x, _ in line), *(x for h in holes for x in h[:2] if first < x < last)})
    for xa, xc in zip(cuts, cuts[1:]):
        if xc - xa < 1e-5:
            continue
        z = z0
        for _, _, low, high in sorted((h for h in holes if h[0] < (xa + xc) / 2 < h[1]), key=lambda h: h[2]):
            if low > z + 1e-4:
                put(b, paint, [(xa, 0, z), (xc, 0, z), (xc, 0, low), (xa, 0, low)])
            z = max(z, high)
        ends = [(x, 0, top(x)) for x in (xc, xa) if top(x) > z + 1e-4]
        if ends:
            put(b, paint, [(xa, 0, z), (xc, 0, z), *ends])


class Window(NamedTuple):
    """An opening and what is in it. cols and rows count panes; arched: a round head inside the height."""
    a: float
    c: float
    low: float
    high: float
    cols: int = 2
    rows: int = 2
    arched: bool = False
    leaves: float = 0       # width of a shutter
    frame: str = "frame"    # the part of the Look it is made of
    rim: float = 0.065
    middle: bool = False    # a thick post in the middle
    hood: bool = False      # stone jambs with a round head and a key stone
    sill: bool = True
    glass: tuple = ("lattice_glass", (0.58, 0.60, 0.64))


def slit(x, z, high=0.55, width=0.4):
    """One of the tiny round-headed openings with a bar in it."""
    return Window(x - width / 2, x + width / 2, z, z + high, 2, 1, True, frame="wood", rim=0.07, sill=False)


def glaze(b, look, w, behind=None):
    """The window itself. behind: the wall's paint where the opening was left out of the skin; None sets it on the wall."""
    paint = getattr(look, w.frame)
    a, c, low, high = w.a, w.c, w.low, w.high
    deep, out = (0.07, 0.05) if behind else (-0.03, 0.11)
    if behind:
        with dyed(b, *(t * 0.7 for t in channels(behind[1]))):
            kit.holed(b, behind[0], a, c, low, high, [(a, c, low, high, w.arched)], deep, back=None)
    head = kit.head_line(a, c, high, w.arched, 8)
    rim = [(a, low), *head, (c, low)]
    su, sv = w.cols / 4 / (c - a), w.rows / 4 / (high - low)  # one pane of the picture to a pane
    put(b, w.glass, [(x, deep, z) for x, z in reversed(rim)],
        [((x - a) * su + round(a * 3) / 4, (z - low) * sv + round(low * 2) / 4) for x, z in reversed(rim)])
    for p, q in zip(rim, rim[1:]):
        bar(b, paint, p, q, w.rim * 2, out, deep)
    bar(b, paint, (a, low), (c, low), w.rim * 2, out, deep)

    thread = (look.frame[0], (0.85, 0.72, 0.55)) if w.frame == "stone" else paint

    def muntin(x0, z0, x1, z1):
        y = deep - 0.035
        put(b, thread, [(x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1)], shade=0.92)
    thin, r = 0.028, (c - a) / 2
    for i in range(1, w.cols):
        x = a + (c - a) * i / w.cols
        top = high - r + math.sqrt(max(0, r * r - (x - a - r) ** 2)) if w.arched else high
        half = 0.085 if w.middle and 2 * i == w.cols else thin
        muntin(x - half, low, x + half, top)
    for i in range(1, w.rows):
        z = low + (high - low) * i / w.rows
        muntin(a, z - thin, c, z + thin)
    if w.sill:
        block(b, paint, (a - 0.16, -out - 0.05, low - 0.2), (c + 0.16, 0, low - 0.07), 0.9, bottom=True)
    if w.leaves:
        for s, x in ((-1, a - w.rim), (1, c + w.rim)):
            shutter(b, look, *sorted((x + s * 0.02, x + s * (0.02 + w.leaves))), low - 0.06, high + 0.06)
    if w.hood:
        hood(b, look, w)


def shutter(b, look, a, c, low, high):
    """One leaf folded back against the wall: a frame round slanting slats."""
    block(b, look.leaf, (a, -0.07, low), (c, 0, high), bottom=True)
    n = max(3, round((high - low) / 0.2))
    edge = min(0.08, (c - a) * 0.16)
    for i in range(n):
        z0, z1 = (low + edge + (high - low - 2 * edge) * k / n for k in (i, i + 1))
        put(b, look.leaf, [(a + edge, -0.10, z0), (c - edge, -0.10, z0), (c - edge, -0.073, z1), (a + edge, -0.073, z1)], shade=0.62)


def hood(b, look, w):
    """Stone jambs with small capitals and a round head with a key stone."""
    a, c = w.a - w.rim, w.c + w.rim
    for x, s in ((a, -1), (c, 1)):
        x0, x1 = sorted((x, x + s * 0.2))
        block(b, look.stone, (x0, -0.13, w.low), (x1, 0, w.high - 0.25))
        block(b, look.stone, (x0 - 0.06, -0.19, w.high - 0.25), (x1 + 0.06, 0, w.high - 0.08), bottom=True)
    block(b, look.stone, (a - 0.3, -0.16, w.low - 0.2), (c + 0.3, 0, w.low - 0.02), bottom=True)
    m, r = (a + c) / 2, (c - a) / 2 + 0.12
    arc = [(m - r * math.cos(math.pi * i / 6), w.high - 0.08 + r * 0.62 * math.sin(math.pi * i / 6)) for i in range(7)]
    for p, q in zip(arc, arc[1:]):
        bar(b, look.stone, p, q, 0.2, 0.17)
    block(b, look.stone, (m - 0.12, -0.22, arc[3][1] - 0.14), (m + 0.12, 0, arc[3][1] + 0.18), bottom=True)
    put(b, look.stone, [(x, -0.02, z) for x, z in reversed(arc)], shade=0.35)


class Door(NamedTuple):
    """A dark way in. sides, back: paints of the passage."""
    a: float
    c: float
    high: float
    deep: float
    sides: tuple = ("lime_wall", 0.45)
    back: tuple = DARK
    low: float = 0.03


def wall(b, look, bands, line, openings=()):
    """A wall with its windows and doors. bands: (paint, from z) upwards; line: the top edge [(x, z), ...]."""
    holes = [(o.a, o.c, o.low, o.high) for o in openings]
    ends = [z for _, z in bands[1:]]
    for (paint, z0), z1 in zip(bands, ends + [None]):
        if z1 is None:
            skin(b, paint, line, z0, [h for h in holes if h[3] > z0])
        else:
            cut = [(a, c, low, min(high, z1)) for a, c, low, high in holes if low < z1 and high > z0]
            skin(b, paint, [(line[0][0], z1), (line[-1][0], z1)], z0, cut)
    for o in openings:
        if isinstance(o, Window):
            glaze(b, look, o, next(p for p, z in reversed(bands) if z <= (o.low + o.high) / 2))
            continue
        a, c, deep = o.a, o.c, o.deep - SKIN - INSET
        put(b, o.sides, [(a, 0, o.low), (a, deep, o.low), (a, deep, o.high), (a, 0, o.high)])
        put(b, o.sides, [(c, deep, o.low), (c, 0, o.low), (c, 0, o.high), (c, deep, o.high)])
        put(b, look.wood, [(a, deep, o.high), (c, deep, o.high), (c, 0, o.high), (a, 0, o.high)], shade=0.6)
        put(b, ("paving", 0.8), [(a, 0, o.low), (c, 0, o.low), (c, deep, o.low), (a, deep, o.low)])
        put(b, o.back, [(a, deep, o.low), (c, deep, o.low), (c, deep, o.high), (a, deep, o.high)])


def corners(b, look, x, y, z0, z1, size=0.42):
    """The four corner posts of a body 2x by 2y, their outsides on the original's walls."""
    x, y = x - INSET, y - INSET
    for sx in (-1, 1):
        for sy in (-1, 1):
            (x0, x1), (y0, y1) = sorted((sx * x, sx * (x - size))), sorted((sy * y, sy * (y - size)))
            block(b, look.wood, (x0, y0, z0), (x1, y1, z1), 0.85 + 0.07 * (sx + sy), grain="turn")


def rafters(b, look, half, z, peak, width=0.34):
    """The two sloping timbers of a gable."""
    for s in (-1, 1):
        bar(b, look.wood, (s * (half - 0.02), z), (0, peak - 0.12), width, SKIN + 0.01)


def stack(b, paint, low, high, shade=1.0, top=True):
    """A block whose top is smaller than its foot. low, high: (x0, x1, y0, y1, z)."""
    rings = [[(x0, y0, z), (x1, y0, z), (x1, y1, z), (x0, y1, z)] for x0, x1, y0, y1, z in (low, high)]
    for i in range(4):
        j = (i + 1) % 4
        put(b, paint, [rings[0][i], rings[0][j], rings[1][j], rings[1][i]], shade=shade)
    if top:
        put(b, paint, rings[1], shade=shade)


def brick_ridge(b, paint, x0, x1, half, z0, z1):
    """A row of pale blocks that rides on the ridge."""
    n = round((x1 - x0) / 0.85)
    rng = random.Random(n)
    for i in range(n):
        a, c = (x0 + (x1 - x0) * k / n for k in (i, i + 1))
        sink, wide = rng.uniform(0, 0.05), half * rng.uniform(0.94, 1.0)
        block(b, paint, (a + 0.015, -wide, z0), (c - 0.015, wide, z1 - sink), rng.uniform(0.82, 1.1), bottom=i in (0, n - 1))


# --- 민가02, the long house --------------------------------------------------

@stands_for("민가02")
def long_house(b):
    """Two storeys under a long roof with a ridge of pale bricks; the door is in the east gable."""
    look, w, d, eaves, peak = PLANK_HOUSE, 5.95, 5.2, 7.1, 11.1
    bands, line = [(look.foot, 0), (look.plaster, 0.9)], [(-d + SKIN, eaves), (d - SKIN, eaves)]
    long_front(b, look, bands, w, d, eaves)
    with side(b, 90, w):  # x runs north here
        wall(b, look, bands, line,
             [Door(-3.5, -0.8, 3.4, 2.95), Window(-3.2, -1.3, 5.0, 6.2, 6, 2, middle=True), Window(1.6, 3.5, 5.0, 6.2, 6, 2, middle=True),
              Window(1.95, 3.3, 1.95, 3.7, 4, 4, leaves=0.62, middle=True)])
        rails(b, look, -d + 0.3, d - 0.3, (6.68, 0.62))
        rails(b, look, 0.5, d - 0.3, (0.98, 0.5), (4.62, 0.48))
        rails(b, look, -d + 0.3, 0.1, (3.72, 0.5))
        rails(b, look, 0.5, 1.2, (2.55, 0.46)), rails(b, look, 4.1, d - 0.3, (2.55, 0.46))
        rails(b, look, -3.5, -1.1, (4.62, 0.34))
        posts(b, look, 0, 6.4, 0.3, width=0.56)
        posts(b, look, 0, 3.5, -3.8, -0.5, width=0.5)
        posts(b, look, 3.9, 6.4, -3.62, -1.0, width=0.42)
        stripes(b, look, [(-5.0, 3.95), (-3.8, 3.95), (-3.8, 6.4), (-5.0, 6.4)], -4.9, 1.0, 4, -1, 0.3)
        stripes(b, look, [(-0.8, 3.95), (0.05, 3.95), (0.05, 6.4), (-0.8, 6.4)], -2.9, 0.95, 4, 1, 0.3)
    with side(b, 270, w):
        wall(b, look, bands, line,
             [Window(-0.75, 0.6, 1.95, 3.7, 4, 4, leaves=0.62, middle=True), Window(-2.45, -0.5, 5.0, 6.2, 6, 2, middle=True),
              Window(0.35, 2.3, 5.0, 6.2, 6, 2, middle=True)])
        rails(b, look, -d + 0.3, d - 0.3, (0.98, 0.5), (4.65, 0.5), (6.68, 0.62))
        rails(b, look, -2.4, -1.5, (2.6, 0.46)), rails(b, look, 1.35, 2.4, (2.6, 0.46))
        posts(b, look, 1.2, 4.5, -2.75, 2.68, width=0.5)
        posts(b, look, 4.9, 6.4, -2.8, -0.08, 2.62, width=0.4)
        stripes(b, look, [(-4.9, 1.2), (-3.0, 1.2), (-3.0, 4.4), (-4.9, 4.4)], -4.6, 1.15, 5, -1, 0.34)
        stripes(b, look, [(3.0, 1.2), (4.9, 1.2), (4.9, 4.4), (3.0, 4.4)], 0.1, 1.15, 5, 1, 0.34)
    for angle in (90, 270):
        with side(b, angle, w):
            skin(b, look.plaster, [(-d + SKIN, eaves), (0, peak), (d - SKIN, eaves)], eaves)
            for s in (-1, 1):  # braces fall from the rafters towards the king post
                shape = [(0.2, 7.15), (4.9, 7.15), (0.2, 10.8)] if s > 0 else [(-4.9, 7.15), (-0.2, 7.15), (-0.2, 10.8)]
                stripes(b, look, shape, s * 0.4, s * 1.35, 3, s, 0.4)
                stripes(b, look, shape, -s * 1.0, 1, 1, s, 0.4)
            posts(b, look, 7.1, 10.9, 0, width=0.48)
            rafters(b, look, d, 7.2, peak)
            joists(b, look, -d + 0.3, d - 0.3, 6.98, 0.16, 0.75, 0.4)
    corners(b, look, w, d, -1, eaves, 0.44)
    with dyed(b, 0.84, 0.80, 0.74):
        roof(b, -6.3, 6.3, [(-5.6, 7.05), (0, 11.2), (5.6, 7.05)], seed=2, top=False)
    brick_ridge(b, look.brick, -6.4, 6.4, 0.46, 10.8, 11.6)
    stack(b, look.foot, (-1.3, 1.4, 1.75, 4.0, 8.2), (-1.3, 1.4, 1.75, 4.0, 10.25), top=False)
    stack(b, look.brick, (-1.5, 1.6, 1.6, 4.2, 10.2), (-1.22, 1.32, 1.83, 3.97, 11.25))
    stack(b, look.foot, (-1.18, 1.28, 1.86, 3.93, 11.25), (-0.95, 1.05, 2.05, 3.75, 12.2), top=False)
    stack(b, look.brick, (-1.0, 1.1, 2.0, 3.8, 12.2), (-0.75, 0.85, 2.2, 3.6, 13.05))
    put(b, DARK, [(-0.45, 2.45, 13.07), (0.55, 2.45, 13.07), (0.55, 3.35, 13.07), (-0.45, 3.35, 13.07)])


def long_front(b, look, bands, w, d, eaves):
    """The south wall of the long house; the north wall is the same seen in a mirror."""
    for angle, s in ((0, 1), (180, -1)):
        def both(*xs):
            return sorted(s * x for x in xs)
        with side(b, angle, d):
            ground = [Window(*both(x0, x1), 1.38, 2.8, 4, 4, leaves=0.6, middle=True) for x0, x1 in ((-3.05, -1.75), (1.75, 3.05))]
            above = [Window(*both(-3.4, -1.45), 4.8, 6.25, 6, 4, middle=True), Window(*both(2.15, 3.4), 4.8, 6.25, 4, 4, middle=True)]
            wall(b, look, bands, [(-w + SKIN, eaves), (w - SKIN, eaves)], ground + above)
            rails(b, look, -w + 0.3, w - 0.3, (0.98, 0.46), (3.42, 0.56), (6.68, 0.62))
            posts(b, look, 1.2, 3.2, -4.12, -0.66, 0.66, 4.12, width=0.46)
            posts(b, look, 3.65, 6.4, *(s * x for x in (-3.78, -1.1, 1.82, 3.76)), width=0.46)
            for x0, x1 in ((-3.55, -1.3), (2.05, 3.5)):
                rails(b, look, *both(x0, x1), (4.45, 0.36))
            joists(b, look, -w + 0.4, w - 0.4, 6.98, 0.16, 0.75, 0.4)
            for way, x0 in ((-1, -5.6), (1, 3.95)):
                shape = [(x0, 3.7), (x0 + 1.65, 3.7), (x0 + 1.65, 6.4), (x0, 6.4)]
                stripes(b, look, shape, x0 - 2.7 if way > 0 else x0 + 0.1, 1.05, 5, way, 0.34)
            m = s * 0.36
            for way in (-1, 1):  # three V's one in the other
                x0, x1 = sorted((m, m + way * 1.2))
                stripes(b, look, [(x0, 3.7), (x1, 3.7), (x1, 6.4), (x0, 6.4)], m, -way * 1.05, 3, way * 1.05, 0.36)


# --- 민가01 and its parts ----------------------------------------------------

def old_storey(b, look, half, openings):
    """One wall of the old houses: rubble below, plaster above, beam ends between."""
    wall(b, look, [(look.brick, 0), (look.plaster, 3.2)], [(-half + SKIN, 6.0), (half - SKIN, 6.0)], openings)
    doors = [o for o in openings if isinstance(o, Door)]
    end = doors[0].a - 0.15 if doors else half - 0.3
    rails(b, look, -half + 0.3, end, (0.22, 0.44))
    rails(b, look, -half + 0.3, half - 0.3, (3.1, 0.36), (3.72, 0.24), (4.08, 0.2), (5.82, 0.36))
    joists(b, look, -half + 0.4, half - 0.4, 3.45, 0.22, 0.62)


def pane_below(a, c):
    """The ground floor's windows with dark shutters."""
    return Window(a, c, 1.45, 2.75, 2, 4, leaves=0.36, middle=True)


def pane_above(a):
    return Window(a, a + 0.95, 4.3, 5.45)


def old_gable(b, look, half, peak, glazed):
    """The plaster end of the old houses' roof."""
    skin(b, look.plaster, [(-half + SKIN, 6.0), (0, peak), (half - SKIN, 6.0)], 6.0)
    if glazed:
        glaze(b, look, Window(-0.42, 0.42, 6.2, 7.4, 2, 3))
    posts(b, look, 6.0, 7.6, -0.78, 0.78, -1.3, 1.3, width=0.24)
    rails(b, look, -1.6, 1.6, (7.68, 0.24))
    braces(b, look, (-2.5, 6.1, -1.5, 7.1), (2.5, 6.1, 1.5, 7.1))
    posts(b, look, 7.75, peak - 0.7, -0.35, 0.35, width=0.2)
    rafters(b, look, half, 6.1, peak)


def old_main(b, look, wing):
    """The body the old houses share, 10 by 6.2 cells round the origin. wing: another roof covers the west of the front."""
    w, d = 5.0, 3.1
    with side(b, 0, d):
        openings = [pane_below(3.25, 4.1), pane_above(3.6)]
        if not wing:
            openings += [slit(-3.7, 1.95), slit(-1.2, 1.95), pane_above(-2.85)]
        old_storey(b, look, w, openings)
        posts(b, look, 0.4, 2.95, 0.12, 2.5, width=0.38)
        braces(b, look, (0.3, 0.5, 2.3, 2.9), (0.3, 2.9, 2.3, 0.5), width=0.3)
        posts(b, look, 4.1, 5.7, 2.65, 3.35)
        if not wing:
            posts(b, look, 4.1, 5.7, -3.1, -1.6, 0.12)
            braces(b, look, (-4.5, 5.6, -3.4, 4.2), (-0.15, 5.6, -1.2, 4.2))
    with side(b, 90, w):
        old_storey(b, look, d, [slit(-1.85, 1.95), slit(1.85, 1.95), pane_below(-0.42, 0.48), pane_above(-1.2), pane_above(0.25)])
        posts(b, look, 4.1, 5.7, -1.5, 0, 1.5, width=0.26)
        braces(b, look, (-2.65, 5.6, -1.75, 4.2), (2.65, 5.6, 1.75, 4.2))
        old_gable(b, look, d, 9.4, True)
    with side(b, 270, w):
        old_storey(b, look, d, [pane_below(-1.55, -0.65), pane_below(0.7, 1.6), pane_above(-2.25), pane_above(1.3)])
        posts(b, look, 4.1, 5.7, -1.05, 1.05)
        old_gable(b, look, d, 9.4, False)
    with side(b, 180, d):
        old_storey(b, look, w, [pane_below(-3.75, -2.9), pane_below(-1.95, -1.1), pane_below(-0.15, 0.7), Door(2.4, 4.2, 3.15, 1.8),
                                pane_above(-2.75), pane_above(-0.5), slit(3.25, 4.7, 0.5)])
        posts(b, look, 0, 5.7, 1.85, width=0.46)
        posts(b, look, 0, 3.0, 4.35)
        for x, s in ((2.4, 1), (4.2, -1)):  # the door's head is cut off at the corners
            put(b, look.plaster, [(x, -0.01, 2.6), (x + s * 0.55, -0.01, 3.15), (x, -0.01, 3.15)][::s])
            bar(b, look.wood, (x - s * 0.1, 2.45), (x + s * 0.65, 3.2), 0.28)
        posts(b, look, 4.1, 5.7, -3.05, -1.5, -0.78, 0.72, width=0.26)
        braces(b, look, (-4.5, 5.6, -3.4, 4.2), (1.5, 5.6, 0.95, 4.2), (2.15, 5.6, 2.9, 4.2), (4.6, 5.6, 3.8, 4.2))
        for x in (-2.3, 2.1):
            old_dormer(b, look, x, 0.9)
    corners(b, look, w, d, -1, 6.0, 0.4)
    with dyed(b, 0.92, 0.82, 0.84):
        roof(b, -5.1, 5.2, [(-3.62, 5.8), (0, 9.75), (3.62, 5.8)], seed=5)
    chimney_on_wall(b, look)
    awning(b, d)


def old_dormer(b, look, x, half):
    """A window under its own pointed roof, flush with the wall whose frame this is."""
    with b.within(Matrix.Translation((x, 0, 0))):
        skin(b, look.plaster, [(-half, 7.8), (half, 7.8)], 6.0)
        for s in (-1, 1):
            put(b, look.plaster, [(s * half, 0, 6.0), (s * half, 1.9, 6.0), (s * half, 1.9, 7.8), (s * half, 0, 7.8)][::s], shade=0.9)
            block(b, look.wood, (min(s * half, s * (half + 0.05)), 0, 7.55), (max(s * half, s * (half + 0.05)), 1.6, 7.8))
        glaze(b, look, Window(-0.42, 0.42, 6.4, 7.42, 2, 3))
        posts(b, look, 6.0, 7.8, -0.75, 0.75, width=0.28)
        rails(b, look, -0.9, 0.9, (7.68, 0.24))
        w, front, back, top = half + 0.22, -0.3, 1.95, (0, 0.85, 9.0)
        rim = [(-w, front, 7.7), (w, front, 7.7), (w, back, 7.7), (-w, back, 7.7)]
        with dyed(b, 0.92, 0.80, 0.80):
            for i, (p, q) in enumerate(zip(rim, rim[1:] + rim[:1])):
                tiles(b, "roof_brown", [p, q, top], seed=round(x * 3) + 9 + i)
                ridge(b, "roof_brown", p, top, 0.13)


def chimney_on_wall(b, look):
    """The rubble stack that hangs on the west gable."""
    stack(b, look.brick, (-5.05, -4.9, -0.45, 0.45, 3.95), (-5.6, -4.9, -0.6, 0.6, 4.4), 0.8, top=False)
    put(b, look.brick, [(-5.05, 0.45, 3.95), (-4.9, 0.45, 3.95), (-4.9, -0.45, 3.95), (-5.05, -0.45, 3.95)], shade=0.6)
    block(b, look.brick, (-5.6, -0.6, 4.4), (-4.9, 0.6, 10.45))
    block(b, look.stone, (-5.68, -0.68, 10.4), (-4.82, 0.68, 10.65), bottom=True)
    block(b, DARK, (-5.45, -0.42, 10.6), (-5.05, 0.42, 10.67))


def awning(b, d):
    """The blue cloth with a golden hem over the western windows; it sags a little between its ribs."""
    n, x0, x1, hem = 6, -6.2, -4.85, ("silk_gold", 0.8)
    for i in range(n):
        y0, y1 = (-d + 0.05 + (2 * d - 0.1) * k / n for k in (i, i + 1))
        m, sag = (y0 + y1) / 2, 0.07
        cloth = ("cloth_blue", 0.95 if i % 2 else 1.1)
        for ya, yc, za, zc in ((y0, m, 0, sag), (m, y1, sag, 0)):
            put(b, cloth, [(x0, yc, 3.2 - zc), (x0, ya, 3.2 - za), (x1, ya, 4.0 - za), (x1, yc, 4.0 - zc)])
            put(b, cloth, [(x0, yc, 2.72), (x0, ya, 2.72), (x0, ya, 3.2 - za), (x0, yc, 3.2 - zc)], shade=0.85)
            put(b, hem, [(x0 - 0.01, yc, 2.62), (x0 - 0.01, ya, 2.62), (x0 - 0.01, ya, 2.78), (x0 - 0.01, yc, 2.78)])
            put(b, cloth, [(x1, yc, 3.9 - zc), (x1, ya, 3.9 - za), (x0, ya, 3.1 - za), (x0, yc, 3.1 - zc)], shade=0.4)
    for y in (-d + 0.05, d - 0.05):
        cheek = [(x0, y, 2.62), (x1, y, 2.62), (x1, y, 4.0), (x0, y, 3.2)]
        for points in (cheek, cheek[::-1]):
            put(b, ("cloth_blue", 0.8), points)


def oriel(b, look, x, y, deep):
    """The bay window on the front, under a bent little roof. x: its middle, y: the house's wall, deep: how far it hangs out."""
    half = 1.08
    with b.within(Matrix.Translation((x, y - deep + SKIN, 0))):
        pale = look._replace(leaf=("shutter_cream", (1.1, 1.2, 1.5)))
        wall(b, pale, [(look.plaster, 3.0)], [(-half, 5.6), (half, 5.6)], [Window(-0.36, 0.36, 4.12, 5.45, 2, 4, leaves=0.36)])
        rails(b, look, -half, half, (3.1, 0.2), (3.8, 0.18), (5.68, 0.22))
        posts(b, look, 3.0, 5.6, -half + 0.08, half - 0.08, width=0.16)
        braces(b, look, (-0.12, 3.15, -0.55, 3.75), (0.12, 3.15, 0.55, 3.75), width=0.2)
        posts(b, look, 3.1, 3.75, 0, width=0.2)
        for s in (-1, 1):
            put(b, look.plaster, [(s * half, 0, 3.0), (s * half, deep, 3.0), (s * half, deep, 5.6), (s * half, 0, 5.6)][::s], shade=0.9)
            block(b, look.wood, (min(s * half, s * (half + 0.06)), 0, 3.7), (max(s * half, s * (half + 0.06)), deep, 3.9), bottom=True)
            b.beam("timber", (s * 0.8, deep, 2.2), (s * 0.8, 0.25, 2.98), 0.2, 0.2)
        put(b, look.wood, [(-half, deep, 3.0), (half, deep, 3.0), (half, 0, 3.0), (-half, 0, 3.0)], shade=0.6)
        skin(b, look.plaster, [(-half, 5.7), (-0.6, 6.85), (0.6, 6.85), (half, 5.7)], 5.6)
        posts(b, look, 5.7, 6.8, 0, width=0.2)
        braces(b, look, (-0.15, 5.75, -0.5, 6.7), (0.15, 5.75, 0.5, 6.7), width=0.2)
        back = deep + 1.6
        with dyed(b, 0.92, 0.80, 0.80):
            for s in (-1, 1):
                low = [(s * 1.18, -0.25, 5.45), (s * 1.18, back, 5.45), (s * 0.66, back, 6.8), (s * 0.66, -0.15, 6.8)]
                high = [(s * 0.66, -0.15, 6.8), (s * 0.66, back, 6.8), (0, back, 7.65), (0, 0.4, 7.65)]
                for p in (low, high):
                    tiles(b, "roof_brown", p if s > 0 else [p[1], p[0], p[3], p[2]], seed=3 + s)
                b.beam("timber", (s * 1.14, -0.2, 5.45), (s * 0.64, -0.12, 6.78), 0.12, 0.2)
            tiles(b, "roof_brown", [(-0.66, -0.18, 6.8), (0.66, -0.18, 6.8), (0, 0.4, 7.65)], seed=8)
            ridge(b, "roof_brown", (0, 0.35, 7.7), (0, back, 7.7), 0.15)


def old_wing(b, look, end):
    """The narrow house with the steep roof, 4.5 by 7.4 cells, its door in the south gable. end: the north gable is in the open."""
    w, d, peak = 2.25, 3.72, 7.8
    bands = [(look.foot, 0), (look.plaster, 0.45)]
    with side(b, 0, d):
        wall(b, look, bands, [(-w + SKIN, 3.9), (w - SKIN, 3.9)], [Door(-1.1, 1.1, 3.28, 1.8)])
        posts(b, look, 0, 3.45, -1.28, 1.28, width=0.32)
        rails(b, look, -1.4, 1.4, (3.44, 0.28))
        for x0, x1 in ((-w + 0.2, -1.4), (1.4, w - 0.2)):
            rails(b, look, x0, x1, (0.6, 0.34), (1.45, 0.26), (2.42, 0.26))
        wing_gable(b, look, w, peak)
    if end:
        with side(b, 180, d):
            wall(b, look, bands, [(-w + SKIN, 3.9), (w - SKIN, 3.9)], [slit(-0.75, 2.2), slit(0.75, 2.2)])
            posts(b, look, 0.8, 3.6, -1.5, 1.5, width=0.26)
            rails(b, look, -w + 0.2, w - 0.2, (0.62, 0.36), (1.45, 0.28))
            wing_gable(b, look, w, peak)
    pale = ("lattice_glass", (0.80, 0.80, 0.80))
    for angle in (90, 270):
        with side(b, angle, w):
            wall(b, look, bands, [(-d + SKIN, 3.9), (d - SKIN, 3.9)],
                 [Window(x, x + 0.95, 1.78, 2.95, 2, 3, glass=pale) for x in (-1.95, 0.85)])
            rails(b, look, -d + 0.3, d - 0.3, (0.62, 0.36), (1.45, 0.26), (3.75, 0.3))
            posts(b, look, 0.7, 3.65, -2.95, -2.2, -0.72, 0.58, 2.08, 2.95, width=0.24)
            for x0, x1 in ((-d + 0.3, -2.1), (-0.7, 0.5), (2.1, d - 0.3)):
                rails(b, look, x0, x1, (2.42, 0.22))
            braces(b, look, (-3.5, 3.5, -2.4, 1.6), (3.5, 3.5, 2.35, 1.6), (-2.0, 1.3, -1.45, 0.75), (1.95, 1.3, 1.4, 0.75), width=0.22)
    corners(b, look, w, d, -1, 3.9, 0.34)
    with b.within(turn(90)), dyed(b, 0.92, 0.82, 0.84):
        roof(b, -3.9, 3.9, [(-2.42, 3.78), (0, 7.95), (2.42, 3.78)], seed=7)
    for s, y in ((-1, 0.8), (-1, -1.75), (1, -1.75)):
        wing_dormer(b, look, s, y)
    block(b, look.plaster, (-0.98, 2.0, 6.3), (-0.02, 2.8, 8.4), 0.85)
    block(b, look.stone, (-1.02, 1.96, 7.75), (0.02, 2.84, 7.87), 0.9, bottom=True)
    for x, s in ((-0.985, -1), (-0.015, 1)):
        put(b, DARK, [(x, 2.2, 7.95), (x, 2.6, 7.95), (x, 2.6, 8.3), (x, 2.2, 8.3)][::s])
        put(b, look.wood, [(x, 2.0, 8.38), (x, 2.8, 8.38), (x, 2.4, 8.72)][::s])
    with b.within(Matrix.Translation((-0.5, 2.4, 0))), dyed(b, 0.92, 0.82, 0.84):
        roof(b, -0.56, 0.56, [(-0.5, 8.38), (0, 8.78), (0.5, 8.38)], seed=4, top=False, barge=None)


def wing_gable(b, look, w, peak):
    """The steep plaster gable with a round-headed window."""
    rails(b, look, -w + 0.2, w - 0.2, (3.75, 0.3))
    skin(b, look.plaster, [(-w + SKIN, 3.9), (0, peak), (w - SKIN, 3.9)], 3.9)
    glaze(b, look, Window(-0.36, 0.36, 4.2, 5.35, 2, 3, True, rim=0.09))
    posts(b, look, 3.9, 5.6, -0.72, 0.72, width=0.24)
    rails(b, look, -1.2, 1.2, (5.66, 0.25))
    for s in (-1, 1):
        rails(b, look, *sorted((s * 0.8, s * 1.7)), (4.65, 0.24))
    braces(b, look, (0, 5.75, -0.5, 6.45), (0, 5.75, 0.5, 6.45), width=0.2)
    rafters(b, look, w, 4.0, peak, 0.32)


def wing_dormer(b, look, s, y):
    """A small window under a lean-to roof, on the slope that faces east (s = 1) or west."""
    with b.within(turn(90 * s) @ Matrix.Translation((s * y, -1.7, 0))):
        skin(b, look.plaster, [(-0.58, 6.0), (0.58, 6.0)], 4.8)
        glaze(b, look, Window(-0.28, 0.28, 5.15, 5.8, 2, 2, sill=False, rim=0.07))
        posts(b, look, 4.8, 6.0, -0.5, 0.5, width=0.18)
        rails(b, look, -0.58, 0.58, (4.95, 0.16))
        for t in (-1, 1):
            put(b, look.plaster, [(t * 0.58, 0, 4.8), (t * 0.58, 1.1, 4.8), (t * 0.58, 1.1, 6.75), (t * 0.58, 0, 6.0)][::t], shade=0.9)
        with dyed(b, 0.92, 0.80, 0.80):
            tiles(b, "roof_brown", [(-0.66, -0.2, 5.95), (0.66, -0.2, 5.95), (0.66, 1.05, 6.88), (-0.66, 1.05, 6.88)], seed=round(y * 5) + 11)


@stands_for("민가01")
def old_house(b):
    """The old house with a steep wing to the south, a bay window, an awning and a stack on its west gable."""
    with b.within(Matrix.Translation((0.5, 2.8, 0))):
        old_main(b, OLD_HOUSE, True)
    oriel(b, OLD_HOUSE, 1.8, -0.3, 0.8)
    with b.within(Matrix.Translation((-1.85, -2.5, 0))):
        old_wing(b, OLD_HOUSE, False)


@stands_for("민가01-1")
def old_house_alone(b):
    """The same without the wing."""
    with b.within(Matrix.Translation((0.5, 0.4, 0))):
        old_main(b, OLD_HOUSE, False)
    oriel(b, OLD_HOUSE, 1.8, -2.7, 1.1)


@stands_for("민가01-2")
def old_cottage(b):
    """The wing on its own."""
    old_wing(b, OLD_HOUSE, True)


# --- 민가03, the narrow house -------------------------------------------------

@stands_for("민가03")
def narrow_house(b):
    """Tall and narrow, with round windows in its gables; the door with the pointed hood is in the west."""
    # A little to the south, as the original: in places it hides the end of a 민가04 that stands in it.
    with b.within(Matrix.Translation((0, -0.05, 0))):
        narrow_body(b)


def narrow_body(b):
    look, w, d, eaves, peak = PLANK_HOUSE, 2.1, 4.15, 8.6, 11.8
    bands = [(look.foot, 0), (look.plaster, 0.9)]

    def tall(m, leaves=0):
        return Window(m - 0.72, m + 0.72, 5.7, 7.6, 4, 4, leaves=leaves, middle=True)

    def low(a, c, cols):
        return Window(a, c, 1.5, 2.75, cols, 2, middle=cols > 2)

    def storeys(half, openings):
        wall(b, look, bands, [(-half + SKIN, eaves), (half - SKIN, eaves)], openings)
        rails(b, look, -half + 0.3, half - 0.3, (4.48, 0.4), (3.95, 0.14), (8.12, 0.7))
        joists(b, look, -half + 0.35, half - 0.35, 4.14, 0.28, 0.72, 0.34)
        joists(b, look, -half + 0.3, half - 0.3, 8.5, 0.14, 0.72, 0.45)
        braces(b, look, (-half + 0.35, 2.85, -half + 1.2, 3.85), (half - 0.35, 2.85, half - 1.2, 3.85))

    def rail_between(*spans):
        for x0, x1 in spans:
            rails(b, look, x0, x1, (5.86, 0.48))

    for angle, below, leaves in ((0, low(-1.2, 1.05, 4), 0), (180, low(-0.5, 0.5, 2), 0.62)):
        with side(b, angle, d):
            storeys(w, [below, tall(0, leaves)])
            rails(b, look, -w + 0.3, w - 0.3, (0.98, 0.5))
            edge = 1.55 if leaves else 0.85
            rail_between((-w + 0.2, -edge), (edge, w - 0.2))
    with side(b, 90, w):
        storeys(d, [low(-2.8, -0.65, 4), low(0.5, 2.7, 4), tall(-0.1, 0.62)])
        rails(b, look, -d + 0.3, d - 0.3, (0.98, 0.5))
        rail_between((-d + 0.3, -1.6), (1.4, d - 0.3))
        posts(b, look, 4.65, 7.8, -1.95, 1.7, width=0.46)
        braces(b, look, (-0.2, 4.7, -0.75, 5.5), (0, 4.7, 0.55, 5.5), width=0.3)
    with side(b, 270, w):
        storeys(d, [low(-2.75, -1.75, 2), low(1.95, 2.95, 2), tall(-1.72), tall(1.82)])
        for x0, x1 in ((-d + 0.3, -1.1), (1.2, d - 0.3)):
            rails(b, look, x0, x1, (0.98, 0.5))
        rail_between((-d + 0.3, -3.0), (-0.75, 0.85), (3.0, d - 0.3))
        posts(b, look, 4.65, 7.8, -2.95, -0.55, 0.6, 2.98, width=0.46)
        for m in (-1.72, 1.82):
            braces(b, look, (m - 0.08, 4.7, m - 0.6, 5.5), (m + 0.08, 4.7, m + 0.6, 5.5), width=0.28)
        hooded_door(b, look, 0.08)
    for angle in (90, 270):
        with side(b, angle, w):
            skin(b, look.plaster, [(-d + SKIN, eaves), (0, peak), (d - SKIN, eaves)], eaves)
            for s in (-1, 1):
                braces(b, look, (0, 8.8, s * 1.75, 10.35), (s * 3.3, 8.7, s * 2.3, 9.9), width=0.36)
            round_window(b, look, 0, 10.0, 0.5)
            rafters(b, look, d, 8.72, peak, 0.36)
    corners(b, look, w, d, -1, eaves, 0.4)
    with dyed(b, 0.84, 0.80, 0.74):
        roof(b, -2.3, 2.3, [(-4.6, 8.45), (0, 11.8), (4.6, 8.45)], seed=6, top=False)
    brick_ridge(b, look.brick, -2.4, 2.4, 0.33, 11.55, 12.1)


def hooded_door(b, look, x):
    """A plank door with a fan light under a pointed timber hood, flat on the wall."""
    old = (look.wood[0], (1.5, 1.35, 1.1))
    for s in (-1, 1):
        bar(b, old, (x + s * 1.02, 0), (x + s * 1.02, 2.75), 0.34, 0.13)
        bar(b, old, (x + s * 1.28, 2.55), (x, 3.62), 0.34, 0.17)
    put(b, look.plaster, [(x - 0.9, -0.02, 2.6), (x + 0.9, -0.02, 2.6), (x, -0.02, 3.45)], shade=0.8)
    for i in range(6):
        left = x - 0.86 + i * 0.287
        block(b, old, (left, -0.06, 0), (left + 0.26, 0, 2.05), 0.65 + 0.12 * (i * 5 % 3), top=False, grain="turn")
    arc = [(x + 0.8 * math.cos(math.pi * i / 8), 2.05 + 0.55 * math.sin(math.pi * i / 8)) for i in range(9)]
    put(b, ("lattice_glass", 0.65), [(p, -0.04, z) for p, z in arc])
    for p, q in zip(arc, arc[1:]):
        bar(b, look.stone, q, p, 0.14, 0.1)
    for i in (2, 4, 6):
        bar(b, look.stone, (x, 2.05), arc[i], 0.06, 0.07)
    bar(b, old, (x - 0.86, 2.02), (x + 0.86, 2.02), 0.14, 0.11)
    for z in (0.45, 1.5):
        block(b, ("iron", 1.0), (x - 0.8, -0.08, z), (x + 0.55, 0, z + 0.09), bottom=True)
    block(b, ("iron", 1.5), (x + 0.55, -0.1, 0.98), (x + 0.67, 0, 1.1), bottom=True)


def round_window(b, look, x, z, r):
    """A bull's eye in a ring of stone."""
    ring = [(x + r * math.cos(math.pi * i / 6), z + r * math.sin(math.pi * i / 6)) for i in range(12)]
    put(b, ("lattice_glass", 0.6), [(p, -0.04, q) for p, q in ring], [((p - x) / 2, (q - z) / 2) for p, q in ring])
    for p, q in zip(ring, ring[1:] + ring[:1]):
        bar(b, look.stone, q, p, 0.22, 0.12)


# --- 민가04, the house with two towers -----------------------------------------

def stone_window(m, half, low, high, cols, rows=3):
    """A window with bluish panes in a thick frame of stone."""
    return Window(m - half, m + half, low, high, cols, rows, frame="stone", rim=0.12, middle=cols > 2, glass=("lattice_glass", (0.85, 0.98, 1.08)))


@stands_for("민가04")
def red_house(b):
    """Brick between timbers under a red roof, a little tower on each western corner, a stack on an arm in the east."""
    look, w, d, eaves, peak = RED_HOUSE, 4.55, 4.97, 5.25, 10.25
    white = look._replace(frame=("white_wood", (1.1, 1.15, 1.2)))
    blue = ("lattice_glass", (0.80, 0.90, 1.0))
    bands, line = [(look.brick, 0), (look.plaster, 4.2)], [(-d + SKIN, eaves), (d - SKIN, eaves)]
    gable = [(-d + SKIN, eaves), (0, peak), (d - SKIN, eaves)]

    def belts(half, *spans):
        for x0, x1 in spans or [(-half + 0.3, half - 0.3)]:
            rails(b, look, x0, x1, (0.23, 0.46), (1.5, 0.46))
        rails(b, look, -half + 0.3, half - 0.3, (4.18, 0.2), (5.02, 0.44))
        joists(b, look, -half + 0.4, half - 0.4, 4.54, 0.42, 0.66, 0.3)

    with b.within(Matrix.Translation((-0.55, 0, 0))):
        for angle, s in ((0, 1), (180, -1)):
            with side(b, angle, d):
                wall(b, look, bands, [(-w + SKIN, eaves), (w - SKIN, eaves)], [stone_window(s * m, 0.63, 2.2, 3.6, 4) for m in (-0.92, 2.45)])
                belts(w)
                posts(b, look, 0.4, 4.2, -s * 2.85, s * 0.85, width=0.55)
        with side(b, 90, w):
            wall(b, white, bands, line, [Window(-0.5, 0.55, 2.2, 3.65, 2, 2, leaves=0.78, glass=blue),
                                         stone_window(-3.65, 0.3, 2.2, 3.6, 2), stone_window(3.55, 0.3, 2.2, 3.6, 2)])
            belts(d)
            posts(b, look, 0.4, 4.2, -1.75, 1.78, width=0.46)
            skin(b, look.plaster, gable, eaves)
            for m in (-0.85, 0.85):
                glaze(b, white, Window(m - 0.55, m + 0.55, 5.55, 7.2, 3, 4, glass=blue))
            posts(b, look, 5.2, 7.5, -1.8, 0, 1.8, width=0.34)
            posts(b, look, 5.2, 6.9, -2.95, 2.95, width=0.34)
            rails(b, look, -2.4, 2.4, (7.55, 0.42))
            for s in (-1, 1):
                rails(b, look, *sorted((s * 1.9, s * 3.4)), (6.5, 0.36))
            posts(b, look, 7.7, 9.9, 0, width=0.34)
            rafters(b, look, d, 5.35, peak, 0.46)
        with side(b, 270, w):
            wall(b, look, bands, line, [Door(-1.33, 1.38, 3.3, 2.9, ("cream_brick", 0.5)), stone_window(-2.5, 0.3, 2.2, 3.6, 2),
                                        stone_window(2.5, 0.3, 2.2, 3.6, 2)])
            belts(d, (-d + 0.3, -1.4), (1.45, d - 0.3))
            posts(b, look, 0, 3.4, -1.58, 1.62, width=0.46)
            rails(b, look, -1.8, 1.85, (3.52, 0.42))
            skin(b, look.plaster, gable, eaves)
            glaze(b, white, Window(-0.55, 0.55, 5.85, 7.45, 2, 2, leaves=0.85, glass=blue))
            posts(b, look, 5.2, 7.7, -2.1, 2.1, width=0.34)
            posts(b, look, 5.2, 6.7, -3.1, 3.1, width=0.34)
            for s in (-1, 1):
                rails(b, look, *sorted((s * 1.75, s * 3.2)), (6.7, 0.34))
            rails(b, look, -1.6, 1.6, (8.3, 0.46))
            rafters(b, look, d, 5.35, peak, 0.46)
        corners(b, look, w, d, -1, eaves, 0.44)
        with dyed(b, 0.60, 0.68, 1.3):
            roof(b, -5.02, 4.86, [(-5.4, 4.92), (0, 10.4), (5.4, 4.92)], "roof_orange", seed=4)  # no further: a 민가03 stands across this end at (276, 188)
    for s in (-1, 1):
        corner_tower(b, look, white, s)
    arm_chimney(b, look)


def corner_tower(b, look, white, s):
    """One of the towers: south (s = -1) or north of the house, its roof falling outwards."""
    w, d = 1.55, 1.4
    with b.within(Matrix.Translation((-5.15, s * 5.0, 0))):
        with side(b, 0 if s < 0 else 180, d):
            wall(b, white, [(look.plaster, 0)], [(-w + SKIN, 5.0), (w - SKIN, 5.0)],
                 [Window(-0.6, 0.6, 2.65, 4.45, 3, 4, glass=("lattice_glass", (0.80, 0.90, 1.0)))])
            rails(b, look, -w + 0.2, w - 0.2, (0.24, 0.48), (2.25, 0.46), (4.85, 0.36))
            posts(b, look, 0.4, 2.1, -0.45, 0.45, width=0.42)
            posts(b, look, 2.4, 4.7, -0.95, 0.95, width=0.2)
        for angle in (90, 270):
            with side(b, angle, w):
                up = s * (1 if angle == 270 else -1)  # on which side the roof is high
                z0, z1 = (5.0, 7.8) if up > 0 else (7.8, 5.0)
                wall(b, look, [(look.plaster, 0)], [(-d + SKIN, z0), (d - SKIN, z1)], [slit(-0.58, 2.95, 1.05), slit(0.58, 2.95, 1.05)])
                rails(b, look, -d + 0.2, d - 0.2, (0.24, 0.48), (2.25, 0.46), (4.85, 0.4))
                posts(b, look, 0.4, 2.1, -0.35, 0.35, width=0.4)
                bar(b, look.wood, (-d, z0 - 0.12), (d, z1 - 0.12), 0.4, SKIN + 0.01)
                posts(b, look, 4.9, 7.5, up * (d - 0.25), width=0.4)
                braces(b, look, (up * -0.7, 5.0, up * 0.75, 6.6), width=0.26)
        with side(b, 180 if s < 0 else 0, d):  # towards the house; its top shows over the roof
            skin(b, look.plaster, [(-w + SKIN, 7.8), (w - SKIN, 7.8)], 0)
            rails(b, look, -w + 0.1, w - 0.1, (7.6, 0.36), (6.6, 0.3))
        corners(b, look, w, d, -1, 5.0, 0.36)
        for x in (-w, w - 0.36):  # the corners towards the house go on to the roof
            y0, y1 = sorted((-s * d, -s * (d - 0.3)))
            block(b, look.wood, (x, y0, 5.0), (x + 0.36, y1, 7.6), grain="turn")
        out, into = s * (d + 0.06), -s * (d + 0.04)
        edge = [(-w - 0.08, out, 4.95), (w + 0.08, out, 4.95), (w + 0.08, into, 7.85), (-w - 0.08, into, 7.85)]
        with dyed(b, 0.60, 0.68, 1.3):
            tiles(b, "roof_orange", edge if s < 0 else [edge[1], edge[0], edge[3], edge[2]], seed=6 + s)
            ridge(b, "roof_orange", (-w - 0.1, into, 7.88), (w + 0.1, into, 7.88), 0.16)


def arm_chimney(b, look):
    """The stack that comes out of the east gable on an arm, with a wide head that is open to both sides."""
    block(b, look.brick, (3.9, -0.6, 7.4), (6.6, 0.8, 8.6), 0.92, bottom=True)
    block(b, look.brick, (5.42, -0.6, 8.6), (6.6, 0.8, 10.15), top=False)
    for z in (8.6, 7.4):
        block(b, look.stone, (5.36, -0.66, z - 0.06), (6.66, 0.86, z + 0.1), bottom=True)
    block(b, look.brick, (5.36, -1.6, 10.12), (6.7, 1.75, 11.3), bottom=True)
    block(b, look.brick, (5.3, -1.66, 11.24), (6.76, 1.81, 11.4), 0.85, bottom=True)
    for y, s in ((-1.61, 1), (1.76, -1)):
        put(b, DARK, [(5.62, y, 10.38), (6.45, y, 10.38), (6.45, y, 11.12), (5.62, y, 11.12)][::s])
    for y in (-0.25, 0.45):
        b.beam("timber", (4.0, y, 6.6), (5.5, y, 7.36), 0.2, 0.24)


# --- 창고, the storehouse -----------------------------------------------------

def vents(b, *places):
    """Dark holes a brick wide under a little lintel."""
    for x, z in places:
        put(b, DARK, [(x - 0.14, -0.012, z - 0.2), (x + 0.14, -0.012, z - 0.2), (x + 0.14, -0.012, z + 0.2), (x - 0.14, -0.012, z + 0.2)])
        block(b, ("carved", (0.55, 0.5, 0.42)), (x - 0.22, -0.06, z + 0.2), (x + 0.22, 0, z + 0.3), bottom=True)


def fan_light(b, look, x, z, r):
    """A half-round window."""
    arc = [(x + r * math.cos(math.pi * i / 8), z + r * math.sin(math.pi * i / 8)) for i in range(9)]
    put(b, ("lattice_glass", 0.65), [(p, -0.03, q) for p, q in arc])
    for p, q in zip(arc, arc[1:]):
        bar(b, look.stone, q, p, 0.16, 0.1)
    bar(b, look.stone, (x - r, z), (x + r, z), 0.14, 0.1)
    for i in (2, 3, 4, 5, 6):
        bar(b, look.stone, (arc[i][0], z), arc[i], 0.05, 0.06)
    bar(b, look.stone, (x - r * 0.85, z + r * 0.48), (x + r * 0.85, z + r * 0.48), 0.05, 0.065)


@stands_for("창고")
def storehouse(b):
    """Brown brick, narrower at the top, under one slope of tiles; a deep doorway, stone-framed windows."""
    look, wide, narrow = STORE, 4.0, 3.6

    def pane(m, low):
        return Window(m - 0.42, m + 0.42, low, low + 1.42, 2, 4, hood=True, sill=False, rim=0.08)

    def end(top, openings):
        """A wall that gets narrower, with what front and back have in common."""
        edge = [(-wide + SKIN, 0.0), (-narrow + SKIN, top), (narrow - SKIN, top), (wide - SKIN, 0.0)]
        wall(b, look, [(look.brick, 0)], edge, openings)
        for s in (-1, 1):
            bar(b, look.wood, (s * (wide - 0.2), 0), (s * (narrow - 0.2), top), 0.4, SKIN, 0.35)
            braces(b, look, (s * 3.45, top - 1.95, s * 1.85, top - 0.4), (s * 0.15, top - 2.0, s * 1.75, top - 0.4), width=0.36)
        rails(b, look, -narrow + 0.1, narrow - 0.1, (top - 0.2, 0.4), (4.52, 0.42))
        posts(b, look, 5.45, top - 0.3, 0, width=0.4)
        fan_light(b, look, 0, 4.82, 0.68)

    with side(b, 0, 4.0):
        end(8.6, [Door(-2.68, -0.12, 3.58, 4.0, (look.brick[0], (0.6, 0.5, 0.42)), (look.brick[0], (0.55, 0.46, 0.38))),
                  pane(-1.82, 5.6), pane(1.85, 5.6), pane(1.93, 1.15)])
        posts(b, look, 0, 3.65, -2.88, 0.12, width=0.4)
        rails(b, look, -3.1, 0.35, (3.8, 0.42))
        for x0, x1 in ((0.3, 3.6), (-3.6, -3.0)):
            rails(b, look, x0, x1, (0.2, 0.36), (0.68, 0.4))
        vents(b, (0.92, 3.5), (2.75, 3.5))
    with side(b, 180, 4.07):
        end(8.0, [pane(0, 2.05)])
        posts(b, look, 0.8, 4.35, -1.5, 1.52, width=0.36)
        rails(b, look, -3.6, 3.6, (0.2, 0.36), (0.68, 0.4))
        vents(b, (-1.75, 6.4), (1.8, 6.4))
    for s in (-1, 1):
        foot, head = s * (wide - SKIN - INSET), s * (narrow - SKIN - INSET)
        with leaning(b, (foot, -s * 3.95, 0), (foot, s * 3.95, 0), (head, 0, 8.3)):
            left, right = (8.6, 8.0)[::s]
            skin(b, look.brick, [(-3.95, left), (3.95, right)], 0)
            rails(b, look, -3.8, 3.8, (0.2, 0.36), (0.75, 0.4), (4.55, 0.4))
            bar(b, look.wood, (-3.9, left - 0.2), (3.9, right - 0.2), 0.4, SKIN - 0.02)
            posts(b, look, 0, 7.8, -3.75, 3.75, width=0.38)
            braces(b, look, (-3.6, left - 1.6, -2.5, left - 0.4), (3.6, right - 1.6, 2.5, right - 0.4), width=0.3)
            vents(b, (-1.9 * s, 6.4), (2.25 * s, 6.4))
    with dyed(b, 0.84, 0.78, 0.72):
        tiles(b, "roof_brown", [(3.9, 4.5, 8.32), (-3.9, 4.5, 8.32), (-3.9, -4.5, 9.02), (3.9, -4.5, 9.02)], seed=3)
    for x in (-3.84, 3.84):  # the boards round the slope
        b.beam("timber", (x, -4.5, 8.86), (x, 4.5, 8.16), 0.14, 0.42)
    b.box("timber", (-3.9, -4.52, 8.66), (3.9, -4.38, 9.1), bottom=True)
    b.box("timber", (-3.9, 4.38, 7.95), (3.9, 4.5, 8.3), bottom=True)


# --- 여관, the inn -------------------------------------------------------------

def french_window(x):
    """A tall window of the upper floor; french_head() adds the rest."""
    return Window(x - 0.72, x + 0.72, 6.1, 8.45, 4, 5, leaves=0.78, middle=True, sill=False, rim=0.09, glass=("lattice_glass", (0.75, 0.85, 0.98)))


def french_head(b, look, x):
    """The louvred fan over a tall window and the white panels under it."""
    for k in (-1, 1):
        block(b, look.leaf, (x + k * 0.4 - 0.36, -0.06, 5.62), (x + k * 0.4 + 0.36, 0, 5.98), bottom=True)
    block(b, look.leaf, (x - 0.85, -0.1, 5.5), (x + 0.85, 0, 5.62), 0.85, bottom=True)
    r, foot = 0.78, 8.62
    arc = [(x + r * math.cos(math.pi * i / 8), foot + r * 1.15 * math.sin(math.pi * i / 8)) for i in range(9)]
    put(b, look.leaf, [(p, -0.03, z) for p, z in arc], shade=0.62)
    for i in (2, 4, 6):
        bar(b, look.leaf, (x, foot), arc[i], 0.07, 0.07)
    for i in (1, 2, 3):
        z = foot + 0.21 * i
        half = r * math.sqrt(max(0, 1 - ((z - foot) / (r * 1.15)) ** 2)) - 0.06
        put(b, look.leaf, [(x - half, -0.06, z), (x + half, -0.06, z), (x + half, -0.035, z + 0.1), (x - half, -0.035, z + 0.1)], shade=0.8)
    for p, q in zip(arc, arc[1:]):
        bar(b, look.stone, q, p, 0.24, 0.14)
    block(b, look.stone, (x - 0.14, -0.18, 9.4), (x + 0.14, 0, 9.78), bottom=True)
    block(b, look.leaf, (x - 0.82, -0.08, 8.54), (x + 0.82, 0, 8.68), 0.9, bottom=True)


@stands_for("여관")
def inn(b):
    """The inn: a long stone house with a stair tower in the south and a balcony on a buttress in the east."""
    look = INN
    with b.within(Matrix.Translation((-2.35, 2.05, 0))):
        inn_house(b, look, 3.15, 7.25)
    for y0, y1, t0, t1, z in ((1.3, 3.7, 1.65, 3.3, 16.5), (3.72, 6.1, 4.0, 5.72, 17.7)):
        stack(b, look.foot, (-3.55, -1.2, y0, y1, 13.6), (-3.5, -1.25, y0 + 0.04, y1 - 0.04, 14.35), 0.75, top=False)
        stack(b, look.brick, (-3.5, -1.25, y0 + 0.04, y1 - 0.04, 14.35), (-3.2, -1.5, t0, t1, z - 0.1), top=False)
        block(b, look.stone, (-3.28, t0 - 0.08, z - 0.12), (-1.42, t1 + 0.08, z + 0.12), bottom=True)
        block(b, DARK, (-2.95, t0 + 0.3, z + 0.1), (-1.75, t1 - 0.3, z + 0.14))
    stair_tower(b, look)
    balcony(b, look)


def inn_house(b, look, w, d):
    """The long body round the origin, 2w by 2d, its ridge from south to north."""
    bands, line = [(look.foot, 0), (look.brick, 1.3)], [(-d + SKIN, 10.6), (d - SKIN, 10.6)]

    def tiny(m):
        return Window(m - 0.26, m + 0.26, 3.3, 4.25, 2, 2, frame="stone", rim=0.06, sill=False)

    with side(b, 270, w):
        wall(b, look, bands, line, [Door(-6.05, -3.15, 3.8, 3.3), french_window(-3.85), french_window(4.1), stone_window(0.15, 0.52, 6.2, 7.7, 4),
                                    stone_window(0.15, 0.52, 2.2, 3.7, 4), stone_window(4.15, 0.52, 2.2, 3.7, 4)])
        for x in (-3.85, 4.1):
            french_head(b, look, x)
        for x0, x1 in ((-d + 0.4, -6.3), (-2.9, d - 0.4)):
            rails(b, look, x0, x1, (0.25, 0.5))
        rails(b, look, -d + 0.4, d - 0.4, (5.05, 0.5), (10.35, 0.5))
        posts(b, look, 0, 4.05, -6.3, -2.9, width=0.46)
        rails(b, look, -6.5, -2.7, (4.12, 0.5))
    with side(b, 90, w):
        wall(b, look, bands, line, [Door(-6.45, -3.25, 8.7, 3.0, ("castle_stone", 0.6), DARK, 5.83), french_window(3.65),
                                    stone_window(-1.6, 0.28, 6.5, 7.8, 2), stone_window(0.55, 0.28, 6.5, 7.8, 2),
                                    stone_window(0.25, 0.36, 2.2, 4.1, 2), stone_window(4.35, 0.36, 2.2, 4.1, 2), tiny(-1.86), tiny(2.41)])
        french_head(b, look, 3.65)
        rails(b, look, -d + 0.4, d - 0.4, (0.25, 0.5), (10.35, 0.5))
        rails(b, look, -3.1, d - 0.4, (5.05, 0.5))
        posts(b, look, 5.3, 10.2, -3.0, width=0.44)
        posts(b, look, 5.8, 8.9, -6.62, width=0.3)
        rails(b, look, -6.75, -3.2, (8.9, 0.36))
    top = [(-w + SKIN, 10.6), (-1.65, 13.35), (1.7, 13.35), (w - SKIN, 10.6)]
    with side(b, 180, d):
        wall(b, look, bands, [(-w + SKIN, 10.6), (w - SKIN, 10.6)], [stone_window(0, 0.6, 2.3, 3.85, 4), french_window(0.05)])
        french_head(b, look, 0.05)
        rails(b, look, -w + 0.4, w - 0.4, (0.25, 0.5), (5.05, 0.5), (10.8, 0.5))
        skin(b, look.brick, top, 10.6)
        posts(b, look, 11.0, 13.3, 0, width=0.6)
        braces(b, look, (-0.4, 11.0, -1.75, 13.2), (0.4, 11.0, 1.75, 13.2), width=0.4)
    with side(b, 0, d):  # shows over the tower's shoulders
        skin(b, look.brick, top, 9.9)
    corners(b, look, w, d, -1, 10.6, 0.46)
    with b.within(turn(90)), dyed(b, 0.84, 0.74, 0.66):
        inn_roof(b, -7.32, 7.28)


def inn_roof(b, x0, x1):
    """Two steep slopes and a flat top, in larger tiles; in a frame whose x runs along the house."""
    (a, za), (c, zc), (e, ze), (g, zg) = profile = [(-3.75, 10.45), (-1.88, 13.68), (1.92, 13.68), (3.75, 10.45)]
    size = {"width": 0.62, "course": 0.5}
    tiles(b, "roof_brown", [(x0, a, za), (x1, a, za), (x1, c, zc), (x0, c, zc)], seed=81, **size)
    tiles(b, "roof_brown", [(x1, g, zg), (x0, g, zg), (x0, e, ze), (x1, e, ze)], seed=82, **size)
    tiles(b, "roof_brown", [(x0, c, zc), (x1, c, zc), (x1, e, ze), (x0, e, ze)], seed=83, **size)
    for (y0, z0), (y1, z1) in zip(profile, profile[1:]):
        for x in (x0, x1):
            b.beam("timber", (x, y0, z0 - 0.1), (x, y1, z1 - 0.1), 0.16, 0.4)
    for y in (c, e):
        ridge(b, "roof_brown", (x0, y, zc + 0.04), (x1, y, zc + 0.04), 0.17)


FOOT = [(-5.6, -5.1), (-5.6, -7.4), (-3.7, -9.3), (-1.05, -9.3), (0.82, -7.4), (0.82, -5.1)]
SHOULDER = [(-5.5, -5.1), (-5.5, -7.2), (-3.75, -8.9), (-1.05, -8.9), (0.8, -7.2), (0.8, -5.1)]  # 10 cells up
UPPER = [(-4.8, -5.1), (-4.8, -7.2), (-3.35, -8.7), (-1.3, -8.7), (0.15, -7.2), (0.15, -5.1)]


def stair_tower(b, look):
    """Five sides of an octagon against the south gable, a narrower storey on top, a helmet roof with a gilded frieze."""
    def at(z):
        return [(p[0] + (q[0] - p[0]) * z / 10, p[1] + (q[1] - p[1]) * z / 10) for p, q in zip(FOOT, SHOULDER)]

    def body(paint, low, z0, high, z1):
        for i in range(5):
            put(b, paint, [(*low[i], z0), (*low[i + 1], z0), (*high[i + 1], z1), (*high[i], z1)])

    def belt(low, z0, high, z1, out=0.06):
        """A timber course that stands a little out, closed above and below."""
        def grow(ring):
            return [(x + (x + 2.35) * out / 3.1, y + (y + 5.1) * out / 3.8) for x, y in ring]
        body(look.wood, grow(low), z0, grow(high), z1)
        for inner, z, way in ((high, z1, 1), (low, z0, -1)):
            outer = grow(inner)
            for i in range(5):
                put(b, look.wood, [(*outer[i], z), (*outer[i + 1], z), (*inner[i + 1], z), (*inner[i], z)][::way])

    body(look.foot, at(-1), -1, at(1.5), 1.5)
    body(look.brick, at(1.5), 1.5, at(10), 10)
    for z0, z1 in ((0.05, 0.6), (0.85, 1.35), (4.8, 5.25), (9.5, 10.0)):
        belt(at(z0), z0, at(z1), z1)
    put(b, look.stone, [(*p, 9.99) for p in SHOULDER], shade=0.8)
    body(look.brick, UPPER, 9.95, UPPER, 13.85)
    belt(UPPER, 9.97, UPPER, 10.5), belt(UPPER, 13.25, UPPER, 13.88)

    def middle(ring, i):
        return [(ring[i][k] + ring[i + 1][k]) / 2 for k in (0, 1)]
    for i in (0, 2, 4):
        with leaning(b, (*FOOT[i], 0), (*FOOT[i + 1], 0), (*middle(SHOULDER, i), 10)):
            glaze(b, look, stone_window(0, 0.5, 2.25, 3.6, 4))
            glaze(b, look, stone_window(0, 0.5, 6.4, 7.75, 4))
    for i in range(5):
        z = 11.05 if i % 2 else 11.85
        with leaning(b, (*UPPER[i], 0), (*UPPER[i + 1], 0), (*middle(UPPER, i), 10)):
            glaze(b, look, Window(-0.34, 0.34, z, z + 1.0, 2, 2, frame="wood", rim=0.08, sill=False))
    helmet(b)


def helmet(b):
    """The eight-sided roof: the original's frieze at the foot and round the top, small tiles between."""
    x, y, k = -2.3, -6.3, math.cos(math.pi / 8)

    def ring(half):
        return kit.ring(8, half / k, None, x, y)

    def frieze(r0, z0, r1, z1, wide):
        low, high = ring(r0), ring(r1)
        for i in range(8):
            j = (i + 1) % 8
            b.quad("pron_inn_frieze", (*low[i], z0), (*low[j], z0), (*high[j], z1), (*high[i], z1), (0, wide))

    put(b, INN.wood, [(*p, 13.82) for p in reversed(ring(2.5))], shade=0.6)
    frieze(2.5, 13.82, 2.44, 14.6, 1)
    with dyed(b, 0.84, 0.74, 0.66):
        profile = [(r / k, z) for r, z in ((2.47, 14.6), (2.33, 15.8), (1.95, 17.2), (1.22, 18.02))]
        kit.round_roof(b, 8, profile, x=x, y=y, seed=5, width=0.5)
    frieze(1.25, 18.0, 0.68, 18.6, 0.5)
    put(b, ("roof_brown", 0.7), [(*p, 18.6) for p in ring(0.68)])


def balcony(b, look):
    """The deck at the upper floor on a stone buttress, white pennants under its edge; its eastern end is open as in the original."""
    x0, x1, y0, y1, z = 0.75, 6.1, -4.6, -1.0, 5.8
    cheeks = [[(x0, 0), (3.0, 0), (3.0, 2.2), (x0, 2.2)], [(x0, 2.2), (3.0, 2.2), (3.7, 3.6), (x0, 3.6)],
              [(x0, 3.6), (3.7, 3.6), (x1, 4.5), (x1, 5.25), (x0, 5.25)]]
    for part in cheeks:
        put(b, look.brick, [(x, y0 + 0.04, h) for x, h in part])
        put(b, look.brick, [(x, y1 - 0.04, h) for x, h in reversed(part)])
    under = [(3.0, 0), (3.0, 2.2), (3.7, 3.6), (x1, 4.5), (x1, 5.25)]
    for (p, ph), (q, qh) in zip(under, under[1:]):
        put(b, look.brick, [(p, y0 + 0.04, ph), (p, y1 - 0.04, ph), (q, y1 - 0.04, qh), (q, y0 + 0.04, qh)], shade=0.85)
    block(b, look.wood, (x0, y0, 0), (3.04, y1, 0.45))
    block(b, look.wood, (x0, y0, 5.25), (x1, y1, z - 0.02), 0.9, bottom=True, top=False)
    put(b, ("planks", 0.85), [(x0 - 0.1, y0, z), (x1, y0, z), (x1, y1, z), (x0 - 0.1, y1, z)])
    for y, s in ((y0, 1), (y1, -1)):
        for i in range(11):
            x = x0 + 0.1 + (x1 - x0 - 0.1) * i / 11
            put(b, ("cloth_white", 1.0), [(x, y - s * 0.03, 5.3), (x + 0.22, y - s * 0.03, 4.98), (x + 0.44, y - s * 0.03, 5.3)][::s])
        ya, yc = sorted((y, y + s * 0.2))
        block(b, look.wood, (x0, ya, z + 0.1), (x1, yc, z + 0.62), bottom=True)
        block(b, look.wood, (x0, ya, 7.48), (x1, yc, 7.92), bottom=True)
        for i in range(6):
            x = x0 + 0.1 + (x1 - x0 - 0.45) * i / 5
            block(b, look.wood, (x, ya + 0.03, z + 0.6), (x + 0.34, yc - 0.03, 7.5), 0.8 + 0.1 * (i % 3), top=False, grain="turn")
