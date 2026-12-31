"""The Valkyrie sees only those who own nothing: besides the empty bag (``bare``) the mount, the falcon and the cart are
left (``unburdened``), and the Zeny goes into the account's own bank (``penniless``), from where it is taken back
afterwards (265 §5.8). What lies in the cart stays in it until there is a cart again.

As long as such a quest goes on, no other step of the planner has a turn: each of them would fill the bag again.
"""

from __future__ import annotations

from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town.bank import BANKING, MAX_FAILS
from ro_agent.behavior.town.ledger import LOST_MS
from ro_agent.config.job_quests import QuestStep
from ro_agent.engine.reasons import has_no_answer
from ro_agent.engine.types import ActionKind, Priority

MAX_REFUSALS = 3
# What has been taken off shows within this time. An older client does not say that there is no falcon any more.
SHOWS_MS, UNBURDENED_MS = 2_500, 300_000
# The bank has answered, and within this time the frame shows the balance as well.
TOLD_MS = 2_500
# What an account's bank holds at most (rathena MAX_BANK_ZENY).
MOST_IN_THE_BANK = 2_147_483_647
_MOVES = (ActionKind.BANK_DEPOSIT, ActionKind.BANK_WITHDRAW)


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
    label, zeny, bank = f"{name}：身上不能有 Zeny，先存進銀行", s.me.zeny, s.memory.town.bank
    if zeny is None:
        return Hold(f"{label}，讀不到身上的 Zeny")
    if s.waiting(*BANKING) is not None:
        return Hold(f"{label}，等待結果")
    if zeny == 0:
        # Also when nobody has answered: ``money_back`` finds out how much of it is there.
        return None
    if "act.storage.deposit" in s.profile.denied:
        return Halt("quest_by_hand", f"{label}，但設定不准存入倉庫（deny），不會替你存；請按 Ctrl+B 自己存，再繼續")
    if bank.fails >= MAX_FAILS:
        bank.rest(s.now)
    if s.now < bank.again_ms:
        # Said for as long as it rests: a stop of one frame, and the next question, was seen by nobody (live).
        if bank.moving is not None:
            why = f"不知道上一次的 {abs(bank.moving.zeny):,} Zeny 有沒有存進去，也查不到存款（{bank.why}）"
            return Halt("unknown_result", f"{label}，但{why}；請按 Ctrl+B 看看，再繼續")
        why = "查不到存款" if s.me.bank is None else "存不進去"
        return Halt("quest_by_hand", f"{label}，但{why}（{bank.why}）；請按 Ctrl+B 看看，或自己存，再繼續")
    if (out := _find_out(s, label)) is not None:
        return out
    if s.locked(*_MOVES) is not None:
        why = f"上一次存款沒有回覆，{zeny:,} Zeny 還在身上"
        return Halt("unknown_result", f"{label}，但{why}；為了不重複存，請按 Ctrl+B 看過餘額，在遊戲的面板按「繼續」")
    if s.me.bank is None:
        # A bank that is closed answers nothing at all (rathena clif_parse_BankDeposit, feature.banking). Then a deposit
        # would be an order without an answer, and nothing could be bought or sold any more.
        return _look(s, label)
    if s.me.bank + zeny > MOST_IN_THE_BANK:
        # Seen live with a GM's account. It is no use to ask three times.
        why = f"銀行已經有 {s.me.bank:,}，最多 {MOST_IN_THE_BANK:,}，放不下身上的 {zeny:,}"
        how = f"請先把身上的 Zeny 花掉或交給別人，GM 可以在聊天框打 @zeny -{zeny}，再繼續"
        return Halt("quest_by_hand", f"{name}：身上不能有 Zeny，但{why}。{how}")
    return s.intent(ActionKind.BANK_DEPOSIT, {"zeny": zeny}, Priority.SUPPORT, f"把 {zeny:,} Zeny 存進銀行", name, None)


def money_back(s: Situation) -> Outcome:
    """What went into the bank for the quest comes back as soon as nobody asks for an empty purse any more. The bank is
    the account's: whatever else lies there is not touched.

    Where it does not work out it is tried again later, and the hunt goes on: it is forgotten only once it is not there.
    """
    bank = s.memory.town.bank
    if (bank.ours <= 0 and bank.moving is None) or s.memory.quest.talk is not None or not s.safe or due(s):
        return None
    label = "領回轉職前存進銀行的錢"
    if s.now < bank.again_ms:
        left = f"{-(-(bank.again_ms - s.now) // 60_000)} 分鐘後再試，也可以按 Ctrl+B 自己領"
        s.skip(label, f"{_whats_there(s)}（{bank.why}），{left}")
        return None
    if s.waiting(*BANKING) is not None:
        return Hold(f"{label}，等待結果")
    if (out := _find_out(s, label)) is not None:
        return out
    if bank.ours <= 0:
        return None
    if s.trade_in_doubt:
        # Of an order that has not gone through as well. The client takes no other one before that is settled.
        s.skip(label, f"{_whats_there(s)}，上一筆買賣或存提款的結果不明，對帳前不領")
        return None
    if bank.fails >= MAX_FAILS:
        bank.rest(s.now)
        return None
    amount = min(bank.ours, s.me.bank or 0)
    if s.me.bank is None or (amount <= 0 and bank.told_ms < 0):
        return _look(s, label)
    if amount <= 0:
        gone, bank.ours = bank.ours, 0
        return Hold(f"{label}：銀行裡已經沒有錢，之前存的 {gone:,} Zeny 不用領了")
    label_now = f"從銀行領 {amount:,} Zeny"
    return s.intent(ActionKind.BANK_WITHDRAW, {"zeny": amount}, Priority.SUPPORT, label_now, label, None)


def _whats_there(s: Situation) -> str:
    bank = s.memory.town.bank
    if bank.ours:
        return f"{bank.ours:,} Zeny 還在銀行"
    return f"{abs(bank.moving.zeny) if bank.moving else 0:,} Zeny 不知道有沒有存進銀行"


def _find_out(s: Situation, label: str) -> Outcome:
    """What has become of an order that was never answered, or was given just before the program ended. None: known."""
    bank, now = s.memory.town.bank, s.now
    if (moving := bank.moving) is None:
        return None
    lost = s.locked(*_MOVES)
    if lost is not None and now - lost.created_ms < LOST_MS:
        return Hold(f"{label}，等待結果")
    if bank.asked_ms >= bank.moving_ms and s.me.bank is not None:
        if (done := moving.shows_in(s.me.bank)) or now - bank.told_ms >= TOLD_MS:
            bank.settle(done)
            if lost is None or not has_no_answer(lost.reason):
                return None
            # The game knows nothing of it any more, and our own lock is the only one left: it would end all trade.
            bank.proofs[lost.operation_id] = done
            return Hold(f"{label}：對過存款餘額，上一筆{'成功了' if done else '沒有成功'}")
        return Hold(f"{label}，等待餘額更新")
    if bank.fails < MAX_FAILS:
        return _look(s, label)
    # The purse is no proof. On a line that has gone dead it shows for ever what was in it before (seen live).
    bank.rest(now)
    return Hold(f"{label}：查不到存款（{bank.why}），晚一點再試")


def _look(s: Situation, label: str) -> Outcome:
    if s.now - s.memory.town.bank.told_ms < TOLD_MS and s.memory.town.bank.told_ms >= 0:
        return Hold(f"{label}，等待餘額更新")
    return s.intent(ActionKind.BANK_LOOK, {}, Priority.SUPPORT, "查銀行存款", label, None)
