"""Which loot becomes arrows, and how much of it (Arrow Crafting, skill 147; 263 §11). Loot is worth the arrows made
of it as long as those are shot and a shop would have to be paid for them. Past that, or when a shop gives more, it is
sold.

``goods`` asks for the plan and keeps its hands off what is in it. behavior/town/fletching.py makes the arrows.
"""

from __future__ import annotations

from collections.abc import Container, Mapping
from dataclasses import dataclass, field

from ro_agent.behavior import shafts
from ro_agent.behavior.groups import players_word
from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import quivers
from ro_agent.behavior.town.state import count
from ro_agent.config.job_quests import CRAFTING
from ro_agent.engine.types import BagItem, SkillState
from ro_agent.rules.arrow_table import ARROWS, BEST, BETTER, CRAFTS
from ro_agent.rules.names import id_of
from ro_agent.rules.worth_table import PAYS

# An arrow that no shop has is worth so many times the one it takes the place of: 50 attack instead of 30, or 25.
HARDER = 2
# Ores and gems lie in the storage otherwise and are hard to come by: only for so many times what a shop pays.
ORE_FACTOR = 2
# These refine gear, and are worth more than any arrows: Oridecon and Elunium with their ores, Gold, Steel, Phracon,
# Emveretarcon.
REFINING = frozenset({756, 757, 969, 984, 985, 999, 1010, 1011})
# A rule in one of these files is not the player's own.
OURS = "presets/"


@dataclass(frozen=True, slots=True)
class Plan:
    # Of what is in the bag: item id to how many become arrows now, and how many more wait for later.
    now: Mapping[int, int] = field(default_factory=dict)
    later: Mapping[int, int] = field(default_factory=dict)
    # Out of the storage for now.
    fetch: Mapping[int, int] = field(default_factory=dict)
    # Which arrows ``now`` gives.
    makes: Mapping[int, int] = field(default_factory=dict)

    def kept(self, item_id: int) -> int:
        return self.now.get(item_id, 0) + self.later.get(item_id, 0)


NOTHING = Plan()


def skill(s: Situation) -> SkillState | None:
    return s.learned(CRAFTING)


def is_on(s: Situation) -> bool:
    return s.profile.settings.items.craft_arrows.enabled


def shot(s: Situation) -> list[int]:
    """The arrows that the settings use, what is shot first in front."""
    ids = (id_of(s.profile.names, "item", ref) for ref in shafts.refs(s))
    return [item_id for item_id in ids if item_id in ARROWS and item_id is not None]


def instead(s: Situation, arrow: int) -> int:
    """How many better ones are in the bag that are shot before this one."""
    ours = shot(s)
    if _main(ours) != arrow:
        return 0
    return sum(count(s.frame.bag, other) + quivers.held(s, other) for other in BETTER.get(arrow, ()) if other in ours)


def _main(ours: list[int]) -> int | None:
    """The first that a shop has. Those behind it are for what it does not hurt."""
    return next((item_id for item_id in ours if ARROWS[item_id].price), None)


def plan(s: Situation, supplies: Mapping[int, int], ores: Container[int]) -> Plan:
    """``supplies``: of what is bought item id to how many we want to have. ``ores``: what is never sold as loot."""
    if not is_on(s) or skill(s) is None or "bag" in s.frame.unread:
        return NOTHING
    ours, stored = shot(s), s.memory.town.stored
    main = _main(ours)
    if main is None:
        return NOTHING
    bag = {item: n for item, n in _loot(s).items() if item not in supplies}
    chest = {item: n for item, n in stored.items() if item in CRAFTS and item not in ores and item not in REFINING}
    # To each arrow that is made the one of the shops whose place it takes: for now, and for the grounds to come.
    here = {arrow: arrow for arrow in ours if ARROWS[arrow].price and supplies.get(arrow)}
    here |= {better: main for better in BETTER.get(main, ()) if better in ours and main in here}
    ahead = {arrow: arrow for arrow in (main, *_to_come(s))}
    ahead |= {better: arrow for arrow in ahead for better in BETTER.get(arrow, ())}
    short = {arrow: max(0, supplies[arrow] - _held(s, arrow)) for arrow in {*here.values()}}
    # Those we have counted; 3,000 are two or three hours of shooting. One thing takes a second or two: whoever earns
    # 40,000 Zeny an hour earns 30 in it.
    rule = s.profile.settings.items.craft_arrows
    least = rule.least_gain_zeny
    room = {a: max(0, rule.keep_ahead - _held(s, a) - stored.get(a, 0)) for a in {*here.values(), *ahead.values()}}
    now = _share_out(bag, here, room, ores, least, short)
    fetch = _share_out(chest, here, room, ores, least, short)
    # What lies in the storage comes before what is in the bag.
    _share_out({item: n - fetch.get(item, 0) for item, n in chest.items()}, ahead, room, ores, least)
    left = {item: n - now.get(item, 0) for item, n in bag.items() if item not in ores}
    later = _share_out(left, ahead, room, ores, least)
    makes: dict[int, int] = {}
    for item, n in now.items():
        for arrow, amount in CRAFTS[item]:
            makes[arrow] = makes.get(arrow, 0) + n * amount
    return Plan(now, later, fetch, makes)


