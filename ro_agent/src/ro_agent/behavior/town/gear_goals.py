"""How to come by the gear on the list of our career (behavior/wishes.py, 265 §5.19): which pieces are missing, and
which of the ways to each is taken now.

The ways stand in the order in which the list wants them. The first that can be taken is taken, unless a later one is
far quicker. How long one takes is reckoned: a price by what an hour has brought us so far, a hunt by the chance that
the piece falls, the drop rate of the server and how many we kill there (rules/grounds.py). All of that is a guess, and
a hunt has its limits besides (job_quest/pieces.py)."""

from __future__ import annotations

import math
from collections.abc import Iterable, Iterator, Mapping
from dataclasses import dataclass, replace

from ro_agent.behavior import ground_risk, outfit, wishes
from ro_agent.behavior.once import once_a_look
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import areas, goods, ores, warper
from ro_agent.behavior.town.ores import Lack
from ro_agent.config.gear_goals import Goal, Hunt, Needs, Part, Way
from ro_agent.config.job_quests import JobQuest, Shop, When
from ro_agent.engine.types import BagItem
from ro_agent.rules import grounds, refining
from ro_agent.rules.gear_table import GEAR
from ro_agent.rules.names import is_any, map_key

HOUR = 3_600_000
# A shop in another town: two wings home, and a few minutes in which nothing is hunted.
AWAY_ZENY = 3_000
# The way to a hunt and back, and a course of the Eden Group: hours.
WAY_H, COURSE_H = 0.2, 1.5
# What an hour brings and how many we kill in it is measured after so long. Until then so much Zeny for each level.
MEASURED_MS, ZENY_A_LEVEL = 20 * 60_000, 500
# On a map where one kind lives close together more of them are met than on ours; so many times what we kill there.
CLOSER = 1.5
# No harder than what we fight now by more than this is all right too (job_quest/offers.py).
AS_HARD = 1.1
# From here on the limit for the third job counts.
THIRD_LEVEL = 100
WEAPON_RESEARCH = 107
# What an easy weapon has on top, by its level (rathena skill.cpp skill_produce_mix); all of it in percent.
EASY = {1: 40, 2: 20, 3: 10}


@dataclass(frozen=True, slots=True)
class Plan:
    goal: Goal
    # None: none of its ways can be taken now, for this reason.
    way: Way | None = None
    hours: float = math.inf
    why: str = ""
    # Then these quests bring what it is paid with.
    earned_by: frozenset[str] = frozenset()
    # We have it, and this is missing until it is refined far enough: the way leads to the ore, and so much of what is
    # hunted there is to be in the bag.
    lack: Lack | None = None
    count: int = 0


def _changes(s: Situation) -> tuple[object, ...]:
    if s.memory is None:
        return ()
    town, pieces = s.memory.town, s.memory.pieces
    ends = tuple(pieces.rests.ends().items()), tuple(pieces.rests.levels().items())
    return id(town.wardrobe), len(town.traded), ends, len(s.memory.refusals), len(s.memory.chains.finished)


@once_a_look(_changes)
def plans(s: Situation) -> tuple[Plan, ...]:
    """For each piece that is wanted now, that we do not have, and that would be put on; then for the cards of those
    that are on."""
    return *_pieces(s), *_cards(s)


@once_a_look(_changes)
def _pieces(s: Situation) -> tuple[Plan, ...]:
    listed, have = wishes.of(s), wishes.owned(s)
    found = []
    for goal in listed.aims:
        have[goal.item] -= 1
        if have[goal.item] < 0:
            plan = _plan(s, goal) if outfit.has_room(s, goal) else None
        else:
            plan = _waiting(s, goal)
        if plan is None:
            continue
        found.append(_until_then(s, plan, listed.before.get(goal.item, ()), have) or plan)
    return tuple(found)


def _coming(s: Situation) -> frozenset[int]:
    """The places for which something else is to be had now."""
    return frozenset(plan.goal.slot for plan in _pieces(s) if plan.way is not None)


