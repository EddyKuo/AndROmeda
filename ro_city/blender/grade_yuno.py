"""Make the pictures of Yuno's hand-made models (yuno/) from the Poly Haven downloads and the original's pictures.

python grade_yuno.py PICTURES MADE FOLDER DOWNLOADS [DOWNLOADS ...] [--only NAME ...]

PICTURES is extract_pictures.py's folder (the original's own pictures by number, with index.json), MADE holds
make_plants.py's leaf cards (pron_tree_leaves), FOLDER is where the new pictures go, and each DOWNLOADS folder
holds Poly Haven sets of textures.json (fetch_textures.py); a set is taken from the first folder that has it.

- Stone: photographs coloured like the old pictures they replace (measured on them), then aged.
- Carvings: the crest and the lilies of the city wall, the turrets' windows, interlaced band, blind arches and cross,
  and the walkway's band and mossy rail are cut out of the original's pictures (sage_wall, sage_pole, sage_mmu04),
  with relief from their light and dark, so the carving is the game's own.
- Leaves: the leaf cards of make_plants.py coloured like Yuno's three autumn trees (red maple, gold maple, brown).
Needs Pillow only; the same input gives the same pictures.
"""
import json
import pathlib
import random
import sys

from PIL import Image, ImageChops, ImageEnhance, ImageFilter, ImageStat

from grade_payon import blotches, streaks
from grade_west import clouds, colour

# name: (download, mean colour, contrast, saturation, colour size, broad patches, rain, relief size)
PHOTOS = {
    "yuno_stone": ("small_brick", (156, 147, 134), 1.05, 0.45, 2048, 0.14, 0.25, 1024),   # sage_wall, sage_pole, sage_house
    "yuno_ashlar": ("blocks_4k", (162, 154, 140), 1.0, 0.45, 1024, 0.12, 0.15, 1024),     # sage_blck, plinths, cornices
    "yuno_rock": ("rock_4k", (150, 140, 124), 1.15, 0.7, 2048, 0.16, 0.0, 1024),         # sage_gr01, the island's edge
    "yuno_slab": ("paving", (150, 144, 134), 1.0, 0.45, 1024, 0.12, 0.0, 1024),           # the ground's paving
    "yuno_masonry": ("castle_ashlar", (152, 143, 137), 0.62, 0.22, 1024, 0.06, 0.0, 1024),  # sage_wall's and sage_pole's stones
    "yuno_limestone": ("rock_4k", (178, 168, 152), 0.7, 0.5, 1024, 0.10, 0.12, 512),      # their mouldings, look.py tints them
    "yuno_granite": ("cliff", (142, 141, 130), 1.45, 0.25, 1024, 0.10, 0.0, 1024),        # sage_mmu03, 04: the walkway
    "yuno_scale": ("clay_plaster", (172, 134, 104), 2.0, 0.9, 512, 0.12, 0.0, 512),       # the turrets' tiles, see yuno/parts.py's scales
}
EVEN = {"yuno_granite"}  # photographs whose broad light and dark is taken out, only the grain stays
# Carvings out of the original: name: (picture, left, top, right, bottom as shares of it, relief, cut out)
CARVINGS = {
    "yuno_crest": ("sage_wall.bmp", 0.355, 0.555, 0.645, 0.85, 1.5, False),
    "yuno_foot": ("sage_wall.bmp", 0.0, 0.938, 1.0, 0.995, 3, False),
    "yuno_lily": ("sage_wall.bmp", 0.265, 0.42, 0.345, 0.53, 1.5, False),
    "yuno_tracery": ("sage_mmu04.bmp", 0.22, 0.243, 1.0, 0.298, 3, False),
    "yuno_rail": ("sage_mmu04.bmp", 0.0, 0.0, 0.95, 0.048, 1, False),  # the walkway's mossy moulding, laid over a real one
    "yuno_lace": ("sage_pole.bmp", 0.003, 0.823, 0.294, 0.908, 3, False),
    "yuno_arches": ("sage_pole.bmp", 0.474, 0.236, 0.98, 0.328, 3, False),
    "yuno_cross": ("sage_pole.bmp", 0.80, 0.385, 0.99, 0.745, 2, False),
    "lattice_yuno_tower": ("sage_pole.bmp", 0.065, 0.11, 0.235, 0.415, 1, False),  # the turrets' windows
    "yuno_moon": ("sagelamp_02.bmp", 0.0, 0.0, 1.0, 1.0, 1, True),
    "lattice_yuno_lamp": ("sagelamp_01.bmp", 0.673, 0.150, 0.833, 0.512, 1, False),  # a pane of the lamp's glass
    "yuno_cap": ("sage_gr.bmp", 0.0, 0.0, 1.0, 1.0, 1, False),  # the lid of the island's rock: the ground's own picture
}
SOFTER = {"yuno_crest": 0.7, "yuno_lily": 0.75}  # their contrast: the relief adds shadows of its own
GLOWING = {"lattice_yuno_tower"}  # dark glass by day; by night it shines by a picture of its own (yuno/look.py)
LEAF_SIZE = 1024
# Leaf cards: name: (mean colour of the original's leaves, a second colour that some leaves turn to)
LEAVES = {
    "yuno_leaves_brown": ((150, 112, 74), (128, 76, 52)),   # 유노_나무1: schu_tree00, schu_tree01
    "yuno_leaves_red": ((168, 88, 70), (176, 118, 72)),     # 유노_나무2: schu_tree03
    "yuno_leaves_gold": ((168, 138, 86), (150, 118, 112)),  # 유노_나무3: schu_tree04
    "yuno_bush_sage": ((116, 132, 124), (126, 112, 120)),   # 유노_덤블1: schu_unbr01
    "yuno_bush_rust": ((132, 100, 62), (120, 82, 54)),      # 유노_덤블2: schu_unbr02
    "yuno_bush_pale": ((138, 132, 104), (118, 104, 84)),    # 유노_덤불3: schu_unbr03
}


