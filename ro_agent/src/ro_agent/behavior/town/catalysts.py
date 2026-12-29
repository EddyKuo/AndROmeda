"""What our skills use up (``items.skill_items``): stones, charms, traps, gemstones. As many as a part of the money
buys, of what the shops of the town have. Never a reason to go to town: without them the skill is passed over
(behavior.needs). Ammunition is written in the settings."""

from __future__ import annotations

from collections.abc import Iterator

from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town.state import count
from ro_agent.rules import needs
from ro_agent.rules.names import id_of

# A buff goes up now and then, not blow by blow: so many are enough for a trip. Seen live: 334 blue gemstones for
# 150,000 Zeny within an hour, for a Safety Wall that was cast 17 times.
BUFF_CASTS = 30


def _on(s: Situation) -> bool:
    return s.profile.settings.items.skill_items.enabled


def used_up(s: Situation) -> dict[int, tuple[int, bool]]:
    """What the learned skills of our rules take from the bag: the most that a single cast takes of each, and whether
    only buffs do."""
    config, learned = s.config, {skill.skill_id: skill.level for skill in s.frame.skills if skill.level > 0}
    found: dict[int, tuple[int, bool]] = {}
    often = (*config.attack_skills, *config.combo_skills, *config.party_skills, *config.status_cure_skills)
    for rule, seldom in (*((rule, False) for rule in often), *((rule, True) for rule in config.buffs)):
        skill_id = id_of(s.profile.names, "skill", rule.skill)
        if skill_id is None or skill_id not in learned or skill_id in needs.OUT_OF_REACH:
            continue
        level = learned[skill_id] if rule.level is None or rule.use_learned_max else rule.level
        for item_id, amount in needs.items_at(skill_id, level):
            most, buffs_only = found.get(item_id, (0, True))
            found[item_id] = max(most, amount), buffs_only and seldom
    return found


def to_carry(s: Situation, zeny: int) -> Iterator[tuple[int, str, int]]:
    """Item, name and how many to set out with. ``zeny``: all that may be spent."""
    if not _on(s):
        return
    rule = s.profile.settings.items.skill_items
    share = 0 if progress.saving(s) else zeny * rule.zeny_pct // 100
    prices = {item_id: price for item_id in used_up(s) if (price := price_of(s, item_id)) is not None}
    for item_id, (amount, buffs_only) in used_up(s).items():
        casts = min(rule.casts, BUFF_CASTS) if buffs_only else rule.casts
        there, price = count(s.frame.bag, item_id), prices.get(item_id)
        most = 0
        if price is not None:
            most = min(casts * amount, there + share // len(prices) // max(1, price))
            if (each := s.memory.town.weights.get(item_id)) and s.me.max_weight:
                most = min(most, s.me.max_weight * rule.weight_pct // 100 // each)
        # What there is stays with us, also when nobody sells it.
        if there or most >= amount:
            yield item_id, s.label("item", item_id), max(min(there, casts * amount), most)


def price_of(s: Situation, item_id: int) -> int | None:
    """In the shops of the plan's town. None: nobody there sells it, or it costs so much that it is a tool to keep."""
    asked = [goods[item_id] for goods in s.config.town_service.goods.values() if goods.get(item_id)]
    price = s.memory.town.prices.get(item_id, min(asked)) if asked else None
    return None if price is None or price > needs.DEAREST else price
