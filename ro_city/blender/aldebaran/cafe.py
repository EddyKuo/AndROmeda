"""The canal-side cafés: striped parasols, round tables on three legs, slatted chairs (파라솔*).

Sizes are the originals': the parasol's canopy a hexagon 1.6 across its corners from 2.2 to 3.3 high on a pole,
the table 2 across at 0.9 to 1.4 (its top and a skirt) on three splayed legs, the chair's seat at 0.6 to 0.7 with
its back leaning up to 1.6 at +y. The painted wood is blue-grey as drawn; the canopies blue and cream (파라솔1)
or cream and blue the other way round (파라솔2).
"""
import math

import builder

from . import stands_for
from .kit import toned

builder.MATERIALS.update({"ald_cloth_blue": (1.2, 0.95), "ald_cloth_cream": (1.2, 0.95), "ald_cloth_white": (1.2, 0.95),
                          "ald_cloth_check": (1, 0.95)})
builder.PLAIN.pop("ald_cloth_blue", None)
builder.PLAIN.pop("ald_cloth_cream", None)


@stands_for("파라솔1", "파라솔2")
def parasol(b):
    first, second = ("ald_cloth_blue", "ald_cloth_cream")[::1 if b.model == "파라솔1" else -1]
    b.box("ald_iron", (-0.05, -0.05, 0), (0.05, 0.05, 3.25))
    b.box("ald_iron", (-0.22, -0.22, 0), (0.22, 0.22, 0.08))
    apex, rim, drop = 3.3, 2.55, 2.28
    corners = [(1.62 * math.cos(math.radians(60 * k)), 1.62 * math.sin(math.radians(60 * k))) for k in range(6)]
    for k in range(6):
        (ax, ay), (cx, cy) = corners[k], corners[(k + 1) % 6]
        mat = first if k % 2 else second
        # The panel sags a little between its ribs: a crease down its middle.
        mx, my = (ax + cx) / 2 * 0.93, (ay + cy) / 2 * 0.93
        b.face(mat, [(ax, ay, rim), (mx, my, rim - 0.04), (0, 0, apex)], [(0, 0), (0.5, 0), (0.25, 1.1)])
        b.face(mat, [(mx, my, rim - 0.04), (cx, cy, rim), (0, 0, apex)], [(0.5, 0), (1, 0), (0.75, 1.1)])
        # The valance hanging round the rim, both faces.
        quad = [(ax, ay, drop), (cx, cy, drop), (cx, cy, rim), (ax, ay, rim)]
        b.face(mat, quad, [(0, 0), (1, 0), (1, 0.25), (0, 0.25)])
        toned(b, 0.6, lambda quad=quad, mat=mat: b.face(mat, quad[::-1], [(0, 0.25), (1, 0.25), (1, 0), (0, 0)]))
        # Ribs underneath, and the finial.
        b.beam("ald_iron", (0, 0, apex - 0.12), (ax * 0.98, ay * 0.98, rim - 0.04), 0.035, 0.035)
    b.lathe("ald_iron", [(0.09, apex - 0.05), (0.07, apex + 0.08), (0.0, apex + 0.16)], 6)
    # Underneath, the canopy darker.
    for k in range(6):
        (ax, ay), (cx, cy) = corners[k], corners[(k + 1) % 6]
        mat = first if k % 2 else second
        toned(b, 0.55, lambda ax=ax, ay=ay, cx=cx, cy=cy, mat=mat: b.face(mat, [(cx, cy, rim - 0.01), (ax, ay, rim - 0.01), (0, 0, apex - 0.03)]))


@stands_for("파라솔1_탁자")
def table(b):
    """A hexagonal table under a white cloth that hangs in folds to 0.95, a checked napkin laid on top."""
    rim = [(1.0 * math.cos(math.radians(60 * k)), 0.9 * math.sin(math.radians(60 * k))) for k in range(6)]
    top, hem = 1.38, 0.95
    b.face("ald_cloth_white", [(x, y, top) for x, y in rim])
    folds = 5  # on each side
    for k in range(6):
        (ax, ay), (cx, cy) = rim[k], rim[(k + 1) % 6]
        for i in range(folds):
            t0, t1 = i / folds, (i + 1) / folds
            p0 = (ax + (cx - ax) * t0, ay + (cy - ay) * t0)
            p1 = (ax + (cx - ax) * t1, ay + (cy - ay) * t1)
            out0, out1 = (1.06 if i % 2 else 1.0), (1.0 if i % 2 else 1.06)  # the hem waves in and out
            quad = [(p0[0] * out0, p0[1] * out0, hem + 0.03 * (i % 2)), (p1[0] * out1, p1[1] * out1, hem + 0.03 * ((i + 1) % 2)),
                    (p1[0], p1[1], top), (p0[0], p0[1], top)]
            b.face("ald_cloth_white", quad, [(t0, 0), (t1, 0), (t1, 0.45), (t0, 0.45)])
            toned(b, 0.5, lambda quad=quad: b.face("ald_cloth_white", quad[::-1]))
    s = 0.5
    b.face("ald_cloth_check", [(-s, -s * 0.9, top + 0.01), (s * 0.9, -s, top + 0.01), (s, s * 0.9, top + 0.01), (-s * 0.9, s, top + 0.01)],
           [(0, 0), (1, 0), (1, 1), (0, 1)])
    for k in range(3):
        a = math.radians(90 + 120 * k)
        b.beam("ald_iron", (0.55 * math.cos(a), 0.55 * math.sin(a), 0), (0.08 * math.cos(a), 0.08 * math.sin(a), hem + 0.1), 0.07, 0.07)


@stands_for("파라솔1_의자")
def chair(b):
    w, seat = 0.38, 0.64
    b.box("ald_planks", (-w, -0.4, seat), (w, 0.32, seat + 0.07), bottom=True)
    for x in (-w + 0.04, w - 0.04):
        b.beam("ald_planks", (x, -0.45, 0), (x, -0.36, seat), 0.07, 0.07)  # front legs, a little splayed
        b.beam("ald_planks", (x, 0.38, 0), (x, 0.28, seat), 0.07, 0.07)
        b.beam("ald_planks", (x, 0.28, seat), (x, 0.47, 1.5), 0.07, 0.07)  # the back's uprights
    b.beam("ald_planks", (-w, 0.45, 1.42), (w, 0.48, 1.42), 0.12, 0.05)
    b.beam("ald_planks", (-w, 0.37, 1.02), (w, 0.39, 1.02), 0.06, 0.04)
    for k in range(5):
        x = -0.24 + 0.12 * k
        b.beam("ald_planks", (x, 0.34, seat + 0.07), (x, 0.45, 1.38), 0.06, 0.025)
