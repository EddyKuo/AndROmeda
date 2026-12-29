"""Weapons, mounts, companions, the cart and the points to spend."""

from __future__ import annotations

from dataclasses import replace
from types import SimpleNamespace
from typing import Any

import pytest
from engine_fakes import ARROW, STRAFE, WHITE, Plans, damage, frame, item, me, monster, profile, skill, ticket
from fight_fakes import args, kind, reasons, rejected, spell

from ro_agent.behavior import cart, growth, mounts
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.planner import PlanContext
from ro_agent.behavior.situation import Intent, Situation
from ro_agent.config.builds import Build
from ro_agent.engine.reasons import GAME_GONE
from ro_agent.engine.types import ActionKind, HelperState, Mode, PetState, SkillTarget, TicketState

BOW, SPARE, FIRE_BOW, SHIELD, REINS, RIDER = 1701, 1711, 1702, 2101, 12622, 2241


def weapon(item_id: int, index: int = 0, on: bool = False, slots: int = 34, **more: Any) -> Any:
    values = {"equipped": on, "worn_in": slots if on else 0, "fits_in": slots, "identified": True, **more}
    return item(item_id, 1, index, damaged=values.pop("damaged", False), **values)


# --- weapons ---------------------------------------------------------------------------------------

BROKEN: dict[str, Any] = {"equip_rules": [{"name": "備用弓", "when_weapon_broken": True, "right_hand": SPARE}]}


def test_a_broken_weapon_is_replaced_or_the_run_pauses() -> None:
    own = me(weapon_broken=True)
    bag = (weapon(BOW, on=True, damaged=True), weapon(SPARE))
    out = Plans(profile(BROKEN)).see(own=own, bag=bag)
    assert args(out) == {"index": SPARE, "item_id": SPARE, "fingerprint": f"{SPARE}-0"}
    assert kind(out) is ActionKind.EQUIP
    assert Plans(profile(BROKEN)).see(own=own, bag=bag[:1]).halt == "weapon_broken"
    assert Plans(profile()).see(own=own, bag=bag).halt == "weapon_broken"
    unidentified = (weapon(SPARE, identified=False),)
    assert Plans(profile(BROKEN)).see(own=own, bag=unidentified).halt == "weapon_broken"


def test_a_refused_change_is_not_tried_without_end() -> None:
    plans = Plans(profile(BROKEN))
    own, bag = me(weapon_broken=True), (weapon(SPARE),)
    assert kind(plans.see(own=own, bag=bag, now_ms=0)) is ActionKind.EQUIP
    no = rejected(ActionKind.EQUIP, "a", 0, item_id=SPARE)
    assert plans.see(own=own, bag=bag, now_ms=100, tickets=(no,)).halt == "weapon_broken"
    # Said to have worked, and yet it is not on.
    plans = Plans(profile(BROKEN))
    plans.see(own=own, bag=bag, now_ms=0)
    done = ticket(ActionKind.EQUIP, TicketState.CONFIRMED, item_id=SPARE)
    assert plans.see(own=own, bag=bag, now_ms=100, tickets=(done,)).halt is None
    assert plans.see(own=own, bag=bag, now_ms=2_500).halt == "weapon_broken"


ELEMENTS: dict[str, Any] = {
    "equip_rules": [
        {"name": "打水屬", "target_elements": ["水"], "right_hand": FIRE_BOW},
        {"name": "平常", "right_hand": BOW},
    ]
}


def test_the_first_rule_that_fits_the_target() -> None:
    bag = (weapon(BOW, on=True), weapon(FIRE_BOW))
    wet, dry = monster(element="水"), monster(element="火")
    out = Plans(profile(ELEMENTS)).see(units=(wet,), bag=bag)
    assert args(out)["item_id"] == FIRE_BOW
    for unit in (dry, monster(element=None)):
        assert kind(Plans(profile(ELEMENTS)).see(units=(unit,), bag=bag)) is ActionKind.ATTACK
    worn = (weapon(BOW), weapon(FIRE_BOW, on=True))
    assert args(Plans(profile(ELEMENTS)).see(units=(dry,), bag=worn))["item_id"] == BOW
    race = {"equip_rules": [{"name": "人形", "target_races": ["人形"], "right_hand": FIRE_BOW}]}
    assert kind(Plans(profile(race)).see(units=(monster(race="人形"),), bag=bag)) is ActionKind.EQUIP


def test_the_next_rule_when_the_first_has_nothing_to_put_on() -> None:
    seen: dict[str, Any] = {"units": (monster(element="水"),)}
    out = Plans(profile(ELEMENTS)).see(**seen, bag=(weapon(BOW),))
    assert args(out)["item_id"] == BOW, "no such bow in the bag"
    plans = Plans(profile(ELEMENTS))
    no = rejected(ActionKind.EQUIP, "a", 0, item_id=FIRE_BOW)
    assert args(plans.see(**seen, bag=(weapon(BOW), weapon(FIRE_BOW)), tickets=(no,)))["item_id"] == BOW, "refused"
    # What is on by the first rule stays, though its other hand is empty for want of a shield.
    pair = {"name": "盾", "right_hand": BOW, "left_hand": SHIELD}
    both = {"equip_rules": [pair, {"name": "備用", "right_hand": SPARE}]}
    out = Plans(profile(both)).see(**seen, bag=(weapon(BOW, on=True), weapon(SPARE)))
    assert kind(out) is ActionKind.ATTACK
    # And one that is just being put on is waited for.
    plans = Plans(profile(ELEMENTS))
    done = ticket(ActionKind.EQUIP, TicketState.CONFIRMED, item_id=FIRE_BOW)
    late = plans.see(**seen, bag=(weapon(BOW), weapon(FIRE_BOW)), now_ms=100, tickets=(done,))
    assert kind(late) is ActionKind.ATTACK


