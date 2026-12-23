"""The small things of the city: jars, tools, food, graves, the mill.

Registered in buildings.MODELS, under the same rules: each keeps the original's
origin, size and direction. Many are placed at a fraction of their own size.
"""
import math
import random

from mathutils import Matrix, Vector

from buildings import stands_for
from builder import MATERIALS, turn
from roofs import Roof
from walls import prism, railing


def ball(b, mat, at, radii, n=10, m=6, low=0.0):
    """An ellipsoid, or its part above `low` (0 to 1 of its height)."""
    x, y, z = at
    start = math.acos(1 - 2 * low)
    rings = [(math.sin(a), -math.cos(a)) for a in (start + (math.pi - start) * k / m for k in range(m + 1))]
    for (r0, h0), (r1, h1) in zip(rings, rings[1:]):
        for i in range(n):
            a0, a1 = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n
            points = [(x + radii[0] * r * math.cos(a), y + radii[1] * r * math.sin(a), z + radii[2] * h)
                      for r, h, a in ((r0, h0, a0), (r0, h0, a1), (r1, h1, a1), (r1, h1, a0))]
            b.face(mat, points[1:] if r0 < 1e-6 else points[:3] if r1 < 1e-6 else points)


def lying(z=0.0):
    """The frame in which z runs along x: a lathe lies on its side."""
    return turn(0, 0, 0, z) @ Matrix.Rotation(math.radians(90), 4, "Y")


def crate(b, x, y, z, mat="planks", t=0.1, floor=0.5):
    """An open box with posts at its corners; what is in it starts at floor * z."""
    for s in (-1, 1):
        b.box(mat, (-x, min(s * y, s * (y - t)), 0), (x, max(s * y, s * (y - t)), z))
        b.box(mat, (min(s * x, s * (x - t)), -y, 0), (max(s * x, s * (x - t)), y, z))
        for q in (-1, 1):
            b.box("dark_wood", (s * x - t * 0.8, q * y - t * 0.8, 0), (s * x + t * 0.8, q * y + t * 0.8, z * 1.02))
    b.face(mat, [(-x, -y, z * floor), (x, -y, z * floor), (x, y, z * floor), (-x, y, z * floor)])


def fish(b, at, long, angle=0.0, pitch=0.0):
    with b.within(Matrix.Translation(at) @ Matrix.Rotation(math.radians(angle), 4, "Z")
                  @ Matrix.Rotation(math.radians(pitch), 4, "Y")):
        ball(b, "fish", (0, 0, 0), (long * 0.42, long * 0.07, long * 0.13), 8, 5)
        x = -long * 0.38
        tail = [(x, 0.01, 0), (x - long * 0.16, 0.01, -long * 0.12), (x - long * 0.12, 0.01, 0),
                (x - long * 0.16, 0.01, long * 0.12)]
        b.face("fish", tail)
        b.face("fish", [(p, -0.01, q) for p, _, q in reversed(tail)])


def leaning(foot, head):
    """The frame in which z runs from foot towards head and -y still looks to the front."""
    up = (Vector(head) - Vector(foot)).normalized()
    side = (Vector((1, 0, 0)) - up * up.x).normalized()
    back = up.cross(side)
    return Matrix.Translation(foot) @ Matrix((side, back, up)).transposed().to_4x4()


def blade(b, mat, outline, thick=0.07, edge=0.035):
    """A flat blade, its edges ground down on both sides."""
    prism(b, mat, outline, -thick / 2, thick / 2, edge, True)


def wheel(b, x, y, z, r, width=0.1, spokes=8, mat="brown_wood"):
    """A spoked wheel on an axle that runs east to west."""
    w, inner = width / 2, r * 0.84
    with b.within(Matrix.Translation((x, y, z)) @ lying()):
        b.lathe(mat, [(r, -w), (r, w)], 18, caps=False)
        b.lathe(mat, [(inner, w), (inner, -w)], 18, caps=False)
        for s in (-1, 1):
            for k in range(18):
                a0, a1 = 2 * math.pi * k / 18, 2 * math.pi * (k + 1) / 18
                ring = [(q * math.cos(a), q * math.sin(a), s * w) for q, a in ((inner, a0), (r, a0), (r, a1), (inner, a1))]
                b.face(mat, ring if s > 0 else ring[::-1])
        for k in range(spokes):
            a = 2 * math.pi * k / spokes
            b.beam(mat, (0, 0, 0), (r * 0.9 * math.cos(a), r * 0.9 * math.sin(a), 0), width * 0.7, width * 0.7)
        b.lathe("iron", [(0, -width), (r * 0.14, -width), (r * 0.14, width)], 8)


# --- jars, bottles, dishes ---------------------------------------------------

@stands_for("장독")
def brown_jar(b):
    b.lathe("clay", [(0.4, 0), (0.62, 0.55), (0.68, 1.05), (0.6, 1.5), (0.45, 1.72), (0.5, 1.8), (0.5, 1.88)], 16, caps=False)
    for z in (0.72, 1.3):
        b.lathe("clay", [(0.655, z), (0.685, z + 0.04), (0.655, z + 0.08)], 16, caps=False)
    b.lathe("dark", [(0.5, 1.88), (0.42, 1.88), (0.4, 1.5), (0, 1.5)], 16, caps=False)


@stands_for("장독뚜껑")
def jar_lid(b):
    b.lathe("clay", [(0.4, 0), (0.48, 0.06), (0.44, 0.12), (0.14, 0.17), (0.12, 0.2), (0.0, 0.22)], 14)


@stands_for("항아리")
def tall_jar(b):
    b.lathe("clay", [(0.65, 0), (0.98, 0.7), (1.1, 1.4), (0.95, 2.05), (0.72, 2.3), (0.82, 2.4), (0.82, 2.52)], 18, caps=False)
    b.lathe("dark", [(0.82, 2.52), (0.7, 2.52), (0.68, 2.0), (0, 2.0)], 18, caps=False)


@stands_for("술병")
def wine_bottle(b):
    b.lathe("celadon", [(0.1, 0), (0.16, 0.1), (0.17, 0.2), (0.1, 0.33), (0.045, 0.42), (0.045, 0.53)], 12)
    b.lathe("cloth_red", [(0.055, 0.52), (0.06, 0.57), (0.0, 0.59)], 8)


@stands_for("호리병01")
def blue_vase(b):
    b.lathe("porcelain", [(0.28, 0), (0.46, 0.3), (0.54, 0.62), (0.42, 0.95), (0.2, 1.2), (0.14, 1.6), (0.2, 1.95),
                          (0.24, 2.03), (0.15, 2.0), (0.12, 1.7), (0, 1.7)], 16, caps=False)
    b.lathe("cloth_blue", [(0.47, 0.3), (0.555, 0.62), (0.49, 0.8)], 16, caps=False)
    b.lathe("cloth_blue", [(0.215, 1.2), (0.2, 1.34)], 16, caps=False)


