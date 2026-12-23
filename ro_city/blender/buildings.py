"""Payon's buildings in Chinese styles, one function for each original model.

MODELS maps the original model's file name to a function that fills a Builder.
Each stands where the original stood, so its walls, doors, gates and decks
keep the original's places and heights: the walk cells and the server do not
change (docs/2-dev/24-city/241-payon-city-plan.md section 4).

Each is the original's own kind of building with more detail: old tiled halls,
and homes, shops and walls of mud under straw.
"""
import math
import random

from mathutils import Matrix, Vector

from builder import MATERIALS, turn
import payon_look  # noqa: F401  (the photographs and finish Payon's buildings use)
from roofs import Roof, beast_row, fringe, spire_roof, thatch_roof
from walls import (around, board, bracket, column, doorway, facade, mud_house, mud_wall, platform, prism, railing, stairs,
                   stone_courses, stone_railing)

MODELS = {}


def stands_for(*names):
    def keep(function):
        for name in names:
            MODELS[name] = function
        return function
    return keep


def storey(b, w, d, z0, z1, bays, style, door=None, sill=0.0, radius=0.34, brackets=True, solid=None, solid_sides=(),
           columns=True, deep=0.9):
    """Four walls. bays: (along x, along y); door: {side: bay}; sides run south, east, north, west."""
    door = door or {}

    def side(i, long):
        facade(b, long, z0, z1, bays[i % 2], style, door.get(i), columns, radius, brackets, 0 if i in door else sill, solid,
               "all" if i in solid_sides else (), deep)
    around(b, w, d, side)
    b.face("dark", [(-w / 2 + 0.2, -d / 2 + 0.2, z1), (w / 2 - 0.2, -d / 2 + 0.2, z1),
                    (w / 2 - 0.2, d / 2 - 0.2, z1), (-w / 2 + 0.2, d / 2 - 0.2, z1)])


# --- palace ---------------------------------------------------------------

GOLD_LATTICE = 15 / 7  # the picture holds 7 of the 15 rows of a leaf's lattice


GOLD = (0.95, 0.84, 0.62)  # the yellow of its frames


def golden_leaf(b, x0, x1, z0, z1, skirt=0.0):
    """A leaf of the palace's doors, facing -y at y = 0: a yellow frame with dark blue corners round a lattice, and
    under it, where `skirt` is above 0 (its height), two blue boards."""
    side, wide = 0.11 * (x1 - x0), x1 - x0
    low = z0 + skirt
    b.tint = GOLD
    for p, q in ((x0, x0 + side), (x1 - side, x1)):
        b.box("pay_gold_wood", (p, -0.1, z0), (q, 0, z1))
    for p, q in ((z1 - 0.24, z1), (low, low + 0.26)):
        b.box("pay_gold_wood", (x0 + side, -0.09, p), (x1 - side, 0, q), bottom=True)
    b.tint = (0.80, 0.75, 0.66)
    b.quad("lattice_pay_gold", (x0 + side, -0.03, low + 0.26), (x1 - side, -0.03, low + 0.26), (x1 - side, -0.03, z1 - 0.24),
           (x0 + side, -0.03, z1 - 0.24), (0, 1), (0, GOLD_LATTICE))
    b.tint = (0.42, 0.40, 0.46)
    k = min(0.3, wide * 0.2)
    for x, s in ((x0, 1), (x1, -1)):
        for z, t in ((z1, -1), (low, 1)):
            prism(b, "pay_blue_wood", [(x, z), (x + s * k, z), (x + s * k * 0.45, z + t * k * 0.45), (x, z + t * k)], -0.125, -0.08, 0.015)
    b.tint = 1.0
    if skirt:
        third = skirt / 7
        b.tint = GOLD
        b.face("pay_gold_wood", [(x0, -0.02, z0), (x1, -0.02, z0), (x1, -0.02, low), (x0, -0.02, low)])
        for z in (z0, z0 + third * 3.25, low - third * 0.6):
            b.box("pay_gold_wood", (x0 + side, -0.09, z), (x1 - side, 0, z + third * 0.6), bottom=True)
        b.tint = 0.86
        for z in (z0 + third * 0.6, z0 + third * 3.85):
            b.box("pay_blue_wood", (x0 + side + 0.03, -0.07, z + 0.03), (x1 - side - 0.03, 0, z + third * 2.6), bottom=True)
        b.tint = 1.0


def painted_beams(b, x0, x1, z0, z1):
    """The two painted beams over a bay, facing -y at y = 0."""
    mid = z0 + (z1 - z0) * 0.48
    for name, low, high, out in (("pay_dancheong_b", z0, mid - 0.04, 0.1), ("pay_dancheong_a", mid + 0.04, z1, 0.18)):
        b.box("dark_wood", (x0, -out + 0.02, low), (x1, 0, high), bottom=True)
        b.quad(name, (x0, -out, low + 0.02), (x1, -out, low + 0.02), (x1, -out, high - 0.02), (x0, -out, high - 0.02))


def hall_top(b, x0, x1, boards, z=5.15):
    """What runs over the doors of the great hall: a red lintel, a row of framed boards, the painted beams."""
    b.box("red_wood", (x0, -0.16, z), (x1, 0, z + 0.27), bottom=True)
    b.face("pay_gold_wood", [(x0, -0.02, z + 0.27), (x1, -0.02, z + 0.27), (x1, -0.02, 6.1), (x0, -0.02, 6.1)])
    for low in (z + 0.27, 5.98):
        b.box("pay_gold_wood", (x0, -0.1, low), (x1, 0, low + 0.1), bottom=True)
    step = (x1 - x0) / boards
    for i in range(boards):
        p, q = x0 + i * step, x0 + (i + 1) * step
        b.box("pay_gold_wood", (p, -0.1, z + 0.37), (p + 0.06, 0, 5.98))
        b.box("pay_gold_wood", (q - 0.06, -0.1, z + 0.37), (q, 0, 5.98))
        b.tint = (0.95, 0.85, 0.35)
        b.box("brown_wood", (p + 0.08, -0.06, z + 0.4), (q - 0.08, 0, 5.95))
        b.tint = 1.0
    painted_beams(b, x0, x1, 6.12, 7.7)


def hall_doors(b, x0, x1, leaves):
    """Closed doors between two posts of the great hall, facing -y at y = 0, their threshold at 0.4."""
    b.face("red_wood", [(x0, 0, 0.4), (x1, 0, 0.4), (x1, 0, 7.7), (x0, 0, 7.7)])
    for low, high, out in ((0.4, 0.74, 0.16), (0.74, 0.95, 0.1), (1.3, 1.5, 0.12)):
        b.box("red_wood", (x0, -out, low), (x1, 0, high))
    wide = (x1 - x0) / leaves
    for i in range(leaves):
        p, q = x0 + i * wide, x0 + (i + 1) * wide
        b.box("red_wood", (p - (0.09 if i else 0), -0.1, 0.95), (p + 0.09, 0, 1.3))
        b.box("pay_blue_wood", (p + 0.13, -0.06, 0.98), (q - 0.13, 0, 1.27), bottom=True)
        golden_leaf(b, p + 0.02, q - 0.02, 1.5, 5.15)
    b.box("red_wood", (x1 - 0.09, -0.1, 0.95), (x1, 0, 1.3))
    hall_top(b, x0, x1, max(2, round((x1 - x0) / 2.1)))


def post(b, x, z0, z1, half=0.38, out=0.26):
    """A square post of the palace's walls, flush with them but for its front."""
    b.box("red_wood", (x - half, -out, z0), (x + half, 0.05, z1))


@stands_for("궁1")
def palace_hall(b):
    """The great hall: double eaves, hip-and-gable; four bays of painted doors in front, the middle two open."""
    w, d, foot = 28.0, 16.0, 0.4
    b.box("stone", (-14.3, -8.2, -1), (14.3, 8.2, foot - 0.02))
    b.tint = 0.86
    for s, long, out in ((0, 29.2, 8.5), (90, 17.0, 14.6), (180, 29.2, 8.5), (270, 17.0, 14.6)):  # the slabs round it
        n = round(long / 2.9)
        with b.within(turn(s)):
            for i in range(n):
                b.box("stone", (-long / 2 + long * i / n + 0.015, -out, -1), (-long / 2 + long * (i + 1) / n - 0.015, -out + 0.62, foot))
    for i in range(3):  # and before the doors
        b.box("stone", (-4.3 + 8.6 * i / 3 + 0.015, -9.4, -1), (-4.3 + 8.6 * (i + 1) / 3 - 0.015, -8.5, foot))
    b.tint = 1.0

    def lower(side, long):
        half = long / 2
        if side % 2:
            bays = [(-half, -2, 4), (-2, 2, 2), (2, half, 4)]
        elif side:
            bays = [(-half, -7, 4), (-7, 0, 4), (0, 7, 4), (7, half, 4)]
        else:
            bays = [(-half, -7, 4), (-7, -3.25, 2), (3.25, 7, 2), (7, half, 4)]
        for x in {x for bay in bays for x in bay[:2]}:
            post(b, max(-half + 0.3, min(half - 0.3, x)), foot, 7.7, 0.28 if abs(x) == 3.25 else 0.38)
        for x0, x1, leaves in bays:
            hall_doors(b, x0 + (0.62 if x0 == -half else 0.28 if x0 == 3.25 else 0.38),
                       x1 - (0.62 if x1 == half else 0.28 if x1 == -3.25 else 0.38), leaves)
        if side:
            return
        a, c, top, deep = -2.97, 2.97, 5.15, 0.9  # the way in
        b.quad("dark", (a, deep, foot), (c, deep, foot), (c, deep, top), (a, deep, top))
        b.box("iron", (-0.03, deep - 0.04, foot), (0.03, deep, top))
        b.quad("red_wood", (a, 0, foot), (a, deep, foot), (a, deep, top), (a, 0, top))
        b.quad("red_wood", (c, deep, foot), (c, 0, foot), (c, 0, top), (c, deep, top))
        b.tint = 0.86
        b.box("stone", (a, -0.1, 0), (c, deep, foot + 0.03))
        b.tint = 1.0
        hall_top(b, a, c, 4)
        for s in (-1, 1):  # its two leaves stand open, out over the step
            with b.within(turn(-s * 41, s * 2.9, -0.02)):
                for face in (0, 180):
                    with b.within(turn(face, s * 0.8)):
                        golden_leaf(b, -0.8, 0.8, foot + 0.02, 5.18, 1.05)
    around(b, w, d, lower)
    Roof(32.4, 21.0, 6.9, 3.8, inset=4.5, lift=1.1).build(b, beasts=5)

    def upper(side, long):
        half, z0, z1 = long / 2, 10.4, 15.0
        bays = [(-half, half)] if side % 2 else [(-half, -4.3), (-4.3, 4.3), (4.3, half)]
        b.face("red_wood", [(-half, 0, z0), (half, 0, z0), (half, 0, z1), (-half, 0, z1)])
        for x in {x for bay in bays for x in bay}:
            post(b, max(-half + 0.3, min(half - 0.3, x)), z0, z1)
        for x0, x1 in bays:
            a, c = x0 + (0.62 if x0 == -half else 0.38), x1 - (0.62 if x1 == half else 0.38)
            b.box("red_wood", (a, -0.14, z0), (c, 0, 11.05))
            b.box("red_wood", (a, -0.14, 12.6), (c, 0, 12.9), bottom=True)
            painted_beams(b, a, c, 12.92, 14.95)
            panes = 3 if side % 2 else 2
            a, c = a + 0.35, c - 0.35
            for low in (11.05, 12.48):
                b.box("pay_gold_wood", (a, -0.1, low), (c, 0, low + 0.12), bottom=True)
            for i in range(panes + 1):
                x = a + (c - a - 0.14) * i / panes
                b.box("pay_gold_wood", (x, -0.1, 11.17), (x + 0.14, 0, 12.48))
                if i < panes:
                    q = a + (c - a - 0.14) * (i + 1) / panes
                    b.quad("lattice_pay_green", (x + 0.14, -0.03, 11.17), (q, -0.03, 11.17), (q, -0.03, 12.48), (x + 0.14, -0.03, 12.48),
                           (0, 1.5))
    around(b, 23.4, 12.0, upper)
    Roof(29.6, 18.2, 14.1, 7.7, gable=0.42, lift=1.2, curve=0.5).build(b, beasts=6, ridge_height=1.2)
    board(b, "hall", 0, -6.25, 12.15, 4.8, 2.0, 0.5)


