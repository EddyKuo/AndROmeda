"""Make a model of today out of any of the game's own.

Used by build_town.py for every model that has no hand-made one. The shape and the drawing stay; what the old
format could not hold is added:
  - what was meant round gets round: the original's own smooth edges say what, and triangles there are split and bent
  - corners get darker (builder.darken_corners), for which long faces are cut into shorter ones
  - trees get more leaves, and leaves are lit as one crown and not card by card
  - windows and lamps become lights (the ro_lamps property, read by ro_city/src/city.cpp)
Pictures come from refine_pictures.py.
"""
import collections
import json
import math
import re
import pathlib

import bpy
import numpy as np
from mathutils import Matrix, Vector

import builder

ROUGH = {"metal": 0.55, "glass": 0.15, "crystal": 0.2, "ice": 0.25, "water": 0.1, "roof": 0.85, "wood": 0.85, "leaf": 0.8, "flower": 0.8,
         "paving": 0.8, "snow": 0.9}
LEAVES = ("leaf", "flower")


class Pictures:
    """The refined pictures by the original's path, and Blender materials of them."""

    def __init__(self, folder, refined):
        folder = pathlib.Path(folder)
        read = lambda name: json.loads((folder / f"{name}.json").read_text(encoding="utf-8"))
        marks, self.glow = read("marks"), read("glow")
        self.ids = {e["name"]: str(e["id"]) for e in read("index")}
        self.kinds = {name: marks[i]["k"] for name, i in self.ids.items()}
        self.refined, self.made = pathlib.Path(refined), {}

    def kind(self, name):
        return self.kinds.get(name, "black")

    def boxes(self, name):
        return self.glow.get(self.ids.get(name), [])

    def path(self, name, what):
        for end in ("png", "jpg"):
            path = self.refined / f"{self.ids[name]}_{what}.{end}"
            if path.exists():
                return path
        return None

    def material(self, name):
        if name in self.made:
            return self.made[name]
        number, kind = self.ids.get(name), self.kind(name)
        made = bpy.data.materials.new(f"{number or 'none'}:{kind}")
        self.made[name] = made
        made.use_nodes = True
        made.use_backface_culling = False
        nodes, links = made.node_tree.nodes, made.node_tree.links
        shader = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
        shader.inputs["Roughness"].default_value = ROUGH.get(kind, 0.95)
        shader.inputs["Metallic"].default_value = 0.35 if kind == "metal" else 0
        if number is None:
            shader.inputs["Base Color"].default_value = (0.02, 0.02, 0.02, 1)
            return made

        def picture(what, color):
            path = self.path(name, what)
            if path is None:
                return None
            node = nodes.new("ShaderNodeTexImage")
            node.image = bpy.data.images.load(str(path), check_existing=True)
            node.image.colorspace_settings.name = "sRGB" if color else "Non-Color"
            return node
        color = picture("color", True)
        links.new(color.outputs["Color"], shader.inputs["Base Color"])
        if color.image.filepath.endswith(".png"):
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
        return made

    def cut_out(self, name):
        path = self.path(name, "color") if name in self.ids else None
        return path is not None and path.suffix == ".png"


