"""When to leave the hunting ground: an ordered list of reasons (``REASONS``). The first whose trip may be made now has
it; one that is put off does not hide those after it."""

from __future__ import annotations

from collections.abc import Callable, Iterator
from dataclasses import dataclass

from ro_agent.behavior import combat, growth, loot, recovery, routes, setbacks, voyage
from ro_agent.behavior.job_quest import offers, progress
from ro_agent.behavior.rests import Rests
from ro_agent.behavior.situation import BOW_ZENY, Halt, Hold, Outcome, Situation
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
    next_job,
    potions,
    rest,
    state,
    storing,
    warper,
    way_out,
)
from ro_agent.behavior.town.places import parse_place, same_map
from ro_agent.config.job_quests import is_gathering
from ro_agent.rules.bag import BAG_SLOTS, BUTTERFLY_WING, FLY_WING, OVERWEIGHT_PCT
from ro_agent.rules.conditions import percent
from ro_agent.rules.first_jobs import NOVICES
from ro_agent.rules.names import map_key

POTIONS = departure.POTIONS
NO_WING = "no_wing"
# Potions that last less than this part of ``leave_map.potions_last_min`` need not do so twice.
AT_ONCE_DRY = 3 / 8
# After so long a trip for what only saves time takes no more than a tenth of it.
LONG_ENOUGH_MS = 900_000
# After a trip that did not mend it: how long until the next one for the same, at first and at most.
UNMENDED_MS, MOST_UNMENDED_MS = 300_000, 1_800_000

# For what a trip costs, on top of what it is made for.
SPARE_ZENY = 5_000


@dataclass(frozen=True, slots=True)
class Reason:
    # "no_supply", "overweight", ...: departure.can_request says whether another trip for it may be made yet.
    code: str
    # For people.
    text: str
    # Which of the supplies.
    about: str = ""
    urgent: bool = False
    # Stay there for the break.
    rest: bool = False
    # Whatever came of the last trip.
    always: bool = False
    # What else is to be remembered once the trip has begun.
    begun: Callable[[Situation], None] | None = None


@dataclass(frozen=True, slots=True)
class Here:
    on_ground: bool
    # Why a trip would bring nothing now.
    no_trade: str | None


# Something else to be done now, before the trip or in its place, ends the search as well.
_Finder = Callable[[Situation, Here], Iterator[Reason | Outcome]]


def look(s: Situation, on_ground: bool) -> Outcome:
    """Starts a trip when there is a reason for one."""
    if voyage.stuck(s) or way_out.hunts(s):
        return None
    here = Here(on_ground, no_trade(s) if s.config.town_service.enabled else "沒有開啟回城整補")
    for find in REASONS:
        for why in find(s, here):
            if not isinstance(why, Reason):
                return why
            if not why.always and not departure.can_request(s, why.code, why.about):
                continue
            departure.start(s, why.code, why.text, urgent=why.urgent, rest=why.rest)
            if why.begun is not None:
                why.begun(s)
            return None
    return None


# --- for a beginner ------------------------------------------------------------------------------


def _academy(s: Situation, _here: Here) -> Iterator[Reason]:
    # It costs nothing, and who begins has nothing: that is no reason against this one.
    if s.config.town_service.enabled and academy.due(s):
        text = "初學者到克里圖拉學院註冊，送 300 瓶藥水和一套裝備"
        yield Reason(academy.ERRAND, text, always=True, begun=_asked_at_the_academy)


def _asked_at_the_academy(s: Situation) -> None:
    s.memory.town.academy = True


def _free_wings(s: Situation, _here: Here) -> Iterator[Reason]:
    if s.config.town_service.enabled and _wings_for_nothing(s):
        text = "到依斯魯得領新手翅膀，轉職和回城都用得到"
        yield Reason(academy.ERRAND, text, always=True, begun=_only_to_the_helper)


def _only_to_the_helper(s: Situation) -> None:
    if s.memory.town.trip is not None:
        s.memory.town.trip.registers = False


def _wings_for_nothing(s: Situation) -> bool:
    """After the academy, or when the way to the guild hangs on a wing."""
    if not lessons.due(s) or not s.safe:
        return False
    return s.here in ("izlude", "izlude_in", "iz_ac01") or goods.guild_is_far(s)


# --- for the hunt --------------------------------------------------------------------------------


