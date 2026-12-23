"""Morocc's parts and the remake of a building from the original's own walls.

remake(b, name) reads the original model (the map's own mesh, or RO_ORIGINAL=<map>_original.glb outside a build)
and lays every face of it again, in the same place:
  - plain render (PHOTO) in a photograph coloured like the picture it replaces; every other picture stays the
    original's, with its drawn carving and signs
  - every window the labels mark (labels/glow.json) as a pane with a stone surround and a sill, lit at night
  - the doors drawn on the walls (DOORS) as planked doors in a frame
  - stone feet (PLINTH) and string courses and cornices (LEDGES) standing out of the wall
  - the slopes of the houses' roofs (SLATE) in courses of real slate
Units and directions are builder.py's: walk cells, z up, fronts to the south.
"""
import collections
import json
import math
import os
import pathlib

import bpy
import numpy as np
from mathutils import Matrix, Vector

import builder
from prontera import kit as west  # noqa: F401  (the slate courses, tiles())

LABELS = pathlib.Path(__file__).parent.parent / "labels"

builder.MATERIALS.update({
    "moc_sandstone": (4, 1), "moc_plaster": (5, 1), "moc_plaster_dark": (5, 1), "moc_canvas": (3, 1),
    "moc_cracks": (6, 1), "lattice_moc_window": (1, 0.35), "moc_door": (1, 0.9),
})
# Sand blown against the foot of the render and the stone.
builder.BEVEL.update({"moc_sandstone": 0.03, "rubble": 0.04})
builder.MATERIALS["moc_slate"] = builder.MATERIALS.get("roof_slate", (2, 0.75))
west.ROOF_ATLAS.setdefault("moc_slate", west.ROOF_ATLAS["roof_slate"])  # the same picture, recoloured
builder.RELIEF.update({"moc_plaster": 0.45, "moc_plaster_dark": 0.45})
builder.GRIME.update({"moc_plaster": 0.3, "moc_plaster_dark": 0.25, "moc_sandstone": 0.2, "rubble": 0.2})

# Pictures whose wall is plain render: (photograph, how much of its colour to take from the original).
# Walls redrawn with a photograph instead of their picture. None now: the houses' pictures carry their shutters,
# cracks and patched plaster, and the photograph made them look plainer than the old version (notes.md §2).
PHOTO = {}
# Doors drawn on a picture: left, top, right, bottom in percent of it (as glow.json), and "arch" for a round head.
DOORS = {"mo-house-wall1": [(48, 61, 66, 100, "")]}
# A course standing out of the wall at this height of the picture (percent from its top): (where, tall, out).
LEDGES = {
    "mo-house-wall1": [(49.5, 0.22, 0.12)], "mo-house-wall2": [(59, 0.22, 0.12)], "mo-house-wall3": [(59, 0.22, 0.12)],
    "mo-house-l1": [(12, 0.18, 0.1)],
    "mo-castle-w5": [(17, 0.16, 0.12), (71, 0.3, 0.1)], "mo-castle-w1": [(20, 0.3, 0.15), (57, 0.25, 0.1)],
    "mo-castle-gw1": [(22, 0.3, 0.15)], "mo-castle-gw2": [(22, 0.3, 0.15)], "mo-castle-gw3": [(22, 0.3, 0.15)],
    "mo-castle-w2": [(22, 0.3, 0.15)], "mo-castle-w3+": [(48, 0.3, 0.15)],
    "moh2-w1": [(3, 0.2, 0.12)], "moh2-w3": [(3, 0.2, 0.12)],
}
# Rough stones along the foot of the wall: pictures that draw them, and how high in cells.
PLINTH = {name: 0.5 for name in ("mo-house-l1", "mo-house-f", "mo-house-b", "mo-house-wall1", "mo-house-wall2",
                                 "mo-house-wall3", "moh2-w1", "moh2-w2", "moh2-w3", "moh2-w4", "moh2-w5", "moh2-w6")}
SLATE = {"mo-house-roof", "moh2-r"}  # roof pictures whose slopes become slate courses


def _short(material_name):
    """'mo-house-l1' for 'data/texture/모로코/mo-house-l1.bmp.001'."""
    name = material_name.split("/")[-1]
    for end in (".001", ".002", ".003", ".004"):
        name = name.removesuffix(end)
    return name.rsplit(".", 1)[0]


