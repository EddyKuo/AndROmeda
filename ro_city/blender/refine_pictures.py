"""Give the original pictures what today's light needs: grain, relief and what shines by night.

blender ... --python refine_pictures.py -- PICTURES TEXTURES OUT [PART OF]

PICTURES holds index.json (id, name, ground), marks.json ({id: {"k": kind}}), glow.json ({id: [[x0, y0, x1, y1,
"window|lamp|fire|magic"], ...]}, percent from the upper left) and ID.png; TEXTURES the CC0 photographs. Writes
OUT/ID_color.jpg (.png when cut out), ID_normal.jpg and ID_glow.jpg. PART OF shares the work between processes.
The drawing itself stays: a photograph of the same stuff only adds its fine grain, and the drawing's own light and
dark become its relief.
"""
import json
import pathlib
import sys

import bpy
import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, str(pathlib.Path(__file__).parent))
from ground import blur, pixels, step  # noqa: E402

# Kind: the photograph that gives the grain, how much of it, how deep the relief.
KINDS = {
    "stone": ("stone", 0.55, 5.0), "brick": ("rough_brick", 0.40, 6.0), "plaster": ("old_plaster", 0.50, 3.0),
    "roof": ("stone", 0.45, 7.0), "wood": ("brown_planks", 0.40, 4.5), "metal": ("stone", 0.25, 3.5),
    "cloth": ("woven", 0.30, 3.0), "paper": ("old_plaster", 0.15, 0.8), "bark": ("bark", 0.45, 6.0),
    "rock": ("cliff", 0.50, 6.0), "paving": ("stone", 0.50, 5.5), "grass": ("grass", 0.45, 4.0),
    "earth": ("earth", 0.50, 4.0), "sand": ("earth", 0.35, 3.0), "snow": ("old_plaster", 0.12, 1.8),
    "ice": ("old_plaster", 0.15, 2.5), "crystal": ("stone", 0.10, 2.5), "skin": ("old_plaster", 0.20, 2.0),
    "leaf": (None, 0, 2.5), "flower": (None, 0, 2.0), "glass": (None, 0, 1.0), "water": (None, 0, 1.5), "black": (None, 0, 0)}

INK = {"paper": 0, "cloth": 0.3, "skin": 0.2, "crystal": 0.2, "paving": 0.35, "earth": 0.3, "grass": 0.2, "metal": 0.4}  # how much of the drawn lines goes


def photograph(textures, name):
    """Graded ones lie in TEXTURES, the others one folder up."""
    path = textures / f"{name}_color.jpg"
    return path if path.exists() else textures.parent / path.name


def load(path, size):
    image = bpy.data.images.load(str(path), check_existing=False)
    values = pixels(image, size, remove=True)
    return values


def load_own(path):
    """The picture and its alpha as rows from the bottom, at most 1024 a side."""
    image = bpy.data.images.load(str(path), check_existing=False)
    w, h = image.size
    data = np.empty(w * h * 4, np.float32)
    image.pixels.foreach_get(data)
    bpy.data.images.remove(image)
    data = data.reshape(h, w, 4)
    while max(data.shape[:2]) > 1024:
        data = (data[::2, ::2] + data[1::2, ::2] + data[::2, 1::2] + data[1::2, 1::2]) / 4
    return data[:, :, :3].copy(), data[:, :, 3].copy()


def save(values, path, alpha=None):
    h, w = values.shape[:2]
    image = bpy.data.images.new("out", w, h, alpha=alpha is not None)
    image.colorspace_settings.name = "Non-Color"  # the values go through as they are
    data = np.ones((h, w, 4), np.float32)
    data[:, :, :3] = np.clip(values, 0, 1)
    if alpha is not None:
        data[:, :, 3] = alpha
    image.pixels.foreach_set(data.ravel())
    image.filepath_raw, image.file_format = str(path), "PNG" if path.suffix == ".png" else "JPEG"
    image.save(quality=88)
    bpy.data.images.remove(image)


