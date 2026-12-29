"""A skill that opens a list of what can be made (266 §15): arrows out of loot, potions out of herbs. To use it, and to
wait for its list. With the list open no skill works, so whoever comes here answers it as well."""

from __future__ import annotations

from ro_agent.behavior.memory import CASTS
from ro_agent.behavior.situation import Hold, Outcome, Situation
from ro_agent.engine.types import ActionKind, Priority, SkillState, SourceRef

# The list follows the skill within this time, or there is none.
LIST_MS = 4_000


def wait(s: Situation, skill_id: int, label: str) -> Outcome:
    """The skill has been used: its list is on the way. None: it has not."""
    bench = s.memory.town.bench
    if s.waiting(ActionKind.MAKE, ActionKind.MAKE_CANCEL):
        return Hold(f"{label}：等待結果")
    asked = s.waiting(*CASTS)
    if asked is not None and asked.args.get("skill_id") == skill_id:
        return Hold(f"{label}：等清單出現")
    if bench.asked_ms is None:
        return None
    if s.now - bench.asked_ms < LIST_MS:
        return Hold(f"{label}：等清單出現")
    bench.asked_ms = None
    bench.miss("技能用了，清單沒有出現", s.now)
    return Hold(f"{label}：清單沒有出現")


def use(s: Situation, known: SkillState, label: str, why: str, source: SourceRef | None) -> Outcome:
    if s.memory.why_suspended(f"skill:{known.skill_id}") is not None or s.locked(*CASTS):
        return Hold(f"{label}：技能剛被拒絕，等一下再試")
    args = {"skill_id": known.skill_id, "level": known.level, "target": "self"}
    cost = {"sp": known.sp_cost or 0}
    return s.intent(ActionKind.CAST_UNIT, args, Priority.SUPPORT, known.name or label, why, source, cost)


def close(s: Situation) -> Outcome:
    why = "沒有要做的東西，開著就不能放技能"
    return s.intent(ActionKind.MAKE_CANCEL, {}, Priority.SUPPORT, "關閉製作的清單", why, None)