@stands_for("호리병02")
def green_vase(b):
    b.lathe("green_glaze", [(0.2, 0), (0.3, 0.2), (0.33, 0.45), (0.24, 0.72), (0.1, 0.92), (0.07, 1.35), (0.13, 1.5),
                            (0.13, 1.56), (0.07, 1.54), (0.05, 1.3), (0, 1.3)], 14, caps=False)


@stands_for("밥그릇")
def rice_bowl(b):
    b.lathe("porcelain", [(0.1, 0), (0.1, 0.05), (0.2, 0.2), (0.21, 0.22), (0.18, 0.2), (0, 0.2)], 12)
    ball(b, "rice", (0, 0, 0.16), (0.17, 0.17, 0.19), 10, 4, 0.5)


@stands_for("밥그릇2")
def wine_cup(b):
    b.lathe("celadon", [(0.07, 0), (0.07, 0.03), (0.14, 0.13), (0.145, 0.14), (0.12, 0.12)], 12, caps=False)
    b.lathe("rice", [(0.12, 0.115), (0, 0.13)], 10)


@stands_for("수저")
def spoon(b):
    b.box("porcelain", (-0.19, 0.03, 0), (0.08, 0.05, 0.012))
    ball(b, "porcelain", (0.14, 0.04, 0.005), (0.065, 0.04, 0.02), 8, 4, 0.5)
    for y in (-0.06, -0.09):
        b.box("red_wood", (-0.2, y, 0), (0.2, y + 0.012, 0.012))


@stands_for("양초")
def candle(b):
    b.lathe("gold", [(0.085, 0), (0.07, 0.03), (0.022, 0.08), (0.02, 0.4), (0.08, 0.44), (0.085, 0.47), (0.02, 0.47)], 10)
    b.lathe("paper_red", [(0.03, 0.46), (0.03, 0.67)], 8)
    b.lathe("flame", [(0.012, 0.68), (0.018, 0.7), (0, 0.74)], 6)


@stands_for("솥뚜껑")
def pot_lid(b):
    b.lathe("iron", [(0.42, 0), (0.43, 0.03), (0.3, 0.17), (0.08, 0.24), (0.04, 0.24), (0.04, 0.31)], 16)


@stands_for("아궁이")
def stove(b):
    """A brick stove with a pan of rice, its fire to the south."""
    b.box("grey_brick", (-0.95, -0.6, -0.2), (0.95, 0.85, 0.86))
    b.box("stone", (-0.98, -0.63, 0.86), (0.98, 0.88, 0.95), bottom=True)
    b.lathe("iron", [(0.42, 0.95), (0.56, 1.2), (0.6, 1.3), (0.54, 1.3), (0.5, 1.2)], 16, caps=False)
    b.lathe("rice", [(0.52, 1.22), (0, 1.3)], 12)
    b.quad("ember", (-0.36, -0.606, 0.05), (0.36, -0.606, 0.05), (0.36, -0.606, 0.55), (-0.36, -0.606, 0.55))
    for x, y in ((-0.2, -0.88), (0.02, -0.82), (0.22, -0.88)):
        b.beam("bark", (x * 1.3, y, 0.08), (x * 0.6, -0.4, 0.3), 0.13, 0.13)


@stands_for("중국-화로")
def bronze_burner(b):
    for k in range(3):
        a = 2 * math.pi * k / 3 + math.pi / 2
        b.lathe("bronze", [(0.09, 0), (0.07, 0.2), (0.13, 0.5)], 8, 0.5 * math.cos(a), 0.5 * math.sin(a))
    b.lathe("bronze", [(0.35, 0.38), (0.66, 0.55), (0.72, 0.8), (0.6, 1.0), (0.52, 1.05), (0.62, 1.12), (0.62, 1.2),
                       (0.5, 1.2), (0.48, 1.05)], 16, caps=False)
    b.lathe("ember", [(0.5, 1.08), (0, 1.12)], 12)
    for s in (-1, 1):
        for p, q in (((0.6, 1.1), (0.74, 1.25)), ((0.74, 1.25), (0.74, 1.55))):
            b.beam("bronze", (s * p[0], 0, p[1]), (s * q[0], 0, q[1]), 0.22, 0.08)


@stands_for("양동이1", "우물양동이")
def bucket(b):
    r, h = (0.38, 0.62) if b.model == "양동이1" else (0.52, 1.0)
    b.lathe("planks", [(r * 0.82, 0), (r, h), (r * 0.9, h), (r * 0.85, h * 0.7)], 14, caps=False)
    b.lathe("water_still", [(r * 0.87, h * 0.78), (0, h * 0.78)], 14)
    for z in (0.22, 0.7):
        w = r * (0.82 + 0.18 * z) + 0.012
        b.lathe("iron", [(w, h * z), (w + 0.005, h * (z + 0.07))], 14, caps=False)
    for s in (-1, 1):
        b.box("planks", (s * r - 0.04, -0.08, h * 0.8), (s * r + 0.04, 0.08, h * 1.28))
    b.beam("brown_wood", (-r, 0, h * 1.2), (r, 0, h * 1.2), 0.05, 0.05)


# --- furniture ---------------------------------------------------------------

@stands_for("술상")
def round_table(b):
    b.lathe("brown_wood", [(0, 0.33), (0.5, 0.33), (0.53, 0.36), (0.53, 0.4), (0.49, 0.4), (0.48, 0.38), (0, 0.38)], 16, caps=False)
    for k in range(4):
        a = math.pi * (0.25 + k / 2)
        b.beam("brown_wood", (0.42 * math.cos(a), 0.42 * math.sin(a), 0), (0.36 * math.cos(a), 0.36 * math.sin(a), 0.34), 0.06, 0.06)


@stands_for("작은상")
def small_table(b):
    b.box("red_wood", (-0.67, -0.51, 0.53), (0.67, 0.51, 0.61), bottom=True)
    b.box("dark_wood", (-0.6, -0.44, 0.42), (0.6, 0.44, 0.53), bottom=True)
    for x in (-0.56, 0.56):
        for y in (-0.4, 0.4):
            b.box("red_wood", (x - 0.05, y - 0.05, 0), (x + 0.05, y + 0.05, 0.53))


@stands_for("비단목침1")
def silk_pillow(b):
    b.box("silk_gold", (-0.66, -0.26, 0.03), (0.66, 0.26, 0.57), bottom=True)
    for s in (-1, 1):
        b.box("cloth_red", (s * 0.64 - 0.07, -0.3, 0), (s * 0.64 + 0.07, 0.3, 0.6), bottom=True)
        for z in (0.03, 0.57):
            b.box("cloth_red", (-0.6, s * 0.27 - 0.03, z - 0.03), (0.6, s * 0.27 + 0.03, z + 0.03), bottom=True)


@stands_for("이불채")
def folded_quilts(b):
    for i, mat in enumerate(("cloth_purple", "cloth_blue", "cloth_red")):
        z = i * 0.25
        b.box(mat, (-0.47, -0.75 + 0.02 * i, z), (0.47, 0.75 - 0.02 * i, z + 0.23), bottom=True)
        b.box("silk_gold", (-0.485, -0.42, z + 0.02), (0.485, 0.42, z + 0.24))


