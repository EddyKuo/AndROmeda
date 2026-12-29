"""Whole trips through the controller: out of the field, round the NPCs, and back. And all that can go wrong."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

import pytest
from town_fakes import Town

from ro_agent.behavior.memory import Mend
from ro_agent.behavior.planner import RulePlanner
from ro_agent.behavior.town import trip as trip_steps
from ro_agent.behavior.town.state import Trip
from ro_agent.engine.types import ActionKind, BagItem, Mode, Quest, RunState, SkillState, SkillTarget, TicketState
from ro_agent.sources.mock_town import (
    BOW,
    FIELD,
    INDOORS,
    JELLOPY,
    RED_POTION,
    SPARE,
    SPARE_BOW,
    TELEPORT,
    TOWN,
    WHITE_POTION,
    WING,
    Npc,
    Page,
    Script,
    TownWorld,
    demo_profile,
    kafra,
    new_item,
    renamed_kafra,
)

SUPPLIES = {"白色藥水": {"min": 5, "keep": 15, "buy_to": 20}}


def back_in_the_field(town: Town) -> Any:
    """Hunting again after having been away."""
    away = [False]

    def done() -> bool:
        away[0] = away[0] or town.world.me.map != FIELD
        return away[0] and town.world.me.map == FIELD and town.world._goal is None

    return done


async def test_a_whole_trip() -> None:
    town = await Town().begin()
    world = town.world
    await town.until(back_in_the_field(town))
    assert town.state is RunState.RUNNING, town.why
    # 5 in the storage, 3 of them taken for the 15 to keep; 5 bought for the 20 to have.
    assert (world.has(WHITE_POTION), world.has_stored(WHITE_POTION), world.has(JELLOPY)) == (20, 2, 0)
    sold = town.did(ActionKind.SHOP_SELL)[0]["items"][0]["amount"]
    assert world.me.zeny == 50_000 - 40 + sold * 3 - 5 * 1_200
    order = [kind for kind, _ in world.done if kind in (
        ActionKind.STORAGE_TAKE, ActionKind.STORAGE_CLOSE, ActionKind.SHOP_SELL, ActionKind.SHOP_BUY
    )]  # fmt: skip
    assert order == [
        ActionKind.STORAGE_TAKE, ActionKind.STORAGE_CLOSE, ActionKind.SHOP_SELL, ActionKind.SHOP_BUY
    ]  # fmt: skip
    assert town.controller.view().stats.deaths == 0
    killed = len(town.sent(ActionKind.ATTACK))
    await town.until(lambda: len(town.sent(ActionKind.ATTACK)) > killed)
    assert town.state is RunState.RUNNING, town.why


async def test_the_fight_is_finished_first() -> None:
    def full(world: TownWorld) -> None:
        world.me = replace(world.me, weight=6_100)
        world.monsters[0].angry, world.monsters[0].cell = True, (161, 185)
        world.monsters[0].bitten_ms = 0

    town = await Town(full).begin()
    await town.until(lambda: bool(town.sent(ActionKind.NAVIGATE)))
    kinds = [intent.kind for _, intent in town.tape.sent]
    assert ActionKind.ATTACK in kinds and kinds.index(ActionKind.ATTACK) < kinds.index(ActionKind.NAVIGATE)
    assert len({intent.args["target"] for intent in town.sent(ActionKind.ATTACK)}) == 1


async def test_observing_sends_nothing() -> None:
    def full(world: TownWorld) -> None:
        world.me = replace(world.me, weight=6_500)

    town = Town(full)
    town.controller._mode = Mode.OBSERVE
    await town.begin()
    for _ in range(50):
        await town.controller.step()
    assert town.tape.sent == [] and town.last.intent is not None
    assert town.last.intent.kind is ActionKind.NAVIGATE


# --- the ways home -------------------------------------------------------------------------------


async def test_by_wing_or_by_skill() -> None:
    def wing(world: TownWorld) -> None:
        world.give(WING, 2)

    by_save = demo_profile(town_service={"save_map": TOWN})
    town = await Town(wing, profile=by_save).begin()
    await town.until(lambda: town.world.me.map == TOWN)
    assert town.world.has(WING) == 1 and not town.did(ActionKind.TELEPORT)
    assert town.tape.frames[-1].self.map == TOWN or not town.sent(ActionKind.NAVIGATE)

    def skill(world: TownWorld) -> None:
        wing(world)
        world.skills.append(SkillState(TELEPORT, 2, SkillTarget.SELF, "瞬間移動", 9))

    town = await Town(skill, profile=by_save).begin()
    await town.until(lambda: town.world.me.map == TOWN)
    assert town.world.has(WING) == 2 and town.did(ActionKind.TELEPORT) == [{"choice": "save"}]
    await town.until(back_in_the_field(town))
    assert town.state is RunState.RUNNING, town.why


async def test_home_by_wing_from_another_town_too() -> None:
    """Seen live: from Einbroch, where a quest had led, the merchant walked home with three wings and died twice."""

    def abroad(world: TownWorld) -> None:
        world.give(WING, 2)
        world.links["einbroch"] = {FIELD: (30, 30)}
        world.enter("einbroch", (64, 200), expected=True)
        world.me = replace(world.me, weight=6_500)

    town = await Town(abroad, profile=demo_profile(town_service={"save_map": TOWN})).begin()
    await town.until(lambda: town.world.me.map == TOWN)
    assert town.world.has(WING) == 1, town.why
    # Within the town nobody flies from the Kafra to the shop.
    await town.until(back_in_the_field(town))
    assert town.world.has(WING) == 1, town.why


@pytest.mark.parametrize("times", [2, 99])
async def test_a_wing_refused_for_a_moment_is_used_again(times: int, monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: right after a fly wing the server refused, and the archer walked out of the dungeon with 15 % HP."""
    town = Town(lambda world: world.give(WING, 2), profile=demo_profile(town_service={"save_map": TOWN}))
    left, why = [times], town.world._why_not_in_town

    def refuse(kind: ActionKind, args: dict[str, Any]) -> str | None:
        if kind is ActionKind.USE_ITEM and args["item_id"] == WING and left[0]:
            left[0] -= 1
            return "ServerRefused"
        return why(kind, args)

    monkeypatch.setattr(town.world, "_why_not_in_town", refuse)
    await town.begin()
    await town.until(lambda: town.world.me.map == TOWN)
    # Only when it never works does it walk, with both wings left.
    assert town.world.has(WING) == (2 if times == 99 else 1), town.why


