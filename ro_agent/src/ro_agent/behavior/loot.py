"""Picking things up (263 §11, 265 §5.4, §5.20)."""

from __future__ import annotations

from math import e

from ro_agent.behavior.groups import arrows_of_it, word_for
from ro_agent.behavior.job_quest import lessons, progress
from ro_agent.behavior.movement import crosses_avoid_zone, walk
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import food, stock
from ro_agent.engine.types import ActionKind, Cell, GroundItem, Priority, SourceRef
from ro_agent.rules.bag import BAG_SLOTS, MAX_WEIGHT_PCT, MAX_WEIGHT_WHEN_RESTING_PCT
from ro_agent.rules.geometry import square_distance
from ro_agent.rules.names import is_any
from ro_agent.rules.potions import KINDS
from ro_agent.rules.quiver_table import AMMUNITION
from ro_agent.rules.worth_table import PAYS, RARE

# What a monster leaves lies this near to where it fell; it may have walked on since it was last seen.
KILL_CELLS = 4
# The news of a death comes up to this long after the unit is gone (0.2 s seen on ro_server).
GONE_MS = 400
# Whose a drop is the game tells only with the news of the death, and that may come after the drop.
WHOSE_MS = 600
# While we wait for the drop we go to where it will lie, unless we stand this near.
BESIDE_CELLS = 2
# From this fullness on it counts what we leave lying for want of room.
NEARLY_FULL = 0.75
# With fewer things in the bag than that there are places for anything.
ROOMY_SLOTS = 50
# For less than this part of the purse nobody bends down, up to ``leave_below_zeny``.
PURSE_PART = 20_000


def pick_up(s: Situation) -> Outcome:
    """Comes before a new fight, not before the one going on: 263 §6.1 ends a fight with the loot."""
    loot = s.config.loot
    source = s.where("loot", "mode")
    if loot.mode == "none" or s.me.sitting:
        return None
    # One that hits us and that we have not begun on waits: what lies there may be gone afterwards.
    engaged = s.target is not None and s.memory.engaged(s.target.unit.key)
    wait_ms = s.profile.settings.timeouts.wait_loot_after_kill_sec * 1000
    if s.config.server_features.auto_loot == "full":
        if s.frame.ground_items:
            s.skip("撿物", "伺服器會自動撿取", s.where("server_features", "auto_loot"))
        return None
    if engaged and loot.mode == "after_kill" and s.frame.ground_items:
        s.skip("撿物", "還在打，打完再撿", source)
        return None
    wanted = [item for item in s.frame.ground_items if _wanted(s, item)]
    if not s.safe:
        # Under attack only what our own kills left: that takes a moment, and it is what the fight was for.
        far = [item for item in wanted if not _of_a_kill(s, item)]
        if far:
            s.skip("撿物", "附近有危險，只撿剛打倒的", source)
        wanted = [item for item in wanted if _of_a_kill(s, item)]
    if not wanted:
        if engaged:
            return None
        killed, gone = s.memory.last_kill_ms, s.memory.gone_ms
        if killed is not None and s.now - killed < wait_ms:
            return _go_there(s, s.memory.kills[-1][0] if s.memory.kills else None, "剛打倒目標，等掉落物出現", source)
        if gone is not None and s.now - gone < GONE_MS and (killed is None or killed < gone):
            return _go_there(s, s.memory.gone_cell, "目標不見了，看是不是倒下了", source)
        if _whose_is_open(s):
            return Hold("剛打倒目標，等遊戲說掉落物是誰的")
        return None
    best = min(wanted, key=lambda item: (*_rank(s, item), _distance(s, item), item.key))
    name = best.name or f"物品 {best.item_id}"
    why = f"距離 {_distance(s, best)} 格"
    return s.intent(
        ActionKind.PICK_UP,
        {"key": best.key, "item_id": best.item_id, "amount": best.amount},
        Priority.LOOT,
        f"撿{name} × {best.amount:,}",
        why,
        source,
    )


def what_we_came_for(s: Situation) -> Outcome:
    """Before we fly on from those who are not sought. Seen live: a warlock-to-be beat four nagas that each left the
    crystal, one of 70 in 10,000, and flew off with it on the ground because a plant was striking at him."""
    if not s.memory.quest.sought or s.config.loot.mode == "none" or s.me.sitting:
        return None
    needed = progress.materials(s)
    ours = [item for item in s.frame.ground_items if item.item_id in needed and _wanted(s, item)]
    if ours:
        best = min(ours, key=lambda item: (_distance(s, item), item.key))
        args = {"key": best.key, "item_id": best.item_id, "amount": best.amount}
        name = best.name or f"物品 {best.item_id}"
        why = f"轉職要的，距離 {_distance(s, best)} 格"
        return s.intent(ActionKind.PICK_UP, args, Priority.LOOT, f"撿{name} × {best.amount:,}", why, None)
    if any(m.unit.class_id in s.memory.quest.sought for m in s.attackers):
        return None
    fell = [at for at in (s.memory.gone_ms, s.memory.last_kill_ms) if at is not None and s.now - at < WHOSE_MS]
    # Nobody dies of it, and there is time for a potion.
    return Hold("看打倒的有沒有掉轉職要的東西", yields=True) if fell else None


