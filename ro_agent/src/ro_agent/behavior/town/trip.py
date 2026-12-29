"""The entry points of the planner: when to leave the hunting ground, the round in town, and the way back."""

from __future__ import annotations

from ro_agent.behavior import combat, company, mend, recovery, routes, setbacks
from ro_agent.behavior.job_quest import run as job_quest
from ro_agent.behavior.memory import Memory, Mend
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import (
    areas,
    errands,
    goals,
    goods,
    jobs,
    ledger,
    lessons,
    potions,
    rest,
    state,
    talk,
    travel,
    way_out,
    why_go,
)
from ro_agent.behavior.town.places import parse_place, same_map
from ro_agent.behavior.town.state import Trip
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, Intent
from ro_agent.rules.bag import OVERWEIGHT_PCT
from ro_agent.rules.conditions import percent
from ro_agent.rules.first_jobs import NOVICES
from ro_agent.rules.names import id_of, map_key

# In a message about a trip that did not work out.
NOTES_SHOWN = 3
# An errand that ends like this is begun once more and then left out: the others can still be done.
_LEFT_OUT = setbacks.PASSING | {"bad_place", "wrong_storage", "unsettled"}
# The same for a run that never ends (safety.keep_going): what only the player can mend does not keep us in town.
_LEFT_OUT_TOO = frozenset({"unknown_dialog", "job_unchanged", "job_not_ready", "profile_not_loaded", "unknown_result"})
# So long at most for drinking in town, and so often what was drunk is bought again.
DRINK_MS, REFILLS = 60_000, 2
# In Trip.done once we have been to a safe place.
_IN_TOWN = "town"


def expects(code: str, context: PlanContext, memory: Memory) -> bool:
    """For planner.EXPECTATIONS: a change of map that belongs to a trip."""
    return state.expects(code, context, memory.town)


def progress(memory: Memory) -> str | None:
    """For people: why we are on a trip, and which part of it this is."""
    town = memory.town
    trip = town.trip
    if trip is None:
        return None
    if town.resting:
        # The reason of a break is the break itself.
        return trip.reason if trip.rest else f"{trip.reason}｜休息中"
    return f"{trip.reason}｜{errands.at_work(trip)[1]}"


def step(s: Situation) -> Outcome:
    """The whole of a trip, also just the way to the hunting ground. None: we are there and there is hunting to do."""
    town = s.memory.town
    town.resting = False
    setbacks.see_limits(s)
    if s.me.map is None:
        return Hold("目前地圖未知") if s.config.lock_map.map is not None or town.trip is not None else None
    if "bag" in s.frame.unread and (town.trip is not None or town.checks):
        # An unread bag looks like an empty one: everything sold, nothing bought.
        return Hold("讀不到背包，暫停整補")
    if (pending := ledger.settle(s)) is not None:
        return pending
    on_ground = areas.on_ground(s)
    if town.trip is None:
        # What can be bought in town goes before mere waiting.
        # With HP potions among it, that is also the quicker way to get well.
        if (
            not _potions_first(s)
            and _comes_back(s)
            and (out := mend.step(s, wait=on_ground or not s.config.town_service.enabled)) is not None
        ):
            return out
        why = why_go.look(s, on_ground)
        if isinstance(why, Halt) or (isinstance(why, Hold) and why.profile is not None):
            return why
    trip = town.trip
    if trip is None:
        if on_ground or areas.follows(s):
            return _arrive(s)
        if s.memory.refit_since_ms is not None and (out := routes.next_ground(s, trip=None)) is not None:
            # Risen without a Zeny for the errands: not back to what has killed us.
            return out
        # The steps that would spend the last points are not reached from here.
        points = why if isinstance(why, Intent) else None
        meeting = company.meet(s) if company.meets_in_town(s) else None
        return _drink(s) or points or meeting or travel.to_ground(s, s.memory.mend_note or "不在練功地圖")
    if trip.leaving:
        if not trip.urgent and areas.in_a_fight(s):
            # Finish this fight first; areas.in_use sees to it that no new one is begun.
            return None
        if s.me.casting is not False:
            return Hold("詠唱中" if s.me.casting else "無法確認是否在詠唱", yields=True)
        trip.leaving = False
    return _drink(s) or _round(s, trip)


