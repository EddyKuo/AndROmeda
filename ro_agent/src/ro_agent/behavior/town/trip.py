"""The entry points of the planner: when to leave the hunting ground, the round in town, and the way back."""

from __future__ import annotations

from ro_agent.behavior import combat, company, growth, loot, mend, recovery, routes, setbacks, voyage
from ro_agent.behavior.job_quest import offers
from ro_agent.behavior.job_quest import run as job_quest
from ro_agent.behavior.memory import Memory, Mend
from ro_agent.behavior.monsters import map_key
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import (
    academy,
    areas,
    departure,
    errands,
    goals,
    goods,
    jobs,
    ledger,
    lessons,
    potions,
    rest,
    state,
    travel,
    way_out,
)
from ro_agent.behavior.town.places import parse_place, same_map
from ro_agent.behavior.town.state import Trip
from ro_agent.config.models import JobChange
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, Intent
from ro_agent.rules.conditions import percent
from ro_agent.rules.first_jobs import NOVICES
from ro_agent.rules.names import id_of

# A trip pays once what we left lying would have brought as much Zeny, or as many minutes of the hunt.
WORTH_A_TRIP, TRIP_MIN = 3_000, 5
# At this share of the weight limit the character can neither attack nor cast (263 §11).
OVERWEIGHT_PCT = 90
# In a message about a trip that did not work out.
NOTES_SHOWN = 3
# An errand that ends like this is begun once more and then left out: the others can still be done.
_LEFT_OUT = setbacks.PASSING | {"bad_place", "wrong_storage", "unsettled"}
# The same for a run that never ends (safety.keep_going): what only the player can mend does not keep us in town.
_LEFT_OUT_TOO = frozenset({"unknown_dialog", "job_unchanged", "job_not_ready", "profile_not_loaded", "unknown_result"})
# After a trip that did not mend it: how long until the next one for the same, at first and at most.
POTIONS = departure.POTIONS
# Potions that last less than this part of ``leave_map.potions_last_min`` need not do so twice.
AT_ONCE_DRY = 3 / 8
# After so long a trip for what only saves time takes no more than a tenth of it.
LONG_ENOUGH_MS = 900_000
# So long at most for drinking in town, and so often what was drunk is bought again.
DRINK_MS, REFILLS = 60_000, 2
UNMENDED_MS, MOST_UNMENDED_MS = 300_000, 1_800_000
# In Trip.done once we have been to a safe place.
_IN_TOWN = "town"


def expects(code: str, context: PlanContext, memory: Memory) -> bool:
    """For planner.EXPECTATIONS: a change of map that belongs to a trip."""
    return state.expects(code, context, memory.town)


_STEPS = {
    "academy": "到學院註冊",
    "lessons": "領新手翅膀",
    "repair": "修理裝備",
    "glass": "買放大鏡",
    "identify": "鑑定裝備",
    "arrows": "用材料做箭",
    "save": "在卡普拉存檔",
    "storage": "存取倉庫",
    "fetch": "取出沒鑑定的裝備",
    "shop": "買賣補給",
    "wear": "穿回裝備",
    "pushcart": "租手推車",
    "unload": "拿手推車裡的東西去賣",
    "fill": "把藥水放進手推車",
    "gear": "買裝備",
    "job": "轉職",
    "back": "準備出發",
}


def progress(memory: Memory) -> str | None:
    """For people: why we are on a trip, and which part of it this is."""
    town = memory.town
    trip = town.trip
    if trip is None:
        return None
    if town.resting:
        # The reason of a break is the break itself.
        return trip.reason if trip.rest else f"{trip.reason}｜休息中"
    if trip.leaving:
        part = "準備離開"
    elif trip.now is not None and trip.now.startswith("quest:"):
        part = "回報任務"
    else:
        part = _STEPS.get((trip.now or "").partition(":")[0], "回城")
    return f"{trip.reason}｜{part}"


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
        why = _why_go(s, on_ground)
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
            return Hold("詠唱中" if s.me.casting else "無法確認是否在詠唱")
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
    if not same_map(names, s.me.map, town.save_map) or _no_trade(s) is not None or goods.budget(s) <= 0:
        return False
    if s.profile.settings.items.potions.enabled:
        return goods.reckon(s) != potions.bag(s)
    heals = {id_of(names, "item", rule.item) for rule in s.config.recovery_items if rule.hp_below is not None}
    return any(item_id in heals for item_id, _, _, _ in goods.to_buy(s))


def _drink(s: Situation) -> Outcome:
    """Potions and flying off go on along the way, but not in the middle of a talk or a trade."""
    frame = s.frame
    if any(w is not None and w.open for w in (frame.dialog, frame.shop, frame.storage)):
        return None
    if s.waiting(ActionKind.USE_ITEM, *state.TALKING):
        return None
    return recovery.on_the_road(s)


