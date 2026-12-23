"""Parts for Aldebaran: pale ashlar, sage trim, fish-scale slate roofs with ribs, hexagonal towers.

Units and directions are builder.py's: walk cells, z up, fronts to the south. The pictures come from
grade_aldebaran.py (ald_*); the windows, carved stone and roof courses from prontera/kit.py.
"""
import collections
import math
import random

from mathutils import Vector

import builder
from prontera import kit as west

from . import PICTURES

builder.MATERIALS.update({
    "ald_stone": (5, 1), "ald_trim": (3, 1), "ald_marble": (3, 0.8), "ald_flags": (5, 1), "ald_planks": (2.5, 0.9),
    "ald_slate": (2, 0.7),
})
builder.PLAIN.update({
    "ald_iron": ((0.035, 0.045, 0.055), 0.45, 0.6), "ald_verdigris": ((0.16, 0.27, 0.27), 0.55, 0.35),
    "ald_cloth_blue": ((0.20, 0.33, 0.52), 1, 0), "ald_cloth_cream": ((0.66, 0.60, 0.48), 1, 0),
})
# 16 courses of scales, the picture 16 courses wide with 16 scales across (grade_aldebaran.py).
west.ROOF_ATLAS["ald_slate"] = (16, 16.0, 16)
builder.BEVEL.update({"ald_stone": 0.05, "ald_trim": 0.04, "ald_marble": 0.04, "ald_flags": 0.04})
builder.RELIEF.update({"ald_stone": 0.8})
# Rain and dirt at the foot of walls: stone and trim (builder.GRIME, off for other towns).
builder.GRIME.update({"ald_stone": 0.35, "ald_trim": 0.3})

COURSE = 0.56  # cells one course of scales rises along the slope (the old pictures show about eight on a wall's roof)

# Signs and carved panels cut from the original pictures (take_pictures.py): what they show stays the game's.
PICTURES.update({
    "board_ald_gate": ("alde_entrance05", 0.38, 0.0, 1.0, 0.2, 0, 1),
})
builder.MATERIALS["board_ald_gate"] = (1, 0.8)


def slope(b, corners, seed=1, under="ald_trim"):
    """Fish-scale slates over one flat slope; corners as prontera/kit.py's tiles() wants them (the eave first)."""
    west.tiles(b, "ald_slate", corners, course=COURSE, seed=seed, under=under)


def rib(b, a, c, width=0.24, high=0.18):
    """A sage stone rib over a hip or a ridge, from a to c."""
    a, c = Vector(a), Vector(c)
    b.beam("ald_trim", a + Vector((0, 0, high * 0.35)), c + Vector((0, 0, high * 0.35)), width, high)


def prism(b, mat, outline, z0, z1, cap=False):
    """Upright walls round a polygon (x, y), counter-clockwise from above; the picture runs round without a break."""
    size = builder.MATERIALS.get(mat, (1, 1))[0]
    run = 0.0
    for (ax, ay), (cx, cy) in zip(outline, outline[1:] + outline[:1]):
        long = math.hypot(cx - ax, cy - ay)
        b.face(mat, [(ax, ay, z0), (cx, cy, z0), (cx, cy, z1), (ax, ay, z1)],
               [(run / size, z0 / size), ((run + long) / size, z0 / size), ((run + long) / size, z1 / size), (run / size, z1 / size)])
        run += long
    if cap:
        b.face(mat, [(x, y, z1) for x, y in outline])


def grown(outline, by):
    """The polygon moved out by `by` cells, side by side (convex)."""
    n = len(outline)
    out = []
    for i in range(n):
        p, a, c = Vector(outline[i]), Vector(outline[i - 1]), Vector(outline[(i + 1) % n])
        e0, e1 = (p - a).normalized(), (c - p).normalized()
        n0, n1 = Vector((e0.y, -e0.x)), Vector((e1.y, -e1.x))
        mid = (n0 + n1).normalized()
        out.append(tuple(p + mid * by / max(0.3, mid.dot(n0))))
    return out


