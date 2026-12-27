"""Getting off what keeps us from fighting, and keeping a madogear in shape (265 §3.6)."""

from __future__ import annotations

from dataclasses import replace

from ro_agent.behavior import combat, mech
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.config.models import SkillRule
from ro_agent.engine.types import ActionKind, Intent, Priority
from ro_agent.rules.resources import item_key

CASH, WARG, MADO = "商城坐騎", "騎狼", "魔導機甲"
MAX_REFUSALS = 3
#: Reins of Mount: using it again is the only way off a cash mount.
REINS = 12622
#: Its cooldown; it would put us on again.
REINS_MS = 3_000
#: Warg Rider: cast again it is the way down. The dismount action does not know the warg.
RIDER = 2241
RIDER_MS = 2_000
#: Warg Mastery calls it, and sends it away again. It needs the flute that the rangers are given, and no falcon by us
#: unless we have mastered the hawk. From Warg Strike on it bites by itself when we shoot.
CALL, STRIKE, HAWK_MASTERY, FLUTE = 2240, 2243, 5327, 6124
CALL_MS = 30_000


def off_the_halter(s: Situation) -> Outcome:
    if CASH not in (s.me.mounts or ()):
        return None
    if not s.config.mount_and_mech.dismount_cash_halter_in_combat:
        return Halt("mounted", "正在騎乘商城坐騎，不能戰鬥；沒有允許自動下騎")
    if s.target is None and not s.attackers:
        return None
    reins = next((b for b in s.frame.bag if b.item_id == REINS and b.amount > 0), None)
    subject, name = item_key(REINS), (reins.name if reins else None) or s.label("item", REINS)
    if s.memory.refused_times(subject) >= MAX_REFUSALS:
        return Halt("mounted", f"正在騎乘商城坐騎，用{name}下騎被拒絕 {MAX_REFUSALS} 次")
    if s.waiting(ActionKind.USE_ITEM) is not None or s.locked(ActionKind.USE_ITEM) is not None:
        return Hold("等待上一個道具的結果，再下商城坐騎")
    if s.now - s.memory.last_used.get(subject, -REINS_MS) < REINS_MS:
        return Hold("等待下商城坐騎的結果")
    source = s.where("mount_and_mech", "dismount_cash_halter_in_combat")
    if reins is None:
        return Halt("mounted", f"正在騎乘商城坐騎，背包沒有{name}，不能自動下騎")
    if (refused := s.memory.why_suspended(subject)) is not None:
        s.skip("下商城坐騎", refused, source)
        return Hold("還不能下商城坐騎")
    use = {"index": reins.index, "item_id": REINS, "fingerprint": reins.fingerprint, "amount": 1}
    return s.intent(ActionKind.USE_ITEM, use, Priority.SUPPORT, f"用{name}下商城坐騎", "騎著不能攻擊與施法", source)


def off_the_warg(s: Situation) -> Outcome:
    """Only when the skill that is due, in the order of the list, needs nothing but that."""
    if s.config.mount_and_mech.warg_policy != "dismount_for_bow_skills" or s.target is None:
        return None
    on = s.me.mounts or ()
    if WARG not in on:
        return None
    if s.now - s.memory.last_used.get(f"skill:{RIDER}", -RIDER_MS) < RIDER_MS:
        return Hold("等待下狼的結果")
    on_foot = replace(s.me, mounts=tuple(mount for mount in on if mount != WARG))
    there = replace(
        s, context=replace(s.context, frame=replace(s.frame, self=on_foot)), skipped=[], zones=list(s.zones)
    )
    for index, rule in enumerate(s.config.attack_skills):
        path = ("config", "attack_skills", index)
        if isinstance(combat.attempt(s, path, rule, Priority.COMBAT, target=s.target), Intent):
            return None
        if WARG in rule.forbid_mount and isinstance(
            combat.attempt(there, path, rule, Priority.COMBAT, target=s.target), Intent
        ):
            return _step_down(s, f"騎狼時不能用{s.label('skill', rule.skill)}")
    return None


def has_a_warg(s: Situation) -> bool:
    """One that can be called and is of use. Not with a client that does not tell whether it is there."""
    learned = {skill.skill_id for skill in s.frame.skills if skill.level > 0}
    flute = any(item.item_id == FLUTE and item.amount > 0 for item in s.frame.bag)
    return s.me.warg is not None and {CALL, STRIKE} <= learned and flute


def keeps_no_falcon(s: Situation) -> bool:
    """The warg takes the place of the falcon."""
    return has_a_warg(s) and not any(k.skill_id == HAWK_MASTERY and k.level > 0 for k in s.frame.skills)


def call_the_warg(s: Situation) -> Outcome:
    if s.me.warg is not False or s.me.mounts or not has_a_warg(s) or s.attackers or s.memory.quest.job:
        return None
    label = "叫出戰狼"
    if s.now - s.memory.last_used.get(f"skill:{CALL}", -CALL_MS) < CALL_MS:
        return None
    if s.me.falcon and keeps_no_falcon(s):
        if s.memory.town.failed(ActionKind.DISMOUNT):
            s.skip(label, "獵鷹放不開")
            return None
        if s.waiting(ActionKind.DISMOUNT) is not None:
            return Hold(f"{label}：等待獵鷹放開")
        return s.intent(ActionKind.DISMOUNT, {"all": True}, Priority.SUPPORT, "放開獵鷹", f"{label}：不能同時帶", None)
    path = ("config", "mount_and_mech", "warg_policy")
    out = combat.try_rule(s, path, SkillRule(skill=CALL, use_learned_max=True), Priority.SUPPORT)
    return out if out is None else replace(out, label=label, reason="射中時牠會自己上去咬")


def _step_down(s: Situation, why: str) -> Outcome:
    path = ("config", "mount_and_mech", "warg_policy")
    out = combat.try_rule(s, path, SkillRule(skill=RIDER, use_learned_max=True), Priority.SUPPORT)
    return out if out is None else replace(out, label=f"下狼（{out.label}）", reason=why)


def repair(s: Situation) -> Outcome:
    """Ordinary healing does nothing for a madogear."""
    limit = s.config.mount_and_mech.auto_repair_below
    if limit is None or MADO not in (s.me.mounts or ()) or limit.below(s.me.hp, s.me.max_hp) is not True:
        return None
    path = ("config", "mount_and_mech", "auto_repair_below")
    skill = next((k for k in s.frame.skills if k.skill_id == mech.REPAIR), None)
    if skill is None:
        s.skip("修復機甲", "還沒學會修復", s.where("mount_and_mech", "auto_repair_below"))
        return None
    # Each level takes its own material: the best one that is here. A level below the learned one will do.
    have = {b.item_id for b in s.frame.bag if b.amount > 0}
    levels = [min(first + 1, 5, skill.level) for first, i in mech.REPAIR_ITEMS if first <= skill.level and i in have]
    if mech.REPAIR_KIT not in have or not levels:
        s.skip(
            "修復機甲",
            "背包要有修復工具組，以及對應等級的補血丹（Lv1–2 用 A、Lv3–4 用 B、Lv5 用 C）",
            s.where("mount_and_mech", "auto_repair_below"),
        )
        return None
    return combat.try_rule(s, path, SkillRule(skill=mech.REPAIR, level=levels[0]), Priority.RECOVERY)
