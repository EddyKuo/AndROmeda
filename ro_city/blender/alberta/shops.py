"""Alberta's shops: the tool shop (도구점)."""
from builder import turn
from prontera import kit

from . import stands_for
from .look import GLASS, band, box_dormer, gable_end, hex_tower, wall


def storeys(b, a, c, top, holes, split=5.5, **more):
    """A wall in two lifts so that windows may stand above one another (kit.holed takes one row)."""
    wall(b, a, c, 0, split, [h for h in holes if h[2] < split], **more)
    wall(b, a, c, split, top, [h for h in holes if h[2] >= split], plinth=0, **more)


@stands_for("도구점")
def tool_shop(b):
    """A tall house with a saltbox roof falling to the east, a porch cut into its front and a lean-to on the west."""
    x0, x1, y0, y1, eave, top = -0.72, 11.0, -8.8, 8.8, 8.34, 15.13
    long = x1 - x0
    # The front as the original's picture draws it: the porch, one window under the sign, two windows and two
    # small arched ones in the gable.
    wall(b, (x0, y0), (x1, y0), 0, eave, [(2.72, 6.72, 0, 5.5, False, "none"), (8.2, 10.2, 2.8, 5.3)])
    gable_end(b, (x0, y0), (x1, y0), [(0, eave), (long, eave), (6.98, top), (0, top)],
              windows=[(1.75, 3.69, 9.5, 12.0, False), (5.63, 7.49, 9.5, 12.0, False), (3.27, 3.92, 13.2, 14.1, True),
                       (5.52, 6.17, 13.2, 14.1, True)])
    with b.within(turn(0, 0, y0)):  # the shop's sign, cut from the original's picture, on an iron bracket
        b.face("al_sign_tool", [(6.9, -0.22, 5.8), (10.0, -0.22, 5.8), (10.0, -0.22, 8.4), (6.9, -0.22, 8.4)],
               [(0, 0), (1, 0), (1, 1), (0, 1)])
        b.box("al_brown_wood", (6.85, -0.2, 5.75), (10.05, -0.12, 8.45))
        for x in (7.4, 9.5):
            b.beam("al_steel", (x, 0.0, 8.6), (x, -0.2, 8.6), 0.06, 0.06)
    storeys(b, (x1, y0), (x1, y1), eave, [(3.0, 4.3, 1.6, 3.3), (8.2, 9.5, 1.6, 3.3), (13.3, 14.6, 1.6, 3.3),
                                         (3.0, 4.3, 5.6, 7.3), (8.2, 9.5, 5.6, 7.3), (13.3, 14.6, 5.6, 7.3)])
    storeys(b, (x1, y1), (x0, y1), eave, [(2.4, 3.6, 1.6, 3.3), (6.0, 7.2, 1.6, 3.3), (2.4, 3.6, 5.6, 7.3), (6.0, 7.2, 5.6, 7.3),
                                         (9.4, 10.6, 5.6, 7.3)])
    gable_end(b, (x1, y1), (x0, y1), [(0, eave), (long, eave), (long, top), (long - 6.98, top)],
              windows=[(7.0, 8.2, 10.2, 12.0, False), (9.4, 10.6, 10.2, 12.0, False)])
    wall(b, (x0, y1), (x0, y0), 8.3, top, [(4.4, 5.8, 10.2, 12.0), (11.8, 13.2, 10.2, 12.0)], plinth=0)
    # The porch: its sides and back, the door at the back.
    for a, c in (((6.0, y0), (6.0, -5.8)), ((2.0, -5.8), (2.0, y0))):
        wall(b, a, c, 0, 5.5, plinth=0, quoins=(False, False), inset=0)
    wall(b, (6.0, -5.8), (2.0, -5.8), 0, 5.5, [(1.0, 3.0, 0, 3.6, False, "brown")], plinth=0, quoins=(False, False), inset=0)
    b.face("al_trim", [(2.0, y0, 5.5), (2.0, -5.8, 5.5), (6.0, -5.8, 5.5), (6.0, y0, 5.5)])
    # The lean-to on the west.
    w0, w1 = -5.51, -0.72
    wall(b, (w0, -8.05), (w1, -8.05), 0, 5.88, [(1.39, 3.45, 2.3, 5.2)])
    gable_end(b, (w0, -8.05), (w1, -8.05), [(0, 5.88), (w1 - w0, 5.88), (w1 - w0, 8.55)])
    wall(b, (w1, 8.05), (w0, 8.05), 0, 5.88, [(1.8, 3.2, 1.6, 3.3)])
    gable_end(b, (w1, 8.05), (w0, 8.05), [(0, 5.88), (w1 - w0, 5.88), (0, 8.55)])
    wall(b, (w0, 8.05), (w0, -8.05), 0, 5.88, [(2.5, 3.8, 1.6, 3.3), (7.4, 8.7, 1.6, 3.3), (12.3, 13.6, 1.6, 3.3)])
    with b.within(turn(90)):  # local x is north, local y is west
        kit.roof(b, -8.4, 8.4, [(0.72, 8.6), (6.2, 5.78)], "al_roof", seed=31, barge="al_blue_wood", top=False)
        kit.roof(b, -9.11, 9.11, [(-11.62, 8.30), (-6.53, 15.62), (1.29, 15.62)], "al_roof", seed=33, barge="al_blue_wood")
        box_dormer(b, 1.85, 5.86, -10.16, -8.4, 8.97, 11.3)