@stands_for("중앙궁")
def palace_tower(b):
    """The three-storey tower with a porch before its door."""
    with b.within(turn(0, 0, 1.4)):
        platform(b, 17.6, 12.3, 0.7, "grey_brick", lip=0.08)
        storey(b, 16.8, 11.6, 0.7, 5.0, (5, 3), "tower", {0: 2})
        Roof(19.6, 14.4, 5.4, 3.2, inset=3.0, lift=0.9).build(b, beasts=4)
        storey(b, 13.4, 8.2, 8.3, 11.3, (5, 3), "tower", radius=0.26, sill=0.5)
        for p, q in (((-7.4, -4.8), (7.4, -4.8)), ((7.4, -4.8), (7.4, 4.8)), ((7.4, 4.8), (-7.4, 4.8)), ((-7.4, 4.8), (-7.4, -4.8))):
            railing(b, p, q, 8.5, 0.8)
        Roof(16.0, 10.8, 11.6, 2.4, inset=2.5, lift=0.9).build(b, beasts=3)
        storey(b, 10.6, 5.6, 13.8, 15.8, (5, 3), "tower", radius=0.22, sill=0.4)
        Roof(13.0, 8.6, 16.0, 4.2, gable=0.45, lift=0.9).build(b, beasts=3, ridge_height=0.8)
    for x in (-2.2, 2.2):
        column(b, "red_wood", x, -7.9, 0.1, 5.0, 0.32)
    b.box("beam", (-2.6, -8.1, 4.2), (2.6, -7.7, 5.0), bottom=True)
    for x in (-2.2, 0, 2.2):
        bracket(b, x, -7.9, 5.0)
    with b.within(turn(0, 0, -6.7)):
        Roof(6.0, 3.8, 5.5, 2.1, gable=0.4, lift=0.7, pitch=0.55).build(b, beasts=1, ridge_height=0.6)


def ashlar_tone(rng):
    """The gate's squared stones: tan, some greyer, some greener."""
    k = rng.uniform(0.64, 0.90)
    return tuple(k * c for c in rng.choice(((1.0, 0.98, 1.06), (1.0, 0.98, 1.06), (1.0, 0.94, 0.90), (0.97, 0.99, 0.94), (0.92, 0.90, 0.94))))


def boulder_tone(rng):
    k = rng.uniform(0.86, 1.06)
    return k, k * 0.96, k * 0.90


# Half the way through, from the ground to the crown, as the original's arch runs: (from the middle, height).
GATE_ARCH = [(2.0, -1.0), (2.0, 0.0), (1.95, 2.4), (1.9, 3.0), (1.8, 3.6), (1.55, 4.1), (1.1, 4.6), (0.6, 4.8), (0.0, 4.9)]


def gate_half(z):
    """How far the way through reaches from the middle at a height; 0 above it."""
    for (x0, z0), (x1, z1) in zip(GATE_ARCH, GATE_ARCH[1:]):
        if z0 <= z <= z1:
            return x0 + (x1 - x0) * (z - z0) / (z1 - z0)
    return 0.0


def fret_band(b, x0, x1, z0, z1, out=0.12):
    """A course of brown moulded bricks, facing -y at y = 0."""
    b.quad("pay_fret", (x0, -out, z0), (x1, -out, z0), (x1, -out, z1), (x0, -out, z1), (x0 / 4.6, x1 / 4.6))
    b.face("clay", [(x0, 0, z0), (x1, 0, z0), (x1, -out, z0), (x0, -out, z0)])
    b.face("clay", [(x0, -out, z1), (x1, -out, z1), (x1, 0, z1), (x0, 0, z1)])
    for x, ring in ((x0, 1), (x1, -1)):
        b.face("clay", [(x, 0, z0), (x, -out, z0), (x, -out, z1), (x, 0, z1)][::ring])


def carved_panel(b, x0, x1, z0, z1, v=(0, 1), out=0.12):
    """The brick relief set in the gate's sides and in the way through."""
    b.box("stone", (x0 - 0.04, -out + 0.02, z0 - 0.04), (x1 + 0.04, 0, z1 + 0.04), bottom=True)
    b.quad("pay_carved_panel", (x0, -out, z0), (x1, -out, z0), (x1, -out, z1), (x0, -out, z1), (0, 1), v)


def gate_stones(b, w, high, long):
    """The town gate's base, w wide and `long` deep along y: squared tan stones in pale mortar between two brown bands,
    boulders at its foot and a ring of big stones round the way through."""
    long -= 0.3  # the mortar lies back, so that the stones' faces and not it stand where walkers pass
    rng = random.Random(9)
    ring, foot, low, crown = 0.6, 0.78, 1.14, high - 0.62
    mortar = (0.90, 0.86, 0.76)

    def face(x):
        """Outside the ring at a height."""
        def spans(z0, z1):
            inner = max(gate_half(z0), gate_half(z1))
            reach = inner + ring * 0.62 if inner else 1.1 if z0 < 5.35 else 0.0
            return [(-x, -reach), (reach, x)] if reach else [(-x, x)]
        return spans

    def stones(x, spans, top):
        stone_courses(b, "stone", 0.0, foot, spans, rng, boulder_tone, 0.8, (0.85, 1.3), 0.05, 0.16, 0.1, 0.13)
        stone_courses(b, "pay_ashlar", low, top, spans, rng, ashlar_tone, joint=0.10)
        b.tint = 1.0

    for s in (0, 180):
        with b.within(turn(s) @ Matrix.Translation((0, -long / 2, 0))):
            b.tint = mortar
            for (x0, z0), (x1, z1) in zip(GATE_ARCH, GATE_ARCH[1:]):
                for side in (-1, 1):
                    b.face("white_wall", [(side * x0, 0, z0), (side * w / 2, 0, z0), (side * w / 2, 0, z1), (side * x1, 0, z1)][::side])
            b.face("white_wall", [(-w / 2, 0, GATE_ARCH[-1][1]), (w / 2, 0, GATE_ARCH[-1][1]), (w / 2, 0, high), (-w / 2, 0, high)])
            stones(w / 2 + 0.07, face(w / 2 + 0.07), crown)
            fret_band(b, -w / 2 - 0.12, w / 2 + 0.12, crown, high)
            for side in (-1, 1):
                fret_band(b, *sorted((side * (gate_half(1) + ring * 0.7), side * (w / 2 + 0.12))), foot, low)
            path = [Vector(p) for p in GATE_ARCH[1:]]
            runs = [0.0]
            for p, q in zip(path, path[1:]):
                runs.append(runs[-1] + (q - p).length)

            def along(run, out):
                i = next((i for i in range(1, len(runs)) if run <= runs[i]), len(runs) - 1)
                p, q = path[i - 1], path[i]
                at = p.lerp(q, (run - runs[i - 1]) / (runs[i] - runs[i - 1]))
                way = (path[min(i + 1, len(path) - 1)] - path[max(i - 2, 0)]).normalized()
                return at + Vector((way.y, -way.x)) * out
            count = 7
            for side in (-1, 1):
                for k in range(count):
                    r0, r1 = runs[-1] * k / count + 0.025, runs[-1] * (k + 1) / count - (0.025 if k < count - 1 else 0)
                    far = ring * rng.uniform(0.92, 1.1)
                    marks = [r0, (r0 + r1) / 2, r1]
                    shape = [along(r, -0.03) for r in marks] + [along(r, far * f) for r, f in ((r1 - 0.06, 0.95), (marks[1], 1.04), (r0 + 0.06, 0.95))]
                    b.tint = boulder_tone(rng)
                    prism(b, "stone", [(side * p.x, p.y) for p in shape], -0.18, 0.62, 0.07)
            b.tint = 1.0
    for s in (0, 180):  # inside the way through
        with b.within(turn(s)):
            b.tint = mortar
            for (x0, z0), (x1, z1) in zip(GATE_ARCH, GATE_ARCH[1:]):
                b.face("white_wall", [(x0, long / 2, z0), (x0, -long / 2, z0), (x1, -long / 2, z1), (x1, long / 2, z1)])
            b.tint = 1.0
        with b.within(turn(s) @ turn(270, 1.98)):
            half = long / 2 - 0.62
            stone_courses(b, "stone", 0.0, foot, lambda *_: [(-half, half)], rng, boulder_tone, 0.8, (0.85, 1.3), 0.05, 0.06, 0.05, 0.1)
            stone_courses(b, "pay_ashlar", foot, 3.2, lambda *_: [(-half, -1.22), (1.22, half)], rng, ashlar_tone, out=0.05)
            carved_panel(b, -1.16, 1.16, foot + 0.05, 3.15, (0, 0.55), 0.07)
        with b.within(turn(s) @ turn(90) @ Matrix.Translation((0, -w / 2, 0))):  # the outer sides
            half = long / 2
            b.tint = mortar
            b.face("white_wall", [(-half, 0, -1), (half, 0, -1), (half, 0, high), (-half, 0, high)])
            low_, top_ = low + 0.32, crown - 0.24
            stones(half + 0.07, lambda z0, z1: [(-half - 0.07, half + 0.07)] if z1 < low_ or z0 > top_ else
                   [(-half - 0.07, -1.38), (1.38, half + 0.07)], crown)
            b.box("stone", (-1.4, -0.06, low), (1.4, 0, crown))
            carved_panel(b, -1.3, 1.3, low_, top_)
            fret_band(b, -half - 0.12, half + 0.12, crown, high)
            fret_band(b, -half - 0.12, half + 0.12, foot, low)


def fret_railing(b, a, c, z, h=0.82):
    """The gate's rail: red frets over a green openwork board, between posts."""
    a, c = Vector((*a, 0)), Vector((*c, 0))
    long = (c - a).length
    n = max(1, round(long / 1.55))
    way = math.degrees(math.atan2(c.y - a.y, c.x - a.x))
    with b.within(turn(way, a.x, a.y, z)):
        b.tint = (1.0, 0.92, 0.85)
        for low, high, half in ((0.0, 0.07, 0.07), (0.30, 0.36, 0.06), (h - 0.09, h, 0.08)):
            b.box("red_wood", (0, -half, low), (long, half, high), bottom=True)
        for i in range(n + 1):
            x = long * i / n
            b.box("red_wood", (x - 0.07, -0.07, 0), (x + 0.07, 0.07, h + 0.06))
        b.tint = 1.0
        for i in range(n):
            x0, x1 = long * i / n + 0.07, long * (i + 1) / n - 0.07
            mid, z0, z1 = (x0 + x1) / 2, 0.36, h - 0.09
            for k in range(3):  # the board, cut out in arcs
                p, q = x0 + (x1 - x0) * k / 3, x0 + (x1 - x0) * (k + 1) / 3
                arc = [(p + (q - p) * (0.5 - 0.42 * math.cos(math.pi * j / 6)), 0.07 + 0.15 * math.sin(math.pi * j / 6)) for j in range(7)]
                for (ax, az), (bx, bz) in zip([(p, 0.07)] + arc, arc + [(q, 0.07)]):
                    for y, turned in ((-0.025, 1), (0.025, -1)):
                        b.face("green_glaze", [(ax, y, az), (bx, y, bz), (bx, y, 0.30), (ax, y, 0.30)][::turned])
            zs = [z0 + (z1 - z0) * f for f in (0.3, 0.7)]
            s = 0.17
            for z_ in zs:
                b.box("paper_red", (mid - s, -0.03, z_ - 0.03), (mid + s, 0.03, z_ + 0.03), bottom=True)
            for x in (mid - s, mid + s):
                b.box("paper_red", (x - 0.03, -0.03, zs[0]), (x + 0.03, 0.03, zs[1]))
            z_ = z0 + (z1 - z0) * 0.5
            b.box("paper_red", (x0, -0.03, z_ - 0.03), (mid - s, 0.03, z_ + 0.03), bottom=True)
            b.box("paper_red", (mid + s, -0.03, z_ - 0.03), (x1, 0.03, z_ + 0.03), bottom=True)
            for x in ((x0 + mid - s) / 2, mid, (x1 + mid + s) / 2):
                if x == mid:
                    b.box("paper_red", (x - 0.03, -0.03, zs[1]), (x + 0.03, 0.03, z1))
                    b.box("paper_red", (x - 0.03, -0.03, z0), (x + 0.03, 0.03, zs[0]))
                else:
                    b.box("paper_red", (x - 0.03, -0.03, z0), (x + 0.03, 0.03, z1))


def gate_tile_tone(rng, x, y, seed):
    """The gate's tiles: blue-grey ones with russet ones and dark ones among them."""
    k = rng.uniform(0.86, 1.1)
    kind = rng.random()
    tone = (1.20, 0.80, 0.68) if kind < 0.27 else (0.64, 0.70, 0.76) if kind < 0.42 else (0.94, 1.10, 1.18)
    return tuple(k * c for c in tone)


@stands_for("폐이욘_건물입구")
def wall_gate(b):
    """A gate tower on an arched stone base; the way through runs east to west."""
    with b.within(turn(90)):
        gate_stones(b, 9.2, 6.2, 4.6)
        b.face("paving", [(-4.6, -2.3, 6.2), (4.6, -2.3, 6.2), (4.6, 2.3, 6.2), (-4.6, 2.3, 6.2)])
        for x in (-4.2, 4.2):
            for y in (-1.85, 1.85):
                b.lathe("pay_pillar", [(0.31, 6.2), (0.31, 8.8)], 12, x, y, False, 5)
        for s in (0, 180):
            with b.within(turn(s)):
                fret_railing(b, (-4.0, -1.98), (4.0, -1.98), 6.2)
                b.box("red_wood", (-4.4, -2.05, 8.5), (4.4, -1.65, 8.9), bottom=True)
                board(b, "gate_whole", 0, -2.5, 4.45, 2.8, 1.7, 0.1)
            with b.within(turn(90 + s)):
                fret_railing(b, (-1.55, -4.2), (1.55, -4.2), 6.2)
                b.box("red_wood", (-2.05, -4.4, 8.5), (2.05, -4.0, 8.9), bottom=True)
        roof = Roof(11.6, 6.2, 9.1, 4.1, gable=0.38, lift=0.5, tone=gate_tile_tone, ridge="stone")
        roof.build(b, beasts=3, ridge_height=0.6, ornaments=False)
        for s in (-1, 1):  # three small beasts at each end of the ridge
            beast_row(b, [Vector((s * 3.6, 0, 13.6)), Vector((0, 0, 13.6))], 3)


