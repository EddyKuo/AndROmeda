"""Where to hunt next (265 §5.12): the outer of two loops.

The inner one is a trip and the hunt (behavior.town.trip): buy, go, fight, pick up, come home, put away, sell, again. It
is complete with one map and knows nothing of what is here. This one only names the next map, and is asked at one point:
when all errands of a trip are done, before it sets out again (``next_ground``). In the field it can do no more than
wish for a trip (``outgrown``). To change the settings in the middle of a hunt has left characters where no way leads
home.
"""

from __future__ import annotations

from ro_agent.behavior import company, setbacks
from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.memory import TOO_OFTEN_DRY
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import areas, goods, jobs, state
from ro_agent.behavior.town.pace import Pace
from ro_agent.behavior.town.places import parse_place, same_map
from ro_agent.config.job_quests import is_gathering
from ro_agent.config.routes import APART, EASY, LEAD, MONEY, PARTS, STRANDED, Stage, fitting
from ro_agent.rules import far_star, levels
from ro_agent.rules.one_way_table import LONG_WALK, ONE_WAY

# Up to this level the ground of the novices still pays.
YOUNG = 40
# Sooner than that when so much is lost, and the rest would be gone within so many minutes more. Seen live: after two
# minutes a knight went home for potions for 45 minutes like these: 47,310 of its 50,000 Zeny.
EARLY_MIN, EARLY_ZENY, EARLY_LASTS_MIN = 1.5, 3_000, 20
# Below this level the safer ground for money comes first. Measured at 82 with what the shops sell: a knight and an
# assassin lost 22,000 and 30,000 Zeny an hour to the otters, and won 29,000 and 25,000 in the cave of Payon.
GEARED = 100
# After so long on a ground for money it must have brought some.
MONEY_MIN = 15.0
HOUR_MS = 3_600_000
# No way was found to the ground so often in a row, over two minutes in all.
TRIES = 4
# Trips for the sake of the hunt. The others have an end of their own.
SUPPLIES = ("route", "overweight", "bag_full", "no_supply", "weapon_broken", "armour_broken")
# So long nobody asks again for settings that could not be had.
REFUSED_MS = 1_800_000


def step(s: Situation) -> Outcome:
    """In every frame: see how it goes. It speaks up only when there is no ground at all yet, or no way home from it."""
    plan, town = s.profile.training, s.memory.town
    if plan is None:
        return None
    if s.me.job_id is None or s.me.base_level is None:
        return Hold("職業或等級未知，還不能選練功地圖")
    if plan.current is None:
        # A novice with Job 10 changes the job first, by the settings that every step has.
        return None if town.job is not None or town.trip is not None or jobs.due(s) is not None else _change(s)
    if _part(s) in (None, LEAD):
        # Who follows does not choose the map, so it is not for them to find it too hard.
        _count_setbacks(s, plan.current, _level(s))
    wing = state.wings_home(s.frame.bag) > 0
    if town.stranded and wing and not far_star.is_there(s.me.map):
        town.stranded = False
    if town.stranded and not plan.current.endswith(STRANDED) and not is_gathering(s.profile.name):
        # No way that is free, no wing, no fare: waiting mends none of it. The trip goes on, to the town near here.
        town.job = None
        if town.trip is not None:
            town.trip.done, town.trip.now, town.trip.decided = set(), None, False
        return _change(s)
    if town.trip is None and town.job is None and not areas.on_ground(s) and _cannot_fight(s):
        # Just begun: only the settings of a step tell how this job fights, so only now is it known that it cannot.
        return _change(s)
    return None


def on_arrival(s: Situation, trip: state.Trip) -> Outcome:
    """In town, before anything is stored or bought: the settings of the next map say what of. Seen live: a hunter put
    50 wings and 721 fire arrows away for the old one, and bought 26 and 652 of them again for the new one, for 9,760
    Zeny. What it had from the old one was not sold at all."""
    plan, town = s.profile.training, s.config.town_service
    first = parse_place(town.storage_npc or "") or parse_place(town.shop_npc or "")
    home = town.save_map or (first.map if first else None)
    if trip.asked or plan is None or plan.current is None or trip.code not in SUPPLIES or trip.final is not None:
        return None
    if (
        _part(s) is not None
        or is_gathering(s.profile.name)
        or s.me.job_id is None
        or s.me.base_level is None
        or home is None
    ):
        return None
    if s.memory.training.wanted is None:
        if s.memory.town.talk is not None or not same_map(s.profile.names, s.me.map, home) or areas.on_ground(s):
            return None
    if (out := _change(s)) is not None:
        # What is bought now is for that map: it does not count that there is less money afterwards.
        trip.decided, trip.decided_as = True, s.me.job_id
        names, own = s.profile.names, s.profile.settings.items.sell_whitelist
        trip.sells |= {id_ for ref in own for id_ in names.ids("item", ref)}
        return out
    trip.asked = True
    return None


