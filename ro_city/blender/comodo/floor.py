"""Comodo's ground: the pale beach, the dry grass of the hill and the cave's rock, each in a photograph's grain.

The original tiles already hold where sand, grass and rock meet. Each texel is told by its colour: the beach is
pale and nearly grey (little between its red and blue), the grass olive (much more red than blue) and darker, the
rest is rock. The sand keeps only the tile's broad tone and takes its grain and ripples from cmd_sand; the rock
keeps its drawn ledges and cracks, their light and dark made into relief, in cmd_rock's grain; the grass keeps its
drawn tufts in cmd_grass's grain and where it is grass the renderer's living grass grows, as on every town
(ground.remake_town). Ground beside walls is darkened as everywhere (ground.shade).
"""
import pathlib
import tempfile

import bpy
import numpy as np

import builder
import ground

SIZE = ground.SIZE
SKIP = ("backside", "black")


def _grain(name, copies=2):
    """A photograph shrunk to repeat copies x copies times in one tile; colour scaled to a mean of 1."""
    size = -(-SIZE // copies)
    color = ground.read(builder._folder / f"{name}_color.jpg", size)
    normal = ground.read(builder._folder / f"{name}_normal.jpg", size)
    color, normal = (np.tile(x, (copies, copies, 1))[:SIZE, :SIZE] for x in (color, normal))
    return color / color.mean((0, 1)), normal


def _parts(tile):
    """How much of each texel is sand and how much grass; the rest is rock."""
    soft = ground.blur(tile, 6)
    r, b = soft[:, :, 0] + 1e-3, soft[:, :, 2]
    warm = (r - b) / r
    light = soft.mean(2)
    # The spiral path up the hill is warm too, but lighter and less green: it stays the drawn tile.
    green = soft[:, :, 1] / r
    grass = ground.step(warm, 0.34, 0.42) * (1 - ground.step(light, 0.5, 0.58)) * ground.step(green, 0.86, 0.92)
    # The beach is pale and even: bright, not very warm, little drawn detail.
    detail = ground.blur(np.abs(tile.mean(2) - ground.blur(tile.mean(2), 3)), 6)
    sand = ground.step(light, 0.66, 0.76) * (1 - ground.step(warm, 0.27, 0.33)) * (1 - ground.step(detail, 0.035, 0.07))
    return np.clip(sand * (1 - grass), 0, 1), grass


def remake(terrain, pictures=None):
    folder = pathlib.Path(tempfile.mkdtemp(prefix="ro_city_comodo_ground_"))
    sand, sand_relief = _grain("cmd_sand", 3)
    rock, rock_relief = _grain("cmd_rock", 2)
    grass_grain, grass_relief = _grain("cmd_grass", 3)
    made, weights, greens = {}, {}, []
    for obj in terrain:
        for slot in obj.material_slots:
            old = slot.material
            if old is None:
                continue
            if old.name in made:
                slot.material = made[old.name]
                continue
            image = ground.picture_of(old)
            if image is None or any(k in old.name for k in SKIP):
                continue
            tile = ground.pixels(image)
            sandy, grassy = _parts(tile)
            rocky = np.clip(1 - sandy - grassy, 0, 1)
            broad = ground.blur(tile, 10)
            grey = ground.blur(tile.mean(2), 1)
            # Sand: the tile's broad tone, the photograph's grains and ripples.
            on_sand = broad * (0.35 + 0.65 * sand)
            # Rock: the drawn ledges, a pale boulder's grain.
            on_rock = tile * (0.72 + 0.28 * rock)
            # Grass: the drawn tufts in a dry meadow's grain.
            on_grass = tile * (0.7 + 0.3 * grass_grain)
            s, g, k = sandy[:, :, None], grassy[:, :, None], rocky[:, :, None]
            color = on_sand * s + on_rock * k + on_grass * g
            dx, dy = np.gradient(grey, axis=1), np.gradient(grey, axis=0)
            drawn = np.stack([-dx * 6, -dy * 6, np.ones_like(grey)], 2)
            drawn = drawn / np.linalg.norm(drawn, axis=2, keepdims=True) * 0.5 + 0.5
            on_rock_relief = drawn * 0.6 + rock_relief * 0.4
            normal = sand_relief * s + on_rock_relief * k + grass_relief * g
            name = "cmd_ground_" + "".join(c if c.isascii() and c.isalnum() else "_" for c in old.name.split("/")[-1])[:40]
            sheet = None
            normal = ground.small(normal, SIZE // 2)  # the relief is soft: half size is enough
            if grassy.mean() > 0.02 and grassy.max() > 0.25:
                name = "splat_" + name  # the renderer lays the living grass by the weights of splat_ materials only
                weights[old.name] = grassy * 0.55
                greens.append(tile[grassy > 0.6].mean(0) if (grassy > 0.6).any() else tile.mean((0, 1)))
                none = np.zeros_like(grassy)
                sheet = ground.write(np.stack((grassy * 0.55, none, none), 2), folder, name + "_weights", False)
            made[old.name] = slot.material = ground.material(
                name, ground.write(color, folder, name + "_color", True), ground.write(normal, folder, name + "_normal", False),
                0.95, weights=sheet)
    if weights:  # the living grass and what the renderer lays with it, in the hill's own colour
        own = np.mean(greens, 0) * 1.2  # the renderer darkens its grass in damp patches: start lighter
        source = {}
        for key, picture, tone in (("grass_ground", "cmd_grass", own), ("track", "cmd_sand", None), ("cliff", "cmd_rock", None)):
            color = ground.read(builder._folder / f"{picture}_color.jpg")
            if tone is not None:
                color = color * np.clip(tone / np.maximum(color.mean((0, 1)), 1e-3), 0.4, 2.5)
            source[key] = color, ground.read(builder._folder / f"{picture}_normal.jpg")
        ground.world_materials(source, folder)
    buildings = [o for o in bpy.context.scene.objects if o.type == "MESH" and o.get("ro_layer") == "building" and "ro_motion" not in o]
    for obj in terrain:
        ground.shade(obj, buildings)
    print(f"GROUND comodo: {len(made)} pictures, {len(weights)} with grass")