def ring_band(b, outline, z, high, out=0.12, mat="ald_trim"):
    """A moulding round a polygonal body: a band standing out `out`, `high` tall, from z."""
    prism(b, mat, grown(outline, out), z, z + high, cap=True)
    bottom = grown(outline, out)
    b.face(mat, [(x, y, z) for x, y in reversed(bottom)])


def pyramid(b, outline, z, apex, seed=1, eave=0.35, ribs=True, finial=0.0):
    """A roof of scales from a polygon at height z up to one apex; its eave reaches `eave` beyond the polygon.

    A side that rises steeper than 80 degrees is a wall of stone, not a roof (a tower set against a wall)."""
    apex = Vector(apex)
    rim = grown(outline, eave)
    drop = eave * 0.45
    for i, ((ax, ay), (cx, cy)) in enumerate(zip(rim, rim[1:] + rim[:1])):
        a, c = Vector((ax, ay, z - drop)), Vector((cx, cy, z - drop))
        mid = (a + c) / 2
        flat = Vector((mid.x - apex.x, mid.y - apex.y, 0)).length
        if flat < 0.25:
            b.face("ald_stone", [a, c, apex])
            continue
        slope(b, [a, c, apex], seed * 10 + i)
        if ribs:
            rib(b, a, apex)
    if finial:
        b.lathe("ald_verdigris", [(0.16, apex.z - 0.1), (0.1, apex.z + finial * 0.3), (0.13, apex.z + finial * 0.45),
                                  (0.03, apex.z + finial)], 6, apex.x, apex.y)


def hex_ring(radius, start=0.0, x=0.0, y=0.0, sides=6):
    """Corners of a regular polygon counter-clockwise, the first at `start` degrees from east."""
    return [(x + radius * math.cos(math.radians(start + 360 * i / sides)), y + radius * math.sin(math.radians(start + 360 * i / sides)))
            for i in range(sides)]


def oriented(b, mat, points, toward, uvs=None):
    """A face whose front looks along `toward` (its corners turned round if they run the other way)."""
    v = [Vector(q) for q in points]
    normal = Vector()
    for i in range(len(v)):  # Newell's normal, good for any flat polygon
        a, c = v[i], v[(i + 1) % len(v)]
        normal += Vector(((a.y - c.y) * (a.z + c.z), (a.z - c.z) * (a.x + c.x), (a.x - c.x) * (a.y + c.y)))
    if normal.dot(Vector(toward)) < 0:
        points = points[::-1]
        uvs = uvs[::-1] if uvs else None
    b.face(mat, points, uvs)


def medallion(b, x, z, r, y=0.0, deep=0.12, mat="ald_trim", n=16):
    """A carved round frame on a wall facing -y at y: a ring standing out, its inside a dark roundel."""
    ring = [(x + r * math.cos(2 * math.pi * k / n), z + r * math.sin(2 * math.pi * k / n)) for k in range(n)]
    inner = [(x + r * 0.72 * math.cos(2 * math.pi * k / n), z + r * 0.72 * math.sin(2 * math.pi * k / n)) for k in range(n)]
    for k in range(n):
        j = (k + 1) % n
        (ax, az), (cx, cz), (dx, dz), (ex, ez) = ring[k], ring[j], inner[j], inner[k]
        oriented(b, mat, [(ax, y - deep, az), (cx, y - deep, cz), (dx, y - deep, dz), (ex, y - deep, ez)], (0, -1, 0))
        out = ((ax + cx) / 2 - x, 0, (az + cz) / 2 - z)
        oriented(b, mat, [(ax, y, az), (cx, y, cz), (cx, y - deep, cz), (ax, y - deep, az)], out)
    oriented(b, "ald_stone", [(px, y - 0.03, pz) for px, pz in inner], (0, -1, 0))


