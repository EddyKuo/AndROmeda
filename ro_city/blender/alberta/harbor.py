"""The harbour: the quay's kerb (블럭), bollards (항구기둥), the crane (크레인), the lighthouse (등대),
the blue fences (울타리) and the doors set on walls (파란문, 벌건문)."""
import math

from mathutils import Matrix

from builder import turn
from prontera import kit

from . import stands_for
from .look import GLASS, seeded


@stands_for("블럭", symmetric=True)
def kerb(b):
    """Eight cells of kerb along the quay's edge: dressed stones, each a little different, inside the original's 0.28 by 0.24."""
    rng = seeded("kerb")
    x = -4.0
    while x < 3.99:
        long = min(4.0 - x, rng.choice((0.8, 1.0, 1.0, 1.2)))
        b.tint = rng.uniform(0.86, 1.06)
        b.box("al_quay", (x + 0.015, -0.13, 0), (x + long - 0.015, 0.13, rng.uniform(0.22, 0.24)))
        x += long
    b.tint = 1.0


@stands_for("항구기둥", symmetric=True)
def bollard(b):
    """A cast mooring post: a six-sided foot with rings, flaring to a broad cap, as the original's 2 by 2."""
    b.lathe("al_stone", [(0.7, 0), (0.7, 0.12), (0.62, 0.16)], 6, caps=True)
    profile = [(0.56, 0.16), (0.56, 0.24), (0.6, 0.27), (0.6, 0.35), (0.56, 0.38), (0.56, 0.52), (0.6, 0.55), (0.6, 0.63),
               (0.56, 0.66), (0.56, 0.80), (0.6, 0.83), (0.6, 0.91), (0.56, 0.94), (0.57, 1.0), (0.72, 1.3), (0.9, 1.7),
               (0.98, 1.86), (0.98, 1.95), (0.9, 2.0), (0.0, 2.04)]
    b.lathe("al_steel", profile, 6, caps=False, start=0.0)
    b.tint = 0.45
    b.lathe("al_steel", [(0.3, 2.04), (0.22, 2.08), (0.0, 2.1)], 6, caps=False)  # the worn boss on top
    b.tint = 1.0


@stands_for("울타리", symmetric=True)
def fence(b):
    """Blue pickets between two rails, the tops dipping between the ends as the original's picture draws them."""
    n = 10
    for i in range(n):
        x = -4.0 + 8.0 * (i + 0.5) / n
        t = abs(x) / 4.0
        high = 3.8 - 0.75 * t * t
        w = 0.48
        rng = seeded("picket", i)
        b.tint = rng.uniform(0.85, 1.05)
        b.box("al_blue_wood", (x - w / 2, -0.06, 0.05), (x + w / 2, 0.0, high - 0.25), top=False)
        b.face("al_blue_wood", [(x - w / 2, -0.06, high - 0.25), (x + w / 2, -0.06, high - 0.25), (x, -0.06, high)])
        b.face("al_blue_wood", [(x + w / 2, 0.0, high - 0.25), (x - w / 2, 0.0, high - 0.25), (x, 0.0, high)])
        for s in (-1, 1):
            b.face("al_blue_wood", [(x + s * w / 2, -0.06, high - 0.25), (x + s * w / 2, 0.0, high - 0.25), (x, 0.0, high), (x, -0.06, high)][::s])
    b.tint = 1.0
    for z in (0.8, 2.45):
        b.box("al_blue_wood", (-3.98, -0.1, z - 0.11), (3.98, -0.06, z + 0.11), bottom=True)
    for x in (-3.9, 3.9):  # nothing north of the original's plane: one stands 0.41 from a cell people walk through
        b.box("al_blue_wood", (x - 0.1, -0.13, 0), (x + 0.1, 0.0, 3.95))


def door_on_wall(b, picture, w, high, top=None):
    """A door drawn by the original, flat on the wall with its picture's relief and a worn step below.

    Nothing stands out above the step: a placement stands 0.41 from a cell people walk through."""
    outline = top or [(-w / 2, 0), (w / 2, 0), (w / 2, high), (-w / 2, high)]
    xs = [x for x, _ in outline]
    zs = [z for _, z in outline]
    b.face(picture, [(x, -0.004, z) for x, z in outline], [((x - min(xs)) / (max(xs) - min(xs)), z / max(zs)) for x, z in outline])
    b.box("al_stone", (-w / 2 - 0.1, -0.12, 0), (w / 2 + 0.1, 0.0, 0.12))


@stands_for("파란문")
def blue_door(b):
    """The blue double door with a pointed top (3 wide, 4 high)."""
    door_on_wall(b, "al_door_blue", 3.0, 4.0, [(-1.5, 0), (1.5, 0), (1.5, 3.1), (0.8, 4.0), (-0.8, 4.0), (-1.5, 3.1)])


