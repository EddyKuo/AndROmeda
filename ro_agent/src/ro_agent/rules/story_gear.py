"""Gear that the quests of the stories give once (story_quests/*.yaml: ``reward`` and ``never_sell``).

Seen live: the leek from Poring Village was sold on the first trip to a shop, for ``never_sell`` ends with the quest.
Any dealer has a knife (1201), so that is not among them. tests/unit/job_quest/test_quest_files.py says what is missing.
"""

from __future__ import annotations

from typing import Final

STORY_GEAR: Final = frozenset(
    {
        *(2553, 2782, 2790, 2844),  # EP13: Dragon Manteau, the two rings of El Dicastes, Bradium Brooch
        *(2568, 2858, 2916),  # Mora: Loki's Muffler, Pendant of Guardian. Eclage: Fairy Wing
        *(5302, 18520),  # Brasilis: Flower Lily. Dewata: Jaty Crown
        *(19238, 19239),  # Poring Village: the leek and the carrot
        2657,  # Lighthalzen: the permit that opens the way from the sewer into the laboratory
        400127,  # EP18: Mini Elly, which has to be worn for the talks
    }
)
