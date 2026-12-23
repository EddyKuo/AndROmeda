"""Veins' oasis tree (라헬/나무01, 23 of them round the pond and the brook): a crooked trunk that forks into four
limbs, its crown loose and open, 14.7 high and about 14 across, in dusty olive leaves.

Built like Prontera's and Izlude's trees (prontera/garden.py spray: twig cards of CC0 leaves) with the original's
shape; the leaves are ven_olive (grade_veins.py). Its file name is Rachel's and also that of Veins' own 나무01
(사막도시), so it is keyed by its path (build_city.maker_name) and reaches the map through build_town.borrow
(--made veins=...), which makes plants of it wherever it stands.
"""
import math
import random

from mathutils import Vector

import builder
from prontera.garden import spray, tree_vary

from . import stands_for

builder.CUT_OUT.add("ven_olive")
UP = Vector((0, 0, 1))


def olive(p, height=14.4, fork=5.2, reach=6.6, seed=900):
    variant = getattr(p, "variant", 0)
    p.rng = rng = random.Random(seed + variant)
    height *= rng.uniform(0.95, 1.03)
    lean = Vector((rng.uniform(-0.5, 0.5), rng.uniform(-0.5, 0.5), 0))
    # The trunk: thick, crooked, leaning a little.
    trunk = [Vector((0, 0, -0.3)), Vector((0, 0, 0.6)), Vector((0.2, -0.1, 2.0)) + lean * 0.3, Vector((-0.1, 0.15, 3.6)) + lean * 0.6,
             Vector((0.1, 0.0, fork)) + lean]
    p.limb("bark", trunk, [0.95, 0.72, 0.62, 0.58, 0.5], 9, 0.62)
    for k in range(4):  # roots spreading at its foot
        a = k * 1.7 + rng.uniform(-0.3, 0.3)
        out = Vector((math.cos(a), math.sin(a), 0))
        p.limb("bark", [Vector((0, 0, 0.6)), out * 0.9 + UP * 0.12, out * 1.5 - UP * 0.05], [0.32, 0.2, 0.1], 5, 0.55)
    middle = Vector((lean.x, lean.y, fork + (height - fork) * 0.5))

    def light_of(at):
        out = at - middle
        return 0.55 + 0.4 * max(0.0, min(1.0, out.length / reach)) + 0.08 * max(0.0, out.normalized().z)

    def normal_of(at):
        return ((at - middle).normalized() + UP * 0.4).normalized()

    top = trunk[-1]
    for i in range(4):  # four limbs out of the fork
        a = i * 1.57 + rng.uniform(-0.35, 0.35)
        out = Vector((math.cos(a), math.sin(a), 0))
        length = rng.uniform(0.75, 0.95)
        limb = [top, top + out * reach * 0.3 * length + UP * (height - fork) * 0.32,
                top + out * reach * 0.68 * length + UP * (height - fork) * 0.58, top + out * reach * 0.95 * length + UP * (height - fork) * 0.74]
        p.limb("bark", limb, [0.42, 0.3, 0.18, 0.06], 7, 0.6)
        # Boughs off each limb, each with its twigs of leaves; open, so that the sky shows through as in the original.
        for j in range(6):
            t = 0.4 + 0.6 * (j + rng.uniform(0, 0.7)) / 6
            seg = min(2, int(t * 3))
            root = limb[seg].lerp(limb[seg + 1], t * 3 - seg)
            way = (out * rng.uniform(0.6, 1.1) + Vector((rng.uniform(-0.7, 0.7), rng.uniform(-0.7, 0.7), rng.uniform(-0.1, 0.5)))).normalized()
            long = reach * rng.uniform(0.28, 0.42) * (1.1 - 0.4 * t)
            bough = [root, root + way * long * 0.5 + UP * 0.3, root + way * long + UP * rng.uniform(-0.2, 0.6)]
            p.limb("bark", bough, [0.12, 0.06, 0.02], 5, 0.55)
            for c in range(8):
                share = 0.3 + 0.7 * (c + rng.uniform(0, 0.8)) / 8
                base = bough[0].lerp(bough[1], share * 2) if share < 0.5 else bough[1].lerp(bough[2], share * 2 - 1)
                along = (way * rng.uniform(0.3, 1.0) + UP * rng.uniform(-0.3, 0.6) +
                         Vector((rng.uniform(-0.6, 0.6), rng.uniform(-0.6, 0.6), 0))).normalized()
                facing = (UP * rng.uniform(0.4, 1.0) + way * rng.uniform(-0.3, 0.6) +
                          Vector((rng.uniform(-0.6, 0.6), rng.uniform(-0.6, 0.6), 0))).normalized()
                size = rng.uniform(1.7, 2.5)
                at = base + along * size * 0.5
                spray(p, "ven_olive", base - along * 0.1, along, facing, size, normal_of(at), light_of(at), rng)
        for c in range(6):  # the limb's own tip
            base = limb[-1] - UP * rng.uniform(0, 0.6)
            along = (UP * 1.4 + out * rng.uniform(0.2, 0.8) + Vector((rng.uniform(-0.6, 0.6), rng.uniform(-0.6, 0.6), 0))).normalized()
            size = rng.uniform(1.3, 1.8)
            spray(p, "ven_olive", base, along, (UP + out).normalized(), size, normal_of(base), light_of(base) + 0.05, rng)


@stands_for("data/model/라헬/나무01.rsm", plant=True)
def oasis_tree(p):
    olive(p)


oasis_tree.variants = 3
oasis_tree.vary = tree_vary