@stands_for("무기점")
def weapon_shop(b):
    """Six-sided: a storey with pilasters at the corners and a porch to the south, a leaning upper storey
    with paired windows, a slate roof and a small lantern."""
    import math

    from mathutils import Matrix
    x, y, r = 0.05, -0.09, 4.25
    corners = kit.ring(6, r, 0, x, y)
    for k in range(6):  # edge k looks to 30 + 60k degrees; edge 4 is the front
        a, c = corners[k], corners[(k + 1) % 6]
        holes = [(0.82, 3.43, 0, 4.1, True, "none")] if k == 4 else [(1.45, 2.8, 1.4, 3.6, True)]
        wall(b, a, c, 0, 4.7, holes, quoins=(False, False), inset=0)
    for p, q in (((x + 1.3, y - 3.68), (x + 1.3, 0.7)), ((x - 1.3, 0.7), (x - 1.3, y - 3.68))):
        wall(b, p, q, 0, 4.1, plinth=0, quoins=(False, False), inset=0)
    wall(b, (x + 1.3, 0.7), (x - 1.3, 0.7), 0, 4.1, [(0.35, 2.25, 0, 3.2, True, "door")], plinth=0, quoins=(False, False), inset=0)
    b.face("al_trim", [(x - 1.3, y - 3.68, 4.1), (x - 1.3, 0.7, 4.1), (x + 1.3, 0.7, 4.1), (x + 1.3, y - 3.68, 4.1)])
    b.face("al_stone", [(x - 1.3, y - 3.68, 0.02), (x + 1.3, y - 3.68, 0.02), (x + 1.3, 0.7, 0.02), (x - 1.3, 0.7, 0.02)])
    for px, py in corners:  # the pilasters
        b.lathe("al_trim", [(0.62, 0), (0.62, 0.5), (0.55, 0.6), (0.55, 4.3), (0.66, 4.45), (0.66, 4.6), (0.0, 4.6)], 6, px, py,
                caps=False)
    band(b, 6, r, 4.55, 0.22, x, y)
    # The leaning upper storey and its paired windows.
    kit.drum(b, "al_wall", 6, [(5.17, 4.68), (4.42, 7.33)], x, y, 0, cap=False)
    lean = math.atan((5.17 - 4.42) / (7.33 - 4.68))
    for face in range(6):
        with b.within(turn(90 + (face + 0.5) * 60, x, y) @ Matrix.Translation((0, -5.17 * math.cos(math.pi / 6), 4.68))
                      @ Matrix.Rotation(-lean, 4, "X")):
            for cx in (-0.62, 0.62):
                kit.window(b, cx - 0.4, cx + 0.4, 0.55, 2.15, True, glass=GLASS, frame="al_blue_wood", y=-0.05, deep=0.06,
                           thick=0.08)
    band(b, 6, 4.42, 7.2, 0.18, x, y, out=0.15)
    kit.round_roof(b, 6, [(4.62, 7.33), (1.2, 8.89)], "al_roof", x, y, start=0, seed=41)
    hex_tower(b, (x, y), 1.2, 8.8, 10.05, [(f, 0.4, 9.15, 9.85, True) for f in range(6)])
    kit.round_roof(b, 6, [(1.62, 10.0), (1.3, 11.02), (0.08, 11.93)], "al_roof", x, y, start=0, seed=43)
    b.lathe("al_brass", [(0.1, 11.9), (0.08, 12.2), (0.12, 12.3), (0.0, 12.45)], 8, x, y)


