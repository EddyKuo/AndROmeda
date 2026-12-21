"""Draw the pictures no texture site has: roof tiles, lattice doors, painted
beams, name boards, leaves (docs/2-dev/24-city/241-payon-city-plan.md section 5).

python make_textures.py FOLDER [NAME ...]

Everything here is drawn by this file; nothing is traced or copied. The same
input gives the same pictures. Needs Pillow only.
"""
import math
import pathlib
import random
import sys

from PIL import Image, ImageChops, ImageDraw, ImageEnhance, ImageFilter, ImageFont

BRUSH = next(p for p in ("C:/Windows/Fonts/kaiu.ttf", "C:/Windows/Fonts/msjhbd.ttc") if pathlib.Path(p).exists())


def noise(size, cells, seed, low=0, high=255):
    """Soft grey noise that repeats without a seam."""
    w, h = size
    nx, ny = cells if isinstance(cells, tuple) else (cells, cells)
    rng = random.Random(seed)
    small = Image.new("L", (nx, ny))
    small.putdata([rng.randint(low, high) for _ in range(nx * ny)])
    wide = Image.new("L", (nx * 3, ny * 3))
    for i in range(3):
        for j in range(3):
            wide.paste(small, (i * nx, j * ny))
    return wide.resize((w * 3, h * 3), Image.BICUBIC).crop((w, h, w * 2, h * 2))


def clouds(size, seed, octaves=(4, 9, 21, 48)):
    out = Image.new("L", size, 128)
    for i, cells in enumerate(octaves):
        out = Image.blend(out, noise(size, cells, seed * 31 + i), 1 / (i + 1.6))
    return out


def weather(image, seed, amount=0.25, octaves=(4, 9, 21, 48)):
    """Uneven brightness, as paint and stone get outdoors."""
    grey = clouds(image.size, seed, octaves).point(lambda v: int(255 * (1 - amount) + (v - 128) * 2 * amount + 0))
    return ImageChops.multiply(image.convert("RGB"), Image.merge("RGB", [grey] * 3))


def normal_map(height, strength=2.0):
    """Tangent space, green up (OpenGL), from a grey height picture."""
    wide = ImageChops.offset(height, 0, 0)
    dx = ImageChops.subtract(ImageChops.offset(wide, 1, 0), ImageChops.offset(wide, -1, 0), 2 / strength, 128)
    dy = ImageChops.subtract(ImageChops.offset(wide, 0, -1), ImageChops.offset(wide, 0, 1), 2 / strength, 128)
    return Image.merge("RGB", [dx, dy, Image.new("L", height.size, 235)])


def grey(v):
    return (v, v, v)


def shade(color, factor):
    return tuple(max(0, min(255, int(c * factor))) for c in color)


# --- roofs ----------------------------------------------------------------

