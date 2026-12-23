"""Build Aldebaran: its hand-made models, the borrowed ones of Prontera and Payon, the rest refined, its own ground.

blender --background --factory-startup --python aldebaran/_build.py -- SOURCE.glb PICTURES REFINED TEXTURES OUT.glb
    [--blend FILE.blend] [--made NAME=SOURCE.json ...] [--walk aldebaran.walk]

The arguments are build_town.py's. The steps are build_city.py's and build_town.py's in this order:
1. this package's models and plants (build_city.replace_models) in the place of their originals, and new roofs
   on the buildings that keep their painted walls (reroof);
2. the other towns' (build_town.borrow) and build_town.renew for what is left;
3. the ground through ground.remake with Aldebaran's rule for its floors (paved below) instead of Prontera's.
Nothing in the shared files changes; the file starts with _ so that towns.load does not import it.
Set TEMP and TMP to a folder of your own: ground.py writes its pictures to tempfile's folder.
"""
import argparse
import collections
import os
import pathlib
import sys
import time

import bmesh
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

# Models whose original moving parts stay (the clock's hands and wheels, the gate's banner): the new model keeps the
# original's outline, so they still sit where they belong.
KEEP_MOVING = {"알데바란입구"}


def reroof(objects, pictures):
    """The buildings in kit.ROOFS: their roof faces leave the original (which renew() then refines as any other) and
    a mesh of fish-scale slates over the same corners stands in the same place."""
    from aldebaran import kit
    done, count = {}, 0
    for obj in objects:
        name = build_city.short_name(obj)
        if name not in kit.ROOFS or "ro_motion" in obj:
            continue
        key = obj.data.name
        if key not in done:
            faces = kit.roof_faces(obj.data, name, lambda polygon: lit(obj.data, polygon, pictures))
            b = builder.Builder()
            b.model, b.variant = name, 0
            kit.reroof(b, obj.data, faces)
            roof = b.mesh(f"new/{name}/roof")
            stripped = obj.data.copy()
            stripped.name = f"{key} roofless"
            bm = bmesh.new()
            bm.from_mesh(stripped)
            bm.faces.ensure_lookup_table()
            bmesh.ops.delete(bm, geom=[bm.faces[i] for i in faces], context="FACES_ONLY")
            bm.to_mesh(stripped)
            bm.free()
            done[key] = stripped, roof
        stripped, roof = done[key]
        obj.data = stripped
        top = bpy.data.objects.new(obj.name + " roof", roof)
        bpy.context.scene.collection.objects.link(top)
        top.matrix_world = obj.matrix_world.copy()
        top["ro_layer"] = "building"
        count += 1
    return count


def lit(mesh, polygon, pictures):
    """Whether the face shows a part of its picture that lights at night (glow.json): a dormer's window stays."""
    name = mesh.materials[polygon.material_index].name if mesh.materials else ""
    boxes = pictures.boxes(name) if name in pictures.ids else []
    if not boxes:
        return False
    uv = mesh.uv_layers[0].data
    us = [uv[i].uv.x for i in polygon.loop_indices]
    vs = [1 - uv[i].uv.y for i in polygon.loop_indices]  # from the picture's top, as the boxes
    shift_u, shift_v = min(us) // 1, min(vs) // 1
    u0, u1, v0, v1 = min(us) - shift_u, max(us) - shift_u, min(vs) - shift_v, max(vs) - shift_v
    return any(u1 * 100 > left and u0 * 100 < right and v1 * 100 > top and v0 * 100 < bottom
               for left, top, right, bottom, *_ in boxes)


