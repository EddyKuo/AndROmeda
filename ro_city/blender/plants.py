"""Trees, shrubs, bamboo and rocks in the places of the original plants.

Crowns are clusters of leaf cards whose light follows the crown's round shape,
not each card, so that they read as soft masses from the game camera.
"""
import math
import random

import bpy
from mathutils import Matrix, Vector, noise

import builder

MODELS = {}
UP = Vector((0, 0, 1))


def stands_for(*names):
    def keep(function):
        for name in names:
            MODELS[name] = function
        return function
    return keep


class Plant:
    """Faces with their own normals and light, joined into one mesh."""

    def __init__(self):
        self.faces = []  # material, points, uvs, normals, (r, g, b, light)
        self.rng = random.Random(1)

    def limb(self, mat, path, radii, sides=7, light=0.8):
        """A tapering branch along a path."""
        size = builder.MATERIALS[mat][0]
        path, rings, run = [Vector(p) for p in path], [], 0.0
        for i, p in enumerate(path):
            ahead = (path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]).normalized()
            side = ahead.cross(Vector((0.3, 1, 0.1))).normalized()
            other = ahead.cross(side)
            run += (p - path[i - 1]).length / size if i else 0
            ring = []
            for k in range(sides + 1):
                a = 2 * math.pi * k / sides
                out = side * math.cos(a) + other * math.sin(a)
                ring.append((p + out * radii[i], out, (k / sides * max(1, round(6.3 * radii[0] / size)), run)))
            rings.append(ring)
        for low, high in zip(rings, rings[1:]):
            for k in range(sides):
                corners = [low[k], low[k + 1], high[k + 1], high[k]]
                self.faces.append((mat, [c[0] for c in corners], [c[2] for c in corners], [c[1] for c in corners],
                                   (1, 1, 1, light)))

    def card(self, mat, at, size, face, normal, light, tint=1.0):
        """One picture of leaves, facing roughly `face`, lit as if its surface faced `normal`."""
        rng = self.rng
        face = face.normalized()
        side = face.cross(Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-1, 1)))).normalized() * size / 2
        up = face.cross(side)
        points = [at - side - up, at + side - up, at + side + up, at - side + up]
        normals = [(normal + (p - at) * (0.5 / size)).normalized() for p in points]
        t = tint * rng.uniform(0.85, 1.0)
        self.faces.append((mat, points, [(0, 0), (1, 0), (1, 1), (0, 1)], normals, (t, t, t * rng.uniform(0.9, 1.0), light)))

    def crown(self, mat, centre, radii, count, size, spread=0.5, flat=0.0, dark=0.45):
        """Cards through a rounded mass; flat turns them towards the sky."""
        rng, centre = self.rng, Vector(centre)
        for i in range(count):
            z = 1 - 2 * (i + 0.5) / count
            a = i * 2.39996 + rng.uniform(-0.3, 0.3)
            r = math.sqrt(1 - z * z)
            out = Vector((r * math.cos(a), r * math.sin(a), z))
            deep = rng.uniform(0.62, 1.0)
            at = centre + Vector((out.x * radii[0], out.y * radii[1], out.z * radii[2])) * deep
            jitter = Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-1, 1))) * spread
            face = (out + jitter).normalized().lerp(UP, flat)
            light = dark + (1 - dark) * max(0.0, min(1.0, (deep - 0.55) / 0.45 * (0.6 + 0.4 * z) + 0.15 * z))
            self.card(mat, at, size * rng.uniform(0.8, 1.2), face, (out + UP * 0.5).normalized(), light)

    def mesh(self, name):
        mesh = bpy.data.meshes.new(name)
        slots, points, polygons, indices, uvs, normals, colors = {}, [], [], [], [], [], []
        for mat, corners, uv, normal, color in self.faces:
            polygons.append(list(range(len(points), len(points) + len(corners))))
            points.extend(p[:] for p in corners)
            indices.append(slots.setdefault(mat, len(slots)))
            uvs.extend(v for pair in uv for v in pair)
            normals.extend(n[:] for n in normal)
            colors.extend(v for _ in corners for v in color)
        mesh.from_pydata(points, [], polygons)
        for mat in slots:
            mesh.materials.append(builder.material(mat))
        mesh.polygons.foreach_set("material_index", indices)
        mesh.polygons.foreach_set("use_smooth", [True] * len(polygons))
        mesh.uv_layers.new(name="UVMap").data.foreach_set("uv", uvs)
        mesh.color_attributes.new("Color", "FLOAT_COLOR", "CORNER").data.foreach_set("color", colors)
        mesh.normals_split_custom_set(normals)
        return mesh


