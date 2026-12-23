"""Make the pictures of Payon's buildings (payon_look.py) from the Poly Haven downloads.

python grade_payon.py DOWNLOADS MADE FOLDER [NAME ...]

DOWNLOADS holds the 4K sets of textures.json (fetch_textures.py), MADE the pictures
make_textures.py drew (lattices and the gate door are taken from there and given
real wood grain), FOLDER is where the new pictures go. Each photograph is coloured
like the picture it replaces, then aged: broad patches, rain streaks running down,
and for some chips, moss or straw. The grey roof tiles have no photograph on Poly
Haven; they are drawn here with the grain of a stone photograph (rock_4k).
The fringe of straw ends under a thatch hem is cut out of the thatch photograph.
Needs Pillow only; the same input gives the same pictures.
"""
import concurrent.futures
import math
import pathlib
import random
import sys

from PIL import Image, ImageChops, ImageDraw, ImageEnhance, ImageFilter, ImageStat

from grade_west import clouds, colour


def stretched(size, cells, seed):
    """Soft noise that repeats without a seam, cells = (across, down)."""
    w, h = size
    nx, ny = cells
    rng = random.Random(seed)
    small = Image.new("L", (nx, ny))
    small.putdata([rng.randint(0, 255) for _ in range(nx * ny)])
    wide = Image.new("L", (nx * 3, ny * 3))
    for i in range(3):
        for j in range(3):
            wide.paste(small, (i * nx, j * ny))
    return wide.resize((w * 3, h * 3), Image.BICUBIC).crop((w, h, w * 2, h * 2))


def multiply(image, grey):
    return ImageChops.multiply(image, Image.merge("RGB", [grey] * 3))


def blotches(image, seed, amount):
    """Broad lighter and darker patches."""
    grey = clouds(max(image.size), seed).resize(image.size, Image.BICUBIC)  # clouds() is square
    grey = grey.point(lambda v: max(0, min(255, int(255 * (1 - amount) + (v - 128) * 2.2 * amount))))
    return multiply(image, grey)


def streaks(image, seed, amount):
    """Rain marks: thin dark runs down the picture."""
    across = image.width // 14
    lines = stretched(image.size, (across, 4), seed)
    lines = ImageChops.multiply(lines, stretched(image.size, (9, 6), seed + 1))
    lines = lines.point(lambda v: max(0, min(255, int(255 - max(0, v - 90) * 1.6 * amount))))
    return multiply(image, lines)


def tinted(image, mask, rgb, strength):
    """image with rgb laid over it where mask is light."""
    over = Image.new("RGB", image.size, rgb)
    return Image.composite(ImageChops.multiply(image, over).point(lambda v: min(255, v * 2)), image,
                           mask.point(lambda v: int(v * strength)))


def save_maps(source, download, folder, name, size):
    for kind in ("normal", "arm"):
        Image.open(source / f"{download}_{kind}.jpg").convert("RGB").resize((size, size), Image.LANCZOS).save(
            folder / f"{name}_{kind}.jpg", quality=92)


def photo(source, folder, name, download, wanted, contrast, saturation, size, broad=0.14, rain=0.0, flip=False):
    image = Image.open(source / f"{download}_color.jpg").convert("RGB").resize((size, size), Image.LANCZOS)
    if flip:
        image = image.transpose(Image.FLIP_LEFT_RIGHT)
    image = colour(image, wanted, contrast, saturation)
    image = blotches(image, len(name), broad)
    if rain:
        image = streaks(image, len(name) * 3, rain)
    image = colour(image, wanted, 1.0, 1.0)
    return image


# name: (download, mean colour, contrast, saturation, colour size, broad patches, rain)
PHOTOS = {
    "pay_plaster": ("plaster_4k", (179, 171, 150), 1.2, 0.8, 2048, 0.1, 0.2),
    "pay_blocks": ("blocks_4k", (144, 139, 123), 1.0, 0.9, 2048, 0.16, 0.25),
    "pay_brick": ("blocks_4k", (92, 94, 94), 1.05, 0.7, 2048, 0.18, 0.25),
    "pay_stone": ("rock_4k", (148, 143, 127), 1.0, 0.9, 1024, 0.12, 0.0),
    "pay_brown_wood": ("wood_4k", (95, 64, 42), 1.35, 0.9, 2048, 0.16, 0.3),
    "pay_planks": ("planks_4k", (104, 78, 55), 1.3, 0.8, 1024, 0.12, 0.0),
    "pay_deck": ("deck_4k", (108, 82, 58), 1.3, 0.8, 1024, 0.12, 0.0),
    "pay_gold_wood": ("wood_4k", (200, 148, 76), 1.0, 0.9, 512, 0.10, 0.2),
    "pay_blue_wood": ("wood_4k", (68, 112, 120), 1.0, 0.55, 512, 0.10, 0.2),
    "pay_ashlar": ("rock_4k", (162, 144, 112), 0.9, 0.9, 512, 0.10, 0.0),
    "pay_dark_wood": ("dark_planks_4k", (84, 62, 47), 1.1, 1.0, 1024, 0.12, 0.0),
}