def test_no_changing_back_and_forth() -> None:
    plans = Plans(profile(ELEMENTS))
    done = ticket(ActionKind.EQUIP, TicketState.CONFIRMED, item_id=FIRE_BOW)
    worn: dict[str, Any] = {"bag": (weapon(BOW), weapon(FIRE_BOW, on=True)), "units": (monster(element="火"),)}
    early = plans.see(**worn, now_ms=1_000, tickets=(done,))
    assert kind(early) is ActionKind.ATTACK and "秒後再換" in reasons(early)
    assert kind(plans.see(**worn, now_ms=5_100)) is ActionKind.EQUIP


def test_two_that_differ_are_not_guessed_between() -> None:
    twins = (weapon(FIRE_BOW, 1), replace(weapon(FIRE_BOW, 2), fingerprint="other"))
    out = Plans(profile(ELEMENTS)).see(units=(monster(element="水"),), bag=twins)
    assert kind(out) is ActionKind.ATTACK and "無法分辨" in reasons(out)


def test_both_hands() -> None:
    rule = {"equip_rules": [{"name": "盾", "right_hand": BOW, "left_hand": SHIELD}]}
    one_handed = (weapon(BOW, on=True, slots=2), weapon(SHIELD, slots=32))
    assert args(Plans(profile(rule)).see(units=(monster(),), bag=one_handed))["item_id"] == SHIELD
    # The other hand of the same set follows at once, not after the wait between two sets.
    plans = Plans(profile(rule))
    done = ticket(ActionKind.EQUIP, TicketState.CONFIRMED, item_id=BOW)
    second = plans.see(units=(monster(),), bag=one_handed, now_ms=100, tickets=(done,))
    assert args(second)["item_id"] == SHIELD
    two_handed = (weapon(BOW, on=True, slots=34), weapon(SHIELD, slots=32))
    assert "雙手武器" in reasons(Plans(profile(rule)).see(units=(monster(),), bag=two_handed))


def test_a_weapon_for_one_skill() -> None:
    config = {
        "attack_skills": [{"skill": "二連矢", "sp_above": "20%"}],
        "equip_rules": [{"name": "二連矢用", "for_skills": ["二連矢"], "right_hand": FIRE_BOW}],
    }
    seen: dict[str, Any] = {"own": me(ammo_item_id=1750), "units": (monster(),), "skills": (skill(),)}
    bag = (weapon(BOW, on=True), item(1750, 100), weapon(FIRE_BOW))
    assert kind(Plans(profile(config)).see(**seen, bag=bag)) is ActionKind.EQUIP
    # Another set that was put on a moment ago is no reason to cast with it.
    other = ticket(ActionKind.EQUIP, TicketState.CONFIRMED, item_id=SPARE)
    assert kind(Plans(profile(config)).see(**seen, bag=bag, now_ms=100, tickets=(other,))) is ActionKind.EQUIP
    # Said to be on and not on: cast as we are, whatever was put on after it.
    failed = ticket(ActionKind.EQUIP, TicketState.CONFIRMED, item_id=FIRE_BOW)
    after = ticket(ActionKind.EQUIP, TicketState.CONFIRMED, "b", 50, item_id=SPARE)
    assert kind(Plans(profile(config)).see(**seen, bag=bag, now_ms=100, tickets=(failed, after))) is (
        ActionKind.CAST_UNIT
    )
    # Not when the skill would not be used anyway, and no reason to go without it when there is no such weapon.
    assert kind(Plans(profile(config)).see(**{**seen, "own": me(sp=100)}, bag=bag)) is ActionKind.ATTACK
    assert kind(Plans(profile(config)).see(**seen, bag=bag[:2])) is ActionKind.CAST_UNIT


# --- mounts ----------------------------------------------------------------------------------------


def test_the_cash_mount() -> None:
    on = me(mounts=("商城坐騎",))
    allowed = profile({"mount_and_mech": {"dismount_cash_halter_in_combat": True}})
    assert Plans(profile()).see(own=on, units=(monster(),)).halt == "mounted"
    assert Plans(allowed).see(own=on, units=(monster(),)).halt == "mounted"  # nothing to get off with
    plans, reins = Plans(allowed), (item(REINS, 1, 5),)
    assert kind(plans.see(own=on, bag=reins, now_ms=0)) is None
    off = plans.see(own=on, bag=reins, units=(monster(),), now_ms=100)
    assert kind(off) is ActionKind.USE_ITEM and args(off)["index"] == 5
    # It works both ways: never a second time before the first shows.
    used = ticket(ActionKind.USE_ITEM, TicketState.CONFIRMED, created_ms=100, item_id=REINS)
    assert kind(plans.see(own=on, bag=reins, units=(monster(),), now_ms=300, tickets=(used,))) is None
    assert kind(plans.see(bag=reins, units=(monster(),), now_ms=600)) is ActionKind.ATTACK
    plans, now, halted = Plans(allowed), 200, None
    for name in "abc":
        no = rejected(ActionKind.USE_ITEM, name, item_id=REINS)
        halted = plans.see(own=on, bag=reins, units=(monster(),), now_ms=now, tickets=(no,))
        now += 100
    assert halted is not None and halted.halt == "mounted"


