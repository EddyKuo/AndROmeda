"""Guild halls, the tavern, the trading post, the clock gate and the inner town wall."""
import math
import random

from mathutils import Matrix, Vector, noise

import builder
from builder import turn

from . import PICTURES, stands_for
from .kit import head_line, holed, ridge, roof, tiles, window

PICTURES.update({
    "pron_crest": ("pron-bgate1", 0.264, 0.127, 0.800, 0.337, 0, 3),      # the beast in the gate pillars' niches
    "pron_vine": ("pron-bgate1", 0.0, 0.345, 1.0, 0.396, 0, 3),
    "pron_gate_scroll": ("pron-bgate2", 0.0, 0.215, 1.0, 0.350, 0, 3),
    "pron_dial": ("pron-ctwr2", 0.605, 0.672, 0.832, 0.902, 1, 1),        # it lies on its side there
    "pron_beer": ("pron-ju-wall", 0.408, 0.043, 0.598, 0.420, 0, 1),
    "lattice_pron_tavern_rose": ("prontrade_04", 0.246, 0.411, 0.344, 0.509, 0, 1),
    "pron_sail": ("prontrade_05", 0.0, 0.0, 1.0, 1.0, 0, 1),
    "pron_board_notes": ("pron-guaw1", 0.078, 0.680, 0.224, 0.754, 0, 1),
    "pron_board_old": ("pron-guaw1", 0.238, 0.680, 0.431, 0.750, 0, 1),
    "pron_map": ("pron-guaw1", 0.234, 0.750, 0.420, 0.864, 0, 1),
    "pron_letter": ("pron-guaw1", 0.090, 0.786, 0.168, 0.880, 0, 1),
})
builder.MATERIALS.update({name: (1, 0.9) for name in PICTURES if name.split("pron_")[-1] in (
    "crest", "vine", "gate_scroll", "dial", "beer", "tavern_rose", "sail", "board_notes", "board_old", "map", "letter")})
builder.PLAIN.update({
    "pron_mortar": ((0.095, 0.066, 0.048), 1, 0), "pron_lantern": ((0.13, 0.19, 0.24), 0.7, 0.1),
    "pron_grey_iron": ((0.20, 0.21, 0.22), 0.65, 0.3), "pron_old_gold": ((0.42, 0.29, 0.08), 0.6, 0.4),
})

TAN = (1.12, 0.86, 0.70)
PALE = (1.05, 0.95, 0.80)


# --- parts ----------------------------------------------------------------

def side(b, angle, out, along=0.0):
    """The frame of one wall: angle 0 south, 90 east, 180 north, 270 west; out is its distance from the middle."""
    return b.within(turn(angle) @ Matrix.Translation((along, -out, 0)))


def dyed(b, color, patchy=0.0, scale=0.55):
    """with dyed(b, ...): ... colours all that is made inside, also parts that choose their own tones.

    patchy: how dark the old, damp patches get.
    """
    class Dye:
        def __enter__(self):
            self.first = len(b.faces)

        def __exit__(self, *_):
            for i in range(self.first, len(b.faces)):
                mat, points, uvs, tint = b.faces[i]
                tint = tint if isinstance(tint, tuple) else (tint,) * 3
                worn = noise.noise(sum(points, Vector()) / len(points) * scale + Vector((7.3, 1.9, 4.1)))
                dark = 1 - patchy * min(1, max(0, (worn - 0.12) * 5)) + 0.25 * patchy * min(0, worn)
                b.faces[i] = (mat, points, uvs, tuple(t * c * dark for t, c in zip(tint, color)))
    return Dye()


def toned(color, tone):
    return tuple(c * tone for c in color)


def stones(b, span, z0, z1, course=0.32, long=0.72, color=TAN, relief=0.07, seamless=False, seed=1, lost=0.02, mat="carved",
           mortar=1.0):
    """Rough stones in courses before dark mortar, facing -y with their faces on y = 0.

    span: (from x, to x), or a function of the height that lists such stretches, for walls with an opening.
    seamless: the same wall again at either end goes on without a seam.
    """
    rows = max(1, round((z1 - z0) / course))
    high, size = (z1 - z0) / rows, builder.MATERIALS[mat][0]
    for row in range(rows):
        low, top = z0 + row * high, z0 + (row + 1) * high
        stretches = span((low + top) / 2) if callable(span) else [span]
        for x0, x1 in stretches:
            b.tint = mortar
            b.face("pron_mortar", [(x0, relief, low), (x1, relief, low), (x1, relief, top), (x0, relief, top)])
            n = max(1, round((x1 - x0) / long))
            step, odd = (x1 - x0) / n, row % 2
            edges = [x0 + (i + 0.5 * odd) * step for i in range(n + 1 - odd)]
            rng = random.Random(seed * 977 + row * 131 + round(x0 * 10))
            edges = [e + (rng.uniform(-0.16, 0.16) * step if x0 + 0.01 < e < x1 - 0.01 else 0) for e in edges]
            if odd:
                edges = [x0, *edges, x1]
            look = [(rng.choice((0.58, 0.68, 0.78, 0.85, 0.92, 1.0)), rng.uniform(0, 0.035), rng.random(), rng.random() < lost)
                    for _ in edges]
            if odd and seamless:
                look[len(edges) - 2] = look[0] = (*look[0][:3], False)
            for (l, r), (tone, back, shift, gone) in zip(zip(edges, edges[1:]), look):
                if gone or r - l < 0.05:
                    continue
                b.tint = toned(color, tone)
                open_l, open_r = (seamless and odd and abs(l - x0) < 1e-6), (seamless and odd and abs(r - x1) < 1e-6)
                l0, r0 = l + (0 if open_l else 0.018), r - (0 if open_r else 0.018)
                l1, r1 = l0 + (0 if open_l else 0.045), r0 - (0 if open_r else 0.045)
                lo, hi = low + 0.016, top - 0.016
                rim = [(l0, relief, lo), (r0, relief, lo), (r0, relief, hi), (l0, relief, hi)]
                face = [(l1, back, lo + 0.04), (r1, back, lo + 0.04), (r1, back, hi - 0.04), (l1, back, hi - 0.04)]
                b.face(mat, face, [(p[0] / size + shift, p[2] / size + shift * 3) for p in face])
                for k in range(4):
                    if (k == 1 and open_r) or (k == 3 and open_l):
                        continue
                    b.tint = toned(color, tone * (0.74 if k == 0 else 1.08 if k == 2 else 0.85))
                    m = (k + 1) % 4
                    b.face(mat, [rim[k], rim[m], face[m], face[k]])
    b.tint = 1.0


def block(b, mat, outline, front, back):
    """A stone with the outline (x, z), counter-clockwise from the south, between two depths; open behind."""
    b.face(mat, [(x, front, z) for x, z in outline])
    for (ax, az), (cx, cz) in zip(outline, outline[1:] + outline[:1]):
        b.face(mat, [(ax, back, az), (cx, back, cz), (cx, front, cz), (ax, front, az)])


def surround(b, inner, width, front, back, mat="carved", color=TAN, seed=1, piece=0.45):
    """Dressed stones along an opening's edge. inner: its (x, z) corners from the lower left over the top."""
    rng = random.Random(seed)
    points = [Vector(p) for p in inner]
    outer = []
    for i, p in enumerate(points):
        before = (p - points[i - 1]).normalized() if i else None
        after = (points[i + 1] - p).normalized() if i + 1 < len(points) else None
        normals = [Vector((-d.y, d.x)) for d in (before, after) if d is not None]
        mean = sum(normals, Vector((0, 0))).normalized()
        outer.append(p + mean * (width / max(0.5, mean.dot(normals[0]))))
    for i in range(len(points) - 1):
        n = max(1, round((points[i + 1] - points[i]).length / piece))
        for k in range(n):
            s, t = k / n, (k + 1) / n
            a, c = points[i].lerp(points[i + 1], s), points[i].lerp(points[i + 1], t)
            d, e = outer[i].lerp(outer[i + 1], s), outer[i].lerp(outer[i + 1], t)
            tone = rng.uniform(0.75, 1.1)
            b.tint = toned(color, tone)
            gap = 0.012
            u = (c - a).normalized() * gap
            block(b, mat, [tuple(c - u), tuple(e - u), tuple(d + u), tuple(a + u)], front + rng.uniform(0, 0.02), back)
    b.tint = 1.0


def picture(b, mat, outline, y=0.0, box=None):
    """A picture on the face (x, z) outline; box: the (left, low, right, high) that the whole picture covers."""
    xs, zs = [x for x, _ in outline], [z for _, z in outline]
    l, d, r, t = box or (min(xs), min(zs), max(xs), max(zs))
    b.face(mat, [(x, y, z) for x, z in outline], [((x - l) / (r - l), (z - d) / (t - d)) for x, z in outline])


def round_outline(x, z, rx, rz, n=20):
    return [(x + rx * math.cos(2 * math.pi * i / n), z + rz * math.sin(2 * math.pi * i / n)) for i in range(n)]


def moulding(b, w, d, steps, mat="carved", color=TAN):
    """Square bands round a body w by d. steps: (from z, to z, how far out)."""
    b.tint = color
    for z0, z1, out in steps:
        b.box(mat, (-w / 2 - out, -d / 2 - out, z0), (w / 2 + out, d / 2 + out, z1), bottom=True)
    b.tint = 1.0


def square_roof(b, mat, low, high, seed=1, width=0.4, course=0.36, hips=0.1, hip_mat=None):
    """Four slopes between two level rectangles (half x, half y, z); the upper one may be a point."""
    def corners(hx, hy, z):
        return [Vector(p) for p in ((-hx, -hy, z), (hx, -hy, z), (hx, hy, z), (-hx, hy, z))]
    p, q = corners(*low), corners(*high)
    for i in range(4):
        j = (i + 1) % 4
        tiles(b, mat, [p[i], p[j], q[j], q[i]] if high[0] > 0.02 else [p[i], p[j], q[i]], width, course, seed=seed * 10 + i,
              under=None)
        if hips:
            ridge(b, hip_mat or mat, p[i], q[i], hips)


def dentils(b, w, d, z, high=0.22, out=0.14, gap=0.36, color=TAN):
    """A row of little blocks under a cornice, all round."""
    b.tint = toned(color, 0.9)
    for angle, long, far in ((0, w, d / 2), (90, d, w / 2), (180, w, d / 2), (270, d, w / 2)):
        n = max(2, round(long / gap))
        with side(b, angle, far):
            for i in range(n):
                x = -long / 2 + (i + 0.5) * long / n
                b.box("carved", (x - gap * 0.27, -out, z), (x + gap * 0.27, 0.01, z + high), top=False, bottom=True)
    b.tint = 1.0


# --- the inner town wall ----------------------------------------------------

@stands_for("시계탑벽")
def town_wall(b):
    """Six cells of old stone wall. Laid every six cells, or closer on the slant, so the stones go on over both ends."""
    half, lean = 0.7, 0.0025
    for angle in (0, 180):
        # Each end lies a hair further out than the other: pieces that overlap must not share a plane.
        tilt = Matrix.Identity(4)
        tilt[1][0] = -lean if angle == 0 else lean
        with b.within(tilt), side(b, angle, half):
            b.tint = toned(PALE, 0.50)
            b.face("carved", [(-3, 0, -1), (3, 0, -1), (3, 0, 0.25), (-3, 0, 0.25)])
            stones(b, (-3, 3), 0.25, 1.08, 0.415, 1.5, PALE, 0.04, True, seed=3 + angle, lost=0)
            stones(b, (-3, 3), 1.14, 4.86, 0.31, 0.72, TAN, 0.10, True, seed=8 + angle, lost=0.03)
            b.tint = toned(PALE, 0.8)
            b.face("carved", [(-3, -0.0, 1.06), (3, -0.0, 1.06), (3, 0.1, 1.16), (-3, 0.1, 1.16)])
            b.tint = 1.0
    tilt = Matrix.Identity(4)
    tilt[2][0] = lean
    with b.within(tilt):
        rng = random.Random(5)
        for angle in (0, 180):
            with side(b, angle, 0):
                b.tint = toned(TAN, 0.5)
                b.face("carved", [(-3, -half - 0.02, 4.86), (3, -half - 0.02, 4.86), (3, -half - 0.02, 5.3), (-3, -half - 0.02, 5.3)])
                b.face("carved", [(3, -half - 0.02, 4.86), (-3, -half - 0.02, 4.86), (-3, 0, 4.86), (3, 0, 4.86)])
                for i in range(8):
                    x0, x1 = -3 + i * 0.75 + 0.015, -3 + (i + 1) * 0.75 - 0.015
                    b.tint = toned(PALE, rng.uniform(0.75, 1.1))
                    out, top = half + rng.uniform(0.03, 0.06), 5.28 + rng.uniform(0, 0.03)
                    b.face("carved", [(x0, -out, 4.9), (x1, -out, 4.9), (x1, -out, top - 0.04), (x0, -out, top - 0.04)])
                    b.face("carved", [(x0, -out, top - 0.04), (x1, -out, top - 0.04), (x1, -out + 0.04, top), (x0, -out + 0.04, top)])
                    b.face("carved", [(x0, -out + 0.04, top), (x1, -out + 0.04, top), (x1, -0.40, top), (x0, -0.40, top)])
                    b.face("carved", [(x0, -0.40, top), (x1, -0.40, top), (x1, -0.40, 5.12), (x0, -0.40, 5.12)])
                b.tint = (0.62, 0.50, 0.36)
                b.face("cream_brick", [(-3, -0.42, 5.15), (3, -0.42, 5.15), (3, 0, 5.18), (-3, 0, 5.18)])
        b.tint = (0.62, 0.50, 0.38)
        for s in (-1, 1):  # seen only where the wall stops
            end = [(s * 3, -0.63, -1), (s * 3, 0.63, -1), (s * 3, 0.63, 5.16), (s * 3, -0.63, 5.16)]
            b.face("cream_brick", end if s > 0 else end[::-1])
    b.tint = 1.0


