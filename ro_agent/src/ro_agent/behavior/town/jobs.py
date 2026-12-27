"""Changing job: to the one the player has written down, and to no other (265 §5.8). It cannot be undone."""

from __future__ import annotations

from collections.abc import Sequence

from ro_agent.behavior import growth
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import goods, state, talk, travel
from ro_agent.behavior.town.places import Place, parse_place, same_map
from ro_agent.behavior.town.state import TALKING, JobChanging, Trip
from ro_agent.config.job_quests import SEXES, JobQuest, is_automatic
from ro_agent.config.models import JobChange
from ro_agent.engine.types import ActionKind, BagItem, Priority, Unit
from ro_agent.rules import job_tree, levels
from ro_agent.rules.first_jobs import (
    BASIC_LEVEL,
    BASIC_SKILL,
    NOVICES,
    SECOND_JOB_LEVEL,
    first_job,
)

# The new job shows within this time after the last word, and the gift in the bag within the other.
CHANGED_MS = 5_000
GIFT_MS = 2_000
WING_MS = 600_000


def quest_for(s: Situation, entry: JobChange) -> JobQuest | None:
    """The official quest, when that is the way to this job (behavior.job_quest)."""
    return None if entry.npc else s.profile.job_quests.get(job_tree.official(entry.to))


def is_job(s: Situation, name: str) -> bool:
    """Reborn and baby characters count as the job they look like."""
    known = job_tree.find(name)
    if known is not None:
        return s.me.job_id in known.every
    return s.me.job_name is not None and s.me.job_name.strip() == name.strip()


def _leads_to(s: Situation, index: int) -> bool:
    """Whether one goes from the job we have to this entry of job_change."""
    entries = s.config.job_change
    entry, quest = entries[index], quest_for(s, entries[index])
    if entry.from_job:
        return is_job(s, entry.from_job)
    if s.me.job_id is None:
        return False
    if job_tree.find(entry.to) is None:
        # A job that only this server has: from the one before it.
        return is_job(s, entries[index - 1].to) if index else s.me.job_id in NOVICES
    before = job_tree.before(entry.to, [earlier.to for earlier in entries[:index]])
    return s.me.job_id in before and (quest is None or not quest.before or s.me.job_id in quest.before)


def following(s: Situation) -> int | None:
    """Which entry of job_change comes next for the job we have. None: none, or the job is not known."""
    for index, entry in enumerate(s.config.job_change):
        if not _leads_to(s, index):
            continue
        quest = quest_for(s, entry)
        if not is_automatic(entry, s.profile.job_quests):
            _by_hand(s, index, entry)
        elif quest is not None and quest.sex and s.me.sex not in (None, quest.sex):
            # Told from the first job on, long before the level is there. The training goes on.
            why = f"公會只收{SEXES[quest.sex]}角色，這個角色不能轉，繼續練功"
            s.skip(f"轉職成{entry.to}", why, s.where("job_change", index))
        else:
            return index
    entries = s.config.job_change
    if entries and s.me.job_id is not None and not to_come(s) and not is_job(s, entries[-1].to):
        s.skip(f"轉職成{entries[-1].to}", f"從{s.me.job_name or '現在的職業'}轉不過去，繼續練功", s.where("job_change"))
    elif levels.is_last(s.me.base_exp_next) and levels.is_last(s.me.job_exp_next):
        # Seen live: a sage of 99/50 hunted on in a run of twelve hours, and nothing told that it was for nothing.
        why = "Base 和 Job 都滿級了，不會再升，接下來只賺錢。要繼續轉職，在方案加一行 job_change: 職業名稱"
        s.skip("下一個職業", why, s.where("job_change"))
    return None


def to_come(s: Situation) -> Sequence[JobChange]:
    """What the plan makes of us yet, the next one first; also what comes after one that has no quest so far."""
    at = next((index for index in range(len(s.config.job_change)) if _leads_to(s, index)), None)
    return () if at is None else s.config.job_change[at:]


def _by_hand(s: Situation, index: int, entry: JobChange) -> None:
    """The player has been told at the start whom to see (config.rules). Until then the training goes on."""
    if (s.me.job_level or 0) >= level_of(s, entry):
        s.skip(f"轉職成{entry.to}", "這個職業的任務要自己做，先繼續練功", s.where("job_change", index))


