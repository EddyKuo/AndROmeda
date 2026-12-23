"""Geffen Tower (법사길드), the six-sided stone spire in the middle of the town, and the crystal (크리스탈).

The original is five six-sided tiers, each narrower than the one below, whose tops slope up to the front, so that
the ledges seem to wind round the tower; a violet crystal on the tip, rose windows round the foot, a deep doorway with
three gems over it to the south, and six low buttresses at the corners. Every measure here is the original's
(originals.py describe); only the ledges, slots, windows, door and stones are made in depth.
"""
import math
import random

from mathutils import Vector

import builder
from prontera.castle import mixed, tone

from . import PICTURES, stands_for
from .look import magic

PICTURES.update({
    "lattice_gef_rose": ("getop_10", 0.235, 0.600, 0.805, 0.880, 0, 2),  # the iron rose with its violet heart
})
builder.MATERIALS["lattice_gef_rose"] = (1, 0.6)

STONE = (1.0, 0.99, 1.0)
# Each tier: radius at its foot, radius at its top, and its top: (height in the middle, rise per cell to the south).
# The foot of a tier is the top of the one below, a cell lower, so that it stands inside it. y: where its middle lies.
TIERS = [  # r0, r1, top, slope, y
    (8.30, 5.90, 10.95, 0.294, 0.00),
    (5.90, 4.50, 17.00, 0.293, -0.15),
    (4.30, 3.30, 22.70, 0.290, -0.35),
    (3.25, 2.50, 26.90, 0.300, -0.40),
    (2.45, 1.70, 30.80, 0.000, -0.55),
]
# The original's six faces are drawn smooth, so on screen the tower is round; here it is twelve-sided, every face
# within the original's (the twelve-sided ring's flats lie 0.85 of the six-sided corner radius out, its faces 0.866).
N = 12
SOUTH = 8  # face 8 of twelve, from the corner at 15 degrees, looks south
ROUND = 0.88


def corners(r, y):
    return [Vector((ROUND * r * math.cos(math.radians(15 + 360 * i / N)), y + ROUND * r * math.sin(math.radians(15 + 360 * i / N)), 0))
            for i in range(N)]


def on_plane(p, top, slope, y):
    return Vector((p.x, p.y, top - slope * (p.y - y)))


class Tier:
    """One tier's six faces: points on face i by (u along it, from its right corner seen from outside; t up it)."""
    def __init__(self, k):
        r0, r1, top, slope, y = TIERS[k]
        below = TIERS[k - 1] if k else None
        self.low = [on_plane(p, below[2] - 1.0, below[3], below[4]) if below else p for p in corners(r0, below[4] if below else 0.0)]
        self.high = [on_plane(p, top, slope, y) for p in corners(r1, y)]
        self.top, self.slope, self.y, self.r1 = top, slope, y, r1

    def at(self, i, u, t, out=0.0):
        j = (i + 1) % N
        p = self.low[i].lerp(self.low[j], u).lerp(self.high[i].lerp(self.high[j], u), t)
        return p + self.normal(i) * out

    def normal(self, i):
        j = (i + 1) % N
        return (self.low[j] - self.low[i]).cross(self.high[i] - self.low[i]).normalized()

    def height(self, i, u):
        """Up the face, in cells, at u."""
        return (self.at(i, u, 1) - self.at(i, u, 0)).length


def body(b, tier, skip=()):
    for i in range(N):
        if i in skip:
            continue
        j = (i + 1) % N
        b.face("gef_tower", [tier.low[i], tier.low[j], tier.high[j], tier.high[i]])