def find(downloads, name, kind):
    for folder in downloads:
        path = folder / f"{name}_{kind}.jpg"
        if path.exists():
            return path
    raise SystemExit(f"{name}_{kind}.jpg is in none of the download folders")


def photo(downloads, folder, name, spec):
    download, wanted, contrast, saturation, size, broad, rain, relief = spec
    image = Image.open(find(downloads, download, "color")).convert("RGB").resize((size, size), Image.LANCZOS)
    if name in EVEN:
        broad_light = image.resize((16, 16), Image.BOX).resize(image.size, Image.BICUBIC)
        image = ImageChops.add(ImageChops.subtract(image, broad_light, 1, 128), Image.new("RGB", image.size, (0, 0, 0)))
    image = colour(image, wanted, contrast, saturation)
    image = blotches(image, len(name), broad)
    if rain:
        image = streaks(image, len(name) * 3, rain)
    image = colour(image, wanted, 1.0, 1.0)
    image.save(folder / f"{name}_color.jpg", quality=90)
    for kind in ("normal", "arm"):
        Image.open(find(downloads, download, kind)).convert("RGB").resize((relief, relief), Image.LANCZOS).save(
            folder / f"{name}_{kind}.jpg", quality=90)
    return name


def picture(pictures, name):
    index = json.loads((pictures / "index.json").read_text(encoding="utf-8"))
    number = next(e["id"] for e in index if e["name"].split("/")[-1] == name and (pictures / f"{e['id']}.png").exists())
    return Image.open(pictures / f"{number}.png").convert("RGBA")


def relief_of(grey, strength):
    """A normal map from light and dark, as take_pictures.py makes them."""
    soft = grey.filter(ImageFilter.GaussianBlur(1))
    w, h = soft.size
    px = soft.load()
    out = Image.new("RGB", (w, h))
    po = out.load()
    for y in range(h):
        for x in range(w):
            dx = (px[min(w - 1, x + 1), y] - px[max(0, x - 1), y]) / 255
            dy = (px[x, max(0, y - 1)] - px[x, min(h - 1, y + 1)]) / 255  # rows run down here, up in the normal
            nx, ny, nz = -dx * strength * 1.5, -dy * strength * 1.5, 1.0
            k = (nx * nx + ny * ny + nz * nz) ** 0.5
            po[x, y] = tuple(int((c / k * 0.5 + 0.5) * 255) for c in (nx, ny, nz))
    return out