# --- when to go ----------------------------------------------------------------------------------


def _why_go(s: Situation, on_ground: bool) -> Outcome:
    """Starts a trip when there is a reason for one."""
    if voyage.stuck(s) or way_out.hunts(s):
        return None
    nothing_there = _no_trade(s) if s.config.town_service.enabled else "沒有開啟回城整補"
    if s.config.town_service.enabled and academy.due(s):
        # It costs nothing, and who begins has nothing: that is no reason against this one.
        s.memory.town.academy = True
        departure.start(s, academy.ERRAND, "初學者到克里圖拉學院註冊，送 300 瓶藥水和一套裝備")
        return None
    if s.config.town_service.enabled and _wings_for_nothing(s):
        departure.start(s, academy.ERRAND, "到依斯魯得領新手翅膀，轉職和回城都用得到")
        if (begun := s.memory.town.trip) is not None:
            begun.registers = False
        return None
    if s.config.town_service.enabled and nothing_there is not None:
        s.skip("回城整補", nothing_there)
    elif s.config.town_service.enabled:
        _look_at_the_weight_again(s)
        if (weight := _too_heavy(s)) is not None and (not setbacks.goes_on(s) or goods.to_store(s) or goods.to_sell(s)):
            departure.request(s, "overweight", weight[0], urgent=weight[1])
        elif (loaded := _loaded_at_home(s)) is not None:
            departure.start(s, "overweight", loaded)
        elif lacking := [
            (about, text)
            for about, text in shortages(s)
            if departure.can_request(s, "no_supply", about)
            and not (on_ground and goods.can_wait(s, about))
            and not (setbacks.goes_on(s) and goods.out_of_reach(s, about) and not _earned(s, on_ground))
        ]:
            about, missing = lacking[0]
            if about == POTIONS and on_ground:
                _count_dry(s)
            departure.request(s, "no_supply", missing, about=about)
        elif on_ground and (_long_enough(s) or s.memory.quest.foe is not None) and goods.out_of_wings(s):
            departure.request(s, "no_supply", "找怪的蒼蠅翅膀用完了", about=str(goods.FLY_WING))
        elif (full := _bag_full(s)) is not None:
            departure.request(s, "bag_full", full)
        elif on_ground and (enough := goods.completes_the_price(s)) is not None:
            departure.request(s, "bag_full", enough)
        elif state.damaged(s.frame) and (not on_ground or s.memory.town.armour_broken(s.frame)):
            # Kept apart: no money for the armour is no reason to go on without the weapon.
            departure.request(s, "weapon_broken" if s.me.weapon_broken else "armour_broken", "有裝備損壞")
        elif s.memory.refit_since_ms is not None and not on_ground:
            home = s.config.town_service.save_map
            if home is not None and not same_map(s.profile.names, s.me.map, home):
                s.memory.town.saved_elsewhere = True
            departure.start(s, "refit", "復活後重新整備")
        elif (now := rest.current(s.profile, s.frame.local_minute)) is not None and _a_place(s):
            departure.start(s, "break", f"休息時段，到 {s.config.break_schedule[now].end} 為止", rest=True)
    if s.memory.town.trip is None and (ready := goals.to_hand_in(s)):
        _, goal, quest = ready[0]
        if (last := goals.last_blow(s, f"任務「{quest.title or goal.quest}」已完成")) is not None:
            return last
        if parse_place(goal.npc) is None:
            return errands.for_the_player(s, goal, quest)
        departure.start(s, "quest", f"任務「{quest.title or goal.quest}」已完成")
    if s.memory.town.trip is None and (at := jobs.due(s)) is not None:
        return _to_change_job(s, s.config.job_change[at])
    if (
        s.memory.town.trip is None
        and (on_ground or areas.follows(s))
        and not loot.left(s)
        and (better := routes.outgrown(s)) is not None
    ):
        if nothing_there is not None:
            # No trip would bring anything: then between two fights is the best there is.
            return routes.next_ground(s, trip=None)
        if better[0] == "party":
            departure.start(s, *better)
        else:
            departure.request(s, *better)
    if (
        s.memory.town.trip is None
        and not on_ground
        and nothing_there is None
        and s.memory.company.part is not None
        and (other := routes.other_part(s)) is not None
    ):
        # On the way out, to where we go no more. Seen live: a bishop bitten without a break in the cave before the gate
        # of their own ground, for minutes, while the party stood in town and waited for them.
        departure.start(s, *other)
    waits = s.now < s.memory.town.unmended.get("job", (0, 0))[1]
    if s.memory.town.trip is None and (at := jobs.other_profile(s)) is not None and s.safe and not waits:
        entry = s.config.job_change[at]
        departure.start(s, "job", f"已經是{entry.to}，改用方案「{entry.then}」")
    return None


