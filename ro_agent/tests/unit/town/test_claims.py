"""Nobody uses up what somebody else has a claim on (behavior/claims.py): the player who gathers it, a quest, the gear
list. Whoever sells, eats, brews, makes arrows, refines or puts cards into things asks the same place."""

from __future__ import annotations

from collections import Counter
from collections.abc import Callable
from dataclasses import replace
from typing import Any

import pytest
from test_brewing import KIT, WHITE_HERB, alchemist, has, seen
from test_brewing import _known as _known  # the names of the herbs
from test_carry import on_ground, stack
from test_food import APPLE, RED_HERB, eats, look, own, snack, used
from test_town_arrows import archer, loot, situation

from ro_agent.behavior import claims, wishes
from ro_agent.behavior import loot as looting
from ro_agent.behavior.claims import Claim, Who
from ro_agent.behavior.job_quest import progress, untaught
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import brews, food, goods, ores, potions, storing
from ro_agent.engine.types import BagItem
from ro_agent.rules.refining import BLESSING, PLAIN
from ro_agent.sources.mock_town import BURNT_TREE, JELLOPY, WHITE_POTION, new_item

ORE = min(PLAIN)
# Of a Poring: once it is in a piece of gear it does not come out again.
CARD = 4001
# Who may ask for it, and where the number comes from.
SOURCES: dict[Who, tuple[Any, str]] = {
    Who.QUEST: (progress, "keeps"),
    Who.LIST: (wishes, "reserve"),
    Who.JOB: (progress, "many_later"),
    Who.SKILL: (untaught, "reserve"),
}
ALL = list(Who)


def gathering(item_id: int, amount: int = 1_000) -> dict[str, Any]:
    """What the player writes to have so many in the end."""
    return {"goal": {"stock": {item_id: amount}}}


@pytest.fixture
def ask(monkeypatch: pytest.MonkeyPatch) -> Callable[..., dict[str, Any]]:
    """Somebody asks for so many of a thing. The answer goes into the settings."""

    def asks(who: Who, item_id: int, many: int = 1_000) -> dict[str, Any]:
        if who is Who.GOAL:
            return gathering(item_id, many)
        module, name = SOURCES[who]
        found: Any = frozenset({item_id}) if who is Who.QUEST else {item_id: many}
        monkeypatch.setattr(module, name, lambda s, **_: found)
        return {}

    return asks


def of(s: Situation, item_id: int) -> BagItem:
    return next(item for item in s.frame.bag if item.item_id == item_id)


def herb(amount: int = 10) -> BagItem:
    return stack(RED_HERB, amount, 3, category="healing", refine=0, cards=(), options=0)


# --- everybody's claim, against everybody who uses things up ---------------------------------------


@pytest.mark.parametrize("who", ALL)
def test_it_is_not_made_into_arrows(ask: Any, who: Who) -> None:
    """The example of the guide is a Burning Heart, which makes 150 fire arrows."""
    change = loot(fire=200, tree=30)
    assert goods.arrow_plan(situation(change)).now == {BURNT_TREE: 4}
    plan = goods.arrow_plan(situation(change, archer(**ask(who, BURNT_TREE))))
    assert not plan.now and not plan.later


@pytest.mark.parametrize("who", ALL)
def test_it_stays_in_the_storage_when_arrows_are_made(ask: Any, who: Who) -> None:
    """Taken out it would be of no use, and be put away again: on every trip."""
    change = loot(fire=200, stored={BURNT_TREE: 30})

    def fetched(**config: Any) -> dict[int, int]:
        s = situation(change, archer(**config))
        s.memory.town.stored = {BURNT_TREE: 30}
        return dict(goods.arrow_plan(s).fetch)

    assert fetched() == {BURNT_TREE: 4}
    assert not fetched(**ask(who, BURNT_TREE))


@pytest.mark.parametrize("who", ALL)
def test_it_is_not_brewed(ask: Any, who: Who) -> None:
    change = has({**KIT, WHITE_HERB: 30})
    assert brews.plan(seen(change)).now
    assert not brews.plan(seen(change, alchemist(**ask(who, WHITE_HERB)))).now


@pytest.mark.parametrize("who", ALL)
def test_it_is_not_eaten(ask: Any, who: Who) -> None:
    assert used(look(own(600), snack(APPLE))) == APPLE
    s = look(own(600), snack(APPLE), settings=eats(**ask(who, APPLE)))
    assert used(s) is None and not food.is_free(s, APPLE)


@pytest.mark.parametrize("who", ALL)
def test_herbs_that_no_shop_has_are_not_drunk(ask: Any, who: Who) -> None:
    assert potions.is_ours(look(own(600), herb()), RED_HERB)
    assert not potions.is_ours(look(own(600), herb(), settings=eats(**ask(who, RED_HERB))), RED_HERB)


@pytest.mark.parametrize("who", ALL)
def test_what_a_shop_has_is_drunk_all_the_same(ask: Any, who: Who) -> None:
    """Nobody dies with potions in the bag that can be bought again."""
    assert not potions.saved(look(own(600), settings=eats(**ask(who, WHITE_POTION))), WHITE_POTION)


