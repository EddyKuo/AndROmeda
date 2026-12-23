"""Leaf and flower cards for Prontera's trees and flower beds, put together from CC0 photographs.

python make_plants.py MODELS MADE

MODELS is the folder fetch_models.py filled, MADE the folder of the city's pictures (the one
make_textures.py and take_pictures.py write to). Writes there:

  pron_tree_leaves_color.png  2 x 2 sprays: a twig with twenty-odd leaves, base at the bottom middle
  pron_bed_leaves_color.png   2 x 2 sprigs of low leaves for the flower beds and the tree pits
  pron_bed_blooms_color.png   4 x 4 single blossoms, seen from above, in the colours of the original beds

The leaves are graded to the original's colours: the mean of the leaves of the original tree
(newtree_02) and of the green in the original beds (pron-flo-f), as take_pictures.py cut them.
"""
import math
import pathlib
import random
import sys

from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageOps, ImageStat

TREE_GREEN = (86, 104, 37)  # mean of the original tree's leaves, pron_leaves_color.png
BED_GREEN = (81, 91, 36)    # mean of the green strip on the original flower sheet

# Pieces of the Poly Haven sheets, in 2k pixels: left, top, right, bottom.
TREE_LEAVES = ("island_tree_02_leaves_diff_2k.png", "island_tree_02_leaves_alpha_2k.png",
               [(32, 48, 296, 824), (336, 48, 688, 800), (744, 80, 984, 736), (1064, 104, 1328, 736), (1424, 48, 1672, 848),
                (40, 1296, 368, 2000), (448, 1192, 728, 2048), (864, 1256, 1152, 2048)])
BED_LEAVES = ("periwinkle_plant_Diffuse_2k.png", "periwinkle_plant_opacity_2k.png",
              [(296, 72, 432, 208), (1824, 80, 1976, 208), (1208, 136, 1536, 288), (424, 248, 752, 408), (304, 464, 512, 840),
               (1176, 544, 1544, 736), (1128, 1352, 1520, 1552), (656, 1640, 1248, 1984), (1240, 1640, 1792, 1984)])
PERIWINKLE = ("periwinkle_plant_Diffuse_2k.png", "periwinkle_plant_opacity_2k.png", [(592, 504, 1072, 1000), (1632, 1232, 1976, 1576)])
CELANDINE = ("celandine_01_Diffuse_2k.png", "celandine_01_Alpha_2k.png", [(584, 1520, 832, 1784), (936, 1672, 1144, 1888), (136, 1696, 384, 1952)])
GAZANIA = ("flower_gazania_Diffuse_2k.png", "flower_gazania_Alpha_2k.png", [(48, 1360, 696, 2000), (800, 1496, 1288, 1984)])


def pieces(folder, sheet):
    """Each piece as RGBA, cropped to what it covers; thin stray lines of the sheet's padding taken off."""
    color, alpha, boxes = sheet
    color = Image.open(folder / color).convert("RGB")
    alpha = Image.open(folder / alpha).convert("L")
    made = []
    for box in boxes:
        a = alpha.crop(box).point(lambda v: 255 if v > 127 else 0)
        a = a.filter(ImageFilter.MinFilter(5)).filter(ImageFilter.MaxFilter(5))
        a = keep_largest(a)
        piece = color.crop(box).convert("RGBA")
        piece.putalpha(a.filter(ImageFilter.GaussianBlur(0.8)))
        made.append(piece.crop(a.getbbox()))
    return made


def keep_largest(mask):
    """Only the biggest patch of a mask, found on a smaller copy."""
    n = 96
    small = mask.resize((n, n), Image.BILINEAR)
    px, seen, best = small.load(), set(), []
    for y in range(n):
        for x in range(n):
            if px[x, y] > 60 and (x, y) not in seen:
                stack, patch = [(x, y)], []
                seen.add((x, y))
                while stack:
                    cx, cy = stack.pop()
                    patch.append((cx, cy))
                    for q in ((cx + 1, cy), (cx - 1, cy), (cx, cy + 1), (cx, cy - 1)):
                        if 0 <= q[0] < n and 0 <= q[1] < n and q not in seen and px[q] > 60:
                            seen.add(q)
                            stack.append(q)
                if len(patch) > len(best):
                    best = patch
    keep = Image.new("L", (n, n))
    for q in best:
        keep.putpixel(q, 255)
    keep = keep.filter(ImageFilter.MaxFilter(3)).resize(mask.size, Image.BILINEAR).point(lambda v: 255 if v > 40 else 0)
    return ImageChops.multiply(mask, keep)


def grade(piece, target, strength=1.0):
    """Moves a piece's colour towards target, keeping its own light and shade: each pixel becomes the target
    colour at the pixel's brightness, mixed with its own colour by 1 - strength."""
    a = piece.split()[3]
    rgb = piece.convert("RGB")
    light = rgb.convert("L")
    mean = ImageStat.Stat(light, a.point(lambda v: 255 if v > 127 else 0)).mean[0]
    shade = Image.merge("RGB", [light.point(lambda v, t=t: min(255, int(t * v / max(mean, 1)))) for t in target])
    out = Image.blend(rgb, shade, strength)
    out.putalpha(a)
    return out