@stands_for("여관")
def inn(b):
    """Three six-sided bodies side by side under slate roofs, the middle one deeper with a white tower on its roof
    and the door up two steps in a deep porch."""
    for sx in (-5.78, 5.78):  # the side bodies, each with a small lantern on top
        x, y = sx, -1.76
        faces = (2, 3, 4) if sx < 0 else (0, 4, 5)
        hex_tower(b, (x, y), 3.52, 1.51, 7.3, [(f, 1.3, 2.6, 4.6, False) for f in faces])
        kit.drum(b, "al_stone", 6, [(2.66, 0), (2.66, 0.58), (3.52, 1.51)], x, y, 0, cap=False)  # drawn in at the foot
        band(b, 6, 3.52, 6.95, 0.3, x, y)
        kit.round_roof(b, 6, [(4.1, 6.99), (1.38, 10.4)], "al_roof", x, y, start=0, seed=51)
        kit.drum(b, "al_wall", 6, [(1.38, 10.3), (1.26, 11.64)], x, y, 0, cap=False)
        kit.round_roof(b, 6, [(1.32, 11.6), (0.64, 12.65), (0.0, 12.7)], "al_roof", x, y, start=0, seed=53)
    x, y, r = 0.0, 1.22, 4.1
    corners = kit.ring(6, r, 0, x, y)
    for k in range(6):
        a, c = corners[k], corners[(k + 1) % 6]
        holes = {4: [(0.65, 3.45, 0.9, 4.9, False, "none")], 1: [(1.4, 2.7, 2.6, 4.6)]}.get(k, [])
        wall(b, a, c, 0, 7.3, holes, quoins=(False, False), inset=0)
    for p, q in (((1.4, -2.33), (1.4, -0.3)), ((-1.4, -0.3), (-1.4, -2.33))):
        wall(b, p, q, 0.9, 4.9, plinth=0, quoins=(False, False), inset=0)
    wall(b, (1.4, -0.3), (-1.4, -0.3), 0.9, 4.9, [(0.3, 2.5, 0.93, 4.2, True, "door")], plinth=0, quoins=(False, False), inset=0)
    b.face("al_trim", [(-1.4, -2.33, 4.9), (-1.4, -0.3, 4.9), (1.4, -0.3, 4.9), (1.4, -2.33, 4.9)])
    b.box("al_stone", (-1.4, -2.33, 0), (1.4, -0.3, 0.93), bottom=False)
    b.box("al_stone", (-4.3, -3.6, 0), (4.3, -2.33, 0.31), bottom=False)
    b.box("al_stone", (-4.2, -3.28, 0.31), (4.2, -2.33, 0.63), bottom=False)
    with b.within(turn(0, 0, -2.33)):  # a window over the porch
        kit.window(b, -0.6, 0.6, 5.4, 6.6, True, glass=GLASS, frame="al_brown_wood", y=-0.05, deep=0.06, thick=0.09)
    band(b, 6, r, 6.95, 0.3, x, y)
    kit.round_roof(b, 6, [(4.7, 6.99), (2.05, 10.4)], "al_roof", x, y, start=0, seed=55)
    # The white tower on the middle roof.
    kit.drum(b, "al_wall", 6, [(2.05, 10.3), (1.75, 15.6)], x, y, 0, cap=False)
    for f in (4, 1):
        def draw(span):
            kit.window(b, -0.42, 0.42, 12.4, 14.4, True, glass=GLASS, frame="al_brown_wood", y=-0.05, deep=0.06, thick=0.08)
        kit.on_drum(b, 6, 1.9, f, draw, x, y, 0)
    band(b, 6, 1.75, 15.45, 0.25, x, y)
    kit.round_roof(b, 6, [(1.9, 15.7), (1.55, 16.87), (0.76, 17.84), (0.0, 17.9)], "al_roof", x, y, start=0, seed=57)
    b.lathe("al_brass", [(0.1, 17.84), (0.08, 18.1), (0.12, 18.2), (0.0, 18.35)], 8, x, y)