def bent(rng, height, lean, steps=6):
    """A trunk's path that wanders a little."""
    path, x, y = [], 0.0, 0.0
    a = rng.uniform(0, 2 * math.pi)
    for i in range(steps + 1):
        path.append((x, y, height * i / steps - (0.6 if i == 0 else 0)))
        a += rng.uniform(-0.8, 0.8)
        x += math.cos(a) * lean / steps
        y += math.sin(a) * lean / steps
    return path


def at_height(path, z):
    for p, q in zip(path, path[1:]):
        if q[2] >= z:
            return Vector(p).lerp(Vector(q), (z - p[2]) / (q[2] - p[2]))
    return Vector(path[-1])


def whorl(p, mat, centre, radius, droop, turn, normal, light, segments=10, rings=2):
    """One layer of a conifer's branches: the leaf sheet bent into a low cone that hangs at its rim.

    normal(point) and light(point) give the crown's own light, not the card's."""
    rng = p.rng
    rim = [radius * rng.uniform(0.86, 1.1) for _ in range(segments)]
    rim.append(rim[0])
    rows = [[(Vector(centre) + UP * droop * 0.15, (0.5, 0.5))]]
    for j in range(1, rings + 1):
        share, row = j / rings, []
        for k in range(segments + 1):
            a = turn + 2 * math.pi * k / segments
            r = rim[k] * share
            at = Vector(centre) + Vector((math.cos(a) * r, math.sin(a) * r, -droop * share ** 1.6))
            row.append((at, (0.5 + 0.49 * share * math.cos(a - turn), 0.5 + 0.49 * share * math.sin(a - turn))))
        rows.append(row)
    tone = rng.uniform(0.86, 1.0)
    tint = (tone, tone, tone * rng.uniform(0.9, 1.0))

    def put(corners):
        middle = sum((c[0] for c in corners), Vector()) / len(corners)
        p.faces.append((mat, [c[0] for c in corners], [c[1] for c in corners], [normal(c[0]) for c in corners], (*tint, light(middle))))
    for k in range(segments):
        put([rows[0][0], rows[1][k], rows[1][k + 1]])
    for j in range(1, rings):
        for k in range(segments):
            put([rows[j][k], rows[j + 1][k], rows[j + 1][k + 1], rows[j][k + 1]])


PAD = 3.0  # widest spray of needles, cells: one leaf sheet over more than this looks soft from near by


