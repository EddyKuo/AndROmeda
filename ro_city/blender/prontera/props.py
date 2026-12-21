"""The small things of the city: lamps, doors, the fountain, market stalls, signs, barrels, the arch.

Goods in tints of two plain materials keep the number of materials low; cloth,
signs, papers and emblems are pieces of the original's own pictures.
"""
import math
import random

import bpy
from mathutils import Matrix, Vector

import builder
from builder import turn

from . import PICTURES, stands_for
from .kit import drum, ring

OWN = {
    "pron_flag_blue": ("rponsramp_08", 0.004, 0.069, 0.380, 0.985, 0, 0.5),
    "pron_flag_green": ("rponsramp_08", 0.624, 0.069, 1.0, 0.985, 0, 0.5),
    "lattice_pron_lamp": ("d-side", 0.30, 0.10, 0.70, 0.90, 0, 0),
    "pron_lamp_pole": ("gid", 0, 0, 1, 1, 0, 1),
    "pron_lamp_foot": ("gid..down(side)", 0, 0, 1, 1, 0, 2),
    "pron_lamp_brick": ("stone-down", 0.17, 0.085, 0.86, 0.675, 0, 2),
    "pron_lamp_roof": ("up", 0.06, 0.06, 0.92, 0.95, 0, 2),
    "pron_statue": ("dong", 0.0, 0.30, 0.19, 0.98, 0, 1),
    "pron_banner": ("pron-zang", 0, 0, 1, 1, 0, 0.5),
    "pron_fount_lion": ("dong-d-1", 0.01, 0.005, 0.58, 0.835, 0, 2),
    "pron_fount_relief": ("dong-d-5", 0.01, 0.02, 0.50, 0.98, 0, 2),
    "pron_cloth_green": ("pron-frm2", 0.0, 0.6146, 0.969, 1.0, 0, 0.5),
    "pron_cloth_peach": ("pron-bak2", 0.0, 0.6146, 0.969, 1.0, 0, 0.5),
    "pron_cloth_flower": ("pron-floshp1", 0.10, 0.030, 0.745, 0.260, 0, 0.5),
    "pron_cloth_purple": ("pron-meatm2", 0.0, 0.619, 0.9125, 1.0, 0, 0.5),
    "pron_cloth_tarp": ("pron-fishm1", 0.0, 0.004, 0.745, 0.437, 0, 0.5),
    "pron_bed_banana": ("pron-frm2", 0.09, 0.05, 0.265, 0.465, 0, 1),
    "pron_bed_lemon": ("pron-frm2", 0.30, 0.068, 0.495, 0.185, 0, 1),
    "pron_bed_apple": ("pron-frm2", 0.30, 0.235, 0.495, 0.475, 0, 1),
    "pron_bed_grape": ("pron-frm2", 0.555, 0.095, 0.73, 0.475, 0, 1),
    "pron_bed_green": ("pron-frm2", 0.77, 0.06, 0.93, 0.475, 0, 1),
    "pron_bed_rolls": ("pron-bak2", 0.10, 0.06, 0.26, 0.48, 0, 1),
    "pron_bed_balls": ("pron-bak2", 0.295, 0.07, 0.495, 0.19, 0, 1),
    "pron_bed_loaves": ("pron-bak2", 0.295, 0.245, 0.50, 0.47, 0, 1),
    "pron_bed_basket": ("pron-bak2", 0.545, 0.085, 0.715, 0.53, 0, 1),
    "pron_bed_buns": ("pron-bak2", 0.765, 0.06, 0.915, 0.48, 0, 1),
    "pron_bed_fish": ("pron-fishm2", 0.085, 0.035, 0.365, 0.53, 0, 1),
    "pron_bed_lobster": ("pron-fishm2", 0.375, 0.055, 0.595, 0.31, 0, 1),
    "pron_bed_clams": ("pron-fishm2", 0.595, 0.055, 0.775, 0.31, 0, 1),
    "pron_bed_mussels": ("pron-fishm2", 0.63, 0.35, 0.76, 0.51, 0, 1),
    "pron_bed_flowers": ("pron-floshp2", 0.31, 0.05, 0.60, 0.32, 0, 1),
    "pron_sign_salad": ("pron-frm1", 0.605, 0.193, 0.951, 0.388, 0, 1),
    "pron_sign_apple": ("pron-frm1", 0.1465, 0.3385, 0.268, 0.503, 0, 0.5),
    "pron_sign_bread": ("pron-bak1", 0.612, 0.362, 0.955, 0.554, 0, 1),
    "pron_sign_pig": ("pron-meatm1", 0.308, 0.724, 0.569, 0.920, 0, 2),
    "pron_sign_fish": ("pron-fishm1", 0.6625, 0.4625, 0.998, 0.698, 0, 2),
    "pron_sign_catch": ("pron-fishm1", 0.154, 0.725, 0.372, 0.931, 0, 0.5),
    "pron_sign_prices": ("pron-fishm1", 0.544, 0.735, 0.704, 0.957, 0, 0.5),
    "pron_hull_cloth": ("pron-floshp1", 0.21, 0.625, 0.635, 0.675, 0, 1),
    "pron_notice_map": ("ch-side1", 0, 0, 1, 1, 0, 0.5),
    "pron_notice_news": ("cha2-side1", 0, 0, 1, 1, 0, 0.5),
    "pron_board": ("myo-brd1", 0.465, 0.415, 0.985, 0.99, 0, 1),
    "pron_board_papers": ("myo-brd1", 0.55, 0.66, 0.91, 0.90, 0, 1),
    "pron_way_prontera": ("myo-msign1", 0, 0, 1, 0.216, 0, 1),
    "pron_way_orange": ("myo-msign1", 0, 0.263, 1, 0.395, 0, 1),
    "pron_way_castle": ("myo-msign1", 0, 0.463, 1, 0.616, 0, 1),
    "pron_way_green": ("myo-msign1", 0, 0.690, 1, 0.803, 0, 1),
    "pron_way_yellow": ("myo-msign1", 0, 0.866, 1, 0.997, 0, 1),
    "pron_barrel_marks": ("durm-1", 0.128, 0.21, 0.288, 0.37, 0, 0.5),
    "pron_barrel_mark": ("durm-1", 0.445, 0.66, 0.540, 0.775, 0, 0.5),
    "pron_crate_note": ("box2-side", 0.050, 0.115, 0.178, 0.315, 0, 0.5),
    "pron_crate_tag": ("box2-side", 0.566, 0.20, 0.625, 0.32, 0, 0.5),
    "pron_dummy_lion": ("pronmok_01", 0.027, 0.630, 0.260, 0.870, 0, 3),
    "pron_dummy_wood": ("pronmok_01", 0.322, 0.605, 0.485, 0.950, 0, 1),
    "pron_arch_sun": ("izld-br5", 0.574, 0.050, 0.955, 0.426, 0, 2),
    "pron_arch_band": ("izld-br5", 0.277, 0.17, 0.357, 0.99, 0, 1),
    "pron_arch_leaves": ("izld-br2", 0.160, 0.722, 0.226, 0.995, 1, 1),
    "pron_arch_stone": ("izld-br2", 0.235, 0.73, 0.585, 0.985, 0, 1),
    "pron_fount_stone": ("dong-d-1", 0.605, 0.10, 0.985, 0.80, 0, 1),
    "pron_board_post": ("myo-brd1", 0.0, 0.37, 0.39, 1.0, 0, 1),
    "pron_old_boards": ("pron-wag1", 0.295, 0.385, 0.65, 0.935, 1, 1),
    "pron_moss_post": ("myo-brd1", 0.33, 0.005, 0.94, 0.14, 3, 1),
    "pron_bench_slat": ("pron-bench1", 0.01, 0.0, 0.98, 0.09, 0, 1),
    "pron_base_beads": ("prt_s_01", 0.27, 0.560, 1.0, 0.597, 0, 1),
}
PICTURES.update(OWN)
builder.MATERIALS.update({name: (1, 0.25 if name.startswith("lattice_") else 0.9) for name in OWN})
builder.MATERIALS.update({"pron_arch_stone": (2.5, 0.9), "pron_fount_stone": (1.2, 0.9), "pron_lamp_pole": (5, 0.9), "pron_statue": (0.8, 0.42), "pron_old_boards": (2, 1)})
builder.PLAIN.update({
    "pron_water": ((0.045, 0.135, 0.30), 0.1, 0),
    "pron_paint": ((0.8, 0.8, 0.8), 0.45, 0), "pron_matt": ((0.8, 0.8, 0.8), 0.95, 0),  # tinted by what uses them
    "pron_teal_iron": ((0.035, 0.125, 0.15), 0.45, 0.4), "pron_blue_iron": ((0.06, 0.11, 0.15), 0.5, 0.4),
    "pron_brown_iron": ((0.085, 0.062, 0.045), 0.55, 0.35),
})


# --- parts ----------------------------------------------------------------

def facing(b, angle, x=0.0, y=0.0, z=0.0, out=0.0):
    """A frame whose front looks south (0), east (90), north (180) or west (270), moved `out` that way."""
    return b.within(turn(angle, x, y, z) @ Matrix.Translation((0, -out, 0)))


def moved(b, x, y, z, tilt=0.0):
    """A frame at (x, y, z), tipped back by `tilt` degrees."""
    return b.within(Matrix.Translation((x, y, z)) @ Matrix.Rotation(math.radians(tilt), 4, "X"))


def patch(b, mat, points, uvs=None):
    """A face without its doubled corners, or none if nothing is left."""
    points, kept = [Vector(p) for p in points], []
    for i, p in enumerate(points):
        if (p - points[i - 1]).length > 1e-4:
            kept.append(i)
    if len(kept) > 2:
        b.face(mat, [points[i] for i in kept], [uvs[i] for i in kept] if uvs else None)


def tube(b, mat, path, radii, n=6, side=(1, 0, 0), caps=True):
    """A round bar along any path. radii: one, or one for each point; a pair is (along side, across it)."""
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
        r = radii[i] if isinstance(radii[i], tuple) else (radii[i], radii[i])
        rings.append([p + side * r[0] * math.cos(2 * math.pi * k / n) + up * r[1] * math.sin(2 * math.pi * k / n) for k in range(n)])
        if i:
            runs.append(runs[-1] + (p - path[i - 1]).length / size)
    for i in range(len(path) - 1):
        for k in range(n):
            j = (k + 1) % n
            u0, u1 = k * 0.4 / n, (k + 1) * 0.4 / n
            patch(b, mat, [rings[i][k], rings[i][j], rings[i + 1][j], rings[i + 1][k]],
                  [(u0, runs[i]), (u1, runs[i]), (u1, runs[i + 1]), (u0, runs[i + 1])])
    if caps:
        patch(b, mat, rings[0][::-1])
        patch(b, mat, rings[-1])


def ball(b, mat, at, radii, n=6, m=4):
    x, y, z = at
    a, c, e = radii if isinstance(radii, tuple) else (radii, radii, radii)
    rings = [(math.sin(math.pi * k / m), -math.cos(math.pi * k / m)) for k in range(m + 1)]
    for (r0, h0), (r1, h1) in zip(rings, rings[1:]):
        for i in range(n):
            p, q = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n
            patch(b, mat, [(x + a * r * math.cos(t), y + c * r * math.sin(t), z + e * h)
                           for r, h, t in ((r0, h0, p), (r0, h0, q), (r1, h1, q), (r1, h1, p))])


def smooth(points, steps=3):
    """A curve through the points (Catmull-Rom)."""
    p = [Vector(q) for q in points]
    p = [p[0] * 2 - p[1], *p, p[-1] * 2 - p[-2]]
    line = []
    for a, c, e, f in zip(p, p[1:], p[2:], p[3:]):
        for k in range(steps):
            t = k / steps
            line.append(0.5 * (2 * c + (e - a) * t + (2 * a - 5 * c + 4 * e - f) * t * t + (3 * c - a - 3 * e + f) * t ** 3))
    return [*line, p[-2]]


def thicken(radii, steps):
    """Radii for the points smooth() puts between those given."""
    pairs = [r if isinstance(r, tuple) else (r, r) for r in radii]
    line = [tuple(p + (q - p) * k / steps for p, q in zip(a, c)) for a, c in zip(pairs, pairs[1:]) for k in range(steps)]
    return [*line, pairs[-1]]


def curl(x, z, r, start, turns, steps=10, y=0.0):
    """A spiral in the x-z plane from the rim (angle start, degrees) into the middle."""
    return [(x + r * (1 - 0.85 * k / steps) * math.cos(math.radians(start + 360 * turns * k / steps)), y,
             z + r * (1 - 0.85 * k / steps) * math.sin(math.radians(start + 360 * turns * k / steps))) for k in range(steps + 1)]


SEAMS = (0.08, 0.225, 0.367, 0.505, 0.65, 0.79, 0.933)  # between the boards of pron_old_boards


def one_board(k):
    """The share of the picture across one of its boards."""
    k %= len(SEAMS) - 1
    return SEAMS[k] + 0.014, SEAMS[k + 1] - 0.014


def batten(b, mat, p, q, width, out=0.05, ends=True):
    """A flat strip from p to q (x, z) on the wall y = 0."""
    p, q = Vector((p[0], 0, p[1])), Vector((q[0], 0, q[1]))
    along = (q - p).normalized()
    across = Vector((-along.z, 0, along.x)) * width / 2
    size, front = builder.MATERIALS.get(mat, (1, 1))[0], Vector((0, -out, 0))
    long, wide = (q - p).length / size, width / size
    shift = (p.x * 0.37 + p.z * 0.61) % 1
    a, c, e, f = p - across, q - across, q + across, p + across
    u0, u1 = one_board(int(shift * 97)) if mat == "pron_old_boards" else (shift, shift + wide)
    b.face(mat, [a + front, c + front, e + front, f + front], [(u0, shift), (u0, shift + long), (u1, shift + long), (u1, shift)])
    for i, (s, t) in enumerate([(a, c), (c, e), (e, f), (f, a)]):
        if ends or i % 2 == 0:
            b.face(mat, [s, t, t + front, s + front])


def plate(b, mat, outline, w, h, thick=0.08, edge="timber", back=None):
    """A flat thing w by h cut from a picture; its front at y = -thick / 2, its lower left corner at the origin.

    outline: shares of the picture from its upper left. back: another material; the same picture by default.
    """
    if sum(ax * cy - cx * ay for (ax, ay), (cx, cy) in zip(outline, outline[1:] + outline[:1])) > 0:
        outline = outline[::-1]
    t = thick / 2
    front = [(u * w, -t, (1 - v) * h) for u, v in outline]
    uvs = [(u, 1 - v) for u, v in outline]
    b.face(mat, front, uvs)
    behind = [(x, t, z) for x, _, z in reversed(front)]
    b.face(back or mat, behind, None if back else uvs[::-1])
    for p, q in zip(front, front[1:] + front[:1]):
        b.face(edge, [p, (p[0], t, p[2]), (q[0], t, q[2]), q])


WHOLE = [(0, 0), (0, 1), (1, 1), (1, 0)]


def tapered(b, mat, low, z0, high, z1, top=True):
    """A block between two level rectangles (x0, y0, x1, y1)."""
    def corners(r, z):
        return [(r[0], r[1], z), (r[2], r[1], z), (r[2], r[3], z), (r[0], r[3], z)]
    p, q = corners(low, z0), corners(high, z1)
    for i in range(4):
        j = (i + 1) % 4
        b.face(mat, [p[i], p[j], q[j], q[i]])
    if top:
        b.face(mat, q)


def mottled(rng, color, spread=0.15):
    """The tint that turns a plain material into this colour, a little different each time."""
    k = rng.uniform(1 - spread, 1 + spread) / 0.8
    return tuple(min(1.0, c * k * rng.uniform(0.94, 1.06)) for c in color)


# --- lamps and banners ------------------------------------------------------

def hanging(b, mat, x, z, w, h, tail, depth=0.10):
    """A banner from (x, z) down; tail: the height (share from the top) at which its point begins. Seen from both sides."""
    with b.moving("cloth", (x + w / 2, 0, z), (0, 1, 0), 1, ((0.10, h),)):
        loose(b, mat, x, z, w, h, tail, depth)


