"""What may be sold when the player says "all others"."""

from __future__ import annotations

from dataclasses import replace
from types import SimpleNamespace
from typing import Any

import pytest
from town_fakes import Town

from ro_agent.behavior import groups
from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import buying, errands, goods, why_go
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, BagItem, Mode, RunState, SelfState, ShopRow, SourceRef
from ro_agent.sources.mock_town import (
    ARROW,
    BOW,
    FALCHION,
    FIELD,
    INDOORS,
    JELLOPY,
    SPARE_BOW,
    TOWN,
    WHITE_POTION,
    WING,
    Npc,
    TownWorld,
    demo_profile,
    new_item,
)

SUPPLIES = {"白色藥水": {"min": 5, "keep": 15, "buy_to": 20}}


class _Asked:
    """As much of a situation as the question needs."""

    quest = None

    def __init__(self, items: dict[str, Any]) -> None:
        self.profile = demo_profile(items)
        self.config = self.profile.settings.config
        self.me, self.frame = (
            SelfState(job_id=11, base_level=60),
            SimpleNamespace(bag=[new_item(2, BOW, 1, equipped=True)]),
        )
        self.memory, self.known = Memory(), dict[Any, Any]()

    def learned(self, skill_id: int) -> None:
        return None

    def fires(self, item_id: int) -> bool:
        return True


def why(item: BagItem, **more: Any) -> str | None:
    return goods.why_not_sold(_Asked({"sell_others": True, "supplies": SUPPLIES, **more}), item)  # type: ignore[arg-type]


def test_only_plain_things_are_all_others() -> None:
    plain = replace(new_item(2, JELLOPY, 5), category="material")
    assert why(plain) is None
    assert why(plain, sell_others=False) == "不在可賣清單"
    for change in (
        {"category": "equipment"},
        {"category": "card"},
        {"identified": False},
        {"category": None},
        {"identified": None},
        {"refine": 4},
        {"bound": True},
        {"cards": (4001,)},
    ):
        assert why(replace(plain, **change)) is not None, change  # type: ignore[arg-type]


def test_gear_that_is_not_worn() -> None:
    """The player: "gear that is not used should be sold". It drops unidentified."""
    bow = replace(new_item(3, SPARE_BOW, 1), category="equipment", identified=False)
    for how in (None, "store", "keep"):
        assert why(bow, equipment=how) is not None
    assert why(bow, equipment="sell") is None and why(bow, equipment="sell", sell_others=False) is None
    assert why(bow, sell_whitelist=["組合弓"]) is None, "named by the player"
    for change in (
        {"identified": None},
        {"refine": 4},
        {"refine": None},
        {"cards": (4001,)},
        {"options": 1},
        {"bound": True},
        {"grade": 1},
        {"rented": True},
        {"category": "card"},
    ):
        assert why(replace(bow, **change), equipment="sell") is not None, change  # type: ignore[arg-type]
    assert why(bow, equipment="sell", supplies={"組合弓": {"excess": "store"}}) is not None, "a row of its own"


async def test_what_no_storage_takes_is_not_brought_there() -> None:
    """Seen live: the box from the academy, on every trip, with twenty seconds of waiting for an answer."""
    box = 23491

    def found(world: TownWorld) -> None:
        world.bag.append(replace(new_item(100, JELLOPY, 1), item_id=box))
        world.bag.append(new_item(101, SPARE_BOW, 1))
        world.me = replace(world.me, weight=6_100)

    town = await Town(found, profile=demo_profile({"supplies": SUPPLIES})).begin()
    await town.until(lambda: bool(town.did(ActionKind.STORAGE_PUT)) and town.world.me.map == FIELD)
    put = {row["item_id"] for row in town.did(ActionKind.STORAGE_PUT)}
    assert SPARE_BOW in put and box not in put


async def test_a_trip_that_sells_gear_and_stores_what_is_better() -> None:
    def found(world: TownWorld) -> None:
        world.bag.append(new_item(100, SPARE_BOW, 1, identified=False))
        world.bag.append(replace(new_item(101, FALCHION, 1), refine=4))
        world.me = replace(world.me, weight=6_100)
        world.pays[SPARE_BOW] = world.pays[FALCHION] = 500

    town = await Town(found, profile=demo_profile({"supplies": SUPPLIES, "equipment": "sell"})).begin()
    await town.until(lambda: bool(town.did(ActionKind.SHOP_SELL)) and town.world.me.map == FIELD)
    assert town.state is RunState.RUNNING, town.why
    assert town.world.has(SPARE_BOW) == town.world.has_stored(SPARE_BOW) == 0
    assert town.world.has_stored(FALCHION) == 1
    assert [item.item_id for item in town.world.bag if item.equipped], "what is worn stays"


