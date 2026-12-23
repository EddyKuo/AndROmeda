"""Make the pictures of Lighthalzen's buildings (lighthalzen/kit.py) from the Poly Haven downloads.

python grade_lighthalzen.py FOLDER DOWNLOADS ...

DOWNLOADS are folders that hold the 2K sets of textures.json (fetch_textures.py); a set is taken from the first
that has it. FOLDER is the town's picture folder, a copy of the pictures all towns share, README.md: the new pictures go there,
and the lamp glass is made from Prontera's (lattice_pron_lamp) found there. Each photograph is coloured like the
original picture it stands for (the means are measured on the originals), then aged with grade_payon.py's broad
patches and rain streaks. Needs Pillow only; the same input gives the same pictures.
"""
import pathlib
import sys

from PIL import Image, ImageChops, ImageEnhance

from grade_payon import blotches, streaks
from grade_west import colour

# name: (download, mean colour, contrast, saturation, colour size, maps size, broad patches, rain)
PHOTOS = {
    # The town's walls: light grey-beige ashlar (cc_bank07, busi_hotelwall, com_min8: 160..172).
    "lhz_stone": ("paving", (160, 154, 142), 1.0, 0.6, 2048, 1024, 0.12, 0.22),
    # Cornices, window frames, string courses: smooth cream stone.
    "lhz_trim": ("plaster", (176, 170, 158), 1.1, 0.6, 1024, 1024, 0.10, 0.18),
    # Blue-grey sheet metal of the roofs (cc_bank01/02, com_min1..3): the seams are geometry.
    "lhz_zinc": ("blue_metal", (106, 116, 126), 1.0, 0.3, 1024, 1024, 0.10, 0.10),
    # The slum: its pale grey plaster (busi_min*, lt_m00*), cracked but not blotched, and old boards.
    "lhz_plaster": ("old_plaster", (168, 158, 148), 0.45, 0.6, 2048, 1024, 0.16, 0.30),
    "lhz_planks": ("brown_planks", (114, 93, 72), 1.2, 0.8, 1024, 1024, 0.12, 0.0),
    # The slum's half-round clay tiles, pale: slum.py gives each tile its colour (TILE is this mean).
    "lhz_tile": ("clay_plaster", (206, 198, 186), 1.3, 0.5, 1024, 512, 0.20, 0.25),
}


def find(downloads, name):
    for folder in downloads:
        if (folder / f"{name}_color.jpg").exists():
            return folder
    raise SystemExit(f"{name}: not in any of {', '.join(map(str, downloads))}; run fetch_textures.py")


def photo(folder, downloads, name, spec):
    download, wanted, contrast, saturation, size, maps, broad, rain = spec
    source = find(downloads, download)
    image = Image.open(source / f"{download}_color.jpg").convert("RGB").resize((size, size), Image.LANCZOS)
    image = colour(image, wanted, contrast, saturation)
    image = blotches(image, len(name), broad)
    if rain:
        image = streaks(image, len(name) * 3, rain)
    image = colour(image, wanted, 1.0, 1.0)
    image.save(folder / f"{name}_color.jpg", quality=92)
    for kind in ("normal", "arm"):
        image = Image.open(source / f"{download}_{kind}.jpg").convert("RGB").resize((maps, maps), Image.LANCZOS)
        image.save(folder / f"{name}_{kind}.jpg", quality=92)


def lamp_glass(folder):
    """The lanterns' panes are yellow in the original (lt_ob01, under a teal hood); Prontera's lamp glass, turned that way."""
    image = Image.open(folder / "lattice_pron_lamp_color.png").convert("RGB")
    grey = ImageEnhance.Color(image).enhance(0.0)
    ImageChops.multiply(grey, Image.new("RGB", image.size, (236, 222, 112))).save(folder / "lattice_lhz_lamp_color.png")


def main():
    folder, *downloads = (pathlib.Path(a) for a in sys.argv[1:])
    for name, spec in PHOTOS.items():
        photo(folder, downloads, name, spec)
        print("MADE", name)
    lamp_glass(folder)
    print("MADE lattice_lhz_lamp")


if __name__ == "__main__":
    main()
