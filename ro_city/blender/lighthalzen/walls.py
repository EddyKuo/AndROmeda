"""The town wall, the headquarters' wall and its pillars, kerbs, stone ledges, tree pits and iron railings."""
import math

from mathutils import Matrix, Vector

import builder

from . import stands_for
from .kit import ball, drum, same_size, stack, tube

builder.ALIAS.update({
    "lhz_wallstone": ("lhz_stone", (0.86, 0.88, 0.80)),   # the town wall's greyer, mossier ashlar (lt_o004)
    "lhz_hqstone": ("lhz_stone", (1.0, 0.99, 0.95)),      # the headquarters' pale stone (lh_bw*, cc_castle*)
})
same_size("lhz_wallstone", "lhz_hqstone")
builder.PLAIN.update({"lhz_flag": ((0.50, 0.25, 0.18), 1, 0)})  # the pale salmon pennants of lt_o002


def railing(b, x0, x1, z, high=1.1, gap=0.24, y=0.0, spear=True):
    """A cast-iron fence along x on y: pickets with spear heads between a low and a high rail."""
    n = max(1, round((x1 - x0) / gap))
    for i in range(n + 1):
        x = x0 + (x1 - x0) * i / n
        b.box("lhz_iron", (x - 0.02, y - 0.02, z), (x + 0.02, y + 0.02, z + high), top=not spear)
        if spear:
            tip = z + high + 0.16
            e = 0.035  # thin: the walk check looks 0.4 cells either side of a cell's middle
            for a, c in (((x - e, y - e), (x + e, y - e)), ((x + e, y - e), (x + e, y + e)),
                         ((x + e, y + e), (x - e, y + e)), ((x - e, y + e), (x - e, y - e))):
                b.face("lhz_iron", [(*a, z + high), (*c, z + high), (x, y, tip)])
    for h in (0.12, high - 0.12):
        b.box("lhz_iron", (x0, y - 0.025, z + h - 0.04), (x1, y + 0.025, z + h + 0.04), bottom=True)
    # a ring between the rails in every other bay
    for i in range(0, n, 2):
        x = x0 + (x1 - x0) * (i + 0.5) / n
        tube(b, "lhz_iron", [(x + 0.08 * math.cos(a), y, z + high * 0.55 + 0.08 * math.sin(a)) for a in
                             (k * math.pi / 3 for k in range(7))], 0.015, 3, caps=False)


def ashlar(b, mat, x0, x1, y0, y1, z0, z1, plinth=0.6, coping=True):
    """A wall of dressed stone with a darker plinth and a coping that sheds the rain."""
    b.box("lhz_darkstone", (x0 - 0.06, y0 - 0.06, z0), (x1 + 0.06, y1 + 0.06, z0 + plinth), top=False)  # hollow, as the originals are
    b.box(mat, (x0, y0, z0 + plinth), (x1, y1, z1), top=not coping)
    if coping:
        b.box("lhz_trim", (x0 - 0.12, y0 - 0.12, z1), (x1 + 0.12, y1 + 0.12, z1 + 0.16), bottom=True)
        b.box("lhz_trim", (x0 - 0.04, y0 - 0.04, z1 + 0.16), (x1 + 0.04, y1 + 0.04, z1 + 0.3))


def flag(b, x, z, w=2.2, h=1.6):
    """A pennant on its pole, waving."""
    tube(b, "lhz_iron", [(x, 0, z - 2.4), (x, 0, z + 0.15)], 0.05, 5)
    ball(b, "lhz_bronze", (x, 0, z + 0.22), 0.09)
    with b.moving("cloth", (x, 0, z), (0, 1, 0), 1.4, ((0.12, w),)):
        cols = 6
        for i in range(cols):
            u0, u1 = i / cols, (i + 1) / cols
            e0, e1 = h * (1 - 0.4 * u0) / 2, h * (1 - 0.4 * u1) / 2  # narrower towards its end
            pts = [(x + u0 * w, 0, z - e0), (x + u1 * w, 0, z - e1), (x + u1 * w, 0, z + e1), (x + u0 * w, 0, z + e0)]
            b.face("lhz_flag", pts)
            b.face("lhz_flag", [(p[0], 0.01, p[2]) for p in reversed(pts)])


