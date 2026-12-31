"""Which gear the career of the plan wants now (config/gear_goals.py, 265 §5.19), and what we have of it. Only the
facts: ``outfit`` puts it on and keeps it, ``town.gear_goals`` knows the ways to it, ``town.outfitting`` buys it and
``job_quest.pieces`` goes hunting for it or has it made."""

from __future__ import annotations

from collections import Counter
from collections.abc import Iterable, Iterator, Mapping
from dataclasses import dataclass, field
from itertools import chain

from ro_agent.behavior.once import once_a_look
from ro_agent.behavior.situation import Situation
from ro_agent.config import job_quests
from ro_agent.config.gear_goals import Career, Goal, Needs
from ro_agent.engine.types import BagItem
from ro_agent.rules import job_tree, refining
from ro_agent.rules.gear_table import GEAR
from ro_agent.rules.names import is_any, map_key
from ro_agent.rules.refining_table import REFINERS

RIGHT_HAND, ACCESSORIES = 2, 8 | 128
# Of pieces that are wanted from the same level on the weapon is seen to first, then the armour: it gives the most.
FIRST = {RIGHT_HAND: 0, 16: 1, 8: 2, 128: 3, 64: 4}
# Refused so often, a piece is not asked for again; what is on instead of it is then chosen as ever.
MOST_REFUSALS = 3


@dataclass(frozen=True, slots=True)
class Wishes:
    # One for each place: what is wanted now, the weapon first.
    aims: tuple[Goal, ...] = ()
    # And what is to be worn there, of all that is in the bag: the wanted one, or the last before it.
    use: tuple[Goal, ...] = ()
    # Items of the goals from now on, and from which Base level on each is wanted.
    ahead: Mapping[int, int] = field(default_factory=dict)
    # Item of an aim to what was wanted at its place before it, the last first: for as long as the aim is out of reach.
    before: Mapping[int, tuple[Goal, ...]] = field(default_factory=dict)

    @property
    def places(self) -> int:
        """Where nothing else is to be put on. What has been passed by a later goal holds its place no longer. Seen
        live: an assassin cross of level 99 wore the suit for level 1 until the Eden Group would give its coat, bought
        a long coat for 22,000 Zeny, did not put it on and sold it at the next counter."""
        taken = 0
        for goal in self.use:
            if goal in self.aims:
                taken |= occupies(goal)
        return taken

    def to_wear(self, item_id: int) -> Goal | None:
        return next((goal for goal in self.use if goal.item == item_id), None)

    def about(self, item_id: int) -> Goal | None:
        """What the list says of it: as what is wanted now, else as what was before."""
        return next((goal for goal in chain(self.aims, *self.before.values()) if goal.item == item_id), None)

    def after(self, item_id: int) -> tuple[Goal, ...]:
        """What is wanted at its place rather than it. Empty: it is not one of those from before."""
        for aim in self.aims:
            row = self.before.get(aim.item, ())
            at = next((n for n, goal in enumerate(row) if goal.item == item_id), None)
            if at is not None:
                return (aim, *row[:at])
        return ()

    def count(self, item_id: int) -> int:
        """So many of it are worn at a time."""
        return max(sum(goal.item == item_id for goal in self.use), sum(goal.item == item_id for goal in self.aims), 1)


NONE = Wishes()


def is_on(s: Situation) -> bool:
    care = s.profile.settings.items.gear
    return care.enabled and care.goals and bool(s.profile.gear_goals.careers)


def career(s: Situation) -> Career | None:
    """The one that the plan leads to. None: it does not say which of several."""
    if not is_on(s) or s.me.job_id is None:
        return None
    ours = [found for found in s.profile.gear_goals.careers.values() if s.me.job_id in found.ids]
    if len(ours) > 1 and (entries := s.config.job_change):
        last = job_tree.find(entries[-1].to)
        ours = [found for found in ours if last is not None and last.ids & found.ids]
    return ours[0] if len(ours) == 1 else None


def style(s: Situation) -> str:
    build = s.profile.builds.get(s.me.job_id) if s.me.job_id is not None else None
    return build.style if build is not None else ""


