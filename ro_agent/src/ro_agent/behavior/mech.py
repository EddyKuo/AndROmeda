"""What a madogear needs before a skill of its goes off: fuel, and to have cooled down (265 §3.6)."""

from __future__ import annotations

from collections.abc import Iterator
from typing import Final

from ro_agent.behavior.situation import Situation
from ro_agent.rules.conditions import Check
from ro_agent.rules.resources import amount_of, item_key

FUEL: Final = 6146
OVERHEAT: Final = 373
REPAIR: Final = 2275

#: Repair takes one of these by its level (from, item), and the kit has to be in the bag.
REPAIR_ITEMS: Final = ((5, 12394), (3, 12393), (1, 12392))
REPAIR_KIT: Final = 2807

#: Use up Magic Gear Fuel (rAthena's renewal skill list).
FUEL_SKILLS: Final = frozenset({*range(2259, 2266), 2267, 2268, 2269, *range(2271, 2275)})
#: The weapon attacks that need the madogear. None of them heats it: being hit does (rathena battle_calc_damage).
HEAT_SKILLS: Final = frozenset({*range(2256, 2262), 2267, 6002, 6003, 6508})


def checks(s: Situation, skill_id: int) -> Iterator[Check]:
    settings = s.config.mount_and_mech
    if settings.min_fuel and skill_id in FUEL_SKILLS:
        left = amount_of(s.frame, item_key(FUEL))
        text = "燃料數量未知" if left is None else f"魔導機甲燃料剩 {left:,} 個，少於 {settings.min_fuel:,}"
        yield Check("skill", None if left is None else left >= settings.min_fuel, text)
    if settings.pause_heat_skills_when_overheated and skill_id in HEAT_SKILLS:
        on = s.me.statuses
        text = "無法確認機甲是否過熱" if on is None else "魔導機甲過熱，依設定暫停機甲的武器招式"
        yield Check("skill", None if on is None else OVERHEAT not in on, text)
