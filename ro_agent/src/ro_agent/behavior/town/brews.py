"""Which herbs become potions, and whether we drink those or sell them (配藥, skill 228; rules/brewing.py).
No shop has the herbs: what the monsters have dropped is all there is, so it goes where it brings most.

``goods`` and ``potions`` ask here and keep their hands off the herbs. behavior/town/brewing.py makes the potions."""

from __future__ import annotations

from collections.abc import Container, Mapping
from dataclasses import dataclass, field

from ro_agent.behavior import claims, groups
from ro_agent.behavior.once import once_a_look
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import arrows, blue_herbs
from ro_agent.behavior.town.drinker import drinker, level_of, prices
from ro_agent.engine.types import BagItem, SkillState
from ro_agent.rules import brewing
from ro_agent.rules.brewing import BLUE, BOTTLE, BOWL, BREWS, GUIDE, HERBS, MAKES, OVERCHARGE, SCELL, TOOLS, Brew
from ro_agent.rules.names import id_of
from ro_agent.rules.potions import KINDS, is_feeble
from ro_agent.rules.worth_table import PAYS

# In town, for as long as it takes to sell them. From 90 % on no skill works.
FULL_PCT = 85
# rathena itemdb.hpp CARD0_CREATE: the maker's name stands where the cards would.
SIGNED = 0x00FE


@dataclass(frozen=True, slots=True)
class Plan:
    # Potion to how many tries: with what is in the bag, and with what lies in the storage as well.
    now: Mapping[int, int] = field(default_factory=dict)
    ready: Mapping[int, int] = field(default_factory=dict)
    # Of what is in the bag so much goes into ``ready``; and so much of that is still in the storage.
    uses: Mapping[int, int] = field(default_factory=dict)
    fetch: Mapping[int, int] = field(default_factory=dict)


NOTHING = Plan()


def skill(s: Situation) -> SkillState | None:
    return s.learned(brewing.PHARMACY)


def is_on(s: Situation) -> bool:
    return s.profile.settings.items.craft.brew and skill(s) is not None


# --- what it is worth ----------------------------------------------------------------------------


def chance(s: Situation, brew: Brew) -> float:
    known, stats = skill(s), s.me.stats or {}

    def stat(name: str) -> int:
        base, bonus, _ = stats.get(name, (1, 0, 0))
        return base + bonus

    return brewing.chance(
        brew,
        learning=level_of(s, brewing.LEARNING),
        pharmacy=known.level if known is not None else 0,
        job_level=s.me.job_level or 1,
        int_=stat("int"),
        dex=stat("dex"),
        luk=stat("luk"),
    )


def sells_for(s: Situation, item_id: int) -> int:
    return brewing.overcharged(PAYS.get(item_id, 0), level_of(s, OVERCHARGE))


def saves(s: Situation, item_id: int) -> float:
    """What we would have to buy to heal as much. 0: we do not drink it, or it is too weak for us. The player wants
    this very one: what a shop asks for it."""
    who, asked = drinker(s), prices(s)
    if arrows.has_a_rule(s, item_id):
        return float(asked.get(item_id, 0))
    if who is None or item_id not in KINDS or is_feeble(who, item_id):
        return 0.0
    others = (i for i in asked if i != item_id and KINDS[i].level <= who.level and not is_feeble(who, i))
    return min((asked[i] / who.gets(i) for i in others), default=0.0) * who.gets(item_id)


def gain(s: Situation, brew: Brew) -> float:
    """Of one try, in Zeny, against selling the herbs."""
    costs = brewing.BOWL_ZENY + brewing.BOTTLE_ZENY + sum(sells_for(s, herb) for herb in brew.herbs)
    return chance(s, brew) * max(sells_for(s, brew.makes), saves(s, brew.makes)) - costs


# --- what becomes of our things ------------------------------------------------------------------


def _prices(s: Situation) -> tuple[object, ...]:
    """departure.start forgets them. And what the old pharmacist has made (blue_herbs.py)."""
    return blue_herbs.made(s), *(s.memory.town.prices.items() if is_on(s) else ())


