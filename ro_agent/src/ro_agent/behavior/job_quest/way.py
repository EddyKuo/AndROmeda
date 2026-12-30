"""The way to somebody of the quest: on foot when it is near, else by the free warper."""

from __future__ import annotations

from dataclasses import replace

from ro_agent.behavior import recovery
from ro_agent.behavior.job_quest.progress import within
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import areas, departure, fly_on, goods, state, talk, travel, warper, wing_shops
from ro_agent.behavior.town.places import UNSEEN, Place, npc_at
from ro_agent.config.job_quests import QuestStep
from ro_agent.engine.types import ActionKind, Cell, Intent, Unit, UnitKind
from ro_agent.rules import gates
from ro_agent.rules.bag import BUTTERFLY_WING
from ro_agent.rules.geometry import square_distance

# From so near nobody flies home to come back by the warper.
BESIDE = 50
# Longer than any map takes to load. After that something else has been done in between.
ON_FOOT_MS = 60_000
# More than so many wings are not bought at once for a quest; and the second number from so much money on.
MOST_WINGS, MOST_WINGS_OF_THE_RICH, RICH_ZENY = 3, 5, 10_000
# So near to where a door sets us down we are through it. One that is asked opens within this time.
DOOR_CELLS, DOOR_MS = 3, 4_000
# A guard who has to be asked again and again: seen live, he carries one off within a fifth of a second or not at all.
GUARD_MS = 1_200
# Farther away than this nobody is seen (rathena AREA_SIZE 14, and a cell or two for where we stand).
IN_SIGHT = 12
# A talk reaches 15 cells (rathena npc_checknear).
TALKS_FROM = 14
# So far nobody walks from one look to the next: a wing has set us down elsewhere. And what has just been taken from
# grows again within this time (the traces of Buwaya: 20 s).
FLOWN_CELLS, GROWS_MS = 20, 20_000


def to(s: Situation, step: QuestStep, label: str) -> Unit | Intent | Hold | Halt:
    assert step.npcs
    here = s.here
    if (out := on_the_road(s) or wing_for_the_fare(s, step, label)) is not None:
        return out
    if step.nearest:
        person = _nearest(s, step, here)
    else:
        person = step.npcs[s.memory.quest.tries % len(step.npcs)] if step.in_turn else _who(s, step, here)
    name, x, y = person
    place = Place(name, (x, y))
    # From where one is set down nobody can take a step in some halls, and people are spoken to from there.
    cells = max(travel.NPC_CELLS, step.reach)
    calls = step.comes_out
    if calls and square_distance(calls, (x, y)) > IN_SIGHT and _has_trodden(s, name, calls):
        # Out by now, and to be seen only from near by.
        calls = None
    if calls and (here != name or not _is_out(s, place)):
        cells, there = 1, Place(name, calls)
    elif step.stand is not None:
        # No floor leads up to them. A talk reaches 15 cells (rathena npc_checknear).
        cells, there = 1, Place(name, step.stand)
    else:
        there = Place(name, step.stands.get(person, (x, y)))
    if (out := _go(s, step, here, there, cells, label, "NPC 在那裡")) is not None:
        return out
    if step.roams is not None and (cell := _roamer(s, step.roams, (x, y))) is not None:
        # Wherever in his room he is just now, a talk reaches him from here.
        place, cells = Place(name, cell), TALKS_FROM
    if step.stand is not None or person in step.stands:
        npc: Unit | Intent | Hold | Halt = npc_at(s.frame, place, s.memory.town.mute) or Hold(f"{label}：等 NPC 出現")
        if isinstance(npc, Hold) and step.in_turn:
            # Seen live: a ranger stood for minutes before a nest whose egg she had taken, and five others were full.
            npc = travel.npc_there(s, place, label)
    else:
        npc = _seen(s, step, place, label) if calls else travel.to_npc(s, place, label, None, cells)
    town = s.memory.town
    if isinstance(npc, Halt) and npc.code == "npc_missing" and town.missing_ms is not None:
        left = step.away_ms - (s.now - town.missing_ms)
        return Hold(f"{label}：NPC 還沒回來，最多再等 {left // 1000 + 1} 秒") if left > 0 else npc
    if isinstance(npc, Unit):
        s.memory.quest.asked = person, s.memory.quest.tries
    return npc


