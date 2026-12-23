"""The castle, its bridge and the city wall with its towers and gates."""
import functools
import math
import random
from contextlib import contextmanager

from mathutils import Matrix, Vector

import builder
from builder import turn

from . import PICTURES, stands_for
from .kit import drum, head_line, on_drum, ridge, ring, tiles, window

_CUT = {
    "pron_city_rose": ("pron-castle-2", 0.080, 0.045, 0.970, 0.935, 0, 2),
    "pron_castle_rose": ("pron-castle6", 0.0, 0.0, 0.563, 0.563, 0, 2),
    "pron_gate_front": ("pron-newcastle-9", 0.750, 0.155, 1.0, 0.750, 0, 2),
    "pron_gate_back": ("pron-newcastle-4", 0.750, 0.155, 1.0, 0.750, 0, 2),
    "pron_gate_vine": ("pron-newcastle-9", 0.450, 0.157, 0.604, 0.366, 0, 2),
    "pron_gate_crest": ("pron-newcastle-6", 0.100, 0.462, 1.0, 0.965, 0, 2),
    "pron_castle_shield": ("pron-castle1", 0.270, 0.108, 0.588, 0.355, 0, 2),
    "pron_castle_frieze": ("pron-castle1", 0.600, 0.133, 0.850, 0.222, 0, 2),
    "pron_castle_leaves": ("pron-castle5", 0.003, 0.415, 0.700, 0.533, 0, 2),
    "pron_castle_bricks": ("pron-castle3", 0.050, 0.150, 0.540, 0.250, 0, 2),
    "pron_castle_eave": ("pron-castle4", 0.0, 0.612, 0.690, 0.700, 0, 1),
    "pron_castle_cresting": ("pron-castle4", 0.0, 0.002, 0.690, 0.135, 0, 2),
    "pron_castle_plate": ("pron-castle2", 0.622, 0.525, 0.995, 0.985, 0, 1),
}
PICTURES.update(_CUT)
builder.MATERIALS.update({name: (1, 0.9) for name in _CUT})

OCHRE, PEBBLE, BROWN = (0.80, 0.68, 0.46), (0.95, 1.0, 1.0), (0.72, 0.40, 0.21)
PALE, TEAL, BLUE_GREY, BRICK = (1.0, 0.98, 0.94), (0.34, 0.34, 0.36), (0.55, 0.66, 0.78), (0.80, 0.42, 0.28)
HALF = 3.8676  # half a piece of the city wall; the stone's picture repeats in this length, so that the pieces join
COURSE = HALF / 8  # one course of stones in that picture
KEEP = 4.438  # a great tower from its middle to a corner


# --- shared -------------------------------------------------------------------

@contextmanager
def tone(b, tint):
    saved, b.tint = b.tint, tint
    yield
    b.tint = saved


def mixed(tint, by):
    return tuple(t * by for t in tint)


def side(b, angle, out, along=0.0):
    """The frame of one wall: angle 0 south, 90 east, 180 north, 270 west; out is its distance from the middle."""
    return b.within(turn(angle) @ Matrix.Translation((along, -out, 0)))


def mirrored(s, points):
    """Corners given for the side s = 1, or their mirror image with the same eave and the same outside."""
    return points if s > 0 else [(-x, y, z) for x, y, z in (points[1], points[0], *reversed(points[2:]))]


def weathered(mat, points, uvs, tint):
    """One face of castle stone, cut into bands of three courses that are not all equally dark."""
    uvs, rows = [(u * 5 / (2 * HALF), v * 5 / (2.5 * HALF)) for u, v in uvs], COURSE * 3  # castle_brick_01: about 20 courses a picture
    low, high = points[0].z, points[-1].z
    upright = len(points) == 4 and abs(points[1].z - low) < 1e-4 and abs(points[2].z - high) < 1e-4 and high - low > rows * 1.2

    def shade(z):
        dirt = (1.0, 0.97, 0.91) if z > 1.6 else (0.88, 0.82, 0.70)
        by = random.Random(math.floor(z / rows) * 37 + 5).uniform(0.86, 1.04)
        return tuple(t * by * d for t, d in zip(tint if isinstance(tint, tuple) else (tint,) * 3, dirt))

    if not upright:
        yield mat, points, uvs, shade(sum(p.z for p in points) / len(points))
        return
    cuts = [low, *(k * rows for k in range(math.ceil(low / rows + 0.2), math.floor(high / rows - 0.2) + 1)), high]
    uvs = [Vector(uv) for uv in uvs]
    for z0, z1 in zip(cuts, cuts[1:]):
        s, t = (z0 - low) / (high - low), (z1 - low) / (high - low)
        part, at = ([q[0].lerp(q[3], s), q[1].lerp(q[2], s), q[1].lerp(q[2], t), q[0].lerp(q[3], t)] for q in (points, uvs))
        tint_ = shade((z0 + z1) / 2)
        if z1 >= high - 1e-4 and high > 2.5:  # rain runs off the ledge above and stains the stones under it
            tint_ = tuple(t * 0.86 for t in tint_)
        yield mat, part, [tuple(uv) for uv in at], tint_


def aged(function):
    """Gives the castle stone its small courses and uneven, dirty rows once the model is built."""
    @functools.wraps(function)
    def build(b):
        first = len(b.faces)
        function(b)
        faces, b.faces[first:] = b.faces[first:], []
        for face in faces:
            if face[0] == "roof_slate":  # greyer than the picture
                face = (*face[:3], tuple(t * by for t, by in zip(face[3] if isinstance(face[3], tuple) else (face[3],) * 3, (1.0, 0.82, 0.70))))
            b.faces.extend(weathered(*face) if face[0] == "castle_stone" else [face])
    return build


def flat(b, mat, x0, x1, z0, z1, y=0.0):
    b.face(mat, [(x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1)])


def strip(b, name, x0, x1, z0, z1, y, long):
    """A band cut from the original's picture that repeats every `long` cells."""
    b.quad(name, (x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1), u=(0, (x1 - x0) / long))


def bar(b, mat, x0, x1, z0, z1, out, tint=1.0):
    """A moulding on the wall."""
    with tone(b, tint):
        b.box(mat, (min(x0, x1), -out, z0), (max(x0, x1), 0.02, z1), bottom=True)


def proud_stones(b, x0, x1, z0, z1, n, seed, avoid=()):
    """Single stones that stand out a little and have weathered differently. avoid: (x0, x1, z0, z1)."""
    rng = random.Random(seed)
    for _ in range(n):
        for _ in range(12):
            wide, row = rng.uniform(0.55, 0.95), rng.randrange(math.ceil(z0 / COURSE), math.floor(z1 / COURSE))
            x, z = rng.uniform(x0, x1 - wide), row * COURSE
            if not any(x < q[1] + 0.1 and x + wide > q[0] - 0.1 and z < q[3] and z + COURSE > q[2] for q in avoid):
                break
        else:
            continue
        with tone(b, rng.choice(((0.72, 0.70, 0.68), (0.85, 0.80, 0.70), (1.05, 1.0, 0.92), (0.95, 0.84, 0.66), (0.60, 0.62, 0.60)))):
            b.box("castle_stone", (x, -rng.uniform(0.03, 0.07), z + 0.02), (x + wide, 0.01, z + COURSE - 0.02), bottom=True)


def pebble(b, x, z, rx, rz, out, tint):
    """A round stone that looks out of the wall."""
    low = [(x + rx * math.cos(a * math.pi / 3), 0, z + rz * math.sin(a * math.pi / 3)) for a in range(6)]
    top = [(x + (p - x) * 0.6, -out, z + (h - z) * 0.6) for p, _, h in low]
    with tone(b, tint):
        b.face("carved", top)
        for k in range(6):
            b.face("carved", [low[k], low[(k + 1) % 6], top[(k + 1) % 6], top[k]])


def pebbles(b, x0, x1, z, high, n, out=0.09, seed=1):
    """The row of round stones set in ochre blocks at the foot of every castle wall."""
    rng, w = random.Random(seed), (x1 - x0) / n
    for i in range(n):
        with tone(b, mixed(OCHRE, (0.62, 0.85, 0.70)[i % 3])):
            flat(b, "lime_wall", x0 + i * w, x0 + (i + 1) * w, z, z + high)
        r = high * rng.uniform(0.34, 0.46)
        pebble(b, x0 + (i + 0.5 + rng.uniform(-0.08, 0.08)) * w, z + high / 2, r * rng.uniform(1.0, 1.35), r, out,
               mixed(PEBBLE, rng.uniform(0.7, 1.1)))


