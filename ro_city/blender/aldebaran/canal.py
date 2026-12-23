"""The canal's stone balustrades: posts, rails and turned balusters of pale marble (알데바란난간*).

Sizes are the originals': rails 0.4 to 0.6 wide and 0.2 high at the foot and from 1.8 to 2.0 at the top, the
balusters a picture between them that is turned here (three in every four cells, as drawn), posts 0.8 square
and 2.1 high, tapering from 0.8 at 0.7 to 0.4 at 1.8 under a cap.
"""
import math

from . import stands_for
from .kit import toned

BALUSTER = [(0.2, 0.2), (0.27, 0.26), (0.27, 0.36), (0.17, 0.44), (0.2, 0.52), (0.3, 0.8), (0.3, 1.0), (0.2, 1.3),
            (0.1, 1.48), (0.19, 1.58), (0.1, 1.68), (0.14, 1.8)]


def rail(b, x0, x1, z0, z1, half):
    b.box("ald_marble", (x0, -half, z0), (x1, half, z1), bottom=z0 > 0.05)


def balusters(b, x0, x1, reach, per_cell=0.75):
    """Turned balusters no wider than `reach` from the middle line (the rails' half width: check_city)."""
    count = max(1, round((x1 - x0) * per_cell))
    profile = [(r * min(1.0, reach / 0.3), z) for r, z in BALUSTER]
    for k in range(count):
        x = x0 + (x1 - x0) * (k + 0.5) / count
        toned(b, 0.93, lambda x=x: b.lathe("ald_marble", profile, 7, x, 0, caps=False, start=math.pi / 6))


@stands_for("알데바란난간", "알데바란난간06")
def balustrade(b):
    half = 2.0 if b.model == "알데바란난간" else 4.0
    foot = 0.3 if b.model == "알데바란난간" else 0.2
    rail(b, -half, half, 0, 0.2, foot)
    rail(b, -half, half, 1.8, 2.0, 0.2)
    b.box("ald_marble", (-half, -0.15, 1.74), (half, 0.15, 1.8), bottom=True, top=False)
    balusters(b, -half, half, 0.3 if b.model == "알데바란난간" else 0.2)


@stands_for("알데바란난간02", "알데바란난간04")
def kerb(b):
    half = 2.0 if b.model == "알데바란난간02" else 8.0
    rail(b, -half, half, 0, 0.2, 0.2)


@stands_for("알데바란난간기둥", symmetric=True)
def post(b):
    b.box("ald_marble", (-0.4, -0.4, 0), (0.4, 0.4, 0.3))
    profile = [(0.42, 0.3), (0.53, 0.7), (0.28, 1.72)]
    b.lathe("ald_marble", profile, 4, 0, 0, caps=False, start=math.pi / 4)
    b.box("ald_trim", (-0.33, -0.33, 1.7), (0.33, 0.33, 1.82), bottom=True)
    b.box("ald_marble", (-0.3, -0.3, 1.82), (0.3, 0.3, 2.1), bottom=True)


@stands_for("나무기둥02", symmetric=True)
def mooring_pole(b):
    """The wooden poles along the canal: a trunk 2 across and 10 high before the placements squeeze it (0.1 to 0.4),
    a little crooked, its top cut square."""
    profile = [(0.98, 0.0), (0.95, 2.5), (0.9, 5.0), (0.86, 7.5), (0.82, 10.05)]
    b.lathe("timber", profile, 7, 0, 0, caps=True)