def test_off_the_warg_only_for_a_skill_that_is_due() -> None:
    config = {
        "attack_skills": [{"skill": "二連矢", "forbid_mount": ["騎狼"], "sp_above": "20%"}],
        "mount_and_mech": {"warg_policy": "dismount_for_bow_skills"},
    }
    seen: dict[str, Any] = {"units": (monster(),), "skills": (skill(), spell(RIDER, SkillTarget.SELF))}
    riding = me(mounts=("騎狼",))
    plans = Plans(profile(config))
    off = plans.see(**seen, own=riding, now_ms=100)
    assert args(off)["skill_id"] == RIDER and args(off)["target"] == "self"
    # The skill works both ways: never a second time before the first shows.
    cast = ticket(ActionKind.CAST_UNIT, TicketState.CONFIRMED, created_ms=100, skill_id=RIDER)
    assert kind(plans.see(**seen, own=riding, now_ms=300, tickets=(cast,))) is None
    assert args(plans.see(**seen, now_ms=600))["skill_id"] == skill().skill_id
    unlearned = Plans(profile(config)).see(units=(monster(),), skills=(skill(),), own=riding)
    assert kind(unlearned) is ActionKind.ATTACK
    assert kind(Plans(profile(config)).see(**seen, own=me(mounts=("騎狼",), sp=100))) is ActionKind.ATTACK
    keep = {**config, "mount_and_mech": {"warg_policy": "keep"}}
    assert kind(Plans(profile(keep)).see(**seen, own=riding)) is ActionKind.ATTACK
    assert kind(Plans(profile(config)).see(**seen)) is ActionKind.CAST_UNIT


def test_the_warg_is_called_once_and_never_with_a_falcon() -> None:
    called: dict[str, Any] = {
        "bag": (item(mounts.FLUTE, 1, 5),),
        "skills": (spell(mounts.CALL, SkillTarget.SELF), spell(mounts.STRIKE)),
    }
    plans = Plans(profile())
    call = plans.see(**called, own=me(warg=False, falcon=False), now_ms=100)
    assert args(call)["skill_id"] == mounts.CALL and args(call)["target"] == "self"
    # Called again it goes away: not while it has not shown yet, nor when it is there.
    cast = ticket(ActionKind.CAST_UNIT, TicketState.CONFIRMED, created_ms=100, skill_id=mounts.CALL)
    for own in (me(warg=False), me(warg=True)):
        assert kind(plans.see(**called, own=own, now_ms=300, tickets=(cast,))) is not ActionKind.CAST_UNIT
    # The falcon goes first. An older client does not tell of the warg: then it is not called.
    assert kind(Plans(profile()).see(**called, own=me(warg=False, falcon=True))) is ActionKind.DISMOUNT
    for own in (me(warg=None, falcon=True), me(warg=True, falcon=True)):
        assert kind(Plans(profile()).see(**called, own=own)) not in (ActionKind.CAST_UNIT, ActionKind.DISMOUNT)
    assert kind(Plans(profile()).see(**(called | {"bag": ()}), own=me(warg=False))) is not ActionKind.CAST_UNIT


def test_fuel_and_heat() -> None:
    config = {
        "attack_skills": [{"skill": 2261}, {"skill": 2256}],
        "mount_and_mech": {"min_fuel": 10},
    }
    guns = (skill(2261), skill(2256))
    seen: dict[str, Any] = {"units": (monster(),), "skills": guns}
    mado, balls = me(mounts=("魔導機甲",), ammo_item_id=18000), item(18000, 100)
    full = Plans(profile(config)).see(**seen, own=mado, bag=(item(6146, 10), balls))
    assert args(full)["skill_id"] == 2261
    low = Plans(profile(config)).see(**seen, own=mado, bag=(item(6146, 9), balls))
    assert args(low)["skill_id"] == 2256 and "燃料剩 9 個" in reasons(low)
    # Being hit heats it up, our own skills do not: they go on unless the player wants otherwise.
    too_hot: dict[str, Any] = {**seen, "own": replace(mado, statuses=(373,)), "bag": (item(6146, 10), balls)}
    assert args(Plans(profile(config)).see(**too_hot))["skill_id"] == 2261
    careful = {**config, "mount_and_mech": {"pause_heat_skills_when_overheated": True}}
    hot = Plans(profile(careful)).see(**too_hot)
    assert kind(hot) is ActionKind.ATTACK and "過熱" in reasons(hot)


def test_a_madogear_is_repaired_with_what_is_in_the_bag() -> None:
    config = {"mount_and_mech": {"auto_repair_below": "50%"}}
    seen: dict[str, Any] = {"skills": (spell(2275, SkillTarget.FRIEND, name="修復"),)}
    hurt, kit = me(mounts=("魔導機甲",), hp=499), item(2807)

    def see(*bag: Any, own: Any = hurt) -> Any:
        return Plans(profile(config)).see(**seen, own=own, bag=bag)

    best = see(kit, item(12394), item(12393))
    assert args(best) == {"skill_id": 2275, "level": 5, "target": "self"}
    assert best.intent is not None and best.intent.label == "修復 Lv5"
    # Each level takes its own material.
    assert args(see(kit, item(12393)))["level"] == 4 and args(see(kit, item(12392)))["level"] == 2
    for bag in ((kit,), (item(12394),)):
        none = see(*bag)
        assert kind(none) is None and "修復工具組" in reasons(none)
    # Out of the suit it does nothing.
    assert kind(see(kit, item(12394), own=me(hp=499))) is None


# --- companions ------------------------------------------------------------------------------------

CARE: dict[str, Any] = {
    "companions": {
        "pet": {"auto_feed": True, "feed_hunger_below": 25},
        "homunculus": {"auto_feed": True, "feed_hunger_below": 18, "rest_hp_below": "90%"},
    }
}
FOOD, LEAF = 531, 912
HOMUN = HelperState("70:1", "莉芙", 50, 1000, 1000, 100, 100, True, False, LEAF)


def test_feeding() -> None:
    plans = Plans(profile(CARE))
    hungry = PetState("波利", 24, 500, FOOD)
    bag = (item(FOOD, 3),)
    assert kind(plans.see(pet=hungry, bag=bag, now_ms=0)) is ActionKind.PET_FEED
    fed = ticket(ActionKind.PET_FEED, TicketState.CONFIRMED)
    # The hunger shown lags behind the meal.
    assert kind(plans.see(pet=hungry, bag=bag, now_ms=100, tickets=(fed,))) is None
    assert kind(plans.see(pet=replace(hungry, hunger=25), bag=bag, now_ms=9_000)) is None
    assert kind(plans.see(pet=hungry, bag=bag, now_ms=9_100)) is ActionKind.PET_FEED
    homun = Plans(profile(CARE)).see(homunculus=replace(HOMUN, hunger=17), bag=(item(LEAF),))
    assert kind(homun) is ActionKind.HOMUNCULUS_FEED