@stands_for("폐이욘_건물입구2")
def gate_base(b):
    """The gate's arched base alone, its top paved at 6.24."""
    with b.within(turn(90)):
        gate_stones(b, 9.0, 6.22, 4.6)
        b.face("paving", [(-4.5, -2.3, 6.24), (4.5, -2.3, 6.24), (4.5, 2.3, 6.24), (-4.5, 2.3, 6.24)])


@stands_for("폐이욘_건물2_1")
def corner_base(b):
    platform(b, 2.9, 3.0, 3.23, "grey_brick", lip=0.06)


@stands_for("폐이욘_건물2")
def corner_tower(b):
    """A watch pavilion on a brick base."""
    platform(b, 2.8, 3.0, 3.3, "grey_brick", lip=0.12)
    for x in (-1.1, 1.1):
        for y in (-1.2, 1.2):
            column(b, "red_wood", x, y, 3.3, 5.0, 0.15)
    for p, q in (((-1.3, -1.4), (1.3, -1.4)), ((1.3, -1.4), (1.3, 1.4)), ((1.3, 1.4), (-1.3, 1.4)), ((-1.3, 1.4), (-1.3, -1.4))):
        railing(b, p, q, 3.3, 0.6)
    b.box("beam", (-1.3, -1.4, 4.7), (1.3, 1.4, 5.0), bottom=True)
    with b.within(turn(90)):
        Roof(3.9, 3.7, 5.1, 2.1, gable=0.45, lift=0.5, push=0.2, pitch=0.42).build(b, beasts=1, ridge_height=0.4)


@stands_for("뉴궁외벽1")
def red_gate(b):
    """The palace's side gate: thick red walls each side of an open way north."""
    for s in (-1, 1):
        x0, x1 = sorted((s * 3.6, s * 4.9))
        b.box("stone", (x0 - 0.3, -2.9, -1), (x1 + 0.3, 2.9, 0.7))
        b.box("red_wood", (x0, -2.6, 0.7), (x1, 2.6, 7.4), top=False)
        for y in (-2.7, 0, 2.7):
            column(b, "red_wood", s * 4.95, y, 0.7, 7.4, 0.28, False)
            column(b, "red_wood", s * 3.55, y, 0.7, 7.4, 0.28, False)
        b.box("gate_door", (min(s * 3.2, s * 3.35), 2.6, 0.1), (max(s * 3.2, s * 3.35), 3.3, 6.2))
    for y in (-2.7, 2.7):
        b.box("beam", (-5.2, y - 0.25, 6.5), (5.2, y + 0.25, 7.6), bottom=True)
        for i in range(8):
            with b.within(turn(0 if y < 0 else 180)):
                bracket(b, -4.9 + i * 1.4, -2.8, 7.6, 0.36)
    b.box("red_wood", (-5.2, -2.7, 7.5), (5.2, 2.7, 7.7), bottom=True)
    for s in (0, 180):
        with b.within(turn(s)):
            board(b, "east", 0, -2.95, 6.2, 2.7, 1.4)
    Roof(11.0, 8.9, 8.1, 3.7, gable=0.42, lift=0.9).build(b, beasts=3, ridge_height=0.8)


@stands_for("대문")
def village_gate(b):
    """A gate with painted beams, open leaves behind and drum stones before it."""
    for s in (-1, 1):
        column(b, "red_wood", s * 3.35, 0, 0, 5.2, 0.3)
        column(b, "red_wood", s * 3.25, 1.2, 0, 5.2, 0.2)
        column(b, "red_wood", s * 3.25, -1.2, 0, 5.2, 0.2)
        b.box("gate_door", (min(s * 2.75, s * 2.95), 0.2, 0.15), (max(s * 2.75, s * 2.95), 2.7, 4.1))
        b.box("stone", (s * 3.2 - 0.32, -3.6, -1), (s * 3.2 + 0.32, -1.7, 0.5))
        with b.within(turn(90, s * 3.2, -2.6, 1.25)):  # a drum stone on its edge
            b.extrude("stone", [(0.75 * math.cos(a), 0.75 * math.sin(a)) for a in (math.pi * k / 8 for k in range(16))], 0.4)
        b.box("stone", (s * 3.25 - 0.25, 1.6, -1), (s * 3.25 + 0.25, 3.3, 1.5))
        b.box("tile_plain", (s * 3.25 - 0.32, 1.5, 1.5), (s * 3.25 + 0.32, 3.4, 1.72), bottom=True)
    for y in (-1.2, 1.2):
        b.box("beam", (-3.9, y - 0.18, 4.4), (3.9, y + 0.18, 5.2), bottom=True)
        with b.within(turn(0 if y < 0 else 180)):
            for i in range(7):
                bracket(b, -3.5 + i * 7 / 6, -1.25, 5.2, 0.28)
            board(b, "middle", 0, -1.42, 4.25, 2.3, 1.0)
    Roof(9.0, 3.9, 5.6, 2.4, gable=0.42, lift=0.7, push=0.25, pitch=0.5).build(b, beasts=2, ridge_height=0.5)


def coping(b, long, z, half, rise, mat="ridge"):
    """Tiles along the top of a wall, level from end to end so that pieces join."""
    with b.within(turn(0, 0, 0, 0)):
        roof = Roof(long, half * 2, z, rise, gable=None, curve=0.25, steps=2, pitch=0.5)
        for s in (0, 180):
            with b.within(turn(s)):
                roof.slope(b, roof.hw, roof.hd, roof.deep, 0.0, 0.0, True)
        top = z + rise
        b.sweep(mat, [(-long / 2, 0, top), (long / 2, 0, top)],
                [(-0.24, -0.3, 0), (-0.24, 0.3, 0.8), (-0.15, 0.4, 0.9), (0.15, 0.4, 0.9), (0.24, 0.3, 0.8), (0.24, -0.3, 0)])


def palace_wall_face(b, long, t, panels=True):
    """One face of the palace wall, facing -y at y = -t/2."""
    y, x = -t / 2, long / 2
    b.face("blocks", [(-x, y - 0.12, -1), (x, y - 0.12, -1), (x, y - 0.12, 0.9), (-x, y - 0.12, 0.9)])
    b.face("stone", [(-x, y - 0.12, 0.9), (x, y - 0.12, 0.9), (x, y, 1.0), (-x, y, 1.0)])
    if panels:
        b.quad("wall_panel", (-x, y, 1.0), (x, y, 1.0), (x, y, 4.5), (-x, y, 4.5), (0, max(1, round(long / 6))))
    else:
        b.face("grey_brick", [(-x, y, 1.0), (x, y, 1.0), (x, y, 4.5), (-x, y, 4.5)])
    b.box("grey_brick", (-x, y - 0.1, 4.5), (x, y + 0.1, 4.9), bottom=True)


@stands_for("뉴궁외벽4")
def palace_wall(b):
    for s in (0, 180):
        with b.within(turn(s)):
            palace_wall_face(b, 6.0, 1.5)
    coping(b, 6.0, 4.95, 1.4, 0.95)


@stands_for("뉴궁외벽2")
def palace_corner(b):
    """Joins a wall from the west to a wall from the north."""
    # The original's wall lines run 0.65 south of and 0.75 east of its middle.
    for x0, x1, y0, y1 in ((-2.1, 1.45, -1.45, 0.05), (-0.05, 1.45, -1.45, 2.1)):
        b.box("blocks", (x0, y0 - 0.12, -1), (x1 + 0.12, y1 + 0.1, 0.95))
        b.box("grey_brick", (x0, y0, 0.95), (x1, y1, 4.95))
    b.quad("wall_corner", (-2.0, -1.47, 1.0), (1.45, -1.47, 1.0), (1.45, -1.47, 4.5), (-2.0, -1.47, 4.5))
    b.quad("wall_corner", (1.47, -1.45, 1.0), (1.47, 2.0, 1.0), (1.47, 2.0, 4.5), (1.47, -1.45, 4.5))
    with b.within(turn(0, -0.25, -0.7)):
        coping(b, 3.7, 4.95, 1.4, 0.95)
    with b.within(turn(90, 0.7, 0.25)):
        coping(b, 3.7, 4.95, 1.4, 0.95)
    with b.within(turn(0, 0.7, -0.7)):
        spire_roof(b, 4, 2.0, 4.97, 1.25, start=45, curve=0.25, lift=0.3, push=0.1, pitch=0.5, finial=False)
        b.lathe("tile_plain", [(0.4, 6.0), (0.45, 6.3), (0.2, 6.5), (0.28, 6.75), (0, 7.0)], 8)


@stands_for("뉴궁외벽3")
def palace_post(b):
    """The six-sided pier where walls meet."""
    b.lathe("blocks", [(1.95, -1), (1.95, 1.0), (1.8, 1.1)], 6, caps=False, wraps=3)
    b.lathe("grey_brick", [(1.8, 1.1), (1.8, 6.1)], 6, caps=False, wraps=3.6)
    for i in range(6):
        with b.within(turn(60 * i)):
            y = -1.8 * math.cos(math.pi / 6) - 0.02
            b.quad("wall_pier", (-0.9, y, 1.1), (0.9, y, 1.1), (0.9, y, 5.6), (-0.9, y, 5.6))
    b.lathe("stone", [(1.8, 5.6), (2.0, 5.8), (2.0, 6.1)], 6, caps=False)
    spire_roof(b, 6, 2.35, 6.2, 1.5, lift=0.45, push=0.15, pitch=0.45, finial=False)
    b.lathe("tile_plain", [(0.5, 7.4), (0.55, 7.75), (0.25, 7.95)], 8)
    b.lathe("gold", [(0.2, 7.9), (0.32, 8.15), (0.12, 8.4), (0, 8.7)], 8)


@stands_for("폐이욘_담벽")
def brick_wall(b):
    """A plain brick wall running north to south."""
    with b.within(turn(90)):
        for s in (0, 180):
            with b.within(turn(s)):
                y = -1.0
                b.face("rubble", [(-4.05, y - 0.1, -1), (4.05, y - 0.1, -1), (4.05, y - 0.1, 1.0), (-4.05, y - 0.1, 1.0)])
                b.face("stone", [(-4.05, y - 0.1, 1.0), (4.05, y - 0.1, 1.0), (4.05, y, 1.05), (-4.05, y, 1.05)])
                b.face("grey_brick", [(-4.05, y, 1.05), (4.05, y, 1.05), (4.05, y, 4.6), (-4.05, y, 4.6)])
                with b.within(turn(90, 0, 0, 0)):  # the end
                    b.face("grey_brick", [(-1.0, -4.05, -1), (1.0, -4.05, -1), (1.0, -4.05, 4.6), (0, -4.05, 6.2), (-1.0, -4.05, 4.6)])
        coping(b, 8.2, 4.6, 1.4, 1.8)


@stands_for("폐이욘_건물3")
def side_hall(b):
    """The long side hall: hipped roof over a brick base."""
    platform(b, 14.0, 8.2, 1.8, "grey_brick", lip=0.08)
    storey(b, 13.4, 7.6, 1.8, 5.0, (6, 3), "palace", radius=0.26)
    Roof(15.9, 9.9, 5.3, 3.4, gable=0.42, lift=0.9).build(b, beasts=3, ridge_height=0.7)


@stands_for("폐이욘_건물1")
def guard_hall(b):
    platform(b, 11.0, 6.2, 0.4, "grey_brick", lip=0.1)
    storey(b, 10.2, 5.4, 0.4, 4.2, (5, 2), "palace", radius=0.24, door={0: 2}, sill=0.6)
    Roof(12.2, 7.2, 4.6, 4.0, gable=0.42, lift=0.8, pitch=0.55).build(b, beasts=3, ridge_height=0.7)


# --- shops ----------------------------------------------------------------

