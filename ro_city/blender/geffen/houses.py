"""Geffen's houses: cream stone in a frame of brown timber, a lilac plinth and a lilac dentil frieze under the eaves,
mauve slate roofs. 민가02 (the commonest: a tall gabled house with a lean-to) and 민가01 (a hall between four
six-sided turrets). Measures are the originals' (originals.py describe)."""
import math
import random

from mathutils import Matrix

from builder import turn
from prontera.castle import dentils, flat, mixed, pane, tone
from prontera.kit import chimney, drum, framed, gable, on_drum, roof, round_roof, window

from . import stands_for
from .look import LILAC, aged, within_original

SHUTTERS = "shutter_cream"


def plinth(b, x0, x1, high=0.75, out=0.1):
    with tone(b, mixed(LILAC, 0.9)):
        b.box("gef_lilac", (x0, -out, 0.0), (x1, 0.03, high))
    with tone(b, 0.55):
        b.box("timber", (x0, -out - 0.04, high), (x1, 0.03, high + 0.2), bottom=True)


def frieze(b, x0, x1, z, high=0.55):
    """The lilac band over a row of little hanging blocks under the eaves."""
    dentils(b, x0, x1, z - high, high, max(3, round((x1 - x0) / 0.32)), 0.14, mat="gef_lilac", tint=LILAC)


def storey_band(b, x0, x1, z):
    with tone(b, 0.55):
        b.box("timber", (x0, -0.16, z - 0.14), (x1, 0.03, z + 0.14), bottom=True)


def flower_box(b, x, z, w=1.1):
    with tone(b, 0.6):
        b.box("timber", (x - w / 2, -0.42, z - 0.32), (x + w / 2, -0.02, z))
    rng = random.Random(round(x * 10 + z))
    for k in range(9):
        px, pz = x + rng.uniform(-w / 2 + 0.1, w / 2 - 0.1), z + rng.uniform(-0.05, 0.25)
        colour = rng.choice(((0.75, 0.30, 0.32), (0.85, 0.55, 0.30), (0.80, 0.70, 0.62), (0.22, 0.38, 0.14), (0.25, 0.42, 0.16)))
        with tone(b, colour):
            b.box("cloth_white", (px - 0.11, -0.4 + rng.uniform(0, 0.15), pz - 0.08), (px + 0.11, -0.12, pz + 0.12))


# --- 민가02 ---------------------------------------------------------------------

