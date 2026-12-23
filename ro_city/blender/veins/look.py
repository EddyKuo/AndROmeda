"""Veins' materials: lime plaster, the domes' grey plaster, yellow sandstone, cactus skin, glazed pots.

Only the veins package imports this, so other towns built in the same process keep their own looks: every name here
starts with ven_ (or lattice_ven_, which the viewer lights by night). grade_veins.py makes the pictures.
"""
from contextlib import contextmanager

import builder

# cells one repeat of the picture covers, roughness
builder.MATERIALS.update({"ven_plaster": (4, 1), "ven_dome": (5, 1), "ven_sand": (6, 1), "ven_cactus": (1.6, 0.8),
                          "lattice_ven_room": (1, 0.9), "ven_canvas": (3, 1)})
builder.PLAIN.update({
    # The chimney pots' old blue-green glaze (des_min04: about 40, 78, 72, in linear light).
    "ven_glaze": ((0.045, 0.105, 0.095), 0.45, 0.0),
    # The skylights' pale blue glass over water tanks (des_min07: about 120, 205, 220).
    "ven_glass": ((0.30, 0.62, 0.70), 0.08, 0.0),
    "ven_iron": ((0.07, 0.065, 0.06), 0.5, 0.6),
    "ven_wood": ((0.30, 0.21, 0.13), 0.85, 0.0),
    "ven_flower": ((0.78, 0.42, 0.55), 0.7, 0.0),
    "ven_spine": ((0.62, 0.58, 0.44), 0.6, 0.0),
})
# Spines and petals are single thin faces, seen from both sides (no picture, so nothing is cut out).
builder.CUT_OUT.update({"ven_spine", "ven_flower"})
builder.BEVEL.update({"ven_plaster": 0.10, "ven_sand": 0.06, "ven_dome": 0.08})
builder.GRIME.update({"ven_plaster": 0.32, "ven_sand": 0.28, "ven_dome": 0.30})
builder.RELIEF.update({"ven_plaster": 0.5, "ven_dome": 0.5})


@contextmanager
def tone(b, tint):
    saved, b.tint = b.tint, tint
    yield
    b.tint = saved