@pytest.mark.parametrize("times", [2, 99])
async def test_a_wing_that_did_nothing_and_is_still_there_is_used_again(
    times: int, monkeypatch: pytest.MonkeyPatch
) -> None:
    """Seen live: the server took the order, a blow came, and the wizard walked off with three wings and died."""
    town = Town(lambda world: world.give(WING, 2), profile=demo_profile(town_service={"save_map": TOWN}))
    left, answer = [times], town.world._answer

    def idle(order: Any) -> None:
        if order.intent.kind is ActionKind.USE_ITEM and order.intent.args["item_id"] == WING and left[0]:
            left[0] -= 1
            town.world._set(order, TicketState.CONFIRMED)
        else:
            answer(order)

    monkeypatch.setattr(town.world, "_answer", idle)
    await town.begin()
    await town.until(lambda: town.world.me.map == TOWN)
    assert town.world.has(WING) == (2 if times == 99 else 1), town.why


async def test_who_sits_gets_up_before_the_wing() -> None:
    """Seen live: at rest for its SP a mage was refused six times and then walked home from Mjolnir on foot."""

    def rests(world: TownWorld) -> None:
        world.give(WING, 1)
        world.me = replace(world.me, sitting=True)

    town = await Town(rests, profile=demo_profile(town_service={"save_map": TOWN})).begin()
    await town.until(lambda: town.world.me.map == TOWN)
    assert town.world.has(WING) == 0 and not town.did(ActionKind.NAVIGATE), town.why


async def test_starting_in_town() -> None:
    def there(world: TownWorld) -> None:
        world.enter(TOWN, (150, 100), expected=True)

    town = await Town(there).begin()
    await town.until(lambda: town.world.me.map == FIELD)
    assert town.state is RunState.RUNNING and not town.did(ActionKind.DIALOG_TALK)


async def test_the_free_warper_is_a_way_to_town_too() -> None:
    """The archer landed in Izlude, next to the warper, and walked all the way to Payon."""
    away = "moc_ruins"

    def build(world: TownWorld) -> None:
        world.npcs.append(Npc((8, 8), "卡普拉 職員", away, (81, 99), kafra))
        world.links[away] = {}

    service = {"storage_npc": f"{away} 81 99", "shop_npc": "", "repair_npc": "", "save_map": away}
    town = await Town(build, profile=demo_profile(server_features={"tw_warper": True}, town_service=service)).begin()
    await town.until(lambda: bool(town.did(ActionKind.STORAGE_PUT)))
    assert town.world.me.map == away, town.why


async def test_the_free_warper_leads_to_a_shop_inside_that_town() -> None:
    """His menu has Payon, not the house of its dealer: beside him the mage set out for it on foot."""
    away, house = "moc_ruins", "moc_in"

    def build(world: TownWorld) -> None:
        world.npcs.append(Npc((8, 8), "道具商人", house, (30, 30), shop=True))
        world.links |= {away: {house: (40, 40)}, house: {away: (85, 95)}}

    service = {"storage_npc": "", "shop_npc": f"{house} 30 30", "repair_npc": "", "save_map": away}
    town = await Town(build, profile=demo_profile(server_features={"tw_warper": True}, town_service=service)).begin()
    await town.until(lambda: bool(town.did(ActionKind.SHOP_SELL)))
    assert town.world.me.map == house, town.why


async def test_the_free_warper() -> None:
    def there(world: TownWorld) -> None:
        world.enter(TOWN, (150, 100), expected=True)
        # On foot there is no way.
        world.links[FIELD].pop(SPARE)

    settings = demo_profile(server_features={"tw_warper": True}, lock_map={"map": SPARE, "waypoints": [[210, 205]]})
    town = await Town(there, profile=settings).begin()
    await town.until(lambda: town.world.me.map == SPARE)
    await town.until(lambda: bool(town.sent(ActionKind.ATTACK)))
    assert town.state is RunState.RUNNING, town.why
    texts = [args["text"] for args in town.did(ActionKind.DIALOG_CHOOSE)]
    assert texts == ["野外", "盧恩 米德加茲王國 首都普隆德拉地區", "普隆德拉原野（prt_fild05）"]


@pytest.mark.parametrize("wings", [0, 1])
async def test_a_long_walk_to_the_ground_is_cut_short_by_a_wing(wings: int) -> None:
    """Seen live: seven minutes on foot from Payon's forest, with three wings in the bag and the warper at home."""
    away = "moc_ruins"

    def there(world: TownWorld) -> None:
        world.enter(away, (20, 20), expected=True)
        world.me = replace(world.me, weight=1_000)
        world.links[away] = {SPARE: (200, 200)}
        if wings:
            world.give(602, wings)

    settings = demo_profile(
        server_features={"tw_warper": True},
        lock_map={"map": SPARE, "waypoints": [[210, 205]]},
        town_service={"storage_npc": "", "shop_npc": "", "repair_npc": "", "save_map": TOWN, "wing_if_walk_sec": 0.5},
    )
    town = await Town(there, profile=settings).begin()
    await town.until(lambda: town.world.me.map == SPARE)
    assert town.state is RunState.RUNNING, town.why
    # Without a wing it goes on as it was.
    assert bool(town.did(ActionKind.DIALOG_CHOOSE)) is bool(wings)
    assert not any(item.item_id == 602 for item in town.world.bag)