def ledge(b, tier, deep=0.55, out=0.26, seed=1):
    """The rounded lip under each tier's top, and the row of dark slots under it."""
    rng = random.Random(seed)
    for i in range(N):
        j = (i + 1) % N
        h0, h1 = tier.height(i, 0), tier.height(i, 1)
        rows = [(1 - deep / h0, 1 - deep / h1), (1.0, 1.0)]
        with tone(b, mixed(STONE, 1.12)):
            a0, a1 = tier.at(i, 0, rows[0][0], out), tier.at(i, 1, rows[0][1], out)
            c0, c1 = tier.at(i, 0, 1, out), tier.at(i, 1, 1, out)
            b.face("gef_tower", [a0, a1, c1, c0])
            b.face("gef_tower", [c0, c1, tier.high[j], tier.high[i]])
        with tone(b, mixed(STONE, 0.72)):
            b.face("gef_tower", [tier.at(i, 0, rows[0][0]), tier.at(i, 1, rows[0][1]), a1, a0])
        # Slots: about one for every 0.55 cells of the face's width, as the original's picture has them.
        wide = (tier.low[j] - tier.low[i]).length
        n = max(2, round(wide * 0.35 / 0.55 * 2))
        for k in range(n):
            u0, u1 = 0.12 + 0.76 * (k + 0.2) / n, 0.12 + 0.76 * (k + 0.8) / n
            hz = (h0 + h1) / 2
            t0, t1 = 1 - (deep + 0.75) / hz, 1 - (deep + 0.18) / hz
            q = [tier.at(i, u, t, 0.012) for u, t in ((u0, t0), (u1, t0), (u1, t1), (u0, t1))]
            with tone(b, rng.uniform(0.7, 1.0)):
                b.face("dark", q)
                rim = [tier.at(i, u, t, 0.07) for u, t in ((u0, t0), (u1, t0), (u1, t1), (u0, t1))]
            with tone(b, mixed(STONE, 0.85)):
                for (p, p2), (s, s2) in zip(zip(q, rim), zip(q[1:] + q[:1], rim[1:] + rim[:1])):
                    b.face("gef_tower", [p, s, s2, p2])


def disc(b, tier, i, u, z, r):
    """A rose window: the original's picture of the iron rose, in a ring of stone that stands out of the wall."""
    t = (z - tier.at(i, u, 0).z) / (tier.at(i, u, 1).z - tier.at(i, u, 0).z)
    middle, n = tier.at(i, u, t), tier.normal(i)
    j = (i + 1) % N
    across = (tier.low[i] - tier.low[j]).normalized()  # left to right seen from outside
    up = n.cross(across).normalized() * -1
    if up.z < 0:
        up = -up
    if across.cross(up).dot(n) < 0:  # counter-clockwise seen from outside
        across = -across
    ring_ = [(math.cos(2 * math.pi * k / 20), math.sin(2 * math.pi * k / 20)) for k in range(20)]
    b.face("lattice_gef_rose", [middle + n * 0.05 + (across * c + up * s) * r for c, s in ring_], [(0.5 + c / 2, 0.5 + s / 2) for c, s in ring_])
    for (c0, s0), (c1, s1) in zip(ring_, ring_[1:] + ring_[:1]):
        inner0, inner1 = (across * c0 + up * s0) * r, (across * c1 + up * s1) * r
        outer0, outer1 = inner0 * 1.17, inner1 * 1.17
        with tone(b, mixed(STONE, 1.05)):
            b.face("gef_tower", [middle + inner0 + n * 0.2, middle + inner1 + n * 0.2, middle + outer1 + n * 0.2, middle + outer0 + n * 0.2])
            b.face("gef_tower", [middle + outer0 + n * 0.2, middle + outer1 + n * 0.2, middle + outer1, middle + outer0])
        with tone(b, mixed(STONE, 0.6)):
            b.face("gef_tower", [middle + inner1 + n * 0.2, middle + inner0 + n * 0.2, middle + inner0 + n * 0.05, middle + inner1 + n * 0.05])


