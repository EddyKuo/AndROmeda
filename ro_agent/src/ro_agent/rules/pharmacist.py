"""The old pharmacist of Alberta (rathena npc/merchants/old_pharmacist.txt): two herbs, an empty bottle and a small fee
make a potion, for anybody and without fail. Only the blue ones are worth the way: a white one brings 60 Zeny more than
its herbs do, and the others cost more than they bring (docs 12k §6.5)."""

from __future__ import annotations

HERB, FLASK, POTION = 510, 713, 505
NAMES = {HERB: "藍色藥草", FLASK: "空瓶", POTION: "藍色藥水"}
HERBS_EACH, FEE_ZENY, FLASK_ZENY = 2, 30, 400
# He makes nothing for who has less room than that, whatever is asked for.
ROOM = 5_000
# What goes into one potion weighs so much; it weighs a bit less itself.
WEIGHT = 160
