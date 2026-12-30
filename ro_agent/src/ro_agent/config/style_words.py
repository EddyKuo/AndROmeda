"""The words that ``styles`` of a plan is written with (config.own_styles). The scripts of the careers are written with
the same ones (tools/datagen/build_agent_careers.py), so this needs nothing of the models."""

from __future__ import annotations

from collections.abc import Mapping

# Between jobs that share their maps or points.
AND = "、"
# The places of gear as config.models.GearSlot has them, to their bits in the bag (EQP_* of rAthena).
SLOTS: Mapping[str, int] = {
    "頭上": 256,
    "頭中": 512,
    "頭下": 1,
    "鎧甲": 16,
    "武器": 2,
    "左手": 32,
    "披肩": 4,
    "鞋子": 64,
    "飾品一": 8,
    "飾品二": 128,
}


def in_full(id_: int, name: str) -> str:
    """As the settings name one thing and no other: 波利 #1002."""
    return f"{name} #{id_}"