class Shape:
    """Triangles with joined corners; pictures' places belong to each triangle's own corners."""

    def __init__(self, meshes):
        self.points, self.faces, self.uvs, self.materials, self.given = [], [], [], [], []
        self.smooth, self._spots, self._seen = {}, {}, set()
        for mesh in meshes:
            self._take(mesh)

    def _take(self, mesh):
        mesh.calc_loop_triangles()
        uvs = mesh.uv_layers[0].data if mesh.uv_layers else None
        normals, spots, seen = mesh.corner_normals, self._spots, self._seen
        names = [m.name if m else "none" for m in mesh.materials]

        def join(p):
            # Corners a hair apart are one, even across the border of two squares of the grid.
            key = tuple(int(math.floor(c / 0.01)) for c in p)
            for dx in (0, -1, 1):
                for dy in (0, -1, 1):
                    for dz in (0, -1, 1):
                        i = spots.get((key[0] + dx, key[1] + dy, key[2] + dz))
                        if i is not None and (self.points[i] - p).length < 0.004:
                            return i
            spots[key] = len(self.points)
            self.points.append(p.copy())
            return spots[key]
        for t in mesh.loop_triangles:
            at = [join(mesh.vertices[v].co) for v in t.vertices]
            if len(set(at)) < 3:
                continue
            a, b, c = (self.points[i] for i in at)
            if (b - a).cross(c - a).length < 1e-6:
                continue
            uv = [tuple(uvs[i].uv) if uvs else (0, 0) for i in t.loops]
            name = names[t.material_index] if names else "none"
            same = (tuple(sorted(at)), name, tuple(sorted((round(u, 3), round(v, 3)) for u, v in uv)))
            if same in seen:  # the back of a sheet, drawn anyway
                continue
            seen.add(same)
            self.faces.append(at)
            self.uvs.append(uv)
            self.materials.append(name)
            self.given.append([Vector(normals[i].vector) for i in t.loops])

    def flat_normals(self):
        out = []
        for a, b, c in self.faces:
            n = (self.points[b] - self.points[a]).cross(self.points[c] - self.points[a])
            out.append(n)
        return out

    def edges(self):
        found = collections.defaultdict(list)
        for f, face in enumerate(self.faces):
            for k in range(3):
                a, b = face[k], face[(k + 1) % 3]
                found[(a, b) if a < b else (b, a)].append(f)
        return found

    def judge(self, never=()):
        """Which edges are meant round: slight bends, and greater ones the original shades as round."""
        big = self.flat_normals()
        unit = [n.normalized() for n in big]
        for edge, faces in self.edges().items():
            if len(faces) != 2:
                self.smooth[edge] = False
                continue
            f, g = faces
            k, m = self.faces[f].index(edge[0]), self.faces[g].index(edge[0])
            same_way = (self.faces[f][(k + 1) % 3] == edge[1]) != (self.faces[g][(m + 1) % 3] == edge[1])
            bend = math.degrees(unit[f].angle(unit[g], 0))
            given = all(self.given[f][self.faces[f].index(v)].dot(self.given[g][self.faces[g].index(v)]) > 0.97 for v in edge)
            sharp = self.materials[f] in never or self.materials[g] in never
            self.smooth[edge] = same_way and not sharp and (bend < 22 or given and bend < 62)

    def corner_normals(self):
        """A normal for each corner, shared by the faces joined there over smooth edges, and those groups."""
        big = self.flat_normals()
        around = collections.defaultdict(list)
        for f, face in enumerate(self.faces):
            for k, v in enumerate(face):
                around[v].append((f, k))
        normals, groups = [[None] * 3 for _ in self.faces], {}
        for v, corners in around.items():
            owner = {f: f for f, _ in corners}

            def root(i):
                while owner[i] != i:
                    i = owner[i]
                return i
            by_end = collections.defaultdict(list)
            for f, k in corners:
                for other in (self.faces[f][(k + 1) % 3], self.faces[f][(k + 2) % 3]):
                    by_end[other].append(f)
            for other, faces in by_end.items():
                if len(faces) == 2 and self.smooth.get((v, other) if v < other else (other, v)):
                    a, b = root(faces[0]), root(faces[1])
                    owner[a] = b
            total = collections.defaultdict(Vector)
            for f, k in corners:
                a, b = (self.points[self.faces[f][(k + i) % 3]] - self.points[v] for i in (1, 2))
                total[root(f)] += big[f].normalized() * a.angle(b, 0)
            for f, k in corners:
                n = total[root(f)]
                normals[f][k] = n.normalized() if n.length > 1e-6 else big[f].normalized()
            groups[v] = {f: root(f) for f, _ in corners}
        return normals, groups, big

    def split(self, middles):
        """Cuts every edge in middles {edge: new point}; the faces follow."""
        new = {}
        for edge, p in middles.items():
            new[edge] = len(self.points)
            self.points.append(p)
            for v in edge:
                self.smooth[(v, new[edge])] = self.smooth.get(edge, False)
        faces, uvs, materials = [], [], []

        def add(f, at, uv):
            faces.append(at)
            uvs.append(uv)
            materials.append(self.materials[f])
        for f, face in enumerate(self.faces):
            uv = self.uvs[f]
            mids = [new.get(tuple(sorted((face[k], face[(k + 1) % 3])))) for k in range(3)]
            count = sum(m is not None for m in mids)
            half = [tuple((uv[k][i] + uv[(k + 1) % 3][i]) / 2 for i in (0, 1)) for k in range(3)]
            if count == 0:
                add(f, face, uv)
            elif count == 3:
                for k in range(3):
                    add(f, [face[k], mids[k], mids[k - 1]], [uv[k], half[k], half[k - 1]])
                    self.smooth[tuple(sorted((mids[k], mids[k - 1])))] = True
                add(f, mids, half)
            else:
                k = next(i for i in range(3) if mids[i] is not None and (count == 1 or mids[(i + 1) % 3] is not None))
                a, b, c = (face[(k + i) % 3] for i in range(3))
                ua, ub, uc = (uv[(k + i) % 3] for i in range(3))
                m, um = mids[k], half[k]
                if count == 1:
                    add(f, [a, m, c], [ua, um, uc])
                    add(f, [m, b, c], [um, ub, uc])
                    self.smooth[tuple(sorted((m, c)))] = True
                else:
                    n, un = mids[(k + 1) % 3], half[(k + 1) % 3]
                    add(f, [m, b, n], [um, ub, un])
                    add(f, [a, m, n], [ua, um, un])
                    add(f, [a, n, c], [ua, un, uc])
                    self.smooth[tuple(sorted((m, n)))] = self.smooth[tuple(sorted((a, n)))] = True
        self.faces, self.uvs, self.materials = faces, uvs, materials

    def round(self, least):
        """Splits the edges that lie on something round and moves their middles out onto it."""
        normals, groups, big = self.corner_normals()
        edges = self.edges()
        unit = [n.normalized() for n in big]
        creases = collections.defaultdict(list)
        for edge, faces in edges.items():
            if not self.smooth.get(edge):
                for v in edge:
                    creases[v].append((edge, faces))
        along = {}  # the way a crease runs through a corner, where it goes on round something
        for v, found in creases.items():
            if len(found) != 2:
                continue
            (e1, f1), (e2, f2) = found
            p, q = (self.points[e[0] if e[1] == v else e[1]] for e in (e1, e2))
            d1, d2 = (self.points[v] - p).normalized(), (q - self.points[v]).normalized()
            if not 0.64 < d1.dot(d2) < 0.9995:
                continue
            # Round things are cut into like pieces; a long wall with a small bevel at its end is not round.
            l1, l2 = (self.points[v] - p).length, (q - self.points[v]).length
            if max(l1, l2) > 2.5 * min(l1, l2):
                continue
            group = groups[v]
            shared = {group[f] for f in f1} & {group[f] for f in f2}
            if any(normals[f][self.faces[f].index(v)].dot(unit[f]) < 0.9985 for f in group if group[f] in shared):
                way = (d1 + d2).normalized()
                along[(v, e1)], along[(v, e2)] = way, way
        middles = {}
        for edge, faces in edges.items():
            a, b = (self.points[v] for v in edge)
            length = (b - a).length
            if length < 0.12:
                continue
            if self.smooth.get(edge):
                f = faces[0]
                na, nb = (normals[f][self.faces[f].index(v)] for v in edge)
                if na.dot(nb) < 0.2:
                    continue
                bow = -((b - a).dot(na) * na + (a - b).dot(nb) * nb) / 8
            else:
                way = (b - a) / length
                ta, tb = along.get((edge[0], edge), way), along.get((edge[1], edge), way)
                ta, tb = (t if t.dot(way) > 0 else -t for t in (ta, tb))
                bow = (ta - tb) * length / 8
            # Over 0.15 of a cell it is a flat wall with averaged normals, not a round one, and would stand in the street.
            if least < bow.length < min(0.2 * length, 0.15):
                middles[edge] = (a + b) / 2 + bow
        if middles:
            self.split(middles)
        return len(middles)

    def shorten(self, longest):
        for _ in range(5):
            middles = {e: (self.points[e[0]] + self.points[e[1]]) / 2 for e in self.edges()
                       if (self.points[e[0]] - self.points[e[1]]).length > longest}
            if not middles:
                return
            self.split(middles)


