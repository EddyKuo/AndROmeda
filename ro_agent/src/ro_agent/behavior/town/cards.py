"""Cards into what we wear (265 §5.29). No NPC is needed for it, only the thing has to be off.

A card never comes out again. So only those that the player or the gear list names go in, and the plain ones of
loot/cards.yaml; and nothing gets one that a shop near us has a better one for now or soon."""

from __future__ import annotations

from collections import Counter
from collections.abc import Iterator, Mapping
from dataclasses import dataclass

from ro_agent.behavior import outfit, wishes
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation, places_of
from ro_agent.behavior.town import forge, gear_goals, goods, ledger, ores, outfitting, refine, talk
from ro_agent.behavior.town.anvil import CARDS, WORK
from ro_agent.behavior.town.state import RIGHT_HAND, Trip
from ro_agent.config.models import CardCare
from ro_agent.engine.types import SIGNED, ActionKind, BagItem, Priority, SourceRef
from ro_agent.rules.card_table import CARDS as LISTED
from ro_agent.rules.card_table import PLACES
from ro_agent.rules.first_jobs import NOVICES
from ro_agent.rules.gear_table import GEAR
from ro_agent.rules.names import id_of, is_any

ERRAND, LABEL = CARDS, "插卡片"
CHANGING = (*WORK, ActionKind.EQUIP, ActionKind.UNEQUIP, ActionKind.REFINE_CLOSE)
# What a shop has for us so many levels from now is as good as there: the card would be lost with the old one.
SOON_LEVELS = 10
# Made or forged by somebody: the name lies where the cards do.
CRAFTED = frozenset({SIGNED, 0x00FF})
ONE_SIDE = (8, 128)


@dataclass(frozen=True, slots=True)
class Fitting:
    item: BagItem
    card_id: int
    why: str


def care(s: Situation) -> CardCare:
    return s.profile.settings.items.cards


def is_on(s: Situation) -> bool:
    """A client that does not tell how many holes a thing has does not put cards in either. The right is the one for
    the smith's window: who may not see that may not do this."""
    return (
        care(s).enabled
        and s.config.town_service.enabled
        and s.frame.refine is not None
        and "bag" not in s.frame.unread
        and s.me.job_id not in NOVICES
        and s.now >= s.memory.town.anvil.no_cards_ms
    )


def due(s: Situation, trip: Trip) -> bool:
    return trip.now == ERRAND or (is_on(s) and bool(plan(s, _in_the_bag(s))))


def from_storage(s: Situation) -> Mapping[int, int]:
    """What this trip is to have with it of what lies in the bag and in the storage."""
    if not is_on(s):
        return {}
    stock = ores.to_use(s, _held(s) + Counter(s.memory.town.stored), {})
    return Counter(one.card_id for one in plan(s, stock))


def step(s: Situation, trip: Trip) -> Outcome:
    """None: done, and all is on again."""
    anvil = s.memory.town.anvil
    if s.waiting(*CHANGING):
        return Hold(f"{LABEL}：等待結果")
    if ERRAND not in anvil.over and (why := ledger.unsettled(s)) is not None:
        # Whether that card went in nobody knows: no other one now, and all goes on again.
        anvil.over.add(ERRAND)
        trip.note(why)
    if (closing := talk.close_windows(s)) is not None:
        return closing
    found = [] if ERRAND in anvil.over else plan(s, _in_the_bag(s))
    if found:
        out = refine.undress(s, [one.item for one in found], LABEL) or _insert(s, found[0])
        if not isinstance(out, Halt):
            return out
        trip.note(f"沒有插卡片：{out.reason}")
    anvil.over.add(ERRAND)
    if (out := refine.dress(s, trip)) is not None:
        return out
    anvil.over.discard(ERRAND)
    return None


def _insert(s: Situation, one: Fitting) -> Outcome:
    card = next(item for item in s.frame.bag if item.item_id == one.card_id and _is_ours_to_use(item))
    args = one.item.args() | {"card_index": card.index, "card_item_id": card.item_id}
    label = f"把{goods.name_of(s, card)}插進{goods.name_of(s, one.item)}"
    return s.intent(ActionKind.CARD_INSERT, args, Priority.SUPPORT, label, one.why, _source(s))


def _source(s: Situation) -> SourceRef | None:
    return s.profile.where("items", "cards")


# --- which card, and where ------------------------------------------------------------------------


def _in_the_bag(s: Situation) -> Counter[int]:
    return ores.to_use(s, _held(s))


def _held(s: Situation) -> Counter[int]:
    have = Counter[int]()
    for item in s.frame.bag:
        if _is_ours_to_use(item):
            have[item.item_id] += item.amount
    return have