@stands_for("중국-책04")
def closed_books(b):
    for i, (angle, mat) in enumerate(((-18, "cloth_blue"), (14, "cloth_blue"), (4, "silk_gold"))):
        with b.within(turn(angle, 0, 0, i * 0.1)):
            b.box("paper", (-0.44, -0.36, 0.01), (0.44, 0.36, 0.085))
            b.box(mat, (-0.46, -0.38, 0.085), (0.46, 0.38, 0.1), bottom=True)
            b.box("paper", (-0.4, -0.3, 0.1), (-0.22, 0.3, 0.104))


@stands_for("중국-책05")
def open_book(b):
    MATERIALS.setdefault("page", (1, 1))
    edge = [(0.6 * i / 4, 0.05 + 0.1 * math.sin(math.pi * min(1, i / 4 * 1.15))) for i in range(5)]
    for s in (-1, 1):
        for p, q in zip(edge, edge[1:]):
            (x0, z0), (x1, z1) = sorted(((s * p[0], p[1]), (s * q[0], q[1])))
            u0, u1 = ((x / 0.6) % 1.0001 if s > 0 else 1 + x / 0.6 for x in (x0, x1))
            b.face("page", [(x0, -0.42, z0), (x1, -0.42, z1), (x1, 0.42, z1), (x0, 0.42, z0)], [(u0, 0), (u1, 0), (u1, 1), (u0, 1)])
            b.face("paper", [(x0, -0.42, 0), (x1, -0.42, 0), (x1, -0.42, z1), (x0, -0.42, z0)])
    b.box("cloth_blue", (-0.64, -0.45, 0), (0.64, 0.45, 0.03))


@stands_for("간판1")
def notice_board(b):
    """A leaning board with notices on it."""
    with b.within(Matrix.Translation((0, -0.35, 0)) @ Matrix.Rotation(math.radians(-18), 4, "X")):
        b.box("planks", (-0.52, 0, 0.02), (0.52, 0.06, 2.04), bottom=True)
        b.quad("notice", (-0.5, -0.01, 0.04), (0.5, -0.01, 0.04), (0.5, -0.01, 2.02), (-0.5, -0.01, 2.02))
    b.beam("brown_wood", (0, 0.38, 0), (0, 0.1, 1.3), 0.08, 0.08)


@stands_for("폐이욘_북")
def drum(b):
    """A painted drum on its side, the skins to east and west."""
    with b.within(lying(0.64)):
        b.lathe("paper_red", [(0.48, -0.66), (0.57, -0.3), (0.6, 0), (0.57, 0.3), (0.48, 0.66)], 18, caps=False)
        for s in (-1, 1):
            b.lathe("gold", [(0.515, s * 0.58 - 0.05), (0.515, s * 0.58 + 0.05)], 18, caps=False)
            rim = [(0.48 * math.cos(a), 0.48 * math.sin(a), s * 0.66) for a in (2 * math.pi * k / 18 for k in range(18))]
            b.face("rice", rim if s > 0 else rim[::-1])
    for s in (-1, 1):
        b.beam("red_wood", (s * 0.4, -0.55, 0.06), (s * 0.4, 0.55, 0.06), 0.1, 0.12)


@stands_for("폐이욘_난간")
def low_rail(b):
    """One length of rail, drawn at two fifths of its size."""
    for z, h in ((0.035, 0.05), (0.2, 0.03), (0.36, 0.03), (0.46, 0.05)):
        b.box("red_wood", (-0.74, -0.02, z - h / 2), (0.74, 0.02, z + h / 2), bottom=True)
    for i in range(6):
        x = -0.72 + 1.44 * i / 5
        b.box("red_wood", (x - 0.02, -0.018, 0.03), (x + 0.02, 0.018, 0.46))
        if i < 5:
            m = x + 0.144
            b.box("gold", (m - 0.045, -0.012, 0.235), (m + 0.045, 0.012, 0.325), bottom=True)
            for s in (-1, 1):
                b.box("red_wood", (m + s * 0.075 - 0.012, -0.012, 0.06), (m + s * 0.075 + 0.012, 0.012, 0.36))


@stands_for("폐이욘_난간기둥")
def low_rail_post(b):
    b.box("red_wood", (-0.085, -0.085, 0), (0.085, 0.085, 0.46))
    b.lathe("gold", [(0.06, 0.46), (0.09, 0.49), (0.08, 0.54), (0, 0.6)], 10)


@stands_for("나무기둥1")
def wood_post(b):
    b.box("brown_wood", (-0.16, -0.16, -0.5), (0.16, 0.16, 6.0), grain="turn")


# --- food and harvest --------------------------------------------------------

@stands_for("짚단", "짚단2")
def straw_sheaf(b):
    r = 0.4 if b.model == "짚단" else 0.46
    b.lathe("thatch", [(r * 1.05, 0), (r * 0.72, 0.8), (r * 0.7, 1.15), (r * 1.0, 1.9), (r * 0.7, 2.0)], 12)
    b.lathe("woven", [(r * 0.75, 0.86), (r * 0.79, 0.93), (r * 0.75, 1.0)], 12, caps=False)


def pumpkin(b, r, h, stem):
    n, m = 20, 7
    for k in range(m):
        for i in range(n):
            points = []
            for row, column in ((k, i), (k, i + 1), (k + 1, i + 1), (k + 1, i)):
                a, t = 2 * math.pi * column / n, math.pi * row / m
                out = r * (math.sin(t) ** 0.8 * (1 - 0.1 * (column % 2)) if 0 < row < m else 0.1)
                points.append((out * math.cos(a), out * math.sin(a), h * (0.5 - 0.5 * math.cos(t)) - (0.1 * h if row == m else 0)))
            b.face("pumpkin", points)
    b.beam("leaf_green", (0, 0, h * 0.8), (r * 0.12, 0, h * 0.8 + stem), r * 0.16, r * 0.16)


@stands_for("민가지붕호박")
def roof_pumpkin(b):
    pumpkin(b, 0.8, 1.25, 0.5)


@stands_for("대만_호박")
def ground_pumpkin(b):
    pumpkin(b, 1.6, 1.95, 0.7)


@stands_for("대만_고추")
def hanging_peppers(b):
    b.beam("cloth", (0, 0, 1.2), (0, 0, 2.22), 0.03, 0.03)
    rng = random.Random(4)
    for _ in range(34):
        z, a = 0.2 + 1.15 * rng.random(), rng.uniform(0, 2 * math.pi)
        x, y = 0.05 * math.cos(a), 0.05 * math.sin(a)
        b.beam("chili", (x, y, z), (x + 0.12 * math.cos(a), y + 0.12 * math.sin(a), z - 0.2), 0.035, 0.035)


@stands_for("대만_고구마상자")
def potato_basket(b):
    crate(b, 1.45, 2.1, 1.5, "woven", 0.14, 0.75)
    rng = random.Random(7)
    for _ in range(16):
        with b.within(turn(rng.uniform(0, 180), rng.uniform(-0.85, 0.85), rng.uniform(-1.5, 1.5), rng.uniform(1.25, 1.6))):
            ball(b, "sweet_potato", (0, 0, 0), (0.62, 0.24, 0.24), 8, 5)


