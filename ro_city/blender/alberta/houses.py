"""Alberta's homes: 민가1 to 민가4.

Places are cells, read off the original models (originals.py describe and their vertices); windows
sit where the original's pictures draw them (the window boxes of labels/glow.json, carried through the
pictures' coordinates onto the walls).
"""
import math

from mathutils import Matrix, Vector

from builder import turn
from prontera import kit

from . import stands_for
from .look import band, box_dormer, gable_end, hex_tower, wall

def gambrel(b, x0, x1, y0, y1, eave, profile, over, window, end_window, high_window, dormer, west="wall"):
    """A two-storey house under a gambrel roof whose ridge runs east-west, a dormer on each slope.

    profile: (y, z) of the roof from the south eave; over: how far the roof reaches past the gable walls;
    window: (from, to, sill, head) on the long walls, end_window on the east wall's lower storey and
    high_window in its gable, both measured from the south corner; dormer: (from x, to x, front, back) on the south slope.
    """
    mid = (y0 + y1) / 2
    wall(b, (x0, y0), (x1, y0), 0, eave, [window], cornice=0.22)
    wall(b, (x1, y0), (x1, y1), 0, eave, [end_window] if end_window else [], cornice=0.22)
    wall(b, (x1, y1), (x0, y1), 0, eave, [window], cornice=0.22)
    if west == "boards":  # the original's west wall is blue weatherboarding
        boards(b, (x0, y1), (x0, y0), eave)
    else:
        wall(b, (x0, y1), (x0, y0), 0, eave, quoins=(False, False))
    inner = [(y, z) for y, z in profile if y0 + 0.2 < y < y1 - 0.2]
    outline = [(0, eave), (y1 - y0, eave)] + [(y - y0, z - 0.2) for y, z in reversed(inner)]
    gable_end(b, (x1, y0), (x1, y1), outline, windows=[high_window] if high_window else [])
    gable_end(b, (x0, y1), (x0, y0), [(0, eave), (y1 - y0, eave)] + [(y1 - y, z - 0.2) for y, z in inner],
              mat="al_blue_wood" if west == "boards" else "al_wall")
    kit.roof(b, x0 - over, x1 + over, profile, "al_roof", seed=round(x0 * 7) % 97 + 3, barge="al_blue_wood")
    d0, d1, front, back = dormer
    box_dormer(b, d0, d1, front, back, eave + 0.96, eave + 2.75)
    box_dormer(b, d0, d1, 2 * mid - front, 2 * mid - back, eave + 0.96, eave + 2.75, facing=1)


def boards(b, a, c, high):
    """Upright blue boards on a wall from a to c, its outside on the right."""
    a, c = Vector(a), Vector(c)
    long = (c - a).length
    with b.within(turn(math.degrees(math.atan2(c.y - a.y, c.x - a.x)), a.x, a.y) @ Matrix.Translation((0, 0.08, 0))):
        n = max(1, round(long / 0.42))
        for i in range(n):
            p, q = long * i / n, long * (i + 1) / n
            b.tint = 0.85 + 0.25 * ((i * 7919) % 13) / 13
            b.box("al_blue_wood", (p + 0.01, -0.06 - 0.02 * (i % 2), 0), (q - 0.01, 0.0, high), top=False)
        b.tint = 1.0


WING_ROOF = [(-4.37, 5.59), (-3.04, 8.96), (-0.62, 10.86), (1.79, 8.96), (3.12, 5.59)]


def wing(b):
    """The east wing of 민가1: two storeys under a gambrel roof with a dormer on each side; the west one is it turned."""
    gambrel(b, 2.89, 7.91, -3.84, 2.58, 6.02, WING_ROOF, 0.32, (1.25, 3.77, 2.75, 4.45), (1.95, 4.45, 2.3, 4.3),
            (2.0, 4.4, 6.5, 8.1), (4.22, 6.87, -3.81, -2.4))


@stands_for("민가2")
def house_gambrel(b):
    """One storey and an attic under a gambrel roof, like a wing of 민가1; blue boards on the west end."""
    gambrel(b, -2.68, 2.70, -3.22, 3.20, 6.02, [(-3.74, 5.59), (-2.42, 8.96), (0, 10.86), (2.42, 8.96), (3.74, 5.59)], 0.28,
            (1.35, 4.03, 2.75, 4.45), (1.95, 4.45, 2.3, 4.3), (2.1, 4.3, 6.5, 8.1), (-1.24, 1.41, -3.19, -1.8), west="boards")


