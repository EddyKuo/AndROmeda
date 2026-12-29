"""An alchemist makes potions of the herbs he has found (behavior/town/brews.py says which and how many): the skill
opens a list, and one of it is picked (266 §15). In town, before potions are bought.

The guide, bowls and bottles are to be had in two far towns only. So many are bought at once, and only when the herbs
that lie there pay for them and for the way."""

from __future__ import annotations

from collections.abc import Sequence

from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import brews, counter, gear_goals, goods, identify, outfitting, talk, travel, worktable
from ro_agent.behavior.town.money import For
from ro_agent.behavior.town.places import Place
from ro_agent.behavior.town.state import Trip, count, wings_home
from ro_agent.engine.types import ActionKind, Priority, ShopState, SourceRef, Unit
from ro_agent.rules import brewing
from ro_agent.rules.bag import OVERWEIGHT_PCT
from ro_agent.rules.brewing import BOTTLE, BOWL, GUIDE, NAMES, PHARMACY
from ro_agent.rules.first_jobs import STORAGE_LEVEL

ERRAND, TOOLS = "brew", "brew_tools"
KIND = "produce"
LABEL = "製作藥水"
# The only shop that has bottles (rathena npc/re/merchants/Dealer_Update.txt), and the one who sells the others in a
# talk (npc/merchants/alchemist.txt).
GLAZIER, DEALER = Place("geffen_in", (171, 123)), Place("alde_alche", (24, 188))
TOWNS = {BOTTLE: ("geffen", GLAZIER), BOWL: ("aldebaran", DEALER), GUIDE: ("aldebaran", DEALER)}
PRICES = {BOTTLE: brewing.BOTTLE_ZENY, BOWL: brewing.BOWL_ZENY, GUIDE: brewing.GUIDE_ZENY}
# What is answered to him, one menu after the other.
ANSWERS = {
    BOWL: (("購買材料。", "Purchase materials."), ("藥缽 - 8 Zeny", "Medicine Bowl - 8 Zeny")),
    GUIDE: (
        ("購買製作說明書。", "Purchase a production manual."),
        ("一般藥水製作說明書", "Potion Creation Guide"),
        ("購買。", "Purchase."),
    ),
}
# So many at least and at most: each weighs next to nothing, and the next time saves the way.
LEAST, MOST = 100, 300
# Weight of a bowl with a bottle.
PAIR = 20
# Each of the two towns takes so many minutes there and back, and costs a wing.
MINUTES, WAY_ZENY = 2, 1_500
# After the talk the bag shows what we have paid for within this time.
SHOWN_MS = 3_000
MAX_REFUSALS, MAX_VISITS = 2, 3
# From the shop back to the storage for herbs, and with the potions to the shop again: so many minutes, so often.
BACK_MINUTES, MOST_BACK = 1.5, 3
SHUT_MS = 60 * 60_000


# --- making them ---------------------------------------------------------------------------------


def due(s: Situation) -> bool:
    if not brews.is_on(s):
        return False
    under_way = s.memory.town.bench.asked_ms is not None or s.waiting(ActionKind.MAKE) is not None
    return under_way or bool(brews.plan(s).now)


def step(s: Situation, trip: Trip) -> Outcome:
    if (out := worktable.wait(s, PHARMACY, LABEL)) is not None:
        return out
    known, now = brews.skill(s), brews.plan(s).now
    if known is None or not now:
        if s.now < s.memory.town.bench.off_ms:
            trip.note(f"沒有做完藥水：{s.memory.town.bench.why}")
        return None
    out = identify.ready(s, LABEL, _source(s))
    if isinstance(out, Halt):
        trip.note(f"沒有做藥水：{out.reason}")
        return None
    wanted = "、".join(f"{NAMES[item]} × {n}" for item, n in now.items())
    return out or worktable.use(s, known, LABEL, f"藥草夠做{wanted}", _source(s))


