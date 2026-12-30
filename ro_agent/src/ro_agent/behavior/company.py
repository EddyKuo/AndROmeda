"""The party that forms by itself (``party`` in the settings, 265 §5.6): asking and joining, the meeting in town, the
leader's care for the others in the field, and the way home together.

Nobody talks about it: each one goes by what the party list shows, that is who is online, on which map, where and with
how much HP. The rules are few, so that all of them come to the same view:

- Who stands in the party of the settings is ready for it. Everybody else trains alone.
- The leader in town means a meeting: whoever is somewhere else comes home, buys anew and goes to the meeting place.
- The leader somewhere else means: follow.
- One of us back in town means to the leader: go home as well.

Each wait has an end. Who did not come is not waited for again before the leader has seen them in the field.

Experience is shared within 15 levels only. Whoever is out of that range leaves, trains alone and joins again later: as
long as they stay, the server shares with nobody. What is picked up goes round, so the healer earns as much as the rest.
"""

from __future__ import annotations

from collections.abc import Mapping

from ro_agent.behavior import growth
from ro_agent.behavior.job_quest import own_party
from ro_agent.behavior.memory import TOO_OFTEN_DRY, Company, Memory
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import areas, departure, travel, warper
from ro_agent.behavior.town.places import Place, parse_place
from ro_agent.behavior.until import forget
from ro_agent.config.models import Party
from ro_agent.config.routes import FIGHT, HEAL, LEAD, PARTS, fitting, part_of
from ro_agent.engine.leader import cell_of, friends, is_dead, is_elsewhere, unit_of
from ro_agent.engine.types import ActionKind, Intent, JsonValue, PartyInfo, PartyMember, Priority, SourceRef
from ro_agent.rules import gates, map_names
from ro_agent.rules.first_jobs import NOVICES
from ro_agent.rules.geometry import square_distance
from ro_agent.rules.names import map_key
from ro_agent.rules.roles import RAISERS, role_of

# clif_parse_CreateParty2 (rathena map/clif.cpp) asks for this level of the basic skill.
CREATE_LEVEL = 7
# Asked anew after so long, whatever came of it.
AGAIN_MS = 60_000
# Asked again after we left for our level: we no longer see what level the leader has by now, so try.
LEFT_MS = 1_200_000
# The leader is on the way to somewhere else than a hunting ground or the town for so long: changing the job, most
# likely. The walk through other maps to a ground takes less.
STRAYED_MS = 90_000
# Out of sight of the party list for so long: a relog takes less.
GONE_MS = 60_000
# The street inside the south gate, away from every NPC. In other towns: beside the storage.
MEETING_PLACES = {"prontera": (156, 40)}
# So that they do not all want the same cell.
_SPOTS = ((0, 0), (2, 0), (-2, 0), (0, 2), (2, 2), (-2, 2), (0, 4), (2, 4), (-2, 4), (4, 0), (-4, 0), (4, 2))
SPOT_CELLS, HERE_CELLS = 2, 6
# Who only passes by does not count as there.
STANDS_MS = 4_000
# Home again so soon after we set out: that one comes after us alone.
TOO_SOON_MS = 180_000
# So many cells more than ``behind_cells`` are near enough to count as with us.
BESIDE_CELLS = 5
# Without a bite for this long it was another fight, for ``no_kill_sec``.
LULL_MS = 15_000
# Two who tell long stories before a gate, twice each, took the first of us four minutes.
STORY_MS, STORY_WAIT_MS = 720_000, 300_000
# After ``wait_for_member_sec`` nobody is waited for again for a while. Who is still on the way gets so many times as
# long.
EXCUSED_MS, ARRIVES = 120_000, 2
# So long after we have come in the party may still form.
FORMING_MS = 120_000

_KINDS = (
    ActionKind.PARTY_CREATE,
    ActionKind.PARTY_SHARE,
    ActionKind.PARTY_INVITE,
    ActionKind.PARTY_ANSWER,
    ActionKind.PARTY_LEAVE,
)
_LABEL = "自動組隊"


