"""Make the pictures of Morocc's buildings and ground (morocc/kit.py, morocc/floor.py) from the Poly Haven downloads.

python grade_morocc.py DOWNLOADS FOLDER [SOURCE.glb REFINED]

DOWNLOADS holds the sets of textures.json (fetch_textures.py): the moc_* ones and the payon/prontera ones named
below; FOLDER is where the new pictures go (a copy of the pictures all towns share, README.md). Each photograph is coloured like
the original picture it stands for (the means were measured on the twRO pictures, without windows and joints),
then aged for the desert: broad sun-bleached and darker patches and a few rain marks (the sand at the foot of
the walls is builder.GRIME's). With SOURCE.glb (morocc_original.glb of ro_city_export) and REFINED (refine_pictures.py), the refined copy of each
of the map's own pictures is put beside them as moc_pic<id>, for the walls kept as the original drew them (kit.py).
The window panes and the door planks are drawn here. Needs Pillow only;
the same input gives the same pictures.
"""
import json
import pathlib
import random
import shutil
import struct
import sys

from PIL import Image, ImageDraw

from grade_payon import blotches, streaks
from grade_west import colour

# name: (download, mean colour, contrast, saturation, colour size, broad patches, rain marks)
PHOTOS = {
    "moc_sandstone": ("moc_sandstone", (158, 132, 96), 1.1, 0.95, 2048, 0.14, 0.12),   # the castle's dressed blocks
    "moc_plaster": ("clay_plaster", (171, 158, 124), 1.15, 0.85, 2048, 0.12, 0.10),     # the houses' lime and mud render
    "moc_plaster_dark": ("clay_plaster", (132, 114, 84), 1.15, 0.9, 1024, 0.14, 0.12),   # the older houses (moh2-*)
    "moc_canvas": ("moc_canvas", (196, 184, 150), 1.6, 0.6, 1024, 0.10, 0.0),          # the tents' sun-faded cloth
    "moc_cracks": ("moc_cracks", (186, 160, 120), 1.0, 0.9, 2048, 0.10, 0.0),           # dry earth and worn slabs
    "moc_sand": ("moc_sand", (204, 170, 118), 1.05, 1.0, 2048, 0.08, 0.0),              # the sand under everything
}


def slate(folder):
    """moc_slate: the west's slate (roof_slate, already in the folder) in the old roofs' warm grey-brown."""
    image = Image.open(folder / "roof_slate_color.jpg").convert("RGB")
    grey = image.convert("L").convert("RGB")
    image = Image.blend(image, grey, 0.7)
    mean = [sum(i * n for i, n in enumerate(image.getchannel(c).histogram())) / (image.width * image.height) for c in range(3)]
    want = (118, 108, 84)
    image = Image.merge("RGB", [image.getchannel(c).point(lambda v, k=want[c] / mean[c]: min(255, int(v * k))) for c in range(3)])
    image.save(folder / "moc_slate_color.jpg", quality=92)
    for kind in ("normal", "arm"):
        shutil.copyfile(folder / f"roof_slate_{kind}.jpg", folder / f"moc_slate_{kind}.jpg")


def panes(folder):
    """lattice_moc_window: dark glass in a wooden grid of two by three; the viewer lights its light parts at night."""
    w, h = 256, 384
    image = Image.new("RGB", (w, h))
    d = ImageDraw.Draw(image)
    for y in range(h):  # the sky's reflection, brighter above
        k = y / h
        d.line([(0, y), (w, y)], fill=(int(70 - 30 * k), int(66 - 28 * k), int(60 - 26 * k)))
    bar, wood = 14, (58, 40, 26)
    for x in (0, w // 2 - bar // 2, w - bar):
        d.rectangle([x, 0, x + bar, h], fill=wood)
    for y in (0, h // 3 - bar // 2, 2 * h // 3 - bar // 2, h - bar):
        d.rectangle([0, y, w, y + bar], fill=wood)
    image.save(folder / "lattice_moc_window_color.jpg", quality=92)


def planks(folder):
    """moc_door: upright boards, weathered, with two iron straps."""
    w, h = 256, 512
    rng = random.Random(7)
    image = Image.new("RGB", (w, h))
    d = ImageDraw.Draw(image)
    x = 0
    while x < w:
        board = rng.randint(36, 52)
        base = rng.randint(78, 100)
        for y in range(h):
            g = base + rng.randint(-6, 6)
            d.line([(x, y), (x + board, y)], fill=(g, int(g * 0.72), int(g * 0.5)))
        d.line([(x, 0), (x, h)], fill=(30, 20, 14), width=3)
        x += board
    for y in (int(h * 0.2), int(h * 0.75)):
        d.rectangle([0, y, w, y + 12], fill=(40, 36, 34))
    image.save(folder / "moc_door_color.jpg", quality=92)


def kept(source, refined, folder):
    """The refined copies of the map's own pictures, as moc_pic<id>."""
    data = pathlib.Path(source).read_bytes()
    size = struct.unpack_from("<I", data, 12)[0]
    doc = json.loads(data[20:20 + size])
    labels = pathlib.Path(__file__).parent / "labels"
    ids = {e["name"]: e["id"] for e in json.loads((labels / "index.json").read_text(encoding="utf-8"))}
    count = 0
    for image in doc.get("images", []):
        number = ids.get(image.get("name"))
        if number is None:
            continue
        for kind in ("color", "normal", "glow"):
            for end in ("png", "jpg"):
                path = pathlib.Path(refined) / f"{number}_{kind}.{end}"
                if path.exists():
                    shutil.copyfile(path, folder / f"moc_pic{number}_{kind}.{end}")
                    count += 1
    print("KEPT", count, "pictures")


def main(source, folder, original=None, refined=None):
    source, folder = pathlib.Path(source), pathlib.Path(folder)
    for name, (download, wanted, contrast, saturation, size, broad, rain) in PHOTOS.items():
        image = Image.open(source / f"{download}_color.jpg").convert("RGB").resize((size, size), Image.LANCZOS)
        image = colour(image, wanted, contrast, saturation)
        image = blotches(image, len(name) * 7, broad)
        if rain:
            image = streaks(image, len(name) * 3, rain)
        image = colour(image, wanted, 1.0, 1.0)
        image.save(folder / f"{name}_color.jpg", quality=92)
        for kind in ("normal", "arm"):
            Image.open(source / f"{download}_{kind}.jpg").convert("RGB").resize((1024, 1024), Image.LANCZOS).save(
                folder / f"{name}_{kind}.jpg", quality=92)
        print("MADE", name)
    panes(folder)
    planks(folder)
    slate(folder)
    if original:
        kept(original, refined, folder)


if __name__ == "__main__":
    if len(sys.argv) not in (3, 5):
        sys.exit(__doc__)
    main(*sys.argv[1:])
