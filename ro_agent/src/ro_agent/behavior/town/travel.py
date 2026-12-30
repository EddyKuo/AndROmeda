"""Getting from one place to another. The route itself is the client's business (query.route, 266 §15)."""

from __future__ import annotations

import re

from ro_agent.behavior.job_quest import beset, progress
from ro_agent.behavior.memory import CASTS, WAITING
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.stand import stand
from ro_agent.behavior.town import across, areas, fly_on, goods, talk, warper, windows, wing_shops
from ro_agent.behavior.town.money import For
from ro_agent.behavior.town.places import Place, npc_at, parse_place, same_map
from ro_agent.behavior.town.state import HOP_MS, TALKING, TELEPORT_SKILL, WINGS_HOME, is_hop, place_of, wings_home
from ro_agent.engine.ticket_book import lock_group
from ro_agent.engine.types import ActionKind, Intent, Priority, SourceRef, Ticket, Unit
from ro_agent.rules import gates, map_names
from ro_agent.rules.first_jobs import NOVICES
from ro_agent.rules.geometry import square_distance
from ro_agent.rules.one_way_table import NEAR_MOROCC

# The client stops this close to an NPC.
NPC_CELLS = 4
# But it walks up to a counter this far from whoever stands behind it (navigation.cpp counter_cells, and 3 to spare).
COUNTER_CELLS = 10
# The map we see so long after the wing is the one it has brought us to.
LANDED_MS = 2_000
MAX_FAILURES = 3
# There is a way, and something holds us on it. Seen live: in the palace two people met in the corridor and talked for
# 75 seconds, nobody could take a step meanwhile, and a story was put off for hours. A try takes twelve seconds, the
# longest scene of that kind in rathena's scripts 104.
MAX_STUCK, STUCK = 10, "卡住了"
# After a wing the other map is there within this time (less than HOP_MS).
LANDS_MS = 4_000
# The last steps of a route are still being walked when the game calls it done.
STANDS_MS = 1_000
# When it stops short of the place by no more than this, we walk the rest ourselves, so many times.
SHORT_CELLS, MOST_SHORT = 5, 3
# In the portal by our own count and no new map after this long: to a cell beside it, and in again.
NUDGE_MS, BESIDE = 1_500, ((0, 1), (1, 0), (-1, 0))
# An NPC comes into sight this long after we have arrived, or it is not there.
APPEAR_MS = 5_000
# A warper who was not there, or who did nothing for us, is asked again after this.
WARPER_AGAIN_MS = 600_000
# Some at a gate let one in only at the second or third talk: so long after one is over it did not take us along.
GATE_MS = 3_000
# So near a portal a few steps are quicker than flying to the other end of its map and walking back. Seen live: ten
# little monsters thirteen cells from the hole in the ice, and the next minute was the same way once more.
PORTAL_CELLS = 45
# A minute on foot in cells, where the client tells how far it is: nobody walks for so long first to find out.
CELLS_A_MINUTE = 400
# No Kafra takes less (rathena npc/kafras/functions_kafras.txt F_KafSet).
CHEAPEST_FARE = 600
# engine.reasons, for the client's "NoPath: none that is free".
NONE_FREE = "不用花 Zeny"
# In the client's word when somebody on the way began to talk to us (gps.cpp, End::dialog).
TALKED_TO = "對話視窗"
# The same, for something that was being paid just then.
UNSETTLED = "還沒對帳"
# Of the GPS: that it goes, that it has come (to the place before this one), that it has ended.
_NO_NEWS = re.compile("^(?:出發|已抵達|走向目的地)|停止$")
# Saving is the second level of the skill.
SAVE_LEVEL = 2
# For the quests, that look for it here.
close_windows = talk.close_windows


