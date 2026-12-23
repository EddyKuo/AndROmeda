"""Einbroch's ground: the town's own paving and steel floors made deep, the earth outside as in other towns.

The old floor pictures draw grey stone blocks with riveted iron strips, drains and the emblem of the plaza, and
steel plates and grates by the factories. Their drawing stays; here it gets real relief (the blocks stand up out
of their joints, the joints hold dirt), the grain of a stone or steel photograph and broad worn patches. The earth,
rock and grass beyond the walls keep the refined pictures and the living grass of ground.remake_town.
"""
import pathlib
import tempfile

import numpy as np

import builder
import ground
from ground import blur, read, step, write

STONE = ("stone", "paving")   # kinds (labels/marks.json) laid as stone blocks
STEEL = ("metal",)            # kinds laid as steel


def _spots(size, seed):
    return ground._spots(size, 4, seed)


def relief(height, strength):
    dx, dy = np.gradient(height, axis=1), np.gradient(height, axis=0)
    normal = np.stack([-dx * strength, -dy * strength, np.ones_like(height)], 2)
    return normal / np.linalg.norm(normal, axis=2, keepdims=True) * 0.5 + 0.5


def remake(terrain, water, pictures):
    names = {}
    for obj in terrain:
        for slot in obj.material_slots:
            if slot.material:
                names[(obj.name, slot.slot_index)] = slot.material.name
    ground.remake_town(terrain, pictures)
    folder = pathlib.Path(tempfile.mkdtemp(prefix="ro_city_einbroch_ground_"))  # build.sh points TMP at E:
    size = ground.SIZE
    grains = {}
    for kind, photo in (("stone", "blocks"), ("steel", "ein_wall")):
        path = builder._folder / f"{photo}_color.jpg"
        grey = read(path, size).mean(2)
        grains[kind] = grey / max(1e-3, float(grey.mean()))
    made, count = {}, 0
    for obj in terrain:
        for slot in obj.material_slots:
            name = names.get((obj.name, slot.slot_index))
            if name is None or name not in pictures.ids:
                continue
            kind = pictures.kind(name)
            way = "stone" if kind in STONE else ("steel" if kind in STEEL else None)
            if way is None or pictures.cut_out(name):
                continue
            if name not in made:
                made[name] = _material(name, way, pictures, grains[way], folder, size)
                count += 1
            slot.material = made[name]
    print(f"GROUND einbroch: {count} paved and steel floors made deep")


def _material(name, way, pictures, grain, folder, size):
    tile = read(pictures.path(name, "color"), size)
    grey = blur(tile.mean(2), 1)
    local = grey / np.maximum(blur(grey, 24), 1e-3)
    joints = step(local, 0.72, 1.0)  # 0 in the dark joints between blocks or plates, 1 on their faces
    seed = int(pictures.ids[name])
    worn = 0.86 + 0.14 * _spots(size, seed)
    if way == "stone":
        height = 0.55 * blur(joints, 2) + 0.45 * (grey / max(1e-3, float(grey.mean()))) * 0.5 + 0.08 * grain
        color = tile * (0.5 + 0.5 * grain)[:, :, None] * worn[:, :, None] * (0.66 + 0.34 * joints)[:, :, None]
        rough = 0.92
        strength = 9.0
    else:
        height = 0.6 * blur(joints, 1) + 0.25 * grey + 0.04 * grain
        color = tile * (0.62 + 0.38 * grain)[:, :, None] * worn[:, :, None] * (0.75 + 0.25 * joints)[:, :, None]
        rough = 0.65
        strength = 7.0
    # Keep the drawing's own mean colour: the new grain and dirt only move light and dark.
    color *= tile.mean((0, 1)) / np.maximum(color.mean((0, 1)), 1e-3)
    label = f"ein_ground_{pictures.ids[name]}"
    normal = ground.small(relief(height, strength), size // 2)  # the relief is soft: half the size is enough
    return ground.material(label, write(color, folder, label + "_color", True), write(normal, folder, label + "_normal", False), rough)
