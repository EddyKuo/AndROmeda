"""Collects faces by material and turns them into one Blender mesh.

Units are walk cells, x east, y north, z up; a model stands on z = 0 with its
front to the south (-y), as the original models do.
"""
import math
import pathlib
import random

import bmesh
import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

# Cells one repeat of the picture covers; roughness when there is no map.
MATERIALS = {
    "white_wall": (4, 1), "ochre_wall": (4, 1), "red_wood": (3, 0.8), "brown_wood": (3, 0.9), "dark_wood": (3, 1),
    "planks": (4, 1), "deck": (4, 1), "blocks": (5, 1), "rubble": (4, 1), "paving": (5, 1), "cobble": (4, 1),
    "stone": (3, 1), "thatch": (3, 1), "bamboo": (2, 1), "woven": (2.5, 1), "bamboo_green": (2, 0.7), "pine_bark": (2, 1), "bark": (2, 1),
    "old_bark": (2, 1), "grass_ground": (12, 1), "moss_ground": (12, 1), "leaf_ground": (10, 1),
    "path_ground": (10, 1), "earth_ground": (10, 1), "cliff": (12, 1), "mossy_rock": (8, 1),
    "tile": (1, 0.75), "ridge": (3, 0.8), "rafters": (3, 0.9), "grey_brick": (3, 0.9), "wall_panel": (1, 0.9),
    "lattice_red": (1, 0.8), "lattice_steps": (1, 0.8), "lattice_brown": (1, 0.9), "lattice_brown_steps": (1, 0.9),
    "beam": (3, 0.75), "gate_door": (1, 0.7), "target": (1, 1),
    "canvas": (1, 1), "wall_corner": (1, 0.9), "wall_pier": (1, 0.9), "notice": (1, 1), "post_man": (1, 0.9),
    "post_woman": (1, 0.9),
}
PLAIN = {  # no picture: colour, roughness, metallic
    "gold": ((0.72, 0.46, 0.13), 0.35, 0.6), "iron": ((0.09, 0.09, 0.10), 0.5, 0.5),
    "steel": ((0.45, 0.47, 0.5), 0.35, 0.6), "dark": ((0.012, 0.010, 0.010), 1, 0),
    "paper_red": ((0.62, 0.05, 0.03), 0.8, 0), "cloth": ((0.72, 0.64, 0.48), 1, 0),
    "cloth_red": ((0.50, 0.07, 0.05), 1, 0), "cloth_blue": ((0.07, 0.13, 0.28), 1, 0),
    "tile_plain": ((0.17, 0.17, 0.17), 0.75, 0), "clay": ((0.28, 0.15, 0.08), 0.6, 0),
    "ember": ((0.55, 0.12, 0.02), 1, 0), "flame": ((1.0, 0.55, 0.12), 1, 0),
    "bronze": ((0.12, 0.13, 0.08), 0.45, 0.6), "celadon": ((0.36, 0.52, 0.45), 0.25, 0),
    "porcelain": ((0.68, 0.70, 0.70), 0.25, 0), "green_glaze": ((0.08, 0.28, 0.11), 0.3, 0),
    "rice": ((0.74, 0.70, 0.60), 1, 0), "paper": ((0.70, 0.64, 0.50), 1, 0), "silk_gold": ((0.62, 0.42, 0.12), 0.6, 0),
    "rope": ((0.20, 0.14, 0.07), 1, 0), "cap_blue": ((0.02, 0.028, 0.09), 1, 0),
    "cloth_purple": ((0.16, 0.06, 0.24), 1, 0), "pumpkin": ((0.62, 0.21, 0.025), 0.6, 0), "apple": ((0.55, 0.035, 0.02), 0.4, 0),
    "chili": ((0.50, 0.02, 0.012), 0.45, 0), "sweet_potato": ((0.36, 0.06, 0.07), 0.8, 0),
    "bright_steel": ((0.55, 0.55, 0.51), 0.45, 0.1), "worn_steel": ((0.30, 0.31, 0.30), 0.55, 0.1),
    "old_bronze": ((0.12, 0.095, 0.06), 0.5, 0.2), "shaft_orange": ((0.40, 0.15, 0.04), 0.7, 0), "shaft_tan": ((0.36, 0.23, 0.10), 0.8, 0),
    "shaft_brown": ((0.18, 0.09, 0.035), 0.8, 0),
    "leaf_green": ((0.07, 0.17, 0.035), 0.8, 0), "fish": ((0.34, 0.40, 0.45), 0.3, 0.2), "water_still": ((0.05, 0.13, 0.15), 0.1, 0),
}
# A town may show a material as another one under a tint: name -> (the material used, (red, green, blue)).
ALIAS = {}
# A town may round the edges of boxes: material -> width of the bevel in cells (none by default).
BEVEL = {}
# A town may make a material's relief weaker or stronger: material -> strength (1 by default).
RELIEF = {}
# A town may dirty the feet of upright faces: material -> how dark at the ground, 0..1 (none by default).
# GRIME_COLOUR is the dirt's tint at full strength; it fades out up to GRIME_HEIGHT cells.
GRIME = {}
GRIME_COLOUR, GRIME_HEIGHT = (0.58, 0.52, 0.42), 1.6
CUT_OUT = {"pine", "jade_pine", "cedar", "broad", "ginkgo", "maple", "bamboo_leaf", "bush", "grass", "lily"}
_folder = pathlib.Path(".")