def go(s: Situation, place: Place, cells: int, label: str, why: str, source: SourceRef | None) -> Outcome:
    """None: we are there."""
    town = s.memory.town
    if s.me.map is None or s.me.cell is None:
        return Hold("自己的位置未知，先不移動")
    under_way = s.waiting(ActionKind.NAVIGATE)
    here = same_map(s.profile.names, s.me.map, place.map)
    there = here and square_distance(s.me.cell, place.cell) <= cells
    if under_way is not None:
        if s.waiting(ActionKind.CANCEL_NAVIGATION):
            return Hold("等待導航取消")
        stalled = town.stands(s.now, s.now - under_way.created_ms)
        if place_of(under_way) != place or stalled:
            reason = "一直沒有前進" if stalled else "目的地變了"
            return s.intent(ActionKind.CANCEL_NAVIGATION, {}, Priority.MOVE, "取消導航", reason, source)
        nav = s.frame.nav
        if (flying := fly_on.on_the_way(s, place, label)) is not None:
            return flying
        news = _news_of(nav.message) if nav is not None else ""
        return Hold(f"{label}：前往{place}" + (f"（{news}）" if news else ""))
    if there:
        if town.arrived == place:
            # Whoever leaves again may be sent here again.
            town.arrived = None
        return None
    if (closing := talk.close_windows(s)) is not None:
        return closing
    if s.me.casting:
        return Hold("詠唱中")
    if town.arrived == place and town.ended is not None:
        near = max(cells, SHORT_CELLS)
        if square_distance(town.ended, place.cell) <= near < square_distance(s.me.cell, place.cell):
            # We were there, and a fight has led us away again. Seen live: 16 cells back into the room before a
            # machine in the bunker, and the whole piece of the story was put off.
            town.arrived = None
    if town.arrived == place:
        if s.now - town.moved_ms < STANDS_MS:
            return Hold(f"{label}：快到{place}了")
        if cells and here and square_distance(s.me.cell, place.cell) <= COUNTER_CELLS:
            # Nearer than this one does not get to somebody behind a counter.
            return None
        if here and square_distance(s.me.cell, place.cell) <= SHORT_CELLS and town.short < MOST_SHORT:
            # Seen live: two cells before a gate, with a mob in the way, and home by wing from there.
            if s.waiting(ActionKind.MOVE_TO) is not None:
                return Hold(f"{label}：走完最後幾步")
            town.short += 1
            step: dict[str, object] = {"x": place.cell[0], "y": place.cell[1]}
            why = f"導航停在 {s.me.cell}，還差幾步"
            return s.intent(ActionKind.MOVE_TO, step, Priority.MOVE, f"走到{place}", why, source)
        if here and s.on_us and square_distance(s.me.cell, place.cell) <= COUNTER_CELLS:
            # Blows stopped us on the last steps.
            town.arrived = None
            return Hold(f"{label}：被怪擋在{place}前面")
        return Halt("no_route", f"{label}：導航說已經到了{place}，但人在{map_names.told(s.me.map, s.me.cell)}")
    if town.failed(ActionKind.NAVIGATE) and _none_free(s) and fare(s, place) == 0 and _near_morocc(s):
        town.stranded = town.stranded or s.profile.training is not None
    if (stuck := windows.in_the_way(s)) is not None:
        return stuck
    held = STUCK in town.failures.get(ActionKind.NAVIGATE, (0, ""))[1]
    if town.failed(ActionKind.NAVIGATE) >= (MAX_STUCK if held else MAX_FAILURES):
        why = f"{label}：到不了{place}（{town.failures[ActionKind.NAVIGATE][1]}）"
        return Halt("no_route", f"{why}。請先自己走到附近或坐傳送服務過去，再按 F1 繼續")
    if s.me.sitting:
        if s.waiting(ActionKind.SET_SITTING) or s.memory.why_suspended("sit") is not None:
            return Hold("等待起身")
        return s.intent(ActionKind.SET_SITTING, {"sitting": False}, Priority.MOVE, "起身", f"要前往{place}", source)
    if talk.in_the_way(s):
        return Hold(f"{label}：有對話視窗開著，先不出發")
    # The client takes no route while it closes a dialog, and three refusals would count as no way there.
    if s.waiting(*TALKING):
        return Hold(f"{label}：等待對話關閉")
    most = fare(s, place)
    if most and any(t.state in WAITING and lock_group(t) not in (None, "cast") for t in s.context.open_tickets):
        # Nor one with a fare before it knows what became of the last thing used up. Seen live: the server never
        # answered to a fruit, twelve refusals in a second struck off both shops, and a Doram left without a wing home.
        return Hold(f"{label}：等剛才用掉的東西有結果再出發")
    args = {"map": place.map, "x": place.cell[0], "y": place.cell[1], "max_zeny": most}
    return s.intent(ActionKind.NAVIGATE, args, Priority.MOVE, f"導航到{place}", f"{label}：{why}", source)