@stands_for("벌건문")
def brown_door(b):
    door_on_wall(b, "al_door_brown", 2.1, 3.0)


# --- the crane ----------------------------------------------------------------

def steel(b, a, c, w=0.32, mat="al_crane"):
    b.beam(mat, a, c, w, w)


@stands_for("크레인", symmetric=True)
def crane(b):
    """A lattice tower on a stone foot with steps, a platform halfway, a cab on top and two struts to the north."""
    # The stone foot: four steps up from the south between sloping cheeks, a rim at 2.0 round a floor sunk to 1.6
    # between the legs, all at the original's heights, for people walk on it.
    for i, (y0, y1) in enumerate(((-1.61, -0.66), (-0.66, 0.14), (0.14, 0.94), (0.94, 1.75))):
        b.box("al_quay", (-2.0, y0, 0), (2.0, y1, 0.4 * (i + 1)))
    b.box("al_quay", (-2.0, 1.75, 0), (2.0, 2.15, 2.0))
    b.box("al_quay", (-2.0, 2.15, 0), (2.0, 6.15, 1.6), bottom=False)
    b.box("al_quay", (-2.0, 6.15, 0), (2.0, 6.55, 2.0))
    for x0, x1 in ((-2.4, -2.0), (2.0, 2.4)):
        b.box("al_quay", (x0, 1.75, 0), (x1, 6.55, 2.0))
        b.face("al_stone", [(x0, -1.61, 0.4), (x1, -1.61, 0.4), (x1, 1.75, 2.0), (x0, 1.75, 2.0)])
        b.face("al_stone", [(x0, 1.75, 0), (x0, -1.61, 0), (x0, -1.61, 0.4), (x0, 1.75, 2.0)])
        b.face("al_stone", [(x1, -1.61, 0), (x1, 1.75, 0), (x1, 1.75, 2.0), (x1, -1.61, 0.4)])
        b.face("al_stone", [(x0, -1.61, 0), (x1, -1.61, 0), (x1, -1.61, 0.4), (x0, -1.61, 0.4)])
    # Four legs from the foot to the top deck, narrowing a little.
    feet = [(-1.8, 2.3), (1.8, 2.3), (1.8, 6.0), (-1.8, 6.0)]
    heads = [(-1.4, 2.75), (1.4, 2.75), (1.4, 5.55), (-1.4, 5.55)]
    for (x0, y0), (x1, y1) in zip(feet, heads):
        steel(b, (x0, y0, 1.5), (x1, y1, 13.8), 0.36)
    # Cross bracing on each side, in four bays.
    levels = [2.05, 5.0, 7.6, 10.7, 13.8]

    def at(k, z):
        t = (z - 1.5) / (13.8 - 1.5)
        (x0, y0), (x1, y1) = feet[k], heads[k]
        return (x0 + (x1 - x0) * t, y0 + (y1 - y0) * t, z)
    for k in range(4):
        j = (k + 1) % 4
        for z0, z1 in zip(levels, levels[1:]):
            steel(b, at(k, z0), at(j, z1), 0.14)
            steel(b, at(j, z0), at(k, z1), 0.14)
            steel(b, at(k, z1), at(j, z1), 0.2)
    # The platform halfway and its rail, then the struts down to the north.
    b.box("al_steel", (-2.0, 2.1, 7.3), (2.0, 6.2, 7.5), bottom=True)
    b.box("al_crane", (-2.0, 2.1, 7.5), (2.0, 6.2, 7.62), top=False)
    rail = [(-1.95, 2.15), (1.95, 2.15), (1.95, 6.15), (-1.95, 6.15)]
    for p, q in zip(rail, rail[1:] + rail[:1]):
        steel(b, (*p, 8.6), (*q, 8.6), 0.08)
        for k in range(5):
            t = k / 4
            steel(b, (p[0] + (q[0] - p[0]) * t, p[1] + (q[1] - p[1]) * t, 7.6), (p[0] + (q[0] - p[0]) * t, p[1] + (q[1] - p[1]) * t, 8.6), 0.07)
    for x in (-1.55, 1.55):
        steel(b, (x, 6.2, 7.6), (x, 11.9, 0.4), 0.5)
        steel(b, (x, 9.0, 4.1), (x, 6.2, 4.6), 0.18)
        b.box("al_stone", (x - 0.4, 11.4, 0), (x + 0.4, 14.1, 0.4))
        b.box("al_steel", (x - 0.35, 11.5, 0.4), (x + 0.35, 12.4, 0.55))
    steel(b, (-1.55, 8.8, 4.3), (1.55, 8.8, 4.3), 0.16)
    # The top deck and the cab with its windows and pulleys.
    b.box("al_steel", (-1.7, 2.5, 13.8), (1.7, 5.8, 14.05), bottom=True)
    b.box("al_crane", (-1.72, 2.48, 14.05), (1.72, 5.82, 14.4), top=False)
    b.box("al_red_metal", (-1.1, 3.1, 14.4), (1.1, 5.2, 16.5))
    for y, s in ((3.08, -1), (5.22, 1)):
        with b.within(turn(0 if s < 0 else 180, 0, y)):
            kit.window(b, -0.7, 0.7, 15.0, 16.1, glass=GLASS, frame="al_crane", y=-0.03, deep=0.04, thick=0.06, sill=False)
    b.box("al_red_metal", (-1.2, 3.0, 16.5), (1.2, 5.3, 17.5))
    b.lathe("al_red_metal", [(1.6, 17.5), (1.25, 18.0), (0.0, 18.05)], 4, 0, 4.15, caps=False, start=math.pi / 4)
    for x in (-1.25, 1.25):
        with b.within(Matrix.Translation((x, 4.15, 17.05)) @ Matrix.Rotation(math.pi / 2, 4, "Y")):
            b.lathe("al_steel", [(0.0, -0.15), (0.35, -0.15), (0.35, 0.15), (0.0, 0.15)], 12, caps=False)