@stands_for("뉴무기점1")
def weapon_hall(b):
    """The weapon shop: an L of two halls under a lantern storey; the wing is open to the east."""
    with b.within(turn(0, -2.4, -1.2)):
        storey(b, 17.2, 9.8, 0.0, 4.9, (5, 3), "palace", radius=0.28)
    with b.within(turn(0, -0.2, -1.2)):
        b.quad("dark", (-3.5, -5.2, 0.0), (1.7, -5.2, 0.0), (1.7, -5.2, 4.0), (-3.5, -5.2, 4.0))
        Roof(25.0, 13.8, 5.3, 5.0, gable=0.44, lift=1.0).build(b, beasts=4)
    with b.within(turn(90, 5.0, 1.5)):
        storey(b, 13.0, 2.8, 0.0, 4.9, (4, 1), "palace", radius=0.28)
    for y in (-4.7, 4.5, 7.9):  # the veranda's posts and the beam they carry
        column(b, "red_wood", 10.45, y, 0, 4.9, 0.28)
    b.box("beam", (10.2, -5.0, 4.0), (10.7, 8.2, 4.9), bottom=True)
    with b.within(turn(90, 7.1, 1.5)):
        Roof(17.4, 10.2, 5.35, 4.6, gable=0.44, lift=1.0).build(b, beasts=4)
    with b.within(turn(0, -0.2, -0.8)):
        storey(b, 7.0, 6.4, 8.6, 12.0, (3, 3), "palace", radius=0.24)
        with b.within(turn(90)):
            Roof(9.6, 9.0, 12.4, 3.3, gable=0.42, lift=0.9, pitch=0.55).build(b, beasts=2, ridge_height=0.8)
    # The porch over the south door, with the shop's board.
    for x in (-3.9, 2.1):
        column(b, "red_wood", x, -8.7, 0, 4.4, 0.3)
    b.box("beam", (-4.4, -8.9, 3.7), (2.6, -8.5, 4.4), bottom=True)
    with b.within(turn(0, -0.9, -7.6)):
        Roof(8.0, 4.4, 4.7, 1.9, gable=0.4, lift=0.7, pitch=0.55).build(b, beasts=1, ridge_height=0.6)
    board(b, "axes", -0.9, -9.6, 5.9, 4.2, 2.25, 0.5)


@stands_for("뉴무기점2")
def weapon_terrace(b):
    """The terrace under the weapon shop, its top at 2.47, stairs to the south and the east."""
    for x0, y0, x1, y1 in ((-17.5, -7.7, 13.5, 12.1), (-17.5, -8.7, -4.9, -7.7), (0.1, -8.7, 14.8, -7.7), (13.5, 5.9, 14.8, 12.1),
                           (13.5, -7.7, 14.8, -1.5)):
        b.box("blocks", (x0, y0, -1.2), (x1, y1, 2.2), top=False)
        b.box("stone", (x0, y0, 2.2), (x1, y1, 2.46), top=False)
        b.face("paving", [(x0, y0, 2.47), (x1, y0, 2.47), (x1, y1, 2.47), (x0, y1, 2.47)])
    with b.within(turn(0, -2.4, 0)):
        stairs(b, 4.9, -7.7, 2.47, 3.1)
    with b.within(turn(90, 13.5, 2.2)):
        stairs(b, 7.2, 0, 2.47, 2.4)
    for path in ([(-5.5, -8.6), (-17.4, -8.6), (-17.4, 12.0), (14.7, 12.0), (14.7, 6.4)], [(0.7, -8.6), (14.7, -8.6), (14.7, -2.0)]):
        stone_railing(b, [(*p, 2.47) for p in path], 0.9)


@stands_for("무기점")
def old_weapon_shop(b):
    """A two-storey shop front."""
    with b.within(turn(0, 0, 0.6)):
        storey(b, 9.5, 7.7, 0.0, 4.6, (3, 3), "shop", {0: 1}, sill=0.8, radius=0.24, brackets=False, deep=1.7)
    Roof(10.4, 10.4, 4.9, 3.0, inset=3.0, lift=0.5, pitch=0.5).build(b, beasts=2)
    storey(b, 6.8, 3.9, 7.5, 9.8, (3, 2), "shop", radius=0.22, brackets=False)
    Roof(8.6, 5.8, 10.0, 2.8, gable=0.45, lift=0.6, pitch=0.5).build(b, beasts=1, ridge_height=0.6)
    board(b, "dragons", 0, -2.3, 7.8, 3.3, 1.65, 0.35)


def horse_head(b, x, d, low, high, thick=0.45, wall=None):
    """A white gable wall that steps down on both sides, each step under tiles.

    wall: from and to where a house stands under it; beyond, it hangs from the eaves.
    """
    tiers = [(d * 0.16, high + 0.8), (d * 0.34, high * 0.62 + low * 0.38 + 0.7), (d * 0.53, low + 0.75)]
    wall = wall or (-d, d)
    inner = 0.0
    for half, top in tiers:
        spans = [(-half, half)] if inner == 0 else [(-half, -inner), (inner, half)]
        for y0, y1 in spans:
            cuts = [y0] + [c for c in wall if y0 < c < y1] + [y1]
            for p, q in zip(cuts, cuts[1:]):
                over = wall[0] < (p + q) / 2 < wall[1]
                b.box("white_wall", (x - thick / 2, p, -1 if over else low - 0.9), (x + thick / 2, q, top), bottom=not over)
            outer0, outer1 = y0 - 0.3 if y0 < 0 else y0, y1 + 0.3 if y1 > 0 else y1
            b.box("grey_brick", (x - thick * 0.62, y0, top - 0.02), (x + thick * 0.62, y1, top + 0.16), bottom=True)
            b.sweep("ridge", [(x, outer0, top + 0.16), (x, outer1, top + 0.16)],
                    [(-0.5, -0.05, 0.1), (-0.2, 0.24, 0.5), (0, 0.42, 0.9), (0.2, 0.24, 0.5), (0.5, -0.05, 0.1)], cap_mat="tile_plain")
            for y, s in ((outer0, -1), (outer1, 1)):
                if (s < 0) == (y0 < 0) or inner == 0:  # the raised end of each step
                    b.beam("tile_plain", (x, y - s * 0.5, top + 0.5), (x, y + s * 0.18, top + 0.85), 0.2, 0.22)
        inner = half


def white_house(b, w, d, eave, rise, bays=3, door=None, doors=None, over=0.9, windows=True, horse=True, back_windows=2,
                deep=0.9):
    """A Jiangnan house: white walls, dark timber front, grey tiles, stepped gables.

    The front faces south; door is the bay that stands open. over: how far the
    roof reaches past the front and the back, one number or two.
    """
    b.box("grey_brick", (-w / 2 - 0.06, -d / 2 + 0.14, -1), (w / 2 + 0.06, d / 2 + 0.06, 0.7), top=False)
    with b.within(turn(0, 0, -d / 2)):
        facade(b, w, 0.05, eave, bays, "house", door, True, 0.2, False, 1.1, "white_wall", (0, bays - 1) if bays > 3 else (), deep)
    for angle, long, out in ((90, d, w / 2), (180, w, d / 2), (270, d, w / 2)):
        with b.within(turn(angle)):
            x = long / 2
            b.face("white_wall", [(-x, -out, 0.6), (x, -out, 0.6), (x, -out, eave), (-x, -out, eave)])
            if not windows or (angle != 180 and horse):
                continue
            count = back_windows if angle == 180 else 1
            for i in range(count):
                m = long * ((i + 0.5) / count - 0.5)
                b.quad("lattice_brown_steps", (m - 0.7, -out - 0.06, 1.9), (m + 0.7, -out - 0.06, 1.9), (m + 0.7, -out - 0.06, 3.5),
                       (m - 0.7, -out - 0.06, 3.5), (0, 1), (0.385, 1))
                b.box("tile_plain", (m - 0.95, -out - 0.4, 3.6), (m + 0.95, -out, 3.75), bottom=True)
                b.box("brown_wood", (m - 0.85, -out - 0.12, 1.76), (m + 0.85, -out, 1.9), bottom=True)
    long = w - 0.3 if horse else w + 1.4
    front, back = over if isinstance(over, tuple) else (over, over)
    middle, deep_roof = (back - front) / 2, d + front + back
    with b.within(turn(0, 0, middle)):
        Roof(long, deep_roof, eave - 0.1, rise, gable=None, curve=0.35, pitch=0.5).build(
            b, ridge_height=0.5, ornaments=not horse, gable_wall="white_wall")
        if horse:
            for s in (-1, 1):
                horse_head(b, s * w / 2, deep_roof - 0.2, eave, eave + rise, wall=(-d / 2 - middle, d / 2 - middle))


@stands_for("뉴민가1")
def house_square(b):
    """A home nearly square under one straw roof: door to the north, an open porch to the south-east."""
    with b.within(turn(180, 0, 2.5)):
        mud_house(b, 11.0, 5.6, 4.6, (0, 0.2, 2.6), ((-3.9, -1.4, 4.1), (0,), (-3, 3), (0,)), deep=1.7)
    with b.within(turn(0, -2.82, -2.98)):
        mud_house(b, 5.35, 5.75, 4.6, windows=((0,), (), (), (0,)))
    b.box("ochre_wall", (0, -1.7, -1), (2.7, -0.2, 4.6))
    for x in (0.25, 5.45):
        column(b, "brown_wood", x, -4.3, 0, 4.6, 0.2)
    b.box("brown_wood", (0.1, -4.45, 4.1), (5.6, -4.15, 4.6), bottom=True)
    thatch_roof(b, 13.0, 12.8, 4.7, 4.1, seed=5, vines=1)


@stands_for("뉴민가2")
def house_long(b):
    """A farmhouse on a low terrace: straw roof, earth walls, a raised porch to the north, an east wing."""
    b.box("rubble", (-7.3, -10.5, -1), (4.1, 10.5, 0.84), top=False)
    b.face("earth_ground", [(-7.3, -10.5, 0.85), (4.1, -10.5, 0.85), (4.1, 10.5, 0.88), (-7.3, 10.5, 0.88)])

    def wall(x0, x1, y, windows=()):
        with b.within(turn(0, 0, y)):
            mud_wall(b, x0, x1, 5.0, windows, 1.9)
    with b.within(turn(90, -1.6, -2.65)):  # 12.3 from south to north, 7.7 across; the front looks east
        x, y = 6.15, 3.85
        wall(-x, 0.65, -y, (-4.4,))
        wall(3.95, x, -y)
        with b.within(turn(90, 0.65, 0)):
            wall(-y, -y + 3.1, 0)
        with b.within(turn(-90, 3.95, 0)):
            wall(y - 3.1, y, 0)
        with b.within(turn(0, 2.3, -y + 3.1)):
            wall(-1.65, 1.65, 0)
            doorway(b, "brown_wood", "lattice_brown", -1.0, 1.0, 0.9, 4.2)
        with b.within(turn(180)):
            wall(-x, x, -y, (-4.1, 4.1))
        with b.within(turn(90)):
            wall(-y, y, -x)
        with b.within(turn(270)):
            wall(-y, y, -x, (-2, 2))
    with b.within(turn(90, -1.6, -1.0)):
        thatch_roof(b, 18.0, 10.4, 4.8, 4.2, seed=2, vines=3)
    b.box("deck", (-5.5, 3.5, 0.8), (2.4, 7.2, 1.84))
    for x in (-5.4, 2.35):
        b.lathe("brown_wood", [(0.16, 0.8), (0.14, 5.0)], 8, x, 5.6)
    with b.within(turn(0, 4.2, -5.0)):
        mud_house(b, 4.5, 5.5, 4.4, windows=((0,), (0,), (), ()))
        thatch_roof(b, 6.2, 7.4, 4.3, 3.0, seed=3, layers=3)
    for k in range(5):  # firewood by the south wall
        b.beam("bark", (-4.4 + k * 0.45, -9.0, 1.03), (-4.4 + k * 0.45, -9.8, 1.03), 0.36, 0.36)


@stands_for("뉴민가3")
def house_court(b):
    """The L-shaped home: the long hall along the south, a wing to the north-east, raised porches round the court."""
    with b.within(turn(0, -0.1, -6.8)):
        white_house(b, 22.8, 5.9, 6.6, 5.0, 7, horse=False, door=None, back_windows=3, over=(1.0, 2.7))
    b.box("white_wall", (-11.4, -4.0, -1), (-3.4, -1.8, 6.4))
    b.box("grey_brick", (-11.45, -4.0, -1), (-3.35, -1.74, 0.7))
    with b.within(turn(90, 8.2, 0.0)):
        white_house(b, 8.0, 6.2, 6.6, 4.2, 3, horse=False, over=(0.9, 2.6), back_windows=0)
    with b.within(turn(90, 7.3, 6.6)):
        Roof(6.4, 9.7, 6.5, 4.2, gable=None, curve=0.35, pitch=0.5).build(b, ridge_height=0.5, ornaments=True, gable_wall="white_wall")
    # The porches, 1.82 above the court, with a step before them.
    for x0, y0, x1, y1 in ((2.8, 4.0, 11.4, 9.3), (2.8, -1.8, 5.1, 4.0), (-3.4, -3.9, 5.1, -1.7)):
        b.box("rubble", (x0 + 0.1, y0, -1), (x1 - 0.1, y1 - 0.1, 1.6), top=False)
        b.box("deck", (x0, y0, 1.6), (x1, y1, 1.82), bottom=True)
    b.box("stone", (-2.9, -1.7, -1), (2.4, -0.6, 0.9))
    for x, y in ((2.95, 9.1), (11.2, 9.1), (2.95, 4.1), (2.95, -1.5), (-3.2, -1.9)):
        b.lathe("brown_wood", [(0.18, 1.8), (0.17, 6.5)], 10, x, y)
    with b.within(turn(180, 0.2, -3.87)):  # the hall's door, at the back of the porch
        b.quad("lattice_brown", (-2.6, -0.05, 1.82), (2.6, -0.05, 1.82), (2.6, -0.05, 5.4), (-2.6, -0.05, 5.4), (0, 4))