def next_ground(s: Situation, *, trip: state.Trip | None) -> Outcome:
    """The one point where the map changes. None: it stays, or the new settings are in use already."""
    if s.profile.training is None or is_gathering(s.profile.name) or s.me.job_id is None or s.me.base_level is None:
        return None
    if s.memory.training.wanted is None and trip is not None:
        # Seen live: a novice chose its ground, became a merchant on the same trip, went there at Job 1 and died.
        settled = trip.decided and trip.decided_as == s.me.job_id
        if settled and not (_cut_off(s) or _cannot_fight(s) or _is_beyond_us(s)):
            return None
        trip.decided, trip.decided_as = True, s.me.job_id
        if _part(s) == LEAD:
            # For the whole of this hunt, whoever comes or goes meanwhile.
            s.memory.company.level = company.weakest(s)
        if trip.lost and areas.on_ground(s):
            # There is no way to the town, so there may be none to another map either. Here we can hunt.
            return None
    return _change(s)


def _cut_off(s: Situation) -> bool:
    """The wing is used up that was there when the ground was chosen, and from that ground there is no other way home.
    Seen live: a mage flew home from its guild with the only one, went to Ayothaya and could not leave."""
    place, here = areas.ground(s), (s.me.map or "").casefold()
    return place is not None and _is_far(place.map) and not _is_far(here) and goods.no_wing_home(s)


def _is_far(name: str) -> bool:
    """Not to be walked home from. Seen live: with 3 Zeny and no wing an archer went to hunt near Juno."""
    return name.casefold() in ONE_WAY or name.casefold() in LONG_WALK


def _cannot_fight(s: Situation) -> bool:
    """Only the settings chosen on this trip tell that the job fights with spells, and there is none yet. Seen live: the
    ground was chosen by the novice's settings, and a mage of Base 56 and Job 1 beat beetles with its rod and died. The
    same for a ninja without a shuriken, and for who has no potion, and no money for either."""
    end = (EASY,) if s.no_spell_yet else MONEY if s.broke else ()
    if not end or s.profile.training is None or (s.profile.training.current or "").endswith(end):
        return False
    return (best := _best(s)) is not None and best.name.endswith(end)


def _is_beyond_us(s: Situation) -> bool:
    """The same for a second job without its blow (Situation.strength). Seen live: the rogue of Job 1 was sent to where
    Base 85 belongs, for before the first choice there was no plan to compare its skills with."""
    if s.profile.training is None or s.strength >= (s.me.base_level or 0) or _part(s) is not None:
        return False
    return (best := _best(s)) is not None and best.name != s.profile.training.current


def outgrown(s: Situation) -> tuple[str, str] | None:
    """Worth a trip, and what for: there is a better ground for us by now, or we belong to the party or no longer do.
    An easier ground is found when we are in town anyway."""
    plan = s.profile.training
    if plan is None or plan.current is None or is_gathering(s.profile.name) or not s.safe:
        return None
    if s.me.job_id is None or s.me.base_level is None or s.memory.town.stranded:
        return None
    if (other := other_part(s)) is not None:
        return other
    if _part(s) is not None:
        # The leader brings all of us home when it is time.
        return None
    best, stages = _best(s), plan.of_job(s.me.job_id)
    if best is None or best.name == plan.current:
        return None
    if _cannot_fight(s) and best.name.endswith(EASY):
        # Here not one thing falls to a knife, so nothing would ever bring us home.
        return "route", f"還沒學會攻擊技能，先到{best.text}"
    if (last := s.memory.town.last_trip) is not None and s.now - last[0] < s.config.leave_map.stay_min * 60_000:
        # The way to the next one takes minutes. Seen live, where a kill gives a level: two minutes to get there, one
        # kill, and home again for the better map.
        return None
    names = [stage.name for stage in stages if not stage.name.endswith(tuple(APART))]
    earns = best.name.endswith(MONEY)
    if s.memory.training.loses:
        return "route", f"這裡賺的不夠補給，先到{best.text}"
    if plan.current in names and best.name in names and names.index(best.name) < names.index(plan.current):
        return None
    if goods.no_wing_home(s) and not goods.pays_for_the_wing(s):
        # Seen live: with 3 Zeny an archer walked out of a dungeon for seven minutes, to have no wing on the next map.
        s.skip("換練功地圖", "身上的東西還不夠換一支蝴蝶翅膀，先在這裡賺")
        return None
    if plan.named and earns:
        return "route", f"這裡練不下去，先到{best.text}存錢"
    return "route", f"只差錢，到{best.text}存錢" if earns else f"Base {s.me.base_level}，可以換到{best.text}"