def set_texture_folder(folder):
    global _folder
    _folder = pathlib.Path(folder)


def material(name):
    """The Blender material, made on first use from the pictures of that name."""
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    made = bpy.data.materials.new(name)
    made.use_nodes = True
    nodes, links = made.node_tree.nodes, made.node_tree.links
    shader = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    made.use_backface_culling = name not in CUT_OUT

    def picture(path, color):
        node = nodes.new("ShaderNodeTexImage")
        node.image = bpy.data.images.load(str(path), check_existing=True)
        node.image.colorspace_settings.name = "sRGB" if color else "Non-Color"
        return node

    if name in PLAIN:
        rgb, rough, metal = PLAIN[name]
        shader.inputs["Base Color"].default_value = (*rgb, 1)
        shader.inputs["Roughness"].default_value = rough
        shader.inputs["Metallic"].default_value = metal
        if name in ("ember", "flame"):
            shader.inputs["Emission Color"].default_value = (*rgb, 1)
            shader.inputs["Emission Strength"].default_value = 1
        return made
    path = _folder / f"{name}_color.png"
    color = picture(path if path.exists() else _folder / f"{name}_color.jpg", True)
    links.new(color.outputs["Color"], shader.inputs["Base Color"])
    shader.inputs["Roughness"].default_value = MATERIALS.get(name, (1, 1))[1]
    shader.inputs["Metallic"].default_value = 0
    if name in CUT_OUT:
        cut = nodes.new("ShaderNodeMath")  # the exporter reads this as alphaMode MASK
        cut.operation = "GREATER_THAN"
        cut.inputs[1].default_value = 0.45
        links.new(color.outputs["Alpha"], cut.inputs[0])
        links.new(cut.outputs[0], shader.inputs["Alpha"])
    if (_folder / f"{name}_normal.jpg").exists():
        bump = nodes.new("ShaderNodeNormalMap")
        bump.inputs["Strength"].default_value = RELIEF.get(name, 1.0)
        links.new(picture(_folder / f"{name}_normal.jpg", False).outputs["Color"], bump.inputs["Color"])
        links.new(bump.outputs["Normal"], shader.inputs["Normal"])
    if (_folder / f"{name}_arm.jpg").exists():
        split = nodes.new("ShaderNodeSeparateColor")
        links.new(picture(_folder / f"{name}_arm.jpg", False).outputs["Color"], split.inputs["Color"])
        links.new(split.outputs["Green"], shader.inputs["Roughness"])
        links.new(split.outputs["Blue"], shader.inputs["Metallic"])
    return made


def turn(degrees, x=0, y=0, z=0):
    return Matrix.Translation((x, y, z)) @ Matrix.Rotation(math.radians(degrees), 4, "Z")


