"""The materials: first out of the storage, then from a shop, then from the monsters that drop them. All of it is done
by the other steps of the planner; here only the settings for it are chosen, one thing after the other."""

from __future__ import annotations

from ro_agent.behavior.job_quest import dialog, way, wear
from ro_agent.behavior.job_quest.progress import FOE_LEAVES, SOLD_OUT, have, holds, sells_none
from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import areas, departure, goods, potions, state, travel, warper
from ro_agent.behavior.town.places import same_map
from ro_agent.behavior.town.state import SWITCH_MS
from ro_agent.config import job_quests
from ro_agent.config.job_quests import JobQuest, Material, QuestStep, When, gather_name
from ro_agent.config.route_layer import is_a_round
from ro_agent.config.routes import MONEY
from ro_agent.engine.types import Unit
from ro_agent.rules import map_names
from ro_agent.rules.bag import FLY_WING, WING_ZENY

# Frames farther apart than this are a pause.
PAUSE_MS = 5_000
# So many times ``next_place_min`` among them without having killed one of the monsters that have it: all its places
# have been tried by then. Not by what they have dropped: some of it falls once in a thousand.
VAIN = 3
# So many talks on the way into the market: to join, at the door, and with whoever takes us on, and each once more.
MAX_LET_IN = 6
# After a talk that takes us somewhere.
CARRIED_MS = 2_500
# Of those that we count ourselves (Material.tally): so long without one of them, and somebody is asked how it stands.
NO_MORE_MS = 120_000
# For the way back among the monsters of the foe's map: wings, and what they and a few potions cost.
WINGS_BACK, ZENY_BACK = 30, 11_500
# The settings of one errand, asked for so often within that time, come to nothing.
CHANGES, CHANGES_MS = 3, 60_000
# What the shops leave us of the price: percent off for each level, and on top (rathena pc_modifybuyvalue). The last
# level of the merchant's gives one less.
DISCOUNT, COMPULSION = 37, 224


def wanted(s: Situation, q: QuestMemory, step: QuestStep) -> Material | None:
    """What to get now: what we are after already, else the first that is missing. While the money for that is not
    there, what can be had without it: the loot of that hunt pays for it."""
    missing = [item for item in step.items if have(s, item) < item.count]
    first = next((item for item in missing if item.item == q.hunting[0]), missing[0] if missing else None)
    if first is None or not too_poor(s, step, first):
        return first
    return next((item for item in missing if not too_poor(s, step, item)), first)


def _cost(s: Situation, item: Material) -> int:
    """At the shop, for us. Seen live: a merchant hunted for 24,000 Zeny and paid 18,480."""
    assert item.shop is not None
    off = 0
    # A shop with a stock gives nobody anything off (rathena npc_market_buylist).
    for skill in () if item.shop.way_in else s.frame.skills:
        if skill.level and skill.skill_id == DISCOUNT:
            off = max(off, 5 + 2 * skill.level - (skill.level == 10))
        elif skill.level and skill.skill_id == COMPULSION:
            off = max(off, 5 + 4 * skill.level)
    return item.shop.price * (100 - off) // 100 * (item.count - have(s, item))


def _price(s: Situation, item: Material) -> int:
    return _cost(s, item) + s.config.town_service.min_zeny_reserve


def too_poor(s: Situation, step: QuestStep, item: Material | None) -> bool:
    """The money has to be earned first: for what only a shop has, or, with everything in the bag, for the talk."""
    if item is None:
        return (s.me.zeny or 0) < step.zeny
    if item.shop is None or not s.config.town_service.enabled:
        return False
    if item.places and (not item.save_up or sells_none(s, item.item)):
        return False
    return (s.me.zeny or 0) < _price(s, item)


