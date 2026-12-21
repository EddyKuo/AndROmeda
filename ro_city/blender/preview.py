"""Draw the new models, to judge them one by one.

blender --background --factory-startup --python preview.py -- TEXTURES OUT.png NAME ... [--town NAME] [--yaw N] [--tilt N] [--columns N]

NAME is the original model's file name without .rsm, "all" or "plants".
"""
import argparse
import math
import pathlib
import sys

import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, str(pathlib.Path(__file__).parent))
sys.dont_write_bytecode = True
import builder  # noqa: E402
import plants  # noqa: E402
import towns  # noqa: E402


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("textures")
    parser.add_argument("out")
    parser.add_argument("names", nargs="+")
    parser.add_argument("--town", default="payon")
    parser.add_argument("--yaw", type=float, default=25)
    parser.add_argument("--tilt", type=float, default=38)
    parser.add_argument("--columns", type=int, default=0)
    parser.add_argument("--size", type=int, default=1800)
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    bpy.ops.wm.read_factory_settings(use_empty=True)
    builder.set_texture_folder(args.textures)
    models, growing, _ = towns.load(args.town)
    names = {"all": list(models), "plants": list(growing)}.get(args.names[0], args.names)
    columns = args.columns or math.ceil(math.sqrt(len(names)))
    rows = math.ceil(len(names) / columns)
    scene = bpy.context.scene
    tilt = Matrix.Rotation(math.radians(args.tilt), 4, "X") @ Matrix.Rotation(math.radians(args.yaw), 4, "Z")
    for i, name in enumerate(names):
        b = plants.Plant() if name in growing else builder.Builder()
        b.model = name
        (growing.get(name) or models[name])(b)
        if name not in growing:
            b.stop()
        mesh = b.mesh(name)
        mesh.calc_loop_triangles()
        low = Vector([min(v.co[k] for v in mesh.vertices) for k in range(3)])
        high = Vector([max(v.co[k] for v in mesh.vertices) for k in range(3)])
        print(f"MODEL {name}: {len(mesh.loop_triangles)} triangles, x {low.x:.1f}..{high.x:.1f} y {low.y:.1f}..{high.y:.1f} top {high.z:.1f}")
        low.z = max(low.z, 0)
        obj = bpy.data.objects.new(name, mesh)
        obj.matrix_world = (Matrix.Translation((i % columns, 0, -(i // columns))) @ tilt
                            @ Matrix.Scale(0.95 / (high - low).length, 4) @ Matrix.Translation(-(low + high) / 2))
        scene.collection.objects.link(obj)
    camera = bpy.data.objects.new("camera", bpy.data.cameras.new("camera"))
    camera.data.type = "ORTHO"
    camera.data.ortho_scale = max(columns, rows)
    camera.location = ((columns - 1) / 2, -10, -(rows - 1) / 2)
    camera.rotation_euler = (math.radians(90), 0, 0)
    scene.collection.objects.link(camera)
    scene.camera = camera
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    sun.data.energy = 3.5
    sun.rotation_euler = (math.radians(50), math.radians(-25), 0)
    scene.collection.objects.link(sun)
    scene.world = bpy.data.worlds.new("world")
    scene.world.color = (0.55, 0.6, 0.66)
    scene.view_settings.view_transform = "Standard"
    scene.render.engine = "BLENDER_EEVEE"
    per = args.size / max(columns, rows)
    scene.render.resolution_x, scene.render.resolution_y = int(per * columns), int(per * rows)
    scene.render.filepath = args.out
    bpy.ops.render.render(write_still=True)


main()
