"""Alberta's ground: the original's pale cobbles and slabs with relief, a photograph's grain and wear,
living grass on the meadow tiles and in the gaps where the original draws a sprout; the quay walls keep
their refined pictures.

Like ground.remake_town, but with Alberta's own rules for its floor tiles (ground.paved_town knows
only Prontera's names). Run by build_town.py --town alberta.
"""
import pathlib
import tempfile

import numpy as np

import builder
import ground
from ground import SIZE, blur, material, read, shade, split, step, write

PAVING = ("알베르타마을바닥", "알_바닥")
MEADOW = ("숲속바닥",)


def paved(tile, grain, seed):
    """The original's own stones made into relief; the joints keep their dirt, the tops wear lighter in broad spots."""
    grey = blur(tile.mean(2), 1)
    dx, dy = np.gradient(grey, axis=1), np.gradient(grey, axis=0)
    normal = np.stack([-dx * 6, -dy * 6, np.ones_like(grey)], 2)
    normal = normal / np.linalg.norm(normal, axis=2, keepdims=True) * 0.5 + 0.5
    worn = 0.88 + 0.12 * ground._spots(SIZE, 4, seed)
    joints = step(grey / (blur(grey, 20) + 1e-3), 0.75, 1.0)
    color = tile * (0.5 + 0.5 * grain * worn * (0.66 + 0.34 * joints))[:, :, None]
    return color * 1.04, normal


def remake(terrain, water, pictures):
    folder = pathlib.Path(tempfile.mkdtemp(prefix="ro_city_ground_"))
    grain = read(builder._folder / "stone_color.jpg").mean(2)
    grain = grain / grain.mean()
    slots = [(obj, slot) for obj in terrain for slot in obj.material_slots]
    greens = []
    for _, slot in slots:
        name = slot.material.name
        if any(k in name for k in MEADOW) and name in pictures.ids:
            greens.append(read(pictures.path(name, "color"), 256).mean((0, 1)))
    grass_tone = np.mean(greens, 0) if greens else np.array((0.25, 0.4, 0.15), np.float32)
    source = {}
    for key, picture, own in (("grass_ground", "grass_ground", grass_tone), ("track", "path_ground", None), ("cliff", "cliff", None)):
        color = read(builder._folder / f"{picture}_color.jpg")
        if own is not None:
            color = color * np.clip(own / np.maximum(color.mean((0, 1)), 1e-3), 0.4, 2.5)
        source[key] = color, read(builder._folder / f"{picture}_normal.jpg")
    ground.world_materials(source, folder)
    made, none = {}, np.zeros((SIZE, SIZE), np.float32)
    for obj, slot in slots:
        name = slot.material.name
        if name not in made:
            if name not in pictures.ids or pictures.path(name, "color") is None:
                made[name] = pictures.material(name)
            elif any(k in name for k in PAVING + MEADOW):
                tile = read(pictures.path(name, "color"))
                grass, _ = split(tile)
                short = "".join(c if c.isascii() and c.isalnum() else "_" for c in pictures.ids[name])
                if any(k in name for k in MEADOW):
                    color, normal = np.full((8, 8, 3), 0.4, np.float32), None
                    weights = (np.maximum(grass, 0.97), none, none)
                else:
                    color, normal = paved(tile, grain, int(pictures.ids[name]))
                    weights = (grass * 0.9, none, none) if grass.max() > 0.3 else None
                key = f"{'splat_' if weights else ''}ground_al_{short}"
                sheet = write(ground.small(np.stack(weights, 2), 512), folder, key + "_weights", False) if weights else None
                made[name] = material(key, write(color, folder, key + "_color", True),
                                      write(normal, folder, key + "_normal", False) if normal is not None else None,
                                      roughness=0.9, weights=sheet)
            else:
                made[name] = pictures.material(name)
        slot.material = made[name]
    buildings = [o for o in builder_scene() if o.type == "MESH" and o.get("ro_layer") == "building" and "ro_motion" not in o]
    for obj in terrain:
        shade(obj, buildings)
    print(f"GROUND alberta: {len(made)} materials")


def builder_scene():
    import bpy
    return bpy.context.scene.objects