@stands_for("민가02")
def house_stilts(b):
    """The waterside house: a low hall to the west, a raised room to the east."""
    with b.within(turn(0, -3.3, 2.8)):
        storey(b, 11.0, 5.4, 0.5, 5.2, (5, 2), "shop", radius=0.24, brackets=False, sill=1.0)
    with b.within(turn(0, -3.3, 0.65)):  # a porch to the south under the same roof
        platform(b, 11.2, 9.6, 0.5, "rubble", "deck", 0.1)
        Roof(13.6, 12.0, 5.4, 5.0, gable=0.45, lift=0.8).build(b, beasts=3, ridge_height=0.7)
    for x in (-8.6, -5.1, -1.5, 2.0):
        column(b, "brown_wood", x, -3.8, 0.5, 5.3, 0.22)
    with b.within(turn(0, 6.2, 0.5)):
        for x in (-4.6, 0, 4.6):
            for y in (-8.0, -2.7, 2.7, 8.0):
                column(b, "brown_wood", x, y, 0, 3.4, 0.3)
        b.box("deck", (-5.2, -8.7, 3.3), (5.2, 8.7, 3.7), bottom=True)
        for p, q in (((-5, -8.5), (5, -8.5)), ((5, -8.5), (5, 8.5)), ((5, 8.5), (-5, 8.5)), ((-5, 8.5), (-5, -8.5))):
            railing(b, p, q, 3.7, 0.9)
        with b.within(turn(90)):
            storey(b, 14.0, 7.4, 3.7, 8.4, (5, 3), "shop", radius=0.26, brackets=False, sill=0.9)
            Roof(18.2, 11.4, 8.6, 5.6, gable=0.45, lift=1.0).build(b, beasts=3, ridge_height=0.8)


# The tool shop and the inn were drawn small and placed at 3 and 3.5 times the size.

def mill_sails(b, r, wide, way, seconds, shaft=0.4):
    """Four canvas sails in the x-z plane that face south and turn; way: 1 clockwise for who looks at them, or -1."""
    with b.moving("turn", (0, 0, 0), (0, 1, 0), seconds, ((0, 0), (1, 360 * way))):
        b.beam("brown_wood", (0, -0.12 * r, 0), (0, 0.06 * r, 0), 0.16 * r, 0.16 * r)
        for k in range(4):
            with b.within(Matrix.Rotation(math.radians(90 * k), 4, "Y")):
                b.beam("brown_wood", (0, 0, 0), (0, 0, r), 0.055 * r, 0.055 * r)
                n, low, high = 5, 0.30 * r, 0.98 * r
                for i in range(n):
                    (x0, y0), (x1, y1) = ((wide * t, -0.16 * r * math.sin(math.pi * 0.8 * t)) for t in (i / n, (i + 1) / n))
                    uvs = [(i / n, 0), ((i + 1) / n, 0), ((i + 1) / n, 1), (i / n, 1)]
                    b.tint = 0.92 + 0.08 * math.cos(i * 1.3)
                    b.face("cloth", [(x0, y0, low), (x1, y1, low), (x1, y1, high), (x0, y0, high)], uvs)
                    b.tint = 0.75
                    b.face("cloth", [(x0, y0 + 0.012 * r, high), (x1, y1 + 0.012 * r, high), (x1, y1 + 0.012 * r, low), (x0, y0 + 0.012 * r, low)], uvs)
                    b.tint = 1.0
                    for z in (low, (low + high) / 2, high):
                        b.beam("brown_wood", (x0, y0, z), (x1, y1, z), 0.035 * r, 0.035 * r)
    b.beam("brown_wood", (0, 0, 0), (0, shaft, 0), 0.09 * r, 0.09 * r)


@stands_for("뉴도구점")
def tool_shop(b):
    """The tool shop: a long straw-roofed hall with a wing at each end towards the west."""
    k = 1 / 3  # drawn in cells, then shrunk to the original's scale
    with b.within(_scale(k)):
        with b.within(turn(90, 2.65, 0)):
            mud_house(b, 22.4, 4.5, 5.6, windows=((-8.4, -5.6, 0, 2.8, 8.4), (0,), (-9.5, 9.5), (0,)))
            with b.within(turn(0, 0, 0.6)):
                thatch_roof(b, 25.0, 9.0, 5.5, 4.4, seed=11)
        for x, y, z in ((-1.65, -8.85, 9.5), (2.1, 6.6, 9.6)):  # two little lofts over the straw, a windmill on each
            with b.within(turn(8 if y > 0 else -6, x, y, z)):
                b.box("planks", (-1.5, -1.5, -1.5), (1.5, 1.5, 1.2))
                b.box("brown_wood", (-1.8, -1.8, 1.2), (1.8, 1.8, 1.4), bottom=True)
                for i in range(4):
                    with b.within(turn(90 * i)):
                        b.box("brown_wood", (-1.6, -1.6, 1.4), (-1.35, -1.35, 3.2))
                        b.quad("dark", (-1.3, -1.3, 1.4), (1.3, -1.3, 1.4), (1.3, -1.3, 3.2), (-1.3, -1.3, 3.2))
                        for k in (-0.8, 0, 0.8):
                            b.beam("brown_wood", (k, -1.4, 1.4), (k, -1.4, 3.2), 0.12, 0.12)
                        b.beam("brown_wood", (-1.4, -1.4, -3.2), (-1.4, -1.4, -1.4), 0.24, 0.24)
                thatch_roof(b, 3.9, 3.9, 3.2, 1.9, seed=40 + int(y), layers=3, thick=0.35)
        with b.within(turn(180, -1.65, -6.3, 13.0)):
            mill_sails(b, 4.4, 1.5, 1, 9.6, 2.2)
        with b.within(turn(270, -0.7, 6.6, 13.8)):
            mill_sails(b, 4.4, 1.5, -1, 9.6, 2.2)
        for s in (-1, 1):
            with b.within(turn(180 if s > 0 else 0, -2.05, s * 8.9)):
                mud_house(b, 4.9, 4.6, 5.0, (0, -0.85, 0.85), ((), (0,), (), (0,)))
            with b.within(turn(0, -2.05, s * 8.9)):
                thatch_roof(b, 7.4, 7.2, 4.9, 4.0, seed=12 + s, layers=3)
            b.box("rubble", (-6.0, min(s * 5.4, s * 11.4), -1), (0.4, max(s * 5.4, s * 11.4), 0.86))
        # The yard's veranda in three rises up to the open shop front, which looks west.
        for x, z in ((-2.95, 0.86), (-1.6, 1.02), (-0.85, 1.6)):
            b.box("deck" if z > 1 else "blocks", (x, -6.5, -1), (0.45, 6.5, z))
        for y in (-5.9, 0, 5.9):
            b.lathe("brown_wood", [(0.2, 1.0), (0.18, 5.3)], 10, -1.45, y)
        with b.within(turn(270, 0.35, 0)):
            for x0, x1 in ((-5.3, -2.0), (-1.6, 1.6), (2.0, 5.3)):
                b.quad("dark", (x0, -0.02, 1.6), (x1, -0.02, 1.6), (x1, -0.02, 4.9), (x0, -0.02, 4.9))
                b.box("brown_wood", (x0 - 0.2, -0.12, 4.7), (x1 + 0.2, 0, 4.95), bottom=True)
            for x in (-5.4, -1.8, 1.8, 5.4):
                b.box("brown_wood", (x - 0.15, -0.14, 1.6), (x + 0.15, 0, 4.95))
            rng = random.Random(8)
            for i, x in enumerate((-6.3, -5.9, 5.9, 6.3)):  # wares at both ends
                mat = ("clay", "cloth_blue", "cloth", "clay")[i]
                b.lathe(mat, [(0.22, 1.6), (0.34, 1.85), (0.3, 2.15), (0.16, 2.25), (0.2, 2.35)], 10, x, -0.35 + rng.uniform(-0.1, 0.1))
            board(b, "tools", 0, -2.9, 4.9, 4.4, 2.2, 0.4)


@stands_for("뉴주점")
def inn(b):
    """The straw-roofed inn: an upper floor over the east wing, the short wing to the west."""
    k = 1 / 3.5
    with b.within(_scale(k)):
        with b.within(turn(90, 3.05, -0.4)):
            mud_house(b, 19.2, 5.0, 5.4, (2, -2.9, -0.3), ((-8, -4.5, 0, 4.5, 8), (0,), (-8, -5, 4, 7.5), (0,)), z0=0.2)
        b.box("deck", (-1.0, -7.9, -1), (0.6, 4.4, 0.98))  # the veranda
        for y in (3.4, -2.1, -7.7):
            b.lathe("brown_wood", [(0.2, 0), (0.18, 5.1)], 10, -1.7, y)
        with b.within(turn(90, 2.3, -0.4)):
            thatch_roof(b, 22.4, 9.6, 5.2, 3.4, seed=21, ridge=False)
        with b.within(turn(0, -2.1, 7.1)):
            mud_house(b, 7.2, 4.8, 5.2, windows=((), (), (-2, 2), (0,)), z0=0.2)
            thatch_roof(b, 10.4, 8.0, 5.1, 3.6, seed=22)
        with b.within(turn(90, 2.3, -1.6)):
            mud_house(b, 11.4, 4.8, 10.6, windows=((-4, 0, 4), (0,), (-4, 0, 4), (0,)), z0=6.6, foot=0)
            thatch_roof(b, 14.4, 7.8, 10.6, 3.8, seed=23)
        with b.within(turn(270, -1.9, -4.9)):  # the carved sign, hung between the veranda's posts
            board(b, "wine", 0, 0, 3.0, 2.2, 1.75)


def _scale(k):
    return Matrix.Scale(k, 4)


# --- pavilions ------------------------------------------------------------

@stands_for("육각정")
def closed_pavilion(b):
    """The six-sided pavilion with steps to the west."""
    b.lathe("blocks", [(3.75, -1), (3.75, 0.5), (3.9, 0.55), (3.9, 0.75)], 6, start=math.pi / 6, wraps=4)
    with b.within(turn(-90, -3.3, 0)):
        stairs(b, 2.4, 0.05, 0.75, 1.1, cheeks=False)
    apothem = 3.05
    for i in range(6):
        a = math.radians(30 + 60 * i)
        r = apothem / math.cos(math.pi / 6)
        column(b, "red_wood", r * math.cos(a), r * math.sin(a), 0.75, 5.3, 0.2)
        with b.within(turn(60 * i + 90)):
            half = r / 2
            b.box("beam", (-half, -apothem - 0.14, 4.6), (half, -apothem + 0.14, 5.3), bottom=True)
            for x in (-half, 0, half):
                bracket(b, x, -apothem, 5.3, 0.32)
            if i != 3:
                b.quad("lattice_steps", (-half + 0.2, -apothem + 0.7, 0.75), (half - 0.2, -apothem + 0.7, 0.75),
                       (half - 0.2, -apothem + 0.7, 4.8), (-half + 0.2, -apothem + 0.7, 4.8), (0, 2))
                railing(b, (-half, -apothem), (half, -apothem), 0.75, 0.8)
            else:
                board(b, "hexagon", 0, -apothem - 0.2, 4.35, 1.9, 0.72)
    spire_roof(b, 6, 4.5, 5.7, 2.7, start=30, lift=0.8, pitch=0.5)


@stands_for("팔각정")
def open_pavilion(b):
    """A raised lookout on stone feet."""
    for i in range(6):
        a = math.radians(30 + 60 * i)
        b.lathe("stone", [(0.45, -1), (0.36, 1.3)], 8, 2.55 * math.cos(a), 2.55 * math.sin(a))
        column(b, "red_wood", 2.75 * math.cos(a), 2.75 * math.sin(a), 2.5, 6.3, 0.16, False)
    b.lathe("brown_wood", [(2.4, 1.3), (3.1, 2.3)], 6, caps=False, start=math.pi / 6)
    b.lathe("red_wood", [(3.1, 2.3), (3.3, 2.3), (3.3, 2.55)], 6, caps=False, start=math.pi / 6)
    b.face("deck", [(3.3 * math.cos(math.radians(30 + 60 * i)), 3.3 * math.sin(math.radians(30 + 60 * i)), 2.55) for i in range(6)])
    for i in range(6):
        p, q = (tuple(3.15 * f(math.radians(30 + 60 * (i + j))) for f in (math.cos, math.sin)) for j in (0, 1))
        railing(b, p, q, 2.55, 0.9)
        with b.within(turn(60 * i + 90)):
            y = -2.75 * math.cos(math.pi / 6)
            b.box("beam", (-1.4, y - 0.1, 5.8), (1.4, y + 0.1, 6.3), bottom=True)
            for x in (-1.37, 0):
                bracket(b, x, y, 6.3, 0.26)
    spire_roof(b, 6, 4.35, 6.6, 2.0, start=30, lift=0.8, pitch=0.5)