def _arrive(s: Situation) -> Outcome:
    town = s.memory.town
    if not areas.follows(s) and (out := travel.finish(s)) is not None:
        return out
    if town.area_since_ms is None:
        town.area_since_ms = s.now
    if s.config.lock_map.map is not None or areas.follows(s):
        # Without a map to hunt on we cannot tell the save point from the hunting ground.
        s.memory.refit_since_ms = None
        s.memory.mend, s.memory.mend_note = None, ""
    return None


def _comes_back(s: Situation) -> bool:
    """Not when the run ends at the save point, for want of a hunting ground."""
    return areas.follows(s) or s.config.lock_map.map is not None or map_key(s.me.map) == map_key(s.memory.died_on)


def _potions_first(s: Situation) -> bool:
    """Risen in the town where the plan buys, and a potion against low HP is to be bought there."""
    town, names = s.config.town_service, s.profile.names
    if s.memory.refit_since_ms is None or not town.enabled or not town.shop_npc or town.save_map is None:
        return False
    if not same_map(names, s.me.map, town.save_map) or why_go.no_trade(s) is not None or goods.budget(s) <= 0:
        return False
    if s.profile.settings.items.potions.enabled:
        return goods.reckon(s) != potions.bag(s)
    heals = {id_of(names, "item", rule.item) for rule in s.config.recovery_items if rule.hp_below is not None}
    return any(item_id in heals for item_id, _, _, _ in goods.to_buy(s))


def _drink(s: Situation) -> Outcome:
    """Potions and flying off go on along the way, but not in the middle of a talk or a trade."""
    frame = s.frame
    if any(w is not None and w.open for w in (frame.dialog, frame.shop, frame.storage, frame.refine)):
        return None
    if s.waiting(ActionKind.USE_ITEM, *state.TALKING):
        return None
    return recovery.on_the_road(s)


# --- the round -----------------------------------------------------------------------------------


def _round(s: Situation, trip: Trip) -> Outcome:
    if s.waiting(ActionKind.EQUIP):
        return Hold("等待穿上裝備的結果")
    if setbacks.limits_are_old(s):
        return Hold("剛賣完東西，等遊戲說可以花多少")
    # What is drunk between the gate of the ground and its way in is no reason to turn round: the hunt says when
    # there is too little. Seen live: from the ice cave home for five potions, eleven times in a quarter of an hour.
    # Not with a bag that has become too heavy meanwhile, or the run would be paused out there.
    on_ground = s.config.lock_map.map is not None and areas.on_ground(s)
    arrived = trip.now == "back" and on_ground and _not_ready(s) is None
    if not arrived and (out := routes.on_arrival(s, trip)) is not None:
        return out
    names = [] if arrived else errands.queue(s, trip)
    if trip.now in names and (trip.now == "job" or s.waiting(ActionKind.NAVIGATE)):
        # What we are on the way to comes first, whatever looks more urgent on the way: else we turn round for ever.
        # Before the guild master we are there already, and what was used on the way can wait.
        names.sort(key=lambda name: name != trip.now)
    elif trip.now == "shop" and "shop" in names:
        # Seen live: with the first Zeny from the sale the storage was due, half a town away, and then the same shop
        # once more to buy: 70 seconds on foot.
        later = [name for name in ("storage", "fetch") if name in names[: names.index("shop")]]
        names = [name for name in names if name not in later]
        names[names.index("shop") + 1 : names.index("shop") + 1] = later
    for name in names:
        trip.now = name
        out = errands.run(s, trip, name)
        if isinstance(out, Halt):
            out = _left_out(s, trip, name, out)
        if out is not None:
            return out
        trip.done.add(name)
        if name == lessons.ERRAND:
            # Also when she could not be reached: why_go asks for her before the guild and the hunt, so the same trip
            # would begin again at once.
            s.memory.town.lessons_over = True
    trip.now = None
    if (closing := talk.close_windows(s)) is not None:
        return closing
    if (out := _drink_up(s, trip)) is not None:
        return out
    if (trip.final is not None or trip.rest or trip.code == "party") and _IN_TOWN not in trip.done:
        if (out := _to_town(s)) is not None:
            return out
        trip.done.add(_IN_TOWN)
    heals = s.hp_item_soon or recovery.sits_for_hp(s)
    if s.memory.mend is None and s.me.job_id not in NOVICES and heals and mend.too_low(s):
        # Nothing to drink and no money for it. Seen live: a ninja went among the hunter flies with 14 % and sat there;
        # and with 17 potions that no shop had sold on this trip, a rebellion went to abbey02 with 2 % and was dead.
        s.memory.mend = Mend()
    trip.now = "back"
    return _after(s, trip)