# --- who is who ----------------------------------------------------------------------------------


def part_in(s: Situation) -> str | None:
    """What we are in the party of the settings, once it is formed. None: it is not about us."""
    party = s.config.party
    if party is None or not s.me.name:
        return None
    if s.me.name == party.leader:
        return LEAD
    if s.me.name not in party.members:
        return None
    return HEAL if role_of(s.me.job_id) == "healer" else FIGHT


def _rule(s: Situation) -> Party:
    """Only where we have a part in one (``part_in``)."""
    assert s.config.party is not None
    return s.config.party


def is_ready(s: Situation) -> bool:
    party = s.config.party
    if party is None or s.me.job_id is None or s.memory.town.job is not None:
        return False
    if party.start == "first_job":
        return s.me.job_id not in NOVICES
    return (s.me.base_level or 0) >= party.start


def may_form(s: Situation) -> bool:
    """Just come into the game: the others are not in sight yet, and nobody goes far before they are. Seen live: the
    leader was off to a quest at the other end of the world, ten seconds before the four found their party."""
    us = s.memory.company
    if part_in(s) is None or us.part is not None or us.apart or us.alone_until_ms or not is_ready(s):
        return False
    return s.now - s.memory.town.session_ms < FORMING_MS


def _others(s: Situation, party: Party) -> list[PartyMember]:
    """Those of the settings who are online in our party."""
    names = {party.leader, *party.members}
    return [m for m in friends(s.frame) if m.name in names]


def _leader(s: Situation) -> PartyMember | None:
    party = s.config.party
    return None if party is None else next((m for m in _others(s, party) if m.name == party.leader), None)


def _in_town(s: Situation, map_name: str | None) -> bool:
    """Or in one of its shops. Seen live: who waited at the meeting place ran after the leader to the dealer."""
    return travel.is_home(s, map_name)


def weakest(s: Situation) -> int | None:
    """The map is for all of them, so the lowest level counts."""
    party = s.config.party
    levels = [m.level for m in _others(s, party) if m.level] if party is not None else []
    return min([*levels, s.me.base_level or 0]) or None


# --- what is seen --------------------------------------------------------------------------------


def _see(s: Situation) -> None:
    party, us = s.config.party, s.memory.company
    mine, info = part_in(s), s.frame.party_info
    if party is None or mine is None:
        if us.part is not None:
            forget(us, "party")
        return
    if info is None or s.frame.party is None:
        return
    others = _others(s, party)
    leader = next((m for m in others if m.name == party.leader), None)
    us.apart = _is_apart(s, party, others, us.apart, can_leave=info.items is not None)
    if leader is None or not _is_strange(s, leader):
        us.strayed_ms = None
    elif us.strayed_ms is None:
        us.strayed_ms = s.now
    if info.name == party.name and is_ready(s) and (others if mine == LEAD else leader is not None):
        us.seen_ms = s.now
        if not us.apart:
            us.left_at = us.left_ms = None
    if us.left_ms is not None and info.name is None:
        # We went ourselves: nobody to wait for.
        us.seen_ms = None
    if us.alone_until_ms:
        beside = [m for m in others if m.map and not is_elsewhere(m, s.frame) and not _in_town(s, m.map)]
        moved_on = leader is not None and leader.map is not None and not _in_town(s, leader.map)
        if s.now >= us.alone_until_ms or (beside if mine == LEAD else moved_on):
            us.alone_until_ms = 0
    together = us.seen_ms is not None and s.now - us.seen_ms < GONE_MS and not us.alone_until_ms and not us.apart
    if us.strayed_ms is not None and s.now - us.strayed_ms >= STRAYED_MS:
        together = False
    if (mine if together else None) != us.part:
        forget(us, "part")
        us.part = mine if together else None
    if us.part is not None:
        _see_others(s, us, others)