# --- gates ----------------------------------------------------------------

@stands_for("후문기둥", symmetric=True)
def gate_pillar(b):
    """A pillar that widens under its roof; a beast's head in a niche on every side."""
    w, flare = 2.5, 0.173
    moulding(b, 2.36, 2.36, [(-1, 0.55, 0.07), (0.55, 0.72, 0.04), (0.72, 0.95, 0.06)], color=PALE)
    moulding(b, 2.36, 2.36, [(4.18, 4.34, 0.07), (4.34, 4.46, 0.12), (4.46, 4.86, 0.03), (4.86, 5.0, 0.12), (5.0, 5.12, 0.18)], color=PALE)
    for k, angle in enumerate((0, 90, 180, 270)):
        with side(b, angle, 1.19):
            stones(b, (-1.19, 1.19), 0.95, 4.18, 0.27, 0.52, (1.15, 0.98, 0.74), 0.05, seed=k + 2, lost=0, mortar=(6, 7, 7))
            b.quad("pron_vine", (-1.2, -0.045, 4.48), (1.2, -0.045, 4.48), (1.2, -0.045, 4.84), (-1.2, -0.045, 4.84), v=(0.05, 0.95))
        lean = Matrix.Identity(4)
        lean[1][2], lean[1][3] = -flare, flare * 5.1
        with side(b, angle, w / 2 - 0.02), b.within(lean):
            def wide(z):
                return w / 2 + flare * (z - 5.1) - 0.03
            mouth = [(-0.86, 5.12), (-0.86, 6.0)] + head_line(-0.86, 0.86, 6.86, True)[1:-1] + [(0.86, 6.0), (0.86, 5.12)]

            def beside(z):
                inner = 0.97 if z < 6.0 else math.sqrt(max(0, 0.98 ** 2 - (z - 6.0) ** 2))
                return [(-wide(z), -inner), (inner, wide(z))] if inner > 0.1 else [(-wide(z), wide(z))]
            stones(b, beside, 5.12, 7.2, 0.26, 0.5, (1.0, 0.84, 0.70), 0.06, seed=k + 9, lost=0)
            surround(b, mouth, 0.27, -0.07, 0.1, color=(1.0, 0.86, 0.74), seed=k, piece=0.4)
            ring_, deep = mouth, 0.16
            b.tint = 0.6
            for (x, z), (u, v) in zip(ring_, ring_[1:]):
                b.face("iron", [(x, -0.05, z), (x, deep, z), (u, deep, v), (u, -0.05, v)])
            b.tint = 1.7
            picture(b, "pron_crest", [p for p in reversed(ring_)], deep - 0.02)
            b.tint = 1.0
            b.box("carved", (-1.62, -0.04, 7.2), (1.62, 0.2, 7.32), bottom=True)
            for i in range(7):
                x = -1.38 + i * 0.46
                b.tint = TAN
                b.box("carved", (x - 0.12, -0.12, 7.32), (x + 0.12, 0.1, 7.56), bottom=True, top=False)
                b.tint = 1.0
    b.tint = 0.45
    b.box("carved", (-1.55, -1.55, 7.2), (1.55, 1.55, 7.56))
    b.tint = 1.0
    b.box("carved", (-1.80, -1.80, 7.54), (1.80, 1.80, 7.66), bottom=True)
    b.box("pron_old_gold", (-1.88, -1.88, 7.64), (1.88, 1.88, 7.72), bottom=True)
    square_roof(b, "roof_brown", (1.92, 1.92, 7.68), (0.30, 0.30, 9.60), 4, 0.36, 0.34, 0.11, "carved")
    for angle in (0, 90, 180, 270):
        with side(b, angle, 0.33):
            b.quad("pron_gate_scroll", (-0.33, 0, 9.5), (0.33, 0, 9.5), (0.3, 0.06, 9.76), (-0.3, 0.06, 9.76), u=(0, 0.4))
    b.lathe("carved", [(0.36, 9.72), (0.36, 9.8), (0.12, 9.84), (0.14, 9.98), (0, 10.08)], 8, start=math.pi / 8)


def gate_arch(z, trim=0.0):
    """Half the clock gate's opening at the height z."""
    return (1.6 if z < 3.4 else max(0, 1.6 - (z - 3.4)) if z < 4.2 + trim else 0) + trim


@stands_for("시계탑", symmetric=True)
def clock_gate(b):
    """An arch through the town wall with a clock tower on its back."""
    x, y = 3.9, 1.8
    mouth = [(-1.6, 0), (-1.6, 3.4), (-0.78, 4.2), (0.78, 4.2), (1.6, 3.4), (1.6, 0)]

    def front(z):
        inner = gate_arch(z) + 0.2
        return [(-x + 0.04, -inner), (inner, x - 0.04)] if z < 4.3 else [(-x + 0.04, x - 0.04)]
    for k, (angle, out, span) in enumerate(((0, y, front), (180, y, front), (90, x, (-1.76, 1.76)), (270, x, (-1.76, 1.76)))):
        with side(b, angle, out):
            stones(b, (lambda z: [(-x, -1.85), (1.85, x)]) if k < 2 else (-1.8, 1.8), -0.02, 1.06, 0.54, 1.15, PALE, 0.04, seed=k + 3, lost=0)
            stones(b, span, 1.06, 4.80, 0.312, 0.70, TAN, 0.11, seed=k + 21, lost=0.02)
            end = span(9)[0][1] if callable(span) else 1.8
            b.tint = (0.78, 0.66, 0.50)
            b.face("cream_brick", [(-end, 0.02, 4.8), (end, 0.02, 4.8), (end, 0.02, 6.3), (-end, 0.02, 6.3)])
            if k < 2:
                surround(b, mouth, 0.34, 0, 0.14, color=(1.0, 0.82, 0.74), seed=k, piece=0.62)
                b.tint = 0.5  # half the vault, from this side to the middle
                for (p, pz), (q, qz) in zip(mouth, mouth[1:]):
                    b.face("castle_stone", [(p, 0.01, pz), (p, y, pz), (q, y, qz), (q, 0.01, qz)])
            else:
                b.tint = (0.78, 0.66, 0.50)
                b.face("cream_brick", [(-1.8, 0.02, 6.3), (1.8, 0.02, 6.3), (1.8, 0.02, 6.8), (0, 0.02, 7.95), (-1.8, 0.02, 6.8)])
                b.tint = toned(TAN, 0.75)
                for s in (-1, 1):
                    b.beam("carved", (s * 1.98, -0.08, 6.68), (0, -0.08, 7.92), 0.2, 0.22)
            b.tint = 1.0
    moulding(b, 2 * x - 0.02, 2 * y - 0.02, [(4.78, 4.94, 0.06), (6.2, 6.32, 0.05), (6.54, 6.80, 0.16)], color=toned(TAN, 0.62))
    dentils(b, 2 * x, 2 * y, 6.32, gap=0.42)
    b.tint = 1.0
    for s, seed in ((-1, 1), (1, 2)):
        x0, x1 = sorted((s * 1.75, s * 4.1))
        roof(b, x0, x1, [(-2.06, 6.82), (0, 8.1), (2.06, 6.82)], seed=seed, barge=None)
        for q in (-1, 1):
            b.box("carved", (x0, min(q * 2.04, q * 2.12), 6.66), (x1, max(q * 2.04, q * 2.12), 6.90), bottom=True)
            b.box("pron_old_gold", (x0, min(q * 2.04, q * 2.16), 6.88), (x1, max(q * 2.04, q * 2.16), 6.94), bottom=True)
            for mat, z, wide, high in (("carved", -0.09, 0.14, 0.24), ("pron_old_gold", 0.06, 0.18, 0.07)):
                b.beam(mat, (s * 4.08, q * 2.1, 6.82 + z), (s * 4.08, 0, 8.14 + z), wide, high)
    clock_tower(b)