def _drink_up(s: Situation, trip: Trip) -> Outcome:
    """Beside the shop, and not on the way out: what is drunk there is missing in the field."""
    if not trip.offered or "back" in trip.done or not s.profile.settings.items.potions.enabled:
        return None
    trip.drink_ms = s.now if trip.drink_ms is None else trip.drink_ms
    if recovery.wants_hp_item(s) and s.now - trip.drink_ms < DRINK_MS:
        return Hold("出發前先喝水補血")
    trip.drink_ms = None
    if trip.refills < REFILLS and potions.too_few(s) and potions.worth_a_trip(s, goods.budget(s)):
        trip.refills += 1
        trip.shop_again()
        return Hold("藥水在城裡喝掉了，出發前再補")
    trip.done.add("back")
    return None


def _left_out(s: Situation, trip: Trip, name: str, halt: Halt) -> Outcome:
    """None: this errand came to nothing twice, on to the next one."""
    if (out := way_out.instead(s, halt)) is not None:
        return out
    known = halt.code in _LEFT_OUT or (s.config.safety.keep_going and halt.code in _LEFT_OUT_TOO)
    if not known or not setbacks.goes_on(s) or state.kind_of(name) == "quest":
        return halt
    if halt.code in ("unsettled", "unknown_result"):
        # No second try: what has no answer may have been paid, and the next talk would know nothing of it.
        trip.note(halt.reason)
        return None
    if s.frame.dialog is not None and s.frame.dialog.open:
        return halt
    setbacks.fresh_start(s.memory)
    if name not in trip.again:
        trip.again.add(name)
        return Hold(f"{halt.reason}；再試一次")
    trip.note(halt.reason)
    trip.lost = trip.lost or halt.code == "no_route"
    if name == "job":
        # The hunt goes on, and the change is tried again later (why_go.count_unmended).
        s.memory.town.job = None
    return None


def _to_town(s: Situation) -> Outcome:
    """Nothing to do there, but it is the place to end or to rest."""
    if not areas.in_field(s) and not s.waiting(ActionKind.NAVIGATE):
        return None
    town = s.config.town_service
    for name in ("storage_npc", "shop_npc", "repair_npc"):
        if (place := parse_place(getattr(town, name))) is not None:
            return travel.hop(s, place.map) or travel.go(
                s, place, travel.NPC_CELLS, "回城", "到安全的地方", s.where("town_service", name)
            )
    return None