def corbel_table(b, x0, x1, z, high, n, out, mat="marble", tint=PALE):
    """Stepped brackets that carry little arches and a band; half brackets at the ends, so that rows join."""
    w, top = (x1 - x0) / n, z + high * 0.76
    spring, half = z + high * 0.42, w * 0.17
    with tone(b, tint):
        b.box(mat, (x0, -out - 0.04, top), (x1, 0.02, z + high), bottom=True)
        for i in range(n):
            m, r = x0 + (i + 0.5) * w, w / 2 - half
            line = [(m - r * math.cos(math.pi * k / 4), spring + (top - spring) * 0.8 * math.sin(math.pi * k / 4)) for k in range(5)]
            for (p, pz), (q, qz) in zip(line, line[1:]):
                b.face(mat, [(p, -out, pz), (q, -out, qz), (q, -out, top), (p, -out, top)])
                b.face(mat, [(p, -out, pz), (p, 0, pz), (q, 0, qz), (q, -out, qz)])
    rng = random.Random(n)
    for i in range(n + 1):
        x = x0 + i * w
        p, q = max(x0, x - half), min(x1, x + half)
        with tone(b, mixed(tint, rng.uniform(0.72, 1.05) if 0 < i < n else 0.9)):
            b.box(mat, (p, -out, z + high * 0.24), (q, 0.02, top), bottom=True, top=False)
            b.box(mat, (p, -out * 0.5, z), (q, 0.02, z + high * 0.24), bottom=True, top=False)


def dentils(b, x0, x1, z, high, n, out, mat="marble", tint=PALE):
    """A band over a row of hanging blocks."""
    w = (x1 - x0) / n
    with tone(b, tint):
        b.box(mat, (x0, -out, z + high * 0.55), (x1, 0.02, z + high), bottom=True)
    for i in range(n):
        with tone(b, mixed(tint, 0.78 + 0.22 * (i * 7 % 5) / 4)):
            b.box(mat, (x0 + (i + 0.25) * w, -out * 0.8, z), (x0 + (i + 0.75) * w, 0.02, z + high * 0.55), bottom=True, top=False)


def pane(b, a, c, low, high, glass="lattice_dark", frame="marble", tint=PALE, cross=2, size=0.13):
    """A small window in a stone frame on the wall."""
    b.face(glass, [(a, -0.02, low), (c, -0.02, low), (c, -0.02, high), (a, -0.02, high)],
           [(0, 0), (c - a, 0), (c - a, high - low), (0, high - low)])
    m = (a + c) / 2
    with tone(b, tint):
        # Jambs, a lintel and a sill that stand well out, so the glass sits deep in its frame.
        for x in (a, c):
            b.box(frame, (x - size / 2, -0.22, low), (x + size / 2, 0.02, high), top=False)
        b.box(frame, (a - size, -0.27, high), (c + size, 0.02, high + size * 1.3), bottom=True)
        b.box(frame, (a - size * 1.2, -0.32, low - size), (c + size * 1.2, 0.02, low), bottom=True)
        with tone(b, 0.35):  # the shadowed reveal round the glass
            b.face(frame, [(a + size / 2, -0.02, high), (c - size / 2, -0.02, high), (c - size / 2, -0.22, high), (a + size / 2, -0.22, high)])
        b.box("white_wood", (m - 0.03, -0.07, low), (m + 0.03, 0, high), top=False)
        for i in range(1, cross + 1):
            z = low + (high - low) * i / (cross + 1)
            b.box("white_wood", (a, -0.07, z - 0.025), (c, 0, z + 0.025), bottom=True)


def merlon(b, x0, x1, thick, z0, z1, shade=1.0):
    """One tooth of a parapet, its front on y = 0, with a cap."""
    with tone(b, shade):
        b.box("castle_stone", (x0, 0, z0), (x1, thick, z1 - 0.16), top=False)
        b.box("carved", (x0 - 0.06, -0.06, z1 - 0.18), (x1 + 0.06, thick + 0.06, z1), bottom=True)


def quoins(b, x0, x1, z0, z1, out=0.1, tint=PALE, high=0.62):
    """A white strip of single stones up the wall."""
    x0, x1 = sorted((x0, x1))
    n = max(1, round((z1 - z0) / high))
    for i in range(n):
        with tone(b, mixed(tint, 0.72 + 0.28 * ((i * 5 + round(abs(x0) * 3)) % 7) / 6)):
            b.box("marble", (x0, -out, z0 + (z1 - z0) * i / n + 0.025), (x1, 0.02, z0 + (z1 - z0) * (i + 1) / n), bottom=True)


def stone_row(b, x0, x1, z0, z1, out=0.12, tint=PALE, wide=0.8):
    """A white strip of single stones along the wall."""
    n = max(1, round((x1 - x0) / wide))
    for i in range(n):
        with tone(b, mixed(tint, 0.72 + 0.28 * (i * 5 % 7) / 6)):
            b.box("marble", (x0 + (x1 - x0) * i / n + 0.025, -out, z0), (x0 + (x1 - x0) * (i + 1) / n, 0.02, z1), bottom=True)


def white_cornice(b, x0, x1, z0, z1, gap=1.13, out=0.22):
    """The row of pale blocks, high and low by turns, under the city gate's roofs."""
    n, h = max(1, round((x1 - x0) / gap)), z1 - z0
    w = (x1 - x0) / n
    with tone(b, 0.45):
        b.box("carved", (x0, -out * 0.35, z0 + h * 0.1), (x1, 0.02, z1), bottom=True)
    rng = random.Random(n * 3)
    for i in range(n):
        x = x0 + i * w
        with tone(b, mixed((0.90, 0.90, 0.96), rng.uniform(0.66, 1.0))):
            b.box("marble", (x + w * 0.02, -out, z0), (x + w * 0.52, 0.02, z0 + h * 0.60), bottom=True)
        with tone(b, mixed((0.80, 0.82, 0.92), rng.uniform(0.6, 0.95))):
            b.box("marble", (x + w * 0.56, -out * 1.5, z0 + h * 0.50), (x + w * 0.98, 0.02, z0 + h * 0.94), bottom=True)
        with tone(b, mixed((0.42, 0.43, 0.50), rng.uniform(0.7, 1.0))):
            b.box("marble", (x + w * 0.56, -out * 0.8, z0 + h * 0.04), (x + w * 0.98, 0.02, z0 + h * 0.50), bottom=True, top=False)


def arch_stones(b, m, z, inner, outer, out=0.24, n=7):
    """The wedge stones of a round arch."""
    for i in range(n):
        a, c = math.pi * (i + 0.04) / n, math.pi * (i + 0.96) / n
        p = [(m + r * math.cos(t), z + r * math.sin(t)) for r, t in ((inner, a), (outer, a), (outer, c), (inner, c))]
        with tone(b, mixed(PALE, 0.74 + 0.26 * (i * 3 % n) / n)):
            b.face("marble", [(x, -out, h) for x, h in p])
            for (x0, z0), (x1, z1) in zip(p, p[1:] + p[:1]):
                b.face("marble", [(x0, -out, z0), (x0, 0, z0), (x1, 0, z1), (x1, -out, z1)])


def column(b, x, y, r, z0, z1, mat, tint, n=8):
    """A round shaft with a base and a capital."""
    with tone(b, tint):
        b.box(mat, (x - r * 1.4, y - r * 1.4, z0), (x + r * 1.4, y + r * 1.4, z0 + r * 0.8))
        b.lathe(mat, [(r * 1.25, z0 + r * 0.8), (r, z0 + r * 1.5), (r * 0.88, z1 - r * 1.9), (r * 1.1, z1 - r * 1.6),
                      (r * 1.4, z1 - r * 0.7)], n, x, y, False)
        b.box(mat, (x - r * 1.5, y - r * 1.5, z1 - r * 0.7), (x + r * 1.5, y + r * 1.5, z1), bottom=True)


