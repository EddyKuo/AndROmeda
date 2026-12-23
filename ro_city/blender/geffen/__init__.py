"""Geffen's models. Each module adds its own to MODELS or PLANTS on import; the rest of the map is refined
(build_city.py --refine)."""
MODELS, PLANTS = {}, {}
PICTURES = {}  # what take_pictures.py cuts out of the original's pictures, in its PIECES format
LEAVES = {}    # and its leaf sheets
SYMMETRIC = set()  # look the same from left and right: a mirrored placement may stand unmirrored
SPRINGS = ""   # Geffen has no water


def stands_for(*names, symmetric=False, plant=False):
    """The function that follows makes the model in the place of these originals (file names without .rsm)."""
    def keep(function):
        for name in names:
            (PLANTS if plant else MODELS)[name] = function
            if symmetric:
                SYMMETRIC.add(name)
        return function
    return keep