# Street lamps, lanterns, braziers and torches by name; not poles that carry another model's lantern, traffic lights or stumps.
LAMP_NAME = re.compile("가로등|[_-]등(?!기둥|대|걸)|꽃등|둥근등|화로|횃불|촛대|streetlamp|torch|campfire")


def is_lamp(source):
    return bool(LAMP_NAME.search(source.split("/")[-1]))


def top_lamp(points):
    """One light at the head of a lamp whose pictures show none."""
    low, high = min(p.z for p in points), max(p.z for p in points)
    head = [p for p in points if p.z >= high - 0.2 * (high - low)]
    x, y = (sum(p[i] for p in head) / len(head) for i in (0, 1))
    return f"fire {x:.3f} {y:.3f} {high - 0.08 * (high - low):.3f}"


def lamps_of(shape, pictures, lamp=False):
    """Where the model's windows and lamps are, as the ro_lamps property. What glows by magic lights its place only on a lamp."""
    spots = {}
    for f, face in enumerate(shape.faces):
        boxes = pictures.boxes(shape.materials[f])
        if not boxes:
            continue
        p = [shape.points[i] for i in face]
        normal = (p[1] - p[0]).cross(p[2] - p[0])
        area, uv = normal.length / 2, shape.uvs[f]
        normal.normalize()
        whole = (uv[1][0] - uv[0][0]) * (uv[2][1] - uv[0][1]) - (uv[2][0] - uv[0][0]) * (uv[1][1] - uv[0][1])
        if abs(whole) < 1e-9:
            continue
        low = [math.floor(min(c[i] for c in uv)) for i in (0, 1)]
        high = [math.floor(max(c[i] for c in uv) - 1e-6) for i in (0, 1)]
        for x0, y0, x1, y1, kind in boxes:
            if kind == "magic" and not lamp:
                continue
            for du in range(low[0], min(high[0], low[0] + 12) + 1):
                for dv in range(low[1], min(high[1], low[1] + 12) + 1):
                    rim = (du + min(x0, x1) / 100, du + max(x0, x1) / 100, dv + 1 - max(y0, y1) / 100, dv + 1 - min(y0, y1) / 100)
                    piece = clip(uv, rim)
                    if len(piece) < 3:
                        continue
                    part = abs(sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(piece, piece[1:] + piece[:1]))) / abs(whole)
                    u, v = (sum(c[i] for c in piece) / len(piece) for i in (0, 1))
                    s = ((u - uv[0][0]) * (uv[2][1] - uv[0][1]) - (uv[2][0] - uv[0][0]) * (v - uv[0][1])) / whole
                    t = ((uv[1][0] - uv[0][0]) * (v - uv[0][1]) - (u - uv[0][0]) * (uv[1][1] - uv[0][1])) / whole
                    at = p[0] + (p[1] - p[0]) * s + (p[2] - p[0]) * t
                    size = 4.0 if kind == "window" else 1.6
                    way = (round(normal.x), round(normal.y)) if kind == "window" else 0
                    key = (kind == "window", way, *(math.floor(c / size) for c in at))
                    spot = spots.setdefault(key, [Vector(), Vector(), 0.0])
                    spot[0] += at * area * part
                    spot[1] += normal * area * part
                    spot[2] += area * part
    out = []
    for (window, *_), (at, normal, area) in sorted(spots.items(), key=lambda s: -s[1][2]):
        if area < (0.12 if window else 0.004) or window and abs(normal.z) > 0.8 * normal.length:
            continue
        at = at / area
        # One lamp post carries one light: flames of the same model up to 10 apart are one fire, or a street of them burns orange.
        if not window and any(k == "fire" and (q - at).length < 10 for k, q, _ in out):
            continue
        out.append(("window" if window else "fire", at, normal.normalized() if normal.length > 1e-6 else Vector((0, -1, 0))))
    return ";".join(" ".join([k] + [f"{c:.3f}" for c in (*at, *(n if k == "window" else ()))]) for k, at, n in out[:24])


