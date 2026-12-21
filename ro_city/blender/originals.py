"""Look at the original models without opening the whole map each time.

blender ... --python originals.py -- library SOURCE.glb OUT.blend     keep every model of the map in one file
blender ... --python originals.py -- describe LIBRARY.blend NAME ...  list a model's parts: material, place, size
blender ... --python originals.py -- compare LIBRARY.blend TEXTURES OUT.png TOWN NAME [--from front|back] [--size N]

describe joins faces that touch and share a picture into one part, so walls,
roofs and chimneys come out with their true places in cells.
compare draws the original above the new model: from the game's side, from
behind, from the south, from the east and from above, all at the same scale.
"""
import math
import pathlib
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

sys.dont_write_bytecode = True
sys.path.insert(0, str(pathlib.Path(__file__).parent))


def short(name):
    return name.split("/")[-1].split(".rsm")[0]


def library(source, out):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=source)
    kept = {}
    for obj in bpy.context.scene.objects:
        if obj.type == "MESH" and obj.get("ro_layer") in ("building", "foliage"):
            kept.setdefault(short(obj.get("ro_source", obj.data.name)), obj.data)
    for name, mesh in kept.items():
        mesh.name = name
    bpy.data.libraries.write(out, set(kept.values()), compress=False)
    print("LIBRARY", len(kept), "models:", " ".join(kept))


def fetch(path, name):
    with bpy.data.libraries.load(path) as (there, here):
        if name not in there.meshes:
            raise SystemExit(f"{name}: not in the library. It has: {' '.join(there.meshes)}")
        here.meshes = [name]
    return here.meshes[0]


def describe(path, names):
    for name in names:
        mesh = fetch(path, name)
        print(f"MODEL {name}: {len(mesh.polygons)} faces")
        owner, spots = list(range(len(mesh.polygons))), {}

        def root(i):
            while owner[i] != i:
                owner[i] = owner[owner[i]]
                i = owner[i]
            return i
        for p in mesh.polygons:
            for v in p.vertices:
                key = (p.material_index, *(round(c, 2) for c in mesh.vertices[v].co))
                owner[root(p.index)] = root(spots.setdefault(key, p.index))
        parts = {}
        for p in mesh.polygons:
            parts.setdefault(root(p.index), []).append(p)
        for faces in sorted(parts.values(), key=lambda f: (f[0].material_index, -sum(p.area for p in f))):
            points = {tuple(round(c, 2) for c in mesh.vertices[v].co) for p in faces for v in p.vertices}
            low, high = [min(q[i] for q in points) for i in range(3)], [max(q[i] for q in points) for i in range(3)]
            picture = mesh.materials[faces[0].material_index].name.split("/")[-1]
            print(f"  {picture}: x {low[0]:.1f}..{high[0]:.1f}  y {low[1]:.1f}..{high[1]:.1f}  z {low[2]:.1f}..{high[2]:.1f}  "
                  f"{len(faces)} faces" + ("  " + " ".join(f"({x:.1f},{y:.1f},{z:.1f})" for x, y, z in sorted(points, key=lambda q: q[2]))
                                           if len(points) <= 12 else ""))


def show_tints(mesh):
    """The colours kept in the corners, which the viewer multiplies in; and nothing below the ground."""
    for mat in mesh.materials:
        nodes, links = mat.node_tree.nodes, mat.node_tree.links
        shader = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
        socket = shader.inputs["Base Color"]
        mix, tint = nodes.new("ShaderNodeVectorMath"), nodes.new("ShaderNodeVertexColor")
        mix.operation, tint.layer_name = "MULTIPLY", "Color"
        if socket.links:
            links.new(socket.links[0].from_socket, mix.inputs[0])
        else:
            mix.inputs[0].default_value = socket.default_value[:3]
        links.new(tint.outputs["Color"], mix.inputs[1])
        links.new(mix.outputs[0], socket)
    work = bmesh.new()
    work.from_mesh(mesh)
    bmesh.ops.bisect_plane(work, geom=work.verts[:] + work.edges[:] + work.faces[:], plane_co=(0, 0, 0), plane_no=(0, 0, 1),
                           clear_inner=True)
    work.to_mesh(mesh)
    work.free()


def compare(path, textures, out, town, name, side="front", size=1900):
    import builder
    import towns
    builder.set_texture_folder(textures)
    models, plants, _ = towns.load(town)
    old = fetch(path, name)
    if name in plants:
        import plants as growing
        b = growing.Plant()
        plants[name](b)
    else:
        b = builder.Builder()
        b.model = name
        models[name](b)
    if hasattr(b, "stop"):
        b.stop()
    new = b.mesh(f"new {name}")
    new.calc_loop_triangles()
    show_tints(new)
    scene = bpy.context.scene
    for obj in list(scene.objects):
        bpy.data.objects.remove(obj)

    def bounds(mesh):
        return [Vector([pick(v.co[k] for v in mesh.vertices) for k in range(3)]) for pick in (min, max)]
    low, high = bounds(old)
    nl, nh = bounds(new)
    print(f"ORIGINAL x {low.x:.1f}..{high.x:.1f} y {low.y:.1f}..{high.y:.1f} top {high.z:.1f}")
    print(f"NEW      x {nl.x:.1f}..{nh.x:.1f} y {nl.y:.1f}..{nh.y:.1f} top {nh.z:.1f}, {len(new.loop_triangles)} triangles")
    low.z = max(0, low.z)
    middle, scale = (low + high) / 2, 0.92 / (high - low).length
    turn = 180 if side == "back" else 0
    views = [(38, 25 + turn), (38, 205 + turn), (0, turn), (0, turn - 90), (90, turn)]
    for row, mesh in enumerate((old, new)):
        for column, (tilt, yaw) in enumerate(views):
            obj = bpy.data.objects.new(f"{row}{column}", mesh)
            obj.matrix_world = (Matrix.Translation((column, 0, -row)) @ Matrix.Rotation(math.radians(tilt), 4, "X")
                                @ Matrix.Rotation(math.radians(yaw), 4, "Z") @ Matrix.Scale(scale, 4) @ Matrix.Translation(-middle))
            scene.collection.objects.link(obj)
    camera = bpy.data.objects.new("camera", bpy.data.cameras.new("camera"))
    camera.data.type, camera.data.ortho_scale = "ORTHO", len(views)
    camera.location, camera.rotation_euler = ((len(views) - 1) / 2, -10, -0.5), (math.radians(90), 0, 0)
    scene.collection.objects.link(camera)
    scene.camera = camera
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    sun.data.energy, sun.rotation_euler = 3.5, (math.radians(50), math.radians(-25), 0)
    scene.collection.objects.link(sun)
    scene.world = bpy.data.worlds.new("world")
    scene.world.color = (0.55, 0.6, 0.66)
    scene.view_settings.view_transform = "Standard"
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = size, size * 2 // len(views)
    scene.render.filepath = out
    bpy.ops.render.render(write_still=True)


def main():
    what, *rest = sys.argv[sys.argv.index("--") + 1:]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    if what == "library":
        library(*rest)
    elif what == "describe":
        describe(rest[0], rest[1:])
    else:
        options = {}
        while len(rest) > 5:
            value = rest.pop()
            options[{"--from": "side", "--size": "size"}[rest.pop()]] = int(value) if value.isdigit() else value
        compare(*rest, **options)


main()
