"""A party of our own, with nobody else in it: whoever opens a private instance (副本) asks for one, and speaks only to
its leader (rathena npc/re/instances, ``getcharid(1)`` and ``is_party_leader()``).

It is left again once the quests have no more use for it, but only where the settings want us in another one
(behavior/company.py): nobody else is hindered by it.
"""

from __future__ import annotations

from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.engine.types import ActionKind, Priority

# clif_parse_CreateParty2 (rathena map/clif.cpp) asks for this level of the basic skill.
CREATE_LEVEL = 7
# Of a name that somebody has already the next one is tried, so often.
MAX_REFUSALS = 4
# NAME_LENGTH without its end (rathena), in the bytes of the game's own letters: two for each of ours.
NAME_BYTES = 23
# Twice asked to open it and twice to let us in, and we are still outside: so long until the next two rounds, so often.
STALE_TRIES, STALE_MS, STALE_WAITS = 4, 60_000, 5


def lead(s: Situation, name: str) -> Outcome:
    """None: we lead a party."""
    info, here = s.frame.party_info, s.frame.party
    label = f"{name}：副本要有隊伍才能開"
    if info is None or here is None:
        return Halt("quest_by_hand", f"{label}，但看不到隊伍的資料（遊戲客戶端太舊，或沒有授權）")
    if s.waiting(ActionKind.PARTY_CREATE) is not None:
        return Hold(f"{label}，等待建立隊伍")
    if info.name is not None:
        if any(member.is_self and not member.leader for member in here):
            return Halt("quest_by_hand", f"{label}，而且要由隊長開。我們在隊伍「{info.name}」裡不是隊長")
        return None
    if not s.knows_basics(CREATE_LEVEL):
        return Halt("quest_by_hand", f"{label}，要先學會基本技能 {CREATE_LEVEL} 級")
    refused = s.memory.town.failed(ActionKind.PARTY_CREATE)
    if refused >= MAX_REFUSALS or not s.me.name:
        why = s.memory.town.failures.pop(ActionKind.PARTY_CREATE, (0, "沒有角色名稱"))[1]
        return Halt("quest_by_hand", f"{label}，但建立不了（{why}）。請自己建立一個隊伍再繼續")
    called = name_of(s.me.name, refused)
    return s.intent(ActionKind.PARTY_CREATE, {"name": called}, Priority.SUPPORT, f"建立隊伍「{called}」", label, None)


def outlast(s: Situation, q: QuestMemory, name: str) -> Outcome:
    """A party has one instance at a time, and that of the last story lives on for five minutes after we have left it
    (rathena map/instance.cpp:637, db/re/instance_db.yml ``IdleTimeOut``). Nobody can leave the party meanwhile either
    (map/party.cpp:776, conf/battle/instance.conf ``instance_block_leave``), so there is only to wait. None: that is
    not it, or it has been waited for."""
    if q.waits >= STALE_WAITS or q.tries < STALE_TRIES:
        return None
    if q.stale_ms is None:
        q.stale_ms = s.now
    if (left := STALE_MS - (s.now - q.stale_ms)) > 0:
        return Hold(f"{name}：副本開不了，多半是隊伍上一個副本還沒關，{-(-left // 1000)} 秒後再試")
    q.waits, q.stale_ms, q.tries = q.waits + 1, None, 0
    return None


def name_of(own: str, number: int = 0) -> str:
    """Our own name, which no other character has; and a number after it, should a party be called that already."""
    tail = str(number + 1) if number else ""
    while len(own.encode("cp950", "replace")) + len(tail) > NAME_BYTES:
        own = own[:-1]
    return own + tail


def is_ours(s: Situation) -> bool:
    """Made for an instance, and nobody else in it."""
    info, here = s.frame.party_info, s.frame.party
    if info is None or info.name is None or not s.me.name or here is None or len(here) != 1:
        return False
    return here[0].is_self and info.name in {name_of(s.me.name, number) for number in range(MAX_REFUSALS)}