def _for_the_hunt(s: Situation, here: Here) -> Iterator[Reason | Outcome]:
    if not s.config.town_service.enabled:
        return
    if here.no_trade is not None:
        s.skip("回城整補", here.no_trade)
        return
    _look_at_the_weight_again(s)
    for find in FOR_THE_HUNT:
        yield from find(s, here)


def _heavy(s: Situation, _here: Here) -> Iterator[Reason]:
    weight = too_heavy(s)
    if weight is not None and (not setbacks.goes_on(s) or storing.to_store(s) or goods.to_sell(s)):
        yield Reason("overweight", weight[0], urgent=weight[1])


def too_heavy(s: Situation) -> tuple[str, bool] | None:
    if s.me.weight is None or not s.me.max_weight:
        return None
    share = percent(s.me.weight, s.me.max_weight)
    # The last thing that would bring us to the limit of ``loot`` is not picked up any more, so we never get there.
    limit = min(s.config.town_service.return_weight_pct, loot.most_pct(s) - 1)
    if s.me.weight * 100 < limit * s.me.max_weight:
        balance, passed_up = s.memory.town.balance, s.memory.town.passed_up
        rule = s.profile.settings.items.pickup
        # What we left lying would have brought as much Zeny, or as many minutes of the hunt.
        minutes = rule.go_home_for_min * balance.brought / max(1.0, balance.minutes)
        if passed_up < max(rule.go_home_for_zeny, minutes, 1):
            return None
        return f"背包快滿了（負重 {share}），已經有 {passed_up:,} Zeny 的東西撿不下", False
    return f"負重 {share}，已達回城門檻 {limit}%", s.me.weight * 100 >= OVERWEIGHT_PCT * s.me.max_weight


def _loaded_at_home(s: Situation, _here: Here) -> Iterator[Reason]:
    """A run that begins in the town of the plan with a bag nearly full: first the errands, then the way out."""
    config, me = s.config.town_service, s.me
    if s.memory.town.last_trip is not None or me.weight is None or not me.max_weight or config.save_map is None:
        return
    if not same_map(s.profile.names, me.map, config.save_map) or areas.on_ground(s):
        return
    if me.weight * 100 < config.resume_weight_pct * me.max_weight or not (storing.to_store(s) or goods.to_sell(s)):
        return
    yield Reason("overweight", f"人在城裡，負重 {percent(me.weight, me.max_weight)}，先賣掉和存好東西再出門")


def _short(s: Situation, here: Here) -> Iterator[Reason]:
    for about, text in shortages(s):
        if here.on_ground and can_wait(s, about):
            continue
        if setbacks.goes_on(s) and goods.out_of_reach(s, about) and not _earned(s, here.on_ground):
            continue
        dry = about == POTIONS and here.on_ground
        # Seen live: without a wing among four or five who all came at us that fight never ended, so the trip for more
        # wings never began, and a ranger died after two and a half minutes with 180 potions in the bag.
        cornered = about == str(FLY_WING) and here.on_ground and s.memory.quest.in_the_wild
        yield Reason("no_supply", text, about=about, urgent=cornered, begun=count_dry if dry else None)


def _earned(s: Situation, on_ground: bool) -> bool:
    """What we have to sell pays for the wing that we have no money for."""
    return brings_money(s) and (not on_ground or goods.saves_for_the_wing(s))


def short_of(s: Situation) -> str | None:
    return next((text for _, text in shortages(s)), None)


def shortages(s: Situation) -> list[tuple[str, str]]:
    """What there is too little of, and the words for it."""
    if "bag" in s.frame.unread:
        return []
    found = [
        (str(item_id), f"{label}剩 {have:,} 個，低於 {supply.min:,}")
        for item_id, label, supply in goods.supplies(s)
        if (have := goods.have(s, item_id)) < supply.min
    ]
    if (text := potions.short(s, goods.budget(s))) is not None:
        found.append((POTIONS, text))
    return found


def count_dry(s: Situation) -> None:
    """The potions are gone again soon after we came (behavior.routes)."""
    since = s.memory.town.area_since_ms
    soon = s.config.leave_map.potions_last_min * 60_000
    if since is None or s.now - since >= soon:
        return
    offers.ran_dry(s)
    # What the monsters of a quest take says nothing about the ground of the step in use.
    if not is_gathering(s.profile.name):
        s.memory.training.dry += 2 if s.now - since < soon * AT_ONCE_DRY else 1