async def test_from_the_house_of_the_falconer_the_wing_is_taken_at_once() -> None:
    """Seen live: a minute on foot out of Hugel before it."""

    def there(world: TownWorld) -> None:
        world.enter("moc_ruins", (20, 20), expected=True)
        world.links["moc_ruins"] = {SPARE: (200, 200)}
        world.give(602, 1)

    settings = demo_profile(
        server_features={"tw_warper": True},
        lock_map={"map": SPARE, "waypoints": [[210, 205]]},
        town_service={"storage_npc": "", "shop_npc": "", "repair_npc": "", "save_map": TOWN},
    )
    town = await Town(there, profile=settings).begin()
    planner = town.controller._planner
    assert isinstance(planner, RulePlanner)
    planner._memory.town.trip = Trip("refit", "復活後重新整備", 0, leaving=False, done={"steed"})
    await town.until(lambda: bool(town.sent(ActionKind.USE_ITEM) or town.sent(ActionKind.NAVIGATE)))
    assert not town.sent(ActionKind.NAVIGATE)


async def test_a_kafra_behind_a_counter() -> None:
    """The client walks up to the counter, which is as near as one gets."""

    def behind(world: TownWorld) -> None:
        world.me = replace(world.me, weight=6_500)
        world.npcs = [replace(npc, counter=8) if npc.talk is kafra else npc for npc in world.npcs]

    town = await Town(behind).begin()
    await town.until(lambda: bool(town.did(ActionKind.STORAGE_TAKE)))
    assert town.state is RunState.RUNNING, town.why


async def test_no_way_there() -> None:
    def cut_off(world: TownWorld) -> None:
        world.me = replace(world.me, weight=6_500)
        world.links = {}

    town = await Town(cut_off).begin()
    await town.until(lambda: False)
    assert town.state is RunState.PAUSED and town.last.halt == "no_route"
    assert "先自己走到附近" in town.last.reason
    assert len(town.sent(ActionKind.NAVIGATE)) == 3


# --- the unexpected ------------------------------------------------------------------------------


async def test_being_warped_away_pauses() -> None:
    town = await Town().begin()
    for _ in range(5):
        await town.controller.step()
    town.world.enter(SPARE, (100, 100), expected=False)
    await town.until(lambda: False)
    assert (town.state, town.last.halt) == (RunState.PAUSED, "map_changed")


async def test_a_dialog_nobody_asked_for_pauses() -> None:
    town = await Town().begin()
    for _ in range(5):
        await town.controller.step()
    town.world.talk_to(town.world.npcs[0])
    await town.until(lambda: False)
    assert (town.state, town.last.halt) == (RunState.PAUSED, "unknown_dialog")


async def test_another_menu_is_not_answered() -> None:
    def updated(world: TownWorld) -> None:
        world.npcs[0].talk = renamed_kafra

    town = await Town(updated).begin()
    await town.until(lambda: False)
    assert (town.state, town.last.halt) == (RunState.PAUSED, "unknown_dialog")
    assert "使用公會倉庫" in town.last.reason
    assert not town.sent(ActionKind.DIALOG_CHOOSE) and town.world.me.zeny == 50_000


async def test_never_the_guild_storage() -> None:
    def guild(world: TownWorld) -> None:
        world.storage_kind = "guild"

    town = await Town(guild).begin()
    await town.until(lambda: False)
    assert (town.state, town.last.halt) == (RunState.PAUSED, "wrong_storage")
    assert not town.sent(ActionKind.STORAGE_PUT) and not town.sent(ActionKind.STORAGE_TAKE)


async def test_an_npc_that_is_not_there() -> None:
    def empty(world: TownWorld) -> None:
        world.npcs = []

    town = await Town(empty).begin()
    await town.until(lambda: False)
    assert (town.state, town.last.halt) == (RunState.PAUSED, "npc_missing")


async def test_taking_over_and_going_on() -> None:
    town = await Town().begin()
    await town.until(lambda: bool(town.did(ActionKind.STORAGE_TAKE)))
    town.world.take_over("move", (0, 1))
    await town.until(lambda: False)
    assert town.state is RunState.PAUSED
    town.go_on()
    await town.controller.step()
    await town.until(back_in_the_field(town))
    assert town.state is RunState.RUNNING, town.why
    assert len(town.did(ActionKind.STORAGE_TAKE)) == len(town.did(ActionKind.SHOP_BUY)) == 1


# --- money and room ------------------------------------------------------------------------------


async def test_too_little_zeny() -> None:
    def poor(world: TownWorld) -> None:
        world.me = replace(world.me, zeny=3_000)
        world.stored = []
        world._take(WHITE_POTION, 11)

    town = await Town(poor, profile=demo_profile({"supplies": SUPPLIES})).begin()
    await town.until(lambda: False)
    # 3000 less the fee and the 1000 to keep buys one, which is not enough to go on.
    assert (town.state, town.last.halt) == (RunState.PAUSED, "no_supply")
    assert "只買得起 1 個" in town.last.reason
    assert town.world.me.zeny == 3_000 - 40 - 1_200 and town.world.has(WHITE_POTION) == 2


async def test_no_zeny_for_the_storage() -> None:
    def broke(world: TownWorld) -> None:
        world.me = replace(world.me, zeny=10)
        world._remove(world.bag, next(i.index for i in world.bag if i.item_id == JELLOPY), 10_000)

    town = await Town(broke).begin()
    await town.until(lambda: False)
    assert (town.state, town.last.halt) == (RunState.PAUSED, "storage_refused")
    assert "錢不夠" in town.last.reason


