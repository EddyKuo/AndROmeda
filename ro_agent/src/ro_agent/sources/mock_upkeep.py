"""The slow things of the made-up game: hunger, the cart and points to spend."""

from __future__ import annotations

from dataclasses import dataclass, field, replace

from ro_agent.engine.types import ActionKind, BagItem, Frame, HelperState, Intent, JsonValue, PetState
from ro_agent.sources.mock_world import Extra, MockWorld

HUNGER_MS = 1_000


@dataclass
class Upkeep(Extra):
    pet: PetState | None = None
    homunculus: HelperState | None = None
    cart: list[BagItem] = field(default_factory=list)
    next_hunger_ms: int = 0

    def advance(self, world: MockWorld) -> None:
        if world.now_ms < self.next_hunger_ms:
            return
        self.next_hunger_ms = world.now_ms + HUNGER_MS
        if self.pet is not None:
            self.pet = replace(self.pet, hunger=max(0, (self.pet.hunger or 0) - 1))
        if self.homunculus is not None:
            self.homunculus = replace(self.homunculus, hunger=max(0, (self.homunculus.hunger or 0) - 1))

    def refuse(self, world: MockWorld, intent: Intent) -> str | None:
        args, me = intent.args, world.me
        match intent.kind:
            case ActionKind.PET_FEED if self.pet is None:
                return "NotReady: no pet"
            case ActionKind.HOMUNCULUS_FEED if self.homunculus is None:
                return "NotReady: no homunculus"
            case ActionKind.HOMUNCULUS_REST:
                if (homun := self.homunculus) is None:
                    return "NotReady: no homunculus"
                # As the server has it: only from 80% HP on.
                if (homun.hp or 0) * 100 < (homun.max_hp or 1) * 80:
                    return "NotReady: its HP is below 80%"
            case ActionKind.CART_TAKE:
                if not _has(self.cart, args):
                    return "StaleFingerprint"
            case ActionKind.CART_PUT:
                if not _has(world.bag, args):
                    return "StaleFingerprint"
            case ActionKind.ALLOCATE_STAT:
                if (me.stats or {})[args["stat"]][2] > (me.status_points or 0):
                    return "NotEnoughPoints"
            case ActionKind.ALLOCATE_SKILL:
                if not me.skill_points:
                    return "NotEnoughPoints"
        return None

    def answer(self, world: MockWorld, intent: Intent) -> None:
        args, me = intent.args, world.me
        match intent.kind:
            case ActionKind.PET_FEED if self.pet is not None:
                self.pet = replace(self.pet, hunger=min(100, (self.pet.hunger or 0) + 30))
                _shift(world.bag, self.pet.food_item_id, 1)
            case ActionKind.HOMUNCULUS_FEED if self.homunculus is not None:
                self.homunculus = replace(self.homunculus, hunger=min(100, (self.homunculus.hunger or 0) + 10))
                _shift(world.bag, self.homunculus.food_item_id, 1)
            case ActionKind.HOMUNCULUS_REST if self.homunculus is not None:
                self.homunculus = replace(self.homunculus, vaporized=True)
            case ActionKind.CART_TAKE | ActionKind.CART_PUT:
                taking = intent.kind is ActionKind.CART_TAKE
                here, there = (self.cart, world.bag) if taking else (world.bag, self.cart)
                stack = _shift(here, args["item_id"], args["amount"])
                _add(there, stack, args["amount"])
                moved = (stack.unit_weight or 0) * args["amount"]
                world.me = replace(me, weight=(me.weight or 0) + (moved if taking else -moved))
            case ActionKind.ALLOCATE_STAT:
                stats = dict(me.stats or {})
                base, bonus, price = stats[args["stat"]]
                stats[args["stat"]] = (base + 1, bonus, price)
                world.me = replace(me, stats=stats, status_points=(me.status_points or 0) - price)
            case ActionKind.ALLOCATE_SKILL:
                for at, skill in enumerate(world.skills):
                    if skill.skill_id == args["skill_id"]:
                        world.skills[at] = replace(skill, level=skill.level + 1)
                world.me = replace(me, skill_points=(me.skill_points or 0) - 1)

    def fill(self, world: MockWorld, frame: Frame) -> Frame:
        return replace(frame, pet=self.pet, homunculus=self.homunculus, has_cart=True, cart=tuple(self.cart))


def _has(things: list[BagItem], args: dict[str, JsonValue]) -> bool:
    return any(
        b.index == args["index"] and b.fingerprint == args["fingerprint"] and b.amount >= args["amount"] for b in things
    )


def _shift(things: list[BagItem], item_id: int | None, amount: int) -> BagItem:
    """Take so many out; the stack as it was."""
    at = next(i for i, stack in enumerate(things) if stack.item_id == item_id)
    stack = things[at]
    things[at : at + 1] = [replace(stack, amount=stack.amount - amount)] if stack.amount > amount else []
    return stack


def _add(things: list[BagItem], stack: BagItem, amount: int) -> None:
    for at, known in enumerate(things):
        if known.fingerprint == stack.fingerprint:
            things[at] = replace(known, amount=known.amount + amount)
            return
    index = max((known.index for known in things), default=0) + 1
    things.append(replace(stack, index=index, amount=amount))