def tile(save):
    """Rows of round tiles between rows of pan tiles; 4 rows by 6 courses.

    Each row is one roof pitch wide with the round tile in its middle. The
    geometry gives the round shape; the picture gives the laps and the age.
    """
    n, rows, courses = 1024, 4, 6
    w, h = n // rows, n / courses
    rng = random.Random(5)
    color, height = Image.new("RGB", (n, n)), Image.new("L", (n, n), 120)
    d, e = ImageDraw.Draw(color), ImageDraw.Draw(height)
    tints = [(112, 112, 112), (134, 133, 130), (96, 99, 104), (150, 148, 142), (118, 114, 106), (102, 108, 116), (128, 118, 106)]
    for r in range(rows):
        x0 = r * w
        # Pan tiles: three laps to one round tile, each a shallow curve.
        pans = courses * 3
        ph = n / pans
        for c in range(-1, pans + 1):
            y = n - (c + 1) * ph
            tint = shade(rng.choice(tints), rng.uniform(0.62, 0.80))
            for side in (-1, 1):
                cx = x0 if side < 0 else x0 + w
                box = [cx - w * 0.36, y, cx + w * 0.36, y + ph + 10]
                d.rectangle([max(box[0], x0), y, min(box[2], x0 + w), y + ph], fill=tint)
                d.arc([box[0], y + ph * 0.2, box[2], y + ph * 1.5], 20, 160, fill=shade(tint, 0.45), width=5)
                e.arc([box[0], y + ph * 0.2, box[2], y + ph * 1.5], 20, 160, fill=40, width=5)
        for c in range(courses):
            y = n - (c + 1) * h
            tint = shade(rng.choice(tints), rng.uniform(0.95, 1.45))
            a, b = x0 + w * 0.27, x0 + w * 0.73
            for k in range(int(a), int(b)):
                side = abs((k - (a + b) / 2) / ((b - a) / 2))
                d.line([k, y, k, y + h], fill=shade(tint, 1.06 - 0.38 * side ** 2))
            d.rectangle([a, y + h - 9, b, y + h], fill=shade(tint, 0.42))     # the lap's shadow
            d.rectangle([a, y + h - 17, b, y + h - 10], fill=shade(tint, 1.18))  # its worn edge
            e.rectangle([a, y, b, y + h], fill=150)
            e.rectangle([a, y + h - 18, b, y + h - 9], fill=190)
            e.rectangle([a, y + h - 8, b, y + h], fill=70)
            d.rectangle([a - 5, y, a, y + h], fill=shade(tint, 0.38))
            d.rectangle([b, y, b + 5, y + h], fill=shade(tint, 0.38))
    color = weather(color, 11, 0.16)
    moss = clouds((n, n), 77, (3, 7, 15, 60)).point(lambda v: max(0, min(90, (v - 150) * 4)))
    color.paste(Image.new("RGB", (n, n), (84, 94, 66)), (0, 0), moss)
    save("tile_color", color)
    save("tile_normal", normal_map(ImageChops.add(height.filter(ImageFilter.GaussianBlur(1.5)),
                                                  clouds((n, n), 3, (90, 180)), 2), 2.5))


def rafters(save):
    """The edge under the tiles: rafter ends between dark gaps."""
    w, h = 512, 128
    image = Image.new("RGB", (w, h), (38, 24, 20))
    d = ImageDraw.Draw(image)
    for i in range(8):
        x = i * 64 + 12
        d.rectangle([x, 44, x + 40, 112], fill=(126, 46, 32))
        d.rectangle([x + 5, 50, x + 35, 106], fill=(44, 98, 84))
        d.ellipse([x + 10, 66, x + 30, 90], fill=(196, 164, 92))
    d.rectangle([0, 0, w, 34], fill=(112, 40, 30))
    d.rectangle([0, 30, w, 34], fill=(60, 22, 18))
    save("rafters_color", weather(image, 21, 0.2))


def ridge(save):
    """Stacked courses of the ridge, with a row of plain flowers."""
    w, h = 1024, 256
    base = Image.new("RGB", (w, h), (112, 117, 123))
    height = Image.new("L", (w, h), 128)
    d, e = ImageDraw.Draw(base), ImageDraw.Draw(height)
    for y, t in ((18, 4), (52, 6), (196, 6), (232, 4)):
        d.rectangle([0, y, w, y + t], fill=(52, 56, 62))
        d.rectangle([0, y + t, w, y + t + 4], fill=(146, 150, 154))
        e.rectangle([0, y, w, y + t], fill=40)
    for i in range(8):
        cx, cy = i * 128 + 64, 127
        for k in range(6):
            a = k * math.pi / 3
            x, y = cx + 22 * math.cos(a), cy + 22 * math.sin(a)
            d.ellipse([x - 13, y - 13, x + 13, y + 13], fill=(138, 142, 146), outline=(74, 78, 84), width=3)
            e.ellipse([x - 13, y - 13, x + 13, y + 13], fill=205)
        d.ellipse([cx - 10, cy - 10, cx + 10, cy + 10], fill=(96, 100, 106))
        d.line([i * 128, 66, i * 128, 190], fill=(74, 78, 84), width=4)
        e.line([i * 128, 66, i * 128, 190], fill=60, width=4)
    save("ridge_color", weather(base, 23, 0.2))
    save("ridge_normal", normal_map(height.filter(ImageFilter.GaussianBlur(3)), 2.5))