def _is_ours_to_use(item: BagItem) -> bool:
    return item.item_id in PLACES and not item.favorite and item.amount > 0


def plan(s: Situation, stock: Mapping[int, int]) -> list[Fitting]:
    """The weapon first, as at the smith's."""
    left = Counter({item_id: amount for item_id, amount in stock.items() if item_id in PLACES and amount > 0})
    if not left:
        return []
    found = list[Fitting]()
    for item in _pieces(s):
        if forge.may_break(s, item):
            continue
        # The holes that the list of our career has a card for wait for it: what is in never comes out again.
        named = gear_goals.wanted_cards(s, item)
        for card in named:
            if left[card] > 0 and card not in s.memory.town.anvil.spoiled:
                left[card] -= 1
                found.append(Fitting(item, card, "裝備清單要的"))
        wanted = [(card, why) for card, why in _liked(s, item) if left[card] > 0]
        if not wanted or _gives_way_soon(s, item):
            continue
        for _ in range(free_holes(item) - len(named)):
            card, why = next(((card, why) for card, why in wanted if left[card] > 0), (0, ""))
            if not card:
                break
            left[card] -= 1
            found.append(Fitting(item, card, why))
    return found


def _pieces(s: Situation) -> list[BagItem]:
    """What we wear, or have taken off for this, with room for a card."""
    off = s.memory.town.anvil.off
    ours = [i for i in s.frame.bag if i.equipped or (i.index in off and off[i.index][0] == i.item_id)]
    ours = [item for item in ours if free_holes(item) and forge.why_left_alone(s, item) is None]
    return sorted(ours, key=lambda item: (forge.turn(_places(item)), item.index))


def free_holes(item: BagItem) -> int:
    """Behind the holes for cards may lie what was enchanted into it."""
    if not item.slots or item.cards is None or (item.cards and item.cards[0] in CRAFTED):
        return 0
    return item.slots - sum(1 for card in item.cards[: item.slots] if card)


def _places(item: BagItem) -> int:
    """Where a card has to go for this. The card of a shield does not go into a weapon for both hands."""
    where = (GEAR[item.item_id].slots if item.item_id in GEAR else item.fits_in) or places_of(item)
    return RIGHT_HAND if where & RIGHT_HAND else where


def _liked(s: Situation, item: BagItem) -> Iterator[tuple[int, str]]:
    """The cards for this place, the best first, and why."""
    where, names, rule = _places(item), s.profile.names, care(s)
    spoiled, seen = s.memory.town.anvil.spoiled, set[int]()
    ways = [(id_of(names, "item", ref) or 0, "你最想插的") for ref in rule.prefer]
    way, most_hp = _way(s), s.me.max_hp or 0
    ways += [
        (card.item_id, card.why)
        for card in LISTED
        if way in card.ways and card.hp <= most_hp and not wishes.is_named(s, card.item_id)
    ]
    for card_id, why in ways:
        fits = PLACES.get(card_id, 0)
        if not fits & where or card_id in spoiled or card_id in seen:
            continue
        if fits in ONE_SIDE and where != fits:
            # Of an accessory for the right or the left hand only; the plain ones go on either.
            continue
        seen.add(card_id)
        if is_any(names, "item", rule.never, card_id) is not True:
            yield card_id, why


def _way(s: Situation) -> str:
    fight = outfit.fighting(s)
    if fight is None:
        return "melee"
    return "magic" if fight.magic else "shoot" if fight.kinds & outfit.SHOOTING else "melee"


def _gives_way_soon(s: Situation, item: BagItem) -> bool:
    """A shop near us has a better one, for now or for a few levels from now, and we can pay it before long."""
    gear, level = GEAR.get(item.item_id), s.me.base_level or 0
    if gear is None or not outfit.is_on(s) or s.memory.town.anvil.off:
        # With it off anything would be better; and it was looked at before it came off.
        return False
    if forge.next_is_near(s, item):
        return True
    ours, most = outfit.worth(s, gear, item.refine or 0) + care(s).points, forge.within_reach(s)
    if any(GEAR[offer.item_id].slots & gear.slots and offer.price <= most for offer in outfitting.clear_offers(s)):
        return True
    for place in s.config.town_service.gear_shops:
        for item_id, price in s.config.town_service.goods.get(" ".join(place.split()), {}).items():
            other = GEAR.get(item_id)
            if (
                other is not None
                and other.slots & gear.slots
                and level < other.level <= level + SOON_LEVELS
                and price <= most
                and outfit.suits(s, other, later=True)
                and outfit.worth(s, other, 0) > ours
            ):
                return True
    return False
