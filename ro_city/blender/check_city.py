"""Check that the new city can be walked like the original.

blender --background --factory-startup --python check_city.py -- ORIGINAL.glb NEW.glb MAP.walk [--list N]

The server decides where units walk, so the new models must leave those cells
free. For every walkable cell this looks for
  blocked  something solid at body height in the cell, and
  floor    the surface under the feet more than STEP away from the cell's height,
in both cities, and reports only the cells where the new city is worse. Leaves
and water are left out. Ends with code 1 when there are more than --allow.
"""
import argparse
import collections
import pathlib
import struct
import sys

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

LOW, HIGH = 0.7, 1.9  # cells above the floor: over a doorstep, under a lintel
REACH = 0.4           # from the cell's middle to its sides
STEP = 0.45
SIDES = [Vector(v) for v in ((1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0))]


def read_walk(path):
    data = pathlib.Path(path).read_bytes()
    magic, width, height = struct.unpack_from("<4sII", data)
    assert magic == b"WALK", path
    cells = struct.iter_unpack("<4fI", data[12:12 + width * height * 20])
    return width, height, [(sum(c[:4]) / 4, c[4]) for c in cells]


def read_city(path):
    """One tree of every solid face, and the name of the model each face is from."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=path)
    points, polygons, owners = [], [], []
    for obj in bpy.context.scene.objects:
        if obj.type != "MESH" or obj.get("ro_layer") not in ("terrain", "building"):
            continue
        name = obj.get("ro_source", obj.name).split("/")[-1]
        base, matrix = len(points), obj.matrix_world
        points.extend((matrix @ v.co)[:] for v in obj.data.vertices)
        for polygon in obj.data.polygons:
            polygons.append([base + i for i in polygon.vertices])
            owners.append(name)
    return BVHTree.FromPolygons(points, polygons), owners


def look(tree, owners, x, y, z):
    """(what blocks the cell or None, how far the floor is from z or None)"""
    blocker = None
    for up in (LOW, (LOW + HIGH) / 2):
        for side in SIDES:
            hit = tree.ray_cast(Vector((x, y, z + up)), side, REACH)
            if hit[0] is not None:
                blocker = owners[hit[2]]
    hit = tree.ray_cast(Vector((x, y, z + LOW)), Vector((0, 0, 1)), HIGH - LOW)
    if hit[0] is not None:
        blocker = owners[hit[2]]
    hit = tree.ray_cast(Vector((x, y, z + LOW)), Vector((0, 0, -1)), 12)
    return blocker, (hit[0].z - z, owners[hit[2]]) if hit[0] is not None else None


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("original")
    parser.add_argument("new")
    parser.add_argument("walk")
    parser.add_argument("--list", type=int, default=12)
    parser.add_argument("--allow", type=int, default=0)
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    width, height, cells = read_walk(args.walk)
    old, new = read_city(args.original), read_city(args.new)
    walkable, blocked_before = 0, 0
    blocked, floors = collections.defaultdict(list), collections.defaultdict(list)
    for i, (z, walk) in enumerate(cells):
        if not walk:
            continue
        walkable += 1
        x, y = i % width, i // width
        was, floor_was = look(*old, x + 0.5, y + 0.5, z)
        now, floor_now = look(*new, x + 0.5, y + 0.5, z)
        blocked_before += was is not None
        if now and not was:
            blocked[now].append((x, y))
        bad = floor_now is None or abs(floor_now[0]) > STEP
        if bad and floor_was and abs(floor_was[0]) <= STEP:
            floors[floor_now[1] if floor_now else "nothing"].append((x, y, round(floor_now[0], 2) if floor_now else None))
    total = sum(map(len, blocked.values())) + sum(map(len, floors.values()))
    print(f"CHECK {walkable} walkable cells, {blocked_before} blocked in the original")
    for title, found in (("newly blocked", blocked), ("floor moved", floors)):
        print(f"CHECK {title}: {sum(map(len, found.values()))} cells")
        for name, where in sorted(found.items(), key=lambda item: -len(item[1])):
            print(f"CHECK   {name} x{len(where)}: " + " ".join(map(str, where[:args.list])))
    if total > args.allow:
        sys.exit(1)


main()
