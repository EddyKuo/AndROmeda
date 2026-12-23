"""Lighthalzen's models. Each module adds its own to MODELS or PLANTS on import.

The town is built by _build.py: these models in the place of the originals they stand for, the models of
Prontera and Payon that the auto-refined town already borrowed, refine.py for the rest, and its own ground.
Some file names are used twice in the town (리히타르젠/나무01 and 나무잡초꽃/나무01), so a model may name the
folder of the original it stands for; _build.py then leaves the other one alone.
"""
MODELS, PLANTS = {}, {}
PICTURES = {}  # what take_pictures.py cuts out of the original's pictures, in its PIECES format
LEAVES = {}    # and its leaf sheets
SYMMETRIC = set()  # look the same from left and right: a mirrored placement may stand unmirrored
FOLDERS = {}  # file name -> the folder (under data/model/) of the original it stands for, where it matters


def stands_for(*names, symmetric=False, plant=False, folder=None):
    """The function that follows makes the model in the place of these originals (file names without .rsm)."""
    def keep(function):
        for name in names:
            (PLANTS if plant else MODELS)[name] = function
            if symmetric:
                SYMMETRIC.add(name)
            if folder:
                FOLDERS[name] = folder
        return function
    return keep
