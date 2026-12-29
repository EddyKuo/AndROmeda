"""The wing home is bought in the town where we are, when we came without one. Seen live: a hunter with 1,184 Zeny on
foot from the trial in Payon to Prontera, 135 seconds, past a dealer who asks 1,000 for the wing; others walked home
from Hugel after they had rented their falcon."""

from __future__ import annotations

from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import counter, goods, talk, travel, warper
from ro_agent.behavior.town.places import Place
from ro_agent.behavior.town.state import wings_home
from ro_agent.engine.types import ShopState, Unit
from ro_agent.rules.bag import BUTTERFLY_WING

ABOUT, LABEL = "wing home", "回程要用蝴蝶翅膀，先在這裡買"
# The tool dealers of the towns that lie far from the free warper, by the maps from which one of them is near (rathena
# npc/merchants/shops.txt and npc/re/merchants/shops.txt; presets/towns.json has the same places).
SHOPS: dict[str, Place] = {
    here: Place(name, cell)
    for maps, name, cell in (
        ("payon payon_in01 payon_in03", "payon", (159, 96)),
        ("pay_arche payon_in02", "payon_in02", (87, 34)),
        ("geffen geffen_in", "geffen_in", (77, 167)),
        ("alberta alberta_in", "alberta_in", (182, 97)),
        ("aldebaran aldeba_in", "aldeba_in", (94, 56)),
        ("yuno yuno_in01 yuno_in02 yuno_in03 yuno_in04 yuno_in05", "yuno", (218, 97)),
        ("lighthalzen lhz_in01 lhz_in02 lhz_in03", "lhz_in02", (31, 145)),
        ("einbech", "ein_in01", (189, 15)),
        ("comodo cmd_in01", "cmd_in01", (79, 182)),
        ("umbala um_in", "um_in", (104, 124)),
        ("hugel hu_in01", "hu_in01", (241, 368)),
        ("rachel ra_in01", "ra_in01", (257, 269)),
        ("veins ve_in", "ve_in", (243, 303)),
        ("moc_ruins", "moc_ruins", (114, 63)),
        # Beyond the sea, where no portal leads home from.
        ("amatsu ama_in01 ama_in02", "ama_in01", (24, 30)),
        ("ayothaya ayo_in01 ayo_in02", "ayo_in01", (18, 182)),
        ("brasilis bra_in01", "brasilis", (252, 257)),
        ("gonryun gon_in", "gonryun", (147, 84)),
        ("louyang lou_in01 lou_in02", "lou_in02", (239, 176)),
        ("moscovia mosk_in", "mosk_in", (21, 254)),
        ("dewata dew_in01", "dewata", (182, 164)),
        ("malaya ma_in01", "ma_in01", (22, 23)),
        ("malangdo mal_in01 mal_in02", "malangdo", (232, 163)),
        ("mora", "mora", (100, 118)),
        ("dicastes01 dic_in01", "dic_in01", (238, 107)),
        ("harboro1 har_in01", "har_in01", (34, 84)),
        ("tur_dun01", "tur_dun01", (158, 54)),
    )
    for here in maps.split()
}
# Fewer than for the supplies of a trip: without it we walk.
MOST_REFUSALS = 2
# Of one wing, as the game counts it: tenths.
WEIGHT = 50
# What the loot should bring beyond the price, for its worth is only reckoned.
SPARE_ZENY = 300
# The window follows the talk within this time. After a dealer had none to sell he is not asked again for so long.
OPEN_MS, AGAIN_MS = 5_000, 600_000
# From the last word with the dealer to the end of the purchase, at most.
DEAL_MS = 20_000


