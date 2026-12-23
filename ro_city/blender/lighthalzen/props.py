"""The streets' painted iron: lamps, hydrants, post boxes, the traffic light."""
import math

from mathutils import Vector

from . import stands_for
from .kit import ball, curl, drum, smooth, tube

SHAFT, GROOVE, RED, GREEN, TEAL, GOLD = (f"lhz_lamp_{part}" for part in ("shaft", "groove", "red", "green", "teal", "gold"))


def post(b, x, top, tall=True):
    """The lamp standard (lt_ob01): a red-brown foot with a gilt rim, a shaft with sunk panels, and over its
    end, `top`, a green collar (0.3 high) or, tall, two with a neck between them (1.05 high)."""
    drum(b, GOLD, 6, [(0.59, -0.2), (0.59, 0.03), (0.52, 0.08)], x, 0)
    drum(b, RED, 6, [(0.52, 0.08), (0.42, 0.14)], x, 0)
    b.box(SHAFT, (x - 0.18, -0.18, 0.1), (x + 0.18, 0.18, top), top=False)
    b.box(SHAFT, (x - 0.21, -0.21, 0.1), (x + 0.21, 0.21, 0.42))
    for k in range(4):  # the panels: a dark groove in a thin raised frame
        a = math.radians(90 * k)
        n = Vector((math.cos(a), math.sin(a), 0))
        side, up = Vector((-n.y, n.x, 0)), Vector((0, 0, 1))
        middle = Vector((x, 0, 0)) + n * 0.184
        z0, z1 = 0.75, top - 0.3
        b.face(GROOVE, [middle + side * s * 0.06 + up * z for s, z in ((-1, z0), (1, z0), (1, z1), (-1, z1))])
        for s in (-1, 1):
            tube(b, SHAFT, [middle + side * s * 0.09 + up * z0, middle + side * s * 0.09 + up * z1], 0.03, 3)
    if not tall:
        drum(b, GREEN, 6, [(0.2, top - 0.02), (0.31, top + 0.08), (0.31, top + 0.13), (0.17, top + 0.2), (0.13, top + 0.3)], x, 0)
        return
    drum(b, GREEN, 6, [(0.21, top - 0.02), (0.36, top + 0.22), (0.36, top + 0.28), (0.2, top + 0.52)], x, 0)
    drum(b, RED, 6, [(0.17, top + 0.52), (0.17, top + 0.84)], x, 0, cap=False)
    drum(b, GREEN, 6, [(0.18, top + 0.82), (0.27, top + 0.92), (0.27, top + 0.97), (0.17, top + 1.05)], x, 0)


def lantern(b, x, z):
    """The lantern (lt_ob01): six yellow panes widening upwards from z, a gilt rim, a teal hood; lit at night."""
    sides, r0, r1, high = 6, 0.25, 0.42, 0.68
    drum(b, GREEN, sides, [(0.1, z - 0.12), (r0 * 1.1, z - 0.03), (r0 * 1.1, z + 0.02)], x, 0)
    low = [(x + r0 * math.cos(2 * math.pi * i / sides), r0 * math.sin(2 * math.pi * i / sides)) for i in range(sides)]
    top = [(x + r1 * math.cos(2 * math.pi * i / sides), r1 * math.sin(2 * math.pi * i / sides)) for i in range(sides)]
    for i in range(sides):
        j = (i + 1) % sides
        b.quad("lattice_lhz_lamp", (*low[i], z), (*low[j], z), (*top[j], z + high), (*top[i], z + high))
        tube(b, GREEN, [(*low[i], z), (*top[i], z + high)], 0.028, 3, caps=False)
    b.box("flame", (x - 0.06, -0.06, z + 0.12), (x + 0.06, 0.06, z + high * 0.6))
    rim = z + high
    drum(b, GOLD, sides, [(r1 * 1.05, rim), (r1 * 1.2, rim + 0.04), (r1 * 1.2, rim + 0.09)], x, 0, start=0, cap=False)
    drum(b, TEAL, sides, [(r1 * 1.2, rim + 0.09), (r1 * 0.72, rim + 0.27), (0.16, rim + 0.42)], x, 0, start=0)


def arm(b, x0, x1, z0, lamp):
    """The arm (lt_ob01) from the post at x0, up from z0, over and down to the lantern's
    hood at x1, height `lamp`; a scroll fills its bend."""
    s = 1 if x1 > x0 else -1
    wide = abs(x1 - x0)
    path = [(x0, 0, z0), (x0, 0, z0 + 0.95), (x0 + s * wide * 0.26, 0, 6.87), (x0 + s * wide * 0.74, 0, 6.87), (x1, 0, 6.27), (x1, 0, lamp)]
    tube(b, RED, path, 0.105, 6, side=(0, 1, 0))
    middle, r = (x0 + x1) / 2 + s * 0.12, wide * 0.27
    tube(b, RED, curl(middle, 6.22, r, 180 if s > 0 else 0, -1.5 * s, 12), [0.05] * 8 + [0.035] * 5, 4)
    tube(b, RED, curl(x0 + s * 0.27, 5.72, 0.17, 90, 1.25 * s, 8), 0.035, 4)
    tube(b, RED, smooth([(x0 + s * 0.27, 0, 5.89), (middle - s * r * 0.9, 0, 5.98), (middle - s * r, 0, 6.22)], 2), 0.045, 4)


