"""Somebody talks only to who weighs nothing: all of it is taken off and put into the storage first (``bare``), and what
comes after that is done with nothing but what the quest gives (``light``). Afterwards it goes back on: what was worn is
remembered (``TownMemory.undressed``), and the next look into the storage brings it.

Without any armour the way there can kill, so a few potions come along; what is left of them is drunk before the NPC."""

from __future__ import annotations

from collections.abc import Sequence

from ro_agent.behavior.escape import fly_off
from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.memory import Mend
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import departure, errands, goods, travel
from ro_agent.behavior.town.places import Place, same_map
from ro_agent.behavior.town.state import TALKING, TRADES, WINDOWS, Trip
from ro_agent.config.denied import keeps_out_of_storage
from ro_agent.config.job_quests import Bare, QuestStep
from ro_agent.engine.types import ActionKind, BagItem, Priority, StorageState, Unit
from ro_agent.rules.geometry import square_distance
from ro_agent.rules.names import id_of
from ro_agent.rules.resources import item_key
from ro_agent.rules.unstorable_table import UNSTORABLE

MAX_REFUSALS = 3
#: The places of a weapon and a shield (worn_in).
BOTH_HANDS = 2 | 32
#: Potions for the way after a death: twice as many.
PROVISIONS = 10
#: So near to him the way is over.
THERE = 6
#: So many at our heels, with so little HP left: off, before it is too late for that.
CROWD, FLEE_PCT = 2, 65
FEW_BOTTLES = 2
WELL_PCT = 95
#: A bottle refused so often in a row is not for drinking here.
MOST_REFUSED = 5