def _wings_for_nothing(s: Situation) -> bool:
    """After the academy, or when the way to the guild hangs on a wing."""
    if not lessons.due(s) or not s.safe:
        return False
    return (s.me.map or "").casefold() in ("izlude", "izlude_in", "iz_ac01") or goods.guild_is_far(s)


def _long_enough(s: Situation) -> bool:
    since = s.memory.town.area_since_ms
    return since is not None and s.now - since >= LONG_ENOUGH_MS


def _earned(s: Situation, on_ground: bool) -> bool:
    """What we have to sell pays for the wing that we have no money for."""
    return goods.brings_money(s) and (not on_ground or goods.saves_for_the_wing(s))


def _no_trade(s: Situation) -> str | None:
    """Going to town would bring nothing now."""
    town = s.memory.town
    why = ledger.unsettled(s) if s.config.safety.keep_going else None
    if why is None and town.unsettled:
        # Settled at last: what waited for it is due at once.
        town.unmended, town.last_trip = {}, None
    town.unsettled = why is not None
    if why is None and goods.penniless(s) and not goods.to_sell(s):
        return "身上沒有錢，也沒有東西可以賣"
    return why


def _to_change_job(s: Situation, entry: JobChange) -> Outcome:
    text = f"Job {s.me.job_level}，可以轉職成{entry.to}"
    if not s.safe:
        return Hold(f"{text}，先打完這一場")
    if (last := goals.last_blow(s, text)) is not None:
        return last
    # The last of the basic skill comes with the last level; the steps after this one spend it.
    wrong = jobs.not_ready(s, entry.to)
    if (points := growth.last_points(s, needed=wrong is not None)) is not None:
        return points
    if wrong is not None and s.config.safety.keep_going:
        return _another_time(s, "job", wrong)
    if wrong is not None:
        return wrong
    departure.start(s, "job", text)
    return None


def _another_time(s: Situation, code: str, halt: Halt) -> Hold:
    """The hunt goes on, and each time it takes longer until the next try."""
    town = s.memory.town
    times = town.unmended.get(code, (0, 0))[0]
    town.unmended[code] = times + 1, s.now + _wait(times)
    return Hold(f"{halt.reason}；先繼續練功，晚一點再試")


def _wait(times: int) -> int:
    return min(MOST_UNMENDED_MS, UNMENDED_MS * 2 ** min(times, 8))


def _too_heavy(s: Situation) -> tuple[str, bool] | None:
    if s.me.weight is None or not s.me.max_weight:
        return None
    share = percent(s.me.weight, s.me.max_weight)
    # The last thing that would bring us to the limit of ``loot`` is not picked up any more, so we never get there.
    limit = min(s.config.town_service.return_weight_pct, loot.most_pct(s) - 1)
    if s.me.weight * 100 < limit * s.me.max_weight:
        balance, passed_up = s.memory.town.balance, s.memory.town.passed_up
        if passed_up < max(WORTH_A_TRIP, TRIP_MIN * balance.brought / max(1.0, balance.minutes)):
            return None
        return f"背包快滿了（負重 {share}），已經有 {passed_up:,} Zeny 的東西撿不下", False
    return f"負重 {share}，已達回城門檻 {limit}%", s.me.weight * 100 >= OVERWEIGHT_PCT * s.me.max_weight


def _loaded_at_home(s: Situation) -> str | None:
    """A run that begins in the town of the plan with a bag nearly full: first the errands, then the way out."""
    config, me = s.config.town_service, s.me
    if s.memory.town.last_trip is not None or me.weight is None or not me.max_weight or config.save_map is None:
        return None
    if not same_map(s.profile.names, me.map, config.save_map) or areas.on_ground(s):
        return None
    if me.weight * 100 < config.resume_weight_pct * me.max_weight or not (goods.to_store(s) or goods.to_sell(s)):
        return None
    return f"人在城裡，負重 {percent(me.weight, me.max_weight)}，先賣掉和存好東西再出門"


def short_of(s: Situation) -> str | None:
    return next((text for _, text in shortages(s)), None)


def shortages(s: Situation) -> list[tuple[str, str]]:
    """What there is too little of, and the words for it."""
    if "bag" in s.frame.unread:
        return []
    found = [
        (str(item_id), f"{label}剩 {have} 個，低於 {supply.min}")
        for item_id, label, supply in goods.supplies(s)
        if (have := goods.have(s, item_id)) < supply.min
    ]
    if (text := potions.short(s, goods.budget(s))) is not None:
        found.append((POTIONS, text))
    return found


def _count_dry(s: Situation) -> None:
    """The potions are gone again soon after we came (behavior.routes)."""
    since = s.memory.town.area_since_ms
    soon = s.config.leave_map.potions_last_min * 60_000
    if since is not None and s.now - since < soon:
        offers.ran_dry(s)
        s.memory.training.dry += 2 if s.now - since < soon * AT_ONCE_DRY else 1