def _earn(s: Situation, q: QuestMemory, quest: JobQuest, zeny: int) -> Outcome:
    """None: the others hunt, with the player's own settings, and sell."""
    q.label = f"{quest.goal}：要 {zeny:,} Zeny，先打怪賺錢"
    # Until then the trips to town are those of an ordinary hunt.
    q.saves_for, q.foe, q.sought, q.earning = q.foe, None, frozenset(), zeny
    if job_quests.is_gathering(s.profile.name):
        return ask_for(s, q, job_quests.without_gathering(s.profile.name), q.label)
    q.wanted = None
    return _to_where_money_is(s, q)


def _to_where_money_is(s: Situation, q: QuestMemory) -> Outcome:
    """The ground is chosen at the end of a trip to town, and the one in use was chosen for the levels. Seen live: a
    merchant walked for a minute from the wolves to the orcs, hunted there until its bag asked for the shops, and only
    then went to where there is money."""
    plan, town, here = s.profile.training, s.memory.town, s.here
    if q.earner == q.index or town.trip is not None or not s.config.town_service.enabled:
        return None
    if plan is None or plan.current is None or s.memory.company.part is not None:
        return None
    if plan.current.endswith(MONEY) and (here in warper.NEAR or areas.on_ground(s)):
        # Seen live: the ground was the right one, and a professor in the coal mine set out for Payon on foot.
        return None
    if areas.in_a_fight(s) or not (here in warper.NEAR or state.wings_home(s.frame.bag)):
        return None
    q.earner = q.index
    out = departure.start(s, "route", q.label)
    if here in warper.NEAR and town.trip is not None:
        # Only to choose the ground: we come from the shops.
        town.trip.done |= {"storage", *_shops(s)}
    return out


def _for_the_wild(s: Situation, q: QuestMemory, *, away: bool) -> int:
    """Zeny that the potions for such a place still cost, when we have not got it. Seen live: a high wizard with 6,400
    HP and 29,000 Zeny went among the nagas with 60 red potions, drank a hundred HP at a time, and died three times."""
    if not q.wild or not s.config.town_service.enabled or areas.in_a_fight(s):
        return 0
    if not away and potions.last_a_while(s, potions.bag(s)):
        return 0
    more, wings = potions.price_for_the_wild(s), goods.have(s, FLY_WING)
    wild = s.config.job_quests.wild_wings
    if more or wings < wild // 4:
        # Without them it goes on foot, and the first crowd is the end. Seen live: 61 in six minutes.
        more += max(0, wild - wings) * WING_ZENY[FLY_WING]
    return more if more > goods.budget(s) else 0


def _broke(s: Situation, q: QuestMemory, item: Material) -> bool:
    """Seen live: 40 minutes among the dead of Niflheim cost a lord knight 119,000 Zeny; it went on with 9 Zeny and what
    potions that bought, for a minute at a time. And a champion was led back to the wolves by the warper with 1 Zeny and
    nothing to drink, one of them for each way, for on their ground it was only asked how many are left."""
    if not item.quest or item.foe is not None or not s.config.town_service.enabled:
        return False
    there = any(same_map(s.profile.names, s.me.map, place.map) for place in item.places)
    poor = goods.is_poor(s) and (not there or s.nothing_to_drink)
    q.broke = poor or (q.broke and goods.budget(s) < s.config.when_poor.until_zeny)
    return q.broke


def _sought(s: Situation, step: QuestStep, item: Material | None) -> frozenset[int]:
    if item is None or item.foe is not None or is_a_round(step, item):
        return frozenset()
    missing = [it for it in step.items if it.foe is None and have(s, it) < it.count]
    here = [(it, place) for it in missing for place in it.places if same_map(s.profile.names, s.me.map, place.map)]
    return frozenset(mob for it, place in here if it.quest or place.fly for mob, _ in place.hunt)


def settings(s: Situation, q: QuestMemory, quest: JobQuest, step: QuestStep, item: Material) -> str:
    place = None if buys(s, q, item) or not item.places else q.place.get(item.item, 0) % len(item.places)
    return gather_name(s.profile.name, quest, step, item, place)


