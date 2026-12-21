"""Make the pictures the city is built with from the downloaded ones.

python grade_textures.py DOWNLOADS FOLDER

The photographs are 2K and grey next to the game's painted sprites, so each is
reduced to what the game camera can show, its colours lifted, and some get a
colour of their own (red lacquer over wood grain, white wash over plaster).
"""
import concurrent.futures
import pathlib
import sys

from PIL import Image, ImageEnhance, ImageStat

# name: (download, size, mean colour wanted or None, how far towards it, contrast, saturation)
PICTURES = {
    "white_wall": ("plaster", 1024, (182, 172, 150), 1.0, 1.2, 0.8),
    "ochre_wall": ("old_plaster", 1024, (164, 142, 104), 1.0, 1.0, 0.8),
    "red_wood": ("wood", 1024, (96, 48, 38), 1.0, 1.25, 0.85),
    "brown_wood": ("wood", 1024, (92, 66, 46), 1.0, 1.35, 0.9),
    "dark_wood": ("dark_planks", 1024, (84, 62, 48), 0.8, 1.1, 1.0),
    "planks": ("brown_planks", 1024, (104, 80, 58), 1.0, 1.35, 0.8),
    "deck": ("deck", 1024, (108, 84, 62), 1.0, 1.35, 0.8),
    "blocks": ("blocks", 1024, (146, 140, 122), 1.0, 1.0, 0.9),
    "rubble": ("rubble", 1024, (150, 134, 102), 1.0, 1.0, 0.9),
    "paving": ("paving", 1024, (122, 113, 94), 1.0, 1.1, 0.9),
    "cobble": ("cobble", 1024, (160, 152, 140), 0.8, 1.0, 0.9),
    "stone": ("rock", 1024, (150, 144, 126), 1.0, 1.0, 0.9),
    "thatch": ("thatch", 1024, (146, 128, 98), 1.0, 1.4, 0.65),
    "bamboo": ("bamboo", 1024, (160, 144, 104), 1.0, 1.1, 1.1),
    "bamboo_green": ("bamboo", 1024, (112, 136, 62), 1.0, 1.0, 1.0),
    "woven": ("woven", 1024, (182, 150, 102), 0.7, 1.0, 1.0),
    "pine_bark": ("pine_bark", 1024, (116, 84, 64), 0.8, 1.0, 1.0),
    "bark": ("bark", 1024, (124, 106, 86), 0.8, 1.0, 1.0),
    "old_bark": ("old_bark", 1024, (112, 98, 72), 0.6, 1.0, 1.0),
    "grass_ground": ("meadow", 2048, (62, 94, 48), 1.0, 0.95, 1.0),
    "moss_ground": ("turf", 2048, (56, 84, 36), 1.0, 0.85, 1.0),
    "leaf_ground": ("leaves", 2048, (110, 104, 62), 0.7, 0.9, 1.0),
    "path_ground": ("path", 2048, (124, 114, 66), 1.0, 1.1, 0.85),
    "earth_ground": ("earth", 2048, (126, 113, 68), 1.0, 1.15, 0.85),
    "cliff": ("cliff", 2048, (112, 112, 86), 1.0, 1.35, 0.7),
    # Prontera and the other western towns
    "cream_brick": ("small_brick", 1024, (184, 168, 134), 1.0, 1.1, 0.75),
    "castle_stone": ("block_brick", 1024, (172, 158, 138), 1.0, 1.15, 0.8),
    "church_stone": ("rough_brick", 1024, (134, 124, 112), 1.0, 1.1, 0.7),
    "timber": ("dark_planks", 1024, (74, 55, 42), 1.0, 1.15, 0.9),
    "lime_wall": ("plaster", 1024, (186, 174, 148), 1.0, 1.3, 0.8),
    "carved": ("rock", 1024, (166, 154, 132), 1.0, 1.0, 0.8),
    "roof_brown": ("rock", 1024, (116, 84, 62), 1.0, 1.1, 0.8),
    "roof_orange": ("rock", 1024, (152, 84, 46), 1.0, 1.2, 1.0),
    "roof_slate": ("rock", 1024, (84, 112, 144), 1.0, 1.2, 1.0),
    "roof_copper": ("rock", 1024, (76, 138, 140), 1.0, 1.2, 1.0),
    "mossy_rock": ("mossy_rock", 2048, (126, 130, 102), 0.8, 1.1, 0.9),
}


def grade(source, folder, name, spec):
    download, size, wanted, amount, contrast, saturation = spec
    image = Image.open(source / f"{download}_color.jpg").convert("RGB").resize((size, size), Image.LANCZOS)
    if wanted:
        scale = [1 + (w / max(m, 1) - 1) * amount for w, m in zip(wanted, ImageStat.Stat(image).mean)]
        image = Image.merge("RGB", [band.point(lambda v, k=k: min(255, int(v * k + 0.5)))
                                    for band, k in zip(image.split(), scale)])
    image = ImageEnhance.Color(ImageEnhance.Contrast(image).enhance(contrast)).enhance(saturation)
    image.save(folder / f"{name}_color.jpg", quality=90)
    for kind in ("normal", "arm"):
        # Relief and roughness can be half as fine as the colour.
        Image.open(source / f"{download}_{kind}.jpg").convert("RGB").resize((size // 2, size // 2), Image.LANCZOS).save(
            folder / f"{name}_{kind}.jpg", quality=90)


def main():
    source, folder = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2])
    folder.mkdir(parents=True, exist_ok=True)
    with concurrent.futures.ThreadPoolExecutor() as pool:
        for job in [pool.submit(grade, source, folder, name, spec) for name, spec in PICTURES.items()]:
            job.result()
    print(len(PICTURES), "sets in", folder)


if __name__ == "__main__":
    main()