def _cards(s: Situation) -> Iterator[Plan]:
    """Hunts for what the holes of a piece are meant for, one card at a time, and only once it is worn and as good as
    the smith can make it without a risk: what breaks takes its cards along. Not when something else is to be had for
    that place. They come last and are of no place themselves, so that nobody waits for one as for a better weapon."""
    items, have, coming = s.profile.settings.items, wishes.owned(s), _coming(s)
    if not items.cards.enabled:
        return
    for goal in wishes.of(s).use:
        if not goal.card_ways or goal.slot in coming:
            continue
        worn = next((item for item in s.frame.bag if item.equipped and item.item_id == goal.item), None)
        card, name = goal.cards[0]
        if worn is None or have.get(card, 0) > 0 or card not in wanted_cards(s, worn):
            continue
        if items.refine.enabled and (worn.refine or 0) < min(goal.refine, refining.safe_limit(goal.item)):
            continue
        ways = goal.card_ways
        yield _plan(s, replace(goal, item=card, name=name, ways=ways, slot=0, slots=0, cards=(), card_ways=()))


def _until_then(s: Situation, plan: Plan, before: Iterable[Goal], have: Mapping[int, int]) -> Plan | None:
    """From the third job on a list may name what takes days, or what only a server with more drops gives. Then what it
    wanted before that comes first, unless we have it; and so it does while what lies in the storage waits for its ore.
    What quests bring the pay for is on its way already."""
    rule = s.profile.settings.items.gear
    young = (s.me.base_level or 0) < THIRD_LEVEL and plan.lack is None
    if young or plan.earned_by or (plan.way is not None and plan.hours <= rule.goal_long_hours):
        return None
    for goal in before:
        if have.get(goal.item, 0) > 0:
            return None
        earlier = _plan(s, goal)
        sooner = earlier.earned_by or (earlier.way is not None and earlier.hours * rule.goal_quicker_times < plan.hours)
        if sooner and outfit.has_room(s, goal):
            return earlier
    return None


def _waiting(s: Situation, goal: Goal) -> Plan | None:
    """For what we have and do not wear, because the smith has no ore to refine it so far: a hunt for that ore, under
    the same limits. Seen live: a Dragon Knight of 200 found the sword of its list by chance, put it into the storage
    for want of five Oridecon, and went on with the one before it. None: it is worn, or only waits for the smith."""
    lack = ores.lacking(s, goal)
    if lack is None or not outfit.has_room(s, goal, replace(lack.item, refine=goal.wear_at)):
        return None
    best, no = Plan(goal, lack=lack), ""
    for way in s.profile.gear_goals.ores.get(lack.ore, ()):
        item, each = way.gives or (lack.ore, 1)
        if {item, lack.ore} & ores.locked(s):
            # It would lie on the locked heap (ores.why_missing says so).
            continue
        missing = lack.count * each - (lack.rough.get(item, 0) if item != lack.ore else 0)
        one, why = _hours(s, goal, way)
        # Of the hours for one, those of the way there count once.
        hours, most = (one - WAY_H) * missing + WAY_H, most_ms(s, way) / HOUR
        if not why and hours > most:
            why = f"估計要打 {hours:.1f} 小時，超過 {most:g} 小時"
        no = no or why
        if not why and hours < best.hours:
            best = replace(best, way=way, hours=hours, count=missing + ores.everywhere(s)[item])
    if best.way is not None:
        return best
    return replace(best, why="；".join(filter(None, (ores.why_missing(s, goal, lack), no))))


def as_many_as_needed(s: Situation, quest: JobQuest) -> JobQuest:
    """Ore is hunted until there is enough for the smith; the data only says how much of it is kept at the most."""
    plan = next((plan for plan in plans(s) if plan.count and plan.way and plan.way.piece == quest.name), None)
    if plan is None:
        return quest
    (step,) = quest.steps
    (item,) = step.items
    step = replace(step, when=When(lacks=((item.item, plan.count),)), items=(replace(item, count=plan.count),))
    return replace(quest, steps=(step,))


def _plan(s: Situation, goal: Goal) -> Plan:
    best, why, earned_by = Plan(goal), "", frozenset[str]()
    for way in goal.ways:
        hours, no = _hours(s, goal, way)
        why = why or no
        if way.kind == "barter" and way.needs is not None and (s.me.base_level or 0) >= way.level:
            earned_by |= _earned_by(s, way.needs)
        if not no and (best.way is None or hours * s.profile.settings.items.gear.goal_quicker_times < best.hours):
            best = Plan(goal, way, hours)
    return best if best.way is not None else Plan(goal, why=why, earned_by=earned_by)


