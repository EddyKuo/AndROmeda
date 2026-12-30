"""The parts of a trip on their own: what to sell, store and buy, where things are, and when to leave."""

from __future__ import annotations

import re
from dataclasses import replace
from pathlib import Path
from typing import Any

import pytest
from engine_fakes import RED, WHITE, Plans, frame, item, me, monster, profile, skill, skipped, ticket

from ro_agent.behavior import escape, outfit
from ro_agent.behavior.job_quest import beset, progress
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.monsters import assess
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import (
    areas,
    barrow,
    buying,
    goods,
    ledger,
    rest,
    state,
    storing,
    talk,
    warper,
    why_go,
)
from ro_agent.behavior.town.places import Place, menu_entry, npc_at, parse_place
from ro_agent.behavior.town.warper_table import REGIONS
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import (
    ActionKind,
    BagItem,
    DialogState,
    Epochs,
    GameEvent,
    Intent,
    Mode,
    Quest,
    QuestObjective,
    ShopRow,
    ShopState,
    SkillState,
    SkillTarget,
    StorageState,
    TicketState,
    Unit,
    UnitKind,
)

JELLY = 909
TOWN = {
    "enabled": True,
    "return_weight_pct": 65,
    "resume_weight_pct": 55,
    "storage_npc": "prontera 151 29",
    "shop_npc": "prt_in 126 76",
    "repair_npc": "prt_in 63 54",
    "auto_storage": True,
    "auto_sell_whitelist": True,
    "auto_repair": True,
}
FIELD = {"map": "prt_fild08", "waypoints": [[110, 100], [110, 110]]}


def situation(settings: LoadedProfile, counters: dict[str, int] | None = None, **more: Any) -> Situation:
    context = PlanContext(frame(**more), settings, (), Mode.ACTIVE, 0, counters or {})
    memory = Memory()
    memory.observe(context)
    return Situation(context, memory, [], None, True)


@pytest.mark.parametrize(
    ("answers", "asked", "on"),
    [
        ([None], 1, True),
        # The map had just changed, or the server was slow.
        (["Timeout", None], 2, True),
        (["StaleEpoch: map", "Timeout", None], 3, True),
        # Three times are enough: from then on it is like any other thing.
        (["ServerRefused"] * 9, outfit.MOST_REFUSALS, False),
        # The game says yes, and it is not on.
        (["yes"] * 9, outfit.MOST_REFUSALS, False),
    ],
)
def test_what_was_taken_off_for_a_quest_is_put_on_again(answers: list[str | None], asked: int, on: bool) -> None:
    """One refusal was taken for "the new job cannot wear it": armour with a card in it stayed in the bag for good."""
    plans = Plans(profile({}, items={"gear": {"enabled": True}}))
    shirt = item(2301, 1, 50, cards=(4058, 0, 0, 0), fits_in=16, category="equipment", damaged=False)
    town = plans.planner._memory.town
    town.undressed.append(outfit.mark(shirt))
    sent: list[int] = []
    for now in range(0, 400_000, 100):
        more: dict[str, Any] = {}
        if sent and now - sent[-1] in (100, 200):
            answer = answers[len(sent) - 1]
            state = TicketState.CONFIRMED if answer in (None, "yes") else TicketState.REJECTED
            about = {"index": 50, "item_id": 2301, "fingerprint": shirt.fingerprint}
            told = ticket(ActionKind.EQUIP, state, f"t-{len(sent)}", sent[-1], sent[-1] + 50, **about)
            more["tickets"] = (replace(told, reason=answer if state is TicketState.REJECTED else None),)
            if answer is None:
                shirt = replace(shirt, equipped=True, worn_in=16)
        out = plans.see(now_ms=now, bag=(shirt,), **more)
        if out.intent and out.intent.kind is ActionKind.EQUIP and (not sent or now - sent[-1] > 1_000):
            sent.append(now)
    assert (len(sent), shirt.equipped, town.undressed) == (asked, on, [])


@pytest.mark.parametrize(
    ("job_level", "skills", "strength"),
    [(1, (52,), 66), (10, (52, 212), 85), (20, (52,), 85), (1, (), 66), (3, (110,), 68)],
)
def test_a_new_rogue_is_as_strong_as_its_blows(job_level: int, skills: tuple[int, ...], strength: int) -> None:
    """Seen live: Base 85 and Job 1 on ra_fild08, and 45 seconds for each monster until it had Backstab. A
    blacksmith 86/1, which strikes by hand at every level of its plan, died there seven times."""
    known = tuple(skill(skill_id, SkillTarget.ENEMY, range_cells=1) for skill_id in skills)
    plan = profile(
        {"attack_skills": [{"skill": 212}, {"skill": 52}, {"skill": 110}], "combat": {"basic_attack_fallback": True}}
    )
    rogue = me(job_id=17, base_level=85, job_level=job_level)
    assert situation(plan, own=rogue, skills=known).strength == strength


def test_on_a_way_full_of_monsters_nothing_is_kept_of_the_sp() -> None:
    """Seen live: 45 seconds of a dagger against an assaulter, with SP for nine Backstabs, then its Sonic Blow."""
    plan = profile({"attack_skills": [{"skill": 212, "sp_above": "30%"}]})
    turtle = monster(cell=(101, 100), attacking_us=True)
    known = (skill(212, SkillTarget.ENEMY, range_cells=1),)
    s = situation(plan, own=me(sp=20), units=(turtle,), skills=known)
    s.monsters = assess(s.frame, plan, {})
    s.on_us = frozenset({turtle.key})
    out = beset.fight_back(s, "路上")
    assert isinstance(out, Intent) and out.args["skill_id"] == 212


@pytest.mark.parametrize(
    ("wings", "level", "kind"),
    [(9, 1, ActionKind.USE_ITEM), (8, 1, ActionKind.TELEPORT), (8, 0, None), (0, 1, ActionKind.TELEPORT)],
)
def test_nearer_by_the_skill_when_the_wings_are_to_be_kept(wings: int, level: int, kind: ActionKind | None) -> None:
    bag = (item(601, wings, category="usable"),) if wings else ()
    known = (skill(26, SkillTarget.SELF, sp_cost=10, level=level, ready_at_ms=0),) if level else ()
    s = situation(profile(), own=me(sp=500, global_ready_at_ms=0), bag=bag, skills=known, now_ms=100_000)
    out = escape.wing_on(s, "還差 169 格", 8)
    assert (out.kind if isinstance(out, Intent) else None) is kind