def loose(b, mat, x, z, w, h, tail, depth):
    cols, rows = 8, 7
    at = {}
    for i in range(cols + 1):
        u = i / cols
        end = tail + (0.988 - tail) * (1 - abs(2 * u - 1))
        for j in range(rows + 1):
            v = end * j / rows
            sway = depth * v * math.sin(u * 9 + v * 4 + x) * 0.5 + 0.03 * math.sin(u * 16 + x)
            at[i, j] = ((x + u * w, sway, z - v * h), (u, 1 - v))
    for i in range(cols):
        for j in range(rows):
            four = [at[i, j + 1], at[i + 1, j + 1], at[i + 1, j], at[i, j]]
            b.face(mat, [p for p, _ in four], [q for _, q in four])
            b.face(mat, [(p[0], p[1] + 0.02, p[2]) for p, _ in reversed(four)], [q for _, q in reversed(four)])
    low = [at[i, rows][0] for i in range(cols + 1)]
    b.tint = (0.8, 0.75, 0.6)
    tube(b, "gold", [(p[0], p[1] + 0.01, p[2]) for p in low], 0.035, 4)
    ball(b, "gold", (low[cols // 2][0], low[cols // 2][1], low[cols // 2][2] - 0.05), 0.08)
    b.tint = 1.0


def lantern(b, x, y, z, high, r0, r1, sides, roof, frame):
    """Glass that widens upwards between iron bars, under a little roof with a ball; it burns at night."""
    low, top = ring(sides, r0 * 1.2, None, x, y), ring(sides, r1 * 1.2, None, x, y)
    z1 = z + high
    drum(b, frame, sides, [(r0 * 1.0, z - 0.06), (r0 * 1.38, z), (r0 * 1.38, z + 0.07)], x, y)
    for i in range(sides):
        j = (i + 1) % sides
        b.quad("lattice_pron_lamp", (*low[i], z + 0.06), (*low[j], z + 0.06), (*top[j], z1), (*top[i], z1))
        tube(b, frame, [(*low[i], z), (*top[i], z1)], 0.045, 4, caps=False)
    b.box("flame", (x - 0.07, y - 0.07, z + 0.1), (x + 0.07, y + 0.07, z + high * 0.55))
    drum(b, frame, sides, [(r1 * 1.1, z1 - 0.05), (r1 * 1.5, z1), (r1 * 1.5, z1 + 0.08)], x, y)
    peak = z1 + 0.08 + r1 * 0.75
    slope = [(r1 * 1.44, z1 + 0.08), (r1 * 0.75, z1 + 0.08 + r1 * 0.42), (0.05, peak)]
    if roof == frame:
        drum(b, roof, sides, slope, x, y)
    else:  # its picture is the roof seen from above
        for (q0, h0), (q1, h1) in zip(slope, slope[1:]):
            low, top = ring(sides, q0), ring(sides, q1)
            for i in range(sides):
                four = [(*low[i], h0), (*low[(i + 1) % sides], h0), (*top[(i + 1) % sides], h1), (*top[i], h1)]
                b.face(roof, [(x + p, y + q, h) for p, q, h in four], [(0.5 + p / slope[0][0] * 0.69, 0.5 + q / slope[0][0] * 0.69) for p, q, _ in four])
    for p in ring(sides, 1):
        tube(b, frame, [(x + p[0] * q, y + p[1] * q, h) for q, h in ((r1 * 1.5, z1 + 0.08), (r1 * 0.78, z1 + 0.1 + r1 * 0.42), (0.04, peak + 0.02))], 0.035, 3)
    b.lathe(frame, [(0.03, peak - 0.05), (0.10, peak + 0.06), (0.06, peak + 0.16), (0, peak + 0.2)], 6, x, y, False)


@stands_for("휘장가로등")
def banner_lamp(b):
    """A lamp on a brick pedestal with the green and the blue eagle banner."""
    frame = (0.80, 0.74, 0.56)
    b.tint = 1.0
    for angle in range(0, 360, 90):
        with facing(b, angle, out=0.76):
            b.quad("pron_lamp_brick", (-0.64, 0, 0.96), (0.64, 0, 0.96), (0.64, 0, 2.97), (-0.64, 0, 2.97))
            b.quad("pron_lamp_brick", (-0.64, 0, 0.2), (0.64, 0, 0.2), (0.64, 0, 0.74), (-0.64, 0, 0.74), v=(0.0, 0.26))
    b.tint = frame
    b.box("carved", (-0.9, -0.9, -0.4), (0.9, 0.9, 0.22))
    for x in (-1, 1):
        for y in (-1, 1):
            b.box("carved", (min(x * 0.9, x * 0.62), min(y * 0.9, y * 0.62), 0.22), (max(x * 0.9, x * 0.62), max(y * 0.9, y * 0.62), 3.1), top=False)
    b.box("carved", (-0.87, -0.87, 0.72), (0.87, 0.87, 0.98), bottom=True)
    b.box("carved", (-0.87, -0.87, 2.95), (0.87, 0.87, 3.16), bottom=True)
    tapered(b, "carved", (-0.87, -0.87, 0.87, 0.87), 3.12, (-0.98, -0.98, 0.98, 0.98), 3.24, top=False)
    b.box("carved", (-0.98, -0.98, 3.24), (0.98, 0.98, 3.36))
    b.box("carved", (-0.66, -0.66, 3.36), (0.66, 0.66, 3.44))
    b.tint = 1.0
    profile = [(0.56, 3.44), (0.50, 3.62), (0.30, 3.95), (0.17, 4.35), (0.13, 4.65)]  # the gilded foot
    for angle in range(0, 360, 90):
        with facing(b, angle):
            for (r0, z0), (r1, z1) in zip(profile, profile[1:]):
                v0, v1 = (z0 - 3.44) / 1.21, (z1 - 3.44) / 1.21
                b.face("pron_lamp_foot", [(-r0, -r0, z0), (r0, -r0, z0), (r1, -r1, z1), (-r1, -r1, z1)],
                       [(0.5 - r0 * 0.85, v0), (0.5 + r0 * 0.85, v0), (0.5 + r1 * 0.85, v1), (0.5 - r1 * 0.85, v1)])
            tube(b, "gold", [(r, -r, z) for r, z in profile], 0.045, 4)
    b.tint = (1.0, 0.95, 0.92)
    b.lathe("pron_lamp_pole", [(0.15, 4.55), (0.19, 4.68), (0.11, 4.8), (0.10, 6.4), (0.15, 6.46), (0.10, 6.55), (0.095, 8.0), (0.14, 8.06),
                       (0.095, 8.14), (0.09, 9.05), (0.17, 9.15), (0.17, 9.45), (0.10, 9.55), (0.20, 9.72)], 8)
    tube(b, "pron_lamp_pole", [(-2.75, 0, 9.3), (2.75, 0, 9.3)], 0.09, 6, (0, 1, 0))
    b.tint = (0.9, 0.85, 0.7)
    for s in (-1, 1):
        for x in (2.2, 0.8):
            tube(b, "gold", [(s * x - 0.05, 0, 9.3), (s * x + 0.05, 0, 9.3)], 0.12, 6, (0, 1, 0))
        tube(b, "gold", [(s * 2.72, 0, 9.3), (s * 2.80, 0, 9.3), (s * 2.92, 0, 9.3)], [0.08, 0.13, 0.02], 6, (0, 1, 0))
        for x in (0.95, 1.8, 2.6):
            b.box("gold", (s * x - 0.035, -0.11, 9.14), (s * x + 0.035, 0.11, 9.42), bottom=True)
    b.tint = 1.0
    hanging(b, "pron_flag_green", -2.8, 9.2, 2.0, 4.75, 0.757)
    hanging(b, "pron_flag_blue", 0.8, 9.2, 2.0, 4.75, 0.757)
    lantern(b, 0, 0, 9.72, 1.5, 0.34, 0.56, 4, "pron_lamp_roof", "iron")


@stands_for("가로등01", symmetric=True)
def street_lamp(b):
    """Three lanterns on a teal cast-iron post."""
    iron = "pron_teal_iron"
    b.lathe(iron, [(0.34, -0.2), (0.34, 0.12), (0.30, 0.18), (0.24, 0.5), (0.27, 0.58), (0.27, 0.66), (0.18, 0.74), (0.15, 0.95), (0.18, 1.0),
                   (0.18, 1.06), (0.125, 1.14), (0.10, 4.9), (0.15, 4.96), (0.15, 5.04), (0.11, 5.1), (0.16, 5.35), (0.16, 5.6), (0.10, 5.75),
                   (0.10, 6.25), (0.17, 6.35), (0.10, 6.45), (0.17, 6.62)], 8)
    for k in range(4):  # leaves round the foot
        with b.within(turn(45 + 90 * k)):
            tube(b, iron, [(0, -0.27, 0.2), (0, -0.24, 0.5), (0, -0.16, 0.75), (0, -0.2, 0.86)], [0.07, 0.05, 0.035, 0.01], 4)
    arm = smooth([(0.06, 0, 5.70), (0.10, 0, 6.02), (0.24, 0, 6.09), (0.38, 0, 5.90), (0.50, 0, 5.52), (0.68, 0, 5.24), (0.95, 0, 5.08), (1.22, 0, 5.14),
                  (1.38, 0, 5.34), (1.40, 0, 5.50)], 2)
    for s in (-1, 1):
        def at(points):
            return [(s * x, y, z) for x, y, z in points]
        tube(b, iron, at(arm), 0.055, 5)
        for x, z, r, begin, turns in ((1.13, 5.28, 0.13, 250, 1.4), (0.86, 5.33, 0.10, 280, -1.3), (0.42, 5.40, 0.13, 20, -1.4), (0.27, 5.64, 0.08, 60, -1.2),
                                      (1.46, 5.20, 0.07, 200, 1.2)):
            tube(b, iron, at(curl(x, z, r, begin, turns, 9)), [0.028] * 6 + [0.022] * 4, 3)
        lantern(b, s * 1.4, 0, 5.56, 0.98, 0.19, 0.31, 6, iron, iron)
        for q in (-1, 1):  # the scrolled crown
            tube(b, iron, [(s * 1.4 + q * x, 0, z) for x, z in ((0.05, 7.08), (0.13, 6.95), (0.07, 6.86), (0.24, 6.78), (0.50, 6.52), (0.60, 6.42), (0.62, 6.52), (0.55, 6.53))],
                 0.025, 3)
    lantern(b, 0, 0, 6.66, 0.98, 0.19, 0.31, 6, iron, iron)


@stands_for("휘장", symmetric=True)
def banner(b):
    """The large eagle banner on its gilded rod."""
    hanging(b, "pron_banner", -1.2, 4.82, 2.4, 4.8, 0.765, 0.12)
    b.tint = (0.85, 0.8, 0.65)
    tube(b, "gold", [(-1.35, 0.01, 4.82), (1.35, 0.01, 4.82)], 0.06, 6, (0, 1, 0))
    for s in (-1, 1):
        ball(b, "gold", (s * 1.38, 0.01, 4.82), 0.10)
    b.tint = 1.0


# --- doors ------------------------------------------------------------------

def leaf(b, w, outline, planks, tones, thick=0.14):
    """The boards of a door w wide, seen from both sides. outline: (x, z) of its upper edge from left to right."""
    def top(x):
        for (p, ph), (q, qh) in zip(outline, outline[1:]):
            if x <= q + 1e-6:
                return ph + (qh - ph) * (x - p) / max(q - p, 1e-6)
        return outline[-1][1]
    rng = random.Random(planks)
    edges = [-w / 2 + w * (i + (rng.uniform(-0.12, 0.12) if 0 < i < planks else 0)) / planks for i in range(planks + 1)]
    t = thick / 2
    b.box("dark", (-w / 2 + 0.02, -t * 0.5, 0), (w / 2 - 0.02, t * 0.5, min(outline[0][1], outline[-1][1]) - 0.02))
    for a, c in zip(edges, edges[1:]):
        tone = rng.uniform(0.75, 1.0)
        b.tint = tuple(tone * k for k in tones)
        a, c = a + 0.015, c - 0.015
        (u0, u1), y = one_board(rng.randrange(6)), t * rng.uniform(0.85, 1.0)
        path = [(a, top(a)), *[(x, z) for x, z in outline if a < x < c], (c, top(c))]
        for s in (-1, 1):
            shape = [(a, s * y, 0.02), (c, s * y, 0.02), *[(x, s * y, z) for x, z in reversed(path)]]
            uv = [(u0 + (u1 - u0) * (x - a) / (c - a), z / 2 + u0) for x, _, z in shape]
            b.face("pron_old_boards", shape if s < 0 else shape[::-1], uv if s < 0 else uv[::-1])
        thin = [(u0, 0), (u0 + 0.04, 0), (u0 + 0.04, 1), (u0, 1)]
        b.face("pron_old_boards", [(a, y, 0.02), (a, -y, 0.02), (a, -y, path[0][1]), (a, y, path[0][1])], thin)
        b.face("pron_old_boards", [(c, -y, 0.02), (c, y, 0.02), (c, y, path[-1][1]), (c, -y, path[-1][1])], thin)
        for (p, ph), (q, qh) in zip(path, path[1:]):
            b.face("pron_old_boards", [(p, -y, ph), (q, -y, qh), (q, y, qh), (p, y, ph)], thin)
    b.tint = 1.0


def both_sides(b, draw, out):
    """draw(side) on the front and, turned round, on the back; side is 1 or -1 to mirror x with."""
    for side, angle in ((1, 0), (-1, 180)):
        with facing(b, angle, out=out):
            draw(side)


def handle(b, x, z, mat, side):
    """A latch on its plate."""
    b.box("iron", (x - 0.09, -0.03, z - 0.16), (x + 0.09, 0.02, z + 0.16), bottom=True)
    tube(b, mat, [(x, 0, z), (x, -0.13, z), (x + side * 0.26, -0.14, z - 0.02)], 0.035, 5)


@stands_for("문01")
def door_round(b):
    """Round-headed, in a pale frame, with a fan window; it looks east and west."""
    arch = [(-1.3, 3.55), (-1.12, 3.92), (-0.72, 4.24), (-0.25, 4.39), (0.25, 4.39), (0.72, 4.24), (1.12, 3.92), (1.3, 3.55)]
    pale = (0.95, 0.72, 0.58)
    with b.within(turn(90) @ Matrix.Diagonal((1, 0.34, 1, 1))):  # thin: units walk close by
        leaf(b, 2.5, [(x * 0.95, z - 0.04) for x, z in arch], 7, (1.0, 0.95, 0.82))

        def face(s):
            b.tint = pale
            line = [(-1.22, 0), *[(x * 0.94, z - 0.05) for x, z in arch], (1.22, 0)]
            for p, q in zip(line, line[1:]):
                batten(b, "white_wood", p, q, 0.17, 0.07)
            batten(b, "white_wood", (-1.2, 0.09), (1.2, 0.09), 0.17, 0.065)
            fan = [(0.84 * math.cos(math.pi * k / 8), 3.05 + 0.78 * math.sin(math.pi * k / 8)) for k in range(9)]
            b.tint = 1.0
            b.face("lattice_dark", [(x, -0.012, z) for x, z in fan], [(x, z) for x, z in fan])
            b.tint = pale
            for p, q in zip(fan, fan[1:]):
                batten(b, "white_wood", p, q, 0.12, 0.06)
            for k in (2, 4, 6):
                batten(b, "white_wood", (0, 3.05), fan[k], 0.07, 0.045, ends=False)
            batten(b, "white_wood", (-0.95, 3.0), (0.95, 3.0), 0.16, 0.08)
            b.tint = (1.0, 0.95, 0.82)
            for z in (1.94, 1.7):
                batten(b, "pron_old_boards", (-1.13, z), (1.13, z), 0.2, 0.05)
            b.tint = 1.0
            handle(b, -s * 0.98, 1.86, "gold", s)
            for z in (0.75, 2.6):
                batten(b, "iron", (s * 1.15, z), (s * 0.45, z), 0.09, 0.03)
        both_sides(b, face, 0.07)


@stands_for("문02")
def door_pointed(b):
    """Heavy boards with a pointed head, two double rails and a brass latch."""
    head = [(-1.5, 3.95), (-1.25, 4.42), (-0.75, 4.95), (0, 5.36), (0.75, 4.95), (1.25, 4.42), (1.5, 3.95)]
    with b.within(turn(90) @ Matrix.Diagonal((1, 0.55, 1, 1))):
        leaf(b, 3.0, head, 8, (1.0, 0.92, 0.70), 0.16)

        def face(s):
            b.tint = (1.0, 0.90, 0.66)
            for z in (3.45, 3.12, 1.3, 0.97):
                batten(b, "pron_old_boards", (-1.5, z), (1.5, z), 0.25, 0.07)
            b.tint = 1.0
            for z in (3.28, 1.13):
                for x in (-1.2, -0.4, 0.4, 1.2):
                    b.box("iron", (x - 0.045, -0.095, z - 0.045), (x + 0.045, 0, z + 0.045), bottom=True)
            batten(b, "timber", (-s * 1.45, 2.2), (-s * 0.85, 2.2), 0.6, 0.04)
            handle(b, -s * 1.2, 2.25, "gold", s)
        both_sides(b, face, 0.08)


@stands_for("문03")
def door_diamond(b):
    """A plain door with a green diamond pane."""
    rail = (1.0, 0.82, 0.56)

    def face(s):
        b.tint = rail
        for z, high in ((2.41, 0.16), (0.08, 0.16), (1.02, 0.12), (0.90, 0.12)):
            batten(b, "pron_old_boards", (-0.93, z), (0.93, z), high, 0.05)
        for x in (-0.87, 0.87):
            batten(b, "pron_old_boards", (x, 0.16), (x, 0.84), 0.10, 0.04)
            batten(b, "pron_old_boards", (x, 1.08), (x, 2.33), 0.10, 0.04)
        diamond = [(0, 1.27), (0.44, 1.65), (0, 2.03), (-0.44, 1.65)]
        b.tint = 1.0
        b.face("lattice_green", [(x, -0.02, z) for x, z in diamond], [(x * 1.4, z * 1.4) for x, z in diamond])
        b.tint = rail
        for p, q in zip(diamond, diamond[1:] + diamond[:1]):
            batten(b, "pron_old_boards", p, q, 0.10, 0.07)
        b.tint = 1.0
        x = -s * 0.76
        b.box("iron", (x - 0.06, -0.07, 0.86), (x + 0.06, 0, 1.06), bottom=True)
        tube(b, "steel", [(x + 0.08 * math.cos(k * math.pi / 4), -0.09, 0.93 + 0.09 * math.sin(k * math.pi / 4)) for k in range(9)], 0.018, 3, caps=False)
    with b.within(Matrix.Translation((0, 0.03, 0)) @ Matrix.Diagonal((1, 0.35, 1, 1))):  # thin: units walk close in front
        leaf(b, 1.86, [(-0.93, 2.48), (0.93, 2.48)], 7, (0.82, 0.74, 0.64), 0.12)
        both_sides(b, face, 0.06)


# --- the fountain -------------------------------------------------------------

def sculpt(b, mat, draw, voxel, triangles, tint):
    """Melts what draw(builder) makes into one skin, as if cast; tint(normal) colours it."""
    rough = builder.Builder()
    draw(rough)
    points, polygons = [], []
    for _, corners, _, _ in rough.faces:
        polygons.append(list(range(len(points), len(points) + len(corners))))
        points += [p[:] for p in corners]
    mesh = bpy.data.meshes.new("rough")
    mesh.from_pydata(points, [], polygons)
    obj = bpy.data.objects.new("rough", mesh)
    bpy.context.scene.collection.objects.link(obj)
    obj.modifiers.new("weld", "WELD").merge_threshold = 0.0005
    cast = obj.modifiers.new("cast", "REMESH")
    cast.mode, cast.voxel_size = "VOXEL", voxel
    polish = obj.modifiers.new("polish", "SMOOTH")
    polish.factor, polish.iterations = 0.5, 4

    def evaluated():
        return obj.evaluated_get(bpy.context.evaluated_depsgraph_get())
    made = evaluated().to_mesh()
    made.calc_loop_triangles()
    count = len(made.loop_triangles)
    obj.modifiers.new("thin", "DECIMATE").ratio = min(1, triangles / max(count, 1))
    made = evaluated().to_mesh()
    for polygon in made.polygons:
        b.tint = tint(polygon.normal)
        b.face(mat, [made.vertices[i].co.copy() for i in polygon.vertices])
    b.tint = 1.0
    bpy.data.objects.remove(obj)
    bpy.data.meshes.remove(mesh)


def limb(b, points, radii, n=10):
    tube(b, "dark", smooth(points, 3), thicken(radii, 3), n)


def horse(b):
    """Cantering south, its weight on the hind legs. The first radius is across its body."""
    limb(b, [(0, 0.60, 2.08), (0, 0.48, 2.06), (0, 0.25, 2.04), (0, -0.05, 2.05), (0, -0.35, 2.07), (0, -0.58, 2.12), (0, -0.68, 2.16)],
         [(0.06, 0.08), (0.155, 0.19), (0.18, 0.205), (0.17, 0.17), (0.17, 0.19), (0.14, 0.20), (0.07, 0.10)], 14)
    limb(b, [(0, -0.46, 2.18), (0, -0.60, 2.36), (0, -0.72, 2.54), (0, -0.80, 2.66)], [(0.11, 0.20), (0.085, 0.155), (0.07, 0.115), (0.06, 0.085)], 12)
    limb(b, [(0, -0.76, 2.69), (0, -0.83, 2.63), (0, -0.90, 2.50), (0, -0.95, 2.38), (0, -0.965, 2.30)],
         [(0.045, 0.06), (0.068, 0.09), (0.055, 0.07), (0.042, 0.048), (0.036, 0.034)])
    for s in (-1, 1):
        tube(b, "dark", [(s * 0.035, -0.78, 2.70), (s * 0.05, -0.80, 2.76), (s * 0.048, -0.81, 2.82)], [(0.026, 0.018), (0.022, 0.014), 0.004], 6)
        limb(b, [(s * 0.10, 0.42, 2.02), (s * 0.13, 0.32, 1.85), (s * 0.125, 0.44, 1.66), (s * 0.12, 0.63, 1.47), (s * 0.12, 0.68, 1.28), (s * 0.12, 0.70, 1.12),
                 (s * 0.12, 0.665, 1.055)],
             [(0.09, 0.17), (0.085, 0.13), (0.06, 0.08), (0.04, 0.05), (0.032, 0.036), (0.034, 0.036), (0.045, 0.052)])
        knee, low = (-0.87, 0.0) if s > 0 else (-0.80, 0.06)
        limb(b, [(s * 0.10, -0.48, 2.06), (s * 0.115, -0.60, 1.94), (s * 0.11, knee, 1.95 - low), (s * 0.105, knee + 0.05, 1.76 - low),
                 (s * 0.105, knee + 0.13, 1.58 - low), (s * 0.105, knee + 0.12, 1.50 - low)],
             [(0.07, 0.13), (0.062, 0.085), (0.045, 0.048), (0.032, 0.034), (0.032, 0.034), (0.042, 0.048)])
        # saddle cloth and reins
        limb(b, [(s * 0.10, -0.13, 2.235), (s * 0.172, -0.13, 2.13), (s * 0.186, -0.13, 2.02), (s * 0.170, -0.13, 1.92)],
             [(0.018, 0.25), (0.018, 0.26), (0.018, 0.265), (0.018, 0.26)], 8)
        limb(b, [(s * 0.05, -0.95, 2.38), (s * 0.11, -0.70, 2.36), (s * 0.10, -0.40, 2.40), (s * 0.16, -0.28, 2.42)], [0.011] * 4, 5)
    for k in range(5):  # tail and mane in strands
        w = (k - 2) * 0.028
        limb(b, [(w * 0.5, 0.55, 2.17), (w, 0.68, 2.12), (w * 1.3, 0.76, 1.90 + 0.02 * k), (w * 1.5, 0.82, 1.68), (w * 0.8, 0.92, 1.47 + 0.03 * (k % 2))],
             [0.028, 0.038, 0.036, 0.030, 0.006], 6)
    for k in range(9):
        y, z = -0.36 - 0.045 * k, 2.40 + 0.041 * k
        limb(b, [(0, y, z), (0.07, y + 0.05, z - 0.03), (0.095, y + 0.04, z - 0.14)], [0.024, 0.026, 0.006], 6)
    tube(b, "dark", [(0.052 * math.cos(k * math.pi / 6), -0.935, 2.40 + 0.055 * math.sin(k * math.pi / 6)) for k in range(13)], 0.011, 5)


def rider(b):
    """A knight with a winged helmet."""
    limb(b, [(0, -0.08, 2.20), (0, -0.09, 2.31), (0, -0.10, 2.42), (0, -0.115, 2.57), (0, -0.10, 2.70), (0, -0.10, 2.765)],
         [(0.12, 0.11), (0.115, 0.10), (0.088, 0.075), (0.135, 0.105), (0.135, 0.08), (0.05, 0.05)], 14)
    limb(b, [(0, -0.10, 2.74), (0, -0.115, 2.82)], [(0.042, 0.045), (0.04, 0.045)])
    limb(b, [(0, -0.12, 2.79), (0, -0.135, 2.84), (0, -0.125, 2.91), (0, -0.115, 2.97)], [(0.035, 0.04), (0.052, 0.062), (0.06, 0.072), (0.03, 0.04)])
    tube(b, "dark", [(0, -0.185, 2.875), (0, -0.215, 2.865), (0, -0.19, 2.85)], [0.008, 0.012, 0.006], 5)
    limb(b, [(0, -0.26, 2.91), (0, -0.16, 2.965), (0, -0.05, 2.975), (0, 0.02, 2.93)], [(0.012, 0.008), (0.066, 0.032), (0.066, 0.038), (0.03, 0.03)])  # brim
    limb(b, [(0, -0.20, 2.97), (0, -0.08, 3.06), (0, 0.06, 3.07), (0, 0.20, 3.02)], [0.015, (0.014, 0.034), (0.012, 0.026), 0.003], 6)
    limb(b, [(0, 0.0, 2.36), (0.0, -0.10, 2.365)], [(0.10, 0.02), (0.112, 0.022)], 8)
    for s in (-1, 1):
        limb(b, [(s * 0.03, -0.17, 2.97), (s * 0.055, -0.05, 3.03), (s * 0.06, 0.06, 3.01), (s * 0.055, 0.16, 3.0)], [0.02, (0.014, 0.034), (0.011, 0.026), 0.003], 6)
        limb(b, [(s * 0.05, -0.12, 2.94), (s * 0.075, 0.0, 2.97), (s * 0.075, 0.12, 2.90)], [0.014, (0.010, 0.026), 0.003], 6)
        ball(b, "dark", (s * 0.165, -0.10, 2.70), (0.062, 0.07, 0.065), 10, 8)
        limb(b, [(s * 0.18, -0.10, 2.70), (s * 0.215, -0.06, 2.56), (s * 0.225, -0.05, 2.46), (s * 0.20, -0.16, 2.42), (s * 0.165, -0.27, 2.41)],
             [0.045, 0.047, 0.036, 0.037, 0.026])
        ball(b, "dark", (s * 0.16, -0.30, 2.41), (0.035, 0.045, 0.035), 8, 6)
        limb(b, [(s * 0.08, -0.06, 2.27), (s * 0.17, -0.17, 2.24), (s * 0.215, -0.28, 2.19), (s * 0.215, -0.24, 2.02), (s * 0.21, -0.22, 1.84), (s * 0.21, -0.235, 1.76)],
             [0.09, 0.08, 0.06, 0.05, 0.036, 0.034])
        limb(b, [(s * 0.21, -0.20, 1.745), (s * 0.215, -0.28, 1.735), (s * 0.22, -0.35, 1.72)], [0.03, 0.032, 0.012])
        ball(b, "dark", (s * 0.22, -0.31, 2.18), (0.05, 0.05, 0.06), 8, 6)  # knee plate
        for z in (1.90, 2.02):
            limb(b, [(s * 0.212 - 0.056, -0.23, z), (s * 0.212, -0.29, z + 0.01), (s * 0.212 + 0.056, -0.23, z)], [0.012] * 3, 5)
        for k in range(3):  # tassets
            limb(b, [(s * (0.05 + 0.04 * k), -0.18 + 0.05 * k, 2.32), (s * (0.07 + 0.055 * k), -0.215 + 0.05 * k, 2.22)], [(0.03, 0.02), (0.032, 0.012)], 6)


@stands_for("분수대")
def fountain(b):
    """An octagonal basin with eight carved piers and a bronze knight on the bowl in its middle."""
    grey, pale = (0.80, 0.86, 0.82), (1.0, 1.0, 0.96)
    b.tint = grey
    drum(b, "pron_fount_stone", 8, [(1.98, -0.3), (1.98, 0.07), (1.92, 0.10), (1.92, 0.46), (1.96, 0.49), (2.02, 0.50), (2.02, 0.585), (2.0, 0.60)], start=0, cap=False)
    outer, inner = ring(8, 2.0, 0), ring(8, 1.72, 0)
    for i in range(8):
        j = (i + 1) % 8
        a, c, e, f = Vector(outer[i]), Vector(outer[j]), Vector(inner[j]), Vector(inner[i])
        for k in range(3):  # coping stones
            four = [a.lerp(c, k / 3), a.lerp(c, (k + 1) / 3), f.lerp(e, (k + 1) / 3), f.lerp(e, k / 3)]
            middle = sum(four, Vector((0, 0))) / 4
            four = [middle + (v - middle) * 0.985 for v in four]
            tone = 0.82 + 0.16 * ((i * 3 + k * 5) % 4) / 3
            b.tint = tuple(tone * t for t in pale)
            b.face("pron_fount_stone", [(*v, 0.612) for v in four])
            for v, w in zip(four, four[1:] + four[:1]):
                b.face("pron_fount_stone", [(*v, 0.59), (*w, 0.59), (*w, 0.612), (*v, 0.612)])
        b.tint = (0.4, 0.5, 0.45)
        b.face("pron_fount_stone", [(*v, 0.597) for v in (a, c, e, f)])
        b.tint = tuple(0.7 * t for t in grey)
        b.face("pron_fount_stone", [(*e, 0.3), (*f, 0.3), (*f, 0.60), (*e, 0.60)])
        with facing(b, 112.5 + 45 * i, out=1.92 * math.cos(math.pi / 8)):
            b.tint = 1.0
            b.quad("pron_fount_relief", (-0.50, -0.012, 0.11), (0.50, -0.012, 0.11), (0.50, -0.012, 0.45), (-0.50, -0.012, 0.45))
            b.tint = grey
            for x in (-0.52, 0.52):
                batten(b, "pron_fount_stone", (x, 0.10), (x, 0.46), 0.05, 0.03)
        with facing(b, 90 + 45 * i):
            b.tint = grey
            b.box("pron_fount_stone", (-0.24, -2.32, -0.3), (0.24, -1.74, 0.06))
            tapered(b, "pron_fount_stone", (-0.21, -2.26, 0.21, -1.78), 0.06, (-0.19, -2.10, 0.19, -1.78), 0.70, top=False)
            b.tint = pale
            tapered(b, "pron_fount_stone", (-0.19, -2.10, 0.19, -1.78), 0.69, (-0.23, -2.15, 0.23, -1.74), 0.74, top=False)
            b.box("pron_fount_stone", (-0.23, -2.15, 0.74), (0.23, -1.74, 0.79), top=False)
            tapered(b, "pron_fount_stone", (-0.23, -2.15, 0.23, -1.74), 0.79, (-0.17, -2.09, 0.17, -1.80), 0.82)
            b.tint = 1.0
            b.quad("pron_fount_lion", (-0.185, -2.262, 0.09), (0.185, -2.262, 0.09), (0.165, -2.125, 0.68), (-0.165, -2.125, 0.68))
    b.tint = 1.0
    b.face("pron_water", [(*p, 0.5) for p in ring(8, 1.75, 0)])
    # the bowl: gadroons that swell out of a narrow foot
    profile = [(0.62, 0.30, 0), (0.60, 0.52, 0), (0.48, 0.58, 0), (0.46, 0.64, 0.3), (0.60, 0.72, 1), (0.80, 0.81, 1), (0.92, 0.89, 0.6), (0.95, 0.93, 0)]
    n, ribs = 96, 24

    def at(r, z, swell, j):
        r *= 1 - 0.075 * swell * (1 - abs(math.sin(math.pi * j * ribs / n))) ** 1.5
        return (r * math.cos(2 * math.pi * j / n), r * math.sin(2 * math.pi * j / n), z)
    for (r0, z0, k0), (r1, z1, k1) in zip(profile, profile[1:]):
        for i in range(n):
            b.tint = tuple((0.72 if k0 + k1 and i % 4 in (0, 3) else 0.95) * t for t in pale)
            b.face("pron_fount_stone", [at(r0, z0, k0, i), at(r0, z0, k0, i + 1), at(r1, z1, k1, i + 1), at(r1, z1, k1, i)])
    b.tint = pale
    drum(b, "pron_fount_stone", 8, [(0.97, 0.925), (1.02, 0.94), (1.02, 1.0), (1.0, 1.015), (0.89, 1.015), (0.88, 0.97)], start=0, cap=False)
    b.tint = 1.0
    b.face("pron_water", [(*p, 0.985) for p in ring(8, 0.9, 0)])
    b.tint = tuple(0.8 * t for t in grey)
    b.lathe("pron_fount_stone", [(0.30, 0.95), (0.27, 1.01), (0.17, 1.035)], 9, 0, 0.62)  # a rock under the hind feet
    b.tint = 1.0

    def aged(normal):
        """Worn bright on top, green and dull below."""
        k = 0.5 + 0.5 * normal.z
        return (0.36 + 0.46 * k, 0.40 + 0.36 * k, 0.40 + 0.22 * k)
    sculpt(b, "pron_statue", horse, 0.011, 13000, aged)
    sculpt(b, "pron_statue", rider, 0.0085, 13000, aged)
    b.tint = (0.70, 0.64, 0.54)
    butt, tip = Vector((0.16, -0.24, 2.36)), Vector((0.38, -1.80, 3.52))  # the lance
    path = [(0, 0.016), (0.07, 0.02), (0.10, 0.07), (0.13, 0.062), (0.20, 0.045), (0.6, 0.024), (1, 0.002)]
    tube(b, "pron_statue", [butt.lerp(tip, t) for t, _ in path], [r for _, r in path], 10)
    b.tint = 1.0


# --- market stalls --------------------------------------------------------------

def canopy(b, mat, a, c, e, f, drop, scallops, u=(0, 1), crease=0.73, notch=0.87, sag=0.07, per=4, rows=3, round_=0.6, under=0.45):
    """Cloth from the top edge f-e over the eave a-c and down in scallops; a to c runs left to right from outside.

    crease, notch: how far down the picture the eave and the gaps between the scallops are.
    """
    a, c, e, f = (Vector(p) for p in (a, c, e, f))
    out = (c - a).cross(Vector((0, 0, 1))).normalized()
    normal = (c - a).cross(f - a).normalized()
    cols = scallops * per
    grid = []
    for i in range(cols + 1):
        s, q = i / cols, (i % per) / per
        across = u[0] + (u[1] - u[0]) * s
        fold = 0.025 * math.sin(math.pi * q) + 0.02 * math.sin(i * 1.3)
        line = []
        for r in range(rows + 1):
            t = r / rows
            p = f.lerp(e, s).lerp(a.lerp(c, s), t)
            dip = sag * math.sin(math.pi * t) * (0.75 + 0.25 * math.sin(i * 0.7))
            line.append((p - normal * (dip - fold * t), (across, 1 - crease * t)))
        eave = line[-1][0]
        for v in (notch, notch + (1 - notch) * math.sin(math.pi * q) ** round_):
            k = (v - crease) / (1 - crease)
            line.append((eave + out * 0.05 * k * math.sin(i * 1.9) - Vector((0, 0, drop * k)), (across, 1 - v)))
        grid.append(line)
    for left, right in zip(grid, grid[1:]):
        for r in range(rows + 2):
            four = [left[r + 1], right[r + 1], right[r], left[r]]
            inward = (normal if r < rows else out) * 0.02
            b.tint = 1.0
            patch(b, mat, [p for p, _ in four], [q for _, q in four])
            b.tint = under
            patch(b, mat, [p - inward for p, _ in reversed(four)], [q for _, q in reversed(four)])
    b.tint = 1.0


def truss(b, x, half, eave, peak, mat, tie):
    """The open gable frame under the cloth, at x."""
    with b.within(turn(90, x)):
        for s in (-1, 1):
            b.beam(mat, (s * half, 0, eave), (0, 0, peak), 0.09, 0.13)
            b.beam(mat, (s * half * 0.13, 0, tie), (s * half * 0.30, 0, eave + (peak - eave) * 0.70), 0.06, 0.07)
            b.beam(mat, (s * half * 0.16, 0, tie), (s * half * 0.16, 0, eave + (peak - eave) * 0.82), 0.05, 0.05)
        b.beam(mat, (-half * 0.86, 0, tie), (half * 0.86, 0, tie), 0.09, 0.11)
        b.beam(mat, (0, 0, tie), (0, 0, peak), 0.08, 0.10)
        b.box("iron", (-0.13, -0.07, peak - 0.17), (0.13, 0.07, peak + 0.02), bottom=True)


def posts(b, x, y, z0, z1, mat, brace=None, r=0.075):
    """Four posts with iron shoes; brace: (from height, to y, to height) of the strut to the eaves."""
    for s in (-1, 1):
        for q in (-1, 1):
            b.box(mat, (s * x - r, q * y - r, z0), (s * x + r, q * y + r, z1), top=False)
            b.box("iron", (s * x - r - 0.04, q * y - r - 0.04, z0), (s * x + r + 0.04, q * y + r + 0.04, z0 + 0.16))
            if brace:
                b.beam(mat, (s * x, q * y, brace[0]), (s * x, q * brace[1], brace[2]), 0.07, 0.09)


def counter(b, w, d, h, draw):
    """The body of a stall: a board top that overhangs, posts at the corners; draw(width, side) adds to each face."""
    b.tint = (0.75, 0.7, 0.65)
    b.box("planks", (-w / 2 + 0.08, -d / 2 + 0.08, 0), (w / 2 - 0.08, d / 2 - 0.08, h - 0.1), top=False)
    b.tint = 1.0
    for s in (-1, 1):
        for q in (-1, 1):
            x, y = s * (w / 2 - 0.1), q * (d / 2 - 0.1)
            b.box("timber", (x - 0.1, y - 0.1, 0), (x + 0.1, y + 0.1, h - 0.1), top=False, grain="turn")
    for side, angle in enumerate((0, 90, 180, 270)):
        wide, out = (w, d / 2) if side % 2 == 0 else (d, w / 2)
        with facing(b, angle, out=out - 0.08):
            for z in (0.13, h - 0.27):
                batten(b, "timber", (-wide / 2 + 0.1, z), (wide / 2 - 0.1, z), 0.26, 0.06, ends=False)
            draw(wide, side)
    edge = 0.16  # the top: a frame, and boards inside it
    b.box("timber", (-w / 2 - 0.03, -d / 2 - 0.03, h - 0.12), (w / 2 + 0.03, d / 2 + 0.03, h - 0.02), bottom=True)
    b.tint = (0.8, 0.72, 0.66)
    b.box("planks", (-w / 2 + edge, -d / 2 + edge, h - 0.05), (w / 2 - edge, d / 2 - edge, h + 0.01))
    b.tint = 1.0


def crossed(b, wide, panels, z0, z1):
    """Panels with crossed braces."""
    step = (wide - 0.2) / panels
    for i in range(panels):
        a, c = -wide / 2 + 0.1 + i * step, -wide / 2 + 0.1 + (i + 1) * step
        if i:
            batten(b, "timber", (a, z0), (a, z1), 0.18, 0.055, ends=False)
        batten(b, "timber", (a + 0.1, z0), (c - 0.1, z1), 0.15, 0.035, ends=False)
        batten(b, "timber", (a + 0.1, z1), (c - 0.1, z0), 0.15, 0.045, ends=False)


def bin_box(b, x0, x1, y0, y1, front, back, bed=None, z=1.69):
    """An open box that slopes to the front; gives the function that finds a place on what is in it."""
    t, deep = 0.07, 0.10
    for x in (x0, x1 - t):
        for points in ([(x, y1, z), (x, y0, z), (x, y0, front), (x, y1, back)], [(x + t, y0, z), (x + t, y1, z), (x + t, y1, back), (x + t, y0, front)],
                       [(x, y0, front), (x + t, y0, front), (x + t, y1, back), (x, y1, back)]):
            b.face("timber", points)
    b.box("timber", (x0, y0, z), (x1, y0 + t, front))
    b.box("timber", (x0, y1 - t, z), (x1, y1, back))

    def at(u, v, lift=0.0):
        return (x0 + t + (x1 - x0 - 2 * t) * u, y0 + t + (y1 - y0 - 2 * t) * v, front - deep + (back - front) * v + lift)
    b.tint = 0.8 if bed else (0.5, 0.46, 0.4)
    b.quad(bed or "timber", at(0, 0), at(1, 0), at(1, 1), at(0, 1))
    b.tint = 1.0
    return at


def heap(b, at, across, along, color, radius, rng, squeeze=(1, 1, 0.9), mat="pron_paint", stalk=None, double=0.35):
    """Round fruit in staggered rows, with a few more lying on top."""
    for j in range(along):
        for i in range(across - j % 2):
            u = (i + 0.5 + 0.5 * (j % 2)) / across + rng.uniform(-0.02, 0.02)
            v = (j + 0.5) / along + rng.uniform(-0.02, 0.02)
            for lift in (0.35, 1.5) if rng.random() < double and 0 < j < along - 1 else (0.35,):
                p = at(u + (0.3 / across if lift > 1 else 0), v, radius * lift)
                r = radius * rng.uniform(0.9, 1.08)
                b.tint = mottled(rng, color)
                ball(b, mat, p, tuple(r * k for k in squeeze))
                if stalk:
                    b.tint = mottled(rng, stalk)
                    tube(b, "pron_matt", [(p[0], p[1], p[2] + r * 0.75), (p[0] + 0.02, p[1], p[2] + r * 1.25)], [0.012, 0.008], 3)
    b.tint = 1.0


def bananas(b, at, rng):
    """Hands of bananas, fanned over each other."""
    for j in range(6):
        for i in range(5):
            x, y, z = at(0.16 + 0.17 * i, 0.10 + 0.155 * j, 0.06 + 0.02 * (i % 2))
            lean = (i - 2) * 0.10
            b.tint = mottled(rng, (0.78, 0.50, 0.06), 0.1)
            tube(b, "pron_paint", [(x + lean * 0.4, y + 0.26, z + 0.13), (x + lean * 0.5, y + 0.18, z + 0.15), (x + lean * 0.9, y, z + 0.17),
                                   (x + lean * 1.7, y - 0.17, z + 0.08), (x + lean * 2.1, y - 0.25, z)], [0.018, 0.045, 0.062, 0.05, 0.012], 5)
    b.tint = 1.0


def crumpled(b, at, u, v, w, d, rng, color=(0.72, 0.68, 0.58)):
    """A sheet of paper or cloth under the goods; u, v its middle on the bed, w by d in cells."""
    x, y, z = at(u, v, 0.03)
    slope = (at(u, 1)[2] - at(u, 0)[2]) / (at(u, 1)[1] - at(u, 0)[1])
    n = 12
    rim = []
    for k in range(n):
        a = 2 * math.pi * (k + 0.5) / n
        r = rng.uniform(0.9, 1.05) / max(abs(math.cos(a)), abs(math.sin(a)))
        dx, dy = r * math.cos(a) * w / 2, r * math.sin(a) * d / 2
        rim.append((x + dx, y + dy, z + dy * slope + rng.uniform(0.0, 0.07)))
    b.tint = mottled(rng, color, 0.08)
    for p, q in zip(rim, rim[1:] + rim[:1]):
        b.face("pron_matt", [(x, y, z), p, q])
    b.tint = 1.0


def loaf(b, at, long, r, rng, angle=0.0, color=(0.46, 0.17, 0.035), cuts=3):
    """Bread with slashes across its crust; without cuts also a roll or a sausage."""
    with b.within(turn(angle, *at)):
        b.tint = mottled(rng, color)
        tube(b, "pron_matt" if cuts else "pron_paint",
             [(0, -long / 2, r * 0.5), (0, -long * 0.42, r * 0.8), (0, -long * 0.2, r), (0, long * 0.2, r), (0, long * 0.42, r * 0.8), (0, long / 2, r * 0.5)],
             [r * 0.25, r * 0.75, r, r, r * 0.75, r * 0.25], 6)
        b.tint = mottled(rng, (0.75, 0.50, 0.24))
        for k in range(cuts):
            y = long * ((k + 0.5) / cuts - 0.5) * 0.75
            side, top = r * 0.62, r * 2.03
            b.face("pron_matt", [(-side, y - 0.05, r * 1.8), (0, y - 0.01, top), (0, y + 0.05, top), (-side, y + 0.01, r * 1.8)])
            b.face("pron_matt", [(0, y - 0.01, top), (side, y + 0.03, r * 1.8), (side, y + 0.09, r * 1.8), (0, y + 0.05, top)])
    b.tint = 1.0


def fish(b, frame, long, rng, color=(0.36, 0.43, 0.48), fat=0.13):
    """A fish on its side in that frame, its head at -y."""
    with b.within(frame):
        b.tint = mottled(rng, color)
        r = long * fat
        tube(b, "pron_paint", [(0, -long / 2, r * 0.3), (0, -long * 0.38, r * 0.5), (0, -long * 0.12, r * 0.6), (0, long * 0.18, r * 0.5), (0, long * 0.36, r * 0.35)],
             [(r * 0.15, r * 0.1), (r * 0.75, r * 0.45), (r * 1.1, r * 0.55), (r * 0.7, r * 0.4), (r * 0.22, r * 0.2)])
        z = r * 0.35
        for fin in ([(0, long * 0.33, z), (r, long / 2, z), (0, long * 0.44, z)], [(0, long * 0.33, z), (0, long * 0.44, z), (-r, long / 2, z)],
                    [(r * 0.9, -long * 0.16, z), (r * 1.6, long * 0.02, z), (r * 0.8, long * 0.06, z)]):
            b.face("pron_paint", fin)
            b.face("pron_paint", [(x, y, h - 0.01) for x, y, h in reversed(fin)])
        b.tint = 0.02
        ball(b, "pron_paint", (r * 0.15, -long * 0.38, r * 0.95), r * 0.16, 4, 2)
    b.tint = 1.0


def links(b, path, r, rng, color=(0.48, 0.06, 0.04), long=0.26):
    """A string of sausages along a path."""
    path = [Vector(p) for p in path]
    runs = [0.0]
    for p, q in zip(path, path[1:]):
        runs.append(runs[-1] + (q - p).length)

    def on(t):
        k = next((k for k in range(len(path) - 1) if t <= runs[k + 1] + 1e-6), len(path) - 2)
        return path[k].lerp(path[k + 1], (t - runs[k]) / (runs[k + 1] - runs[k]))
    n = max(1, round(runs[-1] / long))
    for k in range(n):
        a, c = on(runs[-1] * k / n), on(runs[-1] * (k + 1) / n)
        b.tint = mottled(rng, color)
        tube(b, "pron_paint", [a, a.lerp(c, 0.15), a.lerp(c, 0.5), a.lerp(c, 0.85), c], [r * 0.2, r * 0.8, r, r * 0.8, r * 0.2], 5, caps=False)
    b.tint = 1.0


HALF_DISC = [(0.5 - 0.5 * math.cos(math.pi * k / 12), 1 - math.sin(math.pi * k / 12)) for k in range(13)]


def striped_roof(b, mat, iron):
    """The frame and the awning that the fruit and the bread stall share."""
    posts(b, 3.02, 1.7, 1.68, 5.55, iron, (4.15, 2.28, 5.30))
    for s in (-1, 1):
        truss(b, s * 3.06, 2.33, 5.25, 6.20, iron, 5.40)
        b.beam(iron, (-3.06, s * 2.3, 5.36), (3.06, s * 2.3, 5.36), 0.07, 0.09)
        with facing(b, 0 if s < 0 else 180):
            canopy(b, mat, (-3.5, -2.4, 5.5), (3.5, -2.4, 5.5), (3.5, 0, 6.4), (-3.5, 0, 6.4), 0.8, 8)


@stands_for("상점01")
def fruit_stall(b):
    """Green and white awning on an iron frame; bananas, lemons, apples, grapes."""
    rng = random.Random(11)

    def face(wide, side):
        crossed(b, wide, 3 if side % 2 == 0 else 2, 0.28, 1.22)
        b.tint = (0.95, 0.88, 0.70)
        n = round(wide / 0.24)
        step = (wide - 0.2) / n
        for i in range(n):  # the row of pennants
            x = -wide / 2 + 0.1 + step * i
            b.face("pron_matt", [(x + step * 0.04, -0.075, 1.36), (x + step / 2, -0.085, 1.17), (x + step * 0.96, -0.075, 1.36)])
        b.tint = (0.45, 0.12, 0.06)
        batten(b, "pron_matt", (-wide / 2 + 0.1, 1.37), (wide / 2 - 0.1, 1.37), 0.035, 0.085, ends=False)
        b.tint = 1.0
        if side % 2:
            with moved(b, -0.1 if side == 1 else -0.75, -0.10, 0.62):
                plate(b, "pron_sign_apple", WHOLE, 0.82, 1.1, 0.03)
    counter(b, 6.6, 4.0, 1.7, face)
    stalk = (0.12, 0.07, 0.02)
    bananas(b, bin_box(b, -2.7, -1.5, -1.3, 1.7, 2.10, 2.60, "pron_bed_banana"), rng)
    heap(b, bin_box(b, -1.5, 0.2, -1.3, 0.7, 1.95, 2.18, "pron_bed_apple"), 5, 6, (0.50, 0.022, 0.03), 0.155, rng, stalk=stalk)
    heap(b, bin_box(b, -1.5, 0.2, 0.7, 1.7, 2.32, 2.58, "pron_bed_lemon"), 6, 3, (0.78, 0.50, 0.03), 0.13, rng, (0.95, 1.25, 0.95), double=0.2)
    grapes = bin_box(b, 0.2, 1.6, -1.6, 1.7, 2.0, 2.40, "pron_bed_grape")
    for u in (0.27, 0.73):
        for j in range(3):
            for k in range(13):  # each bunch narrows to its end
                t = k / 13
                w = 0.20 * (1 - t * 0.75)
                p = grapes(u + rng.uniform(-w, w), 0.94 - 0.32 * (j + t) + rng.uniform(-0.02, 0.02), 0.05 + 0.13 * (1 - t) * rng.random())
                b.tint = mottled(rng, (0.14, 0.035, 0.26), 0.3)
                ball(b, "pron_paint", p, 0.088, 5, 3)
            x, y, z = grapes(u, 0.96 - 0.32 * j, 0.1)
            b.tint = stalk
            tube(b, "pron_matt", [(x, y - 0.05, z), (x + 0.02, y + 0.07, z + 0.14)], 0.015, 3)
    heap(b, bin_box(b, 1.6, 2.9, -1.3, 1.7, 2.10, 2.60, "pron_bed_green"), 3, 7, (0.27, 0.50, 0.05), 0.175, rng, stalk=stalk, double=0.25)
    striped_roof(b, "pron_cloth_green", "pron_blue_iron")
    with moved(b, -1.12, -2.47, 5.45, -29):  # leans against the cloth
        plate(b, "pron_sign_salad", HALF_DISC, 2.24, 1.25, 0.10, "timber", "timber")


@stands_for("상점02")
def bakery_stall(b):
    """Peach and yellow awning; rolls, plaits and long loaves; a bread sign hangs in each gable."""
    rng = random.Random(12)

    def face(wide, side):
        n = round(wide / 0.17)
        for i in range(n):  # split palings
            x = -wide / 2 + 0.12 + (wide - 0.24) * (i + 0.5) / n
            tone = rng.uniform(0.55, 1.0)
            b.tint = (tone, 0.92 * tone, 0.75 * tone)
            batten(b, "deck", (x, 0.27), (x + rng.uniform(-0.015, 0.015), 1.2), 0.13, rng.uniform(0.02, 0.045), ends=False)
        m = 2 * round(wide / 0.16)
        line = [(-wide / 2 + 0.08 + (wide - 0.16) * i / m, -0.09 if i % 2 else -0.06) for i in range(m + 1)]
        for i, ((x0, y0), (x1, y1)) in enumerate(zip(line, line[1:])):  # a gathered frill
            b.tint = mottled(rng, (0.62, 0.30, 0.13) if (i // 2) % 3 else (0.72, 0.46, 0.24), 0.12)
            low = 1.03 + 0.03 * (i % 3)
            b.face("pron_matt", [(x0, y0 - 0.02, low), (x1, y1 - 0.02, low), (x1, y1, 1.38), (x0, y0, 1.38)])
        b.tint = 1.0
    counter(b, 6.6, 4.0, 1.7, face)
    rolls = bin_box(b, -2.7, -1.5, -1.3, 1.7, 2.10, 2.60, "pron_bed_rolls")
    crumpled(b, rolls, 0.5, 0.73, 0.95, 1.3, rng)
    crumpled(b, rolls, 0.5, 0.25, 0.95, 1.25, rng)
    roll = (0.28, 0.09, 0.03)
    for j in range(3):
        for i in range(2):
            loaf(b, rolls(0.32 + 0.36 * i, 0.58 + 0.16 * j, 0.06), 0.42, 0.11, rng, 78, roll, 1)
    for i in range(3):  # a plait
        loaf(b, rolls(0.28 + 0.22 * i, 0.25, 0.07), 0.95, 0.16, rng, (i - 1) * 6, (0.50, 0.19, 0.04), 4)
    heap(b, bin_box(b, -1.5, 0.2, 0.7, 1.7, 2.32, 2.58, "pron_bed_balls"), 6, 3, (0.60, 0.28, 0.04), 0.14, rng, (1, 1, 0.8), "pron_matt")
    loaves = bin_box(b, -1.5, 0.2, -1.3, 0.7, 1.95, 2.18, "pron_bed_loaves")
    for i in range(5):
        loaf(b, loaves(0.12 + 0.19 * i, 0.5, 0.05), 1.65, 0.15, rng, rng.uniform(-4, 4), (0.52, 0.21, 0.05), 5)
    tray = bin_box(b, 0.2, 1.6, -1.6, 1.7, 2.0, 2.40, "pron_bed_basket")
    x, y, z = tray(0.5, 0.80, 0.02)
    b.tint = (0.9, 0.8, 0.6)
    b.lathe("woven", [(0.38, z - 0.05), (0.50, z + 0.10), (0.54, z + 0.28), (0.58, z + 0.30), (0.50, z + 0.31), (0.46, z + 0.16)], 14, x, y, False)
    for k in range(9):
        a, r = k * 2.4, 0.11 * math.sqrt(k)
        loaf(b, (x + r * math.cos(a), y + r * math.sin(a), z + 0.22 - 0.012 * k), 0.30, 0.12, rng, 50 * k, (0.33, 0.12, 0.03), 1)
    crumpled(b, tray, 0.5, 0.33, 1.1, 1.75, rng)
    for i in range(5):
        loaf(b, tray(0.18 + 0.16 * i, 0.46, 0.06), 0.52, 0.11, rng, 8, (0.58, 0.24, 0.05), 3)
    for k in range(9):
        b.tint = mottled(rng, (0.62, 0.30, 0.04) if k % 2 else (0.36, 0.15, 0.04))
        ball(b, "pron_matt", tray(0.22 + 0.28 * (k % 3), 0.10 + 0.10 * (k // 3), 0.10), (0.13, 0.13, 0.10))
    buns = bin_box(b, 1.6, 2.9, -1.3, 1.7, 2.10, 2.60, "pron_bed_buns")
    crumpled(b, buns, 0.5, 0.75, 1.0, 1.25, rng)
    crumpled(b, buns, 0.5, 0.27, 1.0, 1.45, rng)
    for i in range(4):
        loaf(b, buns(0.34 + 0.32 * (i % 2), 0.66 + 0.17 * (i // 2), 0.06), 0.42, 0.19, rng, 20 - 40 * (i % 2), (0.46, 0.15, 0.03), 2)
    for j in range(4):
        for i in range(2):
            loaf(b, buns(0.32 + 0.36 * i, 0.08 + 0.13 * j, 0.06), 0.42, 0.115, rng, 78, roll, 1)
    striped_roof(b, "pron_cloth_peach", "timber")
    for s in (-1, 1):
        with facing(b, 90 * s, s * 3.16, 0, 0):
            with moved(b, -0.9, 0, 3.82):
                plate(b, "pron_sign_bread", [(u, 1 - v) for u, v in HALF_DISC], 1.8, 1.0, 0.10)
            for x in (-0.58, 0.58):
                tube(b, "iron", [(x, 0, 4.74), (x, 0, 5.46)], 0.022, 4)


def blossom(b, at, r, rng, color, heart=(0.8, 0.55, 0.05)):
    """Five petals round a button."""
    x, y, z = at
    turned, tilt = rng.uniform(0, 6.28), (rng.uniform(-0.35, 0.35), rng.uniform(-0.5, 0.2))

    def on(a, d, h):
        dx, dy = d * math.cos(a), d * math.sin(a)
        return (x + dx, y + dy, z + h + dx * tilt[0] + dy * tilt[1])
    b.tint = mottled(rng, color, 0.12)
    for k in range(5):
        a = turned + 2 * math.pi * k / 5
        b.face("pron_matt", [on(a, 0.01, 0), on(a - 0.42, r * 0.75, r * 0.28), on(a, r, r * 0.2), on(a + 0.42, r * 0.75, r * 0.28)])
    b.tint = mottled(rng, heart)
    b.face("pron_matt", [on(turned + 2 * math.pi * k / 4, r * 0.22, r * 0.16) for k in range(4)])


def greens(b, at, r, rng, color=(0.10, 0.24, 0.045)):
    """A folded leaf that stands out of a box."""
    x, y, z = at
    a, up = rng.uniform(0, 6.28), rng.uniform(0.1, 0.8)
    dx, dy = math.cos(a), math.sin(a)
    foot, tip = (x, y, z), (x + dx * r, y + dy * r, z + r * up)
    right, left = ((x + dx * r * 0.5 + s * dy * r * 0.28, y + dy * r * 0.5 - s * dx * r * 0.28, z + r * up * 0.7) for s in (1, -1))
    b.tint = mottled(rng, color, 0.35)
    b.face("pron_matt", [foot, right, tip])
    b.face("pron_matt", [foot, tip, left])


def flower_box(b, x0, x1, y0, y1, high, rng, colors, dense):
    """A slatted box full of flowers on the cart's table."""
    z, w, d = 2.8, x1 - x0, y1 - y0
    for angle, wide, out in ((0, w, d / 2), (90, d, w / 2), (180, w, d / 2), (270, d, w / 2)):
        with facing(b, angle, (x0 + x1) / 2, (y0 + y1) / 2, z, out - 0.04):
            b.tint = (1.0, 0.85, 0.65)
            for h in (0.07, high - 0.08):
                batten(b, "deck", (-wide / 2, h), (wide / 2, h), 0.14, 0.04)
            batten(b, "deck", (-wide / 2 + 0.05, 0.12), (wide / 2 - 0.05, high - 0.12), 0.07, 0.025, ends=False)
            batten(b, "deck", (-wide / 2 + 0.05, high - 0.12), (wide / 2 - 0.05, 0.12), 0.07, 0.03, ends=False)
            b.tint = (0.5, 0.45, 0.4)
            b.quad("timber", (-wide / 2 + 0.04, 0, 0), (wide / 2 - 0.04, 0, 0), (wide / 2 - 0.04, 0, high - 0.04), (-wide / 2 + 0.04, 0, high - 0.04))
    top = z + high - 0.06
    b.tint = 0.75
    b.quad("pron_bed_flowers", (x0 + 0.04, y0 + 0.04, top), (x1 - 0.04, y0 + 0.04, top), (x1 - 0.04, y1 - 0.04, top), (x0 + 0.04, y1 - 0.04, top))
    for _ in range(round(w * d * dense * 1.6)):
        greens(b, (rng.uniform(x0 + 0.1, x1 - 0.1), rng.uniform(y0 + 0.1, y1 - 0.1), top), rng.uniform(0.2, 0.34), rng)
    for _ in range(round(w * d * dense)):
        p = (rng.uniform(x0 + 0.04, x1 - 0.04), rng.uniform(y0 + 0.04, y1 - 0.04), top + rng.uniform(0.10, 0.30))
        blossom(b, p, rng.uniform(0.11, 0.16), rng, rng.choice(colors))
    b.tint = 1.0


def cart_wheel(b, s):
    """One of the flower cart's eight-sided wheels, a hand's breadth thick."""
    cx, cz, r = s * 1.85, 0.95, 1.0
    rim = [(cx + r * math.cos(math.pi * (k + 0.5) / 4), cz + r * math.sin(math.pi * (k + 0.5) / 4)) for k in range(8)]
    for k, (p, q) in enumerate(zip(rim, rim[1:] + rim[:1])):
        pi, qi = ((cx + (v[0] - cx) * 0.74, cz + (v[1] - cz) * 0.74) for v in (p, q))
        b.tint = 0.8 if k % 2 else 1.0
        b.face("deck", [(x, -0.2, z) for x, z in (p, q, qi, pi)])
        b.face("deck", [(x, 0.2, z) for x, z in (pi, qi, q, p)])
        b.face("deck", [(p[0], -0.2, p[1]), (p[0], 0.2, p[1]), (q[0], 0.2, q[1]), (q[0], -0.2, q[1])])
        b.face("deck", [(qi[0], -0.2, qi[1]), (qi[0], 0.2, qi[1]), (pi[0], 0.2, pi[1]), (pi[0], -0.2, pi[1])])
    b.tint = 1.0
    for k in range(3):
        dx, dz = 0.74 * math.cos(math.pi * k / 3), 0.74 * math.sin(math.pi * k / 3)
        b.beam("timber", (cx - dx, 0, cz - dz), (cx + dx, 0, cz + dz), 0.10, 0.09)
    tube(b, "iron", [(cx, -0.24, cz), (cx, -0.2, cz), (cx, 0.2, cz), (cx, 0.24, cz)], [0.07, 0.15, 0.15, 0.07], 8)
    tube(b, "timber", [(cx, 0, cz), (s * 1.0, 0, cz)], 0.07, 6, (0, 1, 0))


def cart_frame(b):
    """The trestles at the front and the back that carry the flower cart's hull."""
    dark = "timber"

    def bar(p, q, r=0.04, n=5):
        tube(b, dark, [p, q], r, n, (0, 1, 0))
    corner = [(-1.25, 2.68), (-1.88, 0.80), (-1.0, 0.36), (1.0, 0.36), (1.88, 0.80), (1.25, 2.68)]
    for y in (-1.2, 1.2):
        for p, r in zip(corner, corner[1:]):
            bar((p[0], y, p[1]), (r[0], y, r[1]), 0.055, 6)
        for s in (-1, 1):
            for p, r in (((1.46, 2.05), (0.75, 1.55)), ((1.68, 1.40), (0.95, 1.15)), ((1.0, 0.36), (1.28, 2.5)), ((1.62, 1.55), (1.05, 0.95)),
                         ((1.40, 2.2), (1.85, 0.85)), ((0.45, 0.36), (0.42, 1.65)), ((1.88, 0.8), (1.05, 1.0))):
                bar((s * p[0], y * 0.985, p[1]), (s * r[0], y * 0.985, r[1]))
            tube(b, "iron", [(s * x, y, z) for x, z in ((1.28, 2.62), (1.50, 2.55), (1.62, 2.42), (1.56, 2.28), (1.44, 2.32), (1.46, 2.42))], 0.035, 4, (0, 1, 0))
            tube(b, dark, [(s * x, y, z) for x, z in ((0.60, 1.55), (0.78, 1.42), (0.66, 1.22), (0.58, 1.05), (0.74, 0.92), (0.62, 0.84))], 0.028, 4, (0, 1, 0))
            tube(b, dark, [(s * 1.88, y, 0.8), (s * 1.50, y / 4, 2.0)], 0.04, 5)
    for s in (-1, 1):
        for x, z in ((1.0, 0.36), (1.88, 0.80)):
            tube(b, dark, [(s * x, -1.2, z), (s * x, 1.2, z)], 0.05)


@stands_for("상점03")
def flower_cart(b):
    """A cart on two heavy wheels, its hull hung in a frame; pennants on the guy ropes."""
    rng = random.Random(13)
    dark = "timber"
    cart_frame(b)
    for s in (-1, 1):
        cart_wheel(b, s)
    hull = [(-1.22, 2.66), (-1.20, 2.25), (-1.05, 1.95), (-0.72, 1.70), (-0.3, 1.60), (0.3, 1.60), (0.72, 1.70), (1.05, 1.95), (1.20, 2.25), (1.22, 2.66)]
    b.tint = (0.9, 0.8, 0.7)
    for s in (-1, 1):
        shape = [(x, s * 1.14, z) for x, z in hull]
        uv = [(x / 3, z / 3) for x, z in hull]
        b.face("deck", shape if s < 0 else shape[::-1], uv if s < 0 else uv[::-1])
    for (x0, z0), (x1, z1) in zip(hull, hull[1:]):
        b.face("deck", [(x0, -1.14, z0), (x0, 1.14, z0), (x1, 1.14, z1), (x1, -1.14, z1)])
    b.tint = 1.0
    cols = 14
    edge = [(-1.2 + 2.4 * i / cols, -0.03 - 0.025 * (i % 2), 2.30 - 0.05 * math.sin(math.pi * i / cols)) for i in range(cols + 1)]
    for angle in (0, 180):  # the yellow cloth along its rim
        with facing(b, angle, out=1.18):
            for i, ((x0, y0, d0), (x1, y1, d1)) in enumerate(zip(edge, edge[1:])):
                b.face("pron_hull_cloth", [(x0 * 0.95, y0, d0), (x1 * 0.95, y1, d1), (x1, y1, 2.68), (x0, y0, 2.68)],
                       [(i / cols, 0), ((i + 1) / cols, 0), ((i + 1) / cols, 1), (i / cols, 1)])
    b.box(dark, (-1.85, -1.35, 2.66), (1.85, 1.35, 2.78), bottom=True)
    b.tint = (0.8, 0.72, 0.62)
    b.box("planks", (-1.74, -1.24, 2.75), (1.74, 1.24, 2.80))
    pink, white, orange, red, yellow = (0.72, 0.28, 0.36), (0.75, 0.68, 0.76), (0.75, 0.30, 0.03), (0.60, 0.07, 0.03), (0.76, 0.52, 0.09)
    flower_box(b, -0.2, 1.4, -0.4, 1.1, 0.50, rng, (orange, orange, yellow), 17)
    flower_box(b, -1.6, -0.4, 0.2, 1.1, 0.60, rng, (pink, pink, white), 18)
    flower_box(b, -1.6, -0.3, -1.0, 0.0, 0.25, rng, (white, white, pink), 24)
    for x, y, r, h, colors in ((0.45, -0.85, 0.2, 0.36, (red, yellow)), (0.0, -0.9, 0.17, 0.28, (orange, orange)), (0.95, -0.85, 0.2, 0.32, (pink, red))):
        b.tint = 1.0
        b.lathe("clay", [(r * 0.65, 2.8), (r * 0.95, 2.8 + h * 0.8), (r * 1.1, 2.8 + h * 0.82), (r * 1.1, 2.8 + h)], 8, x, y)
        for _ in range(9):
            greens(b, (x, y, 2.8 + h), 0.26, rng)
        for k in range(5):
            blossom(b, (x + rng.uniform(-0.17, 0.17), y + rng.uniform(-0.17, 0.17), 2.8 + h + rng.uniform(0.12, 0.28)), 0.11, rng, colors[k % 2])
    b.tint = 1.0
    posts(b, 1.55, 1.15, 2.79, 4.75, dark, r=0.06)
    for angle in (0, 90, 180, 270):
        long = angle % 180 == 0
        wide, deep, top, half = (1.9, 1.4, 1.4, 0.2) if long else (1.4, 1.9, 0.2, 1.4)
        with facing(b, angle):
            canopy(b, "pron_cloth_flower", (-wide, -deep, 4.6), (wide, -deep, 4.6), (top, -half, 5.55), (-top, -half, 5.55), 0.32, 7 if long else 5,
                   (0, 1) if long else (0.0, 0.715), 0.84, 0.93, 0.04, 3, 2)
            b.beam(dark, (-wide - 0.03, -deep - 0.03, 4.62), (wide + 0.03, -deep - 0.03, 4.62), 0.08, 0.13)
            b.beam(dark, (wide, -deep, 4.64), (top, -half, 5.58), 0.11, 0.09)
            for x in (-0.62, 0.62) if long else (0,):
                b.beam(dark, (x, -deep - 0.02, 4.64), (x * top / wide, -half, 5.58), 0.11, 0.06)
    b.box(dark, (-1.5, -0.28, 5.52), (1.5, 0.28, 5.62), bottom=True)
    flags = ((0.36, 0.06, 0.52), (0.08, 0.36, 0.62), (0.78, 0.48, 0.03), (0.68, 0.14, 0.04))
    for s in (-1, 1):
        for q in (-1, 1):
            a, c = Vector((s * 1.62, q * 1.17, 4.6)), Vector((s * 3.25, q * 1.92, 0.12))
            line = [a.lerp(c, k / 6) - Vector((0, 0, 0.10 * math.sin(math.pi * k / 6))) for k in range(7)]
            tube(b, "rope", line, 0.022, 4)
            tube(b, dark, [(s * 3.22, q * 1.90, 0.28), (s * 3.28, q * 1.94, -0.1)], [0.05, 0.02], 5)
            for k, color in zip((1.3, 1.95, 3.5, 4.15), flags):
                p, r = (line[int(t)].lerp(line[int(t) + 1], t % 1) for t in (k, k + 0.42))
                tip = p.lerp(r, 0.4) + Vector((s * 0.42, q * 0.16, -0.05))
                b.tint = mottled(rng, color)
                b.face("pron_matt", [p, r, tip])
                off = Vector((0, 0.012, 0))  # two faces on the same corners would be thrown out as doubles
                b.face("pron_matt", [p + off * s, tip + off * s, r + off * s])
            b.tint = 1.0


def v_braced(b, wide, panels):
    """The side of the meat stall: boards with a V in each panel, iron at the corners."""
    step = (wide - 0.2) / panels
    for i in range(panels):
        a = -wide / 2 + 0.1 + i * step
        if i:
            batten(b, "timber", (a, 0.28), (a, 1.3), 0.2, 0.055, ends=False)
        for s in (-1, 1):
            m = a + step / 2
            batten(b, "timber", (m, 0.30), (m + s * (step / 2 - 0.15), 1.26), 0.17, 0.04, ends=False)
    for s in (-1, 1):
        x = s * (wide / 2 - 0.14)
        b.tint = (0.22, 0.27, 0.32)
        b.box("steel", (x - 0.16, -0.10, 0.0), (x + 0.16, 0, 0.30))
        b.tint = 1.0
        for dx, dz in ((-0.09, 0.07), (0.09, 0.07), (0, 0.22)):
            b.box("iron", (x + dx - 0.02, -0.12, dz - 0.02), (x + dx + 0.02, 0, dz + 0.02))


def dish(b, x, y, z, rx, ry):
    """A white oval plate."""
    with b.within(Matrix.Translation((x, y, z)) @ Matrix.Diagonal((1, ry / rx, 1, 1))):
        b.tint = (0.92, 0.90, 0.84)
        b.lathe("pron_paint", [(rx * 0.6, 0), (rx, 0.07), (rx * 0.97, 0.085), (rx * 0.62, 0.03), (0, 0.03)], 14, caps=False)
    b.tint = 1.0


def slab(b, at, w, d, h, rng, color, fat=(0.72, 0.50, 0.42), angle=0.0):
    """A cut of meat with a rim of fat."""
    with b.within(turn(angle, *at)):
        n = 9
        shape = [(w / 2 * math.cos(2 * math.pi * k / n) * rng.uniform(0.85, 1.1), d / 2 * math.sin(2 * math.pi * k / n) * rng.uniform(0.85, 1.1)) for k in range(n)]
        for scale, z0, z1, colour in ((1, 0, h * 0.8, fat), (0.88, h * 0.8, h, color)):
            b.tint = mottled(rng, colour)
            rim = [(x * scale, y * scale) for x, y in shape]
            for p, q in zip(rim, rim[1:] + rim[:1]):
                b.face("pron_paint", [(*p, z0), (*q, z0), (*q, z1), (*p, z1)])
            b.face("pron_paint", [(*p, z1) for p in rim])
    b.tint = 1.0


def table(x, y, lift=0.0):
    """Stands in for a bin's place finder on the flat top of a counter."""
    return (x, y, 1.71 + lift)


@stands_for("상점04")
def meat_stall(b):
    """A purple awning edged with gold; sausages on strings, hams on hooks, the pig on the front."""
    rng = random.Random(14)

    def face(wide, side):
        v_braced(b, wide, 3 if side % 2 == 0 else 2)
        if side == 0:
            with moved(b, -0.80, -0.12, 0.34):
                plate(b, "pron_sign_pig", [(0.02, 0.02), (0.02, 0.80), (0.14, 0.92), (0.5, 0.985), (0.86, 0.92), (0.98, 0.80), (0.98, 0.02)], 1.60, 1.24, 0.08, "gold")
    counter(b, 5.4, 4.0, 1.7, face)
    left, right = bin_box(b, -2.26, -0.33, 0.48, 1.86, 2.15, 2.42), bin_box(b, -0.33, 2.23, 0.0, 1.86, 2.22, 2.58)
    for _ in range(26):
        greens(b, left(rng.random(), rng.random(), 0.02), 0.30, rng, (0.16, 0.32, 0.06))
    for k in range(6):
        loaf(b, left(0.14 + 0.15 * k, 0.5 + 0.12 * (k % 2), 0.06), 0.85, 0.12, rng, 14, (0.45, 0.045, 0.03), 0)
    for u in (0.26, 0.74):
        crumpled(b, right, u, 0.5, 1.15, 1.55, rng)
        for k in range(8):
            slab(b, right(u - 0.10 + 0.20 * (k % 2), 0.16 + 0.085 * k, 0.07 + 0.02 * k), 0.62, 0.36, 0.06, rng, (0.50, 0.07, 0.05), angle=rng.uniform(-20, 20))
    for _ in range(12):
        greens(b, right(0.74 + rng.uniform(-0.2, 0.2), 0.88 + rng.uniform(-0.08, 0.06), 0.1), 0.26, rng, (0.20, 0.38, 0.07))
    z = 1.71
    dish(b, -1.72, 0.06, z, 0.58, 0.36)
    for k in range(4):
        loaf(b, (-1.96 + 0.16 * k, 0.06, z + 0.05), 0.5, 0.085, rng, 24, (0.50, 0.10, 0.05), 0)
    dish(b, -1.70, -0.76, z, 0.62, 0.38)
    for k in range(6):
        slab(b, (-2.08 + 0.15 * k, -0.76, z + 0.06 + 0.012 * k), 0.36, 0.46, 0.05, rng, (0.72, 0.24, 0.20), (0.80, 0.55, 0.50))
    crumpled(b, table, -0.28, -0.64, 1.15, 1.15, rng)
    links(b, [(-0.28 + (0.40 - 0.030 * k) * math.cos(k * 0.62), -0.64 + (0.40 - 0.030 * k) * math.sin(k * 0.62), z + 0.12 + 0.012 * k) for k in range(13)], 0.085, rng, long=0.28)
    b.box("timber", (0.50, -1.51, z - 0.02), (2.33, -0.08, z + 0.03))
    b.tint = (0.85, 0.82, 0.74)
    b.box("pron_matt", (0.57, -1.44, z), (2.26, -0.15, z + 0.05))
    for y, angle in ((-0.42, 90), (-0.80, 86), (-1.16, 99)):
        loaf(b, (1.42, y, z + 0.06), 1.45, 0.15, rng, angle, (0.66, 0.13, 0.03), 6)
    iron = "pron_blue_iron"
    posts(b, 2.45, 1.68, 1.68, 5.6, iron, (4.25, 2.26, 5.36))
    for s in (-1, 1):
        truss(b, s * 2.49, 2.33, 5.25, 6.20, iron, 5.40)
        b.beam(iron, (-2.49, s * 2.3, 5.44), (2.49, s * 2.3, 5.44), 0.07, 0.09)
        b.beam(iron, (-2.45, s * 1.68, 5.06), (2.45, s * 1.68, 5.06), 0.06, 0.07)
        with facing(b, 0 if s < 0 else 180):
            canopy(b, "pron_cloth_purple", (-2.7, -2.4, 5.5), (2.7, -2.4, 5.5), (2.7, 0, 6.4), (-2.7, 0, 6.4), 0.62, 4, crease=0.76, notch=0.88, per=7, round_=0.35)
    for x in (-1.85, -1.40):
        links(b, [(x, -1.68, 5.02), (x + 0.02, -1.68, 2.45)], 0.075, rng)
    links(b, [(-0.05, -1.68, 5.02), (0.15, -1.68, 4.62), (0.55, -1.68, 4.42), (1.0, -1.68, 4.44), (1.45, -1.68, 4.72), (1.62, -1.68, 5.0), (1.66, -1.68, 4.6),
              (1.66, -1.68, 3.2)], 0.075, rng)
    for y in (-1.15, -0.68):
        links(b, [(2.45, y, 5.45), (2.45, y, 2.95)], 0.07, rng)
    links(b, [(-2.45, -1.45, 5.45), (-2.45, -1.05, 5.02), (-2.45, -0.55, 4.95), (-2.45, -0.1, 5.35), (-2.45, 0.1, 5.4), (-2.45, 0.12, 4.2)], 0.07, rng)
    for x, y, low in ((2.45, 0.85, 4.55), (-2.45, 0.85, 4.3)):  # two ring sausages on hooks
        for k, tilt in enumerate((-0.12, 0.12)):
            tube(b, "steel", [(x, y + tilt * 2, 5.48), (x, y + tilt * 1.6, low + 0.5), (x, y + tilt * 0.8, low + 0.36)], 0.018, 4)
            b.tint = mottled(rng, (0.42, 0.045, 0.035) if k else (0.36, 0.04, 0.03))
            bent = [0.25 + 5.8 * i / 12 for i in range(13)]
            tube(b, "pron_paint", [(x + (k - 0.5) * 0.16, y + 0.34 * math.sin(a), low + 0.36 * math.cos(a)) for a in bent], [0.03] + [0.085] * 11 + [0.03])
            b.tint = 1.0


def shellfish(b, at, rng, color, r=0.11):
    """A shut shell."""
    b.tint = mottled(rng, color, 0.25)
    ball(b, "pron_paint", at, (r, r * 0.8, r * 0.45), 7, 4)


def lobster(b, at, rng):
    """Its tail towards the front."""
    with b.within(turn(rng.uniform(-6, 6), *at)):
        b.tint = mottled(rng, (0.52, 0.045, 0.02))
        tube(b, "pron_paint", [(0, -0.48, 0.05), (0, -0.40, 0.07), (0, -0.10, 0.10), (0, -0.05, 0.11), (0, 0.18, 0.11), (0, 0.30, 0.07)],
             [(0.13, 0.015), (0.06, 0.04), (0.075, 0.065), (0.09, 0.075), (0.09, 0.08), (0.02, 0.02)])
        for s in (-1, 1):
            tube(b, "pron_paint", [(s * 0.06, 0.16, 0.09), (s * 0.17, 0.30, 0.10), (s * 0.15, 0.42, 0.11), (s * 0.12, 0.54, 0.11), (s * 0.07, 0.66, 0.09)],
                 [0.022, 0.026, (0.075, 0.05), (0.06, 0.04), 0.006], 5)
            for k in range(3):
                tube(b, "pron_paint", [(s * 0.07, 0.10 - 0.09 * k, 0.08), (s * 0.16, 0.08 - 0.10 * k, 0.12), (s * 0.21, 0.04 - 0.11 * k, 0.02)], [0.014, 0.012, 0.005], 3, caps=False)
    b.tint = 1.0


def fish_string(b, x, y, z0, z1, along_y, rng):
    """Three pairs of mackerel tied on a hanging rope."""
    tube(b, "rope", [(x, y, z1), (x, y, z0)], 0.028, 5)
    for k in range(3):
        for s in (-1, 1):
            shift = (0.05 * s, 0) if along_y else (0, 0.05 * s)
            level = Matrix.Translation((x + shift[0], y + shift[1], z0 + 0.22 + 0.33 * k)) @ turn(0 if along_y else 90) @ Matrix.Rotation(math.radians(90), 4, "Y")
            fish(b, level, 1.15, rng, (0.50, 0.56, 0.58), 0.11)


FISH_SIGN = [(0.015, 0.30), (0.13, 0.36), (0.25, 0.42), (0.33, 0.18), (0.50, 0.03), (0.70, 0.01), (0.86, 0.09), (0.95, 0.24), (0.985, 0.36), (0.89, 0.52), (0.99, 0.62),
             (0.94, 0.78), (0.82, 0.92), (0.62, 0.99), (0.45, 0.96), (0.33, 0.84), (0.25, 0.66), (0.17, 0.76), (0.04, 0.90), (0.02, 0.80), (0.09, 0.58)]


@stands_for("상점05")
def fish_stall(b):
    """Two tarpaulins over a wooden frame; the catch in trays, its names and prices on the front."""
    rng = random.Random(15)

    def face(wide, side):
        n = round(wide / 0.32)
        step = (wide - 0.2) / n
        for i in range(n):  # a short curtain of blue and yellow tabs
            x = -wide / 2 + 0.1 + i * step
            b.tint = mottled(rng, (0.42, 0.33, 0.10) if i % 2 else (0.09, 0.13, 0.17), 0.12)
            shape = [(x, 1.38), (x, 0.88), (x + step * 0.2, 0.80), (x + step * 0.8, 0.80), (x + step, 0.88), (x + step, 1.38)]
            b.face("pron_matt", [(p, -0.05 - 0.02 * (i % 2), z) for p, z in shape])
        b.tint = (0.95, 0.9, 0.78)
        batten(b, "deck", (-wide / 2 + 0.1, 0.60), (wide / 2 - 0.1, 0.60), 0.34, 0.03, ends=False)
        b.tint = 1.0
        batten(b, "timber", (0, 0.2), (0, 0.8), 0.16, 0.05, ends=False)
        if side == 0:
            for mat, x, z, w, h, edge in (("pron_sign_catch", -1.78, 0.36, 1.35, 1.28, "iron"), ("pron_sign_prices", 0.62, 0.26, 1.0, 1.36, "steel")):
                with moved(b, x, -0.12, z):
                    plate(b, mat, WHOLE, w, h, 0.06, edge)
    counter(b, 5.4, 4.0, 1.7, face)

    def lying(at, angle):
        return turn(angle, *at)
    tray = bin_box(b, -2.2, -0.34, -1.42, 1.80, 2.06, 2.58, "pron_bed_fish")
    for _ in range(34):
        greens(b, tray(rng.random(), rng.random(), 0.0), 0.26, rng, (0.12, 0.28, 0.05))
    for u, v, long, angle in ((0.30, 0.86, 1.2, 70), (0.62, 0.74, 1.3, 100), (0.36, 0.62, 1.15, 82)):
        fish(b, lying(tray(u, v, 0.08), angle), long, rng, (0.10, 0.17, 0.20), 0.21)
    for k in range(5):
        fish(b, lying(tray(0.14 + 0.18 * k, 0.27, 0.07), 180 + rng.uniform(-5, 5)), 1.45, rng, (0.28, 0.27, 0.23), 0.085)
    crate = bin_box(b, -0.28, 1.14, 0.0, 1.66, 2.22, 2.50, "pron_bed_lobster")
    for k in range(4):
        lobster(b, crate(0.15 + 0.235 * k, 0.45 + 0.04 * (k % 2), 0.04), rng)
    shells = bin_box(b, 1.14, 2.28, 0.0, 1.66, 2.22, 2.50, "pron_bed_clams")
    for k in range(22):
        shellfish(b, shells(0.15 + 0.235 * (k % 4) + rng.uniform(-0.04, 0.04), 0.10 + 0.16 * (k // 4), 0.06), rng, (0.62, 0.52, 0.40) if k // 4 > 2 else (0.28, 0.15, 0.06))
    crumpled(b, table, 0.42, -0.70, 1.45, 1.35, rng)
    for k in range(3):
        fish(b, lying((0.05 + 0.36 * k, -0.70, 1.79), rng.uniform(-8, 8)), 1.3, rng, (0.66, 0.26, 0.05), 0.14)
    mussels = bin_box(b, 1.36, 2.18, -1.36, -0.24, 1.90, 2.0, "pron_bed_mussels")
    for k in range(16):
        shellfish(b, mussels(0.16 + 0.22 * (k % 4) + rng.uniform(-0.05, 0.05), 0.14 + 0.24 * (k // 4), 0.06), rng, (0.06, 0.06, 0.08))
    b.tint = 1.0
    for s in (-1, 1):
        for q in (-1, 1):
            b.box("timber", (s * 2.37 - 0.09, q * 1.7 - 0.09, 1.68), (s * 2.37 + 0.09, q * 1.7 + 0.09, 5.02), top=False)
            b.box("iron", (s * 2.37 - 0.12, q * 1.7 - 0.12, 1.69), (s * 2.37 + 0.12, q * 1.7 + 0.12, 1.86))
            b.beam("timber", (s * 2.37, q * 1.7, 4.3), (s * 1.75, q * 1.7, 4.95), 0.09, 0.11)
            b.beam("timber", (s * 2.5, q * 1.9, 5.0), (s * 1.85, 0, 5.98), 0.09, 0.10)
        b.beam("timber", (s * 2.37, -1.7, 3.76), (s * 2.37, 1.7, 3.76), 0.10, 0.12)
        b.beam("timber", (s * 2.37, -1.8, 5.0), (s * 2.37, 1.8, 5.0), 0.10, 0.12)
        b.beam("timber", (-2.5, s * 1.7, 4.98), (2.5, s * 1.7, 4.98), 0.10, 0.12)
    b.beam("timber", (-1.9, 0, 5.98), (1.9, 0, 5.98), 0.10, 0.12)
    for angle, u in ((0, (0, 1)), (90, (0.53, 1)), (180, (1, 0)), (270, (0, 0.47))):
        long = angle % 180 == 0
        wide, deep, top, half = (2.65, 2.02, 1.9, 0.0) if long else (2.02, 2.65, 0.0, 1.9)
        with facing(b, angle):
            canopy(b, "pron_cloth_tarp", (-wide, -deep, 5.1), (wide, -deep, 5.1), (top, -half, 6.1), (-top, -half, 6.1), 0.68, 2 if long else 1, u,
                   0.74, 0.9, 0.05, 8, round_=0.22)
            for x in (-1.75, 1.75) if long else ():
                ball(b, "iron", (x, -0.14, 6.06), 0.06)
    with moved(b, -0.75, -2.13, 4.22):
        plate(b, "pron_sign_fish", FISH_SIGN, 1.8, 1.5, 0.12, "brown_wood")
    fish_string(b, 1.65, -1.68, 2.95, 4.95, False, rng)
    fish_string(b, -2.35, -0.9, 2.42, 3.72, True, rng)


# --- bench, boards and signposts ---------------------------------------------------

@stands_for("벤치01", symmetric=True)
def bench(b):
    """Green slats between two scrolled iron ends; one sits facing south."""
    green = "bench_green"

    def on(points, x):
        """Points of the original's picture of an end, 380 units square, its back on the left."""
        return [(x, 0.7 - 1.4 * u / 380, 1.9 * (380 - v) / 380) for u, v in points]
    spine = [(26, 17), (46, 82), (71, 137), (95, 190), (130, 219), (226, 217), (306, 210), (338, 222), (346, 252), (346, 350), (326, 374), (300, 370), (276, 342), (251, 302), (226, 262),
             (186, 232), (126, 227), (76, 242), (36, 272), (21, 312), (19, 372), (4, 378)]
    arm = [(26, 17), (56, 47), (106, 87), (156, 117), (206, 130), (276, 132), (306, 157), (308, 182), (286, 202), (251, 207), (216, 192), (208, 167), (226, 147), (256, 140), (278, 157),
           (276, 177), (256, 184), (241, 172), (254, 162)]
    b.tint = (0.45, 0.58, 0.48)
    for x in (-1.57, 1.57):
        tube(b, green, on(spine, x), 0.042, 5)
        tube(b, green, on(arm, x), 0.036, 5)
        tube(b, green, on([(26, 312), (251, 312)], x), 0.03, 4)
    for s in (-1, 1):
        tube(b, green, [(0, -0.55, 0.78), (s * 0.35, -0.55, 0.58), (s * 0.8, -0.55, 0.44), (s * 1.55, -0.55, 0.42)], 0.03, 4, (0, 1, 0))
    tube(b, green, [(-1.57, -0.55, 0.80), (1.57, -0.55, 0.80)], 0.035, 4, (0, 1, 0))
    tube(b, green, [(0, -0.52, 0.80), (0, 0.18, 0.78), (0, 0.30, 0.92), (0, 0.62, 1.74)], 0.03, 4)
    rng = random.Random(5)
    for y, z, tilt in ((-0.56, 0.845, 0), (-0.41, 0.85, 0), (-0.26, 0.845, 0), (-0.11, 0.835, 0), (0.04, 0.83, 0), (0.19, 0.84, 12), (0.34, 1.0, 66), (0.41, 1.17, 67), (0.47, 1.34, 68),
                       (0.54, 1.51, 68), (0.60, 1.68, 69)):
        with moved(b, 0, y, z, tilt):
            b.tint = rng.uniform(0.8, 1.0)
            edge = [(-0.055, -0.015), (-0.03, -0.022), (0.03, -0.022), (0.055, -0.015), (0.055, 0.015), (0.03, 0.027), (-0.03, 0.027), (-0.055, 0.015)]
            for k, ((y0, z0), (y1, z1)) in enumerate(zip(edge, edge[1:] + edge[:1])):
                b.quad("pron_bench_slat", (-1.62, y1, z1), (1.62, y1, z1), (1.62, y0, z0), (-1.62, y0, z0), v=(0.12 * k, 0.12 * (k + 1)))
            for s in (-1, 1):
                b.face(green, [(s * 1.62, *p) for p in (edge if s > 0 else edge[::-1])])
    b.tint = 1.0


BOARD = [(0.055, 0.04), (0.10, 0.012), (0.183, 0.012), (0.183, 0.063), (0.11, 0.08), (0.087, 0.13), (0.11, 0.19), (0.16, 0.234), (0.25, 0.23), (0.33, 0.19), (0.42, 0.168),
         (0.397, 0.24), (0.407, 0.32), (0.46, 0.365), (0.53, 0.376), (0.61, 0.35), (0.648, 0.28), (0.625, 0.20), (0.56, 0.148), (0.66, 0.148), (0.79, 0.192), (0.89, 0.29),
         (0.955, 0.42), (0.98, 0.60), (0.935, 0.78), (0.935, 0.91), (0.99, 0.955), (0.90, 0.982), (0.70, 0.988), (0.45, 0.972), (0.27, 0.942), (0.16, 0.85), (0.065, 0.70),
         (0.025, 0.52), (0.012, 0.42), (0.012, 0.09)]


def painted(b, x, y, profile):
    """An eight-sided post in the flaking blue paint of the original, its picture wrapped once round."""
    z0, high = profile[0][1], profile[-1][1] - profile[0][1]
    for (r0, h0), (r1, h1) in zip(profile, profile[1:]):
        low, top = ring(8, r0, None, x, y), ring(8, r1, None, x, y)
        for i in range(8):
            j = (i + 1) % 8
            b.quad("pron_board_post", (*low[i], h0), (*low[j], h0), (*top[j], h1), (*top[i], h1), (i / 8, (i + 1) / 8), ((h0 - z0) / high, (h1 - z0) / high))


@stands_for("게시판")
def notice_board(b):
    """A carved board that hangs by a chain and a wrought bracket from an iron post; a bell above."""
    old = (0.40, 0.42, 0.62)
    painted(b, 0, 1.3, [(0.42, -0.2), (0.42, 0.28), (0.36, 0.34), (0.32, 0.46), (0.26, 0.52), (0.25, 0.60), (0.21, 2.9), (0.25, 2.98), (0.25, 3.06), (0.20, 3.12)])
    b.tint = (0.62, 0.46, 0.54)
    drum(b, "steel", 6, [(0.17, 3.10), (0.26, 3.28), (0.19, 3.46), (0.01, 3.56)], 0, 1.3, cap=False)

    def wrought(points, r):
        """points: shares of the bracket's picture, its top left corner over the post."""
        tube(b, "steel", smooth([(0, 1.5 - 2.95 * u, 4.5 - 1.5 * v) for u, v in points], 2), r, 5)
    b.tint = old
    wrought([(0.02, 0.72), (0.06, 0.60), (0.22, 0.48), (0.36, 0.22), (0.47, 0.03), (0.56, 0.06), (0.68, 0.32), (0.82, 0.46), (0.93, 0.56), (0.98, 0.72), (0.96, 0.84), (0.88, 0.88),
             (0.86, 0.80), (0.91, 0.77)], 0.06)
    wrought([(0.02, 0.72), (0.08, 0.80), (0.16, 0.78), (0.18, 0.66), (0.11, 0.62), (0.09, 0.70)], 0.045)
    wrought([(0.16, 0.66), (0.28, 0.74), (0.40, 0.80), (0.46, 0.72), (0.52, 0.80), (0.58, 0.70), (0.72, 0.72), (0.90, 0.78)], 0.042)
    b.tint = (0.95, 0.9, 0.75)
    with b.moving("swing", (0, -0.1, 4.42), (0, 1, 0), 3.2, ((0, 7),)):
        b.lathe("gold", [(0.34, 3.62), (0.355, 3.68), (0.30, 3.76), (0.26, 4.0), (0.20, 4.10), (0.10, 4.15)], 12, 0, -0.1)
        b.tint = 1.0
        b.face("dark", [(0.34 * math.cos(-k * math.pi / 6), -0.1 + 0.34 * math.sin(-k * math.pi / 6), 3.625) for k in range(12)])
        tube(b, "iron", [(0, -0.1, 4.12), (0, -0.1, 4.42)], 0.03, 5)
        ball(b, "iron", (0, -0.1, 3.58), 0.07)
    for k in range(7):  # the chain at the far end
        with b.within(turn(90 * (k % 2), 0, -1.12, 3.18 - 0.12 * k)):
            b.box("iron", (-0.012, -0.045, -0.08), (0.012, 0.045, 0.08), bottom=True)
    with facing(b, 270, 0, 1.30, 0.05):  # read from the west
        plate(b, "pron_board", BOARD, 2.75, 2.92, 0.14, "timber", "pron_old_boards")
    with facing(b, 90, 0.085, -0.98, 0.36):  # the same papers on the other side
        plate(b, "pron_board_papers", [(0.02, 0.34), (0.02, 0.97), (0.97, 0.97), (0.97, 0.02), (0.20, 0.02), (0.20, 0.34)], 1.95, 1.25, 0.03)


@stands_for("간판1", "간판2")
def easel(b):
    """A leaning board with pinned maps and papers."""
    name = "pron_notice_map" if b.model == "간판1" else "pron_notice_news"
    with moved(b, 0, -0.38, 0, -math.degrees(math.atan2(0.37, 1.93))):
        b.tint = (0.8, 0.7, 0.6)
        b.box("pron_old_boards", (-0.52, 0.0, 0.03), (0.52, 0.05, 1.94), bottom=True)
        b.tint = 1.0
        b.quad(name, (-0.53, -0.006, 0.02), (0.53, -0.006, 0.02), (0.53, -0.006, 1.95), (-0.53, -0.006, 1.95))
        b.tint = (1.0, 0.86, 0.62)
        for x in (-0.52, 0.52):
            b.box("pron_old_boards", (x - 0.035, -0.04, 0.0), (x + 0.035, 0.07, 1.97), bottom=True)
        for z in (0.04, 1.94):
            b.box("pron_old_boards", (-0.5, -0.035, z - 0.035), (0.5, 0.065, z + 0.035), bottom=True, grain="turn")
        for z in (0.5, 1.45):
            b.box("pron_old_boards", (-0.5, 0.05, z - 0.05), (0.5, 0.08, z + 0.05), bottom=True, grain="turn")
    b.beam("pron_old_boards", (0, 0.40, 0.0), (0, 0.02, 1.74), 0.15, 0.06)
    b.tint = 1.0
    b.box("iron", (-0.10, 0.0, 1.64), (0.10, 0.06, 1.72), bottom=True)
    tube(b, "rope", [(0, -0.28, 0.55), (0, 0.0, 0.47), (0, 0.28, 0.55)], 0.012, 4)


def stake(b, x, y, r, moss, high):
    """A pointed post, mossy at its foot up to about `moss`."""
    r *= 1.02
    for angle in range(0, 360, 90):
        with facing(b, angle, x, y, 0, r):
            b.quad("pron_moss_post", (-r, 0, -0.3), (r, 0, -0.3), (r, 0, 0), (-r, 0, 0), v=(0, 0.01))
            b.quad("pron_moss_post", (-r, 0, 0), (r, 0, 0), (r, 0, high), (-r, 0, high), (0.02, 0.98) if angle % 180 else (0.98, 0.02), (0.01, max(0.4, min(0.9, 0.3 * high / moss))))
            b.face("pron_moss_post", [(-r, 0, high), (r, 0, high), (0, r, high + r * 2.2)], [(0.1, 0.6), (0.9, 0.6), (0.5, 0.8)])


ARROW = [(0.012, 0.5), (0.04, 0.20), (0.11, 0.03), (0.985, 0.03), (0.985, 0.97), (0.11, 0.97), (0.04, 0.80)]


def pointer(b, mat, far, post, z, high, outline=ARROW, back=None):
    """A board nailed to a post, the picture's left end at `far`; far and post are (x, y)."""
    dx, dy = post[0] - far[0], post[1] - far[1]
    with facing(b, math.degrees(math.atan2(dy, dx)), far[0], far[1], z):
        plate(b, mat, outline, math.hypot(dx, dy), high, 0.07, "timber", back)


@stands_for("이정표02")
def signpost(b):
    """Every way out of the middle of the city, one board for each."""
    stake(b, -0.05, 0.1, 0.13, 0.5, 4.5)
    double = [(0.01, 0.25), (0.10, 0.02), (0.985, 0.03), (0.985, 0.97), (0.10, 0.98), (0.01, 0.80), (0.05, 0.62), (0.03, 0.52), (0.05, 0.42)]
    orange = [(0.01, 0.48), (0.13, 0.03), (0.15, 0.20), (0.97, 0.10), (0.92, 0.50), (0.98, 0.90), (0.15, 0.80), (0.13, 0.95)]
    castle = [(0.02, 0.10), (0.94, 0.03), (0.88, 0.22), (0.97, 0.38), (0.90, 0.55), (0.98, 0.70), (0.86, 0.96), (0.03, 0.92)]
    # Writing cannot be read in a mirror, so the boards with words have bare wood behind.
    pointer(b, "pron_way_prontera", (0.10, -1.4), (0.10, 0.22), 3.5, 0.92, double, "pron_old_boards")
    pointer(b, "pron_way_orange", (-0.46, -1.30), (0.12, 0.14), 2.9, 0.50, orange, "pron_old_boards")
    pointer(b, "pron_way_castle", (0.06, 0.10), (0.92, 1.38), 2.6, 0.56, castle, "pron_old_boards")
    pointer(b, "pron_way_yellow", (-1.2, -0.06), (0.06, -0.06), 1.93, 0.46)
    pointer(b, "pron_way_green", (-1.2, 0.56), (0.0, 0.04), 1.42, 0.46)
    pointer(b, "pron_way_yellow", (1.1, -0.90), (0.0, 0.10), 2.38, 0.44)
    pointer(b, "pron_way_green", (1.2, 1.10), (0.0, 0.14), 3.28, 0.44)


@stands_for("이정표03")
def waymark(b):
    """A low post with one green arrow."""
    stake(b, 0, 0.52, 0.14, 0.45, 1.9)
    pointer(b, "pron_way_green", (0.15, -0.68), (0.15, 0.62), 1.30, 0.50)


# --- barrels, crates, the cart -------------------------------------------------------

def barrel(b, rng, tone, lid):
    """Bulging staves with three hoops; with a lid, or open and full of water."""
    n, levels = 14, [(0.0, 0.655), (0.5, 0.745), (1.0, 0.775), (1.45, 0.75), (1.95, 0.655)]
    for i in range(n):
        a, c = 2 * math.pi * i / n, 2 * math.pi * (i + 0.94) / n
        k, (u0, u1) = rng.uniform(0.78, 1.0), one_board(rng.randrange(6))
        b.tint = tuple(k * t for t in tone)
        for (z0, r0), (z1, r1) in zip(levels, levels[1:]):
            b.face("pron_old_boards", [(r0 * math.cos(a), r0 * math.sin(a), z0), (r0 * math.cos(c), r0 * math.sin(c), z0),
                                  (r1 * math.cos(c), r1 * math.sin(c), z1), (r1 * math.cos(a), r1 * math.sin(a), z1)],
                   [(u0, z0 / 2 + u0), (u1, z0 / 2 + u0), (u1, z1 / 2 + u0), (u0, z1 / 2 + u0)])
    b.tint = 0.5
    b.lathe("dark_wood", [(0.64, 0.02), (0.735, 0.5), (0.765, 1.0), (0.74, 1.45), (0.645, 1.94)], n, caps=False)  # the dark between the staves
    b.tint = tone
    b.lathe("brown_wood", [(0.655, 1.95), (0.565, 1.95), (0.60, 1.86 if lid else 1.6)], n, caps=False)
    b.tint = (0.62, 0.55, 0.34)
    for z, r, r1 in ((0.06, 0.672, 0.695), (0.94, 0.785, 0.788), (1.80, 0.700, 0.680)):
        b.lathe("dark_wood", [(r - 0.02, z), (r + 0.012, z), (r1 + 0.012, z + 0.12), (r1 - 0.03, z + 0.12)], n, caps=False)
    b.tint = 1.0
    if not lid:
        b.lathe("pron_water", [(0.60, 1.6), (0, 1.6)], n, caps=False)
        return
    edges = [-0.57, -0.34, -0.12, 0.11, 0.35, 0.57]
    for p, q in zip(edges, edges[1:]):
        k = rng.uniform(0.75, 1.0)
        b.tint = tuple(k * t for t in tone)
        rim = [(x, s * math.sqrt(max(0, 0.585 ** 2 - x * x))) for x, s in ((p + 0.01, -1), (q - 0.01, -1), (q - 0.01, 1), (p + 0.01, 1))]
        b.face("pron_old_boards", [(x, y, 1.87) for x, y in rim], [(u, y / 2) for (x, y), u in zip(rim, (0.24, 0.35, 0.35, 0.24))])
    b.tint = (0.75, 0.66, 0.42)
    with b.within(turn(-55, 0, 0, 1.87)):
        b.box("dark_wood", (-0.55, -0.06, 0), (0.55, 0.06, 0.04))
    b.tint = 1.0


def wrapped(b, mat, r, middle, width, z0, z1):
    """A paper round a barrel; middle in degrees, width in cells."""
    n, wide = 3, width / r
    for k in range(n):
        a, c = (math.radians(middle) + wide * (j / n - 0.5) for j in (k, k + 1))
        b.quad(mat, (r * math.cos(a), r * math.sin(a), z0), (r * math.cos(c), r * math.sin(c), z0), (r * math.cos(c), r * math.sin(c), z1), (r * math.cos(a), r * math.sin(a), z1),
               (k / n, (k + 1) / n))


@stands_for("드럼통1")
def barrel_shut(b):
    """A closed barrel with the sender's papers on it."""
    with b.within(Matrix.Diagonal((0.96, 0.92, 1, 1))):  # no wider than the six-sided original
        barrel(b, random.Random(3), (1.0, 0.76, 0.66), True)
        papers(b)


def papers(b):
    """What the sender pasted on the shut barrel."""
    wrapped(b, "pron_barrel_marks", 0.785, -75, 0.72, 1.28, 1.62)
    wrapped(b, "pron_barrel_mark", 0.775, 15, 0.42, 0.45, 0.70)
    wrapped(b, "pron_barrel_mark", 0.745, -135, 0.42, 0.22, 0.47)


@stands_for("드럼통2", symmetric=True)
def barrel_open(b):
    """A rain barrel."""
    barrel(b, random.Random(4), (1.0, 0.82, 0.70), False)


@stands_for("나무상자01", symmetric=True)
def crate_small(b):
    """A nailed crate with a cross on every side."""
    gold = (1.0, 0.84, 0.42)
    looks = [turn(a) @ Matrix.Translation((0, -0.495, 0)) for a in (0, 90, 180, 270)]
    looks.append(Matrix.Translation((0, -0.55, 1.045)) @ Matrix.Rotation(math.radians(-90), 4, "X"))
    for k, frame in enumerate(looks):
        with b.within(frame):
            for i in range(4):  # boards
                tone = (0.62, 0.78, 0.68, 0.85)[(i + k) % 4]
                b.tint = tuple(tone * t for t in gold)
                z0, z1 = 0.275 * i + 0.01, 0.275 * (i + 1) - 0.01
                u0, u1 = one_board(i + k)
                b.face("pron_old_boards", [(-0.5, 0, z0), (0.5, 0, z0), (0.5, 0, z1), (-0.5, 0, z1)], [(u0, u0), (u0, u0 + 0.5), (u1, u0 + 0.5), (u1, u0)])
            b.tint = gold
            batten(b, "pron_old_boards", (-0.45, 0.10), (0.45, 1.0), 0.17, 0.03, ends=False)
            batten(b, "pron_old_boards", (-0.45, 1.0), (0.45, 0.10), 0.17, 0.045, ends=False)
            for p, q in (((-0.55, 0.06), (0.55, 0.06)), ((-0.55, 1.04), (0.55, 1.04)), ((-0.50, 0.11), (-0.50, 0.99)), ((0.50, 0.11), (0.50, 0.99))):
                batten(b, "pron_old_boards", p, q, 0.115, 0.055, ends=False)
    b.tint = 1.0


def crate_side(b, kind, tone, shift):
    """One face of a crate a cell wide. x: a cross with iron corners, X: a cross in an iron frame, /: one brace, | and =: boards that way."""
    wood = tuple(tone * t for t in (1.0, 0.92, 0.80))
    b.tint = tuple(0.8 * t for t in wood)
    flat = [(0.08, shift), (0.505, shift), (0.505, shift + 0.5), (0.08, shift + 0.5)]
    b.face("pron_old_boards", [(0.02, 0, 0.02), (0.98, 0, 0.02), (0.98, 0, 0.98), (0.02, 0, 0.98)], flat if kind == "|" else [flat[i] for i in (0, 3, 2, 1)])
    b.tint = wood
    if kind in "xX/":
        batten(b, "pron_old_boards", (0.13, 0.13), (0.87, 0.87), 0.14, 0.03, ends=False)
    if kind in "xX":
        batten(b, "pron_old_boards", (0.13, 0.87), (0.87, 0.13), 0.14, 0.02, ends=False)
    if kind == "X":
        b.tint = (0.45, 0.5, 0.55)
    for p, q in (((0.01, 0.065), (0.99, 0.065)), ((0.01, 0.935), (0.99, 0.935)), ((0.065, 0.12), (0.065, 0.88)), ((0.935, 0.12), (0.935, 0.88))):
        batten(b, "steel" if kind == "X" else "pron_old_boards", p, q, 0.11, 0.04, ends=False)
    if kind == "x":
        b.tint = (0.5, 0.55, 0.6)
        for x, s in ((0.005, 1), (0.995, -1)):
            for z, q in ((0.005, 1), (0.995, -1)):
                shape = [(x, z), (x + s * 0.27, z), (x + s * 0.27, z + q * 0.10), (x + s * 0.10, z + q * 0.10), (x + s * 0.10, z + q * 0.27), (x, z + q * 0.27)]
                b.face("steel", [(p, -0.047, h) for p, h in (shape if s * q > 0 else shape[::-1])])
    b.tint = 1.0


@stands_for("나무상자02")
def crate_stack(b):
    """Sixteen crates of every make, stacked four by two by two."""
    rng = random.Random(8)
    kinds = "x|X/=x/|x=X/"

    def wall(wide, offset):
        for i in range(wide):
            for j in range(2):
                with moved(b, i - wide / 2, 0, j):
                    crate_side(b, kinds[(i * 3 + j * 4 + offset) % len(kinds)], rng.uniform(0.8, 1.0), (i + j) * 0.3)
                    note = (i * 5 + j * 3 + offset) % 7
                    if note < 2:
                        mat, w, h = (("pron_crate_note", 0.5, 0.4), ("pron_crate_tag", 0.24, 0.24))[note]
                        b.quad(mat, (0.2, -0.055, 0.42), (0.2 + w, -0.055, 0.39), (0.23 + w, -0.055, 0.39 + h), (0.23, -0.055, 0.42 + h))
    for angle, wide, out in ((0, 4, 1), (90, 2, 2), (180, 4, 1), (270, 2, 2)):
        with facing(b, angle, out=out - 0.04):
            wall(wide, angle // 90 * 2)
    with moved(b, 0, -1, 1.96, -90):
        wall(4, 5)


def wheel(b, r, n, spokes, thick, worn):
    """A spoked wheel round the origin in the x-z plane, with an iron tyre; worn() picks the next tint."""
    t = thick / 2
    for k in range(n):
        a, c = 2 * math.pi * k / n, 2 * math.pi * (k + 1) / n
        o, m, i = ([(q * math.cos(v), q * math.sin(v)) for v in (a, c)] for q in (r, r * 0.96, r * 0.78))
        for mat, far, near in (("iron", o, m), ("pron_old_boards", m, i)):
            worn() if mat == "pron_old_boards" else setattr(b, "tint", 1.0)
            four = [far[0], far[1], near[1], near[0]]
            b.face(mat, [(x, -t, z) for x, z in four])
            b.face(mat, [(x, t, z) for x, z in reversed(four)])
        b.face("pron_old_boards", [(i[1][0], -t, i[1][1]), (i[1][0], t, i[1][1]), (i[0][0], t, i[0][1]), (i[0][0], -t, i[0][1])])
        b.tint = 1.0
        b.face("iron", [(o[0][0], -t, o[0][1]), (o[0][0], t, o[0][1]), (o[1][0], t, o[1][1]), (o[1][0], -t, o[1][1])])
    for k in range(spokes):
        worn()
        x, z = math.cos(2 * math.pi * k / spokes), math.sin(2 * math.pi * k / spokes)
        b.beam("pron_old_boards", (0.08 * x, 0, 0.08 * z), (r * 0.80 * x, 0, r * 0.80 * z), 0.055, 0.075)
    worn()
    tube(b, "pron_old_boards", [(0, -t - 0.06, 0), (0, -t, 0), (0, t, 0), (0, t + 0.03, 0)], [0.07, 0.13, 0.13, 0.07], 8)


@stands_for("수레01")
def cart(b):
    """A hand cart, open at the back; the shafts point south."""
    rng = random.Random(6)

    def worn():
        k = rng.uniform(0.72, 1.0)
        b.tint = tuple(k * t for t in (1.0, 0.88, 0.72))
    for i in range(7):  # the floor, across
        worn()
        y = -0.78 + 2.78 * i / 7
        b.box("pron_old_boards", (-0.93, y + 0.01, 0.70), (0.93, y + 2.78 / 7 - 0.01, 0.75), bottom=True, grain="turn")
    for y in (0.05, 1.55):
        worn()
        b.box("pron_old_boards", (-0.9, y - 0.09, 0.75), (0.9, y + 0.09, 0.79), grain="turn")
    for s in (-1, 1):
        x = s * 0.95
        worn()
        b.box("pron_old_boards", (x - 0.06, -0.8, 0.63), (x + 0.06, 2.0, 0.77), bottom=True)
        b.beam("pron_old_boards", (x, -0.8, 0.72), (x, -2.0, 0.76), 0.11, 0.11)
        b.box("iron", (x - 0.07, -1.0, 0.64), (x + 0.07, -0.94, 0.81), bottom=True)
        for z in (1.02, 1.24, 1.53):
            worn()
            b.beam("pron_old_boards", (x, -0.78, z), (x, 1.98, z), 0.06, 0.15)
        for y in (-0.74, 0.22, 1.30, 1.92):
            worn()
            b.box("pron_old_boards", (x - 0.055, y - 0.07, 0.75), (x + 0.055, y + 0.07, 1.64))
        worn()
        b.beam("pron_old_boards", (s * 0.975, 0.30, 1.56), (s * 0.975, 1.15, 0.80), 0.05, 0.13)
        b.tint = (0.5, 0.6, 0.6)
        for y in (-0.72, 1.90):
            b.box("steel", (x - 0.075, y - 0.12, 0.66), (x + 0.075, y + 0.12, 0.88), bottom=True)
    for z in (1.02, 1.24, 1.53):
        worn()
        b.beam("pron_old_boards", (-0.93, -0.77, z), (0.93, -0.77, z), 0.06, 0.15)
    for x in (-0.36, 0.36):
        worn()
        b.box("pron_old_boards", (x - 0.09, -0.84, 0.66), (x + 0.09, -0.73, 1.64), bottom=True)
    b.tint = 1.0
    tube(b, "timber", [(-1.09, 0.6, 0.66), (1.09, 0.6, 0.66)], 0.05, 6, (0, 1, 0))
    for s in (-1, 1):
        with facing(b, 90 * s, s * 1.045, 0.6, 0.66):
            wheel(b, 0.66, 14, 8, 0.10, worn)
    b.tint = 1.0


# --- the dummy, the fence, the arch, the base -------------------------------------------

STRAP = (0.42, 0.46, 0.58)


def strongbox(b, low, high, strap, middle=True):
    """A block of pale boards bound with riveted iron along its edges; middle: upright straps too."""
    centre = [(p + q) / 2 for p, q in zip(low, high)]
    w, d, h = (q - p for p, q in zip(low, high))
    looks = [(turn(a, *centre) @ Matrix.Translation((0, -(w if a % 180 else d) / 2, 0)), d if a % 180 else w, h) for a in (0, 90, 180, 270)]
    for s in (-1, 1):
        looks.append((Matrix.Translation(centre) @ Matrix.Rotation(math.radians(90 * s), 4, "X") @ Matrix.Translation((0, -h / 2, 0)), w, d))
    inset = 0.03
    for k, (frame, wide, tall) in enumerate(looks):
        with b.within(frame @ Matrix.Translation((0, inset, 0))):
            x, z = wide / 2, tall / 2
            b.tint = 0.95
            b.quad("pron_dummy_wood", (-x, 0, -z), (x, 0, -z), (x, 0, z), (-x, 0, z), (0, min(1, wide / 0.95)), (0, min(1, tall / 1.4)))
            b.tint = STRAP
            x, z = x - strap / 2, z - strap / 2
            for s in (-1, 1):
                batten(b, "steel", (-wide / 2, s * z), (wide / 2, s * z), strap, inset, ends=False)
                if middle:
                    batten(b, "steel", (s * x, -z + strap / 2), (s * x, z - strap / 2), strap, inset, ends=False)
            if k < 4:
                b.tint = (0.2, 0.22, 0.28)
                n = max(1, round(wide / 0.3))
                for s in (-1, 1):
                    for i in range(n + 1):
                        p = (-1 + 2 * i / n) * x
                        b.face("steel", [(p - 0.022, -0.042, s * z), (p, -0.042, s * z - 0.022), (p + 0.022, -0.042, s * z), (p, -0.042, s * z + 0.022)])
    b.tint = 1.0


@stands_for("목각인형")
def dummy(b):
    """A training dummy with the lion shield on its chest."""
    b.tint = (1.0, 0.82, 0.58)
    b.box("deck", (-0.10, -0.10, -0.2), (0.10, 0.10, 3.12))
    b.beam("deck", (-0.75, 0, 2.56), (0.75, 0, 2.56), 0.16, 0.16)
    b.tint = STRAP
    b.box("steel", (-0.12, -0.12, -0.1), (0.12, 0.12, 0.12))
    strongbox(b, (-0.45, -0.28, 1.5), (0.45, 0.28, 2.92), 0.13, middle=False)
    strongbox(b, (-0.34, -0.22, 3.12), (0.34, 0.22, 3.85), 0.10)
    for x in (-1.06, 1.06):
        strongbox(b, (x - 0.36, -0.2, 2.30), (x + 0.36, 0.2, 2.82), 0.10)
    n = 18
    circle = [(math.cos(2 * math.pi * k / n), math.sin(2 * math.pi * k / n)) for k in range(n + 1)]
    with moved(b, -0.37, -0.31, 1.84):
        plate(b, "pron_dummy_lion", [(0.5 + 0.5 * x, 0.5 + 0.5 * z) for x, z in circle[:-1]], 0.74, 0.74, 0.08, "steel")
    b.tint = STRAP
    tube(b, "steel", [(0.35 * x, -0.35, 2.21 + 0.35 * z) for x, z in circle], 0.035, 4, (0, 1, 0), caps=False)
    b.tint = 1.0


def trellis(b, wide, z0, z1, pitch=0.34):
    """Crossed iron laths in the plane y = 0, with two roundels and a lily."""
    tall = z1 - z0
    for flip in (1, -1):
        for k in range(1, math.ceil((wide + tall) / pitch)):
            c = k * pitch
            (x0, h0), (x1, h1) = (min(c, wide), max(0, c - wide)), (max(0, c - tall), min(c, tall))
            if abs(x0 - x1) > 0.08:
                b.beam("iron", (flip * (x0 - wide / 2), 0.012 * flip, z0 + h0), (flip * (x1 - wide / 2), 0.012 * flip, z0 + h1), 0.022, 0.042)
    metal = "pron_brown_iron"
    for x in (-wide * 0.30, wide * 0.30):
        rim = [(x + 0.13 * math.cos(math.pi * k / 5), 0, z1 - 0.38 + 0.13 * math.sin(math.pi * k / 5)) for k in range(11)]
        tube(b, metal, rim, 0.028, 4, (0, 1, 0), caps=False)
    lily = [(0, -0.26), (0.10, -0.12), (0.24, -0.08), (0.27, 0.08), (0.14, 0.04), (0.10, 0.14), (0, 0.30), (-0.10, 0.14), (-0.14, 0.04), (-0.27, 0.08), (-0.24, -0.08), (-0.10, -0.12)]
    with moved(b, 0, 0, z0 + 0.42):
        b.extrude(metal, lily, 0.07)


@stands_for("후문울타리", symmetric=True)
def fence(b):
    """Iron trellis between bronze-brown posts: a long rail with one at right angles behind it."""
    metal = "pron_brown_iron"

    def square(x, y, r):
        return (x - r, y - r, x + r, y + r)

    def post(x, y):
        b.box(metal, (x - 0.2, y - 0.2, 0), (x + 0.2, y + 0.2, 0.14))
        tapered(b, metal, square(x, y, 0.19), 0.14, square(x, y, 0.13), 0.28, top=False)
        b.box(metal, (x - 0.13, y - 0.13, 0.28), (x + 0.13, y + 0.13, 1.74), top=False)
        for s in (-1, 1):
            b.box(metal, (x + s * 0.06 - 0.025, y - 0.145, 0.3), (x + s * 0.06 + 0.025, y + 0.145, 1.72), top=False)
        tapered(b, metal, square(x, y, 0.13), 1.74, square(x, y, 0.21), 1.92, top=False)
        b.box(metal, (x - 0.21, y - 0.21, 1.92), (x + 0.21, y + 0.21, 2.02))
        tapered(b, metal, square(x, y, 0.15), 2.02, square(x, y, 0.03), 2.10)

    def rails(wide):
        b.box(metal, (-wide / 2, -0.12, 0), (wide / 2, 0.12, 0.17))
        b.box(metal, (-wide / 2, -0.12, 1.80), (wide / 2, 0.12, 1.92), bottom=True)
        b.box(metal, (-wide / 2, -0.07, 1.70), (wide / 2, 0.07, 1.80), bottom=True, top=False)
    for x, y in ((-2.7, -1.42), (2.7, -1.42), (0, 1.40), (0, -1.15)):
        post(x, y)
    with facing(b, 0, 0, -1.45):
        rails(5.2)
        for s in (-1, 1):
            with moved(b, s * 1.42, 0, 0):
                trellis(b, 2.28, 0.17, 1.70)
        for s in (-1, 1):
            b.box(metal, (s * 0.24 - 0.035, -0.05, 0.17), (s * 0.24 + 0.035, 0.05, 1.70), top=False)
            for k in range(4):  # the scrolls between the two leaves
                tube(b, metal, curl(s * 0.09, 0.36 + 0.38 * k, 0.10, 90, -s * 1.1, 8), 0.02, 3, (0, 1, 0))
    with facing(b, 90, 0, 0.13):
        rails(2.3)
        trellis(b, 2.28, 0.17, 1.70)


@stands_for("이즈루드다리입구", symmetric=True)
def sun_arch(b):
    """Two columns and a round arch that carries the smiling sun."""
    stone, pale, worn = "pron_arch_stone", (1.0, 0.98, 0.95), (0.74, 0.69, 0.63)
    for x in (-3.7, 3.7):
        for profile, tint in (([(0.90, -0.3), (0.90, 0.38), (0.84, 0.46), (0.62, 0.62), (0.60, 0.74), (0.70, 0.80), (0.71, 0.96)], pale),
                              ([(0.66, 0.96), (0.67, 3.78)], pale), ([(0.70, 3.78), (0.71, 3.86), (0.66, 3.90), (0.66, 3.98), (0.71, 4.02), (0.71, 4.10), (0.66, 4.14)], worn),
                              ([(0.66, 4.14), (0.66, 4.44), (0.58, 4.58), (0.58, 4.66), (0.74, 4.82), (0.80, 4.86), (0.80, 5.0)], pale),
                              ([(0.70, 1.36), (0.73, 1.40), (0.73, 1.46), (0.67, 1.50)], worn)):
            b.tint = tint
            drum(b, stone, 12, profile, x, 0, start=-15)
        b.tint = 1.0
        band = ring(12, 0.695, -15, x, 0)
        for i, (p, q) in enumerate(zip(band, band[1:] + band[:1])):
            b.quad("pron_arch_leaves", (*p, 0.96), (*q, 0.96), (*q, 1.36), (*p, 1.36), (0.5 * (i % 2), 0.5 + 0.5 * (i % 2)))
    # The arch: a light stone moulding with the gilded band let into both faces.
    outer, inner, n = 3.95, 3.1, 11
    section = [(outer, -0.30), (outer + 0.06, -0.16), (outer + 0.06, 0.16), (outer, 0.30), (inner + 0.30, 0.30), (inner + 0.28, 0.22), (inner, 0.22), (inner, -0.22), (inner + 0.28, -0.22),
               (inner + 0.30, -0.30)]

    def at(r, k, y, s):
        a = math.radians(2 + 70 * k / n)
        return (s * r * math.cos(a), y, 4.9 + r * 0.86 * math.sin(a))
    for s in (-1, 1):
        for k in range(n):
            tone = 0.90 + 0.10 * (k % 2)
            for m, ((r0, y0), (r1, y1)) in enumerate(zip(section, section[1:] + section[:1])):
                gilt = m in (5, 7)
                b.tint = 1.0 if gilt else tuple(tone * t for t in (pale if m < 4 or m > 8 else worn))
                face = [at(r0, k, y0, s), at(r0, k + 1, y0, s), at(r1, k + 1, y1, s), at(r1, k, y1, s)]
                u0, u1 = (1, 0) if m == 5 else (0, 1)
                uv = [(u0, k / n), (u0, (k + 1) / n), (u1, (k + 1) / n), (u1, k / n)] if gilt else None
                if s > 0:  # on the right the section is run through the other way
                    face, uv = face[::-1], uv[::-1] if uv else None
                b.face("pron_arch_band" if gilt else stone, face, uv)
        b.tint = worn
        middle = (outer + inner) / 2
        for k, z0, z1 in ((0, 0.02, 0.22), (n, -0.10, 0.10)):  # bands at its ends
            a = math.radians(2 + 70 * k / n)
            with b.within(Matrix.Translation(at(middle, k, 0, s)) @ Matrix.Rotation(-s * a if k else 0, 4, "Y")):
                b.box(stone, (-0.50, -0.36, z0), (0.50, 0.36, z1), bottom=True)
    sun = 8.1
    corners = [math.radians(22.5 + 45 * k) for k in range(8)]
    octagon = [(1.21 * math.cos(a), sun + 1.21 * math.sin(a)) for a in corners]
    small = [(x * 0.80, sun + (z - sun) * 0.80) for x, z in octagon]
    b.tint = pale
    for (p, ph), (q, qh) in zip(octagon, octagon[1:] + octagon[:1]):
        b.face(stone, [(p, -0.40, ph), (p, 0.40, ph), (q, 0.40, qh), (q, -0.40, qh)])
    for angle in (0, 180):
        with facing(b, angle, out=0.40):
            b.tint = pale
            for i in range(8):
                p, q, r, t = octagon[i], octagon[(i + 1) % 8], small[(i + 1) % 8], small[i]
                b.face(stone, [(p[0], 0, p[1]), (q[0], 0, q[1]), (r[0], -0.05, r[1]), (t[0], -0.05, t[1])])
                b.face(stone, [(t[0], -0.05, t[1]), (r[0], -0.05, r[1]), (r[0], 0.06, r[1]), (t[0], 0.06, t[1])])
            b.tint = 1.0

            def lit(points):
                patch(b, "pron_arch_sun", [(x, y, sun + z) for x, z, y in points], [(0.5 + x / 2.02, 0.5 + z / 2.02) for x, z, _ in points])
            lit([(x, z - sun, 0.05) for x, z in small])
            round_ = [(0.42 * math.cos(math.pi * k / 8), 0.42 * math.sin(math.pi * k / 8)) for k in range(17)]
            for k0, k1, y0, y1 in ((1.0, 0.85, 0.045, -0.04), (0.85, 0.5, -0.04, -0.085), (0.5, 0.0, -0.085, -0.10)):  # the face swells
                for p, q in zip(round_, round_[1:]):
                    lit([(p[0] * k0, p[1] * k0, y0), (q[0] * k0, q[1] * k0, y0), (q[0] * k1, q[1] * k1, y1), (p[0] * k1, p[1] * k1, y1)])
    b.tint = 1.0


@stands_for("prop_s_01", symmetric=True)
def carved_base(b):
    """A long base of dark red marble: beaded plinth, a frieze of eggs, a scrolled capital at each corner."""
    red, cream = (0.44, 0.31, 0.28), (1.0, 0.88, 0.70)
    half, deep = 6.2, 1.2
    b.tint = red
    b.box("carved", (-half, -deep, -0.3), (half, deep, 0.16))
    b.box("carved", (-half + 0.06, -deep + 0.06, 0.16), (half - 0.06, deep - 0.06, 0.36), top=False)
    tapered(b, "carved", (-half + 0.02, -deep + 0.02, half - 0.02, deep - 0.02), 0.36, (-half + 0.2, -deep + 0.2, half - 0.2, deep - 0.2), 0.5)
    b.tint = cream
    b.box("carved", (-5.82, -0.88, 0.5), (5.82, 0.88, 1.4))
    for angle, wide, out in ((0, half - 0.06, deep), (180, half - 0.06, deep), (90, deep - 0.06, half), (270, deep - 0.06, half)):
        with facing(b, angle, out=out - 0.048):
            b.tint = 1.0
            n = max(1, round(wide / 1.55))
            for k in range(n):
                a, c = -wide + 2 * wide * k / n, -wide + 2 * wide * (k + 1) / n
                b.quad("pron_base_beads", (a, 0, 0.18), (c, 0, 0.18), (c, 0, 0.34), (a, 0, 0.34), (0, min(1, wide / 1.55)))
    for angle in (0, 180):
        with facing(b, angle, out=0.88):
            for k in range(40):  # eggs, each of them round
                x = -5.35 + 10.7 * (k + 0.5) / 40
                b.tint = tuple((0.80 + 0.15 * (k % 3) / 2) * t for t in cream)
                tube(b, "carved", [(x, 0.0, 0.62), (x, -0.05, 0.72), (x, -0.10, 0.95), (x, -0.11, 1.12), (x, -0.06, 1.22)], [0.02, (0.07, 0.06), (0.10, 0.09), (0.105, 0.09), (0.09, 0.05)])
            b.tint = (0.75, 0.55, 0.25)
            batten(b, "gold", (-5.5, 1.30), (5.5, 1.30), 0.05, 0.10, ends=False)
            b.tint = red
            batten(b, "carved", (-5.6, 0.55), (5.6, 0.55), 0.10, 0.10, ends=False)
    for s in (-1, 1):  # the capitals: a bolster on each corner, rolled like a scroll
        for q in (-1, 1):
            b.tint = cream
            tube(b, "carved", [(s * x, q * 0.78, 1.0) for x in (5.55, 5.62, 5.80, 6.02, 6.08)], [0.24, 0.31, 0.25, 0.31, 0.29], 14, (0, 1, 0))
            with facing(b, 90 * s, s * 6.08, q * 0.78, 1.0):
                b.tint = tuple(0.75 * t for t in cream)
                tube(b, "carved", curl(0, 0, 0.26, 90, 2.0 * q * s, 18, -0.01), [0.035] * 12 + [0.028] * 7, 4, (0, 1, 0))
                ball(b, "carved", (0, -0.02, 0), 0.055)
        b.tint = cream
        b.box("carved", (min(s * 5.6, s * 6.04), -0.8, 1.16), (max(s * 5.6, s * 6.04), 0.8, 1.30), bottom=True)
        b.box("carved", (min(s * 5.6, s * 5.98), -0.5, 0.60), (max(s * 5.6, s * 5.98), 0.5, 1.16))
        for y in (-0.28, 0, 0.28):
            tube(b, "carved", [(s * 6.00, y, 0.66), (s * 6.06, y, 0.90), (s * 6.04, y, 1.12)], [(0.02, 0.03), (0.07, 0.10), (0.05, 0.08)])
    b.tint = red
    tapered(b, "carved", (-5.9, -0.92, 5.9, 0.92), 1.33, (-half, -1.1, half, 1.1), 1.42, top=False)
    b.box("carved", (-half, -1.1, 1.42), (half, 1.1, 1.57))
    b.tint = (0.16, 0.11, 0.10)
    b.box("carved", (-6.0, -0.91, 1.57), (6.0, 0.91, 1.574))
    b.tint = tuple(1.2 * t for t in red)
    b.box("carved", (-5.95, -0.86, 1.57), (5.95, 0.86, 1.59))
    b.tint = 1.0
