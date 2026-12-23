"""Rachel's trees: old, wide highland trees with gnarled trunks and thin crowns (라헬/나무01), and two leafless ones.

The original 나무01 (91 in the town) is a thick trunk that parts at about 4 cells into crooked limbs; twig cards with
a few leaves (aru_tr02) hang from 3 to 14.7 high and reach 7 cells out. 나무02 (13 across, 14 high) and 나무03
(5.5 across, 4.5 high) are the same tree without leaves. Built like Prontera's street tree (twig cards of CC0
leaves, pron_tree_leaves, prontera/garden.py), but with these shapes; the leaves are a little paler and greyer, as the
original's are for the cold high ground.
"""
import math
import random

from mathutils import Vector

import builder
from prontera.garden import spray, tree_vary

from . import LEAVES, R, stands_for

UP = Vector((0, 0, 1))
LEAF_TINT = (0.80, 0.82, 0.58)  # multiplied into the CC0 leaves' colour: the original's are dull olive
# The original's own twig sheet (aru_tr02: four twigs with a few leaves, two by two), cut out by take_pictures.py; the
# crowns mix its cards with CC0 leaves.
LEAVES["rc_twigs"] = ("aru_tr02", (1.0, 1.0, 1.0))
builder.CUT_OUT.add("rc_twigs")
builder.MATERIALS["rc_twigs"] = (1, 0.9)
TWIG_SHARE = 0.5


def _bend(rng, start, way, length, steps, wander, rise):
    """A crooked path from start, heading `way` and bending upwards by `rise` (a share of its length)."""
    path, at = [start.copy()], start.copy()
    way = way.normalized()
    for i in range(steps):
        turn = Vector((rng.uniform(-wander, wander), rng.uniform(-wander, wander), rng.uniform(-wander, wander) * 0.5))
        way = (way + turn + UP * rise / steps).normalized()
        at = at + way * (length / steps)
        path.append(at.copy())
    return path


def _radii(r0, r1, n):
    return [r0 + (r1 - r0) * (i / (n - 1)) ** 0.8 for i in range(n)]