def _roamer(s: Situation, looks: tuple[int, int], home: Cell) -> Cell | None:
    """Seen live: a cleaning robot goes up and down its room, and nobody was at the cell of the script."""
    look, far = looks
    near = [
        (square_distance(unit.cell, home), unit.key, unit.cell)
        for unit in s.frame.units
        if unit.kind is UnitKind.NPC and unit.class_id == look and square_distance(unit.cell, home) <= far
    ]
    return min(near)[2] if near else None


def to_cell(s: Situation, step: QuestStep, label: str, why: str) -> Outcome:
    """None: we stand on it. Nobody is there."""
    name, x, y = step.npcs[0]
    return on_the_road(s) or _go(s, step, s.here, Place(name, (x, y)), 0, label, why)


def _go(s: Situation, step: QuestStep, here: str, place: Place, cells: int, label: str, why: str) -> Outcome:
    q, goal = s.memory.quest, place.map.casefold()
    # Seen live in Varmundt's mansion: the way from room to room of the house leads over the yard, another map, and
    # there the door was forgotten once a second.
    there = here == goal or (q.door is not None and here in step.near)
    # No portal leads out of a slum: then the way to any other map begins at a door of this one.
    doors = (gates.DOORS.get(goal, ()) if there else ()) or gates.DOORS.get(here, ())
    if not doors:
        q.door = None
    elif q.door is not None:
        return _through(s, doors[q.door % len(doors)], here, label)
    out = _on_the_way(s, step, here, place, cells, label, why)
    if isinstance(out, Halt) and out.code == "no_route" and q.doors < _tries(doors):
        # He is on another floor of this map, or the way to him begins on one.
        _next_door(s)
        return Hold(f"{label}：走不到，找人開門")
    if isinstance(out, Halt) and out.code == "no_route" and gates.is_behind(here, place.map):
        return travel.hopping(s) or _out_of_the_gate(s, out) or out
    return out


def _out_of_the_gate(s: Situation, halt: Halt) -> Outcome:
    """Only somebody who talks lets us in here, and the client knows no way back. Once for each step. Seen live: a quest
    of the garden of time was given up in the forgotten time, with all of its spirits beaten."""
    q = s.memory.quest
    if q.turned is not None and q.turned == q.index:
        return None
    out = travel.by_way_of_the_save_point(s, halt, None)
    if isinstance(out, Intent) and out.kind is ActionKind.USE_ITEM:
        return s.once_sent(out, _has_turned)
    return out


def _has_turned(memory: Memory) -> None:
    memory.quest.turned = memory.quest.index


def _tries(doors: tuple[gates.Gate, ...]) -> int:
    return sum(door.tries for door in doors)


def _next_door(s: Situation) -> None:
    q, town = s.memory.quest, s.memory.town
    q.door, q.doors = q.doors, q.doors + 1
    town.talk, town.missing_ms = None, None
    town.failures.clear()


def _through(s: Situation, door: gates.Gate, here: str, label: str) -> Outcome:
    """Ask whoever opens it. Whoever stands on the other side of the fence cannot be walked to: then it is the next."""
    q, town = s.memory.quest, s.memory.town
    if here == door.map and s.me.cell is not None and square_distance(s.me.cell, door.lands) <= DOOR_CELLS:
        # Seen live: he opens within a fifth of a second, and being set down elsewhere has ended the talk by then.
        q.door, town.talk = None, None
        return Hold(f"{label}：門開了")
    out: Unit | Outcome = travel.to_npc(s, Place(door.map, door.cell), label, None)
    if isinstance(out, Unit):
        # Under this name being set down elsewhere is our own doing (state: traveled_ms).
        out = talk.converse(s, out, "warper", gates.opens(door), f"{label}：請人開門", None, word=door.word)
        if (
            out is None
            and town.talk is not None
            and s.now - town.talk.last_ms < (GUARD_MS if door.patient else DOOR_MS)
        ):
            return Hold(f"{label}：等門打開")
    if out is not None and not isinstance(out, Halt):
        return out
    if q.doors < _tries(gates.DOORS[door.map]):
        _next_door(s)
        return Hold(f"{label}：這道門不開，換下一道")
    q.door = None
    return Halt("no_route", f"{label}：這張地圖裡的門打不開")