def _news_of(message: str | None) -> str:
    """What the GPS of the client says, unless it is of its last way or what stands before it already."""
    said = (message or "").removeprefix("GPS：")
    return "" if _NO_NEWS.search(said) else map_names.spoken(said)


def fare(s: Situation, place: Place) -> int:
    """What the Kafra of a town on the way may take. The client pays only when that saves maps enough (Gps::fare).
    Home we go by wing, else by her, and on foot when there is no money (user rule, 2026-12-25)."""
    if same_map(s.profile.names, s.me.map, place.map):
        return 0
    if s.memory.town.failed(ActionKind.NAVIGATE) and not _none_free(s) and not _in_between(s):
        # After a refusal the free way is tried: it may be the money.
        return 0
    if s.trade_in_doubt:
        return 0
    # At home there is something to sell. On the way out half of it stays for the next trip.
    homeward = is_home(s, place.map) or place == warper.PLACE  # From him every way is free.
    left = goods.budget(s) if homeward or _none_free(s) else goods.budget(s) // 2
    if homeward and (kept := progress.fare_home(s)):
        # Seen live: an archer had passed the trial in Payon and kept 1,200 of its 3,128 Zeny for her, and walked round
        # by Morroc, for what a quest has kept is not to be spent.
        left = min(left + kept, goods.budget(s, For.FARE))
    most = min(s.config.town_service.max_fare, left)
    return most if most >= CHEAPEST_FARE else 0


def is_home(s: Situation, map_name: str | None) -> bool:
    """The town, or where its shops are indoors."""
    town = s.config.town_service
    npcs = [parse_place(text) for text in (town.storage_npc, town.shop_npc, town.repair_npc, *town.more_shops) if text]
    maps = [town.save_map, *(npc.map for npc in npcs if npc is not None)]
    return map_name is not None and any(name and same_map(s.profile.names, map_name, name) for name in maps)


def _none_free(s: Situation) -> bool:
    return NONE_FREE in s.memory.town.failures.get(ActionKind.NAVIGATE, (0, ""))[1]


def _in_between(s: Situation) -> bool:
    """Not the money. Seen live: a messenger in Aldebaran spoke up, and with 335,000 Zeny we went on foot; a point of
    the reborn novice was not settled yet, and with 69,968 it walked from Geffen to Prontera at level 1."""
    why = s.memory.town.failures.get(ActionKind.NAVIGATE, (0, ""))[1]
    return TALKED_TO in why or UNSETTLED in why


def _near_morocc(s: Situation) -> bool:
    return s.here in NEAR_MOROCC


def finish(s: Situation) -> Outcome:
    """On the right map: go on to the spot itself, unless something attacks us or the whole map is the hunting
    ground."""
    if (going := s.waiting(ActionKind.NAVIGATE)) is None or place_of(going) in s.memory.town.rounds:
        return None
    place = areas.ground(s)
    anywhere = s.config.teleport_search.enabled
    if place is not None and not s.attackers and not anywhere:
        return go(s, place, 0, "前往練功地圖", "", s.where("lock_map", "map"))
    if s.waiting(ActionKind.CANCEL_NAVIGATION):
        return Hold("等待導航取消")
    why = "已經到練功地圖" if anywhere else "已經到練功地圖，被怪物攻擊"
    return s.intent(ActionKind.CANCEL_NAVIGATION, {}, Priority.MOVE, "取消導航", why, None)