def _changes(s: Situation) -> tuple[object, ...]:
    if s.memory is None:
        return ()
    return tuple((name, times) for name, (times, _) in s.memory.refusals.items() if name.startswith("equip:"))


@once_a_look(_changes)
def of(s: Situation) -> Wishes:
    ours, level = career(s), s.me.base_level
    if ours is None or level is None:
        return NONE
    way = style(s)
    all_of_them = [goal for goal in ours.goals if ours.is_for(goal, way) and not (goal.until and level > goal.until)]
    now = [goal for goal in all_of_them if goal.level <= level and s.me.job_id in goal.jobs]
    now = [goal for goal in now if not goal.worn_until or level <= goal.worn_until]
    least = {goal.item: goal.wear_at for goal in now}
    held = Counter(
        item.item_id
        for item in s.frame.bag
        if item.amount > 0 and (item.refine or 0) >= least.get(item.item_id, 0) and not _is_hopeless(s, item.item_id)
    )
    aims = _last_of_each(goal for goal in now if not _would_only_lie_there(s, goal))
    use = _last_of_each(now, held)
    ahead: dict[int, int] = {}
    for goal in all_of_them:
        if goal in aims or goal.level > level or s.me.job_id not in goal.jobs:
            ahead.setdefault(goal.item, goal.level)
    in_turn = sorted(now, key=lambda goal: -goal.level)
    before = {
        aim.item: tuple(
            goal for goal in in_turn[in_turn.index(aim) + 1 :] if goal.slot == aim.slot and goal.item != aim.item
        )
        for aim in aims
    }
    return Wishes(aims, use, ahead, before)


def _would_only_lie_there(s: Situation, goal: Goal) -> bool:
    """It is worth wearing only when refined so far, and the settings forbid that or no smith is at home: hours of
    hunting for nothing. The goal before it stays the one. Whoever has the piece already is told so by the smith's
    part."""
    if goal.wear_at <= _refined_at_most(s, goal):
        return False
    return not any(item.item_id == goal.item for item in all_of_it(s))


def _refined_at_most(s: Situation, goal: Goal) -> int:
    care, home = s.profile.settings.items.refine, s.config.town_service.save_map
    if not care.enabled or home is None or map_key(s.label("map", home)) not in REFINERS:
        return 0
    safe, gear = refining.safe_limit(goal.item), GEAR.get(goal.item)
    said = care.weapon if gear is not None and gear.kind else care.armour
    most = max(safe, goal.refine) if said == "safe" else said
    return min(most, safe) if care.beyond_safe == "never" else most


def _last_of_each(goals: Iterable[Goal], held: Mapping[int, int] | None = None) -> tuple[Goal, ...]:
    """The one that began last for each place, of those that we have. A weapon for both hands leaves no room for a
    shield, and a hat for the whole head none for glasses."""
    found: dict[int, Goal] = {}
    left = Counter(held)
    for goal in sorted(goals, key=lambda goal: -goal.level):
        if goal.slot in found or (held is not None and left[goal.item] <= 0):
            continue
        found[goal.slot] = goal
        left[goal.item] -= 1
    kept, taken = [], 0
    for goal in sorted(found.values(), key=lambda goal: (goal.slot != RIGHT_HAND, -goal.level, _rank_of(goal))):
        if not occupies(goal) & taken:
            kept.append(goal)
            taken |= occupies(goal)
    return tuple(kept)


def _rank_of(goal: Goal) -> tuple[int, int]:
    return FIRST.get(goal.slot, len(FIRST)), goal.slot


def occupies(goal: Goal) -> int:
    """An accessory for either side is worn on one of them."""
    return goal.slot if goal.slots == ACCESSORIES else goal.slots


def _is_hopeless(s: Situation, item_id: int) -> bool:
    return s.memory is not None and s.memory.refused_times(f"equip:{item_id}") >= MOST_REFUSALS


def owned(s: Situation) -> Counter[int]:
    """In the bag, on us, and in the storage as it was when it was last open."""
    return Counter({item.item_id: 0 for item in all_of_it(s)}) + _amounts(all_of_it(s))