def elsewhere(s: Situation, halt: Halt) -> Hold | None:
    """What to do in place of this stop once waiting has not helped a few times: another ground, until the next level.
    None: it is not the way to the ground, or there is no other one."""
    plan, tried, trip = s.profile.training, s.memory.setback, s.memory.town.trip
    if halt.code not in ("no_route", "wrong_map") or plan is None or plan.current is None or not setbacks.goes_on(s):
        return None
    if _part(s) is not None or is_gathering(s.profile.name) or (trip is not None and trip.now != "back"):
        return None
    if s.me.job_id is None or s.me.base_level is None or tried is None or tried.count < TRIES or tried.until_ms:
        return None
    hard, before = s.memory.training.too_hard, plan.current
    s.memory.training.too_hard = {**hard, before: _level(s) + 1}
    s.memory.training.again_ms[before] = s.now + HOUR_MS
    if (best := _best(s)) is None or best.name == before:
        s.memory.training.too_hard = hard
        return None
    s.memory.setback, s.memory.training.wanted = None, None
    out = _change(s)
    return Hold(f"{halt.reason}；{out.reason}", profile=out.profile) if isinstance(out, Hold) else None


def other_part(s: Situation) -> tuple[str, str] | None:
    """The party has formed or is no more, and we still go by the settings of before."""
    plan = s.profile.training
    if plan is None or plan.current is None or is_gathering(s.profile.name) or _part(s) == company.part_in_use(s):
        return None
    return "party", "回城，改成一個人練" if _part(s) is None else "回城補給，和隊伍集合"


def _part(s: Situation) -> str | None:
    """What we are in the party. Who is stranded earns the way home alone."""
    return None if s.memory.town.stranded else s.memory.company.part


def _level(s: Situation) -> int:
    """The map is for all of them, so for the leader the lowest one counts."""
    return (company.weakest(s) if _part(s) == LEAD else None) or s.strength


def _best(s: Situation) -> Stage | None:
    plan, part, level = s.profile.training, _part(s), _level(s)
    assert plan is not None and s.me.job_id is not None
    stages = plan.of_job(s.me.job_id, leads=part == LEAD)
    if part == LEAD:
        level = s.memory.company.level or level
    if part not in (None, LEAD):
        return fitting(stages, level, {})
    best = fitting(stages, level, s.memory.training.too_hard, PARTS[part] if part is not None else "")
    if best is None:
        return None
    if s.memory.town.stranded:
        return next((stage for stage in stages if stage.name.endswith(STRANDED)), best)
    if goods.saves_for_the_wing(s):
        # On the harder ground a novice of Job 10 has nothing to gain.
        return stages[0]
    if plan.current is not None and s.no_spell_yet and stages[0].name.endswith(EASY):
        # A super novice begins at Base 45 and Job 1: with a knife it did not kill one thing in a dungeon.
        return stages[0]
    if plan.named and part is None:
        return _of_the_named(s, stages, best, level)
    at, usual = stages.index(best), best
    if part is None and at < _first_of_ours(stages) and level >= s.config.when_poor.from_level:
        # Every step of the route is too hard. The ground of the novices would bring nothing at this level.
        easier = _earner(s, stages, level)
        if easier is not None:
            return _earns_first(s, stages, easier, usual, level)
    if part is None and _costs(s, stages, at, level) and _may_earn(s):
        # Seen live: a smith and a monk of level 80 went down their route step by step, and paid for each of them.
        best = _earner(s, stages, level) or best
    elif part is None and (progress.saving(s) or s.broke):
        # The levels are there, only money is missing. Seen live: a hunter spent on potions what harboro2 brought in.
        # The same without a shuriken: a ninja with 3 Zeny threw nothing at hunter flies, and ran home, again and again.
        earner = _earner(s, stages, level)
        if earner is not None and _may_earn(s):
            best = earner
        elif at > 0 and stages[at - 1].map.casefold() not in ONE_WAY:
            best = stages[at - 1]
    elif part is None and (_is_full(s) or (_may_earn(s) and _is_poor(s))):
        # Nothing more to learn before the next job: while its quest makes us wait, only the money counts. Seen live:
        # an assassin cross 99/70 had fifty minutes to wait and spent them where the experience was best. The same for
        # who has next to nothing, after deaths for example: there it is made up for in minutes.
        best = _earner(s, stages, level) or best
    return _earns_first(s, stages, best, usual, level)


