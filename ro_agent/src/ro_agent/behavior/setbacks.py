"""What goes wrong for a while is tried again, less and less often, before the run is handed over.

A run that is meant to go on for hours must not end because an NPC was out of sight once. What the player has to see
to (an unknown dialog, a payment without a result, their own hand on the mouse) still pauses at once.
"""

from __future__ import annotations

from dataclasses import replace

from ro_agent.behavior.memory import WAITING, Memory, Setback
from ro_agent.behavior.rests import Rests
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town.state import TownMemory
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, Priority

# The stop codes that time or another try may mend.
PASSING = frozenset(
    {
        "stuck",
        "no_route",
        "npc_missing",
        "shop_missing",
        "storage_refused",
        "dialog_stuck",
        "npc_refused",
        "window_stuck",
        "overweight",
        "no_supply",
        "bag_full",
        "no_target",
        "danger",
    }
)
#: safety.on_storage_full: only the player can make room there.
STORAGE_FULL = "storage_full"
#: The one map that the player has named is too hard, or takes what we do not have (behavior.routes).
CANNOT_STAY = "cannot_stay"
WAITS_MS = (5_000, 15_000, 30_000, 60_000, 120_000, 300_000)
# So long without a setback, after the wait for the last one was over: the next one is a new one.
FORGET_MS = 600_000
# With less than that there is not much to buy, and the storage may ask for all of it.
ENOUGH_ZENY = 100
# A walk has ended this long ago: the game has given back what was left of the fare.
SET_ASIDE_MS = 2_000
# At the longest until the limits are told anew after a sale: three times ipc.control.MONEY_SEC, and an answer that
# comes late. Seen live with the CPU full: 2.3 s, and the novice gave up the lesson that brings its wings. Told earlier,
# the wait is over at once.
LIMITS_MS = 8_000


# With safety.keep_going these still end the run: the player's own, or they come back by themselves (engine/comeback).
_ENDS = frozenset(
    {"goal_reached", "manual_takeover", "disconnected", "leader_lost", "death", STORAGE_FULL, CANNOT_STAY}
)


def goes_on(s: Situation) -> bool:
    """The player wants a run that looks after itself, not one that pauses at every setback."""
    return s.config.safety.retry_times > 0 or s.config.safety.keep_going