def _no_wings(s: Situation, here: Here) -> Iterator[Reason]:
    if here.on_ground and (long_enough(s) or s.memory.quest.foe is not None) and out_of_wings(s):
        yield Reason("no_supply", "找怪的蒼蠅翅膀用完了", about=str(FLY_WING))


def out_of_wings(s: Situation) -> bool:
    """None left to look for monsters with, and the money for a good many: on foot that takes most of the time."""
    search = s.config.teleport_search
    if not search.enabled or not search.use_wings or s.config.party_follow.enabled:
        return False
    if s.memory.quest.foe is not None:
        # There is one on the whole map, and all the others are at us on the way. Without the money for more it is
        # earned first (potions.missing_for_the_foe). Seen live: a rogue looked for one on foot for four and a half
        # minutes, for 57 potions.
        return goods.have(s, FLY_WING) <= s.wings_kept and not s.foe_is_here
    price = next((wares[FLY_WING] for wares in s.config.town_service.goods.values() if FLY_WING in wares), None)
    if price is None or not s.memory.town.pace.of([FLY_WING]):
        return False
    return (
        goods.have(s, FLY_WING) <= search.keep_wings
        and goods.for_wings(s, goods.budget(s)) // price >= search.trip_from
    )


def long_enough(s: Situation) -> bool:
    since = s.memory.town.area_since_ms
    return since is not None and s.now - since >= LONG_ENOUGH_MS


def _no_way_home(s: Situation, here: Here) -> Iterator[Reason]:
    """Past the shops to where only a wing brings us back in good time. Seen live: a wanderer went from the Eden Group
    straight to the haunted cave of Payon, half a minute later its bag was full, and home was four minutes on foot."""
    place = areas.ground(s)
    if here.on_ground or place is None or s.here not in warper.NEAR or map_key(place.map) in warper.NEAR:
        return
    if goods.lacks_the_wing(s) and goods.budget(s) >= goods.wing_price(s):
        yield Reason(NO_WING, "沒有回城的蝴蝶翅膀，先補再去練功")


def _full(s: Situation, here: Here) -> Iterator[Reason]:
    if text := bag_full(s) or (completes_the_price(s) if here.on_ground else None):
        yield Reason("bag_full", text)


def completes_the_price(s: Situation) -> str | None:
    """The loot brings the last of the money for the next job, or for the gear of its trial. Seen live: 70,000 of
    1,288,000 Zeny were missing, and the hunt went on for ten minutes more, until the bag was full. And a lord knight
    who needed 85,000 for the way to the rune knights hunted otters with gems for 120,000 in the bag."""
    if s.broke:
        what = "弓" if s.no_bow else "彈藥" if s.nothing_to_throw else "藥水"
        price = max(0, BOW_ZENY - (s.me.zeny or 0)) if s.no_bow else s.for_ammo
        return f"賣掉身上的東西就買得起{what}" if goods.loot_zeny(s) >= price + SPARE_ZENY else None
    if s.me.job_id not in NOVICES and goods.no_wing_home(s) and goods.worth(s) >= goods.wing_price(s) + s.for_potions:
        # Without it only the grounds near the town will do. Seen live: a rebellion of Base 110 with 27 Zeny beat hunter
        # flies of level 42 for twelve minutes, and would have gone on until the bag was full.
        return "賣掉身上的東西就買得起蝴蝶翅膀"
    if not progress.saving(s) or not (short := progress.to_earn(s)) or goods.loot_zeny(s) < short + SPARE_ZENY:
        return None
    return f"賣掉身上的東西就湊齊轉職要的錢，還差 {short:,} Zeny"


def bag_full(s: Situation) -> str | None:
    if "bag" in s.frame.unread or s.config.loot.mode == "none":
        return None
    # At this number the loot is left lying (behavior.loot).
    free, wanted = BAG_SLOTS - len(s.frame.bag), s.config.loot.min_free_slots
    return f"背包只剩 {free} 格，要保留 {wanted} 格" if free <= wanted else None


def _broken(s: Situation, here: Here) -> Iterator[Reason]:
    if state.damaged(s.frame) and (not here.on_ground or s.memory.town.armour_broken(s.frame)):
        # Kept apart: no money for the armour is no reason to go on without the weapon.
        yield Reason("weapon_broken" if s.me.weapon_broken else "armour_broken", "有裝備損壞")


def _risen(s: Situation, here: Here) -> Iterator[Reason]:
    if s.memory.refit_since_ms is not None and not here.on_ground:
        yield Reason("refit", "復活後重新整備", always=True, begun=_see_where_it_is_saved)


