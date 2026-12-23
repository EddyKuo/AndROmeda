"""The town houses (민가01): ashlar over an arcaded plinth, arched windows, a curved mansard of blue slate."""
import math

from mathutils import Matrix, Vector

import builder
from prontera.kit import hip_roof, roof

from .kit import TRIM, WALL, arch_windows, cornice, stack, tinted

EAST = 6.6  # the main block's east wall: the original's stands back from its 7.0 below the eaves
SLATE = "roof_slate"  # Prontera's slate, coursed (prontera/kit.py ROOF_ATLAS)
BLUE = (0.78, 0.93, 1.06)  # com_min1..3: a bluer slate than Prontera's


def plinth_arcade(b, x0, x1, z0=0.0, z1=2.9, arches=None):
    """The basement storey's face on y = 0: darker stone with a row of blind arches, a string course on top."""
    b.face("lhz_darkstone", [(x0, 0, z0), (x1, 0, z0), (x1, 0, z1), (x0, 0, z1)])
    n = arches or max(1, round((x1 - x0) / 2.6))
    step = (x1 - x0) / n
    for i in range(n):
        m = x0 + step * (i + 0.5)
        r = step * 0.38
        points = [(m + r * math.cos(math.pi * k / 8), -0.025, z1 - 0.55 - r + r * math.sin(math.pi * k / 8)) for k in range(9)]
        for p, q in zip(points, points[1:]):
            b.beam(TRIM, Vector(p), Vector(q), 0.05, 0.1)
        b.box(TRIM, (m - r - 0.06, -0.05, z0 + 0.3), (m - r + 0.06, 0.0, z1 - 0.55 - r), bottom=True)
        b.box(TRIM, (m + r - 0.06, -0.05, z0 + 0.3), (m + r + 0.06, 0.0, z1 - 0.55 - r), bottom=True)
    b.box(TRIM, (x0 - 0.1, -0.16, z1), (x1 + 0.1, 0.02, z1 + 0.3), bottom=True)


def face(b, x0, x1, y, angle, windows, low=4.1, high=6.9, top=8.3, z0=2.9, arches=None):
    """One side of a storey: arcaded plinth, wall with `windows` arched windows, from x0 to x1 in its own frame."""
    with b.within(builder.turn(angle) @ Matrix.Translation((0, y, 0))):
        plinth_arcade(b, x0, x1, 0.0, z0, arches)
        if windows:
            arch_windows(b, x0, x1, low, high, windows, deep=0.28, z0=z0 + 0.3, z1=top, width=1.55)
        else:
            b.face(WALL, [(x0, 0, z0 + 0.3), (x1, 0, z0 + 0.3), (x1, 0, top), (x0, 0, top)])


def toward(poly, out):
    """The polygon's corners in the order that makes it face `out`."""
    v = [Vector(p) for p in poly]
    normal = Vector()
    for a, c in zip(v, v[1:] + v[:1]):
        normal += a.cross(c)
    return poly if normal.dot(out) > 0 else poly[::-1]


def gable(b, x, profile, facing):
    """The end wall above the eaves under a roof's profile (y, z); facing -1 west, 1 east. A coping follows its edge."""
    base = min(z for _, z in profile)
    points = [(x, y, z) for y, z in profile]
    poly = points + [(x, profile[-1][0], base), (x, profile[0][0], base)]
    poly = [p for i, p in enumerate(poly) if i == 0 or (Vector(p) - Vector(poly[i - 1])).length > 1e-4]
    b.face(WALL, toward(poly, Vector((facing, 0, 0))))
    for p, q in zip(points, points[1:]):
        b.beam(TRIM, Vector(p) + Vector((0, 0, 0.12)), Vector(q) + Vector((0, 0, 0.12)), 0.75, 0.32)