def pillar(b, x, top, mat, r=0.9):
    """The wall's octagonal pillar: a shaft, a moulded cap, a pyramid, a flag."""
    drum(b, "lhz_darkstone", 8, [(r + 0.08, 0), (r + 0.08, 0.6), (r, 0.7)], x, 0, cap=False)
    drum(b, mat, 8, [(r, 0.7), (r, top - 0.1)], x, 0, cap=False)
    drum(b, "lhz_trim", 8, [(r, top - 0.1), (r + 0.12, top), (r + 0.12, top + 0.25), (r + 0.06, top + 0.32), (r + 0.06, top + 0.6),
                            (r + 0.14, top + 0.68), (r + 0.1, top + 0.72)], x, 0, cap=False)
    drum(b, "lhz_zinc", 8, [(r + 0.1, top + 0.72), (0.12, top + 2.1), (0.0, top + 2.2)], x, 0)
    flag(b, x, top + 4.1)


@stands_for("마을외벽01")
def town_wall(b):
    """Six cells of the town wall: ashlar, a coping, an iron railing along its top (lt_o003, lt_o004)."""
    ashlar(b, "lhz_wallstone", -3.0, 3.0, -0.5, 0.5, 0.0, 5.85)
    railing(b, -3.0, 3.0, 6.15, 1.0)


@stands_for("마을외벽02")
def town_wall_corner(b):
    """The wall turning a corner on a quarter circle, from the west to the north."""
    path = [Vector(p) for p in ((-1.7, -1.0, 0), (0.3, -1.0, 0), (0.75, -0.85, 0), (1.05, -0.5, 0), (1.2, -0.05, 0), (1.2, 1.5, 0))]
    for (z0, z1, out, mat) in ((0.0, 0.6, 0.56, "lhz_darkstone"), (0.6, 5.85, 0.5, "lhz_wallstone"), (5.85, 6.01, 0.62, "lhz_trim"),
                               (6.01, 6.15, 0.54, "lhz_trim")):
        b.sweep(mat, [p + Vector((0, 0, z0)) for p in path], [(-out, 0, z0 / 6), (-out, z1 - z0, z1 / 6), (out, z1 - z0, (z1 + 2 * out) / 6), (out, 0, (2 * z1 - z0 + 2 * out) / 6)])
    for p, q in zip(path, path[1:]):
        d = q - p
        with b.within(Matrix.Translation(p) @ Matrix.Rotation(math.atan2(d.y, d.x), 4, "Z")):
            railing(b, 0, d.length, 6.15, 1.0, gap=0.26)


@stands_for("마을외벽기둥")
def town_wall_pillar(b):
    pillar(b, -0.6, 6.0, "lhz_wallstone", 0.95)


# Not in use: the refined original keeps its carved rosettes, which this plain panel lost (shots/sheet_day.jpg).
def hq_wall(b):
    """The headquarters' wall: a carved panel of pale stone in a frame, a thinner bay beside it, railings on both."""
    ashlar(b, "lhz_hqstone", -1.3, 2.7, -0.46, 0.46, 0.0, 5.85)  # the original's 0.5, less the frame's depth
    ashlar(b, "lhz_hqstone", -2.7, -1.3, -0.3, 0.3, 0.0, 5.65)
    # the raised frame and its square boss, both faces
    for s in (-1, 1):
        y = s * 0.46
        lo, hi = (y - 0.04, y) if s < 0 else (y, y + 0.04)
        for a, c in (((-0.9, 1.2), (2.3, 1.4)), ((-0.9, 4.9), (2.3, 5.1)), ((-0.9, 1.2), (-0.7, 5.1)), ((2.1, 1.2), (2.3, 5.1))):
            b.box("lhz_trim", (a[0], lo, a[1]), (c[0], hi, c[1]), bottom=True)
        b.box("lhz_trim", (0.2, lo, 2.5), (1.2, hi, 3.8), bottom=True)
    railing(b, -1.3, 2.7, 6.15, 1.0)
    railing(b, -2.7, -1.3, 5.95, 1.0)


# Not in use, for the same reason as hq_wall.
def hq_pillar(b):
    pillar(b, -0.45, 6.1, "lhz_hqstone", 0.72)