def _costs(s: Situation, stages: tuple[Stage, ...], at: int, level: int) -> bool:
    """A step between the one at ``at`` and that of our level did not pay. Tried again some levels later, or with money
    enough after some hours."""
    seen, usual = s.memory.training, fitting(stages, level, {})
    above = stages[at + 1 : stages.index(usual) + 1] if usual is not None else ()
    return any(
        stage.name in seen.costly and not (goods.is_well_off(s) and s.now >= seen.again_ms.get(stage.name, 0))
        for stage in above
    )


def _of_the_named(s: Situation, stages: tuple[Stage, ...], best: Stage, level: int) -> Stage:
    """The player's own map, whatever else there is. Only who gets poorer there, or dies all the time, earns something
    elsewhere first."""
    seen = s.memory.training
    hard = level < seen.too_hard.get(best.name, 0)
    if hard and goods.is_well_off(s) and s.now >= seen.again_ms.get(best.name, 0):
        hard = False
    if hard or s.broke or progress.saving(s):
        easy = [stage for stage in stages if stage.name.endswith(EASY) and level >= seen.too_hard.get(stage.name, 0)]
        best = (_earner(s, stages, level) if _may_earn(s) else None) or next(iter(easy), best)
    return _earns_first(s, stages, best, best, level)


def _earner(s: Situation, stages: tuple[Stage, ...], level: int) -> Stage | None:
    """The best one for money that was not too hard."""
    hard = s.memory.training.too_hard
    ends = MONEY if level >= GEARED else MONEY[::-1]
    found = (stage for end in ends for stage in stages if stage.name.endswith(end))
    return next((stage for stage in found if level >= hard.get(stage.name, 0)), None)


def _may_earn(s: Situation) -> bool:
    """What lives on the ground of the earner is weak for every job from there on."""
    return (s.me.base_level or 0) >= s.config.when_poor.from_level


def _too_many_deaths(s: Situation, deaths: int) -> bool:
    """Each death costs experience, so the first one is enough, but on a map that the player has named."""
    plan, new, rule = s.profile.training, deaths - s.memory.training.deaths, s.config.leave_map
    if plan is None or not plan.named:
        return 0 < rule.deaths <= new
    lately = sum(s.now - died < HOUR_MS for died in s.memory.deaths)
    return new > 0 and 0 < rule.deaths_on_my_map <= lately


def _is_poor(s: Situation) -> bool:
    """Once at it we earn a little more than what sent us there."""
    plan = s.profile.training
    at_it = plan is not None and (plan.current or "").endswith(MONEY)
    return goods.is_poor(s) or (at_it and not goods.is_well_off(s))


def _is_full(s: Situation) -> bool:
    """The last Base and Job level of this job."""
    return levels.is_last(s.me.base_exp_next) and levels.is_last(s.me.job_exp_next)


def _change(s: Situation) -> Outcome:
    plan, memory, part = s.profile.training, s.memory.training, _part(s)
    assert plan is not None
    best = _best(s)
    # Without any step in use there is nothing to go on with.
    goes_on = plan.current is not None and s.config.safety.keep_going
    if best is None and goes_on:
        s.skip("換練功地圖", f"沒有適合 Base {_level(s)} 的練功路線，留在現在的地圖")
        memory.wanted = memory.asked_ms = None
        return None
    if best is None:
        job = s.me.job_name or f"職業 {s.me.job_id}"
        return Halt("no_training_map", f"沒有適合 {job} Base {_level(s)} 的練功路線，請自己在方案裡寫 lock_map")
    name = (PARTS[part] if part is not None else "") + best.name
    if name == plan.current:
        memory.wanted = memory.asked_ms = None
        return None
    if goes_on and s.now < memory.refused_until_ms:
        s.skip("換練功地圖", f"「{name}」剛才換不過去，先用現在的設定")
        return None
    if memory.wanted != name:
        memory.wanted, memory.asked_ms = name, s.now
        return Hold(_why(s, part, best), profile=plan.profile_of(name))
    if s.now - (memory.asked_ms or 0) < state.SWITCH_MS:
        return Hold(f"等待換成「{name}」")
    memory.wanted = memory.asked_ms = None
    if goes_on:
        memory.refused_until_ms = s.now + REFUSED_MS
        return Hold(f"練功路線「{name}」換不過去，先用現在的設定練功，原因在上面的紀錄")
    return Halt("profile_not_loaded", f"練功路線「{name}」換不過去，原因在上面的紀錄")


