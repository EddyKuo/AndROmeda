"""A trial that is a whole private instance: people to speak to, doors to go through and rooms to clear, one after the
other, until somebody at its end lets us out.

How far such a place has got is known only to the server. So every act is over when something can be seen: somebody else
has come out, we have been set down elsewhere, a quest has come into the log or left it. And each does no harm when it
is done once more, for after a restart or a death we begin with the act of the room we stand in, or else with the first
one, and pass over what has been done: nobody stands there any more, and an empty room is soon walked.

What the acts are stands in the quest's file (``trial_data`` of kind ``tour``; the words are explained in
tools/datagen/build_agent_jobs.py). As in the other trials nobody else has a turn.
"""

from __future__ import annotations

from collections.abc import Mapping, Sequence
from dataclasses import replace
from typing import Any

from ro_agent.behavior import combat, recovery
from ro_agent.behavior.job_quest import arena, course, dialog
from ro_agent.behavior.job_quest.progress import within
from ro_agent.behavior.job_quest.state import QuestMemory, Tour
from ro_agent.behavior.memory import CASTS
from ro_agent.behavior.monsters import Assessed
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import travel
from ro_agent.behavior.town.places import Place
from ro_agent.behavior.town.state import TALKING, count
from ro_agent.config.job_quests import QuestStep, answer_of
from ro_agent.engine.types import NO_WAY, ActionKind, Cell, Intent, Priority, Unit, UnitKind
from ro_agent.rules.geometry import square_distance

# On a round whoever is seen so near is fought; the others wait until we come to them.
SEEN_CELLS = 14
# There is room to step back from what is fought.
ANYWHERE = (0, 0, 511, 511)
# So near to a point of a round it counts as seen.
POINT_CELLS = 3
# So many potions are left for the next fight when nobody is on us.
SPARE = 10
# After a talk, or when the last of them has fallen, the next one comes out within this time: some first tell a story.
COMES_MS = 12_000
# Monsters that a talk has called come this much later than we do, and an empty room is only empty after that.
LATE_MS = 5_000
# So often one and the same is spoken to, or stepped on, for nothing.
MOST_TALKS, MOST_STEPS = 4, 4
# What is stepped on works within this time. Then off it and on again.
WORKS_MS, OFF_CELLS = 4_000, 4
# Somebody whom our blows have not hurt for so long is behind something.
IN_VAIN_MS = 25_000
# So long after the first way that came to nothing it may still be a scene that holds us.
SCENE_MS = 60_000
# And so long until the next way is tried.
STILL_MS = 1_500
# So often through the whole list without an end of it.
MOST_ROUNDS = 3


def step(s: Situation, q: QuestMemory, name: str, step: QuestStep) -> Outcome:
    me, trial, t = s.me.cell, step.trial, q.tour
    if me is None:
        return Hold(f"{name}：自己的位置未知")
    acts: Sequence[Mapping[str, Any]] = trial["acts"]
    if t.at < 0:
        t.at, t.since_ms = _begun(acts, me), s.now
    if (out := _keep_alive(s)) is not None:
        return out
    while t.at < len(acts) and _done(s, t, acts[t.at], me):
        t = q.tour = _next(s, t)
    if (astray := _elsewhere(trial, acts, t.at, me)) is not None:
        t = q.tour = _next(s, t)
        t.at = astray
    if t.at >= len(acts):
        t.at, t.rounds = 0, t.rounds + 1
        if t.rounds >= MOST_ROUNDS:
            t.rounds = 0
            return Halt("quest_stuck", f"{name}：能做的都做了 {MOST_ROUNDS} 遍，還是沒有結束")
        return Hold(f"{name}：還沒有結束，從頭再看一遍")
    act = acts[t.at]
    label = f"{name}：{act['text']}"
    if prey := _prey(s, t, trial, act):
        t.empty_ms = None
        # Whoever is on us before those have come whom this act is about is not one of them.
        t.fought = t.fought or not (meant := act.get("kills")) or any(m.unit.class_id in meant for m in prey)
        return _fight(s, t, trial, prey, label)
    if s.me.attack_target is not None and not s.waiting(ActionKind.STOP_ATTACK):
        return s.intent(ActionKind.STOP_ATTACK, {}, Priority.DANGER, label, "這裡打完了", None)
    if (out := course.breathe(s, t.course, {}, label)) is not None:
        return out
    if s.me.sitting:
        return arena.stand_up(s, name)
    if not s.waiting(ActionKind.NAVIGATE, ActionKind.MOVE_TO) and isinstance(buff := combat.buffs(s), Intent):
        return buff
    if t.held is not None and t.held[0] == me and s.now < t.still_ms:
        return Hold(f"{label}：現在走不動，等他們說完")
    if "speaks" in act:
        out = _speak(s, q, t, act, step, label)
    elif "round" in act:
        out = _walk_round(s, t, trial["map"], act, label)
    elif "picks" in act:
        out = _pick(s, t, trial["map"], act, me, label)
    elif "waits" in act:
        # A chat room at whose door one waits for his turn.
        room = {"stand": act["waits"], "room": act["chat"], "saves": False}
        out = arena.wait(s, q, label, room, me)
    else:
        out = _tread(s, t, trial["map"], act, me, label)
    if isinstance(out, Halt) and out.code == "no_route" and _in_a_scene(s, t, me):
        return Hold(f"{label}：現在走不動，等他們說完")
    return out


