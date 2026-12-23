"""Morocc's models. Each module adds its own to MODELS or PLANTS on import.

Most buildings are remade from the original's own walls (kit.remake): the same planes, with windows, doors, sills,
ledges and stone feet made solid, plain render in photographs and the roofs in real slate courses. The palms, the
cactus and the grass tufts are grown anew (palms.py). The ground has its own rules (floor.py), which build_town.py
uses with --ground morocc.
"""
MODELS, PLANTS = {}, {}
PICTURES = {}  # what take_pictures.py cuts out of the original's pictures, in its PIECES format
LEAVES = {}    # and its leaf sheets
SYMMETRIC = set()  # look the same from left and right: a mirrored placement may stand unmirrored


def stands_for(*names, symmetric=False, plant=False):
    """The function that follows makes the model in the place of these originals (file names without .rsm)."""
    def keep(function):
        for name in names:
            (PLANTS if plant else MODELS)[name] = function
            if symmetric:
                SYMMETRIC.add(name)
        return function
    return keep


def remake_ground(terrain, water, pictures):
    """build_town.py --ground morocc: the sand and the paving (floor.py)."""
    from . import floor
    floor.remake(terrain, pictures)