async def test_the_limits_of_the_game() -> None:
    """The planner does not know them: it is told no, asks for less, stops and says which one it was."""

    def limited(world: TownWorld) -> None:
        world.max_per_purchase = 1_000
        world._take(WHITE_POTION, 11)
        world.stored = []

    town = await Town(limited).begin()
    await town.until(lambda: False)
    assert (town.state, town.last.halt) == (RunState.PAUSED, "no_supply")
    asked = [intent.args["items"][0]["amount"] for intent in town.sent(ActionKind.SHOP_BUY)]
    # Down to a single one, and that is too dear.
    assert not town.did(ActionKind.SHOP_BUY) and asked == sorted(set(asked), reverse=True) and asked[-1] == 1
    assert "購買白色藥水被拒絕：超過「設定.yaml」的花費上限（spending）：每次最多花費" in town.why


async def test_a_part_that_is_not_enough_names_the_limit() -> None:
    def nearly(world: TownWorld) -> None:
        world.left_in_total = 2 * 1_200
        world._take(WHITE_POTION, 12)
        world.stored = []

    town = await Town(nearly).begin()
    await town.until(lambda: False)
    assert town.did(ActionKind.SHOP_BUY)
    assert "整補後仍不能出發" in town.last.reason and "設定.yaml 的花費上限不夠，白色藥水沒有買齊" in town.last.reason


async def test_what_is_only_taken_along_is_no_reason() -> None:
    """Silver arrows of the common settings: min 0, never bought. Their shop is another one."""

    def poor(world: TownWorld) -> None:
        world.max_per_purchase = 1
        world._take(WHITE_POTION, 11)
        world.stored = []

    supplies = {**SUPPLIES, "銀箭矢": {"min": 0, "keep": 100, "buy_to": 0}}
    town = await Town(poor, profile=demo_profile({"supplies": supplies})).begin()
    await town.until(lambda: False)
    assert "倉庫沒有白色藥水" in town.last.reason and "銀箭矢" not in town.last.reason
    assert town.last.reason.index("被拒絕") < town.last.reason.index("倉庫沒有")


async def test_buys_less_when_the_limit_in_total_is_nearly_used_up() -> None:
    def nearly(world: TownWorld) -> None:
        world.left_in_total = 8 * 1_200
        world._take(WHITE_POTION, 11)
        world.stored = []

    town = await Town(nearly).begin()
    await town.until(back_in_the_field(town))
    assert town.state is RunState.RUNNING, town.why
    [bought] = town.did(ActionKind.SHOP_BUY)
    assert 0 < bought["items"][0]["amount"] <= 8
    refused = len(town.sent(ActionKind.SHOP_BUY)) - 1
    assert 1 <= refused <= 5


async def test_the_limit_of_the_goal() -> None:
    settings = demo_profile(goal={"max_zeny_spent": 3_000})
    town = await Town(profile=settings).begin()
    await town.until(back_in_the_field(town))
    # 40 for the storage: 2960 left for two at 1200.
    assert town.did(ActionKind.SHOP_BUY)[0]["items"] == [{"item_id": WHITE_POTION, "amount": 2, "unit_price": 1_200}]


async def test_a_full_storage() -> None:
    def full(world: TownWorld) -> None:
        world.storage_max = 1

    town = await Town(full, profile=demo_profile({"supplies": SUPPLIES})).begin()
    await town.until(lambda: False)
    assert (town.state, town.last.halt) == (RunState.PAUSED, "overweight")
    assert "倉庫滿了（1/1）" in town.last.reason and not town.sent(ActionKind.STORAGE_PUT)
    assert town.world.has(JELLOPY) > 0


async def test_storing_what_is_not_for_sale() -> None:
    town = await Town(profile=demo_profile({"supplies": SUPPLIES})).begin()
    await town.until(back_in_the_field(town))
    assert town.state is RunState.RUNNING, town.why
    assert town.world.has(JELLOPY) == 0 and town.world.has_stored(JELLOPY) > 278
    assert not town.did(ActionKind.SHOP_SELL)


async def test_never_buys_more_than_can_be_carried() -> None:
    settings = demo_profile(
        {"supplies": {"白色藥水": {"min": 5, "keep": 10, "buy_to": 90}}, "sell_whitelist": ["傑勒比結晶"]}
    )

    def rich(world: TownWorld) -> None:
        world.me = replace(world.me, zeny=1_000_000)

    town = await Town(rich, profile=settings).begin()
    await town.until(back_in_the_field(town))
    # Home at 75 %: 15 % are left for loot.
    limit = 8_000 * 60 // 100
    assert town.state is RunState.RUNNING, town.why
    assert limit - 150 < (town.world.me.weight or 0) <= limit


@pytest.mark.parametrize(("price", "bought"), [(1_300, 0), (1_100, 5)])
async def test_the_price_changes_before_the_purchase(price: int, bought: int) -> None:
    def change(world: TownWorld) -> None:
        world.prices[WHITE_POTION] = price
        world.revision += 1

    town = Town()
    town.world.on_order[ActionKind.SHOP_BUY] = change
    await town.begin()
    await town.until(back_in_the_field(town))
    assert town.state is RunState.RUNNING, town.why
    assert town.world.has(WHITE_POTION) == 15 + bought
    assert sum(row["amount"] for args in town.did(ActionKind.SHOP_BUY) for row in args["items"]) == bought


async def test_the_highest_price() -> None:
    limited = {"supplies": {"白色藥水": {**SUPPLIES["白色藥水"], "max_price": 1_000}}, "sell_whitelist": ["傑勒比結晶"]}
    town = await Town(profile=demo_profile(limited)).begin()
    await town.until(back_in_the_field(town))
    assert not town.sent(ActionKind.SHOP_BUY)


# --- lost connections ----------------------------------------------------------------------------


async def paused_by_a_break(kind: ActionKind, when: str) -> Town:
    town = Town()
    town.world.breaks_at = (kind, when)
    await town.begin()
    await town.until(lambda: False)
    assert town.state is RunState.PAUSED
    town.world.reconnect()
    await town.controller.step()
    town.go_on()
    await town.controller.step()
    return town


