"""Make Rachel's materials from CC0 photographs already in the textures folder, coloured like the original pictures.

python grade_rachel.py FOLDER

FOLDER is a copy of textures/made (with the photographs of grade_west.py and fetch_textures.py). For each name below
the photograph's colour picture is scaled channel by channel to the original picture's mean colour (measured on the
game's pictures: the wall rc_ow001, the coping rc_ow008, the domes rc_ow007, the boards rc_wall013)
and its saturation set; relief and roughness are copied. Vertex tints cannot do this:
the renderer clamps them at 1, and these colours are lighter than the photographs. Needs Pillow only.
"""
import pathlib
import sys

from PIL import Image, ImageEnhance, ImageStat

# name: (photograph, mean colour in sRGB, saturation, largest side)
GRADES = {
    "rc_wall": ("castle_stone", (172, 149, 121), 0.75, 2048),
    "rc_cap": ("lime_wall", (187, 177, 157), 0.8, 1024),
    "rc_dome": ("stone", (157, 166, 180), 0.55, 1024),
    "rc_boards": ("deck", (157, 141, 117), 0.55, 1024),
}


def small(image, side):
    if max(image.size) <= side:
        return image
    k = side / max(image.size)
    return image.resize((round(image.size[0] * k), round(image.size[1] * k)), Image.LANCZOS)


def picture(folder, name, kind):
    for suffix in (".jpg", ".png"):
        path = folder / f"{name}_{kind}{suffix}"
        if path.exists():
            return path
    return None


def main(folder):
    folder = pathlib.Path(folder)
    for name, (source, target, saturation, side) in GRADES.items():
        color = small(Image.open(picture(folder, source, "color")).convert("RGB"), side)
        color = ImageEnhance.Color(color).enhance(saturation)
        mean = ImageStat.Stat(color).mean
        bands = [band.point(lambda v, k=t / max(m, 1): min(255, round(v * k))) for band, m, t in zip(color.split(), mean, target)]
        Image.merge("RGB", bands).save(folder / f"{name}_color.jpg", quality=92)
        for kind in ("normal", "arm"):
            path = picture(folder, source, kind)
            if path is not None:
                small(Image.open(path).convert("RGB"), side).save(folder / f"{name}_{kind}.jpg", quality=92)
        print("GRADED", name, "from", source, [round(m) for m in mean], "->", target)


if __name__ == "__main__":
    main(sys.argv[1])
