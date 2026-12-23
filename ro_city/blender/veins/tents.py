"""Veins' square tent (텐트02, 14 of them): linen walls on three and a half sides, four corner poles, a roof that
sags between its eave and the smoke hole round the middle pole, and crossed sticks tied at the top.

Measures are the original's (originals.py describe): eave 4.8 out at 4.4 with a valance hanging to 3.4, the roof
2.5 out at 5.7 and 1.3 out at 7.0, the pole to 10, walls 4.7 out from 0.3 to 3.9, open on the south-east. Walkers stand
inside it, close to its walls, and outside (check_city): the walls are drawn in only a hair, to 4.66.
"""
import math

from mathutils import Vector

from . import stands_for
from .houses import out_face
from .look import tone

CLOTH, WOOD = "ven_canvas", "ven_wood"


def square(r):
    return [(-r, -r), (r, -r), (r, r), (-r, r)]


@stands_for("텐트02")
def square_tent(b):
    # The roof: four slopes, each sagging a little between its rings (eave, middle, hole).
    rings = [(4.8, 4.4, 0.0), (3.6, 5.0, 1.0), (2.5, 5.7, 0.8), (1.3, 7.0, 0.0)]  # out, height, how much it sags there
    for side in range(4):
        for (r0, z0, f0), (r1, z1, f1) in zip(rings, rings[1:]):
            a0, a1 = square(r0)[side], square(r0)[(side + 1) % 4]
            c0, c1 = square(r1)[side], square(r1)[(side + 1) % 4]
            mid = Vector(((a0[0] + a1[0]) / 2, (a0[1] + a1[1]) / 2, 0)).normalized()
            n = 4
            for k in range(n):  # cut along the eave so the sag shows
                s, t = k / n, (k + 1) / n
                p0 = [a0[i] + (a1[i] - a0[i]) * s for i in range(2)]
                p1 = [a0[i] + (a1[i] - a0[i]) * t for i in range(2)]
                q0 = [c0[i] + (c1[i] - c0[i]) * s for i in range(2)]
                q1 = [c0[i] + (c1[i] - c0[i]) * t for i in range(2)]
                sag0, sag1 = 0.3 * math.sin(math.pi * s), 0.3 * math.sin(math.pi * t)
                corners = [(*p0, z0 - sag0 * f0), (*p1, z0 - sag1 * f0), (*q1, z1 - sag1 * f1), (*q0, z1 - sag0 * f1)]
                uv = [(s * 3, 0), (t * 3, 0), (t * 3, 1), (s * 3, 1)]
                out_face(b, CLOTH, corners, mid + Vector((0, 0, 1.2)), uv)
                with tone(b, 0.7):  # its underside, darker, a hair below so the two do not merge
                    out_face(b, CLOTH, [(x, y, z - 0.04) for x, y, z in corners], -(mid + Vector((0, 0, 1.2))), uv)
        # The valance hanging from the eave.
        a0, a1 = square(4.8)[side], square(4.8)[(side + 1) % 4]
        mid = Vector(((a0[0] + a1[0]) / 2, (a0[1] + a1[1]) / 2, 0)).normalized()
        corners = [(*a0, 3.4), (*a1, 3.4), (*a1, 4.4), (*a0, 4.4)]
        out_face(b, CLOTH, corners, mid)
        with tone(b, 0.7):
            out_face(b, CLOTH, [(x - mid.x * 0.04, y - mid.y * 0.04, z) for x, y, z in corners], -mid)
    # The walls, open on the south-east as the original's.
    walls = [((-4.66, -4.66), (-2.4, -4.66)), ((4.66, 2.4), (4.66, 4.66)), ((4.66, 4.66), (-4.66, 4.66)), ((-4.66, 4.66), (-4.66, -4.66))]
    for (x0, y0), (x1, y1) in walls:
        mid = Vector(((x0 + x1) / 2, (y0 + y1) / 2, 0))
        normal = Vector((y1 - y0, x0 - x1, 0)).normalized()  # square to the wall, away from the middle
        if normal.dot(mid) < 0:
            normal = -normal
        long = math.hypot(x1 - x0, y1 - y0) / 3
        corners = [(x0, y0, 0.25), (x1, y1, 0.25), (x1, y1, 3.9), (x0, y0, 3.9)]
        uv = [(0, 0), (long, 0), (long, 1.2), (0, 1.2)]
        out_face(b, CLOTH, corners, normal, uv)
        with tone(b, 0.62):
            out_face(b, CLOTH, corners, -normal, uv)  # in the same plane: walkers stand close on both sides
    # Poles: four at the corners, one in the middle, and the crossed sticks over the smoke hole.
    for x, y in square(4.3):
        b.box(WOOD, (x - 0.16, y - 0.16, 0.0), (x + 0.16, y + 0.16, 4.45))
    b.lathe(WOOD, [(0.17, 0.0), (0.15, 7.0), (0.11, 10.0), (0.0, 10.05)], 6, caps=False)
    for s in (-1, 1):
        for t in (-1, 1):
            foot, top = Vector((1.25 * s, 1.25 * t, 6.95)), Vector((-0.95 * s, -0.95 * t, 9.2))
            if s == t:
                foot.y, top.y = foot.y * 0.95, top.y * 0.95
            b.beam(WOOD, foot, top, 0.12, 0.12)
    with tone(b, 0.8):  # the binding where the sticks cross
        b.lathe("rope", [(0.24, 8.0), (0.24, 8.4)], 6, caps=False)
