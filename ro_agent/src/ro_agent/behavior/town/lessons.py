"""店員 of Izlude (115,181): for a purchase of one red potion she gives a novice 50 fly wings, and 10 butterfly wings
for the sale of a tin. That is a minute, and the way home for the whole time up to the second job.

rathena npc/re/jobs/novice/academy.txt, Shop Helper#iz: she talks to real novices only (Class == Job_Novice), so it is
now or never.
"""

from __future__ import annotations

from collections.abc import Sequence

from ro_agent.behavior.situation import Hold, Outcome, Situation
from ro_agent.behavior.town import counter, goods, talk, travel
from ro_agent.behavior.town.money import For
from ro_agent.behavior.town.places import Place
from ro_agent.behavior.town.state import Trip, count
from ro_agent.engine.types import BagItem, ShopState, SourceRef, Unit
from ro_agent.rules.bag import FREE_BUTTERFLY_WING

ERRAND, LABEL = "lessons", "新手商店課"
HELPER, DEALER, NOVICE = Place("izlude", (115, 181)), Place("izlude_in", (57, 110)), 0
RED_POTION, TIN = 501, 6426
# Under way: a red potion is to be shown, the tin is to be sold.
WANTS_POTION, WANTS_SALE = 1238, 1240
# What she offers, in the order in which one of them settles the menu. The last is the practice, among the things that
# one may ask her about. Seen live: once the client had Chinese for that menu as well, no novice got the wings.
LISTEN = ("好，我聽！", "Ok I'll listen!", "我會去做。", "I will do it.", "體驗訓練。", "Experience training.")
# "Anything else?": beside the other answer, for the client has many words for a bare "No".
MORE = ("有，還有很多。", "Yes, there are lot.")
# Five talks lead to the wings.
MOST_TALKS, MOST_REFUSALS = 8, 3


def due(s: Situation) -> bool:
    town = s.memory.town
    if not s.config.server_features.novice_academy or town.lessons_over or "bag" in s.frame.unread:
        return False
    if s.me.job_id != NOVICE or count(s.frame.bag, FREE_BUTTERFLY_WING):
        return False
    return count(s.frame.bag, RED_POTION) > 0 or bool(s.me.zeny) or bool(_to_sell(s))


def attend(s: Situation, trip: Trip) -> Outcome:
    town, source = s.memory.town, s.where("server_features", "novice_academy")
    # The task shows, and the wings are there, before her last page is closed.
    speaking = town.talk is not None and town.talk.about == ERRAND
    if not speaking and (count(s.frame.bag, FREE_BUTTERFLY_WING) or town.lessons_over):
        return talk.close_windows(s)
    if town.lessons >= MOST_TALKS or counter.refused(s, MOST_REFUSALS, *counter.TRADING) is not None:
        town.lessons_over = True
        trip.note("沒有領到新手翅膀")
        return talk.close_windows(s)
    under_way = {quest.quest_id for quest in s.frame.quests or ()}
    tin = next((item for item in s.frame.bag if item.item_id == TIN), None)
    buys = WANTS_POTION in under_way and not count(s.frame.bag, RED_POTION)
    if not speaking and (buys or (tin is not None and WANTS_SALE in under_way)):
        return _trade(s, trip, None if buys else tin, source)
    if town.talk is None and (closing := talk.close_windows(s)) is not None:
        return closing
    npc = travel.to_npc(s, HELPER, LABEL, source)
    if not isinstance(npc, Unit):
        return npc
    out = talk.converse(s, npc, ERRAND, _choose, LABEL, source)
    if out is None:
        town.lessons += 1
        town.lessons_over = town.lessons_over or _is_over(town.talk.asked[1] if town.talk and town.talk.asked else ())
        town.talk = None
        return Hold(f"{LABEL}：等任務更新")
    return out


def _choose(options: Sequence[str], menus: int) -> int | None:
    texts = [talk.plain(option) for option in options]
    found = next((texts.index(text) for text in LISTEN if text in texts), None)
    return found if found is not None or not _is_over(texts) else 1 - next(texts.index(t) for t in MORE if t in texts)


def _is_over(options: Sequence[str]) -> bool:
    """She has nothing more for this novice, and asks whether there is anything else."""
    return len(options) == 2 and any(talk.plain(option) in MORE for option in options)


def _to_sell(s: Situation) -> list[BagItem]:
    """The knife and the shirt one begins with: the academy has given better ones."""
    return [move.item for move in goods.to_sell(s) if move.item.category == "equipment"]


def _trade(s: Situation, trip: Trip, tin: BagItem | None, source: SourceRef | None) -> Outcome:
    """``tin``: that is to be sold. None: a potion is to be bought, with the money for something of ours if need be."""
    town = s.memory.town
    price = town.prices.get(RED_POTION, 10)
    if tin is None and goods.budget(s, For.LESSON) < price <= (s.me.zeny or 0):
        town.lessons_over = True
        return Hold(f"{LABEL}：花費上限不夠買紅色藥水，先去打怪")
    sale = [tin] if tin is not None else _to_sell(s) if (s.me.zeny or 0) < price else []
    if tin is None and not sale and (s.me.zeny or 0) < price:
        town.lessons_over = True
        return Hold(f"{LABEL}：沒有錢買紅色藥水，先去打怪")
    # Whose window it is does not matter to her: a potion is a potion.
    shop = counter.window(s, counter.SELL if sale else counter.BUY, LABEL, LABEL, source, ours=True)
    if isinstance(shop, ShopState):
        return _sell(s, shop, sale, source) if sale else _buy(s, shop, source)
    if shop is not None:
        return shop
    npc = travel.to_npc(s, DEALER, LABEL, source)
    return counter.speak(s, npc, DEALER, "lessons:shop", LABEL, source) if isinstance(npc, Unit) else npc


def _sell(s: Situation, shop: ShopState, sale: list[BagItem], source: SourceRef | None) -> Outcome:
    pays = counter.offers(shop)
    moves = [counter.Move(item, item.amount, goods.name_of(s, item)) for item in sale if pays.get(item.index)]
    if not moves:
        s.memory.town.lessons_over = True
        return Hold(f"{LABEL}：商店不收，先去打怪")
    return counter.sell(s, shop, moves, f"賣出{'、'.join(move.label for move in moves)}", LABEL, source)


def _buy(s: Situation, shop: ShopState, source: SourceRef | None) -> Outcome:
    row = counter.ware(shop, RED_POTION)
    if row is None or row.price > goods.budget(s, For.LESSON):
        s.memory.town.lessons_over = True
        return Hold(f"{LABEL}：{'商店沒有賣紅色藥水' if row is None else f'紅色藥水要 {row.price:,} Zeny，買不起'}")
    potion = counter.Purchase(RED_POTION, 1, row.price, "紅色藥水")
    return counter.buy(s, shop, [potion], "購買紅色藥水 × 1", LABEL, source)