def goes_back(s: Situation, trip: Trip) -> bool:
    """Whoever comes to town is heavy, so there is no room for herbs and potions before the loot is sold. Seen live: 60
    blue herbs, the guide, bowls and bottles lay in the storage, and the trip was over."""
    if not trip.done >= {"shop", "storage"} or trip.back_for_herbs >= MOST_BACK or trip.tools is not None:
        return False
    plan = brews.plan(s) if brews.is_on(s) else brews.NOTHING
    ready = plan.ready if plan.fetch and not trip.refused.get(ActionKind.STORAGE_TAKE) else {}
    return bool(ready) and brews.worth(s, ready) >= gear_goals.income(s) * BACK_MINUTES / 60 + WAY_ZENY


def go_back(trip: Trip) -> None:
    trip.back_for_herbs += 1
    trip.done -= {"storage", "shop", ERRAND}


def answer(s: Situation) -> Outcome:
    """The open list. What it does not have to do with us, fletching.answer closes."""
    made = s.frame.make_list
    if made is None or made.kind != KIND or not brews.is_on(s):
        return None
    if s.waiting(ActionKind.MAKE, ActionKind.MAKE_CANCEL):
        return Hold(f"{LABEL}：等待結果")
    brew = brews.best_of(s, made.items)
    if brew is None:
        return None
    pct, profit = round(100 * brews.chance(s, brew)), round(brews.gain(s, brew))
    why = f"成功率 {pct}%，比直接賣藥草平均多賺 {profit:,} Zeny"
    label, cost = f"做{NAMES[brew.makes]}", {f"item:{BOTTLE}": 1}
    out = s.intent(ActionKind.MAKE, {"item": brew.makes}, Priority.SUPPORT, label, why, _source(s), cost)

    def note(memory: Memory) -> None:
        if (trip := memory.town.trip) is not None:
            trip.brewed += 1

    return s.once_sent(out, note)


def _source(s: Situation) -> SourceRef | None:
    return s.profile.where("items", "craft", "brew")


# --- what it takes -------------------------------------------------------------------------------


def look_first(s: Situation, trip: Trip) -> bool:
    """Nobody has seen yet whether there are herbs in the storage. Once in a run."""
    return brews.is_on(s) and s.memory.town.wardrobe is None and not trip.stored


def is_away(trip: Trip) -> bool:
    """On the way to the shops, there, or not yet back."""
    return trip.tools is not None


def is_short(s: Situation, trip: Trip) -> bool:
    return is_away(trip) or bool(_order(s))