@stands_for("민가3")
def house_hexagon(b):
    """A six-sided tower house: two storeys with a door, a slate skirt, a narrow top storey and a slate cap."""
    hex_tower(b, (0, 0), 3.10, 0, 7.14, [(4, 1.0, 2.4, 4.0, False), (3, 1.0, 2.4, 4.0, False), (5, 1.0, 2.4, 4.0, False),
                                          (0, 1.0, 2.4, 4.0, False), (2, 1.0, 2.4, 4.0, False), (3, 0.9, 5.0, 6.3, False),
                                          (5, 0.9, 5.0, 6.3, False), (1, 0.9, 5.0, 6.3, False)])
    kit.drum(b, "al_stone", 6, [(3.16, 0), (3.16, 0.55)], 0, 0, 0, cap=False)
    band(b, 6, 3.10, 6.9, 0.25)
    kit.round_roof(b, 6, [(3.28, 7.0), (1.95, 8.56)], "al_roof", start=0, seed=11)
    band(b, 6, 1.95, 8.5, 0.32, mat="carved")
    hex_tower(b, (0, 0), 1.95, 8.56, 12.9, [(f, 0.62, 10.2, 11.8, True) for f in (2, 3, 4, 5, 0)])
    band(b, 6, 1.98, 12.62, 0.42)
    kit.round_roof(b, 6, [(2.30, 12.95), (1.94, 14.29), (0.83, 15.44), (0.12, 15.6)], "al_roof", start=0, seed=13)
    b.lathe("al_brass", [(0.12, 15.58), (0.1, 15.8), (0.14, 15.9), (0.0, 16.05)], 8)


@stands_for("민가4")
def house_vault(b):
    """A low house under a barrel roof inside a parapet, a porch cut into its east end, shutters on the west."""
    x0, x1, y0, y1, top = -5.2, 5.2, -3.53, 3.53, 5.0
    wall(b, (x0, y0), (x1, y0), 0, top, [(2.08, 4.58, 2.0, 3.4), (7.18, 8.42, 2.0, 3.4)])
    wall(b, (x1, y1), (x0, y1), 0, top, [(2.08, 4.58, 2.0, 3.4), (7.18, 8.42, 2.0, 3.4)])
    wall(b, (x0, y1), (x0, y0), 0, top, [(0.83, 2.91, 2.0, 3.45), (4.25, 6.03, 2.0, 3.45)], shutters=True)
    wall(b, (x1, y0), (x1, y1), 0, top, [(2.01, 5.05, 0.28, 3.09, False, "none")])
    for a, c in (((x1, -1.52), (2.31, -1.52)), ((2.31, 1.52), (x1, 1.52))):  # the porch: sides, back with the door, a step
        wall(b, a, c, 0.28, 3.09, plinth=0, quoins=(False, False), inset=0)
    wall(b, (2.31, -1.52), (2.31, 1.52), 0.28, 3.09, [(0.62, 2.42, 0.28, 2.9, False, "door")], plinth=0, quoins=(False, False),
         inset=0)
    b.box("al_stone", (2.31, -1.52, 0), (x1 - 0.08, 1.52, 0.28))
    b.face("al_trim", [(2.31, -1.52, 3.09), (2.31, 1.52, 3.09), (x1, 1.52, 3.09), (x1, -1.52, 3.09)])
    # The parapet's coping all round, then the vault behind it.
    for (p, q), (r, s) in (((x0 + 0.08, y0 + 0.08), (x1 - 0.08, y0 + 0.5)), ((x0 + 0.08, y1 - 0.5), (x1 - 0.08, y1 - 0.08)),
                           ((x0 + 0.08, y0 + 0.08), (x0 + 0.5, y1 - 0.08)), ((x1 - 0.5, y0 + 0.08), (x1 - 0.08, y1 - 0.08))):
        b.box("al_trim", (p - 0.1, q - 0.1 if q < 0 else q, top - 0.25), (r + 0.1 if r > 0 else r, s + 0.1 if s > 0 else s, top + 0.05),
              bottom=True)
    b.face("al_stone", [(x0 + 0.5, y0 + 0.5, top - 0.1), (x1 - 0.5, y0 + 0.5, top - 0.1), (x1 - 0.5, y1 - 0.5, top - 0.1),
                        (x0 + 0.5, y1 - 0.5, top - 0.1)])
    vault = [(-3.01, 4.97), (-2.77, 6.06), (-1.99, 7.11), (-0.70, 7.74), (0.70, 7.74), (1.99, 7.11), (2.77, 6.06), (3.01, 4.97)]
    kit.roof(b, -4.68, 4.74, vault, "al_roof", seed=17, barge="al_trim", top=False)
    inner = [(y, z - 0.15) for y, z in vault[1:-1]]
    gable_end(b, (4.6, -3.0), (4.6, 3.0), [(0, 4.97), (6.0, 4.97)] + [(3.0 + y, z) for y, z in reversed(inner)],
              windows=[(2.06, 3.84, 5.2, 7.0, True)], inset=0)
    gable_end(b, (-4.55, 3.0), (-4.55, -3.0), [(0, 4.97), (6.0, 4.97)] + [(3.0 - y, z) for y, z in inner],
              windows=[(2.16, 3.94, 5.2, 7.0, True)], inset=0)