@stands_for("상인협회")
def guild(b):
    """A gabled hall at the back, two low wings reaching forward under lean-to roofs, between them a flat-roofed
    porch with a six-sided tower standing on it."""
    # The hall: its gables look north and south.
    wall(b, (4.8, 1.7), (4.8, 5.2), 0, 6.2, [(1.15, 2.35, 2.2, 4.0)])
    wall(b, (4.8, 5.2), (-4.8, 5.2), 0, 6.2, [(1.4, 2.6, 2.2, 4.0), (4.2, 5.4, 2.2, 4.0), (7.0, 8.2, 2.2, 4.0)])
    wall(b, (-4.8, 5.2), (-4.8, 1.7), 0, 6.2, [(1.15, 2.35, 2.2, 4.0)])
    gable = [(0, 6.2), (9.6, 6.2), (6.8, 8.1), (4.8, 10.5), (2.8, 8.1)]
    gable_end(b, (4.8, 5.2), (-4.8, 5.2), gable, windows=[(4.2, 5.4, 7.0, 8.8, True)])
    gable_end(b, (-4.8, 1.7), (4.8, 1.7), gable, windows=[(4.2, 5.4, 7.0, 8.8, True)])
    with b.within(turn(90, 0, 3.45)):  # local x is north, local y west: the ridge runs north-south
        kit.roof(b, -1.95, 1.95, [(-5.4, 5.9), (-2.0, 8.3), (0.0, 10.85), (2.0, 8.3), (5.4, 5.9)], "al_roof", seed=61,
                 barge="al_blue_wood")
    # The wings, their walls falling from 6.2 at the hall to 4.3 at the front.
    for s in (-1, 1):
        o, i = 4.8 * s, 2.4 * s
        outer = ((o, 1.7), (o, -6.0)) if s < 0 else ((o, -6.0), (o, 1.7))
        inner = ((i, -6.0), (i, 1.7)) if s < 0 else ((i, 1.7), (i, -6.0))
        wall(b, *outer, 0, 4.3, [(1.6, 2.8, 1.6, 3.4), (4.9, 6.1, 1.6, 3.4)], quoins=(True, False))
        wall(b, *inner, 0, 4.3, [(0.8, 2.0, 1.6, 3.4)] if s < 0 else [(5.7, 6.9, 1.6, 3.4)], quoins=(False, True))
        for a, c in (outer, inner):
            up = (0, 4.3), (7.7, 4.3), (7.7, 6.2)
            gable_end(b, a, c, up if a[1] < c[1] else [(0, 4.3), (7.7, 4.3), (0, 6.2)])
        front = ((-4.8, -6.0), (-2.4, -6.0)) if s < 0 else ((2.4, -6.0), (4.8, -6.0))
        wall(b, *front, 0, 4.3, [(0.7, 1.7, 1.6, 3.4)], quoins=(s > 0, s < 0))
        x0, x1 = sorted((o, i))
        # A plastered roof, as the original paints it, with a moulded edge.
        b.face("al_trim", [(x0 - 0.1, -6.08, 4.3), (x1 + 0.1, -6.08, 4.3), (x1 + 0.1, 1.7, 6.2), (x0 - 0.1, 1.7, 6.2)])
        b.box("al_trim", (x0 - 0.12, -6.12, 4.1), (x1 + 0.12, -5.95, 4.38))
    # The porch between the wings and its flat roof.
    wall(b, (-2.4, -3.3), (2.4, -3.3), 0, 4.3, [(1.1, 3.7, 0, 3.8, True, "none")], plinth=0, quoins=(False, False), inset=0)
    # The door stands 0.1 further back than the original's: people stand in the porch 0.4 from it.
    for p, q in (((1.3, -3.3), (1.3, -0.8)), ((-1.3, -0.8), (-1.3, -3.3))):
        wall(b, p, q, 0, 3.8, plinth=0, quoins=(False, False), inset=0)
    wall(b, (1.3, -0.8), (-1.3, -0.8), 0, 3.8, [(0.35, 2.25, 0, 3.0, True, "door")], plinth=0, quoins=(False, False), inset=0)
    b.face("al_trim", [(-1.3, -3.3, 3.8), (-1.3, -0.8, 3.8), (1.3, -0.8, 3.8), (1.3, -3.3, 3.8)])
    b.box("al_trim", (-2.5, -3.4, 4.15), (2.5, 1.7, 4.4), bottom=True)
    # The tower on the porch roof.
    x, y = -0.05, -0.8
    hex_tower(b, (x, y), 1.95, 4.3, 8.6, [(f, 0.7, 5.6, 7.6, True) for f in (3, 4, 5, 0, 2)])
    band(b, 6, 1.95, 8.35, 0.25, x, y)
    kit.round_roof(b, 6, [(2.5, 8.6), (1.4, 10.4), (0.7, 11.15)], "al_roof", x, y, start=0, seed=67)
    hex_tower(b, (x, y), 0.65, 11.05, 11.7, [])
    kit.round_roof(b, 6, [(0.8, 11.7), (0.0, 12.1)], "al_roof", x, y, start=0, seed=69)