def answered(q: QuestMemory, now: int) -> None:
    """A talk has ended."""
    q.tour.talks, q.tour.told_ms = q.tour.talks + 1, now


def _begun(acts: Sequence[Mapping[str, Any]], me: Cell) -> int:
    """The first act of the room we stand in, else the very first."""
    return next((at for at, act in enumerate(acts) if "room" in act and within(tuple(act["room"]), me)), 0)


def _elsewhere(trial: Mapping[str, Any], acts: Sequence[Mapping[str, Any]], at: int, me: Cell) -> int | None:
    """A map of many small floors with doors that lead one way: whoever has been set down on another one than that of
    the act goes on with the first act there is for it. None: we are where we should be."""
    x, y = me
    here = next(
        (n for n, rows in enumerate(trial.get("floors", ())) if any(b == y and x1 <= x <= x2 for b, x1, x2 in rows)),
        None,
    )
    if here is None or (at < len(acts) and acts[at]["on"] == here):
        return None
    return next((n for n, act in enumerate(acts) if act["on"] == here), None)


def _in_a_scene(s: Situation, t: Tour, me: Cell) -> bool:
    """While they talk over our head the server lets nobody walk (setpcblock), and tells nobody. Seen live: the second
    toad had fallen, three ways in a row came to nothing, and the maze was given up."""
    if t.held is None or t.held[0] != me:
        t.held = me, s.now
    t.still_ms = s.now + STILL_MS
    s.memory.town.failures.clear()
    # Seen live in the temple of Rachel: the fight had led us away from the end of a way, and for a minute it was said
    # that we were there.
    s.memory.town.arrived = None
    return s.now - t.held[1] < SCENE_MS


def _next(s: Situation, t: Tour) -> Tour:
    town = s.memory.town
    town.failures.clear()
    town.missing_ms = None
    return Tour(at=t.at + 1, rounds=t.rounds, since_ms=s.now)


def _keep_alive(s: Situation) -> Outcome:
    drink = recovery.use_recovery_item(s)
    if drink is None and len(s.on_us) >= course.CROWD:
        drink = recovery.fill_up(s, course.CROWD_PCT, 0)
    if drink is None and not s.on_us:
        drink = recovery.fill_up(s, course.CROWD_PCT, SPARE)
    return drink if isinstance(drink, Intent) else recovery.heal_in_a_trial(s)


# --- when an act is over -------------------------------------------------------------------------