@pytest.mark.parametrize("protected", [False, True])
async def test_what_cannot_be_sold_goes_into_the_storage_on_the_next_trip(protected: bool) -> None:
    """It stayed in the bag for good: for sale, so not stored, and never sold."""

    def found(world: TownWorld) -> None:
        world.bag.append(new_item(100, SPARE_BOW, 1, identified=False))
        world.me = replace(world.me, weight=6_100)
        if protected:
            world.pays[SPARE_BOW], world.protected = 500, {SPARE_BOW}

    items = {"supplies": SUPPLIES, "equipment": "sell", "sell_whitelist": ["傑勒比結晶"]}
    town = await Town(found, profile=demo_profile(items)).begin()
    await town.until(lambda: town.world.me.map != FIELD)
    await town.until(lambda: town.world.me.map == FIELD)
    assert town.state is RunState.RUNNING, town.why
    assert town.world.has(JELLOPY) == town.world.has_stored(JELLOPY) == 0, "the rest is sold all the same"
    # It is light: no second way for it alone.
    assert (town.world.has(SPARE_BOW), town.world.has_stored(SPARE_BOW)) == (1, 0)
    await town.until(lambda: town.controller._planner._memory.town.trip is None)
    town.world.bag.append(new_item(150, JELLOPY, 300))
    town.world.me = replace(town.world.me, weight=6_100)
    await town.until(lambda: town.world.me.map != FIELD, 12_000)
    await town.until(lambda: town.world.me.map == FIELD)
    assert (town.world.has(SPARE_BOW), town.world.has_stored(SPARE_BOW)) == (0, 1)


@pytest.mark.parametrize("more", [{"pickup": {"priority_items": ["傑勒比結晶"]}}, {"supplies": {"傑勒比結晶": {}}}])
def test_what_the_settings_name_is_not_one_of_the_others(more: dict[str, Any]) -> None:
    plain = replace(new_item(2, JELLOPY, 5), category="material")
    assert why(plain, **more) is not None
    assert why(plain, **more, sell_whitelist=["傑勒比結晶"]) is None


async def test_a_trip_that_sells_all_others() -> None:
    town = await Town(profile=demo_profile({"supplies": SUPPLIES, "sell_others": True})).begin()
    await town.until(lambda: bool(town.did(ActionKind.SHOP_SELL)) and town.world.me.map == FIELD)
    assert town.state is RunState.RUNNING, town.why
    assert town.world.has(JELLOPY) == 0 and not town.world.has_stored(JELLOPY)


@pytest.mark.parametrize("both", [True, False])
async def test_a_second_shop_for_what_the_first_has_not(both: bool) -> None:
    """In Prontera one dealer sells the potions and another one the arrows."""

    def two(world: TownWorld) -> None:
        dealer = next(npc for npc in world.npcs if npc.shop)
        dealer.sells = frozenset({WHITE_POTION})
        world.npcs.append(Npc(990, "武器商人", INDOORS, (118, 70), shop=True, sells=frozenset({ARROW})))
        world.prices[ARROW] = 1
        world.bag = [item for item in world.bag if item.item_id != ARROW]
        world.me = replace(world.me, weight=6_100)
        if not both:
            world.npcs.pop()

    items = {"supplies": {**SUPPLIES, "箭矢": {"min": 50, "buy_to": 200}}, "sell_whitelist": ["傑勒比結晶"]}
    profile = demo_profile(items, town_service={"more_shops": [f"{INDOORS} 118 70"]})
    town = await Town(two, profile=profile).begin()
    if both:
        await town.until(lambda: town.world.me.map == FIELD and town.world.has(ARROW) >= 200)
        assert town.state is RunState.RUNNING, town.why
        bought = [{row["item_id"] for row in args["items"]} for args in town.did(ActionKind.SHOP_BUY)]
        assert {WHITE_POTION} in bought and {ARROW} in bought
    else:
        await town.until(lambda: False)
        assert town.state is not RunState.RUNNING, "nobody there: said, not walked around for ever"


