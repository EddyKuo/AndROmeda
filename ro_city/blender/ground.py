"""Remake the ground's pictures from CC0 materials; its shape stays.

The original tile pictures already hold the borders between grass, path and
rock. Each is split into those parts by its colours, and the new materials are
laid in through the split, so every border stays where the map has it and the
tiles still join. Runs inside Blender (numpy).
"""
import math
import pathlib
import tempfile

import bpy
import numpy as np
from mathutils import Vector, noise
from mathutils.bvhtree import BVHTree

import builder
import towns

SIZE = 1024
ROCK_WALL = ("pe-wall",)                      # rock with mossy stones
BANK = ("prt_",)                              # the river's mossy stones
PAVED = ("마을바닥",)                          # the palace's paving
PATHS = ("바닥-06", "바닥-07", "바닥-08", "바닥-10", "바닥-11")  # earth in grass; the other tiles have rock
KEEP = ("black",)


def read(path, size=SIZE):
    """A picture as rows from the bottom, 0..1, shrunk by whole steps."""
    image = bpy.data.images.load(str(path), check_existing=False)
    return pixels(image, size, remove=True)


def pixels(image, size=SIZE, remove=False):
    w, h = image.size
    data = np.empty(w * h * 4, np.float32)
    image.pixels.foreach_get(data)
    data = data.reshape(h, w, 4)[:, :, :3]
    if remove:
        bpy.data.images.remove(image)
    if w >= size and w % size == 0 and h % size == 0:
        k, m = h // size, w // size
        return data.reshape(size, k, size, m, 3).mean((1, 3))
    rows, columns = np.arange(size) * h / size, np.arange(size) * w / size
    y0, x0 = rows.astype(int), columns.astype(int)
    y1, x1 = np.minimum(y0 + 1, h - 1), np.minimum(x0 + 1, w - 1)
    fy, fx = (rows - y0)[:, None, None], (columns - x0)[None, :, None]
    top = data[y0][:, x0] * (1 - fx) + data[y0][:, x1] * fx
    low = data[y1][:, x0] * (1 - fx) + data[y1][:, x1] * fx
    return top * (1 - fy) + low * fy


def blur(values, radius):
    """Box blur, three times, with the edge repeated."""
    for _ in range(3):
        for axis in (0, 1):
            pad = [(0, 0)] * values.ndim
            pad[axis] = (radius + 1, radius)
            total = np.cumsum(np.pad(values, pad, mode="edge"), axis=axis, dtype=np.float64)
            n = values.shape[axis]
            high = np.take(total, np.arange(2 * radius + 1, 2 * radius + 1 + n), axis=axis)
            low = np.take(total, np.arange(0, n), axis=axis)
            values = ((high - low) / (2 * radius + 1)).astype(np.float32)
    return values


def step(values, low, high):
    t = np.clip((values - low) / (high - low), 0, 1)
    return t * t * (3 - 2 * t)


def write(values, folder, name, color):
    h, w = values.shape[:2]
    image = bpy.data.images.new(name, w, h)
    image.colorspace_settings.name = "sRGB" if color else "Non-Color"
    data = np.ones((h, w, 4), np.float32)
    data[:, :, :3] = np.clip(values, 0, 1)
    image.pixels.foreach_set(data.ravel())
    path = folder / f"{name}.jpg"
    image.filepath_raw, image.file_format = str(path), "JPEG"
    image.save(quality=90)
    bpy.data.images.remove(image)
    made = bpy.data.images.load(str(path))
    made.colorspace_settings.name = "sRGB" if color else "Non-Color"
    made.pack()
    return made


def small(values, size):
    k = values.shape[0] // size
    return values.reshape(size, k, size, k, -1).mean((1, 3))


def split(tile):
    """How much of each texel is grass and how much moss, from the original's colours."""
    soft = blur(tile, 9)
    r, g, b = soft[:, :, 0] + 1e-3, soft[:, :, 1] + 1e-3, soft[:, :, 2] + 1e-3
    grass = step(g / r, 1.06, 1.42)
    moss = step((g - b) / g, 0.5, 0.68) * step(g / r, 1.0, 1.08) * (1 - grass)
    return grass, moss


def meadow(tile):
    """How much of each texel is Prontera's yellow-green grass, which split() takes for rock."""
    soft = blur(tile, 14)
    r, g, b = soft[:, :, 0], soft[:, :, 1] + 1e-3, soft[:, :, 2]
    return step(soft.mean(2), 0.27, 0.34) * step((g - b) / g, 0.36, 0.48) * step(g / (r + 1e-3), 0.94, 1.0)