def _why(s: Situation, part: str | None, best: Stage) -> str:
    easier = "先賺回城的錢" if best.name.endswith(STRANDED) else "怪比較弱"
    where = f"到{best.text}練功（{f'{best.low}–{best.high - 1} 級' if best.high else easier}）"
    if part is None and best.name.endswith(MONEY):
        named = s.profile.training is not None and s.profile.training.named
        return f"{'這裡練不下去' if named else '只差錢'}，先到{best.text}存錢"
    if part is None:
        new = f"，才 Job {s.me.job_level}" if s.strength < (s.me.base_level or 0) else ""
        return f"Base {s.me.base_level}{new}，{where}"
    if part == LEAD:
        return f"隊伍裡最低 Base {s.memory.company.level or _level(s)}，帶隊{where}"
    party = s.config.party
    return f"和隊伍一起練功，跟著隊長{party.leader if party is not None else ''}"


def _earns_first(s: Situation, stages: tuple[Stage, ...], best: Stage, usual: Stage, level: int) -> Stage:
    """Without a wing, or the money for one, each way home from a far map is ten minutes on foot, and from some there is
    none. So it is earned nearer to the town first."""
    if not goods.no_wing_home(s) or stages[0].map.casefold() in ONE_WAY:
        return best
    if level < YOUNG and stages[0].name.endswith(EASY):
        return stages[0]
    # Those with a mark of their own are for one purpose each, only it leads there, and they come after all the others.
    # Seen live: from the ground of the earner "one step below" was the last step but one, too hard by twenty levels.
    end = min(stages.index(best), stages.index(usual) + 1)
    below = [stage for stage in stages[:end] if not stage.name.endswith(tuple(APART))]
    return next((stage for stage in (best, *reversed(below)) if not _is_far(stage.map)), best)


def _first_of_ours(stages: tuple[Stage, ...]) -> int:
    """Before it there is only the ground of the novices."""
    return next((at for at, stage in enumerate(stages) if not stage.name.endswith(EASY)), 0)


def _loses_money(s: Situation) -> bool:
    """Seen live at normal rates: a knight, an assassin and a wizard of level 82 with 50,000 Zeny each drank all of it
    on yuno_fild07 within half an hour, for 14, 4 and 0 monsters."""
    balance, lasts = s.memory.town.balance, s.config.leave_map.money_lasts_min
    if not lasts:
        return False
    left = goods.worth(s)
    if (a_minute := balance.a_minute) is not None:
        plan = s.profile.training
        if plan is not None and (plan.current or "").endswith(MONEY) and balance.minutes >= MONEY_MIN:
            # There for nothing but the money.
            return a_minute < 0
        return a_minute < 0 and left < -a_minute * lasts
    # The money was gone before ten minutes were over.
    lost = balance.spent - balance.brought
    if balance.minutes < EARLY_MIN or lost < EARLY_ZENY:
        return False
    return left < lost / balance.minutes * min(lasts, EARLY_LASTS_MIN)


def _count_setbacks(s: Situation, current: str, level: int) -> None:
    memory, deaths = s.memory.training, s.context.counters.get("deaths", 0)
    if deaths < memory.deaths or memory.stage != current:
        memory.deaths = deaths
    if memory.stage != current:
        memory.loses = False
        s.memory.town.balance.begin()
        # What the last ground took says nothing about this one, and potions are bought by it.
        s.memory.town.pace = Pace()
    loses = not memory.loses and memory.stage == current and _loses_money(s)
    memory.loses = memory.loses or loses
    if _too_many_deaths(s, deaths) or memory.dry >= TOO_OFTEN_DRY or loses:
        again = s.config.leave_map
        times = memory.setbacks[current] = memory.setbacks.get(current, 0) + 1
        # One level more makes no map pay that did not. Seen live: a mage of 46 went back after four minutes, with 7,725
        # Zeny left.
        more = again.levels_before_return if loses else min(times, again.levels_before_return)
        memory.too_hard = {**memory.too_hard, current: level + more}
        (memory.costly.add if loses else memory.costly.discard)(current)
        memory.again_ms[current] = s.now + times * again.try_again_min * 60_000
        memory.deaths, memory.dry = deaths, 0
    if memory.stage != current or level != memory.level:
        memory.stage, memory.level, memory.dry = current, level, 0