def _done(s: Situation, t: Tour, act: Mapping[str, Any], me: Cell) -> bool:
    if t.passed:
        return True
    until = act.get("until") or {}
    if "count" in until:
        killed = _killed(s, act)
        t.killed = killed if t.killed is None else t.killed
        return killed - t.killed >= int(until["count"])
    # A door that opens is a unit too, but none of the people.
    if "out" in until and any(_stands(s, (x, y), UnitKind.NPC, UnitKind.WARP) for x, y in until["out"]):
        return True
    if "gone" in until:
        return t.talks > 0 and "units" not in s.frame.unread and not any(_stands(s, (x, y)) for x, y in until["gone"])
    if "at" in until:
        x, y, cells = until["at"]
        return square_distance(me, (x, y)) <= int(cells)
    if "log" in until or "no_log" in until:
        if "quests" in s.frame.unread:
            return False
        log = {entry.quest_id for entry in s.frame.quests or ()}
        return until["log"] in log if "log" in until else until["no_log"] not in log
    if "after_ms" in until:
        # He goes on speaking over his head, and only then has it been of use.
        since = t.there_ms if "treads" in act else t.told_ms
        return since is not None and s.now - since >= int(until["after_ms"])
    if until:
        return False
    if "picks" in act:
        return count(s.frame.bag, act["item"]) > 0
    # Nothing is said: one talk will do, one step on it.
    return "speaks" in act and t.talks > 0


def _killed(s: Situation, act: Mapping[str, Any]) -> int:
    return sum(s.context.counters.get(f"kills:{mob}", 0) for mob in act["kills"])


def _stands(s: Situation, cell: Cell, *kinds: UnitKind) -> bool:
    kinds = kinds or (UnitKind.NPC,)
    return any(unit.kind in kinds and square_distance(unit.cell, cell) <= 1 for unit in s.frame.units)


# --- fighting ------------------------------------------------------------------------------------


def _prey(s: Situation, t: Tour, trial: Mapping[str, Any], act: Mapping[str, Any]) -> list[Assessed]:
    """On a round all that live here; else only whoever is on us. Never what cannot be hurt."""
    never, kills = trial.get("never", ()), act.get("kills") or trial.get("kills") or ()
    found = []
    for m in s.monsters:
        if m.unit.hp == 0 or m.unit.class_id in never or m.distance == NO_WAY or m.unit.key in t.given_up:
            continue
        on_us = m.unit.key in s.on_us
        near = m.distance is not None and m.distance <= SEEN_CELLS
        if on_us or ("round" in act and near and (not kills or m.unit.class_id in kills)):
            found.append(m)
    return found


def _fight(s: Situation, t: Tour, trial: Mapping[str, Any], prey: list[Assessed], label: str) -> Outcome:
    if s.me.sitting:
        return arena.stand_up(s, label)
    if s.waiting(ActionKind.NAVIGATE):
        if s.waiting(ActionKind.CANCEL_NAVIGATION):
            return Hold(f"{label}，等待導航取消")
        return s.intent(ActionKind.CANCEL_NAVIGATION, {}, Priority.MOVE, "取消導航", label, None)
    others = {m.unit.key for m in s.monsters} - {m.unit.key for m in prey}
    everybody = s.monsters
    s.monsters = prey
    s.packs = True
    s.stands = (s.me.hp or 0) * 100 >= trial.get("stays", 101) * (s.me.max_hp or 1)
    out = course.fight(s, t.course, {"box": ANYWHERE, "shuns": trial.get("shuns", ())}, {"clear": "all"}, label)
    s.monsters = [*s.monsters, *(m for m in everybody if m.unit.key in others)]
    _watch(s, t)
    return out


def _watch(s: Situation, t: Tour) -> None:
    """Give up whoever is not hurt by all that we do: he stands behind a wall that the client does not know of."""
    target = s.target
    if target is None:
        return
    seen = target.unit.key, target.unit.hp
    if seen != t.beaten:
        t.beaten, t.beaten_ms = seen, s.now
    elif s.now - t.beaten_ms > IN_VAIN_MS:
        t.given_up.add(target.unit.key)
        t.course.target = None


# --- the acts ------------------------------------------------------------------------------------