@once_a_look(_prices)
def kept(s: Situation) -> frozenset[int]:
    """The herbs and tools that are neither sold nor eaten."""
    for_him = blue_herbs.kept(s)
    if not is_on(s):
        return for_him
    herbs = {herb for brew in BREWS if _is_wanted(s, brew) for herb in brew.herbs}
    return frozenset(herbs | TOOLS) | for_him if herbs else for_him


def _is_wanted(s: Situation, brew: Brew) -> bool:
    least = float(s.profile.settings.items.craft.brew_least_gain_zeny)
    if brew.makes == BLUE and blue_herbs.is_on(s):
        # The old pharmacist never fails, and wants no guide for 100,000.
        least = max(least, blue_herbs.worth(s) - sells_for(s, brew.herbs[0]))
    return gain(s, brew) >= least and not any(arrows.has_a_rule(s, herb) for herb in brew.herbs)


def scells_for_blue(s: Situation) -> int:
    """So many blue herbs are for our own potions: each takes a Scell too."""
    blue = next(brew for brew in BREWS if brew.makes == BLUE)
    return _there(s).get(SCELL, 0) if is_on(s) and _is_wanted(s, blue) else 0


@once_a_look(_prices)
def for_the_shop(s: Situation) -> frozenset[int]:
    """The potions that we make to sell them: for what a white one brings one buys three times the HP in syrups. Not
    before we have the guide: till then nothing changes."""
    sells_his = blue_herbs.made(s) and not _is_spoken_for(s, BLUE) and BLUE not in claims.of(s)
    his = {BLUE} if sells_his else set[int]()
    if not is_on(s) or not _there(s).get(GUIDE):
        return frozenset(his)
    return frozenset(
        item for item in MAKES if item in his or (sells_for(s, item) > saves(s, item) and not _is_spoken_for(s, item))
    )


def _is_spoken_for(s: Situation, item_id: int) -> bool:
    """The player has written what becomes of this potion, or when to drink it."""
    if arrows.has_a_rule(s, item_id) or groups.players_word(s, item_id) not in (None, "sell"):
        return True
    names, where = s.profile.names, s.profile.where
    drinks = [at for at, rule in enumerate(s.config.recovery_items) if id_of(names, "item", rule.item) == item_id]
    sources = [where("config", "recovery_items", at) for at in drinks]
    return any(source is not None and not source.file.startswith(groups.OURS) for source in sources)


def may_be_sold(s: Situation, item: BagItem) -> bool:
    """Those that we made. Others lie in the storage of the account because the settings put them there."""
    if item.item_id not in for_the_shop(s):
        return False
    return _is_plainly_for_sale(s, item) or (item.item_id == BLUE and blue_herbs.made(s) > 0)


def _is_plainly_for_sale(s: Situation, item: BagItem) -> bool:
    word = groups.word_for(s, item.item_id)
    return is_signed(item) or word is None or word[0] == "sell"


def how_many_are_sold(s: Situation, item: BagItem) -> int | None:
    """Of what may be sold. None: all of it."""
    return None if _is_plainly_for_sale(s, item) else blue_herbs.made(s)


def is_signed(item: BagItem) -> bool:
    """A potion with the name of whoever made it. That it was us is for the client to see to: it sells no other's."""
    return item.item_id in MAKES and bool(item.cards) and item.cards is not None and item.cards[0] == SIGNED


# --- how many ------------------------------------------------------------------------------------


def _things(s: Situation) -> frozenset[int]:
    """The tools, and the herbs that nobody has other plans for."""
    claimed = claims.of(s)
    return TOOLS | {herb for herb in HERBS if herb not in claimed}


def _bag(s: Situation) -> dict[int, int]:
    found, things = dict[int, int](), _things(s)
    for item in s.frame.bag:
        free = item.amount > 0 and not (item.equipped or item.favorite or item.bound)
        if free and item.item_id in things:
            found[item.item_id] = found.get(item.item_id, 0) + item.amount
    return found


def _there(s: Situation) -> dict[int, int]:
    """In the bag and in the storage, as it was when it was last open."""
    found = _bag(s)
    for item_id in _things(s):
        if stored := s.memory.town.stored.get(item_id, 0):
            found[item_id] = found.get(item_id, 0) + stored
    return found


