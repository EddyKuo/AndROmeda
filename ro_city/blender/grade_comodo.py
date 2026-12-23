"""Make the pictures of Comodo's boardwalks, piles and ground (comodo/boardwalk.py, comodo/floor.py) from the
Poly Haven downloads.

python grade_comodo.py DOWNLOADS FOLDER

DOWNLOADS holds the sets of textures.json (fetch_textures.py) named below: old_planks_02 (deck), bark_willow_02
(bark), rock_boulder_dry (rock), forrest_ground_01 (grass) and sand_01 (moc_sand). FOLDER is where the new pictures
go (a copy of the pictures all towns share, README.md). Each photograph is coloured like the original picture it stands for (the
means were measured on the twRO pictures, without their cut-out parts), then aged for the sea air: broad sun-bleached
and darker patches, and on the wood a few dark streaks where the spray runs down. Needs Pillow only; the same input
gives the same pictures.
"""
import pathlib
import sys

from PIL import Image

from grade_payon import blotches, streaks
from grade_west import colour

# name: (download, mean colour, contrast, saturation, colour size, broad patches, streaks)
PHOTOS = {
    "cmd_planks": ("deck", (160, 136, 106), 1.3, 0.9, 1024, 0.2, 0.12),   # cmd_w01: the boardwalks' planks (a bit light: boards are tinted down)
    "cmd_pile": ("bark", (128, 110, 88), 1.1, 0.75, 1024, 0.14, 0.12),      # b_pillar: the driftwood piles
    "cmd_sand": ("moc_sand", (224, 206, 176), 0.9, 0.8, 2048, 0.05, 0.0),   # 해변모래바닥01: the pale beach
    "cmd_rock": ("rock", (172, 160, 128), 1.1, 0.8, 2048, 0.10, 0.0),       # 코모도절벽: the cave's pale rock
    "cmd_grass": ("grass", (132, 126, 74), 1.0, 1.0, 1024, 0.10, 0.0),      # 해변풀바닥: the hill's dry grass
}


def main(source, folder):
    source, folder = pathlib.Path(source), pathlib.Path(folder)
    for name, (download, wanted, contrast, saturation, size, broad, rain) in PHOTOS.items():
        image = Image.open(source / f"{download}_color.jpg").convert("RGB").resize((size, size), Image.LANCZOS)
        image = colour(image, wanted, contrast, saturation)
        if broad:
            image = blotches(image, len(name) * 11, broad)
        if rain:
            image = streaks(image, len(name) * 5, rain)
        image = colour(image, wanted, 1.0, 1.0)
        image.save(folder / f"{name}_color.jpg", quality=90)
        for kind in ("normal", "arm"):
            Image.open(source / f"{download}_{kind}.jpg").convert("RGB").resize((1024, 1024), Image.LANCZOS).save(
                folder / f"{name}_{kind}.jpg", quality=90)
        print("MADE", name)


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    main(*sys.argv[1:])
