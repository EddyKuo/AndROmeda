"""Build a town whose models nobody remade by hand.

blender ... --python build_town.py -- SOURCE.glb PICTURES REFINED TEXTURES OUT.glb [--blend FILE.blend] [--made NAME=SOURCE.json ...]

SOURCE.glb comes from ro_city_export, PICTURES and REFINED from refine_pictures.py, TEXTURES are the CC0 pictures of
the hand-made models. --made lends the hand-made models of another town (its name and its <map>_source.json) to the
same models here. Everything else goes through refine.py, the ground through ground.remake_town.
"""
import argparse
import collections
import json
import pathlib
import struct
import sys
import time

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

sys.dont_write_bytecode = True
sys.path.insert(0, str(pathlib.Path(__file__).parent))
import build_city  # noqa: E402
import builder  # noqa: E402
import ground  # noqa: E402
import refine  # noqa: E402
import towns  # noqa: E402
from plants import Plant  # noqa: E402


def borrow(objects, lent):
    """Hand-made models in the place of the same originals. Returns the objects still to do."""
    left = objects
    for entry in lent:
        town, source = entry.split("=", 1)
        paths = {e["model"] for e in json.loads(pathlib.Path(source).read_text(encoding="utf-8"))}
        models, plants, symmetric = towns.load(town)
        mine = [o for o in left if o.get("ro_source") in paths]
        for makers, start in ((models, builder.Builder), (plants, Plant)):
            todo = [o for o in mine if build_city.short_name(o) in makers]
            for part in [o for o in todo if "ro_motion" in o]:  # the new one brings its own moving parts
                bpy.data.objects.remove(part)
            gone = {o.name for o in todo if _alive(o)}
            mine = [o for o in mine if _alive(o) and o.name not in gone]
            placed = build_city.replace_models([bpy.data.objects[n] for n in gone], makers, symmetric, start)
            for n in gone:
                bpy.data.objects[n]["ro_layer"] = "foliage" if start is Plant else "building"
            print(f"TOWN {len(placed)} models of {town} in {sum(placed.values())} places", flush=True)
            left = [o for o in left if _alive(o) and o.name not in gone]
    return left


def _alive(obj):
    try:
        return bool(obj.name)
    except ReferenceError:
        return False


def trodden(objects, walk_path):
    """Sources of the models people stand on: their top is the server's floor in at least 4 cells and a fifth of the cells they cover."""
    if not walk_path:
        return set()
    data = pathlib.Path(walk_path).read_bytes()
    magic, width, height = struct.unpack_from("<4sII", data)
    assert magic == b"WALK", walk_path
    points, polygons, owners = [], [], []
    for obj in objects:
        base, matrix = len(points), obj.matrix_world
        points.extend((matrix @ v.co)[:] for v in obj.data.vertices)
        for polygon in obj.data.polygons:
            polygons.append([base + i for i in polygon.vertices])
            owners.append(obj["ro_source"])
    if not polygons:
        return set()
    tree = BVHTree.FromPolygons(points, polygons)
    count, covered = collections.Counter(), collections.Counter()
    for i, cell in enumerate(struct.iter_unpack("<4fI", data[12:12 + width * height * 20])):
        if not cell[4] & 1:
            continue
        z = sum(cell[:4]) / 4
        hit = tree.ray_cast(Vector((i % width + 0.5, i // width + 0.5, z + 3)), Vector((0, 0, -1)), 3.6)
        if hit[0] is None:
            continue
        covered[owners[hit[2]]] += 1
        if abs(hit[0].z - z) <= 0.1 and abs(hit[1].z) >= 0.7:
            count[owners[hit[2]]] += 1
    # A bush's drooping edge is the floor in under a tenth of the cells it covers; a path of leaves, a quarter or more.
    return {source for source, n in count.items() if n >= 4 and n >= 0.2 * covered[source]}


def renew(objects, pictures, walked=frozenset()):
    parts = collections.defaultdict(list)  # of one placed model: what stands still first
    for obj in sorted(objects, key=lambda o: "ro_motion" in o):
        parts[obj["ro_index"]].append(obj)
    made, plants = {}, {}
    for own in parts.values():
        source, layer = own[0]["ro_source"], own[0]["ro_layer"]
        if source not in plants:
            plant = layer == "foliage" or refine.is_plant([o.data for o in own], pictures, source)
            plants[source] = plant and source not in walked  # a floor of leaves people walk on must not sway
        plant, lamp = plants[source], refine.is_lamp(source)
        biggest = max(own, key=lambda o: len(o.data.vertices))
        original = biggest.data.name
        head = refine.top_lamp([v.co for v in biggest.data.vertices]) if lamp else ""
        groups = [own] if plant else [[o] for o in own]  # a plant sways in the engine's wind as one
        for group in groups:
            key = group[0].data.name
            if key not in made:
                made[key] = refine.refine([o.data for o in group], f"new/{key}", pictures, plant, "ro_motion" not in group[0], lamp)
            for other in group[1:]:
                bpy.data.objects.remove(other)
        own = [group[0] for group in groups]
        lit = not lamp
        for obj in own:
            mesh, lamps = made[obj.data.name]
            if mesh is None:
                bpy.data.objects.remove(obj)
                continue
            obj.data = mesh
            obj["ro_layer"] = "foliage" if plant else "building"
            if "ro_motion" in obj and plant:
                del obj["ro_motion"]
            if lamps:
                obj["ro_lamps"] = lamps
                lit = True
        if not lit and any(o is biggest for o in own) and made.get(original, (None,))[0]:
            biggest["ro_lamps"] = head
    return made


def main():
    parser = argparse.ArgumentParser()
    for name in ("source", "pictures", "refined", "textures", "out"):
        parser.add_argument(name)
    parser.add_argument("--blend")
    parser.add_argument("--made", action="append", default=[])
    parser.add_argument("--walk", help="the server's .walk file; models people stand on are never plants")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    started = time.time()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=args.source)
    builder.set_texture_folder(args.textures)
    pictures = refine.Pictures(args.pictures, args.refined)
    objects = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    by_layer = collections.defaultdict(list)
    for obj in objects:
        by_layer[obj.get("ro_layer")].append(obj)
    print(f"TOWN read {time.time() - started:.0f} s", flush=True)
    left = borrow(by_layer["building"] + by_layer["foliage"], args.made)
    walked = trodden(left, args.walk)
    print(f"TOWN {len(walked)} models people stand on", flush=True)
    made = renew(left, pictures, walked)
    print(f"TOWN {len(made)} refined meshes, {sum(len(m.polygons) for m, _ in made.values() if m)} faces, {time.time() - started:.0f} s", flush=True)
    ground.remake_town(by_layer["terrain"], pictures)
    print(f"TOWN ground, {time.time() - started:.0f} s", flush=True)
    bpy.ops.outliner.orphans_purge(do_local_ids=True, do_linked_ids=True, do_recursive=True)
    if args.blend:
        bpy.ops.wm.save_as_mainfile(filepath=args.blend, compress=True)
    bpy.ops.export_scene.gltf(filepath=args.out, export_format="GLB", export_extras=True, export_yup=True,
                              export_vertex_color="ACTIVE", export_all_vertex_colors=False, export_image_format="AUTO",
                              export_animations=False, export_skins=False, export_morph=False, export_apply=False)
    print(f"TOWN {args.out}: {pathlib.Path(args.out).stat().st_size / 1e6:.0f} MB, {time.time() - started:.0f} s", flush=True)


if __name__ == "__main__":
    main()