def paved(tile, short, source):
    """Aldebaran's floors: the original's pale cold flagstones and canal walls with relief and a photograph's grain;
    its lawns (green in the picture) and meadows become the renderer's living grass."""
    none = np.zeros((ground.SIZE, ground.SIZE), np.float32)
    soft = ground.blur(tile, 5)
    green = ground.step(soft[:, :, 1] / (soft[:, :, 0] + 1e-3), 1.04, 1.14)
    if "초원" in short or "풀바닥" in short:
        return tile, None, (np.maximum(green, 0.6), none, 1 - np.maximum(green, 0.6))
    grey = ground.blur(tile.mean(2), 1)
    dx, dy = np.gradient(grey, axis=1), np.gradient(grey, axis=0)
    normal = np.stack([-dx * 5, -dy * 5, np.ones_like(grey)], 2)
    normal = normal / np.linalg.norm(normal, axis=2, keepdims=True) * 0.5 + 0.5
    grain = source["stone"][0].mean(2)
    grain = grain / grain.mean()
    worn = 0.88 + 0.12 * ground._spots(ground.SIZE, 4, 23)
    joints = ground.step(grey / ground.blur(grey, 24), 0.72, 1.0)
    # The stone stays cold grey, as the original's, and as bright on average: grain, wear and joints only move the
    # shade about the original's (0.84/0.86 and an unscaled shade left the squares 10-17 % darker than before).
    tone = np.array((0.977, 1.0, 1.0), np.float32)
    shade = 0.5 + 0.5 * grain * worn * (0.64 + 0.36 * joints)
    color = np.clip(tile * tone * (shade / shade.mean())[:, :, None], 0, 1)
    return color, normal, (green * 0.9, none, none)


def main():
    parser = argparse.ArgumentParser()
    for name in ("source", "pictures", "refined", "textures", "out"):
        parser.add_argument(name)
    parser.add_argument("--blend")
    parser.add_argument("--made", action="append", default=[])
    parser.add_argument("--walk")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    started = time.time()
    os.environ["RO_PICTURES"], os.environ["RO_REFINED"] = args.pictures, args.refined  # kit.keep_original
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=args.source)
    builder.set_texture_folder(args.textures)
    models, plants, symmetric = towns.load("aldebaran")
    pictures = refine.Pictures(args.pictures, args.refined)
    objects = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    by_layer = collections.defaultdict(list)
    for obj in objects:
        by_layer[obj.get("ro_layer")].append(obj)
    print(f"ALDE read {time.time() - started:.0f} s", flush=True)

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
    print(f"ALDE {len(placed)} models in {sum(placed.values())} places, {len(grown)} plants in {sum(grown.values())}, "
          f"{time.time() - started:.0f} s", flush=True)

    made_here = {o.name for o in still if build_city.short_name(o) in mine}
    left = [o for o in bpy.context.scene.objects if o.type == "MESH" and o.get("ro_layer") in ("building", "foliage")
            and o.name not in made_here and not o.data.name.startswith("new/")]
    print(f"ALDE {reroof(left, pictures)} buildings under new roofs", flush=True)
    left = build_town.borrow(left, args.made)
    walked = build_town.trodden(left, args.walk)
    made = build_town.renew(left, pictures, walked)
    print(f"ALDE {len(made)} refined meshes, {time.time() - started:.0f} s", flush=True)

    ground.paved_town = paved
    # Each floor picture covers one tile; at 1K the floors alone took 230 MB of the 1 GiB. read() and pixels() took
    # their size when ground.py was loaded, so their defaults change with it.
    ground.SIZE = 512
    ground.read.__defaults__ = (512,)
    ground.pixels.__defaults__ = (512, False)
    ground.remake(by_layer["terrain"], by_layer["water"], "aldebaran")
    print(f"ALDE ground, {time.time() - started:.0f} s", flush=True)

    bpy.ops.outliner.orphans_purge(do_local_ids=True, do_linked_ids=True, do_recursive=True)
    if args.blend:
        bpy.ops.wm.save_as_mainfile(filepath=args.blend, compress=True)
    bpy.ops.export_scene.gltf(filepath=args.out, export_format="GLB", export_extras=True, export_yup=True,
                              export_vertex_color="ACTIVE", export_all_vertex_colors=False, export_image_format="AUTO",
                              export_animations=False, export_skins=False, export_morph=False, export_apply=False)
    print(f"ALDE {args.out}: {pathlib.Path(args.out).stat().st_size / 1e6:.0f} MB, {time.time() - started:.0f} s", flush=True)


if __name__ == "__main__":
    main()