def stony_bank(tile, green, source):
    """Single stones in dark grass: the drawing's own, with relief and a photograph's grain.

    The rock that lies over the whole world has no single stones: under it only their outlines stayed."""
    bank = (1 - green)[:, :, None]
    grey = blur(tile.mean(2), 1)
    broad = blur(grey, 5)
    dx, dy = (np.gradient(grey * 0.5 + broad * 0.5, axis=a) for a in (1, 0))
    normal = np.stack([-dx * 9, -dy * 9, np.ones_like(grey)], 2)
    normal = normal / np.linalg.norm(normal, axis=2, keepdims=True) + (source["mossy_rock"][1] * 2 - 1) * (0.35, 0.35, 0)
    normal = normal * bank + np.array((0, 0, 1), np.float32) * (1 - bank)
    normal = normal / np.linalg.norm(normal, axis=2, keepdims=True) * 0.5 + 0.5
    grain = source["mossy_rock"][0].mean(2)
    grain = np.clip(grain / np.maximum(blur(grain, 24), 1e-3), 0.6, 1.5)[:, :, None]
    dark = np.array((0.76, 0.77, 0.62), np.float32)  # beside the lawn as dark as in the original
    return tile * (1 + (dark * (1 + (grain - 1) * 0.5) - 1) * bank), normal


def material(name, color, normal, roughness=1.0, weights=None):
    made = bpy.data.materials.new(name)
    made.use_nodes = True
    made.use_backface_culling = True
    nodes, links = made.node_tree.nodes, made.node_tree.links
    shader = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    shader.inputs["Roughness"].default_value = roughness
    shader.inputs["Metallic"].default_value = 0
    picture = nodes.new("ShaderNodeTexImage")
    picture.image = color
    links.new(picture.outputs["Color"], shader.inputs["Base Color"])
    if normal:
        relief, bump = nodes.new("ShaderNodeTexImage"), nodes.new("ShaderNodeNormalMap")
        relief.image = normal
        links.new(relief.outputs["Color"], bump.inputs["Color"])
        links.new(bump.outputs["Normal"], shader.inputs["Normal"])
    if weights:
        node, parts = nodes.new("ShaderNodeTexImage"), nodes.new("ShaderNodeSeparateColor")
        node.image = weights
        links.new(node.outputs["Color"], parts.inputs["Color"])
        links.new(parts.outputs["Green"], shader.inputs["Roughness"])
        links.new(parts.outputs["Blue"], shader.inputs["Metallic"])
    return made


def world_materials(source, folder):
    """The three that the renderer lays over the world, on specks under the map so that they are exported."""
    for k, (name, picture) in enumerate((("grass", "grass_ground"), ("earth", "track"), ("rock", "cliff"))):
        color, normal = source[picture]
        mesh = bpy.data.meshes.new(f"ground/{name}")
        mesh.from_pydata([(k, 0, -60), (k + 0.01, 0, -60), (k, 0.01, -60)], [], [(0, 1, 2)])
        mesh.uv_layers.new(name="UVMap")
        mesh.materials.append(material(f"ground/{name}", write(color, folder, f"world_{name}_color", True),
                                       write(normal, folder, f"world_{name}_normal", False)))
        speck = bpy.data.objects.new(f"ground/{name}", mesh)
        speck["ro_layer"] = "terrain"
        bpy.context.scene.collection.objects.link(speck)


def picture_of(material_):
    for node in material_.node_tree.nodes:
        if node.type == "TEX_IMAGE" and node.image:
            return node.image
    return None