def clip(polygon, rim):
    """What of the polygon lies in the box (u0, u1, v0, v1)."""
    points = [tuple(p) for p in polygon]
    for axis, limit, way in ((0, rim[0], 1), (0, rim[1], -1), (1, rim[2], 1), (1, rim[3], -1)):
        out = []
        for a, b in zip(points, points[1:] + points[:1]):
            da, db = (a[axis] - limit) * way, (b[axis] - limit) * way
            if da >= 0:
                out.append(a)
            if (da >= 0) != (db >= 0):
                t = da / (da - db)
                out.append((a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t))
        points = out
        if not points:
            break
    return points


def crowns(shape, leaves):
    """The leaf faces in clumps round one middle: [(faces, middle, size)]."""
    owner = {}

    def root(i):
        while owner[i] != i:
            owner[i] = owner[owner[i]]
            i = owner[i]
        return i
    for f in leaves:
        for v in shape.faces[f]:
            owner.setdefault(v, v)
        a = root(shape.faces[f][0])
        for v in shape.faces[f][1:]:
            owner[root(v)] = a
    parts = collections.defaultdict(list)
    for f in leaves:
        parts[root(shape.faces[f][0])].append(f)
    clumps = []
    for faces in sorted(parts.values(), key=len, reverse=True):
        points = [shape.points[v] for f in faces for v in shape.faces[f]]
        low, high = (Vector([pick(p[i] for p in points) for i in range(3)]) for pick in (min, max))
        for clump in clumps:
            a, b = (low + high) / 2, (clump[1] + clump[2]) / 2
            if (a - b).length < 0.3 * max((clump[2] - clump[1]).length, (high - low).length):
                clump[0].extend(faces)
                clump[1] = Vector(map(min, clump[1], low))
                clump[2] = Vector(map(max, clump[2], high))
                break
        else:
            clumps.append([list(faces), low, high])
    return [(faces, (low + high) / 2, high - low) for faces, low, high in clumps]


