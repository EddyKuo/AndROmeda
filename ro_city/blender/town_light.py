"""Gives a finished town back the light of its original map. Plain Python, no Blender.

    python town_light.py EXPORT_DIR MAP TOWN.glb OUT.glb [--own [DIM]] [--tint [K]] [--floor [K]] [--glow K]
                         [--dim K] [--vivid K] [--tiles [R,G,B]] [--color NAME=R,G,B[,A] ...] [--basin R,G,B] [--afloat NAME ...]

EXPORT_DIR holds what ro_city_export wrote for MAP (<map>_original.glb and <map>_floor.txt).
--own    the town keeps the light of its .rsw whatever the hour, like a cave (ro_sun, ro_lights);
         DIM scales the sun and the ambient light
--tint   day and night stay, in the colour of the .rsw's sun (ro_tint); K over 1 makes that colour stronger
--dim    the light by day times K; the night stays as it is (ro_day_dim)
--vivid  how rich the colours are by day: 1 as they were, over 1 richer; the night stays (ro_day_vivid)
--floor  the coloured light painted on the original's ground (ro_floor_light); K: laid over the finished ground
         as the original does, so that it shows by day too (ro_floor_over)
--glow   with --own: how strongly the lamps burn, 0 to 1 (ro_own_glow)
--tiles  the colour the original multiplies each ground cell with (ro_tile_color), times R,G,B where given
--color  NAME=R,G,B: multiplies the materials whose name matches (regular expression), linear light;
         a fourth number under 1 makes the water layer clearer
--basin  the colour that the water in fountains and other basins is multiplied with (ro_basin_color)
--afloat models whose source matches and that lie under the water come up to its surface
"""
import argparse
import json
import pathlib
import re
import struct

GAMMA = 2.2
SPREAD = 0.4
LIGHTS = 0.35
HEADROOM = 1.5  # shader_parts.hpp tile_tint(): a cell can be made brighter as well
AFLOAT = 0.02  # cells above the water
RICH = 1.3  # our film-like tone takes some colour out of bright places


def read(path):
    data = pathlib.Path(path).read_bytes()
    size = struct.unpack_from("<I", data, 12)[0]
    return json.loads(data[20:20 + size]), data[20 + size:]