def _loot(s: Situation) -> dict[int, int]:
    """What the server would list, and what neither the player nor a quest has other plans for."""
    wanted = progress.keeps(s) | progress.needed_later(s)
    found: dict[int, int] = {}
    for item in s.frame.bag:
        if item.item_id in CRAFTS and item.item_id not in REFINING | wanted and _is_plain(item):
            found[item.item_id] = found.get(item.item_id, 0) + item.amount
    return {item: n for item, n in found.items() if not has_a_rule(s, item)}


def _is_plain(item: BagItem) -> bool:
    return item.amount > 0 and item.identified is not False and not (item.equipped or item.favorite or item.bound)


def has_a_rule(s: Situation, item_id: int) -> bool:
    """The player has written what becomes of it. The lists that come with a map or a plan do not count. A whole group
    that is to be stored is stored for this."""
    if (players_word(s, item_id) or "store") != "store":
        return True
    items, names = s.profile.settings.items, s.profile.names
    listed = [("sell_whitelist", at, ref) for at, ref in enumerate(items.sell_whitelist)]
    refs = [*listed, *(("supplies", ref, ref) for ref in items.supplies)]
    return any(
        id_of(names, "item", ref) == item_id
        and ((source := s.profile.where("items", section, at)) is None or not source.file.startswith(OURS))
        for section, at, ref in refs
    )


def _held(s: Situation, arrow: int) -> int:
    return count(s.frame.bag, arrow) + quivers.held(s, arrow) + instead(s, arrow)


def _to_come(s: Situation) -> list[int]:
    """The best arrows of the grounds that come next on the way of this job."""
    training, level = s.profile.training, s.me.base_level or 0
    if training is None or s.me.job_id is None:
        return []
    ahead = s.profile.settings.items.craft_arrows.levels_ahead
    near = [w for w in training.of_job(s.me.job_id) if training.named or (w.high >= level >= w.low - ahead)]
    return list(dict.fromkeys(BEST[stage.map] for stage in near if stage.map in BEST))


def _worth(arrow: int, place: int) -> int:
    return ARROWS[arrow].price or HARDER * ARROWS[place].price


def _share_out(
    loot: Mapping[int, int],
    places: Mapping[int, int],
    room: dict[int, int],
    ores: Container[int],
    least: int,
    short: dict[int, int] | None = None,
) -> dict[int, int]:
    """How many of each become arrows, the best bargains first. ``places``: which arrow each kind saves us; ``room``:
    how many of those we will still shoot, less from call to call. ``least``: what one of them has to bring in Zeny.
    ``short``: only until there are so many of them."""

    def makes(item: int) -> list[tuple[int, int, int]]:
        return [(arrow, places[arrow], amount) for arrow, amount in CRAFTS[item] if arrow in places]

    def gain(item: int) -> int:
        """Of the next one. Arrows that are never shot count for nothing."""
        if short is not None and not any(short[place] for _, place, _ in makes(item)):
            return 0
        worth = sum(min(amount, room[place]) * _worth(arrow, place) for arrow, place, amount in makes(item))
        pays = PAYS.get(item, 0)
        return worth - pays if item not in ores or worth >= ORE_FACTOR * pays else 0

    left, used = {item: n for item, n in loot.items() if n > 0}, dict[int, int]()
    while left:
        item = max(left, key=lambda i: (gain(i), -i))
        if gain(item) < least:
            break
        # As many at once as change nothing about the bargain.
        many = min([left[item], *(room[place] // amount for _, place, amount in makes(item) if room[place])])
        if short is not None:
            many = min(many, *(-(-short[place] // amount) for _, place, amount in makes(item) if short[place]), many)
        many = max(1, many)
        for _, place, amount in makes(item):
            room[place] = max(0, room[place] - many * amount)
            if short is not None:
                short[place] = max(0, short[place] - many * amount)
        used[item] = used.get(item, 0) + many
        left[item] -= many
        if not left[item]:
            del left[item]
    return used