# --- walls ----------------------------------------------------------------

def lattice(save, name, frame, paper, seed, pattern):
    """One door or window leaf: lattice over paper above, a carved board below."""
    w, h = 512, 1024
    image = Image.new("RGB", (w, h), frame)
    height = Image.new("L", (w, h), 160)
    d, e = ImageDraw.Draw(image), ImageDraw.Draw(height)
    dark, light = shade(frame, 0.45), shade(frame, 1.3)

    def panel(x0, y0, x1, y1, fill, deep):
        d.rectangle([x0 - 8, y0 - 8, x1 + 8, y1 + 8], fill=light)
        d.rectangle([x0 - 4, y0 - 4, x1 + 8, y1 + 8], fill=dark)
        d.rectangle([x0, y0, x1, y1], fill=fill)
        e.rectangle([x0, y0, x1, y1], fill=deep)

    x0, x1 = 58, w - 58
    panel(x0, 64, x1, 610, paper, 60)
    for y in range(64, 610):  # paper is darker under the frame
        k = 0.80 + 0.2 * min(1, (y - 64) / 90)
        if k < 1:
            d.line([x0, y, x1, y], fill=shade(paper, k))

    def bar(points, width=13):
        for a, b in zip(points, points[1:]):
            d.line([a[0] + 4, a[1] + 5, b[0] + 4, b[1] + 5], fill=shade(paper, 0.55), width=width)
        for a, b in zip(points, points[1:]):
            d.line([a, b], fill=frame, width=width)
            d.line([(a[0] - 3, a[1] - 3), (b[0] - 3, b[1] - 3)], fill=light, width=3)
            e.line([a, b], fill=190, width=width)

    if pattern == "grid":
        for i in range(1, 6):
            bar([(x0 + (x1 - x0) * i / 6, 64), (x0 + (x1 - x0) * i / 6, 610)], 10)
        for j in range(1, 9):
            bar([(x0, 64 + 546 * j / 9), (x1, 64 + 546 * j / 9)], 10)
    elif pattern == "steps":  # nested frames joined by short bars
        for k in range(4):
            m = 44 * k + 22
            a, b, c, f = x0 + m, 64 + m * 1.45, x1 - m, 610 - m * 1.45
            bar([(a, b), (c, b), (c, f), (a, f), (a, b)], 10)
            mid_x, mid_y = (x0 + x1) / 2, (64 + 610) / 2
            for p, q in (((mid_x, b), (mid_x, b - 64)), ((mid_x, f), (mid_x, f + 64)),
                         ((a, mid_y), (a - 44, mid_y)), ((c, mid_y), (c + 44, mid_y))):
                bar([p, q], 10)
    else:  # slanted squares
        step = 66
        for k in range(-10, 18):
            for s in (1, -1):
                p = []
                for y in (64, 610):
                    p.append((x0 + k * step + s * (y - 64), y))
                (ax, ay), (bx, by) = p
                points = []
                for t in range(0, 101):
                    x, y = ax + (bx - ax) * t / 100, ay + (by - ay) * t / 100
                    if x0 <= x <= x1:
                        points.append((x, y))
                if len(points) > 1:
                    bar([points[0], points[-1]], 9)
    panel(x0, 650, x1, 720, shade(frame, 0.86), 120)
    panel(x0, 758, x1, 958, shade(frame, 0.86), 120)
    for inset in (16, 30):
        d.rounded_rectangle([x0 + inset, 758 + inset, x1 - inset, 958 - inset], 34, outline=light, width=5)
        e.rounded_rectangle([x0 + inset, 758 + inset, x1 - inset, 958 - inset], 34, outline=200, width=6)
    cx, cy = w / 2, 858
    for k in range(8):
        a = k * math.pi / 4
        d.ellipse([cx + 36 * math.cos(a) - 17, cy + 36 * math.sin(a) - 17, cx + 36 * math.cos(a) + 17,
                   cy + 36 * math.sin(a) + 17], outline=light, width=4)
        e.ellipse([cx + 36 * math.cos(a) - 17, cy + 36 * math.sin(a) - 17, cx + 36 * math.cos(a) + 17,
                   cy + 36 * math.sin(a) + 17], fill=205)
    for x in (4, w - 5):
        d.line([x, 0, x, h], fill=dark, width=8)
    save(name + "_color", weather(image, seed, 0.18))
    save(name + "_normal", normal_map(height.filter(ImageFilter.GaussianBlur(2)), 2.5))


