"""Make Umbala's pictures: weathered planks and poles, bark, golden thatch, rope, and the leaf sheets.

python grade_umbala.py DOWNLOADS PICTURES FOLDER [NAME ...]

DOWNLOADS holds the Poly Haven sets of textures.json under their short names (deck_color.jpg ...); PICTURES is the
folder extract_pictures.py wrote for umbala (ID.png). Each wood, bark and straw is the photograph coloured like the
old picture it stands in for (grade_west.stone: mean colour, contrast, saturation, broad changes of tone), at 1024.
The rope is drawn: three strands twisted round, light on their backs and dark in the grooves. The leaves are the
original's own sheets of ivy (um_leaf, um_leaf1) with a relief from their light and dark, so the town keeps its
heart-shaped leaves. Needs Pillow only; the same input gives the same pictures.
"""
import math
import pathlib
import sys

from PIL import Image, ImageChops, ImageFilter

import grade_west

SIZE = 1024
grade_west.SIZE, grade_west.HALF_SIZE = SIZE, SIZE // 2

# name: (download, mean colour, contrast, saturation, broad variation); the colours are the old pictures' means
WOODS = {
    "um_planks": ("deck", (128, 118, 66), 0.9, 0.75, 0.16),      # the walkways' boards (fr_f, fr_bd02)
    "um_boards": ("dark_planks", (140, 126, 74), 0.95, 0.75, 0.14),   # the round platforms' boards (fr_big_f01..03)
    "um_pole": ("deck", (110, 88, 44), 0.85, 0.7, 0.12),          # the bridges' posts (fr_bd01's post)
    "um_post": ("wood", (84, 60, 32), 1.0, 0.8, 0.12),            # the short posts on the platforms (fr_weapon04)
    "um_bark": ("old_bark", (102, 84, 56), 0.95, 0.6, 0.12),      # the great trees (fr_ch03, fr_tree01's bark)
    "um_thatch": ("thatch", (140, 112, 52), 0.9, 0.85, 0.12),     # the huts' straw (fr_tree02, fr_h01)
}
# The ground's own materials in this town's copy of the pictures (ground.py lays them over the floor by weight):
# the colours of 해변풀바닥 / 해변절벽's grass, pale limestone and tan earth.
GROUND = {
    "grass_ground": ("grass", (112, 121, 59), 0.9, 0.9, 0.14),
    "cliff": ("cliff", (178, 170, 148), 0.85, 0.5, 0.12),
    "earth_ground": ("earth", (145, 130, 82), 0.9, 0.8, 0.12),
    "path_ground": ("path", (140, 126, 80), 0.9, 0.8, 0.12),
}
ROPE = (128, 102, 60)  # fr_weapon07's rope where the light falls (its mean, 84 66 34, includes the drawn shade)
LEAVES = {"um_ivy": 2859, "um_ivy_blue": 2860}  # um_leaf.bmp, um_leaf1.bmp


def rope(folder, name, size=256):
    """Three strands round the rope (u round, v along), each a twist every 0.5 of v."""
    image = Image.new("RGB", (size, size * 2))
    relief = Image.new("RGB", (size, size * 2))
    px, nx = image.load(), relief.load()
    for y in range(size * 2):
        for x in range(size):
            u, v = x / size, y / (size * 2)
            phase = (u * 3 + v * 6) % 1.0          # three strands, six turns down the picture
            back = math.sin(math.pi * phase)        # 0 in the groove, 1 on a strand's back
            fibre = 0.9 + 0.1 * math.sin(2 * math.pi * (u * 40 - v * 90))
            k = (0.35 + 0.75 * back ** 0.6) * fibre
            px[x, y] = tuple(max(0, min(255, int(c * k * 1.15))) for c in ROPE)
            slope = math.cos(math.pi * phase)       # which way the strand's surface tilts across the twist
            nx[x, y] = (int(128 + 90 * slope * 0.8), int(128 + 90 * slope * 0.5), 230)
    image.save(folder / f"{name}_color.jpg", quality=92)
    relief.save(folder / f"{name}_normal.jpg", quality=92)
    return f"{name}: rope"


def leaves(pictures, folder, name, picture):
    """The original's leaf sheet with its cut-out, and a relief from its light and dark."""
    sheet = Image.open(pictures / f"{picture}.png").convert("RGBA").resize((SIZE, SIZE), Image.LANCZOS)
    r, g, b, a = sheet.split()
    a = a.point(lambda v: 255 if v > 110 else 0)
    # The painted outlines are near black; lift them a little towards the leaf, as the towns' other leaves.
    rgb = Image.merge("RGB", (r, g, b))
    soft = rgb.filter(ImageFilter.GaussianBlur(3))
    dark = rgb.convert("L").point(lambda v: 255 if v < 40 else int(max(0, 70 - v) * 255 / 30) if v < 70 else 0)
    rgb = Image.composite(ImageChops.blend(rgb, soft, 0.6), rgb, dark)
    # The bleed: colour under the cut-out from the leaves next to it, so the mipmaps do not darken the edges.
    grown = rgb
    for radius in (2, 4, 8, 16):
        grown = Image.composite(grown, rgb.filter(ImageFilter.GaussianBlur(radius)), a.filter(ImageFilter.MaxFilter(3)))
    Image.merge("RGBA", (*Image.composite(rgb, grown, a).split(), a)).save(folder / f"{name}_color.png")
    grey = rgb.convert("L").resize((SIZE // 2, SIZE // 2), Image.LANCZOS).filter(ImageFilter.GaussianBlur(1))
    dx = ImageChops.subtract(grey.transform(grey.size, Image.AFFINE, (1, 0, 1, 0, 1, 0)), grey, 1, 128)
    dy = ImageChops.subtract(grey.transform(grey.size, Image.AFFINE, (1, 0, 0, 0, 1, 1)), grey, 1, 128)
    nx = dx.point(lambda v: max(0, min(255, 128 - (v - 128) * 3)))
    ny = dy.point(lambda v: max(0, min(255, 128 + (v - 128) * 3)))
    Image.merge("RGB", (nx, ny, Image.new("L", grey.size, 235))).save(folder / f"{name}_normal.jpg", quality=92)
    return f"{name}: leaves of {picture}"


def main():
    source, pictures, folder = (pathlib.Path(a) for a in sys.argv[1:4])
    wanted = set(sys.argv[4:])
    folder.mkdir(parents=True, exist_ok=True)
    for name, spec in {**WOODS, **GROUND}.items():
        if not wanted or name in wanted:
            print(grade_west.stone(source, folder, name, spec))
    if not wanted or "um_rope" in wanted:
        print(rope(folder, "um_rope"))
    for name, picture in LEAVES.items():
        if not wanted or name in wanted:
            print(leaves(pictures, folder, name, picture))


if __name__ == "__main__":
    main()