def _abroad(s: Situation, goal: str) -> bool:
    """Not on the hunting ground, but far from home and on the way there: a quest leads to other towns. Seen live: a
    merchant with three wings walked home from Einbroch and died twice."""
    here = s.here
    near = here in warper.NEAR and not across.out_of_izlude(s)
    return bool(here) and is_home(s, goal) and not is_home(s, s.me.map) and not near


def _near_the_gate(s: Situation) -> bool:
    return s.here in warper.NEAR


def _is_late(s: Situation) -> bool:
    """The wing was answered so long ago that no other map will come any more. Seen live on a busy computer: the map
    came two seconds after the answer, and by then the way home from Juno was being walked, past what kills us."""
    return s.now - (s.memory.town.hop_ms or 0) >= LANDS_MS


def hop(s: Situation, goal: str) -> Outcome:
    """To the save point by skill or wing, from the field or from abroad. None: walk."""
    town, save_map = s.memory.town, s.config.town_service.save_map
    if s.me.job_id in NOVICES and town.save_seen is None and not town.save_asked and _near_the_gate(s):
        # Still saved in Izlude, and the Kafra who changes that is a few steps away.
        return None
    if across.at_the_gate(s) and across.saved_here(s):
        # Seen live: from the city to the warper, home by wing from beside him, and so on, eight wings in 70 seconds.
        return None
    if save_map is None or is_home(s, s.me.map):
        # Out of one of its shops it is a few steps. Seen live: a bishop spent six refusals and their only wing on it.
        return None
    if not areas.in_field(s):
        abroad = _abroad(s, goal)
        asked = town.hop_ms is not None and s.now - town.hop_ms < HOP_MS and s.me.map is not None
        if asked and not town.saved_elsewhere and s.now - max(town.hop_ms or 0, town.came_ms) < LANDED_MS:
            # An NPC may have set us down in the very moment we asked, and the wing's own map is still to come.
            return Hold("等待換圖")
        # Gone on from where it set us down, by the free warper for one, says nothing of the save point.
        moved = town.came_ms > town.hopped_ms
        landed = moved and (town.save_seen or "").casefold() == s.here
        if asked and not town.saved_elsewhere and (landed or (not moved and not abroad and _is_late(s))):
            town.saved_elsewhere = True
            return Hold(f"存檔點不在{map_names.told(save_map)}，這次用走的，到了就在那裡的卡普拉存檔")
        if not abroad:
            return None
    if town.saved_elsewhere:
        return None
    if s.waiting(ActionKind.TELEPORT, ActionKind.USE_ITEM):
        return Hold("等待回城的結果")
    if town.hop_ms is not None and s.now - town.hop_ms < HOP_MS:
        return Hold("等待換圖")
    if s.now < town.hop_again_ms:
        return Hold("剛才回不了城，馬上再試一次")
    if s.me.casting:
        return Hold("詠唱中")
    source = s.where("town_service", "save_map")
    why = town.trip.reason if town.trip is not None else "回城"
    skill = next((k for k in s.frame.skills if k.skill_id == TELEPORT_SKILL and k.level >= SAVE_LEVEL), None)
    can_cast = (
        skill is not None
        and s.me.sp is not None
        and skill.sp_cost is not None
        and s.me.sp >= skill.sp_cost
        and not s.locked(ActionKind.TELEPORT, *CASTS)
    )
    if "skill" not in town.tried and can_cast:
        if s.me.sitting:
            return _rise(s, why, source)
        return s.intent(ActionKind.TELEPORT, {"choice": "save"}, Priority.MOVE, "瞬移回存檔點", why, source)
    return wing_home(s, why, source) or wing_shops.buy(s)


def _rise(s: Situation, why: str, source: SourceRef | None) -> Intent | Hold:
    if s.waiting(ActionKind.SET_SITTING):
        return Hold("等待起身的結果")
    return s.intent(ActionKind.SET_SITTING, {"sitting": False}, Priority.MOVE, "起身", f"{why}，先起身才飛得走", source)