@pytest.mark.parametrize(
    ("pet", "bag", "why"),
    [
        (PetState("波利", None, 500, FOOD), (item(FOOD),), "飢餓度未知"),
        (PetState("波利", 5, 500, None), (item(FOOD),), "不知道牠吃什麼"),
        (PetState("波利", 5, 500, FOOD), (), "背包沒有牠吃的飼料（物品編號 531）"),
    ],
)
def test_no_feeding_on_a_guess(pet: PetState, bag: Any, why: str) -> None:
    out = Plans(profile(CARE)).see(pet=pet, bag=bag)
    assert kind(out) is None and why in reasons(out)


def test_a_meal_with_an_unknown_end_is_not_given_twice() -> None:
    lost = ticket(ActionKind.PET_FEED, TicketState.UNKNOWN)
    out = Plans(profile(CARE)).see(
        pet=PetState("波利", 5, 500, FOOD), bag=(item(FOOD),), open_tickets=(lost,), now_ms=60_000
    )
    assert kind(out) is None and "結果不明" in reasons(out)


def test_calling_the_homunculus_back() -> None:
    weak = replace(HOMUN, hp=899)
    plans = Plans(profile(CARE))
    assert "沒有學安息" in reasons(plans.see(homunculus=weak, now_ms=0))
    book = (spell(244, SkillTarget.SELF),)
    assert kind(plans.see(homunculus=weak, skills=book, now_ms=100)) is ActionKind.HOMUNCULUS_REST
    no = rejected(ActionKind.HOMUNCULUS_REST, "a", 100)
    assert kind(plans.see(homunculus=weak, skills=book, now_ms=200, tickets=(no,))) is None
    assert kind(plans.see(homunculus=weak, skills=book, now_ms=290_000)) is None
    # The server refuses it below 80%.
    dying = Plans(profile(CARE)).see(homunculus=replace(HOMUN, hp=799), skills=book)
    assert kind(dying) is None and "低於 80%" in reasons(dying)
    assert kind(Plans(profile(CARE)).see(homunculus=replace(HOMUN, hp=800), skills=book)) is ActionKind.HOMUNCULUS_REST
    for gone in (replace(weak, alive=False), replace(weak, vaporized=True), replace(weak, vaporized=None)):
        assert kind(Plans(profile(CARE)).see(homunculus=gone, skills=book)) is None


def test_companions_hit_what_we_hit_and_nothing_forbidden() -> None:
    monsters = {"monsters": {"ignore_list": ["綠草"]}}
    target, plant = monster(attacking_us=True), monster("20:1", (104, 100), 1080)
    seen: dict[str, Any] = {"units": (target, plant), "homunculus": HOMUN}
    out = Plans(profile(CARE, **monsters)).see(**seen, events=(damage("70:1", "20:1"),))
    assert args(out) == {"which": "homunculus", "target": "10:1"} and "綠草" in str(out.intent)
    joined = Plans(profile(CARE, **monsters)).see(**seen, events=(damage("70:1", "10:1"),))
    assert kind(joined) is ActionKind.ATTACK
    alone = Plans(profile(CARE, **monsters)).see(units=(plant,), homunculus=HOMUN, events=(damage("70:1", "20:1"),))
    assert kind(alone) is None and "沒有可以改打的目標" in reasons(alone)
    # Said once, not in every frame.
    plans = Plans(profile(CARE, **monsters))
    plans.see(**seen, now_ms=0)
    told = ticket(ActionKind.COMPANION_ATTACK, TicketState.CONFIRMED, which="homunculus", target="10:1")
    assert kind(plans.see(**seen, now_ms=100, tickets=(told,))) is ActionKind.ATTACK
    soldier = replace(HOMUN, key="71:1", vaporized=None)
    assert args(Plans(profile(CARE)).see(units=(target,), mercenary=soldier))["which"] == "mercenary"
    # Told not to mind: it still joins in, but what it hits already it may finish.
    lax = {"companions": {**CARE["companions"], "homunculus": {"auto_feed": True, "sync_ignore_monsters": False}}}
    assert kind(Plans(profile(lax, **monsters)).see(**seen)) is ActionKind.COMPANION_ATTACK
    busy = Plans(profile(lax, **monsters)).see(**seen, events=(damage("70:1", "20:1"),))
    assert kind(busy) is ActionKind.ATTACK
    # Nobody asked for the right to command companions.
    assert kind(Plans(profile(**monsters)).see(**seen)) is ActionKind.ATTACK
    # Said by itself it does not hang on the feeding.
    yes, no = {"companions": {"fight_along": True}}, {"companions": {**CARE["companions"], "fight_along": False}}
    assert kind(Plans(profile(yes, **monsters)).see(**seen)) is ActionKind.COMPANION_ATTACK
    assert kind(Plans(profile(no, **monsters)).see(**seen)) is ActionKind.ATTACK


# --- the cart --------------------------------------------------------------------------------------

CART: dict[str, Any] = {
    "items": {
        "cart": {
            "enabled": True,
            "refill_to_bag": {"白色藥水": {"bag_min": 5, "bag_keep": 20}},
            "put_loot_when_bag_weight_above": 48,
        }
    }
}