@pytest.mark.parametrize("entry", [1, 2])
async def test_the_arrow_dealer_has_a_menu_before_the_shop(entry: int) -> None:
    """rAthena's ammunition dealers: a menu, then a shop that only sells."""

    def two(world: TownWorld) -> None:
        next(npc for npc in world.npcs if npc.shop).sells = frozenset({WHITE_POTION})
        world.npcs.append(Npc(990, "箭矢商人", INDOORS, (118, 70), sells=frozenset({ARROW}), entry=0))
        world.bag = [item for item in world.bag if item.item_id != ARROW]
        world.me = replace(world.me, weight=6_100)

    items = {"supplies": {**SUPPLIES, "箭矢": {"min": 50, "buy_to": 200}}, "sell_whitelist": ["傑勒比結晶"]}
    profile = demo_profile(items, town_service={"more_shops": [f"{INDOORS} 118 70 {entry}"]})
    town = await Town(two, profile=profile).begin()
    if entry == 1:
        await town.until(lambda: town.world.me.map == FIELD and town.world.has(ARROW) >= 200)
        assert town.state is RunState.RUNNING, town.why
        assert any({row["item_id"] for row in args["items"]} == {ARROW} for args in town.did(ActionKind.SHOP_BUY))
    else:
        await town.until(lambda: False)
        assert town.state is not RunState.RUNNING, "the wrong entry opens no shop: said, not tried for ever"


async def test_too_heavy_for_all_of_it_there_is_some_of_everything() -> None:
    """The first kind took all the room, and what the plan drinks was not bought at all."""

    def weak(world: TownWorld) -> None:
        world._take(WHITE_POTION, world.has(WHITE_POTION))
        world._take(ARROW, world.has(ARROW))
        world.me = replace(world.me, max_weight=6_000)

    each = {"白色藥水": {"min": 5, "buy_to": 400}, "箭矢": {"min": 200, "buy_to": 9_000}}
    town = await Town(weak, profile=demo_profile({"supplies": each})).begin()
    await town.until(lambda: len(town.did(ActionKind.SHOP_BUY)) > 0 and town.world.me.map == FIELD)
    assert town.world.has(WHITE_POTION) >= 5 and town.world.has(ARROW) >= 200, town.why


