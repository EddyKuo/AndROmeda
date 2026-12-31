"""The refining window, cards and barter shops of the made-up town, with the refusals and results of 266 §15.

A test sets what is offered and how tries end: ``town.smith.offers``, ``town.smith.ends``, ``Npc.barter``. The chances
and fees that stand here are made up in the manner of rAthena db/re/refine.yml; the real ones come from the server.
"""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import dataclass, field, replace
from typing import TYPE_CHECKING

from ro_agent.engine.types import BagItem, JsonValue, RefineMaterial, RefineState, ShopRow
from ro_agent.rules.weapon_table import WEAPONS
from ro_agent.sources.mock_world import _why_not_item

if TYPE_CHECKING:
    from ro_agent.sources.mock_town import TownWorld

ORIDECON, ELUNIUM, BLESSING = 984, 985, 6635
ORIDECON_STONE, ELUNIUM_STONE = 756, 757
SHIRT, HYDRA_CARD, PUPA_CARD = 2302, 4035, 4003
WEIGHTS = {ORIDECON: 200, ELUNIUM: 200, BLESSING: 0, ORIDECON_STONE: 200, ELUNIUM_STONE: 200, SHIRT: 100}
WEIGHTS |= {HYDRA_CARD: 10, PUPA_CARD: 10}
NAMES = {
    ORIDECON: "神之金屬",
    ELUNIUM: "鋁",
    BLESSING: "鐵匠的祝福",
    ORIDECON_STONE: "神之金屬原石",
    ELUNIUM_STONE: "鋁原石",
    SHIRT: "棉襯衫",
    HYDRA_CARD: "海葵卡片",
    PUPA_CARD: "蟲蛹卡片",
}
CATEGORIES = {SHIRT: "equipment", HYDRA_CARD: "card", PUPA_CARD: "card"}
FEE = 2_000
MOST = 20
# How many Blacksmith Blessings make the try from this level safe.
BLESSINGS = {7: 1, 8: 2, 9: 4, 10: 7}
_ENDS = ("success", "downgraded", "broken", "failed")

Args = dict[str, JsonValue]


def usual(item: BagItem) -> tuple[RefineMaterial, ...]:
    """One material, sure up to +4 and less so with each level after it. Nothing at the end of the way."""
    level = item.refine or 0
    if item.category != "equipment" or level >= MOST:
        return ()
    material = ORIDECON if item.item_id in WEAPONS else ELUNIUM
    return (RefineMaterial(material, FEE, 100 if level < 4 else max(10, 60 - 10 * (level - 4)), NAMES[material]),)


@dataclass
class Smith:
    """What lies in the refining window, and how the next tries end."""

    open: bool = False
    revision: int = 0
    index: int | None = None
    offers: Callable[[BagItem], tuple[RefineMaterial, ...]] = usual
    # How the next tries end, first come first served: success, downgraded, broken, failed. After them luck decides.
    ends: list[str] = field(default_factory=list)
    # What a try without a blessing ends in when luck is against it.
    bad_end: str = "broken"
    # The last answer, for the ticket that asked.
    told: dict[str, JsonValue] = field(default_factory=dict)

    def close(self) -> None:
        self.open, self.index = False, None

    def show(self, index: int | None) -> None:
        self.index, self.revision = index, self.revision + 1


def window(world: TownWorld) -> RefineState:
    smith = world.smith
    if not smith.open:
        return RefineState(revision=smith.revision)
    item = _in_it(world)
    if item is None:
        return RefineState(True, smith.revision)
    materials = smith.offers(item)
    if not materials:
        # The server's list is empty then, and names no thing.
        return RefineState(True, smith.revision, cannot_refine=True)
    safe = BLESSINGS.get(item.refine or 0, 0)
    return RefineState(True, smith.revision, item.index, item.item_id, False, materials, safe)


def _in_it(world: TownWorld) -> BagItem | None:
    return next((item for item in world.bag if item.index == world.smith.index), None)


