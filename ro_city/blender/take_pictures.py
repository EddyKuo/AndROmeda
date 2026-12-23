"""Cut the signs and carved panels out of the original map's own pictures.

blender --background --factory-startup --python take_pictures.py -- ORIGINAL.glb FOLDER [NAME ...]

What a sign says must be what the game's sign says, so those are not drawn
again. The results stay on this computer with the other original files and are
not in the repository (docs/2-dev/24-city/242-payon-city-build-and-use.md).
"""
import pathlib
import sys

import bpy
import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, str(pathlib.Path(__file__).parent))
import towns  # noqa: E402

# name: (original picture, left, top, right, bottom as shares of it, quarter turns to the right, relief)
PIECES = {
    "banner_shop": ("pay_gan copy", 0.102, 0.146, 0.297, 0.806, 0, 0.5),
    "banner_inn": ("pay_gan copy", 0.768, 0.314, 0.955, 0.966, 0, 0.5),
    "board_hall": ("pe_kungdoor", 0.736, 0.022, 0.955, 0.388, 3, 1),
    "board_east": ("pe_outerdoor02", 0.638, 0.010, 0.938, 0.585, 3, 1),
    "board_middle": ("gp-gate-r1", 0.390, 0.585, 0.632, 0.690, 0, 1),
    "board_hexagon": ("py_sb02", 0.004, 0.810, 0.238, 0.990, 0, 1),
    "board_gate": ("pay_wa006", 0.024, 0.068, 0.282, 0.242, 0, 2),
    "board_axes": ("py_ws07", 0.337, 0.258, 0.972, 0.596, 0, 3),
    "board_dragons": ("w_09", 0.078, 0.355, 0.930, 0.772, 0, 2),
    "board_wine": ("pay_beer3 copy", 0.008, 0.710, 0.366, 0.994, 0, 3),
    "post_man": ("ss-jang2 copy", 0.163, 0.076, 0.263, 0.728, 0, 2),
    "post_woman": ("ss-jang2222 copy", 0.163, 0.076, 0.263, 0.728, 0, 2),
    "notice": ("ch-side1", 0.0, 0.0, 1.0, 1.0, 0, 1),
    "wall_panel": ("pe_outerwall", 0.0, 0.105, 1.0, 0.905, 0, 3),
    "wall_corner": ("pe_outerwallco", 0.0, 0.105, 0.665, 0.905, 0, 3),
    "wall_pier": ("pe_outerwallpill", 0.0, 0.075, 1.0, 0.885, 0, 3),
    "board_gate_whole": ("pay_wa006", 0.004, 0.037, 0.318, 0.266, 0, 2),
    "lattice_pay_gold": ("pe_kungdoor", 0.058, 0.454, 0.367, 0.758, 0, 2),
    "lattice_pay_green": ("pe_kungwe02", 0.163, 0.373, 0.472, 0.586, 0, 2),
    "pay_dancheong_a": ("pe_kungwe01", 0.088, 0.012, 0.912, 0.108, 0, 1),
    "pay_dancheong_b": ("pe_kungwe01", 0.088, 0.122, 0.912, 0.218, 0, 1),
    "pay_fret": ("pay_wa003", 0.0, 0.0, 0.6, 0.088, 0, 2),
    "pay_carved_panel": ("pay_wa004", 0.130, 0.113, 0.468, 0.613, 0, 3),
    "pay_pillar": ("pay_wa005", 0.545, 0.0, 0.634, 0.388, 0, 1),
    "canvas": ("py_tt1", 0.030, 0.030, 0.570, 0.465, 0, 1),
}
# Pictures with the shadow of the eaves painted over their upper part; ours falls there by itself.
SHADED = {"lattice_pay_green"}
# The leaf sheets, cut out where they are empty: name: (original picture, gain in red, green and blue)
LEAVES = {
    "pine": ("sotree_02", (1.05, 1.0, 1.15)), "cedar": ("ma_tree02", (1.0, 1.0, 1.0)), "broad": ("leaf_10", (1.1, 1.05, 1.0)),
    "bush": ("mo-leaves1", (1.0, 1.0, 1.0)), "ginkgo": ("pron-leaf_1", (1.0, 0.92, 1.0)), "maple": ("pron-leaf_2", (0.95, 1.0, 1.0)),
    "jade_pine": ("myo-contree2", (1.6, 1.45, 1.7)),
}


