"""Home from where only a wing leads home, without one (rules.ways_out). By what the bag brings: the nearest dealer in
wings; else whoever takes one away for nothing; else the money is earned on the spot; and who cannot fight either lets
the monsters send it to the save point.

Seen live on 2026-12-26: a ninja with 215 Zeny on dic_dun01, a crusader above the weight limit on gon_dun02 and two of
a party on tur_d03_i were told that no way is free, tried again after 5, 15, 30, 60, 120 and 300 seconds, and so on."""

from __future__ import annotations

from collections.abc import Sequence

from ro_agent.behavior import combat, escape, movement, recovery, setbacks
from ro_agent.behavior.memory import CASTS
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import departure, goods, talk, travel, warper, wing_shops
from ro_agent.behavior.town.money import For
from ro_agent.behavior.town.places import Place
from ro_agent.behavior.town.state import HOP_MS, TALKING, WayOut, wings_home
from ro_agent.engine.types import ActionKind, Intent, Priority, Unit
from ro_agent.rules import far_star, gates, map_names, ways_out
from ro_agent.rules.bag import OVERWEIGHT_PCT
from ro_agent.rules.geometry import square_distance
from ro_agent.rules.one_way_table import NEAR_MOROCC

# The stop codes that mean that there is no way from here (the last one is follow.LEADER_LOST).
NO_WAY = frozenset({"no_route", "leader_lost"})
# After nothing of all this was of any use.
AGAIN_MS = 300_000
# So long after the last word, or on the cell of a gate, the other map is there.
CARRIED_MS, MOST_TALKS = HOP_MS, 3
# By wing to where whoever lets us out can be walked to.
MOST_FLIGHTS = 30
# Who stands beside a monster for so long and is not hit by it looks for another one.
IGNORED_MS = 6_000
LABEL = "離開這裡"
# Of the talk with whoever lets us out. Under this name a change of map is one of ours (state: traveled_ms).
ABOUT = "warper"


def instead(s: Situation, halt: Halt) -> Hold | None:
    """What to do in place of this stop. None: it is about something else."""
    town = s.memory.town
    if halt.code not in NO_WAY or town.way_out is not None or s.now < town.way_out_again_ms:
        return None
    if not setbacks.goes_on(s) or s.me.map is None or _flies(s) or town.stranded:
        return None
    if _is_out(s) or far_star.is_there(s.me.map):
        return None
    way = WayOut(s.now)
    if _find(s, way) is None and not ways_out.exits_at(_here(s), (), _fare(s)):
        if not any(_has_prey(name) for name in ways_out.portals_from(_here(s))):
            return None
    town.way_out = way
    _fresh(s)
    return Hold(f"{halt.reason}；沒有回城的翅膀，改找別的路離開")


def step(s: Situation) -> Outcome:
    """None: there is a way home from here, or the money for it is being earned: then the hunt goes on."""
    town, way = s.memory.town, s.memory.town.way_out
    if way is None:
        return None
    if s.me.map is None or "bag" in s.frame.unread:
        return Hold("讀不到地圖或背包，等待更新")
    if _is_out(s):
        return _over(s)
    if _flies(s):
        return _fly(s)
    if town.stranded:
        # behavior/routes has a ground for those near Morocc.
        town.way_out = None
        return None
    found = _find(s, way)
    if found is None:
        return _earn(s, way)
    if way.hunting is not None:
        way.hunting = None
        _fresh(s)
    if (out := _on_the_road(s)) is not None:
        return out
    if found.first is not None:
        return _let_out(s, way, found.first)
    return _to_the_dealer(s, way, str(found.dealer))


def hunts(s: Situation) -> bool:
    """The fare is being earned where we are: no trip is begun, for none would get home."""
    way = s.memory.town.way_out
    return way is not None and way.hunting is not None


def _here(s: Situation) -> str:
    return s.here


def _near_home(s: Situation) -> frozenset[str]:
    """From there behavior/routes earns the way home on a ground of its own."""
    return NEAR_MOROCC if s.profile.training is not None else frozenset()


def _is_out(s: Situation) -> bool:
    here = _here(s)
    return not ways_out.is_one_way(here) or here in _near_home(s)


def _flies(s: Situation) -> bool:
    return wings_home(s.frame.bag) > 0 and "wing" not in s.memory.town.tried