def conifer(p, mat, height, reach, low, layers, trunk, seed, lean=0.12, clumps=3, shape=0.9, belly=0.2, bark="pine_bark", fill=True):
    """A pine or fir as the original draws it: a bare trunk, then layer over layer of hanging branches up to a point.

    low is where the crown starts (share of the height); belly where it is widest; shape > 1 makes it more pointed.
    Clumps hang off each layer's rim so that the outline is not a clean cone. Variants differ by seed."""
    p.rng = rng = random.Random(seed * 7 + getattr(p, "variant", 0) * 131)
    path = bent(rng, height * 0.97, height * lean, 7)
    p.limb(bark, path, [trunk * (1.35 if i == 0 else 1 - 0.115 * i) for i in range(8)], 9, 0.7)
    base, top = height * low, height * 0.98

    def envelope(t):
        return reach * min(1.0, 0.62 + 0.38 * t / belly) * ((1 - t) / (1 - belly)) ** shape if t > belly else \
            reach * (0.62 + 0.38 * t / belly)

    def axis(z):
        return at_height(path, min(z, height * 0.96))

    def normal(at):
        middle = axis(at.z)
        out = Vector((at.x - middle.x, at.y - middle.y, 0))
        t = (at.z - base) / (top - base)
        return (out.normalized() * 0.85 + UP * (0.45 + 0.6 * t)).normalized() if out.length > 1e-4 else UP

    def light(at):
        middle = axis(at.z)
        t = max(0.0, min(1.0, (at.z - base) / (top - base)))
        out = min(1.0, Vector((at.x - middle.x, at.y - middle.y)).length / max(0.5, envelope(t)))
        return 0.42 + 0.58 * max(0.0, min(1.0, 0.25 + 0.5 * out + 0.35 * t))
    for k in range(layers):
        t = (k + rng.uniform(-0.25, 0.25)) / layers
        t = max(0.0, min(0.97, t))
        z = base + (top - base) * t
        r = max(envelope(t), reach * 0.08)
        middle = axis(z)
        turn = rng.uniform(0, 2 * math.pi)
        if t < 0.7:  # boughs that carry the layer, seen from below and between the layers
            for i in range(3 if r > 2 else 2):
                a = turn + 2 * math.pi * (i + rng.uniform(-0.2, 0.2)) / 3
                d = Vector((math.cos(a), math.sin(a), 0))
                tip = middle + d * r * 0.72 - UP * r * 0.12
                p.limb(bark, [middle - UP * 0.15, middle.lerp(tip, 0.5) + UP * 0.05, tip], [trunk * 0.32, trunk * 0.2, trunk * 0.06], 5, 0.55)
        segments = 10 if r > 2.2 else 7
        if r <= PAD:
            whorl(p, mat, middle + Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), 0)) * r * 0.06, r, r * 0.22, turn, normal, light, segments)
        else:  # a wide layer is several sprays round the trunk, so the needles keep their size
            whorl(p, mat, middle, r * 0.5, r * 0.1, turn, normal, light, 8)
            count = max(3, round(2 * math.pi * r * 0.58 / PAD))
            for i in range(count):
                a = turn + 2 * math.pi * (i + rng.uniform(-0.2, 0.2)) / count
                d = Vector((math.cos(a), math.sin(a), 0))
                size = min(PAD, r * 0.5) * rng.uniform(0.9, 1.1)
                whorl(p, mat, middle + d * (r - size) - UP * r * 0.1, size, size * 0.3, rng.uniform(0, 6.3), normal, light, 8)
        if fill and r > 1.2:
            whorl(p, mat, middle + UP * (top - base) / layers * 0.45, r * 0.72, r * 0.24, turn + 0.9, normal, light, 7, 1)
        for i in range(clumps if r > 1.5 else 0):
            a = turn + 2 * math.pi * (i + rng.uniform(0.1, 0.9)) / clumps
            d = Vector((math.cos(a), math.sin(a), 0))
            size = r * rng.uniform(0.38, 0.55)
            whorl(p, mat, middle + d * r * rng.uniform(0.62, 0.82) - UP * r * rng.uniform(0.08, 0.18), size, size * 0.35,
                  rng.uniform(0, 6.3), normal, light, 6, 1)
    whorl(p, mat, axis(top) + UP * 0.2, reach * 0.12, reach * 0.12, 0.0, normal, light, 6, 1)


def vary(seed):
    """A turn about the trunk and a little more or less size, the same in every build."""
    rng = random.Random(seed)
    return Matrix.Rotation(rng.uniform(0, 2 * math.pi), 4, "Z") @ Matrix.Scale(rng.uniform(0.92, 1.07), 4)


def kinds(n, turn=True):
    """Marks a maker as having n variants and, with turn, a turn and size of its own in each place."""
    def keep(function):
        function.variants = n
        if turn:
            function.vary = vary
        return function
    return keep


@stands_for("소나무")
@kinds(4)
def tall_pine(p):
    """The tall pine: a dense crown from a third of the way up, widest low down, 16 high and 15 across."""
    conifer(p, "pine", 16.0, 6.4, 0.4, 12, 0.7, 3, lean=0.08, clumps=4, shape=0.95, belly=0.2)


@stands_for("나무")
@kinds(3)
def garden_pine(p):
    """The palace's old pines: a leaning trunk and fewer, heavier layers in clumps."""
    conifer(p, "jade_pine", 10.8, 4.9, 0.36, 6, 0.6, 8, lean=0.25, clumps=5, shape=0.55, belly=0.35, fill=False)


@stands_for("묘르닐_침엽수")
@kinds(3)
def small_pine(p):
    conifer(p, "jade_pine", 7.6, 2.7, 0.26, 8, 0.3, 5, lean=0.06, clumps=3, shape=1.0, belly=0.12)


