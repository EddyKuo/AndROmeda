"""Build Umbala: its hand-made models, the borrowed ones of Prontera and Payon, the rest refined, its own ground.

blender --background --factory-startup --python umbala/_build.py -- SOURCE.glb PICTURES REFINED TEXTURES OUT.glb
    [--blend FILE.blend] [--made NAME=SOURCE.json ...] [--walk umbala.walk]

The arguments are build_town.py's. The steps are build_city.py's and build_town.py's in this order:
1. this package's models and plants (build_city.replace_models) in the place of their originals;
2. the other towns' (build_town.borrow) and build_town.renew for what is left;
3. the ground through ground.remake with Umbala's rule for its floors (jungle below) instead of Prontera's.
Nothing in the shared files changes; the file starts with _ so that towns.load does not import it.
Set TEMP and TMP to a folder of your own: ground.py writes its pictures to tempfile's folder.
"""
import argparse
import collections
import os
import pathlib
import sys
import time

import bpy
import numpy as np

HERE = pathlib.Path(__file__).resolve().parent
sys.dont_write_bytecode = True
sys.path.insert(0, str(HERE.parent))
import build_city  # noqa: E402
import build_town  # noqa: E402
import builder  # noqa: E402
import ground  # noqa: E402
import refine  # noqa: E402
import towns  # noqa: E402
from plants import Plant  # noqa: E402

# Models whose original moving parts stay when the model is made anew (none so far).
KEEP_MOVING = set()


def jungle(tile, short, source):
    """Umbala's floors (해변풀바닥, 해변절벽): what is green in the picture becomes the renderer's living grass, the
    pale grey of the cliffs its rock, the tan paths its earth; the rest shows the picture with relief from its own
    light and dark."""
    soft = ground.blur(tile, 5)
    r, g, b = soft[:, :, 0] + 1e-3, soft[:, :, 1] + 1e-3, soft[:, :, 2] + 1e-3
    light = soft.mean(2)
    saturation = (np.maximum(np.maximum(r, g), b) - np.minimum(np.minimum(r, g), b)) / np.maximum(np.maximum(r, g), b)
    grass = ground.step(g / r, 1.0, 1.12) * ground.step(saturation, 0.2, 0.35)
    rock = ground.step(light, 0.42, 0.58) * (1 - ground.step(saturation, 0.22, 0.38)) * (1 - grass)
    earth = np.zeros_like(grass)
    if "풀바닥" in short:
        earth = np.clip(1 - grass - rock, 0, 1) * ground.step(r / b, 1.15, 1.4)
    grey = ground.blur(tile.mean(2), 1)
    dx, dy = np.gradient(grey, axis=1), np.gradient(grey, axis=0)
    normal = np.stack([-dx * 5, -dy * 5, np.ones_like(grey)], 2)
    normal = normal / np.linalg.norm(normal, axis=2, keepdims=True) * 0.5 + 0.5
    return tile, normal, (grass * 0.92, earth * 0.85, rock * 0.75)


def main():
    parser = argparse.ArgumentParser()
    for name in ("source", "pictures", "refined", "textures", "out"):
        parser.add_argument(name)
    parser.add_argument("--blend")
    parser.add_argument("--made", action="append", default=[])
    parser.add_argument("--walk")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    started = time.time()
    os.environ["RO_PICTURES"], os.environ["RO_REFINED"] = args.pictures, args.refined
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=args.source)
    builder.set_texture_folder(args.textures)
    models, plants, symmetric = towns.load("umbala")
    pictures = refine.Pictures(args.pictures, args.refined)
    objects = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    by_layer = collections.defaultdict(list)
    for obj in objects:
        by_layer[obj.get("ro_layer")].append(obj)
    print(f"UMBA read {time.time() - started:.0f} s", flush=True)

    mine = set(models) | set(plants)
    for obj in by_layer["building"] + by_layer["foliage"]:
        name = build_city.short_name(obj)
        if "ro_motion" in obj and name in mine and name not in KEEP_MOVING:
            bpy.data.objects.remove(obj)
    alive = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    still = [o for o in alive if "ro_motion" not in o]
    placed = build_city.replace_models([o for o in still if o.get("ro_layer") in ("building", "foliage")], models, symmetric)
    grown = build_city.replace_models([o for o in still if o.get("ro_layer") in ("building", "foliage")], plants, symmetric, Plant)
    for obj in still:
        if build_city.short_name(obj) in plants:
            obj["ro_layer"] = "foliage"
        elif build_city.short_name(obj) in models:
            obj["ro_layer"] = "building"
    print(f"UMBA {len(placed)} models in {sum(placed.values())} places, {len(grown)} plants in {sum(grown.values())}, "
          f"{time.time() - started:.0f} s", flush=True)

    made_here = {o.name for o in still if build_city.short_name(o) in mine}
    left = [o for o in bpy.context.scene.objects if o.type == "MESH" and o.get("ro_layer") in ("building", "foliage")
            and o.name not in made_here and not o.data.name.startswith("new/")]
    left = build_town.borrow(left, args.made)
    walked = build_town.trodden(left, args.walk)
    made = build_town.renew(left, pictures, walked)
    print(f"UMBA {len(made)} refined meshes, {time.time() - started:.0f} s", flush=True)

    ground.paved_town = jungle
    # Each floor picture covers one tile; at 1K the floors alone took 230 MB of the 1 GiB. read() and pixels() took
    # their size when ground.py was loaded, so their defaults change with it.
    ground.SIZE = 512
    ground.read.__defaults__ = (512,)
    ground.pixels.__defaults__ = (512, False)
    ground.remake(by_layer["terrain"], by_layer["water"], "umbala")
    print(f"UMBA ground, {time.time() - started:.0f} s", flush=True)

    bpy.ops.outliner.orphans_purge(do_local_ids=True, do_linked_ids=True, do_recursive=True)
    if args.blend:
        bpy.ops.wm.save_as_mainfile(filepath=args.blend, compress=True)
    bpy.ops.export_scene.gltf(filepath=args.out, export_format="GLB", export_extras=True, export_yup=True,
                              export_vertex_color="ACTIVE", export_all_vertex_colors=False, export_image_format="AUTO",
                              export_animations=False, export_skins=False, export_morph=False, export_apply=False)
    print(f"UMBA {args.out}: {pathlib.Path(args.out).stat().st_size / 1e6:.0f} MB, {time.time() - started:.0f} s", flush=True)


if __name__ == "__main__":
    main()
