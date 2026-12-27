"""Off the island of the Doram (265 §5.12): the ship costs 200 Zeny, and a new Doram has none. So it hunts beside the
place where it began, sells what that brought to the dealer of the town, and sails. All else waits for the mainland:
nothing in the settings is of use here, neither the storage nor the shops nor the routes."""

from __future__ import annotations

from collections.abc import Sequence

from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import departure, talk, travel
from ro_agent.behavior.town.places import Place
from ro_agent.config.routes import STRANDED
from ro_agent.engine.types import ActionKind, BagItem, Priority, ShopState, Unit
from ro_agent.rules import far_star

# So many pieces are worth the way to the dealer: most of them bring 3 Zeny or more, which makes the fare.
PIECES = 40
# More at each time that they did not.
MORE = 20
# Kinds of things in one sale.
MOST = 10
SHOP_MS = 5_000


def step(s: Situation) -> Outcome:
    town = s.memory.town
    if not far_star.is_there(s.me.map):
        return _landed(s)
    if _belongs_here(s):
        return None
    if s.me.zeny is None or "bag" in s.frame.unread:
        return Hold("讀不到 Zeny 或背包，等待更新")
    # Every errand is one for the mainland.
    town.trip = town.job = None
    # Here is where we were born, and where we wake up again until a Kafra of the mainland has saved us.
    town.saved_elsewhere, town.save_asked = True, False
    fare = far_star.fare(s.me.job_id)
    shop = s.frame.shop
    if shop is not None and shop.open:
        return _sell(s, shop)
    if not s.safe:
        return None
    if s.me.zeny >= fare:
        return _talk(s, far_star.SAILOR, far_star.TO_IZLUDE, f"搭船到依斯魯得（{fare} Zeny）", "warper")
    if town.voyage.selling or _pieces(s) >= PIECES + MORE * town.voyage.sales:
        town.voyage.selling = True
        return _talk(s, far_star.DEALER, far_star.SELL, f"賣掉撿來的東西，湊 {fare} Zeny 的船票", "dealer")
    if s.profile.training is None:
        return Halt("no_fare", f"離開羅札納的船票要 {fare} Zeny，現在只有 {s.me.zeny}，請先在附近打怪賺到再按 F1")
    # behavior/routes takes it from here: the ground of the castaways.
    town.stranded = True
    return None


def stuck(s: Situation) -> bool:
    """No trip leads home from here, and none is begun."""
    return far_star.is_there(s.me.map) and not _belongs_here(s)


def _belongs_here(s: Situation) -> bool:
    """The player's own plan for these maps."""
    ground = s.config.lock_map.map
    return s.profile.training is None and (ground is None or far_star.is_there(ground))


def _landed(s: Situation) -> Outcome:
    town, plan = s.memory.town, s.profile.training
    if plan is None or plan.current is None or not plan.current.endswith(STRANDED):
        return None
    if not far_star.is_there(s.config.lock_map.map) or town.trip is not None:
        return None
    town.stranded = False
    return departure.start(s, "refit", "離開羅札納了，先整備再去練功")


def _pieces(s: Situation) -> int:
    return sum(item.amount for item in _goods(s))


def _goods(s: Situation) -> list[BagItem]:
    """The game lets nobody sell a card for us."""
    return [i for i in s.frame.bag if i.category == "material" and not i.favorite and i.amount > 0]


def _talk(s: Situation, cell: tuple[int, int], wanted: Sequence[str], label: str, about: str) -> Outcome:
    town, place = s.memory.town, Place(far_star.TOWN, cell)
    if town.talk is None or town.talk.about != about:
        if (out := travel.go(s, place, travel.NPC_CELLS, label, "NPC 在那裡", None)) is not None:
            return out
    npc = travel.to_npc(s, place, label, None)
    if not isinstance(npc, Unit):
        return npc

    def choose(options: Sequence[str], menus: int) -> int | None:
        texts = [talk.plain(option) for option in options]
        return next((at for at, text in enumerate(texts) if text.startswith(tuple(wanted))), None)

    out = talk.converse(s, npc, about, choose, label, None)
    if out is None and town.talk is not None and s.now - town.talk.last_ms < SHOP_MS:
        return Hold(f"{label}：等待換圖或商店打開")
    if out is None:
        town.talk = None
        return Hold(f"{label}：沒有結果，再說一次")
    return out


def _sell(s: Situation, shop: ShopState) -> Outcome:
    town = s.memory.town
    if s.waiting(ActionKind.SHOP_SELL):
        return Hold("等待賣出的結果")
    prices = {row.index: row.price for row in shop.sell_rows}
    items = [
        {"index": i.index, "item_id": i.item_id, "fingerprint": i.fingerprint, "amount": i.amount}
        for i in _goods(s)
        if prices.get(i.index)
    ]
    if refused := town.failed(ActionKind.SHOP_SELL):
        # Something among them is not for sale: one by one, each once.
        items = items[refused - 1 : refused]
    if shop.mode == "sell" and len(items) <= MOST:
        # This is the last of it. The game closes the shop after a sale.
        town.voyage.sales += town.voyage.selling
        town.voyage.selling, town.talk = False, None
    if shop.mode != "sell" or not items:
        town.failures.pop(ActionKind.SHOP_SELL, None)
        return travel.close_windows(s)
    args = {"shop_key": shop.shop_key, "revision": shop.revision, "items": items[:MOST]}
    return s.intent(ActionKind.SHOP_SELL, args, Priority.SUPPORT, "賣掉撿來的東西", "湊船票", None)