@stands_for("나무03")
@kinds(3)
def cedar(p):
    """A pointed conifer in tiers."""
    p.rng = rng = random.Random(4 + 101 * getattr(p, "variant", 0))
    p.limb("bark", [(0, 0, -0.6), (0, 0, 3), (0, 0, 12.2)], [0.55, 0.42, 0.06], 8, 0.6)
    for k in range(9):
        t = k / 8
        r = 4.1 * (1 - t) ** 0.85 + 0.25
        z = 2.4 + 9.9 * t
        n = max(5, round(13 * (1 - t) + 4))
        for i in range(n):
            a = 2 * math.pi * (i + 0.5 * (k % 2)) / n + rng.uniform(-0.15, 0.15)
            out = Vector((math.cos(a), math.sin(a), 0))
            size = 1.5 + r * 0.42
            p.card("cedar", out * r * 0.66 + UP * (z + rng.uniform(-0.15, 0.15)), size, out * 0.75 + UP, out * 0.8 + UP * 0.6,
                   0.55 + 0.4 * t)


def broad_tree(p, mat, height, trunk, crowns, seed, bark="bark", size=3.0):
    """A leafy tree. crowns: (x, y, z, radius across, radius up, cards)."""
    variant = getattr(p, "variant", 0)
    p.rng = rng = random.Random(seed + 101 * variant)
    path = bent(rng, height * 0.7, height * 0.08)
    p.limb(bark, path, [trunk * (1.4 if i == 0 else 1 - 0.09 * i) for i in range(7)], 9, 0.65)
    for x, y, z, across, up, cards in crowns:
        if variant:  # each variant moves its masses a little
            x, y, z = x + rng.uniform(-0.5, 0.5), y + rng.uniform(-0.5, 0.5), z + rng.uniform(-0.4, 0.3)
            across *= rng.uniform(0.9, 1.1)
        root = at_height(path, z * 0.62)
        tip = Vector((x, y, z))
        p.limb(bark, [root, root.lerp(tip, 0.6) + UP * 0.3, tip], [trunk * 0.5, trunk * 0.3, trunk * 0.1], 6, 0.5)
        p.crown(mat, tip, (across, across, up), cards, size, 0.5, 0.15)


@stands_for("나무02")
@kinds(3)
def round_tree(p):
    broad_tree(p, "broad", 12, 0.5, [(0, 0.2, 9.8, 2.4, 1.9, 18), (-2.6, -0.6, 7.8, 1.9, 1.4, 14), (2.5, 0.9, 7.2, 2.0, 1.3, 14),
                                     (0.4, -2.0, 7.4, 1.7, 1.2, 12), (-0.4, 2.2, 8.0, 1.7, 1.2, 11)], 6, size=3.6)


@stands_for("나무04")
def bare_trunk(p):
    """The tall trunks under the big canopies."""
    p.rng = rng = random.Random(9)
    path = bent(rng, 11.0, 0.7, 7)
    p.limb("old_bark", path, [0.85, 0.6, 0.55, 0.5, 0.48, 0.45, 0.42, 0.36], 10, 0.75)
    for k in range(4):
        a = k * 1.7 + 0.4
        root = at_height(path, 9.0 + 0.4 * k)
        p.limb("old_bark", [root, root + Vector((math.cos(a) * 1.6, math.sin(a) * 1.6, 0.9)), root + Vector((math.cos(a) * 3, math.sin(a) * 3, 1.3))],
               [0.24, 0.16, 0.06], 6, 0.6)


@stands_for("나무기둥01")
def old_trunk(p):
    """A great old trunk with spreading roots."""
    p.rng = rng = random.Random(2)
    p.limb("old_bark", [(0, 0, -0.8), (0.1, 0, 1), (0.2, 0.1, 3.4), (0, 0.2, 6.5), (0.2, 0, 11.5)], [3.4, 2.5, 1.9, 1.6, 1.0], 14, 0.8)
    for k in range(7):
        a = 2 * math.pi * k / 7 + rng.uniform(-0.2, 0.2)
        d = Vector((math.cos(a), math.sin(a), 0))
        p.limb("old_bark", [d * 1.6 + UP * 1.6, d * 3.1 + UP * 0.7, d * rng.uniform(4.4, 5.2) - UP * 0.4], [0.9, 0.6, 0.2], 7, 0.75)
    for a, z in ((0.4, 7.5), (2.6, 8.4), (4.4, 9.0)):
        d = Vector((math.cos(a), math.sin(a), 0))
        p.limb("old_bark", [d * 0.8 + UP * z, d * 2.6 + UP * (z + 1.6), d * 4.6 + UP * (z + 2.6)], [0.7, 0.45, 0.15], 7, 0.7)


