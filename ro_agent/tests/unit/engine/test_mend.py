"""Up again at the save point: HP first, then the way back."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

import pytest
from engine_fakes import RED, Plans, item, me, monster, profile, ticket
from fight_fakes import HEAL, args, kind, spell

from ro_agent.engine.types import ActionKind, Decision, Epochs, SkillState, SkillTarget, TicketState

FIELD: dict[str, Any] = {"lock_map": {"map": "prt_fild08", "center": [100, 100], "radius": [20, 20]}}
BACK: dict[str, Any] = {"safety": {"on_death": "respawn"}, **FIELD}
SIT = {"sit_auto": {"enabled": True, "hp_enter": "45%", "hp_exit": "85%"}}
RED_BELOW = {"recovery_items": [{"item": "紅色藥水", "hp_below": "60%", "cooldown_sec": 0}]}
HEALS = {"buffs": [{"skill": HEAL, "hp_below": "50%", "use_learned_max": True}]}
SPELL = spell(HEAL, SkillTarget.FRIEND)


class Risen:
    """Killed on the hunting ground and just up again in Prontera."""

    def __init__(self, config: dict[str, Any], **more: Any) -> None:
        self.plans, self.more = Plans(profile({**BACK, **config})), more
        self.plans.see(own=me(hp=0, alive=False), now_ms=0)
        sent = ticket(ActionKind.RESPAWN)
        self.plans.see(own=me(hp=0, alive=False), now_ms=100, open_tickets=(sent,))
        self.first: dict[str, Any] = {"tickets": (replace(sent, state=TicketState.CONFIRMED),)}

    def at(self, now_ms: int, hp: int = 5, own: dict[str, Any] | None = None, **more: Any) -> Decision:
        first, self.first = self.first, {}
        seen = {"map": "prontera", "hp": hp, **(own or {})}
        there = Epochs(session=1, map=2, control=1)
        return self.plans.see(own=me(**seen), now_ms=now_ms, epochs=there, **{**first, **self.more, **more})


def leaves(decision: Decision) -> bool:
    return kind(decision) is ActionKind.NAVIGATE


def test_with_enough_hp_we_go_at_once() -> None:
    assert leaves(Risen({**SIT, **RED_BELOW}).at(200, 700))


def test_we_sit_up_to_the_value_of_the_settings() -> None:
    # Sitting goes before the potions, which are for the fights.
    risen = Risen({**SIT, **RED_BELOW}, bag=(item(RED, 10),))
    down = risen.at(200)
    assert kind(down) is ActionKind.SET_SITTING and args(down) == {"sitting": True}
    for now, hp in ((1_000, 20), (400_000, 500), (500_000, 840)):
        rests = risen.at(now, hp, {"sitting": True})
        assert rests.intent is None and "休息到 85%" in rests.reason
    up = risen.at(600_000, 850, {"sitting": True})
    assert kind(up) is ActionKind.SET_SITTING and args(up) == {"sitting": False}
    assert leaves(risen.at(601_000, 850))


def test_potions_when_sitting_is_switched_off() -> None:
    risen = Risen(RED_BELOW, bag=(item(RED, 10),))
    assert args(risen.at(200))["item_id"] == RED
    assert args(risen.at(1_000, 590))["item_id"] == RED
    assert leaves(risen.at(2_000, 610))


@pytest.mark.parametrize("reason", ["Dead", "StaleEpoch: mapEpoch is 157", "StaleRevision"])
def test_a_potion_that_came_to_nothing_as_we_died_is_drunk_after_it(reason: str) -> None:
    """Seen live: the potion of the last moment was refused, for its drinker was dead. It was left alone for two
    seconds, "nothing to drink" ended the healing, and with forty potions a wanderer went back with 2 HP, to die."""
    risen = Risen(RED_BELOW, bag=(item(RED, 40),))
    asked = ticket(ActionKind.USE_ITEM, TicketState.REJECTED, "u-1", 0, item_id=RED, index=RED, amount=1)
    decision = risen.at(200, tickets=(*risen.first["tickets"], replace(asked, reason=reason)))
    assert kind(decision) is ActionKind.USE_ITEM and args(decision)["item_id"] == RED


def test_a_potion_voided_just_now_is_waited_for() -> None:
    risen = Risen(RED_BELOW, bag=(item(RED, 40),))
    voided = ticket(ActionKind.USE_ITEM, TicketState.REJECTED, "u-1", 150, item_id=RED, index=RED, amount=1)
    first = risen.at(200, tickets=(*risen.first["tickets"], replace(voided, reason="StaleEpoch: mapEpoch is 157")))
    assert first.intent is None and first.halt is None
    assert args(risen.at(400))["item_id"] == RED


def test_our_own_healing_goes_first() -> None:
    risen = Risen({**SIT, **RED_BELOW, **HEALS}, bag=(item(RED, 10),), skills=(SPELL,))
    heals = risen.at(200)
    done = ticket(kind(heals), TicketState.CONFIRMED, "h-1", 200, **args(heals))
    # The next one is not ready yet: no potion and no sitting down for that moment.
    soon = risen.at(700, 200, {"global_ready_at_ms": 1_200}, tickets=(done,))
    assert soon.intent is None and soon.halt is None
    assert kind(risen.at(1_300, 200)) is ActionKind.CAST_UNIT


def test_without_sp_for_it_we_sit() -> None:
    risen = Risen({**SIT, **HEALS}, skills=(SPELL,))
    assert args(risen.at(200, own={"sp": 5})) == {"sitting": True}
    # Enough SP again while sitting: up, and heal.
    assert args(risen.at(9_000, own={"sp": 100, "sitting": True})) == {"sitting": False}
    assert kind(risen.at(9_500, own={"sp": 100})) is ActionKind.CAST_UNIT


def test_with_nothing_at_all_we_wait_but_not_for_ever() -> None:
    risen = Risen(RED_BELOW)
    waits = risen.at(200)
    assert waits.intent is None and waits.halt is None and "等自然回復，最多 5 分鐘" in waits.reason
    assert risen.at(300_000, 100).intent is None
    late = risen.at(300_000 + 200, 100)
    assert leaves(late) and "等了 5 分鐘，HP 10% 仍不夠" in late.reason
    # Up in time: no more is said about it.
    healed = Risen(RED_BELOW)
    healed.at(200)
    on = healed.at(5_000, 600)
    assert leaves(on) and "仍不夠" not in on.reason


def test_what_is_not_in_the_bag_is_nothing_to_wait_for() -> None:
    """Seen live: 51 % is enough for the settings to hunt on, but an archer without a potion stood for five minutes."""
    assert leaves(Risen({**SIT, **RED_BELOW}).at(200, 510))
    assert args(Risen({**SIT, **RED_BELOW}).at(200, 440)) == {"sitting": True}


def test_too_heavy_to_get_better_is_no_reason_to_wait() -> None:
    heavy = Risen({**SIT, **RED_BELOW}).at(200, own={"weight": 7_500})
    assert leaves(heavy) and "負重太高" in heavy.reason


@pytest.mark.parametrize("config", [SIT, RED_BELOW])
def test_dying_again_and_the_hand_of_the_player(config: dict[str, Any]) -> None:
    risen = Risen(config)
    risen.at(200)
    assert risen.plans.see(own=me(hp=0, alive=False), now_ms=60_000).halt == "death"
    raised = Plans(profile({**BACK, **config}))
    raised.see(own=me(hp=0, alive=False), now_ms=0)
    # Raised by a friend: the fight goes on where it was.
    assert kind(raised.see(own=me(), now_ms=100, units=(monster(),))) is ActionKind.ATTACK


def test_a_save_point_on_the_hunting_ground() -> None:
    risen = Risen(SIT)
    assert kind(risen.at(200, own={"map": "prt_fild08"})) is ActionKind.SET_SITTING
    beaten = risen.at(400, own={"map": "prt_fild08"}, units=(monster(attacking_us=True),))
    assert kind(beaten) is not ActionKind.SET_SITTING


@pytest.mark.parametrize("level", [2, 3])
def test_a_novice_sits_down_only_once_it_has_learned_to(level: int) -> None:
    """The server says nothing to who has not: it was asked every two seconds."""
    skills = (SkillState(1, level, SkillTarget.SELF, "基本技能"),)
    out = Risen(SIT, skills=skills).at(200, 200, {"job_id": 0})
    assert (kind(out) is ActionKind.SET_SITTING) is (level == 3), out.reason


def test_a_few_potions_cost_less_than_minutes_of_waiting() -> None:
    # The settings would drink them at 40% only, but call for doing something at 60%.
    late = {"recovery_items": [{"item": "紅色藥水", "hp_below": "40%", "cooldown_sec": 0}]}
    fly = {"teleport_auto": {"enabled": True, "hp_below": "60%"}}
    risen = Risen({**late, **fly}, bag=(item(RED, 8),))
    assert args(risen.at(200, 500))["item_id"] == RED
    # The last ones are for the way.
    few = Risen({**late, **fly}, bag=(item(RED, 5),)).at(200, 500)
    assert few.intent is None and "等自然回復" in few.reason
