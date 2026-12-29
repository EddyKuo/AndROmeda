"""What was on its way when the game went down, or ended while we could not hear how. Nobody will ever answer for it,
and its lock would be held for the rest of the run: no potion, no spell, no trade any more. The character tells, as it
does for the client after a new login (plugin_host_actions.cpp ``reconcile``, whose rules these are)."""

from __future__ import annotations

from dataclasses import replace

from ro_agent.behavior.situation import Halt, Outcome, Situation
from ro_agent.behavior.town import goods
from ro_agent.behavior.town.bank import BANKING
from ro_agent.behavior.town.ledger import amounts_of
from ro_agent.behavior.town.state import Snapshot, TownMemory, items_of
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.reasons import has_no_answer
from ro_agent.engine.ticket_book import PAID, lock_group
from ro_agent.engine.types import ActionKind, Ticket
from ro_agent.engine.words import ACTIONS

# What the character has may still be on its way for so long; the client waits for three seconds. Sooner than a trip
# gives up a trade (town/ledger.py LOST_MS), so that it goes on from there.
FRESH_MS = 10_000
# These have a better proof: the balance (job_quest/leave.py), the stats and the skills (growth.py).
ELSEWHERE = (*BANKING, ActionKind.ALLOCATE_STAT, ActionKind.ALLOCATE_SKILL)
# The argument that says which one of a thing is used up.
_USED = {
    ActionKind.USE_ITEM: "item_id",
    ActionKind.REFINE_DO: "material",
    ActionKind.CARD_INSERT: "card_item_id",
}
_TAKEN = frozenset({*_USED, ActionKind.SHOP_SELL, ActionKind.STORAGE_PUT, ActionKind.CART_PUT})
_GIVEN = frozenset({ActionKind.SHOP_BUY, ActionKind.BARTER_BUY, ActionKind.STORAGE_TAKE, ActionKind.CART_TAKE})
# These name the most that they may cost.
_UP_TO = {ActionKind.REPAIR: "max_total", ActionKind.NAVIGATE: "max_zeny"}
_PAST_THE_BAG = frozenset({ActionKind.CART_TO_STORAGE, ActionKind.STORAGE_TO_CART})


def settle(s: Situation) -> Outcome:
    """Beside whatever is going on: it moves nobody."""
    if "bag" in s.frame.unread:
        return None
    town, now = s.memory.town, Snapshot.of(s.frame)
    asks: Halt | None = None
    for ticket in (*s.context.open_tickets, *town.doubted):
        name, lock = ticket.operation_id, lock_group(ticket)
        # The balance tells of an order only for as long as it is noted. After that nobody else would look at it.
        elsewhere = ticket.kind in ELSEWHERE and (ticket.kind not in BANKING or town.bank.moving is not None)
        if not has_no_answer(ticket.reason) or elsewhere or name in town.bank.proofs or lock is None:
            continue
        trade, known = lock == "trade", name in town.doubts
        if s.now - max(town.session_ms, ticket.updated_ms) < FRESH_MS or (trade and now.zeny is None):
            continue
        # A trade is looked at once: others go on beside the one in doubt, and from then on the purse tells of those.
        done = None if trade and known else _shows(ticket, town.had.get(name), now)
        if done is None and not trade and ticket.kind not in _PAST_THE_BAG:
            # Nothing is lost by asking for these again. A payment that the purse does not explain is for the player.
            done = False
        if done is not None:
            town.bank.proofs[name] = done
            continue
        town.doubts.add(name)
        town.checks.pop(name, None)
        if ticket.kind is ActionKind.REFINE_DO:
            town.anvil.spoiled.update(items_of(ticket))
        told = _told(s, ticket)
        if not trade:
            s.skip(told, "等下次打開倉庫，手推車和倉庫都看得到再核對")
            continue
        s.skip("交易待對帳", f"{told}，錢包和背包也看不出來。{_left_out(ticket)}", loud=True)
        if not known and not s.config.safety.keep_going:
            asks = Halt(
                "unknown_result", f"{told}，錢包和背包也看不出來；請先核對背包與 Zeny，再按開始。{_left_out(ticket)}"
            )
    return asks


def apart(context: PlanContext, town: TownMemory) -> PlanContext:
    """Before the steps look at it. Neither the hunt nor the storage nor another trade waits for one in doubt; only what
    it may have paid for is not on offer."""
    town.doubted = tuple(t for t in context.open_tickets if t.operation_id in town.doubts)
    if not town.doubted:
        return context
    frame = context.frame
    if (shop := frame.shop) is not None:
        kind = ActionKind.BARTER_BUY if shop.mode == "barter" else ActionKind.SHOP_BUY
        paid = {item_id for ticket in town.doubted if ticket.kind is kind for item_id in items_of(ticket)}
        frame = replace(frame, shop=replace(shop, rows=tuple(row for row in shop.rows if row.item_id not in paid)))
    others = tuple(t for t in context.open_tickets if t.operation_id not in town.doubts)
    return replace(context, frame=frame, open_tickets=others)


def _told(s: Situation, ticket: Ticket) -> str:
    """What the player has to look for in the bag and in the purse."""
    before = s.memory.town.had.get(ticket.operation_id) or Snapshot({}, 0)
    things = "、".join(f"{goods.called(s, item_id)} × {n:,}" for item_id, n in amounts_of(ticket).items())
    most = ticket.args.get(_UP_TO.get(ticket.kind, ""))
    zeny = ticket.args.get("zeny") if ticket.kind in BANKING else _price(ticket, before)
    money = (
        f"（最多 {most:,} Zeny）"
        if isinstance(most, int)
        else f"（{abs(zeny):,} Zeny）"
        if isinstance(zeny, int) and zeny
        else ""
    )
    return f"上一次{ACTIONS[ticket.kind]}{things or ticket.args.get('map', '')}{money or ' '}的結果不明"