# --- the lighthouse ----------------------------------------------------------

@stands_for("등대", symmetric=True)
def lighthouse(b):
    """Six-sided: a battered stone foot with pointed panels, a gallery, a narrow lantern storey with windows, a blue cap."""
    start = 0.0
    kit.drum(b, "al_stone", 6, [(3.90, 0.0), (3.90, 3.16)], start=start, cap=False)
    kit.drum(b, "al_trim", 6, [(3.98, 3.0), (3.98, 3.3)], start=start, cap=False)
    b.face("al_trim", [(*q, 3.3) for q in kit.ring(6, 3.98, start)])
    kit.drum(b, "al_stone", 6, [(3.86, 3.3), (3.22, 9.97)], start=start, cap=False)
    lean = math.atan((3.86 - 3.22) / (9.97 - 3.3))
    apothem = math.cos(math.pi / 6)
    for face in range(6):  # the pointed panels on the battered faces
        with b.within(turn(start + 90 + (face + 0.5) * 60) @ Matrix.Translation((0, -3.86 * apothem, 3.3))
                      @ Matrix.Rotation(-lean, 4, "X")):
            for x0, x1 in ((-1.4, -0.12), (0.12, 1.4)):
                head = kit.head_line(x0, x1, 5.9, "pointed")
                rim = [(x0, 0.35), *head, (x1, 0.35)]
                b.face("al_crane", [(p, -0.01, z) for p, z in reversed(rim)])
                for (p, pz), (q, qz) in zip(rim, rim[1:]):
                    b.beam("al_trim", (p, -0.06, pz), (q, -0.06, qz), 0.14, 0.12)
                b.beam("al_trim", (x0, -0.06, 0.35), (x1, -0.06, 0.35), 0.14, 0.12)
    # The gallery: a moulded ledge on corbels, then the narrow storey.
    kit.drum(b, "al_trim", 6, [(3.22, 9.97), (2.40, 10.59)], start=start, cap=False)
    kit.drum(b, "al_trim", 6, [(2.40, 10.59), (2.85, 11.0), (2.85, 11.32)], start=start, cap=False)
    b.face("al_stone", [(*q, 11.32) for q in kit.ring(6, 2.85, start)])
    for i, (x, y) in enumerate(kit.ring(6, 2.78, start)):
        a, c = kit.ring(6, 2.78, start)[i], kit.ring(6, 2.78, start)[(i + 1) % 6]
        steel(b, (*a, 12.3), (*c, 12.3), 0.08, "al_steel")
        steel(b, (x, y, 11.32), (x, y, 12.35), 0.08, "al_steel")
    kit.drum(b, "al_stone", 6, [(1.75, 11.32), (1.75, 12.22), (1.99, 12.4), (1.99, 13.22), (1.84, 17.49)], start=start, cap=False)
    for face in range(6):  # the lantern: tall windows all round
        def draw(span, face=face):
            kit.window(b, -0.42, 0.42, 13.6, 16.6, True, glass=GLASS, frame="al_trim", y=-0.05, deep=0.06, thick=0.09)
        kit.on_drum(b, 6, 1.9, face, draw, start=start)
    kit.drum(b, "al_trim", 6, [(1.84, 17.49), (2.42, 18.11)], start=start, cap=False)
    kit.round_roof(b, 6, [(2.45, 18.1), (2.13, 20.0)], "al_roof_dark", start=start, seed=21)
    b.face("al_roof_dark", [(*q, 20.0) for q in kit.ring(6, 2.13, start)])
    b.lathe("al_brass", [(0.25, 20.0), (0.18, 20.35), (0.25, 20.45), (0.0, 20.7)], 8)