def in_range(levels: Mapping[str, int], leader: str, apart: int = 15) -> set[str]:
    """The most of them who can share with the leader: of two such groups the one with the higher levels. ``apart``:
    inter_athena.conf party_share_level."""
    best: set[str] = set()
    for low in sorted(set(levels.values()), reverse=True):
        group = {name for name, level in levels.items() if low <= level <= low + apart}
        if leader in group and len(group) > len(best):
            best = group
    return best


def _levels(s: Situation, others: list[PartyMember]) -> dict[str, int]:
    return {m.name: m.level for m in others if m.level} | {s.me.name or "": s.me.base_level or 0}


def _is_apart(s: Situation, party: Party, others: list[PartyMember], before: bool, *, can_leave: bool) -> bool:
    """Too many levels off to train with them. If nobody can leave, one such member spoils it for all."""
    levels = _levels(s, others)
    if party.leader not in levels or len(levels) < 2 or not s.me.base_level:
        return False
    if can_leave:
        return s.me.name not in in_range(levels, party.leader, party.share_levels)
    return max(levels.values()) - min(levels.values()) > (party.near_levels if before else party.share_levels)


def _is_strange(s: Situation, m: PartyMember) -> bool:
    """On a map that is no ground of theirs, no town and not on the way out of it."""
    plan = s.profile.training
    if plan is None or m.map is None or m.job_id is None or not is_elsewhere(m, s.frame) or _in_town(s, m.map):
        return False
    grounds = _grounds(s, m.job_id)
    before = {map_key(name) for ground in grounds for name in gates.maps_before(ground)}
    return bool(grounds) and map_key(m.map) not in grounds | before | warper.NEAR


def _grounds(s: Situation, job_id: int) -> set[str]:
    plan = s.profile.training
    stages = (*plan.of_job(job_id, leads=True), *plan.of_job(job_id)) if plan is not None else ()
    return {map_key(stage.map) for stage in stages if stage.map}


def hunts_there(s: Situation, m: PartyMember) -> bool:
    """On a map to train on, and not on the road to one: outside the town is where novices train. Without a route nobody
    can tell."""
    plan = s.profile.training
    if plan is None or m.job_id is None or not (stages := plan.of_job(m.job_id, leads=True)):
        return True
    if map_key(m.map) not in warper.NEAR:
        return any(map_key(m.map) == map_key(stage.map) or not stage.map for stage in stages)
    ours = fitting(stages, weakest(s) or 0)
    return ours is None or not ours.map or map_key(ours.map) == map_key(m.map)


def _goes_to(s: Situation, leader: PartyMember) -> str | None:
    """Where one follows them to. Who is let in somewhere only after a story is told it alone, each for themselves: we
    begin with ours while the leader is still busy with theirs."""
    if leader.map is None or leader.job_id is None:
        return leader.map
    here, grounds = map_key(leader.map), _grounds(s, leader.job_id)
    if here in grounds:
        return leader.map
    for ground in sorted(grounds & gates.GATES.keys()):
        gate = gates.GATES[ground]
        if gate.first and here in gates.maps_before(ground) and (weakest(s) or 0) >= gate.level:
            return ground
    return leader.map


def who_raises(s: Situation) -> str | None:
    """A friend of the party who is near enough and learned to raise the dead."""
    if s.memory.company.part is None or s.me.cell is None:
        return None
    for m in friends(s.frame):
        cell = cell_of(m, s.frame)
        if m.job_id in RAISERS and cell is not None and is_dead(m, s.frame) is not True:
            if square_distance(cell, s.me.cell) <= _rule(s).raise_cells:
                return m.name
    return None


