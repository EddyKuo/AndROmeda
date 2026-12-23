"""Make Aldebaran's pictures from the downloads: pale ashlar, sage trim, pale flagstones, and fish-scale slates.

python grade_aldebaran.py DOWNLOADS FOLDER [NAME ...]

DOWNLOADS holds the Poly Haven sets of textures.json under their short names (castle_ashlar_color.jpg ...).
Each stone is the photograph coloured like the old picture, with broad changes of tone (grade_west.stone), at 2048
so that the town stays within its memory. The slates are drawn: Poly Haven has no fish-scale roof, so the scales are
cut out of the slate photograph (roof_slates) and laid in courses, each row of the picture one course, every other
row shifted by half a scale; prontera/kit.py's courses() then gives each course of a roof one row (ROOF_ATLAS in
aldebaran/kit.py). Needs Pillow only; the same input gives the same pictures.
"""
import math
import pathlib
import random
import sys

from PIL import Image, ImageChops, ImageDraw, ImageFilter

import grade_west

SIZE = 1024  # 1K is enough at the distance the town is seen from, and keeps the pictures under 1 GiB
grade_west.SIZE, grade_west.HALF_SIZE = SIZE, SIZE // 2

# name: (download, mean colour, contrast, saturation, broad variation); the colours are the old pictures' (see notes)
STONES = {
    "ald_stone": ("castle_ashlar", (190, 192, 186), 0.62, 0.2, 0.1),   # walls (alde_entrance01, alde-clock5)
    "ald_trim": ("blocks", (122, 142, 128), 0.95, 0.6, 0.14),           # the sage frames and bands (alde_entrance06)
    "ald_marble": ("rock", (182, 186, 186), 0.8, 0.08, 0.08),          # balustrades, caps (alde-house5, alde-brg3)
    "ald_flags": ("rubble", (176, 178, 177), 0.95, 0.15, 0.12),         # the bridges' flagstones (alde-brg1)
    "ald_planks": ("dark_planks", (96, 128, 130), 1.0, 0.55, 0.10),     # painted chairs and boards (alde_para01)
}
ROWS, ACROSS = 16, 16          # courses in the slate picture; scales in one course across it
SLATE = (122, 138, 154)        # the scales' mean colour (alde_entrance06's roof)


