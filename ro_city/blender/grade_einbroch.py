"""Make the pictures of Einbroch's hand-made models (einbroch/kit.py) from the Poly Haven downloads.

python grade_einbroch.py DOWNLOADS[;DOWNLOADS...] FOLDER

DOWNLOADS holds the sets of textures.json (fetch_textures.py: ein_plate, ein_peel, ein_corrugated, ein_rust, ein_tread,
and planks_4k from Payon's), FOLDER is where the new pictures go (a copy of the pictures all towns share, README.md). Each photograph
is coloured like the old pictures it stands in for (their mean colour, measured on the map's own pictures), then aged
with broad patches and rain runs. The hazard stripes, the window panes and the lamp glass have no photograph; they are
drawn here over the grain of a photograph. Needs Pillow only; the same input gives the same pictures.
"""
import pathlib
import random
import sys

from PIL import Image, ImageChops, ImageDraw, ImageFilter

from grade_payon import blotches, multiply, stretched, streaks
from grade_west import colour

# name: (download, mean colour, contrast, saturation, colour size, broad patches, rain)
# The mean colours start from the old pictures: the factories' blue-grey plates st_f* (84, 92, 100), the darker
# plates of the houses st_w*/kang_min* (68, 75, 81), the pipes pipe01 (108, 116, 121), rust st_ino15 (110, 76, 39),
# the crates st_box2 (68, 53, 47), the iron plates alde-inirn01 (120, 122, 122), the container st_box (60, 70, 80).
# The walls, iron, rust and roofs are set about 1.25 lighter than those means: the old refined pictures add pale
# glass and light paint that the new walls show as separate windows, and side by side in the viewer the new
# factories came out 0.77 as light as the old at 10:00.
PHOTOS = {
    "ein_wall": ("ein_plate", (108, 116, 122), 1.15, 0.75, 2048, 0.16, 0.35),
    "ein_peel": ("ein_peel", (90, 96, 101), 0.75, 0.4, 2048, 0.12, 0.25),
    "ein_iron": ("ein_plate", (92, 96, 99), 1.1, 0.5, 1024, 0.14, 0.2),
    "ein_pipe": ("ein_peel", (104, 110, 112), 0.5, 0.2, 1024, 0.1, 0.3),
    "ein_rust": ("ein_rust", (118, 82, 54), 1.05, 0.9, 1024, 0.12, 0.0),
    "ein_corrugated": ("ein_corrugated", (104, 112, 118), 1.1, 0.8, 1024, 0.14, 0.3),
    "ein_tread": ("ein_tread", (112, 114, 114), 1.0, 0.6, 1024, 0.1, 0.0),
    "ein_planks": ("planks_4k", (82, 60, 50), 1.25, 0.85, 1024, 0.12, 0.2),
}
SMALL = 1024  # relief and roughness


class Sources:
    """Several download folders seen as one: source / "name.jpg" is the first that has it."""

    def __init__(self, text):
        self.folders = [pathlib.Path(p) for p in text.split(";") if p]

    def __truediv__(self, name):
        return next((f / name for f in self.folders if (f / name).exists()), self.folders[0] / name)


# How much of the photograph's bare metal stays metal: these are painted plates, dull with dirt.
METAL = {"ein_wall": 0.2, "ein_peel": 0.2, "ein_iron": 0.35, "ein_pipe": 0.2, "ein_corrugated": 0.35, "ein_tread": 0.5, "ein_hazard": 0.1}


def maps(source, download, folder, name, size=SMALL):
    for kind in ("normal", "arm"):
        image = Image.open(source / f"{download}_{kind}.jpg").convert("RGB").resize((size, size), Image.LANCZOS)
        if kind == "arm":
            a, r, m = image.split()
            image = Image.merge("RGB", (a, r, m.point(lambda v, k=METAL.get(name, 1.0): int(v * k))))
        image.save(folder / f"{name}_{kind}.jpg", quality=92)