@stands_for("나뭇잎01")
def canopy(p):
    """A broad sheet of leaves, hung on the tall trunks."""
    p.rng = rng = random.Random(13)
    for i in range(7):
        x = -5.4 + 1.8 * i
        y = 1.3 * math.sin(i * 1.9)
        p.crown("broad", (x, y, 0.7 + 0.35 * math.cos(i * 2.2)), (2.4, 2.6, 1.0), 17, 3.0, 0.45, 0.45, 0.5)


@stands_for("나뭇잎02")
def leaf_floor(p):
    p.rng = rng = random.Random(14)
    for _ in range(14):
        p.card("bush", Vector((rng.uniform(-3, 3), rng.uniform(-3, 3), rng.uniform(0.1, 0.35))), 2.6, UP + Vector((rng.uniform(-.3, .3), rng.uniform(-.3, .3), 0)),
               UP, 0.8)


def shrub(p, mat, radius, height, cards, size, seed):
    variant = getattr(p, "variant", 0)
    p.rng = rng = random.Random(seed + 101 * variant)
    for k in range(5):
        a = 2 * math.pi * k / 5 + (rng.uniform(-0.4, 0.4) if variant else 0)
        r = radius * (rng.uniform(0.4, 0.6) if variant else 0.5) if k else 0
        p.crown(mat, (r * math.cos(a), r * math.sin(a), height * rng.uniform(0.32, 0.48)), (radius * 0.55, radius * 0.55, height * 0.5),
                cards // 5, size, 0.5, 0.3, 0.45)


@stands_for("덤불02")
@kinds(3)
def bush(p):
    shrub(p, "bush", 4.4, 3.0, 65, 2.5, 21)


@stands_for("덤불01")
@kinds(3)
def low_bush(p):
    shrub(p, "bush", 4.4, 2.4, 55, 2.4, 22)


@stands_for("나무06")
@kinds(3)
def red_shrub(p):
    shrub(p, "maple", 3.5, 2.9, 60, 2.0, 23)


@stands_for("나무05")
@kinds(3)
def gold_shrub(p):
    shrub(p, "ginkgo", 3.5, 2.9, 60, 2.0, 24)


def bamboo(p, canes, height, spread, seed, leaves=7, size=2.0):
    """A clump: jointed canes that lean outwards and sprays of leaves on their upper half."""
    p.rng = rng = random.Random(seed)
    for k in range(canes):
        a = 2 * math.pi * k / canes + rng.uniform(-0.4, 0.4)
        d = Vector((math.cos(a), math.sin(a), 0))
        foot, tall = d * spread * 0.25 * rng.uniform(0.3, 1), height * rng.uniform(0.75, 1.0)
        path, radii = [], []
        joints = 9
        for j in range(joints + 1):
            t = j / joints
            p0 = foot + d * spread * 0.55 * t ** 2.2 + UP * (tall * t - (0.4 if j == 0 else 0))
            r = 0.15 * (1 - 0.65 * t)
            path += [p0, p0 + UP * 0.05]
            radii += [r * 1.22, r]
        p.limb("bamboo_green", path, radii, 6, 0.85)
        for j in range(leaves):
            t = 0.45 + 0.55 * (j + 0.5) / leaves
            b = rng.uniform(0, 2 * math.pi)
            out = Vector((math.cos(b), math.sin(b), 0))
            at = foot + d * spread * 0.55 * t ** 2.2 + UP * tall * t + out * size * 0.28
            p.card("bamboo_leaf", at, size * (1.15 - 0.3 * t), out * 0.6 + UP * rng.uniform(0.5, 1.0), out * 0.6 + UP * 0.7, 0.5 + 0.5 * t)


@stands_for("대나무01")
def tall_bamboo(p):
    bamboo(p, 6, 9.6, 2.6, 31, 8, 2.2)


@stands_for("대나무02")
def middle_bamboo(p):
    bamboo(p, 4, 6.2, 2.0, 32, 6, 1.7)


@stands_for("대나무03")
def bamboo_shoots(p):
    p.rng = rng = random.Random(33)
    for k in range(3):
        a = 2.1 * k
        x, y = 0.35 * math.cos(a), 0.35 * math.sin(a)
        p.limb("bamboo", [(x, y, -0.2), (x, y, 0.8), (x * 1.2, y * 1.2, 1.5 + 0.35 * k)], [0.22, 0.2, 0.02], 7, 0.85)


@stands_for("대나무04", "묘르닐_나무01", "묘르닐_나무02")
def bamboo_sprig(p):
    p.rng = rng = random.Random(34)
    for k in range(6):
        a = k * 1.05
        out = Vector((math.cos(a), math.sin(a), 0))
        p.card("bamboo_leaf", out * 0.9 + UP * rng.uniform(0.7, 1.4), 2.2, out + UP * 0.8, out * 0.5 + UP, 0.6 + 0.06 * k)


@stands_for("해변가_해초2", "풀")
def reeds(p):
    """Tall grass at the water: upright cards that cross."""
    p.rng = rng = random.Random(41)
    for k in range(6):
        a = math.pi * k / 6 + rng.uniform(-0.2, 0.2)
        d = Vector((math.cos(a), math.sin(a), 0))
        c = Vector((rng.uniform(-0.6, 0.6), rng.uniform(-0.6, 0.6), -0.3))
        w, h = 1.7, rng.uniform(3.4, 5.0)
        n = (UP + d * 0.2).normalized()
        p.faces.append(("grass", [c - d * w, c + d * w, c + d * w * 1.1 + UP * h, c - d * w * 1.1 + UP * h],
                        [(0, 0), (1, 0), (1, 1), (0, 1)], [n] * 4, (1, 1, 0.95, 0.85)))


@stands_for("바위01")
def boulder(p):
    """A worn rock with moss."""
    n, m = 16, 10
    grid = []
    for j in range(m + 1):
        row = []
        for i in range(n + 1):
            a, t = 2 * math.pi * (i % n) / n, math.pi * j / m
            d = Vector((math.sin(t) * math.cos(a), math.sin(t) * math.sin(a), -math.cos(t)))
            k = 1 + 0.34 * noise.noise(d * 1.4 + Vector((3, 1, 7))) + 0.12 * noise.noise(d * 4.2)
            row.append(Vector((d.x * 2.5 * k, d.y * 2.6 * k, d.z * 2.0 * k + 1.4)))
        grid.append(row)
    for j in range(m):
        for i in range(n):
            q = [grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]]
            normals = [((c - Vector((0, 0, 1.4))).normalized()) for c in q]
            flat = (q[2] - q[0]).cross(q[3] - q[1])
            flat = flat.normalized() if flat.length > 1e-6 else normals[0]
            normals = [(nn * 0.5 + flat).normalized() for nn in normals]
            uv = [((i + u) / n * 2, (j + v) / m) for u, v in ((0, 0), (1, 0), (1, 1), (0, 1))]
            light = 0.55 + 0.45 * (j / m)
            if j == 0:
                q, uv, normals = q[1:], uv[1:], normals[1:]
            elif j == m - 1:
                q, uv, normals = q[:3], uv[:3], normals[:3]
            p.faces.append(("mossy_rock", q, uv, normals, (1, 1, 1, light)))