def arcade(b, x0, x1, z0, spring, top, stands, out, r, mat="carved", tint=BROWN):
    """Blind arches on columns at `stands`; the outer arches run on into the edges of the wall."""
    step = stands[1] - stands[0]
    posts = [stands[0] - step, *stands, stands[-1] + step]
    with tone(b, tint):
        for a, c in zip(posts, posts[1:]):
            m, rad = (a + c) / 2, step / 2 - r * 0.9
            line = [(a, spring), *((m - rad * math.cos(math.pi * k / 10), spring + (top - spring) * 0.82 * math.sin(math.pi * k / 10))
                                   for k in range(11)), (c, spring)]
            for (p, pz), (q, qz) in zip(line, line[1:]):
                if q <= x0 + 1e-3 or p >= x1 - 1e-3:
                    continue
                slope = (qz - pz) / (q - p)
                if p < x0:
                    p, pz = x0, pz + slope * (x0 - p)
                if q > x1:
                    q, qz = x1, pz + slope * (x1 - p)
                b.face(mat, [(p, -out, pz), (q, -out, qz), (q, -out, top), (p, -out, top)])
                b.face(mat, [(p, -out, pz), (p, 0, pz), (q, 0, qz), (q, -out, qz)])
                b.beam(mat, (p, -out - 0.02, pz + 0.08), (q, -out - 0.02, qz + 0.08), 0.1, 0.16)
        b.face(mat, [(x0, -out, top), (x1, -out, top), (x1, 0, top), (x0, 0, top)])
    for x in stands:
        column(b, x, -out + r * 1.5, r, z0, spring, mat, tint)


def foot(b, r, x=0.0, y=0.0, start=None):
    """The two ochre steps round a tower of eight sides."""
    for out, z0, z1, by in ((0.10, -1, 0.28, 0.75), (0.02, 0.28, 0.62, 1)):
        with tone(b, mixed(OCHRE, by)):
            drum(b, "lime_wall", 8, [(r + out, z0), (r + out, z1)], x, y, start)


def ring_wall(b, inner, outer, z0, z1, x=0.0, y=0.0):
    """A parapet round a tower: outside, inside and top."""
    drum(b, "castle_stone", 8, [(outer, z0), (outer, z1)], x, y, cap=False)
    p, q = ring(8, inner, None, x, y), ring(8, outer + 0.06, None, x, y)
    with tone(b, 0.9):
        drum(b, "carved", 8, [(outer, z1 - 0.16), (outer + 0.06, z1 - 0.14), (outer + 0.06, z1)], x, y, cap=False)
        for i in range(8):
            j = (i + 1) % 8
            b.face("castle_stone", [(*p[j], z0), (*p[i], z0), (*p[i], z1), (*p[j], z1)])
            b.face("carved", [(*p[i], z1), (*q[i], z1), (*q[j], z1), (*p[j], z1)])


def rosette(b, name, r, z, x=0.0, y=0.0):
    """The carved floor of a tower, as the original shows it."""
    reach = 2 * r * math.cos(math.pi / 8)
    b.face(name, [(*q, z) for q in ring(8, r, None, x, y)], [(u / reach + 0.5, v / reach + 0.5) for u, v in ring(8, r)])


# --- the city wall ------------------------------------------------------------

@stands_for("성_성벽", symmetric=True)
@aged
def city_wall(b):
    """One length of wall: a battlemented walk over two rows of corbels. Both ends join the next piece."""
    for y, z0, z1, by in ((1.14, -1, 0.28, 0.75), (1.10, 0.28, 0.62, 1)):
        with tone(b, mixed(OCHRE, by)):
            b.box("lime_wall", (-HALF, -y, z0), (HALF, y, z1))
    for angle in (0, 180):
        with side(b, angle, 1.02):
            pebbles(b, -HALF, HALF, 0.62, 0.56, 10, 0.08, 4)
            flat(b, "castle_stone", -HALF, HALF, 1.18, 9.3)
            windows = [(s * 1.934 - 0.3, s * 1.934 + 0.3, 5.5, 6.6) for s in (-1, 1)]
            for spot in windows:
                pane(b, *spot, tint=(0.80, 0.72, 0.62))
            proud_stones(b, -3.7, 3.7, 1.5, 6.9, 13, 11 + angle, [(p - 0.3, q + 0.3, low - 0.3, high + 0.3) for p, q, low, high in windows])
            bar(b, "carved", -HALF, HALF, 6.95, 7.08, 0.07, 0.7)
            dentils(b, -HALF, HALF, 7.25, 0.62, 12, 0.16)
            corbel_table(b, -HALF, HALF, 8.1, 1.2, 9, 0.26)
        with side(b, angle, 1.28):
            b.box("castle_stone", (-HALF, 0, 9.3), (HALF, 0.48, 11.0), top=False)
            b.box("carved", (-HALF, -0.05, 10.96), (HALF, 0.53, 11.1), bottom=True)
            for i in (-1, 0, 1):
                merlon(b, i * HALF * 2 / 3 - 0.68, i * HALF * 2 / 3 + 0.68, 0.48, 11.1, 12.18, (0.95, 1.0, 0.88)[i + 1])
            proud_stones(b, -3.7, 3.7, 9.4, 10.9, 4, 5 + angle)
    with tone(b, 0.8):
        b.face("paving", [(-HALF, -0.8, 10.15), (HALF, -0.8, 10.15), (HALF, 0.8, 10.15), (-HALF, 0.8, 10.15)])
    for angle in (90, 270):
        with side(b, angle, HALF):
            flat(b, "castle_stone", -1.02, 1.02, 0.62, 10.15)


@stands_for("성_기둥", symmetric=True)
@aged
def city_tower(b):
    """An eight-sided tower whose upper storey and parapet stand out."""
    foot(b, 2.64)
    drum(b, "castle_stone", 8, [(2.60, 1.18), (2.60, 9.3)], cap=False)
    with tone(b, BLUE_GREY):
        drum(b, "carved", 8, [(2.60, 9.2), (2.78, 9.3), (2.78, 9.5), (2.68, 9.6), (3.2, 10.2), (3.5, 10.35), (3.5, 10.6)])
    drum(b, "castle_stone", 8, [(3.42, 10.56), (3.42, 16.05)], cap=False)
    ring_wall(b, 3.46, 3.88, 16.05, 19.11)
    with tone(b, 0.9):
        drum(b, "carved", 8, [(3.88, 16.0), (3.96, 16.05), (3.96, 16.2), (3.88, 16.25)], cap=False)
    rosette(b, "pron_city_rose", 3.47, 16.06)
    for i in range(8):
        def shaft(w):
            pebbles(b, -w / 2, w / 2, 0.62, 0.56, 3, 0.07, i + 1)
            proud_stones(b, -w / 2 + 0.1, w / 2 - 0.1, 1.5, 9.0, 4, i + 20)

        def storey(w):
            dentils(b, -w / 2, w / 2, 10.75, 0.6, 4, 0.14)
            pane(b, -0.5, 0.5, 12.2, 14.1, cross=3, size=0.18)
            corbel_table(b, -w / 2, w / 2, 14.85, 1.2, 3, 0.42)

        def parapet(w):
            merlon(b, -0.9, 0.9, 0.4, 19.11, 20.42, 0.85 + 0.15 * (i * 3 % 4) / 3)
            proud_stones(b, -w / 2 + 0.1, w / 2 - 0.1, 16.5, 18.8, 3, i + 40)
        for radius, draw in ((2.60, shaft), (3.42, storey), (3.88, parapet)):
            on_drum(b, 8, radius, i, draw)


# --- the city gate ------------------------------------------------------------

# The eagle shield's left half in the original's front picture, in thousandths from the top left.
GATE_SHIELD = [(1000, 183), (880, 192), (788, 215), (790, 290), (808, 345), (838, 395), (885, 440), (940, 478), (1000, 508)]


def gate_uv(x, z):
    """Where a spot of the gate's lower wall lies in the picture that was cut for the part over the passage."""
    return (0.25 - abs(x) / 10.246) / 0.25, (z / 15.45 - 0.25) / 0.595