def test_supplies_out_of_the_cart() -> None:
    seen: dict[str, Any] = {"has_cart": True, "cart": (item(WHITE, 100, 7, unit_weight=150),)}
    few = (item(WHITE, 4),)
    out = Plans(profile(**CART)).see(**seen, bag=few)
    assert args(out) == {"index": 7, "item_id": WHITE, "fingerprint": "504-0", "amount": 16}
    assert kind(out) is ActionKind.CART_TAKE
    assert kind(Plans(profile(**CART)).see(**seen, bag=(item(WHITE, 5),))) is None
    # Only as much as can be carried.
    assert args(Plans(profile(**CART)).see(**seen, bag=few, own=me(weight=8_000)))["amount"] == 3
    assert "太重" in reasons(Plans(profile(**CART)).see(**seen, bag=few, own=me(weight=8_400)))
    empty = Plans(profile(**CART)).see(has_cart=True, cart=(), bag=few)
    assert "手推車裡沒有" in reasons(empty)
    for has in (None, False):
        assert kind(Plans(profile(**CART)).see(has_cart=has, bag=few)) is None
    attacked = Plans(profile(**CART)).see(**seen, bag=few, units=(monster(attacking_us=True),))
    assert kind(attacked) is ActionKind.ATTACK


def test_loot_into_the_cart_and_nothing_else() -> None:
    things = (
        item(909, 50, 1, category="material", unit_weight=10),
        item(WHITE, 100, 2, category="healing", unit_weight=150),
        item(1201, 1, 3, category="equipment", unit_weight=400),
        item(910, 80, 4, category="material", unit_weight=10, favorite=True),
        item(ARROW, 200, 5, category="ammo", unit_weight=1),
    )
    seen: dict[str, Any] = {"has_cart": True, "cart": (), "bag": things}
    heavy = me(weight=4_900)
    out = Plans(profile(**CART)).see(**seen, own=heavy)
    assert kind(out) is ActionKind.CART_PUT
    assert args(out) == {"index": 1, "item_id": 909, "fingerprint": "909-0", "amount": 50}
    assert kind(Plans(profile(**CART)).see(**seen, own=me(weight=4_800))) is None
    # A thing picked up in this run is loot, whatever its kind.
    rest = {**seen, "bag": things[1:]}
    assert kind(Plans(profile(**CART)).see(**rest, own=heavy)) is None
    found = Plans(profile(**CART), {"collected:1201": 1}).see(**rest, own=heavy)
    assert args(found)["item_id"] == 1201