def _see_others(s: Situation, us: Company, others: list[PartyMember]) -> None:
    trip = s.memory.town.trip
    if trip is not None and trip is not us.trip:
        # Whatever it is for, it ends with a meeting.
        us.trip, us.away, us.waiting_ms = trip, False, None if us.part == LEAD else us.waiting_ms
    for m in others:
        cell = cell_of(m, s.frame)
        if m.name not in us.stood or us.stood[m.name][0] != cell:
            us.stood[m.name] = cell, s.now
        if us.part != LEAD:
            continue
        dead = is_dead(m, s.frame) is True and not is_elsewhere(m, s.frame)
        if dead and m.name not in us.down and us.away:
            s.memory.training.dry += 1
        (us.down.add if dead else us.down.discard)(m.name)
        if us.away and cell is not None and s.me.cell is not None and not _in_town(s, s.me.map):
            if square_distance(cell, s.me.cell) <= _rule(s).behind_cells + BESIDE_CELLS:
                us.beside.add(m.name)
                us.expected.discard(m.name)
                us.missed.discard(m.name)


# --- asking and joining --------------------------------------------------------------------------


def form(s: Situation) -> Outcome:
    """The leader makes the party and asks the others; they say yes to that party and to no other. It needs no way and
    no hands, so it goes on beside whatever each of them is doing."""
    party = s.config.party
    if party is None:
        return None
    _see(s)
    mine, info = part_in(s), s.frame.party_info
    if mine is None:
        s.skip(_LABEL, "這個角色不在組隊名單（party）裡", s.where("party"))
        return None
    if info is None or s.frame.party is None:
        s.skip(_LABEL, "看不到隊伍的資料：沒有「讀隊伍」的授權，或遊戲客戶端太舊", s.where("party"))
        return None
    if s.waiting(*_KINDS) is not None:
        return None
    ready = is_ready(s)
    if info.invitation is not None:
        return _answer(s, party, info.invitation, join=ready and info.name is None and _may_fit(s))
    if info.name is not None and info.name != party.name and own_party.is_ours(s) and s.quest is None:
        # Of an instance that we have been through alone.
        args: dict[str, JsonValue] = {"party": info.name}
        return _ask(s, "party:leave", ActionKind.PARTY_LEAVE, args, "離開隊伍", "只為了副本建立的，現在要和大家組隊")
    if info.name is not None and info.name != party.name:
        s.skip(_LABEL, f"已經在隊伍「{info.name}」裡。要一起練功，請自己先離開那個隊伍", s.where("party"))
        return None
    if info.name is not None and info.items is not None and s.memory.company.apart and mine != LEAD:
        return _leave(s, party)
    if not ready:
        when = "一轉" if party.start == "first_job" else f"Base {party.start}"
        s.skip(_LABEL, f"{when}之後才組隊，先自己練功", s.where("party", "start"))
        return None
    if mine != LEAD:
        if info.name is None:
            s.skip(_LABEL, f"等隊長{party.leader}邀請", s.where("party", "leader"))
        return None
    return _as_leader(s, party)


def _may_fit(s: Situation) -> bool:
    us = s.memory.company
    if us.left_at is None or us.left_ms is None or s.now - us.left_ms >= LEFT_MS:
        return True
    return abs((s.me.base_level or 0) - us.left_at) <= _rule(s).share_levels


def _leave(s: Situation, party: Party) -> Outcome:
    leader = _leader(s)
    level = leader.level if leader is not None else None
    why = f"和隊長差超過 {party.share_levels} 級，伺服器不讓全隊平分經驗。先自己練，等級接近再回來"
    out = _ask(s, "party:leave", ActionKind.PARTY_LEAVE, {"party": party.name}, "離開隊伍", why)
    if out is None:
        return None
    now = s.now

    def leaves(memory: Memory) -> None:
        memory.company.left_at, memory.company.left_ms = level, now

    return s.once_sent(out, leaves)


def _answer(s: Situation, party: Party, asked: str, *, join: bool) -> Outcome:
    join = join and asked == party.name
    what, why = ("加入", "設定裡的隊伍") if join else ("婉拒", "不是設定裡的隊伍，或還不能組隊")
    args: dict[str, JsonValue] = {"party": asked, "accept": join}
    return _ask(s, "party:answer", ActionKind.PARTY_ANSWER, args, f"{what}隊伍「{asked}」", why, again_ms=5_000)