def front(b, tier):
    """The south face of the lowest tier with its doorway: 3.4 wide, 4 high, 3.4 deep, as the original's."""
    i, j = SOUTH, (SOUTH + 1) % N
    left, right, z_top = -1.8, 1.6, 4.0

    def face_y(z):  # the face is a plane through its foot and its top edge
        p0, p1 = tier.low[i], tier.high[i]
        return p0.y + (p1.y - p0.y) * z / p1.z

    lo, ro, hi_l, hi_r = tier.low[i], tier.low[j], tier.high[i], tier.high[j]
    xl0, xr0 = min(lo.x, ro.x), max(lo.x, ro.x)

    def x_at(z, which):  # the face's left (-1) or right (+1) edge at height z
        p, q = (lo, hi_l) if (lo.x < ro.x) == (which < 0) else (ro, hi_r)
        return p.x + (q.x - p.x) * z / q.z

    top = max(hi_l.z, hi_r.z)
    b.face("gef_tower", [Vector((x_at(0, -1), face_y(0), 0)), Vector((left, face_y(0), 0)), Vector((left, face_y(z_top), z_top)),
                         Vector((x_at(z_top, -1), face_y(z_top), z_top))])
    b.face("gef_tower", [Vector((right, face_y(0), 0)), Vector((x_at(0, 1), face_y(0), 0)), Vector((x_at(z_top, 1), face_y(z_top), z_top)),
                         Vector((right, face_y(z_top), z_top))])
    b.face("gef_tower", [Vector((x_at(z_top, -1), face_y(z_top), z_top)), Vector((x_at(z_top, 1), face_y(z_top), z_top)),
                         Vector((x_at(top, 1), face_y(top), top)), Vector((x_at(top, -1), face_y(top), top))])
    back = -3.9
    with tone(b, 0.55):  # the walls of the doorway, in shadow
        b.face("gef_tower", [Vector((left, back, 0)), Vector((left, face_y(0), 0)), Vector((left, face_y(z_top), z_top)), Vector((left, back, z_top))])
        b.face("gef_tower", [Vector((right, face_y(0), 0)), Vector((right, back, 0)), Vector((right, back, z_top)), Vector((right, face_y(z_top), z_top))])
        b.face("gef_tower", [Vector((left, back, z_top)), Vector((left, face_y(z_top), z_top)), Vector((right, face_y(z_top), z_top)), Vector((right, back, z_top))])
    b.face("dark", [Vector((right, back, 0)), Vector((left, back, 0)), Vector((left, back, z_top)), Vector((right, back, z_top))])
    # The brass frame round the doorway, two frames deep as the picture draws it.
    for w, out in ((0.0, 0.10), (0.22, 0.16)):
        with tone(b, 0.62 if w else 0.48):
            for p, q in (((left - w, -0.1), (left - w, z_top + w)), ((right + w, -0.1), (right + w, z_top + w)),
                         ((left - w - 0.1, z_top + w), (right + w + 0.1, z_top + w))):
                b.beam("gold", (p[0], face_y(p[1]) - out, p[1]), (q[0], face_y(q[1]) - out, q[1]), 0.16, 0.16)
    # Three gems over the door on brass stalks: violet, pale blue in the middle, violet.
    mid = (left + right) / 2
    for x, z, r, mat in ((left + 0.05, 5.55, 0.42, magic()), (mid, 6.05, 0.58, "gef_gem_blue"), (right - 0.05, 5.55, 0.42, magic())):
        y = face_y(z) - 0.18
        with tone(b, 0.62):
            b.beam("gold", (x * 0.55 + mid * 0.45, face_y(z_top + 0.25) - 0.14, z_top + 0.25), (x, y, z - r * 0.7), 0.12, 0.12)
            bezel = [(x + r * 1.22 * math.cos(math.radians(60 * k)), z + r * 1.22 * math.sin(math.radians(60 * k))) for k in range(7)]
            for (p0, q0), (p1, q1) in zip(bezel, bezel[1:]):
                b.beam("gold", (p0, y - 0.1, q0), (p1, y - 0.1, q1), 0.22, 0.12)
        hexagon = [Vector((x + r * math.cos(math.radians(60 * k)), y - 0.25, z + r * math.sin(math.radians(60 * k)))) for k in range(6)]
        b.face(mat, hexagon)
        for p, q in zip(hexagon, hexagon[1:] + hexagon[:1]):
            b.face(mat, [p, q, q + Vector((0, 0.25, 0)), p + Vector((0, 0.25, 0))])


