"""Lighthalzen's ground: the original's own stones made into real paving, grass that grows, the slum's rock.

The shape of the ground and every border in its pictures stay where the map has them. What changes:

- paving, stone and brick (the streets, the squares, the headquarters' walls on the ground mesh): the original's
  drawing keeps its joints and patterns; its light and dark become relief, a photograph of stone (stone_color)
  gives the grain, broad wear and dirt in the joints make it look trodden. Made at 512 texels a picture, as the
  originals are, to keep the town under its memory budget.
- grass: the refined picture, and living grass where it shows grass (ground.remake_town's way); the town's clipped
  lawns grow less of it and are darker (LAWN), as the original's are.
- the slum's rock: the refined picture, whose lilac grey the shared cliff photograph would turn olive, with living
  grass round it; sand with the earth photograph laid in by its light.
- the rest (roofs, glass, metal of the headquarters): the refined picture.
"""
import pathlib
import tempfile

import bpy
import numpy as np

import builder
import ground
from ground import blur, material, read, step, write

SIZE = 512
STONE = ("paving", "stone", "brick", "plaster")
LAWN = "기업도시마을03"  # the picture of the town's lawns; the slum's meadow is 기업도시필드04
LAWN_TONE = (0.50, 0.56, 0.44)  # linear light; the original has its lawns in the shade of painted trees


def worn_stone(tile, grain, seed):
    """The original's paving with relief from its own drawing, the photograph's grain and wear."""
    grey = blur(tile.mean(2), 1)
    dx, dy = np.gradient(grey, axis=1), np.gradient(grey, axis=0)
    normal = np.stack([-dx * 4, -dy * 4, np.ones_like(grey)], 2)
    normal = normal / np.linalg.norm(normal, axis=2, keepdims=True) * 0.5 + 0.5
    worn = 0.88 + 0.12 * ground._spots(SIZE, 4, seed)
    joints = step(grey / (blur(grey, 12) + 1e-3), 0.70, 1.0)  # dirt stays in the joints
    grain = grain / grain.mean()
    tone = np.array((0.97, 0.96, 0.93), np.float32)
    color = tile * tone * (0.55 + 0.45 * grain * worn * (0.70 + 0.30 * joints))[:, :, None]
    return np.clip(color, 0, 1), normal


def shade_lawns(obj):
    """Darken the ground's colours on the lawns, fading out over the cells beside them."""
    mesh = obj.data
    lawns = {i for i, slot in enumerate(obj.material_slots) if slot.material.get("lhz_lawn")}
    if not lawns:
        return
    colors = mesh.color_attributes.active_color.data
    place = [tuple(round(v, 2) for v in mesh.vertices[loop.vertex_index].co) for loop in mesh.loops]
    on = {place[k] for polygon in mesh.polygons if polygon.material_index in lawns for k in polygon.loop_indices}
    for k, at in enumerate(place):
        if at in on:
            colors[k].color = [v * t for v, t in zip(colors[k].color, (*LAWN_TONE, 1.0))]