def all_of_it(s: Situation) -> Iterator[BagItem]:
    yield from s.frame.bag
    yield from (s.memory.town.wardrobe or ()) if s.memory is not None else ()


def reserve(s: Situation) -> Mapping[int, int]:
    """What the pieces are made of that are missing now, and how much: neither sold nor put into something else."""
    return _reserve(s) if is_on(s) else {}


@once_a_look(_changes)
def _reserve(s: Situation) -> Mapping[int, int]:
    rule, have = s.profile.settings.items.craft, owned(s)
    found: dict[int, int] = {}
    for goal in of(s).aims:
        have[goal.item] -= 1
        if have[goal.item] >= 0:
            continue
        for way in goal.ways:
            if way.needs is None or not (rule.forge if way.kind == "forge" else rule.npc or way.kind == "barter"):
                continue
            if not can_make(s, way.needs):
                continue
            for part in way.needs.parts:
                have_to, one = found.get(part.item, 0), part.count
                # What is earned a few at a time, over days, is kept for all of them.
                found[part.item] = have_to + one if part.quests else max(have_to, one)
    return found


def can_make(s: Situation, needs: Needs) -> bool:
    """He makes it for our job, or we know how to."""
    skill, least = needs.skill
    known = not skill or any(k.skill_id == skill and (k.level or 0) >= least for k in s.frame.skills)
    return known and (not needs.jobs or s.me.job_id in needs.jobs)


def _amounts(items: Iterable[BagItem]) -> Counter[int]:
    found: Counter[int] = Counter()
    for item in items:
        found[item.item_id] += item.amount
    return found


def waits(s: Situation, item: BagItem) -> bool:
    """Of the list and not refined so far as it is good for, while we have what was wanted there before it."""
    goal = of(s).about(item.item_id)
    if goal is None or (item.refine or 0) >= goal.wear_at:
        return False
    return any(other.slots & goal.slots for other in of(s).use)


def why_kept(s: Situation, item: BagItem) -> str | None:
    """Neither for sale nor to be thrown away, also when nobody has made out yet what it is. Of more than are worn at a
    time only the best."""
    if not is_on(s):
        return None
    wishes = of(s)
    goal = wishes.to_wear(item.item_id)
    if goal is None and item.item_id not in wishes.ahead and not _is_next_best(s, wishes, item.item_id):
        return None
    alike = [other for other in all_of_it(s) if other.item_id == item.item_id and other is not item]
    better = sum(other.amount for other in alike if (*_rank(other), -other.index) > (*_rank(item), -item.index))
    if better >= wishes.count(item.item_id):
        return None
    level = wishes.ahead.get(item.item_id, 0)
    soon = level > (s.me.base_level or 0)
    return f"裝備清單要的，Base {level} 起穿" if soon else "裝備清單要的，留著穿"


def _is_next_best(s: Situation, wishes: Wishes, item_id: int) -> bool:
    """One from before that is not worn yet, because it has to be refined first, and we have nothing better."""
    better = wishes.after(item_id)
    if not better:
        return False
    have = owned(s)
    return not any(have[goal.item] > 0 for goal in better)


def _rank(item: BagItem) -> tuple[bool, int, int]:
    return item.equipped, item.refine or 0, len([card for card in item.cards or () if card])


# --- what the player has chosen -------------------------------------------------------------------


def is_named(s: Situation, item_id: int, *, errand: bool = True) -> bool:
    """The player has said something about it: a rule, a number to carry, or that it is to be sold. ``errand``: or the
    settings of the hunt that we are on, which name what it is for (config/route_layer.py quest_layers)."""
    items = s.profile.settings.items
    hands = [ref for rule in s.config.equip_rules for ref in (rule.right_hand, rule.left_hand) if ref is not None]
    carried = [ref for ref in items.supplies if errand or not _is_of_the_errand(s, ref)]
    return is_any(s.profile.names, "item", [*carried, *items.sell_whitelist, *hands], item_id) is True


def _is_of_the_errand(s: Situation, ref: int | str) -> bool:
    at = s.profile.where("items", "supplies", ref)
    return at is not None and at.file == job_quests.LABEL