@stands_for("탑")
def tall_pagoda(b):
    """Nine stone roofs on a stepped base with stairs on all four sides."""
    b.box("blocks", (-2.2, -2.2, -1), (2.2, 2.2, 2.3), top=False)
    b.box("stone", (-2.25, -2.25, 2.3), (2.25, 2.25, 2.6), bottom=True)
    for i in range(4):
        with b.within(turn(90 * i)):
            stairs(b, 2.4, -2.2, 2.3, 2.1, steps=[(-2.85, 1.92), (-3.25, 1.44), (-3.75, 0.96), (-4.3, 0.48)])
            b.lathe("stone", [(0.16, 2.6), (0.22, 3.2), (0.1, 3.4), (0.16, 3.6), (0, 3.8)], 8, -2.2, -2.2)
    for x in (-1.1, 1.1):
        for y in (-1.1, 1.1):
            b.lathe("stone", [(0.4, 2.6), (0.3, 3.1), (0.42, 3.9)], 8, x, y)
    b.lathe("stone", [(2.6, 3.9), (2.7, 4.1), (2.4, 4.25)], 8, start=math.pi / 8)
    z, r = 4.25, 1.75
    for k in range(9):
        tall = 2.3 if k == 0 else 1.0 - 0.03 * k
        b.lathe("white_wall" if k else "stone", [(r, z), (r * 0.97, z + tall)], 8, caps=False, start=math.pi / 8, wraps=3)
        if k == 0:
            for i in range(0, 8, 2):
                with b.within(turn(45 * i)):
                    y = -r * math.cos(math.pi / 8) - 0.02
                    b.quad("lattice_steps", (-0.45, y, z + 0.2), (0.45, y, z + 0.2), (0.45, y, z + 2.0), (-0.45, y, z + 2.0))
        z += tall
        spire_roof(b, 8, r + 0.75, z, 0.42, start=22.5, lift=0.25, push=0.1, pitch=0.42, finial=False, top=0.52, steps=2)
        z += 0.3
        r *= 0.925
    b.lathe("tile_plain", [(r * 1.1, z - 0.1), (r * 0.6, z + 0.5), (0.3, z + 0.7)], 8)
    b.lathe("gold", [(0.2, z + 0.6), (0.42, z + 0.9), (0.14, z + 1.15), (0.34, z + 1.3), (0.12, z + 1.5), (0.27, z + 1.65), (0.1, z + 1.85),
                     (0.2, z + 2.0), (0.05, z + 2.3), (0, z + 3.0)], 10)


@stands_for("석탑")
def small_pagoda(b):
    """Five square stone storeys."""
    for half, z0, z1 in ((2.0, -1, 0.5), (1.7, 0.5, 0.9), (1.45, 0.9, 2.0), (1.65, 2.0, 2.3)):
        b.box("blocks" if z1 < 1 else "stone", (-half, -half, z0), (half, half, z1), bottom=True)
    z, half = 2.3, 1.1
    for k in range(5):
        tall = 0.95 - 0.1 * k
        b.box("stone", (-half, -half, z), (half, half, z + tall))
        if k == 0:
            for i in range(4):
                with b.within(turn(90 * i)):
                    b.quad("gate_door", (-0.35, -half - 0.02, z + 0.1), (0.35, -half - 0.02, z + 0.1), (0.35, -half - 0.02, z + 0.8),
                           (-0.35, -half - 0.02, z + 0.8))
        z += tall
        b.lathe("stone", [((half + 0.15) * 1.414, z), ((half + 0.5) * 1.414, z + 0.12), ((half + 0.5) * 1.414, z + 0.22), (half * 1.0, z + 0.45)],
                4, start=math.pi / 4)
        z += 0.42
        half *= 0.83
    b.lathe("stone", [(0.3, z), (0.4, z + 0.2), (0.15, z + 0.4), (0.25, z + 0.6), (0.06, z + 0.8), (0, z + 1.4)], 8)


# --- walls, bridges and stairs of the village -----------------------------

def garden_wall(b, x0, x1, t=0.9, z=3.1):
    """A wall of mud and field stones, along x."""
    b.box("ochre_wall", (x0, -t / 2, 0.6), (x1, t / 2, z), top=False)
    b.box("rubble", (x0 - 0.02, -t / 2 - 0.1, -1), (x1 + 0.02, t / 2 + 0.1, 0.8))


def wall_coping(b, x0, x1, z=3.1):
    """Straw laid over the wall in two tiers and tied with rope."""
    half = [(1.45, -0.42, 0.0), (1.52, -0.30, 0.04), (1.30, 0.30, 0.24), (0.86, 0.72, 0.42), (1.00, 0.74, 0.46), (0.62, 1.32, 0.66),
            (0.24, 1.66, 0.80)]
    shape = [(-x, up, v) for x, up, v in half] + [(0, 1.72, 0.88)] + half[::-1]
    with b.within(turn(0, 0, 0, z)):
        n = max(2, round((x1 - x0) / 0.5))
        rng = random.Random(n)
        for i in range(n):
            b.tint = rng.uniform(0.85, 1.1)
            b.sweep("thatch", [(x0 + (x1 - x0) * (i + j) / n, 0, 0) for j in (0, 1)], shape, caps=i in (0, n - 1))
        b.tint = 1.0
        n = max(2, round((x1 - x0) / 0.4))
        for s in (-1, 1):
            for y, up, long in ((1.49, -0.34, 0.32), (0.95, 0.73, 0.22)):
                line = [Vector((x0 + (x1 - x0) * i / n, s * y, up)) for i in range(n + 1)]
                fringe(b, line, long, rng, n, 0.6, lambda p, s=s: Vector((0, s, 0)))
        b.face("dark_wood", [(x0, 1.45, -0.42), (x1, 1.45, -0.42), (x1, -1.45, -0.42), (x0, -1.45, -0.42)])
        for s in (-1, 1):
            for y, up in ((1.44, 0.05), (0.97, 0.86), (0.28, 1.68)):
                b.beam("rope", (x0, s * y, up), (x1, s * y, up), 0.09, 0.09)


@stands_for("초가지붕담2", "초가지붕담3")
def village_wall(b):
    """A length of mud wall; the third kind ends at the east."""
    end = 3.85
    garden_wall(b, -end if b.model == "초가지붕담2" else -4.33, end - 0.5)
    wall_coping(b, -end if b.model == "초가지붕담2" else -4.33, end)


@stands_for("초가지붕담4")
def village_corner(b):
    """Joins a wall from the south to a wall from the east; their lines meet at the north-west."""
    with b.within(turn(0, 0, 2.7)):
        garden_wall(b, -3.15, 4.3)
        wall_coping(b, -3.4, 4.3)
    with b.within(turn(90, -2.7, 0)):
        garden_wall(b, -4.3, 3.15)
        wall_coping(b, -4.3, 3.4)


@stands_for("초가지붕담5")
def village_end(b):
    """Closes a wall's straw at the east."""
    wall_coping(b, -0.16, 0.16, 0.42)


@stands_for("초가지붕담1")
def moon_gate(b):
    """The village's gate: a deep straw roof over two mud piers."""
    for s in (-1, 1):
        with b.within(turn(0, s * 2.95, 0)):
            mud_house(b, 1.8, 1.4, 4.9, foot=0.9)
    for y in (-0.75, 0.75):
        b.box("brown_wood", (-2.1, y - 0.15, 4.2), (2.1, y + 0.15, 4.9), bottom=True)
    thatch_roof(b, 9.4, 4.2, 5.0, 1.9, seed=31, layers=3, vines=2)


@stands_for("움막")
def straw_hut(b):
    """A straw store with a door to the south."""
    profile = [(5.25, 0.0), (5.3, 0.5), (4.9, 2.2), (5.0, 2.35), (3.9, 4.2), (4.0, 4.35), (2.7, 6.1), (2.8, 6.25), (1.2, 7.9), (0.5, 8.3)]
    n, size = 24, 3
    run = 0.0
    for (r0, z0), (r1, z1) in zip(profile, profile[1:]):
        step = math.hypot(r1 - r0, z1 - z0) / size
        for i in range(n):
            a0, a1 = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n
            middle = math.degrees((a0 + a1) / 2)
            if abs(middle - 270) < 12 and z1 < 3.9:
                continue  # the doorway
            b.face("thatch", [(r0 * math.cos(a0), r0 * math.sin(a0), z0), (r0 * math.cos(a1), r0 * math.sin(a1), z0),
                              (r1 * math.cos(a1), r1 * math.sin(a1), z1), (r1 * math.cos(a0), r1 * math.sin(a0), z1)],
                   [(i / 2, run), ((i + 1) / 2, run), ((i + 1) / 2, run + step), (i / 2, run + step)])
        run += step
    b.lathe("thatch", [(0.5, 8.3), (0.7, 8.5), (0.35, 8.9)], 12)
    rng = random.Random(8)
    for r, z in ((5.0, 2.3), (4.0, 4.3), (2.8, 6.2)):
        ring = [Vector((r * math.cos(a), r * math.sin(a), z)) for a in (2 * math.pi * i / 48 for i in range(49))]
        if z < 3.9:  # not over the doorway
            ring = [p for p in ring if abs(math.degrees(math.atan2(p.y, p.x)) % 360 - 270) > 12]
            start = next(i for i in range(len(ring)) if math.degrees(math.atan2(ring[i].y, ring[i].x)) % 360 > 270)
            ring = ring[start:] + ring[1:start]
        fringe(b, ring, 0.34, rng, 8, 0.7)
    b.quad("dark", (-1.6, -4.4, 0), (1.6, -4.4, 0), (1.6, -4.0, 4.0), (-1.6, -4.0, 4.0))
    for s in (-1, 1):
        b.beam("brown_wood", (s * 1.5, -5.5, 0), (s * 1.3, -4.3, 4.0), 0.3, 0.3)
    b.beam("brown_wood", (-1.8, -4.9, 2.9), (1.8, -4.9, 2.9), 0.3, 0.3)


def deck_railings(b, half, width, heights, h=1.0):
    """Railings along both sides of a bridge; heights maps x to the deck."""
    for s in (-1, 1):
        stone_railing(b, [(x, s * (width / 2 - 0.25), z) for x, z in heights], h)


@stands_for("다리")
def south_bridge(b):
    """The long south bridge's span: deck at 12, on one pier."""
    b.box("blocks", (-10, -4.9, 10.2), (10, 4.9, 11.85), bottom=True, top=False)
    b.box("stone", (-10, -5.0, 11.6), (10, 5.0, 11.99), bottom=True, top=False)
    b.face("paving", [(-10, -5.0, 12.0), (10, -5.0, 12.0), (10, 5.0, 12.0), (-10, 5.0, 12.0)])
    outline = [(-2.2, 0), (2.2, 0), (2.2, 6.4), (5.2, 10.2), (-5.2, 10.2), (-2.2, 6.4)]
    b.extrude("blocks", outline, 9.0)
    b.box("stone", (-2.6, -4.8, 0), (2.6, 4.8, 1.2))
    deck_railings(b, 10, 10, [(-9.9, 12.0), (9.9, 12.0)], 1.5)


def arched_side(b, x0, x1, y, low, deck, spans, mat="blocks"):
    """One side of a bridge, facing -y: wall from low to deck with round openings (centre, half width, crown)."""
    n = 12
    edges = [x0]
    for middle, r, _ in spans:
        edges += [middle - r, middle + r]
    edges.append(x1)
    for p, q in zip(edges[::2], edges[1::2]):
        b.face(mat, [(p, y, low), (q, y, low), (q, y, deck), (p, y, deck)])
    for middle, r, crown in spans:
        spring = crown - r * 0.8
        points = [(middle - r * math.cos(math.pi * i / n), spring + r * 0.8 * math.sin(math.pi * i / n)) for i in range(n + 1)]
        for (ax, az), (cx, cz) in zip(points, points[1:]):
            b.face(mat, [(ax, y, az), (cx, y, cz), (cx, y, deck), (ax, y, deck)])
            k = 1.14
            o = [(middle + (px - middle) * k, spring + (pz - spring) * k) for px, pz in ((ax, az), (cx, cz))]
            b.face("stone", [(ax, y - 0.1, az), (cx, y - 0.1, cz), (o[1][0], y - 0.1, o[1][1]), (o[0][0], y - 0.1, o[0][1])])
        b.arcs.append((middle, r, spring, points))


def arched_bridge(b, x0, x1, half, low, deck, spans):
    for s in (0, 180):
        b.arcs = []
        with b.within(turn(s)):
            arched_side(b, x0 if s == 0 else -x1, x1 if s == 0 else -x0, -half, low, deck,
                        [(m if s == 0 else -m, r, c) for m, r, c in (spans if s == 0 else spans[::-1])])
    for middle, r, spring, points in b.arcs:  # the vaults, seen from the water
        for (ax, az), (cx, cz) in zip(points, points[1:]):
            b.face("blocks", [(-ax, -half, az), (-ax, half, az), (-cx, half, cz), (-cx, -half, cz)][::-1])
        for s in (-1, 1):
            x = -middle + s * r
            quad = [(x, -half, low), (x, half, low), (x, half, spring), (x, -half, spring)]
            b.face("blocks", quad if s < 0 else quad[::-1])
    b.box("stone", (x0, -half - 0.15, deck - 0.35), (x1, half + 0.15, deck - 0.01), bottom=True, top=False)
    b.face("paving", [(x0, -half - 0.15, deck), (x1, -half - 0.15, deck), (x1, half + 0.15, deck), (x0, half + 0.15, deck)])