@stands_for("가로등01", "가로등03")
def lamp_one(b):
    """One lantern hung from an arm; the post stands off to the left of the model's middle, as in the original."""
    post(b, -0.9, 4.15)
    arm(b, -0.9, 0.9, 5.18, 5.8)
    lantern(b, 0.9, 4.72)


@stands_for("가로등02", symmetric=True)
def lamp_top(b):
    """A shorter standard with its lantern on top."""
    post(b, 0.0, 4.15, tall=False)
    lantern(b, 0.0, 4.55)
    drum(b, GREEN, 6, [(0.16, 5.6), (0.12, 5.7)])
    drum(b, RED, 6, [(0.09, 5.7), (0.09, 5.86), (0.03, 5.93)])


@stands_for("가로등04", "가로등05", symmetric=True)
def lamp_two(b):
    """Two arms, a lantern hung from each."""
    post(b, 0.0, 4.15)
    for s in (-1, 1):
        arm(b, 0.0, s * 1.79, 5.18, 5.8)
        lantern(b, s * 1.79, 4.72)


@stands_for("소화전", symmetric=True)
def hydrant(b):
    """The red fire hydrant: a square body with four nozzles, a domed bonnet and a nut on top (lt_ob03)."""
    red = "lhz_red"
    drum(b, red, 4, [(0.55, 0.0), (0.55, 0.12), (0.5, 0.18), (0.42, 0.28)], start=-135)
    drum(b, red, 8, [(0.40, 0.28), (0.36, 0.45), (0.36, 1.3), (0.42, 1.36), (0.42, 1.44), (0.3, 1.52)], start=-112.5)
    drum(b, red, 8, [(0.30, 1.52), (0.28, 1.7), (0.2, 1.84), (0.1, 1.9)], start=-112.5)
    drum(b, "lhz_iron", 5, [(0.09, 1.88), (0.09, 2.06)], start=-90)
    for k in range(4):
        a = math.radians(90 * k)
        d = Vector((math.cos(a), math.sin(a), 0))
        tube(b, red, [d * 0.3 + Vector((0, 0, 0.86)), d * 0.5 + Vector((0, 0, 0.86))], 0.13, 8)
        tube(b, "lhz_iron", [d * 0.5 + Vector((0, 0, 0.86)), d * 0.56 + Vector((0, 0, 0.86))], 0.09, 6)
        tube(b, "lhz_iron", [d * 0.4 + Vector((0, 0, 0.72)), d * 0.47 + Vector((0, 0, 0.5)), d * 0.42 + Vector((0, 0, 0.3))], 0.02, 3)
    for z in (0.45, 1.3):
        drum(b, "lhz_iron", 8, [(0.37, z - 0.03), (0.39, z), (0.37, z + 0.03)], start=-112.5, cap=False)


@stands_for("우체통", symmetric=True)
def post_box(b):
    """The tall pillar box: a red octagon on a black plinth, a slot under a lettered band, a moulded cap (lt_ob03)."""
    red = "lhz_red"
    drum(b, "lhz_black", 8, [(0.66, 0.0), (0.66, 0.45), (0.6, 0.55)], start=-112.5, cap=False)
    drum(b, red, 8, [(0.6, 0.55), (0.6, 2.9), (0.68, 3.0), (0.68, 3.12), (0.62, 3.2)], start=-112.5, cap=False)
    drum(b, red, 8, [(0.62, 3.2), (0.48, 3.45), (0.25, 3.62), (0.06, 3.72)], start=-112.5)
    ball(b, red, (0, 0, 3.75), 0.07)
    b.box("lhz_black", (-0.3, -0.62, 2.35), (0.3, -0.5, 2.45), bottom=True)  # the slot
    b.box("lhz_trim", (-0.22, -0.6, 1.55), (0.22, -0.52, 2.05), bottom=True)  # the collection times
    for z in (0.8, 2.72):
        drum(b, red, 8, [(0.6, z), (0.63, z + 0.04), (0.6, z + 0.08)], start=-112.5, cap=False)


@stands_for("신호등", symmetric=True)
def traffic_light(b):
    """A thin standard with a red and a green lamp on short arms (com_sinho)."""
    drum(b, "lhz_iron", 6, [(0.1, 0.0), (0.08, 0.1), (0.05, 0.15), (0.045, 1.6)], start=-90)
    for y, z, color in ((-0.35, 1.55, "lhz_red"), (0.35, 1.2, "lhz_verdigris")):
        tube(b, "lhz_iron", [(0, 0, z), (0, y, z)], 0.025, 4)
        b.box("lhz_iron", (-0.09, y - 0.12, z - 0.15), (0.09, y + 0.12, z + 0.15), bottom=True)
        ball(b, color, (0, y - 0.13 if y < 0 else y + 0.13, z), (0.07, 0.03, 0.07))