def photo(source, folder, name, spec):
    download, wanted, contrast, saturation, size, broad, rain = spec
    image = Image.open(source / f"{download}_color.jpg").convert("RGB").resize((size, size), Image.LANCZOS)
    image = colour(image, wanted, contrast, saturation)
    image = blotches(image, len(name) * 5, broad)
    if rain:
        image = streaks(image, len(name) * 3, rain)
    image = colour(image, wanted, 1.0, 1.0)
    image.save(folder / f"{name}_color.jpg", quality=92)
    maps(source, download, folder, name)


def hazard(source, folder, size=512):
    """Yellow and black stripes at 45 degrees, painted on steel and worn at the edges: four stripes across."""
    grain = colour(Image.open(source / "ein_peel_color.jpg").convert("RGB").resize((size, size), Image.LANCZOS), (128, 128, 128), 1.0, 0.0)
    stripes = Image.new("L", (size, size), 0)
    d = ImageDraw.Draw(stripes)
    w = size // 4
    for k in range(-4, 9):
        x = k * w
        d.polygon([(x, 0), (x + w // 2, 0), (x + w // 2 - size, size), (x - size, size)], fill=255)
    wear = stretched((size, size), (40, 40), 7).point(lambda v: 255 if v > 186 else 0).filter(ImageFilter.GaussianBlur(1.2))
    paint = Image.composite(Image.new("RGB", (size, size), (196, 158, 52)), Image.new("RGB", (size, size), (30, 28, 26)), stripes)
    steel = Image.new("RGB", (size, size), (92, 90, 86))
    paint = Image.composite(steel, paint, wear)
    image = multiply(paint, grain.convert("L").point(lambda v: min(255, int(v * 1.6 + 40))))
    image = streaks(image, 11, 0.35)
    image.save(folder / "ein_hazard_color.jpg", quality=92)
    maps(source, "ein_peel", folder, "ein_hazard", 512)


def panes(folder, name, glass, frame, across, down, size=256, seed=1):
    """A window: panes of dirty glass between bars; the viewer lights lattice_ pictures at night."""
    rng = random.Random(seed)
    image = Image.new("RGB", (size, size), frame)
    d = ImageDraw.Draw(image)
    bar = max(3, size // 40)
    w, h = (size - bar) / across, (size - bar) / down
    for i in range(across):
        for j in range(down):
            x0, y0 = round(bar + i * w), round(bar + j * h)
            x1, y1 = round(bar + (i + 1) * w - bar), round(bar + (j + 1) * h - bar)
            k = rng.uniform(0.8, 1.15)
            d.rectangle([x0, y0, x1, y1], fill=tuple(min(255, int(c * k)) for c in glass))
            d.line([(x0 + 2, y1 - 2), (x1 - 2, y0 + 2)], fill=tuple(min(255, int(c * k * 1.25)) for c in glass), width=1)
    dirt = stretched((size, size), (6, 6), seed + 3).point(lambda v: min(255, 150 + v // 2))
    image = multiply(image, dirt.filter(ImageFilter.GaussianBlur(2)))
    image.save(folder / f"{name}_color.png")


def main():
    source, folder = Sources(sys.argv[1]), pathlib.Path(sys.argv[2])
    for name, spec in PHOTOS.items():
        photo(source, folder, name, spec)
    hazard(source, folder)
    panes(folder, "lattice_ein_window", (124, 138, 146), (40, 44, 48), 3, 4, seed=2)  # pale dusty glass, as the old pictures; it lights at night
    panes(folder, "lattice_ein_wide", (124, 138, 146), (40, 44, 48), 6, 3, seed=5)
    panes(folder, "lattice_ein_lamp", (236, 214, 150), (70, 72, 74), 1, 4, size=128, seed=3)
    print("GRADED", len(PHOTOS) + 4, "pictures in", folder)


if __name__ == "__main__":
    main()