def clock_tower(b):
    """The clock's storey, its copper roof and the lantern."""
    hx, hy, z0, z1 = 1.74, 1.44, 6.8, 11.4
    b.box("lime_wall", (-hx, -hy, z0), (hx, hy, z1), top=False)
    moulding(b, 2 * hx, 2 * hy, [(z0, z0 + 0.32, 0.10), (z1 - 0.28, z1 - 0.12, 0.10), (z1 - 0.12, z1 + 0.08, 0.22)])
    rng = random.Random(4)
    n = 13
    for i in range(n):
        z = z0 + 0.32 + i * (z1 - z0 - 0.6) / n
        top = z + (z1 - z0 - 0.6) / n - 0.025
        for sx in (-1, 1):
            for sy in (-1, 1):
                b.tint = toned((1.0, 0.80, 0.62), rng.uniform(0.6, 1.0))
                long, wide = (0.44, 0.26) if i % 2 else (0.28, 0.42)
                p, q = sorted((sx * (hx + 0.06), sx * (hx + 0.06 - long))), sorted((sy * (hy + 0.06), sy * (hy + 0.06 - wide)))
                b.box("carved", (p[0], q[0], z), (p[1], q[1], top), bottom=True)
    b.tint = 1.0
    for angle in (0, 180):
        with side(b, angle, hy):
            stone = (1.15, 1.45, 1.50)
            b.tint = toned(stone, 0.95)
            b.box("carved", (-1.28, -0.06, 7.22), (1.28, 0, 11.0), bottom=True)
            for p, q in (((-1.28, 7.31), (1.28, 7.31)), ((-1.28, 10.91), (1.28, 10.91)), ((-1.19, 7.3), (-1.19, 10.9)), ((1.19, 7.3), (1.19, 10.9))):
                b.beam("carved", (p[0], -0.08, p[1]), (q[0], -0.08, q[1]), 0.14, 0.18)
            b.tint = toned(stone, 0.7)
            for p, q in (((-1.02, 7.56), (1.02, 7.56)), ((-1.02, 10.66), (1.02, 10.66)), ((-1.0, 7.5), (-1.0, 10.7)), ((1.0, 7.5), (1.0, 10.7))):
                b.beam("carved", (p[0], -0.06, p[1]), (q[0], -0.06, q[1]), 0.06, 0.06)
            b.tint = 1.0
            rim = round_outline(0, 9.1, 0.93, 0.93, 28)
            with b.within(Matrix.Translation((0, -0.06, 9.1)) @ Matrix.Rotation(math.radians(90), 4, "X")):
                b.lathe("steel", [(1.02, 0), (1.02, 0.07), (0.97, 0.11), (0.90, 0.11), (0.90, 0.03)], 28, caps=False)
            picture(b, "pron_dial", rim, -0.10, (-0.96, 8.14, 0.96, 10.06))
            with b.moving("hour", (0, -0.17, 9.1), (0, 1, 0)):
                hand(b, 0.0, 0.60, 0.11, -0.17)
            with b.moving("minute", (0, -0.20, 9.1), (0, 1, 0)):
                hand(b, 0.0, 0.82, 0.07, -0.20)
            with b.within(Matrix.Translation((0, -0.1, 9.1)) @ Matrix.Rotation(math.radians(90), 4, "X")):
                b.lathe("steel", [(0.10, 0), (0.10, 0.1), (0.05, 0.14)], 10)
            # The little gable that keeps the rain off the pivot
            b.extrude("pron_old_gold", [(-0.14, 9.05), (0, 9.3), (0.14, 9.05)], 0.02)
    for angle in (90, 270):
        with side(b, angle, hx):
            head = [(-0.52, 8.0), *head_line(-0.52, 0.52, 9.86, True), (0.52, 8.0)]
            surround(b, head[1:-1], 0.28, -0.10, 0, color=(1.0, 0.78, 0.60), piece=0.3)
            window(b, -0.52, 0.52, 8.0, 9.86, True, "lattice_glass", "white_wood", -0.1, 0.06, bars=1, thick=0.15)
    copper, aged = "roof_copper", (1.5, 0.56, 0.62)
    with dyed(b, aged):
        square_roof(b, copper, (2.02, 1.74, 11.42), (1.56, 1.30, 12.68), 3, 0.40, 0.32, 0)
        square_roof(b, copper, (1.60, 1.34, 12.66), (0.78, 0.68, 13.34), 5, 0.40, 0.32, 0)
        square_roof(b, copper, (0.98, 0.86, 15.2), (0.70, 0.60, 15.76), 7, 0.28, 0.2, 0)
        square_roof(b, copper, (0.70, 0.60, 15.76), (0.06, 0.05, 16.22), 8, 0.28, 0.2, 0)
    for low, high, size in (((2.02, 1.74, 11.42), (1.56, 1.30, 12.68), 0.1), ((1.60, 1.34, 12.66), (0.78, 0.68, 13.34), 0.1),
                            ((0.98, 0.86, 15.2), (0.70, 0.60, 15.76), 0.06), ((0.70, 0.60, 15.76), (0.06, 0.05, 16.22), 0.06)):
        for sx in (-1, 1):  # pale seams on the corners
            for sy in (-1, 1):
                b.tint = (0.62, 0.85, 0.84)
                b.beam("carved", (sx * low[0], sy * low[1], low[2] + 0.05), (sx * high[0], sy * high[1], high[2] + 0.05), size * 1.7, size * 1.7)
    b.tint = 1.0
    for z in (11.42, 12.66):
        wide, deep = (2.06, 1.78) if z < 12 else (1.62, 1.36)
        b.tint = (0.75, 1.0, 1.0)
        b.box("verdigris", (-wide, -deep, z - 0.05), (wide, deep, z + 0.03), bottom=True)
    b.tint = 1.0
    moulding(b, 1.5, 1.3, [(13.2, 13.42, 0.08)], "pron_lantern", 1.0)
    for angle, half, far in ((0, 0.75, 0.65), (90, 0.65, 0.75), (180, 0.75, 0.65), (270, 0.65, 0.75)):
        with side(b, angle, far):
            wide = half * 0.36
            at = [-half, 0, half]
            for m in (-half * 0.48, half * 0.48):
                i = 0 if m < 0 else 1
                holed(b, "pron_lantern", at[i], at[i + 1], 13.42, 15.08, [(m - wide, m + wide, 13.6, 14.72, "pointed")], 0.14, back="dark")
                line = [(m - wide, 13.6), *head_line(m - wide, m + wide, 14.72, "pointed"), (m + wide, 13.6)]
                b.tint = 1.5
                for p, q in zip(line, line[1:]):
                    b.beam("pron_lantern", (p[0], -0.03, p[1]), (q[0], -0.03, q[1]), 0.08, 0.07)
                b.tint = 1.0
                b.box("iron", (m - 0.015, 0.06, 13.6), (m + 0.015, 0.09, 14.6))
                b.box("iron", (m - wide, 0.06, 14.1), (m + wide, 0.09, 14.13))
            for p in (-half, 0, half):
                b.box("pron_lantern", (p - 0.06, -0.07, 13.42), (p + 0.06, 0.02, 15.08))
    moulding(b, 1.5, 1.3, [(15.0, 15.1, 0.06), (15.1, 15.2, 0.14)], "pron_lantern", 1.0)
    b.lathe("verdigris", [(0.16, 16.1), (0.08, 16.25), (0.07, 16.4)], 10, caps=False)
    b.lathe("steel", [(0.07, 16.4), (0.18, 16.48), (0.21, 16.6), (0.16, 16.73), (0.05, 16.8), (0.03, 16.95), (0, 17.0)], 10)


def hand(b, x, long, wide, y):
    """A clock's hand that points at twelve."""
    z = 9.1
    b.face("steel", [(x + u * wide, y, z + v) for u, v in (
        (-0.3, -0.16), (0.3, -0.16), (0.35, long * 0.55), (1, long * 0.68), (0, long), (-1, long * 0.68), (-0.35, long * 0.55))])


# --- timber houses --------------------------------------------------------

BRICK = (0.80, 0.69, 0.52)


def leaning(by, z=0.0):
    """A wall that leans in by that much for each cell above the height z."""
    tilt = Matrix.Identity(4)
    tilt[1][2], tilt[1][3] = by, -by * z
    return tilt


ORANGE = (0.62, 0.98, 0.86)  # the tavern's tiles, browned by age


def wall(b, outline, mat="cream_brick", color=BRICK, y=0.0, fine=1.0):
    """A flat wall; outline (x, z) counter-clockwise from outside. Stained and replaced bricks lie in groups on it."""
    b.tint = color
    size = builder.MATERIALS[mat][0] / fine
    b.face(mat, [(x, y, z) for x, z in outline], [(x / size, z / size) for x, z in outline])
    if mat == "cream_brick":
        stains(b, outline, color, y, fine)
    b.tint = 1.0


def stains(b, outline, color=BRICK, y=0.0, fine=1.0):
    """Odd bricks: ochre, brown and grey ones where the wall was mended or stays damp."""
    xs, zs = [x for x, _ in outline], [z for _, z in outline]
    edges = list(zip(outline, outline[1:] + outline[:1]))

    def inside(x, z):
        return all((cx - ax) * (z - az) - (cz - az) * (x - ax) > 0.02 for (ax, az), (cx, cz) in edges)
    high, long = 1 / 3 / fine, 0.62 / fine
    rng = random.Random(round(sum(xs) * 31 + sum(zs) * 17))
    for row in range(int(max(zs) / high) + 1):
        z = row * high + 0.02
        x = min(xs) + rng.uniform(0, long)
        while x < max(xs):
            wide = long * rng.uniform(0.6, 1.2)
            spot = noise.noise(Vector((x * 0.45, z * 0.6, min(xs) * 3.1 + len(xs)))) + (0.22 if z < 1.6 else 0)
            corners = ((x, z), (x + wide, z), (x, z + high), (x + wide, z + high))
            if rng.random() < max(0.06, spot * 1.5) and all(inside(*q) for q in corners):
                tone = rng.choice(((0.92, 0.66, 0.36), (0.72, 0.50, 0.28), (0.62, 0.56, 0.48), (0.55, 0.40, 0.26), (1.0, 0.86, 0.62)))
                b.tint = tuple(0.95 * t * c / k for t, c, k in zip(tone, color, BRICK))
                top = z + high - 0.035
                u, v = rng.random(), rng.random()
                b.face("carved", [(p, y - 0.025, q) for p, q in ((x, z), (x + wide, z), (x + wide, top), (x, top))],
                       [(u + p / 3, v + q / 3) for p, q in ((x, z), (x + wide, z), (x + wide, top), (x, top))])
            x += wide + 0.03


def broad_roof(b, x0, x1, profile, mat, seed=1, color=(1, 1, 1), patchy=0.5, width=0.58, course=0.5, barge="timber", size=0.36):
    """kit.roof with larger, mossy tiles and heavier boards."""
    with dyed(b, color, patchy):
        for i, ((y0, z0), (y1, z1)) in enumerate(zip(profile, profile[1:])):
            corners = [(x0, y0, z0), (x1, y0, z0), (x1, y1, z1), (x0, y1, z1)]
            tiles(b, mat, corners if z1 >= z0 else [corners[2], corners[3], corners[0], corners[1]], width, course, seed=seed * 10 + i)
        y, z = max(profile, key=lambda q: q[1])
        ridge(b, mat, (x0 - 0.05, y, z + 0.08), (x1 + 0.05, y, z + 0.08))
    if barge:
        for (y0, z0), (y1, z1) in zip(profile, profile[1:]):
            for x in (x0, x1):
                b.beam(barge, (x, y0, z0 - 0.1), (x, y1, z1 - 0.1), 0.18, size)


def bars(b, size, *lines, y=-0.02, thick=0.18, mat="timber"):
    """Timbers on a wall: (x, z, x, z)."""
    rng = random.Random(len(lines) * 7 + round(size * 100))
    for i, (x0, z0, x1, z1) in enumerate(lines):
        b.tint = rng.uniform(0.8, 1.25)
        out = y - (i % 3) * 0.008
        b.beam(mat, (x0, out, z0), (x1, out, z1), thick, size)
    b.tint = 1.0


def arched(x, low, high, wide):
    return [(x - wide / 2, low), *head_line(x - wide / 2, x + wide / 2, high, True, 8), (x + wide / 2, low)]


def stone_window(b, x, low, high, wide, glass="lattice_green", trim=0.26, color=(1.15, 0.92, 0.56), seed=1):
    """An arched light in yellow dressed stones, on the face of a wall."""
    rim = arched(x, low, high, wide)
    b.face(glass, [(p, -0.05, z) for p, z in reversed(rim)], [(p - x, z) for p, z in reversed(rim)])
    surround(b, rim, trim, -0.13, 0.0, color=color, seed=seed, piece=0.42)
    b.tint = color
    b.box("carved", (x - wide / 2 - trim * 1.2, -0.2, low - 0.2), (x + wide / 2 + trim * 1.2, 0, low), bottom=True)
    b.tint = 1.0
    b.box("iron", (x - wide / 2, -0.05, (low + high) / 2 - 0.03), (x + wide / 2, -0.02, (low + high) / 2 + 0.03), bottom=True)


def small_window(b, x, low, high, wide):
    """A dark arched hole with an iron cross."""
    rim = arched(x, low, high, wide)
    b.face("lattice_dark", [(p, -0.05, z) for p, z in reversed(rim)], [(p, z) for p, z in reversed(rim)])
    surround(b, rim, 0.12, -0.09, 0, color=(0.75, 0.62, 0.45), piece=0.5)
    bars(b, 0.05, (x, low, x, high), (x - wide / 2, (low + high) / 2, x + wide / 2, (low + high) / 2), y=-0.05, thick=0.05, mat="iron")


def barred_window(b, x, low, high, wide):
    """A heavy red-brown frame with upright bars and a sill."""
    b.tint = (2.6, 1.35, 0.62)  # old yellow glass
    b.quad("lattice_glass", (x - wide / 2, -0.05, low), (x + wide / 2, -0.05, low), (x + wide / 2, -0.05, high), (x - wide / 2, -0.05, high), v=(0, 1.5))
    b.tint = 1.0
    with dyed(b, (2.0, 1.25, 0.95)):
        h = wide / 2 + 0.07
        bars(b, 0.17, (x - h, low - 0.05, x - h, high + 0.05), (x + h, low - 0.05, x + h, high + 0.05), y=-0.07, thick=0.18)
        bars(b, 0.2, (x - h - 0.12, high + 0.08, x + h + 0.12, high + 0.08), (x - h - 0.16, low - 0.08, x + h + 0.16, low - 0.08), y=-0.09, thick=0.24)
        bars(b, 0.06, *[(x + wide * k, low, x + wide * k, high) for k in (-0.25, 0, 0.25)], y=-0.05, thick=0.06)
        bars(b, 0.06, (x - wide / 2, low + (high - low) * 0.66, x + wide / 2, low + (high - low) * 0.66), y=-0.06, thick=0.06)