def plain(source, folder, name, spec):
    download, wanted, contrast, saturation, size, broad, rain = spec
    image = photo(source, folder, name, download, wanted, contrast, saturation, size, broad, rain, flip=name == "pay_brick")
    image.save(folder / f"{name}_color.jpg", quality=92)
    save_maps(source, download, folder, name, min(size, 1024))  # relief and roughness: finer than the screen shows already
    if name == "pay_brick":  # the same stone as pay_blocks, mirrored
        for kind in ("normal", "arm"):
            path = folder / f"{name}_{kind}.jpg"
            Image.open(path).transpose(Image.FLIP_LEFT_RIGHT).save(path, quality=92)
    return name


def mud(source, folder, name="pay_mud"):
    """Earth plaster with chopped straw in it, rain marks and broad damp patches."""
    size = 4096
    image = photo(source, folder, name, "clay_plaster", (162, 140, 106), 1.25, 0.8, size, 0.12, 0.25)
    rng = random.Random(4)
    straw = Image.new("L", (size, size), 0)
    d = ImageDraw.Draw(straw)
    for _ in range(9000):
        x, y, a, long = rng.uniform(0, size), rng.uniform(0, size), rng.uniform(0, math.pi), rng.uniform(10, 34)
        dx, dy = math.cos(a) * long, math.sin(a) * long
        for ox in (-size, 0, size):  # so that it repeats without a seam
            for oy in (-size, 0, size):
                if -40 < x + ox < size + 40 and -40 < y + oy < size + 40:
                    d.line([x + ox - dx, y + oy - dy, x + ox + dx, y + oy + dy], fill=rng.randint(90, 200), width=2)
    image = Image.composite(Image.new("RGB", (size, size), (196, 172, 118)), image, straw.point(lambda v: v // 2))
    image = colour(image, (162, 140, 106), 1.0, 1.0)
    image.save(folder / f"{name}_color.jpg", quality=92)
    save_maps(source, "clay_plaster", folder, name, 1024)
    return name


def rubble(source, folder, name="pay_rubble"):
    """Field stones in mortar, with moss in the joints here and there."""
    size = 4096
    image = photo(source, folder, name, "rubble_4k", (148, 133, 104), 1.0, 0.9, size, 0.16, 0.2)
    joints = ImageChops.invert(image.convert("L")).point(lambda v: max(0, min(255, (v - 130) * 4)))
    patches = clouds(size, 61).point(lambda v: max(0, min(255, (v - 128) * 6)))
    image = tinted(image, ImageChops.multiply(joints, patches), (78, 104, 52), 0.8)
    image = colour(image, (148, 133, 104), 1.0, 1.0)
    image.save(folder / f"{name}_color.jpg", quality=92)
    save_maps(source, "rubble_4k", folder, name, 2048)
    return name


def red_wood(source, folder, name="pay_red_wood"):
    """Red lacquer over wood, worn through to grey wood in chips and at the grain, darker where dirt sits."""
    size = 2048
    wood = Image.open(source / "wood_4k_color.jpg").convert("RGB").resize((size, size), Image.LANCZOS)
    lacquer = blotches(colour(wood, (100, 46, 36), 1.25, 0.9), 5, 0.14)
    bare = blotches(colour(wood, (112, 98, 84), 1.3, 0.5), 6, 0.2)
    chips = ImageChops.multiply(stretched((size, size), (60, 8), 71), clouds(size, 72))
    chips = chips.point(lambda v: 255 if v > 118 else 0).filter(ImageFilter.GaussianBlur(1.2))
    image = Image.composite(bare, lacquer, chips)
    image = streaks(image, 73, 0.3)
    image = colour(image, (97, 46, 35), 1.0, 1.0)
    image.save(folder / f"{name}_color.jpg", quality=92)
    save_maps(source, "wood_4k", folder, name, 1024)
    return name


def thatch(source, folder, name="pay_thatch"):
    """Old straw, grey-brown, darker and greener down in the fibres."""
    size = 4096
    image = Image.open(source / "thatch_angled_color.jpg").convert("RGB").resize((size, size), Image.LANCZOS)
    image = colour(image, (140, 125, 100), 1.15, 0.72)
    image = blotches(image, 31, 0.16)
    deep = ImageChops.invert(image.convert("L")).point(lambda v: max(0, min(255, (v - 120) * 3)))
    patches = clouds(size, 37).point(lambda v: max(0, min(255, (v - 132) * 5)))
    image = tinted(image, ImageChops.multiply(deep, patches), (80, 98, 52), 0.7)
    image = colour(image, (140, 125, 100), 1.0, 1.0)
    image.save(folder / f"{name}_color.jpg", quality=92)
    save_maps(source, "thatch_angled", folder, name, 2048)
    # The fringe: a band of the same straw, its lower edge ragged, the tips paler.
    w, h = 1024, 512
    band = image.crop((0, 0, int(size * 1.6 / 3), int(size * 1.6 / 3 * 0.25))).resize((w, h), Image.LANCZOS)
    rng = random.Random(3)
    clumps = stretched((w, 1), (24, 1), 5)
    alpha = Image.new("L", (w, h), 0)
    d = ImageDraw.Draw(alpha)
    for x in range(w):
        long = 0.42 + 0.34 * clumps.getpixel((x, 0)) / 255 + rng.uniform(-0.12, 0.12)
        d.line([x, 0, x, int(h * min(0.98, long))], fill=255)
    alpha = alpha.filter(ImageFilter.GaussianBlur(0.6))
    fade = Image.linear_gradient("L").resize((w, h))  # dark under the hem, light at the tips
    band = Image.composite(ImageEnhance.Brightness(band).enhance(1.25), ImageEnhance.Brightness(band).enhance(0.6), fade)
    band.putalpha(alpha)
    band.save(folder / "thatch_fringe_color.png")
    return name


def tile(source, folder, name="pay_tile"):
    """Grey roof tiles: 4 rows across, 6 courses down, as roofs.py lays them; each course in one band.

    A course's lower end (its butt, bottom of the band) catches the light; its top lies in the shadow
    of the next course up. The round tile in the middle of a row is lighter than the pans each side.
    """
    n, rows, courses = 2048, 4, 6
    w, h = n // rows, n // courses
    rng = random.Random(9)
    tones, lifts = Image.new("L", (w, 1)), Image.new("L", (w, 1))
    for k in range(w):
        across = k / w
        if 0.27 <= across <= 0.73:
            side = abs(across - 0.5) / 0.23
            tone, lift = 178 - 50 * side ** 2, 200 - 70 * side ** 2
        else:
            edge = min(across, 1 - across) / 0.27
            tone, lift = 92 - 18 * (1 - edge), 90 + 20 * edge
        if 0.255 <= across <= 0.285 or 0.715 <= across <= 0.745:
            tone, lift = 52, 40  # the gap under the round tile
        tones.putpixel((k, 0), int(tone))
        lifts.putpixel((k, 0), int(lift))
    shades, rises = Image.new("L", (1, h)), Image.new("L", (1, h))
    for y in range(h):
        f = y / h  # 0 at the top of the band, where the next course shades it
        shades.putpixel((0, y), int(255 * (1.18 if f > 0.93 else 0.55 + 0.45 * min(1.0, f / 0.16)) / 1.18))
        rises.putpixel((0, y), int(255 * (0.8 + 0.2 * f)))
    cell = ImageChops.multiply(tones.resize((w, h), Image.NEAREST), shades.resize((w, h), Image.NEAREST))
    cell = cell.point(lambda v: min(255, int(v * 1.18)))
    lift = ImageChops.multiply(lifts.resize((w, h), Image.NEAREST), rises.resize((w, h), Image.NEAREST))
    base, height = Image.new("L", (n, n)), Image.new("L", (n, n))
    for r in range(rows):
        for c in range(courses):
            # Each tile a little lighter or darker than the next.
            base.paste(cell.point(lambda v, k=rng.uniform(0.93, 1.07): min(255, int(v * k))), (r * w, c * h))
            height.paste(lift, (r * w, c * h))
    grain = Image.open(source / "rock_4k_color.jpg").convert("L").resize((n, n), Image.LANCZOS)
    mean = ImageStat.Stat(grain).mean[0]
    grain = grain.point(lambda v: max(0, min(255, int(128 + (v - mean) * 0.7))))
    base = ImageChops.add(ImageChops.multiply(base, grain), ImageChops.multiply(base, grain), 1, 0)
    image = Image.merge("RGB", [base, base, base])
    image = colour(image, (88, 88, 86), 1.0, 1.0)
    image = multiply(image, clouds(n, 11, (5, 11, 29)).point(lambda v: int(255 * 0.86 + (v - 128) * 0.28)))
    lichen = clouds(n, 77, (9, 23, 71)).point(lambda v: max(0, min(255, (v - 150) * 5)))
    image = Image.composite(Image.new("RGB", (n, n), (118, 124, 96)), image, lichen.point(lambda v: v // 3))
    image = colour(image, (90, 90, 88), 1.0, 1.0)
    image.save(folder / f"{name}_color.jpg", quality=92)
    relief = ImageChops.add(height.filter(ImageFilter.GaussianBlur(2)), grain.point(lambda v: (v - 128) // 3 + 128), 2, -64)
    normal_map(relief, 3.0).resize((n // 2, n // 2), Image.LANCZOS).save(folder / f"{name}_normal.jpg", quality=92)
    rough = lichen.point(lambda v: 170 + v // 4)
    Image.merge("RGB", [Image.new("L", (n // 2, n // 2), 255), rough.resize((n // 2, n // 2)), Image.new("L", (n // 2, n // 2), 0)]
                ).save(folder / f"{name}_arm.jpg", quality=92)
    return name


def normal_map(height, strength=2.0):
    """Tangent space, green up (OpenGL), from a grey height picture (as make_textures.py)."""
    dx = ImageChops.subtract(ImageChops.offset(height, 1, 0), ImageChops.offset(height, -1, 0), 2 / strength, 128)
    dy = ImageChops.subtract(ImageChops.offset(height, 0, -1), ImageChops.offset(height, 0, 1), 2 / strength, 128)
    return Image.merge("RGB", [dx, dy, Image.new("L", height.size, 235)])


# lattice doors and the gate door drawn by make_textures.py: name there -> name here
GRAINED = {"lattice_red": "lattice_pay_red", "lattice_steps": "lattice_pay_steps", "lattice_brown": "lattice_pay_brown",
           "lattice_brown_steps": "lattice_pay_brown_steps", "gate_door": "pay_gate_door"}


def grained(source, made, folder, old, name):
    """The drawn frame given the grain of real wood and some wear; the paper is left as it is."""
    image = Image.open(made / f"{old}_color.jpg").convert("RGB")
    size = image.size
    grain = Image.open(source / "wood_4k_color.jpg").convert("L").resize((2048, 2048), Image.LANCZOS)
    grain = grain.crop((0, 0) + size) if size[0] <= 2048 and size[1] <= 2048 else grain.resize(size)
    mean = ImageStat.Stat(grain).mean[0]
    grain = grain.point(lambda v: max(0, min(255, int(128 + (v - mean) * 1.0))))
    wood = image.convert("L").point(lambda v: 255 if v < 120 else max(0, 255 - (v - 120) * 6))  # frame, not paper
    with_grain = ImageChops.add(ImageChops.multiply(image, Image.merge("RGB", [grain] * 3)),
                                ImageChops.multiply(image, Image.merge("RGB", [grain] * 3)), 1, 0)
    image = Image.composite(with_grain, image, wood)
    image = blotches(image, len(name), 0.1)
    image.save(folder / f"{name}_color.jpg", quality=92)
    Image.open(made / f"{old}_normal.jpg").resize(size, Image.LANCZOS).save(folder / f"{name}_normal.jpg", quality=92)
    return name


def main():
    source, made, folder = (pathlib.Path(a) for a in sys.argv[1:4])
    wanted = set(sys.argv[4:])
    folder.mkdir(parents=True, exist_ok=True)
    jobs = [(plain, (source, folder, n, s)) for n, s in PHOTOS.items()]
    jobs += [(f, (source, folder)) for f in (mud, rubble, red_wood, thatch, tile)]
    jobs += [(grained, (source, made, folder, o, n)) for o, n in GRAINED.items()]
    with concurrent.futures.ThreadPoolExecutor(4) as pool:
        futures = [pool.submit(f, *a) for f, a in jobs
                   if not wanted or (a[2] if f is plain else a[-1] if f is grained else f.__defaults__[0]) in wanted]
        for job in futures:
            print(job.result())


if __name__ == "__main__":
    main()