def cut_out(name, picture, gain, folder):
    """Spreads the leaves' colour over the empty part, so that their edges have no dark rim."""
    image = find(picture)
    w, h = image.size
    pixels = np.empty(w * h * 4, np.float32)
    image.pixels.foreach_get(pixels)
    pixels = pixels.reshape(h, w, 4)
    color, alpha = pixels[:, :, :3] * np.array(gain, np.float32), pixels[:, :, 3].copy()
    if alpha.min() > 0.5:
        alpha = (pixels[:, :, :3].max(2) > 0.10).astype(np.float32)
    # Dark lines drawn round the leaves belong to the empty part.
    alpha[(pixels[:, :, :3].max(2) < 0.09)] = 0
    alpha[:3], alpha[-3:], alpha[:, :3], alpha[:, -3:] = 0, 0, 0, 0
    known = alpha > 0.5
    mean = color[known].mean(0)
    filled, weight = np.where(known[:, :, None], color, 0), known.astype(np.float32)
    for _ in range(24):
        total, count = filled * weight[:, :, None], weight.copy()
        for axis in (0, 1):
            total = total + np.roll(total, 1, axis) + np.roll(total, -1, axis)
            count = count + np.roll(count, 1, axis) + np.roll(count, -1, axis)
        grown = total / np.maximum(count, 1e-6)[:, :, None]
        filled = np.where(known[:, :, None], color, grown)
        weight = (count > 0).astype(np.float32)
    filled = np.where((weight > 0)[:, :, None], filled, mean)
    save(name + "_color", np.clip(filled, 0, 1), folder, True, alpha)
    print("LEAVES", name, "cover", round(float(known.mean()), 2))


def find(picture):
    """The original picture of that name, without its extension; the part before the first dot is enough where only one has it."""
    names = {i.name.split("/")[-1]: i for i in bpy.data.images}
    whole = [i for n, i in names.items() if picture == n.rsplit(".", 1)[0]]
    return whole[0] if whole else next(i for n, i in names.items() if picture == n.split(".")[0])


def evened(pixels):
    """The picture with its rows as light as its lightest ones."""
    rows = pixels.mean((1, 2))
    wide = len(rows) // 6
    soft = np.convolve(np.pad(rows, wide, mode="edge"), np.ones(2 * wide + 1) / (2 * wide + 1), "valid")
    return np.clip(pixels * np.clip(np.percentile(soft, 90) / soft, 1, 2.2)[:, None, None], 0, 1)


def save(name, pixels, folder, color, alpha=None):
    h, w = pixels.shape[:2]
    image = bpy.data.images.new(name, w, h, alpha=alpha is not None)
    image.colorspace_settings.name = "sRGB" if color else "Non-Color"
    flat = np.ones((h, w, 4), np.float32)
    flat[:, :, :3] = pixels
    if alpha is not None:
        image.alpha_mode = "CHANNEL_PACKED"
        flat[:, :, 3] = alpha
    image.pixels.foreach_set(flat.ravel())
    image.filepath_raw = str(folder / f"{name}.png")
    image.file_format = "PNG"
    image.save()


def main():
    original, folder, *wanted = sys.argv[sys.argv.index("--") + 1:]
    town = towns.of_file(original)
    if town == "payon":
        pieces, leaves = PIECES, LEAVES
    else:
        towns.load(town)
        pieces, leaves = sys.modules[town].PICTURES, sys.modules[town].LEAVES
    pieces, leaves = ({k: v for k, v in group.items() if not wanted or k in wanted} for group in (pieces, leaves))
    folder = pathlib.Path(folder)
    bpy.ops.import_scene.gltf(filepath=original)
    for name, (picture, left, top, right, bottom, turns, relief) in pieces.items():
        image = find(picture)
        w, h = image.size
        pixels = np.empty(w * h * 4, np.float32)
        image.pixels.foreach_get(pixels)
        pixels = pixels.reshape(h, w, 4)[round(h * (1 - bottom)):round(h * (1 - top)), round(w * left):round(w * right), :3]
        pixels = np.rot90(pixels, turns).copy()  # rows run upwards
        if name in SHADED:
            pixels = evened(pixels)
        save(name + "_color", pixels, folder, True)
        grey = pixels.mean(2)
        dx, dy = np.gradient(grey, axis=1), np.gradient(grey, axis=0)
        normal = np.stack([-dx * relief * 3, -dy * relief * 3, np.ones_like(grey)], 2)
        normal /= np.linalg.norm(normal, axis=2, keepdims=True)
        save(name + "_normal", normal * 0.5 + 0.5, folder, False)
    for name, (picture, gain) in leaves.items():
        cut_out(name, picture, gain, folder)
    print("TAKEN", len(pieces) + len(leaves), "pictures in", folder)


main()