class Labels:
    """The public labels: picture id and glow boxes by short picture name."""
    _made = None

    @classmethod
    def get(cls):
        if cls._made is None:
            index = json.loads((LABELS / "index.json").read_text(encoding="utf-8"))
            glow = json.loads((LABELS / "glow.json").read_text(encoding="utf-8"))
            ids = {}
            for entry in index:
                ids.setdefault(_short(entry["name"]), str(entry["id"]))
            cls._made = ids, glow
        return cls._made


def picture_id(short):
    return Labels.get()[0].get(short)


def glow_boxes(short):
    ids, glow = Labels.get()
    return [box for box in glow.get(ids.get(short, ""), []) if box[4] == "window"]


_originals = {}


def original(name):
    """The original model's mesh: the largest one of that name in this file, else from RO_ORIGINAL."""
    if name in _originals:
        return _originals[name]

    def find():
        found = [m for m in bpy.data.meshes if not m.name.startswith("new/")
                 and m.name.split("/")[-1].split(".rsm")[0] == name and len(m.polygons)]
        return max(found, key=lambda m: len(m.polygons)) if found else None
    mesh = find()
    if mesh is None and os.environ.get("RO_ORIGINAL"):
        before = set(bpy.data.objects)
        bpy.ops.import_scene.gltf(filepath=os.environ["RO_ORIGINAL"])
        for obj in set(bpy.data.objects) - before:
            bpy.data.objects.remove(obj)
        mesh = find()
    if mesh is None:
        raise SystemExit(f"{name}: no original mesh; build from the map or set RO_ORIGINAL=<map>_original.glb")
    _originals[name] = mesh
    return mesh


_tones = {}


def plaster_tone(material_):
    """The original picture's render colour: its middle tones, leaving out the dark windows and the light edges."""
    key = material_.name
    if key not in _tones:
        image = next((n.image for n in material_.node_tree.nodes if n.type == "TEX_IMAGE" and n.image), None)
        if image is None:
            _tones[key] = None
        else:
            w, h = image.size
            data = np.empty(w * h * 4, np.float32)
            image.pixels.foreach_get(data)
            rgb = data.reshape(-1, 4)[::7, :3]
            grey = rgb.mean(1)
            low, high = np.percentile(grey, (35, 85))
            _tones[key] = rgb[(grey >= low) & (grey <= high)].mean(0)
    return _tones[key]


_means = {}


def picture_mean(name):
    """The mean colour (linear) of one of our own pictures."""
    if name not in _means:
        path = builder._folder / f"{name}_color.jpg"
        image = bpy.data.images.load(str(path), check_existing=True)
        w, h = image.size
        data = np.empty(w * h * 4, np.float32)
        image.pixels.foreach_get(data)
        _means[name] = data.reshape(-1, 4)[::13, :3].mean(0)
    return _means[name]


def tint_like(photo, material_):
    """The tint that makes the photograph's mean the original's render colour."""
    want = plaster_tone(material_)
    if want is None:
        return 1.0
    have = picture_mean(photo)
    return tuple(float(min(1.6, max(0.5, w / max(h_, 1e-3)))) for w, h_ in zip(want, have))


def kept_picture(short):
    """The material of an original picture, kept as it is: the refined copy named moc_pic<id> (grade_morocc.py),
    with its relief and, where the labels mark windows, its glow map, lit at night as refine.py lights it."""
    number = picture_id(short)
    if not number:
        return "dark"
    name = f"moc_pic{number}"
    if name not in bpy.data.materials:
        made = bpy.data.materials.new(name)
        made.use_nodes = True
        made.use_backface_culling = False  # as refine.py: the old models count on both sides
        nodes, links = made.node_tree.nodes, made.node_tree.links
        shader = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
        shader.inputs["Roughness"].default_value = 0.95

        def picture(kind, color):
            for end in ("png", "jpg"):
                path = builder._folder / f"{name}_{kind}.{end}"
                if path.exists():
                    node = nodes.new("ShaderNodeTexImage")
                    node.image = bpy.data.images.load(str(path), check_existing=True)
                    node.image.colorspace_settings.name = "sRGB" if color else "Non-Color"
                    return node
            return None
        color = picture("color", True)
        links.new(color.outputs["Color"], shader.inputs["Base Color"])
        if color.image.filepath.endswith(".png"):  # a picture with holes (railings, ropes), cut out as refine.py does
            cut = nodes.new("ShaderNodeMath")
            cut.operation = "GREATER_THAN"
            cut.inputs[1].default_value = 0.45
            links.new(color.outputs["Alpha"], cut.inputs[0])
            links.new(cut.outputs[0], shader.inputs["Alpha"])
        relief = picture("normal", False)
        if relief:
            bump = nodes.new("ShaderNodeNormalMap")
            links.new(relief.outputs["Color"], bump.inputs["Color"])
            links.new(bump.outputs["Normal"], shader.inputs["Normal"])
        glow = picture("glow", True)
        if glow:
            links.new(glow.outputs["Color"], shader.inputs["Emission Color"])
            shader.inputs["Emission Strength"].default_value = 1
    return name