def _speak(s: Situation, q: QuestMemory, t: Tour, act: Mapping[str, Any], step: QuestStep, label: str) -> Outcome:
    """To each of ``speaks``, one after the other."""
    people = act["speaks"]
    x, y = people[t.leg % len(people)]
    # Who goes on speaking over his head has heard us: there is no need to speak to him again before that is over.
    scene = act.get("wait_ms", max(COMES_MS, (act.get("until") or {}).get("after_ms", 0)))
    if t.told_ms is not None and t.talks and s.now - t.told_ms < scene:
        return Hold(f"{label}，等反應")
    if t.talks >= MOST_TALKS:
        return _pass_over(t, label, "說了幾次都沒有反應")
    place = Place(step.trial["map"], (x, y))
    if "back" in act:
        # From there and no nearer: what he opens lies at his feet, and would take us along in the middle of his words.
        stand = (act["back"][0], act["back"][1])
        if s.me.cell is None or square_distance(s.me.cell, stand) > 0:
            return arena.go(s, stand, label, "站開一點再說")
        npc = travel.npc_there(s, place, label)
    else:
        npc = travel.to_npc(s, place, label, None, act.get("cells", travel.NPC_CELLS))
    if isinstance(npc, Halt) and npc.code == "npc_missing":
        s.memory.town.missing_ms = None
        if not _is_late(s, t, act):
            return Hold(f"{label}：等他過來")
        t.leg += 1
        if t.leg < len(people):
            return Hold(f"{label}：這裡沒有人，換下一個")
        return _pass_over(t, label, "沒有人在，應該做過了")
    if not isinstance(npc, Unit):
        return npc
    if s.me.casting or s.waiting(*CASTS):
        # The client refuses a click meanwhile, and one that was refused would count.
        return Hold(f"{label}：等技能放完")
    if act.get("silent"):
        # He opens no window: he says it over his head, or something happens.
        if s.waiting(*TALKING):
            return Hold(f"{label}：等 NPC 回應")
        click = s.intent(ActionKind.DIALOG_TALK, {"target": npc.key}, Priority.SUPPORT, label, "點一下", None)
        # Seen live: still walking we were told to walk the last steps first, and the talk that never was counted.
        return s.once_sent(click, lambda _: _has_heard(t, s.now))
    about = step
    if "answers" in act:
        about = replace(about, answers=(*(answer_of(row) for row in act["answers"]), *step.answers))
    if any("then" in other for other in step.trial["acts"]):
        about = replace(about, then=act.get("then", 0))
    if "resumes_ms" in act:
        about = replace(about, resumes_ms=act["resumes_ms"])
    out = dialog.begin(s, q, npc, about, label)
    if isinstance(out, Halt) and out.code == "dialog_stuck":
        # He has said it all before, or has not finished with somebody else.
        s.memory.town.failures.clear()
        t.talks, t.told_ms = t.talks + 1, s.now
        return Hold(f"{label}：他沒有反應")
    return out


def _has_heard(t: Tour, now: int) -> None:
    t.talks, t.told_ms = t.talks + 1, now


def _is_late(s: Situation, t: Tour, act: Mapping[str, Any]) -> bool:
    """Who is called for this act has had the time that he needs to come (``comes_ms``)."""
    return s.now - t.since_ms >= int(act.get("comes_ms", 0))


def _pass_over(t: Tour, label: str, why: str) -> Hold:
    t.passed = True
    return Hold(f"{label}：{why}，往下做")