def write(path, doc, rest):
    text = json.dumps(doc, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
    text += b" " * (-len(text) % 4)
    head = struct.pack("<4sII", b"glTF", 2, 20 + len(text) + len(rest)) + struct.pack("<I4s", len(text), b"JSON")
    pathlib.Path(path).write_bytes(head + text + rest)


def grey_of(color):
    return 0.3 * color[0] + 0.59 * color[1] + 0.11 * color[2]


def richer(color):
    grey = grey_of(color)
    return [max(grey + (v - grey) * RICH, 0.0) for v in color]


def triple(text):
    r, g, b = map(float, text.split(","))
    return r, g, b


def named_color(text):
    name, color = text.rsplit("=", 1)
    color = tuple(map(float, color.split(",")))
    return name, color if len(color) == 4 else (*color, 1.0) if len(color) == 3 else triple("")


def dimmed(light):
    """x y z r g b reach: most stand at a lamp or a torch that already shines in the remade town."""
    words = light.split()
    if len(words) != 7:
        return light
    return " ".join(words[:3] + [f"{float(v) * LIGHTS:.3g}" for v in words[3:6]] + words[6:])


def heights(doc, node):
    """The lowest and the highest point of a model that stands upright."""
    boxes = [doc["accessors"][p["attributes"]["POSITION"]] for p in doc["meshes"][node["mesh"]]["primitives"]]
    scale, at = node.get("scale", (1, 1, 1))[1], node.get("translation", (0, 0, 0))[1]
    ends = [at + scale * v for box in boxes for v in (box["min"][1], box["max"][1])]
    return min(ends), max(ends)


def float_up(doc, name):
    water = [heights(doc, n)[1] for n in doc["nodes"] if n.get("extras", {}).get("ro_layer") == "water"]
    if not water:
        raise SystemExit("no water to float on")
    lifted = 0
    for node in doc["nodes"]:
        if "mesh" not in node or "matrix" in node or not re.search(name, node.get("extras", {}).get("ro_source", "")):
            continue
        low, high = heights(doc, node)
        if low < max(water):
            at = list(node.get("translation", (0, 0, 0)))
            at[1] += max(water) + AFLOAT - low
            node["translation"], lifted = at, lifted + 1
    if not lifted:
        raise SystemExit(f"nothing under the water is called {name}")
    print(f"  {name}: {lifted} afloat")


def main():
    args = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    for name in ("export_dir", "map", "town", "out"):
        args.add_argument(name)
    args.add_argument("--own", nargs="?", type=float, const=1.0)
    args.add_argument("--tint", nargs="?", type=float, const=1.0)
    args.add_argument("--dim", type=float)
    args.add_argument("--vivid", type=float)
    args.add_argument("--floor", nargs="?", type=float, const=0.0)
    args.add_argument("--glow", type=float)
    args.add_argument("--basin", type=triple)
    args.add_argument("--afloat", action="append", default=[])
    args.add_argument("--tiles", nargs="?", type=triple, const=(1.0, 1.0, 1.0))
    args.add_argument("--color", action="append", default=[], type=named_color)
    args = args.parse_args()
    folder = pathlib.Path(args.export_dir)
    original, _ = read(folder / f"{args.map}_original.glb")
    own = original["scenes"][0]["extras"]
    doc, rest = read(args.town)
    size, *cells = (folder / f"{args.map}_floor.txt").read_text().splitlines()
    cells = [list(map(int, cell.split())) for cell in cells]
    for cell in cells:
        if not any(cell[3:]):  # a cell that the original leaves out: the remade ground keeps its colour there
            cell[3:] = 255, 255, 255
    extras = doc["scenes"][doc.get("scene", 0)].setdefault("extras", {})
    for name in ("ro_sun", "ro_lights", "ro_tint", "ro_day_dim", "ro_day_vivid", "ro_own_glow", "ro_floor_over", "ro_basin_color", "ro_floor_light", "ro_tile_color"):
        extras.pop(name, None)
    sun = own["ro_sun"].split()
    # The original multiplies colours as they are on the screen, ours in linear light: taken over as they
    # stand, its colours come out pale.
    diffuse, ambient = ([float(v) for v in sun[k:k + 3]] for k in (2, 5))
    if args.own:
        dark = [a ** GAMMA for a in ambient]
        bright = [min(a + d, 1.0) ** GAMMA - k for a, d, k in zip(ambient, diffuse, dark)]
        # The original casts no shadows but those painted on its ground; ours would be stark, so part of the
        # sun's light comes from all sides.
        dark = [k + SPREAD * b for k, b in zip(dark, bright)]
        bright = [(1 - SPREAD) * b for b in bright]
        dark, bright = richer(dark), richer(bright)
        extras["ro_sun"] = " ".join(sun[:2] + [f"{v * args.own:.4g}" for v in bright + dark])
        extras["ro_lights"] = ";".join(dimmed(one) for one in own["ro_lights"].split(";"))
    if args.tint:
        tint = [v ** (GAMMA * args.tint) for v in diffuse]
        grey = grey_of(tint)  # the colour alone: no darker than before
        extras["ro_tint"] = " ".join(f"{v / grey:.4g}" for v in tint)
    if args.dim:
        extras["ro_day_dim"] = f"{args.dim:.4g}"
    if args.vivid is not None:
        extras["ro_day_vivid"] = f"{args.vivid:.4g}"
    if args.basin:
        extras["ro_basin_color"] = " ".join(f"{v:.4g}" for v in args.basin)
    if args.glow is not None:
        extras["ro_own_glow"] = f"{args.glow:.4g}"
    if args.floor:
        extras["ro_floor_over"] = f"{args.floor:.4g}"
    if args.floor is not None:
        extras["ro_floor_light"] = size + " " + "".join("%02x%02x%02x" % tuple(cell[:3]) for cell in cells)
    if args.tiles:
        level = [[round(255 * min((v / 255) ** GAMMA * k / HEADROOM, 1.0) ** (1 / GAMMA)) for v in range(256)] for k in args.tiles]
        extras["ro_tile_color"] = size + " " + "".join("%02x%02x%02x" % tuple(level[k][cell[3 + k]] for k in range(3)) for cell in cells)
    for name, color in args.color:
        found = [m for m in doc["materials"] if re.search(name, m["name"])]
        if not found:
            raise SystemExit(f"no material is called {name}")
        for material in found:
            pbr = material.setdefault("pbrMetallicRoughness", {})
            old = pbr.get("baseColorFactor", [1, 1, 1, 1])
            pbr["baseColorFactor"] = [round(a * b, 4) for a, b in zip(old, color)]
        print(f"  {name}: {len(found)} materials")
    for name in args.afloat:
        float_up(doc, name)
    write(args.out, doc, rest)
    print(args.map, {name: value[:60] for name, value in extras.items() if name.startswith("ro_")})


if __name__ == "__main__":
    main()
