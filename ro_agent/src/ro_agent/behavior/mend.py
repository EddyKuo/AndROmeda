"""After getting up at the save point, or badly hurt in town: HP first, then the way back (263 §7, 265 §12)."""

from __future__ import annotations

from ro_agent.behavior import recovery
from ro_agent.behavior.memory import CASTS, Memory, Mend
from ro_agent.behavior.movement import stand_up
from ro_agent.behavior.situation import Hold, Outcome, Situation
from ro_agent.behavior.town import goods
from ro_agent.engine.types import ActionKind, Intent, Priority
from ro_agent.rules.conditions import percent
from ro_agent.rules.first_jobs import NOVICES

# A healing skill that was cast this short a time ago will soon be ready again.
SKILL_SOON_MS = 3_000
# With less than that no potion is worth another look at the shop.
FEW_POTIONS_ZENY = 500


def step(s: Situation, *, wait: bool) -> Outcome:
    """None: there is enough HP, or no more can be done here. ``wait``: also for HP to come back by itself."""
    mend = s.memory.mend
    if mend is None or not s.safe or s.attackers or not s.me.max_hp or s.me.hp is None:
        return None
    if s.me.casting is not False or s.waiting(*CASTS):
        return Hold("復活後先回血：等待施法的結果")
    if s.waiting(ActionKind.SET_SITTING):
        return Hold("復活後先回血：等待坐下或起身的結果")
    low = too_low(s)
    if not low and "hp" not in s.memory.resting:
        return _done(s, "")
    if (out := _skill(s, mend)) is not None:
        return out
    sit = s.config.sit_auto
    if sit.enabled and (sit.hp_exit or sit.hp_enter) and recovery.why_not_rest(s) is None and recovery.sits_for_hp(s):
        s.memory.resting |= {"hp"}
        return recovery.rest(s) or _done(s, "")
    s.memory.resting = frozenset()
    if (out := recovery.use_recovery_item(s)) is not None:
        return out
    if s.hp_item_soon:
        return Hold("復活後先回血：等補血道具冷卻")
    if not wait:
        return None
    # The rules of the settings drink at less HP than what we call too low here. A few potions cost less than minutes.
    return recovery.fill_up(s, 100, s.profile.settings.items.potions.keep_after_death) or _by_itself(s, mend)


def too_low(s: Situation) -> bool:
    """Below what the settings call for doing something about it. A potion that we do not have is nothing to wait for
    when they tell when to sit down. Seen live: five minutes in town at 51 %, and the first kill brought all of it."""
    config = s.config
    rests = config.sit_auto.enabled and config.sit_auto.hp_enter is not None
    limits = [
        rule.hp_below
        for rule in config.recovery_items
        if not (recovery.is_missing(s, rule) if rests else recovery.is_missing_snack(s, rule))
    ]
    if config.sit_auto.enabled:
        limits.append(config.sit_auto.hp_enter)
    if config.teleport_auto.enabled:
        limits.append(config.teleport_auto.hp_below)
    return recovery.is_critical(s) or any(
        limit is not None and limit.below(s.me.hp, s.me.max_hp) is True for limit in limits
    )


def _skill(s: Situation, mend: Mend) -> Outcome:
    if not s.may_heal:
        return None
    heal, able, now = *recovery.own_heal(s), s.now
    if heal is not None:
        if s.me.sitting is True:
            return stand_up(s, "要施放補血技能", Priority.RECOVERY)
        if isinstance(heal, Intent):
            return s.once_sent(heal, lambda memory: _has_cast(memory, now))
        # The one before is still on its way.
        mend.cast_ms = now
        return heal
    if able and mend.cast_ms is not None and s.now - mend.cast_ms < SKILL_SOON_MS:
        return Hold("復活後先回血：等補血技能")
    return None


def _has_cast(memory: Memory, now: int) -> None:
    if memory.mend is not None:
        memory.mend.cast_ms = now


def _by_itself(s: Situation, mend: Mend) -> Outcome:
    now = f"HP {percent(s.me.hp, s.me.max_hp)}"
    if s.no_regen:
        return _done(s, f"復活後 {now}，負重太高不會自然回血，直接出發")
    if s.me.job_id in NOVICES:
        # Dying costs a novice nothing, and the first kill brings a level with all of its HP.
        return _done(s, "")
    # Seen live: a hundred seconds in the shop with 32 potions in the bag, since 58 % is not below their 55 %.
    if (out := recovery.fill_up(s, 100, s.profile.settings.items.potions.keep_after_death)) is not None:
        return out
    trip = s.memory.town.trip
    if trip is not None and not mend.shopped and (goods.budget(s) >= FEW_POTIONS_ZENY or goods.to_sell(s)):
        mend.shopped = True
        trip.shop_again("storage")
        return Hold(f"復活後 {now}，沒有藥水：再到倉庫和商店看一次")
    if s.profile.training is not None:
        # The death has made that ground too hard for now, and the plan has an easier one (routes). Nobody waits in
        # town for HP to come back (user rule, 2026-12-26).
        return _done(s, f"復活後 {now}，沒有藥水也買不起，先到輕鬆的地圖")
    mend.wait_ms = s.now if mend.wait_ms is None else mend.wait_ms
    # After five minutes dying again is no "again this soon" (respawn.AGAIN_MS).
    most = s.config.safety.heal_wait_min
    if s.now - mend.wait_ms >= most * 60_000:
        return _done(s, f"復活後等了 {most} 分鐘，{now} 仍不夠，照舊出發")
    return Hold(f"復活後先回血：{now}，沒有補血技能、道具或坐下休息可用，等自然回復，最多 {most} 分鐘")


def _done(s: Situation, note: str) -> Outcome:
    s.memory.mend, s.memory.mend_note = None, note
    return None
