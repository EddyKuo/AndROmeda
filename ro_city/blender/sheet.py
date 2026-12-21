"""Contact sheet of the models in a glTF file, to see what there is to make.

blender --background --factory-startup --python sheet.py -- FILE.glb OUT.png
        [--match TEXT] [--columns N] [--skip-foliage | --only-foliage] [--from N] [--count N]

Each model appears once, largest first, drawn from the game's side with its
size in walk cells (width x depth x height) and how often the map places it.
"""
import argparse
import math
import sys

import bpy
from mathutils import Matrix, Vector


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("source")
    parser.add_argument("out")
    parser.add_argument("--match", default="")
    parser.add_argument("--columns", type=int, default=6)
    parser.add_argument("--skip-foliage", action="store_true")
    parser.add_argument("--only-foliage", action="store_true")
    parser.add_argument("--from", dest="first", type=int, default=0)
    parser.add_argument("--count", type=int, default=36)
    parser.add_argument("--yaw", type=float, default=25)
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=args.source)
    uses = {}
    for obj in bpy.context.scene.objects:
        if obj.type == "MESH" and obj.get("ro_layer") in ("building", "foliage"):
            if args.skip_foliage and obj["ro_layer"] == "foliage":
                continue
            if args.only_foliage and obj["ro_layer"] != "foliage":
                continue
            uses.setdefault(obj.data, []).append(obj)
    for obj in list(bpy.context.scene.objects):
        bpy.data.objects.remove(obj)

    models = []
    for mesh, users in uses.items():
        if args.match not in mesh.name:
            continue
        low = Vector([min(v.co[i] for v in mesh.vertices) for i in range(3)])
        high = Vector([max(v.co[i] for v in mesh.vertices) for i in range(3)])
        models.append((max(high - low), mesh, low, high, len(users)))
    models.sort(key=lambda m: -m[0])
    models = models[args.first:args.first + args.count]

    scene = bpy.context.scene
    font = None
    for path in ("C:/Windows/Fonts/malgun.ttf", "C:/Windows/Fonts/msjh.ttc"):
        try:
            font = bpy.data.fonts.load(path)
            break
        except RuntimeError:
            pass
    rows = math.ceil(len(models) / args.columns)
    tilt = Matrix.Rotation(math.radians(40), 4, "X") @ Matrix.Rotation(math.radians(args.yaw), 4, "Z")
    for i, (size, mesh, low, high, count) in enumerate(models):
        x, y = (i % args.columns) * 1.15, -(i // args.columns) * 1.15
        obj = bpy.data.objects.new(mesh.name, mesh)
        scene.collection.objects.link(obj)
        middle = (low + high) / 2
        # Upright models seen by a camera that looks along +Y.
        obj.matrix_world = (Matrix.Translation((x, 0, y)) @ tilt @ Matrix.Scale(0.8 / (high - low).length, 4)
                            @ Matrix.Translation(-middle))
        text = bpy.data.curves.new(mesh.name, "FONT")
        dims = high - low
        name = mesh.name.split("/")[-1].removesuffix(".rsm")
        text.body = f"{args.first + i} {name} x{count}\n{dims.x:.1f} x {dims.y:.1f} x {dims.z:.1f}  z {low.z:.1f}"
        text.size = 0.062
        text.align_x = "CENTER"
        if font:
            text.font = font
        label = bpy.data.objects.new(mesh.name + " text", text)
        label.matrix_world = Matrix.Translation((x, -2, y - 0.46)) @ Matrix.Rotation(math.radians(90), 4, "X")
        scene.collection.objects.link(label)

    camera = bpy.data.objects.new("camera", bpy.data.cameras.new("camera"))
    camera.data.type = "ORTHO"
    wide, tall = args.columns * 1.15, rows * 1.15
    camera.data.ortho_scale = max(wide, tall)
    camera.location = ((args.columns - 1) * 1.15 / 2, -10, -(rows - 1) * 1.15 / 2 - 0.05)
    camera.rotation_euler = (math.radians(90), 0, 0)
    scene.collection.objects.link(camera)
    scene.camera = camera
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    sun.data.energy = 3
    sun.rotation_euler = (math.radians(45), math.radians(-20), 0)
    scene.collection.objects.link(sun)
    world = bpy.data.worlds.new("world")
    world.color = (0.6, 0.6, 0.6)
    scene.world = world
    scene.view_settings.view_transform = "Standard"
    per_cell = 1800 / max(wide, tall)
    scene.render.resolution_x, scene.render.resolution_y = int(wide * per_cell), int(tall * per_cell)
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.filepath = args.out
    bpy.ops.render.render(write_still=True)
    print(len(models), "models drawn")


main()