@stands_for("민가02")
@aged
@within_original(0.92, 0.93)
def tall_house(b):
    """Two storeys and a gable to the south and north, a lean-to on the west, its door deep under an arch."""
    m, w, d = 1.4, 6.0, 9.8   # the main block: x -1.6 .. 4.4
    eave, peak = 8.9, 11.7
    with b.within(Matrix.Translation((m, 0, 0))):
        for angle in (0, 180):
            with b.within(turn(angle) @ Matrix.Translation((0, -d / 2, 0))):
                plinth(b, -w / 2, w / 2)
                if angle == 0:
                    framed(b, -w / 2, w / 2, 0.75, 4.3, [("/", 1), ("D", 1.6), ("\\", 1)], wall="gef_wall", deep=1.7, frame="timber")
                    framed(b, -w / 2, w / 2, 4.3, eave - 0.6, [("", 0.8), ("w", 1.4), ("", 0.8)], wall="gef_wall", shutters=SHUTTERS,
                           sill=1.2, head=0.9, frame="white_wood")
                    flower_box(b, 0, 5.4)
                else:
                    framed(b, -w / 2, w / 2, 0.75, 4.3, [("/", 1), ("w", 1.6), ("\\", 1)], wall="gef_wall", shutters=SHUTTERS, frame="white_wood")
                    framed(b, -w / 2, w / 2, 4.3, eave - 0.6, [("w", 1), ("w", 1), ("w", 1)], wall="gef_wall", sill=1.3, head=1.0,
                           frame="white_wood")
                storey_band(b, -w / 2, w / 2, 4.3)
                flat(b, "gef_wall", -w / 2, w / 2, eave - 0.6, eave)
                frieze(b, -w / 2, w / 2, eave - 0.05)
                gable(b, w, eave, [(-w / 2 - 0.1, 0), (0, peak - eave), (w / 2 + 0.1, 0)], wall="gef_wall")
        # The long east wall, two storeys of windows.
        with b.within(turn(90) @ Matrix.Translation((0, -w / 2, 0))):
            plinth(b, -d / 2, d / 2)
            framed(b, -d / 2, d / 2, 0.75, 4.3, [("x", 1), ("w", 1.2), ("", 0.6), ("w", 1.2), ("x", 1)], wall="gef_wall", frame="white_wood")
            framed(b, -d / 2, d / 2, 4.3, eave - 0.6, [("w", 1), ("w", 1), ("w", 1)], wall="gef_wall", sill=1.3, head=1.0, frame="white_wood")
            storey_band(b, -d / 2, d / 2, 4.3)
            flat(b, "gef_wall", -d / 2, d / 2, eave - 0.6, eave)
            frieze(b, -d / 2, d / 2, eave - 0.05)
        # The west wall over the lean-to.
        with b.within(turn(270) @ Matrix.Translation((0, -w / 2, 0))):
            framed(b, -d / 2, d / 2, 5.2, eave - 0.6, [("w", 1), ("", 1), ("w", 1)], wall="gef_wall", sill=0.9, head=0.8, frame="white_wood")
            flat(b, "gef_wall", -d / 2, d / 2, eave - 0.6, eave)
            frieze(b, -d / 2, d / 2, eave - 0.05)
        with b.within(turn(90)):
            roof(b, -5.1, 5.1, [(-3.5, 8.5), (0, 12.0), (3.5, 8.5)], mat="gef_slate", seed=21, barge="timber")
    # The lean-to: x -4.4 .. -1.6, its roof from 3.6 at the eave to 5.5 against the house.
    lean, top_in, top_out = (-4.4, -1.6), 5.2, 3.8
    for angle in (0, 180):
        with b.within(turn(angle)):
            s = 1 if angle == 0 else -1
            x0, x1 = (lean if s > 0 else (-lean[1], -lean[0]))
            with b.within(Matrix.Translation((0, -d / 2, 0))):
                plinth(b, x0, x1)
                z_out, z_in = (top_out, top_in) if s > 0 else (top_in, top_out)
                b.face("gef_wall", [(x0, 0, 0.75), (x1, 0, 0.75), (x1, 0, z_in), (x0, 0, z_out)])
                if s > 0:
                    window(b, -3.4, -2.6, 1.5, 3.1, arched=True, glass="lattice_glass", frame="white_wood", y=-0.04, deep=0.05)
    with b.within(turn(270) @ Matrix.Translation((0, -4.4, 0))):
        plinth(b, -d / 2, d / 2)
        framed(b, -d / 2, d / 2, 0.75, top_out, [("", 1), ("w", 1), ("", 0.4), ("w", 1), ("", 1)], wall="gef_wall", sill=0.8, head=0.5,
               frame="white_wood")
    with b.within(Matrix.Translation((m, 0, 0)) @ turn(90)):
        roof(b, -5.1, 5.1, [(3.0, 5.5), (6.3, 3.6)], mat="gef_slate", seed=22, barge="timber", top=False)
    chimney(b, -0.45, 2.35, 9.0, 12.4, w=1.3, d=1.5, mat="gef_wall")


# --- 민가01 ---------------------------------------------------------------------

