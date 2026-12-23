"""Make the pictures of Alberta's hand-made models (alberta/look.py) from the Poly Haven downloads.

python grade_alberta.py FOLDER DOWNLOADS [DOWNLOADS ...]

FOLDER is the picture folder the town is built with (a copy of the pictures all towns share, README.md: the roof is
made from the slate rows grade_west.py left there as roof_slate). DOWNLOADS are folders that hold the
sets of textures.json (fetch_textures.py); each set is looked for in them in turn. Every photograph is
coloured like the original picture it replaces (the mean colours below were measured on the original
pictures, without their windows and shadows), then aged with broad patches and rain streaks: Alberta
lies by the sea, its whitewash is greyed and streaked under the eaves. Needs Pillow only; the same
input gives the same pictures.
"""
import pathlib
import sys

from PIL import Image

from grade_payon import photo, save_maps
from grade_west import colour

# name: (download, mean colour, contrast, saturation, colour size, broad patches, rain)
PHOTOS = {
    "al_wall": ("plaster_4k", (184, 186, 180), 1.05, 0.4, 2048, 0.12, 0.3),     # whitewash of al-h2-w1, al-h1-01
    "al_stone": ("block_brick", (150, 155, 151), 1.05, 0.4, 2048, 0.16, 0.25),    # the grey ashlar of plinths and the lighthouse
    "al_trim": ("plaster", (204, 206, 200), 1.0, 0.4, 1024, 0.08, 0.15),          # window surrounds, cornices
    "al_quay": ("small_brick", (176, 178, 176), 1.0, 0.35, 2048, 0.14, 0.0),     # the quay's kerb, the crane's foot (al-crn1)
    "al_hull": ("deck_4k", (124, 90, 63), 1.25, 0.85, 2048, 0.14, 0.15),          # the ship's sides (al-ship1, al-ship4)
    "al_deck": ("planks_4k", (138, 108, 76), 1.25, 0.8, 2048, 0.12, 0.0),         # the ship's deck (al-ship2, al-ship3)
    "al_blue_wood": ("brown_planks", (58, 88, 135), 1.1, 0.9, 1024, 0.14, 0.2),  # doors, shutters, fences (al-door, al-fen)
    "al_brown_wood": ("wood", (92, 64, 44), 1.3, 0.9, 1024, 0.12, 0.1),           # window frames, the brown door
    "al_crane": ("blue_metal", (62, 80, 108), 1.05, 0.9, 1024, 0.1, 0.25),        # the crane's steel (al-crn2)
    "al_red_metal": ("blue_metal", (128, 62, 38), 1.0, 0.8, 1024, 0.1, 0.2),      # the crane's cab (al-crn2)
    "al_steel": ("blue_metal", (118, 122, 126), 1.0, 0.05, 1024, 0.1, 0.1),       # the quay's bollards (al-door's grey part)
}
ROOFS = {  # the slate rows of roof_slate (grade_west.py), coloured: name: mean colour
    "al_roof": (112, 133, 160),       # al-h2-r, al-h1-02: the light blue of the houses
    "al_roof_dark": (62, 82, 110),    # al-inn-r, albdo-04: the inn's and the big houses' deep blue
}


def find(downloads, name):
    for folder in downloads:
        if (folder / f"{name}_color.jpg").exists():
            return folder
    raise SystemExit(f"{name}: not in {', '.join(map(str, downloads))}; run fetch_textures.py")


def main(folder, *downloads):
    folder, downloads = pathlib.Path(folder), [pathlib.Path(d) for d in downloads]
    for name, (download, wanted, contrast, saturation, size, broad, rain) in PHOTOS.items():
        source = find(downloads, download)
        image = photo(source, folder, name, download, wanted, contrast, saturation, size, broad, rain)
        image.save(folder / f"{name}_color.jpg", quality=92)
        save_maps(source, download, folder, name, 1024)
        print("PICTURE", name, "from", download)
    slate = Image.open(folder / "roof_slate_color.jpg").convert("RGB")
    slate = slate.resize((slate.width // 2, slate.height // 2), Image.LANCZOS)  # 2K: the roofs are many, the screen small
    for name, wanted in ROOFS.items():
        colour(slate, wanted, 1.05, 1.0).save(folder / f"{name}_color.jpg", quality=92)
        for kind in ("normal", "arm"):
            Image.open(folder / f"roof_slate_{kind}.jpg").convert("RGB").resize(slate.size, Image.LANCZOS).save(
                folder / f"{name}_{kind}.jpg", quality=92)
        print("PICTURE", name, "from roof_slate")


if __name__ == "__main__":
    if len(sys.argv) < 3:
        sys.exit(__doc__)
    main(*sys.argv[1:])