def is_plant(meshes, pictures, source):
    """Mostly cut-out leaves, and not ones that people walk on."""
    leaf = total = 0.0
    for mesh in meshes:
        leafy = [m is not None and pictures.kind(m.name) in LEAVES and pictures.cut_out(m.name) for m in mesh.materials]
        for p in mesh.polygons:
            total += p.area
            if leafy and leafy[p.material_index]:
                leaf += p.area
    snow = "snow" in source.split("/")[-1]  # snow heaps share a picture with lichen but lie on the ground
    return leaf > 0.5 * total and not snow


def refine(meshes, name, pictures, plant=False, still=True, lamp=False):
    """The new mesh and its lights; None when nothing can be seen of it."""
    shape = Shape(meshes)
    if not shape.faces:
        return None, ""
    leafy = [pictures.kind(m) in LEAVES and pictures.cut_out(m) for m in shape.materials]
    lamps = lamps_of(shape, pictures, lamp) if lamp or still and not plant else ""
    if plant and len(shape.faces) < 3000:
        leaves = [f for f, leaf in enumerate(leafy) if leaf]
        for faces, middle, size in crowns(shape, leaves):
            if size.z < 0.3 or min(size.x, size.y) < 0.45 * max(size.x, size.y):
                continue
            # Crossed pictures of a whole tree take two more; a crown of single fronds one between them.
            for k, angle in enumerate((45, 70) if len(faces) <= 12 else (27,)):
                turn = Matrix.Translation(middle) @ Matrix.Rotation(math.radians(angle), 4, "Z") @ Matrix.Scale(0.95 - 0.07 * k if len(faces) <= 12 else 0.82, 4)
                turn = turn @ Matrix.Translation(-middle)
                moved = {}
                for f in faces:
                    for v in shape.faces[f]:
                        if v not in moved:
                            moved[v] = len(shape.points)
                            shape.points.append(turn @ shape.points[v])
                    shape.faces.append([moved[v] for v in shape.faces[f]])
                    shape.uvs.append(shape.uvs[f])
                    shape.materials.append(shape.materials[f])
                    shape.given.append([turn.to_3x3() @ n for n in shape.given[f]])
    shape.judge(never={m for m in set(shape.materials) if pictures.kind(m) in ("crystal",)})
    many = len(shape.faces)
    if many < 12000:
        if shape.round(0.012) and len(shape.faces) < 20000:
            shape.round(0.012)
    if not plant:
        size = max(max(p[i] for p in shape.points) - min(p[i] for p in shape.points) for i in range(3))
        shape.shorten(max(1.0, size / 16))
    normals, _, _ = shape.corner_normals()

    made = bpy.data.meshes.new(name)
    made.from_pydata([p[:] for p in shape.points], [], shape.faces)
    slots = {}
    for m in shape.materials:
        if m not in slots:
            slots[m] = len(slots)
            made.materials.append(pictures.material(m))
    made.polygons.foreach_set("material_index", [slots[m] for m in shape.materials])
    made.polygons.foreach_set("use_smooth", [True] * len(shape.faces))
    made.uv_layers.new(name="UVMap").data.foreach_set("uv", [c for uv in shape.uvs for corner in uv for c in corner])
    made.color_attributes.new("Color", "BYTE_COLOR", "CORNER")
    colors = np.ones(len(made.loops) * 4, np.float32)
    if plant:
        leaves = [f for f, m in enumerate(shape.materials) if pictures.kind(m) in LEAVES and pictures.cut_out(m)]
        for faces, middle, size in crowns(shape, leaves):
            root = middle - Vector((0, 0, 0.35 * size.z))
            reach = max(size.length / 2, 0.1)
            for f in faces:
                for k, v in enumerate(shape.faces[f]):
                    out = shape.points[v] - root
                    normals[f][k] = (out.normalized() * 0.6 + Vector((0, 0, 0.3)) + normals[f][k] * (0.5 if normals[f][k].z > 0 else -0.5 if normals[f][k].z < -0.2 else 0.1)).normalized()
                    deep = min((shape.points[v] - middle).length / reach, 1)
                    low = (shape.points[v].z - (middle.z - size.z / 2)) / max(size.z, 0.1)
                    colors[(f * 3 + k) * 4 + 3] = 0.6 + 0.25 * deep + 0.15 * low
    made.color_attributes[0].data.foreach_set("color", colors)
    made.normals_split_custom_set([n[:] for face in normals for n in face])
    if not plant:
        solid = [not pictures.cut_out(m) for m in slots]
        builder.darken_corners(made, rays=16, blocks=lambda p: solid[p.material_index])
    return made, lamps
