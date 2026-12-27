"""The Valkyrie sees only those who own nothing: besides the empty bag (``bare``) the mount, the falcon and the cart are
left (``unburdened``), and the Zeny goes into the account's own bank (``penniless``), from where it is taken back
afterwards (265 §5.8). What lies in the cart stays in it until there is a cart again.

As long as such a quest goes on, no other step of the planner has a turn: each of them would fill the bag again.
"""

from __future__ import annotations

from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.config.job_quests import QuestStep
from ro_agent.engine.types import ActionKind, Priority

MAX_REFUSALS = 3
# What has been taken off shows within this time. An older client does not say that there is no falcon any more.
SHOWS_MS, UNBURDENED_MS = 2_500, 300_000
_BANKING = (ActionKind.BANK_LOOK, ActionKind.BANK_DEPOSIT, ActionKind.BANK_WITHDRAW)


def due(s: Situation) -> bool:
    """We are on the way to somebody who wants us to own nothing, and have begun to put it away."""
    quest, q = progress.ripe(s), s.memory.quest
    if quest is None or not any(step.penniless for step in quest.steps) or s.attackers:
        return False
    if s.memory.town.trip is not None or s.memory.town.job is not None:
        return False
    return (progress.under_way(s, quest) or (q.tidied and q.job == quest.job)) and progress.is_light(s)


def first(s: Situation, step: QuestStep, name: str) -> Outcome:
    """None: we own nothing that the step forbids."""
    if step.unburdened and (out := _unburden(s, name)) is not None:
        return out
    return _to_the_bank(s, name) if step.penniless else None


def _unburden(s: Situation, name: str) -> Outcome:
    label, town = f"{name}：要先下坐騎、放開獵鷹、卸下手推車", s.memory.town
    if s.waiting(ActionKind.DISMOUNT) is not None:
        return Hold(f"{label}，等待結果")
    since = None if town.unburdened_ms is None else s.now - town.unburdened_ms
    if not s.me.mounts and not s.frame.has_cart and not s.me.falcon:
        if s.me.falcon is False or (since is not None and since < UNBURDENED_MS):
            return None
    elif since is not None and since < SHOWS_MS:
        return Hold(f"{label}，等待畫面更新")
    if town.failed(ActionKind.DISMOUNT) >= MAX_REFUSALS:
        why = town.failures.pop(ActionKind.DISMOUNT)[1]
        return Halt("quest_by_hand", f"{label}，但遊戲不接受（{why}）；請按裝備視窗的「off」，再繼續")
    return s.intent(ActionKind.DISMOUNT, {"all": True}, Priority.SUPPORT, "卸下坐騎、獵鷹和手推車", name, None)


# --- the money -----------------------------------------------------------------------------------


def _to_the_bank(s: Situation, name: str) -> Outcome:
    label, zeny, town = f"{name}：身上不能有 Zeny，先存進銀行", s.me.zeny, s.memory.town
    if zeny is None:
        return Hold(f"{label}，讀不到身上的 Zeny")
    if s.waiting(*_BANKING) is not None or s.locked(ActionKind.BANK_DEPOSIT) is not None:
        return Hold(f"{label}，等待結果")
    if zeny == 0:
        return None
    if town.failed(ActionKind.BANK_DEPOSIT) >= MAX_REFUSALS:
        why = town.failures.pop(ActionKind.BANK_DEPOSIT)[1]
        return Halt("quest_by_hand", f"{label}，但存不進去（{why}）；請按 Ctrl+B 自己存，再繼續")
    return s.intent(ActionKind.BANK_DEPOSIT, {"zeny": zeny}, Priority.SUPPORT, f"把 {zeny} Zeny 存進銀行", name, None)


def money_back(s: Situation) -> Outcome:
    """What went into the bank for the quest comes back as soon as nobody asks for an empty purse any more. The bank is
    the account's: whatever else lies there is not touched."""
    town = s.memory.town
    if town.banked <= 0 or s.memory.quest.talk is not None or not s.safe or due(s):
        return None
    label = "領回轉職前存進銀行的錢"
    if s.waiting(*_BANKING) is not None or s.locked(ActionKind.BANK_WITHDRAW) is not None:
        return Hold(f"{label}，等待結果")
    kind = ActionKind.BANK_LOOK if s.me.bank is None else ActionKind.BANK_WITHDRAW
    amount = min(town.banked, s.me.bank or 0)
    if town.failed(kind) >= MAX_REFUSALS or (s.me.bank is not None and amount <= 0):
        why = town.failures.pop(kind, (0, "銀行裡沒有錢"))[1]
        banked, town.banked = town.banked, 0
        return Halt("quest_by_hand", f"{label}：{banked} Zeny 領不出來（{why}），請按 Ctrl+B 自己領，再繼續")
    if kind is ActionKind.BANK_LOOK:
        return s.intent(kind, {}, Priority.SUPPORT, "查銀行存款", label, None)
    return s.intent(kind, {"zeny": amount}, Priority.SUPPORT, f"從銀行領 {amount} Zeny", label, None)