def buttress(b, angle):
    """A low wedge of stone at a corner, from inside the tower out to 10.4 cells, as the original's."""
    with b.within(builder.turn(angle)):
        outline = [(6.4, 0.0), (10.4, 0.0), (10.4, 0.55), (6.4, 3.4)]
        for y0, y1 in ((-0.36, 0.36),):
            pts = [(x, z) for x, z in outline]
            front_ = [Vector((x, y0, z)) for x, z in pts]
            back_ = [Vector((x, y1, z)) for x, z in pts]
            b.face("gef_tower", front_)
            b.face("gef_tower", back_[::-1])
            for k in range(len(pts)):
                m = (k + 1) % len(pts)
                b.face("gef_tower", [front_[m], front_[k], back_[k], back_[m]])
        with tone(b, mixed(STONE, 1.1)):
            b.beam("gef_tower", (6.4, 0, 3.45), (10.45, 0, 0.6), 0.86, 0.14)


@stands_for("법사길드", symmetric=True)
def tower(b):
    tiers = [Tier(k) for k in range(len(TIERS))]
    body(b, tiers[0], skip=(SOUTH,))
    front(b, tiers[0])
    for k, tier in enumerate(tiers[1:], 1):
        body(b, tier)
    for k, tier in enumerate(tiers):
        ledge(b, tier, deep=0.6 if k < 2 else 0.45, out=0.28 if k < 2 else 0.2, seed=k + 1)
    for i in (0, 2, 4, 6, 10):  # the faces that look where the original's five plain faces look
        disc(b, tiers[0], i, 0.5, 3.35, 1.3)
    for i in range(6):
        buttress(b, 60 * i)
    # The tip: a slender six-sided spire of grey and lilac courses, and a small violet gem on its point.
    with tone(b, mixed(STONE, 1.05)):
        b.lathe("gef_tower", [(1.75, 30.6), (1.75, 30.85), (1.55, 30.95)], 6, -0.2, -0.55, caps=True, start=0)
    rows = 9
    for k in range(rows):
        z0, z1 = 30.95 + (36.1 - 30.95) * k / rows, 30.95 + (36.1 - 30.95) * (k + 1) / rows
        r0, r1 = 1.45 * (1 - (z0 - 30.95) / 6.0), 1.45 * (1 - (z1 - 30.95) / 6.0)
        with tone(b, mixed((0.82, 0.80, 0.90), 0.8 + 0.25 * (k % 2))):
            b.lathe("gef_lilac", [(r0, z0), (r1, z1 - 0.06)], 6, -0.2, -0.55, caps=False, start=0)
        with tone(b, 0.55):
            b.lathe("gef_lilac", [(r1, z1 - 0.06), (r1 * 1.04, z1 - 0.03), (r1, z1)], 6, -0.2, -0.55, caps=False, start=0)
    m = magic()
    b.lathe(m, [(0.0, 36.0), (0.36, 36.4), (0.0, 36.95)], 6, -0.2, -0.55, caps=False, start=30)


@stands_for("크리스탈", symmetric=True)
def crystal(b):
    """The floating crystal by the magic school: a pale faceted stone, round above and pointed below (0 to 6.7 high)."""
    with tone(b, (0.95, 0.96, 1.0)):
        b.lathe("gef_crystal", [(0.0, 0.0), (1.55, 3.9), (1.9, 4.6), (1.65, 5.8), (0.0, 6.7)], 8, caps=False)
