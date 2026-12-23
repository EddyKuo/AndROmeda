"""Make the pictures of Geffen's stone and slate (geffen/look.py) from photographs already in the made folder.

python grade_geffen.py MADE FOLDER

MADE is a copy of the pictures all towns share, README.md, whose photographs (roof_slate, castle_stone, blocks) come from Poly Haven
(textures.json); FOLDER is where the new pictures go, usually the same copy. Each one is the photograph turned grey
and coloured like the original picture it replaces, measured on Geffen's own pictures, then aged a little:
broad patches and rain runs. Nothing new is downloaded. Needs Pillow only; the same input gives the same pictures.
"""
import pathlib
import sys

from PIL import Image

from grade_payon import blotches, streaks
from grade_west import colour

# name: (photograph in MADE, mean colour of the original pictures, contrast, saturation, size, broad, rain)
SPECS = {
    # The mauve slates of every roof (gemin01_04, gemin02_05, gedam02_01: about 110, 86, 96). roof_slate is already laid
    # out as rows of slates by grade_west.py; the rows stay where they are, so kit.ROOF_ATLAS holds for it too.
    "gef_slate": ("roof_slate", (120, 92, 105), 1.15, 1.0, 2048, 0.12, 0.0),
    # The lilac-grey stone of the plinths and string courses (the bluish rows in gemin01_01, gedam03_01).
    "gef_lilac": ("blocks", (128, 122, 142), 1.05, 1.0, 1024, 0.14, 0.2),
    # The tower's pale, faintly pink stone (getop_01..11: about 140, 129, 127).
    "gef_tower": ("castle_stone", (178, 166, 162), 1.0, 1.0, 2048, 0.12, 0.25),
}


def grade(made, folder, name, spec):
    source, wanted, contrast, saturation, size, broad, rain = spec
    image = Image.open(made / f"{source}_color.jpg").convert("L").convert("RGB")
    if image.width != size:
        image = image.resize((size, size), Image.LANCZOS)
    image = colour(image, wanted, contrast, saturation)
    image = blotches(image, len(name), broad)
    if rain:
        image = streaks(image, len(name) * 3, rain)
    image = colour(image, wanted, 1.0, 1.0)
    image.save(folder / f"{name}_color.jpg", quality=92)
    for kind in ("normal", "arm"):
        path = made / f"{source}_{kind}.jpg"
        if path.exists():
            Image.open(path).convert("RGB").resize((min(size, 1024),) * 2, Image.LANCZOS).save(folder / f"{name}_{kind}.jpg", quality=92)
    print("GRADED", name, "from", source, size)


def main():
    made, folder = (pathlib.Path(a) for a in sys.argv[1:3])
    folder.mkdir(parents=True, exist_ok=True)
    for name, spec in SPECS.items():
        grade(made, folder, name, spec)


if __name__ == "__main__":
    main()