def _after(s: Situation, trip: Trip) -> Outcome:
    """The check before setting out again (263 §11): never back into the field half ready."""
    town = s.memory.town
    done = goals.reached(s)
    text = trip.final or (done[0] if done is not None else None)
    if text is not None:
        if done is not None and done[1] and isinstance(then := goals.go_on(s, text), Hold):
            # The trip goes on by the next plan, from the shops.
            trip.final = None
            return then
        town.trip = None
        if done is not None and done[1] and then is not None:
            return then
        return Halt("goal_reached", f"達到停機目標：{text}{_notes(trip)}")
    if trip.rest or not areas.on_ground(s):
        now = rest.current(s.profile, s.frame.local_minute)
        if now is not None:
            return rest.sit(s, now)
    if (out := routes.next_ground(s, trip=trip)) is not None:
        return out
    lacking = ""
    if (wrong := _not_ready(s)) is not None and _can_go_on(s, wrong[0]):
        # Half ready is better than standing in town: what is missing is seen to on another trip, later.
        lacking = f"整補沒有辦齊，先回去練功：{wrong[1]}{_notes(trip, wrong[1])}"
    elif wrong is not None:
        if combat.out_of_ammo(s) and wrong[0] not in ("weapon_broken", "no_supply"):
            wrong = "no_supply", f"彈藥用完了；{wrong[1]}"
        elif setbacks.goes_on(s) and wrong[0] not in ("weapon_broken", "no_supply", "overweight"):
            # Of all that is wrong, this is what keeps us here (_can_go_on).
            share = percent(s.me.weight or 0, s.me.max_weight or 1)
            wrong = "overweight", f"負重 {share}，太重不能攻擊；{wrong[1]}"
        if setbacks.goes_on(s) and combat.out_of_ammo(s) and _IN_TOWN not in trip.done:
            if (out := _to_town(s)) is not None:
                return out
            trip.done.add(_IN_TOWN)
        if not setbacks.goes_on(s):
            # Whoever starts it again wants all of it looked at again.
            trip.done = set()
        text = _what_would_help(s) or wrong[1]
        return Halt(wrong[0], f"整補後仍不能出發：{text}{_notes(trip, wrong[1])}")
    if (out := mend.step(s, wait=True)) is not None:
        return out
    if potions.missing_for_the_foe(s) > goods.budget(s):
        # Seen live: it went back to a foe of 200,000 HP with 21 red potions, all it had the money for, and died at the
        # first small one. Without a trip the quest has its say: the money first.
        town.trip, town.last_trip, s.memory.setback = None, (s.now, trip.code), None
        return Hold("整補完成，打任務怪的藥水還不夠，先賺錢")
    if "job" not in trip.done and jobs.due(s) is not None:
        # Seen live: Job 10 came at the academy, whose trip has no other errand. The novice went to the hunting
        # ground, and the change that nobody had tried counted as failed for five minutes.
        town.trip, town.last_trip, s.memory.setback = None, (s.now, trip.code), None
        return Hold("整補完成，可以轉職了")
    if job_quest.leads(s):
        town.trip, town.last_trip, s.memory.setback = None, (s.now, trip.code), None
        # Whoever rose is ready again, though not on the hunting ground: else the next trip begins at once.
        s.memory.refit_since_ms = None
        return Hold(f"整補完成，{s.memory.quest.label or '繼續轉職任務'}")
    if (out := company.meet(s)) is not None:
        return out
    if not areas.follows(s) and (out := travel.to_ground(s, s.memory.mend_note or lacking or "整補完成")) is not None:
        return out
    why_go.count_unmended(s)
    town.trip, town.last_trip, s.memory.setback = None, (s.now, trip.code), None
    town.area_since_ms = None
    return _arrive(s)


def _not_ready(s: Situation) -> tuple[str, str] | None:
    town = s.config.town_service
    if not town.enabled:
        return None
    if s.me.weapon_broken:
        return "weapon_broken", "武器還是壞的"
    if town.auto_repair and town.repair_npc and s.memory.town.armour_broken(s.frame):
        return "armour_broken", "防具還是壞的"
    if s.me.weight is not None and s.me.max_weight:
        if s.me.weight * 100 > town.resume_weight_pct * s.me.max_weight:
            share = percent(s.me.weight, s.me.max_weight)
            return "overweight", f"負重 {share}，高於出城門檻 {town.resume_weight_pct}%"
    if (missing := why_go.short_of(s)) is not None:
        return "no_supply", missing
    if (full := why_go.bag_full(s)) is not None:
        # The next trip would bring no more than this one did.
        return "bag_full", full
    return None


def _what_would_help(s: Situation) -> str:
    """Nothing is left that the program could do by itself."""
    if not goods.stranded(s):
        return ""
    if s.me.weapon_broken:
        what, wants = "武器壞了", " Zeny"
    elif combat.out_of_ammo(s):
        what, wants = "彈藥用完了", "彈藥或 Zeny"
    else:
        what, wants = f"負重 {percent(s.me.weight or 0, s.me.max_weight or 1)}，太重不能攻擊", " Zeny"
    return f"{what}，Zeny 不夠，倉庫和背包也沒有設定准許賣的東西。給角色一些{wants}，就會自己繼續"


def _can_go_on(s: Situation, code: str) -> bool:
    if not setbacks.goes_on(s) or code == "weapon_broken" or combat.out_of_ammo(s):
        # Without an arrow the town is the better place to wait.
        return False
    # Too heavy to strike a blow: there is nothing to go back for.
    return (s.me.weight or 0) * 100 < OVERWEIGHT_PCT * (s.me.max_weight or 1)


def _notes(trip: Trip, about: str = "") -> str:
    """What went wrong on the way; what concerns the thing that is short comes first, and a long list is cut. An empty
    storage is nothing the player can change: after the rest."""
    name = about.partition("剩")[0].strip()
    notes = sorted(trip.notes, key=lambda note: (not (name and name in note), note.startswith("倉庫沒有")))
    more = f"；另有 {len(notes) - NOTES_SHOWN} 項" if len(notes) > NOTES_SHOWN else ""
    return f"（{'；'.join(notes[:NOTES_SHOWN])}{more}）" if notes else ""
