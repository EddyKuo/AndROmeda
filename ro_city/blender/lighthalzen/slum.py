"""The slum (빈민가) east of the canal: cracked plaster houses under patched roofs of long half-round clay tiles.

The patchwork of red, green, brown and tan tiles tells these houses from the town's slate and zinc at a glance. In
the original every roof of the slum is of tiles, none of sheet metal: busi_minroof, busi_minroof02 and lt_mrf (the
houses here), com_mul1/2 (the mill) and com_sunsul1/2 (the bar), which refine.py does.
"""
import math

from mathutils import Vector

import builder

from . import stands_for
from .kit import drum, rng_for, same_size, screen, stack, tinted, tube

PLASTER, TILE, PLANK, DOOR = "lhz_slumwall", "lhz_tile", "lhz_planks", "lhz_bluedoor"
CLAY = (206, 198, 186)  # the mean of lhz_tile's picture (grade_lighthalzen.py)
builder.ALIAS.update({
    "lhz_slumwall": ("lhz_plaster", (1.0, 1.0, 1.0)),      # busi_min: pale grey limewash (a tint over 1 is cut to 1)
    "lhz_bluedoor": ("lhz_paint", screen(84, 116, 124)),   # busi_mindoor, lt_m003
})
same_size("lhz_slumwall")

# How the roofs are patched, measured on busi_minroof (lt_mrf and busi_minroof02 are the same drawing): the part of
# the picture (left, right, top, bottom) and the colour of the tiles there. SLAB is one flat piece laid over a hole.
BROWN, SLAB = (147, 118, 98), (142, 134, 108)
SOUTH = (  # the picture's upper 60 %: the slopes to the south, the lean-tos
    (0.00, 0.33, 0.03, 0.27, (150, 140, 100)), (0.33, 0.68, 0.03, 0.205, (156, 113, 94)), (0.68, 1.00, 0.03, 0.39, (170, 148, 114)),
    (0.00, 0.16, 0.27, 0.52, (125, 116, 82)), (0.00, 0.16, 0.52, 0.60, (176, 100, 66)), (0.16, 0.34, 0.27, 0.48, (152, 114, 88)),
    (0.34, 0.54, 0.205, 0.48, (150, 124, 104)), (0.54, 0.68, 0.205, 0.52, (156, 114, 92)), (0.68, 1.00, 0.39, 0.52, (158, 112, 84)),
    (0.53, 1.00, 0.52, 0.60, (160, 114, 84)), (0.16, 0.53, 0.48, 0.60, SLAB))
NORTH = (  # its lower part: the slopes to the north
    (0.00, 0.13, 0.62, 0.83, (149, 116, 98)), (0.00, 0.13, 0.83, 0.97, (182, 110, 78)), (0.13, 0.30, 0.62, 0.93, (172, 108, 80)),
    (0.30, 0.48, 0.62, 0.85, (180, 112, 80)), (0.48, 1.00, 0.62, 0.74, (128, 122, 94)), (0.48, 0.75, 0.74, 0.97, (146, 122, 106)),
    (0.75, 1.00, 0.74, 0.97, (156, 116, 90)), (0.13, 0.48, 0.85, 0.97, (146, 108, 92)))
WIDE, LONG = 0.36, 1.8  # a tile, in cells


def tone(colour, k=1.0):
    """The tint for tiles of that colour; deeper than the drawing's, whose furrows darken it, as ours has less of them."""
    return tuple(min(1.0, v ** 1.3 * k) for v in screen(*colour, over=CLAY))