def buys(s: Situation, q: QuestMemory, item: Material) -> bool:
    """Whether to go to a shop for it: always when no monster has it. The market is dear: not with more than half of
    what may be spent, for potions and gear have to be paid too."""
    if item.shop is None or not item.places:
        return item.shop is not None
    if item.item in q.deadly:
        return False
    price = _cost(s, item) * (2 if item.shop.way_in and not item.save_up else 1)
    return s.config.town_service.enabled and not sells_none(s, item.item) and price <= goods.budget(s)


def step(s: Situation, q: QuestMemory, quest: JobQuest, step: QuestStep) -> Outcome:
    """None: the settings are in use, so the others hunt."""
    item = wanted(s, q, step)
    q.foe, q.earning = None if item is None else item.foe, 0
    q.sought = _sought(s, step, item)
    if counted_out(s, q, step, item):
        return Hold(f"{quest.goal}：打完了，回去問結果")
    q.wild = item is not None and any(place.fly for place in item.places)
    if step.light and item is not None:
        return _lightly(s, q, quest, step, item)
    unseen = item is not None and item.shop is not None and q.peeked != step.key and s.config.town_service.enabled
    if too_poor(s, step, item) and not unseen:
        return _earn(s, q, quest, step.zeny if item is None or item.shop is None else _price(s, item))
    if item is None:
        return Hold(f"{quest.goal}：等待背包更新")
    if _broke(s, q, item):
        return _earn(s, q, quest, s.config.town_service.min_zeny_reserve + s.config.when_poor.until_zeny)
    away = all(not same_map(s.profile.names, s.me.map, place.map) for place in item.places)
    if (price := _for_the_wild(s, q, away=away)) > 0:
        # After that the shops again before the way there.
        q.fetched = ""
        return _earn(s, q, quest, price + s.config.town_service.min_zeny_reserve + ZENY_BACK)
    if item.foe is not None and not away:
        q.begun = item.foe
        for unit in s.frame.units:
            if unit.class_id == item.foe and unit.hp is not None and unit.max_hp:
                q.foe_left = unit.hp / unit.max_hp, s.now
    more = potions.missing_for_the_foe(s) if s.config.town_service.enabled else 0
    if s.foe_is_hurt and not away:
        # Begun before we logged in again. Seen live: a rogue went to earn money beside a shadow with 44 % of its HP.
        more, q.fetched, q.ground = 0, step.key, (item.item, _place(q, item))
    if more > goods.budget(s) and (away or q.fetched != step.key):
        # Asked before the settings for it are, or the two would take turns for ever. Once begun it is ended with what
        # is left, for the damage stays. Seen live: whoever tells of the shadow stands on its map, and a stalker with
        # 30 potions and 22,000 Zeny looked for it at once.
        return _earn(s, q, quest, more + s.config.town_service.min_zeny_reserve + FOE_LEAVES)
    verb = "打倒" if item.quest else "收集"
    q.label = f"{verb}{item.name} {have(s, item)}/{item.count}"
    by_hand = not item.places and item.shop is None
    if by_hand and (q.fetched == step.key or not s.config.town_service.enabled):
        # The player may put it there before we try again.
        q.fetched = ""
        return Halt("quest_by_hand", f"{quest.goal}要{item.name} {item.count:,} 個：{item.text}")
    shopping = buys(s, q, item)
    if shopping and not unseen and (no := _cannot_buy(s, q, quest, item)) is not None:
        return no
    if not shopping and not by_hand:
        _watch(s, q, item)
    if shopping and _needs_the_wing(s, q, item):
        # The settings for the purchase know no other shop than the one far away.
        why = f"{quest.goal}：賣{item.name}的商店很遠，先補蝴蝶翅膀"
        if job_quests.is_gathering(s.profile.name):
            return ask_for(s, q, job_quests.without_gathering(s.profile.name), why)
        q.wanted = None
        return way.fetch_wings(s, why)
    name = settings(s, q, quest, step, item)
    if name != s.profile.name:
        if areas.in_a_fight(s):
            return None
        where = "買" if shopping else "找" if by_hand else f"到{_place(q, item)}{verb}"
        return ask_for(s, q, name, f"{quest.goal}：{where}{q.label.removeprefix(verb)}")
    q.wanted = None
    if shopping:
        return _shop(s, q, quest, step, item)
    if by_hand:
        return _look_in_storage(s, q, step, f"先看倉庫有沒有{item.name}")
    if not s.config.town_service.enabled:
        return wear.first(s, q, step, quest.goal)
    q.hurry = item.quest
    ground = (item.item, _place(q, item))
    if q.fetched != step.key or (q.ground != ground and not areas.on_ground(s)):
        if not s.attackers and all(state.count(s.frame.bag, ring) for ring in step.wear):
            # Here and not over there. Seen live: a wizard waited for his rings among four monsters, and died of it.
            if (out := wear.first(s, q, step, quest.goal)) is not None:
                return out
        # The storage may have some of it. And the free warper, who knows the way to every field, is near the town.
        seen, q.fetched, q.peeked, q.ground = q.fetched == step.key, step.key, step.key, ground
        at_hand = item.quest or not _may_be_stored(s, step)
        if at_hand and areas.on_ground(s) and not more and potions.short(s, goods.budget(s)) is None:
            # Whom we are to beat is on this very map, and we have what we need. The way here again may be long.
            return wear.first(s, q, step, quest.goal)
        light = (s.me.weight or 0) * 100 < s.config.town_service.light_below_pct * (s.me.max_weight or 0)
        if seen and light and not item.quest:
            # All that the storage has for this step was taken the first time. Seen live: an archer looked again after
            # each of three materials. The way to the next one still leads by the warper before the town.
            out = departure.start(s, "route", f"先回城找免費傳送師，再去{verb}{item.name}")
            if s.memory.town.trip is not None:
                s.memory.town.trip.done.add("storage")
            return out
        first = "先回城準備" if item.quest else "先看倉庫有沒有任務要的東西"
        return departure.start(s, "route", f"{first}，再去{verb}{item.name}")
    return wear.first(s, q, step, quest.goal)