@stands_for("사과박스")
def apple_box(b):
    crate(b, 1.3, 1.36, 2.1, "planks", 0.12, 0.9)
    rng = random.Random(9)
    for i in range(6):
        for j in range(6):
            ball(b, "apple", (-0.95 + i * 0.38, -1.0 + j * 0.4, 2.0 + rng.uniform(-0.06, 0.16)), (0.21, 0.21, 0.2), 8, 5)


@stands_for("생선1")
def fish_tray(b):
    crate(b, 0.85, 1.58, 0.75, "planks", 0.09, 0.75)
    for j in range(4):
        fish(b, (0, -1.15 + j * 0.42, 0.66), 1.4, 180 * (j % 2))
    for x, y in ((-0.35, 0.8), (0.3, 0.95), (0, 0.55)):
        ball(b, "iron", (x, y, 0.62), (0.28, 0.24, 0.13), 10, 4)
    rng = random.Random(2)
    for _ in range(14):
        ball(b, "leaf_green", (rng.uniform(-0.7, 0.7), rng.uniform(-1.4, 1.4), 0.58), (0.16, 0.1, 0.07), 6, 3)


@stands_for("생선3")
def fish_barrel(b):
    b.lathe("planks", [(0.62, 0), (0.76, 1.3), (0.68, 1.3), (0.66, 1.1), (0, 1.1)], 14, caps=False, wraps=2)
    for z in (0.3, 0.95):
        b.lathe("iron", [(0.635 + 0.108 * z, z), (0.645 + 0.108 * z, z + 0.09)], 14, caps=False)
    rng = random.Random(5)
    for _ in range(13):
        a, r = rng.uniform(0, 2 * math.pi), 0.3 * rng.random()
        fish(b, (r * math.cos(a), r * math.sin(a), 1.18 + rng.uniform(0, 0.14)), 0.85, rng.uniform(0, 360), rng.uniform(-12, 12))


@stands_for("생선4")
def hung_fish(b):
    b.beam("bamboo", (0, 0, 0.1), (0, 0, 1.77), 0.04, 0.04)
    for i, z in enumerate((0.3, 0.5, 0.7, 0.9)):
        fish(b, (0.02, 0.03 * (-1) ** i, z), 0.86, 180, -10)


@stands_for("그물")
def fishing_net(b):
    """A net thrown over a heap, its floats along the edge."""
    for cx, cy, r, h in ((-0.9, 0.5, 1.4, 0.55), (0.9, 0.5, 1.35, 0.6), (0.1, -0.75, 1.15, 0.45)):
        rings = [(1, 0.02), (0.75, h * 0.25), (0.4, h * 0.8), (0, h)]
        for (r0, z0), (r1, z1) in zip(rings, rings[1:]):
            for i in range(14):
                points = []
                for q, z, k in ((r0, z0, i), (r0, z0, i + 1), (r1, z1, i + 1), (r1, z1, i)):
                    a, out = 2 * math.pi * k / 14, r * q * (1 + 0.09 * math.cos(math.pi * k))
                    points.append((cx + out * math.cos(a), cy + out * math.sin(a), z))
                b.face("woven", points[:3] if r1 == 0 else points)
        for i in range(0, 14, 2):
            a = 2 * math.pi * i / 14
            ball(b, "brown_wood", (cx + r * 1.08 * math.cos(a), cy + r * 1.08 * math.sin(a), 0.07), (0.08, 0.08, 0.07), 6, 4)


@stands_for("키")
def winnowing_basket(b):
    """The basket for winnowing, its back to the north."""
    b.box("woven", (-0.62, 0, 0.0), (0.62, 0.05, 1.7), bottom=True)
    b.extrude("woven", [(-0.62, 1.7), (0.62, 1.7), (0.45, 1.92), (-0.45, 1.92)], 0.05)
    for s in (-1, 1):
        b.box("woven", (s * 0.62 - 0.03, -0.14, 0.2), (s * 0.62 + 0.03, 0.06, 1.7), bottom=True)
    b.beam("bamboo", (-0.66, 0.02, 1.72), (0.66, 0.02, 1.72), 0.06, 0.06)


# --- loads and tools ---------------------------------------------------------

@stands_for("보따리")
def white_bundle(b):
    b.lathe("cloth", [(0.6, 0), (1.0, 0.45), (1.05, 1.0), (0.75, 1.65), (0.3, 2.05), (0.18, 2.15), (0.28, 2.4), (0.42, 2.8),
                      (0.16, 2.35), (0, 2.3)], 14, caps=False)
    b.lathe("cloth_red", [(0.2, 2.08), (0.24, 2.14), (0.24, 2.2)], 10, caps=False)


@stands_for("광산석탄포대")
def grain_sack(b):
    """A full sack lying on its side, tied at its south end."""
    ball(b, "woven", (0, 0.2, 1.7), (1.65, 2.5, 1.75), 14, 8)
    with b.within(Matrix.Translation((0, -2.05, 1.8)) @ Matrix.Rotation(math.radians(90), 4, "X")):
        b.lathe("woven", [(0.85, 0), (0.3, 0.45), (0.28, 0.55), (0.6, 1.05), (0.1, 0.8)], 12)
        b.lathe("cloth_red", [(0.34, 0.42), (0.38, 0.5), (0.34, 0.58)], 12, caps=False)


@stands_for("광산_상자")
def covered_boxes(b):
    """Two crates under a cloth roped to the ground."""
    b.box("planks", (-1.1, -0.95, 0), (1.1, 0.95, 0.85))
    b.box("dark_wood", (-1.14, -0.99, 0.75), (1.14, 0.99, 0.87), bottom=True)
    b.box("planks", (-0.85, -0.7, 0.85), (0.85, 0.7, 1.6))
    n = 8

    def top(p, q):
        x, y = -1.0 + 2.0 * p / n, -0.85 + 1.7 * q / n
        edge = max(abs(x), abs(y) / 0.85)
        return x, y, 2.05 - 0.75 * max(0, edge - 0.55) / 0.45 - 0.06 * math.cos(p * 2.2) * math.cos(q * 1.9)
    for i in range(n):
        for j in range(n):
            quad = [top(i, j), top(i + 1, j), top(i + 1, j + 1), top(i, j + 1)]
            b.face("cloth_blue", quad)
            b.face("cloth_blue", [(x, y, z - 0.03) for x, y, z in reversed(quad)])
    for sx in (-1, 1):
        for sy in (-1, 1):
            b.beam("cloth", (sx * 0.95, sy * 0.8, 1.3), (sx * 1.68, sy * 1.68, 0.05), 0.025, 0.025)
            b.beam("brown_wood", (sx * 1.66, sy * 1.66, -0.1), (sx * 1.7, sy * 1.7, 0.22), 0.07, 0.07)