def left(s: Situation) -> bool:
    """Something of ours lies there, or may any moment: no time to set out for town."""
    killed = s.memory.last_kill_ms
    wait_ms = s.profile.settings.timeouts.wait_loot_after_kill_sec * 1000
    if s.config.loot.mode == "none" or s.config.server_features.auto_loot == "full":
        return False
    return (killed is not None and s.now - killed < wait_ms) or any(_wanted(s, item) for item in s.frame.ground_items)


def _go_there(s: Situation, cell: Cell | None, why: str, source: SourceRef | None) -> Outcome:
    """What a bow kills falls far away: the wait for it is time enough to walk most of the way."""
    if (
        cell is None
        or s.me.cell is None
        or s.attackers
        or s.config.encounter is not None  # looks for its boss in its own way
        or square_distance(s.me.cell, cell) <= BESIDE_CELLS
        or square_distance(s.me.cell, cell) > s.config.loot.max_distance
        or s.memory.patrol.shrink
        or s.memory.patrol.failures
        or crosses_avoid_zone(s, cell)
    ):
        return Hold(why)
    out = walk(s, cell, Priority.LOOT, "走向掉落的地方", why, source)
    return Hold(why) if isinstance(out, Halt) else out


def _whose_is_open(s: Situation) -> bool:
    fresh = [cell for cell, at in s.memory.kills if s.now - at < WHOSE_MS]
    return any(
        item.ours is None and any(square_distance(cell, item.cell) <= KILL_CELLS for cell in fresh)
        for item in s.frame.ground_items
    )


def _of_a_kill(s: Situation, item: GroundItem) -> bool:
    return any(square_distance(cell, item.cell) <= KILL_CELLS for cell, _ in s.memory.kills)


def _distance(s: Situation, item: GroundItem) -> int:
    return 0 if s.me.cell is None else square_distance(s.me.cell, item.cell)


def _rank(s: Situation, item: GroundItem) -> tuple[int, int]:
    pickup = s.profile.settings.items.pickup
    named = is_any(s.profile.names, "item", pickup.priority_items, item.item_id) is True or stock.is_wanted(
        s, item.item_id
    )
    kinds = pickup.priority_categories
    kind = next((i for i, category in enumerate(kinds) if category == item.category), len(kinds))
    return (0 if named else 1, kind)


def _wanted(s: Situation, item: GroundItem) -> bool:
    refusal = _refusal(s, item)
    if refusal is None:
        return True
    s.skip(item.name or f"物品 {item.item_id}", *refusal)
    return False


def _refusal(s: Situation, item: GroundItem) -> tuple[str, SourceRef | None] | None:
    names, loot, pickup = s.profile.names, s.config.loot, s.profile.settings.items.pickup
    if item.ours is not True:
        return ("是別人的掉落物" if item.ours is False else "無法確認是不是自己的掉落物"), None
    if s.me.cell is None:
        return "自己的位置未知", None
    skip = is_any(names, "item", pickup.skip_items, item.item_id)
    named = stock.is_wanted(s, item.item_id)
    if skip is not False and not named:
        text = "在不撿清單內" if skip else "無法確認是否在不撿清單"
        return text, s.profile.where("items", "pickup", "skip_items")
    if not named and (kind := word_for(s, item.item_id)) is not None and kind[0] == "skip":
        return f"屬於「{kind[1]}」，設定為不撿", s.profile.where("items", "each")
    if (cheap := _not_worth_it(s, item)) is not None:
        return cheap, s.profile.where("items", "pickup", "by_worth")
    if pickup.default == "skip" and not named and _rank(s, item) == (1, len(pickup.priority_categories)):
        return "預設不撿，也不在優先清單", s.profile.where("items", "pickup", "default")
    if (apart := _distance(s, item)) > loot.max_distance:
        return f"距離 {apart} 格，超過 {loot.max_distance} 格", s.where("loot", "max_distance")
    if crosses_avoid_zone(s, item.cell):
        return "在禁入區內，或路上會穿過", s.where("lock_map", "avoid_zones")
    if (refused := s.memory.why_suspended(f"loot:{item.key}")) is not None:
        return refused, None
    timeouts = s.profile.settings.timeouts
    since = s.memory.loot_since.get(item.key)
    if since is not None and s.now - since >= timeouts.pickup_giveup_sec * 1000:
        return f"撿了 {timeouts.pickup_giveup_sec:g} 秒還拿不到", s.profile.where("timeouts", "pickup_giveup_sec")
    free = BAG_SLOTS - len(s.frame.bag)
    if free <= loot.min_free_slots and all(b.item_id != item.item_id for b in s.frame.bag):
        return f"背包只剩 {free} 格，要保留 {loot.min_free_slots} 格", s.where("loot", "min_free_slots")
    return _too_heavy(s, item)


def most_pct(s: Situation) -> int:
    """Up to what weight things are picked up. Who comes home later than at the default carries more."""
    if not s.config.sit_auto.enabled:
        return MAX_WEIGHT_PCT
    town = s.config.town_service
    return min(MAX_WEIGHT_PCT, max(MAX_WEIGHT_WHEN_RESTING_PCT, town.return_weight_pct if town.enabled else 0))


