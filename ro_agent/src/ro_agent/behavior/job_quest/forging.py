"""A blacksmith makes a weapon himself (config/gear_goals.py, ``forge``): using a hammer opens a list, and one of it is
picked (266 §15). All the materials are gone also when it fails; then they are gathered once more."""

from __future__ import annotations

from ro_agent.behavior.job_quest import using
from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import departure
from ro_agent.config.job_quests import QuestStep
from ro_agent.engine.types import ActionKind, Priority

KIND = "produce"
# The list follows the hammer within this time, or there is none.
LIST_MS = 4_000
# So many hammers without a list, and so many weapons that did not turn out well.
MAX_MISSES, MAX_FAILURES = 3, 5


def step(s: Situation, q: QuestMemory, step: QuestStep, name: str) -> Outcome:
    label = f"打造{_name(s, step.makes)}"
    if s.memory.pieces.made >= MAX_FAILURES:
        s.memory.pieces.made = 0
        return Halt("quest_failed", f"{label}：連續 {MAX_FAILURES} 次都失敗")
    if not s.safe:
        return departure.start(s, "route", f"材料齊了，先回城再{label}")
    if q.used_ms is not None and s.now - q.used_ms < LIST_MS:
        return Hold(f"{label}：等清單出現")
    if q.tries >= MAX_MISSES:
        q.tries = 0
        return Halt("quest_stuck", f"{label}：用了 {MAX_MISSES} 次鎚子，清單都沒有出現")
    if s.me.sitting:
        if s.waiting(ActionKind.SET_SITTING):
            return Hold("等待起身")
        return s.intent(ActionKind.SET_SITTING, {"sitting": False}, Priority.SUPPORT, "起身", label, None)
    hammer = next((item for item in s.frame.bag if item.item_id == step.tool and item.amount > 0), None)
    out = using.one(s, hammer, label, f"用{s.label('item', step.tool)}", f"材料齊了，{label}")
    if isinstance(out, Halt | Hold):
        return out

    def note(_: object) -> None:
        q.used_ms, q.tries = s.now, q.tries + 1

    return s.once_sent(out, note)


def answer(s: Situation) -> Outcome:
    """The open list, when it is ours. Until the bag shows what came of it nothing else is done: with the hammer gone
    and the materials still there it looks as if the next hammer was to be bought."""
    made, quest = s.frame.make_list, s.quest
    if quest is not None and quest.piece and s.waiting(ActionKind.MAKE):
        return Hold("打造：等待結果")
    if made is None or made.kind != KIND or quest is None or not quest.piece:
        return None
    # The hammer is used up as soon as the list opens, and with it the step that asks for one.
    wanted = next((step.makes for step in quest.steps if step.makes), 0)
    if not wanted or wanted not in made.items:
        return None
    label = f"打造{_name(s, wanted)}"
    out = s.intent(ActionKind.MAKE, {"item": wanted}, Priority.SUPPORT, label, "照裝備清單做一把", None)

    def note(_: object) -> None:
        s.memory.pieces.made += 1
        # The hammer has done what it was used for (run.py asks).
        s.memory.quest.used_ms, s.memory.quest.tries = None, 0

    return s.once_sent(out, note)


def _name(s: Situation, item: int) -> str:
    goals = (goal for career in s.profile.gear_goals.careers.values() for goal in career.goals)
    return next((goal.name for goal in goals if goal.item == item), "") or s.label("item", item)
