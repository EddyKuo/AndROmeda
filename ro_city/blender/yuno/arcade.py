"""The raised walkway round the squares (유노_박물관기둥1, 2).

Each original piece is one pier with half an arch to either side and a slab on top (sage_mmu03, sage_mmu04): placed in
a ring, the pieces make the walkway. Here the pier keeps its plan of five sides, with the two tiers of flutes cut in
between string courses; the arch has a double moulding along its edge; the slab carries the original's carved band
(yuno_tracery) on both sides, a floor of rough granite, and the mossy green moulding along its edges as a real one.
The walkway runs along y; the pier stands at y = 0 (1) or y = -1 (2), as the originals'.
"""
import builder
from prontera import kit

from . import look, parts  # noqa: F401
from . import stands_for

PLAN = [(0.47, 0.0), (0.09, 0.53), (-0.53, 0.33), (-0.53, -0.33), (0.09, -0.53)]  # the pier's, from above
# The arch from the pier's side to the piece's end: out from the pier's middle, and up; the original's three points, the
# corner between them rounded.
ARCH = [(0.77, 3.3), (0.99, 4.12), (1.08, 4.33), (1.25, 4.47), (2.68, 5.13)]
FLOOR, HALF = 5.55, 0.99
RAIL = 0.19  # half the green moulding's width


def flutes(b, width, low, high):
    """One side of the pier between two string courses: three upright slots."""
    each = width / 3
    slots = [(-width / 2 + each * (k + 0.5) - 0.055, -width / 2 + each * (k + 0.5) + 0.055, low + 0.08, high - 0.08) for k in range(3)]
    kit.holed(b, "yuno_granite", -width / 2, width / 2, low, high, slots, deep=0.07, jamb="yuno_flute", back="yuno_flute")


def pier(b, y):
    g, lit, dark = "yuno_granite", "yuno_edge", "yuno_flute"
    with b.within(builder.turn(0, 0, y)):
        parts.prism(b, PLAN, [(1.04, -0.3, g), (1.04, 0.17, lit), (1.04, 0.22, dark), (0.98, 0.28, lit), (1.03, 0.31, lit), (1.03, 0.37, dark),
                              (0.96, 0.43, lit), (1.01, 0.46, lit), (1.01, 0.52, dark), (0.94, 0.59, lit), (0.99, 0.62, g), (0.99, 0.69, lit),
                              (0.95, 0.72, g)])
        parts.on_faces(b, PLAN, lambda width: flutes(b, width, 0.72, 1.46), 0.95)
        parts.prism(b, PLAN, [(0.95, 1.46, lit), (1.0, 1.49, g), (1.0, 1.55, dark), (0.95, 1.59, g), (0.95, 2.36, dark), (1.0, 2.39, lit),
                              (1.0, 2.45, dark), (0.95, 2.48, g)])
        parts.on_faces(b, PLAN, lambda width: flutes(b, width, 2.48, 3.18), 0.95)
        parts.prism(b, PLAN, [(0.95, 3.18, lit), (1.06, 3.22, g), (1.06, 3.32, g)])


def arch(b, line, high_end=None):
    """The block over the arches, 1.54 thick, with a double moulding along the edge of the arches. line: the lower edge
    (y, z) from one end of the slab to the other, or to high_end where the block goes straight up."""
    with b.within(builder.turn(90)):
        b.tint = 0.85
        b.extrude("yuno_granite", ([high_end] if high_end else []) + line, 1.54)
        b.tint = 1.0
    for way in (90, -90):
        with b.within(builder.turn(way)):
            shown = line if way > 0 else [(-y, z) for y, z in reversed(line)]
            for off, half, out, mat in ((0.045, 0.04, 0.05, "yuno_edge"), (0.115, 0.03, 0.012, "yuno_flute"), (0.17, 0.025, 0.035, "yuno_edge")):
                parts.tracery(b, mat, parts.beside(shown, off), half, -0.77 - out, -0.77)


def rail(b, a, c):
    """The green moulding from a to c, its outer edge on the right: a roll, a groove, a bead (sage_mmu04's rows of light and dark)."""
    shape = [(-RAIL, 0.0, 0.0), (-0.125, 0.02, 0.17), (-0.10, 0.075, 0.22), (-0.07, 0.075, 0.31), (-0.05, 0.02, 0.36), (0.02, 0.02, 0.56),
             (0.04, 0.11, 0.60), (0.07, 0.14, 0.64), (0.10, 0.12, 0.72), (0.115, 0.07, 0.75), (0.135, 0.07, 0.79), (0.155, 0.11, 0.83),
             (RAIL, 0.10, 0.95), (RAIL + 0.02, 0.07, 0.99), (RAIL + 0.025, 0.05, 0.56), (RAIL + 0.03, -0.02, 0.44)]
    b.sweep("yuno_moss", [a, c], shape)


def slab(b, low, high, band, end=False):
    """The floor from y = low to high. band: the part of the carved band the original shows; end: closed at y = low."""
    b.box("yuno_granite", (-HALF, low, 5.13), (HALF, high, FLOOR), bottom=True)
    x = HALF - RAIL
    rail(b, (x, low, FLOOR), (x, high, FLOOR))
    rail(b, (-x, high, FLOOR), (-x, low, FLOOR))
    if end:
        rail(b, (-HALF, low + RAIL, FLOOR), (HALF, low + RAIL, FLOOR))
    out = HALF + 0.012
    for way in (1, -1):
        a, c = (low, high) if way > 0 else (high, low)
        b.quad("yuno_tracery", (way * out, a, 5.17), (way * out, c, 5.17), (way * out, c, 5.54), (way * out, a, 5.54), u=band)
        b.box("yuno_edge", (way * HALF - 0.035, low, 5.11), (way * HALF + 0.035, high, 5.17), bottom=True)
    if end:
        b.quad("yuno_tracery", (-HALF, low - 0.012, 5.17), (HALF, low - 0.012, 5.17), (HALF, low - 0.012, 5.54), (-HALF, low - 0.012, 5.54), u=(0.48, 0.78))
        b.box("yuno_edge", (-HALF, low - 0.035, 5.11), (HALF, low + 0.035, 5.17), bottom=True)


@stands_for("유노_박물관기둥1", symmetric=True)
def walkway(b):
    """5.54 long: a pier in the middle, half an arch to each side."""
    pier(b, 0)
    far = [(-y, z) for y, z in ARCH]
    arch(b, far[::-1] + ARCH)
    slab(b, -2.77, 2.77, (0, 1))


@stands_for("유노_박물관기둥2")
def walkway_end(b):
    """3.28 long: the pier at y = -1, the arch rising towards +y, the slab closed by the green moulding at the other end."""
    pier(b, -0.96)
    # this arch is shorter than the other: -0.27, 0.0 and 1.52 are the original's points
    arch(b, [(-1.64, 3.3), (-0.27, 3.3), (-0.08, 4.12), (0.0, 4.33), (0.17, 4.47), (1.52, 5.13)], (-1.64, 5.13))
    slab(b, -1.64, 1.64, (0.47, 0.91), end=True)
