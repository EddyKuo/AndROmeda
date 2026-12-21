"""Build the 3D city from an exported map.

blender --background --factory-startup --python build_city.py -- SOURCE.glb TEXTURES OUT.glb [--blend FILE.blend]
        [--town NAME] [--keep-ground] [--keep-plants]

Reads the map that ro_city_export wrote, puts a new model in the place of each
original that has one (towns.py), remakes the ground, and writes
one glTF for the viewer and the client. Models without a new one stay as they
are and are listed at the end.
"""
import argparse
import collections
import pathlib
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


def replace_models(objects, makers, symmetric, start=builder.Builder):
    placed, meshes, mirrored, parts = collections.Counter(), {}, {}, {}
    for obj in objects:
        name = short_name(obj)
        if name not in makers:
            continue
        if name not in meshes:
            b = start()
            b.model = name
            makers[name](b)
            meshes[name] = b.mesh(f"new/{name}")
            parts[name] = b.part_meshes(f"new/{name}") if start is builder.Builder else []
        mesh, moving = meshes[name], parts[name]
        if obj.matrix_world.determinant() < 0:
            if name in symmetric:
                obj.matrix_world = obj.matrix_world @ Matrix.Scale(-1, 4, (1, 0, 0))
            else:
                if name not in mirrored:
                    mirrored[name] = unmirror_writing(mesh), [(m, p, unmirror_writing(part)) for m, p, part in moving]
                mesh, moving = mirrored[name]
        obj.data = mesh
        for motion, pivot, part in moving:
            other = bpy.data.objects.new(obj.name + " part", part)
            bpy.context.scene.collection.objects.link(other)
            other.matrix_world = obj.matrix_world @ Matrix.Translation(pivot)
            for key in ("ro_layer", "ro_source", "ro_index"):
                if key in obj:
                    other[key] = obj[key]
            other["ro_motion"] = motion
        placed[name] += 1
    return placed


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("source")
    parser.add_argument("textures")
    parser.add_argument("out")
    parser.add_argument("--blend")
    parser.add_argument("--town", help="whose models to use; from the file's name by default")
    parser.add_argument("--keep-ground", action="store_true")
    parser.add_argument("--keep-plants", action="store_true")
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
    placed = replace_models(by_layer["building"], models, symmetric)
    print(f"BUILD {len(placed)} building models in {sum(placed.values())} places, {time.time() - started:.0f} s")
    if not args.keep_plants:
        from plants import Plant
        grown = replace_models(by_layer["foliage"], plants, symmetric, Plant)
        print(f"BUILD {len(grown)} plant models in {sum(grown.values())} places, {time.time() - started:.0f} s")
        placed += grown
    if not args.keep_ground:
        import ground
        ground.remake(by_layer["terrain"], by_layer["water"], town)
        print(f"BUILD ground, {time.time() - started:.0f} s")
    kept = collections.Counter(short_name(o) for o in by_layer["building"] + by_layer["foliage"]
                               if short_name(o) not in placed)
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