def shutter_window(b, x, low, high, wide, shutters=True):
    """Pale frames with curtains behind the glass and louvred shutters."""
    b.quad("lattice_glass", (x - wide / 2, -0.05, low), (x + wide / 2, -0.05, low), (x + wide / 2, -0.05, high), (x - wide / 2, -0.05, high))
    for s in (-1, 1):  # drawn curtains
        p, q, r = x + s * wide * 0.48, x + s * wide * 0.28, x + s * wide * 0.40
        line = [(p, -0.065, low), (r, -0.065, low), (q, -0.065, high), (p, -0.065, high)]
        b.tint = 0.75
        b.face("cloth_white", line if s < 0 else line[::-1])
    b.tint = 1.0
    h = wide / 2 + 0.05
    for x0, z0, x1, z1 in ((x - h, low - 0.1, x - h, high + 0.1), (x + h, low - 0.1, x + h, high + 0.1), (x - h, high + 0.05, x + h, high + 0.05),
                           (x - h - 0.08, low - 0.06, x + h + 0.08, low - 0.06)):
        b.beam("shutter_cream", (x0, -0.06, z0), (x1, -0.06, z1), 0.14, 0.12)
    b.beam("shutter_cream", (x, -0.05, low), (x, -0.05, high), 0.06, 0.07)
    b.beam("shutter_cream", (x - wide / 2, -0.05, low + (high - low) * 0.62), (x + wide / 2, -0.05, low + (high - low) * 0.62), 0.06, 0.06)
    if not shutters:
        return
    leaf = wide * 0.62
    for s in (-1, 1):
        p, q = sorted((x + s * (h + 0.1), x + s * (h + 0.1 + leaf)))
        b.box("shutter_cream", (p, -0.09, low - 0.1), (q, 0, high + 0.1), bottom=True)
        b.tint = 0.42
        b.face("shutter_cream", [(p + 0.1, -0.095, low + 0.02), (q - 0.1, -0.095, low + 0.02), (q - 0.1, -0.095, high - 0.02), (p + 0.1, -0.095, high - 0.02)])
        n = 9
        for i in range(n):
            z = low + 0.02 + (high - low - 0.04) * i / n
            b.tint = 0.8 + 0.1 * (i % 2)
            b.face("shutter_cream", [(p + 0.1, -0.13, z), (q - 0.1, -0.13, z), (q - 0.1, -0.095, z + (high - low) / n * 0.8), (p + 0.1, -0.095, z + (high - low) / n * 0.8)])
        b.tint = 1.0


for _name, _color in (("red", (0.62, 0.02, 0.015)), ("green", (0.02, 0.25, 0.12)), ("orange", (0.85, 0.24, 0.015))):
    builder.PLAIN["pron_bulb_" + _name] = (_color, 0.35, 0)
BULBS = ("red", "green", "orange", "green", "red", "orange", "red", "green", "orange", "green", "red")


def beer_sign(b, x, z, rx, rz):
    """The brewer's oval board with a string of coloured lanterns round its lower part, hung off the wall."""
    front, back = -0.46, -0.34
    rim = round_outline(x, z, rx, rz, 28)
    picture(b, "pron_beer", rim, front)
    b.face("iron", [(p, back, q) for p, q in reversed(rim)])
    for (p, pz), (q, qz) in zip(rim, rim[1:] + rim[:1]):
        b.beam("cap_blue", (p, (front + back) / 2 - 0.02, pz), (q, (front + back) / 2 - 0.02, qz), 0.18, 0.13)
    b.beam("iron", (x, 0, z + rz + 0.32), (x, -0.6, z + rz + 0.32), 0.1, 0.1)
    b.beam("iron", (x, 0, z + rz + 0.02), (x, -0.42, z + rz + 0.30), 0.06, 0.06)
    for s in (-1, 1):
        b.beam("iron", (x + s * 0.1, (front + back) / 2, z + rz - 0.02), (x, (front + back) / 2, z + rz + 0.32), 0.05, 0.05)
    for i, color in enumerate(BULBS):
        a = math.radians(155 + 230 * i / (len(BULBS) - 1))
        p, q = x + (rx + 0.24) * math.cos(a), z + (rz + 0.24) * math.sin(a)
        with b.within(Matrix.Translation((p, (front + back) / 2 - 0.02, q))):
            b.lathe("iron", [(0.06, 0.24), (0.06, 0.31)], 6)
            b.lathe("pron_bulb_" + color, [(0, -0.27), (0.14, -0.18), (0.19, 0), (0.14, 0.18), (0.05, 0.25)], 8)


def bunting(b, x0, x1, z, n):
    """Half-round cloths in a row below a beam."""
    wide = (x1 - x0) / n
    for i in range(n):
        m, color = x0 + (i + 0.5) * wide, ("cloth_red", "cloth_orange", "cloth_green")[i % 3]
        b.tint = 0.85 + 0.2 * (i % 2)
        rim = [(m + wide * 0.5 * math.cos(math.pi + math.pi * k / 8), z + wide * 0.55 * math.sin(math.pi + math.pi * k / 8)) for k in range(9)]
        b.face(color, [(p, -0.16 - 0.10 * math.sin(math.pi * k / 8), q) for k, (p, q) in enumerate(rim)])
    b.tint = 1.0


@stands_for("주점")
def tavern(b):
    """The brewer's hall: a long roof behind, a nave with its gable over the porch, and a leaning tower."""
    b.tint = toned(PALE, 0.5)
    b.box("carved", (-8.45, -8.4, -1), (3.5, 8.1, 0.06), top=False)
    b.tint = 1.0
    tavern_front(b)
    tavern_hall(b)
    tavern_tower(b)


def tavern_front(b):
    """The porch block with its flat roofs, the nave above it and the two stone shoulders."""
    with side(b, 0, 8.52), b.within(leaning(0.075)):
        b.tint = BRICK
        holed(b, "cream_brick", -8.45, 3.55, 0, 6.8, [(-4.3, -0.6, 0, 3.62)], 0.06, back=None)
        for x0, x1 in ((-8.4, -4.6), (-0.3, 3.5)):
            stains(b, [(x0, 0), (x1, 0), (x1, 6.5), (x0, 6.5)])
        b.tint = 1.0
        bars(b, 0.5, *[(x, 0, x, 6.8) for x in (-8.22, -4.62, -0.28, 3.32)])
        bars(b, 0.42, (-8.4, 1.9, -4.6, 1.9), (-0.3, 1.9, 3.5, 1.9), (-8.4, 5.85, 3.5, 5.85), (-8.4, 6.6, 3.5, 6.6), (-8.4, 0.22, -4.5, 0.22),
             (-0.4, 0.22, 3.5, 0.22), (-4.6, 3.84, -0.3, 3.84))
        bars(b, 0.3, (-7.9, 1.75, -6.45, 0.45), (-4.95, 1.75, -6.4, 0.45), (0.05, 1.75, 1.5, 0.45), (3.0, 1.75, 1.55, 0.45), y=0.0)
        stone_window(b, -6.42, 3.05, 5.15, 1.15, seed=2), stone_window(b, 1.52, 3.05, 5.15, 1.15, seed=3)
        beer_sign(b, -2.45, 5.02, 1.06, 1.16)
    # The porch
    y0, y1, x0, x1, top = -8.5, -3.95, -4.3, -0.6, 3.62
    b.tint = toned(BRICK, 0.75)
    b.face("cream_brick", [(x0, y0, 0), (x0, y1, 0), (x0, y1, top), (x0, y0 + 0.26, top)])
    b.face("cream_brick", [(x1, y1, 0), (x1, y0, 0), (x1, y0 + 0.26, top), (x1, y1, top)])
    b.tint = 0.7
    b.face("timber", [(x1, y0, top), (x0, y0, top), (x0, y1, top), (x1, y1, top)])
    b.tint = 1.0
    b.face("dark", [(x0, y1, 0), (x1, y1, 0), (x1, y1, top), (x0, y1, top)])
    b.tint = 0.85
    b.face("paving", [(x0, y0, 0.02), (x1, y0, 0.02), (x1, y1, 0.02), (x0, y1, 0.02)])
    for i in range(6):
        b.tint = (0.95, 1.1, 0.8)[i % 3]
        b.box("planks", (-3.45, -8.4 + i * 0.74, 0), (-1.45, -8.4 + i * 0.74 + 0.7, 0.05))
    b.tint = 1.0
    for angle, out, s in ((90, 3.52, 1), (270, 8.42, -1)):  # the block's own sides; x runs north on the east one
        with side(b, angle, out):
            f, n = -8.5 * s, 0.8 * s
            ends = [(min(f, n), 0), (max(f, n), 0)]
            wall(b, [*ends, (n, 7.7), (f + 0.5 * s, 6.75)] if s > 0 else [*ends, (f + 0.5 * s, 6.75), (n, 7.7)])
            bars(b, 0.46, (-8.3 * s, 0, -7.8 * s, 6.8), (-5.1 * s, 0.2, -5.1 * s, 6.2), (-2.6 * s, 0, -2.6 * s, 7.3))
            bars(b, 0.4, (-8.2 * s, 5.75, -2.3 * s, 6.45), (-8.1 * s, 6.55, -2.3 * s, 7.2), (-8.3 * s, 1.95, -2.3 * s, 1.95), (-8.3 * s, 0.22, -2.3 * s, 0.22))
            bars(b, 0.28, (-7.9 * s, 1.75, -7.0 * s, 0.4), (-5.6 * s, 1.75, -6.6 * s, 0.4), (-4.8 * s, 1.75, -4.0 * s, 0.4), (-2.9 * s, 1.75, -3.7 * s, 0.4), y=0.0)
            for i, m in enumerate((-6.65, -3.8)):
                stone_window(b, m * s, 3.2, 4.85, 0.95, seed=i + 5)
    for x0, x1, s in ((-8.7, -4.95, -1), (-0.05, 3.75, 1)):  # flat roofs on both sides of the nave
        with dyed(b, ORANGE, 0.5):
            tiles(b, "roof_orange", [(x0, -8.45, 7.02), (x1, -8.45, 7.02), (x1, -2.2, 7.68), (x0, -2.2, 7.68)], 0.58, 0.5, seed=12 + s)
        b.beam("timber", (x0, -8.36, 6.86), (x1, -8.36, 6.86), 0.2, 0.34)
        edge = x0 + 0.08 if s < 0 else x1 - 0.08
        b.beam("timber", (edge, -8.45, 6.88), (edge, -2.2, 7.54), 0.18, 0.32)
    for s in (-1, 1):  # the stone shoulders that carry the hall's corner
        with b.within(Matrix.Translation((-2.45, 0, 0))):
            outline = [(0, 0.05), (7.6, 0.05), (7.6, 7.1), (5.95, 9.25), (0, 9.25)]
            outline = outline if s > 0 else [(-x, z) for x, z in reversed(outline)]
            b.tint = toned(BRICK, 0.95)
            b.face("cream_brick", [(x, -2.25, z) for x, z in outline])
            b.face("cream_brick", [(x, 0.78, z) for x, z in reversed(outline)])
            for p, q in (((7.6, 0.05), (7.6, 7.1)), ((7.6, 7.1), (5.95, 9.25)), ((5.95, 9.25), (2.4, 9.25))):
                b.tint = toned(BRICK, 0.95 if p[1] < 1 else 1.15)
                face = [(p[0] * s, -2.25, p[1]), (p[0] * s, 0.78, p[1]), (q[0] * s, 0.78, q[1]), (q[0] * s, -2.25, q[1])]
                b.face("cream_brick", face if s > 0 else face[::-1])
            rng = random.Random(s + 4)
            for y0, y1 in ((-2.33, -1.98), (0.5, 0.84)):  # coping stones along the edges
                for p, q in (((7.66, 7.1), (5.98, 9.3)), ((5.98, 9.3), (2.4, 9.3))):
                    for i in range(4):
                        a, c = Vector(p).lerp(Vector(q), i / 4), Vector(p).lerp(Vector(q), (i + 1) / 4 - 0.02)
                        b.tint = toned(PALE, rng.uniform(0.7, 1.0))
                        b.beam("carved", (a.x * s, (y0 + y1) / 2, a.y), (c.x * s, (y0 + y1) / 2, c.y), y1 - y0, 0.16)
            b.tint = 1.0
    for angle, x in ((90, 5.12), (270, 10.02)):
        with side(b, angle, x):
            f, n = (-2.2, 0.75) if angle == 90 else (-0.75, 2.2)
            bars(b, 0.36, (f + 0.2, 0, f + 0.2, 7.0), (n - 0.2, 0, n - 0.2, 7.0))
            bars(b, 0.34, (f, 1.5, n, 1.5), (f, 5.1, n, 5.1), (f, 6.9, n, 6.9), (f, 0.2, n, 0.2))
            small_window(b, (f + n) / 2, 3.1, 4.2, 0.7)
    with side(b, 0, 2.3):
        bars(b, 0.32, (4.4, 0, 4.4, 7.0), (-9.3, 0, -9.3, 7.0), (3.6, 6.95, 5.1, 6.95), (-10.0, 6.95, -8.5, 6.95))
    # The nave
    with side(b, 0, 8.18):
        wall(b, [(-4.95, 6.7), (0.05, 6.7), (0.05, 9.85), (-2.45, 12.75), (-4.95, 9.85)])
        bars(b, 0.44, (-4.74, 6.8, -4.74, 9.8), (-0.16, 6.8, -0.16, 9.8))
        bars(b, 0.40, (-4.95, 7.05, 0.05, 7.05), (-4.95, 9.62, 0.05, 9.62), (-3.75, 11.15, -1.15, 11.15))
        bars(b, 0.30, (-4.5, 9.95, -2.5, 9.9 + 0.1), (-3.5, 10.95, -2.5, 9.85), (-1.4, 10.95, -2.4, 9.85), y=0.0)
        stone_window(b, -2.45, 7.55, 9.05, 1.0, trim=0.22, seed=9)
    for angle, x, s in ((90, 0.02, 1), (270, 4.92, -1)):
        with side(b, angle, x):
            p, q = sorted((-8.15 * s, 0.8 * s))
            wall(b, [(p, 6.7), (q, 6.7), (q, 9.9), (p, 9.9)], color=toned(BRICK, 0.85))
            bars(b, 0.34, (p, 9.6, q, 9.6), (-7.95 * s, 7, -7.95 * s, 9.6), (-2.5 * s, 7.4, -2.5 * s, 9.6))
            small_window(b, -6.5 * s, 8.0, 9.15, 0.62), small_window(b, -4.5 * s, 8.0, 9.15, 0.62)
    with b.within(Matrix.Translation((-2.45, 0, 0)) @ turn(90)):
        broad_roof(b, -8.5, 4.3, [(-2.95, 9.66), (0, 13.08), (2.95, 9.66)], "roof_orange", 6, ORANGE)