@stands_for("수레01")
def hand_cart(b):
    """A two-wheeled cart, its shafts to the south."""
    b.box("planks", (-0.7, -0.75, 0.62), (0.7, 1.3, 0.72), bottom=True)
    for s in (-1, 1):
        b.beam("brown_wood", (s * 0.62, 1.4, 0.6), (s * 0.5, -1.95, 0.45), 0.1, 0.1)
        for y in (-0.7, -0.05, 0.6, 1.25):
            b.box("brown_wood", (s * 0.68 - 0.04, y - 0.04, 0.7), (s * 0.68 + 0.04, y + 0.04, 1.25))
        for z in (0.95, 1.25):
            b.beam("brown_wood", (s * 0.68, -0.75, z), (s * 0.68, 1.3, z), 0.07, 0.1)
        wheel(b, s * 0.92, 0.35, 0.62, 0.62)
    for z in (0.95, 1.25):
        b.beam("brown_wood", (-0.68, 1.27, z), (0.68, 1.27, z), 0.07, 0.1)
    b.beam("iron", (-0.95, 0.35, 0.62), (0.95, 0.35, 0.62), 0.07, 0.07)


@stands_for("광산석탄수레")
def coal_cart(b):
    """A barrow of coal, open to the south, its handles to the north."""
    for s in (-1, 1):
        with b.within(turn(90, s * 1.05)):
            b.extrude("dark_wood", [(-1.7, 0.5), (1.4, 0.5), (1.5, 2.6), (-0.3, 2.4)], 0.12)
        wheel(b, s * 1.4, 0.4, 0.95, 0.95, 0.16, 6, "dark_wood")
        b.beam("brown_wood", (s * 0.95, 1.2, 2.3), (s * 0.95, 1.8, 3.65), 0.16, 0.16)
    b.box("dark_wood", (-1.05, -1.7, 0.4), (1.05, 1.4, 0.55), bottom=True)
    b.box("dark_wood", (-1.05, 1.3, 0.5), (1.05, 1.45, 2.6), bottom=True)
    b.face("iron", [(-1, -1.6, 0.56), (1, -1.6, 0.56), (1, 1.3, 1.75), (-1, 1.3, 1.75)])
    rng = random.Random(8)
    for _ in range(46):
        x, y, s = rng.uniform(-0.8, 0.8), rng.uniform(-1.45, 1.1), rng.uniform(0.18, 0.34)
        with b.within(turn(rng.uniform(0, 360), x, y, 0.5 + (y + 1.6) * 0.42)):
            b.lathe("iron", [(s, -0.2), (s * 0.9, s * 0.6), (s * 0.4, s)], 5)


@stands_for("도끼")
def felling_axe(b):
    """Lying down: a heavy worn head, a red-brown handle bound with pale cloth."""
    with b.within(lying(0.44)):
        b.lathe("shaft_brown", [(0.11, -0.5), (0.105, 0.15)], 8, caps=False)
        b.tint = (0.72, 0.68, 0.76)
        b.lathe("cloth", [(0.11, 0.1), (0.12, 0.14), (0.12, 0.76), (0.11, 0.8)], 8, caps=False)
        b.tint = 1.0
        for z in (0.26, 0.4, 0.54, 0.68):
            b.lathe("rope", [(0.115, z), (0.13, z + 0.02), (0.115, z + 0.04)], 8, caps=False)
        b.lathe("shaft_brown", [(0.105, 0.78), (0.11, 1.08)], 8)
    for s in (0, 180):  # the head hangs down and narrows to its edge
        with b.within(turn(s, -0.77)):
            x = 1 if s else -1
            top, waist, edge = (-0.3, 0.3), (-0.22, 0.22), (-0.35, 0.33)
            rows = [([v * -x for v in top], 0.12, 0.72), ([v * -x for v in waist], 0.10, 0.4), ([v * -x for v in edge], 0.012, 0.0)]
            for (p, y0, z0), (q, y1, z1) in zip(rows, rows[1:]):
                p, q = sorted(p), sorted(q)
                b.face("worn_steel", [(q[0], -y1, z1), (q[1], -y1, z1), (p[1], -y0, z0), (p[0], -y0, z0)])
            for side in (0, 1):
                line = [(sorted(p)[side], y, z) for p, y, z in rows]
                for (px, py, pz), (qx, qy, qz) in zip(line, line[1:]):
                    points = [(qx, 0, qz), (qx, -qy, qz), (px, -py, pz), (px, 0, pz)]
                    b.face("worn_steel", points if side == 0 else points[::-1])
            b.tint = 1.1
            b.face("worn_steel", [(min(rows[0][0]), -0.12, 0.72), (max(rows[0][0]), -0.12, 0.72), (max(rows[0][0]), 0, 0.72), (min(rows[0][0]), 0, 0.72)])
            b.tint = 1.0


@stands_for("곡괭이")
def pickaxe(b):
    b.lathe("shaft_brown", [(0.05, 0), (0.06, 0.2), (0.045, 0.95), (0.045, 1.42)], 8)
    b.lathe("worn_steel", [(0.06, 0.98), (0.07, 1.02), (0.07, 1.3), (0.06, 1.33)], 8, caps=False)
    blade(b, "worn_steel", [(-0.7, 1.03), (-0.2, 1.17), (0.2, 1.17), (0.7, 1.03), (0.2, 1.32), (-0.2, 1.32)], 0.12, 0.05)


@stands_for("삽")
def shovel(b):
    b.lathe("shaft_brown", [(0.03, 0.45), (0.03, 1.4)], 8, caps=False)
    b.lathe("worn_steel", [(0.035, 0.34), (0.042, 0.46), (0.036, 0.52)], 8, caps=False)
    blade(b, "worn_steel", [(-0.16, 0.14), (0, 0), (0.16, 0.14), (0.17, 0.36), (0.06, 0.4), (-0.06, 0.4), (-0.17, 0.36)], 0.04, 0.018)
    b.lathe("worn_steel", [(0.036, 1.32), (0.036, 1.44)], 8, caps=False)
    b.beam("worn_steel", (-0.12, 0, 1.61), (0.12, 0, 1.61), 0.045, 0.045)
    for s in (-1, 1):
        b.beam("worn_steel", (0, 0, 1.42), (s * 0.105, 0, 1.61), 0.035, 0.035)


@stands_for("오크도끼")
def battle_axe(b):
    """Placed at a fifth of its size: a great notched blade, a hammer behind it, a bound handle."""
    b.lathe("iron", [(0.0, 0.0), (0.3, 0.3), (0.42, 0.7), (0.36, 0.95)], 10, caps=False)
    b.lathe("brown_wood", [(0.36, 0.95), (0.33, 5.0)], 10, caps=False)
    for z, mat in ((1.2, "worn_steel"), (1.75, "cloth"), (2.8, "worn_steel"), (3.4, "cloth"), (4.5, "worn_steel")):
        b.lathe(mat, [(0.36, z), (0.41, z + 0.06), (0.41, z + 0.3), (0.36, z + 0.36)], 10, caps=False)
    b.lathe("worn_steel", [(0.36, 5.0), (0.48, 5.15), (0.48, 7.3), (0.34, 7.45), (0, 8.0)], 8)
    blade(b, "worn_steel", [(-0.55, 5.6), (-0.75, 4.6), (-0.85, 3.7), (-1.55, 4.5), (-1.95, 5.3), (-2.2, 6.3), (-2.05, 7.3), (-1.6, 8.2),
                            (-0.65, 8.95), (-0.95, 7.9), (-0.55, 7.2)], 0.55, 0.22)
    blade(b, "worn_steel", [(0.4, 5.75), (1.35, 5.5), (1.7, 5.7), (2.15, 5.55), (1.95, 6.3), (1.5, 7.3), (0.9, 7.35), (0.4, 7.0)], 0.6, 0.2)