def _order(s: Situation) -> dict[int, int]:
    """How many of each to buy. Empty: we have enough, or it is not worth the way yet."""
    town, quest = s.config.town_service, s.memory.quest
    if not brews.is_on(s) or s.now < s.memory.town.bench.off_ms or s.memory.town.shut.why_not(TOOLS, s.now):
        return {}
    if s.memory.town.wardrobe is None and town.auto_storage and town.storage_npc and s.knows_basics(STORAGE_LEVEL):
        # Some may lie there.
        return {}
    if quest.foe is not None or quest.hurry is not None or not outfitting.can_go_far(s):
        return {}
    room = (s.me.max_weight or 0) * OVERWEIGHT_PCT // 100 - (s.me.weight or 0)
    tries = brews.waiting(s, min(MOST, room // PAIR))
    lacks = brews.missing(s, sum(tries.values())) if tries else {}
    if not lacks:
        return {}
    order = {item: 1 if item == GUIDE else min(MOST, max(LEAST, -(-n // 100) * 100)) for item, n in lacks.items()}
    towns = list(dict.fromkeys(TOWNS[item][0] for item in order))
    cost = sum(PRICES[item] * n for item, n in order.items())
    way = len(towns) * max(WAY_ZENY, gear_goals.income(s) * MINUTES / 60 + WAY_ZENY)
    brings = brews.worth(s, tries) - brews.worth(s, brews.possible(s))
    if brings < way + (brewing.GUIDE_ZENY if GUIDE in order else 0):
        return {}
    if cost > min(goods.budget(s, For.PURCHASE), goods.budget(s, For.FARE)):
        return {}
    # Each way home takes a wing. With one only, the other town is for the next trip.
    near = towns[: wings_home(s.frame.bag)]
    return {item: n for item, n in order.items() if TOWNS[item][0] in near}


def shop(s: Situation, trip: Trip) -> Outcome:
    """None: we have it all, or it came to nothing. Never a reason to stop: the herbs keep."""
    if trip.tools is None:
        # How many there are to be in the bag then.
        trip.tools = {item: count(s.frame.bag, item) + n for item, n in _order(s).items()}
    # The bottles first and the dear guide last: without the others it is of no use.
    for item in (BOTTLE, BOWL, GUIDE):
        if item not in trip.tools:
            continue
        lacking = trip.tools[item] - count(s.frame.bag, item)
        if lacking <= 0 and not _still_talking(s):
            del trip.tools[item]
            s.memory.town.talk = None
            continue
        out = _bottles(s, trip, lacking) if item == BOTTLE else _ask_for(s, item, lacking)
        if not isinstance(out, Halt):
            return out
        s.memory.town.shut.put_off(TOOLS, until_ms=s.now + SHUT_MS)
        trip.note(f"沒買到{NAMES[item]}：{out.reason}")
        s.memory.town.talk = None
        trip.tools = {}
    out = outfitting.homewards(s)
    if out is None:
        trip.tools = None
        # The errands of this round are written down already: a new round begins with the storage, for the herbs.
        go_back(trip)
        return Hold("做藥水的材料帶回來了，到倉庫拿藥草")
    return out


def _still_talking(s: Situation) -> bool:
    """He says thank you, and that page has to be closed too."""
    return s.frame.dialog is not None and s.frame.dialog.open and talk.with_ours(s)


def _bottles(s: Situation, trip: Trip, many: int) -> Outcome:
    town, place = s.memory.town, GLAZIER
    label, source = f"買{NAMES[BOTTLE]}", _source(s)
    if (why := counter.refused(s, MAX_REFUSALS, ActionKind.SHOP_BUY, ActionKind.SHOP_OPEN)) is not None:
        return Halt("refused", why)
    window = counter.window(s, counter.BUY, label, LABEL, source, ours=trip.trading == TOOLS)
    if isinstance(window, ShopState):
        row = counter.ware(window, BOTTLE)
        if row is None or row.price > 2 * brewing.BOTTLE_ZENY:
            return Halt("not_sold", "商店沒有賣，或變貴了")
        bottles = [counter.Purchase(BOTTLE, many, row.price, NAMES[BOTTLE])]
        return counter.buy(s, window, bottles, label, "一瓶藥水用一個", source)
    if window is not None:
        return window
    if (out := outfitting.to_the_town(s, TOWNS[BOTTLE][0], place)) is not None:
        return out
    npc = travel.to_npc(s, place, label, source)
    if not isinstance(npc, Unit):
        return npc
    if town.talk is None:
        trip.fittings += 1
        if trip.fittings > MAX_VISITS:
            return Halt("shop_missing", f"{place} 的商店開了 {MAX_VISITS} 次還沒買成")
    trip.trading = TOOLS
    return counter.speak(s, npc, place, TOOLS, label, source)


def _ask_for(s: Situation, item: int, many: int) -> Outcome:
    """In a talk, once: nobody pays him again when nothing shows for it."""
    town, label, source = s.memory.town, f"買{NAMES[item]}", _source(s)
    name, place = TOWNS[item]
    if (out := talk.close_windows(s) or outfitting.to_the_town(s, name, place)) is not None:
        return out
    npc = travel.to_npc(s, place, label, source)
    if not isinstance(npc, Unit):
        return npc
    about = f"{TOOLS}:{item}"
    if (
        out := talk.converse(s, npc, about, _answers(s, ANSWERS[item]), label, source, number=max(1, many))
    ) is not None:
        return out
    assert town.talk is not None
    if s.now - town.talk.last_ms < SHOWN_MS:
        return Hold(f"{label}：等東西進背包")
    return Halt("not_sold", "話說完了，背包裡沒有看到，不再付一次")


def _answers(s: Situation, wanted: Sequence[Sequence[str]]) -> talk.Chooser:
    """By the words on the screen, or by those that the server has sent."""

    def choose(options: Sequence[str], menus: int) -> int | None:
        sent = s.frame.dialog.server_options if s.frame.dialog is not None else ()
        for shown in (options, sent) if menus < len(wanted) else ():
            found = [i for i, option in enumerate(shown) if talk.plain(option) in wanted[menus]]
            if len(found) == 1:
                return found[0]
        return None

    return choose