@stands_for("다리1")
def landing_bridge(b):
    """A two-arched bridge, deck at 6, with landings to both sides at 3.97."""
    arched_bridge(b, -9.95, 9.95, 3.75, 0, 6.0, [(-6.1, 3.0, 5.0), (6.1, 3.0, 5.0)])
    for s in (-1, 1):  # railings leave the middle open where the original has its steps
        stone_railing(b, [(-9.8, s * 3.6, 6.0), (-2.3, s * 3.6, 6.0)], 1.2)
        stone_railing(b, [(2.3, s * 3.6, 6.0), (9.8, s * 3.6, 6.0)], 1.2)
        stone_railing(b, [(-2.3, s * 3.6, 6.0), (2.3, s * 3.6, 6.0)], 1.2)
    for s in (0, 180):
        with b.within(turn(s)):
            b.box("blocks", (-2.1, -8.0, 0), (2.1, -3.9, 3.97), top=False)
            b.face("paving", [(-2.1, -8.0, 3.97), (2.1, -8.0, 3.97), (2.1, -3.9, 3.97), (-2.1, -3.9, 3.97)])
            b.face("paving", [(-1.6, -10.75, 1.95), (1.6, -10.75, 1.95), (1.6, -8.0, 3.97), (-1.6, -8.0, 3.97)])
            for x in (-1.85, 1.85):
                b.beam("stone", (x, -10.8, 2.2), (x, -8.0, 4.25), 0.45, 0.6)
                b.beam("stone", (x, -8.0, 4.25), (x, -3.9, 4.25), 0.45, 0.6)


@stands_for("다리2")
def bridge_piece(b):
    """One arch that joins on either side; deck at 6."""
    arched_bridge(b, -2.5, 2.5, 3.75, 0, 6.0, [(0, 1.7, 4.4)])
    for s in (-1, 1):
        stone_railing(b, [(-2.45, s * 3.6, 6.0), (2.25, s * 3.6, 6.0)], 1.2)


@stands_for("다리3")
def humped_bridge(b):
    """A bowed bridge; its deck follows the original's curve from 3.23 up to 4.61."""
    deck = [(-10.0, 3.21), (-7.7, 3.61), (-5.5, 3.99), (-4.4, 4.18), (-3.3, 4.35), (-2.2, 4.47), (-1.1, 4.56), (0, 4.61)]
    deck += [(-x, z) for x, z in reversed(deck[:-1])]
    under = [(x, 2.6 * (1 - (x / 10) ** 2)) for x, _ in deck]
    for (x0, z0), (x1, z1), (_, u0), (_, u1) in zip(deck, deck[1:], under, under[1:]):
        b.face("blocks", [(x0, -3.75, u0), (x1, -3.75, u1), (x1, -3.75, z1), (x0, -3.75, z0)])
        b.face("blocks", [(x1, 3.75, u1), (x0, 3.75, u0), (x0, 3.75, z0), (x1, 3.75, z1)])
        b.face("paving", [(x0, -3.9, z0), (x1, -3.9, z1), (x1, 3.9, z1), (x0, 3.9, z0)])
        b.face("blocks", [(x0, 3.75, u0), (x1, 3.75, u1), (x1, -3.75, u1), (x0, -3.75, u0)])
        for s in (-1, 1):
            b.beam("stone", (x0, s * 3.85, z0 - 0.2), (x1, s * 3.85, z1 - 0.2), 0.3, 0.38)
            b.beam("stone", (x0, s * 3.8, u0 + 0.2), (x1, s * 3.8, u1 + 0.2), 0.24, 0.5)
    for s in (-1, 1):
        stone_railing(b, [(x * 0.985, s * 3.6, z) for x, z in deck[::2] + ([] if len(deck) % 2 else [deck[-1]])], 1.1, 2.6)


@stands_for("계단")
def broad_stairs(b):
    """Nine steps up to the north between four low walls; each step as high as the original's."""
    for i in range(8):
        y = -1.65 + i * 0.4
        b.box("stone", (-4.5, y, -0.8), (4.5, 1.6, 0.24 * (i + 1)))
    for x in (-4.78, -1.3, 1.3, 4.78):
        low, high = (-1.8, 0.45), (1.7, 2.42)
        for side in (-1, 1):
            at = x + side * 0.28
            quad = [(at, low[0], -0.8), (at, high[0], -0.8), (at, high[0], high[1]), (at, low[0], low[1])]
            b.face("stone", quad if side > 0 else quad[::-1])
        b.face("stone", [(x - 0.28, low[0], low[1]), (x + 0.28, low[0], low[1]), (x + 0.28, high[0], high[1]), (x - 0.28, high[0], high[1])])
        b.face("stone", [(x - 0.28, low[0], -0.8), (x + 0.28, low[0], -0.8), (x + 0.28, low[0], low[1]), (x - 0.28, low[0], low[1])])


# --- smaller things -------------------------------------------------------

@stands_for("부조")
def stone_lantern(b):
    b.lathe("stone", [(1.0, -0.5), (1.0, 0.3), (0.75, 0.45), (0.35, 0.7), (0.3, 1.4), (0.7, 1.7), (0.75, 1.85)], 6)
    b.lathe("stone", [(0.5, 1.85), (0.5, 2.6)], 6, caps=False)
    for i in range(6):
        with b.within(turn(60 * i)):
            b.quad("ember", (-0.16, -0.45, 1.98), (0.16, -0.45, 1.98), (0.16, -0.45, 2.46), (-0.16, -0.45, 2.46))
    b.lathe("stone", [(0.55, 2.55), (1.1, 2.62), (1.08, 2.75), (0.4, 3.15), (0.2, 3.2), (0.26, 3.4), (0, 3.7)], 6)


@stands_for("궁수담장")
def archery_fence(b):
    """The archers' rail, placed at about half its size: old pale posts like lances, bound with rope."""
    for x in (-6.5, 0, 6.5):
        high = 8.2 if x == 0 else 7.4
        b.beam("bamboo", (x, 0, -1), (x, 0, high), 0.62, 0.62)
        b.box("stone", (x - 0.45, -0.45, -1), (x + 0.45, 0.45, 0.5))
        b.lathe("steel", [(0.3, high), (0.62, high + 0.6), (0.0, high + 2.4)], 4, x, 0)
        for z in (1.1, 5.6, high - 0.5):
            b.lathe("rope", [(0.5, z), (0.5, z + 0.55)], 8, x, 0, False)
    for z in (1.4, 5.9):
        b.beam("bamboo", (-6.7, 0, z), (6.7, 0, z), 0.42, 0.5)
    for i in range(12):
        x = -6.0 + i * 12 / 11
        b.beam("bamboo", (x, 0, 1.4), (x, 0, 5.9), 0.26, 0.26)


@stands_for("과녁01", "과녁02")
def archery_target(b):
    """A straw target on three legs."""
    for x, y in ((-1.0, -0.2), (1.0, -0.2), (0, 1.0)):
        b.beam("brown_wood", (x, y, 0), (x * 0.5, 0.25, 4.4), 0.2, 0.2)
    with b.within(turn(0, 0, -0.15, 2.9)):
        b.extrude("woven", [(1.35 * math.cos(a), 1.35 * math.sin(a)) for a in (math.pi * k / 12 for k in range(24))], 0.5)
        disc = [(1.3 * math.cos(a), -0.27, 1.3 * math.sin(a)) for a in (math.pi * k / 12 for k in range(24))]
        b.face("target", disc, [(0.5 + p[0] / 2.75, 0.5 + p[2] / 2.75) for p in disc])
        b.face("target", [(x, 0.27, z) for x, _, z in reversed(disc)], [(0.5 + p[0] / 2.75, 0.5 + p[2] / 2.75) for p in reversed(disc)])


@stands_for("울타리01", "울타리02")
def bamboo_fence(b):
    """Upright canes tied to two rails, running north to south."""
    half = 1.65 if b.model == "울타리02" else 1.8
    rng = random.Random(6)
    n = 11
    for i in range(n):
        y = -half + 2 * half * i / (n - 1)
        b.lathe("bamboo", [(0.12, -0.6), (0.12, 2.8 + rng.uniform(-0.25, 0.3))], 6, rng.uniform(-0.04, 0.04), y)
    for z in (0.7, 2.1):
        b.beam("bamboo", (0.16, -half, z), (0.16, half, z), 0.14, 0.16)
        b.beam("bamboo", (-0.16, -half, z), (-0.16, half, z), 0.14, 0.16)
    if b.model == "울타리01":
        b.lathe("brown_wood", [(0.2, -0.6), (0.2, 3.7)], 8, 0, half - 0.1)


@stands_for("싸리담1", "싸리담2", "싸리담3")
def brush_fence(b):
    """A thin screen of canes, as long as the original."""
    half = 1.7 if b.model == "싸리담3" else 4.0
    rng = random.Random(half)
    n = int(half * 7)
    for i in range(n):
        y = -half + 2 * half * (i + 0.5) / n
        b.lathe("bamboo", [(0.07, -0.5), (0.06, 2.2 + rng.uniform(-0.2, 0.4))], 5, rng.uniform(-0.05, 0.05), y)
    for z in (0.6, 1.7):
        b.beam("brown_wood", (0.1, -half, z), (0.1, half, z), 0.09, 0.12)
        b.beam("brown_wood", (-0.1, -half, z), (-0.1, half, z), 0.09, 0.12)


@stands_for("나무울타리")
def rail_fence(b):
    railing(b, (-4.0, 0), (4.0, 0), -0.2, 3.8, "brown_wood")


@stands_for("도구점간판", "주점간판")
def shop_sign(b):
    """A tall post with the shop's cloth banner; it hangs to the south with some of the shop's wares."""
    name = "banner_shop" if b.model == "도구점간판" else "banner_inn"
    MATERIALS.setdefault(name, (1, 1))
    b.lathe("brown_wood", [(0.28, -0.5), (0.25, 8.0), (0.2, 15.3)], 10)
    for z in (3.6, 4.1, 12.0, 14.4):
        b.lathe("rope", [(0.3, z), (0.31, z + 0.22)], 10)
    for z in (4.3, 11.45):
        for x in (-0.36, 0.36):
            b.beam("brown_wood", (x, -1.2, z), (x, 1.2, z), 0.14, 0.16)
    b.beam("brown_wood", (0, 3.4, 12.6), (0, -3.4, 13.2), 0.26, 0.3)
    b.beam("brown_wood", (0, 2.0, 14.5), (0, -2.0, 14.2), 0.22, 0.24)
    # Cloth: it hangs loose between the two sticks.
    y0, y1, z0, z1, n = -1.05, 1.05, 4.3, 11.4, 10
    with b.moving("tied", (0, 0, z1), (1, 0, 0), 1, ((0.07, z1 - z0),)):
        for i in range(n):
            t0, t1 = i / n, (i + 1) / n
            x0, x1 = (0.36 + 0.16 * math.sin(math.pi * t) * math.sin(5 * t + 0.6) for t in (t0, t1))
            a, c = z0 + (z1 - z0) * t0, z0 + (z1 - z0) * t1
            uvs = [(0, t0), (1, t0), (1, t1), (0, t1)]
            b.face(name, [(x0 + 0.03, y0, a), (x0 + 0.03, y1, a), (x1 + 0.03, y1, c), (x1 + 0.03, y0, c)], uvs)
            b.face(name, [(-x0, y1, a), (-x0, y0, a), (-x1, y0, c), (-x1, y1, c)], uvs)
    with b.within(turn(270, -0.6, 0, 14.9)):  # the little windmill at the top
        mill_sails(b, 1.45, 0.85, -1, 4.8, 0.6)
    for y, mat in ((2.0, "thatch"), (2.6, "woven"), (3.2, "thatch"), (-2.1, "clay"), (-2.7, "thatch"), (-3.2, "brown_wood")):
        b.beam("rope", (0, y, 12.8), (0, y, 11.9), 0.04, 0.04)  # brooms, baskets and gourds
        b.lathe(mat, [(0.30, 10.5), (0.36, 10.9), (0.14, 11.6), (0.05, 11.9)], 8, 0, y)


def carved_face(b, y, z, size, hat):
    """Glaring eyes, a long nose and bared teeth on the south side of a post whose face is at y."""
    for s in (-1, 1):
        eye = [(s * 0.10, 0.02), (s * 0.42, 0.22), (s * 0.40, 0.02), (s * 0.24, -0.10)]
        points = [(px * size, y - 0.03, z + pz * size) for px, pz in (eye if s > 0 else eye[::-1])]
        b.face("rice", points)
        b.box("dark", (s * 0.27 * size - 0.05 * size, y - 0.05, z - 0.02 * size), (s * 0.27 * size + 0.05 * size, y, z + 0.1 * size))
        b.beam("dark", (s * 0.08 * size, y - 0.05, z + 0.14 * size), (s * 0.46 * size, y - 0.05, z + 0.34 * size), 0.06 * size, 0.08 * size)
    b.box("brown_wood", (-0.10 * size, y - 0.24 * size, z - 0.5 * size), (0.10 * size, y, z + 0.05 * size), bottom=True)
    b.box("dark", (-0.32 * size, y - 0.03, z - 0.92 * size), (0.32 * size, y, z - 0.62 * size))
    for i in range(6):
        x = (-0.29 + 0.1 * i) * size
        for low in (-0.9, -0.76):
            b.box("rice", (x, y - 0.06, z + low * size), (x + 0.085 * size, y, z + (low + 0.12) * size))
    b.lathe(hat, [(0.62 * size, z + 0.5 * size), (0.60 * size, z + 0.95 * size), (0.38 * size, z + 1.0 * size),
                  (0.34 * size, z + 1.45 * size), (0.1 * size, z + 1.5 * size)], 12, 0, y + 0.5 * size)