def paved_town(tile, short, source):
    """Prontera's floors: the original's own stones with relief, a photograph's grain and some wear; grass and earth by the split."""
    grass, _ = split(tile)
    soft = blur(tile, 5)
    grass = step(soft[:, :, 1] / (soft[:, :, 0] + 1e-3), 1.03, 1.12) if "도시" in short else np.maximum(grass, 0)
    none = np.zeros((SIZE, SIZE), np.float32)
    if "초원" in short:  # a yellow-green meadow; in some pictures it ends at a dark bank of mossy stones
        green = meadow(tile)
        if green.mean() > 0.9:
            return tile, None, (green * 0.5, none, 1 - green)  # half the picture, for its colour
        color, normal = stony_bank(tile, green, source)
        return color, normal, (green * 0.5, none, none)
    if "흙" in short:
        return tile, None, (none, none + 1, none)
    grey = blur(tile.mean(2), 1)
    dx, dy = np.gradient(grey, axis=1), np.gradient(grey, axis=0)
    normal = np.stack([-dx * 5, -dy * 5, np.ones_like(grey)], 2)
    normal = normal / np.linalg.norm(normal, axis=2, keepdims=True) * 0.5 + 0.5
    grain = source["stone"][0].mean(2)
    grain = grain / grain.mean()
    worn = 0.86 + 0.14 * _spots(SIZE, 4, 11)
    joints = step(grey / blur(grey, 24), 0.72, 1.0)  # dirt stays in the joints
    tone = np.array((0.73, 0.70, 0.63), np.float32)
    color = tile * tone * (0.45 + 0.55 * grain * worn * (0.62 + 0.38 * joints))[:, :, None]
    return color, normal, (grass, none, none)