def _why_not_gear(world: TownWorld, args: Args) -> str | None:
    if (why := _why_not_item(world.bag, args)) is not None:
        return why
    item = next(item for item in world.bag if item.index == args["index"])
    if item.equipped:
        return "NotReady: it is worn"
    if item.identified is False:
        return "NotReady: it is not identified"
    return "InvalidTarget: not a weapon or armour" if item.category != "equipment" else None


# --- refining ----------------------------------------------------------------------------------


def why_not_put(world: TownWorld, args: Args) -> str | None:
    if not world.smith.open:
        return "NotReady: no refining window is open"
    if (why := _why_not_gear(world, args)) is not None:
        return why
    item = next(item for item in world.bag if item.index == args["index"])
    if item.favorite:
        return "ProtectedItem: a favourite"
    if item.damaged:
        return "Damaged"
    if not world.smith.offers(item):
        # The server says so with an empty list.
        world.smith.show(item.index)
        return "InvalidTarget: it cannot be refined any further"
    return None


def lies_there(world: TownWorld, args: Args) -> bool:
    return window(world).index == int(args["index"])


def put(world: TownWorld, args: Args) -> None:
    world.smith.show(int(args["index"]))


def why_not_refine(world: TownWorld, args: Args) -> str | None:
    smith = world.smith
    if not smith.open:
        return "NotReady: no refining window is open"
    if (why := _why_not_item(world.bag, args)) is not None:
        return why
    if next(item for item in world.bag if item.index == args["index"]).favorite:
        return "ProtectedItem: a favourite"
    seen = window(world)
    if seen.index != args["index"]:
        return "StaleStep: another thing lies in the window"
    material = next((one for one in seen.materials if one.item_id == args["material"]), None)
    if material is None:
        return "StaleStep: not one of the materials"
    used = {material.item_id, BLESSING} if args.get("blessing") else {material.item_id}
    if (kept := next((item for item in world.bag if item.item_id in used and item.favorite), None)) is not None:
        return f"ProtectedItem: it might take slot {kept.index}"
    if world.has(material.item_id) < 1:
        return f"MissingItem: item {material.item_id}"
    if args.get("blessing") and not seen.blessing:
        return "InvalidTarget: no blessing helps at this level"
    if args.get("blessing") and world.has(BLESSING) < seen.blessing:
        return f"MissingItem: item {BLESSING}"
    return world._why_not_paid(material.zeny, int(args["max_total"]))


def refine(world: TownWorld, args: Args) -> None:
    smith, item, seen = world.smith, _in_it(world), window(world)
    assert item is not None
    material = next(one for one in seen.materials if one.item_id == args["material"])
    world._pay(material.zeny)
    world._take(material.item_id, 1)
    if args.get("blessing"):
        world._take(BLESSING, seen.blessing)
    if smith.ends:
        end = smith.ends.pop(0)
    else:
        lucky = world.random.randrange(100) < material.chance
        end = "success" if lucky else "failed" if args.get("blessing") else smith.bad_end
    assert end in _ENDS
    level = (item.refine or 0) + {"success": 1, "downgraded": -1}.get(end, 0)
    smith.told = {"result": end, "refine": None if end == "broken" else level, "spent": material.zeny}
    if end == "broken":
        world._remove(world.bag, item.index, 1)
        smith.show(None)
        return
    # As the client's fingerprint, which holds the level: an order for the thing as it was is refused.
    changed = replace(item, refine=level, fingerprint=f"{item.item_id}-{level}")
    world.bag = [changed if one.index == item.index else one for one in world.bag]
    smith.show(item.index)


# --- cards -------------------------------------------------------------------------------------


def why_not_insert(world: TownWorld, args: Args) -> str | None:
    if (why := _why_not_gear(world, args)) is not None:
        return why
    item = next(item for item in world.bag if item.index == args["index"])
    card = next((one for one in world.bag if one.index == args["card_index"]), None)
    if card is None or card.item_id != args["card_item_id"] or card.category != "card":
        return "StaleFingerprint: the card"
    if item.favorite or card.favorite:
        return "ProtectedItem: a favourite"
    if len([one for one in item.cards or () if one]) >= (item.slots or 0):
        return "InvalidTarget: no free slot"
    if card.fits_in and item.fits_in and not card.fits_in & item.fits_in:
        return "InvalidTarget: the card does not go there"
    return None