def _may_be_stored(s: Situation, step: QuestStep) -> bool:
    """Whether a look into the storage is worth the way. Seen live: six things of one story, all of them from the map
    where we stood already, and six times home and back through two gates, two minutes each."""
    town = s.memory.town
    return town.wardrobe is None or any(town.stored.get(item.item, 0) for item in step.items if not item.quest)


def counted_out(s: Situation, q: QuestMemory, step: QuestStep, item: Material | None) -> bool:
    """Of kills that only we count: there are enough, or nobody is left. The next step asks how it stands."""
    if not step.items[0].tally or (item is not None and q.vain_ms < NO_MORE_MS):
        return False
    q.order, q.vain_ms = step.then, 0
    q.tallied.clear()
    return True


def _map_of_talk(step: QuestStep) -> str:
    """The map of whom to see. Several people one after the other stand in ``stops``: the first of them."""
    return (step.stops[0] if step.stops else step).npcs[0][0]


def foe_ahead(quest: JobQuest, step: QuestStep) -> tuple[QuestStep, Material] | None:
    """The foe on the map of whoever is to tell of it, among the monsters of that map."""
    if step.do != "talk" or not step.fight_back or not step.when.quests or step.when.hunted:
        return None
    found = ((hunt, item) for hunt in quest.steps for item in hunt.items if item.foe and item.places)
    return next(
        (
            (hunt, item)
            for hunt, item in found
            if item.quest > max(step.when.quests) and item.places[0].map == _map_of_talk(step)
        ),
        None,
    )