@stands_for("오크방패")
def round_shield(b):
    """An eight-sided shield standing on its rim, facing south; placed at a fifth of its size."""
    with b.within(Matrix.Translation((0, 0.4, 2.97)) @ Matrix.Rotation(math.radians(90), 4, "X")):
        eighth = math.pi / 8
        b.tint = (0.50, 0.54, 0.62)
        b.lathe("stone", [(0, -0.1), (2.9, -0.1), (3.1, 0.05), (3.06, 0.4), (2.2, 0.56)], 8, caps=False, wraps=4, start=eighth)
        b.tint = 1.0
        b.lathe("worn_steel", [(2.24, 0.52), (2.2, 0.64), (2.06, 0.6)], 24, caps=False)
        b.lathe("brown_wood", [(2.08, 0.58), (0.7, 0.92)], 24, caps=False)
        b.lathe("worn_steel", [(0.72, 0.9), (0.66, 1.02), (0.5, 0.96)], 16, caps=False)
        b.lathe("clay", [(0.52, 0.95), (0.3, 1.0)], 16, caps=False)
        b.lathe("bright_steel", [(0.3, 0.98), (0.22, 1.1), (0, 1.14)], 12)
        for k in range(8):
            a = 2 * math.pi * (k + 0.5) / 8
            ball(b, "bright_steel", (1.55 * math.cos(a), 1.55 * math.sin(a), 0.74), (0.15, 0.15, 0.12), 8, 4)
        with b.within(Matrix.Rotation(math.pi, 4, "X")):  # the back is painted like the front; Payon's lie on their faces
            b.lathe("worn_steel", [(2.24, 0.09), (2.2, 0.2), (2.06, 0.16)], 24, caps=False)
            b.lathe("brown_wood", [(2.08, 0.15), (0, 0.16)], 24, caps=False)
            b.lathe("worn_steel", [(0.72, 0.15), (0.66, 0.26), (0.5, 0.2)], 16, caps=False)
            b.lathe("bright_steel", [(0.3, 0.15), (0.22, 0.27), (0, 0.31)], 12)
            for k in range(8):
                a = 2 * math.pi * (k + 0.5) / 8
                ball(b, "bright_steel", (1.55 * math.cos(a), 1.55 * math.sin(a), 0.16), (0.15, 0.15, 0.12), 8, 4)


@stands_for("대기실무기장")
def spear_rack(b):
    """A grey rack with a notched rail and five pole arms leaning in it."""
    b.tint = (0.70, 0.76, 0.77)
    b.box("stone", (-1.17, -0.34, 0), (1.17, 0.34, 0.15))
    for s in (-1, 1):
        b.box("stone", (s * 1.1 - 0.05, 0.22, 0.15), (s * 1.1 + 0.05, 0.33, 1.78))
    b.box("stone", (-1.17, 0.1, 1.78), (1.17, 0.34, 1.87), bottom=True)
    arms = (-0.85, -0.42, 0.03, 0.42, 0.87)
    teeth = [-1.17] + [x for a in arms for x in (a - 0.075, a + 0.075)] + [1.17]
    for x0, x1 in zip(teeth[::2], teeth[1::2]):  # each shaft stands in a notch
        b.box("stone", (x0, -0.12, 1.78), (x1, 0.1, 1.87), bottom=True)
    b.tint = 1.0
    for x, wood, kind, long in ((arms[0], "shaft_tan", "dark", 2.52), (arms[1], "brown_wood", "bright", 2.72),
                                (arms[2], "shaft_orange", "dark", 2.74), (arms[3], "shaft_tan", "glaive", 2.74),
                                (arms[4], "brown_wood", "bright", 2.74)):
        with b.within(leaning((x, -0.22, 0.12), (x, 0.2, 2.82))):
            neck = long - (0.78 if kind == "glaive" else 0.62)
            b.lathe(wood, [(0.047, 0), (0.05, 0.5), (0.043, neck)], 8, caps=False)
            if kind == "glaive":
                b.lathe("shaft_orange", [(0.05, neck - 0.04), (0.085, neck + 0.02), (0.075, neck + 0.1), (0.095, neck + 0.36), (0.06, neck + 0.46)], 8)
                blade(b, "bright_steel", [(-0.07, neck + 0.4), (0.09, neck + 0.4), (0.17, neck + 0.55), (0.21, long - 0.04), (0.1, long), (-0.04, long - 0.18)], 0.045, 0.02)
                continue
            metal = "bright_steel" if kind == "bright" else "old_bronze"
            b.lathe("rope" if kind == "bright" else metal, [(0.05, neck - 0.08), (0.058, neck - 0.04), (0.05, neck + 0.04)], 8, caps=False)
            b.lathe(metal, [(0.05, neck + 0.04), (0.035, neck + 0.16)], 8, caps=False)
            blade(b, metal, [(-0.03, neck + 0.12), (0.03, neck + 0.12), (0.1, neck + 0.26), (0.085, neck + 0.42), (0, long),
                             (-0.085, neck + 0.42), (-0.1, neck + 0.26)], 0.06, 0.028)


