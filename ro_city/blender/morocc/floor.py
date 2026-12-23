"""Morocc's ground: the original's sand and pale paving, the sand in a photograph's grain.

The original tiles already hold where sand meets paving. Each tile is split by its colour (the sand is the warmer,
more orange part); the sand keeps only the tile's broad tone and takes its grain and relief from the moc_sand
photograph, the paving keeps its drawn slabs with their light and dark made into relief and a worn-stone grain
(moc_cracks). Ground beside walls is darkened as everywhere (ground.shade).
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


def remake(terrain, pictures=None):
    folder = pathlib.Path(tempfile.mkdtemp(prefix="ro_city_morocc_ground_"))
    sand, sand_relief = _grain("moc_sand", 3)
    stone, _ = _grain("moc_cracks", 2)
    made = {}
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
            soft = ground.blur(tile, 6)
            r, b = soft[:, :, 0], soft[:, :, 2]
            sandy = ground.step((r - b) / (r + 1e-3), 0.33, 0.42)[:, :, None]
            broad = ground.blur(tile, 28)
            # Sand: the tile's broad tone, the photograph's grains and ripples.
            on_sand = broad * (0.25 + 0.75 * sand)
            # Paving: the drawn slabs, a worn stone's grain, dirt kept in the joints.
            grey = ground.blur(tile.mean(2), 1)
            joints = ground.step(grey / (ground.blur(grey, 20) + 1e-3), 0.75, 1.0)[:, :, None]
            on_stone = tile * (0.78 + 0.22 * stone) * (0.9 + 0.1 * joints)
            color = on_sand * sandy + on_stone * (1 - sandy)
            dx, dy = np.gradient(grey, axis=1), np.gradient(grey, axis=0)
            drawn = np.stack([-dx * 5, -dy * 5, np.ones_like(grey)], 2)
            drawn = drawn / np.linalg.norm(drawn, axis=2, keepdims=True) * 0.5 + 0.5
            normal = sand_relief * sandy + drawn * (1 - sandy)
            name = "moc_ground_" + "".join(c if c.isascii() and c.isalnum() else "_" for c in old.name.split("/")[-1])[:40]
            made[old.name] = slot.material = ground.material(
                name, ground.write(color, folder, name + "_color", True), ground.write(normal, folder, name + "_normal", False), 0.95)
    buildings = [o for o in bpy.context.scene.objects if o.type == "MESH" and o.get("ro_layer") == "building" and "ro_motion" not in o]
    for obj in terrain:
        ground.shade(obj, buildings)
    print(f"GROUND morocc: {len(made)} pictures")