def _leave(s: Situation, item: GroundItem) -> None:
    """Seen live: a wizard with a bag full to 69% killed for forty minutes more and took nothing of it."""
    if item.key not in s.memory.left_lying and fullness(s) >= NEARLY_FULL:
        s.memory.left_lying.add(item.key)
        s.memory.town.passed_up += PAYS.get(item.item_id, 0) * item.amount


def fullness(s: Situation) -> float:
    """0: room for anything, 1: the next thing would be too much. By the weight or by the places, whichever is less."""
    top = most_pct(s)
    pct = (s.me.weight or 0) * 100 / (s.me.max_weight or 1)
    last = BAG_SLOTS - s.config.loot.min_free_slots
    roomy = s.profile.settings.items.pickup.take_all_below_pct
    by_place = (len(s.frame.bag) - ROOMY_SLOTS) / max(1, last - ROOMY_SLOTS)
    return min(1.0, max(0.0, (pct - roomy) / (top - roomy), by_place))


def least_worth(full: float, junk: float = 1, treasure: float = 100) -> float:
    """Zeny for a weight of 1 that something has to bring. The known rule for a bag that is filled by things that come
    one after the other, each to be taken or left at once: at first anything, later only what beats it. ``junk`` and
    ``treasure``: what common things bring, and what is worth its place in a bag nearly full."""
    return float(junk / e * (max(junk, treasure) * e / junk) ** full)


def _not_worth_it(s: Situation, item: GroundItem) -> str | None:
    settings = s.profile.settings.items
    if not settings.pickup.by_worth or not s.config.town_service.enabled or not settings.sells:
        return None
    price, each = PAYS.get(item.item_id), item.unit_weight
    if price == 0 and item.category == "equipment" and not _always_taken(s, item.item_id):
        # One may be rare. Seen live: three whips of 100 each that no shop wants, and home after four minutes.
        return "商店不收，背包裡已經有一件" if any(b.item_id == item.item_id for b in s.frame.bag) else None
    if not price or not each or item.category == "card":
        # No price: for a quest or a collector, not for a shop.
        return None
    why = _too_cheap(s, item, price, each)
    return None if why is None or _always_taken(s, item.item_id) else why


def _too_cheap(s: Situation, item: GroundItem, price: int, each: int) -> str | None:
    pickup = s.profile.settings.items.pickup
    full, brings = fullness(s), price * item.amount
    if brings < min(pickup.leave_below_zeny, (s.me.zeny or 0) // PURSE_PART):
        return f"只賣 {brings:,} Zeny，不值得停下來"
    if price * 10 < least_worth(full, *pickup.zeny_per_weight) * each:
        if not _always_taken(s, item.item_id):
            _leave(s, item)
        return f"一個只賣 {price:,} Zeny、重 {each / 10:g}，背包的空位用掉 {round(full * 100)}%，留給值錢的"
    new = all(b.item_id != item.item_id for b in s.frame.bag) or item.category == "equipment"
    last = pickup.last_slot_zeny
    if new and brings < last * max(0.0, (len(s.frame.bag) - ROOMY_SLOTS) / (BAG_SLOTS - ROOMY_SLOTS)) ** 2:
        if not _always_taken(s, item.item_id):
            _leave(s, item)
        return f"只賣 {brings:,} Zeny，背包剩 {BAG_SLOTS - len(s.frame.bag)} 格，留給值錢的"
    return None


def _always_taken(s: Situation, item_id: int) -> bool:
    if (known := s.always_taken.get(item_id)) is None:
        known = s.always_taken[item_id] = _is_always_taken(s, item_id)
    return known


def _is_always_taken(s: Situation, item_id: int) -> bool:
    items = s.profile.settings.items
    if (word_for(s, item_id) or ("",))[0] in ("store", "keep") or arrows_of_it(s, item_id):
        return True
    if item_id in RARE or item_id in KINDS or item_id in AMMUNITION:
        return True
    if stock.is_wanted(s, item_id) or food.is_wanted(s, item_id):
        return True
    if is_any(s.profile.names, "item", [*items.supplies, *items.pickup.priority_items], item_id) is not False:
        return True
    return item_id in progress.keeps(s) or item_id in progress.needed_later(s) or item_id in lessons.reserve(s)


def _too_heavy(s: Situation, item: GroundItem) -> tuple[str, SourceRef | None] | None:
    each = item.unit_weight
    if each is None:
        each = next((b.unit_weight for b in s.frame.bag if b.item_id == item.item_id), None)
    if each is None or s.me.weight is None or not s.me.max_weight:
        return "重量未知，先不撿", None
    after = s.me.weight + each * item.amount
    limit = most_pct(s)
    if after * 100 > limit * s.me.max_weight:
        _leave(s, item)
        now, then = s.me.weight * 100 // s.me.max_weight, after * 100 // s.me.max_weight
        return f"撿起後負重 {now}% → {then}%，超過 {limit}%", None
    return None