# Not in use: next to the refined original (wood bands, white-rimmed barrel gables, grey-blue slate) this one
# reads plainer and too blue (shots/sheet_day.jpg). Kept to finish later.
def town_house(b):
    """민가01, 24 by 24 cells and 23 high. The main block runs east-west with a curved mansard; a lower wing reaches
    south on the west; a porch with an open stair on the east; a dormer on the crest and a chimney on the wing."""
    # -- walls: the main block (x -12.2..7.0, y -6.9..11.8) and the south wing (x -12.2..-0.9, y -11.8..-6.9)
    face(b, -12.2, -0.9, -11.8, 0, 4)            # the wing's south front
    face(b, -0.9, EAST, -6.9, 0, 2)               # the main block's south side, east of the wing
    face(b, -6.9, 11.8, -EAST, 90, 5)             # east (in a frame turned to face east: x runs north)
    face(b, -EAST, 12.2, -11.8, 180, 6)           # north
    face(b, -11.8, 11.8, -12.2, 270, 7)          # west, wing and block in one
    with b.within(Matrix.Translation((-0.9, 0, 0)) @ builder.turn(90)):
        face(b, -11.8, -6.9, 0, 0, 1)            # the wing's east side
    with b.within(Matrix.Identity(4)):
        cornice(b, EAST + 12.2, 18.7, 8.3, out=0.3, high=0.9, x=(EAST - 12.2) / 2, y=2.45)
        cornice(b, 11.3, 4.9, 8.3, out=0.3, high=0.9, x=-6.55, y=-9.35)
    # -- the main roof: steep slate from both eaves, then a barrel over the middle; gables with white copings
    arc = [(2.45 - 5.75 * math.cos(math.pi * k / 6), 12.6 + 4.6 * math.sin(math.pi * k / 6)) for k in range(7)]
    profile = [(-7.2, 9.2), *arc, (12.1, 9.2)]
    with tinted(b, BLUE):
        roof(b, -11.9, EAST - 0.3, profile, SLATE, seed=3, barge=None, under=WALL)
        # the wing: one slope up from its south eave to the main roof
        roof(b, -12.2, -0.9, [(-12.1, 9.2), (-9.5, 10.9), (-6.6, 12.5)], SLATE, seed=5, barge=None, under=WALL)
    gable(b, -12.2, profile, -1)
    gable(b, EAST, profile, 1)
    gable_wing = [(-11.8, 9.2), (-9.5, 10.9), (-6.6, 12.5), (-6.6, 9.2)]
    b.face(WALL, toward([(-0.9, y, z) for y, z in gable_wing], Vector((1, 0, 0))))
    for (y0, z0), (y1, z1) in zip(gable_wing[:3], gable_wing[1:3]):
        b.beam(TRIM, Vector((-0.9, y0, z0 + 0.12)), Vector((-0.9, y1, z1 + 0.12)), 0.75, 0.32)
    # -- the chimney on the wing and the dormer on the crest
    b.box(WALL, (-9.9, -6.5, 10.6), (-6.7, -3.6, 14.4), top=False)
    stack(b, TRIM, 3.2, 2.9, [(0.0, 14.4), (0.15, 14.5), (0.15, 14.8)], x=-8.3, y=-5.05, top=True)
    b.box("lhz_black", (-9.3, -6.0, 14.8), (-7.3, -4.1, 14.95))
    with b.within(Matrix.Translation((1.4, 2.45, 0))):
        stack(b, WALL, 4.8, 4.9, [(0, 15.8), (0, 19.5)], sides=(False, True, True, True))
        with b.within(Matrix.Translation((0, -2.45, 0))):
            arch_windows(b, -2.4, 2.4, 17.0, 18.9, 1, deep=0.2, z0=15.8, z1=19.5, width=1.9, arched=False)
        cornice(b, 4.8, 4.9, 19.3, out=0.2, high=0.4)
        with tinted(b, BLUE):
            with b.within(Matrix.Translation((0, 0, 0))):
                hip_roof(b, 5.0, 5.1, 19.7, 3.4, over=0.25, inset=2.55, mat=SLATE, seed=7)
    # -- the porch on the east: open to the stair, the door set back at x 7.5, a landing in front of it
    for y0, y1 in ((-1.4, 0.2), (4.8, 6.3)):
        b.box(WALL, (EAST, y0, 0), (9.2, y1, 8.3), top=False)
    b.box(WALL, (EAST, 0.2, 6.8), (9.2, 4.8, 8.3), bottom=True, top=False)  # over the opening
    b.box("lhz_greystone", (EAST, 0.2, 0), (9.2, 4.8, 2.9))                # the landing
    b.box(WALL, (EAST, 0.2, 2.9), (7.5, 4.8, 6.8), top=False)                 # the wall the door is in
    b.face("dark", [(7.52, 1.0, 2.9), (7.52, 4.0, 2.9), (7.52, 4.0, 6.4), (7.52, 1.0, 6.4)])
    for y in (0.8, 4.0):
        b.box(TRIM, (7.5, y, 2.9), (7.56, y + 0.2, 6.6), bottom=True)
    b.box(TRIM, (7.5, 0.8, 6.4), (7.56, 4.2, 6.7), bottom=True)
    cornice(b, 2.6, 7.7, 8.1, out=0.2, high=0.5, x=(EAST + 9.2) / 2, y=2.45)
    with tinted(b, BLUE):
        roof(b, EAST, 9.6, [(-1.8, 8.6), (2.45, 11.2), (6.7, 8.6)], SLATE, seed=9, barge=TRIM, under=WALL)
    steps = 9
    for i in range(steps):  # the stair down to the east, as wide as the opening
        z = 2.9 * (steps - i) / steps
        b.box("lhz_greystone", (9.2 + i * 0.33, 0.2, 0), (9.2 + (i + 1) * 0.33 + 0.05, 4.8, z))
    for y0, y1 in ((0.0, 0.2), (4.8, 5.0)):  # its low side walls, stepping down with it
        for i in range(steps):
            z = 2.9 * (steps - i) / steps + 0.3
            b.box(WALL, (9.2 + i * 0.33, y0, 0), (9.2 + (i + 1) * 0.33 + 0.05, y1, z))