def arm(s: Situation, q: QuestMemory, quest: JobQuest, step: QuestStep) -> tuple[bool, Outcome]:
    """Before the way to such a one all is bought that the foe takes: the way is the harder half for a plain second job,
    and one trip less. Seen live: a rogue went with 60 SP, 5 wings and 198,000 Zeny, and died three times on it.
    (False, None): ready, so on with the way."""
    if step.do == "talk" and step.fight_back and step.when.hunted and s.config.town_service.enabled:
        return _for_the_way_back(s, q, quest, step)
    q.wings_back = 0
    found = foe_ahead(quest, step)
    if found is None or not s.config.town_service.enabled:
        return False, None
    hunt, item = found
    q.foe, q.earning = item.foe, 0
    if same_map(s.profile.names, s.me.map, item.places[0].map):
        return False, None
    more = potions.missing_for_the_foe(s)
    if more > goods.budget(s):
        return True, _earn(s, q, quest, more + s.config.town_service.min_zeny_reserve + FOE_LEAVES)
    name = settings(s, q, quest, hunt, item)
    if name != s.profile.name:
        if areas.in_a_fight(s):
            return True, None
        return True, ask_for(s, q, name, f"{quest.goal}：先準備打{item.name}")
    q.wanted = None
    if q.fetched == hunt.key:
        return False, None
    q.fetched, q.ground = hunt.key, (item.item, _place(q, item))
    return True, departure.start(s, "route", f"先回城準備，再去打倒{item.name}")


def _for_the_way_back(s: Situation, q: QuestMemory, quest: JobQuest, step: QuestStep) -> tuple[bool, Outcome]:
    """The foe is dead, and whoever sent us stands among the same monsters. Seen live: a rogue went there with 49 cheap
    potions and 5 wings out of its last 4,930 Zeny, and died on the way again and again."""
    if same_map(s.profile.names, s.me.map, _map_of_talk(step)):
        q.wings_back = 0
        return False, None
    if q.wings_back or goods.have(s, FLY_WING) >= WINGS_BACK // 2:
        q.earning = 0
        return False, None
    if goods.budget(s) < ZENY_BACK:
        return True, _earn(s, q, quest, ZENY_BACK + s.config.town_service.min_zeny_reserve + quest.fare_home)
    q.wings_back, q.earning, q.wanted = WINGS_BACK, 0, None
    return True, departure.start(s, "route", f"{quest.goal}：先買回去要用的蒼蠅翅膀")


def _lightly(s: Situation, q: QuestMemory, quest: JobQuest, step: QuestStep, item: Material) -> Outcome:
    """With nothing but what the quest has given: no look into the storage and no trip, neither before nor after a
    death. None: we are there, and the others hunt."""
    q.label = f"收集{item.name} {have(s, item)}/{item.count}"
    _watch(s, q, item)
    if (name := settings(s, q, quest, step, item)) != s.profile.name:
        return ask_for(s, q, name, f"{quest.goal}：到{_place(q, item)}收集{item.name}")
    q.wanted = None
    ground = item.places[q.place.get(item.item, 0) % len(item.places)]
    if step.npcs and not same_map(s.profile.names, s.me.map, ground.map):
        npc = way.to(s, step, f"{quest.goal}：回去收集{item.name}")
        return Hold("到了") if isinstance(npc, Unit) else npc
    s.memory.refit_since_ms = None
    return None


def _cannot_buy(s: Situation, q: QuestMemory, quest: JobQuest, item: Material) -> Halt | None:
    """Only asked about what is bought, and never when a monster has it too."""
    assert item.shop is not None
    if item.places:
        return None
    label, price = f"{quest.goal}要買{item.name}", _cost(s, item)
    if not s.config.town_service.enabled:
        return Halt("quest_by_hand", f"{label} {item.count:,} 個，但沒有開自動回城整補（town_service），請自己買")
    if sells_none(s, item.item):
        q.unsold.pop(item.item)
        return Halt("quest_stuck", f"{label}：去了 {SOLD_OUT} 次商店（{map_names.spoken(item.shop.place)}）都沒有買到")
    if goods.budget(s) < price:
        return Halt("quest_by_hand", f"{label}，要 {price:,} Zeny，現在能花的只有 {goods.budget(s):,}")
    return None