def bear(s: Situation, halt: Halt) -> Outcome:
    """Hold while waiting for the next try; the halt itself once enough of them have failed."""
    endless = s.config.safety.keep_going
    if halt.code not in PASSING and not (endless and halt.code not in _ENDS):
        return halt
    if not goes_on(s):
        return halt
    if _dialog_open(s):
        if not endless:
            return halt
        if (closing := _close_dialog(s, halt)) is not None:
            return closing
    memory, limit = s.memory, s.config.safety.retry_times
    last = memory.setback
    if (
        last is None
        or s.now - max(last.seen_ms, last.until_ms or 0) > FORGET_MS
        or (memory.last_kill_ms or -1) > last.seen_ms
    ):
        last = memory.setback = Setback(s.now)
    last.seen_ms = s.now
    if last.until_ms is None:
        last.count += 1
        if last.count > limit and not endless:
            memory.setback = None
            return Halt(halt.code, f"{halt.reason}；已經重試 {limit} 次")
        wait_ms = WAITS_MS[min(last.count, len(WAITS_MS)) - 1]
        if last.count > len(WAITS_MS):
            wait_ms *= 2 ** min(last.count - len(WAITS_MS), 3)
        last.until_ms = s.now + min(wait_ms, s.config.safety.longest_retry_sec * 1000)
    if s.now >= last.until_ms:
        last.until_ms = None
        fresh_start(memory)
        if (trip := memory.town.trip) is not None:
            # All of it is looked at again, but only now: the storage takes its fee each time.
            trip.done, trip.pawned, trip.notes, trip.visits = set(), set(), [], 0
        return Hold(f"{halt.reason}；再試一次")
    seconds = -(-(last.until_ms - s.now) // 1000)
    most = "會一直試" if endless else f"最多 {limit} 次"
    # That can be minutes. The dead can do nothing meanwhile, and in the middle of a talk the server lets nobody drink.
    free = s.me.alive is not False and not _dialog_open(s)
    return Hold(f"{halt.reason}；{seconds} 秒後再試（第 {last.count} 次，{most}）", yields=free)


def steady_limit(context: PlanContext, town: TownMemory) -> PlanContext:
    """The game sets the fare aside for as long as we walk. That is no sign of being poor: a thief with 955 Zeny set out
    for the storage, was "without money", turned to the shop, had its money back, turned to the storage, and so on."""
    frame = context.frame
    _see_the_sale(context, town)
    if any(
        t.kind is ActionKind.NAVIGATE and t.args.get("max_zeny") and t.state in WAITING for t in context.open_tickets
    ):
        town.fare_ms = frame.now_ms
    if frame.pay_once is None or frame.pay_left is None:
        return context
    if town.fare_ms is None or frame.now_ms - town.fare_ms > SET_ASIDE_MS:
        town.fare_ms, town.pay_before = None, (frame.pay_once, frame.pay_left)
        return context
    once, left = town.pay_before
    seen = replace(frame, pay_once=max(frame.pay_once, once), pay_left=max(frame.pay_left, left))
    return replace(context, frame=seen)


def _see_the_sale(context: PlanContext, town: TownMemory) -> None:
    """The limits are told with the lease, a moment after the purse."""
    zeny, left = context.frame.self.zeny, context.frame.pay_left
    if zeny is None or left is None:
        return
    before, town.purse = town.purse, (zeny, left)
    if before is None or left != before[1]:
        town.earned_ms = None
    elif zeny > before[0]:
        town.earned_ms = context.frame.now_ms


def limits_are_old(s: Situation) -> bool:
    """Seen live: a novice sold for 1,270 Zeny, was told a quarter of a second before that it may spend 0, bought no
    wing and went back to the field. A mage with 5,689 Zeny bought for 280."""
    since, once = s.memory.town.earned_ms, s.frame.pay_once
    return since is not None and s.now - since < LIMITS_MS and once is not None and once < (s.me.zeny or 0)


def see_limits(s: Situation) -> None:
    """The player has raised the limits in the game, or there is Zeny again: what waited for that is due at once."""
    town, now = s.memory.town, s.frame.pay_once
    if now is None:
        return
    before, town.pay_seen = town.pay_seen, now
    if before is None or before >= ENOUGH_ZENY or now < ENOUGH_ZENY:
        return
    town.unmended, town.last_trip = Rests(), None
    if s.memory.setback is not None and s.memory.setback.until_ms is not None:
        s.memory.setback.until_ms = s.now


def fresh_start(memory: Memory) -> None:
    """Forget what was refused on the way, so that it is asked for anew."""
    town = memory.town
    town.failures, town.tried = {}, set()
    town.arrived = town.missing_ms = town.hop_ms = town.talk = None
    town.no_warper_ms = 0
    memory.patrol.failures = memory.patrol.shrink = 0
    memory.suspended = {k: v for k, v in memory.suspended.items() if not k.startswith(("way:", "navigate"))}


def _close_dialog(s: Situation, halt: Halt) -> Outcome:
    """A window that nobody answers would keep us standing here. None: it cannot be closed, wait and try again."""
    if s.waiting(ActionKind.DIALOG_CLOSE) is not None:
        return Hold("等對話關閉")
    dialog = s.frame.dialog
    if dialog is None or s.memory.town.failed(ActionKind.DIALOG_CLOSE) >= 2 or s.locked(ActionKind.DIALOG_CLOSE):
        return None
    why = halt.reason.replace("交給玩家", "關掉後繼續")
    return s.intent(ActionKind.DIALOG_CLOSE, {"step": dialog.step}, Priority.SUPPORT, "關閉對話", why, None)


def _dialog_open(s: Situation) -> bool:
    """Somebody has to answer it, and forgetting whom we talked to would not close it."""
    return s.frame.dialog is not None and s.frame.dialog.open