def over_passage(b, s, back):
    """Half of the wall over the pointed passage: the carved vines and, on the south side, the shield."""
    name = "pron_gate_back" if back else "pron_gate_front"

    def half(points):  # given for the left half, counter-clockwise
        return points if s < 0 else [(-x, y, z) for x, y, z in reversed(points)]
    wall = half([(-2.6, 0.1, 3.8), (0, 0.1, 6.2), (0, 0.1, 13.2), (-2.6, 0.1, 13.2)])
    b.face(name, wall, [gate_uv(x, z) for x, _, z in wall])
    p, q = Vector((s * 2.75, -0.02, 3.95)), Vector((0, -0.02, 6.5))
    for k in range(5):
        with tone(b, mixed(PALE, 0.75 + 0.06 * (k * 3 % 5))):
            b.beam("marble", p.lerp(q, k / 5 + 0.01), p.lerp(q, (k + 0.95) / 5), 0.3, 0.34)
    if back:
        return
    outline = half([(-10.246 * (1 - px / 1000), -0.22, 15.45 * (1 - pz / 1000)) for px, pz in GATE_SHIELD])
    b.face(name, outline, [gate_uv(x, z) for x, _, z in outline])
    with tone(b, BROWN):
        for p, q in zip(outline, outline[1:]):
            b.beam("carved", (p[0], -0.12, p[2]), (q[0], -0.12, q[2]), 0.36, 0.15)


def gate_panel(b, s, back):
    """The wall beside the passage: an arcade, twin windows with blue glass, vines, and a double pier."""
    x0, x1 = sorted((s * 4.05, s * 9.55))
    flat(b, "castle_stone", min(s * 2.6, s * 10.24), max(s * 2.6, s * 10.24), 1.1, 13.3)
    pebbles(b, x0, x1, 1.22, 0.75, 7, 0.16, 3)
    bar(b, "carved", x0, x1, 1.95, 2.08, 0.2, OCHRE)
    arcade(b, x0, x1, 2.05, 5.15, 6.35, sorted(s * x for x in (9.27, 7.25, 5.23)), 0.24, 0.17)
    for x in (8.26, 6.24):
        window(b, s * x - 0.5, s * x + 0.5, 3.6, 5.2, "pointed", "lattice_dark", "white_wood", y=-0.12, deep=0.1, thick=0.1)
    bar(b, "carved", x0, x1, 6.35, 6.6, 0.34, BROWN)
    stone_row(b, x0, x1, 6.6, 6.95, 0.28)
    twin, small = s * 7.35, s * 4.87
    for m in (twin - 0.72, twin + 0.72):
        window(b, m - 0.55, m + 0.55, 9.15, 11.55, True, "lattice_glass", "white_wood", y=-0.12, deep=0.1)
        arch_stones(b, m, 11.0, 0.62, 0.92)
    for x in (twin - 1.52, twin - 0.13, twin + 1.27):
        quoins(b, x, x + 0.26, 9.1, 11.0, 0.24, high=0.5)
    bar(b, "marble", twin - 1.65, twin + 1.65, 8.8, 9.1, 0.32, 0.95)
    flat(b, "dark", small - 0.2, small + 0.2, 8.5, 9.3, -0.03)
    for x in (small - 0.46, small + 0.2):
        quoins(b, x, x + 0.26, 8.5, 9.15, 0.16, high=0.35)
    arch_stones(b, small, 9.15, 0.2, 0.48, 0.16, 5)
    a, c = sorted((s * 5.64, s * 4.06))
    vine = [(a, -0.05, 9.80), (c, -0.05, 9.80), (c, -0.05, 13.02), (a, -0.05, 13.02)]
    b.face("pron_gate_vine", vine, [((5.64 - abs(x)) / 1.58, (z - 9.80) / 3.22) for x, _, z in vine])
    proud_stones(b, x0 + 0.1, x1 - 0.1, 7.1, 8.6, 4, 7 + back)
    proud_stones(b, x0 + 0.2, x1 - 0.2, 12.2, 13.1, 2, 9 + back, [(a, c, 9, 14)])
    for p, q in ((9.72, 9.98), (2.6, 2.86), (3.80, 4.05)):
        quoins(b, s * p, s * q, 1.22, 13.2, 0.25)
    for p, q, out, tint in ((9.55, 9.72, 0.2, (0.42, 0.44, 0.34)), (9.98, 10.24, 0.25, 0.8), (2.86, 3.06, 0.2, (0.42, 0.44, 0.34))):
        bar(b, "carved", s * p, s * q, 1.22, 13.2, out, tint)
    with tone(b, 0.62):
        b.lathe("carved", [(0.36, 1.22), (0.36, 1.5), (0.27, 1.6), (0.25, 12.6), (0.36, 12.8), (0.36, 13.2)], 10, s * 3.43, 0.12, False)


def gate_front(b, back):
    """The lower storey in the frame of its own wall."""
    for s in (-1, 1):
        over_passage(b, s, back)
        with side(b, 0, -0.25):  # the wall lies back, so that the columns stand where the original's wall is
            gate_panel(b, s, back)
        a, c = sorted((s * 2.6, s * 10.30))
        with tone(b, mixed(OCHRE, 0.75)):
            b.box("lime_wall", (a, -0.06, -1), (c, 0.5, 0.45))
        with tone(b, OCHRE):
            b.box("lime_wall", (a, 0, 0.45), (c, 0.5, 1.22))
    b.box("carved", (-10.24, 0, 13.05), (10.24, 0.5, 13.3), bottom=True)
    white_cornice(b, -10.25, 10.25, 13.1, 15.45)


def gate_wing(b, w, seed):
    """One wall of the upper storey, framed in white."""
    flat(b, "castle_stone", -w / 2, w / 2, 15.4, 22.3)
    for x in (-w / 2, w / 2 - 0.3):
        quoins(b, x, x + 0.3, 15.5, 21.3, 0.1)
    stone_row(b, -w / 2 + 0.3, w / 2 - 0.3, 15.5, 15.78, 0.12)
    bar(b, "carved", -w / 2 + 0.3, w / 2 - 0.3, 20.95, 21.2, 0.1, 0.8)
    white_cornice(b, -w / 2, w / 2, 21.2, 22.35, 1.05, 0.2)
    proud_stones(b, -w / 2 + 0.4, w / 2 - 0.4, 16, 20.8, 6, seed, [(-1, 1, 17.4, 20.6)])


def gate_gable(b, seed):
    """The middle of the upper storey with the vines, the round crest and the gable."""
    w = 4.3
    flat(b, "castle_stone", -w, w, 15.4, 22.3)
    for s in (-1, 1):
        a, c = sorted((0, s * w * 0.9))
        panel = [(a, -0.04, 15.85), (c, -0.04, 15.85), (c, -0.04, 21.0), (a, -0.04, 21.0)]
        b.face("pron_gate_crest", panel, [(1 - abs(x) / (w * 0.9), (z - 15.85) / 5.15) for x, _, z in panel])
        pane(b, s * 2.24 - 0.62, s * 2.24 + 0.62, 16.1, 17.75, cross=3, size=0.2)
        quoins(b, s * (w - 0.3), s * w, 15.5, 22.2, 0.1)
        for k in range(6):  # the gable's white edge
            p, q = Vector((s * (w + 0.15), -0.12, 22.25)), Vector((0, -0.12, 25.8))
            with tone(b, mixed(PALE, 0.75 + 0.05 * (k * 3 % 6))):
                b.beam("marble", p.lerp(q, k / 6), p.lerp(q, (k + 0.94) / 6), 0.3, 0.26)
    stone_row(b, -w + 0.3, w - 0.3, 15.45, 15.8, 0.14)
    corbel_table(b, -w, w, 21.1, 1.1, 9, 0.24)
    b.face("castle_stone", [(-w, 0, 22.2), (w, 0, 22.2), (0, 0, 25.8)])
    stone_row(b, -w + 0.1, w - 0.1, 22.2, 22.45, 0.2)
    proud_stones(b, -1.6, 1.6, 22.7, 24.2, 4, seed)


def gate_roofs(b, s, front, rear, wide):
    """The low hipped roof over one wing and one slope over the middle."""
    x0, x1, y0, y1, z, top = 4.2, wide + 0.3, -front - 0.3, rear + 0.3, 22.3, 23.7
    m = (y0 + y1) / 2
    p = [(x0, y0, z), (x1, y0, z), (x1, y1, z), (x0, y1, z), (x0, m, top), (x1 - 3.0, m, top)]
    for k, corners in enumerate(((0, 1, 5, 4), (1, 2, 5), (2, 3, 4, 5))):
        tiles(b, "roof_brown", mirrored(s, [p[i] for i in corners]), 0.52, 0.5, seed=31 + k + s)
    for i, j in ((1, 5), (2, 5), (4, 5)):
        ridge(b, "roof_brown", (p[i][0] * s, *p[i][1:]), (p[j][0] * s, *p[j][1:]), 0.2)
    tiles(b, "roof_brown", mirrored(s, [(4.75, -front - 0.4, 21.95), (4.75, front + 0.4, 21.95), (0, front + 0.4, 25.95), (0, -front - 0.4, 25.95)]),
          0.5, 0.46, seed=41 + s)
    for y in (-front - 0.36, front + 0.36):
        b.beam("timber", (s * 4.75, y, 21.8), (0, y, 25.8), 0.16, 0.32)