def beam(save):
    """A painted beam: blue and green fields, gold lines, a round flower."""
    w, h = 1024, 256
    blue, green, gold, red = (40, 74, 122), (48, 112, 94), (206, 172, 96), (140, 44, 34)
    white = (214, 214, 200)
    image = Image.new("RGB", (w, h), blue)
    d = ImageDraw.Draw(image)
    for part in range(2):
        x = part * 512
        main, other = (blue, green) if part == 0 else (green, blue)
        d.rectangle([x, 0, x + 512, h], fill=main)
        # The middle field ends in points, with lines of lighter paint round it.
        for k, fill in enumerate((gold, white, other, shade(other, 0.75))):
            m = k * 11
            d.polygon([(x + 120 + m * 1.4, 128), (x + 176 + m, 22 + m), (x + 336 - m, 22 + m), (x + 392 - m * 1.4, 128),
                       (x + 336 - m, 234 - m), (x + 176 + m, 234 - m)], fill=fill)
        cx, cy = x + 256, 128
        for ring, count, size, fill in ((46, 8, 19, gold), (46, 8, 14, red), (22, 6, 12, gold), (22, 6, 8, white)):
            for k in range(count):
                a = 2 * math.pi * k / count
                px, py = cx + ring * math.cos(a), cy + ring * math.sin(a)
                d.ellipse([px - size, py - size, px + size, py + size], fill=fill)
        d.ellipse([cx - 11, cy - 11, cx + 11, cy + 11], fill=gold)
        for at in (x + 46, x + 466):
            for radius, fill in ((54, gold), (48, other), (34, white), (28, main), (13, gold)):
                d.ellipse([at - radius, 128 - radius, at + radius, 128 + radius], fill=fill)
    for y0, y1, fill in ((0, 8, (30, 40, 60)), (8, 16, gold), (240, 248, gold), (248, 256, (30, 40, 60))):
        d.rectangle([0, y0, w, y1], fill=fill)
    image = ImageEnhance.Color(weather(image, 31, 0.22)).enhance(0.86)
    save("beam_color", image)


def brick(save):
    """Grey brick, long and short faces in turn."""
    n, rows, cols = 1024, 16, 4
    rng = random.Random(9)
    color, height = Image.new("RGB", (n, n), (150, 148, 142)), Image.new("L", (n, n), 60)
    d, e = ImageDraw.Draw(color), ImageDraw.Draw(height)
    h, w = n / rows, n / cols
    for r in range(rows):
        shift = (r % 2) * w / 2
        for c in range(-1, cols + 1):
            tone = rng.uniform(0.82, 1.14)
            fill = shade(rng.choice([(112, 116, 120), (120, 122, 122), (104, 109, 114)]), tone)
            for off in (-n, 0, n):
                box = [c * w + shift + 3 + off, r * h + 3, (c + 1) * w + shift - 3 + off, (r + 1) * h - 3]
                if c == -1 or c == cols:
                    continue
                d.rectangle(box, fill=fill)
                e.rectangle(box, fill=int(150 + 30 * (tone - 1)))
    save("grey_brick_color", weather(color, 41, 0.2, (4, 9, 40, 160)))
    save("grey_brick_normal", normal_map(ImageChops.add(height.filter(ImageFilter.GaussianBlur(1.6)),
                                                        clouds((n, n), 43, (80, 200)), 2), 2))