def tavern_hall(b):
    """The long hall along the north side."""
    with side(b, 180, 8.12):  # x runs west; the world's x is -x here
        wall(b, [(-3.55, 0), (8.45, 0), (8.45, 9.35), (-3.55, 9.35)])
        bars(b, 0.55, (-3.3, 0, -3.3, 9.2), (2.45, 0, 2.45, 5.9), (8.2, 0, 8.2, 9.2))
        bars(b, 0.5, (-3.5, 8.7, 8.4, 8.7), (-3.5, 6.65, 8.4, 6.65), (-3.5, 1.6, 8.4, 1.6))
        bars(b, 0.4, (-3.5, 0.2, 8.4, 0.2))
        stone_window(b, -0.35, 3.5, 5.15, 1.2, seed=4), stone_window(b, 5.25, 3.5, 5.15, 1.2, seed=6)
        bunting(b, -3.0, 1.15, 6.36, 4), bunting(b, 3.75, 7.9, 6.36, 4)
        beer_sign(b, 2.45, 7.0, 1.16, 1.28)
    with side(b, 270, 8.45):  # x runs south
        wall(b, [(-8.15, 0), (-0.8, 0), (-0.8, 9.3), (-4.47, 13.0), (-8.15, 9.3)])
        bars(b, 0.5, (-7.9, 0, -7.9, 9.3), (-1.05, 0, -1.05, 9.3))
        bars(b, 0.44, (-8.1, 9.3, -0.8, 9.3), (-8.1, 6.75, -0.8, 6.75), (-8.1, 1.8, -0.8, 1.8), (-8.1, 0.2, -0.8, 0.2), (-4.47, 2.0, -4.47, 6.6))
        bars(b, 0.36, (-7.6, 6.5, -4.65, 2.1), (-1.35, 6.5, -4.3, 2.1), y=0.0)
        small_window(b, -6.2, 7.45, 8.6, 0.85), small_window(b, -2.75, 7.45, 8.6, 0.85), small_window(b, -4.47, 10.2, 11.3, 0.8)
    broad_roof(b, -8.75, 3.6, [(0.32, 9.02), (4.47, 13.25), (8.62, 9.02)], "roof_orange", 3, ORANGE)


def tavern_tower(b):
    """The tower: three upright sides and one that leans in; its roof slopes east."""
    for angle, s in ((0, 1), (180, -1)):
        with side(b, angle, -0.88 if s > 0 else 8.02):
            outline = [(3.6, 0), (10.0, 0), (8.62, 14.0), (3.6, 14.75)]
            wall(b, outline if s > 0 else [(-x, z) for x, z in reversed(outline)])
            bars(b, 0.52, (3.85 * s, 0, 3.85 * s, 14.6), (9.75 * s, 0, 8.4 * s, 14.0))
            bars(b, 0.5, (3.7 * s, 7.95, 9.1 * s, 7.95), (3.7 * s, 14.45, 8.6 * s, 13.75), (3.7 * s, 1.5, 9.8 * s, 1.5), (3.7 * s, 0.25, 9.9 * s, 0.25))
            for x in (5.55, 7.15):
                small_window(b, x * s, 10.9, 12.1, 0.68)
    with side(b, 90, 10.0), b.within(leaning(0.0986)):
        wall(b, [(0.88, 0), (8.02, 0), (8.02, 14.05), (0.88, 14.05)])
        bars(b, 0.52, (1.1, 0, 1.1, 14), (7.8, 0, 7.8, 14))
        bars(b, 0.46, (0.9, 13.7, 8, 13.7), (0.9, 9.1, 8, 9.1), (0.9, 8.0, 8, 8.0), (0.9, 7.0, 8, 7.0), (0.9, 1.9, 8, 1.9), (0.9, 0.3, 8, 0.3))
        for y in (3.2, 5.75):
            small_window(b, y, 10.1, 11.3, 0.72)
            b.quad("lattice_glass", (y - 0.45, -0.05, 3.5), (y + 0.45, -0.05, 3.5), (y + 0.45, -0.05, 5.6), (y - 0.45, -0.05, 5.6), v=(0, 2))
            bars(b, 0.16, (y - 0.52, 3.4, y - 0.52, 5.7), (y + 0.52, 3.4, y + 0.52, 5.7), (y - 0.6, 5.68, y + 0.6, 5.68), (y - 0.66, 3.42, y + 0.66, 3.42), y=-0.06)
            bars(b, 0.07, (y, 3.5, y, 5.6), (y - 0.45, 4.9, y + 0.45, 4.9), y=-0.05, thick=0.06, mat="white_wood")
    with side(b, 270, -3.58):
        wall(b, [(-8.02, 0), (-0.88, 0), (-0.88, 14.75), (-8.02, 14.75)], color=toned(BRICK, 0.85))
        bars(b, 0.46, (-7.8, 9, -7.8, 14.7), (-1.1, 9, -1.1, 14.7), (-8.0, 14.4, -0.9, 14.4))
    b.tint = 0.8
    b.face("timber", [(3.2, 0.55, 14.78), (3.2, 8.4, 14.78), (9.0, 8.4, 13.9), (9.0, 0.55, 13.9)])
    b.tint = 1.0
    with dyed(b, ORANGE, 0.5):
        tiles(b, "roof_orange", [(9.15, 0.45, 14.32), (9.15, 8.5, 14.32), (3.2, 8.5, 15.24), (3.2, 0.45, 15.24)], 0.58, 0.5, seed=31)
    for p, q in (((9.06, 0.45, 14.16), (9.06, 8.5, 14.16)), ((3.26, 0.45, 15.06), (3.26, 8.5, 15.06)), ((3.2, 0.53, 15.06), (9.1, 0.53, 14.16)),
                 ((3.2, 8.42, 15.06), (9.1, 8.42, 14.16))):
        b.beam("timber", p, q, 0.2, 0.36)


# --- the trading post -----------------------------------------------------

LIME = (0.74, 0.72, 0.69)
WARM = (0.84, 0.66, 0.48)
RUST = (1.0, 0.82, 0.80)
BARREL = [(-2.5, 6.5), (-2.2, 7.9), (-1.55, 8.9), (0, 9.6), (1.55, 8.9), (2.2, 7.9), (2.5, 6.5)]


def lattice(b, x0, x1, z0, z1, size=0.24):
    """Two pairs of crossed braces side by side."""
    half = (x1 - x0) / 2
    for i in (0, 1):
        a = x0 + i * half
        bars(b, size, (a + 0.1, z0, a + half - 0.1, z1), (a + half - 0.1, z0, a + 0.1, z1), y=0.0)


def rose(b, x, z, r):
    """The round light of blue petals, in a ring of eight stones."""
    picture(b, "lattice_pron_tavern_rose", round_outline(x, z, r, r, 16), -0.03)
    for i in range(8):
        a, c = (math.radians(45 * i + 22.5 + d) for d in (-21, 21))
        b.tint = toned(PALE, 0.8 + 0.1 * (i % 3))
        block(b, "carved", [(x + q * math.cos(t), z + q * math.sin(t)) for q, t in ((r * 0.82, a), (r * 1.25, a), (r * 1.25, c), (r * 0.82, c))], -0.12, 0)
    b.tint = 1.0


@stands_for("교역소")
def trading_post(b):
    """Two barrel-roofed wings, a tall attic between them and four sails that turn flat above it."""
    b.tint = toned(PALE, 0.5)
    b.box("carved", (-7.1, -4.8, -1), (7.1, 4.9, 0.05), top=False)
    b.tint = 1.0
    for s in (-1, 1):
        for angle, out in ((0, 4.85), (180, 4.95)):
            with side(b, angle, out, 4.7 * s):
                trading_gable(b)
        with side(b, 90 * s, 7.1):
            trading_flank(b)
        for y0, y1 in ((-4.85, -4.0), (4.1, 4.95)):  # the wings stand out from the middle
            with side(b, -90 * s, -2.25):
                p, q = sorted((-y0 * s, -y1 * s))
                wall(b, [(p, 0), (q, 0), (q, 6.6), (p, 6.6)], "lime_wall", LIME)
        with b.within(Matrix.Translation((4.7 * s, 0, 0)) @ turn(90)):
            line = [(y * 1.07, z + 0.16) for y, z in BARREL]
            line[0], line[-1] = (-2.74, 5.95), (2.74, 5.95)
            broad_roof(b, -5.3, 5.35, line, "roof_brown", 3 + s, RUST, 0.45, 0.50, 0.46, size=0.3)
    trading_middle(b)
    trading_attic(b)
    with b.moving("turn", (0, 0, 17.6), (0, 0, 1), 32):
        sails(b)


def trading_gable(b):
    """An end of a wing: lime below, warm brick above, a fan of struts under the round gable."""
    wall(b, [(-2.45, 0), (2.45, 0), (2.45, 1.7), (-2.45, 1.7)], "lime_wall", LIME)
    wall(b, [(-2.45, 1.7), (2.45, 1.7), *BARREL[::-1]], color=WARM)
    bars(b, 0.5, (-2.22, 0, -2.22, 6.5), (2.22, 0, 2.22, 6.5))
    bars(b, 0.42, (-2.45, 1.72, 2.45, 1.72), (-2.4, 6.15, 2.4, 6.15))
    bars(b, 0.22, (-2.45, 0.14, 2.45, 0.14))
    lattice(b, -2.0, 2.0, 0.2, 1.6)
    inner = [(x * 0.93, z - 0.12) for x, z in BARREL]
    bars(b, 0.46, *[(*p, *q) for p, q in zip(inner, inner[1:])], y=-0.03)
    bars(b, 0.34, (-0.2, 6.2, -0.55, 9.1), (0.2, 6.2, 0.55, 9.1))
    bars(b, 0.28, (-0.55, 6.3, -1.75, 8.1), (0.55, 6.3, 1.75, 8.1), y=0.0)
    shutter_window(b, 0, 2.65, 4.75, 1.3)


def trading_flank(b):
    """The long side of a wing."""
    wall(b, [(-4.9, 0), (4.9, 0), (4.9, 1.7), (-4.9, 1.7)], "lime_wall", LIME)
    wall(b, [(-4.9, 1.7), (4.9, 1.7), (4.9, 6.55), (-4.9, 6.55)], color=WARM)
    bars(b, 0.48, *[(x, 0, x, 6.5) for x in (-4.65, -1.7, 1.7, 4.65)])
    bars(b, 0.40, (-4.9, 1.72, 4.9, 1.72), (-4.9, 5.75, 4.9, 5.75), (-4.9, 6.3, 4.9, 6.3), (-4.9, 0.12, 4.9, 0.12))
    for s in (-1, 1):  # bent braces
        bars(b, 0.34, (s * 4.45, 5.6, s * 3.3, 4.9), (s * 3.3, 4.95, s * 2.75, 3.6), (s * 2.75, 3.7, s * 1.8, 1.9), y=0.0)
        shutter_window(b, s * 3.85, 2.25, 3.95, 0.8, shutters=False)
    lattice(b, -1.5, 1.5, 0.2, 1.6)
    rim = arched(0, 2.2, 5.2, 1.9)
    b.face("lattice_glass", [(p, -0.05, z) for p, z in reversed(rim)], [(p, z) for p, z in reversed(rim)])
    surround(b, rim, 0.2, -0.11, 0, color=(0.85, 0.74, 0.64), piece=0.6)
    bars(b, 0.07, (-0.48, 2.2, -0.48, 5.0), (0, 2.2, 0, 5.2), (0.48, 2.2, 0.48, 5.0), (-0.95, 3.2, 0.95, 3.2), (-0.95, 4.25, 0.95, 4.25),
         y=-0.05, thick=0.06, mat="white_wood")


