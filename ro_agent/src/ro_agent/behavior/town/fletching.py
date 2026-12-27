"""Making arrows out of loot (behavior/town/arrows.py says which and how many): the skill opens a list, and one of it is
picked (266 §15). One piece is used up each time. In town before arrows are bought, in the field when they run low."""

from __future__ import annotations

from ro_agent.behavior.memory import CASTS
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import arrows, goods, identify
from ro_agent.behavior.town.bench import CRAFTING
from ro_agent.behavior.town.state import Trip, count
from ro_agent.engine.types import ActionKind, Priority, SourceRef
from ro_agent.rules.arrow_table import ARROWS, CRAFTS

ERRAND = "arrows"
KIND = "arrow"
LABEL = "製作箭矢"
# The list follows the skill within this time, or there is none.
LIST_MS = 4_000
# With fewer loose arrows than this some are made between two fights.
LOW = 100


def due(s: Situation) -> bool:
    return goods.crafts(s)


def step(s: Situation, trip: Trip) -> Outcome:
    if not due(s):
        if s.now < s.memory.town.bench.off_ms and goods.arrow_plan(s).now:
            trip.note(f"沒有做完箭：{s.memory.town.bench.why}")
        return None
    out = _cast(s) or identify.ready(s, LABEL, _source(s)) or _ask(s)
    if isinstance(out, Halt):
        trip.note(f"沒有做箭：{out.reason}")
        return None
    return out


def in_the_field(s: Situation) -> Outcome:
    """Before the last of a kind is gone, and at a moment when nobody is on us; with no arrow left at all at once. Seen
    live: 1,000 plain arrows were in the bag as well, and the last wind arrows were shot with seven cat's eyes there."""
    if s.config.lock_map.attack_mode == "none" or s.memory.town.trip is not None or not due(s):
        return None
    ours = arrows.shot(s)
    loose = sum(count(s.frame.bag, item_id) for item_id in ours)
    makes = goods.arrow_plan(s).makes
    if not any(item_id in makes and count(s.frame.bag, item_id) < LOW for item_id in ours):
        return None
    if loose and (s.attackers or s.me.attack_target is not None):
        return None
    if s.me.casting is not False or s.waiting(*CASTS):
        return None if loose else _cast(s) or Hold(f"{LABEL}：等上一個技能放完")
    return _cast(s) or _stand(s) or _ask(s)


def _stand(s: Situation) -> Outcome:
    if not s.me.sitting:
        return None
    if s.waiting(ActionKind.SET_SITTING) or s.memory.why_suspended("sit") is not None:
        return Hold("等待起身")
    return s.intent(ActionKind.SET_SITTING, {"sitting": False}, Priority.SUPPORT, "起身", "要做箭", _source(s))


def _cast(s: Situation) -> Outcome:
    """The skill has been used: its list is on the way."""
    bench = s.memory.town.bench
    if s.waiting(ActionKind.MAKE, ActionKind.MAKE_CANCEL):
        return Hold(f"{LABEL}：等待結果")
    asked = s.waiting(*CASTS)
    if asked is not None and asked.args.get("skill_id") == CRAFTING:
        return Hold(f"{LABEL}：等清單出現")
    if bench.asked_ms is None:
        return None
    if s.now - bench.asked_ms < LIST_MS:
        return Hold(f"{LABEL}：等清單出現")
    bench.asked_ms = None
    bench.miss("用了製箭，清單沒有出現", s.now)
    return Hold(f"{LABEL}：清單沒有出現")


def _ask(s: Situation) -> Outcome:
    known = arrows.skill(s)
    assert known is not None
    if s.memory.why_suspended(f"skill:{known.skill_id}") is not None or s.locked(*CASTS):
        return Hold(f"{LABEL}：技能剛被拒絕，等一下再試")
    now = goods.arrow_plan(s).now
    things = "、".join(f"{goods.called(s, item_id)} × {n}" for item_id, n in list(now.items())[:3])
    args = {"skill_id": known.skill_id, "level": 1, "target": "self"}
    cost = {"sp": known.sp_cost or 0}
    label = known.name or "製作箭矢"
    return s.intent(ActionKind.CAST_UNIT, args, Priority.SUPPORT, label, f"{things}可以做成箭", _source(s), cost)


def _source(s: Situation) -> SourceRef | None:
    return s.profile.where("items", "craft_arrows")


def answer(s: Situation) -> Outcome:
    """The open list. With it open no skill works, so it is never left alone, whoever has opened it."""
    made = s.frame.make_list
    if made is None:
        return None
    if s.waiting(ActionKind.MAKE, ActionKind.MAKE_CANCEL):
        return Hold(f"{LABEL}：等待結果")
    now = goods.arrow_plan(s).now if made.kind == KIND else {}
    item_id = next((item_id for item_id in now if item_id in made.items), None)
    if item_id is None:
        if s.memory.town.failed(ActionKind.MAKE_CANCEL) >= identify.MAX_REFUSALS:
            return None
        why = "沒有要做的東西，開著就不能放技能"
        return s.intent(ActionKind.MAKE_CANCEL, {}, Priority.SUPPORT, "關閉製作的清單", why, None)
    gives = "、".join(f"{s.label('item', arrow)} × {n}" for arrow, n in CRAFTS[item_id] if arrow in ARROWS)
    label = f"用{goods.called(s, item_id)}做{gives}"
    why = f"還有 {now[item_id]} 個要做"
    cost = {f"item:{item_id}": 1}
    return s.intent(ActionKind.MAKE, {"item": item_id}, Priority.SUPPORT, label, why, _source(s), cost)