def leaded(save, name, pane, seed, diamonds=True):
    """Old glass in lead: four by four small panes to a cell, each a little different."""
    n, k = 512, 4
    rng = random.Random(seed)
    image, height = Image.new("RGB", (n, n), (38, 40, 42)), Image.new("L", (n, n), 190)
    d, e = ImageDraw.Draw(image), ImageDraw.Draw(height)
    s = n / k
    cells = [(i, j) for i in range(-1, k * 2 + 1) for j in range(-1, k * 2 + 1)] if diamonds else [(i, j) for i in range(k) for j in range(k)]
    tones = {}
    for i, j in cells:
        if diamonds:
            if (i + j) % 2:
                continue
            x, y, h = i * s / 2, j * s / 2, s / 2 - 5
            shape = [(x, y - h), (x + h, y), (x, y + h), (x - h, y)]
        else:
            x, y, h = (i + 0.5) * s, (j + 0.5) * s, s / 2 - 5
            shape = [(x - h, y - h), (x + h, y - h), (x + h, y + h), (x - h, y + h)]
        key = (i % (k * 2), j % (k * 2))
        tone = tones.setdefault(key, (rng.choice((0.62, 0.78, 0.9, 1.0, 1.0, 1.15, 1.35)), rng.randint(70, 130)))
        d.polygon(shape, fill=shade(pane, tone[0]))
        e.polygon(shape, fill=tone[1])
    save(name + "_color", weather(image, seed, 0.2))
    save(name + "_normal", normal_map(height.filter(ImageFilter.GaussianBlur(2)), 1.6))


def gate_door(save):
    """A plank door with rows of studs and a ring."""
    w, h = 512, 1024
    image, height = Image.new("RGB", (w, h), (104, 58, 42)), Image.new("L", (w, h), 128)
    d, e = ImageDraw.Draw(image), ImageDraw.Draw(height)
    for i in range(5):
        d.line([i * 102, 0, i * 102, h], fill=(70, 18, 16), width=5)
        e.line([i * 102, 0, i * 102, h], fill=50, width=5)
    for r in range(9):
        for c in range(5):
            x, y = 52 + c * 102, 60 + r * 113
            d.ellipse([x - 19, y - 14, x + 21, y + 26], fill=(60, 16, 14))
            d.ellipse([x - 18, y - 18, x + 18, y + 18], fill=(176, 140, 66))
            d.ellipse([x - 11, y - 13, x + 4, y + 2], fill=(232, 206, 134))
            e.ellipse([x - 18, y - 18, x + 18, y + 18], fill=230)
    save("gate_door_color", weather(image, 53, 0.22))
    save("gate_door_normal", normal_map(height.filter(ImageFilter.GaussianBlur(3)), 2.5))