def strip(s: Situation, q: QuestMemory, step: QuestStep, name: str) -> Outcome:
    """None: we weigh nothing, or only what is drunk on the way; or no more than we may."""
    assert step.bare is not None
    town, store, some = s.memory.town, s.frame.storage, step.bare.hands or step.bare.weight > 0
    # Nobody stops before a warp to drink.
    potion = None if step.do == "warp" else _potion(s)
    if some:
        left = _too_much(s, step.bare, potion)
    else:
        left = [item for item in heavy(s) if item is not potion or item.amount > step.bare.bottles]
        left.sort(key=_stays)
        if left and _stays(left[-1]) and goods.to_sell(s) and not q.emptied and departure.can_request(s, "job"):
            # Only a shop takes the old clothes of the academy, and once we are undressed it is late for that.
            q.emptied = True
            return departure.start(s, "job", f"{name}：要空手才能說話，倉庫不收的先賣掉")
        if left and _stays(left[0]):
            names = "、".join(goods.name_of(s, item) for item in left)
            return Halt("quest_by_hand", f"{name}：要空手才能說話，倉庫不收{names}，請自己賣掉再繼續")
    if not left and not some and potion is not None and s.me.weight and _is_there(s, step):
        return _drink(s, potion, name)
    if not left:
        q.stripping = None
        if (closing := travel.close_windows(s)) is not None:
            return closing
        if town.talk is not None and town.talk.about in ("storage", "save"):
            town.talk = None
        return None
    if why := keeps_out_of_storage(s.profile):
        # Before anything is taken off: naked and with a full bag is worse than dressed.
        return Halt("quest_by_hand", f"{name}：要空手才能說話，但{why}，不會替你存。請自己把東西脫下來存好，再繼續")
    label = f"{name}：要空手才能說話，先把東西放進倉庫"
    if not s.config.town_service.storage_npc and step.bare.kafra is None:
        return Halt("quest_by_hand", f"{name}：負重要是 0，請把身上的東西脫下來、全部存進倉庫")
    if s.waiting(ActionKind.UNEQUIP, *TRADES, *WINDOWS):
        return Hold(f"{label}（還有 {len(left)} 種）")
    for kind in (ActionKind.UNEQUIP, ActionKind.STORAGE_PUT):
        if town.failed(kind) >= MAX_REFUSALS:
            why = town.failures.pop(kind)[1]
            what = "脫不下來" if kind is ActionKind.UNEQUIP else "存不進倉庫"
            return Halt("quest_by_hand", f"{name}：{goods.name_of(s, left[0])}{what}（{why}），請自己處理再繼續")
    if q.stripping is None:
        q.stripping = Trip("job", name, s.now, leaving=False)
    beside = None if step.bare.kafra is None else Place(step.bare.kafra[0], step.bare.kafra[1:])
    if store is None or not store.open:
        if town.talk is None and potion in left and (some or not step.bare.bottles) and _is_unwell(s):
            # Those that may not come along are good for this. Seen live: into the last trial with 61% of the HP. Not
            # with the storage open: the server refuses every bottle, and the agent asked for ever.
            return _drink(s, potion, name)
        place, source = errands.npc_place(s, "storage_npc") if beside is None else (beside, None)
        if place is None:
            return Halt("bad_place", "倉庫 NPC 的位置要寫成「地圖 X Y」")
        if town.talk is None and not s.waiting(*TALKING):
            npc = travel.to_npc(s, place, label, source)
            if not isinstance(npc, Unit):
                return npc
            if (worn := next((item for item in left if item.equipped), None)) is not None:
                return _take_off(s, worn, label)
    opened = errands.opened(s, q.stripping, beside)
    if opened is None:
        return Halt("quest_by_hand", f"{name}：倉庫打不開（{'、'.join(q.stripping.notes) or '沒有說明'}）")
    if not isinstance(opened, StorageState):
        return opened
    town.talk = None
    item = left[0]
    if item.equipped:
        return _take_off(s, item, label)
    if some and (item is potion or item.item_id in step.bare.keep):
        # Of what the trial is won with only what is too much.
        amount = min(item.amount, max(1, -(-_over(s, step.bare) // (item.unit_weight or 1))))
    else:
        amount = item.amount - min(step.bare.bottles, item.amount - 1) if item is potion else item.amount
    args = item.args(amount)
    what = f"存倉：{goods.name_of(s, item)} × {amount:,}"
    return s.intent(ActionKind.STORAGE_PUT, args, Priority.SUPPORT, what, label, None)


def provide(s: Situation, q: QuestMemory, step: QuestStep, name: str) -> Outcome:
    """With nothing but what the quest gives (``light``): after a death a few potions out of the storage, for the HP and
    for the way; away from a crowd that follows; what is left is drunk before the talk. None: go on."""
    town, mend, potion = s.memory.town, s.memory.mend, _potion(s)
    if step.do == "talk":
        # A bottle takes a second, and he does not talk before the last is gone. Seen live: nine blows a second from the
        # turtles that had followed a sniper, ten bottles to go; she died of it twice. So off first.
        bottles = potion if potion is not None and potion.unit_weight != 0 else None
        many = bottles is not None and bottles.amount > FEW_BOTTLES
        if len(s.on_us) >= CROWD and (_is_poorly(s) or (many and _is_there(s, step))):
            q.shed = q.shed or many
            if (out := fly_off(s, f"{name}：{len(s.on_us)} 隻怪追著打", None)) is not None:
                return out
        if bottles is not None and (_is_there(s, step) or (q.shed and many and s.safe)):
            # Nothing is drunk beside an open storage.
            closing = travel.close_windows(s)
            return _drink(s, bottles, name) if closing is None else closing
    if mend is None and q.provided != q.index and _by_the_storage(s) and _is_poorly(s):
        # As after a death: begun with little, or the agent was started anew since.
        q.provided = q.index
        s.memory.mend = mend = Mend()
    if mend is None or mend.asked or not s.safe or not s.config.town_service.storage_npc:
        return None
    if s.waiting(*TRADES, *WINDOWS):
        return Hold(f"{name}：從倉庫拿幾瓶藥水")
    q.stripping = q.stripping or Trip("job", name, s.now, leaving=False)
    store = errands.opened(s, q.stripping)
    if store is not None and not isinstance(store, StorageState):
        return store
    stack = None if store is None or potion is not None else _first_potion(s, store.items)
    if stack is None:
        mend.asked, q.stripping, town.talk = True, None, None
        return travel.close_windows(s)
    amount = min(stack.amount, 2 * PROVISIONS)
    # These are for the way. Seen live: a sniper who had flown off with too many before it died drank them beside the
    # storage it had just opened, refused ten times a second, and never left the town again.
    q.shed = False
    args = stack.args(amount)
    label = f"領倉：{goods.name_of(s, stack)} × {amount:,}"
    return s.intent(ActionKind.STORAGE_TAKE, args, Priority.SUPPORT, label, f"{name}：路上喝", None)


def _is_unwell(s: Situation) -> bool:
    return (s.me.hp or 0) * 100 < WELL_PCT * (s.me.max_hp or 0)


def _is_poorly(s: Situation) -> bool:
    return (s.me.hp or 0) * 100 < FLEE_PCT * (s.me.max_hp or 1)


def _by_the_storage(s: Situation) -> bool:
    place, _ = errands.npc_place(s, "storage_npc")
    return s.safe and place is not None and same_map(s.profile.names, s.me.map, place.map)


def _potion(s: Situation) -> BagItem | None:
    potion = _first_potion(s, s.frame.bag)
    if potion is not None and s.memory.refused_times(item_key(potion.item_id)) >= MOST_REFUSED:
        return None
    return potion


def has_potion(s: Situation) -> bool:
    return _potion(s) is not None


def _first_potion(s: Situation, items: Sequence[BagItem]) -> BagItem | None:
    """The stack of HP potions that the settings want first."""
    rules = [rule for rule in s.config.recovery_items if rule.hp_below is not None]
    wanted = [id_of(s.profile.names, "item", rule.item) for rule in rules]
    stacks = {item.item_id: item for item in items if item.amount > 0}
    return next((stacks[item_id] for item_id in wanted if item_id in stacks), None)


def _is_there(s: Situation, step: QuestStep) -> bool:
    place, x, y = step.npcs[0]
    return s.me.map == place and s.me.cell is not None and square_distance(s.me.cell, (x, y)) <= THERE


def _drink(s: Situation, potion: BagItem, name: str) -> Outcome:
    # Between two bottles we may flee, and drink one of those that the settings want for a low HP.
    if s.waiting(ActionKind.USE_ITEM) or (potion.ready_at_ms is not None and potion.ready_at_ms > s.now):
        return Hold(f"{name}：喝完帶著上路的藥水", yields=True)
    if (refused := s.memory.why_suspended(item_key(potion.item_id))) is not None:
        # Seen live: 935 times in two minutes.
        return Hold(f"{name}：{goods.name_of(s, potion)}{refused}，等一下再喝", yields=True)
    label = f"喝掉{goods.name_of(s, potion)}，還有 {potion.amount:,} 瓶"
    return s.use(potion, label, f"{name}：要空手才能說話", None)


def keep_in_mind(s: Situation, item: BagItem) -> None:
    """It goes on again as soon as that is allowed."""
    kept = item.item_id, item.refine or 0, item.cards or ()
    if item.category != "ammo" and kept not in s.memory.town.undressed:
        s.memory.town.undressed.append(kept)


def _take_off(s: Situation, item: BagItem, why: str) -> Outcome:
    keep_in_mind(s, item)
    args = item.args()
    return s.intent(ActionKind.UNEQUIP, args, Priority.SUPPORT, f"脫下{goods.name_of(s, item)}", why, None)


def _stays(item: BagItem) -> bool:
    return not item.equipped and item.item_id in UNSTORABLE


def _too_much(s: Situation, allowed: Bare, potion: BagItem | None) -> list[BagItem]:
    """What is worn, but not in the hands; then, as long as we carry more than we may, the heaviest first. Our own
    clothes come after everything else, for they are put on again soon, and the potions last. What no storage takes
    stays with us: the runes for the last trial of the Rune Knights, when it is tried again."""
    worn = [item for item in s.frame.bag if item.equipped and item.category != "ammo"]
    if clothes := [item for item in worn if not (allowed.hands and (item.worn_in or 0) & BOTH_HANDS)]:
        return clothes
    if _over(s, allowed) <= 0:
        return []

    def turn(item: BagItem) -> tuple[bool, bool, bool, int]:
        ours = (item.item_id, item.refine or 0, item.cards or ()) in s.memory.town.undressed
        return item.item_id in allowed.keep, item is potion, ours, -(item.unit_weight or 0) * item.amount

    return sorted((item for item in heavy(s) if not item.equipped and item.item_id not in UNSTORABLE), key=turn)


def _over(s: Situation, allowed: Bare) -> int:
    """Weight above what is allowed. Who has given the runes takes them back before he looks at it."""
    stays = sum((item.unit_weight or 0) * item.amount for item in s.frame.bag if item.item_id in UNSTORABLE)
    return (s.me.weight or 0) - stays - allowed.weight


def heavy(s: Situation) -> list[BagItem]:
    """What weighs anything, the worn things first."""
    if s.me.weight == 0:
        return []
    found = [item for item in s.frame.bag if item.amount > 0 and item.unit_weight != 0]
    return sorted(found, key=lambda item: (not item.equipped, item.index))