class Builder:
    def __init__(self):
        self.faces = []  # material, points, uvs, tint
        self.at = Matrix.Identity(4)
        self.tint = 1.0  # or (red, green, blue)
        self.parts = []  # what moves: motion, pivot, faces

    def within(self, matrix):
        """with b.within(turn(90)): ... places everything inside in that frame."""
        builder = self

        class Frame:
            def __enter__(self):
                self.saved = builder.at
                builder.at = self.saved @ matrix

            def __exit__(self, *_):
                builder.at = self.saved
        return Frame()

    def moving(self, kind, at, axis=(0, 0, 1), seconds=1.0, keys=((0, 0), (1, 360))):
        """with b.moving(...): ... makes everything inside a part that moves by itself.

        at: the pivot; axis: what it turns about, or moves along. Both in the frame in use. kind:
        "turn"    keys are (share of the seconds, degrees), straight lines between them
        "swing"   to and fro like a pendulum, keys[0][1] degrees to each side
        "slide"   keys are (share of the seconds, cells)
        "hour", "minute"   a clock's hands, at twelve as they are built; the axis points away from who reads it
        "cloth", "tied"    waves along the axis, hanging from the pivot, loose or tied below; keys[0] is
                           (how far it goes as a share of its length, its length in cells)
        """
        builder = self

        class Part:
            def __enter__(self):
                self.saved, builder.faces = builder.faces, []

            def __exit__(self, *_):
                size = builder.at.to_scale().x
                way = (builder.at.to_3x3() @ Vector(axis)).normalized()
                scaled = [(t, v * size if kind in ("slide", "cloth", "tied") else v) for t, v in keys]
                spec = [kind, *(f"{v:.5g}" for v in (*way, seconds)), *(f"{t:.5g}:{v:.5g}" for t, v in scaled)]
                builder.parts.append((" ".join(spec), builder.at @ Vector(at), builder.faces))
                builder.faces = self.saved
        return Part()

    def stop(self):
        """Puts the moving parts back among the rest, for a picture of the whole."""
        for _, _, faces in self.parts:
            self.faces.extend(faces)
        self.parts = []

    def part_meshes(self, name):
        """(motion, pivot, mesh round the pivot) of each moving part."""
        made, faces = [], self.faces
        for i, (motion, pivot, self.faces) in enumerate(self.parts):
            mesh = self.mesh(f"{name}/{i}")
            mesh.transform(Matrix.Translation(-pivot))
            made.append((motion, pivot, mesh))
        self.faces = faces
        return made

    def face(self, mat, points, uvs=None):
        """Corners run counter-clockwise seen from outside."""
        if uvs is None:
            uvs = self.flat_uvs(mat, points)
        tint = self.tint
        dirt = GRIME.get(mat, 0)
        if mat in ALIAS:
            mat, by = ALIAS[mat]
            tint = tuple(t * k for t, k in zip(tint if isinstance(tint, tuple) else (tint,) * 3, by))
        points = [self.at @ Vector(p) for p in points]
        if dirt:
            return self.dirty(mat, points, uvs, tint, dirt)
        self.faces.append((mat, points, uvs, tint))

    def dirty(self, mat, points, uvs, tint, dirt):
        """An upright face cut into bands near the ground, each corner darker the lower it is."""
        normal = (points[1] - points[0]).cross(points[2] - points[0])
        for k in range(3, len(points)):
            if normal.length > 1e-9:
                break
            normal = (points[1] - points[0]).cross(points[k] - points[0])
        low = min(p.z for p in points)
        if normal.length < 1e-9 or abs(normal.normalized().z) > 0.6 or low > GRIME_HEIGHT:
            self.faces.append((mat, points, uvs, tint))
            return
        tone = tint if isinstance(tint, tuple) else (tint,) * 3
        cuts = [z for z in (0.3, 0.7, 1.1, GRIME_HEIGHT) if low < z < max(p.z for p in points)]
        pieces = [(points, [Vector(uv) for uv in uvs])]
        for z in cuts:
            cut = []
            for poly, uv in pieces:
                for keep in (lambda h: h <= z, lambda h: h >= z):
                    part = clip(poly, uv, z, keep)
                    if len(part[0]) >= 3:
                        cut.append(part)
            pieces = cut
        for poly, uv in pieces:
            corners = []
            for p in poly:
                k = dirt * (1 - min(1.0, max(0.0, p.z) / GRIME_HEIGHT)) ** 1.6
                corners.append(tuple(t * (1 - k + k * g) for t, g in zip(tone, GRIME_COLOUR)))
            self.faces.append((mat, poly, [tuple(v) for v in uv], corners))

    @staticmethod
    def flat_uvs(mat, points):
        size = MATERIALS.get(mat, (1, 1))[0]
        a, b, c = (Vector(points[i]) for i in range(3))
        n = (b - a).cross(c - a)
        n = Vector((abs(n.x), abs(n.y), abs(n.z)))
        if n.z >= max(n.x, n.y):
            return [(p[0] / size, p[1] / size) for p in points]
        if n.x > n.y:
            return [(p[1] / size, p[2] / size) for p in points]
        return [(p[0] / size, p[2] / size) for p in points]

    def quad(self, mat, a, b, c, d, u=(0, 1), v=(0, 1)):
        """Corners from the lower left; u and v are the parts of the picture shown."""
        self.face(mat, [a, b, c, d], [(u[0], v[0]), (u[1], v[0]), (u[1], v[1]), (u[0], v[1])])

    def box(self, mat, low, high, bottom=False, top=True, grain=None):
        (x0, y0, z0), (x1, y1, z1) = low, high
        w = BEVEL.get(mat, 0) and min(BEVEL[mat], 0.22 * min(abs(x1 - x0), abs(y1 - y0), abs(z1 - z0)))
        if w > 0.012:
            return self.bevelled_box(mat, low, high, bottom, top, grain, w)
        p = [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0),
             (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)]
        sides = [(0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]
        if top:
            sides.append((4, 5, 6, 7))
        if bottom:
            sides.append((3, 2, 1, 0))
        for side in sides:
            points = [p[i] for i in side]
            uvs = self.flat_uvs(mat, points)
            self.face(mat, points, [(v, u) for u, v in uvs] if grain == "turn" else uvs)

    def bevelled_box(self, mat, low, high, bottom, top, grain, w):
        """box() with its edges cut off at 45 degrees, w wide; the cut faces are a little lighter, as worn edges are."""
        (x0, y0, z0), (x1, y1, z1) = (min(a, b) for a, b in zip(low, high)), (max(a, b) for a, b in zip(low, high))
        mid = Vector(((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2))
        za, zb = z0 + (w if bottom else 0), z1 - (w if top else 0)
        xa, xb, ya, yb = x0 + w, x1 - w, y0 + w, y1 - w
        faces = [  # the sides, then the caps
            [(xa, y0, za), (xb, y0, za), (xb, y0, zb), (xa, y0, zb)], [(x1, ya, za), (x1, yb, za), (x1, yb, zb), (x1, ya, zb)],
            [(xb, y1, za), (xa, y1, za), (xa, y1, zb), (xb, y1, zb)], [(x0, yb, za), (x0, ya, za), (x0, ya, zb), (x0, yb, zb)]]
        worn = [  # the upright edges
            [(xb, y0, za), (x1, ya, za), (x1, ya, zb), (xb, y0, zb)], [(x1, yb, za), (xb, y1, za), (xb, y1, zb), (x1, yb, zb)],
            [(xa, y1, za), (x0, yb, za), (x0, yb, zb), (xa, y1, zb)], [(x0, ya, za), (xa, y0, za), (xa, y0, zb), (x0, ya, zb)]]
        for cap, z, inner in ((top, z1, zb), (bottom, z0, za)):
            if not cap:
                continue
            faces.append([(xa, ya, z), (xb, ya, z), (xb, yb, z), (xa, yb, z)])
            ring = [(xa, y0), (xb, y0), (x1, ya), (x1, yb), (xb, y1), (xa, y1), (x0, yb), (x0, ya)]
            inside = [(xa, ya), (xb, ya), (xb, ya), (xb, yb), (xb, yb), (xa, yb), (xa, yb), (xa, ya)]
            for i in range(8):
                j = (i + 1) % 8
                p, q, r, t = (*ring[i], inner), (*ring[j], inner), (*inside[j], z), (*inside[i], z)
                worn.append([p, q, r] if inside[i] == inside[j] else [p, q, r, t])
        saved = self.tint
        for group, tone in ((faces, 1.0), (worn, 1.1)):
            self.tint = tuple(t * tone for t in saved) if isinstance(saved, tuple) else saved * tone
            for points in group:
                v = [Vector(p) for p in points]
                normal = (v[1] - v[0]).cross(v[2] - v[0])
                if normal.dot(sum(v, Vector()) / len(v) - mid) < 0:
                    points = points[::-1]
                uvs = self.flat_uvs(mat, points)
                self.face(mat, points, [(v_, u) for u, v_ in uvs] if grain == "turn" else uvs)
        self.tint = saved

    def beam(self, mat, a, b, width, height):
        """A straight bar between two points, its sides upright."""
        a, b = Vector(a), Vector(b)
        along = (b - a).normalized()
        side = along.cross(Vector((0, 0, 1)))
        side = side.normalized() if side.length > 1e-4 else Vector((1, 0, 0))
        up = side.cross(along)
        size = MATERIALS.get(mat, (1, 1))[0]
        w, h, long = side * width / 2, up * height / 2, (b - a).length / size
        rings = [[e - w - h, e + w - h, e + w + h, e - w + h] for e in (a, b)]
        for i in range(4):
            j = (i + 1) % 4
            t = (width if i % 2 == 0 else height) / size
            self.face(mat, [rings[0][j], rings[0][i], rings[1][i], rings[1][j]],
                      [(t, 0), (0, 0), (0, long), (t, long)])
        self.face(mat, rings[0])
        self.face(mat, rings[1][::-1])

    def lathe(self, mat, profile, n=10, x=0, y=0, caps=True, wraps=1, start=0.0):
        """Turns (radius, height) pairs round the z axis, lowest first."""
        size = MATERIALS.get(mat, (1, 1))[0]
        ring = [(math.cos(start + 2 * math.pi * i / n), math.sin(start + 2 * math.pi * i / n)) for i in range(n + 1)]
        run = 0
        for (r0, z0), (r1, z1) in zip(profile, profile[1:]):
            step = math.hypot(r1 - r0, z1 - z0) / size
            for i in range(n):
                (c0, s0), (c1, s1) = ring[i], ring[i + 1]
                points = [(x + r0 * c0, y + r0 * s0, z0), (x + r0 * c1, y + r0 * s1, z0),
                          (x + r1 * c1, y + r1 * s1, z1), (x + r1 * c0, y + r1 * s0, z1)]
                u0, u1 = i * wraps / n, (i + 1) * wraps / n
                uvs = [(u0, run), (u1, run), (u1, run + step), (u0, run + step)]
                if r0 < 1e-5:
                    points, uvs = points[1:], uvs[1:]
                elif r1 < 1e-5:
                    points, uvs = points[:3], uvs[:3]
                self.face(mat, points, uvs)
            run += step
        if caps and profile[-1][0] > 1e-5:
            self.face(mat, [(x + profile[-1][0] * c, y + profile[-1][0] * s, profile[-1][1]) for c, s in ring[:-1]])

    def extrude(self, mat, outline, thickness):
        """A shape in the x-z plane made thick along y."""
        t = thickness / 2
        if sum(ax * bz - bx * az for (ax, az), (bx, bz) in zip(outline, outline[1:] + outline[:1])) < 0:
            outline = outline[::-1]  # counter-clockwise seen from the south
        self.face(mat, [(x, -t, z) for x, z in outline])
        self.face(mat, [(x, t, z) for x, z in reversed(outline)])
        for (ax, az), (bx, bz) in zip(outline, outline[1:] + outline[:1]):
            self.face(mat, [(ax, -t, az), (ax, t, az), (bx, t, bz), (bx, -t, bz)])

    def sweep(self, mat, path, shape, caps=True, cap_mat=None):
        """Carries a cross-section of (right, up, v) along a path; the shape runs left to right over the top."""
        size = MATERIALS.get(mat, (1, 1))[0]
        path = [Vector(p) for p in path]
        rings, runs, run = [], [], 0.0
        for i, p in enumerate(path):
            ahead = path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]
            side = ahead.cross(Vector((0, 0, 1))).normalized()
            up = side.cross(ahead).normalized()
            rings.append([p + side * s[0] + up * s[1] for s in shape])
            if i:
                run += (p - path[i - 1]).length / size
            runs.append(run)
        for i in range(len(path) - 1):
            for k in range(len(shape) - 1):
                self.face(mat, [rings[i][k + 1], rings[i + 1][k + 1], rings[i + 1][k], rings[i][k]],
                          [(runs[i], shape[k + 1][2]), (runs[i + 1], shape[k + 1][2]),
                           (runs[i + 1], shape[k][2]), (runs[i], shape[k][2])])
        if caps:
            self.face(cap_mat or mat, list(reversed(rings[0])))
            self.face(cap_mat or mat, rings[-1])

    def mesh(self, name, sharp=38, shade=True, seed=1):
        """One mesh with a material slot for each material and darkened corners."""
        mesh = bpy.data.meshes.new(name)
        slots, points, polygons, indices, uvs, tints = {}, [], [], [], [], []
        for mat, corners, uv, tint in self.faces:
            first = len(points)
            points.extend(p[:] for p in corners)
            polygons.append(list(range(first, first + len(corners))))
            indices.append(slots.setdefault(mat, len(slots)))
            uvs.extend(value for pair in uv for value in pair)
            if isinstance(tint, list):  # a tint for each corner
                tints.extend(value for tone in tint for value in (*tone, 1.0))
            else:
                tone = tint if isinstance(tint, tuple) else (tint, tint, tint)
                tints.extend(value for _ in corners for value in (*tone, 1.0))
        mesh.from_pydata(points, [], polygons)
        for mat in slots:
            mesh.materials.append(material(mat))
        mesh.polygons.foreach_set("material_index", indices)
        mesh.uv_layers.new(name="UVMap").data.foreach_set("uv", uvs)
        mesh.color_attributes.new("Color", "FLOAT_COLOR", "CORNER").data.foreach_set("color", tints)
        work = bmesh.new()
        work.from_mesh(mesh)
        bmesh.ops.remove_doubles(work, verts=work.verts, dist=0.0008)
        bmesh.ops.dissolve_degenerate(work, edges=work.edges, dist=0.0005)
        work.to_mesh(mesh)
        work.free()
        mesh.polygons.foreach_set("use_smooth", [True] * len(mesh.polygons))
        mesh.set_sharp_from_angle(angle=math.radians(sharp))
        if shade:
            darken_corners(mesh, seed)
        return mesh


def clip(points, uvs, z, keep):
    """The part of a flat polygon where keep(height) holds, cut at height z; uvs follow."""
    out, out_uv = [], []
    for i, (p, uv) in enumerate(zip(points, uvs)):
        q, quv = points[(i + 1) % len(points)], uvs[(i + 1) % len(points)]
        if keep(p.z):
            out.append(p)
            out_uv.append(uv)
        if (p.z - z) * (q.z - z) < 0:
            f = (z - p.z) / (q.z - p.z)
            out.append(p.lerp(q, f))
            out_uv.append(uv.lerp(quv, f))
    return out, out_uv


def darken_corners(mesh, seed=1, rays=20, reach=3.5, strength=0.85, blocks=lambda polygon: True):
    """Ambient occlusion by rays, kept in the colour's alpha, which dims the viewer's sky light."""
    tree = BVHTree.FromPolygons([v.co[:] for v in mesh.vertices], [p.vertices[:] for p in mesh.polygons if blocks(p)])
    rng = random.Random(seed)
    directions = []
    for _ in range(rays):
        z, a = rng.uniform(-1, 1), rng.uniform(0, 2 * math.pi)
        r = math.sqrt(1 - z * z)
        directions.append(Vector((r * math.cos(a), r * math.sin(a), z)))
    colors, cache, vertices = mesh.color_attributes[0].data, {}, mesh.vertices
    for polygon in mesh.polygons:
        n = polygon.normal
        key_n = (round(n.x, 1), round(n.y, 1), round(n.z, 1))
        for corner in polygon.loop_indices:
            index = mesh.loops[corner].vertex_index
            light = cache.get((index, key_n))
            if light is None:
                # Start a little inside the face, so that its own edge does not count.
                start = vertices[index].co.lerp(polygon.center, 0.06) + n * 0.03
                blocked = weight = 0.0
                for d in directions:
                    facing = d.dot(n)
                    if facing < 0:
                        d, facing = -d, -facing
                    weight += facing
                    hit = tree.ray_cast(start, d, reach)
                    if hit[0] is not None:
                        blocked += facing * (1 - hit[3] / reach) ** 0.6
                    elif start.z + d.z * reach < 0:
                        blocked += facing * 0.35  # the ground
                light = cache[(index, key_n)] = 1 - strength * blocked / weight
            color = colors[corner].color
            colors[corner].color = (color[0], color[1], color[2], light)
