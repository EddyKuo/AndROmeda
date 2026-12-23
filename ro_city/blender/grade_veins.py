"""Make the pictures of Veins' plaster, sandstone, linen, cactus and olive leaves (veins/look.py, veins/trees.py).

python grade_veins.py PHOTOS MADE FOLDER

PHOTOS holds the Poly Haven CC0 sets clay_plaster and rough_linen (saved as moc_canvas_*), both in textures.json;
MADE is a copy of the pictures all towns share, README.md (cream_brick, bamboo_green, pron_tree_leaves); FOLDER is where the new
pictures go, usually the same copy. Each one is the photograph turned grey and coloured like the original picture it
replaces, measured on Veins' own pictures (des_min500, des_min05, desert_tent03/04, des_cactus, aru_tr02), then aged
a little: broad patches, and rain runs on the walls. room() paints the dim room seen through a lit window. Nothing new
is downloaded. Needs Pillow only; the same input gives the same pictures.
"""
import math
import pathlib
import sys

from PIL import Image

from grade_payon import blotches, streaks
from grade_west import colour

# name: (folder, photograph, mean colour of the original pictures, contrast, saturation, size, broad, rain, turn)
SPECS = {
    # The white lime plaster of the box houses (des_min500 top half: 193, 174, 146), a little lighter than measured:
    # the original's picture has its shadows painted in, the viewer lights the new one.
    "ven_plaster": ("photos", "clay_plaster", (198, 182, 156), 0.95, 0.85, 1024, 0.30, 0.22, False),
    # The domes' plaster: greyer and cooler than the boxes (des_min05, des_min02: 184, 173, 152).
    "ven_dome": ("photos", "clay_plaster", (186, 176, 158), 0.9, 0.75, 1024, 0.32, 0.14, False),
    # The yellow sandstone blocks in rough courses (des_min500 bottom half: 166, 144, 110): cream_brick's courses.
    "ven_sand": ("made", "cream_brick", (170, 146, 110), 1.0, 1.0, 1024, 0.14, 0.12, False),
    # The tents' and awnings' linen (desert_tent03/04: 148..161, 131..145, 105..118); Poly Haven rough_linen, saved
    # as moc_canvas_* and recorded by Morocc's branch, is dyed blue: only its weave is used.
    "ven_canvas": ("photos", "moc_canvas", (158, 142, 114), 1.0, 0.9, 1024, 0.16, 0.0, False),
    # The cactus skin: bamboo's long fibres run up the ribs (lathe v runs up), in the original's grey green (des_cactus: 125, 132, 82).
    "ven_cactus": ("made", "bamboo_green", (112, 124, 80), 0.9, 0.6, 512, 0.10, 0.0, False),
}


def grade(folders, out, name, spec):
    where, source, wanted, contrast, saturation, size, broad, rain, turned = spec
    folder = folders[where]
    image = Image.open(folder / f"{source}_color.jpg").convert("L").convert("RGB")
    if image.width != size:
        image = image.resize((size, size), Image.LANCZOS)
    if turned:
        image = image.transpose(Image.Transpose.ROTATE_90)
    image = colour(image, wanted, contrast, saturation)
    image = blotches(image, len(name), broad)
    if rain:
        image = streaks(image, len(name) * 3, rain)
    image = colour(image, wanted, 1.0, 1.0)
    image.save(out / f"{name}_color.jpg", quality=92)
    for kind in ("normal", "arm"):
        path = folder / f"{source}_{kind}.jpg"
        if path.exists():
            extra = Image.open(path).convert("RGB").resize((min(size, 1024),) * 2, Image.LANCZOS)
            if turned:
                extra = extra.transpose(Image.Transpose.ROTATE_90)
            extra.save(out / f"{name}_{kind}.jpg", quality=92)
    print("GRADED", name, "from", source, size)


def room(out, size=128):
    """lattice_ven_room: what shows deep in a window, a hanging cloth of undyed linen with soft folds. The viewer lights
    it by night as far as it is grey in linear light (renderer u_window: smoothstep 0.02..0.30), so it must be as pale
    as this for the window to burn; by day it is a curtain in the shade of the opening."""
    image = Image.new("RGB", (size, size))
    pixels = image.load()
    for x in range(size):
        fold = 0.78 + 0.22 * math.cos(x / size * math.pi * 7)
        for y in range(size):
            edge = min(x, y, size - 1 - x, size - 1 - y) / (size * 0.18)
            k = fold * min(1.0, 0.45 + 0.55 * edge)
            pixels[x, y] = (int(190 * k), int(150 * k), int(100 * k))
    image.save(out / "lattice_ven_room_color.jpg", quality=92)
    print("MADE lattice_ven_room")


def leaves(made, out, wanted=(90, 96, 60), size=1024):
    """ven_olive: Prontera's twig cards (make_plants.py, CC0 leaves) in the dusty olive of Veins' oasis trees
    (aru_tr02, the leaves without their magenta: 94, 92, 60); the cut-out stays as it is."""
    image = Image.open(made / "pron_tree_leaves_color.png").convert("RGBA").resize((size, size), Image.LANCZOS)
    rgb, alpha = image.convert("RGB"), image.getchannel("A")
    grey = rgb.convert("L").convert("RGB")
    rgb = Image.blend(grey, rgb, 0.35)
    solid = [p for p, a in zip(rgb.get_flattened_data(), alpha.get_flattened_data()) if a > 128]
    mean = [sum(p[k] for p in solid) / len(solid) for k in range(3)]
    rgb = Image.merge("RGB", [band.point(lambda v, k=w / max(m, 1): min(255, int(v * k + 0.5))) for band, w, m in zip(rgb.split(), wanted, mean)])
    rgb.putalpha(alpha)
    rgb.save(out / "ven_olive_color.png", optimize=True)
    print("MADE ven_olive")


def main():
    photos, made, out = (pathlib.Path(a) for a in sys.argv[1:4])
    out.mkdir(parents=True, exist_ok=True)
    for name, spec in SPECS.items():
        grade({"photos": photos, "made": made}, out, name, spec)
    room(out)
    leaves(made, out)


if __name__ == "__main__":
    main()