def test_what_is_gathered_is_put_away_though_a_rule_would_drink_it(ask: Any) -> None:
    """Seen live: five blue and five white herbs were gathered, the trip put the blue ones away, and the white ones
    stayed in the bag, for the settings that come with the program name them among what heals."""

    def stored(**config: Any) -> int:
        rule = {"recovery_items": [{"item": RED_HERB, "hp_below": "75%"}]}
        s = look(own(600), herb(), settings=eats(**rule, **config))
        return next(one.store for one in storing.verdicts(s) if one.item.item_id == RED_HERB)

    assert stored() == 0
    assert stored(**ask(Who.GOAL, RED_HERB)) == 10


@pytest.mark.parametrize("item_id", [ORE, BLESSING, CARD])
@pytest.mark.parametrize("who", ALL)
def test_it_goes_into_no_gear(ask: Any, who: Who, item_id: int) -> None:
    assert ores.to_use(look(own(600)), Counter({item_id: 20}))[item_id] == 20
    s = look(own(600), settings=eats(**ask(who, item_id)))
    # What a story only waits for does not stop him, for that may take weeks (what is gathered now does).
    assert ores.to_use(s, Counter({item_id: 20}))[item_id] == (20 if who is Who.QUEST else 0)


@pytest.mark.parametrize("who", ALL)
def test_it_is_neither_sold_nor_left_lying(ask: Any, who: Who) -> None:
    items = {"sell_others": True, "sell_whitelist": [JELLOPY]}
    s = look(own(1_000), new_item(20, JELLOPY, 30), settings=eats(items))
    assert [move.amount for move in goods.to_sell(s)] == [30] and not looting._always_taken(s, JELLOPY)
    s = look(own(1_000), new_item(20, JELLOPY, 30), settings=eats(items, **ask(who, JELLOPY)))
    assert not goods.to_sell(s) and looting._always_taken(s, on_ground(JELLOPY, 1).item_id)


@pytest.mark.parametrize("who", ALL)
def test_it_does_not_come_out_of_the_storage_to_be_sold(ask: Any, who: Who) -> None:
    items = {"sell_others": True, "clear_storage": True, "clear_storage_zeny": 0}
    lying = (new_item(20, JELLOPY, 30),)

    def taken(**config: Any) -> BagItem | None:
        s = look(own(1_000), settings=eats(items, **config))
        s.memory.town.stored = {JELLOPY: 30}
        return storing.for_sale_in(s, lying)

    assert taken() is not None
    assert taken(**ask(who, JELLOPY)) is None


# --- how many ------------------------------------------------------------------------------------


@pytest.mark.parametrize(
    ("job", "skill", "sold"),
    [(10, 0, 50), (0, 10, 50), (10, 20, 30), (60, 0, 0), (40, 40, 0)],
)
def test_each_quest_takes_its_own_and_the_rest_is_sold(ask: Any, job: int, skill: int, sold: int) -> None:
    for who, many in ((Who.JOB, job), (Who.SKILL, skill)):
        if many:
            ask(who, JELLOPY, many)
    s = look(own(1_000), new_item(20, JELLOPY, 60), settings=eats({"sell_others": True}))
    assert sum(move.amount for move in goods.to_sell(s)) == sold


def test_the_smith_gets_what_the_gear_list_leaves(ask: Any) -> None:
    s = look(own(600), settings=eats(**ask(Who.LIST, ORE, 5)))
    assert ores.to_use(s, Counter({ORE: 20}))[ORE] == 15
    # Not when somebody else asks as well: one thing cannot be told from the other.
    s = look(own(600), settings=eats(**gathering(ORE)))
    assert ores.to_use(s, Counter({ORE: 20}))[ORE] == 0


@pytest.mark.parametrize("item_id", [ORE, CARD])
@pytest.mark.parametrize("who", [Who.JOB, Who.SKILL, Who.GOAL])
def test_what_somebody_wants_beside_the_gear_list_stays_whole(ask: Any, who: Who, item_id: int) -> None:
    """966 R3-01: the list wants one and the quest of the next job five. Only the one was kept."""
    ask(Who.LIST, item_id, 1)
    s = look(own(600), settings=eats(**ask(who, item_id, 5)))
    assert ores.to_use(s, Counter({item_id: 20}))[item_id] == 0


def test_all_who_ask_are_told_each_with_its_number(ask: Any) -> None:
    ask(Who.LIST, ORE, 5), ask(Who.JOB, ORE, 3), ask(Who.QUEST, ORE)
    s = look(own(600), settings=eats(**gathering(ORE, 100)))
    assert claims.of(s).on(ORE) == (Claim(Who.QUEST), Claim(Who.LIST, 5), Claim(Who.JOB, 3), Claim(Who.GOAL))
    assert claims.of(s, now=False).on(ORE) == (Claim(Who.LIST, 5), Claim(Who.JOB, 3), Claim(Who.GOAL))
    assert ORE in claims.of(s) and BLESSING not in claims.of(s)


def test_nothing_is_said_of_a_storage_that_nobody_has_seen(ask: Any) -> None:
    """Whether the rest lies there is not known, so what is in the bag stays."""
    ask(Who.JOB, JELLOPY, 60)
    s = look(own(1_000), new_item(20, JELLOPY, 60), settings=eats({"sell_others": True}))
    assert s.memory.town.wardrobe is None and not goods.to_sell(s)
    s.memory.town.stored = {JELLOPY: 60}
    assert [move.amount for move in goods.to_sell(replace_known(s))] == [60]


def replace_known(s: Situation) -> Situation:
    """The next look."""
    s.context = replace(s.context)
    s.known.clear()
    return s
