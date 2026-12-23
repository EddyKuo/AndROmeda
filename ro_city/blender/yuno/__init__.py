"""Yuno's models. Each module adds its own to MODELS or PLANTS on import.

Yuno is built with build_city.py --refine (see README.md): the models here first, then the hand-made ones of
Prontera and Payon that Yuno also uses (--made), then refine.py for the rest; the ground by remake_ground() below.
"""
MODELS, PLANTS = {}, {}
PICTURES = {}  # take_pictures.py's format; Yuno cuts its pictures in grade_yuno.py instead, so this stays empty
LEAVES = {}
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
    from . import floor
    return floor.remake(terrain, pictures)