def remake(terrain, water, town="payon"):
    folder = pathlib.Path(tempfile.mkdtemp(prefix="ro_city_ground_"))
    source = {}
    for name in ("grass_ground", "moss_ground", "leaf_ground", "path_ground", "earth_ground", "cliff", "mossy_rock", "paving",
                 "grey_brick", "blocks", "white_wall", "stone"):
        color = read(builder._folder / f"{name}_color.jpg")
        relief = builder._folder / f"{name}_normal.jpg"
        source[name] = (color, read(relief) if relief.exists() else np.full((SIZE, SIZE, 3), (0.5, 0.5, 1.0), np.float32))

    def lay(parts):
        """Mixes materials by weight; the later ones cover the earlier."""
        color, normal = (x.copy() for x in source[parts[0][0]])
        for name, weight in parts[1:]:
            w = weight[:, :, None]
            color = color * (1 - w) + source[name][0] * w
            normal = normal * (1 - w) + source[name][1] * w
        return color, normal

    # Slabs and stones at half the size: four copies in a tile.
    for name in ("paving", "blocks", "grey_brick"):
        source[name] = tuple(np.tile(a.reshape(SIZE // 2, 2, SIZE // 2, 2, 3).mean((1, 3)), (2, 2, 1)) for a in source[name])
    # Grass is not one material: worn and leafy spots in it, the same in every tile.
    spots = _spots(SIZE, 3, 5)
    source["meadow"] = tuple(a * (1 - 0.45 * spots[:, :, None]) + c * 0.45 * spots[:, :, None]
                             for a, c in zip(source["grass_ground"], source["moss_ground"]))
    # Turned tiles meet here, so the earth has no broad spots of its own: shade() brings them.
    source["track"] = tuple(a * 0.65 + c * 0.35 for a, c in zip(source["earth_ground"], source["path_ground"]))
    flat = source["track"][0]
    source["track"] = (flat - blur(flat, 90) + flat.mean((0, 1)), source["track"][1])
    world_materials(source, folder)
    for obj in terrain:
        for slot in obj.material_slots:
            old = slot.material
            image = picture_of(old)
            short = old.name.split("/")[-1]
            if image is None or any(k in short for k in KEEP):
                continue
            tile = pixels(image)
            grass, moss = split(tile)
            if town == "payon":
                grass = ragged_edge(grass, sum(map(ord, short)) + slot.slot_index)
            light = blur(tile.mean(2), 3)
            weights = None  # grass, earth, rock; what is left shows the picture
            none = np.zeros((SIZE, SIZE), np.float32)
            if town != "payon":
                color, normal, weights = (towns.ground(town) or paved_town)(tile, short, source)
            elif any(k in short for k in BANK):
                mossy = step(light, 0.1, 0.25) * 0.3 + 0.2
                weights = (mossy, none, 1 - mossy)
            elif any(k in short for k in ROCK_WALL):
                weights = (moss * 0.45, none, 1 - moss * 0.45)
            elif any(k in short for k in PAVED):
                soft = blur(tile, 8)
                grass = step(soft[:, :, 1] / (soft[:, :, 0] + 1e-3), 1.02, 1.2)
                # The palace's small old bricks: the original's own drawing, its light and dark made into relief.
                grey = blur(tile.mean(2), 1)
                dx, dy = np.gradient(grey, axis=1), np.gradient(grey, axis=0)
                normal = np.stack([-dx * 5, -dy * 5, np.ones_like(grey)], 2)
                normal = normal / np.linalg.norm(normal, axis=2, keepdims=True) * 0.5 + 0.5
                color = tile * 0.92
                weights = (grass * 0.8, none, none)
            elif any(k in short for k in PATHS):
                weights = (grass, 1 - grass, none)
            elif "outerwall" in short:
                color, normal = tile, None
            elif "pe_br01" in short or "py_ws08" in short:
                # These hold several stones in one picture: keep the drawing, take the new stone's tone.
                grey = tile.mean(2, keepdims=True)
                tone = source["paving"][0].mean((0, 1)) / max(1e-3, float(tile.mean()))
                color, normal = (tile * 0.35 + grey * 0.65) * tone, None
            elif "5 copy" in short:
                continue
            else:
                weights = (grass, none, 1 - grass)
            name = "ground_" + "".join(c if c.isascii() and c.isalnum() else "_" for c in short)[:40] + f"_{slot.slot_index}"
            if weights:
                name = "splat_" + name
                sheet = write(small(np.stack(weights, 2), 512), folder, name + "_weights", False)
                if float(sum(weights).min()) > 0.99:  # the picture never shows
                    color, normal = np.full((8, 8, 3), 0.4, np.float32), None
            slot.material = material(name, write(color, folder, name + "_color", True),
                                     write(normal, folder, name + "_normal", False) if normal is not None else None,
                                     weights=sheet if weights else None)
        shade(obj, [o for o in bpy.context.scene.objects if o.type == "MESH" and o.get("ro_layer") == "building" and "ro_motion" not in o])


def remake_town(terrain, pictures):
    """The floor of a town without rules of its own: its refined pictures, and living grass where they show grass.

    The new grass and earth take the town's own colours, so that they join the pictures they grow out of.
    """
    folder = pathlib.Path(tempfile.mkdtemp(prefix="ro_city_ground_"))
    slots = [(obj, slot) for obj in terrain for slot in obj.material_slots]
    tiles, greens, browns = {}, [], []
    for _, slot in slots:
        name = slot.material.name
        if name in tiles or name not in pictures.ids:
            continue
        tile = read(pictures.path(name, "color"), 256)
        tiles[name] = tile
        kind = pictures.kind(name)
        soft = blur(tile, 3)
        if kind == "grass":
            green = soft[:, :, 1] > soft[:, :, 0] * 1.04
            if green.mean() > 0.3:
                greens.append(tile[green].mean(0))
        if kind == "earth":
            browns.append(tile.mean((0, 1)))
    weights = {}
    if greens:
        grass = np.mean(greens, 0)
        earth = np.mean(browns, 0) if browns else grass * (1.15, 0.9, 0.8)

        def shades(values):
            return values / np.maximum(values.sum(-1, keepdims=True), 1e-3)
        for name, tile in tiles.items():
            kind = pictures.kind(name)
            if kind in ("snow", "ice", "water", "black", "sand", "wood", "metal", "cloth", "roof"):
                continue
            if pictures.cut_out(name):
                continue  # see-through (bl_depth2's flower floor): the grass blend has no cut-out, the hole would turn solid
            soft = blur(tile, 3)
            like = 1 - step(np.abs(shades(soft) - shades(grass)).sum(2), 0.05, 0.14)
            like *= step(soft[:, :, 1] / (soft[:, :, 0] + 1e-3), 1.0, 1.1) * step(soft.mean(2) / grass.mean(), 0.35, 0.6)
            if kind != "grass":
                like *= 1 - step(soft.mean(2) / grass.mean(), 1.5, 2.1)
            if kind in ("paving", "stone", "brick") and like.mean() > 0.6:
                continue  # green slabs
            if like.max() > 0.25 and like.mean() > 0.02:
                weights[name] = like * 0.9
    if weights:
        source = {}
        for name, picture, own in (("grass_ground", "grass_ground", grass), ("track", "earth_ground", earth), ("cliff", "cliff", None)):
            color = read(builder._folder / f"{picture}_color.jpg")
            if own is not None:
                color = color * np.clip(own / np.maximum(color.mean((0, 1)), 1e-3), 0.4, 2.5)
            source[name] = color, read(builder._folder / f"{picture}_normal.jpg")
        world_materials(source, folder)
    made = {}
    for obj, slot in slots:
        name = slot.material.name
        if name not in made:
            made[name] = pictures.material(name)
            if name in weights:
                none = np.zeros_like(weights[name])
                sheet = write(np.stack((weights[name], none, none), 2), folder, f"splat_{pictures.ids[name]}_weights", False)
                color = bpy.data.images.load(str(pictures.path(name, "color")), check_existing=True)
                relief = pictures.path(name, "normal")
                relief = bpy.data.images.load(str(relief), check_existing=True) if relief else None
                if relief:
                    relief.colorspace_settings.name = "Non-Color"
                made[name] = material(f"splat_{pictures.ids[name]}", color, relief, weights=sheet)
        slot.material = made[name]
    for obj in terrain:
        shade(obj, [o for o in bpy.context.scene.objects if o.type == "MESH" and o.get("ro_layer") == "building" and "ro_motion" not in o])
    print(f"GROUND {len(tiles)} pictures, {len(weights)} with grass")


def ragged_edge(grass, seed):
    """Payon: breaks the original's clean scalloped line between grass and earth or rock.

    A picture spans 8 cells here, 128 texels a cell. Within about a cell of the line, noise of half a cell and
    less pushes grass out into the earth in tongues and islands and opens bare patches in the grass; away from
    the line the picture's own mottle stays. The noise fades out at the picture's edges, so that turned
    neighbours still meet."""
    near = blur((grass > 0.5).astype(np.float32), 40)
    band = np.clip(4 * near * (1 - near) * 1.6, 0, 1)  # none inside the grass: there the picture's own straw shows
    rng = np.random.default_rng(seed)
    noise = (_spots(SIZE, 16, int(rng.integers(1 << 30))) - 0.5) + 0.6 * (_spots(SIZE, 40, int(rng.integers(1 << 30))) - 0.5)
    at = np.minimum(np.arange(SIZE), np.arange(SIZE)[::-1]).astype(np.float32)
    fade = step(at, 4, 48)
    window = fade[:, None] * fade[None, :]
    return np.clip(grass + 1.1 * noise * band * window, 0, 1).astype(np.float32)


def _spots(size, cells, seed):
    rng = np.random.default_rng(seed)
    coarse = rng.random((cells, cells), np.float32)
    at = np.arange(size) * cells / size
    i = at.astype(int)
    f = at - i
    f = f * f * (3 - 2 * f)
    rows = coarse[i % cells] * (1 - f)[:, None] + coarse[(i + 1) % cells] * f[:, None]
    return (rows[:, i % cells] * (1 - f) + rows[:, (i + 1) % cells] * f).astype(np.float32)


def shade(obj, buildings, rays=14, reach=5.0):
    """Broad changes of tone over the land, and darker ground beside walls."""
    mesh = obj.data
    points, polygons = [], []
    for other in buildings:
        base = len(points)
        m = other.matrix_world
        points.extend((m @ v.co)[:] for v in other.data.vertices)
        polygons.extend([base + i for i in p.vertices] for p in other.data.polygons)
    tree = BVHTree.FromPolygons(points, polygons)
    directions = []
    for k in range(rays):
        z = 0.15 + 0.8 * (k + 0.5) / rays
        a = k * 2.39996
        directions.append(Vector((math.sqrt(1 - z * z) * math.cos(a), math.sqrt(1 - z * z) * math.sin(a), z)))
    total = sum(d.z for d in directions)
    world, cache = obj.matrix_world, {}
    colors = np.ones(len(mesh.loops) * 4, np.float32)
    for polygon in mesh.polygons:
        for corner in polygon.loop_indices:
            p = world @ mesh.vertices[mesh.loops[corner].vertex_index].co
            key = (round(p.x, 1), round(p.y, 1), round(p.z, 1))
            value = cache.get(key)
            if value is None:
                wide = noise.noise(p * 0.035) * 0.6 + noise.noise(p * 0.11 + Vector((9, 4, 2))) * 0.4
                warm = noise.noise(p * 0.05 + Vector((31, 7, 5)))
                tone = 0.88 + 0.12 * wide
                start = p + Vector((0, 0, 0.15))
                blocked = sum(d.z for d in directions if tree.ray_cast(start, d, reach)[0] is not None)
                value = cache[key] = (min(1, tone * (1 + 0.07 * warm)), min(1, tone), min(1, tone * (1 - 0.08 * warm)),
                                      1 - 0.65 * blocked / total)
            colors[corner * 4:corner * 4 + 4] = value
    layer = mesh.color_attributes.new("Color", "FLOAT_COLOR", "CORNER")
    layer.data.foreach_set("color", colors)
    mesh.color_attributes.active_color_index = len(mesh.color_attributes) - 1
    mesh.color_attributes.render_color_index = len(mesh.color_attributes) - 1