def arch_frame(b, x0, x1, z, y=0.0, width=0.2, deep=0.1, mat="ald_trim", n=10):
    """A half-round frame standing on z between x0 and x1, on a wall facing -y at y."""
    r, m = (x1 - x0) / 2, (x0 + x1) / 2
    for k in range(n):
        a0, a1 = math.pi * k / n, math.pi * (k + 1) / n
        p = [(m - r * math.cos(a), z + r * math.sin(a)) for a in (a0, a1)]
        q = [(m - (r - width) * math.cos(a), z + (r - width) * math.sin(a)) for a in (a0, a1)]
        oriented(b, mat, [(p[0][0], y - deep, p[0][1]), (q[0][0], y - deep, q[0][1]), (q[1][0], y - deep, q[1][1]),
                          (p[1][0], y - deep, p[1][1])], (0, -1, 0))
        mid = (-(math.cos((a0 + a1) / 2)), 0, math.sin((a0 + a1) / 2))
        oriented(b, mat, [(p[0][0], y, p[0][1]), (p[1][0], y, p[1][1]), (p[1][0], y - deep, p[1][1]), (p[0][0], y - deep, p[0][1])], mid)


def toned(b, tone, draw):
    """Runs draw() with the builder's tint multiplied by tone."""
    saved = b.tint
    b.tint = tuple(t * tone for t in saved) if isinstance(saved, tuple) else saved * tone
    draw()
    b.tint = saved


def rng_for(b, salt):
    return random.Random(f"{getattr(b, 'model', '')}/{getattr(b, 'variant', 0)}/{salt}")


def curved_slope(b, eave, ridge, seed=1, under="ald_trim", thick=0.08):
    """Fish-scale courses between two lines of points, the eave and the ridge, station by station (both from the
    same end). Each course runs the whole length, so the scales follow a curved roof without a break; its lower
    edge stands proud of the course below, as prontera/kit.py's courses() does on a flat slope.
    The front is the side the eave's run and the slope turn to by the right hand: give eave and ridge so that,
    seen from outside, the eave runs from left to right."""
    rows_in, across, count = west.ROOF_ATLAS["ald_slate"]
    eave, ridge = [Vector(p) for p in eave], [Vector(p) for p in ridge]
    rise = max((r - e).length for e, r in zip(eave, ridge))
    rows = max(1, round(rise / COURSE))
    rng = random.Random(seed)
    first = rng.randrange(rows_in)
    saved = b.tint if isinstance(b.tint, tuple) else (b.tint,) * 3
    kept = b.tint

    def out_at(i, v):
        a = eave[i] + (ridge[i] - eave[i]) * v
        along = (eave[min(i + 1, len(eave) - 1)] - eave[max(i - 1, 0)]).normalized()
        up = (ridge[i] - eave[i]).normalized()
        return a, along.cross(up).normalized()

    for k in range(rows):
        v0, v1 = k / rows, (k + 1) / rows
        j = (first + k) % rows_in
        band = (j / rows_in, (j + 1) / rows_in)
        high = rise / rows
        wide = high * across
        shift = rng.randrange(count) / count
        lift = thick * rng.uniform(0.9, 1.15)
        run = 0.0
        for i in range(len(eave) - 1):
            (p0, n0), (q0, m0) = out_at(i, v0), out_at(i + 1, v0)
            (p1, _), (q1, _) = out_at(i, v1), out_at(i + 1, v1)
            long = (q0 - p0).length
            tone = rng.uniform(0.93, 1.05)
            b.tint = tuple(t * tone for t in saved)
            u0, u1 = run / wide + shift, (run + long) / wide + shift
            b.face("ald_slate", [p0 + n0 * lift, q0 + m0 * lift, q1 + m0 * 0.01, p1 + n0 * 0.01],
                   [(u0, band[0]), (u1, band[0]), (u1, band[1]), (u0, band[1])])
            b.tint = tuple(0.5 * t for t in b.tint)
            b.face("ald_slate", [p0 - n0 * 0.02, q0 - m0 * 0.02, q0 + m0 * lift, p0 + n0 * lift],
                   [(u0, band[0]), (u1, band[0]), (u1, band[0] + 0.04 / rows_in), (u0, band[0] + 0.04 / rows_in)])
            run += long
    b.tint = kept
    if under:
        for i in range(len(eave) - 1):
            (p0, n0), (q0, m0) = out_at(i, 0), out_at(i + 1, 0)
            (p1, _), (q1, _) = out_at(i, 1), out_at(i + 1, 1)
            b.face(under, [p1 - n0 * 0.1, q1 - m0 * 0.1, q0 - m0 * 0.1, p0 - n0 * 0.1])
            b.face(under, [p0 - n0 * 0.16, q0 - m0 * 0.16, q0 - m0 * 0.02, p0 - n0 * 0.02])


