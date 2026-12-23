"""Alberta's materials and the parts its white harbour houses are made of.

The town is whitewashed walls on a grey stone plinth, small multi-pane windows in dark wooden frames,
blue doors and shutters, and blue slate roofs (light on the houses, deep on the inn and the big
houses); the harbour is grey stone, painted steel and tarred wood. The pictures are Poly Haven
photographs coloured like the original's own (grade_alberta.py).

Units and directions are builder.py's: walk cells, z up, fronts to the south. A wall is drawn in its
own frame (wall()): x along it, its skin on y = 0, the outside towards -y. The skin lies INSET inside
the original's wall, so that what stands out of it (plinth, quoins, sills) stays within the original.
"""
import math
import random

from mathutils import Matrix, Vector

import builder
from builder import turn
from prontera import kit

from . import PICTURES

builder.MATERIALS.update({
    "al_wall": (4, 1), "al_stone": (3, 1), "al_trim": (3, 1), "al_quay": (3, 1), "al_hull": (4, 0.9), "al_deck": (4, 0.9),
    "al_blue_wood": (2, 0.85), "al_brown_wood": (2, 0.85), "al_crane": (3, 0.55), "al_red_metal": (2, 0.55),
    "al_steel": (2, 0.4), "al_roof": (2, 0.75), "al_roof_dark": (2, 0.75),
    "al_door_blue": (1, 0.8), "al_door_brown": (1, 0.8), "al_sign_tool": (1, 0.8), "al_palm_bark": (1, 1),
})
builder.PLAIN.update({
    "al_glass_dark": ((0.03, 0.04, 0.05), 0.2, 0), "al_rope": ((0.30, 0.23, 0.14), 1, 0), "al_sail": ((0.74, 0.68, 0.56), 1, 0),
    "al_tar": ((0.05, 0.04, 0.03), 0.7, 0), "al_brass": ((0.55, 0.40, 0.16), 0.35, 0.7),
})
kit.ROOF_ATLAS["al_roof"] = kit.ROOF_ATLAS["al_roof_dark"] = kit.ROOF_ATLAS["roof_slate"]
# The lighthouse's deep blue slate is the light one darkened by the vertex colour: one 2K picture set fewer to load.
builder.ALIAS["al_roof_dark"] = ("al_roof", (0.55, 0.62, 0.69))
builder.BEVEL.update({"al_stone": 0.05, "al_trim": 0.03, "al_quay": 0.04, "al_brown_wood": 0.02, "al_blue_wood": 0.02,
                      "al_hull": 0.03})
builder.GRIME.update({"al_wall": 0.35, "al_stone": 0.25, "al_trim": 0.2})
# The doors are the original's own drawings (take_pictures.py).
PICTURES.update({
    "al_door_blue": ("al-door", 0.0, 0.0, 0.362, 1.0, 0, 1),
    "al_door_brown": ("al-door", 0.386, 0.0, 0.717, 1.0, 0, 1),
    "al_sign_tool": ("albdo-01", 0.752, 0.492, 0.941, 0.668, 0, 1),  # the tool shop's hanging sign and its board
})

INSET = 0.08   # the skin lies this far inside the original's wall
PLINTH = 0.55  # the grey stone foot of every wall
GLASS = "lattice_glass"
FRAME = "al_brown_wood"


def wall(b, a, c, z0, z1, holes=(), mat="al_wall", plinth=PLINTH, quoins=(True, True), cornice=None, shutters=None, inset=INSET):
    """A whitewashed wall from a to c (x, y), its outside on the right; z1 its top.

    holes: (from, to, sill, head[, arched[, kind]]) along the wall; kind "window" (the default) gets glass
    in a frame, "door" a blue door, "brown" a brown door, "open" stays dark. Returns the frame so that more
    may be put on the wall: with b.within(frame): ...
    """
    a, c = Vector(a), Vector(c)
    long = (c - a).length
    angle = math.degrees(math.atan2(c.y - a.y, c.x - a.x))
    frame = turn(angle, a.x, a.y) @ Matrix.Translation((0, inset, 0))
    with b.within(frame):
        cut = [h[:5] if len(h) > 4 else (*h, False) for h in holes]
        kit.holed(b, mat, 0, long, z0, z1, cut, deep=0.24, jamb="al_trim", back=None)
        for hole in holes:
            x0, x1, low, high = hole[:4]
            arched = len(hole) > 4 and hole[4]
            kind = hole[5] if len(hole) > 5 else "window"
            opening(b, x0, x1, low, high, arched, kind, shutters)
        if plinth:
            foot(b, 0, long, z0, z0 + plinth, [(h[0], h[1]) for h in holes if h[2] < z0 + plinth])
        for end, on in zip((0, long), quoins):
            if on:
                corner_stones(b, end, z0 + plinth, z1, -1 if end else 1)
        if cornice:
            b.box("al_trim", (-0.12, -0.18, z1 - cornice), (long + 0.12, 0.05, z1), bottom=True)
    return frame


