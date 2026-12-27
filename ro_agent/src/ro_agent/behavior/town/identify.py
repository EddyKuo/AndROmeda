"""Making things out: a magnifier or the skill opens a list, and one of it is picked (266 §15). While the list is open
the server casts nothing else for us, so it is always answered."""

from __future__ import annotations

from ro_agent.behavior.memory import CASTS
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import areas, goods, magnify, travel
from ro_agent.behavior.town.places import parse_place
from ro_agent.behavior.town.state import TALKING, Trip
from ro_agent.engine.types import ActionKind, Intent, Priority, SourceRef, Unit

KIND = "identify"
LABEL = "鑑定裝備"
# The list follows the magnifier within this time, or there is none.
LIST_MS = 4_000
# From here on the server casts nothing.
OVERWEIGHT_PCT = 90
MAX_REFUSALS = 3


def step(s: Situation, trip: Trip) -> Outcome:
    looks, pick = trip.looks, s.frame.item_pick
    if s.waiting(ActionKind.IDENTIFY, ActionKind.PICK_CANCEL):
        return Hold(f"{LABEL}：等待結果")
    if pick is not None:
        item = next((i for i in magnify.wanted(s, trip) if i.index in pick.indexes), None)
        if pick.kind != KIND or item is None:
            return _close(s, "清單裡沒有要鑑定的東西")
        args = {"index": item.index, "item_id": item.item_id, "fingerprint": item.fingerprint}
        left = len(magnify.unknown(s))
        label = f"鑑定{goods.name_of(s, item)}"
        return s.intent(ActionKind.IDENTIFY, args, Priority.SUPPORT, label, f"還有 {left} 件沒鑑定", _source(s))
    if s.waiting(ActionKind.USE_ITEM, *CASTS):
        return Hold(f"{LABEL}：等清單出現")
    if looks.asked_ms is not None:
        if s.now - looks.asked_ms < LIST_MS:
            return Hold(f"{LABEL}：等清單出現")
        looks.asked_ms = None
        looks.miss("用了放大鏡，清單沒有出現")
    if looks.off:
        trip.note(f"沒有鑑定完：{looks.off}")
    if magnify.wanted(s, trip) and magnify.means(s) and not _too_heavy(s):
        out = ready(s, LABEL, _source(s)) or _ask(s)
        if not isinstance(out, Halt) and out is not None:
            return out
        trip.note(f"沒有鑑定完：{out.reason if out is not None else '沒有可以用的放大鏡'}")
    return None


def sort_out(s: Situation, trip: Trip) -> None:
    """What has just been made out goes where the settings say, also when we have been there on this trip."""
    if not trip.looks.fresh or magnify.due(s, trip):
        return
    trip.looks.fresh = False
    if goods.to_store(s):
        trip.done.discard("storage")
    if goods.to_sell(s):
        trip.done.discard("shop")


def _source(s: Situation) -> SourceRef | None:
    return s.profile.where("items", "identify")


def _too_heavy(s: Situation) -> bool:
    return (s.me.weight or 0) * 100 >= OVERWEIGHT_PCT * (s.me.max_weight or 1)


def ready(s: Situation, label: str, source: SourceRef | None) -> Outcome:
    """None: we stand in a safe place with nothing open."""
    if areas.in_field(s):
        town = s.config.town_service
        for name in ("storage_npc", "shop_npc", "repair_npc"):
            if (place := parse_place(getattr(town, name))) is not None:
                there = travel.to_npc(s, place, label, s.where("town_service", name))
                return None if isinstance(there, Unit) else there
        return Halt("bad_place", "不知道城在哪裡")
    if (closing := travel.close_windows(s)) is not None:
        return closing
    if s.waiting(*TALKING) or (s.frame.dialog is not None and s.frame.dialog.open):
        return Hold(f"{label}：等待對話關閉")
    if s.me.casting is not False:
        return Hold("詠唱中" if s.me.casting else "無法確認是否在詠唱")
    if s.me.sitting:
        if s.waiting(ActionKind.SET_SITTING) or s.memory.why_suspended("sit") is not None:
            return Hold("等待起身")
        return s.intent(ActionKind.SET_SITTING, {"sitting": False}, Priority.SUPPORT, "起身", f"要{label}", source)
    return None


def _ask(s: Situation) -> Intent | Hold | None:
    known, why = magnify.skill(s), f"有 {len(magnify.unknown(s))} 件沒鑑定"
    if known is not None and magnify.casts(s) and not s.locked(*CASTS):
        if s.memory.why_suspended(f"skill:{known.skill_id}") is not None:
            return Hold(f"{LABEL}：技能剛被拒絕，等一下再試")
        args = {"skill_id": known.skill_id, "level": 1, "target": "self"}
        cost = {"sp": known.sp_cost or 0}
        return s.intent(ActionKind.CAST_UNIT, args, Priority.SUPPORT, known.name or "鑑定", why, _source(s), cost)
    if s.locked(ActionKind.USE_ITEM):
        return None
    for glass in magnify.glasses(s):
        if s.memory.why_suspended(f"item:{glass.item_id}") is not None:
            return Hold(f"{LABEL}：放大鏡剛被拒絕，等一下再試")
        args = {"index": glass.index, "item_id": glass.item_id, "fingerprint": glass.fingerprint, "amount": 1}
        label, cost = f"{glass.name or magnify.LABEL} × 1", {f"item:{glass.item_id}": 1}
        return s.intent(ActionKind.USE_ITEM, args, Priority.SUPPORT, label, why, _source(s), cost)
    return None


def _close(s: Situation, why: str) -> Outcome:
    if s.memory.town.failed(ActionKind.PICK_CANCEL) >= MAX_REFUSALS:
        return None
    return s.intent(ActionKind.PICK_CANCEL, {}, Priority.SUPPORT, "關閉選物品的清單", why, None)


def leftover(s: Situation) -> Outcome:
    """A list that nobody answers any more, for example after a pause: with it open no skill works."""
    pick, trip = s.frame.item_pick, s.memory.town.trip
    if pick is None:
        return None
    if s.waiting(ActionKind.IDENTIFY, ActionKind.PICK_CANCEL):
        return Hold("等待清單關閉")
    if pick.kind == KIND and trip is not None and not trip.leaving and magnify.wanted(s, trip):
        # The errand answers it.
        return step(s, trip)
    return _close(s, "沒有要選的東西，開著就不能放技能")
