"""Einbroch's sheds, houses and halls built again on the planes of the original model.

The old models are boxes with everything painted on: plates, windows, doors, stripes. Here every face of the
original stays where it was, but it is made of things: riveted steel plates of a Poly Haven photograph in the
old colours, some rust, battens and rivets on the seams, angle iron on the corners; the roofs of corrugated
sheet with standing seams and a ridge cap. Where the old picture shows a window (labels/glow.json), a framed
window of glass that is lit at night; where it is painted black, an opening; where it is striped yellow, a
band of hazard paint. Nothing stands out of a wall by more than 0.05, so the walk check sees the same walls.

The original model comes from the map being built (the scene holds it), or for a preview from the library that
originals.py writes, named by RO_EIN_LIBRARY.
"""
import functools
import json
import math
import os
import pathlib
import random

import bmesh
import bpy
import numpy as np
from mathutils import Vector

import builder

from .kit import stud

LABELS = pathlib.Path(__file__).resolve().parent.parent / "labels"
UP = Vector((0, 0, 1))
PLATE = (1.6, 2.2)  # cells a wall plate is wide and high
SEAM = 1.9          # cells between the standing seams of a roof
INSET = 0.02        # how far the new surface lies behind the old one (both ways matter: some walls face a hall people walk in)


@functools.cache
def _labels():
    index = json.loads((LABELS / "index.json").read_text(encoding="utf-8"))
    glow = json.loads((LABELS / "glow.json").read_text(encoding="utf-8"))
    ids = {}
    for entry in index:
        ids.setdefault(entry["name"].split("/")[-1].lower(), entry["id"])
    return ids, glow


def short(name):
    return name.split("/")[-1].split(".rsm")[0]


def original(name):
    """The still part of the original model of that name: the mesh of the scene's first placement, else the library's."""
    for obj in bpy.data.objects:
        if obj.type != "MESH" or "ro_motion" in obj or obj.data.name.startswith("new/"):
            continue
        if short(obj.get("ro_source", "")) == name:
            return obj.data
    library = os.environ.get("RO_EIN_LIBRARY")
    if library:
        if name in bpy.data.meshes:
            return bpy.data.meshes[name]
        with bpy.data.libraries.load(library) as (there, here):
            here.meshes = [name]
        return here.meshes[0]
    raise SystemExit(f"{name}: no original in the scene and RO_EIN_LIBRARY is not set")


def _picture_name(material):
    """'st_f03.bmp' of a material named data/texture/.../st_f03.bmp(.001)."""
    if material is None:
        return ""
    name = material.name.split("/")[-1].lower()
    return name[:name.rindex(".bmp") + 4] if ".bmp" in name else (name[:name.rindex(".tga") + 4] if ".tga" in name else name)


def _image(material):
    if material is None or not material.use_nodes:
        return None
    for node in material.node_tree.nodes:
        if node.type == "TEX_IMAGE" and node.image:
            return node.image
    return None


