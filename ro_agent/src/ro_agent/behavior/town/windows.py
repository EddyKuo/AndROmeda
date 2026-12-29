"""Windows that are open for the game only.

The server ends a trade with a change of map and says nothing of it (rAthena clears the storage flag there). Seen live:
a wizard was still walking when it opened the storage, went through a portal with it, and stood on the other side for a
quarter of an hour, asking a storage that did not answer to be closed, 55 times.
"""

from __future__ import annotations

from collections.abc import Sequence
from dataclasses import replace

from ro_agent.behavior.situation import Halt, Situation
from ro_agent.behavior.town.state import LOST, TownMemory
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, Frame, ShopState, StorageState, Ticket

_CLOSING = {ActionKind.SHOP_CLOSE: "shop", ActionKind.STORAGE_CLOSE: "storage"}
_NAMES = {"shop": "商店", "storage": "倉庫"}
# So many times nobody has answered: there is nothing left to be closed.
MOST_UNANSWERED = 2


def of_this_map(context: PlanContext, town: TownMemory) -> PlanContext:
    """Before the memory looks at the frame. What was open when the map changed, or answers no more, counts as closed
    until the game shows it closed."""
    frame = context.frame
    is_open = {name for name in _NAMES if _is_open(frame, name)}
    epochs = (frame.epochs.generation, frame.epochs.session, frame.epochs.map)
    if town.epochs is not None and epochs != town.epochs:
        town.left_open = is_open
    town.left_open |= {name for name in is_open if _unanswered(context.open_tickets, town, name)}
    town.left_open &= is_open
    for name in _NAMES.keys() - is_open:
        town.unanswered.pop(name, None)
    if not town.left_open:
        return context
    shop = ShopState() if "shop" in town.left_open else frame.shop
    storage = StorageState() if "storage" in town.left_open else frame.storage
    window = None if frame.blocking_window in town.left_open else frame.blocking_window
    return replace(context, frame=replace(frame, shop=shop, storage=storage, blocking_window=window))


def in_the_way(s: Situation) -> Halt | None:
    """The game goes nowhere with a window open, and this one can be closed by nobody."""
    town = s.memory.town
    if not town.left_open or not town.failed(ActionKind.NAVIGATE):
        return None
    names = "、".join(_NAMES[name] for name in sorted(town.left_open))
    return Halt("window_stuck", f"遊戲一直當{names}開著，伺服器卻已經關了；請登出再登入一次")


def _is_open(frame: Frame, name: str) -> bool:
    window = frame.shop if name == "shop" else frame.storage
    return window is not None and window.open


def _unanswered(tickets: Sequence[Ticket], town: TownMemory, name: str) -> bool:
    lost = {t.operation_id for t in tickets if _CLOSING.get(t.kind) == name and t.state in LOST}
    known = town.unanswered.setdefault(name, set())
    known |= lost
    return len(known) >= MOST_UNANSWERED
