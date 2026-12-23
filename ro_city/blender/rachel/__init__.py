"""Rachel's models. Each module adds its own to MODELS or PLANTS on import.

Rachel is built with build_town.py (--made rachel=... first, then prontera and payon, --hand): what is not made here
is lent by Prontera or Payon or refined by refine.py. The keys are the models' whole paths in the GRF
("data/model/라헬/나무01.rsm"): Rachel's file names (나무01, 벤치, 가로등) are those of other towns' models too.
"""
MODELS, PLANTS = {}, {}
PICTURES = {}  # what take_pictures.py cuts out of the original's pictures, in its PIECES format
LEAVES = {}    # and its leaf sheets
SYMMETRIC = set()
SCATTER = True  # tufts of grass and pebbles where the ground is grass (scatter.py)
TUFT_DENSITY = 0.8

R = "data/model/라헬/"


def stands_for(*names, symmetric=False, plant=False):
    """The function that follows makes the model in the place of these originals (GRF paths)."""
    def keep(function):
        for name in names:
            (PLANTS if plant else MODELS)[name] = function
            if symmetric:
                SYMMETRIC.add(name)
        return function
    return keep


from .look import GROUND  # noqa: E402,F401