def trading_middle(b):
    """The narrow front between the wings with the pointed door, and the same wall behind."""
    door = [(-1.2, 0), (-1.2, 2.9), (-0.9, 3.7), (0, 4.1), (0.9, 3.7), (1.2, 2.9), (1.2, 0)]
    for angle, out in ((0, 4.02), (180, 4.12)):
        with side(b, angle, out):
            if angle == 0:
                for s in (-1, 1):
                    for part in ([(1.2, 0), (2.3, 0), (2.3, 2.9), (1.2, 2.9)], [(1.2, 2.9), (2.3, 2.9), (2.3, 4.1), (0.9, 3.7)],
                                 [(0.9, 3.7), (2.3, 4.1), (0, 4.1)]):
                        wall(b, part if s > 0 else [(-x, z) for x, z in reversed(part)], "lime_wall", LIME)
                wall(b, [(-2.3, 4.1), (2.3, 4.1), (2.3, 9.0), (-2.3, 9.0)], "lime_wall", LIME)
                b.tint = 0.6
                for (p, pz), (q, qz) in zip(door, door[1:]):
                    b.face("planks", [(p, 0, pz), (p, 2.05, pz), (q, 2.05, qz), (q, 0, qz)])
                b.tint = 1.0
                b.face("dark", [(x, 2.02, z) for x, z in reversed(door)])
                b.tint = 0.8
                b.face("paving", [(-1.2, 0, 0.03), (1.2, 0, 0.03), (1.2, 2.05, 0.03), (-1.2, 2.05, 0.03)])
                b.tint = 1.0
                for s in (-1, 1):
                    bars(b, 0.36, (s * 1.38, 0, s * 1.38, 3.0), (s * 1.36, 2.92, s * 1.02, 3.86), (s * 1.06, 3.84, 0, 4.34), y=-0.02)
            else:
                wall(b, [(-2.3, 0), (2.3, 0), (2.3, 9.0), (-2.3, 9.0)], "lime_wall", LIME)
                lattice(b, -1.6, 1.6, 0.2, 1.6)
                bars(b, 0.36, (-1.9, 1.75, 1.9, 1.75))
                shutter_window(b, 0, 2.3, 4.6, 1.2)
            bars(b, 0.44, (-1.95, 0, -1.95, 8.1), (1.95, 0, 1.95, 8.1))
            bars(b, 0.40, (-1.8, 5.45, 1.8, 5.45))
            bars(b, 0.32, (-1.75, 5.9, 0, 7.75), (1.75, 5.9, 0, 7.75), y=0.0)
            rose(b, 0, 6.45, 0.52)
            b.tint = toned(TAN, 0.55)
            b.box("carved", (-3.6, -0.10, 8.1), (3.6, 0, 8.3), bottom=True)
            b.box("carved", (-3.6, -0.22, 8.75), (3.6, 0, 9.05), bottom=True)
            for i in range(9):
                b.box("carved", (-2.1 + i * 0.5, -0.16, 8.3), (-1.85 + i * 0.5, 0, 8.76), top=False)
            b.tint = 1.0


def trading_attic(b):
    """The storey that leans in on three sides and the bell-shaped gable on it."""
    bell = [(-2.2, 12.6), (-2.0, 14.5), (-1.5, 16.1), (0, 16.85), (1.5, 16.1), (2.0, 14.5), (2.2, 12.6)]
    for angle, out, lean in ((0, 4.25, 0.4), (90, 5.35, 0.4), (270, 5.35, 0.4), (180, 4.12, 0)):
        with side(b, angle, out), b.within(leaning(lean, 9)):
            if angle in (0, 180):
                outline = [(-5.4, 9), (5.4, 9), (4.2, 12), (2.2, 12.6), (-2.2, 12.6), (-4.2, 12)]
                if angle == 0:
                    outline = [(-5.4, 9), (5.4, 9), (4.2, 12), (-4.2, 12)]
                wall(b, outline, "lime_wall", LIME)
                bars(b, 0.42, (-5.25, 9, -4.1, 11.95), (5.25, 9, 4.1, 11.95), (-2.05, 9, -2.05, 12), (2.05, 9, 2.05, 12), y=-0.04)
                bars(b, 0.34, (-3.95, 11.8, -4.75, 9.1), (-3.8, 11.8, -2.25, 9.3), (3.95, 11.8, 4.75, 9.1), (3.8, 11.8, 2.25, 9.3), y=0.0)
                shutter_window(b, 0, 9.4, 11.4, 1.3)
            else:
                s = 1 if angle == 90 else -1
                f, n = -4.25 * s, 4.15 * s
                ends = [(f, 9), (n, 9), (n, 12), (-3.1 * s, 12)]
                wall(b, ends if s > 0 else [ends[k] for k in (1, 0, 3, 2)], "lime_wall", LIME)
                bars(b, 0.36, (f, 9.15, n, 9.15), (-3.1 * s, 11.85, n, 11.85), (3.95 * s, 9, 3.95 * s, 12), (-0.35 * s, 9, -0.35 * s, 12),
                     (-4.1 * s, 9, -3.0 * s, 12))
                for y in (-2.0, 0.85, 2.45):
                    shutter_window(b, y * s, 9.75, 11.35, 1.15, shutters=False)
    for s in (-1, 1):  # the ledges
        corners = [(4.35 * s, -3.2, 11.95), (4.35 * s, 4.3, 11.95), (2.15 * s, 4.3, 12.62), (2.15 * s, -3.2, 12.62)]
        with dyed(b, RUST, 0.4):
            tiles(b, "roof_brown", corners if s > 0 else [corners[k] for k in (1, 0, 3, 2)], 0.5, 0.46, seed=40 + s)
        b.beam("timber", (4.3 * s, -3.16, 11.84), (2.1 * s, -3.16, 12.5), 0.16, 0.3)
        dormer_out(b, s)
    for angle, out in ((0, 3.05), (180, 4.12)):
        with side(b, angle, out):
            wall(b, [(-2.2, 11.9), (2.2, 11.9), *bell[::-1]], "lime_wall", LIME)
            bars(b, 0.40, (-2.2, 12.3, 2.2, 12.3), (-2.0, 14.6, 2.0, 14.6))
            bars(b, 0.42, *[(p[0] * 0.95, p[1] - 0.05, q[0] * 0.95, q[1] - 0.05) for p, q in zip(bell, bell[1:])], y=-0.04)
            bars(b, 0.26, (-0.32, 14.7, -0.45, 16.4), (0.32, 14.7, 0.45, 16.4), (-0.6, 14.7, -1.35, 15.8), (0.6, 14.7, 1.35, 15.8), y=0.0)
            small_window(b, 0, 12.9, 13.95, 0.75)
    with b.within(turn(90)):
        line = [(-2.32, 12.6), (-2.14, 14.55), (-1.62, 16.22), (0, 17.0), (1.62, 16.22), (2.14, 14.55), (2.32, 12.6)]
        broad_roof(b, -3.3, 4.4, line, "roof_brown", 9, RUST, 0.45, 0.50, 0.46, size=0.3)


def dormer_out(b, s):
    """A small gabled window that looks over a wing."""
    with side(b, 90 * s, 3.45, 2.25 * s):
        wall(b, [(-1.15, 12.1), (1.15, 12.1), (1.15, 13.75), (0, 14.65), (-1.15, 13.75)], color=WARM)
        bars(b, 0.28, (-1.0, 12.1, -1.0, 13.8), (1.0, 12.1, 1.0, 13.8), (-1.15, 12.3, 1.15, 12.3), (-1.1, 13.75, 0.05, 14.6), (1.1, 13.75, -0.05, 14.6))
        shutter_window(b, 0, 12.6, 13.6, 1.0, shutters=False)
        for q in (-1, 1):
            face = [(q * 1.15, 0, 12.1), (q * 1.15, 1.7, 12.1), (q * 1.15, 1.7, 13.75), (q * 1.15, 0, 13.75)]
            b.tint = WARM
            b.face("cream_brick", face if q > 0 else face[::-1])
            b.tint = 1.0
        with b.within(turn(90)):
            broad_roof(b, -0.2, 1.75, [(-1.35, 13.65), (0, 14.82), (1.35, 13.65)], "roof_brown", 5, RUST, 0.3, 0.46, 0.42, size=0.2)


def sails(b):
    """Four canvas sails on a hub; they lie flat and droop outwards, as the original's do."""
    b.lathe("iron", [(0.42, 16.7), (0.42, 16.95), (0.25, 17.0), (0.25, 18.0), (0.34, 18.02), (0.34, 18.2), (0.12, 18.28), (0.1, 18.42), (0, 18.48)], 6)

    def place(along, chord, lift=0.0):
        """along: 0 at the hub, 1 at the tip; chord: 0..1 over the picture's width."""
        along *= 1.15  # the picture is empty beyond the last batten
        return Vector((0.1 + 7 * along, -3.1 + 3.8 * chord, 17.6 + 0.4 * chord - 0.8 * along + lift))
    # Where the canvas runs in the picture: (share from the hub, its free edge), two for each panel
    line = [(0.105, 0.425), (0.27, 0.385), (0.285, 0.375), (0.535, 0.275), (0.55, 0.265), (0.845, 0.135)]
    spar, n = 0.775, 4
    for turned in (0, 90, 180, 270):
        with b.within(turn(turned)):
            for (s0, e0), (s1, e1) in zip(line[::2], line[1::2]):
                grid = {}
                for i in range(n + 1):
                    for k in range(n + 1):
                        s, e = s0 + (s1 - s0) * i / n, e0 + (e1 - e0) * i / n
                        u = e + (spar - e) * k / n
                        belly = 0.22 * math.sin(math.pi * i / n) * (0.35 + 0.65 * math.sin(math.pi * k / n))
                        grid[i, k] = place(s, u, belly), (u, 1 - s), place(s, u, belly - 0.03)
                for i in range(n):
                    for k in range(n):
                        q = [grid[i, k], grid[i + 1, k], grid[i + 1, k + 1], grid[i, k + 1]]
                        b.tint = 0.95
                        b.face("pron_sail", [p[0] for p in q], [p[1] for p in q])
                        b.tint = (0.62, 0.54, 0.42)
                        b.face("cloth_white", [p[2] for p in reversed(q)])
            b.tint = 1.1
            b.beam("timber", place(-0.02, 0.81, 0.02), place(0.87, 0.81, 0.02), 0.2, 0.2)
            battens = ((0.10, 0.42), (0.278, 0.37), (0.542, 0.26), (0.85, 0.12))
            for s, e in battens:
                b.beam("timber", place(s, e, 0.03), place(s, 0.86, 0.03), 0.12, 0.12)
            for (s0, e0), (s1, e1) in zip(battens, battens[1:]):
                b.beam("rope", place(s0, e0 + 0.01, 0.03), place(s1, e1 + 0.01, 0.03), 0.06, 0.06)
            b.tint = 1.0


# --- the swordsmen's hall ---------------------------------------------------

HALL = (0.80, 0.75, 0.64)
PLUM = (0.88, 0.80, 0.78)
REDWOOD = (1.9, 1.15, 0.9)


def handed(corners, s):
    """Four corners that were laid out for the east side, put right for side s."""
    return corners if s > 0 else [corners[k] for k in (1, 0, 3, 2)]