def opening(b, x0, x1, low, high, arched, kind, shutters=None):
    if kind == "window":
        kit.window(b, x0, x1, low, high, arched, glass=GLASS, frame=FRAME, deep=0.24, thick=0.1,
                   shutters="al_blue_wood" if shutters else None)
        surround(b, x0, x1, low, high, arched)
    elif kind in ("door", "brown"):
        picture = "al_door_blue" if kind == "door" else "al_door_brown"
        head = kit.head_line(x0, x1, high, arched)
        rim = [(x0, low), *head, (x1, low)]
        b.face(picture, [(p, 0.24, z) for p, z in reversed(rim)], [((p - x0) / (x1 - x0), (z - low) / (high - low)) for p, z in reversed(rim)])
        surround(b, x0, x1, low, high, arched, sill=False)
    elif kind == "none":
        return
    else:  # an open way in: dark inside
        head = kit.head_line(x0, x1, high, arched)
        rim = [(x0, low), *head, (x1, low)]
        b.face("dark", [(p, 0.6, z) for p, z in reversed(rim)])
        surround(b, x0, x1, low, high, arched, sill=False)


def surround(b, x0, x1, low, high, arched, sill=True, width=0.16, out=0.05):
    """A plain band of light stone round an opening, standing a little out of the wall."""
    head = kit.head_line(x0 - width, x1 + width, high + width, arched)
    for (p, pz), (q, qz) in zip(head, head[1:]):
        b.face("al_trim", [(p, -out, pz), (q, -out, qz), (q, -out, qz - width), (p, -out, pz - width)])
    for x in (x0 - width, x1):
        b.box("al_trim", (x, -out, low - (0.12 if sill else 0)), (x + width, 0.02, head[0][1] - width if not arched else high - (x1 - x0) / 2),
              bottom=True, top=False)


def foot(b, x0, x1, z0, z1, gaps=()):
    """The stone plinth along a wall, broken where doors come down."""
    at = x0
    for a, c in sorted(gaps) + [(x1, x1)]:
        if a - 0.18 > at + 0.05:
            b.box("al_stone", (at, -0.05, z0), (a - 0.18, 0.06, z1), bottom=False)
        at = max(at, c + 0.18)


def corner_stones(b, x, z0, z1, toward, size=0.5):
    """Quoins up a corner: long and short stones in turn; toward is +1 from a left end, -1 from a right end."""
    z, i = z0, 0
    while z + size * 0.9 < z1:
        w = 0.75 if i % 2 == 0 else 0.45
        p, q = sorted((x, x + toward * w))
        b.box("al_stone", (p, -0.04, z + 0.02), (q, 0.06, z + size - 0.03), bottom=True)
        z += size
        i += 1


def gable_end(b, a, c, outline, mat="al_wall", inset=INSET, windows=()):
    """The wall under a gable: outline is (x, z) along the wall from a, counter-clockwise from the lower left."""
    a, c = Vector(a), Vector(c)
    angle = math.degrees(math.atan2(c.y - a.y, c.x - a.x))
    with b.within(turn(angle, a.x, a.y) @ Matrix.Translation((0, inset, 0))):
        b.face(mat, [(x, 0, z) for x, z in outline])
        for w in windows:
            x0, x1, low, high = w[:4]
            kit.window(b, x0, x1, low, high, len(w) > 4 and w[4], glass=GLASS, frame=FRAME, y=-0.05, deep=0.08, thick=0.1)
            surround(b, x0, x1, low, high, len(w) > 4 and w[4])


def hex_tower(b, centre, radius, z0, z1, windows=(), mat="al_wall", start=0.0, sides=6):
    """A straight polygonal tower body; windows: (face, width, sill, head, arched). Face 0 looks to start + 180 / sides
    degrees (east is 0, north 90), the others follow counter-clockwise."""
    x, y = centre
    kit.drum(b, mat, sides, [(radius, z0), (radius, z1)], x, y, start, cap=False)
    for face, width, low, high, arched in windows:
        def draw(span, width=width, low=low, high=high, arched=arched):
            kit.window(b, -width / 2, width / 2, low, high, arched, glass=GLASS, frame=FRAME, y=-0.05, deep=0.08, thick=0.09)
            surround(b, -width / 2, width / 2, low, high, arched, width=0.12)
        kit.on_drum(b, sides, radius, face, draw, x, y, start)


def band(b, sides, radius, z, high, x=0.0, y=0.0, start=0.0, mat="al_trim", out=0.12):
    """A moulded ring round a polygonal tower."""
    kit.drum(b, mat, sides, [(radius + out, z), (radius + out, z + high)], x, y, start, cap=False)
    b.face(mat, [(*q, z) for q in reversed(kit.ring(sides, radius + out, start, x, y))])
    b.face(mat, [(*q, z + high) for q in kit.ring(sides, radius + out, start, x, y)])


def box_dormer(b, x0, x1, y_front, y_back, z0, z1, roof="al_roof", facing=-1):
    """A flat-fronted dormer with a small lean-to roof; its front at y_front looks to -y (facing -1) or +y (+1)."""
    with b.within(Matrix.Identity(4) if facing < 0 else turn(180)):
        if facing > 0:
            x0, x1, y_front, y_back = -x1, -x0, -y_front, -y_back
        wall(b, (x0, y_front), (x1, y_front), z0, z1, [(0.45, x1 - x0 - 0.45, z0 + 0.3, z1 - 0.35)], plinth=0, quoins=(False, False),
             inset=0.0)
        for x in (x0, x1):
            side = [(x, y_front, z0), (x, y_back, z0), (x, y_back, z1 + 0.25), (x, y_front, z1)]
            b.face("al_wall", side if x == x1 else side[::-1])
        over = 0.18
        kit.tiles(b, roof, [(x0 - over, y_front - over, z1 - 0.05), (x1 + over, y_front - over, z1 - 0.05),
                            (x1 + over, y_back, z1 + 0.35), (x0 - over, y_back, z1 + 0.35)], seed=round(x0 * 13))


def seeded(*key):
    return random.Random("/".join(str(k) for k in key))
