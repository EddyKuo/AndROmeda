"""Parts for Lighthalzen: ashlar walls, cream cornices, sheet-metal roofs with standing seams, the slum's tin.

Units and directions are builder.py's: walk cells, z up, fronts to the south (-y).
Most of the town is boxes with mouldings round them, so the main part here is stack(): a rectangle carried
up through a list of (how far out, height) rings, which makes a wall, a cornice or a curved roof alike.
"""
import math
import random
import zlib

from mathutils import Vector

import builder
from prontera.kit import drum, head_line, holed, ring, window  # noqa: F401  (the western towns' openings)
from prontera.props import ball, curl, smooth, tube  # noqa: F401

builder.MATERIALS.update({
    "lhz_stone": (6, 0.95), "lhz_trim": (3, 0.85), "lhz_zinc": (4, 0.5), "lhz_plaster": (4, 1), "lhz_tile": (3, 0.95),
    "lhz_planks": (3, 0.95), "lattice_lhz_lamp": (1, 0.2),
})
builder.PLAIN.update({
    "lhz_iron": ((0.050, 0.040, 0.028), 0.45, 0.65),       # the fences' brown-black cast iron
    "lhz_paint": ((1.0, 1.0, 1.0), 0.5, 0.1),               # old paint in the colours of LAMP and the slum's doors
    "lhz_bronze": ((0.16, 0.13, 0.07), 0.4, 0.75),
    "lhz_verdigris": ((0.10, 0.22, 0.19), 0.6, 0.3),
    "lhz_red": ((0.36, 0.045, 0.04), 0.45, 0.1),            # hydrants and post boxes (lt_ob03)
    "lhz_black": ((0.02, 0.02, 0.022), 0.5, 0.2),
    "lhz_hedge_dark": ((0.05, 0.10, 0.025), 1, 0),   # the clipped hedges' core, under their leaves
})
# A town's tones of the same stone and metal (builder.ALIAS): the material used and its tint.
builder.ALIAS.update({
    "lhz_redstone": ("lhz_stone", (0.78, 0.55, 0.47)),     # the red-brown string courses (busi_hotelpill02, cc_bank03)
    "lhz_greystone": ("lhz_stone", (0.80, 0.84, 0.84)),    # the police station's grey (cc_police02)
    "lhz_darkstone": ("lhz_stone", (0.62, 0.62, 0.60)),    # plinths and the walls' feet
    "lhz_zinc_light": ("lhz_zinc", (1.18, 1.18, 1.18)),
})


def screen(r, g, b, over=(255, 255, 255)):
    """The tint that turns the colour `over` into (r, g, b), both as they are on the screen (0..255)."""
    return tuple(min(1.0, (c / o) ** 2.2) for c, o in zip((r, g, b), over))


# The street lamps' colours, measured on lt_ob01: one material, so that they cost one draw call.
builder.ALIAS.update({f"lhz_lamp_{part}": ("lhz_paint", screen(*colour)) for part, colour in {
    "shaft": (128, 104, 98), "groove": (52, 38, 36), "red": (122, 70, 62), "green": (78, 90, 72),
    "teal": (62, 152, 146), "gold": (172, 122, 70),
}.items()})


def same_size(*names):
    """A tone of a material repeats its picture as often as the material itself (builder reads the size by name)."""
    for name in names:
        builder.MATERIALS[name] = builder.MATERIALS[builder.ALIAS[name][0]]


same_size("lhz_redstone", "lhz_greystone", "lhz_darkstone", "lhz_zinc_light")
builder.BEVEL.update({"lhz_stone": 0.05, "lhz_trim": 0.04, "lhz_planks": 0.025})
builder.RELIEF.update({"lhz_plaster": 0.35})  # smooth limewash, not rubble
builder.GRIME.update({"lhz_stone": 0.35, "lhz_plaster": 0.5, "lhz_planks": 0.3})

WALL, TRIM, ROOF = "lhz_stone", "lhz_trim", "lhz_zinc"


def stack(b, mat, w, d, rings, x=0.0, y=0.0, top=False, bottom=False, sides=(True, True, True, True)):
    """A rectangle w by d round (x, y), carried up through rings of (how far out of it, height); the faces between.

    (0, z0), (0, z1) is a plain wall; (0, z), (0.3, z), (0.3, z + 0.4), (0, z + 0.5) a cornice; a roof goes in:
    (0.4, z), (-1.5, z + 1.2), (-w / 2, z + 2). sides: south, east, north, west.
    """
    loops = []
    for out, z in rings:
        hx, hy = max(1e-3, w / 2 + out), max(1e-3, d / 2 + out)
        loops.append([(x - hx, y - hy, z), (x + hx, y - hy, z), (x + hx, y + hy, z), (x - hx, y + hy, z)])
    for low, high in zip(loops, loops[1:]):
        for i in range(4):
            if not sides[i]:
                continue
            j = (i + 1) % 4
            four = [low[i], low[j], high[j], high[i]]
            if (Vector(four[0]) - Vector(four[3])).length < 1e-5 and (Vector(four[1]) - Vector(four[2])).length < 1e-5:
                continue
            b.face(mat, uncollapsed(four))
    if top:
        b.face(mat, loops[-1])
    if bottom:
        b.face(mat, loops[0][::-1])


def uncollapsed(points):
    kept = []
    for p in points:
        if not kept or (Vector(p) - Vector(kept[-1])).length > 1e-5:
            kept.append(p)
    if len(kept) > 3 and (Vector(kept[0]) - Vector(kept[-1])).length < 1e-5:
        kept.pop()
    return kept