def _as_leader(s: Situation, party: Party) -> Outcome:
    info = s.frame.party_info
    assert info is not None
    source = s.where("party", "leader")
    if info.name is None:
        if not s.knows_basics(CREATE_LEVEL):
            s.skip(_LABEL, f"基本技能 {CREATE_LEVEL} 級才能建立隊伍", source)
            return None
        args: dict[str, JsonValue] = {"name": party.name}
        return _ask(s, "party:create", ActionKind.PARTY_CREATE, args, f"建立隊伍「{party.name}」", "隊長可以組隊了")
    here = s.frame.party or ()
    if any(m.is_self and not m.leader for m in here):
        s.skip(_LABEL, "遊戲裡的隊長不是這個角色，不能邀請隊員", source)
        return None
    if len(here) > 1 and (out := _share(s, party, info)) is not None:
        return out
    inside = {m.name for m in here}
    for name in party.members:
        if name in inside or name == party.leader:
            continue
        out = _ask(s, f"party:invite:{name}", ActionKind.PARTY_INVITE, {"name": name}, f"邀請{name}", "還沒有入隊")
        if out is not None:
            return out
    return None


def _share(s: Situation, party: Party, info: PartyInfo) -> Outcome:
    """The server ends the even share by itself as soon as the levels are too far apart, and begins it for nobody."""
    levels = [m.level for m in s.frame.party or () if m.level and m.online is not False]
    fits = not levels or max(levels) - min(levels) <= party.share_levels
    if not fits:
        s.skip("經驗值平均分配", f"隊伍裡差超過 {party.share_levels} 級，伺服器不准", s.where("party"))
    exp, items = "even" if fits else info.exp or "each", "even" if party.share_items else "each"
    if info.exp == exp and info.items in (None, items):
        return None
    args: dict[str, JsonValue] = {"exp": exp}
    if info.items is not None:
        args["items"] = items
    goods = "，東西輪流分" if args.get("items") == "even" else ""
    label = ("經驗值平均分配" if exp == "even" else "經驗值各自取得") + goods
    return _ask(s, "party:share", ActionKind.PARTY_SHARE, args, label, "一起練功要大家都有")


def _ask(
    s: Situation,
    subject: str,
    kind: ActionKind,
    args: dict[str, JsonValue],
    label: str,
    why: str,
    *,
    again_ms: int = AGAIN_MS,
) -> Intent | None:
    source = s.where("party")
    if (refused := s.memory.why_suspended(subject)) is not None:
        s.skip(label, refused, source)
        return None
    if s.now - s.memory.last_used.get(subject, -again_ms) < again_ms:
        return None
    return s.intent(kind, args, Priority.SUPPORT, label, why, source)


# --- the meeting ---------------------------------------------------------------------------------


def _meeting_place(s: Situation, *, spot: bool = True) -> Place | None:
    party, town = s.config.party, s.config.town_service
    if party is None or not town.enabled or town.save_map is None:
        return None
    name = s.label("map", town.save_map)
    storage = parse_place(town.storage_npc or "")
    beside = storage.cell if storage is not None and map_key(storage.map) == map_key(name) else None
    middle = (party.place[0], party.place[1]) if party.place else MEETING_PLACES.get(map_key(name), beside)
    if middle is None:
        return None
    names = [party.leader, *(n for n in party.members if n != party.leader)]
    dx, dy = _SPOTS[names.index(s.me.name)] if spot and s.me.name in names else (0, 0)
    if s.memory.town.failed(ActionKind.NAVIGATE):
        # There may be a wall on that cell.
        dx = dy = 0
    return Place(name, (max(1, middle[0] + dx), max(1, middle[1] + dy)))