async def test_the_purchase_went_through_before_the_break() -> None:
    town = await paused_by_a_break(ActionKind.SHOP_BUY, "after")
    await town.until(back_in_the_field(town))
    assert town.state is RunState.RUNNING, town.why
    assert len(town.sent(ActionKind.SHOP_BUY)) == 1 and town.world.has(WHITE_POTION) == 20


async def test_the_purchase_did_not_go_through() -> None:
    town = await paused_by_a_break(ActionKind.SHOP_BUY, "before")
    for _ in range(3):
        await town.until(lambda: False)
        assert (town.state, town.last.halt) == (RunState.PAUSED, "unknown_result")
        town.go_on()
        await town.controller.step()
    # Not even stopping and starting anew opens the way to a second purchase.
    assert len(town.sent(ActionKind.SHOP_BUY)) == 1 and town.world.has(WHITE_POTION) == 15
    town.world.reconcile(ActionKind.SHOP_BUY, TicketState.REJECTED)
    await town.controller.step()
    town.go_on()
    await town.controller.step()
    await town.until(back_in_the_field(town))
    assert town.state is RunState.RUNNING, town.why
    assert len(town.sent(ActionKind.SHOP_BUY)) == 2 and town.world.has(WHITE_POTION) == 20


@pytest.mark.parametrize("when", ["before", "after"])
@pytest.mark.parametrize("kind", [ActionKind.NAVIGATE, ActionKind.DIALOG_NEXT, ActionKind.DIALOG_CHOOSE])
async def test_a_break_on_the_way_or_in_a_talk(kind: ActionKind, when: str) -> None:
    town = await paused_by_a_break(kind, when)
    await town.until(back_in_the_field(town))
    assert town.state is RunState.RUNNING and town.world.has(WHITE_POTION) == 20


TALKS = [ActionKind.DIALOG_TALK, ActionKind.DIALOG_NEXT, ActionKind.DIALOG_CHOOSE, ActionKind.DIALOG_CLOSE]


@pytest.mark.parametrize("keep_going", [False, True])
@pytest.mark.parametrize("when", ["before", "after"])
@pytest.mark.parametrize("kind", TALKS)
async def test_an_answer_that_nobody_heard_of_does_not_end_the_run(
    kind: ActionKind, when: str, keep_going: bool
) -> None:
    """The page shows whether it went on. When it did not, the client has not given the answer at all."""
    town = Town(profile=demo_profile(safety={"keep_going": keep_going}))
    town.world.loses = [(kind, when)]
    await town.begin()
    await town.until(back_in_the_field(town))
    assert town.state is RunState.RUNNING, town.why
    assert not town.world.loses and town.world.has(WHITE_POTION) == 20
    # Given twice only where it had not been given.
    whole = await Town().begin()
    await whole.until(back_in_the_field(whole))
    assert len(town.sent(kind)) == len(whole.sent(kind)) + (when == "before")
    assert town.world.me.zeny == whole.world.me.zeny


async def test_a_page_that_never_goes_on_ends_with_the_player() -> None:
    town = Town()
    town.world.loses = [(ActionKind.DIALOG_CHOOSE, "before")] * 9
    await town.begin()
    await town.until(lambda: False)
    assert (town.state, town.last.halt) == (RunState.PAUSED, "unknown_result")
    assert len(town.sent(ActionKind.DIALOG_CHOOSE)) == 3


async def test_a_sale_that_never_reached_the_shop_is_made_again() -> None:
    """It says nothing about the thing: the shop has not refused it."""
    town = await paused_by_a_break(ActionKind.SHOP_SELL, "before")
    town.world.reconcile(ActionKind.SHOP_SELL, TicketState.REJECTED, "NoEffect")
    await town.controller.step()
    town.go_on()
    await town.until(back_in_the_field(town))
    assert town.state is RunState.RUNNING, town.why
    assert len(town.did(ActionKind.SHOP_SELL)) == 1 and town.world.has(JELLOPY) == 0


async def test_a_break_while_selling() -> None:
    town = await paused_by_a_break(ActionKind.SHOP_SELL, "after")
    await town.until(lambda: False)
    # It is plain to see that they are gone, but the next trade waits until the client has settled this one.
    assert (town.state, town.last.halt) == (RunState.PAUSED, "unknown_result")
    town.world.reconcile(ActionKind.SHOP_SELL, TicketState.CONFIRMED)
    await town.controller.step()
    town.go_on()
    await town.controller.step()
    await town.until(back_in_the_field(town))
    assert town.state is RunState.RUNNING, town.why
    assert len(town.sent(ActionKind.SHOP_SELL)) == 1 and town.world.has(JELLOPY) == 0


# --- repair --------------------------------------------------------------------------------------


async def test_a_broken_weapon() -> None:
    town = await Town().begin()
    for _ in range(3):
        await town.controller.step()
    town.world.break_weapon()
    await town.until(lambda: town.world.me.map == INDOORS)
    await town.until(back_in_the_field(town))
    assert town.state is RunState.RUNNING, town.why
    bow = next(item for item in town.world.bag if item.item_id == BOW)
    assert bow.equipped and bow.damaged is False and town.world.me.weapon_broken is False
    assert [args["max_total"] for args in town.did(ActionKind.REPAIR)] == [5_000]


