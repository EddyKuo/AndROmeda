"""Izlude's models. Each module adds its own to MODELS or PLANTS on import.

Izlude is built with build_town.py (--made izlude=... first, then prontera and payon, --hand): what is not made here
is lent by Prontera or Payon or refined by refine.py. A key may be the model's whole path in the GRF
("data/model/리히타르젠/나무02.rsm") where two models share a file name.
"""
MODELS, PLANTS = {}, {}
PICTURES = {}  # what take_pictures.py cuts out of the original's pictures, in its PIECES format
LEAVES = {}    # and its leaf sheets
SYMMETRIC = set()
SCATTER = True  # tufts of grass and pebbles on the ground (scatter.py), at half Payon's density
TUFT_DENSITY = 1.0


def stands_for(*names, symmetric=False, plant=False):
    """The function that follows makes the model in the place of these originals (file names without .rsm)."""
    def keep(function):
        for name in names:
            (PLANTS if plant else MODELS)[name] = function
            if symmetric:
                SYMMETRIC.add(name)
        return function
    return keep


from .look import GROUND  # noqa: E402,F401