# Buildings that keep the game's own painted walls (refined as build_town.py does) under new fish-scale roofs: for each,
# which of its faces are roof. The driver (_build.py) takes those faces out of the original and lays slates over the
# same corners (reroof); roofs.py shows the same in originals.py's compare.
def _picture(name):
    return lambda picture, centre, normal: picture == name


ROOFS = {
    "알데바란시계탑": lambda picture, c, n: (picture == "alde-clock8" and 10.0 < c.z < 15.5 and abs(c.x) > 0.5)
    or (picture == "alde-clock6" and (c.z > 23.4 or (18.8 < c.z < 21.0 and 2.0 < abs(c.x) < 5.4))),
    "알데바란민가01": _picture("alde-house3"),
    "알데바란민가02": _picture("alde-hous2_03"),
    "알데바란민가03": _picture("alde-hous3_03"),
    "알데바란카프라본사": _picture("alde-cafra6"),
    "알데바란주점": _picture("al_bar_03"),
    "알데바란무기점": _picture("alde_we_03"),
    "알데바란연금술사": _picture("shuv-alch2"),
}


def roof_faces(mesh, model, keep=None):
    """Indices of the mesh's faces that are roof: of a roof picture and sloping (not walls, not flat caps); those
    for which keep(polygon) holds stay as they are (a window drawn on the roof)."""
    rule = ROOFS[model]
    found = []
    for p in mesh.polygons:
        if keep and keep(p):
            continue
        picture = (mesh.materials[p.material_index].name if mesh.materials else "").split("/")[-1].rsplit(".", 1)[0]
        if 0.2 < p.normal.z < 0.985 and rule(picture, p.center, p.normal):
            found.append(p.index)
    return found


def _clip(polygon, v, keep_above):
    """The part of a convex polygon (u, v) above (or below) the line at v."""
    out = []
    for i, a in enumerate(polygon):
        c = polygon[(i + 1) % len(polygon)]
        ina, inc = (a[1] >= v) == keep_above, (c[1] >= v) == keep_above
        if ina:
            out.append(a)
        if ina != inc and abs(c[1] - a[1]) > 1e-9:
            t = (v - a[1]) / (c[1] - a[1])
            out.append((a[0] + (c[0] - a[0]) * t, v))
    return out