def slates(source, folder):
    """The fish-scale atlas: colour, relief and roughness."""
    rng = random.Random(41)
    photo = Image.open(source / "roof_slates_color.jpg").convert("RGB").resize((SIZE, SIZE), Image.LANCZOS)
    # Only the stone's grain: the photograph's own rectangular slates are blurred away.
    photo = grade_west.colour(photo.filter(ImageFilter.GaussianBlur(3)), SLATE, 0.9, 0.6)
    row, wide = SIZE // ROWS, SIZE // ACROSS
    r = wide / 2 - 2
    tone = [Image.new("L", (SIZE, SIZE), 78) for _ in range(3)]   # red, green, blue gain of each scale, 128 = 1
    height = Image.new("L", (SIZE, SIZE), 40)
    pens = [ImageDraw.Draw(t) for t in tone]
    rise = ImageDraw.Draw(height)
    for j in range(ROWS):
        top, bottom = j * row, (j + 1) * row
        shift = (j % 2) * wide // 2
        for i in range(-1, ACROSS + 1):
            left = i * wide + shift
            cx = left + wide / 2
            age = rng.random()
            k = rng.uniform(0.82, 1.12) * (0.78 if age > 0.9 else 1.0)
            tint = (k * rng.uniform(0.96, 1.04), k * rng.uniform(0.97, 1.03), k * rng.uniform(0.95, 1.06))
            if age < 0.08:  # a few greener, lichened ones
                tint = (tint[0] * 0.95, tint[1] * 1.05, tint[2] * 0.88)
            shape = [(left + 2, top), (left + wide - 2, top), (left + wide - 2, bottom - r - 2)]
            arc = [(cx + r * math.cos(a / 16 * 3.14159), bottom - r - 2 + r * math.sin(a / 16 * 3.14159))
                   for a in range(0, 17)]
            shape += arc + [(left + 2, bottom - r - 2)]
            for pen, t in zip(pens, tint):
                pen.polygon(shape, fill=max(0, min(255, round(128 * t))))
                # Darker where the course above covers it, and a shadow line round its rounded edge.
                pen.rectangle([left + 2, top, left + wide - 2, top + row * 0.22], fill=max(0, min(255, round(104 * t))))
                pen.line(arc, fill=max(0, min(255, round(84 * t))), width=3)
            # Higher toward the rounded lower edge, which stands proud of the course below.
            for s in range(6):
                inset = s * 2.5
                level = 150 + s * 14
                rise.polygon([(x + (inset if x < cx else -inset), y - inset * 0.5) for x, y in shape], fill=level)
    gains = Image.merge("RGB", [t.point(lambda v: min(255, v * 2)) for t in tone])
    color = ImageChops.multiply(photo, gains)
    # Broad weathering: darker streaks down the roof and paler, dusty patches.
    streaks = grade_west.clouds(SIZE, 5, (4, 9)).resize((SIZE // 16, SIZE)).resize((SIZE, SIZE), Image.BICUBIC)
    color = ImageChops.multiply(color, Image.merge("RGB", [streaks.point(lambda v: max(0, min(255, 200 + (v - 128))))] * 3))
    color = grade_west.colour(color, SLATE, 1.0, 1.0).point(lambda v: min(v, 215))
    color.save(folder / "ald_slate_color.jpg", quality=92)
    small = height.filter(ImageFilter.GaussianBlur(1.5)).resize((SIZE // 2, SIZE // 2), Image.LANCZOS)
    dx = small.filter(ImageFilter.Kernel((3, 3), (-1, 0, 1, -2, 0, 2, -1, 0, 1), 1, 128))
    dy = small.filter(ImageFilter.Kernel((3, 3), (-1, -2, -1, 0, 0, 0, 1, 2, 1), 1, 128))
    # Normal map: x to the right, y up (rows of the picture run down, so dy turns over).
    nx = dx.point(lambda v: max(0, min(255, 128 - (v - 128) * 2)))
    ny = dy.point(lambda v: max(0, min(255, 128 + (v - 128) * 2)))
    Image.merge("RGB", (nx, ny, Image.new("L", nx.size, 235))).save(folder / "ald_slate_normal.jpg", quality=92)
    ao = small.point(lambda v: max(0, min(255, 120 + v)))
    rough = grade_west.clouds(SIZE // 2, 23).point(lambda v: max(0, min(255, 150 + (v - 128) // 2)))
    Image.merge("RGB", (ao, rough, Image.new("L", ao.size, 0))).save(folder / "ald_slate_arm.jpg", quality=92)
    return f"ald_slate: {ROWS} courses of {ACROSS} scales"


CLOTHS = {"ald_cloth_blue": (104, 136, 176), "ald_cloth_cream": (206, 196, 174), "ald_cloth_white": (226, 224, 218),
          "ald_cloth_check": (214, 196, 196)}


def cloth(folder, name, rgb, size=512):
    """Woven canvas, drawn here: threads both ways, a few thicker ones, and broad fading; with its relief."""
    rng = random.Random(name)
    threads = 128
    weave = Image.new("L", (size, size), 128)
    draw = ImageDraw.Draw(weave)
    step = size / threads
    for i in range(threads):
        a = rng.randint(-14, 14) + (18 if rng.random() < 0.06 else 0)
        draw.line([(0, i * step + step / 2), (size, i * step + step / 2)], fill=128 + a, width=max(1, int(step * 0.6)))
        b = rng.randint(-14, 14)
        for j in range(threads):  # over and under: every other crossing the upright thread shows
            if (i + j) % 2:
                draw.rectangle([j * step, i * step, j * step + step * 0.55, i * step + step], fill=128 + b + 10)
    weave = weave.filter(ImageFilter.GaussianBlur(0.6))
    broad = grade_west.clouds(size, 5).point(lambda v: int(128 + (v - 128) * 0.5))
    light = ImageChops.add(ImageChops.subtract(weave, Image.new("L", (size, size), 128)), broad)
    color = Image.merge("RGB", [light.point(lambda v, c=c: max(0, min(255, int(c * v / 128)))) for c in rgb])
    if name.endswith("check"):  # the napkin: wine-red bands both ways over the cloth, darker where they cross
        bands = Image.new("L", (size, size), 255)
        d = ImageDraw.Draw(bands)
        for k in range(4):
            for w, shade in ((size // 10, 150), (size // 40, 110)):
                c = k * size // 4 + size // 8
                d.rectangle([c - w // 2, 0, c + w // 2, size], fill=shade)
        across = bands.transpose(Image.Transpose.ROTATE_90)
        both = ImageChops.multiply(bands, across)
        wine = Image.new("RGB", (size, size), (140, 52, 70))
        color = Image.composite(color, ImageChops.multiply(color, wine.point(lambda v: min(255, v + 60))), both)
    color.save(folder / f"{name}_color.jpg", quality=92)
    height = weave
    dx = height.filter(ImageFilter.Kernel((3, 3), (-1, 0, 1, -2, 0, 2, -1, 0, 1), 1, 128))
    dy = height.filter(ImageFilter.Kernel((3, 3), (-1, -2, -1, 0, 0, 0, 1, 2, 1), 1, 128))
    Image.merge("RGB", (dx, dy, Image.new("L", (size, size), 255))).save(folder / f"{name}_normal.jpg", quality=92)
    return f"{name}: cloth"


def main():
    source, folder = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2])
    wanted = set(sys.argv[3:])
    folder.mkdir(parents=True, exist_ok=True)
    for name, spec in STONES.items():
        if not wanted or name in wanted:
            print(grade_west.stone(source, folder, name, spec))
    if not wanted or "ald_slate" in wanted:
        print(slates(source, folder))
    for name, rgb in CLOTHS.items():
        if not wanted or name in wanted:
            print(cloth(folder, name, rgb))


if __name__ == "__main__":
    main()