def insert(world: TownWorld, args: Args) -> None:
    card, index = int(args["card_item_id"]), args["index"]
    world._remove(world.bag, int(args["card_index"]), 1)
    held = next(item for item in world.bag if item.index == index)
    cards = (*(one for one in held.cards or () if one), card)
    print_ = f"{held.fingerprint}+{card}"
    world.bag = [replace(i, cards=cards, fingerprint=print_) if i.index == index else i for i in world.bag]


# --- barter ------------------------------------------------------------------------------------


def _row(world: TownWorld, number: JsonValue) -> ShopRow | None:
    rows = world.barter_rows()
    return next((row for row in rows if row.row == number), None)


def why_not_barter(world: TownWorld, args: Args) -> str | None:
    if (why := world._why_no_trade("barter", args)) is not None:
        return why
    total, weight, wanted, listed = 0, 0, dict[tuple[int, int], int](), set[tuple[str, int]]()
    for line in args["rows"]:
        row = _row(world, line["row"])
        if row is None or row.item_id != line["item_id"]:
            return f"StaleStep: row {line['row']} is something else"
        these = {("row", line["row"]), ("item", row.item_id)}
        if these & listed:
            return "InvalidParams: a row or an item is listed twice"
        listed |= these
        if row.stock is not None and line["amount"] > row.stock:
            return f"MissingItem: only {row.stock} in stock"
        total += row.price * line["amount"]
        weight += world.weight_of(row.item_id) * line["amount"]
        for cost in row.cost:
            key, amount = (cost.item_id, cost.refine), cost.amount * line["amount"]
            wanted[key] = wanted.get(key, 0) + amount
            weight -= world.weight_of(cost.item_id) * amount
    for (item_id, refine), amount in sorted(wanted.items()):
        if (why := _why_not_given(world, item_id, refine, amount)) is not None:
            return why
    if (why := world._why_not_paid(total, int(args["max_total"]))) is not None:
        return why
    return "Overweight" if (world.me.weight or 0) + weight > (world.me.max_weight or 0) else None


def _why_not_given(world: TownWorld, item_id: int, refine: int, amount: int) -> str | None:
    """cost_refusal of the client (game_api/action_plans.cpp): the server takes any of the kind that is not worn."""
    have = 0
    for item in world.bag:
        if item.item_id != item_id or item.equipped:
            continue
        if item.category == "equipment" and refine and item.refine != refine:
            continue
        own = any(item.cards or ()) or item.grade or item.options or (item.refine and not refine)
        if item.favorite or (item.category == "equipment" and own):
            return f"ProtectedItem: it might take slot {item.index}"
        have += item.amount
    if have and item_id in world.protected:
        return f"ProtectedItem: a quest needs item {item_id}"
    return f"MissingItem: item {item_id}" if have < amount else None


def _give_away(world: TownWorld, item_id: int, refine: int, amount: int) -> None:
    for item in [item for item in world.bag if item.item_id == item_id and not item.equipped]:
        if amount and (item.category != "equipment" or not refine or item.refine == refine):
            taken = min(amount, item.amount)
            world._remove(world.bag, item.index, taken)
            world._weigh(-(item.unit_weight or 0) * taken)
            amount -= taken


def barter(world: TownWorld, args: Args) -> None:
    spent = 0
    for line in args["rows"]:
        row = _row(world, line["row"])
        assert row is not None
        spent += row.price * line["amount"]
        for cost in row.cost:
            _give_away(world, cost.item_id, cost.refine, cost.amount * line["amount"])
        world.give(row.item_id, line["amount"])
    world._pay(spent)
    world.smith.told = {"spent": spent}
    # The client closes the window with the answer (windows/shops_inv_data.cpp, purchase_result).
    world._do_close_shop({})
