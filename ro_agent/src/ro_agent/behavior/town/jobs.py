"""Changing job: to the one the player has written down, and to no other (265 §5.8). It cannot be undone."""

from __future__ import annotations

from collections.abc import Sequence

from ro_agent.behavior import growth
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import goods, next_job, state, talk, travel
from ro_agent.behavior.town.places import Place, parse_place, same_map
from ro_agent.behavior.town.state import TALKING, JobChanging, Trip
from ro_agent.config.models import JobChange
from ro_agent.config.plan_name import plan_of
from ro_agent.engine.types import ActionKind, BagItem, Priority, Unit
from ro_agent.rules import job_tree
from ro_agent.rules.first_jobs import (
    BASIC_LEVEL,
    BASIC_SKILL,
    first_job,
)

# The new job shows within this time after the last word, and the gift in the bag within the other.
CHANGED_MS = 5_000
GIFT_MS = 2_000
WING_MS = 600_000


def due(s: Situation) -> int | None:
    """The one to change to now by a talk or two on a trip."""
    at = next_job.ripe(s)
    if at is None or next_job.quest_for(s, s.config.job_change[at]) is not None:
        return None
    if s.memory.town.job is None and s.memory.town.unmended.why_not("job", s.now):
        s.skip(f"轉職成{s.config.job_change[at].to}", "上次沒有成功，晚一點再試", s.where("job_change", at))
        return None
    if goods.guild_is_far(s) and (goods.no_wing_home(s) or s.now < (s.memory.town.wing_again_ms or 0)):
        entry = s.config.job_change[at]
        s.skip(f"轉職成{entry.to}", "還沒有蝴蝶翅膀，從那裡走回來太遠或沒有路", s.where("job_change", at))
        return None
    return at


def _is_first(name: str) -> bool:
    known = job_tree.find(name)
    return known is not None and known.tier == job_tree.FIRST


def wanted(s: Situation) -> bool:
    return s.memory.town.job is not None or due(s) is not None or next_job.other_profile(s) is not None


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
        elif (at := next_job.other_profile(s)) is not None:
            # What came with the job is the player's business by now.
            town.job = JobChanging(at, gift_done=True)
        else:
            return None
    job = town.job
    entry = s.config.job_change[job.index]
    source, label = s.where("job_change", job.index), f"轉職成{entry.to}"
    changed = next_job.is_job(s, entry.to)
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
    if (closing := talk.close_windows(s)) is not None:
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
        # Seen live: 500 arrows that came with the bow were put away by the settings of the novice, and the archer went
        # out with the 36 that its last Zeny paid for.
        trip.asked, trip.new_job = False, True
    if (out := _gift(s, trip, job, entry)) is not None:
        return out
    if not entry.then or entry.then == plan_of(s.profile.name):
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
            args = box.args(1)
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
    args = gift.args()
    return s.intent(ActionKind.EQUIP, args, Priority.SUPPORT, f"換上{gift.name or '新武器'}", "轉職送的", source)


def _in_bag(s: Situation, item_id: int) -> BagItem | None:
    return next((b for b in s.frame.bag if b.item_id == item_id and not b.equipped and b.amount > 0), None)