@stands_for("모체01", "모체02")
def hq_railing(b):
    """A free-standing iron railing, 6 or 12 cells."""
    half = 3.0 if b.model == "모체01" else 6.0
    railing(b, -half, half, 0.0, 1.0, gap=0.25)


@stands_for("모체03", symmetric=True)
def hq_slab(b):
    """A long kerb slab of the headquarters' paving."""
    b.box("lhz_hqstone", (-4.0, -0.6, -0.3), (4.0, 0.6, 0.38))
    b.box("lhz_trim", (-4.0, -0.66, 0.38), (4.0, 0.66, 0.5))


@stands_for("모체04", symmetric=True)
def hq_column(b):
    """A round column on a square base under an octagonal capital (cc_castle13)."""
    b.box("lhz_darkstone", (-0.6, -0.5, 0), (0.6, 0.5, 0.55))
    b.lathe("lhz_hqstone", [(0.46, 0.55), (0.46, 0.65), (0.40, 0.75), (0.36, 0.85), (0.34, 3.6), (0.38, 3.7), (0.38, 3.8)], 12)
    drum(b, "lhz_trim", 8, [(0.42, 3.8), (0.55, 4.1), (0.6, 4.25), (0.6, 4.45), (0.5, 4.55), (0.5, 4.7)])


@stands_for("모체05", symmetric=True)
def hq_post(b):
    """A tall square post with sunk, carved panels (cc_castle11)."""
    b.box("lhz_darkstone", (-0.56, -0.56, 0), (0.56, 0.56, 0.7))
    b.box("lhz_hqstone", (-0.5, -0.5, 0.7), (0.5, 0.5, 6.25), top=False)
    stack(b, "lhz_trim", 1.0, 1.0, [(0.0, 6.25), (0.08, 6.32), (0.08, 6.5), (0.03, 6.6)], top=True)
    for k in range(4):
        with b.within(builder.turn(90 * k)):
            for z0, z1 in ((1.1, 3.5), (3.8, 5.9)):
                for a, c in (((-0.36, z0), (0.36, z0 + 0.1)), ((-0.36, z1 - 0.1), (0.36, z1)), ((-0.36, z0), (-0.26, z1)), ((0.26, z0), (0.36, z1))):
                    b.box("lhz_trim", (a[0], -0.56, a[1]), (c[0], -0.5, c[1]), bottom=True)
                # a raised tablet inside, with a lozenge in the middle
                m = (z0 + z1) / 2
                b.box("lhz_trim", (-0.16, -0.54, z0 + 0.3), (0.16, -0.5, z1 - 0.3), bottom=True)
                b.face("lhz_trim", [(0, -0.58, m - 0.32), (0.12, -0.56, m), (0, -0.58, m + 0.32), (-0.12, -0.56, m)][::-1])


@stands_for("난간01", "난간02", symmetric=True)
def ledge(b):
    """The low stone ledge round the beds and pools: a moulded cap on a plain body (com_nan)."""
    half = 5.7 if b.model == "난간01" else 2.9
    b.box("lhz_darkstone", (-0.28, -half, -0.2), (0.28, half, 0.5))
    b.box("lhz_trim", (-0.34, -half, 0.5), (0.34, half, 0.7))


@stands_for("유노_블럭", symmetric=True)
def kerb(b):
    """A kerbstone, eight cells long."""
    for i in range(4):  # in four stones
        x0, x1 = -4.0 + 2.0 * i + 0.02, -2.0 + 2.0 * i - 0.02
        with b.within(Matrix.Identity(4)):
            b.box("lhz_greystone", (x0, -0.3, -0.2), (x1, 0.3, 0.4))


@stands_for("나무받침01", "나무받침02", symmetric=True)
def tree_pit(b):
    """A square tree pit: a stone rim round soil and fallen leaves; 02 has a low iron fence round it (lt_tree03)."""
    b.box("leaf_ground", (-1.05, -1.05, -0.2), (1.05, 1.05, 0.12), top=True)
    for k in range(4):
        with b.within(builder.turn(90 * k)):
            b.box("lhz_trim", (-1.2, -1.2, -0.2), (1.05, -1.05, 0.22))
    if b.model == "나무받침02":
        for k in range(4):
            with b.within(builder.turn(90 * k)):
                railing(b, -1.12, 1.12, 0.22, 0.32, gap=0.28, y=-1.12, spear=False)