@stands_for("성_앞문", symmetric=True)
@aged
def city_gate(b):
    """The gate house over the road: a pointed passage, the eagle shield to the south, brown roofs."""
    front, rear, wide = 4.8, 2.9, 10.246
    deep, middle = front + rear, (front - rear) / 2
    with side(b, 0, front):
        gate_front(b, False)
    with side(b, 180, rear):
        gate_front(b, True)
    for s in (-1, 1):
        for x0, z0, x1, z1 in ((2.6, -1, 2.6, 3.8), (2.6, 3.8, 0, 6.2)):  # the passage
            quad = [(s * x0, -front, z0), (s * x0, rear, z0), (s * x1, rear, z1), (s * x1, -front, z1)]
            b.face("castle_stone", quad[::-1] if s > 0 else quad)
        for y in (-3.2, -0.95, 1.3):
            b.beam("carved", (s * 2.62, y, 3.75), (0, y, 6.12), 0.4, 0.2)
            x0, x1 = sorted((s * 2.62, s * 2.4))
            b.box("carved", (x0, y - 0.2, 3.1), (x1, y + 0.2, 3.85), bottom=True)
        with side(b, 90 * s, wide - 0.1, -s * middle):
            with tone(b, mixed(OCHRE, 0.75)):
                b.box("lime_wall", (-deep / 2, -0.16, -1), (deep / 2, 0.3, 0.45))
            with tone(b, OCHRE):
                b.box("lime_wall", (-deep / 2, -0.11, 0.45), (deep / 2, 0.3, 1.22))
            pebbles(b, -deep / 2, deep / 2, 1.22, 0.75, 8, 0.1, 8)
            flat(b, "castle_stone", -deep / 2, deep / 2, 1.97, 15.5)
            for x in (-0.15, -deep / 2, deep / 2 - 0.3):
                quoins(b, x, x + 0.3, 1.97, 13.1, 0.15)
            proud_stones(b, -deep / 2 + 0.4, deep / 2 - 0.4, 2.2, 13, 14, 60 + s, [(-0.2, 0.2, 0, 14)])
            white_cornice(b, -deep / 2, deep / 2, 13.1, 15.45, out=0.3)
        with side(b, 90 * s, wide, -s * middle):
            gate_wing(b, deep, 70 + s)
        for angle, out in ((0, front), (180, rear)):
            with side(b, angle, out, s * (4.3 + wide) / 2):
                gate_wing(b, wide - 4.3, 80 + s + angle)
                window(b, -0.6, 0.6, 17.9, 20.2, "pointed", "lattice_dark", "white_wood", y=-0.14, deep=0.12)
                for x in (-0.95, 0.65):
                    quoins(b, x, x + 0.3, 17.7, 19.3, 0.14, high=0.45)
        with side(b, 90 * s, 4.3, s * 3.85):  # where the middle stands out to the north
            flat(b, "castle_stone", -0.95, 0.95, 15.4, 22.3)
            white_cornice(b, -0.95, 0.95, 21.2, 22.3, 0.95, 0.14)
            stone_row(b, -0.95, 0.95, 15.5, 15.8, 0.1)
        gate_roofs(b, s, front, rear, wide)
        with tone(b, 0.8):
            for x in (1.6, 3.6):  # what carries it
                b.box("carved", (s * x - 0.25, rear, 14.4), (s * x + 0.25, rear + 1.0, 14.95), bottom=True)
                b.box("carved", (s * x - 0.25, rear, 14.95), (s * x + 0.25, rear + 1.8, 15.45), bottom=True)
    b.face("castle_stone", [(-4.3, rear, 15.42), (-4.3, front, 15.42), (4.3, front, 15.42), (4.3, rear, 15.42)])
    ridge(b, "roof_brown", (0, -front - 0.45, 26.02), (0, front + 0.45, 26.02))
    for angle in (0, 180):
        with side(b, angle, front):
            gate_gable(b, 90 + angle)


# --- the castle ---------------------------------------------------------------

def keep_tower(b, x=0.0, y=0.0):
    """A great tower of eight sides with a window in every second one."""
    r = KEEP - 0.08
    foot(b, KEEP - 0.02, x, y)
    drum(b, "castle_stone", 8, [(r, 1.18), (r, 14)], x, y, cap=False)
    with tone(b, 0.72):
        drum(b, "carved", 8, [(r, 7.5), (r + 0.1, 7.55), (r + 0.1, 7.7), (r, 7.78)], x, y, cap=False)
    ring_wall(b, r - 0.45, r + 0.3, 13.9, 14.55, x, y)
    for i in range(8):
        def wall(w):
            pebbles(b, -w / 2, w / 2, 0.62, 0.56, 4, 0.07, i + 3)
            spot = [] if i % 2 else [(-0.95, 0.95, 8.1, 11.3)]
            if spot:
                pane(b, -0.55, 0.55, 8.55, 10.75, tint=(0.72, 0.60, 0.48), cross=3, size=0.22)
            proud_stones(b, -w / 2 + 0.1, w / 2 - 0.1, 1.5, 12.3, 8, i * 5 + 100, spot)
            corbel_table(b, -w / 2, w / 2, 12.55, 1.35, 4, 0.3)
        on_drum(b, 8, r, i, wall, x, y)
        on_drum(b, 8, r + 0.3, i, lambda w: merlon(b, -1.2, 1.2, 0.7, 14.5, 15.92, 0.84 + 0.16 * (i * 3 % 4) / 3), x, y)
    rosette(b, "pron_castle_rose", r - 0.4, 14.02, x, y)


@stands_for("프론테라성기둥", symmetric=True)
@aged
def castle_tower(b):
    """A tower of the castle that stands alone."""
    keep_tower(b)


def palace_bay(b, w, seed):
    """One wall of the great hall: an arcade below, a band of small bricks, a window with a pediment."""
    edge = w / 2 - 0.6
    flat(b, "castle_stone", -w / 2, w / 2, 1.18, 12)
    pebbles(b, -w / 2, w / 2, 0.62, 0.56, 9, 0.2, seed)
    with tone(b, OCHRE):
        b.box("lime_wall", (-w / 2, -0.28, -1), (w / 2, 0.1, 0.62))
    arcade(b, -edge, edge, 1.2, 3.75, 5.15, [-w * 0.17, w * 0.17], 0.28, 0.2, tint=(0.95, 0.80, 0.66))
    for z0, z1 in ((5.15, 6.1), (10.95, 12.0)):
        strip(b, "pron_castle_bricks", -edge, edge, z0, z1, -0.2, 6.6)
        bar(b, "carved", -edge, edge, z1 - 0.06, z1 + 0.1, 0.3)
        bar(b, "carved", -edge, edge, z0 - 0.1, z0 + 0.02, 0.26)
    window(b, -0.75, 0.75, 6.75, 9.35, True, "lattice_glass", "white_wood", y=-0.14, deep=0.12)
    for x in (-1.05, 0.75):
        quoins(b, x, x + 0.3, 6.7, 9.3, 0.24, high=0.9)
    bar(b, "marble", -1.3, 1.3, 6.35, 6.7, 0.36, (0.55, 0.60, 0.62))
    line = [(-1.75, 9.2), (-1.35, 9.55), (-0.7, 10.05), (0, 10.25), (0.7, 10.05), (1.35, 9.55), (1.75, 9.2)]
    for (p, pz), (q, qz) in zip(line, line[1:]):
        b.beam("marble", (p, -0.2, pz), (q, -0.2, qz), 0.45, 0.28)
    b.box("marble", (-0.2, -0.46, 9.75), (0.2, 0, 10.5), bottom=True)
    for s in (-1, 1):
        bar(b, "roof_copper", s * (w / 2 - 0.36), s * w / 2, 1.18, 12, 0.3, TEAL)
        quoins(b, s * edge, s * (w / 2 - 0.36), 1.18, 12, 0.24)
    proud_stones(b, -edge, edge, 6.3, 10.8, 8, seed + 3, [(-1.9, 1.9, 6, 11)])