@stands_for("중국-무기장02")
def arms_bench(b):
    """A bench with four holes; an axe, two glaives and a mace stand slanting through them."""
    b.tint = (1.0, 1.0, 0.88)
    b.box("planks", (-2.68, 0.0, 1.7), (2.68, 0.9, 2.0), bottom=True)
    for s in (-1, 1):
        x0, x1 = sorted((s * 2.68, s * 2.98))
        b.box("brown_wood", (x0, 0.02, 0), (x1, 0.88, 1.7))
        with b.within(turn(90, (x0 + x1) / 2)):  # the plank that leans against the front
            prism(b, "brown_wood", [(-1.32, 0), (-1.05, 0), (0.0, 1.62), (0.0, 1.99)], -0.15, 0.15, 0.02, True)
    b.tint = (0.50, 0.62, 0.72)
    for s in (-1, 1):
        x0, x1 = sorted((s * 2.66, s * 3.0))
        b.box("stone", (x0, -0.03, 1.68), (x1, 0.93, 2.03), bottom=True)
    b.tint = 1.0
    arms = (((-1.28, -0.15, 0.2), (-2.33, 1.05, 4.5), "axe"), ((-0.9, 0.7, 0.05), (-0.05, -0.1, 4.58), "glaive"),
            ((0.8, 0.0, 0.1), (0.04, 1.0, 4.58), "mirrored"), ((1.14, -0.35, 0.35), (2.42, 1.3, 4.35), "mace"))
    for foot, head, kind in arms:
        foot, head = Vector(foot), Vector(head)
        long = (head - foot).length
        hole = foot.lerp(head, (2.005 - foot.z) / (head.z - foot.z))
        b.face("dark", [(hole.x + 0.17 * math.cos(a), hole.y + 0.17 * math.sin(a), 2.008) for a in (math.pi * k / 6 for k in range(12))])
        with b.within(leaning(foot, head)):
            neck = {"axe": long - 0.75, "mace": long - 1.25}.get(kind, long - 1.95)
            b.lathe("bright_steel", [(0.05, 0), (0.09, 0.05), (0.085, 0.38), (0.07, 0.42)], 8, caps=False)
            b.lathe("shaft_orange", [(0.065, 0.4), (0.06, neck)], 8, caps=False)
            b.lathe("gold", [(0.065, neck - 0.1), (0.1, neck - 0.03), (0.065, neck + 0.04)], 8, caps=False)
            if kind == "axe":  # a long beard to the left, the broad edge to the right
                b.lathe("bright_steel", [(0.075, neck), (0.075, neck + 0.45)], 8)
                blade(b, "bright_steel", [(-0.1, neck + 0.08), (0.12, neck + 0.02), (0.38, neck - 0.32), (0.55, neck - 0.1), (0.6, neck + 0.2),
                                          (0.5, neck + 0.48), (0.3, long), (0.18, neck + 0.45), (-0.05, neck + 0.42), (-0.45, neck + 0.36),
                                          (-0.78, neck + 0.02), (-0.5, neck + 0.12), (-0.3, neck + 0.06)], 0.1, 0.045)
            elif kind == "mace":
                b.lathe("old_bronze", [(0.08, neck), (0.24, neck + 0.05), (0.36, neck + 0.2), (0.4, neck + 0.5), (0.38, neck + 0.8),
                                       (0.26, neck + 1.0), (0.1, neck + 1.06), (0.07, neck + 1.12), (0.09, neck + 1.18), (0, neck + 1.26)], 14)
                b.tint = 1.6
                for z, r in ((0.16, 0.35), (0.84, 0.375)):
                    b.lathe("old_bronze", [(r, neck + z), (r + 0.03, neck + z + 0.03), (r, neck + z + 0.06)], 14, caps=False)
                for k in range(7):
                    a = 2 * math.pi * k / 7
                    ball(b, "old_bronze", (0.36 * math.cos(a), 0.36 * math.sin(a), neck + 0.5), (0.1, 0.1, 0.2), 6, 4)
                b.tint = 1.0
            else:
                m = 1 if kind == "glaive" else -1
                guard = [(-0.09, 0.0), (0.1, 0.0), (0.2, 0.12), (0.24, 0.3), (0.16, 0.42), (0.22, 0.56), (-0.1, 0.56), (-0.26, 0.52), (-0.2, 0.36), (-0.24, 0.2)]
                edge = [(-0.1, 0.5), (0.2, 0.5), (0.36, 0.85), (0.45, 1.2), (0.42, 1.55), (0.26, 1.85), (0.02, 1.95), (0.12, 1.68), (0.06, 1.4),
                        (-0.24, 1.34), (-0.04, 1.14), (-0.06, 0.95), (-0.2, 0.82), (-0.08, 0.72)]
                blade(b, "worn_steel", [(m * x, neck + z) for x, z in guard], 0.16, 0.05)
                blade(b, "bright_steel", [(m * x, neck + z) for x, z in edge], 0.08, 0.04)


# --- wood and stone ----------------------------------------------------------

@stands_for("나무조각01")
def lying_log(b):
    with b.within(lying(0.42)):
        b.lathe("bark", [(0.4, -1.2), (0.42, -0.3), (0.4, 0.6), (0.43, 1.2)], 12, caps=False)
        for s in (-1, 1):
            ring = [(0.41 * math.cos(a), 0.41 * math.sin(a), s * 1.2) for a in (2 * math.pi * k / 12 for k in range(12))]
            b.face("planks", ring if s > 0 else ring[::-1])
    b.beam("bark", (0.3, 0, 0.7), (0.5, -0.1, 0.92), 0.14, 0.14)


@stands_for("나무조각02")
def chopping_block(b):
    b.lathe("bark", [(0.46, 0), (0.4, 0.3), (0.38, 1.05)], 12, caps=False)
    b.lathe("planks", [(0.38, 1.05), (0, 1.06)], 12)


@stands_for("사막유적기둥04")
def stone_kerb(b):
    b.box("stone", (-3.24, -0.3, -0.3), (3.24, 0.3, 0.65))


def stone(b, rng, at, r):
    """A round stone with dents."""
    n, m = 9, 6
    dents = [[rng.uniform(0.84, 1.08) if 0 < k < m else 0.92 for _ in range(n)] for k in range(m + 1)]

    def point(k, i):
        t, a, q = math.pi * k / m, 2 * math.pi * i / n, r * dents[k][i % n]
        return at[0] + q * math.sin(t) * math.cos(a), at[1] + q * math.sin(t) * math.sin(a), at[2] - q * 0.8 * math.cos(t)
    for k in range(m):
        for i in range(n):
            points = [point(k, i), point(k, i + 1), point(k + 1, i + 1), point(k + 1, i)]
            b.face("stone", points[1:] if k == 0 else points[:3] if k == m - 1 else points)


@stands_for("돌무덤")
def cairn(b):
    """A heap of round stones, as people leave beside a path."""
    rng = random.Random(12)
    for count, ring, z, r in ((8, 1.25, 0.45, 0.62), (6, 0.8, 1.1, 0.52), (4, 0.42, 1.65, 0.42), (1, 0, 2.15, 0.4), (1, 0, 2.5, 0.22)):
        for k in range(count):
            a = 2 * math.pi * k / count + z
            stone(b, rng, (ring * math.cos(a), ring * 0.85 * math.sin(a), z), r * rng.uniform(0.9, 1.1))
    b.lathe("stone", [(1.2, 0), (0.2, 2.0)], 8)


@stands_for("무덤")
def grave_mound(b):
    b.lathe("rubble", [(1.9, -0.3), (1.92, 0.32), (1.7, 0.4)], 20, caps=False, wraps=3)
    n, m = 20, 6

    def point(k, i):
        t, a = math.pi / 2 * k / m, 2 * math.pi * i / n
        return 1.75 * math.cos(t) * math.cos(a), 1.75 * math.cos(t) * math.sin(a), 0.36 + 1.42 * math.sin(t)
    for k in range(m):
        for i in range(n):
            points = [point(k, i), point(k, i + 1), point(k + 1, i + 1), point(k + 1, i)]
            b.face("grass_ground", points[:3] if k == m - 1 else points)


@stands_for("무덤비석")
def grave_stone(b):
    """A plain headstone with a rounded top, nothing written on it."""
    b.box("stone", (-0.37, -0.19, -0.2), (0.37, 0.19, 0.16))
    b.extrude("stone", [(-0.28, 0.16), (0.28, 0.16), (0.28, 1.1), (0.16, 1.27), (0, 1.32), (-0.16, 1.27), (-0.28, 1.1)], 0.2)
    b.box("grey_brick", (-0.2, -0.106, 0.3), (0.2, -0.098, 1.05))