def _on_the_way(s: Situation, step: QuestStep, here: str, place: Place, cells: int, label: str, why: str) -> Outcome:
    if (gate := gates.on_the_way(here, place.map)) is not None and not s.memory.town.gate_stop:
        # In the middle of a gate's story the way leads to somebody else, and to_gate knows him.
        door = Place(gate.map, gate.cell)
        lead = replace(
            step, npcs=((gate.map, *gate.cell),), town=warper.town_of(gate.map), near=(gate.map,), far=(), rooms=()
        )
        if not _walks(s, lead, here, door) and (out := _by_warper(s, here, lead)) is not None:
            return out
    if (out := travel.to_gate(s, gate, why, None)) is not None:
        return out
    if not _walks(s, step, here, place) and step.town and (out := _by_warper(s, here, step)) is not None:
        return out
    return travel.go(s, place, cells, label, why, None)


def _has_trodden(s: Situation, name: str, cell: tuple[int, int]) -> bool:
    """Remembered as long as we stay on the map. When he is not there after all, the talk is given up like any other."""
    q, me = s.memory.quest, s.me.cell
    if s.here != name:
        q.trodden = False
    elif me is not None and square_distance(me, cell) <= 1:
        q.trodden = True
    return q.trodden


def _is_out(s: Situation, place: Place) -> bool:
    """On that very cell. Seen live: the dancer in Lutie had not come out, and a wanderer talked to the clown next to
    her, over and over. Nor is it he who has not answered, nor the one without a picture whose area calls him: a ranger
    spoke to that one below Leiphen for 20 seconds, and gave the story up."""
    mute = s.memory.town.mute
    npc = npc_at(s.frame, place, mute)
    return npc is not None and npc.cell == place.cell and npc.class_id not in UNSEEN and npc.key not in mute


def _seen(s: Situation, step: QuestStep, place: Place, label: str) -> Unit | Intent | Hold | Halt:
    """Where he comes out: nobody walks up to where he will stand before he does."""
    town = s.memory.town
    if _is_out(s, place):
        return travel.to_npc(s, place, label, None)
    town.missing_ms = s.now if town.missing_ms is None else town.missing_ms
    if s.now - town.missing_ms < travel.APPEAR_MS:
        return Hold(f"{label}：等 NPC 出現")
    npc = npc_at(s.frame, place)
    if npc is not None and npc.cell == place.cell:
        # Nobody else has come: he is asked once more. Seen live: a duke came out with a scene of five seconds in which
        # the server hears no player, and the one word to him was lost.
        return npc
    return Halt("npc_missing", f"{label}：{place}沒有 NPC 出現")


def _walks(s: Situation, step: QuestStep, here: str, place: Place) -> bool:
    """Whoever has set out on foot from near by does not turn back for the warper half way: each turn may cost a fare,
    and it would never end."""
    q = s.memory.quest
    if here in step.far and not _is_beside(s, here, place) and _can_fly_home(s):
        # Seen live: with three wings in the bag from the hunting ground on foot to Lighthalzen, and dead on the way.
        q.on_foot = None
        return False
    if _turns_back(s, step, here, place):
        q.on_foot = None
        return False
    on_foot = q.on_foot is not None and q.on_foot[0] == place and s.now - q.on_foot[1] < ON_FOOT_MS
    # Another house of the same map, that has no way to this one.
    me = s.me.cell if here == place.map else None
    apart = me and step.rooms and not any(within(room, me) for room in step.rooms)
    if me and place.cell and square_distance(me, place.cell) <= travel.NPC_CELLS:
        # He may stand in the wall, outside of every room.
        apart = False
    if (here not in step.near or apart) and (not on_foot or here in warper.NEAR or apart):
        q.on_foot = None
        return False
    q.on_foot = place, s.now
    return True


def _is_beside(s: Situation, here: str, place: Place) -> bool:
    """On his map and not far from him, as the crow flies: the way is walked."""
    if here != place.map or place.cell is None:
        return False
    return s.me.cell is not None and square_distance(s.me.cell, place.cell) <= BESIDE