def _find(s: Situation, way: WayOut) -> ways_out.Way | None:
    pays = goods.budget(s) >= goods.wing_price(s) or wing_shops.brings(s, goods.wing_price(s))
    pays = pays and not (wing_shops.no_room(s) and not goods.to_sell(s))
    dealers = {place.map for place in wing_shops.SHOPS.values()} - way.sold_out if pays else set()
    here, near, fare = _here(s), _near_home(s), _fare(s)
    found = ways_out.find(here, dealers, way.closed, near, fare)
    if found is None and fare < (s.me.zeny or 0):
        dear = ways_out.find(here, dealers, way.closed, near, s.me.zeny or 0)
        if dear is not None and dear.first is not None and dear.first.fare:
            s.skip(
                LABEL,
                f"到{map_names.told(dear.first.to)}要 {dear.first.fare:,} Zeny，花費上限只剩 {fare:,} 可以花，沒有付",
            )
    return found


def _fare(s: Situation) -> int:
    """What may be paid to whoever lets us out. The reserve stays out of it: in there is neither a shop nor a hunt."""
    zeny, talk = s.me.zeny or 0, s.memory.town.talk
    # What is begun is brought to its end: the fare is gone from the purse a moment before the map changes.
    return zeny if talk is not None and talk.about == ABOUT else goods.budget(s, For.FARE)


def _has_prey(here: str) -> bool:
    known = warper.way_to(here)
    return here in gates.GATES or (known is not None and known[0] != "城鎮")


def _fresh(s: Situation) -> None:
    town = s.memory.town
    town.failures.pop(ActionKind.NAVIGATE, None)
    town.arrived = town.missing_ms = town.talk = None
    s.memory.setback = None


def _over(s: Situation) -> Outcome:
    town, way = s.memory.town, s.memory.town.way_out
    town.way_out = None
    _fresh(s)
    if way is not None and way.dropped and town.trip is None:
        return departure.start(s, "refit", "離開回不了家的地圖了，先整備")
    return None


def _on_the_road(s: Situation) -> Outcome:
    frame = s.frame
    if any(w is not None and w.open for w in (frame.dialog, frame.shop, frame.storage)):
        return None
    return None if s.waiting(ActionKind.USE_ITEM, *TALKING) else recovery.on_the_road(s)


def _fly(s: Situation) -> Outcome:
    town = s.memory.town
    if (closing := talk.close_windows(s)) is not None:
        return closing
    if s.waiting(ActionKind.USE_ITEM) or (town.hop_ms is not None and s.now - town.hop_ms < HOP_MS):
        return Hold("等待回存檔點的結果", yields=True)
    if s.now < town.hop_again_ms or s.me.casting:
        return Hold("馬上用蝴蝶翅膀回去", yields=True)
    return travel.wing_home(s, LABEL, None) or Hold("等待可以使用蝴蝶翅膀", yields=True)


def _let_out(s: Situation, way: WayOut, gate: ways_out.Exit) -> Outcome:
    town, place = s.memory.town, Place(gate.map, gate.cell)
    if s.flying:
        return Hold(f"等待瞬間移動的結果：{LABEL}")
    label = f"{LABEL}，{f'花 {gate.fare:,} Zeny' if gate.fare else '免費'}到{map_names.told(gate.to)}"
    if gate.talks:
        npc = travel.to_npc(s, place, label, None)
    else:
        npc = travel.go(s, place, 0, label, "走進去就會換圖", None) or Hold("等待換圖")
        if s.me.map == gate.map and s.me.cell == gate.cell:
            way.there_ms = s.now if way.there_ms is None else way.there_ms
            if s.now - way.there_ms >= CARRIED_MS:
                return _shut(s, way, gate, "站上去了，但沒有換圖")
    if isinstance(npc, Halt):
        # There may be walls all around us: a hall of the pyramid has no door. From another cell the way is asked anew.
        flown = escape.wing_on(s, f"{label}：從這裡走不到", 0) if way.flights < MOST_FLIGHTS else None
        if isinstance(flown, Intent):
            way.flights += 1
            _fresh(s)
        return flown or _shut(s, way, gate, npc.reason)
    if not isinstance(npc, Unit):
        return npc
    out = talk.converse(s, npc, ABOUT, _entry(gate), label, None, gates.MOST_PAGES)
    if out is None and town.talk is not None:
        if s.now - town.talk.last_ms < CARRIED_MS:
            return Hold("等待換圖")
        town.talk, way.talks = None, way.talks + 1
        return Hold(f"{label}：再說一次") if way.talks < MOST_TALKS else _shut(s, way, gate, "對話結束了，但沒有換圖")
    if isinstance(out, Halt) and not (s.frame.dialog is not None and s.frame.dialog.open):
        return _shut(s, way, gate, out.reason)
    return out