@stands_for("남장승", "여장승")
def guardian_post(b):
    """A carved guardian post with its title on a board: the great general under heaven, or the one below the earth."""
    man = b.model == "남장승"
    with b.within(turn(0, -0.4, 0)):
        b.lathe("brown_wood", [(0.62, -0.5), (0.55, 2.5), (0.56, 5.6), (0.60, 7.1)], 12)
        b.box("brown_wood", (-0.36, -0.66, 0.9), (0.36, -0.4, 5.3), bottom=True)
        b.quad("post_man" if man else "post_woman", (-0.32, -0.67, 0.95), (0.32, -0.67, 0.95), (0.32, -0.67, 5.25), (-0.32, -0.67, 5.25))
        carved_face(b, -0.58, 6.5, 0.95, "iron" if man else "cap_blue")
        for s in (-1, 1):
            b.box("brown_wood", (s * 0.66 - 0.1, -0.2, 5.7), (s * 0.66 + 0.1, 0.2, 6.9), bottom=True)  # ears
            b.beam("iron" if man else "cap_blue", (s * 0.4, 0, 7.5), (s * 1.4, 0, 7.45), 0.3, 0.14)  # the cap's wings


@stands_for("우물")
def well(b):
    """A square well of worn planks on a low stone bed."""
    b.box("rubble", (-1.3, -1.2, -0.8), (1.3, 1.2, 0.3))
    for s in (-1, 1):  # a wide rim of boards round the mouth
        b.box("planks", (-2.0, min(s * 0.75, s * 1.75), 1.42), (2.0, max(s * 0.75, s * 1.75), 1.56), bottom=True)
        b.box("planks", (min(s * 0.8, s * 2.0), -0.75, 1.42), (max(s * 0.8, s * 2.0), 0.75, 1.56), bottom=True)
    for s in (-1, 1):
        for i in range(4):
            z = 0.36 + i * 0.28
            b.beam("planks", (-1.35, s * 1.05, z), (1.35, s * 1.05, z), 0.2, 0.26)
            b.beam("planks", (s * 1.05, -1.35, z + 0.07), (s * 1.05, 1.35, z + 0.07), 0.2, 0.26)
        b.box("brown_wood", (s * 1.0 - 0.1, -0.1, 0), (s * 1.0 + 0.1, 0.1, 2.4))
    b.face("dark", [(-1, -1, 0.9), (1, -1, 0.9), (1, 1, 0.9), (-1, 1, 0.9)])
    with b.within(turn(90, 0, 0, 2.25) @ Matrix.Rotation(math.radians(90), 4, "X")):
        b.lathe("bark", [(0.15, -1.2), (0.15, 1.2)], 10)
        b.lathe("rope", [(0.2, -0.35), (0.2, 0.35)], 10)
    b.beam("rope", (0.18, 0, 2.2), (0.18, 0, 0.95), 0.05, 0.05)


@stands_for("천막")
def market_awning(b):
    """The market's awning: patched old canvas slung over two tall poles and tied down at its edges."""
    nx, ny = 24, 20
    rng = random.Random(9)
    bumps = {(i, j): rng.uniform(-0.06, 0.06) for i in range(nx + 1) for j in range(ny + 1)}
    tops = ((-1.65, 0.25, 2.1), (1.65, 0.25, 2.1))

    def top(i, j):
        x, y = -7.2 + 14.4 * i / nx, -6.4 + 12.8 * j / ny
        u, v = abs(x) / 7.2, abs(y) / 6.4
        # Pulled in between the ropes, hanging from the tall poles as cloth does.
        x *= 1 - 0.07 * math.sin(math.pi * v) * u ** 3
        y *= 1 - 0.10 * abs(math.sin(math.pi * 1.5 * x / 7.2)) * v ** 3
        peak = max(h * math.exp(-math.hypot((x - px) / 2.6, (y - py) / 3.0)) for px, py, h in tops)
        return x, y, 3.75 + peak * 1.05 + 0.25 * u * v - 0.22 * math.sin(math.pi * u) * v + bumps[i, j]

    def fold(t):
        t %= 2
        return t if t < 1 else 2 - t
    for i in range(nx):
        for j in range(ny):
            at = [(i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)]
            quad = [top(*p) for p in at]
            half = [(i // 8 * 8, j // 10 * 10)] * 4  # each patch keeps to one side of the fold
            uvs = [(fold((p[0] - h[0]) / 8 + h[0] // 8), fold((p[1] - h[1]) / 10 + h[1] // 10)) for p, h in zip(at, half)]
            for c, p in enumerate(at):
                uvs[c] = ((p[0] - i // 8 * 8) / 8 if i // 8 % 2 == 0 else 1 - (p[0] - i // 8 * 8) / 8,
                          (p[1] - j // 10 * 10) / 10 if j // 10 % 2 == 0 else 1 - (p[1] - j // 10 * 10) / 10)
            b.tint = (0.80, 0.92, 0.86, 0.96, 0.84)[(i // 8 * 2 + j // 10) % 5]
            b.face("canvas", quad, uvs)
            b.tint *= 0.6
            b.face("canvas", [(x, y, z - 0.05) for x, y, z in reversed(quad)], uvs[::-1])
            b.tint = 1.0
    # The poles stand where the map keeps cells free for them.
    for x, y, z in ((-6.2, -4.7, 3.9), (-2.7, -5.2, 3.9), (2.8, -4.8, 4.0), (6.9, -5.5, 3.8), (-5.0, 5.6, 3.8), (-2.65, 5.4, 3.9),
                    (2.6, 5.45, 3.9), (6.45, 5.1, 3.8), (-1.65, 0.25, 6.1), (1.65, 0.25, 6.1)):
        b.lathe("bamboo", [(0.12, 0), (0.1, z)], 8, x, y)
    for i, j, dx, dy in ((0, 0, -1, -1), (nx, 0, 1, -1), (0, ny, -1, 1), (nx, ny, 1, 1), (8, 0, 0, -1), (16, 0, 0, -1), (8, ny, 0, 1), (16, ny, 0, 1)):
        x, y, z = top(i, j)
        b.beam("rope", (x, y, z), (x + dx * 0.5, y + dy * 0.5, 0), 0.05, 0.05)


@stands_for("마루")
def low_table(b):
    """The low platforms people sit on; placed at about five times the size."""
    n = 7
    for i in range(n):  # worn boards, none quite level with the next
        x0 = -0.55 + 1.1 * i / n
        b.tint = (0.92, 1.06, 0.85, 1.0, 1.1, 0.88, 0.97)[i]
        b.box("planks", (x0 + 0.004, -0.78, 0.36), (x0 + 1.1 / n - 0.004, 0.78, 0.415 + 0.004 * (i * 5 % 3)), bottom=True, grain="turn")
    b.tint = 1.0
    b.box("brown_wood", (-0.53, -0.76, 0.26), (0.53, 0.76, 0.36), bottom=True)
    for x in (-0.47, 0.47):
        for y in (-0.7, 0.7):
            b.box("brown_wood", (x - 0.05, y - 0.05, 0), (x + 0.05, y + 0.05, 0.26))


@stands_for("뉴주점입구")
def inn_arch(b):
    """The inn's way in, drawn at a quarter of its size: two carved posts and a straw rope; one walks through from east to west."""
    with b.within(_scale(1 / 4.08)):
        with b.within(turn(90)):
            for x in (-3.0, 3.0):
                with b.within(turn(0, x, 0)):
                    b.lathe("brown_wood", [(0.62, -0.5), (0.5, 3.0), (0.55, 7.2)], 12)
                    for s in (0, 180):
                        with b.within(turn(s)):
                            carved_face(b, -0.52, 7.2, 0.9, "cap_blue")
            rope = [(-2.6 + 5.2 * i / 10, 0, 6.3 - 1.0 * math.sin(math.pi * i / 10)) for i in range(11)]
            for p, q in zip(rope, rope[1:]):
                b.beam("thatch", p, q, 0.34, 0.34)
            for i in (2, 4, 6, 8):
                x, _, z = rope[i]
                b.lathe("thatch", [(0.3, z - 1.4), (0.12, z - 0.2)], 8, x, 0)


@stands_for("오크화로")
def fire_bowl(b):
    """A bronze fire bowl on three legs, placed at a sixth of its size."""
    for k in range(3):
        a = 2 * math.pi * k / 3 + 0.5
        b.beam("iron", (9.0 * math.cos(a), 9.0 * math.sin(a), 0), (4.5 * math.cos(a), 4.5 * math.sin(a), 15.0), 1.4, 1.4)
    b.lathe("iron", [(2.5, 13.0), (6.0, 14.5), (8.0, 18.0), (8.6, 20.0), (8.8, 20.6), (7.8, 20.6), (7.4, 19.2)], 16, caps=False)
    b.lathe("ember", [(7.4, 18.8), (0, 19.2)], 12)
    rng = random.Random(3)
    for _ in range(38):  # charcoal over the glow
        a, r = rng.uniform(0, 2 * math.pi), 6.6 * rng.random() ** 0.5
        x, y, s = r * math.cos(a), r * math.sin(a), rng.uniform(0.7, 1.3)
        b.lathe("iron", [(s, 19.0), (s * 0.8, 19.0 + s * 1.1)], 5, x, y, start=a)


# The waterfall the guardian watches over: water springs at the head of the cleft behind the palace and runs
# down it into the stream (ro_city/include/ro_city/river.hpp fall_from()). "x y width;..." in cells, y to the north.
SPRINGS = "140 302 2.4"


@stands_for("폭포석상")
def waterfall_guard(b):
    """The guardian at the waterfall: a stone lion on a high base."""
    with b.within(turn(0, -0.9, 0.1) @ _scale(0.72)):
        b.box("blocks", (-2.6, -2.2, -2), (2.6, 2.2, 3.0))
        b.box("stone", (-2.9, -2.5, 3.0), (2.9, 2.5, 3.5), bottom=True)

        def ball(x, y, z, rx, ry, rz, n=10):
            rings = [(math.sin(math.pi * k / 8), -math.cos(math.pi * k / 8)) for k in range(9)]
            for (r0, h0), (r1, h1) in zip(rings, rings[1:]):
                for i in range(n):
                    a0, a1 = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n
                    points = [(x + rx * r0 * math.cos(a0), y + ry * r0 * math.sin(a0), z + rz * h0),
                              (x + rx * r0 * math.cos(a1), y + ry * r0 * math.sin(a1), z + rz * h0),
                              (x + rx * r1 * math.cos(a1), y + ry * r1 * math.sin(a1), z + rz * h1),
                              (x + rx * r1 * math.cos(a0), y + ry * r1 * math.sin(a0), z + rz * h1)]
                    b.face("stone", points[1:] if r0 < 1e-6 else points[:3] if r1 < 1e-6 else points)
        ball(0, 0.7, 5.2, 1.5, 1.6, 2.1)        # haunches
        ball(0, -0.5, 6.6, 1.35, 1.2, 1.8)      # chest
        ball(0, -1.0, 8.9, 1.35, 1.3, 1.3)      # head
        ball(0, -2.1, 8.5, 0.75, 0.6, 0.6)      # muzzle
        for s in (-1, 1):
            ball(s * 0.85, -1.4, 4.9, 0.45, 0.5, 1.6)
            ball(s * 0.85, -1.9, 3.8, 0.5, 0.75, 0.35)
            ball(s * 1.15, 0.2, 4.0, 0.6, 1.1, 0.5)
            ball(s * 1.1, -0.9, 9.9, 0.35, 0.3, 0.45)
        for k in range(9):  # the curled mane
            a = math.pi * (0.1 + 0.8 * k / 8)
            ball(1.45 * math.cos(a), -0.4, 8.6 + 1.4 * math.sin(a), 0.5, 0.5, 0.5, 7)
        ball(0.0, 2.1, 6.6, 0.35, 0.4, 1.1)


@stands_for("문짝", "기와집대문")
def door_leaf(b):
    """A studded door leaf in place of the plank one."""
    w, h = (1.5, 4.0) if b.model == "문짝" else (1.05, 7.2)
    b.quad("gate_door", (-w, -0.06, 0), (w, -0.06, 0), (w, -0.06, h), (-w, -0.06, h))
    b.quad("gate_door", (w, 0.06, 0), (-w, 0.06, 0), (-w, 0.06, h), (w, 0.06, h))
    b.box("red_wood", (-w - 0.02, -0.055, 0), (w + 0.02, 0.055, h + 0.04))