def due(s: Situation) -> int | None:
    """The one to change to now by a talk or two on a trip."""
    at = ripe(s)
    if at is None or quest_for(s, s.config.job_change[at]) is not None:
        return None
    if s.memory.town.job is None and s.now < s.memory.town.unmended.get("job", (0, 0))[1]:
        s.skip(f"轉職成{s.config.job_change[at].to}", "上次沒有成功，晚一點再試", s.where("job_change", at))
        return None
    if goods.guild_is_far(s) and (goods.no_wing_home(s) or s.now < (s.memory.town.wing_again_ms or 0)):
        entry = s.config.job_change[at]
        s.skip(f"轉職成{entry.to}", "還沒有蝴蝶翅膀，從那裡走回來太遠或沒有路", s.where("job_change", at))
        return None
    return at


def ripe(s: Situation) -> int | None:
    """The one we have the level for."""
    at = following(s)
    if at is None or s.me.job_level is None:
        return None
    entry = s.config.job_change[at]
    level = level_of(s, entry)
    if s.me.job_level < level:
        why = f"Job {s.me.job_level}，要到 {level}"
        s.skip(f"轉職成{entry.to}", why, s.where("job_change", at))
        return None
    if (s.me.base_level or 0) < (base := base_level_of(s, entry)):
        s.skip(f"轉職成{entry.to}", f"Base {s.me.base_level}，要到 {base}", s.where("job_change", at))
        return None
    return at


def level_of(s: Situation, entry: JobChange) -> int:
    """What the player says, else what is best for the job; a quest may ask for more."""
    if entry.at_job_level:
        return entry.at_job_level
    quest, known = quest_for(s, entry), job_tree.find(entry.to)
    if quest and (last := quest.last_levels.get(s.me.job_id or 0)):
        # Not reborn, there are no more than 50 to be had.
        return last
    return max(quest.job_level if quest else 0, known.job_level if known else SECOND_JOB_LEVEL)


def base_level_of(s: Situation, entry: JobChange) -> int:
    if entry.at_base_level:
        return entry.at_base_level
    if entry.npc:
        return 0
    quest, known = quest_for(s, entry), job_tree.find(entry.to)
    return max(quest.base_level if quest else 0, known.base_level if known else 0)


def _is_first(name: str) -> bool:
    known = job_tree.find(name)
    return known is not None and known.tier == job_tree.FIRST


def other_profile(s: Situation) -> int | None:
    """The entry that has made us what we are, when it names settings that are not in use yet: also after a stop in
    between, or when the player begins with a character that has changed already."""
    entries = list(enumerate(s.config.job_change))
    at = next((index for index, entry in reversed(entries) if is_job(s, entry.to)), None)
    return at if at is not None and s.config.job_change[at].then not in ("", s.profile.name) else None


def wanted(s: Situation) -> bool:
    return s.memory.town.job is not None or due(s) is not None or other_profile(s) is not None


def not_ready(s: Situation, to: str) -> Halt | None:
    """The guilds take only novices who know all of the basic skill. Asked once the points have been spent."""
    if not _is_first(to) or "skills" in s.frame.unread:
        return None
    level = next((k.level for k in s.frame.skills if k.skill_id == BASIC_SKILL), 0)
    if level >= BASIC_LEVEL:
        return None
    text = f"要轉職成{to}，基本技能要 Lv{BASIC_LEVEL}，現在是 Lv{level}；請把技能點用在基本技能，再繼續"
    return Halt("job_not_ready", text)


def _stops(entry: JobChange) -> Sequence[tuple[Place, Sequence[tuple[str, ...]]]]:
    if entry.npc:
        place = parse_place(entry.npc)
        return () if place is None else ((place, [(text,) for text in entry.options]),)
    known = first_job(entry.to)
    if known is None:
        return ()
    return [(Place(*stop.place), [(text,) for text in entry.options] or stop.menus) for stop in known.stops]