def _look_in_storage(s: Situation, q: QuestMemory, step: QuestStep, why: str) -> Outcome:
    q.fetched = q.peeked = step.key
    out = departure.start(s, "route", why)
    assert s.memory.town.trip is not None
    s.memory.town.trip.no_shop = True
    s.memory.town.trip.done |= _shops(s)
    return out


def _shops(s: Situation) -> set[str]:
    """What the errands to them are called, also those that ask in a menu what one wants. Seen live: only the first was
    left out, and a crusader-to-be walked two minutes for the Eden market, into which no way leads."""
    return {"shop", *(f"shop:{number}" for number in range(len(s.config.town_service.more_shops)))}


def _needs_the_wing(s: Situation, q: QuestMemory, item: Material) -> bool:
    """Before the shops of home are left for a dealer far away. Seen live: a merchant without a wing was taken to Morroc
    for two hides of 20 Zeny, and came home by the paid Kafra and half the town on foot, 66 seconds and 1,200 Zeny."""
    town = s.config.town_service
    if item.shop is None or q.outfitted == q.index or not (town.enabled and s.config.server_features.tw_warper):
        return False
    here, there = s.here, item.shop.map.casefold()
    if here not in warper.NEAR or there in warper.NEAR:
        return False
    if not item.shop.way_in and warper.way_to(item.shop.town) is None:
        return False
    return not state.wings_home(s.frame.bag) and goods.budget(s) >= goods.wing_price(s) + _price(s, item)


def _shop(s: Situation, q: QuestMemory, quest: JobQuest, step: QuestStep, item: Material) -> Outcome:
    """First a look into the storage, then the way to the shop, and there a trip that does nothing but buy."""
    assert item.shop is not None
    town, shop, label = s.memory.town, item.shop, f"{quest.goal}：買{item.name}"
    if q.fetched != step.key or q.peeked != step.key:
        return _look_in_storage(s, q, step, f"先看倉庫有沒有任務要的東西，再去買{item.name}")
    if (closing := travel.close_windows(s)) is not None:
        return closing
    if _fell_on_the_way(s, q, item):
        return Hold(f"{label}：在去商店的路上倒下了；改成打怪收集")
    if shop.way_in and s.here != shop.map:
        return _into_the_market(s, q, item, label)
    q.let_in = 0
    seller = QuestStep(when=When(), do="talk", npcs=((shop.map, shop.x, shop.y),), town=shop.town, near=shop.near)
    npc = way.to(s, seller, label)
    if isinstance(npc, Halt) and item.places:
        # No such shop on this server, or no way to it: the monsters have it too.
        q.unsold[item.item] = SOLD_OUT
        return Hold(f"{npc.reason}；改成打怪收集")
    if not isinstance(npc, Unit):
        return npc
    q.visit = item.item, have(s, item)
    out = departure.start(s, "job", f"買轉職要的{item.name}")
    assert town.trip is not None
    town.trip.only_buys = True
    return out


def _fell_on_the_way(s: Situation, q: QuestMemory, item: Material) -> bool:
    """One death is enough when monsters have it too. Seen live: a swordman of level 99 was to buy ten pumpkin heads in
    Niflheim, whose streets are full of the dead, and fell there twenty times in four minutes. Ghouls and Jakks under
    Geffen give the same."""
    died = s.context.counters.get("deaths", 0)
    if q.bound is None or q.bound[0] != item.item:
        q.bound = item.item, died
    if item.places and died > q.bound[1]:
        q.deadly.add(item.item)
    return item.item in q.deadly