def _earned_by(s: Situation, needs: Needs) -> frozenset[str]:
    names = (name for part in needs.parts if _missing(s, part) > 0 for name in part.quests)
    return frozenset(name for name in names if _is_ours(s, name))


def _is_ours(s: Situation, name: str) -> bool:
    """The player lets us do it, and what has to be done before it."""
    ours = s.profile.eden_quests
    if (quest := ours.get(name)) is None:
        return False
    before = quest.chain.after if quest.chain is not None else ()
    return all(first in ours or first in s.memory.chains.finished for first in before)


def to_earn(s: Situation, goal: Goal) -> list[tuple[Part, int]]:
    """What quests still have to give us for `goal`, and how much of it is there."""
    parts = (part for way in goal.ways if way.needs is not None for part in way.needs.parts if part.quests)
    return [(part, part.count - missing) for part in parts if (missing := _missing(s, part)) > 0]


def _missing(s: Situation, part: Part) -> int:
    return part.count - goods.have(s, part.item) - s.memory.town.stored.get(part.item, 0)


def _hours(s: Situation, goal: Goal, way: Way) -> tuple[float, str]:
    """And why it cannot be taken. Empty: it can."""
    level = s.me.base_level or 0
    if level < way.level:
        return math.inf, f"Base {way.level} 起才去拿"
    if way.kind == "buy":
        shop = shop_of(s, way)
        if shop is None:
            return math.inf, "店在別的城，現在去不了"
        return max(0, shop.price - goods.budget(s)) / income(s), ""
    if way.kind == "quest":
        return (COURSE_H, "") if _is_open(s, way.quest) else (math.inf, f"伊甸園任務「{way.quest}」現在不能做")
    if why := s.memory.pieces.rests.why_not(way.piece, s.now, level):
        return math.inf, why
    if way.piece not in s.profile.gear_goals.pieces:
        return math.inf, "還不會做"
    if way.needs is not None:
        return _making(s, goal, way, way.needs)
    if way.hunt is None:
        return math.inf, "還不會做"
    if why := too_hard(s, way.hunt):
        return math.inf, why
    hours, most = _hunting(s, way.hunt), most_ms(s, way) / HOUR
    if hours > most:
        return (
            math.inf,
            f"估計要打 {hours:.1f} 小時，超過 {most:g} 小時" if most else "設定寫了不專程去打（goal_max_hours）",
        )
    return hours + WAY_H, ""


def _making(s: Situation, goal: Goal, way: Way, needs: Needs) -> tuple[float, str]:
    """Until all the materials are there, and the money for the rest."""
    rule, limit = s.profile.settings.items.craft, _limit_h(s)
    if way.kind != "barter" and not (rule.forge if way.kind == "forge" else rule.npc):
        return math.inf, f"設定寫了不{'自己打造（forge）' if way.kind == 'forge' else '請 NPC 做（npc）'}"
    if not wishes.can_make(s, needs):
        return math.inf, "還沒學會打造它" if needs.skill[0] else "不替我們的職業做"
    budget, zeny, hours = goods.budget(s), needs.zeny, WAY_H
    for part in needs.parts:
        missing = _missing(s, part)
        if missing <= 0:
            continue
        if part.quests:
            return math.inf, f"還差 {missing} 個{s.label('item', part.item)}，做「{'」「'.join(part.quests)}」拿"
        if part.price and zeny + part.price * missing <= budget:
            # As in job_quest/gather.py: what the money is there for is bought.
            zeny += part.price * missing
            continue
        no = [too_hard(s, hunt) for hunt in part.hunts]
        best = min((_hunting(s, hunt) for hunt, why in zip(part.hunts, no, strict=True) if not why), default=math.inf)
        if best == math.inf:
            zeny += part.price * missing
            if not part.price:
                return math.inf, f"{s.label('item', part.item)}：{next(filter(None, no), '打不到')}"
        else:
            hours += best * missing
    if zeny > rule.max_zeny:
        return math.inf, f"要花 {zeny:,} Zeny，超過設定的上限（max_zeny）{rule.max_zeny:,}"
    if zeny > budget:
        return math.inf, f"要花 {zeny:,} Zeny，現在能花的只有 {budget:,}"
    if needs.skill[0]:
        hours /= _chance_to_forge(s, goal.item, needs.skill)
    return (hours, "") if hours <= limit else (math.inf, f"估計材料要打 {hours:.1f} 小時，超過 {limit:g} 小時")


