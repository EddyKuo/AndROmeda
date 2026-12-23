"""Alberta's models. Each module adds its own to MODELS or PLANTS on import.

The rest of the town (the Christmas things, the small props) goes through refine.py: build_town.py --made alberta=...
lends these to the places of the originals they stand for, and --town alberta lays the ground of paving.py.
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
    """The town's own floor (build_town.py --town alberta)."""
    from . import paving
    paving.remake(terrain, water, pictures)