@pytest.mark.parametrize("zeny", [30_000, 5_500])
async def test_broken_armour_is_repaired_too(zeny: int) -> None:
    """Seen live: the shirt broke, and the agent hunted on without it until something else called it to town."""

    def dressed(world: TownWorld) -> None:
        world._take(JELLOPY, 279)
        world.me = replace(world.me, zeny=zeny)
        shirt = BagItem(50, 2301, 1, "2301-0", "棉襯衫", "equipment", equipped=True, fits_in=16, damaged=False)
        world.bag.append(shirt)

    town = await Town(dressed).begin()
    for _ in range(3):
        await town.controller.step()
    # Off first, then marked as broken.
    town.world.bag = [replace(i, equipped=False) if i.item_id == 2301 else i for i in town.world.bag]
    await town.controller.step()
    town.world.bag = [replace(i, damaged=True) if i.item_id == 2301 else i for i in town.world.bag]
    if zeny < 6_000:
        await town.until(lambda: False)
        assert (town.state, town.last.halt) == (RunState.PAUSED, "armour_broken")
        assert "防具還是壞的" in town.last.reason and "修理要 5,000 Zeny" in town.last.reason
        return
    await town.until(lambda: bool(town.did(ActionKind.EQUIP)))
    await town.until(back_in_the_field(town))
    shirt = next(i for i in town.world.bag if i.item_id == 2301)
    assert shirt.equipped and not shirt.damaged and len(town.did(ActionKind.REPAIR)) == 1


async def test_broken_gear_of_before_a_restart_is_not_put_away() -> None:
    """Seen live: the agent did not know any more that the shirt had been worn, and stored it."""

    def armed(world: TownWorld) -> None:
        world.bag += [new_item(50, SPARE_BOW, 1, damaged=True), new_item(51, SPARE_BOW, 1, damaged=False)]
        world.me = replace(world.me, zeny=3_000)  # too little to repair it

    town = await Town(armed).begin()
    await town.until(back_in_the_field(town))
    assert [item.damaged for item in town.world.bag if item.item_id == SPARE_BOW] == [True], town.why
    assert town.world.has_stored(SPARE_BOW) == 1


async def test_a_shirt_broken_before_a_restart_is_worn_again() -> None:
    """Seen live: it was repaired, put into the storage, and the character hunted on without it."""

    def undressed(world: TownWorld) -> None:
        shirt = BagItem(50, 2301, 1, "2301-0", "棉襯衫", "equipment", fits_in=16, damaged=True)
        world.bag.append(shirt)

    town = await Town(undressed).begin()
    await town.until(back_in_the_field(town))
    shirt = next(i for i in town.world.bag if i.item_id == 2301)
    assert shirt.equipped and not shirt.damaged and len(town.did(ActionKind.REPAIR)) == 1
    # At once: after another restart nothing tells any more that the whole shirt was worn.
    done = [kind for kind, _ in town.world.done]
    assert done[done.index(ActionKind.REPAIR) + 1] is ActionKind.EQUIP


async def test_a_repair_that_costs_too_much() -> None:
    def poor(world: TownWorld) -> None:
        world.me = replace(world.me, zeny=5_500)
        world._take(JELLOPY, 279)

    town = await Town(poor).begin()
    for _ in range(3):
        await town.controller.step()
    town.world.break_weapon()
    await town.until(lambda: False)
    assert (town.state, town.last.halt) == (RunState.PAUSED, "weapon_broken")
    assert "修理要 5,000 Zeny" in town.last.reason and not town.sent(ActionKind.REPAIR)


@pytest.mark.parametrize("when", ["before", "after"])
async def test_a_break_while_repairing(when: str) -> None:
    """Seen live: after an order that never reached the server twice the price was allowed, more than the player's limit
    for one payment, so nothing was repaired any more."""

    def limited(world: TownWorld) -> None:
        world.max_per_purchase = 5_000

    town = await Town(limited).begin()
    for _ in range(3):
        await town.controller.step()
    town.world.breaks_at = (ActionKind.REPAIR, when)
    town.world.break_weapon()
    await town.until(lambda: False)
    assert town.state is RunState.PAUSED
    town.world.reconnect()
    arrived = when == "after"
    town.world.reconcile(
        ActionKind.REPAIR,
        TicketState.CONFIRMED if arrived else TicketState.REJECTED,
        "Reconciled" if arrived else "NoEffect",
    )
    await town.controller.step()
    town.go_on()
    await town.until(back_in_the_field(town))
    assert town.state is RunState.RUNNING, town.why
    assert len(town.did(ActionKind.REPAIR)) == 1 and town.world.me.weapon_broken is False
    assert {order.args["max_total"] for order in town.sent(ActionKind.REPAIR)} == {5_000}


@pytest.mark.parametrize("spare_index", [1, 90])
async def test_the_spare_broke_too(spare_index: int) -> None:
    """Seen live. The usual weapon goes back on, and the spare one stays at hand."""

    def both_broken(world: TownWorld) -> None:
        world.break_weapon()
        world.bag = [replace(i, fits_in=2) if i.item_id == BOW else i for i in world.bag if i.index != spare_index]
        world.bag.append(replace(new_item(spare_index, SPARE_BOW, 1, damaged=True), fits_in=2))

    rule = {"name": "備用弓", "when_weapon_broken": True, "right_hand": "組合弓"}
    town = await Town(both_broken, profile=demo_profile(equip_rules=[rule])).begin()
    await town.until(back_in_the_field(town))
    assert [i.item_id for i in town.world.bag if i.equipped and i.item_id in (BOW, SPARE_BOW)] == [BOW], town.why
    assert town.world.has(SPARE_BOW) == 1 and len(town.did(ActionKind.EQUIP)) == 1


async def test_two_broken_things_over_the_limit_for_one_payment() -> None:
    def two(world: TownWorld) -> None:
        world.max_per_purchase = 5_000
        world.bag.append(new_item(50, SPARE_BOW, 1, damaged=True))

    town = await Town(two).begin()
    for _ in range(3):
        await town.controller.step()
    town.world.break_weapon()
    await town.until(lambda: False)
    assert (town.state, town.last.halt) == (RunState.PAUSED, "weapon_broken")
    assert "修理 2 件要 10,000 Zeny" in town.last.reason and "每次最多花費" in town.last.reason
    assert not town.did(ActionKind.REPAIR) and sum(i.damaged is True for i in town.world.bag) == 2