def wide(values, radius):
    """blur() for broad radii, worked out on a quarter of the size."""
    h, w = values.shape[:2]
    if radius < 8 or h % 4 or w % 4 or min(h, w) < 128:
        return blur(values, radius)
    rest = values.shape[2:]
    small = blur(values.reshape(h // 4, 4, w // 4, 4, *rest).mean((1, 3)), max(1, round(radius / 4)))
    for axis in (0, 1):  # straight lines between the middles of the small squares
        n = small.shape[axis]
        at = np.clip((np.arange(n * 4) + 0.5) / 4 - 0.5, 0, n - 1)
        low = at.astype(int)
        part = (at - low).astype(np.float32).reshape([-1 if k == axis else 1 for k in range(small.ndim)])
        small = np.take(small, low, axis) * (1 - part) + np.take(small, np.minimum(low + 1, n - 1), axis) * part
    return small


def half(values):
    return (values[::2, ::2] + values[1::2, ::2] + values[::2, 1::2] + values[1::2, 1::2]) / 4


_grain = {}


def grain(name, h, w, textures):
    """The photograph's fine light and dark round 1, repeated to this size without stretching."""
    if name not in _grain:
        grey = load(photograph(textures, name), 512).mean(2)
        rolled = np.roll(grey, (256, 256), (0, 1))  # the seam of the blur falls where the picture joins itself
        fine = grey / np.maximum(np.roll(blur(rolled, 28), (-256, -256), (0, 1)), 0.02)
        _grain[name] = np.clip((fine - 1) / max(float(fine.std()), 1e-3) * 0.16, -0.5, 0.5)
    return np.tile(_grain[name], (h // 512 + 1, w // 512 + 1))[:h, :w]


def spread_color(color, alpha):
    """What lies under the cut-out parts takes the colour of the edge, so that no fringe shows."""
    kept = (alpha > 0.5).astype(np.float32)
    total, weight = color * kept[:, :, None], kept
    out = color.copy()
    for radius in (2, 8, 32):
        near, amount = wide(total, radius), wide(weight, radius)
        use = (alpha <= 0.5) & (amount > 1e-3)
        if radius == 2:
            out[alpha <= 0.5] = color[alpha > 0.5].mean(0) if kept.any() else 0
            done = np.zeros_like(use)
        use &= ~done
        out[use] = near[use] / amount[use][:, None]
        done |= use
    return out


def shine(color, boxes):
    """The glow picture. A window's panes are what most of its box is like; its bars stay dark."""
    h, w = color.shape[:2]
    out = np.zeros((h, w, 3), np.float32)
    grey = color.mean(2)
    for x0, y0, x1, y1, kind in boxes:
        left, right = sorted((int(x0 * w / 100), int(np.ceil(x1 * w / 100))))
        low, high = sorted((int(h - y1 * h / 100), int(np.ceil(h - y0 * h / 100))))
        left, right, low, high = max(left, 0), min(right, w), max(low, 0), min(high, h)
        if right - left < 3 or high - low < 3:
            continue
        part, own = grey[low:high, left:right], color[low:high, left:right]
        ys, xs = np.mgrid[0:high - low, 0:right - left]
        edge = np.minimum(np.minimum(xs + 1, right - left - xs), np.minimum(ys + 1, high - low - ys))
        soft = np.clip(edge / max(2.0, 0.03 * min(h, w)), 0, 1)
        if kind == "window":
            cut = 0.5 * (np.percentile(part, 10) + np.percentile(part, 90))
            wide = max(0.04, 0.3 * float(part.max() - part.min()))
            bright = step(part, cut - wide / 2, cut + wide / 2)
            if float(part.max() - part.min()) < 0.12:
                pane = np.ones_like(part)
            else:
                pane = bright if bright.mean() > 0.5 else 1 - bright
            up = ys / max(high - low - 1, 1)  # brighter towards the lamp inside
            value = (pane * (0.55 + 0.35 * up) + 0.04)[:, :, None] * np.array((1.0, 0.62, 0.27))
        elif kind == "lamp":
            value = step(part, 0.25, 0.75)[:, :, None] * (0.35 * own + 0.65 * np.array((1.0, 0.72, 0.36)))
        elif kind == "fire":
            value = step(own[:, :, 0], 0.35, 0.85)[:, :, None] * own * np.array((1.0, 0.85, 0.7))
        else:
            value = step(part, 0.2, 0.8)[:, :, None] * own * 0.8
        out[low:high, left:right] = np.maximum(out[low:high, left:right], value * soft[:, :, None])
    return out


def refine(source, kind, boxes, textures, out):
    color, alpha = load_own(source)
    cut = bool((alpha < 0.5).any())
    if cut:
        color = spread_color(color, alpha)
    photo, amount, deep = KINDS.get(kind, KINDS["stone"])
    h, w = color.shape[:2]
    raw = color
    grey = blur(color.mean(2), 1)
    round_about = wide(grey, max(4, min(h, w) // 40))
    lamp = shine(raw, boxes) if boxes else None
    if photo:
        matter = step(grey, 0.02, 0.12)
        glass = 1 - np.clip(lamp.max(2) * 1.6, 0, 1) if lamp is not None else 1
        fine = grain(photo, h, w, textures) * amount * matter * glass
        # The drawing has black lines where the light now makes the shade: they fade into what lies round them.
        near = wide(color, max(3, min(h, w) // 90))
        ink = (1 - step(grey / np.maximum(round_about, 0.02), 0.35, 0.95)) * step(round_about, 0.10, 0.25) * INK.get(kind, 0.5)
        color = color + (near * 0.72 - color) * (ink * glass)[:, :, None]
        color = color * (1 + fine)[:, :, None]
    else:
        fine = 0
    save(color, out.with_name(out.name + ("_color.png" if cut else "_color.jpg")), alpha if cut else None)
    if deep:
        # Broad shapes from the drawing, small ones from the photograph. Bright writing is not higher.
        body = np.tanh((grey - round_about) * 4) / 4 + 0.35 * (round_about - wide(grey, max(8, min(h, w) // 12)))
        high = body + 0.12 * fine
        dx, dy = np.gradient(high, axis=1), np.gradient(high, axis=0)
        scale = deep * max(h, w) / 1024
        normal = np.stack([-dx * scale, -dy * scale, np.ones_like(high)], 2)
        normal = half(normal) if min(h, w) >= 512 else normal
        save(normal / np.linalg.norm(normal, axis=2, keepdims=True) * 0.5 + 0.5, out.with_name(out.name + "_normal.jpg"))
    if lamp is not None and lamp.any():
        save(half(lamp) if min(h, w) >= 256 else lamp, out.with_name(out.name + "_glow.jpg"))


def main():
    folder, textures, out, *share = sys.argv[sys.argv.index("--") + 1:]
    folder, textures, out = map(pathlib.Path, (folder, textures, out))
    part, of = (int(x) for x in share) if share else (0, 1)
    out.mkdir(parents=True, exist_ok=True)
    index, marks, glow = (json.loads((folder / f"{n}.json").read_text(encoding="utf-8")) for n in ("index", "marks", "glow"))
    for entry in index[part::of]:
        key = str(entry["id"])
        refine(folder / f"{key}.png", marks[key]["k"], glow.get(key, []), textures, out / key)
    print("PICTURES", len(index[part::of]))


if __name__ == "__main__":
    main()