def wing_home(s: Situation, why: str, source: SourceRef | None) -> Intent | Hold | None:
    wings = [item for item in s.frame.bag if item.item_id in WINGS_HOME and item.amount > 0]
    if "wing" in s.memory.town.tried or not wings or s.locked(ActionKind.USE_ITEM):
        return None
    if s.me.sitting:
        # Seen live: a mage at rest for its SP was refused six times and set out for home on foot, through two maps.
        return _rise(s, why, source)
    wing = min(wings, key=lambda item: (WINGS_HOME.index(item.item_id), item.index))
    return s.use(wing, f"{wing.name or '蝴蝶翅膀'} × 1", why, source, Priority.MOVE)


def by_way_of_the_save_point(s: Situation, halt: Halt, source: SourceRef | None) -> Hold | Intent | None:
    """There is no way from here. The save point may have one, wherever it is. None: no wing, or that is where we are.

    Wherever that wing takes us, the way from there is looked for anew."""
    town = s.memory.town
    if town.save_seen is not None and same_map(s.profile.names, s.me.map, town.save_seen):
        return None
    if s.now < town.hop_again_ms:
        return Hold("剛才用不了蝴蝶翅膀，馬上再試一次")
    if isinstance(wing := wing_home(s, halt.reason, source), Intent) and wing.kind is ActionKind.USE_ITEM:
        town.failures.pop(ActionKind.NAVIGATE, None)
        town.arrived = None
    return wing


def hopping(s: Situation) -> Hold | None:
    town = s.memory.town
    if any(is_hop(ticket) for ticket in s.context.open_tickets if ticket.state in WAITING):
        return Hold("等待回存檔點的結果")
    # The new map may come after the answer. A route asked for now would start from the old one.
    landed = s.me.map is not None and town.came_ms > town.hopped_ms
    return Hold("等待換圖") if town.hop_ms is not None and s.now - town.hop_ms < HOP_MS and not landed else None


def to_npc(
    s: Situation, place: Place, label: str, source: SourceRef | None, cells: int = NPC_CELLS
) -> Unit | Intent | Hold | Halt:
    here = same_map(s.profile.names, s.me.map, place.map)
    if not here and (landing := hopping(s)) is not None:
        return landing
    out = _to_npc(s, place, label, source, cells)
    if isinstance(out, Halt) and out.code == "no_route" and not here:
        return by_way_of_the_save_point(s, out, source) or out
    return out


def _to_npc(
    s: Situation, place: Place, label: str, source: SourceRef | None, cells: int = NPC_CELLS
) -> Unit | Intent | Hold | Halt:
    here = same_map(s.profile.names, s.me.map, place.map)
    if not here and (going := s.waiting(ActionKind.NAVIGATE)) is not None and place_of(going) == place:
        # From home to the guild the way led over the hunting ground, and there the wing took us home again. Seen live:
        # a high novice went to and fro between Prontera and Izlude, one wing for every round.
        return go(s, place, cells, label, "NPC 在那裡", source) or Hold(f"{label}：前往{place}")
    out = _across(s, place) or (None if here else hop(s, place.map) or by_warper(s, place.map))
    out = out or go(s, place, cells, label, "NPC 在那裡", source)
    return out if out is not None else _npc_at(s, place, label)


def _npc_at(s: Situation, place: Place, label: str) -> Unit | Hold | Halt:
    town = s.memory.town
    npc = npc_at(s.frame, place, town.mute)
    if npc is not None:
        town.missing_ms = None
        return npc
    if "units" in s.frame.unread:
        return Hold(f"{label}：讀不到附近的 NPC")
    town.missing_ms = s.now if town.missing_ms is None else town.missing_ms
    if s.now - town.missing_ms < APPEAR_MS:
        return Hold(f"{label}：等 NPC 出現")
    return Halt("npc_missing", f"{label}：{place}沒有 NPC，請檢查設定的位置")


def npc_there(s: Situation, place: Place, label: str) -> Unit | Intent | Hold | Halt:
    """We have walked to him already: no wing and no warper is meant."""
    return _npc_at(s, place, label)