@stands_for("민가1")
def house_tower(b):
    """Two gabled wings either side of a porch, a six-sided tower behind with a slate cap."""
    wing(b)
    with b.within(turn(180, 0, -1.26)):
        wing(b)
    # The porch: a front wall with a deep doorway, the door at its back.
    wall(b, (-3.29, -2.91), (3.23, -2.91), 0, 5.85, [(1.75, 4.84, 0, 4.46, False, "none")], cornice=0.22, quoins=(False, False))
    for x, a, c in ((-1.54, (-1.54, -2.91), (-1.54, -1.10)), (1.55, (1.55, -1.10), (1.55, -2.91))):
        wall(b, a, c, 0, 4.46, plinth=0.4, quoins=(False, False), inset=0)
    b.face("al_trim", [(-1.54, -2.91, 4.46), (1.55, -2.91, 4.46), (1.55, -1.10, 4.46), (-1.54, -1.10, 4.46)][::-1])
    wall(b, (-1.54, -1.10), (1.55, -1.10), 0, 4.46, [(0.55, 2.55, 0, 3.3, False, "brown")], plinth=0.4, quoins=(False, False),
         inset=0)
    with b.within(Matrix.Translation((0, -2.91 + 0.08, 0))):  # brick jambs and lintel round the porch's mouth
        b.tint = (0.62, 0.42, 0.32)
        for x in (-1.54, 1.55 - 0.32):
            b.box("carved", (x - 0.0, -0.06, 0), (x + 0.32, 0.02, 4.46), top=False)
        b.box("carved", (-1.86, -0.06, 4.46), (1.87, 0.02, 4.86), bottom=True)
        b.tint = 1.0
    kit.roof(b, -3.31, 3.33, [(-3.17, 5.47), (-2.06, 8.49), (-0.63, 9.58), (0.80, 8.49), (1.90, 5.47)], "al_roof", seed=5,
             barge="al_blue_wood")
    # The tower: six-sided, a slate skirt at 6.5, a narrower top storey, a moulded band and a cap.
    centre = (0, 1.87)
    hex_tower(b, centre, 2.80, 0, 6.49, [(0, 1.1, 2.6, 4.2, False), (2, 1.1, 2.6, 4.2, False)])
    kit.round_roof(b, 6, [(2.95, 6.40), (1.80, 7.78)], "al_roof", *centre, start=0, seed=7)
    band(b, 6, 1.76, 7.72, 0.32, *centre, mat="carved")
    hex_tower(b, centre, 1.76, 7.78, 11.88, [(f, 0.62, 9.3, 10.8, True) for f in (0, 1, 2, 3, 5)])
    band(b, 6, 1.76, 11.6, 0.28, *centre)
    kit.round_roof(b, 6, [(2.07, 11.73), (1.74, 12.99), (0.72, 14.04), (0.12, 14.3)], "al_roof", *centre, start=0, seed=9)
    b.lathe("al_brass", [(0.12, 14.28), (0.1, 14.5), (0.14, 14.6), (0.0, 14.75)], 8, *centre)