def boards(save):
    """The tool shop's carved board. The other signs are the original's own (take_pictures.py); this one is cut
    again because the original's carver wrote a wrong first two characters on it."""
    w, h = 1024, 512
    image = Image.new("RGB", (w, h), (116, 74, 46))
    grain = noise((w, h), (3, 160), 5).point(lambda v: 170 + v // 3)
    image = ImageChops.multiply(image, Image.merge("RGB", [grain] * 3))
    height = Image.new("L", (w, h), 120)
    d, e = ImageDraw.Draw(image), ImageDraw.Draw(height)
    for inset, fill, up in ((34, (70, 42, 26), 60), (46, (128, 84, 54), 150), (74, (62, 42, 26), 50)):
        d.rounded_rectangle([inset, inset, w - inset, h - inset], 40, fill=fill)
        e.rounded_rectangle([inset, inset, w - inset, h - inset], 40, fill=up)
    font = ImageFont.truetype(BRUSH, 290)
    for dx, dy, ink in ((8, 10, (26, 15, 9)), (-4, -5, (196, 146, 98)), (0, 0, (146, 94, 58))):
        d.text((w / 2 + dx, h / 2 + dy), "道具店", font=font, fill=ink, anchor="mm", stroke_width=4, stroke_fill=ink)
    e.text((w / 2, h / 2), "道具店", font=font, fill=220, anchor="mm", stroke_width=4, stroke_fill=220)
    image = ImageChops.multiply(image, Image.merge("RGB", [grain] * 3))
    save("board_tools_color", weather(ImageEnhance.Brightness(image).enhance(1.35), 5, 0.25))
    save("board_tools_normal", normal_map(height.filter(ImageFilter.GaussianBlur(3)), 3))


def page(save):
    """A book page: columns of short brush strokes that are no real characters."""
    rng = random.Random(77)
    image = Image.new("RGB", (256, 384), (222, 208, 172))
    d = ImageDraw.Draw(image)
    for c in range(8):
        x = 26 + c * 29
        d.line([x + 14, 20, x + 14, 364], fill=(176, 120, 96), width=1)
        for r in range(rng.randint(9, 13)):
            y = 30 + r * 25
            for _ in range(5):
                a, b = rng.randint(-8, 8), rng.randint(-8, 8)
                d.line([x + a, y + b, x + a + rng.randint(-9, 9), y + b + rng.randint(-7, 7)], fill=(44, 36, 32), width=2)
    save("page_color", weather(image, 78, 0.15))


def target(save):
    n = 512
    image = Image.new("RGB", (n, n), (214, 196, 150))
    d = ImageDraw.Draw(image)
    for radius, fill in ((236, (226, 220, 200)), (180, (48, 92, 176)), (110, (226, 202, 70)), (44, (198, 84, 44))):
        d.ellipse([256 - radius, 256 - radius, 256 + radius, 256 + radius], fill=fill)
    save("target_color", weather(image, 67, 0.2))


# --- plants (with alpha) --------------------------------------------------

def cut_out(save, name, image, seed, amount=0.2):
    """Spreads the colour under the empty texels, so edges have no dark rim."""
    alpha = image.getchannel("A")
    color = image.convert("RGB")
    spread = Image.new("RGB", image.size, tuple(int(c) for c in Image.composite(
        color, Image.new("RGB", image.size, (70, 90, 40)), alpha).resize((1, 1), Image.BOX).getpixel((0, 0))))
    for radius in (48, 20, 8, 3):
        blurred = color.copy()
        mask = alpha.filter(ImageFilter.GaussianBlur(radius))
        blurred = Image.composite(color, spread, alpha).filter(ImageFilter.GaussianBlur(radius))
        spread = Image.composite(blurred, spread, mask.point(lambda v: min(255, v * 6)))
    out = weather(Image.composite(color, spread, alpha), seed, amount).convert("RGBA")
    out.putalpha(alpha)
    save(name + "_color", out, alpha=True)


def leaf_shape(d, x, y, angle, length, width, fill, vein):
    c, s = math.cos(angle), math.sin(angle)
    points = []
    for side in (1, -1):
        steps = range(0, 9) if side == 1 else range(8, -1, -1)
        for k in steps:
            t = k / 8
            across = side * width * math.sin(math.pi * t ** 0.8) / 2
            points.append((x + c * length * t - s * across, y + s * length * t + c * across))
    d.polygon(points, fill=fill)
    d.line([x, y, x + c * length * 0.92, y + s * length * 0.92], fill=vein, width=2)


def maple_shape(d, x, y, angle, size, fill, vein):
    points = []
    for k, reach in enumerate((0.34, 0.62, 0.30, 0.9, 0.36, 1.0, 0.36, 0.9, 0.30, 0.62, 0.34)):
        a = angle + math.radians(-130 + 26 * k)
        points.append((x + size * reach * math.cos(a), y + size * reach * math.sin(a)))
    d.polygon(points, fill=fill)
    for k in (1, 3, 5, 7, 9):
        a = angle + math.radians(-130 + 26 * k)
        d.line([x, y, x + size * 0.6 * math.cos(a), y + size * 0.6 * math.sin(a)], fill=vein, width=2)


def leaves(save, name, colors, shape, count, size, seed):
    n = 1024
    image = Image.new("RGBA", (n, n), (0, 0, 0, 0))
    d = ImageDraw.Draw(image)
    rng = random.Random(seed)
    spots = []
    for _ in range(count):
        a, r = rng.uniform(0, 2 * math.pi), (rng.random() ** 0.55) * 400
        spots.append((rng.random(), n / 2 + r * math.cos(a), n / 2 + r * math.sin(a), a + rng.uniform(-0.9, 0.9)))
    for depth, x, y, a in sorted(spots):
        color = shade(rng.choice(colors), 0.55 + 0.55 * depth)
        fill, vein = color + (255,), shade(color, 1.25) + (255,)
        k = rng.uniform(0.8, 1.2)
        if shape == "maple":
            maple_shape(d, x, y, a, size * k, fill, vein)
        else:
            leaf_shape(d, x, y, a, size * k, size * (0.2 if shape == "blade" else 0.55) * k, fill, vein)
    cut_out(save, name, image, seed)


def grass(save):
    w, h = 1024, 512
    image = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    d = ImageDraw.Draw(image)
    rng = random.Random(15)
    for k in range(520):
        depth = k / 520
        x, top = rng.uniform(20, w - 20), rng.uniform(0.35, 0.97) * h
        bend = rng.uniform(-70, 70)
        color = shade(rng.choice([(96, 126, 52), (112, 140, 60), (84, 112, 48), (138, 144, 74)]), 0.6 + 0.6 * depth) + (255,)
        last = None
        for j in range(9):
            t = j / 8
            p = (x + bend * t * t, h - top * t)
            if last:
                d.line([last, p], fill=color, width=max(2, int(9 * (1 - t))))
            last = p
    cut_out(save, "grass", image, 73)


def water_lily(save):
    n = 512
    image = Image.new("RGBA", (n, n), (0, 0, 0, 0))
    d = ImageDraw.Draw(image)
    d.pieslice([16, 16, 496, 496], 12, 348, fill=(78, 118, 62, 255))
    for k in range(18):
        a = math.radians(12 + k * 336 / 17)
        d.line([256, 256, 256 + 232 * math.cos(a), 256 + 232 * math.sin(a)], fill=(112, 148, 84, 255), width=4)
    cut_out(save, "lily", image, 79)


def main():
    folder = pathlib.Path(sys.argv[1])
    wanted = set(sys.argv[2:])
    folder.mkdir(parents=True, exist_ok=True)
    made = []

    def save(name, image, alpha=False):
        path = folder / f"{name}.{'png' if alpha else 'jpg'}"
        image.convert("RGBA" if alpha else "RGB").save(path, **({} if alpha else {"quality": 92}))
        made.append(path.name)

    red, brown, paper = (172, 118, 62), (84, 58, 42), (236, 218, 180)
    jobs = {
        "tile": tile, "rafters": rafters, "ridge": ridge, "beam": beam, "brick": brick,
        "gate_door": gate_door, "boards": boards, "target": target, "page": page, "grass": grass,
        "lily": water_lily,
        "lattice_glass": lambda s: leaded(s, "lattice_glass", (104, 136, 160), 81, False),
        "lattice_green": lambda s: leaded(s, "lattice_green", (72, 158, 132), 82),
        "lattice_dark": lambda s: leaded(s, "lattice_dark", (92, 100, 104), 83),
        "lattice_red": lambda s: lattice(s, "lattice_red", red, paper, 3, "diamond"),
        "lattice_steps": lambda s: lattice(s, "lattice_steps", red, paper, 5, "steps"),
        "lattice_brown": lambda s: lattice(s, "lattice_brown", brown, paper, 7, "grid"),
        "lattice_brown_steps": lambda s: lattice(s, "lattice_brown_steps", brown, paper, 8, "steps"),
        "bamboo_leaf": lambda s: leaves(s, "bamboo_leaf", [(112, 146, 62), (130, 160, 76), (94, 130, 54)], "blade", 330, 170, 20),
    }
    for name, job in jobs.items():
        if not wanted or name in wanted:
            job(save)
    print(len(made), "pictures in", folder)


if __name__ == "__main__":
    main()