def _tries(s: Situation, things: Mapping[int, int], most: int) -> dict[int, int]:
    """The best ones first."""
    left, found = dict(things), dict[int, int]()
    for brew in sorted(BREWS, key=lambda brew: -gain(s, brew)):
        many = min(most, *(left.get(herb, 0) for herb in brew.herbs))
        if many > 0 and _is_wanted(s, brew):
            found[brew.makes] = many
            most -= many
            for herb in brew.herbs:
                left[herb] -= many
    return found


def _needs(tries: Mapping[int, int]) -> dict[int, int]:
    needs = {herb: tries[brew.makes] for brew in BREWS if brew.makes in tries for herb in brew.herbs}
    many = sum(tries.values())
    return needs | {GUIDE: 1, BOWL: many, BOTTLE: many} if many else {}


def _may_change(s: Situation) -> tuple[object, ...]:
    """The step before may have missed, or tried one more; and the quest decides which herbs are ours to use."""
    if not is_on(s):
        return ()
    town = s.memory.town
    return town.bench.off_ms, None if town.trip is None else town.trip.brewed, _things(s), _prices(s)


@once_a_look(_may_change)
def plan(s: Situation) -> Plan:
    """For this visit."""
    known, trip = skill(s), s.memory.town.trip
    if not is_on(s) or known is None or "bag" in s.frame.unread or s.now < s.memory.town.bench.off_ms:
        return NOTHING
    a_trip = s.profile.settings.items.craft.brew_per_trip
    most = min(a_trip - (0 if trip is None else trip.brewed), (s.me.sp or 0) // max(1, known.sp_cost or 0))
    here, most = _bag(s), min(most, _room(s) // brewing.WEIGHT)
    now = _with_tools(s, here, most) if (s.me.weight or 0) * 100 < FULL_PCT * (s.me.max_weight or 0) else {}
    ready = _with_tools(s, _there(s), most)
    needs = _needs(ready)
    uses = {item: n for item, wanted in needs.items() if (n := min(wanted, here.get(item, 0)))}
    fetch = {item: n for item, wanted in needs.items() if (n := wanted - here.get(item, 0)) > 0}
    return Plan(now, ready, uses, fetch)


def _with_tools(s: Situation, things: Mapping[int, int], most: int) -> dict[int, int]:
    if not things.get(GUIDE):
        return {}
    return _tries(s, things, min(most, things.get(BOWL, 0), things.get(BOTTLE, 0)))


def _room(s: Situation) -> int:
    """For potions, beside what is not to be made into any. The same before and after the herbs are fetched, or they
    would be fetched and put back for ever."""
    ours = sum(item.amount * (item.unit_weight or 0) for item in s.frame.bag if item.item_id in _things(s))
    limit = (s.me.max_weight or 0) * FULL_PCT // 100
    return max(0, limit - (s.me.weight or 0) + ours)


def waiting(s: Situation, most: int) -> dict[int, int]:
    """For the herbs that there are, with the guide and enough of the tools."""
    return _tries(s, _there(s), max(0, most))


def possible(s: Situation) -> dict[int, int]:
    """With what there is, however long it takes."""
    there = _there(s)
    return _with_tools(s, there, there.get(BOWL, 0))


def best_of(s: Situation, offered: Container[int]) -> Brew | None:
    """Of the list that the skill has opened: it names what can be made with what is in the bag."""
    wanted = [brew for brew in BREWS if brew.makes in offered and _is_wanted(s, brew)]
    return max(wanted, key=lambda brew: gain(s, brew), default=None)


def worth(s: Situation, tries: Mapping[int, int]) -> float:
    return sum(tries.get(brew.makes, 0) * gain(s, brew) for brew in BREWS)


def missing(s: Situation, many: int) -> dict[int, int]:
    """Of the tools, for so many."""
    there = _there(s)
    wanted = {BOTTLE: many, BOWL: many, GUIDE: 1}
    return {item: n for item, amount in wanted.items() if (n := amount - there.get(item, 0)) > 0}
