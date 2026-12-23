"""Einbroch's models. Each module adds its own to MODELS or PLANTS on import."""
MODELS, PLANTS = {}, {}
PICTURES = {}  # what take_pictures.py cuts out of the original's pictures, in its PIECES format
LEAVES = {}    # and its leaf sheets
SYMMETRIC = set()  # look the same from left and right: a mirrored placement may stand unmirrored
# Models whose original moving parts stay (refined as in other towns) beside the new still part: the new part is
# built round them, at the original's sizes, so the fans and gears still turn where they did.
KEEP_MOVING = set()
SPRINGS = ""


def stands_for(*names, symmetric=False, plant=False, keep_moving=False):
    """The function that follows makes the model in the place of these originals (file names without .rsm)."""
    def keep(function):
        for name in names:
            (PLANTS if plant else MODELS)[name] = function
            if symmetric:
                SYMMETRIC.add(name)
            if keep_moving:
                KEEP_MOVING.add(name)
        return function
    return keep


def remake_ground(terrain, water, pictures):
    """build_town.py lays Einbroch's ground with this (floor.py). It is the last step before the export, so the
    pictures are made smaller here too (smaller.py)."""
    from .floor import remake
    from .smaller import shrink
    remake(terrain, water, pictures)
    shrink()