@stands_for("검사협회")
def swordsman_hall(b):
    """A barn of a hall with a stone-paved gap in its roof, a great flue behind and a small tower at each side."""
    b.tint = toned(PALE, 0.5)
    b.box("carved", (-4.5, -7.6, -1), (4.5, 5.3, 0.05), top=False)
    b.tint = 1.0
    gable = [(4.55, 4.5), (3.6, 6.6), (1.5, 8.0), (-1.5, 8.0), (-3.6, 6.6), (-4.55, 4.5)]
    with side(b, 0, 7.66):
        b.tint = HALL
        holed(b, "cream_brick", -4.55, 4.55, 0, 4.5, [(-1.5, 1.35, 0, 3.65)], 0.06, back=None)
        for p, q in ((-4.4, -1.8), (1.7, 4.4)):
            stains(b, [(p, 0.4), (q, 0.4), (q, 4.3), (p, 4.3)], HALL)
        wall(b, gable[-1:] + gable[:-1], color=HALL)
        bars(b, 0.46, (-4.32, 0, -4.32, 4.5), (4.32, 0, 4.32, 4.5), (-1.75, 0, -1.75, 4.0), (1.6, 0, 1.6, 4.0))
        bars(b, 0.5, (-4.5, 4.42, 4.5, 4.42), (-1.98, 3.9, 1.83, 3.9), y=-0.03)
        bars(b, 0.4, (-4.5, 0.2, -1.8, 0.2), (1.65, 0.2, 4.5, 0.2))
        bars(b, 0.40, (0.1, 4.65, 2.85, 7.15), (-0.1, 4.65, -2.85, 7.15), y=-0.01)
        for s in (-1, 1):
            barred_window(b, s * 2.92, 1.95, 3.75, 0.95)
            b.box("dark", (s * 2.8 - 0.14, -0.02, 5.1), (s * 2.8 + 0.14, 0, 5.5))
        window_arch(b, 0, 5.65, 7.3, 0.95)
    hall_entrance(b)
    with side(b, 180, 5.28):
        wall(b, [(-4.55, 0), (4.55, 0), *gable], color=HALL)
        bars(b, 0.46, (-4.32, 0, -4.32, 4.5), (4.32, 0, 4.32, 4.5), (-1.7, 0, -1.7, 4.4), (1.7, 0, 1.7, 4.4))
        bars(b, 0.5, (-4.5, 4.42, 4.5, 4.42), (-4.5, 0.2, 4.5, 0.2))
        bars(b, 0.36, (-1.75, 4.7, -3.3, 6.6), (1.75, 4.7, 3.3, 6.6))
        barred_window(b, -3.0, 1.95, 3.75, 0.95)
        barred_window(b, 3.0, 1.95, 3.75, 0.95)
    for angle, s in ((90, 1), (270, -1)):
        with side(b, angle, 4.5):
            p, q = sorted((-7.7 * s, 5.3 * s))
            wall(b, [(p, 0), (q, 0), (q, 4.6), (p, 4.6)], color=HALL)
            bars(b, 0.44, *[(y * s, 0, y * s, 4.5) for y in (-7.48, -1.9)])
            bars(b, 0.36, (p, 0.2, q, 0.2), (p, 0.85, q, 0.85), (p, 4.3, q, 4.3))
            barred_window(b, -4.7 * s, 1.8, 3.4, 0.95)
        hall_tower(b, s)
        hall_slope(b, s)
    # The gap in the roof: pale slabs between cross timbers
    with dyed(b, (0.95, 0.90, 0.82), 0.35, 1.3):
        rng = random.Random(8)
        for i in range(13):
            for k in range(4):
                x, y = -1.36 + k * 0.68, -7.7 + i * 1.0
                b.tint = rng.uniform(0.75, 1.15)
                b.box("carved", (x + 0.02, y + 0.02, 7.95), (x + 0.66, y + 0.98, 8.08 + rng.uniform(0, 0.04)))
    b.tint = 0.5
    b.face("carved", [(-1.4, -7.8, 7.98), (1.4, -7.8, 7.98), (1.4, 5.3, 7.98), (-1.4, 5.3, 7.98)])
    b.tint = 1.0
    for y in (-7.8, -4.9, -2.0, 0.9):
        b.beam("timber", (-1.35, y, 8.2), (1.35, y, 8.2), 0.4, 0.3)
    hall_flue(b)


def hall_entrance(b):
    """The deep porch under the front gable."""
    y0, y1, x0, x1, top = -7.6, -3.12, -1.5, 1.35, 3.65
    b.tint = toned(HALL, 0.8)
    b.face("cream_brick", [(x0, y0, 0), (x0, y1, 0), (x0, y1, top), (x0, y0, top)])
    b.face("cream_brick", [(x1, y1, 0), (x1, y0, 0), (x1, y0, top), (x1, y1, top)])
    b.tint = 0.7
    b.face("timber", [(x1, y0, top), (x0, y0, top), (x0, y1, top), (x1, y1, top)])
    b.tint = 1.0
    b.face("dark", [(x0, y1, 0), (x1, y1, 0), (x1, y1, top), (x0, y1, top)])
    b.tint = 0.85
    b.face("paving", [(x0, y0, 0.05), (x1, y0, 0.05), (x1, y1, 0.05), (x0, y1, 0.05)])
    for i in range(6):
        b.tint = (0.95, 1.1, 0.8)[i % 3]
        b.box("planks", (-0.85, -7.55 + i * 0.74, 0.02), (0.7, -6.85 + i * 0.74, 0.08))
    b.tint = 1.0


def hall_slope(b, s):
    """The two slopes of one side, with red-brown boards and a row of beam ends under the eaves."""
    line = [(4.98 * s, 4.52), (3.72 * s, 6.92), (1.42 * s, 8.55)]
    with dyed(b, PLUM, 0.5):
        for i, ((x0, z0), (x1, z1)) in enumerate(zip(line, line[1:])):
            corners = [(x0, -7.95, z0), (x0, 5.6, z0), (x1, 5.6, z1), (x1, -7.95, z1)]
            tiles(b, "roof_brown", handed(corners, s), 0.5, 0.44, seed=20 + i + s)
    with dyed(b, REDWOOD):
        for y in (-7.95, 5.6):
            for (x0, z0), (x1, z1) in zip(line, line[1:]):
                b.beam("timber", (x0, y, z0), (x1, y, z1), 0.2, 0.34)
        b.beam("timber", (4.96 * s, -7.95, 4.44), (4.96 * s, 5.6, 4.44), 0.1, 0.2)
        b.beam("timber", (1.4 * s, -7.95, 8.5), (1.4 * s, 5.6, 8.5), 0.22, 0.36)
    for i in range(17):
        y = -7.5 + i * 0.8
        b.box("timber", (min(4.92 * s, 4.5 * s), y, 4.2), (max(4.92 * s, 4.5 * s), y + 0.24, 4.42), bottom=True)


def window_arch(b, x, low, high, wide):
    """The round-headed window over the door, in red-brown boards."""
    rim = arched(x, low, high, wide)
    b.face("lattice_glass", [(p, -0.05, z) for p, z in reversed(rim)], [(p, z) for p, z in reversed(rim)])
    with dyed(b, (2.0, 1.2, 0.9)):
        surround(b, rim, 0.24, -0.16, 0, "timber", (1, 1, 1), piece=0.35)
        bars(b, 0.24, (x - wide / 2 - 0.3, low - 0.1, x + wide / 2 + 0.3, low - 0.1), y=-0.09, thick=0.24)
    h = wide / 2
    bars(b, 0.06, (x, low, x, high), (x - h, low + 0.55, x + h, low + 0.55), (x - h, low + 1.1, x + h, low + 1.1),
         (x - h, low + 0.1, x + 0.1, low + 0.6), (x + 0.1, low + 1.1, x + h, low + 0.6), y=-0.05, thick=0.05, mat="white_wood")


def hall_tower(b, s):
    """A side tower: a low square storey, a skirt of tiles and a narrow gabled room."""
    cx = 5.95 * s
    for angle, out in ((0, 0.12), (180, 5.12)):
        with side(b, angle, out):
            t = s if angle == 0 else -s
            p, q = sorted((4.3 * t, 6.85 * t))
            wall(b, [(p, 0), (q, 0), (q, 4.5), (p, 4.5)], color=HALL)
            bars(b, 0.4, (p + 0.2, 0, p + 0.2, 4.4), (q - 0.2, 0, q - 0.2, 4.4))
            bars(b, 0.36, (p, 0.2, q, 0.2), (p, 0.85, q, 0.85), (p, 4.3, q, 4.3))
    with side(b, 90 * s, 6.85):
        p, q = sorted((-0.12 * s, 5.12 * s))
        wall(b, [(p, 0), (q, 0), (q, 4.5), (p, 4.5)], color=HALL)
        bars(b, 0.4, (p + 0.2, 0, p + 0.2, 4.4), (q - 0.2, 0, q - 0.2, 4.4))
        bars(b, 0.36, (p, 0.2, q, 0.2), (p, 0.85, q, 0.85), (p, 4.4, q, 4.4))
        p, q = sorted((0.85 * s, 4.45 * s))
        wall(b, [(p, 4.5), (q, 4.5), (q, 9.6), (p, 9.6)], color=HALL)
        for y in (1.65, 3.45):
            barred_window(b, y * s, 1.75, 3.55, 0.95)
            barred_window(b, y * s, 6.3, 8.1, 0.95)
    with dyed(b, PLUM, 0.4):  # the skirt on three sides
        for y0, y1 in ((-0.4, 0.85), (5.4, 4.45)):
            t = s if y0 < y1 else -s
            corners = [(4.2 * s, y0, 4.35), (7.0 * s, y0, 4.35), (7.0 * s, y1, 5.85), (5.0 * s, y1, 5.85)]
            tiles(b, "roof_brown", handed(corners, t), 0.46, 0.42, seed=50 + round(y0))
            face = [(6.98 * s, y0, 4.3), (6.98 * s, y1, 4.3), (6.98 * s, y1, 5.85)]
            b.face("timber", face if t > 0 else face[::-1])
        corners = [(4.2 * s, 5.4, 4.35), (4.2 * s, -0.4, 4.35), (5.0 * s, 0.85, 5.85), (5.0 * s, 4.45, 5.85)]
        tiles(b, "roof_brown", handed(corners, s), 0.46, 0.42, seed=55)
    for angle, out in ((0, -0.85), (180, 4.45)):
        with side(b, angle, out, cx if angle == 0 else -cx):
            wall(b, [(-0.92, 4.5), (0.92, 4.5), (0.92, 9.6), (0, 11.4), (-0.92, 9.6)], color=HALL)
            bars(b, 0.2, (-1.0, 9.35, 0, 11.4), (1.0, 9.35, 0, 11.4))
            if angle == 0:
                barred_window(b, 0, 6.3, 8.1, 0.9)
    with side(b, -90 * s, -5.02):
        p, q = sorted((-0.85 * s, -4.45 * s))
        wall(b, [(p, 5.5), (q, 5.5), (q, 9.6), (p, 9.6)], color=HALL)
    with b.within(Matrix.Translation((cx, 0, 0)) @ turn(90)), dyed(b, PLUM, 0.4):
        roof(b, 0.6, 4.7, [(-1.28, 9.28), (0, 11.82), (1.28, 9.28)], "roof_brown", 13 + s, barge=None)
    with dyed(b, REDWOOD):
        for q in (-1, 1):
            for y in (0.6, 4.7):
                b.beam("timber", (cx + q * 1.28, y, 9.2), (cx, y, 11.74), 0.16, 0.24)
            b.beam("timber", (cx + q * 1.26, 0.6, 9.2), (cx + q * 1.26, 4.7, 9.2), 0.1, 0.16)


def hall_flue(b):
    """The square stone flue that climbs the back wall and opens over the roof."""
    half = 1.42
    for s in (-1, 1):
        with side(b, 90 * s, half):
            for part in ([(1.1, 8.0), (5.2, 8.0), (5.2, 10.65), (1.1, 10.65)], [(5.2, 0), (7.85, 0), (7.85, 8.6), (5.2, 10.65)]):
                wall(b, [(y * s, z) for y, z in (part if s > 0 else part[::-1])], color=HALL)
            bars(b, 0.40, (1.1 * s, 8.15, 5.2 * s, 8.15), (5.2 * s, 7.2, 7.85 * s, 7.2), (5.4 * s, 10.3, 7.7 * s, 7.3))
            bars(b, 0.36, (5.25 * s, 0.4, 7.85 * s, 0.4), (5.2 * s, 3.4, 7.85 * s, 3.4), (6.5 * s, 0.6, 5.4 * s, 3.2), (6.6 * s, 0.6, 7.7 * s, 3.2))
    with side(b, 180, 7.85):
        wall(b, [(-half, 0), (half, 0), (half, 8.6), (-half, 8.6)], color=HALL)
        bars(b, 0.40, (-half, 0.4, half, 0.4), (-half, 3.4, half, 3.4), (-half, 7.0, half, 7.0))
        bars(b, 0.34, (0, 0.6, -1.25, 3.2), (0, 0.6, 1.25, 3.2), y=0.0)
    with side(b, 0, -1.1):
        b.tint = HALL
        holed(b, "cream_brick", -half, half, 7.95, 10.65, [(-0.95, 0.95, 8.35, 10.3)], 1.2)
        surround(b, [(-0.95, 8.35), (-0.95, 10.3), (0.95, 10.3), (0.95, 8.35)], 0.3, -0.1, 0, color=PALE, piece=0.5)
        b.box("carved", (-1.25, -0.12, 8.1), (1.25, 0, 8.35), bottom=True)
    rng = random.Random(12)
    for (y0, z0), (y1, z1) in (((1.1, 10.65), (5.2, 10.65)), ((5.2, 10.65), (7.85, 8.6))):  # slabs on top and down the slope
        n = 5
        for i in range(n):
            a, c = (Vector((0, y0, z0)).lerp(Vector((0, y1, z1)), t) for t in (i / n, (i + 1) / n - 0.015))
            for k in range(3):
                x, lift = -1.5 + k, 0.04 + rng.uniform(0, 0.04)
                b.tint = toned(PALE, rng.uniform(0.6, 0.95))
                b.face("carved", [(x + 0.02, a.y, a.z + lift), (x + 0.98, a.y, a.z + lift), (x + 0.98, c.y, c.z + lift), (x + 0.02, c.y, c.z + lift)])
        b.tint = 0.3
        b.face("carved", [(-1.5, y0, z0), (1.5, y0, z0), (1.5, y1, z1), (-1.5, y1, z1)])
        b.tint = toned(PALE, 0.7)
        for s in (-1, 1):
            b.beam("carved", (s * 1.45, y0, z0 - 0.03), (s * 1.45, y1, z1 - 0.03), 0.16, 0.22)
    b.tint = 1.0