@pytest.mark.parametrize(("hp", "after_ms", "flies"), [(97, 5_000, True), (60, 5_000, False), (97, 1_000, False)])
def test_on_the_way_it_flies_from_what_its_blows_do_nothing_to(hp: int, after_ms: int, flies: bool) -> None:
    """Seen live: a high priest did 1% a cast to a Skeggiold, stood and fought on, and died three times."""
    plan = profile({"attack_skills": [{"skill": 212}], "teleport_auto": {"enabled": True, "prefer_skill": True}})
    foe = monster(cell=(101, 100), attacking_us=True, hp=hp, max_hp=100)
    known = (skill(212, SkillTarget.ENEMY, range_cells=1), skill(26, SkillTarget.SELF))
    s = situation(plan, own=me(), units=(foe,), skills=known, now_ms=100_000)
    s.monsters, s.on_us = assess(s.frame, plan, {}), frozenset({foe.key})
    s.memory.beset_by = foe.key, 100_000 - after_ms
    out = beset.fight_back(s, "路上")
    assert isinstance(out, Intent) and ("打不動" in out.reason) is flies
    assert bool(s.memory.too_hard.of) is flies
    if flies:
        # The next of its kind at once, unless a flight costs more than its blows.
        s.memory.beset_by = "", 0
        assert beset.fight_back(s, "路上", stand=True) is None
        assert beset.fight_back(s, "路上", near=True) is None


def test_a_kind_that_we_have_hurt_before_is_fought_again() -> None:
    """Seen live: a rogue missed one turtle, and flew from all the others, once 11 cells before its goal."""
    plan = profile({"attack_skills": [{"skill": 212}], "teleport_auto": {"enabled": True, "prefer_skill": True}})
    known = (skill(212, SkillTarget.ENEMY, range_cells=1), skill(26, SkillTarget.SELF))
    foe = monster(cell=(101, 100), attacking_us=True, hp=97, max_hp=100)
    s = situation(plan, own=me(), units=(foe,), skills=known, now_ms=100_000)
    s.monsters, s.on_us = assess(s.frame, plan, {}), frozenset({foe.key})
    s.memory.can_hurt.add(foe.class_id or 0)
    for after_ms, flies in ((5_000, False), (9_000, True)):
        s.memory.beset_by = foe.key, 100_000 - after_ms
        out = beset.fight_back(s, "路上")
        assert isinstance(out, Intent) and ("打不動" in out.reason) is flies
    assert not s.memory.too_hard.of


def settings(items: dict[str, Any] | None = None, **config: Any) -> LoadedProfile:
    town = {**TOWN, **config.pop("town_service", {})}
    return profile({"town_service": town, "lock_map": FIELD, **config}, items=items or {})