def tiles(b, low, high, rng, patches=SOUTH, u=(0.0, 1.0), holes=(), thick=0.1):
    """A roof slope of half-round tiles. low, high: the eave and the top edge, each (left, right) as seen from
    outside; patches: SOUTH or NORTH; u: the part of the picture from left to right; holes: (left, right, top,
    bottom) in cells along the slope, left open (a dormer)."""
    a, c, d, e = (Vector(p) for p in (*low, high[1], high[0]))
    across, down = c - a, a - e
    wide, long = across.length, down.length
    across, down = across / wide, down / long
    up = across.cross(-down).normalized()
    top, bottom = min(p[2] for p in patches), max(p[3] for p in patches)

    def at(s, t, h):
        return e + across * s + down * t + up * h

    # the boards under the tiles, with their edges
    with tinted(b, tone((74, 60, 48))):
        b.face(TILE, [at(0, long, 0), at(wide, long, 0), at(wide, 0, 0), at(0, 0, 0)])
        b.face(TILE, [at(0, 0, -thick), at(wide, 0, -thick), at(wide, long, -thick), at(0, long, -thick)])
    with tinted(b, tone((132, 104, 84))):
        for (s0, t0), (s1, t1) in (((0, long), (wide, long)), ((wide, long), (wide, 0)), ((0, 0), (0, long))):
            b.face(TILE, [at(s0, t0, -thick), at(s1, t1, -thick), at(s1, t1, 0.05), at(s0, t0, 0.05)])
    ring = [math.pi * k / 5 for k in range(6)]
    columns = round(wide / WIDE)
    w = wide / columns
    for i in range(columns):
        s = (i + 0.5) * w
        where = u[0] + (u[1] - u[0]) * s / wide
        for left, right, v0, v1, colour in patches:
            if colour is SLAB or not left <= where < right:
                continue
            ragged = rng.uniform(-0.05, 0.05)
            t0 = max(0.0, (v0 - top) / (bottom - top) * long + (ragged if v0 > top else 0))
            t1 = (v1 - top) / (bottom - top) * long
            t1 = long + 0.06 + ragged if v1 >= bottom else t1 + rng.uniform(0.02, 0.12)
            n = max(1, round((t1 - t0) / LONG))
            for k in range(n):
                p, q = t0 + (t1 - t0) * k / n, t0 + (t1 - t0) * (k + 1) / n
                if any(h[0] < s < h[1] and p < h[3] and q > h[2] for h in holes):
                    p, q = next(((p, h[2]) if p < h[2] - 0.25 else (h[3], q)) for h in holes if h[0] < s < h[1])
                    if q - p < 0.25:
                        continue
                shade = rng.uniform(0.84, 1.08)
                worn = rng.uniform(0.0, 0.35)  # here and there a tile of the common brown among them
                own = tone([v + (g - v) * worn for v, g in zip(colour, BROWN)], shade)
                turn = rng.uniform(-0.015, 0.015)
                rows = []
                for t, r, h in ((q, w * 0.53, 0.075), (p - (0.08 if k else 0), w * 0.46, 0.01)):
                    rows.append([at(s + turn * (1 if h > 0.05 else -1) - r * math.cos(x), t, h + 0.62 * r * math.sin(x)) for x in ring])
                shift = (rng.random(), rng.random())
                for m in range(5):
                    four = [rows[0][m], rows[0][m + 1], rows[1][m + 1], rows[1][m]]
                    uv = [(shift[0] + x * w / 4.5, shift[1] + y * (q - p) / 3) for x, y in ((m, 0), (m + 1, 0), (m + 1, 1), (m, 1))]
                    # darker in the furrows and where the next tile covers it
                    dark = [(0.22, 0.75, 1.0, 1.0, 0.75, 0.22)[j] * f for j, f in ((m, 1.0), (m + 1, 1.0), (m + 1, 0.72), (m, 0.72))]
                    b.faces.append((TILE, [b.at @ x for x in four], uv, [tuple(v * f for v in own) for f in dark]))
                with tinted(b, tuple(v * 0.32 for v in own)):  # the open end
                    b.face(TILE, rows[0][::-1])
    for left, right, v0, v1, colour in patches:
        if colour is not SLAB:
            continue
        s0, s1 = (min(max((x - u[0]) / (u[1] - u[0]), 0.0), 1.0) * wide for x in (left, right))
        s0, s1 = min(s0, s1), max(s0, s1)
        t0, t1 = ((v - top) / (bottom - top) * long for v in (v0, v1))
        if s1 - s0 < 0.3:
            continue
        with tinted(b, tone(colour)):
            four = [(s0, t1), (s1, t1), (s1, t0 - 0.08), (s0, t0 - 0.08)]
            b.face(TILE, [at(*x, 0.16) for x in four])
            for x, y in zip(four, four[1:] + four[:1]):
                b.face(TILE, [at(*x, 0), at(*y, 0), at(*y, 0.16), at(*x, 0.16)])