def turret(b, x, y, seed):
    """A six-sided corner turret: lilac foot, two small windows a side, a dentil frieze and a slate spire."""
    r = 2.1
    with b.within(Matrix.Translation((x, y, 0))):
        drum(b, "gef_wall", 6, [(r, 0.75), (r, 8.4)], start=0, cap=False)
        with tone(b, mixed(LILAC, 0.9)):
            drum(b, "gef_lilac", 6, [(r + 0.08, 0.0), (r + 0.08, 0.75)], start=0, cap=False)
            drum(b, "gef_lilac", 6, [(r + 0.04, 4.0), (r + 0.04, 4.9)], start=0, cap=False)
        for i in range(6):
            def face(w):
                pane(b, -0.24, 0.24, 2.0, 3.1, glass="lattice_glass", frame="timber", tint=0.8, cross=1, size=0.1)
                pane(b, -0.22, 0.22, 5.6, 6.6, glass="lattice_glass", frame="timber", tint=0.8, cross=1, size=0.1)
                dentils(b, -w / 2, w / 2, 7.85, 0.55, 5, 0.14, mat="gef_lilac", tint=LILAC)
            on_drum(b, 6, r, i, face, start=0)
        with tone(b, mixed(LILAC, 0.8)):
            drum(b, "gef_lilac", 6, [(r, 8.35), (r + 0.25, 8.4), (r + 0.25, 8.55)], start=0, cap=True)
        round_roof(b, 6, [(r + 0.3, 8.45), (1.95, 10.0), (1.05, 11.9), (0.0, 12.8)], mat="gef_slate", start=0, seed=seed)
        with tone(b, 0.7):
            b.lathe("gef_iron", [(0.07, 12.7), (0.05, 13.4), (0.0, 13.45)], 6)


@stands_for("민가01", symmetric=True)
@aged
@within_original(0.94, 0.92)
def turret_house(b):
    """A hall, its ridge east to west and a deep doorway on the north side, held between four turrets."""
    w, d, eave = 12.0, 8.9, 6.1
    for angle, long in ((0, w), (180, w)):
        with b.within(turn(angle) @ Matrix.Translation((0, -4.45, 0))):
            plinth(b, -long / 2, long / 2)
            if angle == 0:
                framed(b, -long / 2 + 2.0, long / 2 - 2.0, 0.75, eave - 0.6, [("/", 1), ("w", 1), ("w", 1), ("w", 1), ("\\", 1)],
                       wall="gef_wall", sill=1.0, head=0.9, frame="white_wood")
            else:
                framed(b, -long / 2 + 2.0, long / 2 - 2.0, 0.75, eave - 0.6, [("w", 1), ("d", 1.4), ("w", 1)], wall="gef_wall", deep=2.4,
                       sill=1.0, head=0.9, frame="white_wood")
            for x0, x1 in ((-long / 2, -long / 2 + 2.0), (long / 2 - 2.0, long / 2)):
                flat(b, "gef_wall", x0, x1, 0.75, eave - 0.6)
            flat(b, "gef_wall", -long / 2, long / 2, eave - 0.6, eave)
            frieze(b, -long / 2, long / 2, eave - 0.02)
    for angle in (90, 270):
        with b.within(turn(angle) @ Matrix.Translation((0, -w / 2, 0))):
            plinth(b, -d / 2, d / 2)
            framed(b, -d / 2 + 2.0, d / 2 - 2.0, 0.75, eave, [("w", 1)], wall="gef_wall", sill=1.4, head=1.0, frame="white_wood")
            for x0, x1 in ((-d / 2, -d / 2 + 2.0), (d / 2 - 2.0, d / 2)):
                flat(b, "gef_wall", x0, x1, 0.75, eave)
            gable(b, d, eave, [(-d / 2 - 0.1, 0), (0, 3.6), (d / 2 + 0.1, 0)], wall="gef_wall",
                  window_=(-0.45, 0.45, 0.6, 2.0), glass="lattice_glass")
    roof(b, -6.5, 6.5, [(-4.7, 5.8), (0.1, 10.0), (4.9, 5.8)], mat="gef_slate", seed=11)
    for k, (x, y) in enumerate(((-6.0, -4.45), (6.0, -4.45), (-6.0, 4.45), (6.0, 4.45))):
        turret(b, x, y, 30 + k)