@pytest.mark.parametrize(("fee", "asked"), [(6_000, [5_000, 6_000]), (20_000, [5_000, 10_000])])
async def test_a_dearer_repairman(fee: int, asked: list[int]) -> None:
    def dear(world: TownWorld) -> None:
        world.repair_fee = fee
        world.me = replace(world.me, zeny=60_000)

    town = await Town(dear).begin()
    for _ in range(3):
        await town.controller.step()
    town.world.break_weapon()
    await town.until(lambda: town.state is not RunState.RUNNING or bool(town.did(ActionKind.EQUIP)))
    assert [order.args["max_total"] for order in town.sent(ActionKind.REPAIR)][:2] == asked
    assert bool(town.did(ActionKind.REPAIR)) == (fee == 6_000)


# --- spare areas, breaks, goals, quests ------------------------------------------------------------


def nobody_here(world: TownWorld) -> None:
    world.monsters, world.monsters_of[FIELD] = [], []
    world._take(JELLOPY, 150)


async def test_a_spare_hunting_ground() -> None:
    settings = demo_profile(
        fallback_areas=[{"map": "nowhere", "search_timeout_sec": 3}, {"map": SPARE, "search_timeout_sec": 3,
                         "center": [200, 205], "min_stay_sec": 20}]
    )  # fmt: skip
    town = await Town(nobody_here, profile=settings).begin()
    await town.until(lambda: town.world.me.map == SPARE)
    await town.until(lambda: bool(town.sent(ActionKind.ATTACK)))
    assert town.state is RunState.RUNNING, town.why
    came = town.world.now_ms
    town.world.monsters_of[SPARE], town.world.respawn = [], False
    town.world._graves = []
    await town.until(lambda: town.world.me.map == FIELD)
    assert town.state is RunState.RUNNING and town.world.now_ms - came >= 15_000


async def test_a_spare_ground_without_a_place_is_left_out() -> None:
    town = await Town(
        nobody_here, profile=demo_profile(fallback_areas=[{"map": SPARE, "search_timeout_sec": 3}])
    ).begin()
    for _ in range(100):
        await town.controller.step()
    assert town.state is RunState.RUNNING, town.why
    assert town.world.me.map == FIELD and not town.sent(ActionKind.NAVIGATE)


@pytest.mark.parametrize("in_town", [True, False])
async def test_a_break(in_town: bool) -> None:
    minute = [22 * 60]
    settings = demo_profile(
        town_service={"enabled": in_town}, break_schedule=[{"start": "23:30", "end": "07:00"}]
    )  # fmt: skip
    town = await Town(nobody_here, profile=settings, local_minute=lambda: minute[0]).begin()
    for _ in range(20):
        await town.controller.step()
    assert town.world.me.sitting is False
    minute[0] = 23 * 60 + 30
    await town.until(lambda: town.world.me.sitting is True)
    assert (town.world.me.map != FIELD) is in_town
    for _ in range(100):
        await town.controller.step()
    assert town.world.me.sitting is True and "07:00" in town.last.reason
    minute[0] = 7 * 60
    await town.until(lambda: town.world.me.map == FIELD and town.world.me.sitting is False)
    assert town.state is RunState.RUNNING, town.why


async def test_a_goal_ends_in_town() -> None:
    settings = demo_profile(goal={"kill_counts": {"波利": 1}})
    town = await Town(profile=settings).begin()
    await town.until(lambda: False)
    assert town.state is RunState.READY and "擊殺 波利 1" in town.controller.view().state_reason
    assert town.world.me.map == INDOORS and town.world.has(JELLOPY) == 0


async def test_the_stock_is_stored_and_never_sold() -> None:
    """The settings sell it; the goal wants it. After the trip it is counted with what the storage has shown."""

    def found(world: TownWorld) -> None:
        world.stored.append(new_item(3, JELLOPY, 5))

    there = Town(found).world.has(JELLOPY)
    settings = demo_profile(goal={"stock": {"傑勒比結晶": there + 5}})
    town = await Town(found, profile=settings).begin()
    await town.until(lambda: False)
    assert town.state is RunState.READY and "持有 傑勒比結晶" in town.why
    assert town.world.has(JELLOPY) == 0 and town.world.has_stored(JELLOPY) >= there + 5
    assert not town.did(ActionKind.SHOP_SELL)


async def test_enough_money_ends_in_town_with_everything_seen_to() -> None:
    settings = demo_profile(goal={"zeny": 5_000})
    town = await Town(lambda world: setattr(world, "me", replace(world.me, zeny=6_000)), profile=settings).begin()
    await town.until(lambda: False)
    assert town.state is RunState.READY and "擁有" in town.why
    assert town.world.me.map == INDOORS and town.world.has(JELLOPY) == 0


async def test_a_goal_without_town_ends_at_once() -> None:
    settings = demo_profile(goal={"kill_counts": {"波利": 1}}, town_service={"enabled": False})
    town = await Town(profile=settings).begin()
    await town.until(lambda: False)
    assert town.state is RunState.READY and town.world.me.map == FIELD


QUEST = {"quest": 60_001, "auto_turn_in": True, "npc": f"{TOWN} 160 34"}


def finished_quest(world: TownWorld) -> None:
    world.quests = [Quest(60_001, "清除波利", True)]


async def test_handing_in_a_quest() -> None:
    settings = demo_profile(quest_goals=[{**QUEST, "options": ["回報任務"]}])
    town = await Town(finished_quest, profile=settings).begin()
    await town.until(back_in_the_field(town))
    assert town.state is RunState.RUNNING, town.why
    assert town.world.quests == []
    assert [args["text"] for args in town.did(ActionKind.DIALOG_CHOOSE)] == ["使用倉庫", "回報任務"]


