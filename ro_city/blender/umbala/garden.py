"""The ivy that covers Umbala's trees and huts: rounded masses of heart-shaped leaves.

The originals are three stacked eight-sided cones painted with a sheet of ivy (um_leaf, um_leaf1):
  움발라-나뭇잎1, 움발라-나뭇잎3   x, y -2.8..2.8, z 0..1.6
  움발라-나뭇잎, 움발라-나뭇잎2    two lobes, x -4.4..4.4, y -2.3..2.3, z 0..1.2
The new ones keep that outline but are made of many small cards, each showing a quarter of the same sheet
(grade_umbala.py: um_ivy, um_ivy_blue), turned every way over the mass and lit as one round surface.
"""
import math
import random

from mathutils import Matrix, Vector

import builder

from . import stands_for

UP = Vector((0, 0, 1))
builder.CUT_OUT.update({"um_ivy", "um_ivy_blue"})
builder.MATERIALS.update({"um_ivy": (1, 0.75), "um_ivy_blue": (1, 0.75)})


def card(p, mat, at, size, facing, normal, light, rng):
    """A square of leaves, a random quarter of the sheet, turned about its facing."""
    facing = facing.normalized()
    spin = Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-1, 1)))
    side = facing.cross(spin)
    if side.length < 1e-3:
        side = facing.cross(Vector((1, 0, 0)))
    side = side.normalized() * size / 2
    up = facing.cross(side)
    points = [at - side - up, at + side - up, at + side + up, at - side + up]
    u, v = rng.uniform(0.02, 0.46), rng.uniform(0.02, 0.46)
    w = 0.52
    uvs = [(u, v), (u + w, v), (u + w, v + w), (u, v + w)]
    normals = [(normal + (q - at) * (0.3 / size)).normalized() for q in points]
    t = rng.uniform(0.82, 1.04)
    p.faces.append((mat, points, uvs, normals, (t, t * rng.uniform(0.97, 1.03), t * rng.uniform(0.9, 1.0), light)))


def mass(p, mat, centre, radii, count, size, rng, floor=0.0):
    """Cards over the upper part of an ellipsoid, a few inside; lit darker underneath and deep inside."""
    centre = Vector(centre)
    for i in range(count):
        z = 1 - 1.15 * (i + 0.5) / count          # mostly the top half: it is seen from above
        a = i * 2.39996 + rng.uniform(-0.3, 0.3)
        r = math.sqrt(max(0.0, 1 - z * z))
        out = Vector((r * math.cos(a), r * math.sin(a), z))
        deep = rng.uniform(0.7, 1.0)
        at = centre + Vector((out.x * radii[0], out.y * radii[1], out.z * radii[2])) * deep
        at.z = max(at.z, floor + size * 0.25)
        facing = (out + Vector((rng.uniform(-0.5, 0.5), rng.uniform(-0.5, 0.5), rng.uniform(-0.2, 0.6)))).normalized()
        facing = facing.lerp(UP, 0.35).normalized()
        light = 0.5 + 0.5 * max(0.0, min(1.0, (deep - 0.6) / 0.4 * (0.55 + 0.45 * max(z, 0)) + 0.2 * z))
        card(p, mat, at, size * rng.uniform(0.85, 1.15), facing, (out + UP * 0.6).normalized(), light, rng)


def ivy_vary(seed):
    rng = random.Random(seed)
    return Matrix.Rotation(rng.uniform(0, 2 * math.pi), 4, "Z") @ Matrix.Scale(rng.uniform(0.95, 1.05), 4)


def round_ivy(p, mat):
    p.rng = rng = random.Random(31 + 7 * getattr(p, "variant", 0))
    mass(p, mat, (0, 0, 0.35), (2.35, 2.35, 1.1), 24, 2.1, rng)
    for k in range(5):  # smaller lumps on the rim, so the outline is not a bowl
        a = k * 2 * math.pi / 5 + rng.uniform(-0.4, 0.4)
        c = Vector((math.cos(a), math.sin(a), 0)) * rng.uniform(1.4, 1.8)
        mass(p, mat, (c.x, c.y, 0.3), (0.9, 0.9, 0.6), 4, 1.5, rng)


@stands_for("움발라-나뭇잎1", plant=True)
def ivy(p):
    round_ivy(p, "um_ivy")


@stands_for("움발라-나뭇잎3", plant=True)
def ivy_blue(p):
    round_ivy(p, "um_ivy_blue")


def long_ivy(p, mat):
    p.rng = rng = random.Random(53 + 5 * getattr(p, "variant", 0))
    for x in (-2.2, 2.2):
        mass(p, mat, (x, 0, 0.2), (1.9, 1.85, 0.8), 17, 2.0, rng)
    mass(p, mat, (0, 0, 0.5), (1.5, 1.5, 0.65), 7, 1.8, rng)


@stands_for("움발라-나뭇잎", plant=True)
def long_ivy_green(p):
    long_ivy(p, "um_ivy")


@stands_for("움발라-나뭇잎2", plant=True)
def long_ivy_blue(p):
    long_ivy(p, "um_ivy_blue")


for maker in (ivy, ivy_blue, long_ivy_green, long_ivy_blue):
    maker.variants = 3
for maker in (ivy, ivy_blue):
    maker.vary = ivy_vary
