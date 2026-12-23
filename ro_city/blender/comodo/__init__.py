"""Comodo's models. Each module adds its own to MODELS or PLANTS on import.

Comodo is a beach town in a sea cave: wooden boardwalks on piles over shallow water, thatched huts under big
leaves, broad-leaved trees, lanterns on ropes and braziers. The boardwalks are laid again board by board
(boardwalk.py), the piles turned as driftwood logs (boardwalk.py), the trees grown anew from the original's own
leaf pictures (trees.py). The ground has its own rules (floor.py), which build_town.py uses with --ground comodo.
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
    """build_town.py --ground comodo: sand, grass and the cave's rock (floor.py)."""
    from . import floor
    from .boardwalk import right_way_up
    right_way_up()
    floor.remake(terrain, pictures)