@pytest.mark.parametrize("searches", [True, False])
async def test_wings_for_the_search_leave_money_for_the_rest(searches: bool, monkeypatch: pytest.MonkeyPatch) -> None:
    # The town of the tests sells no wings; the potion stands for them.
    for module in (goods, buying):
        monkeypatch.setattr(module, "FLY_WING", WHITE_POTION)

    def poor(world: TownWorld) -> None:
        world._take(WHITE_POTION, world.has(WHITE_POTION))
        world.me = replace(world.me, zeny=12_000)

    search = {"enabled": True, "use_wings": searches}
    plan = demo_profile({"supplies": {"白色藥水": {"min": 5, "buy_to": 9}}}, teleport_search=search)
    town = await Town(poor, profile=plan).begin()
    await town.until(lambda: len(town.did(ActionKind.SHOP_BUY)) > 0)
    (row,) = town.did(ActionKind.SHOP_BUY)[0]["items"]
    assert row["amount"] == (11_000 // 4 // row["unit_price"] if searches else 9)
    # Not a quarter of the rest again, and again: seen live, five visits for one wing each.
    await town.until(lambda: town.world.me.map == FIELD)
    assert len(town.did(ActionKind.SHOP_BUY)) == 1


async def test_supplies_leave_room_for_loot() -> None:
    """Seen live: 48 % after the errands and home again at 50 %, a trip every 100 seconds."""

    def empty(world: TownWorld) -> None:
        world._take(WHITE_POTION, world.has(WHITE_POTION))
        world._take(ARROW, world.has(ARROW))
        world.me = replace(world.me, max_weight=6_000)

    each = {"白色藥水": {"min": 5, "buy_to": 400}, "箭矢": {"min": 200, "buy_to": 9_000}}
    service = {"return_weight_pct": 50, "resume_weight_pct": 45}
    town = await Town(empty, profile=demo_profile({"supplies": each}, town_service=service)).begin()
    await town.until(lambda: len(town.did(ActionKind.SHOP_BUY)) > 0 and town.world.me.map == FIELD)
    assert (town.world.me.weight or 0) <= 6_000 * 35 // 100, town.why


@pytest.mark.parametrize(
    ("zeny", "precious", "saving", "sold"),
    [
        (500, "", False, True),
        (90_000, "", False, False),
        (500, "PRECIOUS", False, False),
        (500, "PRECIOUS JEWELS", False, True),
        (90_000, "PRECIOUS JEWELS", False, False),
        (90_000, "", True, True),
        (90_000, "PRECIOUS", True, False),
        (90_000, "PRECIOUS JEWELS", True, True),
    ],
)
async def test_what_is_stored_otherwise_is_sold_when_the_money_runs_low(
    monkeypatch: pytest.MonkeyPatch, zeny: int, precious: str, saving: bool, sold: bool
) -> None:
    """All that dropped went into the storage, and the arrows and potions were paid until nothing was left."""
    assert {984, 985, 757} <= goods.PRECIOUS
    for name in precious.split():
        monkeypatch.setattr(goods, name, {JELLOPY})
    # The next job costs more than we have (the rebirth: 1,285,000).
    monkeypatch.setattr(progress, "saves_up", lambda s: saving)
    monkeypatch.setattr(progress, "saving", lambda s: saving)

    def purse(world: TownWorld) -> None:
        at = next(i for i, item in enumerate(world.bag) if item.item_id == JELLOPY)
        world.bag[at] = replace(world.bag[at], category="material")
        world.me = replace(world.me, zeny=zeny)

    items = {"supplies": SUPPLIES, "sell_others_below_zeny": 30_000, "default_excess": "store", "sell_whitelist": []}
    town = await Town(purse, profile=demo_profile(items)).begin()
    await town.until(lambda: town.world.me.map != FIELD)
    await town.until(lambda: town.world.me.map == FIELD)
    assert town.world.has(JELLOPY) == 0 and bool(town.world.has_stored(JELLOPY)) is not sold


@pytest.mark.parametrize("word", ["sell", "store", "keep"])
@pytest.mark.parametrize("saving", [False, True])
async def test_the_jewels_that_the_player_wants_to_keep_are_not_sold_for_the_money(
    monkeypatch: pytest.MonkeyPatch, saving: bool, word: str
) -> None:
    """``"@寶石": store`` was no help when the money ran low: only a line for the very jewel was."""
    for name in ("PRECIOUS", "JEWELS"):
        monkeypatch.setattr(goods, name, {JELLOPY})
    monkeypatch.setattr(groups, "GROUPS", {"寶石": {JELLOPY: 0}})
    monkeypatch.setattr(progress, "saves_up", lambda s: saving)
    monkeypatch.setattr(progress, "saving", lambda s: saving)

    def purse(world: TownWorld) -> None:
        world.bag[:] = [replace(b, category="material") if b.item_id == JELLOPY else b for b in world.bag]
        world.stored[:] = [replace(b, category="material") if b.item_id == JELLOPY else b for b in world.stored]
        world.me = replace(world.me, zeny=2_500)

    items = {
        "supplies": SUPPLIES,
        "sell_others_below_zeny": 30_000,
        "default_excess": "store",
        "sell_whitelist": [],
        "groups": {"寶石": word},
    }
    town = await Town(purse, profile=demo_profile(items)).begin()
    await town.until(lambda: town.world.me.map != FIELD)
    await town.until(lambda: town.world.me.map == FIELD)
    assert bool(town.did(ActionKind.SHOP_SELL)) is (word == "sell")
    assert bool(town.world.has(JELLOPY) + town.world.has_stored(JELLOPY)) is (word != "sell")


@pytest.mark.parametrize("saving", [False, True])
async def test_who_saves_for_a_job_sells_the_wings_beyond_what_is_carried(
    monkeypatch: pytest.MonkeyPatch, saving: bool
) -> None:
    monkeypatch.setattr(progress, "saves_up", lambda s: saving)
    monkeypatch.setattr(progress, "saving", lambda s: saving)
    monkeypatch.setattr(goods, "FLY_WING", WHITE_POTION)

    def found(world: TownWorld) -> None:
        world.give(WHITE_POTION, 40)
        world.pays[WHITE_POTION] = 125

    items = {"supplies": {"白色藥水": {"min": 0, "keep": 9, "buy_to": 9}}, "sell_others_below_zeny": 30_000}
    town = await Town(found, profile=demo_profile({**items, "default_excess": "store"})).begin()
    await town.until(lambda: town.world.me.map != FIELD)
    await town.until(lambda: town.world.me.map == FIELD)
    assert town.world.has(WHITE_POTION) <= 9 and (town.world.has_stored(WHITE_POTION) >= 40) is not saving


@pytest.mark.parametrize(("jewel", "broke"), [(True, False), (True, True), (False, False), (False, True)])
async def test_who_saves_for_the_next_job_sells_the_jewels_in_the_storage(
    monkeypatch: pytest.MonkeyPatch, jewel: bool, broke: bool
) -> None:
    """Seen live: 24 opals for 72,000 Zeny lay there from before, and 1,285,000 were missing for the rebirth. Also six
    pearls of a gunslinger who had 53 Zeny for potions."""
    monkeypatch.setattr(Situation, "broke", broke)
    monkeypatch.setattr(goods, "PRECIOUS", {JELLOPY})
    monkeypatch.setattr(goods, "JEWELS", {JELLOPY} if jewel else set())
    monkeypatch.setattr(progress, "saves_up", lambda s: not broke)
    monkeypatch.setattr(progress, "saving", lambda s: not broke)

    def purse(world: TownWorld) -> None:
        world.bag.append(new_item(100, SPARE_BOW, 1))
        world.stored = [replace(new_item(3, JELLOPY, 24), category="material")]
        # With so much of the loot to be sold as well.
        world.bag += [replace(new_item(110 + i, SPARE_BOW, 1), fingerprint=f"bow-{i}") for i in range(12)]
        world.me = replace(world.me, zeny=500 if broke else 90_000, weight=6_100)

    items = {
        "supplies": SUPPLIES,
        "sell_others_below_zeny": 30_000,
        "default_excess": "store",
        "sell_whitelist": [],
        "equipment": "sell",
    }
    town = await Town(purse, profile=demo_profile(items)).begin()
    await town.until(lambda: town.world.me.map != FIELD)
    await town.until(lambda: town.world.me.map == FIELD)
    assert bool(town.world.has_stored(JELLOPY)) is not jewel


@pytest.mark.parametrize("enough", [True, False])
async def test_who_carries_the_rest_of_the_price_goes_to_sell_it_at_once(
    monkeypatch: pytest.MonkeyPatch, enough: bool
) -> None:
    items = {"supplies": SUPPLIES, "sell_others_below_zeny": 30_000, "default_excess": "store", "sell_whitelist": []}
    town = await Town(profile=demo_profile(items)).begin()
    # What there was to do at first is done.
    await town.until(lambda: town.world.me.map != FIELD)
    await town.until(lambda: town.world.me.map == FIELD)
    monkeypatch.setattr(progress, "saving", lambda s: True)
    monkeypatch.setattr(progress, "missing", lambda s: 1 if enough else 1_000_000)
    monkeypatch.setattr(why_go, "SPARE_ZENY", 0)
    town.world.bag.append(replace(new_item(100, JELLOPY, 9), category="material"))
    before = len(town.did(ActionKind.SHOP_SELL))
    for _ in range(300):
        await town.controller.step()
    print(
        [d.reason for d in town.tape.decisions][-300:4000:12],
        town.controller.view().plan if hasattr(town.controller.view(), "plan") else "",
    )
    assert (len(town.did(ActionKind.SHOP_SELL)) > before) is enough


async def test_one_thing_that_the_game_protects_does_not_spoil_the_whole_sale() -> None:
    """A pet's hat among 34 things: the sale was refused, then seven pieces of ore were sold for 85 Zeny, and that was
    all of the trip."""

    def found(world: TownWorld) -> None:
        world.bag += [replace(new_item(100 + i, SPARE_BOW, 1), fingerprint=f"bow-{i}") for i in range(30)]
        world.bag.append(replace(new_item(140, BOW, 1), fingerprint="pet"))
        world.protected, world.pays[SPARE_BOW], world.pays[BOW] = {BOW}, 500, 500
        world.me = replace(world.me, weight=6_100)

    items = {"supplies": SUPPLIES, "equipment": "sell", "sell_whitelist": ["傑勒比結晶"]}
    town = await Town(found, profile=demo_profile(items)).begin()
    await town.until(lambda: town.world.me.map != FIELD)
    await town.until(lambda: town.world.me.map == FIELD)
    assert town.world.has(SPARE_BOW) == town.world.has(JELLOPY) == 0
    assert len(town.sent(ActionKind.SHOP_SELL)) <= 14


async def test_after_the_one_thing_that_the_server_refuses_the_rest_goes_in_one_sale() -> None:
    """The game names no reason that we know. Each of the thirty bows after it was sold by itself."""

    def found(world: TownWorld) -> None:
        world.bag.append(replace(new_item(99, BOW, 1), fingerprint="odd"))
        world.bag += [replace(new_item(100 + i, SPARE_BOW, 1), fingerprint=f"bow-{i}") for i in range(30)]
        world.pays[SPARE_BOW] = world.pays[BOW] = 500
        world.me = replace(world.me, weight=6_100)

    items = {"supplies": SUPPLIES, "equipment": "sell", "sell_whitelist": ["傑勒比結晶"]}
    town = Town(found, profile=demo_profile(items))
    refused = town.world._why_refused
    town.world._why_refused = lambda intent: (  # type: ignore[method-assign]
        "ServerRefused"
        if intent.kind is ActionKind.SHOP_SELL and any(row["item_id"] == BOW for row in intent.args["items"])
        else refused(intent)
    )
    await town.begin()
    await town.until(lambda: town.world.me.map != FIELD)
    await town.until(lambda: town.world.me.map == FIELD)
    assert town.world.has(SPARE_BOW) == town.world.has(JELLOPY) == 0
    # Some halves until it is found, and it alone is left.
    assert len(town.did(ActionKind.SHOP_SELL)) <= 3 and len(town.sent(ActionKind.SHOP_SELL)) <= 9


@pytest.mark.parametrize("why_not", ["full", "refused"])
async def test_what_the_storage_does_not_take_of_a_kind_can_still_be_sold(why_not: str) -> None:
    """One bow of +5 found no place in the storage, and the six plain ones of the same kind were not sold either: too
    heavy, home again every few minutes, and nothing came of it."""

    def found(world: TownWorld) -> None:
        world.stored = [new_item(9, BOW, 1)]
        if why_not == "full":
            world.storage_max = 1
        else:
            world.not_stored = {SPARE_BOW}
        world.bag.append(replace(new_item(100, SPARE_BOW, 1), refine=5))
        world.bag += [new_item(101 + i, SPARE_BOW, 1) for i in range(6)]
        world.pays[SPARE_BOW] = 500
        world.me = replace(world.me, weight=6_300)

    items = {"supplies": SUPPLIES, "equipment": "sell", "sell_whitelist": ["傑勒比結晶"]}
    town = await Town(found, profile=demo_profile(items, safety={"keep_going": True})).begin()
    await town.until(lambda: town.world.me.map != FIELD)
    await town.until(lambda: town.world.me.map == FIELD)
    assert [item.refine for item in town.world.bag if item.item_id == SPARE_BOW] == [5]
    # It was asked once, and what was sold was sold once.
    assert len(town.sent(ActionKind.STORAGE_PUT)) <= 2 and len(town.did(ActionKind.SHOP_SELL)) == 1


def test_the_gear_of_a_pet_is_not_for_sale() -> None:
    hat = replace(new_item(2, SPARE_BOW, 1), fits_in=0)
    assert "寵物" in (why(hat, equipment="sell") or "")


async def test_who_cannot_pay_the_way_home_sells_herbs_and_meat_too() -> None:
    def purse(world: TownWorld) -> None:
        at = next(i for i, item in enumerate(world.bag) if item.item_id == JELLOPY)
        world.bag[at] = replace(world.bag[at], category="healing")
        world.bag = [item for item in world.bag if item.item_id != WING]
        world.me = replace(world.me, zeny=60)
        # In the field nobody goes home for a wing alone.
        world.enter(TOWN, (155, 60), expected=True)

    supplies = {**SUPPLIES, "蝴蝶翅膀": {"min": 1, "buy_to": 3}}
    items = {"supplies": supplies, "default_excess": "store", "sell_whitelist": [], "equipment": "sell"}
    town = await Town(purse, profile=demo_profile(items)).begin()
    await town.until(lambda: len(town.did(ActionKind.SHOP_SELL)) > 0)
    assert town.world.has(JELLOPY) == town.world.has_stored(JELLOPY) == 0


async def test_who_starts_in_town_without_the_money_for_a_wing_sells_what_is_in_the_bag_first() -> None:
    """With 610 Zeny and a bag half full of things for sale it set out for the next country on foot."""

    def begin(world: TownWorld) -> None:
        world.enter(TOWN, (155, 60), expected=True)
        world.bag = [item for item in world.bag if item.item_id not in (WING, JELLOPY)]
        world.bag += [replace(new_item(100 + i, SPARE_BOW, 1), fingerprint=f"bow-{i}") for i in range(8)]
        world.pays[SPARE_BOW] = 500
        world.me = replace(world.me, zeny=160)

    wing = {"蝴蝶翅膀": {"min": 1, "buy_to": 1}}
    items = {"supplies": wing, "sell_whitelist": ["傑勒比結晶"], "equipment": "sell"}
    town = await Town(begin, profile=demo_profile(items, safety={"keep_going": True, "on_death": "respawn"})).begin()
    await town.until(lambda: town.world.me.map == FIELD)
    assert town.world.has(SPARE_BOW) == 0 and len(town.did(ActionKind.SHOP_SELL)) == 1


@pytest.mark.parametrize(("zeny", "goes"), [(4_100, False), (40_000, True)])
def test_nobody_goes_to_the_shop_for_a_wing_that_they_would_not_buy(zeny: int, goes: bool) -> None:
    """One wing of three: a second one costs more than a quarter of the money, so the way would be for nothing."""

    def begin(world: TownWorld) -> None:
        world.enter(TOWN, (155, 60), expected=True)
        world.bag = [new_item(70, WING, 1)]
        world.me = replace(world.me, zeny=zeny)

    plan = demo_profile({"supplies": {"蝴蝶翅膀": {"min": 1, "buy_to": 3}}})
    frame = Town(begin, profile=plan).world.frame(1)
    assert buying.takes_any(Situation(PlanContext(frame, plan, (), Mode.ACTIVE), Memory(), (), None, True)) is goes


@pytest.mark.parametrize(("there", "goes"), [(0, True), (1, False)])
def test_the_wing_home_fits_into_a_bag_that_is_too_heavy_to_set_out(there: int, goes: bool) -> None:
    """Seen live: 121,000 Zeny, 59 percent, no wing, and home from Payon on foot, four minutes each time."""

    def begin(world: TownWorld) -> None:
        world.enter(TOWN, (155, 60), expected=True)
        world.bag = [new_item(70, WING, there)] if there else []
        world.me = replace(world.me, zeny=121_000, weight=590, max_weight=1_000)

    plan = demo_profile({"supplies": {"蝴蝶翅膀": {"min": 1, "buy_to": 5}}})
    frame = Town(begin, profile=plan).world.frame(1)
    s = Situation(PlanContext(frame, plan, (), Mode.ACTIVE), Memory(), (), None, True)
    s.memory.town.weights[WING] = 50
    assert buying.takes_any(s) is goes


@pytest.mark.parametrize(("there", "bought"), [(0, 1), (1, 0)])
def test_the_wing_home_is_bought_though_the_bag_has_no_room_for_a_share_of_all(there: int, bought: int) -> None:
    """Seen live: 272,000 Zeny, "蝴蝶翅膀受負重上限限制，只買 0 個", and no way back from the camp of the expedition."""

    def begin(world: TownWorld) -> None:
        world.enter(TOWN, (155, 60), expected=True)
        world.bag = [new_item(70, WING, there)] if there else []
        world.me = replace(world.me, zeny=272_000, weight=1_700, max_weight=3_000)

    plan = demo_profile({"supplies": {"蝴蝶翅膀": {"min": 0, "buy_to": 5}, "傑勒比結晶": {"min": 0, "buy_to": 900}}})
    frame = Town(begin, profile=plan).world.frame(1)
    s = Situation(PlanContext(frame, plan, (), Mode.ACTIVE), Memory(), (), None, True)
    s.memory.town.weights.update({WING: 5, JELLOPY: 5})
    out, _ = buying.purchases(s, (ShopRow(WING, 1_000),))
    assert sum(p.amount for p in out if p.item_id == WING) == bought


@pytest.mark.parametrize(("zeny", "wings", "goes"), [(343, 0, False), (343, 1, True), (1_500, 0, True)])
def test_what_is_only_good_to_have_waits_for_the_wing(zeny: int, wings: int, goes: bool) -> None:
    """Seen live: at Job 10 a swordman gave 320 of his 343 Zeny for eight green potions, and walked home for it."""

    def begin(world: TownWorld) -> None:
        world.enter(TOWN, (155, 60), expected=True)
        world.bag = [new_item(70, WING, 1)] if wings else []
        world.me = replace(world.me, zeny=zeny)

    supplies = {"蝴蝶翅膀": {"min": 0, "buy_to": 1}, "傑勒比結晶": {"min": 0, "buy_to": 10}}
    plan = demo_profile({"supplies": supplies}, town_service={"goods": {}, "min_zeny_reserve": 0})
    frame = Town(begin, profile=plan).world.frame(1)
    s = Situation(PlanContext(frame, plan, (), Mode.ACTIVE), Memory(), (), None, True)
    assert (JELLOPY in [item_id for item_id, *_ in goods.to_buy(s)]) is goes


@pytest.mark.parametrize(
    ("file", "shoots", "wanted"),
    [
        ("presets/control/items.yaml", False, False),
        ("presets/control/items.yaml", True, True),
        ("設定.yaml", False, True),
    ],
)
def test_arrows_of_the_presets_are_only_for_who_shoots(file: str, shoots: bool, wanted: bool) -> None:
    """A novice on the way to the taekwon master gave 1,500 of its 3,644 Zeny for arrows."""
    asked = _Asked({"supplies": {"箭矢": {"min": 200, "keep": 1500, "buy_to": 1500}}})
    asked.config = asked.config.model_copy(
        update={"combat": asked.config.combat.model_copy(update={"auto_ammo": ["箭矢"] if shoots else []})}
    )
    asked.profile = replace(asked.profile, sources={"items.supplies.箭矢": SourceRef(file, 1)})
    asked.label = lambda _, ref: str(ref)  # type: ignore[attr-defined]
    asked.memory, asked.no_bow = Memory(), False  # type: ignore[attr-defined]
    assert bool(list(goods.written(asked))) is wanted  # type: ignore[arg-type]


@pytest.mark.parametrize(("job", "bow", "wanted"), [(4001, False, False), (4001, True, True), (11, False, True)])
def test_a_novice_without_a_bow_buys_no_arrows(job: int, bow: bool, wanted: bool) -> None:
    """Seen live: a high novice on the way to the swordmen paid 1,500 of 6,639 Zeny, for no route was chosen yet."""
    asked = _Asked({"supplies": {"箭矢": {"min": 200, "keep": 1500, "buy_to": 1500}}})
    asked.me, asked.memory, asked.no_bow = SelfState(job_id=job, base_level=10), Memory(), False  # type: ignore[attr-defined]
    asked.frame.bag = asked.frame.bag if bow else []
    asked.profile = replace(asked.profile, sources={"items.supplies.箭矢": SourceRef("presets/control/items.yaml", 1)})
    asked.label = lambda _, ref: str(ref)  # type: ignore[attr-defined]
    assert bool(list(goods.written(asked))) is wanted  # type: ignore[arg-type]


@pytest.mark.parametrize("item_id", [998, 999, 1002, 1003])
def test_ores_are_kept(item_id: int) -> None:
    assert item_id in goods.PRECIOUS


@pytest.mark.parametrize(("pieces", "home"), [(20, False), (90, True)])
async def test_home_as_soon_as_the_loot_pays_for_something_to_throw(
    monkeypatch: pytest.MonkeyPatch, pieces: int, home: bool
) -> None:
    monkeypatch.setattr(Situation, "nothing_to_throw", True)
    monkeypatch.setattr(goods, "PAYS", {JELLOPY: 100})

    def begin(world: TownWorld) -> None:
        world.bag = [
            replace(new_item(1, JELLOPY, pieces), category="material"),
            new_item(2, ARROW, 100),
            new_item(70, WING, 3),
        ]

    items = {"supplies": {"蝴蝶翅膀": {"min": 1, "buy_to": 3}}, "sell_others_below_zeny": 30_000}
    town = await Town(begin, profile=demo_profile(items)).begin()
    for _ in range(20):
        assert await town.controller.step()
    assert (town.controller._planner._memory.town.trip is not None) is home  # type: ignore[attr-defined]


async def test_other_settings_are_no_reason_to_go_back_to_a_shop_we_could_not_pay() -> None:
    """Seen live: at the dealer in arrows the next ground was chosen, which takes other arrows. The archer walked half a
    minute back to the shop that it had just left, bought nothing there, and came again."""
    shop, dealer = f"{INDOORS} 126 76", f"{INDOORS} 118 70"

    def two(world: TownWorld) -> None:
        world.prices |= {602: 90_000, ARROW: 1}
        next(npc for npc in world.npcs if npc.shop).sells = frozenset({WHITE_POTION, 602})
        world.npcs.append(Npc(990, "箭矢商人", INDOORS, (118, 70), shop=True, sells=frozenset({ARROW})))
        world.bag = [item for item in world.bag if item.item_id not in (ARROW, 602)]
        world.me = replace(world.me, weight=6_100)

    wing = {"蝴蝶翅膀": {"min": 0, "keep": 1, "buy_to": 1}}
    items = {"supplies": {**SUPPLIES, **wing, "箭矢": {"min": 50, "buy_to": 200}}, "sell_whitelist": ["傑勒比結晶"]}
    service = {"more_shops": [dealer], "goods": {shop: {WHITE_POTION: 1, 602: 1}, dealer: {ARROW: 1}}}
    town = await Town(two, profile=demo_profile(items, town_service=service)).begin()
    memory = town.controller._planner._memory  # type: ignore[attr-defined]
    await town.until(lambda: memory.town.trip is not None and shop in memory.town.trip.passed)
    assert memory.town.trip.passed[shop] == {602, ARROW}
    memory.town.reset("settings", errands.LASTING)
    frame, profile = town.world.frame(1), town.controller._profile
    s = Situation(PlanContext(frame, profile, (), Mode.ACTIVE), memory, (), None, True)
    assert not buying.sold_at(s, shop) and buying.sold_at(s, dealer)
    memory.town.trip = None
    assert buying.sold_at(s, shop), "on the next trip there may be the money for it"