def _bag_full(s: Situation) -> str | None:
    if "bag" in s.frame.unread or s.config.loot.mode == "none":
        return None
    # At this number the loot is left lying (behavior.loot).
    free, wanted = loot.BAG_SLOTS - len(s.frame.bag), s.config.loot.min_free_slots
    return f"背包只剩 {free} 格，要保留 {wanted} 格" if free <= wanted else None


def _a_place(s: Situation) -> bool:
    town = s.config.town_service
    return any(parse_place(text) for text in (town.storage_npc, town.shop_npc, town.repair_npc))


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
    trip.now = None
    if (closing := travel.close_windows(s)) is not None:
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
        trip.potions = None
        trip.bought.clear()
        trip.done = {name for name in trip.done if not name.startswith("shop")}
        return Hold("藥水在城裡喝掉了，出發前再補")
    trip.done.add("back")
    return None


def _left_out(s: Situation, trip: Trip, name: str, halt: Halt) -> Outcome:
    """None: this errand came to nothing twice, on to the next one."""
    if (out := way_out.instead(s, halt)) is not None:
        return out
    known = halt.code in _LEFT_OUT or (s.config.safety.keep_going and halt.code in _LEFT_OUT_TOO)
    if not known or not setbacks.goes_on(s) or name.startswith("quest:"):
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
        # The hunt goes on, and the change is tried again later (_count_unmended).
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
        return Hold(f"整補完成，{s.memory.quest.label or '繼續轉職任務'}")
    if (out := company.meet(s)) is not None:
        return out
    if not areas.follows(s) and (out := travel.to_ground(s, s.memory.mend_note or lacking or "整補完成")) is not None:
        return out
    _count_unmended(s)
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
    if (missing := short_of(s)) is not None:
        return "no_supply", missing
    if (full := _bag_full(s)) is not None:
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


def _count_unmended(s: Situation) -> None:
    """What still calls for a trip after this one would call for the next at once."""
    town = s.memory.town
    wrong = [departure.unmended_key("no_supply", about) for about, _ in shortages(s)]
    # Between the two limits as well: the next thing we pick up would bring us home again.
    heavy = s.me.weight is not None and s.me.weight * 100 > s.config.town_service.resume_weight_pct * (
        s.me.max_weight or s.me.weight * 100
    )
    town.heavy_left = s.me.weight if heavy else None
    wrong += ["overweight"] if heavy else []
    wrong += ["bag_full"] if _bag_full(s) is not None else []
    wrong += ["armour_broken"] if state.damaged(s.frame) and not s.me.weapon_broken else []
    wrong += ["no_supply"] if combat.useless_ammo(s) else []
    # The trip to the academy has no word with a guild. Seen live: six novices of Job 10 came from there and hunted for
    # five minutes more, as if the guild had sent them away.
    tried = town.trip is None or town.trip.code != academy.ERRAND
    wrong += ["job"] if tried and (jobs.ripe(s) is not None or jobs.other_profile(s) is not None) else []
    wrong += [better[0]] if (better := routes.outgrown(s)) is not None else []
    trip = town.trip
    got_some = trip is not None and any(potions.is_ours(s, item_id) for item_id in trip.bought)
    if recovery.nothing_to_drink(s) and not (got_some and potions.worth_a_trip(s, goods.budget(s))):
        # Whatever the reason was, another trip would bring none either: rather sit down.
        wrong.append(departure.unmended_key("no_supply", POTIONS if s.profile.settings.items.potions.enabled else ""))
    before, town.unmended = town.unmended, {}
    for code in dict.fromkeys(wrong):
        times = before.get(code, (0, 0))[0]
        town.unmended[code] = times + 1, s.now + _wait(times)


def _look_at_the_weight_again(s: Situation) -> None:
    """What could not be put down stays, but what was picked up since is worth a trip once it is enough."""
    town, more = s.memory.town, s.config.town_service.room_for_loot_pct * (s.me.max_weight or 0) // 100
    if town.heavy_left is not None and (s.me.weight or 0) >= town.heavy_left + more:
        town.unmended.pop("overweight", None)
        town.heavy_left = None


def _notes(trip: Trip, about: str = "") -> str:
    """What went wrong on the way; what concerns the thing that is short comes first, and a long list is cut. An empty
    storage is nothing the player can change: after the rest."""
    name = about.partition("剩")[0].strip()
    notes = sorted(trip.notes, key=lambda note: (not (name and name in note), note.startswith("倉庫沒有")))
    more = f"；另有 {len(notes) - NOTES_SHOWN} 項" if len(notes) > NOTES_SHOWN else ""
    return f"（{'；'.join(notes[:NOTES_SHOWN])}{more}）" if notes else ""