def _see_where_it_is_saved(s: Situation) -> None:
    home = s.config.town_service.save_map
    if home is not None and not same_map(s.profile.names, s.me.map, home):
        s.memory.town.saved_elsewhere = True


def _break(s: Situation, _here: Here) -> Iterator[Reason]:
    if (now := rest.current(s.profile, s.frame.local_minute)) is not None and _a_place(s):
        text = f"休息時段，到 {s.config.break_schedule[now].end} 為止"
        yield Reason("break", text, rest=True, always=True)


def _a_place(s: Situation) -> bool:
    town = s.config.town_service
    return any(parse_place(text) for text in (town.storage_npc, town.shop_npc, town.repair_npc))


# --- for something else --------------------------------------------------------------------------


def _quest(s: Situation, _here: Here) -> Iterator[Reason | Outcome]:
    if not (ready := goals.to_hand_in(s)):
        return
    _, goal, quest = ready[0]
    text = f"任務「{quest.title or goal.quest}」已完成"
    if (last := goals.last_blow(s, text)) is not None:
        yield last
    if parse_place(goal.npc) is None:
        yield errands.for_the_player(s, goal, quest)
    yield Reason("quest", text, always=True)


def _new_job(s: Situation, _here: Here) -> Iterator[Reason | Outcome]:
    if (at := jobs.due(s)) is None:
        return
    entry = s.config.job_change[at]
    text = f"Job {s.me.job_level}，可以轉職成{entry.to}"
    if not s.safe:
        yield Hold(f"{text}，先打完這一場")
    if (last := goals.last_blow(s, text)) is not None:
        yield last
    # The last of the basic skill comes with the last level; the steps after this one spend it.
    wrong = jobs.not_ready(s, entry.to)
    if (points := growth.last_points(s, needed=wrong is not None)) is not None:
        yield points
    if wrong is not None:
        yield _another_time(s, "job", wrong) if s.config.safety.keep_going else wrong
    yield Reason("job", text, always=True)


def _another_time(s: Situation, code: str, halt: Halt) -> Hold:
    """The hunt goes on, and each time it takes longer until the next try."""
    town = s.memory.town
    town.unmended.put_off(code, until_ms=s.now + _wait(town.unmended.once_more(code)))
    return Hold(f"{halt.reason}；先繼續練功，晚一點再試")


def _better_ground(s: Situation, here: Here) -> Iterator[Reason | Outcome]:
    if not (here.on_ground or areas.follows(s)) or loot.left(s) or (better := routes.outgrown(s)) is None:
        return
    if here.no_trade is not None:
        # No trip would bring anything: then between two fights is the best there is.
        yield routes.next_ground(s, trip=None)
    yield Reason(*better, always=better[0] == "party")


def _to_the_party(s: Situation, here: Here) -> Iterator[Reason]:
    """On the way out, to where we go no more. Seen live: a bishop bitten without a break in the cave before the gate
    of their own ground, for minutes, while the party stood in town and waited for them."""
    if here.on_ground or here.no_trade is not None or s.memory.company.part is None:
        return
    if (other := routes.other_part(s)) is not None:
        yield Reason(*other, always=True)


def _other_profile(s: Situation, _here: Here) -> Iterator[Reason]:
    waits = s.memory.town.unmended.why_not("job", s.now)
    if (at := next_job.other_profile(s)) is not None and s.safe and not waits:
        entry = s.config.job_change[at]
        yield Reason("job", f"已經是{entry.to}，改用方案「{entry.then}」", always=True)


# --- in this order -------------------------------------------------------------------------------

FOR_THE_HUNT: tuple[_Finder, ...] = (
    _heavy,
    _loaded_at_home,
    _short,
    _no_wings,
    _no_way_home,
    _full,
    _broken,
    _risen,
    _break,
)
REASONS: tuple[_Finder, ...] = (
    _academy,
    _free_wings,
    _for_the_hunt,
    _quest,
    _new_job,
    _better_ground,
    _to_the_party,
    _other_profile,
)


# --- whether it would help -----------------------------------------------------------------------


def no_trade(s: Situation) -> str | None:
    """Going to town would bring nothing now."""
    town = s.memory.town
    why = ledger.unsettled(s) if s.config.safety.keep_going else None
    if why is None and town.unsettled:
        # Settled at last: what waited for it is due at once.
        town.unmended, town.last_trip = Rests(), None
    town.unsettled = why is not None
    if why is None and goods.penniless(s) and not goods.to_sell(s):
        return "身上沒有錢，也沒有東西可以賣"
    return why


