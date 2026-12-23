"""Build the 3D city from an exported map.

blender --background --factory-startup --python build_city.py -- SOURCE.glb TEXTURES OUT.glb [--blend FILE.blend]
        [--town NAME] [--keep-ground] [--keep-plants] [--refine PICTURES REFINED [--made NAME=SOURCE.json ...] [--walk FILE.walk]]

Reads the map that ro_city_export wrote, puts a new model in the place of each
original that has one (towns.py), remakes the ground, and writes
one glTF for the viewer and the client. Models without a new one stay as they
are and are listed at the end; with --refine they go through build_town.py's
borrowing (--made) and refine.py instead, so a town whose remake is partly by
hand (Geffen) looks no worse than the automatic one where it is not.
"""
import argparse
import collections
import pathlib
import random
import sys
import time

import bpy
from mathutils import Matrix

sys.dont_write_bytecode = True
sys.path.insert(0, str(pathlib.Path(__file__).parent))
import builder  # noqa: E402
import towns  # noqa: E402

WRITTEN = ("board_", "banner_", "pron_sign_", "pron_grave_text", "pron_trade_board")  # pictures with characters


def short_name(obj):
    return obj.get("ro_source", obj.data.name).split("/")[-1].split(".rsm")[0]


def maker_name(obj, makers):
    """The key of obj's maker: its whole path in the GRF where a town keyed one that way (two models share a file
    name), else its file name; None for no maker."""
    source = obj.get("ro_source", "")
    if source in makers:
        return source
    name = short_name(obj)
    return name if name in makers else None


def unmirror_writing(mesh):
    """Turns the characters round in the copy that mirrored placements use."""
    written = {i for i, m in enumerate(mesh.materials) if m.name.startswith(WRITTEN)}
    if not written:
        return mesh
    copy = mesh.copy()
    uvs = copy.uv_layers[0].data
    for i in written:
        corners = [c for polygon in copy.polygons if polygon.material_index == i for c in polygon.loop_indices]
        both = min(uvs[c].uv.x for c in corners) + max(uvs[c].uv.x for c in corners)  # not every sign shows its whole picture
        for c in corners:
            uvs[c].uv.x = both - uvs[c].uv.x
    return copy


def placement_seed(obj):
    """A number that stays with a placement from build to build: from where it stands."""
    x, y = (round(v * 4) for v in obj.matrix_world.translation[:2])
    return random.Random(f"{x},{y}").getrandbits(31)


def replace_models(objects, makers, symmetric, start=builder.Builder):
    """A maker may have .variants = N: it is then run N times with b.variant = 0 .. N-1, and each placement
    gets one of them; and .vary(seed): a matrix (a turn about z, a little scale) to put after the placement's."""
    placed, meshes, mirrored, parts = collections.Counter(), {}, {}, {}
    for obj in objects:
        name = maker_name(obj, makers)
        if name is None:
            continue
        maker = makers[name]
        kinds = getattr(maker, "variants", 1)
        seed = placement_seed(obj)
        key = (name, seed % kinds)
        if key not in meshes:
            b = start()
            b.model, b.variant = short_name(obj), key[1]
            maker(b)
            label = f"new/{b.model}" if kinds == 1 else f"new/{b.model}/{key[1]}"
            meshes[key] = b.mesh(label)
            parts[key] = b.part_meshes(label) if start is builder.Builder else []
        mesh, moving = meshes[key], parts[key]
        if obj.matrix_world.determinant() < 0:
            if name in symmetric:
                obj.matrix_world = obj.matrix_world @ Matrix.Scale(-1, 4, (1, 0, 0))
            else:
                if key not in mirrored:
                    mirrored[key] = unmirror_writing(mesh), [(m, p, unmirror_writing(part)) for m, p, part in moving]
                mesh, moving = mirrored[key]
        if hasattr(maker, "vary"):
            obj.matrix_world = obj.matrix_world @ maker.vary(seed)
        obj.data = mesh
        for motion, pivot, part in moving:
            other = bpy.data.objects.new(obj.name + " part", part)
            bpy.context.scene.collection.objects.link(other)
            other.matrix_world = obj.matrix_world @ Matrix.Translation(pivot)
            for key_ in ("ro_layer", "ro_source", "ro_index"):
                if key_ in obj:
                    other[key_] = obj[key_]
            other["ro_motion"] = motion
        placed[name] += 1
    return placed