def change(s: Situation, trip: Trip) -> Outcome:
    """None: done, or nothing to do."""
    town = s.memory.town
    if town.job is None:
        if (at := due(s)) is not None:
            town.job = JobChanging(at)
        elif (at := other_profile(s)) is not None:
            # What came with the job is the player's business by now.
            town.job = JobChanging(at, gift_done=True)
        else:
            return None
    job = town.job
    entry = s.config.job_change[job.index]
    source, label = s.where("job_change", job.index), f"轉職成{entry.to}"
    changed = is_job(s, entry.to)
    talking = (s.frame.dialog is not None and s.frame.dialog.open) or s.waiting(*TALKING) is not None
    if changed and not talking:
        town.talk = None
        return _afterwards(s, trip, job, entry)
    stops = _stops(entry)
    if job.stop >= len(stops):
        if job.told_ms is not None and s.now - job.told_ms < CHANGED_MS:
            return Hold("等待轉職結果")
        town.job = None
        now = s.me.job_name or "原來的職業"
        return Halt("job_unchanged", f"{label}：和 NPC 說完了，職業還是{now}，請看畫面上 NPC 說了什麼")
    place, menus = stops[job.stop]
    if (closing := travel.close_windows(s)) is not None:
        return closing
    # A guild is indoors: the warper goes to the town it is in.
    known = first_job(entry.to)
    town_map = place.map if entry.npc or known is None else known.town
    away = not same_map(s.profile.names, s.me.map, place.map)
    if away and goods.guild_is_far(s) and goods.lacks_the_wing(s) and town.wing_again_ms is None:
        # The shops had none, or the bag no room. Once more later; after that the money for the Kafra has to do.
        town.job, town.wing_again_ms = None, s.now + WING_MS
        trip.note(f"沒買到蝴蝶翅膀，{label}晚一點再去")
        return None
    if away and (out := travel.by_warper(s, town_map)) is not None:
        s.memory.town.far = True
        return out
    there = travel.to_npc(s, place, label, source)
    if not isinstance(there, Unit):
        return there
    if town.talk is None and (points := growth.last_points(s, needed=True)) is not None:
        # The level came on the way, and one point waits for the end of the trip (growth.MANY). Seen live: a novice with
        # basic skill 8 and one point left asked the priest for four minutes.
        return points

    def choose(options: Sequence[str], menu: int) -> int | None:
        return talk.pick(menus[menu])(options, menu) if menu < len(menus) else None

    out = talk.converse(s, there, f"job:{job.index}:{job.stop}", choose, label, source)
    if out is not None:
        return out
    town.talk, job.stop, job.told_ms = None, job.stop + 1, s.now
    return Hold("等待轉職結果")


def _afterwards(s: Situation, trip: Trip, job: JobChanging, entry: JobChange) -> Outcome:
    """We have the job: take the weapon that came with it, then go on by the settings meant for it."""
    town = s.memory.town
    if job.changed_ms is None:
        job.changed_ms = s.now
    if (out := _gift(s, trip, job, entry)) is not None:
        return out
    if not entry.then or entry.then == s.profile.name:
        town.job = None
        return None
    if job.switch_ms is None:
        job.switch_ms = s.now
        return Hold(f"已轉職成{entry.to}，改用方案「{entry.then}」", profile=entry.then)
    if s.now - job.switch_ms < state.SWITCH_MS:
        return Hold(f"等待換成方案「{entry.then}」")
    town.job = None
    return Halt("profile_not_loaded", f"已轉職成{entry.to}，但方案「{entry.then}」換不過去，原因在上面的紀錄")


def _gift(s: Situation, trip: Trip, job: JobChanging, entry: JobChange) -> Outcome:
    known = first_job(entry.to)
    if known is None or job.gift_done:
        return None
    if s.waiting(ActionKind.EQUIP, ActionKind.USE_ITEM):
        return Hold("等待換上新武器的結果")
    # A bow is of no use without arrows, and those are put on only by settings that name them.
    if known.boxes and not entry.then and not s.config.combat.auto_ammo and s.profile.training is None:
        job.gift_done = True
        return None
    source = s.where("job_change", job.index)
    for item_id in known.boxes:
        box = _in_bag(s, item_id)
        if box is not None and item_id not in job.opened:
            job.opened.add(item_id)
            args = {"index": box.index, "item_id": item_id, "fingerprint": box.fingerprint, "amount": 1}
            name = box.name or "箭筒"
            return s.intent(ActionKind.USE_ITEM, args, Priority.SUPPORT, f"打開{name}", "轉職送的", source)
    gift = _in_bag(s, known.gift) if known.gift else None
    if gift is None:
        assert job.changed_ms is not None
        if known.gift and s.now - job.changed_ms < GIFT_MS:
            return Hold("等待轉職送的武器")
        job.gift_done = True
        return None
    job.gift_done = True
    args = {"index": gift.index, "item_id": gift.item_id, "fingerprint": gift.fingerprint}
    return s.intent(ActionKind.EQUIP, args, Priority.SUPPORT, f"換上{gift.name or '新武器'}", "轉職送的", source)


def _in_bag(s: Situation, item_id: int) -> BagItem | None:
    return next((b for b in s.frame.bag if b.item_id == item_id and not b.equipped and b.amount > 0), None)