async def test_a_quest_does_not_bring_a_service_that_is_off() -> None:
    goals = [{**QUEST, "options": ["回報任務"]}]
    town = await Town(finished_quest, profile=demo_profile(quest_goals=goals, town_service={"enabled": False})).begin()
    await town.until(lambda: town.world.quests == [])
    assert town.state is RunState.RUNNING, town.why
    assert [args["text"] for args in town.did(ActionKind.DIALOG_CHOOSE)] == ["回報任務"]
    assert not town.sent(ActionKind.SHOP_SELL) and not town.sent(ActionKind.SHOP_BUY)


async def test_a_quest_without_an_npc_is_the_players_at_once() -> None:
    town = await Town(finished_quest, profile=demo_profile(quest_goals=[{**QUEST, "npc": ""}])).begin()
    await town.until(lambda: False)
    assert (town.state, town.last.halt) == (RunState.PAUSED, "quest_complete")
    assert town.world.me.map == FIELD and not town.sent(ActionKind.NAVIGATE)


async def test_a_reward_to_choose_is_left_to_the_player() -> None:
    town = await Town(finished_quest, profile=demo_profile(quest_goals=[QUEST])).begin()
    await town.until(lambda: False)
    assert (town.state, town.last.halt) == (RunState.PAUSED, "unknown_dialog")
    assert "回報任務／離開" in town.last.reason
    assert all(intent.args["text"] == "使用倉庫" for intent in town.sent(ActionKind.DIALOG_CHOOSE))
    town.world._close_all()
    town.go_on()
    await town.controller.step()
    await town.until(back_in_the_field(town))
    talks = [i for i in town.sent(ActionKind.DIALOG_TALK) if i.args["target"] == "505:1"]
    assert town.state is RunState.RUNNING and len(talks) == 1


# --- the same again ------------------------------------------------------------------------------


async def test_the_same_seed_plays_the_same() -> None:
    async def play() -> Town:
        town = await Town().begin()
        await town.until(back_in_the_field(town))
        return town

    one, other = await play(), await play()
    assert one.tape.frames == other.tape.frames
    assert one.tape.decisions == other.tape.decisions
    assert one.tape.sent == other.tape.sent


def test_the_things_of_the_world() -> None:
    assert new_item(2, RED_POTION, 3).category == "healing"


async def test_up_again_after_a_death() -> None:
    """The fight branch brings the character back; from there on it is a trip like any other."""

    def fell(world: TownWorld) -> None:
        world.enter(TOWN, (156, 180), expected=True)

    town = Town(fell)
    planner = town.controller._planner
    assert isinstance(planner, RulePlanner)
    planner._memory.refit_since_ms = 0
    await town.begin()
    await town.until(back_in_the_field(town))
    assert town.state is RunState.RUNNING, town.why
    assert town.world.has(WHITE_POTION) == 20 and planner._memory.refit_since_ms is None


async def test_an_npc_that_says_no_is_not_asked_again() -> None:
    """Seen live: a novice below basic skill 6 is told so and gets the same menu back, for ever."""

    def refuses(world: TownWorld) -> Script:
        said = "[卡普拉職員]\n歡迎光臨。"
        yield Page("next", said)
        while True:
            yield Page("menu", said, ("儲存", "使用倉庫", "取消"))
            said += "\n[卡普拉職員]\n很抱歉，必須學會初學者的\n基本技能 6 級才能使用倉庫服務。"
            yield Page("next", said)

    def strict(world: TownWorld) -> None:
        world.npcs[0].talk = refuses

    town = await Town(strict).begin()
    await town.until(lambda: town.state is RunState.PAUSED)
    assert len(town.sent(ActionKind.DIALOG_CHOOSE)) == 1
    assert "不接受「使用倉庫」" in town.why
    # The talk is not left for the player to end.
    assert len(town.did(ActionKind.DIALOG_CLOSE)) == 1 and town.world._page is None
    assert "說「很抱歉，必須學會初學者的基本技能 6 級才能使用倉庫服務。」" in town.why


def test_the_message_of_a_trip_that_failed_is_short_and_begins_with_what_is_short() -> None:
    trip = Trip(code="no_supply", reason="補給不足", since_ms=0)
    trip.notes = [f"倉庫沒有{name}" for name in ("白色藥水", "藍色藥水", "空瓶", "箭矢", "銀箭矢")]
    said = trip_steps._notes(trip, "箭矢剩 0 個，低於 200")
    assert said == "（倉庫沒有箭矢；倉庫沒有銀箭矢；倉庫沒有白色藥水；另有 2 項）"
    assert trip_steps._notes(Trip(code="x", reason="y", since_ms=0)) == ""


async def test_a_bag_that_stays_full_ends_the_trips() -> None:
    def full(world: TownWorld) -> None:
        world.bag += [replace(new_item(100 + n, JELLOPY, 1), item_id=7_000 + n, bound=True) for n in range(94)]

    town = await Town(full).begin()
    await town.until(lambda: False)
    assert town.state is RunState.PAUSED and "背包只剩" in town.why


@pytest.mark.parametrize("sits", [False, True])
async def test_up_again_with_hardly_any_hp_buys_first_and_drinks_before_the_way_back(sits: bool) -> None:
    def fell(world: TownWorld) -> None:
        world.enter(TOWN, (156, 180), expected=True)
        world._take(WHITE_POTION, world.has(WHITE_POTION))
        world.me = replace(world.me, hp=5)

    # Sitting takes minutes.
    town = Town(fell, profile=demo_profile(sit_auto={"enabled": sits, "hp_enter": "45%", "hp_exit": "85%"}))
    planner = town.controller._planner
    assert isinstance(planner, RulePlanner)
    planner._memory.refit_since_ms, planner._memory.mend = 0, Mend()
    await town.begin()
    await town.until(lambda: town.world.me.map != TOWN)
    hp, top = town.world.me.hp, town.world.me.max_hp
    assert hp is not None and top is not None and hp > top // 4, town.why
    assert ActionKind.SET_SITTING not in [kind for kind, _ in town.world.done]