@stands_for("모로코 나뭇등걸")
def stump(p):
    p.limb("old_bark", [(0, 0, -0.3), (0, 0, 0.15), (0, 0, 0.65)], [0.95, 0.7, 0.6], 12, 0.85)
    ring = [Vector((0.6 * math.cos(2 * math.pi * k / 12), 0.6 * math.sin(2 * math.pi * k / 12), 0.65)) for k in range(12)]
    p.faces.append(("planks", ring, [(c.x, c.y) for c in ring], [UP] * 12, (1, 1, 1, 1)))


@stands_for("넝쿨01")
def vine(p):
    """Vines down a cliff face that looks south, 8 wide and 16 high."""
    rng = p.rng
    south = Vector((0, -1, 0.25))
    for k in range(11):
        x, low = -3.6 + 0.72 * k + rng.uniform(-0.2, 0.2), rng.uniform(0.3, 6.0)
        path = [(x + 0.35 * math.sin(i * 0.9 + k), -0.05, 15.8 + (low - 15.8) * i / 7) for i in range(8)]
        p.limb("bark", path, [0.07 - 0.007 * i for i in range(8)], 5, 0.7)
        for i in range(26):
            s = rng.random() ** 1.3
            q = path[min(7, int(s * 7.99))]
            at = Vector((q[0] + rng.uniform(-0.45, 0.45), -0.15 - rng.uniform(0, 0.35), 15.6 + (low - 15.6) * s))
            p.card("broad", at, rng.uniform(0.9, 1.5), south + Vector((rng.uniform(-0.5, 0.5), 0, rng.uniform(-0.3, 0.5))), south,
                   rng.uniform(0.6, 1.0), 0.8)