def _to_the_place(s: Situation, place: Place) -> Outcome:
    if s.me.sitting is True:
        # Sat down while waiting.
        middle = _meeting_place(s, spot=False)
        if middle is not None and s.me.cell and square_distance(s.me.cell, middle.cell) <= HERE_CELLS:
            return None
    return travel.go(s, place, SPOT_CELLS, "集合", "等大家到齊再出發", s.where("party"))


def meet(s: Situation) -> Outcome:
    """Of the leader, all errands done: wait for the others and set out. None: go."""
    us, party = s.memory.company, s.config.party
    if us.part != LEAD or us.away or party is None or part_in_use(s) != LEAD:
        return None
    place, middle = _meeting_place(s), _meeting_place(s, spot=False)
    others = _others(s, party)
    if place is None or middle is None or not others:
        _set_out(s, [])
        return None
    out = _to_the_place(s, place)
    if isinstance(out, Halt):
        s.skip("集合", out.reason, s.where("party", "place"))
        if not _in_town(s, s.me.map):
            _set_out(s, [])
            return None
    elif out is not None:
        return out
    us.waiting_ms = s.now if us.waiting_ms is None else us.waiting_ms
    here = [m.name for m in others if _is_here(s, m, middle)]
    waited, most = (s.now - us.waiting_ms) // 1000, party.wait_min * 60
    # Who is out on an errand of their own comes after us when it is done.
    if waited >= party.errand_sec:
        us.missed |= {m.name for m in others if _is_strange(s, m)}
    late = [m.name for m in others if m.name not in here and m.name not in us.missed]
    if late and waited < most:
        return growth.grow(s) or Hold(f"在{middle}等{'、'.join(late)}，已等 {waited} 秒，最多 {most} 秒")
    if not here:
        # Come what may, the others see where we are.
        us.alone_until_ms = s.now + party.alone_min * 60_000
        return Hold(f"沒有人來集合，先自己練 {party.alone_min} 分鐘")
    us.missed |= set(late)
    _set_out(s, here)
    return Hold(f"{'、'.join(here)}都到了，出發" if not late else f"不等{'、'.join(late)}了，出發")


def _is_here(s: Situation, m: PartyMember, middle: Place) -> bool:
    cell, since = s.memory.company.stood.get(m.name, (None, s.now))
    near = cell is not None and not is_elsewhere(m, s.frame) and square_distance(cell, middle.cell) <= HERE_CELLS
    return near and s.now - since >= STANDS_MS and is_dead(m, s.frame) is not True


def _set_out(s: Situation, with_us: list[str]) -> None:
    us = s.memory.company
    us.away, us.away_ms, us.waiting_ms, us.level, us.met = True, s.now, None, None, True
    us.expected, us.beside = set(with_us), set()
    us.slow, us.excused = {}, {}
    # Another fight. The clock ran on through town: two seconds on the next ground, and that was too hard as well.
    us.struggle = None


def meets_in_town(s: Situation) -> bool:
    """The leader stands in town without an errand and has not met the others yet."""
    us = s.memory.company
    return us.part == LEAD and part_in_use(s) == LEAD and not us.away and _in_town(s, s.me.map)


# --- going home and coming after -----------------------------------------------------------------


def together(s: Situation) -> Outcome:
    """Home when one of us goes home; the meeting place while the leader is in town."""
    us, trip = s.memory.company, s.memory.town.trip
    if us.part is None or trip is not None or s.config.party is None:
        return None
    if part_in_use(s) != us.part or not s.config.town_service.enabled:
        # The settings for it come first (behavior.routes).
        return None
    return _leads_home(s, us) if us.part == LEAD else _comes_home(s, us)


def part_in_use(s: Situation) -> str | None:
    plan = s.profile.training
    current = plan.current if plan is not None else None
    return next((part for part, mark in PARTS.items() if (current or "").startswith(mark)), None)