def buy(s: Situation, goal: Place | None = None) -> Outcome:
    """None: we have one, or none is to be had here. ``goal``: this dealer, wherever he is (way_out)."""
    town, shop, here = s.memory.town, s.frame.shop, s.here
    ours = town.wing_deal_ms is not None and s.now - town.wing_deal_ms < DEAL_MS
    if wings_home(s.frame.bag):
        return talk.close_windows(s) if ours and shop is not None and shop.open else None
    place = goal or SHOPS.get(here)
    if s.trade_in_doubt:
        # Seen live: the purchase was held back, the shop closed and opened again, five times a second.
        return _give_up(s, "上一筆交易的結果不明，對帳前不買") if ours or goal is not None else None
    if goal is None and (_in_vain(s, here) or s.attackers or not (_is_far_off(s) or _pays_off(s))):
        return None
    if place is None:
        return None
    if counter.refused(s, MOST_REFUSALS, *counter.TRADING) is not None:
        return _give_up(s, "商店不肯賣")
    price = goods.wing_price(s)
    if goods.budget(s) < price and not brings(s, price):
        return _give_up(s, "錢不夠") if goal is not None else None
    sells = goods.budget(s) < price or no_room(s)
    window = counter.window(s, counter.SELL if sells else counter.BUY, LABEL, LABEL, None, ours=ours)
    if isinstance(window, ShopState):
        return _sale(s, window) if sells else _purchase(s, window)
    if window is not None:
        return window
    # On foot and by the door: neither the wing nor the warper is meant here.
    if (out := travel.go(s, place, travel.NPC_CELLS, LABEL, "從這裡走回去要好幾分鐘", None)) is not None:
        return _give_up(s, out.reason) if isinstance(out, Halt) else out
    npc = travel.npc_there(s, place, LABEL)
    if isinstance(npc, Halt):
        return _give_up(s, npc.reason)
    if not isinstance(npc, Unit):
        return npc
    town.wing_deal_ms = s.now
    out = counter.speak(s, npc, place, ABOUT, LABEL, None, patience_ms=OPEN_MS)
    if isinstance(out, Halt) and out.code == "shop_missing":
        return _give_up(s, "NPC 沒有開商店")
    return out


def at_the_counter(s: Situation) -> Outcome:
    """Before all who close a window that they do not know. None: it is not ours."""
    town, shop = s.memory.town, s.frame.shop
    ours = town.wing_deal_ms is not None and s.now - town.wing_deal_ms < DEAL_MS
    return buy(s) if ours and shop is not None and shop.open else None


def _in_vain(s: Situation, here: str) -> bool:
    last = s.memory.town.no_wing_shop
    return last is not None and last[0] == here and s.now - last[1] < AGAIN_MS


def _pays_off(s: Situation) -> bool:
    """A wing leads to where the free warper is, and he goes on from there."""
    service = s.config.town_service
    if not service.enabled or service.save_map is None or not s.config.server_features.tw_warper:
        return False
    home = s.label("map", service.save_map).casefold()
    return goods.lacks_the_wing(s) and home in warper.NEAR and not s.memory.town.saved_elsewhere


def _is_far_off(s: Situation) -> bool:
    """At the counter where way_out has led us."""
    return s.memory.town.way_out is not None


def no_room(s: Situation) -> bool:
    """Nobody buys anything above the weight limit: first something has to go."""
    return s.me.weight is not None and s.me.max_weight is not None and s.me.weight + WEIGHT > s.me.max_weight


def brings(s: Situation, price: int) -> bool:
    """What the bag brings pays for it."""
    return goods.sells(s) and goods.worth(s) >= price + SPARE_ZENY


def _purchase(s: Situation, shop: ShopState) -> Outcome:
    row = counter.ware(shop, BUTTERFLY_WING)
    if row is None or row.price > goods.budget(s):
        return _give_up(s, "這家沒有賣" if row is None else f"要 {row.price:,} Zeny")
    wing = counter.Purchase(BUTTERFLY_WING, 1, row.price, "蝴蝶翅膀")
    return counter.buy(s, shop, [wing], "購買蝴蝶翅膀 × 1", LABEL, None)


def _sale(s: Situation, shop: ShopState) -> Outcome:
    pays = counter.offers(shop)
    moves = [move for move in goods.to_sell(s) if pays.get(move.item.index)]
    if not moves:
        return _give_up(s, "商店不收身上的東西")
    return counter.sell(s, shop, moves, "賣掉撿來的東西", LABEL, None)


def _give_up(s: Situation, why: str) -> Hold:
    town = s.memory.town
    town.no_wing_shop, town.talk, town.wing_deal_ms = (s.here, s.now), None, None
    counter.forget(s)
    s.skip("蝴蝶翅膀", f"{why}，用走的回去", None)
    return Hold(f"在這裡買不到蝴蝶翅膀（{why}），用走的回去")