def _entry(gate: ways_out.Exit) -> talk.Chooser:
    def choose(options: Sequence[str], menus: int) -> int | None:
        found = [i for i, option in enumerate(options) if any(part in talk.plain(option) for part in gate.says)]
        return found[0] if len(found) == 1 else None

    return choose if gate.says else gates.yes


def _shut(s: Situation, way: WayOut, gate: ways_out.Exit, why: str) -> Hold:
    way.closed.add(gate)
    way.there_ms, way.talks, way.flights = None, 0, 0
    _fresh(s)
    s.skip(LABEL, why)
    return Hold(f"{map_names.told(gate.map, gate.cell)}出不去（{why}），再找別的路")


def _to_the_dealer(s: Situation, way: WayOut, name: str) -> Outcome:
    town, before = s.memory.town, s.memory.town.no_wing_shop
    place = next(place for place in wing_shops.SHOPS.values() if place.map == name)
    out = wing_shops.buy(s, place)
    if town.no_wing_shop != before:
        way.sold_out.add(name)
        town.no_wing_shop = before
        _fresh(s)
    return out or Hold(f"{LABEL}：等待商店")


def _earn(s: Situation, way: WayOut) -> Outcome:
    """Nobody takes us and there is no money for a wing."""
    town, here = s.memory.town, _here(s)
    if _has_prey(here) and _can_fight(s):
        if way.hunting != here:
            _fresh(s)
            way.hunting, way.dropped = here, True
            town.trip = town.job = None
            # The settings of this place are in use from the next frame on (areas.in_use).
            return Hold("找不到回城的路，也買不到蝴蝶翅膀，先在這裡打怪")
        # Errands are for later: none of them can be run from here.
        town.trip = town.job = None
        s.skip("回城", "找不到回城的路，也買不到蝴蝶翅膀，先在這裡打怪")
        return None
    if not _has_prey(here) and _can_fight(s):
        near = sorted((far, name) for name, far in ways_out.portals_from(here).items() if _has_prey(name))
        for _, name in near:
            if (here, name) not in way.no_ground:
                out = travel.go(s, Place(name, (0, 0)), 0, LABEL, "先去打怪賺翅膀的錢", None)
                if not isinstance(out, Halt):
                    return _on_the_road(s) or out
                way.no_ground.add((here, name))
                _fresh(s)
        # A room without a door.
        for gate in ways_out.exits_at(here, way.closed, _fare(s)):
            return _on_the_road(s) or _let_out(s, way, gate)
    if (out := _let_go(s, way)) is None:
        town.way_out, town.way_out_again_ms = None, s.now + AGAIN_MS
        _fresh(s)
    return out


def _can_fight(s: Situation) -> bool:
    heavy = (s.me.weight or 0) * 100 >= OVERWEIGHT_PCT * (s.me.max_weight or s.me.weight or 1)
    return not (heavy or s.me.weapon_broken or combat.out_of_ammo(s))


def _let_go(s: Situation, way: WayOut) -> Outcome:
    """The last resort costs some experience. None: that would end the run, or there is nobody to do it."""
    most, here = s.config.goal.max_deaths, _here(s)
    if not s.config.safety.gets_up or 0 < most <= s.context.counters.get("deaths", 0) + 1:
        return None
    if not _has_prey(here):
        return None
    why = "回不了城，也不能打怪，讓怪打倒，回存檔點"
    way.hunting, way.dropped = here, True
    s.memory.town.trip = s.memory.town.job = None
    if s.waiting(ActionKind.NAVIGATE) is not None:
        if s.waiting(ActionKind.CANCEL_NAVIGATION):
            return Hold("等待導航取消")
        return s.intent(ActionKind.CANCEL_NAVIGATION, {}, Priority.MOVE, "取消導航", why, None)
    if s.on_us or s.waiting(*CASTS, ActionKind.MOVE_TO) is not None:
        return Hold(why)
    me = s.me.cell
    if me is None:
        return Hold(why)
    near = [m for m in s.monsters if m.unit.key not in way.mild]
    if not near:
        out = movement.patrol(s)
        return out if isinstance(out, Intent) else Hold(why)
    foe = min(near, key=lambda m: (square_distance(me, m.unit.cell), m.unit.key))
    if square_distance(me, foe.unit.cell) > 1:
        way.beside = None
        args: dict[str, object] = {"x": foe.unit.cell[0], "y": foe.unit.cell[1]}
        return s.intent(ActionKind.MOVE_TO, args, Priority.MOVE, f"走到{foe.label}旁邊", why, None)
    if way.beside is None or way.beside[0] != foe.unit.key:
        way.beside = foe.unit.key, s.now
    if s.now - way.beside[1] >= IGNORED_MS:
        way.mild.add(foe.unit.key)
    return Hold(why)