def reroof(b, mesh, faces, ribs=True, thick=0.08):
    """Fish-scale slates over those faces. Faces in one plane share their courses, which run level across the whole
    slope from its lowest point; each course's lower edge stands proud. Sage ribs go on hips and ridges (edges
    between slopes) and on sloping verges, and the old faces, turned over and dark, close the roof from below."""
    rows_in, across, _ = west.ROOF_ATLAS["ald_slate"]
    planes = collections.defaultdict(list)
    for index in faces:
        p = mesh.polygons[index]
        n = p.normal
        planes[(round(n.x, 2), round(n.y, 2), round(n.z, 2), round(n.dot(p.center), 1))].append(index)
    owners = collections.defaultdict(set)
    kept = b.tint
    saved = b.tint if isinstance(b.tint, tuple) else (b.tint,) * 3
    for plane, indices in planes.items():
        normal = mesh.polygons[indices[0]].normal.normalized()
        side = Vector((-normal.y, normal.x, 0))
        side = side.normalized() if side.length > 1e-4 else Vector((1, 0, 0))
        up = normal.cross(side)
        if up.z < 0:
            side, up = -side, -up
        flat = {i: [((mesh.vertices[v].co.dot(side)), mesh.vertices[v].co.dot(up)) for v in mesh.polygons[i].vertices]
                for i in indices}
        low = min(v for pts in flat.values() for _, v in pts)
        high = max(v for pts in flat.values() for _, v in pts)
        rows = max(1, round((high - low) / COURSE))
        h = (high - low) / rows
        wide = h * across
        rng = random.Random(f"{getattr(b, 'model', '')}/{plane}")
        first = rng.randrange(rows_in)
        shifts = [rng.random() for _ in range(rows)]
        tones = [rng.uniform(0.93, 1.05) for _ in range(rows)]
        origin = normal * mesh.polygons[indices[0]].center.dot(normal)

        def point(u, v, lift):
            return tuple(origin + side * u + up * v + normal * lift)

        for i in indices:
            polygon = flat[i]
            if (polygon[1][0] - polygon[0][0]) * (polygon[2][1] - polygon[0][1]) - (polygon[1][1] - polygon[0][1]) * (polygon[2][0] - polygon[0][0]) < 0:
                polygon = polygon[::-1]
            for k in range(rows):
                vb, vt = low + k * h, low + (k + 1) * h
                piece = _clip(_clip(polygon, vb, True), vt, False)
                if len(piece) < 3:
                    continue
                j = (first + k) % rows_in
                b.tint = tuple(t * tones[k] for t in saved)
                lift = lambda v: thick * (1 - (v - vb) / h) + 0.012
                b.face("ald_slate", [point(u, v, lift(v)) for u, v in piece],
                       [(u / wide + shifts[k], (j + (v - vb) / h) / rows_in) for u, v in piece])
                edge = [q for q in piece if abs(q[1] - vb) < 1e-6]
                if len(edge) == 2 and k > 0:
                    (ua, _), (uc, _) = sorted(edge)
                    b.tint = tuple(0.5 * t * tones[k] for t in saved)
                    b.face("ald_slate", [point(ua, vb, 0.0), point(uc, vb, 0.0), point(uc, vb, thick + 0.012), point(ua, vb, thick + 0.012)],
                           [(ua / wide, j / rows_in), (uc / wide, j / rows_in), (uc / wide, (j + 0.05) / rows_in), (ua / wide, (j + 0.05) / rows_in)])
            b.tint = tuple(0.45 * t for t in saved)
            corners = [mesh.vertices[v].co for v in mesh.polygons[i].vertices]
            b.face("ald_trim", [tuple(c - normal * 0.02) for c in reversed(corners)])
            for a, c in zip(mesh.polygons[i].vertices, list(mesh.polygons[i].vertices[1:]) + [mesh.polygons[i].vertices[0]]):
                key = tuple(sorted((tuple(round(x, 2) for x in mesh.vertices[a].co), tuple(round(x, 2) for x in mesh.vertices[c].co))))
                owners[key].add(plane)
        b.tint = kept
    if ribs:
        count = collections.Counter()
        for i in faces:
            vs = list(mesh.polygons[i].vertices)
            for a, c in zip(vs, vs[1:] + vs[:1]):
                count[tuple(sorted((tuple(round(x, 2) for x in mesh.vertices[a].co), tuple(round(x, 2) for x in mesh.vertices[c].co))))] += 1
        for key, planes_ in owners.items():
            a, c = Vector(key[0]), Vector(key[1])
            between = len(planes_) > 1
            verge = count[key] == 1 and abs(a.z - c.z) > 0.3
            if between or verge:
                rib(b, a, c, 0.2, 0.12)