def _turns_back(s: Situation, step: QuestStep, here: str, place: Place) -> bool:
    """The client says how far it is, and by wing and warper it is less than a minute. Once for each step. Seen live:
    from the one half of the workshop to the other by way of two towns and two fields, two minutes."""
    q = s.memory.quest
    if here != q.turning:
        # The wing has been used. Seen live: back in the workshop, seven cells from the guild's man, it flew home again.
        q.turning = None
    if here in warper.NEAR or not _can_fly_home(s) or not step.town:
        return False
    if here == step.town.casefold():
        # He would set us down here again. Seen live: flown home half way from Rachel.
        q.turned = q.index
        return False
    if q.turned is not None and q.turned == q.index:
        # Until the wing has been used.
        return q.turning == here
    going, cells = s.waiting(ActionKind.NAVIGATE), fly_on.cells(s.frame.nav)
    if going is None or state.place_of(going) != place or cells is None or cells < travel.far_cells(s):
        return False
    if s.attackers or warper.way_to(step.town) is None:
        return False
    q.turned, q.turning = q.index, here
    return True


def _can_fly_home(s: Situation) -> bool:
    town, home = s.memory.town, s.config.town_service.save_map
    if not s.config.server_features.tw_warper or s.now < town.no_warper_ms or town.saved_elsewhere or home is None:
        return False
    return s.label("map", home).casefold() in warper.NEAR and state.wings_home(s.frame.bag) > 0


def _who(s: Situation, step: QuestStep, here: str) -> tuple[str, int, int]:
    """Of several on one map the one we have dealt with; and when that one had nothing for us, the next."""
    q = s.memory.quest
    there = [npc for npc in step.npcs if npc[0] == here] or [npc for npc in step.npcs if npc[0] == step.npcs[0][0]]
    if q.asked is None or q.asked[0] not in there:
        return there[0]
    last, tries = q.asked
    return last if tries == q.tries else there[(there.index(last) + 1) % len(there)]


def _nearest(s: Situation, step: QuestStep, here: str) -> tuple[str, int, int]:
    """Any of them will do. Seen live: seven traces in a wood full of monsters were gone to in the order of the script,
    and each time a wing took us out of the crowd we came down beside another one than that."""
    q, me = s.memory.quest, s.me.cell
    if q.near is not None and q.near_tries != q.tries:
        # Asked, or not there.
        q.been[q.near], q.near = s.now, None
    there = [npc for npc in step.npcs if npc[0] == here]
    if me is None or not there:
        return q.near or step.npcs[0]
    flown = q.near_from is None or square_distance(me, q.near_from) > FLOWN_CELLS
    q.near_from = me
    if q.near is None or q.near[0] != here or flown:
        q.near_tries = q.tries
        q.near = min(
            there,
            key=lambda npc: (
                max(0, q.been[npc] + GROWS_MS - s.now) if npc in q.been else 0,
                square_distance(me, (npc[1], npc[2])),
            ),
        )
    return q.near


def home(s: Situation, why: str) -> Outcome:
    """From a guild far away to the save point, wherever that is by now. None: we are there, or have to walk."""
    town = s.memory.town
    if s.here in warper.NEAR or areas.on_ground(s):
        return None
    if s.waiting(ActionKind.USE_ITEM) or (town.hop_ms is not None and s.now - town.hop_ms < state.HOP_MS):
        return Hold(f"{why}：等待回存檔點")
    return travel.wing_home(s, why, None) or wing_shops.buy(s)


def fetch_wings(s: Situation, why: str) -> Outcome:
    """A trip for them. Seen live: ten cells from the dealer of wings a merchant went to the storage at the gate first,
    and back again, 80 seconds."""
    q, shop = s.memory.quest, s.config.town_service.shop_npc
    q.outfitted, q.wings = q.index, wings_ahead(s)
    out, trip = departure.start(s, "job", why), s.memory.town.trip
    if trip is not None and shop is not None and s.here == shop.split()[0].casefold():
        trip.done.add("storage")
    return out


def wing_for_the_fare(s: Situation, step: QuestStep, label: str) -> Outcome:
    """Whoever pays to be carried off comes home by a wing only: no way leads off a ship on foot. By the warper this is
    looked after in _by_warper."""
    if not step.cost or s.here not in warper.NEAR or not goods.lacks_the_wing(s):
        return None
    if goods.budget(s) < goods.wing_price(s) + step.cost or not departure.can_request(s, "job"):
        return None
    return fetch_wings(s, f"{label}：這趟要付錢搭船，先補蝴蝶翅膀")