def ridge(b, p, q, rng):
    """The half-round tiles along a ridge."""
    p, q = Vector(p), Vector(q)
    n = max(1, round((q - p).length / 0.62))
    for k in range(n):
        a, c = p.lerp(q, k / n), p.lerp(q, (k + 1) / n + 0.06 / (q - p).length)
        with tinted(b, tone((150, 116, 96), rng.uniform(0.75, 1.1))):
            tube(b, TILE, [a, c], [0.2, 0.23], 7, side=(0, 1, 0))


def gable_roof(b, x0, x1, south, top, north, rng, holes=(), mirrored=None):
    """south, top, north: the (y, z) of the two eaves and of the ridge. The picture runs once over each slope, or,
    mirrored = (u, u), over each half of it: from the first u at the west end to the second in the middle and back.
    holes: as tiles() has them, in each half of the south slope."""
    m = (x0 + x1) / 2
    halves = ((x0, m, mirrored), (m, x1, mirrored[::-1])) if mirrored else ((x0, x1, (0.0, 1.0)),)
    for p, q, u in halves:
        tiles(b, ((p, *south), (q, *south)), ((p, *top), (q, *top)), rng, u=u, holes=holes)
        tiles(b, ((q, *north), (p, *north)), ((q, *top), (p, *top)), rng, NORTH, u=u)
    ridge(b, (x0, top[0], top[1] + 0.06), (x1, top[0], top[1] + 0.06), rng)


def walls(b, x0, x1, y0, y1, z0, z1, top=None, north=None, mat=PLASTER, bottom=False):
    """A plaster box without a top; top, the (y, z) of the ridge, closes both x ends up under a gable roof; north:
    the north wall's height where it is not z1."""
    north = north or z1
    corners = [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]
    high = [z1, z1, north, north]
    for i in (0, 2):
        j = i + 1
        b.face(mat, [(*corners[i], z0), (*corners[j], z0), (*corners[j], high[j]), (*corners[i], high[i])])
    peak = [top] if top else []
    b.face(mat, [(x1, y0, z0), (x1, y1, z0), (x1, y1, north), *((x1, *p) for p in peak), (x1, y0, z1)])
    b.face(mat, [(x0, y1, z0), (x0, y0, z0), (x0, y0, z1), *((x0, *p) for p in peak), (x0, y1, north)])
    if bottom:
        b.face(mat, [(x0, y1, z0), (x1, y1, z0), (x1, y0, z0), (x0, y0, z0)])


def shutter_window(b, x, z, w, h, face_y, out=-1, mat=PLANK):
    """A glazed opening (lit at night) with a plank frame and a grille, on the wall at y = face_y, facing -y (out=-1) or +y."""
    y = face_y + out * 0.02
    pts = [(x, y, z), (x + w, y, z), (x + w, y, z + h), (x, y, z + h)]
    b.face("lattice_glass", pts if out < 0 else pts[::-1])  # lit at night, as the original's windows are
    for a, c in (((x - 0.1, z - 0.1), (x + w + 0.1, z)), ((x - 0.1, z + h), (x + w + 0.1, z + h + 0.1)),
                 ((x - 0.1, z), (x, z + h)), ((x + w, z), (x + w + 0.1, z + h))):
        lo, hi = sorted((face_y, face_y + out * 0.04))  # flush: the walk check looks 0.4 cells out
        b.box(mat, (a[0], lo, a[1]), (c[0], hi, c[1]), bottom=True)
    for k in range(1, 4):
        lo, hi = sorted((face_y + out * 0.03, face_y + out * 0.06))
        b.box("lhz_iron", (x + w * k / 4 - 0.025, lo, z), (x + w * k / 4 + 0.025, hi, z + h))


def door(b, x, w, h, face_x, out=1):
    """A blue door on the wall x = face_x facing +x (out=1) or -x."""
    lo, hi = sorted((face_x, face_x + out * 0.08))
    b.box(DOOR, (lo, x, 0), (hi, x + w, h), bottom=False)