def test_the_cart_is_not_filled_until_the_money_is_gone(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: 63 red potions bought, pushed, bought again, eleven times, for 4,851 Zeny of the last 7,997."""
    monkeypatch.setattr(barrow.potions, "wants_more", lambda s: True)
    monkeypatch.setattr(barrow.potions, "pace_of", lambda s: 1_000)
    potion = item(RED, 500, category="healing", unit_weight=70)
    on = settings({"cart": {"enabled": True}, "potions": {"enabled": True}})
    s = situation(on, has_cart=True, cart=(), bag=(potion,), own=me(max_hp=1_000, base_level=50))
    s.memory.town.trip = trip = state.Trip("weight", "負重", 0, None)
    trip.bought.add(RED)
    pushes = 0
    while barrow.to_fill(s, trip) and pushes < 10:
        # The shop has filled the bag up again meanwhile, so it always looks the same.
        assert isinstance(barrow.fill(s, trip), Intent)
        pushes += 1
    assert pushes == barrow.MOST_FILLS


def jelly(**more: Any) -> BagItem:
    return replace(item(JELLY, 50, category="material", unit_weight=10), **more)


@pytest.mark.parametrize(("ended", "trades"), [(TicketState.CONFIRMED, True), (TicketState.UNKNOWN, False)])
def test_only_a_trade_without_an_answer_stops_the_next_one(ended: TicketState, trades: bool) -> None:
    """The sale was confirmed, but the bag still had as many: nothing was stored or bought from then on."""
    s = situation(settings(safety={"keep_going": True}), bag=(jelly(),), now_ms=100_000)
    sold = ticket(ActionKind.SHOP_SELL, ended, items=[{"item_id": JELLY, "amount": 50}])
    s.memory.town.checks["t-0001"] = state.Check(sold, state.Snapshot({JELLY: 50}, 0), answered_ms=90_000)
    assert ledger.settle(s) is None
    assert (ledger.unsettled(s) is None) is trades


# --- what to sell --------------------------------------------------------------------------------


@pytest.mark.parametrize(
    ("change", "sold"),
    [
        ({}, True),
        ({"category": None}, False),
        ({"category": "card"}, False),
        ({"category": "equipment"}, True),
        ({"category": "equipment", "identified": False}, True),
        ({"identified": False}, False),
        # What is not known is not nothing: a sale cannot be undone.
        ({"identified": None}, False),
        ({"refine": None}, False),
        ({"cards": None}, False),
        ({"options": None}, False),
        ({"refine": 1}, False),
        ({"cards": (0, 4001)}, False),
        ({"cards": (0, 0)}, True),
        ({"options": 1}, False),
        ({"bound": True}, False),
        ({"equipped": True}, False),
        ({"favorite": True}, False),
        ({"item_id": 910}, False),
    ],
)
def test_only_plain_listed_things_are_sold(change: dict[str, Any], sold: bool) -> None:
    s = situation(settings({"sell_whitelist": ["傑勒比結晶"]}), bag=(jelly(**change),))
    assert bool(goods.to_sell(s)) is sold


def test_supplies_on_the_list_are_sold_only_beyond_what_is_carried() -> None:
    items = {"sell_whitelist": ["紅色藥水"], "supplies": {"紅色藥水": {"min": 2, "keep": 10, "buy_to": 15}}}
    s = situation(settings(items), bag=(item(RED, 12, 3, category="healing"), item(RED, 8, 4, category="healing")))
    assert [(m.item.index, m.amount) for m in goods.to_sell(s)] == [(3, 5)]
    assert storing.to_store(s) == []


def test_what_is_stored() -> None:
    items = {"supplies": {"紅色藥水": {"keep": 10}, "綠色藥水": {"keep": 1, "excess": "keep"}}}
    config = {"recovery_items": [{"item": "白色藥水", "hp_below": "50%"}]}
    bag = (
        item(WHITE, 30, 2),
        item(RED, 14, 3),
        item(506, 9, 4),
        jelly(index=5),
        item(4001, 1, 6, category="card"),
        item(1201, 1, 7, category="equipment", equipped=True),
        item(1202, 1, 8, category="equipment", bound=True),
        item(602, 2, 9),
        # The fly wings of the rangers' test: the storage does not take them, and says nothing.
        item(12323, 4, 10),
    )
    s = situation(settings(items, town_service={"save_map": "prontera"}, **config), bag=bag)
    # Potions of a rule and the wings for the way home stay, whatever is not listed goes.
    assert [(m.item.index, m.amount) for m in storing.to_store(s)] == [(3, 4), (5, 50), (6, 1)]
    keeps = situation(settings({**items, "default_excess": "keep"}, **config), bag=bag)
    assert [m.item.index for m in storing.to_store(keeps)] == [3]


# --- what to buy ---------------------------------------------------------------------------------


def buyer(have: int = 2, zeny: int = 10_000, counters: dict[str, int] | None = None, **config: Any) -> Situation:
    items = {"supplies": {"紅色藥水": {"min": 1, "keep": 5, "buy_to": 12, **config.pop("supply", {})}}}
    bag = (item(RED, have, unit_weight=70),)
    return situation(settings(items, **config), counters, bag=bag, own=me(zeny=zeny))


def bought(s: Situation, *rows: ShopRow) -> tuple[list[tuple[int, int]], str]:
    wanted, notes = buying.purchases(s, rows or (ShopRow(RED, 50),))
    return [(p.amount, p.price) for p in wanted], "；".join(notes)


def test_buying_up_to_the_number() -> None:
    assert bought(buyer()) == ([(10, 50)], "")
    assert bought(buyer(have=12)) == ([], "")
    assert bought(buyer(zeny=1_000, town_service={"min_zeny_reserve": 800}))[0] == [(4, 50)]
    assert bought(buyer(goal={"max_zeny_spent": 300}, counters={"zeny_spent": 100}))[0] == [(4, 50)]
    assert "只買得起 0 個" in bought(buyer(zeny=0))[1]
    assert bought(buyer(), ShopRow(RED, 50, stock=3))[0] == [(3, 50)]


def test_what_is_not_bought() -> None:
    assert "沒有賣" in bought(buyer(), ShopRow(WHITE, 50))[1]
    assert "超過設定的 40" in bought(buyer(supply={"max_price": 40}))[1]
    s = buyer()
    s.memory.town.prices[RED] = 45
    assert "從 45 漲到 50" in bought(s)[1]
    s = buyer()
    s.memory.town.weights.clear()
    assert bought(s) == ([], "紅色藥水的重量未知，不買")
    assert goods.budget(situation(settings(), own=me(zeny=None))) == 0


def test_the_first_one_of_a_thing_can_be_bought() -> None:
    # Nothing in the bag tells what a potion weighs: the shop has to.
    row = ShopRow(RED, 50, unit_weight=70)
    items = {"supplies": {"紅色藥水": {"min": 1, "keep": 5, "buy_to": 12}}}
    s = situation(settings(items), bag=(), own=me(zeny=10_000), shop=ShopState(True, "s1", 1, "buy", (row,)))
    assert bought(s, row) == ([(12, 50)], "")


@pytest.mark.parametrize(("arrows", "zeny", "potions"), [(0, 150, []), (0, 1_250, [10]), (0, 700, [5]), (1, 150, [1])])
def test_the_first_shots_are_paid_for_before_the_potions(arrows: int, zeny: int, potions: list[int]) -> None:
    """Seen live: a new archer sold four green potions for its first arrows, and at the same counter bought seven. The
    shop with the arrows comes second."""
    items = {"supplies": {"紅色藥水": {"keep": 12, "buy_to": 12}, "箭矢": {"min": 200, "keep": 1500, "buy_to": 1500}}}
    town = {"goods": {"prt_in 126 76": {RED: 100}, "prt_in 162 135": {1750: 1}}}
    bag = (item(RED, 2, unit_weight=70), *((item(1750, arrows, 5),) if arrows else ()))
    s = situation(settings(items, combat={"auto_ammo": ["箭矢"]}, town_service=town), bag=bag, own=me(zeny=zeny))
    assert [amount for amount, _ in bought(s, ShopRow(RED, 100))[0]] == potions


@pytest.mark.parametrize(
    ("loaded", "zeny", "amounts"),
    [(0, 2_000, [999]), (1_000, 1_000, []), (0, 150, [99]), (900, 2_000, [549]), (900, 150, []), (98, 300, [101])],
)
def test_a_second_kind_of_ammunition_does_not_take_the_last_zeny(loaded: int, zeny: int, amounts: list[int]) -> None:
    """Seen live: with 938 red bullets a gunslinger gave 1,585 of its 1,588 Zeny for others. And
    a ninja who saved up for the next job gave 25,206 of 25,207 for knives to throw. What it holds counts: after the
    first purchase there is no second one for half of the rest. One short of the least it buys a hunt's worth."""
    kind = {"min": 100, "keep": 2_000, "buy_to": 2_000}
    items = {"supplies": {"紅色藥水": kind, "白色藥水": kind}}
    bag = (item(RED, 1, 1, unit_weight=1), *([item(WHITE, loaded, 2, unit_weight=1)] if loaded else []))
    s = situation(settings(items, combat={"auto_ammo": ["紅色藥水", "白色藥水"]}), bag=bag, own=me(zeny=zeny, weight=0))
    assert [amount for amount, _ in bought(s, ShopRow(RED, 1))[0]] == amounts


@pytest.mark.parametrize(
    ("loaded", "zeny", "kept"), [(0, 8_000, 4_000), (0, 90_000, 6_000), (100, 8_000, 0), (99, 8_000, 4_000)]
)
def test_the_potions_leave_money_for_the_ammunition(loaded: int, zeny: int, kept: int) -> None:
    """Seen live: a ninja with 8,192 Zeny bought 81 potions, and 44 knives with what was left."""
    items = {"supplies": {"白色藥水": {"min": 100, "keep": 200, "buy_to": 200}}}
    bag = (item(WHITE, loaded, 2, unit_weight=1),) if loaded else ()
    config = {"combat": {"auto_ammo": ["白色藥水"]}, "town_service": {"goods": {"prontera 1 1": {WHITE: 30}}}}
    assert goods._for_ammo(situation(settings(items, **config), bag=bag, own=me(zeny=zeny))) == kept


KUNAI, SHURIKEN = 1220001, 13250


def thrower(zeny: int, kunai: int = 0, loot: int = 0) -> Situation:
    """600 shuriken in the bag, which another skill throws than the kunai."""
    kind = {"min": 150, "keep": 1_000, "buy_to": 1_000}
    shop = {"prontera 1 1": {KUNAI: 30, SHURIKEN: 2}}
    plan = settings(
        {"supplies": {KUNAI: kind, SHURIKEN: kind}, "each": {JELLY: "sell"}},
        combat={"auto_ammo": [KUNAI, SHURIKEN]},
        town_service={"goods": shop},
    )
    bag = [item(SHURIKEN, 600, 1, unit_weight=1), item(JELLY, loot, 2, unit_weight=1)]
    bag += [item(KUNAI, kunai, 3, unit_weight=1)] if kunai else []
    return situation(plan, bag=tuple(i for i in bag if i.amount), own=me(zeny=zeny, weight=0, job_id=25))


def test_shuriken_are_no_kunai_when_there_is_something_to_buy() -> None:
    """Seen live: with 508 shuriken in the bag a kagerou had 9,699 Zeny and bought not one kunai."""
    s = thrower(9_700)
    s.memory.town.weights[KUNAI] = 1
    assert bought(s, ShopRow(KUNAI, 30, unit_weight=1))[0] == [(161, 30)]
    assert goods._for_ammo(s) == 4_850
    assert goods._for_ammo(thrower(9_700, kunai=150)) == 0


@pytest.mark.parametrize(
    ("zeny", "kunai", "waits"), [(8_900, 0, True), (9_100, 0, False), (9_100, 149, False), (9_100, 150, True)]
)
def test_one_goes_home_for_kunai_when_there_is_money_for_them(zeny: int, kunai: int, waits: bool) -> None:
    """Seen live: eight minutes with shuriken, at a ninth of the damage, and loot for 500 kunai in the bag."""
    assert why_go.can_wait(thrower(zeny, kunai), str(KUNAI)) is waits
    # Who cannot pay for them earns that first, on a ground where shuriken do.
    assert goods.is_out_of_the_best(thrower(zeny, kunai)) is (waits and not kunai)


@pytest.mark.parametrize(("loot", "job_id", "goes"), [(2_000, 24, False), (2_500, 24, True), (2_500, 0, False)])
def test_the_loot_that_pays_for_a_butterfly_wing_is_sold_at_once(
    monkeypatch: pytest.MonkeyPatch, loot: int, job_id: int, goes: bool
) -> None:
    """Seen live: a rebellion of Base 110 with 27 Zeny stayed on the ground for Base 50, for that is near the town."""
    monkeypatch.setattr(goods, "no_wing_home", lambda s: True)
    monkeypatch.setattr(goods, "loot_zeny", lambda s: loot)
    why = why_go.completes_the_price(situation(settings(), own=me(zeny=27, job_id=job_id)))
    assert (why == "賣掉身上的東西就買得起蝴蝶翅膀") is goes


@pytest.mark.parametrize(("cart", "goes"), [(True, True), (False, False), (None, False)])
def test_the_loot_in_the_cart_pays_for_the_next_job_too(
    monkeypatch: pytest.MonkeyPatch, cart: bool | None, goes: bool
) -> None:
    """Seen live: a merchant with opals for 120,000 Zeny in the cart went on for half an hour among the zombies, for
    the 130,000 that the quest of the alchemists asks for. ``None``: the player leaves the cart alone."""
    monkeypatch.setattr(progress, "saving", lambda s: True)
    monkeypatch.setattr(progress, "missing", lambda s: 100_000)
    opals = tuple(item(727, 20, index, category="material", identified=True) for index in (1, 2))
    kept = settings({"cart": {"enabled": cart is not None}, "sell_others_below_zeny": 30_000, "sell_whitelist": []})
    s = situation(kept, has_cart=bool(cart), cart=opals if cart else (), own=me(zeny=1_892, job_id=5))
    assert goods.loot_zeny(s) == (120_000 if goes else 0)
    assert (why_go.completes_the_price(s) is not None) is goes


@pytest.mark.parametrize(("loot", "goes"), [(80_000, False), (95_000, True)])
def test_the_loot_that_pays_for_the_gear_of_a_trial_is_sold_at_once(
    monkeypatch: pytest.MonkeyPatch, loot: int, goes: bool
) -> None:
    """Seen live: a lord knight who saved for the way to the rune knights hunted on with twice the money in the bag."""
    monkeypatch.setattr(progress, "saving", lambda s: True)
    monkeypatch.setattr(goods, "loot_zeny", lambda s: loot)
    s = situation(settings(), own=me(zeny=10_000, job_id=4008))
    s.memory.town.trial_zeny = 100_000
    assert (why_go.completes_the_price(s) is not None) is goes


def test_the_weight_when_setting_out() -> None:
    s = buyer()
    s.context.frame.self  # noqa: B018
    heavy = situation(
        settings({"supplies": {"紅色藥水": {"buy_to": 90}}}), bag=(item(RED, 2, unit_weight=70),),
        own=me(weight=4_500, zeny=99_999),
    )  # fmt: skip
    # Up to 15 % under the return at 65 %: the rest is for loot.
    assert bought(heavy)[0] == [(7, 50)]
    resting = situation(
        settings(town_service={"resume_weight_pct": 74, "return_weight_pct": 89}, sit_auto={"enabled": True})
    )
    assert goods.weight_limit(resting) == 6_900


# --- places --------------------------------------------------------------------------------------


def test_places() -> None:
    assert parse_place("prontera 151 29") == Place("prontera", (151, 29))
    assert all(parse_place(text) is None for text in ("", "prontera", "prontera a b", "prontera 1 2 3 4", "p -1 2"))
    assert parse_place("prt_in 162 135 1") == Place("prt_in", (162, 135)), "a shop behind a menu"
    assert (menu_entry("prt_in 162 135 1"), menu_entry("prt_in 162 135")) == (0, None)
    npcs = (
        Unit("1:1", UnitKind.NPC, (152, 30)),
        Unit("2:1", UnitKind.NPC, (151, 29)),
        Unit("3:1", UnitKind.PLAYER, (151, 29)),
        Unit("4:1", UnitKind.NPC, (160, 29)),
    )
    found = npc_at(frame(units=npcs), Place("prontera", (151, 29)))
    assert found is not None and found.key == "2:1"
    assert npc_at(frame(units=npcs[3:]), Place("prontera", (151, 29))) is None
    two = Unit("5:1", UnitKind.NPC, (9, 9), class_id=139), Unit("6:1", UnitKind.NPC, (9, 9), class_id=47)
    found = npc_at(frame(units=two), Place("izlude", (9, 9)))
    assert found is not None and found.key == "6:1", "the other one only feels who walks over it"
    twins = Unit("7:1", UnitKind.NPC, (9, 9), class_id=47), Unit("8:1", UnitKind.NPC, (9, 9), class_id=48)
    for mute, key in ((), "7:1"), ({"7:1"}, "8:1"), ({"8:1"}, "7:1"):
        found = npc_at(frame(units=twins), Place("izlude", (9, 9)), mute)
        assert found is not None and found.key == key


def test_the_table_of_the_warper_is_what_the_npc_says() -> None:
    """Both are written by tools/datagen/build_warper_npc.py. One map more, and a menu leads elsewhere."""
    npc = Path(__file__).parents[4] / "ro_server/data/import/npc/warper_tw.txt"
    if not npc.exists():
        pytest.skip("without the server beside it")
    text = npc.read_text(encoding="utf-8")
    pages = re.findall(r"setarray \.@m\$, (.+);", text)
    theirs = [name for page in pages for name in re.findall(r'"([^"]+)"', page)]
    assert theirs == [name for regions in REGIONS.values() for _, names in regions for name in names.split()]
    entries = {entry for menu in re.findall(r'select\("([^"]+)"\)', text) for entry in menu.split(":")}
    assert {name for kind in ("野外", "迷宮") for name, _ in REGIONS[kind]} <= entries


def test_every_map_of_the_warper_is_listed_once() -> None:
    maps = [name for regions in REGIONS.values() for _, names in regions for name in names.split()]
    assert len(maps) == len(set(maps)) == 358
    assert warper.way_to("gef_fild07") == ("野外", "魔法之都 吉芬地區") and warper.way_to("job_hunte") is None
    # He goes to towns, not into their shops. Seen live: on foot from Prontera to the arrow dealer of Juno.
    assert [warper.town_of(name) for name in ("yuno_in01", "lhz_in02", "yuno", "job_hunte")] == [
        "yuno",
        "lighthalzen",
        "yuno",
        "job_hunte",
    ]


def test_the_menus_of_the_warper() -> None:
    choose = warper.chooser("tur_dun01")
    assert choose(("城鎮", "野外", "迷宮", "上次傳送（烏龜島）", "離開"), 0) == 2
    assert choose(("無名島", "天津町", "下一頁", "回上一層", "離開"), 1) == 2
    assert choose(("斐揚洞穴", "烏龜島", "上一頁", "回上一層", "離開"), 2) == 1
    assert choose(("烏龜島（tur_dun01）", "烏龜島 密穴（tur_dun02）", "回上一層", "離開"), 3) == 0
    assert choose(("回上一層", "離開"), 4) is None


def test_a_menu_entry_has_to_read_the_same() -> None:
    choose = talk.pick(("使用倉庫", "Use Storage"))
    assert choose(("儲存", "^0000ff使用倉庫^000000", "取消"), 0) == 1
    assert choose(("使用倉庫（活動價）", "使用公會倉庫"), 0) is None
    # Twice the same: which one is meant is not known.
    assert choose(("使用倉庫", "使用倉庫"), 0) is None


# --- when to leave -------------------------------------------------------------------------------


@pytest.mark.parametrize(
    ("more", "why"),
    [
        ({"bag": (item(RED), jelly()), "own": me(weight=6_500)}, "負重 65%"),
        ({"bag": (item(RED, 1),), "own": me(zeny=1_000)}, "紅色藥水剩 1 個，低於 5"),
        ({"bag": (item(RED), *(item(5_000 + i, 1) for i in range(96))), "own": me(zeny=1_000)}, "背包只剩 3 格"),
        ({"bag": (item(RED),), "own": me(weapon_broken=True, zeny=5_000)}, "武器損壞"),
    ],
)
def test_reasons_to_go(more: dict[str, Any], why: str) -> None:
    items = {"supplies": {"紅色藥水": {"min": 5, "keep": 10}}}
    plans = Plans(settings(items))
    first = plans.see(**{"bag": (item(RED),), **more})
    out = first if first.intent is not None else plans.see(**{"bag": (item(RED),), **more})
    assert out.halt is None and out.intent is not None and out.intent.kind is ActionKind.NAVIGATE
    trip = plans.planner._memory.town.trip
    assert trip is not None and why in trip.reason


def test_a_trip_that_cannot_help_is_not_made() -> None:
    nothing_to_do = {"auto_storage": False, "auto_sell_whitelist": False}
    assert Plans(settings(town_service=nothing_to_do)).see(own=me(weight=6_500)).halt == "overweight"
    no_repair = settings(town_service={"auto_repair": False})
    assert Plans(no_repair).see(own=me(weapon_broken=True)).halt == "weapon_broken"
    off = settings(town_service={"enabled": False})
    assert Plans(off).see(own=me(weight=6_500)).halt is None


def test_no_second_trip_right_after_the_first() -> None:
    plans = Plans(settings({"supplies": {"紅色藥水": {"min": 5, "keep": 10}}}))
    plans.planner._memory.town.last_trip = (0, "no_supply")
    assert plans.see(now_ms=30_000, bag=(item(RED, 1),)).halt == "no_supply"
    plans.planner._memory.town.last_trip = (0, "no_supply")
    assert plans.see(now_ms=70_000, bag=(item(RED, 1),), own=me(zeny=1_000)).halt is None


def test_loaded_with_loot_again_within_a_minute() -> None:
    """Seen live where much was dropped: the run stopped. We only set out light, so it is all new and a trip helps."""
    plans = Plans(settings())
    plans.planner._memory.town.last_trip = (0, "overweight")
    out = plans.see(now_ms=30_000, own=me(weight=6_500))
    assert out.halt is None and plans.planner._memory.town.trip is not None


def test_after_a_death_things_are_put_in_order_first() -> None:
    items = {"supplies": {"紅色藥水": {"min": 1, "keep": 10}}}
    plans = Plans(settings(items))
    plans.planner._memory.refit_since_ms = 0
    out = plans.see(own=me(map="prontera", cell=(156, 191), zeny=1_000), bag=(item(RED, 3),))
    # Enough to go on, but short of what is to be carried: to the storage, not to the field.
    assert out.intent is not None and out.intent.args == {"map": "prontera", "x": 151, "y": 29, "max_zeny": 0}
    without = Plans(profile({"lock_map": FIELD}))
    without.planner._memory.refit_since_ms = 0
    out = without.see(own=me(map="prontera", cell=(156, 191)))
    assert out.intent is not None and out.intent.args["map"] == "prt_fild08"
    without.see(now_ms=500)
    assert without.planner._memory.refit_since_ms is None
    # No map to hunt on: whether this is the save point is not for the trip to say.
    anywhere = Plans(profile({}))
    anywhere.planner._memory.refit_since_ms = 0
    anywhere.see()
    assert anywhere.planner._memory.refit_since_ms == 0


# --- the map changes -----------------------------------------------------------------------------


def test_which_changes_of_map_are_ours() -> None:
    town = state.TownMemory()
    seen = PlanContext(frame(epochs=Epochs(map=2)), profile(), (), Mode.ACTIVE)
    assert not state.expects("map_changed", seen, town)
    told = replace(seen, frame=frame(events=(GameEvent(1, "MapChanged", 0, data={"expected": True}),)))
    assert state.expects("map_changed", told, town) and not state.expects("death", told, town)
    not_told = replace(seen, frame=frame(events=(GameEvent(1, "MapChanged", 0, data={"expected": False}),)))
    assert not state.expects("map_changed", not_told, town)
    going = ticket(ActionKind.NAVIGATE, map="prontera", x=1, y=1)
    assert state.expects("map_changed", replace(seen, open_tickets=(going,)), town)
    refused = replace(going, state=TicketState.REJECTED)
    assert not state.expects("map_changed", replace(seen, frame=frame(tickets=(refused,))), town)
    # Seen live: on a busy computer the town was there 6.8 seconds after the wing.
    town.traveled_ms = -6_800
    assert state.expects("map_changed", seen, town)
    town.traveled_ms = -60_000
    assert not state.expects("map_changed", seen, town)


# --- dialogs -------------------------------------------------------------------------------------


def test_dialogs_of_the_client_itself_are_let_be() -> None:
    open_dialog = {"dialog": DialogState(True, "9:1", "修理工", 1, "next"), "own": me(map="prontera")}
    plans = Plans(settings())
    assert plans.see(**open_dialog).halt == "unknown_dialog"
    going = ticket(ActionKind.NAVIGATE, map="prt_fild08", x=110, y=100)
    plans = Plans(settings())
    assert plans.see(open_tickets=(going,), **open_dialog).halt is None
    assert plans.see(now_ms=2_000, **open_dialog).halt is None
    assert plans.see(now_ms=4_000, **open_dialog).halt == "unknown_dialog"


def test_the_menu_of_a_teleport_is_no_strange_dialog() -> None:
    hop = ticket(ActionKind.TELEPORT, choice="random")
    open_dialog = {"dialog": DialogState(open=True, npc="5:1", step=1, kind="menu", text="", options=("隨機",))}
    assert Plans(profile({})).see(open_tickets=(hop,), **open_dialog).halt is None


# --- breaks, areas, quests -----------------------------------------------------------------------


@pytest.mark.parametrize(
    ("minute", "found"),
    [(None, None), (0, 1), (419, 1), (420, None), (750, 0), (779, 0), (780, None), (1_409, None), (1_410, 1)],
)
def test_breaks_also_over_midnight(minute: int | None, found: int | None) -> None:
    breaks = [
        {"start": "12:30", "end": "13:00"},
        {"start": "23:30", "end": "07:00"},
        {"start": "15:00", "end": "15:00"},
    ]
    assert rest.current(profile({"break_schedule": breaks}), minute) == found


def test_a_break_without_a_clock_is_told() -> None:
    plans = Plans(profile({"break_schedule": [{"start": "00:00", "end": "23:59"}]}))
    assert "不知道本地時間" in skipped(plans.see(), "休息時段")


def test_attacked_during_a_break() -> None:
    plans = Plans(profile({"break_schedule": [{"start": "00:00", "end": "23:59"}]}))
    calm = plans.see(local_minute=60, units=(monster(),))
    assert calm.intent is not None and calm.intent.kind is ActionKind.SET_SITTING
    bitten = plans.see(local_minute=60, units=(monster(attacking_us=True, cell=(101, 100)),))
    assert bitten.intent is not None and bitten.intent.kind is ActionKind.ATTACK


def test_the_settings_of_a_spare_area() -> None:
    spare = {"map": "pay_fild01", "waypoints": [[5, 5]], "avoid_zones": [{"center": [9, 9], "radius": 2}]}
    base = profile({"lock_map": {**FIELD, "polygon": [[0, 0], [9, 0], [9, 9]]}, "fallback_areas": [spare]})
    town = state.TownMemory(area=0, entry={"pay_fild01": (40, 41)})
    context = PlanContext(frame(), base, (), Mode.ACTIVE)
    seen = areas.in_use(context, town).profile
    area = seen.settings.config.lock_map
    assert (area.map, area.waypoints, area.polygon, area.center) == ("pay_fild01", [[5, 5]], [], [40, 41])
    assert area.radius == areas.DEFAULT_RADIUS and area.attack_mode == "active"
    assert seen.where("config", "lock_map", "waypoints") == base.where("config", "fallback_areas", 0, "waypoints")
    assert areas.in_use(context, town).profile is seen
    assert areas.in_use(context, state.TownMemory()) is context
    assert base.settings.config.lock_map.map == "prt_fild08"


def test_quests_are_followed() -> None:
    goals = [{"quest": "清除波利"}, {"quest": 7, "auto_turn_in": True}, {"quest": 8}]
    quests = (
        Quest(6, "清除波利", False, (QuestObjective(3, 10, name="波利"),)),
        Quest(7, "送貨", None),
    )
    out = Plans(profile({"quest_goals": goals})).see(quests=quests)
    assert out.halt is None and "波利 3/10" in skipped(out, "任務「清除波利」")
    assert "狀態不明，不回報" in skipped(out, "任務「送貨」") and "沒有這個任務" in skipped(out, "任務「8」")
    assert "讀不到" in skipped(Plans(profile({"quest_goals": goals})).see(), "任務「8」")
    # Finished, but only the player may hand it in; or by us, without a place: told once.
    done = (Quest(6, "清除波利", True), Quest(7, "送貨", False))
    assert "等玩家回報" in skipped(Plans(profile({"quest_goals": goals})).see(quests=done), "任務「清除波利」")
    plans = Plans(profile({"quest_goals": goals}))
    assert plans.see(quests=(Quest(7, "送貨", True),)).halt == "quest_complete"
    assert plans.see(quests=(Quest(7, "送貨", True),)).halt is None


# --- what could not be read ----------------------------------------------------------------------


def test_an_unread_bag_is_not_an_empty_one() -> None:
    items = {"supplies": {"紅色藥水": {"min": 5, "keep": 10}}}
    plans = Plans(settings(items))
    assert plans.see(unread=("bag",)).halt is None
    town = plans.planner._memory.town
    assert town.trip is None and town.before is None
    plans.see(bag=(item(RED, 1),))
    assert town.trip is not None
    held = plans.see(unread=("bag",))
    assert held.intent is None and "讀不到背包" in held.reason


def test_an_unread_bag_proves_no_sale() -> None:
    plans = Plans(settings({"sell_whitelist": ["傑勒比結晶"]}))
    sold = ticket(ActionKind.SHOP_SELL, items=[{"index": 5, "item_id": JELLY, "amount": 50}])
    plans.see(bag=(jelly(),))
    plans.see(open_tickets=(sold,), bag=(jelly(),))
    lost = replace(sold, state=TicketState.UNKNOWN)
    assert "讀不到背包" in plans.see(open_tickets=(lost,), unread=("bag",)).reason
    # A slow server may still answer.
    waiting = plans.see(open_tickets=(lost,), bag=(jelly(),))
    assert waiting.halt is None and "等待販售的結果" in waiting.reason
    assert plans.see(open_tickets=(lost,), bag=(jelly(),), now_ms=20_500).halt == "unknown_result"
    assert plans.see(open_tickets=(lost,)).halt is None


def test_what_the_client_settles_during_a_pause_is_settled() -> None:
    """Seen live: the line was cut, the client found the purchase in the bag, the player used it up and went on."""
    plans = Plans(settings())
    bought = ticket(ActionKind.SHOP_BUY, items=[{"index": 0, "item_id": RED, "amount": 40}])
    plans.see(bag=(item(RED, 20),))
    plans.see(open_tickets=(bought,), bag=(item(RED, 20),))
    lost = replace(bought, state=TicketState.UNKNOWN)
    plans.planner.see((lost,), 1_000)
    assert plans.planner._memory.town.checks
    plans.planner.see((replace(bought, state=TicketState.CONFIRMED),), 6_000)
    out = plans.see(bag=(item(RED, 20),), now_ms=60_000)
    assert out.halt is None, out.reason


def test_a_full_bag_is_no_matter_when_nothing_is_picked_up() -> None:
    bag = (item(RED), *(item(5_000 + i, 1) for i in range(96)))
    plans = Plans(settings(loot={"mode": "none"}))
    plans.see(bag=bag)
    assert plans.planner._memory.town.trip is None


# --- a result that never came ------------------------------------------------------------------------


def test_the_way_home_does_not_wait_for_a_lost_cast() -> None:
    """The lock of a skill is held for good, so a teleport home would never be sent."""
    lost = ticket(ActionKind.CAST_UNIT, TicketState.UNKNOWN, "t-1", skill_id=46, target="1:1")
    teleport = skill(26, SkillTarget.SELF, level=2, sp_cost=9)
    plans = Plans(settings(town_service={"save_map": "prontera"}))
    seen = {"own": me(weight=6_500), "skills": (teleport,), "open_tickets": (lost,)}
    plans.see(**seen)
    out = plans.see(**seen)
    assert out.intent is not None and out.intent.kind is ActionKind.NAVIGATE


def test_somebody_who_speaks_to_us_on_the_way_is_named() -> None:
    """Seen live in Geffen: three routes were refused in 0.3 s, and the player read only that the shop is too far."""
    plans = Plans(settings(town_service={"save_map": "prontera"}))
    seen: dict[str, Any] = {"own": me(weight=6_500)}
    first = plans.see(now_ms=0, **seen)
    assert first.intent is not None and first.intent.kind is ActionKind.NAVIGATE
    refused = ticket(ActionKind.NAVIGATE, TicketState.REJECTED, "n-1", **first.intent.args)
    refused = replace(refused, reason="Busy: a dialog is open")
    seen["dialog"] = DialogState(open=True, npc="n:9", npc_name="傳令兵", step=1, kind="next")
    waits = plans.see(now_ms=100, tickets=(refused,), **seen)
    assert waits.intent is None and waits.halt is None, waits
    out = plans.see(now_ms=4_000, **seen)
    assert out.halt == "unknown_dialog" and "傳令兵" in out.reason


@pytest.mark.parametrize(
    ("kind", "job_change", "closed"),
    [
        ("close", [{"to": "商人"}], True),
        ("next", [{"to": "商人"}], False),
        ("menu", [{"to": "商人"}], False),
        ("close", [], False),
    ],
)
def test_who_only_calls_out_on_the_way_to_a_guild_is_passed_by(kind: str, job_change: Any, closed: bool) -> None:
    """Seen live in Alberta: Necko laughs at whoever comes near on the way to the merchants."""
    plans = Plans(settings(town_service={"enabled": False}, job_change=job_change))
    novice = SkillState(1, 9, SkillTarget.PASSIVE, "基本技能", 0, 0, 0)
    seen: dict[str, Any] = {"own": me(job_id=0, job_level=10, map="alberta", weight=100), "skills": (novice,)}
    first = plans.see(now_ms=0, **seen)
    assert first.intent is not None and first.intent.kind is ActionKind.NAVIGATE
    refused = ticket(ActionKind.NAVIGATE, TicketState.REJECTED, "n-1", **first.intent.args)
    refused = replace(refused, reason="Busy: a dialog is open")
    seen["dialog"] = DialogState(open=True, npc="n:9", npc_name="內寇", step=1, kind=kind, options=("好",))
    waits = plans.see(now_ms=100, tickets=(refused,), **seen)
    assert waits.intent is None and waits.halt is None, waits
    out = plans.see(now_ms=4_000, **seen)
    if closed:
        assert out.intent is not None and out.intent.kind is ActionKind.DIALOG_CLOSE, out
        # Three routes asked for before the client had closed it were three refusals: "no way there".
        closing = ticket(ActionKind.DIALOG_CLOSE, TicketState.SENT, "d-1", **out.intent.args)
        seen["dialog"] = None
        early = plans.see(now_ms=4_100, open_tickets=(closing,), tickets=(closing,), **seen)
        assert early.intent is None and early.halt is None, early
        closed_now = replace(closing, state=TicketState.CONFIRMED)
        on = plans.see(now_ms=4_300, tickets=(closed_now,), **seen)
        assert on.intent is not None and on.intent.kind is ActionKind.NAVIGATE, on
    else:
        assert out.intent is None and out.halt == "unknown_dialog"


@pytest.mark.parametrize(("kind", "closed"), [("close", True), ("next", False), ("menu", False)])
def test_a_guard_who_calls_out_during_a_trip_of_the_quest_is_passed_by(kind: str, closed: bool) -> None:
    """The guard of the monks speaks to everybody who walks by, also to who only goes to the storage."""
    plans = Plans(settings(town_service={"save_map": "prontera"}))
    seen: dict[str, Any] = {"own": me(weight=6_500)}
    assert plans.see(now_ms=0, **seen).intent is not None
    plans.planner._memory.quest.job = "Monk"
    seen["dialog"] = DialogState(open=True, npc="n:9", npc_name="道虎布", step=1, kind=kind, options=("好",))
    out = plans.see(now_ms=4_000, **seen)
    if closed:
        assert out.intent is not None and out.intent.kind is ActionKind.DIALOG_CLOSE, out
    else:
        assert out.intent is None and out.halt == "unknown_dialog"


def test_a_cost_that_is_not_known_is_not_nothing() -> None:
    teleport = skill(26, SkillTarget.SELF, level=2, sp_cost=None)
    plans = Plans(settings(town_service={"save_map": "prontera"}))
    for _ in range(2):
        out = plans.see(own=me(weight=6_500), skills=(teleport,))
    assert out.intent is not None and out.intent.kind is ActionKind.NAVIGATE


def test_a_lost_storage_move_does_not_stop_the_hunt() -> None:
    """It holds the lock of the cart too. The bag has shown it, so the trip went on without its answer."""
    lost = ticket(ActionKind.STORAGE_PUT, TicketState.UNKNOWN, "t-1", item_id=JELLY, amount=1)
    cart = {"enabled": True, "refill_to_bag": {"紅色藥水": {"bag_min": 5, "bag_keep": 9}}}
    plans = Plans(profile({}, items={"cart": cart}))
    seen: dict[str, Any] = {"has_cart": True, "cart": (item(RED, 50, 1, unit_weight=1),), "units": (monster(),)}
    first = plans.see(**seen)
    assert first.intent is not None and first.intent.kind is ActionKind.CART_TAKE
    plans.planner._memory.town.settled.add("t-1")
    out = plans.see(**seen, open_tickets=(lost,))
    assert out.intent is not None and out.intent.kind is not ActionKind.CART_TAKE
    assert "結果不明" in skipped(out, first.intent.label)


def test_storing_beside_a_lost_move_of_the_cart_ends_with_the_player() -> None:
    """Both hold the one lock, and the storage is what the trip is for: it can neither go on nor leave it out."""
    lost = ticket(ActionKind.CART_PUT, TicketState.UNKNOWN, "t-1", item_id=JELLY, amount=1)
    plans = Plans(settings())
    seen: dict[str, Any] = {
        "own": me(map="prontera", cell=(151, 28), weight=6_500),
        "bag": (jelly(),),
        "storage": StorageState(True, "personal", 0, 600),
        "open_tickets": (lost,),
    }
    plans.planner._memory.town.trip = state.Trip("overweight", "負重", 0, None)
    waits = plans.see(now_ms=500, **seen)
    assert waits.intent is None and waits.halt is None and "等前一筆" in waits.reason, waits
    assert plans.see(now_ms=30_000, **seen).halt == "unknown_result"
