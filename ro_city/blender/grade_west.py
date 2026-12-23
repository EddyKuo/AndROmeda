"""Make the 4K roof and stone pictures of the western towns (Prontera) from the downloads.

python grade_west.py DOWNLOADS FOLDER [NAME ...]

Roofs: the photograph's rows of tiles are found and laid out again as an atlas of
equal rows, so that prontera/kit.py can give each course of a roof exactly one
row of real tiles (ROOF_ATLAS there holds the rows and their width). Stone: the
photograph is coloured like the old picture and given broad changes of colour and
roughness that repeat only with the picture. Colour 4096, relief and roughness 2048.
Needs Pillow only; the same input gives the same pictures.
"""
import cmath
import concurrent.futures
import math
import pathlib
import random
import sys

from PIL import Image, ImageChops, ImageEnhance, ImageFilter, ImageStat

SIZE, HALF_SIZE = 4096, 2048

# name: (download, mean colour, contrast, saturation, rows: (first usable row of pixels, rows wanted))
ROOFS = {
    # Clay for the brown and orange roofs; kit.py tints it to each (ALIAS there).
    "roof_clay": ("roof_clay", (152, 88, 62), 1.1, 0.45, (0, 8)),
    # Slate for the blue roofs, rows below the ridge band at the top of the photo.
    "roof_slate": ("roof_slates", (84, 112, 144), 1.25, 1.0, (330, 24)),
}
# name: (download, mean colour, contrast, saturation, broad variation)
STONES = {
    "castle_stone": ("castle_brick", (178, 160, 132), 0.9, 0.40, 0.16),
}


def noise(size, cells, seed):
    """Soft grey noise that repeats without a seam."""
    rng = random.Random(seed)
    small = Image.new("L", (cells, cells))
    small.putdata([rng.randint(0, 255) for _ in range(cells * cells)])
    wide = Image.new("L", (cells * 3, cells * 3))
    for i in range(3):
        for j in range(3):
            wide.paste(small, (i * cells, j * cells))
    return wide.resize((size * 3, size * 3), Image.BICUBIC).crop((size, size, size * 2, size * 2))


def clouds(size, seed, octaves=(3, 6, 13)):
    out = Image.new("L", (size, size), 128)
    for i, cells in enumerate(octaves):
        out = Image.blend(out, noise(size, cells, seed * 31 + i), 1 / (i + 1.6))
    return out


def colour(image, wanted, contrast, saturation):
    scale = [w / max(m, 1) for w, m in zip(wanted, ImageStat.Stat(image).mean)]
    image = Image.merge("RGB", [band.point(lambda v, k=k: min(255, int(v * k + 0.5))) for band, k in zip(image.split(), scale)])
    image = ImageEnhance.Color(ImageEnhance.Contrast(image).enhance(contrast)).enhance(saturation)
    # Contrast and saturation move the mean a little; put it back.
    scale = [w / max(m, 1) for w, m in zip(wanted, ImageStat.Stat(image).mean)]
    return Image.merge("RGB", [band.point(lambda v, k=k: min(255, int(v * k + 0.5))) for band, k in zip(image.split(), scale)])


def profile(image, top):
    """The mean darkness of each row of pixels from `top` down."""
    grey = image.convert("L").crop((0, top, image.width, image.height)).resize((1, image.height - top), Image.BOX)
    return list(grey.get_flattened_data())


def row_lines(ao, top, rows_wanted):
    """Where one row of tiles ends and the next begins: the dark line under each lower edge."""
    values = profile(ao, top)
    n = len(values)
    mean = sum(values) / n
    values = [v - mean for v in values]
    # The strongest repeat near the expected number of rows, then where in it the darkest line falls.
    expected = rows_wanted
    best = max(((abs(sum(v * cmath.exp(-2j * math.pi * k * i / n) for i, v in enumerate(values))), k)
                for k in range(max(2, int(expected * 0.6)), int(expected * 1.6) + 2)))
    period = n / best[1]
    fold = [0.0] * int(period)
    for i, v in enumerate(values):
        fold[int(i % period) % len(fold)] += v
    phase = min(range(len(fold)), key=lambda i: fold[i])
    lines, y = [], top + phase
    while y < ao.height:
        # Each line is moved to the darkest row of pixels near where the repeat puts it.
        near = range(max(top, int(y - period * 0.2)), min(ao.height, int(y + period * 0.2)))
        lines.append(min(near, key=lambda i: values[i - top]) if near else int(y))
        y += period
    return lines, period


