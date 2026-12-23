"""The street trees of Einbroch: thin trees in tapered steel planters, their autumn-brown leaves in flat tiers."""
import math
import random

from mathutils import Vector

import builder

from . import LEAVES, stands_for

UP = Vector((0, 0, 1))
LEAVES["ein_leaves"] = ("st_tree02", (1.05, 1.0, 1.0))
LEAVES["ein_twigs"] = ("st_tree03", (1.05, 1.0, 1.0))
builder.CUT_OUT.update({"ein_leaves", "ein_twigs"})
builder.MATERIALS.update({"ein_leaves": (1, 0.8), "ein_twigs": (1, 0.8)})

# The original's tiers of leaves: height and reach (cells), lowest first.
TIERS = [(2.58, 4.2), (3.53, 2.5), (3.94, 3.6), (4.9, 2.6), (5.59, 3.1), (6.2, 2.2), (6.9, 2.1), (7.44, 1.4)]
FOOT = Vector((0.2, -0.22, 0.0))


def planter(p, rng):
    """A five-sided steel pot, 0.85 out at the ground and 0.5 at its rim 1.83 up, earth inside."""
    sides = 5
    ring = lambda r, z, turn=0.3: [FOOT + Vector((r * math.cos(turn + 2 * math.pi * k / sides), r * math.sin(turn + 2 * math.pi * k / sides), z))
                                  for k in range(sides)]
    low, high, lip = ring(0.92, 0.0), ring(0.56, 1.83), ring(0.62, 1.9)
    inner = ring(0.5, 1.75)
    for k in range(sides):
        j = (k + 1) % sides
        n = ((low[k] + low[j]) / 2 - FOOT)
        n.z = 0.35
        for a, c, e, f in ((low[k], low[j], high[j], high[k]), (high[k], high[j], lip[j], lip[k]), (lip[k], lip[j], inner[j], inner[k])):
            p.faces.append(("ein_iron", [a, c, e, f], [(0, 0), (1, 0), (1, 1), (0, 1)], [n.normalized()] * 4, (0.95, 0.95, 0.95, 0.8)))
    p.faces.append(("ein_soil", inner, [(0.5 + 0.4 * math.cos(2 * math.pi * k / sides), 0.5 + 0.4 * math.sin(2 * math.pi * k / sides)) for k in range(sides)],
                    [UP] * sides, (0.45, 0.4, 0.38, 0.7)))


@stands_for("나무01", plant=True)
def street_tree(p):
    """A straight thin trunk to 8.8, boughs in tiers with flat sprays of brown and orange leaves, as the original's
    eight tiers of leaves (2.6 to 7.4 up, reaching 4.2 at the lowest); three variants, each turned and sized a little."""
    variant = getattr(p, "variant", 0)
    p.rng = rng = random.Random(510 + variant)
    planter(p, rng)
    lean = Vector((rng.uniform(-0.12, 0.12), rng.uniform(-0.12, 0.12), 0))
    height = 8.8 * rng.uniform(0.97, 1.02)
    trunk = [FOOT + Vector((0, 0, z)) + lean * (z / height) ** 1.4 for z in (1.6, 2.4, 3.6, 4.9, 6.2, 7.4, height)]
    p.limb("bark", trunk, [0.26, 0.23, 0.2, 0.16, 0.12, 0.08, 0.03], 7, 0.7)
    for t, (z, reach) in enumerate(TIERS):
        boughs = 5 if reach > 3 else 4
        start = rng.uniform(0, 2 * math.pi)
        centre = FOOT + Vector((0, 0, z)) + lean * (z / height) ** 1.4
        for k in range(boughs):
            a = start + 2 * math.pi * (k + rng.uniform(-0.2, 0.2)) / boughs
            out = Vector((math.cos(a), math.sin(a), 0))
            long = reach * rng.uniform(0.75, 0.98)
            tip = centre + out * long + UP * (rng.uniform(-0.15, 0.25))
            mid = centre + out * long * 0.5 + UP * rng.uniform(0.15, 0.35)
            p.limb("bark", [centre, mid, tip], [0.07, 0.045, 0.015], 4, 0.6)
            cards = 3 + round(long * 1.6)
            for i in range(cards):
                share = 0.35 + 0.65 * (i + rng.uniform(0, 0.8)) / cards
                base = centre.lerp(mid, share * 2) if share < 0.5 else mid.lerp(tip, share * 2 - 1)
                face = (UP * rng.uniform(1.0, 1.6) + out * rng.uniform(-0.4, 0.5)
                        + Vector((rng.uniform(-0.5, 0.5), rng.uniform(-0.5, 0.5), 0))).normalized()
                size = rng.uniform(1.4, 2.0) * (0.8 + 0.25 * long / 4.2)
                light = 0.55 + 0.4 * share * (0.7 + 0.3 * t / len(TIERS))
                normal = (out * 0.7 + UP).normalized()
                p.card("ein_leaves", base + UP * 0.08, size, face, normal, light, rng.uniform(0.88, 1.05))
    for k in range(4):  # the twigs at the top
        a = k * 1.7 + rng.uniform(0, 0.4)
        at = trunk[-1] - UP * (0.6 + 0.3 * k)
        face = (UP * 0.4 + Vector((math.cos(a), math.sin(a), 0))).normalized()
        p.card("ein_twigs", at + face * 0.5, rng.uniform(1.4, 1.9), face, (face + UP).normalized(), 0.85)


street_tree.variants = 3


def _vary(seed):
    rng = random.Random(seed)
    from mathutils import Matrix
    return Matrix.Rotation(rng.uniform(0, 2 * math.pi), 4, "Z") @ Matrix.Scale(rng.uniform(0.93, 1.06), 4)


street_tree.vary = _vary