def _into_the_market(s: Situation, q: QuestMemory, item: Material, label: str) -> Outcome:
    """No warp leads there: one is spoken into it, and to join the group comes first."""
    assert item.shop is not None
    if q.told_ms is not None and s.now - q.told_ms < CARRIED_MS:
        return Hold(f"{label}：等待換地圖")
    step = next(step for step in item.shop.way_in if holds(s, step.when))
    npc = way.to(s, step, label)
    if q.let_in >= MAX_LET_IN or isinstance(npc, Halt):
        q.unsold[item.item], q.let_in = SOLD_OUT, 0
        said = npc.reason if isinstance(npc, Halt) else f"NPC 說「{q.said}」"
        return Hold(f"{label}：進不去伊甸園市集，{said}")
    if not isinstance(npc, Unit):
        return npc
    # Once for each talk, and not for each look at whether his window has opened.
    q.let_in += q.talk is None
    return dialog.begin(s, q, npc, step, label)


def _place(q: QuestMemory, item: Material) -> str:
    return item.places[q.place.get(item.item, 0) % len(item.places)].text


def ask_for(s: Situation, q: QuestMemory, name: str, why: str) -> Outcome:
    """Other settings."""
    if q.wanted != name:
        if _comes_to_nothing(s, name):
            return Halt("quest_swings", f"一分鐘內換了 {CHANGES} 次設定都沒有進展")
        q.wanted, q.asked_ms = name, s.now
        s.memory.town.trip = None
        return Hold(why, profile=name)
    if s.now - q.asked_ms < SWITCH_MS:
        return Hold(f"{why}；等待換設定", yields=True)
    q.wanted = None
    return Halt("profile_not_loaded", f"{why}：設定換不過去，原因在上面的紀錄")


def _comes_to_nothing(s: Situation, name: str) -> bool:
    """The same errand is set out for again and again within a minute. Nothing is hunted for and had, or given up, in
    seconds: something says that it is wanted, and something else, by the settings of the errand, that it is not.
    Whatever the two are, to train without it is better than to stand in town with a change of settings twice a second.
    No errand in 854 logs of our tests did that and came to something."""
    if not job_quests.is_gathering(name):
        return False
    late = tuple(change for change in s.memory.changes if s.now - change[1] < CHANGES_MS)
    if sum(before == name for before, _ in late) >= CHANGES:
        s.memory.changes = ()
        return True
    s.memory.changes = (*late, (name, s.now))
    return False


def in_vain(s: Situation, q: QuestMemory, step: QuestStep) -> str:
    """Why this hunt is given up for a while. Empty: it is not. The spawns of a server may be others than those of the
    file, and then we would walk about on that map for ever."""
    item, minutes = wanted(s, q, step), VAIN * s.config.job_quests.next_place_min
    if item is None or not item.places or q.hunting[0] != item.item or q.vain_ms < minutes * 60_000:
        return ""
    whom = item.name if item.quest else f"會掉{item.name}的怪"
    places = "、".join(dict.fromkeys(place.text for place in item.places))
    return f"在{places}找了 {minutes} 分鐘，沒有打到{whom}，請看看那裡還有沒有這種怪"


def _watch(s: Situation, q: QuestMemory, item: Material) -> None:
    now = (item.item, have(s, item))
    fallen = sum(s.context.counters.get(f"kills:{mob}", 0) for mob in {m for p in item.places for m, _ in p.hunt})
    gone = 0 if q.seen_ms is None else s.now - q.seen_ms
    q.seen_ms = s.now
    if now != q.hunting or fallen != q.fallen or s.foe_is_hurt:
        q.fallen, q.vain_ms = fallen, 0
    elif gone <= PAUSE_MS:
        q.vain_ms += gone
    if now != q.hunting:
        q.hunting, q.fruitless_ms = now, 0
    elif gone <= PAUSE_MS:
        q.fruitless_ms += gone
    limit = s.config.job_quests.next_place_min * 60_000
    if q.fruitless_ms >= limit and len(item.places) > 1:
        q.place[item.item], q.fruitless_ms = q.place.get(item.item, 0) + 1, 0
    elif q.fruitless_ms >= VAIN * limit and not item.quest:
        s.skip(q.label, f"已經 {q.fruitless_ms // 60_000} 分鐘沒有再收集到，但只有{_place(q, item)}有，會繼續打")
