"""Potions for a fight (``items.boosts``): attack speed, and SP for who fights with magic. Which one to buy, how many,
and when to drink. HP is another matter: town.potions and recovery."""

from __future__ import annotations

from collections.abc import Iterator

from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Outcome, Situation
from ro_agent.behavior.town import food
from ro_agent.behavior.town.state import count
from ro_agent.engine.types import ActionKind, Intent
from ro_agent.rules.boost_table import FASTER, SPEED, SYRUP, SYRUP_LEVEL, Boost
from ro_agent.rules.conditions import keeps_up
from ro_agent.rules.names import id_of
from ro_agent.rules.resources import item_key

# The effect lasts half an hour, but shows a moment after the potion is gone.
AGAIN_MS = 10_000
# Drunk this often in a row and nothing seen of it: this server does it otherwise, so no more of them are wasted.
TRIES, GIVEN_UP_MS = 2, 30 * 60_000
NAMES = {645: "集中藥水", 656: "覺醒藥水", 657: "菠色克藥水", SYRUP: "藍色糖漿"}


def kinds(s: Situation) -> Iterator[tuple[int, Boost]]:
    """What we can drink of what the settings name, the best one first."""
    for ref in s.profile.settings.items.boosts.speed:
        item_id = id_of(s.profile.names, "item", ref) or 0
        boost = SPEED.get(item_id)
        if boost is not None and s.me.job_id in boost.jobs and (s.me.base_level or 0) >= boost.level:
            yield item_id, boost


def _by_line(s: Situation) -> set[int | None]:
    """What the player has a line of auto_use for: it is drunk when that says so (recovery.keep_statuses)."""
    return {id_of(s.profile.names, "item", rule.item) for rule in s.config.recovery_items if keeps_up(rule)}


def _on(s: Situation) -> bool:
    return s.profile.settings.items.boosts.enabled


def to_carry(s: Situation, zeny: int) -> Iterator[tuple[int, str, int]]:
    """Item, name and how many to set out with. ``zeny``: all that may be spent."""
    if not _on(s):
        return
    settings = s.profile.settings.items.boosts
    share, syrups = 0 if progress.saving(s) else zeny * settings.zeny_pct // 100, settings.syrups
    if not s.needs_sp or _by_line(s) & SPEED.keys():
        # With magic alone nothing is faster for it.
        best = True
        for item_id, _ in kinds(s):
            # One lasts half an hour. Seen live: 39 came out of the storage to be sold, as too many, and were carried
            # about from there on, an eighth of what the Ranger can carry, as if all were wanted in the bag.
            there = min(count(s.frame.bag, item_id), settings.carry)
            price = _price(s, item_id)
            more = 0 if price is None or not best else min(max(0, settings.carry - there), share // price)
            if there or more:
                yield item_id, NAMES[item_id], there + more
                share, best = share - more * (price or 0), False
        syrups = settings.syrups_by_hand
        if not s.needs_sp and not (syrups and food.spends_sp(s)):
            return
    price, there = _price(s, SYRUP), count(s.frame.bag, SYRUP)
    old_enough = (s.me.base_level or 0) >= SYRUP_LEVEL
    more = 0 if price is None or not old_enough else min(max(0, syrups - there), share // price)
    if there or more:
        yield SYRUP, NAMES[SYRUP], there + more


def _price(s: Situation, item_id: int) -> int | None:
    """In the shops of the plan's town. None: nobody there sells it."""
    asked = [goods[item_id] for goods in s.config.town_service.goods.values() if goods.get(item_id)]
    return s.memory.town.prices.get(item_id, min(asked)) if asked else None


def drink(s: Situation) -> Outcome:
    """Before the blows, not on the way: the effect is for the fight."""
    if not _on(s) or s.needs_sp or s.me.statuses is None or (s.target is None and not s.attackers):
        return None
    if s.waiting(ActionKind.USE_ITEM) is not None or s.locked(ActionKind.USE_ITEM) is not None:
        return None
    if s.cannot_use is not None:
        return None
    memory = s.memory
    by_line = _by_line(s)
    for item_id, boost in kinds(s):
        if item_id in by_line:
            continue
        at = FASTER.index(boost.status)
        if any(status in s.me.statuses for status in FASTER[at:]):
            memory.boosts_unseen.pop(item_id, None)
            return None
        key = item_key(item_id)
        stack = next((b for b in sorted(s.frame.bag, key=lambda b: b.index) if b.item_id == item_id and b.amount), None)
        if stack is None or memory.reservations.available(s.frame, key) == 0:
            continue
        if memory.why_suspended(key) is not None or s.now - memory.last_used.get(key, -AGAIN_MS) < AGAIN_MS:
            continue
        if memory.boosts_unseen.get(item_id, (0, 0))[0] >= TRIES:
            memory.boosts_unseen.pop(item_id)
            memory.suspend(key, s.now + GIVEN_UP_MS, "喝了沒有看到加速效果，先不再喝")
            continue
        why = f"沒有加速效果，剩 {count(s.frame.bag, item_id)} 瓶"
        out = s.use(stack, f"{NAMES[item_id]} × 1", why, s.profile.where("items", "boosts"))
        return count_from_here(s, out, item_id)
    return None


def count_from_here(s: Situation, out: Intent, item_id: int) -> Intent:
    """Whether this one shows is looked for (Memory.boosts_unseen)."""
    since = s.now

    def is_looked_for(memory: Memory) -> None:
        memory.boosts_unseen.setdefault(item_id, (0, since))

    return s.once_sent(out, is_looked_for)
