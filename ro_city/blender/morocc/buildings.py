"""The castle, the houses and the guild halls: each the original again, its walls made solid (kit.remake).

The tavern (술집) keeps its turning sign and the props their small shapes: those go through refine.py with the
rest of the map (build_town.py).
"""
from . import kit, stands_for

HOUSES = ("민가01a", "민가01b", "민가01c", "민가02a", "민가02b", "민가03")
CASTLE = ("성_벽", "성_다리", "성_기둥", "성_홀", "성_중앙", "성_후문", "성_입구")
HALLS = ("여관", "무기점", "용병길드", "바드길드")  # the carpet tent (카펫상점) has ropes on cut-out cards: refine.py keeps them


def _maker(name):
    def make(b):
        kit.remake(b, name)
    make.__name__ = f"remake_{name}"
    return make


for _name in HOUSES + CASTLE + HALLS:
    stands_for(_name)(_maker(_name))