def _alive(obj):
    try:
        return bool(obj.name)
    except ReferenceError:
        return False


def refine_the_rest(by_layer, placed, args):
    """build_town.py's way for every original without a new model here: another town's hand-made one, or refine.py."""
    import build_town
    import refine
    pictures = refine.Pictures(*args.refine)
    left = [o for o in by_layer["building"] + by_layer["foliage"] if _alive(o) and short_name(o) not in placed]
    left = build_town.borrow(left, args.made)
    made = build_town.renew(left, pictures, build_town.trodden(left, args.walk))
    return len(made), pictures


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("source")
    parser.add_argument("textures")
    parser.add_argument("out")
    parser.add_argument("--blend")
    parser.add_argument("--town", help="whose models to use; from the file's name by default")
    parser.add_argument("--keep-ground", action="store_true")
    parser.add_argument("--keep-plants", action="store_true")
    parser.add_argument("--refine", nargs=2, metavar=("PICTURES", "REFINED"),
                        help="refine the models that have no new one, as build_town.py does (off by default)")
    parser.add_argument("--made", action="append", default=[], help="with --refine: NAME=SOURCE.json, see build_town.py")
    parser.add_argument("--walk", help="with --refine: the server's .walk file, see build_town.py")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    started = time.time()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=args.source)
    builder.set_texture_folder(args.textures)
    town = args.town or towns.of_file(args.source)
    models, plants, symmetric = towns.load(town)
    print(f"BUILD read {time.time() - started:.0f} s")

    objects = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    by_layer = collections.defaultdict(list)
    for obj in objects:
        by_layer[obj.get("ro_layer")].append(obj)
    for layer, makers in (("building", models), ("foliage", {} if args.keep_plants else plants)):
        moving = [o for o in by_layer[layer] if "ro_motion" in o and short_name(o) in makers]
        for part in moving:  # the new model brings its own moving parts, or none (as build_town.borrow does)
            bpy.data.objects.remove(part)
        if moving:
            by_layer[layer] = [o for o in by_layer[layer] if _alive(o)]
    placed = replace_models(by_layer["building"], models, symmetric)
    print(f"BUILD {len(placed)} building models in {sum(placed.values())} places, {time.time() - started:.0f} s")
    if not args.keep_plants:
        from plants import Plant
        grown = replace_models(by_layer["foliage"], plants, symmetric, Plant)
        print(f"BUILD {len(grown)} plant models in {sum(grown.values())} places, {time.time() - started:.0f} s")
        placed += grown
    if args.refine:
        refined, pictures = refine_the_rest(by_layer, placed, args)
        print(f"BUILD refined {refined} meshes, {time.time() - started:.0f} s")
    if args.refine and not args.keep_ground:
        towns.remake_ground(town, by_layer["terrain"], by_layer["water"], pictures)
        print(f"BUILD ground, {time.time() - started:.0f} s")
    elif not args.keep_ground:
        import ground
        ground.remake(by_layer["terrain"], by_layer["water"], town)
        print(f"BUILD ground, {time.time() - started:.0f} s")
        if town == "payon" and not args.keep_plants:
            import scatter
            scatter.scatter(by_layer["terrain"], by_layer["building"], by_layer["water"])
            print(f"BUILD scatter, {time.time() - started:.0f} s")
    if springs := towns.springs(town):
        for obj in by_layer["water"]:
            obj["ro_springs"] = springs
    kept = collections.Counter(short_name(o) for o in by_layer["building"] + by_layer["foliage"]
                               if _alive(o) and short_name(o) not in placed and not args.refine)
    print(f"BUILD {len(kept)} originals stay: " + ", ".join(f"{n} x{c}" for n, c in kept.most_common()))

    bpy.ops.outliner.orphans_purge(do_local_ids=True, do_linked_ids=True, do_recursive=True)
    if args.blend:
        bpy.ops.wm.save_as_mainfile(filepath=args.blend, compress=True)
    bpy.ops.export_scene.gltf(filepath=args.out, export_format="GLB", export_extras=True, export_yup=True,
                              export_vertex_color="ACTIVE", export_all_vertex_colors=False, export_image_format="AUTO",
                              export_animations=False, export_skins=False, export_morph=False, export_apply=False)
    print(f"BUILD {args.out}: {pathlib.Path(args.out).stat().st_size / 1e6:.0f} MB, {time.time() - started:.0f} s")


if __name__ == "__main__":
    main()