def old_tree(p, seed, height, reach, fork, limbs, leafy=1.0):
    """A gnarled trunk up to `fork`, crooked limbs from there out to `reach` and up to `height`, twigs at their ends.

    leafy: how many leaf cards to a twig (0: bare)."""
    variant = getattr(p, "variant", 0)
    p.rng = rng = random.Random(seed + 13 * variant)
    lean = Vector((rng.uniform(-0.5, 0.5), rng.uniform(-0.5, 0.5), 0))
    trunk = [Vector((0, 0, -0.4)), Vector((0, 0, 0.5))]
    for k in range(1, 5):
        z = 0.5 + (fork - 0.5) * k / 4
        trunk.append(Vector((0, 0, z)) + lean * (z / fork) ** 1.3 + Vector((rng.uniform(-0.15, 0.15), rng.uniform(-0.15, 0.15), 0)))
    thick = 0.55 * reach / 6.5 + 0.1
    p.limb("bark", trunk, [thick * 1.5, thick * 1.2, thick * 1.0, thick * 0.92, thick * 0.85, thick * 0.8], 9, 0.62)
    # The roots: short swellings round the foot.
    for k in range(5):
        a = k * 1.2566 + rng.uniform(-0.3, 0.3)
        out = Vector((math.cos(a), math.sin(a), 0))
        p.limb("bark", [out * 0.1 + UP * 0.6, out * (thick * 1.3) + UP * 0.1, out * (thick * 2.0) - UP * 0.2],
               [thick * 0.42, thick * 0.3, thick * 0.16], 6, 0.55)
    top = trunk[-1]
    twigs = []
    for k in range(limbs):
        a = k * 2 * math.pi / limbs + rng.uniform(-0.35, 0.35)
        out = Vector((math.cos(a), math.sin(a), 0))
        climb = rng.uniform(0.05, 0.65) if k else 1.6  # one limb goes on up the middle
        length = (reach * rng.uniform(0.9, 1.1) * (1.25 - 0.25 * climb)) if k else (height - fork) * 0.6
        root = trunk[-2].lerp(top, rng.uniform(0.3, 1.0))
        path = _bend(rng, root, out * (1.0 if k else 0.25) + UP * (0.4 + climb * 0.7), length, 4, 0.3, 0.15 + climb * 0.4)
        # Keep the top under `height`.
        over = path[-1].z - height * rng.uniform(0.82, 0.98)
        if over > 0:
            path = [q - UP * over * (i / (len(path) - 1)) ** 1.5 for i, q in enumerate(path)]
        p.limb("bark", path, _radii(thick * 0.62, thick * 0.12, len(path)), 7, 0.6)
        # Branches from the outer half of the limb, and twigs at the end of each.
        for i in range(2, len(path)):
            for _ in range(2 if i < len(path) - 1 else 3):
                b = a + rng.uniform(-1.2, 1.2)
                way = Vector((math.cos(b), math.sin(b), rng.uniform(0.1, 0.9)))
                branch = _bend(rng, path[i], way, length * rng.uniform(0.25, 0.42), 3, 0.5, 0.2)
                p.limb("bark", branch, _radii(thick * 0.2, thick * 0.04, len(branch)), 5, 0.6)
                twigs.append((branch[-2], branch[-1]))
                twigs.append((branch[1], branch[2]))
    if leafy <= 0:
        for foot, end in twigs:  # bare twigs
            way = (end - foot).normalized()
            for _ in range(2):
                tip = end + (way + Vector((rng.uniform(-0.7, 0.7), rng.uniform(-0.7, 0.7), rng.uniform(-0.2, 0.6)))).normalized() * rng.uniform(0.4, 0.9)
                p.limb("bark", [end, tip], [0.035, 0.008], 3, 0.6)
        return
    middle = Vector((lean.x, lean.y, (fork + height) * 0.55))

    def crown_normal(at):
        out = at - middle
        out.z *= 0.6
        return (out.normalized() + UP * 0.5).normalized()

    def crown_light(at):
        flat = Vector((at.x - middle.x, at.y - middle.y, 0)).length / reach
        return 0.58 + 0.32 * min(1.0, flat) ** 1.2 + 0.1 * max(0.0, min(1.0, (at.z - fork) / (height - fork)))

    for foot, end in twigs:
        way = (end - foot).normalized()
        for _ in range(max(1, round(leafy * rng.uniform(2.4, 4.0)))):
            twig = rng.random() < TWIG_SHARE
            size = rng.uniform(1.6, 2.3) if twig else rng.uniform(1.3, 1.9)
            along = (way + Vector((rng.uniform(-0.6, 0.6), rng.uniform(-0.6, 0.6), rng.uniform(-0.1, 0.5)))).normalized()
            facing = (UP * rng.uniform(0.5, 1.1) + Vector((rng.uniform(-0.6, 0.6), rng.uniform(-0.6, 0.6), 0))).normalized()
            base = foot.lerp(end, rng.uniform(0.2, 1.0))
            at = base + along * size * 0.5
            spray(p, "rc_twigs" if twig else "pron_tree_leaves", base, along, facing, size, crown_normal(at), crown_light(at), rng)
    for i, (mat, points, uvs, normals, tint) in enumerate(p.faces):
        if mat == "pron_tree_leaves":
            p.faces[i] = (mat, points, uvs, normals, (tint[0] * LEAF_TINT[0], tint[1] * LEAF_TINT[1], tint[2] * LEAF_TINT[2], tint[3]))


@stands_for(R + "나무01.rsm", plant=True)
def highland_tree(p):
    """14 across, 14.7 high, the trunk parting at 4."""
    old_tree(p, 910, 14.0, 6.6, 4.2, 6, leafy=1.0)


@stands_for(R + "나무02.rsm", plant=True)
def dead_tree(p):
    """The bare one, 13 across and 14 high."""
    old_tree(p, 920, 13.5, 6.3, 4.0, 5, leafy=0)


@stands_for(R + "나무03.rsm", plant=True)
def small_dead_tree(p):
    """The small bare one, 5.5 across and 4.5 high (the map grows it a little)."""
    old_tree(p, 930, 4.5, 2.6, 1.6, 4, leafy=0)


highland_tree.variants = 3
dead_tree.variants = small_dead_tree.variants = 2
highland_tree.vary = dead_tree.vary = small_dead_tree.vary = tree_vary