# --- the guard post -------------------------------------------------------

SAND = (1.15, 0.86, 0.40)
LODGE = (0.80, 0.74, 0.62)
BRICKRED = (1.12, 0.68, 0.60)


@stands_for("입구초소")
def guard_post(b):
    """An open stone lodge with papers and pikes on its wall, and a pointed porch on four iron posts."""
    with side(b, 180, 2.14):
        wall(b, [(-2.45, 0), (2.45, 0), (2.45, 2.75), (-2.45, 2.75)], color=LODGE, fine=1.8)
        bars(b, 0.3, (-2.32, 0, -2.32, 2.5), (2.32, 0, 2.32, 2.5), thick=0.14)
        bars(b, 0.26, (-2.4, 0.14, 2.4, 0.14), thick=0.14)
        bars(b, 0.2, (-2.2, 0.38, 2.2, 0.38), mat="pron_grey_iron", thick=0.1)
    for s in (-1, 1):
        with side(b, 90 * s, 2.44):
            p, q = sorted((-0.12 * s, 2.14 * s))
            wall(b, [(p, 0), (q, 0), (q, 2.6), (p, 2.6)], color=LODGE, fine=1.8)
            bars(b, 0.26, (p + 0.14, 0, p + 0.14, 2.5), (q - 0.14, 0, q - 0.14, 2.5), thick=0.14)
            bars(b, 0.26, (p, 0.14, q, 0.14), thick=0.14)
            bars(b, 0.2, (p, 0.38, q, 0.38), mat="pron_grey_iron", thick=0.1)
        b.box("timber", (min(s * 2.18, s * 2.5), -0.17, 0), (max(s * 2.18, s * 2.5), 0.02, 2.5), top=False, grain="turn")
        with side(b, -90 * s, -2.18):  # inner side
            p, q = sorted((0.12 * s, -1.97 * s))
            wall(b, [(p, 0), (q, 0), (q, 2.6), (p, 2.6)], color=toned(LODGE, 0.85), fine=1.8)
            bars(b, 0.2, (p, 0.12, q, 0.12), thick=0.1)
    with side(b, 0, -1.95):  # the wall with the papers
        wall(b, [(-2.2, 0), (2.2, 0), (2.2, 3.85), (0.8, 4.5), (-0.8, 4.5), (-2.2, 3.85)], color=toned(LODGE, 0.95), fine=1.8)
        bars(b, 0.24, (-2.2, 0.14, 2.2, 0.14), (-2.08, 0, -2.08, 2.5), (2.08, 0, 2.08, 2.5), thick=0.12)
        for mat, x0, x1, z0, z1 in (("pron_board_notes", -1.86, -0.58, 1.76, 2.36), ("pron_board_old", -0.42, 1.06, 1.80, 2.36),
                                    ("pron_map", -0.46, 1.02, 0.86, 1.70), ("pron_letter", -1.70, -1.06, 0.82, 1.56)):
            b.quad(mat, (x0, -0.05, z0), (x1, -0.05, z0), (x1, -0.05, z1), (x0, -0.05, z1))
            if "board" in mat:
                bars(b, 0.07, (x0, z0, x1, z0), (x0, z1, x1, z1), (x0, z0, x0, z1), (x1, z0, x1, z1), y=-0.05, thick=0.07, mat="red_wood")
        for x, mat in ((1.42, "pron_grey_iron"), (1.76, "red_wood")):  # pikes against the wall
            b.beam(mat, (x, -0.16, 0.05), (x + 0.04, -0.07, 2.1), 0.05, 0.05)
            b.lathe("pron_grey_iron", [(0.05, 2.02), (0.09, 2.2), (0.0, 2.5)], 4, x + 0.05, -0.07, False)
    b.tint = 0.75
    b.face("paving", [(-2.2, -0.12, 0.03), (2.2, -0.12, 0.03), (2.2, 1.97, 0.03), (-2.2, 1.97, 0.03)])
    b.tint = 1.0
    sand_course(b)
    guard_roof(b)
    guard_porch(b)


def sand_course(b):
    """The yellow stones that run round the lodge at the foot of the roof, open in front."""
    rng = random.Random(3)
    runs = [((-2.30, -0.25), (-2.30, 1.80), 0.62), ((2.30, -0.25), (2.30, 1.80), 0.62), ((-2.62, 2.09), (2.62, 2.09), 0.58)]
    for (x0, y0), (x1, y1), wide in runs:
        n, half = max(1, round(math.hypot(x1 - x0, y1 - y0) / 0.62)), wide / 2
        for i in range(n):
            s, t, lift = i / n, (i + 1) / n - 0.012, rng.uniform(0, 0.03)
            b.tint = toned(SAND, rng.uniform(0.7, 1.05))
            if x1 != x0:
                b.box("carved", (x0 + (x1 - x0) * s, y0 - half, 2.46), (x0 + (x1 - x0) * t, y0 + half + lift, 2.80 + lift), bottom=True)
            else:
                b.box("carved", (x0 - half - lift, y0 + (y1 - y0) * s, 2.46), (x0 + half, y0 + (y1 - y0) * t, 2.80 + lift), bottom=True)
    b.tint = 1.0


def guard_roof(b):
    """The round roof: red tiles at both ends, an iron-edged strip of ribs over the middle."""
    line = [(-2.5, 2.78), (-2.2, 3.9), (-0.8, 4.68), (0.8, 4.68), (2.2, 3.9), (2.5, 2.78)]
    y0, y1 = -0.16, 2.24
    with dyed(b, BRICKRED, 0.45, 1.1):
        for i in (0, 1, 3, 4):
            (xa, za), (xb, zb) = line[i], line[i + 1]
            corners = [(xb, y0, zb), (xb, y1, zb), (xa, y1, za), (xa, y0, za)] if i > 2 else [(xa, y1, za), (xa, y0, za), (xb, y0, zb), (xb, y1, zb)]
            tiles(b, "roof_brown", corners, 0.36, 0.30, 0.05, seed=60 + i)
    b.face("timber", [(-0.8, y0, 4.66), (0.8, y0, 4.66), (0.8, y1, 4.66), (-0.8, y1, 4.66)])
    b.face("timber", [(0.8, y0, 4.55), (-0.8, y0, 4.55), (-0.8, y1, 4.55), (0.8, y1, 4.55)])
    rng = random.Random(6)
    for x in (-0.22, 0.02, 0.26):
        for i in range(5):
            b.tint = (rng.uniform(1.2, 1.7), 1.0, 0.8)
            y = y0 + i * 0.48
            b.box("timber", (x - 0.13, y + 0.01, 4.64), (x + 0.09, y + 0.46, 4.74 + rng.uniform(0, 0.02)))
    b.tint = 1.0
    for x in (-0.52, 0.54):
        b.box("pron_grey_iron", (x - 0.17, y0 - 0.02, 4.62), (x + 0.17, y1 + 0.02, 4.78))
        for q in (-0.18, 0.18):
            b.box("pron_old_gold", (x + q - 0.03, y0 - 0.03, 4.62), (x + q + 0.03, y1 + 0.03, 4.80))
        for i in range(6):
            b.lathe("pron_grey_iron", [(0.045, 4.78), (0.03, 4.81)], 6, x, y0 + 0.2 + i * 0.4)
    for angle, out in ((0, -y0), (180, y1)):
        with side(b, angle, out):
            if angle:
                wall(b, [(-2.45, 2.7), (2.45, 2.7), *line[::-1][1:-1]], color=LODGE, fine=1.8)
            bars(b, 0.30, *[(p[0] * 0.96, p[1] - 0.04, q[0] * 0.96, q[1] - 0.04) for p, q in zip(line, line[1:])], y=0.0, thick=0.16)


def guard_porch(b):
    """Four iron posts on a paved step, a fringe of boards and a red pyramid with a steel spike."""
    rng = random.Random(2)
    kerb = (1.05, 0.72, 0.52)
    b.tint = (0.80, 0.62, 0.48)
    b.box("carved", (-1.4, -2.34, -0.5), (1.4, 2.1, 0.14))
    for i in range(7):
        x = -1.4 + i * 0.4
        b.tint = toned(kerb, rng.uniform(0.7, 1.05))
        b.box("carved", (x + 0.01, -2.37, 0), (x + 0.39, -2.12, 0.19))
    for i in range(6):
        for s in (-1, 1):
            b.tint = toned(kerb, rng.uniform(0.7, 1.05))
            p, q = sorted((s * 1.4, s * 1.18))
            b.box("carved", (p, -2.1 + i * 0.42, 0), (q, -1.69 + i * 0.42, 0.19))
    for i in range(5):
        for k in range(8):
            b.tint = toned((0.95, 0.85, 0.62), rng.uniform(0.65, 1.0))
            x, y = -1.16 + i * 0.465, -2.1 + k * 0.48
            b.face("carved", [(x, y, 0.16), (x + 0.45, y, 0.16), (x + 0.45, y + 0.46, 0.16), (x, y + 0.46, 0.16)])
    b.tint = 1.0
    for x in (-1.0, 1.0):
        for y in (-1.9, 0.12):
            b.lathe("pron_grey_iron", [(0.14, 0.14), (0.14, 0.26), (0.09, 0.32), (0.085, 3.0), (0.13, 3.08), (0.13, 3.2)], 8, x, y)
    with b.within(Matrix.Translation((0, -0.86, 0))):
        for angle in (0, 90, 180, 270):
            with side(b, angle, 1.26):
                for i in range(9):
                    x, long = -1.26 + i * 0.28, rng.choice((0.28, 0.38, 0.50, 0.62))
                    b.tint = rng.uniform(0.8, 1.6)
                    b.box("timber", (x + 0.01, -0.03, 3.66 - long), (x + 0.27, 0.03, 3.70), bottom=True, top=False, grain="turn")
                b.tint = 1.0
                b.box("pron_grey_iron", (-1.34, -0.09, 3.66), (1.34, 0.05, 3.92), bottom=True)
                for i in range(7):
                    b.box("iron", (-1.2 + i * 0.4 - 0.03, -0.12, 3.76), (-1.2 + i * 0.4 + 0.03, -0.08, 3.82))
        b.face("timber", [(1.3, -1.3, 3.7), (-1.3, -1.3, 3.7), (-1.3, 1.3, 3.7), (1.3, 1.3, 3.7)])
        with dyed(b, BRICKRED, 0.45, 1.1):
            square_roof(b, "roof_brown", (1.42, 1.42, 3.92), (0.16, 0.16, 6.1), 8, 0.36, 0.30, 0)
        with dyed(b, (1.5, 0.95, 0.65)):
            for sx in (-1, 1):
                for sy in (-1, 1):
                    ridge(b, "carved", (sx * 1.42, sy * 1.42, 3.96), (sx * 0.14, sy * 0.14, 6.12), 0.10)
        b.lathe("pron_grey_iron", [(0.24, 6.05), (0.24, 6.14), (0.10, 6.2), (0.10, 6.28), (0.21, 6.4), (0.21, 6.5), (0.09, 6.6), (0.13, 6.68), (0, 7.05)], 10)