def remake(terrain, water, pictures):
    folder = pathlib.Path(tempfile.mkdtemp(prefix="ro_city_lhz_ground_"))
    grain = read(builder._folder / "stone_color.jpg", SIZE).mean(2)
    slots = [(obj, slot) for obj in terrain for slot in obj.material_slots]
    tiles, greens, browns = {}, [], []
    for _, slot in slots:
        name = slot.material.name
        if name in tiles or name not in pictures.ids:
            continue
        tiles[name] = tile = read(pictures.path(name, "color"), SIZE)
        soft = blur(tile, 2)
        if pictures.kind(name) == "grass":
            green = soft[:, :, 1] > soft[:, :, 0] * 1.04
            if green.mean() > 0.3:
                greens.append(tile[green].mean(0))
        if pictures.kind(name) in ("sand", "earth"):
            browns.append(tile.mean((0, 1)))
    grass = np.mean(greens, 0) if greens else np.array((0.35, 0.42, 0.2), np.float32)
    earth = np.mean(browns, 0) if browns else grass * (1.15, 0.9, 0.8)
    source = {}
    for name, picture, own in (("grass_ground", "grass_ground", grass), ("track", "earth_ground", earth), ("cliff", "cliff", None)):
        color = read(builder._folder / f"{picture}_color.jpg")
        if own is not None:
            color = color * np.clip(own / np.maximum(color.mean((0, 1)), 1e-3), 0.4, 2.5)
        source[name] = color, read(builder._folder / f"{picture}_normal.jpg")
    ground.world_materials(source, folder)

    def shades(values):
        return values / np.maximum(values.sum(-1, keepdims=True), 1e-3)

    made, counts = {}, {"stone": 0, "grass": 0, "rock": 0, "kept": 0}
    for obj, slot in slots:
        name = slot.material.name
        if name in made:
            slot.material = made[name]
            continue
        kind = pictures.kind(name)
        if name not in tiles or kind in ("black", "glass", "metal", "roof", "water") or pictures.cut_out(name):
            made[name] = pictures.material(name)
            counts["kept"] += 1
        else:
            tile, number = tiles[name], pictures.ids[name]
            soft = blur(tile, 3)
            none = np.zeros((SIZE, SIZE), np.float32)
            weights = None
            if kind in STONE:
                color, normal = worn_stone(tile, grain, int(number))
                like = 1 - step(np.abs(shades(soft) - shades(grass)).sum(2), 0.05, 0.14)
                like *= step(soft[:, :, 1] / (soft[:, :, 0] + 1e-3), 1.02, 1.12)
                if like.max() > 0.25 and like.mean() > 0.01:
                    weights = (like * 0.85, none, none)  # moss and grass in the joints and the planted squares
                counts["stone"] += 1
                color_image = write(color, folder, f"lhz_ground_{number}_color", True)
                normal_image = write(normal, folder, f"lhz_ground_{number}_normal", False)
            else:
                if kind == "grass":
                    like = 1 - step(np.abs(shades(soft) - shades(grass)).sum(2), 0.05, 0.14)
                    like *= step(soft[:, :, 1] / (soft[:, :, 0] + 1e-3), 1.0, 1.1) * step(soft.mean(2) / grass.mean(), 0.35, 0.6)
                    weights = (like * (0.55 if LAWN in name else 0.9), none, none)
                    counts["grass"] += 1
                elif kind == "rock":
                    like = step(soft[:, :, 1] / (soft[:, :, 0] + 1e-3), 1.02, 1.12)
                    weights = (like * 0.8, none, none)
                    counts["rock"] += 1
                else:  # sand: the cliff photograph where it is light and grey, earth where it is brown
                    light = soft.mean(2)
                    grey = 1 - step(np.abs(shades(soft) - 1 / 3).sum(2), 0.04, 0.12)
                    weights = (none, step(light, 0.2, 0.45) * (1 - grey) * 0.5, step(light, 0.25, 0.55) * grey * 0.75)
                    counts["rock"] += 1
                color_image = bpy.data.images.load(str(pictures.path(name, "color")), check_existing=True)
                relief = pictures.path(name, "normal")
                normal_image = bpy.data.images.load(str(relief), check_existing=True) if relief else None
                if normal_image:
                    normal_image.colorspace_settings.name = "Non-Color"
            sheet = write(ground.small(np.stack(weights, 2), 256), folder, f"lhz_ground_{number}_weights", False) if weights else None
            made[name] = material(f"splat_lhz_{number}" if sheet else f"lhz_ground_{number}", color_image, normal_image,
                                  roughness=0.9, weights=sheet)
            made[name]["lhz_lawn"] = LAWN in name
        slot.material = made[name]
    buildings = [o for o in bpy.context.scene.objects if o.type == "MESH" and o.get("ro_layer") == "building" and "ro_motion" not in o]
    for obj in terrain:
        ground.shade(obj, buildings)
        shade_lawns(obj)
    print(f"GROUND Lighthalzen: {counts}")
