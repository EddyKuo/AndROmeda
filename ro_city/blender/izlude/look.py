"""Izlude's floor: Prontera's paving and meadows (ground.paved_town), and its own rule for the cliffs of the islands."""
import numpy as np

CLIFF = "프론절벽"
SIZE = 512
PALE = (1.40, 1.41, 1.46)  # paved_town darkens stones to about 0.6 of the picture; Izlude's stay pale


def GROUND(tile, short, source):
    """(colour, normal, weights) of one floor picture; ground.remake calls it for Izlude.

    The pictures are kept at 512 (ground.SIZE is 1024): twenty floor pictures at 1024 took 240 MiB of the graphics
    card's memory, and the photographs' grain lies in the world-wide grass, earth and rock layers anyway."""
    color, normal, weights = _floor(tile, short, source)
    return _half(color), _half(normal), weights


def _half(values):
    import ground
    if values is None or values.shape[0] <= SIZE:
        return values
    return ground.small(values, SIZE)


def _floor(tile, short, source):
    import ground
    if CLIFF not in short:
        color, normal, weights = ground.paved_town(tile, short, source)
        if not any(k in short for k in ("초원", "흙")):
            # Prontera's tone darkens its stones by about 0.6; Izlude's are the pale stones of the original.
            color = np.clip(color * np.array(PALE, np.float32), 0, 1)
        return color, normal, weights
    # Layered rock: the drawing's own strata made into relief, a photograph's grain and lichen in it, the grass on top
    # of the islands where the picture has grass.
    grass, moss = ground.split(tile)
    grey = ground.blur(tile.mean(2), 1)
    broad = ground.blur(grey, 6)
    dx, dy = np.gradient(grey * 0.6 + broad * 0.4, axis=1), np.gradient(grey * 0.6 + broad * 0.4, axis=0)
    drawn = np.stack([-dx * 9, -dy * 9, np.ones_like(grey)], 2)
    photo = source["cliff"][1] * 2 - 1
    normal = drawn / np.linalg.norm(drawn, axis=2, keepdims=True) + photo * (0.55, 0.55, 0)
    normal = normal / np.linalg.norm(normal, axis=2, keepdims=True) * 0.5 + 0.5
    grain = source["cliff"][0].mean(2)
    grain = grain / grain.mean()
    worn = 0.88 + 0.12 * ground._spots(ground.SIZE, 3, 23)
    shade = 0.55 + 0.45 * grain * worn
    tone = np.array((0.95, 0.93, 0.86), np.float32)  # a little warmer and greyer than the drawing's green-grey
    rock = tile * 0.25 + tile.mean(2, keepdims=True) * 0.75
    color = rock * tone * shade[:, :, None]
    color = color * (1 - 0.35 * moss[:, :, None]) + np.array((0.30, 0.33, 0.20), np.float32) * 0.35 * moss[:, :, None]
    none = np.zeros(grey.shape, np.float32)
    green = ground.meadow(tile)
    color = color * (1 - green[:, :, None]) + tile * green[:, :, None]
    return color, normal, (np.maximum(grass, green * 0.5), none, none)
