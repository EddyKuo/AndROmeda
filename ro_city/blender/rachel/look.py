"""Rachel's floor: pale cobbles and temple slabs, dry straw-coloured ground with green grass in it, grey cliffs.

ground.remake calls GROUND for every floor picture of the map (build_town.py --hand). The pictures are kept at 512
(ground.SIZE is 1024), as Izlude's: the photographs' grain lies in the world-wide grass, earth and rock layers.
"""
import numpy as np

SIZE = 512
STONES = ("마을바닥", "신전바닥")
FIELD = "필드"
CLIFF = "절벽"


def GROUND(tile, short, source):
    """(colour, normal, weights) of one floor picture."""
    color, normal, weights = _floor(tile, short, source)
    return _half(color), _half(normal), weights


def _half(values):
    import ground
    if values is None or values.shape[0] <= SIZE:
        return values
    return ground.small(values, SIZE)


def _relief(tile, strength):
    import ground
    grey = ground.blur(tile.mean(2), 1)
    dx, dy = np.gradient(grey, axis=1), np.gradient(grey, axis=0)
    normal = np.stack([-dx * strength, -dy * strength, np.ones_like(grey)], 2)
    return normal / np.linalg.norm(normal, axis=2, keepdims=True) * 0.5 + 0.5


def _floor(tile, short, source):
    import ground
    none = np.zeros(tile.shape[:2], np.float32)
    if any(k in short for k in STONES):
        # The original's own stones, their colours kept (the temple's blue-grey slabs among the white ones): relief from
        # their light, a photograph's grain, a little wear, dirt in the joints.
        grass, _ = ground.split(tile)
        grey = ground.blur(tile.mean(2), 1)
        grain = source["stone"][0].mean(2)
        grain = grain / grain.mean()
        worn = 0.9 + 0.1 * ground._spots(tile.shape[0], 4, 11)
        joints = ground.step(grey / ground.blur(grey, 24), 0.72, 1.0)
        shade = (0.8 + 0.2 * grain * worn) * (0.86 + 0.14 * joints)
        return np.clip(tile * shade[:, :, None], 0, 1), _relief(tile, 5), (np.maximum(grass, 0), none, none)
    if CLIFF in short and FIELD in short:
        return _cliff(tile, source)
    if FIELD in short:
        # Dry straw-coloured grass: the drawing's own, its light made into a little relief and a photograph's grain on
        # it; where the drawing is green the living grass grows.
        grass, _ = ground.split(tile)
        grain = source["earth_ground"][0].mean(2)
        grain = 0.82 + 0.18 * grain / grain.mean()
        worn = 0.9 + 0.1 * ground._spots(tile.shape[0], 3, 31)
        return tile * (grain * worn)[:, :, None], _relief(tile, 3), (np.maximum(grass, 0), none, none)
    # Walls of the ground (pictures of houses and the temple drawn on the terrain): the drawing, with its relief.
    return tile, _relief(tile, 4), None


def _cliff(tile, source):
    """Grey rock: the drawing's strata made into relief, a photograph's grain, grass on top where the picture has it."""
    import ground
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
    worn = 0.88 + 0.12 * ground._spots(ground.SIZE, 3, 29)
    color = tile * (0.6 + 0.4 * grain * worn)[:, :, None]
    none = np.zeros(grey.shape, np.float32)
    return color, normal, (np.maximum(grass, 0), none, none)
