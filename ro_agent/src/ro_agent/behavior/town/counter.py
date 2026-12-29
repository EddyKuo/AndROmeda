"""At the counter of a shop: to speak to the dealer, to say whether we sell or buy, and to hand over the list.

What is traded and for how much, how we get there, and what comes after a refusal is up to who came: the supplies
(errands), gear (outfitting), the wing home (wing_shops), the lesson of a novice (lessons). That a trade whose result is
not known is never sent again is seen to by ledger, and by the planner for those who trade outside of a trip.
"""

from __future__ import annotations

from collections.abc import Mapping, Sequence
from dataclasses import dataclass

from ro_agent.behavior.situation import Halt, Hold, Situation
from ro_agent.behavior.town import talk
from ro_agent.behavior.town.places import Place
from ro_agent.engine.types import ActionKind, BagItem, Intent, Priority, ShopRow, ShopState, SourceRef, Unit

TRADING = (ActionKind.SHOP_BUY, ActionKind.SHOP_SELL, ActionKind.SHOP_OPEN)
SELL, BUY = "sell", "buy"


@dataclass(frozen=True, slots=True)
class Move:
    """Something of ours that is to be sold, or put away."""

    item: BagItem
    amount: int
    label: str


@dataclass(frozen=True, slots=True)
class Purchase:
    item_id: int
    amount: int
    price: int
    label: str


def window(
    s: Situation, mode: str, label: str, why: str, source: SourceRef | None, *, ours: bool
) -> ShopState | Intent | Hold | Halt | None:
    """The window of the shop, to sell or to buy in. None: there is none yet, and nothing in the way of going there.
    ``ours``: the one that is open now belongs to this visit."""
    shop, storage = s.frame.shop, s.frame.storage
    if shop is None or not shop.open:
        return talk.close_windows(s) if storage is not None and storage.open else None
    if not ours:
        return talk.close_windows(s)
    if s.waiting(*TRADING):
        return Hold(f"{label}：等待交易的結果")
    if shop.mode == "choose":
        args = {"shop_key": shop.shop_key, "mode": mode}
        return s.intent(ActionKind.SHOP_OPEN, args, Priority.SUPPORT, "開啟商店", why, source)
    return shop if shop.mode == mode else talk.close_windows(s)


def speak(
    s: Situation,
    npc: Unit,
    place: Place,
    about: str,
    label: str,
    source: SourceRef | None,
    *,
    entry: int | None = None,
    patience_ms: int = 0,
) -> Intent | Hold | Halt:
    """Until the window opens. ``entry``: which one of his menu does that; it may take ``patience_ms`` from then on."""
    choose = talk.nothing if entry is None else talk.entry(entry)
    if (out := talk.converse(s, npc, about, choose, label, source)) is not None:
        return out
    last = s.memory.town.talk
    if last is not None and s.now - last.last_ms < patience_ms:
        # The script closes the dialog first.
        return Hold(f"{label}：等商店打開")
    return Halt("shop_missing", f"{place}的 NPC 沒有開商店")


def refused(s: Situation, most: int, *kinds: ActionKind) -> str | None:
    """Why, once he has refused so often. All is forgotten with that: the next dealer has refused nothing yet."""
    town = s.memory.town
    if town.failed(*kinds) < most:
        return None
    why = next(town.failures[kind][1] for kind in kinds if kind in town.failures)
    forget(s)
    return why


def forget(s: Situation) -> None:
    for kind in TRADING:
        s.memory.town.failures.pop(kind, None)


def ware(shop: ShopState, item_id: int) -> ShopRow | None:
    """None: he does not have it, or no more of it."""
    return next((r for r in shop.rows if r.item_id == item_id and r.price > 0 and (r.stock is None or r.stock)), None)


def offers(shop: ShopState) -> Mapping[int | None, int | None]:
    """What he pays, by the place in the bag. Not in it: he does not take it."""
    return {row.index: row.price for row in shop.sell_rows}


def buy(
    s: Situation, shop: ShopState, wanted: Sequence[Purchase], label: str, why: str, source: SourceRef | None
) -> Intent:
    total = sum(p.amount * p.price for p in wanted)
    rows = [{"item_id": p.item_id, "amount": p.amount, "unit_price": p.price} for p in wanted]
    # He may have gone up since: then the game buys nothing.
    args = {"shop_key": shop.shop_key, "revision": shop.revision, "items": rows, "max_total": total}
    return s.intent(ActionKind.SHOP_BUY, args, Priority.SUPPORT, label, why, source, {"zeny": total})


def sell(
    s: Situation, shop: ShopState, moves: Sequence[Move], label: str, why: str, source: SourceRef | None
) -> Intent:
    rows = [move.item.args(move.amount) for move in moves]
    args = {"shop_key": shop.shop_key, "revision": shop.revision, "items": rows}
    return s.intent(ActionKind.SHOP_SELL, args, Priority.SUPPORT, label, why, source)