def _left_out(ticket: Ticket) -> str:
    if ticket.kind not in PAID:
        return "其他買賣照常"
    if ticket.kind is ActionKind.NAVIGATE:
        return "這趟路不會再付錢，改用走的；其他買賣照常"
    if ticket.kind in BANKING:
        return f"不會自動再{ACTIONS[ticket.kind]}，核對後重新啟動 ro-agent 才會解除；其他買賣照常"
    what = "這件不會自動再精煉" if ticket.kind is ActionKind.REFINE_DO else "這幾樣不會自動再買"
    return f"{what}，核對後重新啟動 ro-agent 才會解除；其他買賣照常"


def _shows(ticket: Ticket, before: Snapshot | None, now: Snapshot) -> bool | None:
    """Whether it took place. None: the character does not tell. Potions may have been drunk since, and loot picked up,
    but money comes and goes by other hands too: only the very sum tells of a trade, and all of its things with it."""
    if before is None or ticket.kind in BANKING:
        # The purse is no proof of what lies in the bank (job_quest/leave.py).
        return None
    if ticket.kind in _PAST_THE_BAG:
        there, here = _stacks(ticket, before), _stacks(ticket, now)
        amount = ticket.args.get("amount")
        if there is None or here is None or not isinstance(amount, int):
            return None
        return {(-amount, amount): True, (0, 0): False}.get((here[0] - there[0], here[1] - there[1]))
    changes = _changes(ticket, before)
    # So much of it as it was to be, or the other way.
    came = [(now.bag.get(i, 0) - before.bag.get(i, 0)) * (1 if n > 0 else -1) for i, n in changes.items()]
    if lock_group(ticket) != "trade":
        return any(n > 0 for n in came)
    if before.zeny is None or now.zeny is None:
        return None
    paid = before.zeny - now.zeny
    if ticket.kind in _UP_TO:
        # What it came to nobody has told us. A way is planned anew from where we stand, whatever was paid for this one.
        most = ticket.args.get(_UP_TO[ticket.kind])
        mended = now.damaged < before.damaged if ticket.kind is ActionKind.REPAIR else None
        if paid == 0 and not mended:
            return False
        return True if isinstance(most, int) and 0 < paid <= most and mended is not False else None
    if paid == 0 and not any(n > 0 for n in came):
        return False
    price = _price(ticket, before)
    # Where no money speaks for it, each thing has to be there in full.
    whole = [abs(n) if price == 0 else 1 for n in changes.values()]
    return True if came and paid == price and all(n >= least for n, least in zip(came, whole, strict=True)) else None


def _changes(ticket: Ticket, before: Snapshot) -> dict[int, int]:
    """What it does to the bag, by item."""
    if isinstance(used := ticket.args.get(_USED.get(ticket.kind, "")), int):
        return {used: -1}
    sign = -1 if ticket.kind in _TAKEN else 1 if ticket.kind in _GIVEN else 0
    found = {item_id: amount * sign for item_id, amount in amounts_of(ticket).items() if sign}
    if ticket.kind is ActionKind.BARTER_BUY and before.shop is not None:
        costs = {row.row: row.cost for row in before.shop.rows}
        for number, amount in _lines(ticket, "row"):
            for cost in costs.get(number, ()):
                found[cost.item_id] = found.get(cost.item_id, 0) - cost.amount * amount
    return {item_id: amount for item_id, amount in found.items() if amount}


def _price(ticket: Ticket, before: Snapshot) -> int | None:
    """What it takes from the purse. None: not known."""
    shop = before.shop
    if ticket.kind is ActionKind.SHOP_SELL:
        offers = {} if shop is None else {row.index: row.price for row in shop.sell_rows}
        lines = _lines(ticket, "index")
        return -sum(offers[index] * n for index, n in lines) if all(index in offers for index, _ in lines) else None
    if shop is None and ticket.kind is ActionKind.BARTER_BUY:
        # Beside the money he takes other things for it, and only his list says which.
        return None
    total = ticket.args.get("max_total")
    return total if isinstance(total, int) else None


def _lines(ticket: Ticket, name: str) -> list[tuple[int | None, int]]:
    """What each row of the order says under this name, and how many it is for."""
    rows = ticket.args.get("items") or ticket.args.get("rows")
    said = [(row.get(name), row.get("amount")) for row in rows] if isinstance(rows, list | tuple) else []
    return [(what if isinstance(what, int) else None, n if isinstance(n, int) else 0) for what, n in said]


def _stacks(ticket: Ticket, seen: Snapshot) -> tuple[int, int] | None:
    """How many of the very thing were where it was taken from, and where it was to go. None: not both can be seen."""
    if seen.cart is None or seen.stored is None:
        return None
    this = ticket.args.get("item_id"), ticket.args.get("fingerprint")
    cart, stored = (
        sum(item.amount for item in items if (item.item_id, item.fingerprint) == this)
        for items in (seen.cart, seen.stored)
    )
    return (cart, stored) if ticket.kind is ActionKind.CART_TO_STORAGE else (stored, cart)