def cornice(b, w, d, z, out=0.35, high=0.55, mat=TRIM, x=0.0, y=0.0):
    """A moulded cornice round a w by d body at height z: a cavetto under a flat crown."""
    stack(b, mat, w, d, [(0, z), (out * 0.25, z + high * 0.15), (out * 0.6, z + high * 0.45), (out, z + high * 0.6),
                         (out, z + high)], x, y, top=True)


def band(b, w, d, z, out=0.12, high=0.3, mat=TRIM, x=0.0, y=0.0):
    """A plain string course."""
    stack(b, mat, w, d, [(out, z), (out, z + high)], x, y, top=True, bottom=True)


def seam_roof(b, w, d, profile, x=0.0, y=0.0, mat=ROOF, seam=0.75, rib=0.07, ridge=True, sides=(True, True, True, True)):
    """A hipped roof of sheet metal over a w by d body; profile: (how far out, height) from the eave up.

    Standing seams run up each side every `seam` cells, as far as the hips let them; a roll on each hip and ridge.
    """
    stack(b, mat, w, d, profile, x, y, sides=sides)
    tops = [(w / 2 + out, d / 2 + out, z) for out, z in profile]
    if tops[-1][0] > 1e-2 and tops[-1][1] > 1e-2:
        b.face(mat, [(x - tops[-1][0], y - tops[-1][1], tops[-1][2]), (x + tops[-1][0], y - tops[-1][1], tops[-1][2]),
                     (x + tops[-1][0], y + tops[-1][1], tops[-1][2]), (x - tops[-1][0], y + tops[-1][1], tops[-1][2])])
    for side in range(4):
        if not sides[side]:
            continue
        along = side % 2 == 0  # the south and north sides run along x
        half = [(t[0] if along else t[1]) for t in tops]
        deep = [(t[1] if along else t[0]) for t in tops]
        sign = -1 if side in (0, 3) else 1
        n = max(1, round(2 * half[0] / seam))
        for k in range(1, n):
            s = -half[0] + 2 * half[0] * k / n
            path = []
            for h, e, (_, _, z) in zip(half, deep, tops):
                if abs(s) > h - 0.05:
                    break
                p = (x + s, y + sign * e, z) if along else (x + sign * e, y + s, z)
                path.append(Vector(p))
            for p, q in zip(path, path[1:]):
                lift = Vector((0, sign, 0)) if along else Vector((sign, 0, 0))
                normal = (q - p).cross(Vector((1, 0, 0)) if along else Vector((0, 1, 0)))
                if normal.dot(lift) < 0:
                    normal = -normal
                normal.normalize()
                b.beam(mat, p + normal * rib * 0.5, q + normal * rib * 0.5, rib, rib)
    # rolls on the hips
    for cx, cy in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
        line = [Vector((x + cx * t[0], y + cy * t[1], t[2])) for t in tops]
        for p, q in zip(line, line[1:]):
            if (q - p).length > 1e-3:
                b.beam(mat, p + Vector((0, 0, rib * 0.6)), q + Vector((0, 0, rib * 0.6)), rib * 1.6, rib * 1.6)
    if ridge and tops[-1][0] > 0.05 and abs(tops[-1][0] - tops[-1][1]) > 0.05:
        hx, hy, z = tops[-1]
        a, c = ((Vector((x - hx, y, z)), Vector((x + hx, y, z))) if hx > hy else (Vector((x, y - hy, z)), Vector((x, y + hy, z))))
        b.beam(mat, a + Vector((0, 0, rib)), c + Vector((0, 0, rib)), rib * 2.2, rib * 2)


def curve(eave, top, run, rise, n=5, belly=0.35):
    """A roof's profile from (eave out, eave z) in by `run` and up by `rise`: steep at the eave, flatter above (a curved mansard)."""
    points = []
    for i in range(n + 1):
        t = i / n
        k = math.sin(t * math.pi / 2)
        inward = run * (t * (1 - belly) + belly * (1 - math.cos(t * math.pi / 2)))
        points.append((eave - inward, top + rise * k))
    return points


def arch_windows(b, x0, x1, low, high, count, deep=0.3, wall=WALL, frame=TRIM, glass="lattice_glass", arched=True, width=None,
                 z0=None, z1=None, keystone=True):
    """A wall face on y = 0 from x0 to x1 with `count` windows evenly in it: cut in, framed, glazed; z0..z1 the wall's height."""
    step = (x1 - x0) / count
    w = width or step * 0.45
    holes = [(x0 + step * (i + 0.5) - w / 2, x0 + step * (i + 0.5) + w / 2, low, high, arched) for i in range(count)]
    holed(b, wall, x0, x1, z0 if z0 is not None else low - 1, z1 if z1 is not None else high + 1, holes, deep=deep, jamb=frame, back=None)
    for a, c, lo, hi, arc in holes:
        window(b, a, c, lo, hi, arched=arc, glass=glass, frame=frame, y=deep * 0.6, deep=0.05, thick=0.09)
        b.box(frame, (a - 0.18, -0.12, lo - 0.16), (c + 0.18, 0.02, lo), bottom=True)  # the sill
        if keystone and arc:
            m = (a + c) / 2
            b.box(frame, (m - 0.14, -0.1, hi - 0.08), (m + 0.14, 0.02, hi + 0.22), bottom=True)


def tinted(b, tone):
    """with tinted(b, 0.9): ... a darker or lighter (or coloured) tone for what is drawn inside."""
    class Tone:
        def __enter__(self):
            self.saved = b.tint
            b.tint = tone

        def __exit__(self, *_):
            b.tint = self.saved
    return Tone()


def rng_for(b, salt=0):
    """The same numbers for the same model, variant and salt in every run (hash() of a string changes per process)."""
    key = f'{getattr(b, "model", "")}|{getattr(b, "variant", 0)}|{salt}'
    return random.Random(zlib.crc32(key.encode("utf-8")))
