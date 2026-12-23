"""Small things on the ground of Payon, Izlude and Rachel: tufts of grass, thickest where grass meets earth, and pebbles on the paths.

Runs after ground.remake(), which leaves each splat material a picture of its weights (grass, earth, rock).
Every tuft and pebble is its own node over a few shared meshes, so the viewer draws them instanced and the
wind bends each tuft from its own root. They are foliage: low, never in the walk check, never on paving or
under roofs and water. Places come from the ground itself and a fixed seed, so every build is the same.
"""
import math
import random

import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

from plants import UP, Plant

TUFTS, PEBBLES = 8, 4
DENSITY = 2.0          # candidates per square cell
TUFT_HIGH = (0.5, 0.85)


def tuft(p, kind):
    """Three cards of blades crossing at the root, leaning out a little."""
    rng = random.Random(500 + kind)
    dry = kind / (TUFTS - 1)
    tone = (0.78 + 0.22 * dry, 0.86 + 0.04 * dry, 0.55 + 0.05 * dry)
    turn = rng.uniform(0, math.pi)
    for k in range(3):
        a = turn + math.pi * k / 3 + rng.uniform(-0.2, 0.2)
        d = Vector((math.cos(a), math.sin(a), 0))
        lean = d.cross(UP) * rng.uniform(-0.12, 0.12)
        w, h = rng.uniform(0.32, 0.45), rng.uniform(0.75, 1.0)
        u = rng.uniform(0, 0.55)
        foot = Vector((rng.uniform(-0.08, 0.08), rng.uniform(-0.08, 0.08), -0.04))
        corners = [foot - d * w, foot + d * w, foot + d * w * 1.2 + UP * h + lean, foot - d * w * 1.2 + UP * h + lean]
        uvs = [(u, 0), (u + 0.45, 0), (u + 0.45, 0.98), (u, 0.98)]
        p.faces.append(("grass", corners, uvs, [UP] * 4, (*tone, 0.8)))


def pebble(p, kind):
    """One to three worn stones, half sunk."""
    rng = random.Random(700 + kind)
    for i in range(1 + kind % 3):
        centre = Vector((rng.uniform(-0.3, 0.3), rng.uniform(-0.3, 0.3), 0)) if i else Vector()
        size = rng.uniform(0.12, 0.22) * (0.7 if i else 1)
        n, m = 7, 3
        rows = []
        for j in range(m + 1):
            t = math.pi / 2 * j / m
            row = []
            for k in range(n):
                a = 2 * math.pi * k / n
                r = size * math.cos(t) * rng.uniform(0.85, 1.15)
                row.append(centre + Vector((r * math.cos(a) * 1.3, r * math.sin(a), size * 0.75 * math.sin(t) - size * 0.25)))
            rows.append(row)
        tone = rng.uniform(0.42, 0.6)  # the stone picture is pale; pebbles on a path are dusty and in their own shade
        for j in range(m):
            for k in range(n):
                q = [rows[j][k], rows[j][(k + 1) % n], rows[j + 1][(k + 1) % n], rows[j + 1][k]]
                normals = [((c - centre) + UP * size * 0.3).normalized() for c in q]
                uv = [(c.x * 1.7, c.y * 1.7) for c in q]
                if j == m - 1:
                    q, normals, uv = q[:3], normals[:3], uv[:3]
                p.faces.append(("stone", q, uv, normals, (tone, tone * 0.94, tone * 0.84, 0.7 + 0.3 * j / m)))


def weights_of(material, cache):
    """The material's weight picture as an array (rows from the bottom), or None where the ground has none."""
    if material is None or not material.name.startswith("splat_"):
        return None
    if material.name not in cache:
        image = next((n.image for n in material.node_tree.nodes
                      if n.type == "TEX_IMAGE" and n.image and "_weights" in n.image.name), None)
        if image is None:
            cache[material.name] = None
        else:
            w, h = image.size
            data = np.empty(w * h * 4, np.float32)
            image.pixels.foreach_get(data)
            cache[material.name] = data.reshape(h, w, 4)[:, :, :3]
    return cache[material.name]


