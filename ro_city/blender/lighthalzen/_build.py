"""Build Lighthalzen: its hand-made models, and build_town.py's way for everything else.

blender --background --factory-startup --python lighthalzen/_build.py -- SOURCE.glb PICTURES REFINED TEXTURES OUT.glb
        [--blend FILE.blend] [--made NAME=SOURCE.json ...] [--walk FILE.walk] [--keep-ground] [--only NAME ...]

SOURCE.glb, PICTURES, REFINED and --made are build_town.py's. The models of this package go first, in the place
of the originals they stand for (by file name, and by folder where FOLDERS names one); then the models --made lends
(Prontera's and Payon's, as the auto-refined town has them); refine.py does the rest. The ground is the package's
own (paving.py). The map's light settings (ro_sun, ro_lights) are left out: Lighthalzen is out of doors.
Nothing outside this package changes, so the other towns build as before.
"""
import argparse
import collections
import pathlib
import sys
import time

import bpy

HERE = pathlib.Path(__file__).resolve().parent
sys.dont_write_bytecode = True
sys.path.insert(0, str(HERE.parent))
import build_city  # noqa: E402
import build_town  # noqa: E402
import builder  # noqa: E402
import refine  # noqa: E402
import towns  # noqa: E402
from plants import Plant  # noqa: E402


def folder_of(obj):
    """'리히타르젠' for data/model/리히타르젠/나무01.rsm."""
    parts = obj.get("ro_source", "").split("/")
    return parts[-2] if len(parts) >= 2 else ""


def own(objects, only=()):
    """Lighthalzen's models in the place of their originals. Returns the objects still to do."""
    import lighthalzen
    models, plants, symmetric = towns.load("lighthalzen")
    left = objects
    for makers, start in ((models, builder.Builder), (plants, Plant)):
        def mine(o):
            name = build_city.short_name(o)
            if name not in makers or (only and name not in only):
                return False
            folder = lighthalzen.FOLDERS.get(name)
            return folder is None or folder_of(o) == folder
        todo = [o for o in left if mine(o)]
        for part in [o for o in todo if "ro_motion" in o]:  # the new one brings its own moving parts
            bpy.data.objects.remove(part)
        todo = [o for o in todo if build_town._alive(o)]
        gone = {o.name for o in todo}
        placed = build_city.replace_models(todo, makers, symmetric, start)
        for n in gone:
            bpy.data.objects[n]["ro_layer"] = "foliage" if start is Plant else "building"
        print(f"LHZ {len(placed)} models of Lighthalzen in {sum(placed.values())} places: "
              + ", ".join(f"{k} x{v}" for k, v in placed.most_common()), flush=True)
        left = [o for o in left if build_town._alive(o) and o.name not in gone]
    return left


def cap(most):
    """Bring the town's pictures under the 1 GiB budget (the auto-refined town was 1.3 GiB):

    - the refined originals' pictures (named by their number in the town's picture list) no bigger than `most`,
      their normal maps half that;
    - the photographed materials no bigger than 2 * most (Prontera's slate came at 4096).
    """
    n = 0
    for image in bpy.data.images:
        w, h = image.size
        if not image.users or not w:
            continue
        refined = image.name[:1].isdigit()
        limit = (most // 2 if "normal" in image.name else most) if refined else 2 * most
        if max(w, h) > limit:
            k = max(w, h) / limit
            image.scale(max(1, round(w / k)), max(1, round(h / k)))
            image.pack()  # so that the .blend keeps the smaller picture too
            n += 1
    return n


def main():
    parser = argparse.ArgumentParser()
    for name in ("source", "pictures", "refined", "textures", "out"):
        parser.add_argument(name)
    parser.add_argument("--blend")
    parser.add_argument("--made", action="append", default=[])
    parser.add_argument("--walk")
    parser.add_argument("--keep-ground", action="store_true", help="the auto-refined town's ground (ground.remake_town)")
    parser.add_argument("--cap", type=int, default=512, help="the refined originals' pictures no bigger than this (VRAM)")
    parser.add_argument("--only", nargs="*", default=[], help="only these of Lighthalzen's models; the rest refined")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    started = time.time()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=args.source)
    builder.set_texture_folder(args.textures)
    pictures = refine.Pictures(args.pictures, args.refined)
    by_layer = collections.defaultdict(list)
    for obj in bpy.context.scene.objects:
        if obj.type == "MESH":
            by_layer[obj.get("ro_layer")].append(obj)
    print(f"LHZ read {time.time() - started:.0f} s", flush=True)
    left = own(by_layer["building"] + by_layer["foliage"], set(args.only))
    left = build_town.borrow(left, args.made)
    walked = build_town.trodden(left, args.walk)
    made = build_town.renew(left, pictures, walked)
    print(f"LHZ {len(made)} refined meshes, {sum(len(m.polygons) for m, _ in made.values() if m)} faces, "
          f"{time.time() - started:.0f} s", flush=True)
    if args.keep_ground:
        import ground
        ground.remake_town(by_layer["terrain"], pictures)
    else:
        from lighthalzen import paving
        paving.remake(by_layer["terrain"], by_layer["water"], pictures)
    print(f"LHZ ground, {time.time() - started:.0f} s", flush=True)
    scene = bpy.context.scene
    for key in ("ro_sun", "ro_lights"):
        if key in scene:
            del scene[key]
    bpy.ops.outliner.orphans_purge(do_local_ids=True, do_linked_ids=True, do_recursive=True)
    capped = cap(args.cap)
    print(f"LHZ {capped} pictures made smaller (cap {args.cap})", flush=True)
    if args.blend:
        bpy.ops.wm.save_as_mainfile(filepath=args.blend, compress=True)
    bpy.ops.export_scene.gltf(filepath=args.out, export_format="GLB", export_extras=True, export_yup=True,
                              export_vertex_color="ACTIVE", export_all_vertex_colors=False, export_image_format="AUTO",
                              export_animations=False, export_skins=False, export_morph=False, export_apply=False)
    print(f"LHZ {args.out}: {pathlib.Path(args.out).stat().st_size / 1e6:.0f} MB, {time.time() - started:.0f} s", flush=True)


if __name__ == "__main__":
    main()