@functools.cache
def _painted(image_name):
    """Boxes (left, bottom, right, top as shares of the picture, v up) of what the picture paints black or striped."""
    image = bpy.data.images.get(image_name)
    if image is None or not image.size[0]:
        return [], []
    w, h = image.size
    pixels = np.empty(w * h * 4, np.float32)
    image.pixels.foreach_get(pixels)
    pixels = pixels.reshape(h, w, 4)[::max(1, h // 128), ::max(1, w // 128), :3]  # about 128 on a side is enough
    rows, cols = pixels.shape[:2]
    light = pixels.mean(2)
    black = light < 0.07
    r, g, b_ = pixels[:, :, 0], pixels[:, :, 1], pixels[:, :, 2]
    yellow = (r > 0.45) & (g > 0.33) & (b_ < 0.3) & (r - b_ > 0.25)
    return _boxes(black, rows, cols, 0.035), _boxes(yellow, rows, cols, 0.01)


@functools.cache
def _colours(image_name):
    """The picture shrunk to 32 by 32, softened, and its mean: what colour each part of the old drawing is."""
    image = bpy.data.images.get(image_name)
    if image is None or not image.size[0]:
        return None, None
    w, h = image.size
    pixels = np.empty(w * h * 4, np.float32)
    image.pixels.foreach_get(pixels)
    pixels = pixels.reshape(h, w, 4)[:, :, :3]
    k = 32
    small = pixels[: h - h % k, : w - w % k].reshape(k, h // k, k, w // k, 3).mean((1, 3)) if h >= k and w >= k else pixels
    return small, small.reshape(-1, 3).mean(0)


def _boxes(mask, rows, cols, least):
    """Bounding boxes of the connected parts of mask that cover at least `least` of the picture and fill most of their box."""
    seen = np.zeros_like(mask)
    out = []
    for y0 in range(rows):
        for x0 in range(cols):
            if not mask[y0, x0] or seen[y0, x0]:
                continue
            stack, cells = [(y0, x0)], []
            seen[y0, x0] = True
            while stack:
                y, x = stack.pop()
                cells.append((y, x))
                for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                    yy, xx = y + dy, x + dx
                    if 0 <= yy < rows and 0 <= xx < cols and mask[yy, xx] and not seen[yy, xx]:
                        seen[yy, xx] = True
                        stack.append((yy, xx))
            if len(cells) < least * rows * cols:
                continue
            ys, xs = [c[0] for c in cells], [c[1] for c in cells]
            box = (min(xs) / cols, min(ys) / rows, (max(xs) + 1) / cols, (max(ys) + 1) / rows)
            if len(cells) >= 0.55 * (max(xs) + 1 - min(xs)) * (max(ys) + 1 - min(ys)):
                out.append(box)
    return out


class Face:
    """One face of the original in its own plane: x along it (level for a wall, along the eave for a roof), y up it."""

    def __init__(self, mesh, polygon):
        self.points = [mesh.vertices[i].co.copy() for i in polygon.vertices]
        self.normal = polygon.normal.copy()
        self.material = mesh.materials[polygon.material_index] if mesh.materials else None
        uv = mesh.uv_layers.active.data if mesh.uv_layers else None
        self.uvs = [Vector(uv[i].uv) for i in polygon.loop_indices] if uv else [Vector((0, 0))] * len(self.points)
        n = self.normal
        side = UP.cross(n)
        self.across = side.normalized() if side.length > 1e-3 else Vector((1, 0, 0))
        self.up = n.cross(self.across).normalized()
        self.origin = self.points[0]
        self.flat = [((p - self.origin).dot(self.across), (p - self.origin).dot(self.up)) for p in self.points]
        self.area = polygon.area

    def at(self, x, y, out=0.0):
        # Everything sits INSET behind the original's plane, so that frames and battens stand no further out than the
        # old flat wall did: the walk check (REACH 0.4 from a cell's middle) sees the same walls.
        return self.origin + self.across * x + self.up * y + self.normal * (out - INSET)

    def uv_frame(self):
        """(o, du, dv): the point of uv (0, 0) and the steps for one picture across and up, in the plane; None if flat."""
        p, t = self.points, self.uvs
        for i in range(1, len(p)):
            for j in range(i + 1, len(p)):
                a, c = t[i] - t[0], t[j] - t[0]
                det = a.x * c.y - a.y * c.x
                if abs(det) > 1e-6:
                    e, f = p[i] - p[0], p[j] - p[0]
                    du = (e * c.y - f * a.y) / det
                    dv = (f * a.x - e * c.x) / det
                    return p[0] - du * t[0].x - dv * t[0].y, du, dv
        return None

    def inside(self, point):
        x, y = (point - self.origin).dot(self.across), (point - self.origin).dot(self.up)
        crossings = 0
        for (ax, ay), (cx, cy) in zip(self.flat, self.flat[1:] + self.flat[:1]):
            if (ay > y) != (cy > y) and x < ax + (y - ay) * (cx - ax) / (cy - ay):
                crossings += 1
        return crossings % 2 == 1

    def uv_at(self, point):
        """The picture's (u, v) at a point of the plane, or None."""
        frame = self.uv_frame()
        if frame is None:
            return None
        o, du, dv = frame
        d = point - o
        a, c, e = du.dot(du), du.dot(dv), dv.dot(dv)
        det = a * e - c * c
        if abs(det) < 1e-9:
            return None
        f, g = du.dot(d), dv.dot(d)
        return ((e * f - c * g) / det, (a * g - c * f) / det)

    def boxes(self, shares):
        """Rectangles (x0, y0, x1, y1) in the plane for boxes given as shares of the picture, on every repeat of it."""
        frame = self.uv_frame()
        if frame is None:
            return []
        o, du, dv = frame
        us, vs = [t.x for t in self.uvs], [t.y for t in self.uvs]
        out = []
        for iu in range(math.floor(min(us)), math.ceil(max(us))):
            for iv in range(math.floor(min(vs)), math.ceil(max(vs))):
                if len(out) > 40:
                    return out
                for left, low, right, high in shares:
                    corners = [o + du * (iu + u) + dv * (iv + v) for u, v in ((left, low), (right, low), (right, high), (left, high))]
                    middle = sum(corners, Vector()) / 4
                    if not self.inside(middle):
                        continue
                    xs = [(c - self.origin).dot(self.across) for c in corners]
                    ys = [(c - self.origin).dot(self.up) for c in corners]
                    box = (min(xs), min(ys), max(xs), max(ys))
                    box = self.clip_box(box)
                    if box and box[2] - box[0] > 0.25 and box[3] - box[1] > 0.25:
                        out.append(box)
        return out

    def clip_box(self, box):
        xs, ys = [p[0] for p in self.flat], [p[1] for p in self.flat]
        box = (max(box[0], min(xs) + 0.1), max(box[1], min(ys) + 0.1), min(box[2], max(xs) - 0.1), min(box[3], max(ys) - 0.1))
        return box if box[2] > box[0] and box[3] > box[1] else None


def clip(poly, axis, value, keep_above):
    """Sutherland-Hodgman: the part of a convex 2D polygon on one side of x = value (axis 0) or y = value (axis 1)."""
    out = []
    for i, p in enumerate(poly):
        q = poly[(i + 1) % len(poly)]
        pin = (p[axis] >= value) if keep_above else (p[axis] <= value)
        qin = (q[axis] >= value) if keep_above else (q[axis] <= value)
        if pin:
            out.append(p)
        if pin != qin:
            t = (value - p[axis]) / (q[axis] - p[axis])
            out.append((p[0] + (q[0] - p[0]) * t, p[1] + (q[1] - p[1]) * t))
    return out


def _cells(flat, step_x, step_y):
    """The polygon cut into a grid of step_x by step_y, the grid fitted to the polygon's size."""
    xs, ys = [p[0] for p in flat], [p[1] for p in flat]
    nx, ny = max(1, round((max(xs) - min(xs)) / step_x)), max(1, round((max(ys) - min(ys)) / step_y))
    lines_x = [min(xs) + (max(xs) - min(xs)) * k / nx for k in range(nx + 1)]
    lines_y = [min(ys) + (max(ys) - min(ys)) * k / ny for k in range(ny + 1)]
    pieces = []
    for i in range(nx):
        for j in range(ny):
            poly = flat
            for axis, value, above in ((0, lines_x[i], True), (0, lines_x[i + 1], False), (1, lines_y[j], True), (1, lines_y[j + 1], False)):
                poly = clip(poly, axis, value, above)
                if len(poly) < 3:
                    break
            if len(poly) >= 3:
                pieces.append(((i, j), poly))
    return pieces, lines_x[1:-1], lines_y[1:-1]


def _segment(flat, axis, value):
    """Where the line x = value (axis 0) or y = value crosses the polygon: (low, high) along the other axis, or None."""
    other = 1 - axis
    hits = []
    for p, q in zip(flat, flat[1:] + flat[:1]):
        if (p[axis] - value) * (q[axis] - value) < 0:
            t = (value - p[axis]) / (q[axis] - p[axis])
            hits.append(p[other] + (q[other] - p[other]) * t)
    return (min(hits), max(hits)) if len(hits) >= 2 else None


def merged(mesh):
    """The original's triangles joined back in pairs into the quads they were cut from (same picture, same mapping)."""
    name = "ein_merged_" + mesh.name
    if name in bpy.data.meshes:
        return bpy.data.meshes[name]
    work = bmesh.new()
    work.from_mesh(mesh)
    bmesh.ops.remove_doubles(work, verts=work.verts, dist=1e-4)
    # Pairs of triangles back into quads only: joining more makes a wall round a doorway into a U, and plates
    # cut from a U close the door (the walk check found that).
    bmesh.ops.join_triangles(work, faces=work.faces, angle_face_threshold=0.01, angle_shape_threshold=math.pi,
                             cmp_uvs=True, cmp_materials=True)
    out = bpy.data.meshes.new(name)
    work.to_mesh(out)
    work.free()
    for material in mesh.materials:
        out.materials.append(material)
    return out


class Reskin:
    def __init__(self, b, name, seed=0, wall="ein_wall", roof="ein_corrugated", rust=0.07, tones=(0.8, 1.12), keep=()):
        self.b, self.rng = b, random.Random(sum(map(ord, name)) * 13 + seed)
        self.wall, self.roof, self.rust, self.tones = wall, roof, rust, tones
        self.keep = keep  # pictures (st_xx.bmp) to show as they are: signs, emblems
        mesh = merged(original(name))
        self.faces = [Face(mesh, p) for p in mesh.polygons if p.area > 1e-4]
        self.mesh = mesh

    def build(self):
        for face in self.faces:
            picture = _picture_name(face.material)
            n = face.normal
            if face.area >= 0.25:  # the inside, seen through doors and open sides
                self.plain_back(face)
            if face.area < 0.25:
                self.plain(face, "ein_iron")
            elif picture in self.keep:
                self.kept(face)
            elif n.z < -0.5:
                self.plain(face, "ein_iron", 0.7)
            elif n.z > 0.3 and n.z < 0.97:
                self.roof_face(face, picture)
            else:
                self.wall_face(face, picture)
        self.corners()

    # --- faces ---------------------------------------------------------------------------------------------------
    def plain(self, face, mat, tone=1.0):
        saved = self.b.tint
        self.b.tint = tone
        self.b.face(mat, face.points)
        self.b.tint = saved

    def plain_back(self, face):
        saved = self.b.tint
        self.b.tint = 0.45
        self.b.face("ein_iron", list(reversed(face.points)))  # on the old plane, behind the plates seen from outside
        self.b.tint = saved

    def kept(self, face):
        """The old picture itself, under its own name in the texture folder (take_pictures.py cuts it whole)."""
        self.b.face("ein_o_" + _picture_name(face.material).split(".")[0], face.points, [tuple(t) for t in face.uvs])

    def wall_face(self, face, picture):
        b, rng = self.b, self.rng
        flat_top = face.normal.z >= 0.97
        pieces, lines_x, lines_y = _cells(face.flat, *(PLATE if not flat_top else (2.4, 2.4)))
        saved = b.tint
        size = builder.MATERIALS[self.wall][0]
        for _, poly in pieces:
            tone = rng.uniform(*self.tones)
            old = self.old_colour(face, poly)
            rusty = old is not None and old[0] > old[2] * 1.25
            mat = "ein_rust" if (rusty or rng.random() < self.rust) and not flat_top else self.wall
            tone *= 0.75 if mat == "ein_rust" and not rusty else 1.0
            colour = (tone,) * 3 if old is None else tuple(tone * k for k in old)
            b.tint = colour if not isinstance(saved, tuple) else tuple(t * k for t, k in zip(saved, colour))
            sink = rng.uniform(0.0, 0.01)
            points = [face.at(x, y, -sink) for x, y in poly]
            world = [((p - face.origin).dot(face.across) / size, (p.z if not flat_top else (p - face.origin).dot(face.up)) / size) for p in points]
            b.face(mat, points, world)
        b.tint = saved
        if flat_top:
            return
        # Battens on the seams, rivets along them.
        for x in lines_x:
            span = _segment(face.flat, 0, x)
            if span:
                self.batten(face, (x, span[0] + 0.05), (x, span[1] - 0.05))
        for y in lines_y:
            span = _segment(face.flat, 1, y)
            if span:
                self.batten(face, (span[0] + 0.05, y), (span[1] - 0.05, y))
        self.features(face, picture)

    def old_colour(self, face, poly):
        """How the old drawing under the middle of this plate differs from the drawing's mean: (r, g, b) factors."""
        image = _image(face.material)
        if image is None:
            return None
        small, mean = _colours(image.name)
        if small is None:
            return None
        x = sum(p[0] for p in poly) / len(poly)
        y = sum(p[1] for p in poly) / len(poly)
        uv = face.uv_at(face.at(x, y))
        if uv is None:
            return None
        k = small.shape[0]
        i, j = int((uv[1] % 1.0) * k) % k, int((uv[0] % 1.0) * small.shape[1]) % small.shape[1]
        colour = small[i, j]  # Blender's pixels run from the bottom row, as v does
        ratio = np.clip(colour / np.maximum(mean, 1e-3), 0.55, 1.6)
        light = float(ratio.mean())
        # Keep most of the light and dark, a little of the hue (rust, old wood), the photograph gives the rest.
        return tuple(float(np.clip(light + 0.6 * (r - light), 0.5, 1.7)) for r in ratio)

    def batten(self, face, a, c, wide=0.09, out=0.03):
        b = self.b
        (ax, ay), (cx, cy) = a, c
        long = math.hypot(cx - ax, cy - ay)
        if long < 0.3:
            return
        dx, dy = (cx - ax) / long, (cy - ay) / long
        sx, sy = -dy * wide / 2, dx * wide / 2
        quad = [face.at(ax + sx, ay + sy, out), face.at(ax - sx, ay - sy, out), face.at(cx - sx, cy - sy, out), face.at(cx + sx, cy + sy, out)]
        lowq = [face.at(ax + sx, ay + sy, -0.01), face.at(ax - sx, ay - sy, -0.01), face.at(cx - sx, cy - sy, -0.01), face.at(cx + sx, cy + sy, -0.01)]
        b.face("ein_iron", quad if self._facing(quad, face.normal) else quad[::-1])
        for i, j in ((0, 3), (1, 2)):
            side = [lowq[i], lowq[j], quad[j], quad[i]]
            b.face("ein_iron", side)
            b.face("ein_iron", side[::-1])
        steps = max(1, round(long / 0.55))
        for k in range(steps + 1):
            t = k / steps
            stud(b, "ein_bolt", face.at(ax + (cx - ax) * t, ay + (cy - ay) * t, out), face.normal, 0.03)

    @staticmethod
    def _facing(points, normal):
        n = (points[1] - points[0]).cross(points[2] - points[0])
        return n.dot(normal) > 0

    def features(self, face, picture):
        ids, glow = _labels()
        pid = ids.get(picture)
        windows = []
        if pid is not None:
            for left, top, right, bottom, kind in glow.get(str(pid), []):
                if kind in ("window", "lamp"):
                    windows.append((left / 100, 1 - bottom / 100, right / 100, 1 - top / 100))
        image = _image(face.material)
        black, yellow = _painted(image.name) if image else ([], [])
        for box in face.boxes(yellow):
            self.hazard(face, box)
        for box in face.boxes(black):
            self.opening(face, box)
        for box in face.boxes(windows):
            self.window(face, box)

    def window(self, face, box, frame=0.08):
        """A window on the plates: glass in a steel frame and a sill, no more than 0.05 out of the wall."""
        b = self.b
        x0, y0, x1, y1 = box
        w, h = x1 - x0, y1 - y0
        wide = w > 1.6 * h and w > 2.2
        glass = "lattice_ein_wide" if wide or w * h > 6 else "lattice_ein_window"
        z = 0.012
        b.face(glass, [face.at(x0, y0, z), face.at(x1, y0, z), face.at(x1, y1, z), face.at(x0, y1, z)], [(0, 0), (1, 0), (1, 1), (0, 1)])
        for a, c, e, f in ((x0 - frame, x0, y0 - frame, y1 + frame), (x1, x1 + frame, y0 - frame, y1 + frame),
                           (x0, x1, y1, y1 + frame), (x0, x1, y0 - frame, y0)):
            self.slab(face, a, c, e, f, -0.01, 0.045, "ein_iron")
        if not wide and h > 1.2:  # a middle bar
            self.slab(face, (x0 + x1) / 2 - 0.03, (x0 + x1) / 2 + 0.03, y0, y1, 0.0, 0.03, "ein_iron")
        self.slab(face, x0 - frame * 1.5, x1 + frame * 1.5, y0 - frame - 0.07, y0 - frame, -0.01, 0.05, "ein_iron")

    def opening(self, face, box):
        """What the old picture paints black: a dark doorway or hole in a steel frame."""
        x0, y0, x1, y1 = box
        self.b.face("ein_dark", [face.at(x0, y0, 0.01), face.at(x1, y0, 0.01), face.at(x1, y1, 0.01), face.at(x0, y1, 0.01)])
        f = 0.12
        for a, c, e, g in ((x0 - f, x0, y0, y1 + f), (x1, x1 + f, y0, y1 + f), (x0, x1, y1, y1 + f)):
            self.slab(face, a, c, e, g, -0.01, 0.045, "ein_iron")

    def hazard(self, face, box):
        x0, y0, x1, y1 = box
        size = builder.MATERIALS["ein_hazard"][0]
        self.b.face("ein_hazard", [face.at(x0, y0, 0.012), face.at(x1, y0, 0.012), face.at(x1, y1, 0.012), face.at(x0, y1, 0.012)],
                    [(x0 / size, y0 / size), (x1 / size, y0 / size), (x1 / size, y1 / size), (x0 / size, y1 / size)])

    def slab(self, face, x0, x1, y0, y1, back, front, mat):
        """A box on the face from back to front along its normal."""
        b = self.b
        c = [face.at(x, y, z) for z in (back, front) for x, y in ((x0, y0), (x1, y0), (x1, y1), (x0, y1))]
        for quad in ((4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)):
            points = [c[i] for i in quad]
            middle = sum(points, Vector()) / 4
            centre = sum(c, Vector()) / 8
            n = (points[1] - points[0]).cross(points[2] - points[0])
            b.face(mat, points if n.dot(middle - centre) >= 0 else points[::-1])

    def roof_face(self, face, picture):
        """Corrugated sheet, its ribs running down the slope, standing seams, skylights where the old roof had them."""
        b, rng = self.b, self.rng
        size = builder.MATERIALS[self.roof][0]
        pieces, lines_x, _ = _cells(face.flat, SEAM, 100.0)
        saved = b.tint
        for _, poly in pieces:
            tone = rng.uniform(0.82, 1.1)
            old = self.old_colour(face, poly)
            rusty = old is not None and old[0] > old[2] * 1.25
            b.tint = (tone,) * 3 if old is None else tuple(tone * k for k in old)
            mat = "ein_rust" if rusty or rng.random() < self.rust * 0.5 else self.roof
            points = [face.at(x, y) for x, y in poly]
            b.face(mat, points, [(x / size, y / size) for x, y in poly])
        b.tint = saved
        for x in lines_x:
            span = _segment(face.flat, 0, x)
            if span:
                self.batten(face, (x, span[0]), (x, span[1]), 0.1, 0.07)
        ids, glow = _labels()
        pid = ids.get(picture)
        lights = [(l / 100, 1 - bt / 100, r / 100, 1 - t / 100) for l, t, r, bt, kind in glow.get(str(pid), []) if kind == "window"] if pid is not None else []
        for x0, y0, x1, y1 in face.boxes(lights):
            b.face("lattice_ein_wide", [face.at(x0, y0, 0.04), face.at(x1, y0, 0.04), face.at(x1, y1, 0.04), face.at(x0, y1, 0.04)],
                   [(0, 0), (x1 - x0, 0), (x1 - x0, (y1 - y0) / 1.5), (0, (y1 - y0) / 1.5)])
            for a, c, e, f in ((x0 - 0.08, x0, y0 - 0.08, y1 + 0.08), (x1, x1 + 0.08, y0 - 0.08, y1 + 0.08),
                               (x0, x1, y1, y1 + 0.08), (x0, x1, y0 - 0.08, y0)):
                self.slab(face, a, c, e, f, 0.0, 0.09, "ein_iron")

    def corners(self):
        """Angle iron along the edges where two faces of the original meet at a corner, and a cap on the ridges."""
        mesh, b = self.mesh, self.b
        faces_of = {}
        for p in mesh.polygons:
            for k in p.edge_keys:
                faces_of.setdefault(k, []).append(p)
        for (i, j), polys in faces_of.items():
            if len(polys) != 2:
                continue
            n0, n1 = polys[0].normal, polys[1].normal
            if n0.dot(n1) > 0.85:
                continue
            a, c = mesh.vertices[i].co, mesh.vertices[j].co
            if (c - a).length < 0.6:
                continue
            outward = (n0 + n1).normalized()
            ridge = n0.z > 0.3 and n1.z > 0.3
            upright = abs(n0.z) < 0.3 and abs(n1.z) < 0.3 and abs((c - a).normalized().z) > 0.9
            if not (ridge or upright):
                continue  # eaves and ledges would hang out over the street
            wide = 0.2 if ridge else 0.13
            self._angle(a, c, outward, wide, "ein_iron")

    def _angle(self, a, c, outward, wide, mat):
        """A bar of square section on an edge, its middle a little inside so that it stands out only `wide`/3."""
        b = self.b
        a, c = Vector(a), Vector(c)
        along = (c - a).normalized()
        side = along.cross(outward).normalized()
        out = outward.normalized()
        middle = out * (-wide * 0.5 - 0.01)  # its outer face on the old corner, not beyond
        ring = [middle + side * s * wide / 2 + out * t * wide / 2 for s, t in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        for k in range(4):
            q = [a + ring[k], a + ring[(k + 1) % 4], c + ring[(k + 1) % 4], c + ring[k]]
            centre = (a + c) / 2 + middle
            n = (q[1] - q[0]).cross(q[2] - q[0])
            b.face(mat, q if n.dot(sum(q, Vector()) / 4 - centre) >= 0 else q[::-1])


def reskin(b, name=None, **options):
    Reskin(b, name or b.model, **options).build()