def _leads_home(s: Situation, us: Company) -> Outcome:
    party = s.config.party
    assert party is not None
    if _in_town(s, s.me.map):
        return None
    if not us.away:
        return departure.start(s, "party", "回城和隊員集合")
    if _wins_nothing(s, us):
        s.memory.training.dry = TOO_OFTEN_DRY
        return departure.start(s, "party", "這裡的怪打不倒，回城換簡單一點的地圖", urgent=True)
    home = [m.name for m in _others(s, party) if m.name in us.beside and _in_town(s, m.map)]
    if not home:
        return _to_better_ground(s, us)
    if s.now - us.away_ms < TOO_SOON_MS or not party.home_together:
        # That one comes after us alone.
        us.beside -= set(home)
        return None
    return departure.start(s, "party", f"{'、'.join(home)}回城了，大家一起回去補給")


def _wins_nothing(s: Situation, us: Company) -> bool:
    """We fight without a break and nothing dies. Seen live: five of Base 142 with weapons from the shops against
    monsters of 340,000 HP; thirteen deaths, and not one of theirs."""
    if s.me.base_exp is None or not s.attackers or not areas.on_ground(s):
        if us.struggle is not None and s.now - us.struggle[2] >= LULL_MS:
            us.struggle = None
        return False
    # At the last level the server adds no more to the experience, and what falls is all there is to see.
    won = s.me.base_exp, s.me.job_exp, s.memory.last_kill_ms
    if us.struggle is None or us.struggle[0] != won:
        us.struggle = won, s.now, s.now
    us.struggle = won, us.struggle[1], s.now
    return s.now - us.struggle[1] >= _rule(s).no_kill_sec * 1000


def _to_better_ground(s: Situation, us: Company) -> Outcome:
    """All of us have outgrown this map."""
    plan, level = s.profile.training, weakest(s)
    if plan is None or plan.current is None or level is None or not s.safe or s.now - us.away_ms < TOO_SOON_MS:
        return None
    stages = plan.of_job(s.me.job_id or 0, leads=True)
    names = [stage.name for stage in stages]
    current, best = part_of(plan.current)[1], fitting(stages, level, s.is_too_hard, PARTS[LEAD])
    if best is None or current not in names or names.index(best.name) <= names.index(current):
        return None
    return departure.start(s, "party", f"隊伍裡最低 Base {level}，可以換到{best.text}")


def _comes_home(s: Situation, us: Company) -> Outcome:
    party, leader = s.config.party, _leader(s)
    assert party is not None
    if not us.met:
        us.met = True
        return departure.start(s, "party", "回城補給，和隊伍集合")
    if leader is None or leader.map is None:
        return None
    if not _in_town(s, leader.map) or own_story(s, leader) is not None:
        # Through the town also leads the way from one to the next who has to be talked to.
        us.waiting_ms = None
        return None
    us.waiting_ms = s.now if us.waiting_ms is None else us.waiting_ms
    # Who follows gives a leader who stays in town this much more than the leader gives them, and trains alone then.
    if s.now - us.waiting_ms >= (party.wait_min + party.alone_min) * 60_000:
        us.alone_until_ms = s.now + party.alone_min * 60_000
        return Hold(f"隊長{leader.name}一直在城裡，先自己練 {party.alone_min} 分鐘")
    if not _in_town(s, s.me.map):
        if s.now - us.waiting_ms < STANDS_MS:
            return None
        # Without the one in front of us this fight is not to be won.
        why = f"隊長{leader.name}回城了，一起回去補給"
        return departure.start(s, "party", why, urgent=bool(s.attackers))
    if s.attackers or (place := _meeting_place(s)) is None:
        return None
    out = _to_the_place(s, place)
    if isinstance(out, Halt):
        s.skip("集合", out.reason, s.where("party", "place"))
        out = None
    return out or growth.grow(s) or Hold(f"在{map_names.told(place.map)}集合，等隊長{leader.name}出發", yields=True)