def _look_at_the_weight_again(s: Situation) -> None:
    """What could not be put down stays, but what was picked up since is worth a trip once it is enough."""
    town, more = s.memory.town, s.config.town_service.room_for_loot_pct * (s.me.max_weight or 0) // 100
    if town.heavy_left is not None and (s.me.weight or 0) >= town.heavy_left + more:
        town.unmended.clear("overweight")
        town.heavy_left = None


def count_unmended(s: Situation) -> None:
    """What still calls for a trip after this one would call for the next at once."""
    town = s.memory.town
    # The trip to the academy has no word with a guild, and sees no shop. Seen live: six novices of Job 10 came from
    # there and hunted for five minutes more, as if the guild had sent them away; and one that got no wings there for
    # ten, with the price of one in the bag.
    tried = town.trip is None or town.trip.code != academy.ERRAND
    wrong = [departure.unmended_key("no_supply", about) for about, _ in shortages(s)] if tried else []
    # Between the two limits as well: the next thing we pick up would bring us home again.
    heavy = s.me.weight is not None and s.me.weight * 100 > s.config.town_service.resume_weight_pct * (
        s.me.max_weight or s.me.weight * 100
    )
    town.heavy_left = s.me.weight if heavy else None
    wrong += ["overweight"] if heavy else []
    wrong += ["bag_full"] if bag_full(s) is not None else []
    wrong += ["armour_broken"] if state.damaged(s.frame) and not s.me.weapon_broken else []
    wrong += ["no_supply"] if combat.useless_ammo(s) else []
    wrong += [NO_WING] if tried and goods.lacks_the_wing(s) else []
    wrong += ["job"] if tried and (next_job.ripe(s) is not None or next_job.other_profile(s) is not None) else []
    wrong += [better[0]] if (better := routes.outgrown(s)) is not None else []
    trip = town.trip
    got_some = trip is not None and any(potions.is_ours(s, item_id) for item_id in trip.bought)
    if recovery.nothing_to_drink(s) and not (got_some and potions.worth_a_trip(s, goods.budget(s))):
        # Whatever the reason was, another trip would bring none either: rather sit down.
        wrong.append(departure.unmended_key("no_supply", POTIONS if s.profile.settings.items.potions.enabled else ""))
    town.unmended.of = {code: town.unmended.about(code) for code in wrong}
    for code in town.unmended.of:
        town.unmended.put_off(code, until_ms=s.now + _wait(town.unmended.once_more(code)))


def _wait(times: int) -> int:
    """The first time, the second, and so on."""
    return min(MOST_UNMENDED_MS, UNMENDED_MS * 2 ** min(times - 1, 8))


def can_wait(s: Situation, about: str) -> bool:
    """One kind that ran out in the field is no reason to go: without a wing the way home for one is on foot, and with
    other arrows the hunt goes on. It is bought when there is something else to do in town."""
    if about == str(BUTTERFLY_WING):
        # But the way to the guild of the first job hangs on it.
        return goods.lacks_the_wing(s) and not goods.guild_is_far(s)
    shot = goods.ammo(s)
    if s.nothing_to_throw and about.isdecimal() and int(about) in shot:
        return True
    least = next(
        (supply.min for item_id, _, supply in goods.written(s) if str(item_id) == about and item_id in shot), None
    )
    if least is None or sum(goods.have(s, item_id) for item_id in shot) < least:
        return False
    if goods.loaded_with(s, int(about)) >= least:
        return True
    # Seen live: a kagerou whose kunai were gone after five minutes hunted on for eight with shuriken, at a ninth of the
    # damage, and carried loot for 500 kunai. But for a handful of them the way does not pay.
    return not goods.pays_for(s, int(about), least)


def brings_money(s: Situation) -> bool:
    """Enough to sell to look at a shop before a long way; for the first job as much as the wing costs."""
    if goods.saves_for_the_wing(s):
        # Kept, since what is for sale depends in its turn on whether we still wait for the wing.
        s.memory.town.wing_near = goods.worth(s) * 2 >= goods.wing_price(s)
        return goods.pays_for_the_wing(s)
    return len(goods.to_sell(s)) >= s.config.town_service.things_worth_a_trip