class Panel:
    """Faces of one picture lying in one plane."""

    def __init__(self, short, material_, normal):
        self.short, self.material, self.normal = short, material_, normal
        self.triangles = []  # (points, uvs)

    def points(self):
        return [p for t in self.triangles for p in t[0]]

    def uv_to_point(self):
        """A function from the picture's (u, v) to a point on the plane, from the largest triangle."""
        best = max(self.triangles, key=lambda t: ((t[0][1] - t[0][0]).cross(t[0][2] - t[0][0])).length)
        (p0, p1, p2), (a, b, c) = best
        du1, dv1, du2, dv2 = b[0] - a[0], b[1] - a[1], c[0] - a[0], c[1] - a[1]
        det = du1 * dv2 - du2 * dv1
        if abs(det) < 1e-8:
            return None
        e1, e2 = p1 - p0, p2 - p0
        eu = (e1 * dv2 - e2 * dv1) / det
        ev = (e2 * du1 - e1 * du2) / det
        return lambda u, v: p0 + eu * (u - a[0]) + ev * (v - a[1])

    def covers(self, u, v):
        for _, (a, b, c) in self.triangles:
            d = (b[0] - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (b[1] - a[1])
            if abs(d) < 1e-9:
                continue
            s = ((u - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (v - a[1])) / d
            t = ((b[0] - a[0]) * (v - a[1]) - (u - a[0]) * (b[1] - a[1])) / d
            if s >= -0.01 and t >= -0.01 and s + t <= 1.01:
                return True
        return False

    def span_at(self, z):
        """Where the panel's faces cross the height z: [(start, end), ...] as points along the wall, gaps (an arch,
        a doorway) left out."""
        along = Vector((0, 0, 1)).cross(self.normal).normalized()
        pieces = []
        for (p0, p1, p2), _ in self.triangles:
            found = []
            for a, b in ((p0, p1), (p1, p2), (p2, p0)):
                if (a.z - z) * (b.z - z) < 0:
                    found.append(a.lerp(b, (z - a.z) / (b.z - a.z)))
                elif abs(a.z - z) < 1e-4:
                    found.append(a.copy())
            if len(found) >= 2:
                found.sort(key=lambda p: p.dot(along))
                pieces.append((found[0], found[-1]))
        pieces.sort(key=lambda s: s[0].dot(along))
        joined = []
        for a, c in pieces:
            if joined and a.dot(along) <= joined[-1][1].dot(along) + 0.02:
                if c.dot(along) > joined[-1][1].dot(along):
                    joined[-1] = (joined[-1][0], c)
            else:
                joined.append((a, c))
        return joined


def panels(mesh):
    """The original's faces, grouped by picture and plane."""
    groups = collections.OrderedDict()
    uv = mesh.uv_layers[0].data
    for polygon in mesh.polygons:
        material_ = mesh.materials[polygon.material_index]
        short = _short(material_.name)
        n = polygon.normal
        key = (short, round(n.x, 2), round(n.y, 2), round(n.z, 2), round(polygon.center.dot(n), 1))
        panel = groups.setdefault(key, Panel(short, material_, n.copy()))
        points = [mesh.vertices[v].co.copy() for v in polygon.vertices]
        uvs = [tuple(uv[i].uv) for i in polygon.loop_indices]
        for k in range(1, len(points) - 1):
            panel.triangles.append(([points[0], points[k], points[k + 1]], [uvs[0], uvs[k], uvs[k + 1]]))
    return list(groups.values())


def wall_frame(origin, normal):
    """A frame on a wall: x along it (left to right seen from outside), y into it, z up; origin on its face."""
    along = Vector((0, 0, 1)).cross(normal)
    if along.length < 1e-4:
        return None
    along.normalize()
    inward = -Vector((normal.x, normal.y, 0)).normalized()
    up = along.cross(inward)
    m = Matrix.Identity(4)
    for i in range(3):
        m[i][0], m[i][1], m[i][2], m[i][3] = along[i], inward[i], up[i], origin[i]
    return m


def window(b, w, h, stone_tint, deep=0.07):
    """A pane with a stone surround and sill, its lower left corner at the origin of the wall frame."""
    t = max(0.06, min(0.13, 0.1 * min(w, h)))
    b.face("lattice_moc_window", [(0, -0.012, 0), (w, -0.012, 0), (w, -0.012, h), (0, -0.012, h)],
           [(0, 0), (1, 0), (1, 1), (0, 1)])
    saved, b.tint = b.tint, stone_tint
    b.box("moc_sandstone", (-t, -deep, -0.01), (0, 0, h))
    b.box("moc_sandstone", (w, -deep, -0.01), (w + t, 0, h))
    b.box("moc_sandstone", (-t, -deep, h), (w + t, 0, h + t))
    b.box("moc_sandstone", (-t - 0.05, -deep - 0.03, -t * 0.8), (w + t + 0.05, 0, 0))
    b.tint = saved


def door(b, w, h, arch, stone_tint):
    """A planked door in a stone frame, lower left at the origin of the wall frame."""
    t = 0.12
    rise = w / 2 if arch else 0
    leaf = h - rise
    b.face("moc_door", [(0, -0.02, 0), (w, -0.02, 0), (w, -0.02, leaf), (0, -0.02, leaf)],
           [(0, 0), (1, 0), (1, leaf / h), (0, leaf / h)])
    if arch:
        steps = 8
        for k in range(steps):
            a0, a1 = math.pi * k / steps, math.pi * (k + 1) / steps
            p0 = (w / 2 + w / 2 * math.cos(a0), -0.02, leaf + rise * math.sin(a0))
            p1 = (w / 2 + w / 2 * math.cos(a1), -0.02, leaf + rise * math.sin(a1))
            b.face("moc_door", [(w / 2, -0.02, leaf), p0, p1][::-1],
                   [(0.5, leaf / h), (p0[0] / w, p0[2] / h), (p1[0] / w, p1[2] / h)][::-1])
    saved, b.tint = b.tint, stone_tint
    b.box("moc_sandstone", (-t, -0.06, 0), (0, 0, leaf))
    b.box("moc_sandstone", (w, -0.06, 0), (w + t, 0, leaf))
    if arch:
        steps = 8
        for k in range(steps):
            a0, a1 = math.pi * k / steps, math.pi * (k + 1) / steps
            inner = [(w / 2 + w / 2 * math.cos(a), leaf + rise * math.sin(a)) for a in (a0, a1)]
            outer = [(w / 2 + (w / 2 + t) * math.cos(a), leaf + (rise + t) * math.sin(a)) for a in (a0, a1)]
            quad = [inner[0], outer[0], outer[1], inner[1]]
            b.face("moc_sandstone", [(x, -0.06, z) for x, z in quad])
    else:
        b.box("moc_sandstone", (-t - 0.04, -0.07, leaf), (w + t + 0.04, 0, leaf + 0.2))
    b.tint = saved


def remake(b, name, keep=()):
    """The original model again, its walls made solid as the module's docstring says. keep: pictures left flat."""
    mesh = original(name)
    stone = 1.0  # moc_sandstone is graded to the castle's own stone already
    spots = {}  # the windows' light, gathered as refine.lamps_of does: one light for each 4 cells of a wall
    for panel in panels(mesh):
        short, n = panel.short, panel.normal
        upright = abs(n.z) < 0.35
        photo = PHOTO.get(short) if upright else None
        if short in SLATE and n.z > 0.3 and _slate(b, panel):
            continue
        b.tint = tint_like(photo, panel.material) if photo else 1.0
        mat = photo or kept_picture(short)
        for points, uvs in panel.triangles:
            b.face(mat, points, None if photo else uvs)
        b.tint = 1.0
        if not upright or short in keep:
            continue
        to_point = panel.uv_to_point()
        if to_point is None:
            continue
        along = Vector((0, 0, 1)).cross(n).normalized()
        boxes = [(box, "window") for box in glow_boxes(short)] + [(box, "door") for box in DOORS.get(short, [])]
        for (left, top, right, bottom, arch), kind in boxes:
            u0, u1, v0, v1 = left / 100, right / 100, 1 - bottom / 100, 1 - top / 100
            if not panel.covers((u0 + u1) / 2, (v0 + v1) / 2):
                continue
            a, c, t = to_point(u0, v0), to_point(u1, v0), to_point(u0, v1)
            corner = a if a.dot(along) <= c.dot(along) else c
            w, h, z = (c - a).length, abs(t.z - a.z), min(a.z, t.z)
            if w < 0.15 or h < 0.15:
                continue
            if kind == "window":
                at = Vector((corner.x, corner.y, z + h / 2)) + along * (w / 2)
                key = (round(n.x), round(n.y), *(math.floor(k / 4.0) for k in at))
                spot = spots.setdefault(key, [Vector(), Vector(), 0.0])
                spot[0] += at * w * h
                spot[1] += n * w * h
                spot[2] += w * h
            with b.within(wall_frame(Vector((corner.x, corner.y, max(0.0, z) if kind == "door" else z)), n)):
                if kind == "door":
                    door(b, w, h, arch, stone)
                elif photo:
                    window(b, w, h, stone)
                else:  # the drawn window stays, lit at night by the picture's glow map; it gets a stone sill
                    t = max(0.06, min(0.12, 0.1 * w))
                    b.box("moc_sandstone", (-t, -0.1, -0.12), (w + t, 0, 0))
        _ledges(b, panel, to_point, stone)
        if short in PLINTH:
            _plinth(b, panel, PLINTH[short])
    lights = []
    for at, normal, area in sorted(spots.values(), key=lambda s: -s[2])[:24]:
        if area >= 0.12:
            at, normal = at / area, normal.normalized()
            lights.append(" ".join(["window"] + [f"{c:.3f}" for c in (*at, *normal)]))
    _lamps_on_mesh(b, ";".join(lights))


def _lamps_on_mesh(b, text):
    """The windows' lights go with the mesh as ro_lamps; build_town.py hands them to each placement."""
    if not text:
        return
    make = b.mesh

    def mesh(label):
        made = make(label)
        made["ro_lamps"] = text
        return made
    b.mesh = mesh


def _ledges(b, panel, to_point, stone):
    for where, tall, out in LEDGES.get(panel.short, []):
        z = to_point(0.5, 1 - where / 100).z
        if z < 2.6:  # within a person's reach of the street: flat to the wall, so as not to block a cell
            out = min(out, 0.06)
        for a, c in panel.span_at(z):
            length = (c - a).length
            if length < 0.3:
                continue
            saved, b.tint = b.tint, stone
            with b.within(wall_frame(Vector((a.x, a.y, z - tall / 2)), panel.normal)):
                b.box("moc_sandstone", (0, -out, 0), (length, 0, tall))
                b.box("moc_sandstone", (0.02, -out * 0.6, -0.06), (length - 0.02, 0, 0))  # its undercut, in shadow
            b.tint = saved


def _plinth(b, panel, tall):
    for a, c in panel.span_at(0.02):
        length = (c - a).length
        if length < 0.3:
            continue
        saved, b.tint = b.tint, (0.95, 0.88, 0.76)
        with b.within(wall_frame(Vector((a.x, a.y, 0)), panel.normal)):
            b.box("rubble", (0, -0.05, -0.05), (length, 0, tall))
        b.tint = saved


def _slate(b, panel):
    """A roof slope as slate courses; False if its outline is not a simple convex shape."""
    n = panel.normal.normalized()
    points = panel.points()
    side = Vector((0, 0, 1)).cross(n).normalized()
    up = n.cross(side)
    origin = points[0]
    flat = {}
    for p in points:
        key = (round((p - origin).dot(side), 3), round((p - origin).dot(up), 3))
        flat[key] = p
    hull = _hull(list(flat))
    if len(hull) < 3:
        return False
    corners = [flat[k] for k in hull]  # counter-clockwise seen from outside
    low = min(range(len(corners)), key=lambda i: corners[i].z + corners[(i + 1) % len(corners)].z)
    corners = corners[low:] + corners[:low]
    want = plaster_tone(panel.material)
    have = picture_mean("moc_slate")
    # The viewer keeps a tint between 0 and 1, so the slate is already coloured like the old roofs (grade_morocc.py)
    # and the tint only darkens it towards each roof's own tone.
    b.tint = tuple(min(1.0, max(0.6, w / max(h, 1e-3))) for w, h in zip(want, have)) if want is not None else 1.0
    west.tiles(b, "moc_slate", corners, seed=len(points), under="moc_sandstone")
    b.tint = 1.0
    return True


def _hull(points):
    points = sorted(set(points))
    if len(points) < 3:
        return points

    def cross(o, a, c):
        return (a[0] - o[0]) * (c[1] - o[1]) - (a[1] - o[1]) * (c[0] - o[0])
    lower, upper = [], []
    for p in points:
        while len(lower) >= 2 and cross(lower[-2], lower[-1], p) <= 1e-6:
            lower.pop()
        lower.append(p)
    for p in reversed(points):
        while len(upper) >= 2 and cross(upper[-2], upper[-1], p) <= 1e-6:
            upper.pop()
        upper.append(p)
    return lower[:-1] + upper[:-1]