def carving(pictures, folder, name, spec):
    source, left, top, right, bottom, strength, cut = spec
    image = picture(pictures, source)
    w, h = image.size
    image = image.crop((round(w * left), round(h * top), round(w * right), round(h * bottom)))
    rgb = image.convert("RGB")
    if name in SOFTER:
        rgb = ImageEnhance.Contrast(rgb).enhance(SOFTER[name])
    if cut:
        alpha = image.split()[3]
        if ImageStat.Stat(alpha).extrema[0][0] > 128:  # no alpha in the picture: the black is empty
            alpha = rgb.convert("L").point(lambda v: 255 if v > 22 else 0)
        alpha = alpha.filter(ImageFilter.MinFilter(3))
        # Spread the colour into the empty part, so that the edges have no dark rim.
        grown = rgb
        for _ in range(8):
            grown = Image.composite(grown, grown.filter(ImageFilter.MaxFilter(5)), alpha)
        rgb = Image.composite(rgb, grown, alpha)
        out = rgb.copy()
        out.putalpha(alpha)
        out.save(folder / f"{name}_color.png")
    else:
        rgb.save(folder / f"{name}_color.jpg", quality=92)
    relief_of(rgb.convert("L"), strength).save(folder / f"{name}_normal.jpg", quality=92)
    if name in GLOWING:  # as refine_pictures.py lights a window: warm, the glass's own light and dark kept, brighter up
        grey = rgb.convert("L").filter(ImageFilter.GaussianBlur(2))
        mean = ImageStat.Stat(grey).mean[0]
        up = Image.linear_gradient("L").rotate(180).resize(grey.size)
        value = ImageChops.multiply(grey.point(lambda v: max(110, min(255, int(190 + (v - mean) * 1.6)))), up.point(lambda v: 170 + v // 3))
        Image.merge("RGB", [value.point(lambda v, k=k: int(v * k)) for k in (1.0, 0.62, 0.27)]).save(folder / f"{name}_glow.jpg", quality=90)
    return name


def leaves(made, folder, name, spec):
    """make_plants.py's leaf cards in Yuno's autumn colours: the shading kept, the hue changed leaf by leaf."""
    first, second = spec
    image = Image.open(made / "pron_tree_leaves_color.png").convert("RGBA")
    alpha = image.split()[3]
    grey = image.convert("L")
    mean = ImageStat.Stat(grey, alpha.point(lambda v: 255 if v > 128 else 0)).mean[0]
    grey = grey.point(lambda v: max(0, min(255, int(128 + (v - mean) * 1.25))))
    size = image.size[0]
    mix = clouds(size, sum(map(ord, name)), (11, 23, 47)).point(lambda v: max(0, min(255, (v - 128) * 5 + 128)))
    def tone(rgb):  # the grey's middle becomes rgb
        return Image.merge("RGB", [grey.point(lambda v, c=c: min(255, int(v * c / 128))) for c in rgb])
    a, b = tone(first), tone(second)
    rgb = Image.composite(b, a, mix)
    # The twigs in the cards stay dark brown.
    twig = ImageChops.subtract(image.convert("RGB").split()[0], image.convert("RGB").split()[1]).point(lambda v: min(255, v * 6))
    rgb = Image.composite(Image.new("RGB", image.size, (62, 46, 34)), rgb, twig)
    rgb.putalpha(alpha)
    rgb.resize((LEAF_SIZE, LEAF_SIZE), Image.LANCZOS).save(folder / f"{name}_color.png")  # for the budget
    return name


def main():
    given = sys.argv[1:]
    cut = given.index("--only") if "--only" in given else len(given)
    only = given[cut + 1:]  # nothing: all of them
    pictures, made, folder, *downloads = (pathlib.Path(a) for a in given[:cut])
    folder.mkdir(parents=True, exist_ok=True)
    random.seed(1)
    for kinds, make, source in ((PHOTOS, photo, downloads), (CARVINGS, carving, pictures), (LEAVES, leaves, made)):
        for name, spec in kinds.items():
            if not only or name in only:
                print(make(source, folder, name, spec), flush=True)


if __name__ == "__main__":
    main()