def turret_face(b, w, seed):
    """A side of the corner turret: a blind pointed arch between two bands of small bricks, a water hole below."""
    pebbles(b, -w / 2, w / 2, 0.62, 0.56, 4, 0.07, seed)
    for z0, z1 in ((5.3, 6.2), (10.75, 12.0)):
        strip(b, "pron_castle_bricks", -w / 2, w / 2, z0, z1, -0.1, 6.6)
        bar(b, "carved", -w / 2, w / 2, z1 - 0.06, z1 + 0.08, 0.2)
        bar(b, "carved", -w / 2, w / 2, z0 - 0.1, z0, 0.16)
    for inset, out, shade in ((0.28, 0.2, 0.62), (0.58, 0.12, 0.85)):
        left, right = -w / 2 + inset, w / 2 - inset
        line = [(left, 6.3), *head_line(left, right, 10.4 - inset, "pointed", 8), (right, 6.3)]
        with tone(b, mixed((1.0, 0.86, 0.70), shade)):
            for (p, pz), (q, qz) in zip(line, line[1:]):
                b.beam("carved", (p, -out / 2, pz), (q, -out / 2, qz), *((0.24, out) if abs(p - q) < 1e-3 else (out, 0.24)))
    with b.within(Matrix.Translation((0, 0, 2.95)) @ Matrix.Rotation(math.radians(90), 4, "X")):
        with tone(b, 0.8):
            b.lathe("carved", [(0.36, 0), (0.36, 0.12), (0.2, 0.14)], 8, caps=False)
        b.face("dark", [(0.21 * math.cos(k * math.pi / 4), 0.21 * math.sin(k * math.pi / 4), 0.05) for k in range(8)])
    proud_stones(b, -w / 2 + 0.1, w / 2 - 0.1, 1.5, 5.0, 4, seed + 9, [(-0.5, 0.5, 2.4, 3.5)])


def corner_turret(b, s):
    """The eight-sided turret at a front corner of the hall, under a blue cone."""
    x, y, r = s * 15.65, 3.2, 4.36
    foot(b, r + 0.04, x, y)
    drum(b, "castle_stone", 8, [(r, 1.18), (r, 12)], x, y, cap=False)
    for i in (0, 1, 2, 3, 4) if s > 0 else (0, 4, 5, 6, 7):  # the others are inside the hall
        on_drum(b, 8, r, i, lambda w: turret_face(b, w, i + 30), x, y)
    with tone(b, 0.85):
        drum(b, "carved", 8, [(r - 0.06, 11.95), (r + 0.16, 12.05), (r + 0.16, 12.25)], x, y)
    profile = [(4.35, 12.1), (2.75, 14.1), (1.25, 16.35), (0, 18.1)]
    for j, ((r0, z0), (r1, z1)) in enumerate(zip(profile, profile[1:])):
        low, high = ring(8, r0, None, x, y), ring(8, r1, None, x, y)
        for i in range(8):
            k = (i + 1) % 8
            corners = [(*low[i], z0), (*low[k], z0), (*high[k], z1), (*high[i], z1)][:4 if r1 else 3]
            tiles(b, "roof_slate", corners, 0.62, 0.58, seed=s + j * 10 + i + 50, under=None if j else "timber")
            ridge(b, "roof_slate", corners[0], corners[-1], 0.12)
    for i in range(8):
        on_drum(b, 8, 4.56, i, lambda w: strip(b, "pron_castle_eave", -w / 2, w / 2, 11.95, 12.5, 0, 6), x, y)
    with tone(b, TEAL):
        b.lathe("roof_copper", [(0.34, 17.5), (0.40, 17.7), (0.14, 17.9), (0.1, 18.1), (0.3, 18.25), (0.26, 18.45), (0.05, 18.6), (0, 18.8)], 8, x, y)


def hall_roof(b, s):
    """The low roof over one wing and one slope of the high one, with the original's carved strips."""
    x0, x1, y0, y1, z, top = 5.6, 14.35, -1.25, 15.2, 12.12, 13.9
    m = (x0 + x1) / 2
    p = [(x0, y0, z), (x1, y0, z), (x1, y1, z), (x0, y1, z), (m, y0 + 4.2, top), (m, y1 - 4.2, top)]
    for k, corners in enumerate(((0, 1, 4), (1, 2, 5, 4), (2, 3, 5), (3, 0, 4, 5))):
        tiles(b, "roof_slate", mirrored(s, [p[i] for i in corners]), 0.74, 0.64, seed=61 + k + s)
    for i, j in ((0, 4), (1, 4), (2, 5), (3, 5), (4, 5)):
        ridge(b, "roof_slate", (p[i][0] * s, *p[i][1:]), (p[j][0] * s, *p[j][1:]), 0.2)
    with side(b, 0, 1.28, s * 10):
        strip(b, "pron_castle_eave", -4.35, 4.35, 11.85, 12.3, 0, 6)
    with side(b, 90 * s, 14.38, s * 7):
        strip(b, "pron_castle_eave", -8.2, 8.2, 11.85, 12.3, 0, 6)
    slope = mirrored(s, [(6.3, -1.2, 11.9), (6.3, 15.3, 11.9), (0, 15.3, 18.1), (0, -1.2, 18.1)])
    tiles(b, "roof_slate", slope, 0.74, 0.64, seed=71 + s)
    a, c, e, f = (Vector(q) for q in slope)
    lift = (c - a).cross(f - a).normalized() * 0.16
    for name, low, high, long in (("pron_castle_eave", 0.02, 0.10, 6), ("pron_castle_cresting", 0.86, 0.97, 8)):
        b.quad(name, a.lerp(f, low) + lift, c.lerp(e, low) + lift, c.lerp(e, high) + lift, a.lerp(f, high) + lift, u=(0, 16.5 / long))


def hall(b):
    """The great hall: two wings under low blue roofs and the high gable between them."""
    for s in (-1, 1):
        with side(b, 0, 0.6, s * 10):
            palace_bay(b, 8, 13)
        with side(b, 90 * s, 13.7, s * 11.1):
            palace_bay(b, 8, 17)
        with side(b, 90 * s, 13.7, s * 3.2):
            flat(b, "castle_stone", -4.1, 4.1, -1, 12)
        hall_roof(b, s)
    ridge(b, "roof_slate", (0, -1.3, 18.2), (0, 15.4, 18.2), 0.26)
    with side(b, 180, 15.1):
        flat(b, "castle_stone", -14, 14, -1, 12)
    for angle, out in ((0, 0.9), (180, 15.1)):
        with side(b, angle, out):
            b.face("castle_stone", [(-6.1, 0, 11.9), (6.1, 0, 11.9), (0, 0, 17.95)])
            for drop, mat, tint, size in ((0.12, "roof_copper", TEAL, 0.42), (0.60, "marble", PALE, 0.22), (0.90, "roof_copper", (0.6, 0.75, 0.7), 0.3)):
                for s in (-1, 1):
                    with tone(b, tint):
                        b.beam(mat, (s * (6.25 - drop * 0.5), -0.14, 11.95 - drop * 0.5), (0, -0.14, 18.05 - drop * 1.35), 0.36, size)


DOOR = [(-3.1, 0), (-3.1, 6.0), (-1.3, 8.0), (1.3, 8.0), (3.1, 6.0), (3.1, 0)]


def door_rim(b):
    """What runs round the castle's door: teal bars, white stones, pebbles and a pale edge."""
    def line(grow, low):
        """The door's outline, `grow` cells further out."""
        small = grow * 0.42
        return [(math.copysign(abs(x) + (grow if abs(x) > 2 else small), x), low if z == 0 else z + (small if z < 7 else grow)) for x, z in DOOR]
    for grow, mat, tint, size, out in ((0.16, "roof_copper", TEAL, 0.30, 0.16), (0.46, "marble", PALE, 0.24, 0.12),
                                       (1.22, "carved", (1.0, 0.88, 0.62), 0.2, 0.14)):
        points = line(grow, 0.62)
        for k, (p, q) in enumerate(zip(points, points[1:])):
            with tone(b, tint):
                b.beam(mat, (p[0], -out / 2, p[1]), (q[0], -out / 2, q[1]), *((out, size) if k in (1, 2, 3) else (size, out)))
    points = [Vector(p) for p in line(0.84, 1.1)]
    for k, (p, q) in enumerate(zip(points, points[1:])):
        n = max(2, round((q - p).length / 0.62))
        for i in range(n):
            x, z = p.lerp(q, (i + 0.5) / n)
            pebble(b, x, z, 0.2, 0.2, 0.1, mixed(PEBBLE if (i + k) % 3 else OCHRE, 0.75 + 0.1 * (i % 3)))