def _walk_round(s: Situation, t: Tour, place: str, act: Mapping[str, Any], label: str) -> Outcome:
    points = [*act["strays"], act["round"][-1]] if t.strayed else act["round"]
    if "comes_ms" in act and not t.fought and t.leg == len(points) and not _is_late(s, t, act):
        return Hold(f"{label}，等怪出現")
    if t.leg < len(points):
        x, y = points[t.leg]
        out = travel.go(s, Place(place, (x, y)), act.get("near", POINT_CELLS), label, "看看還有沒有怪", None)
        if out is not None:
            return out
        t.leg += 1
        return Hold(f"{label}，走過 {t.leg} / {len(points)}")
    until = act.get("until") or {}
    if not until and t.fought and not t.again and len(points) > 1:
        # Seen live in the villa of the high priest: one of eleven was left behind a corner, and nothing went on.
        t.leg, t.again = 0, True
        return Hold(f"{label}，再走一圈")
    if "count" not in until:
        t.empty_ms = s.now if t.empty_ms is None else t.empty_ms
        # Without an end to be seen, but with a time: whoever has fallen here is still being talked about over our head,
        # and only then does the next one listen.
        # Monsters may come a little after us, where the act does not say itself how late they are (``comes_ms``).
        late = 0 if "comes_ms" in act else LATE_MS
        wait = act.get("wait_ms", COMES_MS if until else 0) if until or t.fought else late
        if s.now - t.empty_ms < wait:
            return Hold(f"{label}，等反應")
        if until and "strays" in act and not t.strayed:
            # Before the same way is walked again: whoever stood on it has been seen.
            t.leg, t.empty_ms, t.strayed = 0, None, True
            return Hold(f"{label}，路還沒開，到旁邊找走散的怪")
        if not until or not t.fought:
            return _pass_over(t, label, "這一圈都沒有怪了")
    t.leg, t.empty_ms, t.fought, t.strayed = 0, None, False, False
    return Hold(f"{label}，再走一圈")


def _pick(s: Situation, t: Tour, place: str, act: Mapping[str, Any], me: Cell, label: str) -> Outcome:
    """What somebody has dropped there. One of them will do."""
    if s.waiting(ActionKind.PICK_UP, ActionKind.MOVE_TO):
        return Hold(f"{label}，等待走動或撿起")
    if lying := [item for item in s.frame.ground_items if item.item_id == act["item"]]:
        best = min(lying, key=lambda item: (square_distance(me, item.cell), item.key))
        args = {"key": best.key, "item_id": best.item_id, "amount": best.amount}
        return s.intent(ActionKind.PICK_UP, args, Priority.LOOT, label, "地上有", None)
    x, y = act["picks"]
    if (out := travel.go(s, Place(place, (x, y)), POINT_CELLS, label, "走過去", None)) is not None:
        return out
    t.empty_ms = s.now if t.empty_ms is None else t.empty_ms
    if s.now - t.empty_ms < act.get("wait_ms", WORKS_MS):
        return Hold(f"{label}，等東西掉下來")
    return _pass_over(t, label, "地上沒有")


def _tread(s: Situation, t: Tour, place: str, act: Mapping[str, Any], me: Cell, label: str) -> Outcome:
    """A door, or whatever happens where somebody steps."""
    x, y = act["treads"]
    apart = square_distance(me, (x, y))
    if apart > act.get("near", 0):
        t.there_ms = None
        if apart > course.STRIDE:
            out = travel.go(s, Place(place, (x, y)), course.STRIDE, label, "走過去", None)
            return out or Hold(f"{label}，走過去")
        if s.waiting(ActionKind.MOVE_TO, ActionKind.NAVIGATE) or s.me.moving:
            return Hold(f"{label}，走動中")
        if s.memory.town.failed(ActionKind.MOVE_TO) >= arena.MAX_REFUSALS:
            if _in_a_scene(s, t, me):
                return Hold(f"{label}：現在走不動，等他們說完")
            return _pass_over(t, label, "走不過去")
        return arena.go(s, (x, y), label, "踩上去")
    if not act.get("until"):
        return _pass_over(t, label, "到了")
    t.there_ms = s.now if t.there_ms is None else t.there_ms
    if "after_ms" in act["until"] or s.now - t.there_ms < act.get("wait_ms", WORKS_MS):
        return Hold(f"{label}，等反應")
    t.there_ms, t.steps = None, t.steps + 1
    if t.steps >= MOST_STEPS:
        return _pass_over(t, label, "踩了幾次都沒有反應")
    back = act.get("back") or (x, y - OFF_CELLS)
    return arena.go(s, (back[0], back[1]), label, "沒有反應，退開再走一次")