def cover(objects):
    points, polygons = [], []
    for obj in objects:
        base, m = len(points), obj.matrix_world
        points.extend((m @ v.co)[:] for v in obj.data.vertices)
        polygons.extend([base + i for i in p.vertices] for p in obj.data.polygons)
    return BVHTree.FromPolygons(points, polygons) if polygons else None


def place(name, mesh, at, turn, grow):
    obj = bpy.data.objects.new(name, mesh)
    obj.matrix_world = Matrix.Translation(at) @ Matrix.Rotation(turn, 4, "Z") @ Matrix.Scale(grow, 4)
    obj["ro_layer"] = "foliage"
    obj["ro_source"] = name.split(".")[0]
    bpy.context.scene.collection.objects.link(obj)


def scatter(terrain, roofs, water):
    meshes = {}
    for kind, (maker, count) in {"tuft": (tuft, TUFTS), "pebble": (pebble, PEBBLES)}.items():
        for k in range(count):
            p = Plant()
            maker(p, k)
            meshes[kind, k] = p.mesh(f"new/scatter_{kind}/{k}")
    over = cover(roofs + water)
    cache, made = {}, {"tuft": 0, "pebble": 0}
    for obj in sorted(terrain, key=lambda o: o.name):
        rng = random.Random(obj.name)
        mesh, world = obj.data, obj.matrix_world
        mesh.calc_loop_triangles()
        uvs = mesh.uv_layers.active.data if mesh.uv_layers.active else None
        if uvs is None:
            continue
        for tri in mesh.loop_triangles:
            weights = weights_of(obj.material_slots[tri.material_index].material if obj.material_slots else None, cache)
            if weights is None:
                continue
            corners = [world @ mesh.vertices[v].co for v in tri.vertices]
            normal = (corners[1] - corners[0]).cross(corners[2] - corners[0])
            area = normal.length / 2
            if area < 1e-6 or normal.normalized().z < 0.8:
                continue  # slopes and cliffs stay bare
            count = int(area * DENSITY + rng.random())
            for _ in range(count):
                a, b = rng.random(), rng.random()
                if a + b > 1:
                    a, b = 1 - a, 1 - b
                at = corners[0] + (corners[1] - corners[0]) * a + (corners[2] - corners[0]) * b
                uv = uvs[tri.loops[0]].uv * (1 - a - b) + uvs[tri.loops[1]].uv * a + uvs[tri.loops[2]].uv * b
                h, w = weights.shape[:2]
                grass, earth, rock = weights[int(uv.y % 1 * h) % h, int(uv.x % 1 * w) % w]
                roll = rng.random()
                edge = 4 * grass * (1 - grass)
                if grass > 0.2 and roll < 0.04 + 0.6 * edge * (1 - rock):
                    kind = "tuft"
                    # Drier, shorter tufts where the grass gives out.
                    k = min(TUFTS - 1, int((1 - grass) * TUFTS * 0.9 + rng.random() * 2.5))
                    grow = rng.uniform(*TUFT_HIGH) * (0.75 if grass < 0.6 else 1.0)
                elif earth > 0.6 and roll < 0.018 * earth:
                    kind, k, grow = "pebble", rng.randrange(PEBBLES), rng.uniform(0.7, 1.4)
                else:
                    continue
                if over is not None and (over.ray_cast(at + UP * 0.05, UP, 6.0)[0] is not None
                                         or over.find_nearest(at + UP * 0.15, 0.6)[0] is not None):
                    continue  # under a roof, a deck or water, or against a wall or a cliff model
                made[kind] += 1
                place(f"scatter_{kind}", meshes[kind, k], at, rng.uniform(0, 2 * math.pi), grow)
    print(f"SCATTER {made['tuft']} tufts, {made['pebble']} pebbles")
    return made