def tone(piece, light, warm=0.0):
    """Darker or lighter, a little yellower with warm > 0."""
    r, g, b, a = piece.split()
    ks = (light * (1 + 0.10 * warm), light * (1 + 0.05 * warm), light * (1 - 0.25 * warm))
    out = Image.merge("RGB", [ch.point(lambda v, k=k: max(0, min(255, int(v * k)))) for ch, k in zip((r, g, b), ks)])
    out.putalpha(a)
    return out


def paste(canvas, piece, at, angle, height, shade=0.38):
    """Puts a piece with its foot at `at`, pointing `angle` degrees from straight up, `height` pixels long,
    and darkens what lies under it a little, as its shadow would."""
    w = max(1, round(piece.width * height / piece.height))
    leaf = piece.resize((w, max(1, round(height))), Image.LANCZOS)
    pad = Image.new("RGBA", (w, leaf.height * 2), (0, 0, 0, 0))  # the foot at the middle, so it turns round it
    pad.paste(leaf, (0, 0))
    turned = pad.rotate(-angle, Image.BICUBIC, expand=True)
    x, y = round(at[0] - turned.width / 2), round(at[1] - turned.height / 2)
    if shade:
        shadow = Image.new("L", canvas.size)
        shadow.paste(turned.split()[3], (x + 6, y + 9))
        shadow = shadow.filter(ImageFilter.GaussianBlur(7)).point(lambda v: int(v * shade))
        rgb, alpha = canvas.convert("RGB"), canvas.split()[3]
        dark = ImageChops.subtract(rgb, Image.merge("RGB", [shadow] * 3))
        canvas.paste(Image.merge("RGBA", (*dark.split(), alpha)))
    canvas.alpha_composite(turned, (max(0, x), max(0, y)), (max(0, -x), max(0, -y)))


def stem(draw, points, width, color):
    for i, (p, q) in enumerate(zip(points, points[1:])):
        w = max(1, round(width * (1 - 0.7 * i / len(points))))
        draw.line([p, q], fill=color, width=w)


def spray(size, leaves, rng):
    """A twig with leaves, its base at the bottom middle, reaching to the top."""
    canvas = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    draw = ImageDraw.Draw(canvas)
    s = size / 1024
    bend = rng.uniform(-0.25, 0.25)
    twig = [(size / 2 + math.sin(t * 2.2) * bend * 160 * s, size * (0.99 - 0.78 * t)) for t in [i / 10 for i in range(11)]]
    sides = []
    for k, t in enumerate((0.18, 0.3, 0.42, 0.55)):  # side twigs, left and right
        i = int(t * 10)
        a = math.radians((-1) ** k * rng.uniform(40, 62))
        base, length = twig[i], size * rng.uniform(0.34, 0.42) * (1.1 - 0.5 * t)
        sides.append([(base[0] + math.sin(a) * length * u, base[1] - math.cos(a) * length * u) for u in [j / 6 for j in range(7)]])
    for line in [twig] + sides:
        stem(draw, line, 9 * s, (78, 66, 40, 255))
    spots = []  # foot, angle, length
    for line, first, size_k in [(twig, 0.18, 1.0)] + [(side, 0.15, 0.8) for side in sides]:
        n = len(line) - 1
        count = 11 if line is twig else 7
        for j in range(count):
            t = first + (1 - first) * j / count
            p, q = line[int(t * n)], line[min(n, int(t * n) + 1)]
            way = math.degrees(math.atan2(q[0] - p[0], p[1] - q[1]))
            side = (-1) ** j
            spots.append((p, way + side * rng.uniform(35, 70), size * 0.22 * size_k * rng.uniform(0.8, 1.1) * (0.75 + 0.35 * math.sin(math.pi * t)), t))
        tip = line[-1]
        spots.append((tip, math.degrees(math.atan2(line[-1][0] - line[-2][0], line[-2][1] - line[-1][1])) + rng.uniform(-10, 10),
                      size * 0.26 * size_k, 1.0))
    rng.shuffle(spots)
    spots.sort(key=lambda s_: s_[3])  # inner leaves first, so the outer ones lie over them
    for foot, angle, length, t in spots:
        leaf = tone(rng.choice(leaves), 0.82 + 0.3 * t + rng.uniform(-0.08, 0.08), rng.uniform(-0.2, 0.7))
        if rng.random() < 0.5:
            leaf = ImageOps.mirror(leaf)
        paste(canvas, leaf, foot, angle, length, 0.3)
    return canvas