def shield(b):
    """The dark eagle shield over the castle's door; its outline in shares of the cut picture."""
    half = [(0.5, 0.025), (0.30, 0.04), (0.13, 0.08), (0.03, 0.14), (0.035, 0.36), (0.09, 0.52), (0.20, 0.69), (0.34, 0.85), (0.5, 0.965)]
    outline = half + [(1 - u, v) for u, v in reversed(half[1:-1])]
    spots = [((u - 0.5) * 4.44, 12.49 - v * 3.46) for u, v in outline]
    b.face("pron_castle_shield", [(x, -0.34, z) for x, z in spots], [(u, 1 - v) for u, v in outline])
    with tone(b, TEAL):
        for (x0, z0), (x1, z1) in zip(spots, spots[1:] + spots[:1]):
            b.beam("roof_copper", (x0, -0.2, z0), (x1, -0.2, z1), 0.42, 0.18)


def white_window(b):
    """The white window between two small columns in the gatehouse's sides."""
    pane(b, -0.55, 0.55, 8.95, 10.75, cross=3, size=0.16)
    for x in (-0.95, 0.95):
        column(b, x, -0.18, 0.17, 8.75, 10.85, "marble", PALE)
    bar(b, "marble", -1.35, 1.35, 8.45, 8.75, 0.45, 0.95)
    with side(b, 0, 0.1):
        arch_stones(b, 0, 10.85, 0.55, 1.15, 0.3, 7)


def gatehouse(b):
    """The tower over the drawbridge with the stone shield and the raised portcullis."""
    top = 14.0
    with side(b, 0, 6.9):
        for s in (-1, 1):
            a, c = sorted((s * 3.1, s * 6))
            flat(b, "castle_stone", a, c, 1.18, top)
            pebbles(b, a, c, 0.62, 0.56, 4, 0.06, 5)
            with tone(b, OCHRE):
                b.box("lime_wall", (a, -0.05, -1), (c, 0.2, 0.62))
            head = [(-3.1, 0, 6), (-1.3, 0, 8), (-1.3, 0, top), (-3.1, 0, top)]
            b.face("castle_stone", head if s < 0 else [(-x, y, z) for x, y, z in reversed(head)])
            bar(b, "roof_copper", s * 3.15 - 0.36, s * 3.15 + 0.36, 7.95, 8.65, 0.22, TEAL)  # where the chains run in
            bar(b, "dark", s * 3.15 - 0.2, s * 3.15 + 0.2, 8.1, 8.5, 0.24)
        flat(b, "castle_stone", -1.3, 1.3, 8, top)
        door_rim(b)
        shield(b)
        proud_stones(b, -5.9, 5.9, 1.5, 12.4, 22, 200, [(-4.6, 4.6, 0, 9.4), (-2.3, 2.3, 8, 13), (-6, 6, 10.8, 12.2)])
    for s in (-1, 1):
        with side(b, 90 * s, 6, -s * 3.9):
            flat(b, "castle_stone", -3, 3, -1, top)
            white_window(b)
            proud_stones(b, -2.8, 2.8, 8.2, 10.8, 5, 210 + s, [(-1.4, 1.4, 8, 13)])
        for x0, z0, x1, z1 in ((3.1, -1, 3.1, 6), (3.1, 6, 1.3, 8)):  # inside the passage
            quad = [(s * x0, -6.9, z0), (s * x0, -0.9, z0), (s * x1, -0.9, z1), (s * x1, -6.9, z1)]
            b.face("castle_stone", quad[::-1] if s > 0 else quad)
    b.face("castle_stone", [(-1.3, -6.9, 8), (-1.3, -0.9, 8), (1.3, -0.9, 8), (1.3, -6.9, 8)])
    b.face("dark", [(x, -0.92, z) for x, z in reversed(DOOR)])
    with side(b, 180, 0.9):
        flat(b, "castle_stone", -6, 6, 11.2, top)
    for i in range(10):  # the portcullis, drawn up
        x = -2.7 + 0.6 * i
        b.box("iron", (x - 0.07, -4.87, 4.35), (x + 0.07, -4.73, 8 - max(0, abs(x) - 1.3) / 0.9))
        b.lathe("iron", [(0, 3.95), (0.12, 4.3), (0.07, 4.4)], 4, x, -4.8, False)
    for z, half in ((4.9, 3.1), (5.9, 3.1), (6.9, 2.25)):
        b.box("iron", (-half, -4.9, z - 0.08), (half, -4.7, z + 0.08), bottom=True)
    for angle, out, along, w in ((0, 6.9, 0, 12), (90, 6, -3.9, 6), (180, 0.9, 0, 12), (270, 6, 3.9, 6)):
        with side(b, angle, out, along):
            corbel_table(b, -w / 2, w / 2, 12.6, 1.35, round(w / 0.86), 0.28)
            if angle != 180:
                bar(b, "carved", -w / 2, w / 2, 12.05, 12.2, 0.16)
                strip(b, "pron_castle_frieze", -w / 2, w / 2, 10.95, 12.05, -0.08, 3.4)
                bar(b, "carved", -w / 2, w / 2, 10.8, 10.95, 0.16)
        with side(b, angle, out + 0.3, along):
            end = w / 2 + 0.3
            b.box("castle_stone", (-end, 0, 13.9), (end, 0.7, 14.6))
            merlon(b, -end, -end + 2.6, 0.7, 14.55, 15.92, 0.9)
            merlon(b, end - 2.6, end, 0.7, 14.55, 15.92, 0.95)
            if w > 10:
                merlon(b, -1.2, 1.2, 0.7, 14.55, 15.92)
    with tone(b, 0.85):
        b.face("paving", [(-6, -6.9, 14.02), (6, -6.9, 14.02), (6, -0.9, 14.02), (-6, -0.9, 14.02)])


def drawbridge(b):
    """The lowered plate and the chains that hold it. Its top is where the original's is."""
    z = 0.507
    b.box("roof_copper", (-3.2, -15.0, -0.2), (3.2, -1.5, z - 0.005), top=False)
    for y0, y1, share in ((-15.0, -6.9, 1), (-6.9, -1.5, 0.67)):
        b.quad("pron_castle_plate", (-3.2, y0, z), (3.2, y0, z), (3.2, y1, z), (-3.2, y1, z), v=(0, share))
    for s in (-1, 1):
        a, c, n = Vector((s * 3.15, -14.7, z)), Vector((s * 3.15, -7.0, 8.3)), 20
        for i in range(n):  # links, flat and upright by turns
            p, q = a.lerp(c, (i - 0.12) / n), a.lerp(c, (i + 1.12) / n)
            across = Vector((0.1, 0, 0)) if i % 2 else Vector((0, -0.07, 0.07))
            for t in (-1, 1):
                b.beam("iron", p + across * t, q + across * t, 0.07, 0.07)


def curtain_side(b, w, seed, windows=(-1.5, 1.5)):
    """One face of the low wall: teal and white edges, small windows, the carved leaves under its top."""
    edge = w / 2
    pebbles(b, -edge, edge, 0.62, 0.45, round(w * 1.1), 0.1, seed)
    flat(b, "castle_stone", -edge, edge, 1.07, 8)
    bar(b, "roof_copper", -edge, edge, 1.07, 1.42, 0.12, TEAL)
    stone_row(b, -edge, edge, 1.42, 1.6, 0.1)
    for s in (-1, 1):
        bar(b, "roof_copper", s * (edge - 0.3), s * edge, 1.6, 6.5, 0.12, TEAL)
        quoins(b, s * (edge - 0.52), s * (edge - 0.3), 1.6, 6.5, 0.1)
    for x in windows:
        pane(b, x - 0.45, x + 0.45, 4.75, 6.0, cross=1, size=0.16)
    b.face("carved", [(-edge, -0.16, 6.45), (-edge, 0, 6.45), (edge, 0, 6.45), (edge, -0.16, 6.45)])
    strip(b, "pron_castle_leaves", -edge, edge, 6.45, 7.9, -0.16, 9.8)
    bar(b, "carved", -edge, edge, 7.86, 8.0, 0.24)
    proud_stones(b, -edge + 0.6, edge - 0.6, 1.7, 6.3, round(w * 1.1), seed, [(x - 0.75, x + 0.75, 4.4, 6.4) for x in windows])