def lost(s: Situation) -> Outcome:
    """The leader is on our map and nobody can tell where, for too long. In town everybody finds the others again."""
    if s.memory.town.trip is None and s.config.town_service.enabled and not _in_town(s, s.me.map):
        return departure.start(s, "party", "看不到隊長，回城集合")
    return Hold("看不到隊長，等隊伍的位置更新")


def own_story(s: Situation, leader: PartyMember) -> str | None:
    """The ground that we are talking our way to, wherever the leader is meanwhile with theirs."""
    us = s.memory.company
    if us.story is None:
        return None
    goal, since = us.story
    if s.now - since >= STORY_MS or map_key(leader.map) == map_key(goal):
        # The leader is in: from now on we go where they go.
        us.story = None
        return None
    return goal


def follow_over(s: Situation, leader: PartyMember) -> Outcome:
    """To the leader's map the way they went: the free warper takes us too."""
    if leader.map is None:
        return None
    if s.memory.company.strayed_ms is not None:
        return Hold(f"{leader.name}在{map_names.told(leader.map)}，那裡不是練功的地圖，等他回來")
    source: SourceRef | None = s.where("party")
    why = f"隊長在{map_names.told(leader.map)}"
    us = s.memory.company
    goal = own_story(s, leader) or _goes_to(s, leader) or leader.map
    town = s.config.town_service.save_map
    if goal == leader.map and town is not None and _in_town(s, goal):
        # To the town, and not to the shop that they happen to be in.
        goal = s.label("map", town)
    elif us.story is None and map_key(goal) != map_key(leader.map):
        us.story = goal, s.now
    if map_key(goal) == s.here:
        return Hold(f"先到了，等{leader.name}進來")
    return travel.to_map(s, goal, f"跟上{leader.name}", why, source)


# --- in the field --------------------------------------------------------------------------------


def wait_for_them(s: Situation) -> Outcome:
    """The leader goes no farther while one of the others cannot follow, for a while."""
    us, party = s.memory.company, s.config.party
    if us.part != LEAD or not us.away or party is None or s.memory.town.trip is not None or s.attackers:
        return None
    needs = {m.name: why for m in _others(s, party) if (why := _cannot_follow(s, us, m)) is not None}
    us.slow = {name: since for name, since in us.slow.items() if name in needs}
    us.excused = {name: until for name, until in us.excused.items() if until > s.now}
    gate = gates.GATES.get(s.here)
    story = gate is not None and bool(gate.first)
    waiting = []
    for name, why in needs.items():
        since = us.slow.setdefault(name, s.now)
        most = party.wait_for_member_sec * 1000
        if name in us.expected:
            most = STORY_WAIT_MS if story else ARRIVES * most
        if name in us.excused:
            continue
        if s.now - since >= most:
            us.excused[name] = s.now + EXCUSED_MS
            us.expected.discard(name)
            del us.slow[name]
            continue
        waiting.append(f"{name}{why}")
    if not waiting:
        return None
    if s.target is not None and s.me.cell is not None:
        if square_distance(s.me.cell, s.target.unit.cell) <= _rule(s).fight_cells:
            return None
    return Hold(f"等隊友：{'、'.join(waiting)}")


def _cannot_follow(s: Situation, us: Company, m: PartyMember) -> str | None:
    if m.name in us.expected:
        return "還在路上"
    if m.name not in us.beside or is_elsewhere(m, s.frame):
        return None
    if is_dead(m, s.frame) is True:
        return "倒下了"
    cell, unit = cell_of(m, s.frame), unit_of(m, s.frame)
    if cell is not None and s.me.cell is not None and square_distance(cell, s.me.cell) > _rule(s).behind_cells:
        return "落後太遠"
    if unit is not None and unit.sitting is True:
        return "坐著休息"
    if m.hp is not None and m.max_hp and m.hp * 100 < _rule(s).hurt_pct * m.max_hp:
        return "受了重傷"
    return None