def sprig(size, leaves, rng):
    """Low leaves fanning out of one root, as a bedding plant grows."""
    canvas = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    draw = ImageDraw.Draw(canvas)
    root = (size / 2, size * 0.98)
    spots = []
    for k in range(22):
        a = rng.uniform(-70, 70)
        length = size * rng.uniform(0.2, 0.62) * (1 - abs(a) / 180)
        foot = (root[0] + math.sin(math.radians(a)) * length, root[1] - math.cos(math.radians(a)) * length)
        stem(draw, [root, foot], 7 * size / 1024, (70, 80, 30, 255))
        spots.append((foot, a + rng.uniform(-15, 15), size * rng.uniform(0.15, 0.22), length))
    spots.sort(key=lambda s_: -s_[3])
    for foot, angle, length, reach in spots:
        leaf = tone(rng.choice(leaves), 0.75 + 0.5 * reach / size + rng.uniform(-0.08, 0.08), rng.uniform(-0.2, 0.4))
        paste(canvas, leaf, foot, angle, length, 0.3)
    return canvas


def hue(piece, shift, saturation=1.0, light=1.0):
    r, g, b, a = piece.split()
    h, s, v = Image.merge("RGB", (r, g, b)).convert("HSV").split()
    h = h.point(lambda x: (x + int(shift * 255)) % 256)
    s = s.point(lambda x: min(255, int(x * saturation)))
    v = v.point(lambda x: min(255, int(x * light)))
    out = Image.merge("HSV", (h, s, v)).convert("RGB")
    out.putalpha(a)
    return out


def blossom_sheet(size, folder, rng):
    """4 x 4 blossoms: pink, white, magenta, lilac, yellow, orange, peach, cream, and small bunches of them."""
    pink, celandine, gazania = pieces(folder, PERIWINKLE), pieces(folder, CELANDINE), pieces(folder, GAZANIA)
    white = [hue(p, 0, 0.12, 1.25) for p in pink]
    heads = [pink[0], pink[1], white[0], white[1], hue(pink[0], -0.03, 1.35, 0.85), hue(pink[1], -0.12, 0.55, 1.15),
             celandine[0], celandine[1], hue(gazania[0], 0.01, 0.8, 1.1), hue(gazania[1], 0.01, 0.8, 1.1), hue(gazania[0], 0.02, 0.45, 1.2), hue(celandine[2], -0.02, 0.25, 1.15)]
    bunches = [pink, white, celandine, [hue(g, 0.02, 0.5, 1.2) for g in gazania]]
    cell = size // 4
    sheet = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    for i, head in enumerate(heads):
        head = head.copy()
        head.thumbnail((int(cell * 0.92), int(cell * 0.92)), Image.LANCZOS)
        sheet.alpha_composite(head, ((i % 4) * cell + (cell - head.width) // 2, (i // 4) * cell + (cell - head.height) // 2))
    for k, kinds in enumerate(bunches):
        box = Image.new("RGBA", (cell, cell), (0, 0, 0, 0))
        for _ in range(4):
            head = rng.choice(kinds).copy()
            head.thumbnail((int(cell * 0.48), int(cell * 0.48)), Image.LANCZOS)
            box.alpha_composite(head, (rng.randint(0, cell - head.width), rng.randint(0, cell - head.height)))
        sheet.alpha_composite(box, (k * cell, 3 * cell))
    return sheet


def main():
    models, made = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2])
    rng = random.Random(7)
    tree = [grade(p, TREE_GREEN, 0.85) for p in pieces(models, TREE_LEAVES)]
    bed = [grade(p, BED_GREEN, 0.7) for p in pieces(models, BED_LEAVES)]
    for name, leaves, make in (("pron_tree_leaves", tree, spray), ("pron_bed_leaves", bed, sprig)):
        sheet = Image.new("RGBA", (2048, 2048), (0, 0, 0, 0))
        for k in range(4):
            sheet.alpha_composite(make(1024, leaves, rng), ((k % 2) * 1024, (k // 2) * 1024))
        bleed(sheet).save(made / f"{name}_color.png")
        print("PLANTS", name)
    bleed(blossom_sheet(2048, models, rng)).save(made / "pron_bed_blooms_color.png")
    print("PLANTS pron_bed_blooms")


def bleed(sheet):
    """Fills the see-through pixels with the colour nearby, so the cut edge does not turn dark in the mipmaps."""
    alpha = sheet.split()[3]
    rgb = sheet.convert("RGB")
    spread = Image.new("RGB", sheet.size)
    mask = alpha.point(lambda v: 255 if v > 127 else 0)
    spread.paste(rgb, mask=mask)
    filled = mask
    for radius in (2, 4, 8, 16, 32):
        grown = spread.filter(ImageFilter.MaxFilter(5)) if radius < 8 else spread.resize((sheet.width // radius, sheet.height // radius), Image.BILINEAR).resize(sheet.size, Image.BILINEAR)
        spread = Image.composite(spread, grown, filled)
        filled = filled.filter(ImageFilter.MaxFilter(5))
    out = Image.composite(rgb, spread, mask)
    out.putalpha(alpha)
    return out


if __name__ == "__main__":
    main()