def curtain(b, s):
    """The low wall from the gatehouse round to the great tower, and the small turret at its corner."""
    for angle, out, along, w in ((0, 10.85, s * 11, 10), (180, -8.95, -s * 12, 8), (90 * s, 7.95, -s * 4.9, 8), (-90 * s, -6.05, s * 5.9, 10)):
        with side(b, angle, out, along):
            curtain_side(b, w, 301 + round(w), (-1.5, 1.5) if out != -6.05 else (-2.5 * s,))
    for x0, x1, y0, y1 in ((5.95, 16.1, -10.92, -8.88), (5.95, 8.02, -8.88, -0.9)):
        x0, x1 = sorted((s * x0, s * x1))
        with tone(b, OCHRE):
            b.box("lime_wall", (x0, y0, -1), (x1, y1, 0.62))
        with tone(b, 0.85):
            b.face("paving", [(x0, y0, 8), (x1, y0, 8), (x1, y1, 8), (x0, y1, 8)])
    for line in ([(6.0, -0.9), (6.0, -10.9), (16.0, -10.9)], [(8.0, -0.9), (8.0, -8.9), (16.0, -8.9)]):
        for (ax, ay), (cx, cy) in zip(line, line[1:]):
            x0, x1 = sorted((s * ax, s * cx))
            b.box("carved", (x0 - 0.14, min(ay, cy) - 0.14, 8), (x1 + 0.14, max(ay, cy) + 0.14, 8.22))
    x, y, r = s * 6.0, -10.9, 1.64  # the small turret with the domed top
    foot(b, r + 0.06, x, y, -90)
    drum(b, "castle_stone", 8, [(r, 1.18), (r, 6.3)], x, y, -90, cap=False)
    with tone(b, TEAL):
        for z in (1.15, 3.1):
            drum(b, "roof_copper", 8, [(r, z), (r + 0.08, z + 0.04), (r + 0.08, z + 0.26), (r, z + 0.3)], x, y, -90, cap=False)
    with tone(b, 0.9):
        drum(b, "carved", 8, [(r, 6.15), (r + 0.16, 6.3), (r + 0.16, 6.45), (r - 0.04, 6.5), (1.4, 6.95), (0.85, 7.3), (0.2, 7.48), (0.16, 7.7)], x, y, -90)
    for i in range(8):
        def face(w):
            pebbles(b, -w / 2, w / 2, 0.62, 0.53, 2, 0.05, i)
            dentils(b, -w / 2, w / 2, 4.5, 0.5, 2, 0.08)
            proud_stones(b, -w / 2, w / 2, 1.6, 4.3, 1, i + 310)
        on_drum(b, 8, r, i, face, x, y, -90)


@stands_for("프론테라성입구", symmetric=True)
@aged
def castle_front(b):
    """The front of Prontera castle."""
    hall(b)
    gatehouse(b)
    drawbridge(b)
    for s in (-1, 1):
        corner_turret(b, s)
        curtain(b, s)
        keep_tower(b, s * 20.1, -9.3)


# --- the bridge ---------------------------------------------------------------

def railing(b, x, deck):
    """Little posts with pointed arches between them under a brick rail, and a stone block at each end."""
    n = 5
    for i in range(n + 1):
        y = -7.25 + 14.5 * i / n
        with tone(b, (0.62, 0.64, 0.46)):
            b.box("carved", (x - 0.11, y - 0.17, deck), (x + 0.11, y + 0.17, 8.12), top=False)
        if i < n:
            m, r = y + 1.45, 1.3
            line = [(m - r * math.cos(math.pi * k / 6), 7.45 + 0.6 * math.sin(math.pi * k / 6)) for k in range(7)]
            with tone(b, BROWN):
                for (p, pz), (q, qz) in zip(line, line[1:]):
                    b.beam("carved", (x, p, pz), (x, q, qz), 0.1, 0.08)
    with tone(b, BRICK):
        b.box("carved", (x - 0.17, -7.3, 8.1), (x + 0.17, 7.25, 8.38), bottom=True)
    for y in (-7.61, 7.61):
        for wide, z0, z1, tint in ((0, deck - 0.05, 8.35, (0.80, 0.80, 0.62)), (0.04, deck + 0.02, deck + 0.2, BRICK), (0.05, 8.33, 8.52, PALE),
                                   (-0.08, 8.52, 8.63, PALE)):
            with tone(b, tint):
                b.box("carved", (x - 0.3 - wide, y - 0.4 - wide, z0), (x + 0.3 + wide, y + 0.4 + wide, z1), bottom=True)


def pier(b, y):
    """A pier that widens under the deck, with little columns round its foot."""
    rings = [[(-w, y - d, z), (w, y - d, z), (w, y + d, z), (-w, y + d, z)]
             for w, d, z in ((0.96, 0.55, 1.5), (0.96, 0.55, 4.9), (1.1, 0.62, 5.5), (1.46, 0.85, 6.5))]
    for low, high in zip(rings, rings[1:]):
        for i in range(4):
            j = (i + 1) % 4
            b.face("cobble", [low[i], low[j], high[j], high[i]])
    with tone(b, 0.7):
        b.box("carved", (-0.9, y - 0.49, -1), (0.9, y + 0.49, 1.5))
    with tone(b, BRICK):
        for z in (0, 1.42):
            b.box("carved", (-1.02, y - 0.6, z), (1.02, y + 0.6, z + 0.18), bottom=True)
    with tone(b, (0.72, 0.74, 0.54)):
        for s in (-1, 1):
            for k in range(6):
                b.box("carved", (-0.92 + k * 0.33, y + s * 0.49 - 0.06, 0.18), (-0.74 + k * 0.33, y + s * 0.49 + 0.06, 1.42), top=False)
            for k in range(3):
                b.box("carved", (s * 0.9 - 0.06, y - 0.48 + k * 0.38, 0.18), (s * 0.9 + 0.06, y - 0.28 + k * 0.38, 1.42), top=False)


@stands_for("성_다리", symmetric=True)
@aged
def castle_bridge(b):
    """The bridge to the castle on two flared piers. The way over it is flat at the original's height."""
    half, long, deck, rng = 2.36, 8.01, 7.176, random.Random(6)
    b.face("cobble", [(-half, -long, 6.5), (-half, long, 6.5), (half, long, 6.5), (half, -long, 6.5)])
    b.face("dark", [(-0.95, -long, deck - 0.06), (0.95, -long, deck - 0.06), (0.95, long, deck - 0.06), (-0.95, long, deck - 0.06)])

    def rows(n):
        return [(-long + 2 * long * i / n, -long + 2 * long * (i + 1) / n) for i in range(n)]
    for y0, y1 in rows(18):  # the worn slabs of the middle
        with tone(b, mixed((0.86, 0.86, 0.66), rng.uniform(0.72, 1.0))):
            b.box("lime_wall", (-0.92, y0 + 0.02, deck - 0.1), (0.92, y1 - 0.02, deck - rng.uniform(0, 0.015)))
    for s in (-1, 1):
        x0, x1 = sorted((s * 0.92, s * 1.85))
        b.face("cobble", [(x0, -long, deck), (x1, -long, deck), (x1, long, deck), (x0, long, deck)])
        x0, x1 = sorted((s * 1.85, s * half))
        for y0, y1 in rows(40):  # a kerb of bricks on edge
            with tone(b, mixed(BRICK, rng.uniform(0.6, 1.1))):
                b.box("carved", (x0, y0 + 0.015, deck - 0.22), (x1, y1 - 0.015, deck + 0.015))
        with side(b, 90 * s, half):
            flat(b, "cobble", -long, long, 6.5, deck, 0.04)
            for z in (6.5, 6.98):
                bar(b, "carved", -long, long, z, z + 0.12, 0.03, BRICK)
        railing(b, s * 2.04, deck)
    for angle in (0, 180):
        with side(b, angle, long):
            flat(b, "cobble", -half, half, 6.5, deck)
    for y in (-3.65, 3.45):
        pier(b, y)