def test_what_the_quest_wants_is_at_hand(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: the one ore for the blacksmith went into the cart, so off we were for another, again and again."""
    ore = SimpleNamespace(item=909, count=2, name="鐵礦石")
    step, kept = SimpleNamespace(items=(ore,)), frozenset({909})
    monkeypatch.setattr(cart, "progress", SimpleNamespace(keeps=lambda s: kept, due=lambda s: step))
    one, other = (item(i, 1, 1, category="material", unit_weight=10) for i in (909, 910))
    full: dict[str, Any] = {"has_cart": True, "own": me(weight=4_900)}
    assert kind(Plans(profile(**CART)).see(**full, cart=(), bag=(one,))) is None
    assert kind(Plans(profile(**CART)).see(**full, cart=(), bag=(other,))) is ActionKind.CART_PUT
    out = Plans(profile(**CART)).see(**full, cart=(item(909, 5, 7, unit_weight=10),), bag=(one,))
    assert kind(out) is ActionKind.CART_TAKE and args(out)["amount"] == 1


def test_too_heavy_is_no_reason_to_pause_while_the_cart_takes_it() -> None:
    plans = Plans(profile(**CART))
    seen: dict[str, Any] = {
        "has_cart": True,
        "cart": (),
        "bag": tuple(item(909 + i, 400, 1 + i, category="material", unit_weight=10) for i in range(2)),
        "own": me(weight=9_500),
    }
    assert kind(plans.see(**seen, now_ms=0)) is ActionKind.CART_PUT
    moving = ticket(ActionKind.CART_PUT, TicketState.QUEUED, item_id=909)
    assert plans.see(**seen, now_ms=100, open_tickets=(moving,)).halt is None
    # Nothing left to put away: now it is.
    assert plans.see(**{**seen, "bag": ()}, now_ms=2_000).halt == "overweight"


def test_a_full_cart_is_left_alone_for_a_while() -> None:
    plans = Plans(profile(**CART))
    seen: dict[str, Any] = {
        "has_cart": True,
        "cart": (),
        "bag": (item(909, 50, 1, category="material", unit_weight=10),),
        "own": me(weight=4_900),
    }
    assert kind(plans.see(**seen, now_ms=0)) is ActionKind.CART_PUT
    no = rejected(ActionKind.CART_PUT, "a", 0, "Overweight", item_id=909)
    out = plans.see(**seen, now_ms=100, tickets=(no,))
    assert kind(out) is None and "負重過高" in reasons(out)
    assert kind(plans.see(**seen, now_ms=29_000)) is None


# --- points ----------------------------------------------------------------------------------------

PLAN: dict[str, Any] = {
    "growth_plan": {
        "enabled": True,
        "stat_targets": [{"stat": "dex", "until": 30}, {"stat": "agi", "until": 20}],
        "skill_targets": [{"skill": "二連矢", "level": 5}, {"skill": "心神凝聚", "level": 3}],
    }
}


def grown(dex: int = 10, agi: int = 1, points: int | None = 10, skills: int | None = 0) -> Any:
    return me(stats={"dex": (dex, 0, 3), "agi": (agi, 0, 2)}, status_points=points, skill_points=skills)


def test_stats_in_the_order_written() -> None:
    plans = Plans(profile(PLAN))
    # As many as the points pay for: two at 3 are 6, and the third is not to be had for 4.
    assert args(plans.see(own=grown(points=8), now_ms=0)) == {"stat": "dex", "amount": 2}
    done = ticket(ActionKind.ALLOCATE_STAT, TicketState.CONFIRMED, stat="dex", amount=2)
    assert kind(plans.see(own=grown(points=8), now_ms=100, tickets=(done,))) is None
    # The game shows it now: no need to wait any longer.
    assert args(plans.see(own=grown(12, points=300), now_ms=200)) == {"stat": "dex", "amount": 18}
    assert args(plans.see(own=grown(27, points=300), now_ms=3_000)) == {"stat": "dex", "amount": 3}
    assert args(plans.see(own=grown(30), now_ms=5_000))["stat"] == "agi"
    # Saving up for the first: the cheaper one does not jump the queue.
    assert kind(plans.see(own=grown(points=2), now_ms=9_000)) is None
    assert kind(plans.see(own=grown(points=None), now_ms=9_100)) is None


def test_many_points_are_spent_before_setting_out() -> None:
    """A new fourth job with 4151 points and bare stats went to its hunting ground first."""
    weak = {"stats": {"dex": (10, 0, 3), "agi": (1, 0, 2)}, "skill_points": 0, "hp": 100}
    potions = (item(WHITE, 5, 1),)
    plan = {**PLAN, "recovery_items": [{"item": "白色藥水", "hp_below": "50%"}]}
    few = Plans(profile(plan)).see(own=me(**weak, status_points=9), bag=potions)
    assert kind(few) is ActionKind.USE_ITEM
    many = Plans(profile(plan)).see(own=me(**weak, status_points=900), bag=potions)
    assert args(many) == {"stat": "dex", "amount": 20}


def test_nobody_sets_out_before_the_points_are_settled() -> None:
    open_one = ticket(ActionKind.ALLOCATE_STAT, TicketState.SENT, stat="dex", amount=2)
    assert kind(Plans(profile(PLAN)).see(own=grown(points=8), tickets=(open_one,))) is None


def test_skills_in_the_order_written() -> None:
    own = grown(30, 20, skills=1)
    book = (skill(STRAFE, level=4, upgradable=True), spell(45, level=0, upgradable=True))
    assert args(Plans(profile(PLAN)).see(own=own, skills=book)) == {"skill_id": STRAFE}
    learned = (skill(STRAFE, level=5), book[1])
    assert args(Plans(profile(PLAN)).see(own=own, skills=learned)) == {"skill_id": 45}
    locked_out = Plans(profile(PLAN)).see(own=own, skills=(skill(STRAFE, level=4, upgradable=False), book[1]))
    assert kind(locked_out) is None and "現在的職業學不到" in reasons(locked_out)
    assert kind(Plans(profile(PLAN)).see(own=grown(30, 20), skills=book)) is None


def built(config: dict[str, Any] | None = None) -> Plans:
    bow = Build("獵鷹", (("dex", 30), ("agi", 20)), ((STRAFE, 5, "二連矢"), (45, 3, "心神凝聚"), (47, 1, "箭雨")))
    return Plans(replace(profile({"build": "自動", **(config or {})}), builds={11: bow}))


def test_the_build_of_the_job_spends_the_points() -> None:
    assert args(built().see(own=grown())) == {"stat": "dex", "amount": 3}
    assert args(built().see(own=grown(30)))["stat"] == "agi"
    own = grown(30, 20, skills=1)
    book = (skill(STRAFE, level=4, upgradable=True), spell(45, level=0, upgradable=True))
    assert args(built().see(own=own, skills=book)) == {"skill_id": STRAFE}
    # Another job, of which the table says nothing.
    assert kind(built().see(own=replace(own, job_id=4_300), skills=book)) is None


def test_a_novice_spends_the_points_for_the_job_to_come() -> None:
    novice, archer = (
        Build("初學者", (("vit", 9),), ((1, 9, "基本技能"),)),
        Build("獵鷹", (("dex", 30),), ((1, 9, "基本技能"),)),
    )
    own = replace(grown(), job_id=0, stats={"dex": (1, 0, 2), "vit": (1, 0, 2)})
    for change, stat in (([], "vit"), ([{"to": "弓箭手"}], "dex")):
        settings = replace(profile({"build": "自動", "job_change": change}), builds={0: novice, 3: archer})
        assert args(Plans(settings).see(own=own))["stat"] == stat


@pytest.mark.parametrize(("to", "job"), [("忍者", 25), ("槍手", 24), ("超級初學者", 23), ("跆拳", 4046)])
def test_also_for_the_jobs_whose_quest_is_the_players(to: str, job: int) -> None:
    novice, wanted = Build("初學者", (("vit", 9),), ()), Build("那個職業", (("dex", 30),), ())
    own = replace(grown(), job_id=0, stats={"dex": (1, 0, 2), "vit": (1, 0, 2)})
    settings = replace(profile({"build": "自動", "job_change": [{"to": to}]}), builds={0: novice, job: wanted})
    assert args(Plans(settings).see(own=own))["stat"] == "dex"


def test_a_skill_that_is_closed_does_not_stop_the_rest_of_the_build() -> None:
    own = grown(30, 20, skills=1)
    book = (skill(STRAFE, level=4, upgradable=False), spell(45, level=0, upgradable=True))
    assert args(built().see(own=own, skills=book)) == {"skill_id": 45}
    assert kind(built().see(own=replace(own, skill_points=0), skills=book)) is None


def test_a_fourth_job_learns_its_own_skills_before_it_fills_old_gaps() -> None:
    build = Build("火", (), ((87, 10, "冰刃之牆"), (5228, 3, "雙手杖使用熟練度"), (5220, 5, "靈魂連擊")))
    book = (spell(87, level=3, upgradable=True), spell(5228, level=0, upgradable=True), spell(5220, upgradable=False))
    for job_id, wanted in ((4255, 5228), (4055, 87)):
        settings = replace(profile({"build": "自動"}), builds={job_id: build})
        own = replace(grown(30, 20, skills=1), job_id=job_id, base_level=200)
        assert args(Plans(settings).see(own=own, skills=book)) == {"skill_id": wanted}
    learned = (book[0], spell(5228, level=3), spell(5220, level=0, upgradable=False))
    own = replace(own, job_id=4255)
    settings = replace(settings, builds={4255: build})
    assert args(Plans(settings).see(own=own, skills=learned)) == {"skill_id": 87}


def test_points_the_build_has_no_use_for_do_not_stop_a_change_of_job() -> None:
    book = (skill(STRAFE, level=5), spell(45, level=3), spell(47, level=1), spell(46, level=2, upgradable=True))
    book += (spell(48, level=0, upgradable=True),)
    context = PlanContext(frame(own=grown(30, 20, skills=2), skills=book), built().profile, (), Mode.ACTIVE)
    seen = Situation(context, Memory(), [], None, True)
    assert growth.grow(seen) is None and not isinstance(growth.last_points(seen), Intent)
    out = growth.last_points(seen, needed=True)
    assert isinstance(out, Intent) and out.args == {"skill_id": 46}


def test_what_the_player_wrote_goes_before_the_build() -> None:
    mine = {"growth_plan": {"enabled": True, "stat_targets": [{"stat": "agi", "until": 9}]}}
    assert args(built(mine).see(own=grown()))["stat"] == "agi"
    # Only the stats are the player's own here.
    book = (skill(STRAFE, level=4, upgradable=True),)
    assert args(built(mine).see(own=grown(30, 20, skills=1), skills=book)) == {"skill_id": STRAFE}


def test_points_that_no_plan_spends_are_told_once() -> None:
    """A wizard with 885 and 88 points struck with bare hands for seventeen minutes, and nobody said why."""
    own = grown(points=885, skills=88)
    out = Plans(profile({})).see(own=own)
    told = [rule for rule in out.skipped if rule.loud]
    assert [rule.label for rule in told] == ["配點"]
    assert "素質點和技能點" in told[0].reason and "build: 自動" in told[0].reason
    # The same words after the next level: the controller tells what it has not told yet.
    later = Plans(profile({})).see(own=replace(own, status_points=901))
    assert [rule.reason for rule in later.skipped if rule.loud] == [told[0].reason]
    only = Plans(profile({})).see(own=grown(points=0, skills=88))
    assert next(rule.reason for rule in only.skipped if rule.loud).startswith("還有很多技能點")
    for plans, mine in ((Plans(profile({})), grown(points=9, skills=1)), (Plans(profile(PLAN)), own), (built(), own)):
        assert not [rule for rule in plans.see(own=mine).skipped if rule.loud and rule.label == "配點"]


def test_the_points_of_the_last_level_are_spent_before_the_run_ends() -> None:
    plans = Plans(profile({**PLAN, "goal": {"job_level": 10}}))
    before = {"stats": {"dex": (30, 0, 3), "agi": (20, 0, 2)}, "status_points": 0}
    up = me(**before, job_level=10, skill_points=1)
    book = (skill(STRAFE, level=4, upgradable=True), spell(45, level=0, upgradable=False))
    assert args(plans.see(own=up, skills=book, now_ms=0)) == {"skill_id": STRAFE}
    sent = ticket(ActionKind.ALLOCATE_SKILL, TicketState.CONFIRMED, skill_id=STRAFE)
    out = plans.see(own=up, skills=book, now_ms=100, tickets=(sent,))
    assert out.halt is None and out.intent is None and "點數" in out.reason
    learned = (skill(STRAFE, level=5), book[1])
    out = plans.see(own=me(**before, job_level=10, skill_points=0), skills=learned, now_ms=2_000)
    assert out.halt == "goal_reached"


def test_a_plan_that_is_far_behind_does_not_keep_the_run_going() -> None:
    plans = Plans(profile({**PLAN, "goal": {"base_level": 5}}))
    halts = []
    for now in range(0, 20_000, 1_600):
        up = replace(grown(points=20), base_level=5)
        halts.append(plans.see(own=up, now_ms=now).halt)
    assert halts.index("goal_reached") == 10  # sixteen seconds


def test_points_are_never_spent_on_a_guess() -> None:
    lost = ticket(ActionKind.ALLOCATE_STAT, TicketState.UNKNOWN, stat="dex", amount=1)
    out = Plans(profile(PLAN)).see(own=grown(), open_tickets=(lost,), now_ms=60_000)
    assert kind(out) is None and "結果不明" in reasons(out)
    assert kind(Plans(profile({"growth_plan": {**PLAN["growth_plan"], "enabled": False}})).see(own=grown())) is None


@pytest.mark.parametrize(("dex", "points", "done"), [(10, 8, False), (12, 2, True), (11, 5, True)])
def test_a_point_that_went_down_with_the_game_is_seen_in_the_character(dex: int, points: int, done: bool) -> None:
    """Nobody can answer for it any more, and all points of the night waited for it."""
    plans = Plans(profile(PLAN))
    asked = plans.see(own=grown(points=8), now_ms=0)
    assert args(asked) == {"stat": "dex", "amount": 2}
    lost = ticket(ActionKind.ALLOCATE_STAT, TicketState.UNKNOWN, "a-1", 0, stat="dex", amount=2)
    # On a line that has gone dead the old values stand for ever: they are no proof.
    for now in (15_000, 600_000):
        out = plans.see(own=grown(points=8), now_ms=now, open_tickets=(lost,))
        assert (out.intent, out.settled) == (None, ())
    gone = replace(lost, reason=GAME_GONE, updated_ms=700_000)
    seen: dict[str, Any] = {"own": grown(dex, points=points), "open_tickets": (gone,)}
    # The same numbers as in the game before: its first login is counted like that of any other.
    for now in (700_100, 705_000):
        out = plans.see(**seen, now_ms=now)
        assert (out.intent, out.settled) == (None, ()), "the new state may still be on its way"
    assert plans.see(**seen, now_ms=730_000).settled == (("a-1", done),)
    after = plans.see(own=seen["own"], now_ms=730_100)
    if points >= 3:
        assert args(after) == {"stat": "dex", "amount": points // 3}


def test_a_skill_point_that_went_down_with_the_game_is_seen_in_the_skills() -> None:
    plans, own = Plans(profile(PLAN)), grown(30, 20, skills=1)
    assert args(plans.see(own=own, skills=(skill(STRAFE, level=3, upgradable=True),), now_ms=0)) == {"skill_id": STRAFE}
    gone = ticket(ActionKind.ALLOCATE_SKILL, TicketState.UNKNOWN, "a-1", 0, skill_id=STRAFE)
    gone = replace(gone, reason=GAME_GONE)
    for now in (10_000, 40_000):
        out = plans.see(own=own, skills=(), now_ms=now, open_tickets=(gone,))
        assert (out.intent, out.settled) == (None, ()), "the skills are not there yet"
    learned = (skill(STRAFE, level=4, upgradable=True),)
    assert plans.see(own=own, skills=learned, now_ms=41_000, open_tickets=(gone,)).settled == (("a-1", True),)


def test_traits_have_points_and_an_order_of_their_own() -> None:
    targets = [{"stat": "dex", "until": 30}, {"stat": "pow", "until": 5}, {"stat": "con", "until": 5}]
    plan = {"growth_plan": {"enabled": True, "stat_targets": targets}}
    assert "四轉才有" in reasons(Plans(profile(plan)).see(own=grown(points=2)))
    basic = {"dex": (10, 0, 3)}
    fourth = me(stats={**basic, "pow": (2, 0, 1), "con": (0, 0, 1)}, status_points=2, trait_points=4)
    # Saving up for a basic stat does not hold up the traits, which are paid from another purse.
    assert args(Plans(profile(plan)).see(own=fourth)) == {"stat": "pow", "amount": 3}
    done = replace(fourth, stats={**basic, "pow": (5, 0, 1), "con": (0, 0, 1)})
    assert args(Plans(profile(plan)).see(own=done)) == {"stat": "con", "amount": 4}
    assert kind(Plans(profile(plan)).see(own=replace(fourth, trait_points=0))) is None


def test_a_potion_of_speed_is_drunk_for_the_fight() -> None:
    """The better one, once: the effect shows a moment later. Not without a monster, and not over a better effect."""
    settings = profile({"combat": {"basic_attack_fallback": True}}, items={"boosts": {"enabled": True}})
    bag = (item(645, 2), item(656, 1))
    knight = {"job_id": 7, "base_level": 60, "statuses": ()}
    near = (monster("10:1", (101, 100)),)
    plans = Plans(settings)
    assert kind(Plans(settings).see(own=me(**knight), bag=bag)) is not ActionKind.USE_ITEM
    assert args(plans.see(own=me(**knight), bag=bag, units=near, now_ms=0))["item_id"] == 656
    for status in (38, 39):
        faster = Plans(settings).see(own=me(**{**knight, "statuses": (status,)}), bag=bag, units=near)
        assert kind(faster) is not ActionKind.USE_ITEM
    slower = Plans(settings).see(own=me(**{**knight, "statuses": (37,)}), bag=bag, units=near)
    assert args(slower)["item_id"] == 656


@pytest.mark.parametrize(("element", "cast"), [("不死", True), ("無", False), (None, False)])
def test_heal_hurts_the_undead_and_nothing_else(element: str | None, cast: bool) -> None:
    fight = {"attack_skills": [{"skill": 28, "level": 5}], "combat": {"basic_attack_fallback": True}}
    zombie = monster("10:1", (103, 100), element=element)
    out = Plans(profile(fight)).see(units=(zombie,), skills=(spell(),))
    assert (kind(out) is ActionKind.CAST_UNIT) is cast, reasons(out)


def test_who_can_heal_does_so_on_the_way_and_keeps_the_potions() -> None:
    """Seen live: an acolyte with all its SP walked home at 5% of its HP, the potions long gone."""
    white = {"item": WHITE, "hp_below": "60%", "keep_at_least": 0}
    heals = {"buffs": [{"skill": 28, "level": 5, "hp_below": "75%"}], "recovery_items": [white]}
    plan = profile({**heals, "lock_map": {"map": "prt_fild08"}})
    way = ticket(ActionKind.NAVIGATE, map="prt_fild08", x=0, y=0, max_zeny=0)
    hurt = me(map="prt_gate", hp=500, max_hp=1000)
    heal = (spell(target=SkillTarget.SELF),)
    bag = (item(WHITE, 5),)
    plans = Plans(plan)
    # The walk is ended first, then it is cast.
    walking = plans.see(own=hurt, skills=heal, bag=bag, open_tickets=(way,), now_ms=0)
    assert kind(walking) is ActionKind.CANCEL_NAVIGATION, reasons(walking)
    out = plans.see(own=hurt, skills=heal, bag=bag, now_ms=200)
    assert args(out).get("skill_id") == 28, (out.intent, reasons(out))
    # Chased, the potion is quicker; without any we stop now and then, and walk on in between.
    near = {"own": hurt, "skills": heal, "units": (monster("10:1", (101, 100), attacking_us=True),)}
    assert kind(Plans(plan).see(**near, bag=bag)) is ActionKind.USE_ITEM
    chased, near = Plans(plan), {**near, "bag": ()}
    assert args(chased.see(**near, now_ms=0))["skill_id"] == 28
    done = ticket(ActionKind.CAST_UNIT, TicketState.CONFIRMED, skill_id=28, level=5, target="self")
    assert kind(chased.see(**near, now_ms=900, tickets=(done,))) is ActionKind.NAVIGATE
    assert args(chased.see(**near, now_ms=4_500))["skill_id"] == 28
    healthy = replace(hurt, hp=900)
    assert kind(Plans(plan).see(own=healthy, skills=heal, bag=bag)) is ActionKind.NAVIGATE