@stands_for("빈민민가02")
def slum_house(b):
    """빈민민가02, 15 by 11 cells: a long plaster house with a raised clerestory along its ridge, a lean-to on the
    south, a plank porch on posts to the west, the door at the east gable."""
    rng = rng_for(b)
    # the walls stand a little inside the original's outline (x -4.3..7.1, y -2.8..5.2) and its door is set back
    # to 6.1, as the original's is: the walk check finds the cells right outside them free.
    walls(b, -4.2, 6.1, -2.7, 5.1, 0, 6.0, top=(2.8, 9.1))
    # where busi_min has its windows (pictures/glow.json): two wide low ones and a small one above, on both
    # long sides; on the south the lean-to hides the western one. Only these light up at night.
    for face_y, out in ((5.1, 1), (-2.7, -1)):
        for x0, x1 in (((-3.3, 0.8), (2.4, 5.8)) if out > 0 else ((2.4, 5.8),)):
            shutter_window(b, x0, 1.0, x1 - x0, 1.0, face_y, out=out)
        shutter_window(b, 3.5, 2.6, 1.9, 0.9, face_y, out=out)
    door(b, -0.4, 1.5, 3.6, 6.1)
    gable_roof(b, -4.7, 7.5, (-3.0, 6.0), (2.9, 9.2), (5.4, 6.0), rng, mirrored=(0.0, 0.84))
    # the clerestory on the ridge
    walls(b, -1.0, 5.3, -0.2, 2.9, 7.6, 9.9, top=(2.1, 10.8))
    for x in (-0.4, 2.6):
        shutter_window(b, x, 8.3, 1.4, 0.9, -0.2)
    gable_roof(b, -1.2, 5.5, (-0.35, 9.9), (2.2, 10.9), (3.1, 9.85), rng)
    # the lean-to on the south
    walls(b, -4.0, 1.6, -5.2, -2.7, 0, 3.0, north=4.0)
    shutter_window(b, -3.0, 1.2, 1.8, 1.2, -5.2)
    tiles(b, ((-4.1, -5.4, 3.1), (1.7, -5.4, 3.1)), ((-4.1, -2.7, 4.1), (1.7, -2.7, 4.1)), rng)
    # the porch to the west
    b.box(PLANK, (-7.3, -2.8, 0.0), (-4.3, 3.0, 0.22))
    for y0, y1 in ((-2.7, -2.5), (2.7, 2.8)):  # the original's posts, to the size
        b.box(PLANK, (-7.0, y0, 0.2), (-6.9, y1, 4.9))
    b.beam(PLANK, Vector((-6.9, -2.8, 4.9)), Vector((-6.9, 3.0, 4.9)), 0.22, 0.22)
    tiles(b, ((-7.5, 3.0, 4.95), (-7.5, -2.8, 4.95)), ((-4.25, 3.0, 5.95), (-4.25, -2.8, 5.95)), rng, NORTH)
    door(b, -1.2, 1.4, 3.4, -4.2, out=-1)