def _chance_to_forge(s: Situation, item_id: int, skill: tuple[int, int]) -> float:
    """That it turns out well, without a stone or star in it (rathena skill.cpp skill_produce_mix): the draw adds 0.1 to
    10 percent, here its middle."""
    levels = {known.skill_id: known.level or 0 for known in s.frame.skills}
    stats = s.me.stats or {}
    dex, luk = (sum(stats[name][:2]) if name in stats else 0 for name in ("dex", "luk"))
    weapon = GEAR[item_id].weapon_level if item_id in GEAR else 3
    percent = 5 + EASY.get(weapon, 0) + 0.2 * (s.me.job_level or 0) + 0.1 * (dex + luk)
    percent += 5 * levels.get(skill[0], 0) + levels.get(WEAPON_RESEARCH, 0)
    return max(0.0001, min(1.0, percent / 100))


def most_ms(s: Situation, way: Way) -> int:
    """So long a hunt at the most."""
    limit = round(_limit_h(s) * HOUR)
    return min(limit, way.hunt.most_ms) if way.hunt is not None else limit


def _limit_h(s: Situation) -> float:
    """From the third job on a level takes days and not minutes, and the weapon stays for a hundred of them."""
    care = s.profile.settings.items.gear
    return care.goal_max_hours_third if (s.me.base_level or 0) >= THIRD_LEVEL else care.goal_max_hours


# --- buying --------------------------------------------------------------------------------------


def shop_of(s: Situation, way: Way) -> Shop | None:
    """The cheapest that we can go to: at home, or where the free warper goes. The way to another town has its price
    too: seen live, a shield for 500 Zeny was fetched in Alberta that the shop at home had."""
    shut = s.memory.town.shut
    afar = s.config.server_features.tw_warper and s.profile.settings.items.gear.other_towns_from_level > 0
    shops = [
        (shop.price + (AWAY_ZENY if town_of(s, shop) else 0), shop)
        for shop in way.shops
        if not shut.why_not(shop.place, s.now) and shop.price <= way.zeny and (afar or not town_of(s, shop))
    ]
    return min(shops, key=lambda row: row[0])[1] if shops else None


def town_of(s: Situation, shop: Shop) -> str:
    """Empty: it is ours, or on foot from there."""
    home = s.config.town_service.save_map
    ours = s.label("map", home).casefold() if home is not None else ""
    town = shop.town.casefold()
    return "" if town == ours or (town in warper.NEAR and ours in warper.NEAR) else shop.town


def income(s: Situation) -> float:
    """Zeny an hour, as this run has gone so far; at its beginning what our ground is reckoned to bring."""
    began, active = s.memory.pieces.began, s.context.active_ms
    usual = float(ZENY_A_LEVEL * max(1, s.me.base_level or 1))
    if (ours := areas.ground(s)) is not None and (hour := ground_risk.for_money(s, ours.map)) is not None:
        usual = max(usual / 10, hour.net_h)
    if began is None or active - began[2] < MEASURED_MS:
        return usual
    earned = goods.worth(s) - began[0] + s.context.counters.get("zeny_spent", 0) - began[1]
    return max(usual / 10, earned * HOUR / (active - began[2]))


# --- a hunt --------------------------------------------------------------------------------------


def _hunting(s: Situation, hunt: Hunt) -> float:
    """Until it has fallen once, on average."""
    level, listed = s.me.base_level or 0, s.profile.gear_goals
    total = sum(prey.count for prey in hunt.prey)
    rate = s.config.server_features.drop_rate
    chance = 0.0
    for prey in hunt.prey:
        share = 1 if hunt.flat else listed.share(prey.level - level)
        chance += prey.count / total * min(1.0, prey.chance * (1 if prey.fixed else rate) / 10_000) * share
    kills = _kills(s, hunt)
    return 1 / (chance * kills) if chance * kills > 0 else math.inf


def _kills(s: Situation, hunt: Hunt) -> float:
    """So many of them an hour: reckoned for us as we are now, else for whoever goes there usually."""
    who = ground_risk.fighter(s)
    ours = grounds.kills_of(map_key(hunt.map), who, {prey.mob for prey in hunt.prey}) if who is not None else None
    if ours is not None:
        return ours
    kills = float(hunt.kills_h)
    if s.context.active_ms >= MEASURED_MS:
        kills = min(kills, max(1, s.context.counters.get("kills", 0)) * HOUR / s.context.active_ms * CLOSER)
    return kills


