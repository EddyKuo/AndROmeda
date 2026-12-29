"""The bet on a race of six monsters in Hugel (npc/other/monster_race.txt), the only way to holy water that is open
every day to whoever has no acolyte: three medals of a bet that was won are six bottles of it.

Whoever sells the tickets shows the luck and the HP of all six, and from both one can tell how often each of them will
stop on the way. It is a small help: over many races made up by the same rules the best of them won 21 in 100, any of
them 17.
"""

from __future__ import annotations

import re
from dataclasses import replace

from ro_agent.behavior.job_quest import dialog, way
from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town.places import Place, npc_at
from ro_agent.behavior.town.state import count
from ro_agent.behavior.town.talk import plain
from ro_agent.config.job_quests import QuestStep
from ro_agent.engine.types import Unit

RUNNERS = 6
# Up to which luck: from how much HP on there is one stop less, how many stops there are with less, and how many of
# the cells that make faster lie on the lane.
STOPS = ((10, 0, 4, 0), (30, 0, 3, 0), (40, 40, 3, 1), (50, 30, 4, 2), (60, 20, 5, 3), (70, 10, 6, 4))
# In that one group it is the other way round: the stop more is for those with much HP.
WORSE_WITH_HP, MUCH_HP = 30, 50
FASTER = 0.1
TICKET, MEDAL, ENOUGH = 7514, 7515, 3
# Which of the answers of the step it is: 0 is how they are, 1 to 6 the runners.
CLAIM, LEAVE = 7, 8
# Where the giver of the medals is seen from.
SEAT = 70, 42
# What the talk has changed shows in the bag within this time; and so many talks for nothing are too many.
SETTLE_MS, MOST_TALKS = 1_500, 4


def stops(luck: int, hp: int) -> float:
    """How often it stops on the way to the finish: the less, the better."""
    most, enough, many, faster = next((row for row in STOPS if luck <= row[0]), STOPS[-1])
    fewer = hp < MUCH_HP if most == WORSE_WITH_HP else hp >= enough
    return many - fewer - FASTER * faster


def shown(text: str) -> dict[int, tuple[int, int]]:
    """``Monster 3 [Luck: 35] [HP: 42]`` in any language: the number of each, and its luck and HP."""
    rows = re.findall(r"([1-6])\s*\[[^\]\d]*(\d+)\]\s*\[[^\]\d]*(\d+)\]", text)
    return {int(number): (int(luck), int(hp)) for number, luck, hp in rows}


def best(runners: dict[int, tuple[int, int]]) -> int:
    return min(runners, key=lambda number: (stops(*runners[number]), number))


def step(s: Situation, q: QuestMemory, step: QuestStep, name: str) -> Outcome:
    """We are at the track. ``npcs``: who sells the tickets before the race, who gives the medals after it, and who
    leads out. All of us are carried out five minutes after the end."""
    q.led_ms = s.now
    if q.told_ms is not None and s.now - q.told_ms < SETTLE_MS:
        return Hold(f"{name}：等待背包更新")
    seller, giver, guide = step.npcs
    if count(s.frame.bag, MEDAL) >= ENOUGH:
        return _speak(s, q, step, guide, LEAVE, f"{name}：獎牌夠了，請人送我們出去")
    if count(s.frame.bag, TICKET):
        if q.let_in < MOST_TALKS and npc_at(s.frame, Place(giver[0], giver[1:])) is not None:
            return _speak(s, q, step, giver, CLAIM, f"{name}：領獎牌")
        why = "這一場沒押中，等下一場" if q.let_in else "已經押好，等比賽結束"
        return _sit(s, step, f"{name}：{why}")
    q.let_in = 0
    if q.runners is None and len(found := shown(plain(q.heard))) == RUNNERS:
        q.runners = found
    if q.runners == {}:
        return _sit(s, step, f"{name}：這一場來不及押，等下一場")
    if q.runners is None:
        out = _speak(s, q, step, seller, 0, f"{name}：先看六隻魔物的狀態")
    else:
        number = best(q.runners)
        luck, hp = q.runners[number]
        out = _speak(s, q, step, seller, number, f"{name}：押魔物{number}（幸運 {luck}、HP {hp:,}）")
    if isinstance(out, Halt) and out.code == "npc_missing":
        # The race has begun without us, and he is gone.
        q.runners = {}
        return Hold(f"{name}：這一場來不及押，等下一場")
    return out


def _speak(
    s: Situation, q: QuestMemory, step: QuestStep, who: tuple[str, int, int], answer: int, label: str
) -> Outcome:
    npc = way.to(s, replace(step, npcs=(who,)), label)
    if not isinstance(npc, Unit):
        return npc
    if q.talk is None and answer == CLAIM:
        # He says no more than that it was another one, and leaves us the ticket.
        q.let_in += 1
    return dialog.begin(s, q, npc, replace(step, answers=(step.answers[answer],)), label)


def _sit(s: Situation, step: QuestStep, label: str) -> Outcome:
    here = replace(step, npcs=((step.npcs[0][0], *SEAT),), stands={})
    return way.to_cell(s, here, label, "這裡看得到誰在發獎牌") or Hold(label)
