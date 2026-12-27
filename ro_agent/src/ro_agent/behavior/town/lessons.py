"""店員 of Izlude (115,181): for a purchase of one red potion she gives a novice 50 fly wings, and 10 butterfly wings
for the sale of a tin. That is a minute, and the way home for the whole time up to the second job.

rathena npc/re/jobs/novice/academy.txt, Shop Helper#iz: she talks to real novices only (Class == Job_Novice), so it is
now or never.
"""

from __future__ import annotations

from collections.abc import Sequence

from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import goods, talk, travel
from ro_agent.behavior.town.places import Place
from ro_agent.behavior.town.state import FREE_WING, Trip, count
from ro_agent.engine.types import ActionKind, BagItem, Priority, ShopState, SourceRef, Unit

ERRAND, LABEL = "lessons", "新手商店課"
HELPER, DEALER, NOVICE = Place("izlude", (115, 181)), Place("izlude_in", (57, 110)), 0
RED_POTION, TIN = 501, 6426
# Under way: a red potion is to be shown, the tin is to be sold.
WANTS_POTION, WANTS_SALE = 1238, 1240
# What she offers, in the order in which one of them settles the menu.
_LISTEN = ("好，我聽！", "Ok I'll listen!", "我會去做。", "I will do it.")
_NOTHING_MORE = ("沒有", "No")
# The menu with what one may ask her about; the last entry is the practice.
_TOPICS = 4
# Five talks lead to the wings.
MOST_TALKS, MOST_REFUSALS = 8, 3


def due(s: Situation) -> bool:
    town = s.memory.town
    if not s.config.server_features.novice_academy or town.lessons_over or "bag" in s.frame.unread:
        return False
    if s.me.job_id != NOVICE or count(s.frame.bag, FREE_WING):
        return False
    return count(s.frame.bag, RED_POTION) > 0 or bool(s.me.zeny) or bool(_to_sell(s))


def attend(s: Situation, trip: Trip) -> Outcome:
    town, source = s.memory.town, s.where("server_features", "novice_academy")
    # The task shows, and the wings are there, before her last page is closed.
    speaking = town.talk is not None and town.talk.about == ERRAND
    if not speaking and (count(s.frame.bag, FREE_WING) or town.lessons_over):
        return travel.close_windows(s)
    if town.lessons >= MOST_TALKS or town.failed(ActionKind.SHOP_BUY, ActionKind.SHOP_SELL) >= MOST_REFUSALS:
        town.lessons_over = True
        trip.note("沒有領到新手翅膀")
        return travel.close_windows(s)
    under_way = {quest.quest_id for quest in s.frame.quests or ()}
    tin = next((item for item in s.frame.bag if item.item_id == TIN), None)
    buys = WANTS_POTION in under_way and not count(s.frame.bag, RED_POTION)
    if not speaking and (buys or (tin is not None and WANTS_SALE in under_way)):
        return _trade(s, trip, None if buys else tin, source)
    if town.talk is None and (closing := travel.close_windows(s)) is not None:
        return closing
    npc = travel.to_npc(s, HELPER, LABEL, source)
    if not isinstance(npc, Unit):
        return npc
    out = talk.converse(s, npc, ERRAND, _choose, LABEL, source)
    if out is None:
        town.lessons += 1
        town.lessons_over = town.lessons_over or _has_nothing_more(town.talk.asked if town.talk else None)
        town.talk = None
        return Hold(f"{LABEL}：等任務更新")
    return out


def _choose(options: Sequence[str], menus: int) -> int | None:
    texts = [talk.plain(option) for option in options]
    found = next((texts.index(text) for text in _LISTEN if text in texts), None)
    if found is not None:
        return found
    if len(texts) == _TOPICS:
        return _TOPICS - 1
    # 「還有什麼事嗎？」: all of it is over for this novice.
    return 0 if len(texts) == 2 else None


def _has_nothing_more(asked: tuple[int, tuple[str, ...], int] | None) -> bool:
    return asked is not None and len(asked[1]) == 2 and not any(talk.plain(t) in _LISTEN for t in asked[1])


def _to_sell(s: Situation) -> list[BagItem]:
    """The knife and the shirt one begins with: the academy has given better ones."""
    return [move.item for move in goods.to_sell(s) if move.item.category == "equipment"]


def _trade(s: Situation, trip: Trip, tin: BagItem | None, source: SourceRef | None) -> Outcome:
    """``tin``: that is to be sold. None: a potion is to be bought, with the money for something of ours if need be."""
    shop, town = s.frame.shop, s.memory.town
    price = town.prices.get(RED_POTION, 10)
    sale = [tin] if tin is not None else _to_sell(s) if (s.me.zeny or 0) < price else []
    if tin is None and not sale and (s.me.zeny or 0) < price:
        town.lessons_over = True
        return Hold(f"{LABEL}：沒有錢買紅色藥水，先去打怪")
    if shop is None or not shop.open:
        npc = travel.to_npc(s, DEALER, LABEL, source)
        if not isinstance(npc, Unit):
            return npc
        out = talk.converse(s, npc, "lessons:shop", talk.nothing, LABEL, source)
        return out or Halt("shop_missing", f"{DEALER} 的 NPC 沒有開商店")
    if s.waiting(ActionKind.SHOP_BUY, ActionKind.SHOP_SELL, ActionKind.SHOP_OPEN):
        return Hold(f"{LABEL}：等待交易的結果")
    mode = "sell" if sale else "buy"
    if shop.mode == "choose":
        args = {"shop_key": shop.shop_key, "mode": mode}
        return s.intent(ActionKind.SHOP_OPEN, args, Priority.SUPPORT, "開啟商店", LABEL, source)
    if shop.mode != mode:
        return travel.close_windows(s)
    return _sell(s, shop, sale, source) if sale else _buy(s, shop, source)


def _sell(s: Situation, shop: ShopState, sale: list[BagItem], source: SourceRef | None) -> Outcome:
    taken = {row.index for row in shop.sell_rows if row.price}
    items = [
        {"index": i.index, "item_id": i.item_id, "fingerprint": i.fingerprint, "amount": i.amount}
        for i in sale
        if i.index in taken
    ]
    if not items:
        s.memory.town.lessons_over = True
        return Hold(f"{LABEL}：商店不收，先去打怪")
    args = {"shop_key": shop.shop_key, "revision": shop.revision, "items": items}
    label = f"賣出{'、'.join(goods.name_of(s, item) for item in sale)}"
    return s.intent(ActionKind.SHOP_SELL, args, Priority.SUPPORT, label, LABEL, source)


def _buy(s: Situation, shop: ShopState, source: SourceRef | None) -> Outcome:
    row = next((row for row in shop.rows if row.item_id == RED_POTION and row.price > 0), None)
    if row is None:
        s.memory.town.lessons_over = True
        return Hold(f"{LABEL}：商店沒有賣紅色藥水")
    rows = [{"item_id": RED_POTION, "amount": 1, "unit_price": row.price}]
    args = {"shop_key": shop.shop_key, "revision": shop.revision, "items": rows, "max_total": row.price}
    label = "購買紅色藥水 × 1"
    return s.intent(ActionKind.SHOP_BUY, args, Priority.SUPPORT, label, LABEL, source, {"zeny": row.price})