def too_hard(s: Situation, hunt: Hunt) -> str:
    """By the limits of the quests for experience, and by the deaths to be expected. Empty: it is not. Seen live: a
    Doram of 140 went for a coat to dic_dun01, which is not in the book, and was dead after eight seconds."""
    if not ground_risk.is_reckoned(hunt.map):
        return "那張地圖有多危險沒有算過"
    if ground_risk.is_too_dangerous(s, hunt.map):
        return f"估計在那裡一小時會倒下 {ground_risk.deaths_an_hour(s, hunt.map):.1f} 次"
    level, rule = s.me.base_level or 0, s.config.exp_quests
    if (above := max(prey.level for prey in hunt.prey) - level) > rule.levels_above:
        return f"那裡的怪比我們高 {above} 級"
    if not s.me.max_hp:
        return ""
    bodies = s.profile.exp_quests.bodies
    ours = [bodies[mob][1] for mob in s.memory.offers.prey if mob in bodies]
    total = sum(prey.count for prey in hunt.prey)
    theirs = sum(prey.attack * prey.count for prey in hunt.prey) / total
    most = max(rule.max_hit_pct * s.me.max_hp / 100, AS_HARD * sum(ours) / len(ours) if ours else 0)
    return f"那裡的怪一下打 {theirs:.0f}，太痛" if theirs > most else ""


def _is_open(s: Situation, name: str) -> bool:
    """The Eden Group still has it for us (job_quest/chains.py goes there)."""
    quest, chains = s.profile.eden_quests.get(name), s.memory.chains
    if quest is None or quest.chain is None or name in chains.finished:
        return False
    level, (first, last) = s.me.base_level or 0, quest.chain.levels
    return first <= level <= last and not chains.rests.why_not(name, s.now, level)


def wants_course(s: Situation, name: str) -> bool:
    """A piece of the list comes from this course, or is paid with what it brings."""
    return any(
        name in plan.earned_by or (plan.way is not None and plan.way.kind == "quest" and plan.way.quest == name)
        for plan in plans(s)
    )


# --- for whoever refines it and puts cards into it ------------------------------------------------


def wanted_refine(s: Situation, item: BagItem) -> int:
    """How far this very piece is to be refined. 0: it is not on the list, or only a spare one."""
    goal = _goal_of(s, item)
    return goal.refine if goal is not None else 0


def wanted_cards(s: Situation, item: BagItem) -> tuple[int, ...]:
    """The cards that are still missing in it, as far as it has room for them. None for what somebody has put more into:
    so nobody hunts for them either."""
    goal = _goal_of(s, item)
    if goal is None or outfit.is_made_over(s, item):
        return ()
    inside = [card for card in item.cards or () if card]
    missing = []
    for card, _ in goal.cards:
        if card in inside:
            inside.remove(card)
        elif not _is_left_alone(s, card):
            missing.append(card)
    return tuple(missing[: max(0, goal.holes - len([card for card in item.cards or () if card]))])


def _is_left_alone(s: Situation, card: int) -> bool:
    """The player has said something else about this card. It would never come out again. What the hunt for it says is
    not his word: seen live, a ranger wanted the card, took the settings for its hunt, read there that it is spoken for,
    gave them back and wanted it again, twice a second, and never left Prontera."""
    rule, names = s.profile.settings.items.cards, s.profile.names
    if is_any(names, "item", rule.never, card) is True:
        return True
    return wishes.is_named(s, card, errand=False) and is_any(names, "item", rule.prefer, card) is not True


def _goal_of(s: Situation, item: BagItem) -> Goal | None:
    """One that will soon be replaced by the next is not worth it: so only of what is wanted now, and of what is worn
    for want of it, for as long as there is no way to that one."""
    listed = wishes.of(s)
    goal = next((goal for goal in listed.aims if goal.item == item.item_id), None)
    if goal is None and (worn := listed.to_wear(item.item_id)) is not None and worn.slot not in _coming(s):
        goal = worn
    return goal if goal is not None and wishes.why_kept(s, item) is not None else None