def wings_ahead(s: Situation) -> int:
    """How often the rest of the quest leads from a far town to somewhere else, and that takes a wing. The steps stand
    in the order in which they are done, but for some that only a few people get, so it may be one too many."""
    q = s.memory.quest
    quest = s.profile.job_quests.get(q.job_name)
    towns = [step.town for step in quest.steps[q.index or 0 :] if step.town] if quest is not None else []
    away = [
        town
        for at, town in enumerate(towns)
        if town.casefold() not in warper.NEAR and town != (towns[at - 1] if at else "")
    ]
    return min(len(away), MOST_WINGS_OF_THE_RICH if (s.me.zeny or 0) >= RICH_ZENY else MOST_WINGS)


def saving(s: Situation, step: QuestStep) -> bool:
    """The way is far and there is no money for the wing that brings us back: whoever goes all the same has to come
    home on foot, through fields that are too hard. So the others hunt first, and sell."""
    q, zeny = s.memory.quest, s.me.zeny
    if step.bare or step.light:
        # Nothing may be bought.
        return False
    if state.wings_home(s.frame.bag) or q.saved_enough == q.index or zeny is None:
        q.saving_ms = None
        return False
    has_it = zeny - s.config.town_service.min_zeny_reserve >= goods.wing_price(s)
    if q.saving_ms is not None:
        # So long at most for the money: then the way is gone without a wing.
        if not has_it and s.now - q.saving_ms < s.config.job_quests.wait_for_wing_min * 60_000:
            return True
        q.saving_ms, q.saved_enough, q.outfitted = None, q.index, None if has_it else q.index
        return False
    here = s.here
    if has_it or q.outfitted != q.index or here not in warper.NEAR or here in step.near or not step.town:
        return False
    if not any(item_id == BUTTERFLY_WING for item_id, *_ in goods.to_buy(s)):
        # The settings buy none.
        return False
    q.saving_ms = s.now
    return True


def on_the_road(s: Situation) -> Outcome:
    if any(w is not None and w.open for w in (s.frame.dialog, s.frame.shop, s.frame.storage)):
        return None
    if s.waiting(ActionKind.USE_ITEM, *state.TALKING):
        return None
    return recovery.on_the_road(s)


def _by_warper(s: Situation, here: str, step: QuestStep) -> Outcome:
    """None: the client has to find the way on foot."""
    town, town_map = s.memory.town, step.town
    if s.now < town.no_warper_ms or not s.config.server_features.tw_warper or warper.way_to(town_map) is None:
        return None
    if here in warper.NEAR:
        q, shops = s.memory.quest, s.config.town_service
        wings = state.wings_home(s.frame.bag)
        if not (wings or step.bare or step.light) and shops.enabled and shops.shop_npc and q.outfitted != q.index:
            # Nothing but a wing brings us back from there in good time.
            return fetch_wings(s, "任務的地方很遠，先補蝴蝶翅膀")
        return travel.by_warper(s, town_map)
    home = s.config.town_service.save_map
    if home is not None and s.label("map", home).casefold() in warper.NEAR:
        if town.hop_ms is not None and s.now - town.hop_ms < state.HOP_MS and town.came_ms < town.hopped_ms:
            # Or the town we still stand in is taken for the save point, and no wing is used from then on.
            return Hold("等待回存檔點")
        if (out := travel.hop(s, warper.PLACE.map)) is not None:
            return out
        if not town.saved_elsewhere:
            if s.waiting(ActionKind.USE_ITEM) or (town.hop_ms is not None and s.now - town.hop_ms < state.HOP_MS):
                return Hold("等待回存檔點")
            if s.me.casting:
                return Hold("詠唱中")
            if (wing := travel.wing_home(s, "任務的地方很遠，先回去找免費傳送師", None)) is not None:
                return wing
        if not (step.bare or step.light or step.penniless) and (out := wing_shops.buy(s)) is not None:
            return out
    # From the first map near him on, travel.by_warper has the last word.
    return travel.go(s, warper.PLACE, travel.NPC_CELLS, "找免費傳送師", "任務的地方很遠", None)
