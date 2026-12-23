"""The sheds of the factory blocks, the houses and the guard posts, built again on the original's planes (reskin.py).

The factory sheds are parts of long halls: a gable roof 13 high over 12.7, with one, two or no walls, set side by
side on the map. The ones with fans keep their turning fans (keep_moving): the new roof is where the old one was.
"""
from . import stands_for
from .reskin import reskin

STILL = ("공장b-01", "공장b-02", "공장b-03", "공장b-05", "공장c-01", "공장c-02", "공장c-03", "공장c-04", "공장e",
         "민가01", "민가03", "증축건물01", "증축건물02", "증축건물03", "증축건물04", "증축건물05", "증축건물06")
TURNING = ("공장a-01", "공장a-02", "공장a-03", "공장b-04", "민가02", "민가04", "검문소건물")


def _still(b):
    reskin(b)


def _turning(b):
    reskin(b)


stands_for(*STILL)(_still)
stands_for(*TURNING, keep_moving=True)(_turning)