def roof(source, folder, name, spec):
    download, wanted, contrast, saturation, (top, rows) = spec
    color = Image.open(source / f"{download}_color.jpg").convert("RGB")
    normal = Image.open(source / f"{download}_normal.jpg").convert("RGB")
    arm = Image.open(source / f"{download}_arm.jpg").convert("RGB")
    ao = arm.split()[0]
    lines, period = row_lines(ao, top, rows)
    seamless = top == 0
    bands = [(a, b) for a, b in zip(lines, lines[1:])]
    if seamless:  # the row that runs over the bottom edge comes back at the top
        bands.append((lines[-1], lines[0] + color.height))
    bands = bands[-rows:]
    height = SIZE // rows

    def atlas(image, size):
        tall = Image.new(image.mode, (image.width, image.height * 2))
        tall.paste(image, (0, 0))
        tall.paste(image, (0, image.height))
        out = Image.new(image.mode, (size, size))
        h = size // rows
        for i, (a, b) in enumerate(bands):
            # Band i from the top of the photo becomes atlas row i from the top.
            out.paste(tall.crop((0, a, image.width, b)).resize((size, h), Image.LANCZOS), (0, i * h))
        return out

    atlas(colour(color, wanted, contrast, saturation), SIZE).save(folder / f"{name}_color.jpg", quality=92)
    atlas(normal, HALF_SIZE).save(folder / f"{name}_normal.jpg", quality=92)
    atlas(arm, HALF_SIZE).save(folder / f"{name}_arm.jpg", quality=92)
    across = color.width / (sum(b - a for a, b in bands) / len(bands))
    return f"{name}: {len(bands)} rows, the picture is {across:.2f} rows wide (row {period:.1f} px)"


def stone(source, folder, name, spec):
    download, wanted, contrast, saturation, broad = spec
    color = colour(Image.open(source / f"{download}_color.jpg").convert("RGB").resize((SIZE, SIZE), Image.LANCZOS),
                   wanted, contrast, saturation)
    # Broad patches, some warmer, some greyer, so one repeat is not one flat tone.
    patches = clouds(SIZE, 7).point(lambda v: int(128 + (v - 128) * 2.2))
    light = patches.point(lambda v: max(0, min(255, int(255 * (1 - broad) + (v - 128) * broad * 2 + broad * 255 * 0.0))))
    color = ImageChops.multiply(color, Image.merge("RGB", [light] * 3))
    warm = clouds(SIZE, 19).point(lambda v: max(0, min(255, (v - 132) * 6)))
    color.paste(ImageChops.multiply(color, Image.new("RGB", (SIZE, SIZE), (255, 242, 224))), (0, 0), warm)
    color = colour(color, wanted, 1.0, 1.0)
    color.save(folder / f"{name}_color.jpg", quality=92)
    Image.open(source / f"{download}_normal.jpg").convert("RGB").resize((HALF_SIZE, HALF_SIZE), Image.LANCZOS).save(
        folder / f"{name}_normal.jpg", quality=92)
    r, g, b = Image.open(source / f"{download}_arm.jpg").convert("RGB").resize((HALF_SIZE, HALF_SIZE), Image.LANCZOS).split()
    # Rougher where it is darker, smoother on the worn light patches.
    g = ImageChops.add(g, patches.resize((HALF_SIZE, HALF_SIZE)).point(lambda v: int((128 - v) * 0.25 + 20)), 1, -20)
    # The photo's occlusion is for deep mortar seen close; from the game's distance it only darkens the wall.
    r = r.point(lambda v: 150 + v * 105 // 255)
    Image.merge("RGB", (r, g, b)).save(folder / f"{name}_arm.jpg", quality=92)
    return f"{name}: stone"


def main():
    source, folder = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2])
    wanted = set(sys.argv[3:])
    folder.mkdir(parents=True, exist_ok=True)
    jobs = [(roof, n, s) for n, s in ROOFS.items()] + [(stone, n, s) for n, s in STONES.items()]
    with concurrent.futures.ThreadPoolExecutor(4) as pool:
        for job in [pool.submit(f, source, folder, n, s) for f, n, s in jobs if not wanted or n in wanted]:
            print(job.result())


if __name__ == "__main__":
    main()