@stands_for("빈민민가01")
def stilt_house(b):
    """빈민민가01, 18 by 12 cells: a plaster house on one stone pillar against the hill, reached by a long wooden stair
    from the west; a steep tiled roof with two flap dormers, a chimney, a lower wing to the south-east."""
    rng = rng_for(b)
    with tinted(b, (0.78, 0.74, 0.62)):  # the mossy pillar (lt_m006), widening under the floor
        stack(b, "lhz_darkstone", 1.0, 0.9, [(0, 0), (0, 3.6), (0.33, 5.3)], x=-0.7, y=-0.95)
    # the walls stand 0.15 to 0.2 inside the original's, for the walk check
    walls(b, -1.4, 8.4, -1.9, 5.7, 5.3, 9.7, top=(3.1, 14.5), north=12.0, bottom=True)
    walls(b, 2.4, 8.4, -5.7, -1.9, 5.3, 8.75, north=9.7, bottom=True)
    # the openings where lt_m001..lt_m007 have them (pictures/glow.json), lit at night
    shutter_window(b, -0.2, 7.6, 1.2, 1.2, -1.9)
    shutter_window(b, 3.2, 7.3, 1.3, 1.0, -5.7)
    shutter_window(b, 6.0, 7.2, 2.0, 1.4, -5.7)
    for x in (-0.7, 2.9, 6.3):
        shutter_window(b, x, 9.2, 0.9, 1.1, 5.7, out=1)
    with b.within(builder.turn(90)):  # x runs north, the wall faces west
        shutter_window(b, -1.1, 6.9, 1.3, 1.1, 1.4, out=1)
        shutter_window(b, 1.1, 10.5, 3.6, 1.2, 1.4, out=1)
        shutter_window(b, -4.5, 7.3, 1.3, 0.9, -2.4, out=1)
        b.face("dark", [(4.7, 1.42, 5.85), (2.7, 1.42, 5.85), (2.7, 1.42, 8.7), (4.7, 1.42, 8.7)])  # the doorway
        b.beam(PLANK, Vector((0.9, 1.85, 11.8)), Vector((4.9, 1.85, 11.8)), 0.9, 0.1)  # the loft's awning
    with b.within(builder.turn(-18, -1.4, 4.7)):  # its door, ajar
        b.box(DOOR, (-1.65, -0.05, 5.86), (0.0, 0.05, 8.7), bottom=True)
    slope = math.hypot(5.1, 4.9)
    gable_roof(b, -2.2, 9.0, (-2.0, 9.7), (3.1, 14.6), (6.0, 11.9), rng, holes=((1.85, 3.75, 0.39 * slope, 0.67 * slope),),
               mirrored=(0.0, 1.0))
    for x in (-0.4, 5.2):  # a flap over each opening
        b.face("dark", [(x, -0.25, 11.44), (x + 2.0, -0.25, 11.44), (x + 2.0, 1.1, 12.74), (x, 1.1, 12.74)])
        tiles(b, ((x, -0.7, 12.55), (x + 2.0, -0.7, 12.55)), ((x, 1.15, 12.85), (x + 2.0, 1.15, 12.85)), rng, u=(0.33, 0.69))
    tiles(b, ((2.4, -6.0, 8.75), (8.4, -6.0, 8.75)), ((2.4, -1.95, 9.75), (8.4, -1.95, 9.75)), rng, u=(1.0, 0.0))
    # the chimney: a plastered stack with a brass pipe
    b.box(PLASTER, (6.9, 1.2, 12.6), (8.2, 2.6, 15.3))
    with tinted(b, screen(128, 118, 78)):
        drum(b, "lhz_paint", 8, [(0.42, 15.3), (0.42, 15.5), (0.36, 15.6), (0.3, 17.2), (0.36, 17.28)], x=7.55, y=1.9, cap=False)
    b.face("dark", [(7.55 + 0.33 * math.cos(math.pi * k / 4), 1.9 + 0.33 * math.sin(math.pi * k / 4), 17.2) for k in range(8)])
    # the landing and the stair down to the west, where the original has them (lt_m005): eight steps from the
    # landing at 5.85 down to the ground between two stringers, on two pairs of legs
    b.box(PLANK, (-3.6, 0.1, 5.6), (-1.4, 5.9, 5.85), bottom=True)
    for k in range(8):
        x = -3.6 - 0.675 * (k + 1)
        top = 5.4 if k == 0 else 5.2 - 0.6 * k  # the top step meets the landing's walk height
        b.box(PLANK, (x, 2.2, top - 0.15), (x + 0.75, 5.1, top))
    for y0, y1 in ((1.9, 2.2), (5.1, 5.4)):
        b.beam(PLANK, Vector((-3.6, (y0 + y1) / 2, 5.6)), Vector((-9.0, (y0 + y1) / 2, 0.3)), y1 - y0, 0.4)
    for x0, x1, y0, y1, top in ((-5.5, -5.0, 1.9, 2.4, 3.9), (-5.5, -5.0, 4.8, 5.3, 3.9), (-4.0, -3.4, 4.9, 5.2, 5.6)):
        b.box(PLANK, (x0 + 0.1, y0 + 0.05, 0), (x1 - 0.1, y1 - 0.05, top), top=False)
