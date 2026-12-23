"""Keeps Einbroch's pictures under 1 GiB of video memory.

The refined pictures of the original models are 1024 square. The landmarks keep them: people look at those up
close. Every other model's refined pictures go to 512, which on a crate, a fence or a pipe seen from the game's
camera looks the same. The smaller copies are written beside the output (TMP), never over the refined ones.
"""
import os
import pathlib
import tempfile

import bpy

# Models whose refined pictures stay as they are.
LANDMARKS = {"비공정", "비공정게이트", "공항건물01", "공항건물02", "여관", "검문소", "블스전직소", "연구소", "무기점", "동상",
             "비행정01", "비행정애니"}
SMALL = 512


def _images(material):
    if material is None or not material.use_nodes:
        return []
    return [n.image for n in material.node_tree.nodes if n.type == "TEX_IMAGE" and n.image]


def shrink():
    keep = set()
    for obj in bpy.data.objects:
        name = obj.get("ro_source", "").split("/")[-1].split(".rsm")[0]
        if obj.type == "MESH" and name in LANDMARKS:
            for slot in obj.material_slots:
                keep.update(i.name for i in _images(slot.material))
    folder = pathlib.Path(tempfile.mkdtemp(prefix="ro_city_einbroch_small_"))
    done = saved = 0
    for image in list(bpy.data.images):
        path = image.filepath_raw.replace("\\", "/")
        if "/refined/" not in path or image.name in keep or max(image.size) <= SMALL:
            continue
        w, h = image.size
        before = w * h
        image.scale(max(1, w * SMALL // max(w, h)), max(1, h * SMALL // max(w, h)))
        png = path.lower().endswith(".png")
        image.filepath_raw = str(folder / (pathlib.Path(path).stem + (".png" if png else ".jpg")))
        image.file_format = "PNG" if png else "JPEG"
        image.save()
        done += 1
        saved += before - image.size[0] * image.size[1]
    print(f"SMALLER {done} refined pictures to {SMALL}, {saved * 4 * 4 / 3 / 2**20:.0f} MiB less; {len(keep)} kept for the landmarks")
