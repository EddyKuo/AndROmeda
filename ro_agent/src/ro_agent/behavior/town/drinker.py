"""Who drinks, and what potions cost in the plan's town."""

from __future__ import annotations

from ro_agent.behavior.situation import Situation
from ro_agent.rules.potions import KINDS, Drinker

RECOVERY = 4  # SM_RECOVERY, 快速回復


def drinker(s: Situation) -> Drinker | None:
    if not s.me.max_hp or s.me.base_level is None:
        return None
    base, bonus, _ = (s.me.stats or {}).get("vit", (0, 0, 0))
    return Drinker(s.me.max_hp, s.me.base_level, base + bonus, level_of(s, RECOVERY))


def level_of(s: Situation, skill_id: int) -> int:
    return next((skill.level for skill in s.frame.skills if skill.skill_id == skill_id), 0)


def prices(s: Situation) -> dict[int, int]:
    """In the shops of the plan's town, as we know them; what a shop has asked since goes before that."""
    known: dict[int, int] = {}
    for goods in s.config.town_service.goods.values():
        for item_id, price in goods.items():
            if item_id in KINDS:
                known[item_id] = min(price, known.get(item_id, price))
    return known | {i: p for i, p in s.memory.town.prices.items() if i in known}