def _across(s: Situation, place: Place) -> Outcome:
    """By wing out of the shops of Prontera to its other end. None: another way."""
    town = s.memory.town
    if s.waiting(ActionKind.NAVIGATE) or "wing" in town.tried or not across.worth_a_wing(s, place):
        return None
    if s.waiting(ActionKind.USE_ITEM) or (town.hop_ms is not None and s.now - town.hop_ms < HOP_MS):
        return Hold("等待回存檔點的結果")
    return talk.close_windows(s) or wing_home(s, "從這裡走到南門要半分鐘", None)


def to_ground(s: Situation, why: str) -> Outcome:
    """None: we are there, or a spare area took the place of the one that cannot be reached."""
    if areas.on_ground(s):
        s.memory.town.flown_to = None
        return finish(s)
    if (going := s.waiting(ActionKind.NAVIGATE)) is not None and place_of(going) in s.memory.town.rounds:
        return Hold(f"巡邏到{place_of(going)}：路上經過{map_names.told(s.me.map)}")
    if (landing := hopping(s)) is not None:
        return landing
    place, source = areas.ground(s), s.where("lock_map", "map")
    out: Outcome = Halt(
        "wrong_map",
        f"目前在{map_names.told(s.me.map)}，不知道練功地圖的座標；請在設定的練功地圖寫中心座標（center）或巡邏點（waypoints）",
    )
    gate = gates.on_the_way(s.me.map, place.map) if place is not None else None
    if place is not None:
        town = s.memory.town
        if gate is not None:
            place = Place(gate.map, gate.cell)
        # In the middle of a gate's story the way leads to somebody else, not to the gate.
        town.far = town.far or (not (gate and town.gate_stop) and _long_on_foot(s, going, place))
        town.far = town.far and "wing" not in town.tried and wings_home(s.frame.bag) > 0
        # Shopping on the way brought us to his town already, and the save point is farther from him than the shops.
        town.far = town.far and s.here not in warper.NEAR
        if town.far:
            if s.waiting(ActionKind.USE_ITEM):
                return Hold("等待回存檔點的結果")
            return wing_home(s, "離練功地圖很遠，先回去找免費傳送師", source) or Hold("等待可以使用蝴蝶翅膀")
        out = _across(s, warper.PLACE) if warper.way_to(place.map) or place.map == warper.PLACE.map else None
        if out is None and warper.is_shorter(s.here, place.map):
            out = wing_shops.buy(s)
        out = out or to_gate(s, gate, why, source) or by_warper(s, place.map)
        out = out or go(s, place, 0, "前往練功地圖", why, source)
        if isinstance(out, Halt) and out.code == "no_route":
            out = by_way_of_the_save_point(s, out, source) or out
    if isinstance(out, Halt) and out.code in ("no_route", "wrong_map") and s.memory.town.area >= 0:
        s.skip(areas.name_of(s, s.memory.town.area), out.reason, source)
        following = areas.close(s)
        return Hold(f"到不了，改去{areas.name_of(s, -1 if following is None else following)}")
    return out


def to_map(s: Situation, name: str, label: str, why: str, source: SourceRef | None) -> Outcome:
    """Onto that map, no matter where: by the free warper, through the gates before it, or on foot."""
    gate = gates.on_the_way(s.me.map, name)
    if (flying := _across(s, warper.PLACE) if warper.way_to(name) else None) is not None:
        return flying
    return to_gate(s, gate, why, source) or by_warper(s, name) or go(s, Place(name, (0, 0)), 0, label, why, source)


def to_gate(s: Situation, gate: gates.Gate | None, why: str, source: SourceRef | None) -> Outcome:
    """None: there is no gate before us."""
    town = s.memory.town
    if gate is None:
        town.gate_ms, town.gate_talks, town.gate_stop = None, 0, 0
        return None
    return (None if town.gate_stop else by_warper(s, gate.map)) or _through(s, gate, why, source)


def _stands(s: Situation) -> bool:
    """To fight them here is of use, or has not been tried for long."""
    town = s.memory.town
    if not s.on_us:
        town.stand_ms = None
        return True
    fights, town.stand_ms = stand(town.stand_ms, s.now, s.memory.last_kill_ms, s.config.lock_map.fight_on_the_way_sec)
    return fights