@stands_for("페이욘줄01")
def prayer_rope(b):
    """A rope with strips of cloth, east to west."""
    points = [(-3 + 0.6 * i, 0, 3.0 + 0.9 * ((i / 10 - 0.35) * 1.3) ** 2 + 0.03 * i) for i in range(11)]
    for p, q in zip(points, points[1:]):
        b.beam("woven", p, q, 0.11, 0.11)
    for k, mat in ((2, "cloth"), (5, "cloth_red"), (8, "cloth_blue")):
        x, _, z = points[k]
        for s in (-1, 1):
            with b.moving("cloth", (x, 0, z), (0, 1, 0), 1, ((0.22, 1.3),)):
                for i in range(4):  # in pieces, so that it can bend
                    (a, h0), (c, h1) = ((0.12 - 0.02 * t, t * 1.22) for t in (i / 4, (i + 1) / 4))
                    strip = [(x - c, s * 0.01, z - h1), (x + c, s * 0.01, z - h1), (x + a, s * 0.01, z - h0), (x - a, s * 0.01, z - h0)]
                    b.face(mat, strip if s < 0 else strip[::-1])


@stands_for("페이욘줄02")
def hanging_rope(b):
    points = [(0.06 * math.sin(i), 0, 1.2 + 0.6 * i) for i in range(9)]
    with b.moving("swing", (0, 0, 6), (1, 0, 0), 5.2, ((0, 3),)):
        for p, q in zip(points, points[1:]):
            b.beam("woven", p, q, 0.12, 0.12)
        b.lathe("cloth_red", [(0.0, 0.0), (0.2, 0.1), (0.1, 1.0), (0.16, 1.15), (0.06, 1.3)], 8)


@stands_for("검은장막1")
def darkness(b):
    """The black ground under a way in."""
    b.face("dark", [(-2, -2, 0), (2, -2, 0), (2, 2, 0), (-2, 2, 0)])


# --- the mill ----------------------------------------------------------------

@stands_for("궁2")
def mill_wheel(b):
    """The tool shop's water wheel on its axle, placed at two fifths of its size."""
    b.box("stone", (-5.2, -0.6, -1), (-4.0, 0.6, 0.8))
    b.beam("brown_wood", (-4.6, 0, 0.8), (-4.6, 0, 16.2), 0.8, 0.8)
    for s in (-1, 1):
        b.beam("brown_wood", (-4.6, s * 2.6, 15.6), (-4.6, 0, 13.4), 0.4, 0.4)
    for x, z in ((-4.6, 16.2), (-0.2, 11.6)):  # a small roof over the post and one over the axle
        with b.within(turn(90, x)):
            Roof(8.6, 3.6, z, 3.0, gable=0.5, lift=0.3, pitch=0.5).build(b, beasts=0, ridge_height=0.4, ornaments=False)
            b.beam("brown_wood", (-3.6, 0, z - 0.3), (3.6, 0, z - 0.3), 0.9, 0.7)
    with b.moving("turn", (-2.8, -2.2, 12.1), (1, 0, 0), 9.6, ((0, 0), (1, -360))):  # the gear beside the post
        b.beam("brown_wood", (-4.6, -2.2, 12.1), (-1.9, -2.2, 12.1), 0.7, 0.7)
        for k in range(8):
            a = math.pi * k / 4
            b.beam("planks", (-2.8, -2.2, 12.1), (-2.8, -2.2 + 3.2 * math.cos(a), 12.1 + 3.2 * math.sin(a)), 0.8, 0.8)
    b.beam("brown_wood", (-4.6, 0, 12.1), (-4.6, -2.8, 12.1), 0.5, 0.6)
    with b.moving("turn", (0, 0, 10.5), (1, 0, 0), 19.2):
        with b.within(lying(10.5)):
            b.lathe("brown_wood", [(0.45, -4.6), (0.45, 6.3)], 10)
        for x in (2.35, 5.0):
            wheel(b, x, 0, 10.5, 6.4, 0.45, 8, "planks")
        for k in range(20):
            a = 2 * math.pi * k / 20
            y, z = 5.7 * math.cos(a), 10.5 + 5.7 * math.sin(a)
            b.beam("planks", (2.5, y, z), (4.9, y, z), 0.25, 1.2)


@stands_for("도구점내부소품")
def mill_stones(b):
    """Two pestles that beams from the log frame between them lift and drop by turns, a low fence round the yard."""
    for s in (-1, 1):
        first = 0.5 if s < 0 else 0.0
        rise = [(0, 0), (0.17, 1), (0.2, 0.93), (0.25, 1), (0.37, 1), (0.41, 0), (0.5, 0)]
        rise = [(0, 0)] * (s < 0) + [(first + t, v) for t, v in rise] + [(1, 0)] * (s > 0)
        with b.within(turn(0, s * 5.45, 0.2)):
            b.box("planks", (-1.5, -1.7, 0), (1.5, 1.7, 0.5))
            b.lathe("planks", [(1.2, 0.5), (1.25, 0.95), (1.75, 1.05), (1.8, 1.35), (1.65, 1.35), (1.6, 1.2), (0.95, 1.2)], 18, caps=False)
            b.lathe("dark", [(1.0, 1.2), (0, 1.21)], 14)  # the hole it strikes into
            with b.moving("slide", (0, 0, 1.2), (0, 0, 1), 4.8, [(t, 1.25 * v) for t, v in rise]):
                b.lathe("brown_wood", [(0, 0.95), (0.95, 1.0), (1.0, 1.2), (0.85, 2.6), (0.75, 2.7)], 14)
                b.lathe("iron", [(1.0, 1.5), (0.98, 1.64)], 18, caps=False)
                b.lathe("brown_wood", [(0.45, 2.6), (0.4, 3.4), (0.55, 3.5), (0.5, 3.8)], 10)
        with b.moving("turn", (s * 0.6, 0, 3.3), (0, -s, 0), 4.8, [(t, 15 * v) for t, v in rise]):
            for y in (-0.25, 0.65):
                b.beam("brown_wood", (s * 5.5, y, 3.3), (s * 0.6, y, 3.3), 0.16, 0.2)
    b.box("stone", (-0.75, -1.9, -0.3), (0.75, 2.0, 0.5))
    for i in range(8):  # the frame narrows upwards
        z, w = 0.7 + i * 0.45, 1.75 - i * 0.14
        for s in (-1, 1):
            b.beam("bark", (-0.72, s * w + 0.05, z), (0.72, s * w + 0.05, z), 0.42, 0.42)
            if i != 6:
                b.beam("bark", (s * 0.58, -w, z), (s * 0.58, w, z), 0.3, 0.42)
    b.box("planks", (-0.95, -1.0, 4.05), (0.95, 1.1, 4.3), bottom=True)
    for y in (-4.7, 4.7):
        railing(b, (-8.6, y), (8.6, y), -0.15, 0.75, "brown_wood")
    railing(b, (-8.6, -4.7), (-8.6, 4.7), -0.15, 0.75, "brown_wood")
    railing(b, (8.6, -0.9), (8.6, 4.7), -0.15, 0.75, "brown_wood")
