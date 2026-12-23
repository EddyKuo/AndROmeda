"""Geffen's materials: which photographs its stone, slate and timber use, how they are tinted and worn.

Only the geffen package imports this, so other towns built in the same process keep their own looks:
every name here starts with gef_, and the prontera kit it borrows from sets the rest (castle_stone, carved, timber).
"""
import functools
import math
import random

import bpy
from mathutils import Matrix

import builder
from prontera import kit

# The pictures grade_geffen.py makes: cells one repeat covers, roughness.
builder.MATERIALS.update({"gef_slate": (2, 0.8), "gef_lilac": (3, 1), "gef_tower": (5, 1), "gef_tread": (8, 1), "gef_wall": (9, 1),
                          "gef_trim": (3, 1), "gef_timber": (3, 0.95)})
# The slates are roof_slate's rows of slates, recoloured: lay them a course at a time, as Prontera's roofs.
kit.ROOF_ATLAS["gef_slate"] = kit.ROOF_ATLAS["roof_slate"]
# The walls are the cream bricks of castle_stone, a little warmer and darker than Prontera's (gedam01_01 is 88, 79, 71
# where Prontera's castle picture is lighter); the steps' treads are the same stone without the worn bevel.
builder.ALIAS.update({"gef_wall": ("castle_stone", (1.0, 0.95, 0.88)), "gef_tread": ("castle_stone", (0.98, 0.93, 0.86)),
                      "gef_trim": ("carved", (0.86, 0.80, 0.86)), "gef_timber": ("timber", (1.05, 0.92, 0.80))})
builder.BEVEL.update({"gef_wall": 0.07, "gef_lilac": 0.06, "gef_tower": 0.06, "gef_trim": 0.05})
builder.RELIEF.update({"gef_tower": 0.7})
builder.PLAIN.update({"gef_iron": ((0.06, 0.055, 0.07), 0.45, 0.7), "gef_violet": ((0.36, 0.12, 0.52), 0.25, 0.1),
                      "gef_gem_blue": ((0.30, 0.55, 0.62), 0.15, 0.1), "gef_crystal": ((0.62, 0.64, 0.70), 0.08, 0.0)})

# What lies on the faces before aliasing, so the dirt can be laid on: castle stone wants weathered() too.
LILAC = (1.0, 0.96, 1.0)


def magic():
    """The violet crystal on the tower's tip and in its door: lit from inside, so it shines by night (emission)."""
    name = "gef_magic"
    if name not in bpy.data.materials:
        made = builder.material("gef_violet").copy()
        made.name = name
        shader = next(n for n in made.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        shader.inputs["Base Color"].default_value = (0.42, 0.16, 0.62, 1)
        shader.inputs["Emission Color"].default_value = (0.55, 0.22, 0.85, 1)
        shader.inputs["Emission Strength"].default_value = 0.6
    return name


def weathered(points, uvs, tint, rows=1.35):
    """One upright face of wall stone cut into bands of three courses that are not all equally dark, dirtier at
    the foot and stained under the ledge on top (as Prontera's castle.weathered, at Geffen's smaller courses)."""
    low, high = points[0].z, points[-1].z
    upright = len(points) == 4 and abs(points[1].z - low) < 1e-4 and abs(points[2].z - high) < 1e-4 and high - low > rows * 1.2

    def shade(z):
        dirt = (1.0, 0.98, 0.94) if z > 1.4 else (0.86, 0.81, 0.72)
        by = random.Random(math.floor(z / rows) * 37 + 5).uniform(0.88, 1.04)
        return tuple(t * by * d for t, d in zip(tint if isinstance(tint, tuple) else (tint,) * 3, dirt))

    if not upright:
        yield "castle_stone", points, uvs, shade(sum(p.z for p in points) / len(points))
        return
    cuts = [low, *(k * rows for k in range(math.ceil(low / rows + 0.2), math.floor(high / rows - 0.2) + 1)), high]
    from mathutils import Vector
    uvs = [Vector(uv) for uv in uvs]
    for z0, z1 in zip(cuts, cuts[1:]):
        s, t = (z0 - low) / (high - low), (z1 - low) / (high - low)
        part, at = ([q[0].lerp(q[3], s), q[1].lerp(q[2], s), q[1].lerp(q[2], t), q[0].lerp(q[3], t)] for q in (points, uvs))
        tint_ = shade((z0 + z1) / 2)
        if z1 >= high - 1e-4 and high > 2.5:
            tint_ = tuple(t * 0.88 for t in tint_)
        yield "castle_stone", part, [tuple(uv) for uv in at], tint_


def aged(function):
    """Weathers the wall stone of a model once it is built."""
    @functools.wraps(function)
    def build(b):
        first = len(b.faces)
        function(b)
        faces, b.faces[first:] = b.faces[first:], []
        for face in faces:
            b.faces.extend(weathered(*face[1:]) if face[0] == "castle_stone" and not isinstance(face[3], list) else [face])
    return build


def within_original(sx, sy):
    """Draws the model a little smaller across, by sx and sy, so that what juts from its walls at a walker's
    height (plinths, bands, sills, shutters) stays inside the original's walls (check_city.py)."""
    def wrap(function):
        @functools.wraps(function)
        def made(b):
            with b.within(Matrix.Diagonal((sx, sy, 1.0, 1.0))):
                return function(b)
        return made
    return wrap