def _through(s: Situation, gate: gates.Gate, why: str, source: SourceRef | None) -> Outcome:
    """To the gate and through it. The map changes when that is done. Who does not let us in wants to be talked to by
    others first; that is not to be seen from outside, so he is asked before them, and again after."""
    town, label = s.memory.town, "前往練功地圖的入口"
    if not gate.talks:
        place = Place(gate.map, gate.cell)
        if (
            s.me.cell
            and same_map(s.profile.names, s.me.map, gate.map)
            and square_distance(s.me.cell, gate.cell) <= PORTAL_CELLS
        ):
            s.memory.quest.beside_ms = s.now
            # Seen live: twenty that had followed somebody sat around the hole, and nobody walks under their blows.
            if _stands(s) and (out := beset.fight_back(s, label, stand=True)) is not None:
                # A route refused in the middle of a cast says nothing about the way.
                town.failures.pop(ActionKind.NAVIGATE, None)
                return out
        out = go(s, place, 0, label, why, source)
        if out is not None:
            town.gate_ms = None
            return out
        town.gate_ms = s.now if town.gate_ms is None else town.gate_ms
        if s.now - town.gate_ms >= NUDGE_MS and town.short < MOST_SHORT and s.waiting(ActionKind.MOVE_TO) is None:
            # Seen live, three times in a mob: every blow stops us on the server, which tells nobody. The client had us
            # in the portal, the server a few cells before it. The next step starts from where the server has us.
            x, y = BESIDE[town.short]
            town.short += 1
            step: dict[str, object] = {"x": gate.cell[0] + x, "y": gate.cell[1] + y}
            return s.intent(ActionKind.MOVE_TO, step, Priority.MOVE, "再走進傳點一次", "站上去了，但沒有換圖", source)
        if s.now - town.gate_ms < HOP_MS:
            return Hold("等待換圖")
        return _shut(s, gate)
    stops = [(gate.map, gate.cell), *gate.first, (gate.map, gate.cell)]
    place = Place(*stops[min(town.gate_stop, len(stops) - 1)])
    npc = _to_npc(s, place, label, source)
    if isinstance(npc, Halt) and npc.code == "npc_missing" and gate.first:
        return _next_stop(s, gate, len(stops))
    if not isinstance(npc, Unit):
        return npc
    # Under this name a change of map is one of ours (state: traveled_ms).
    out = talk.converse(s, npc, "warper", gates.yes, "請入口的人放行", source, gates.MOST_PAGES)
    mute = isinstance(out, Halt) and out.code in ("unknown_result", "dialog_stuck")
    if mute and gate.first and town.talk is not None and not town.talk.opened:
        # He ends without a word (`end;`): the client never hears whether its question arrived.
        return _next_stop(s, gate, len(stops))
    if out is not None or town.talk is None:
        return out
    if s.now - town.talk.last_ms < GATE_MS:
        return Hold("等待換圖")
    town.talk, town.gate_talks = None, town.gate_talks + 1
    if town.gate_talks < (1 if gate.first else gates.MOST_TALKS):
        return Hold("再和入口的人說一次")
    return _next_stop(s, gate, len(stops))


def _next_stop(s: Situation, gate: gates.Gate, stops: int) -> Outcome:
    town = s.memory.town
    town.talk, town.missing_ms, town.gate_talks, town.gate_stop = None, None, 0, town.gate_stop + 1
    if gate.first and town.gate_stop < stops:
        return Hold("入口的人還不放行，先去找知道這件事的人")
    return _shut(s, gate)


def _shut(s: Situation, gate: gates.Gate) -> Halt:
    town = s.memory.town
    town.gate_ms, town.gate_talks, town.gate_stop = None, 0, 0
    return Halt("no_route", f"{Place(gate.map, gate.cell)}進不去，要 Base {gate.level}")


def far_cells(s: Situation) -> float:
    """So far nobody goes on foot who can go home by wing instead."""
    return s.config.town_service.wing_if_walk_sec * CELLS_A_MINUTE / 60


