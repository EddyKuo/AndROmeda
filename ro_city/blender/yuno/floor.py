"""Yuno's ground: the original's own tiles, given the grain and relief of real stone, earth and rock.

The map's floor pictures already hold every slab, joint, crest and border, so they stay as they are drawn and keep
their colour. What they lack is the surface: here each one gets the fine grain of a photograph of the same stuff
(grade_yuno.py's yuno_slab, the earth of textures/made, yuno_rock), relief from its own light and dark, and a
little wear in broad patches. The colour picture is 1024 texels, the relief 512 (the game camera never comes
nearer than a few cells). Runs inside Blender (numpy).
"""
import pathlib
import tempfile

import bpy
import numpy as np

import builder
import ground
from ground import blur, step

SIZE = 1024
GRAIN = {  # the picture's kind (labels/marks.json) -> (photograph, how strongly its grain shows, relief)
    "paving": ("yuno_slab", 0.30, 4.0), "brick": ("yuno_slab", 0.30, 4.0), "stone": ("yuno_slab", 0.25, 3.5),
    "roof": ("yuno_slab", 0.2, 3.0), "metal": ("yuno_slab", 0.15, 2.5),
    "earth": ("earth_ground", 0.40, 3.0), "rock": ("yuno_rock", 0.45, 6.0),
}


def relief(grey, strength):
    dx, dy = np.gradient(grey, axis=1), np.gradient(grey, axis=0)
    normal = np.stack([-dx * strength, -dy * strength, np.ones_like(grey)], 2)
    return normal / np.linalg.norm(normal, axis=2, keepdims=True) * 0.5 + 0.5


def remake(terrain, pictures):
    folder = pathlib.Path(tempfile.mkdtemp(prefix="ro_city_yuno_ground_"))
    grains = {}
    for name in {g[0] for g in GRAIN.values()}:
        grey = ground.read(builder._folder / f"{name}_color.jpg").mean(2)
        grains[name] = (grey / grey.mean()).astype(np.float32)
    worn = 0.9 + 0.1 * ground._spots(SIZE, 5, 23)
    made, counts = {}, {}
    for obj in terrain:
        for slot in obj.material_slots:
            name = slot.material.name if slot.material else ""
            if name in made:
                slot.material = made[name]
                continue
            if name not in pictures.ids:
                continue
            kind = pictures.kind(name)
            if kind not in GRAIN or pictures.cut_out(name):
                made[name] = slot.material = pictures.material(name)
                counts["refined"] = counts.get("refined", 0) + 1
                continue
            photo, amount, strength = GRAIN[kind]
            tile = ground.read(pictures.path(name, "color"), SIZE)
            grey = blur(tile.mean(2), 1)
            # Dirt stays in the joints and hollows: where the picture is darker than round about.
            hollow = step(grey / np.maximum(blur(grey, 20), 1e-3), 0.70, 1.0)
            grain = 1 + (grains[photo] - 1) * amount
            color = tile * (grain * worn * (0.9 + 0.1 * hollow))[:, :, None]
            normal = relief(ground.small(blur(tile.mean(2), 1)[:, :, None], 512)[:, :, 0], strength)
            # The photograph's own relief, finer than the picture's.
            fine = relief(ground.small(blur(grains[photo], 1)[:, :, None], 512)[:, :, 0] * 0.18 * amount, 4.0)
            normal = normal + (fine - 0.5) * 0.6
            normal = (normal - 0.5) / np.linalg.norm(normal - 0.5, axis=2, keepdims=True) * 0.5 + 0.5
            key = f"yuno_floor_{pictures.ids[name]}"
            made[name] = slot.material = ground.material(key, ground.write(color, folder, key + "_color", True),
                                                         ground.write(normal, folder, key + "_normal", False))
            counts[kind] = counts.get(kind, 0) + 1
    for obj in terrain:
        ground.shade(obj, [o for o in bpy.context.scene.objects if o.type == "MESH" and o.get("ro_layer") == "building"
                           and "ro_motion" not in o])
    print("GROUND yuno", ", ".join(f"{k} {n}" for k, n in sorted(counts.items())))