def _long_on_foot(s: Situation, going: Ticket | None, place: Place) -> bool:
    """Seen live: seven minutes on foot, with three wings in the bag. By wing and warper it is less than one. Once for
    each place, since the way from where he sets us down may be long too."""
    town, home = s.memory.town, s.config.town_service.save_map
    # The falconer lives in Hugel: from there it is a long way to anywhere. Seen live: a minute on foot before the wing.
    fetched = town.trip is not None and "steed" in town.trip.done
    if town.flown_to == place or (going is None and not fetched):
        return False
    cells = fly_on.cells(s.frame.nav) if going is not None and place_of(going) == place else None
    # Beyond that a wing home is the shorter way: the free warper stands near by.
    most = s.config.town_service.wing_if_walk_sec
    walked = going is not None and s.now - going.created_ms >= most * 1000
    if not fetched and not walked and (cells is None or cells < far_cells(s)):
        return False
    if home is None or s.here in warper.NEAR:
        return False
    # A wing leads there, wherever it is. Seen live: from Geffen a hunter walked home to another town, and died.
    is_home = same_map(s.profile.names, place.map, home)
    if s.label("map", home).casefold() not in warper.NEAR and not is_home:
        return False
    by_him = s.config.server_features.tw_warper and s.now >= town.no_warper_ms
    by_him = by_him and warper.way_to(warper.town_of(place.map)) is not None
    if not by_him and not is_home and place.map.casefold() not in warper.NEAR:
        return False
    # On the map where he sets one down there is no shorter way.
    if s.attackers or s.me.casting or town.saved_elsewhere or same_map(s.profile.names, s.me.map, place.map):
        return False
    town.flown_to = place
    return True


def _no_wing_to_him(s: Situation) -> bool:
    """We have none, or it leads to another town. Seen live: at home in Alberta, with three of them, a ranger asked
    twenty minutes long for a way on foot into the nightmare of the pyramid, where only the warper goes."""
    home = s.config.town_service.save_map
    if home is not None and s.label("map", home).casefold() not in warper.NEAR:
        return True
    return s.frame.bag is not None and not wings_home(s.frame.bag)


def by_warper(s: Situation, map_name: str) -> Outcome:
    """None: the warper is of no use here."""
    town, source = s.memory.town, s.where("server_features", "tw_warper")
    here, home = s.here, s.config.town_service.save_map
    if in_the_city := across.worth_the_warper(s, map_name):
        map_name = across.CITY
    if warper.way_to(map_name) is None and home is not None and is_home(s, map_name):
        # His menu has the town, not the shop in it. Seen live: beside him, on foot to the dealer of Payon.
        map_name = s.label("map", home)
    # Seen live: from Prontera to the arrow dealer of Juno on foot, nine minutes, while he goes to Juno.
    map_name = warper.town_of(map_name)
    if (
        not s.config.server_features.tw_warper
        or s.now < town.no_warper_ms
        or (map_name.casefold() in warper.NEAR and not in_the_city)
        or (here not in warper.NEAR and not (_no_wing_to_him(s) and warper.is_shorter(here, map_name)))
        or warper.way_to(map_name) is None
    ):
        return None
    if (flying := _across(s, warper.PLACE)) is not None:
        return flying
    npc = _to_npc(s, warper.PLACE, "找免費傳送師", source)
    if isinstance(npc, Halt):
        s.skip("免費傳送師", npc.reason, source)
        town.no_warper_ms = s.now + WARPER_AGAIN_MS
        return None
    if not isinstance(npc, Unit):
        return npc
    out = talk.converse(s, npc, "warper", warper.chooser(map_name), f"傳送到{map_names.told(map_name)}", source)
    if out is None and town.talk is not None and s.now - town.talk.last_ms < HOP_MS:
        return Hold("等待換圖")
    if out is None:
        s.skip("免費傳送師", "對話結束了但沒有傳送", source)
        town.talk = None
        if in_the_city:
            # One without the city on his menu still brings us to the hunting grounds.
            town.not_into_the_city = True
            return Hold("免費傳送師不送進城，用走的")
        town.no_warper_ms = s.now + WARPER_AGAIN_MS
    return out
