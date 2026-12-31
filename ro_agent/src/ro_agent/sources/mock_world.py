"""A small made-up game: one map, a few monsters, a character that shoots. Seeded, and without any I/O.

Two things go on here, and they are kept apart on purpose:

- ``advance`` is play: time, walking, blows, spawning. It only happens while the run is going.
- ``deliver`` is the answers on their way back from the server. They keep coming while the run is paused or stopped,
  because what has been sent cannot be called back (267 §5).
"""

from __future__ import annotations

import random
from collections.abc import Callable, Mapping
from dataclasses import dataclass, field, replace

from ro_agent.engine import events
from ro_agent.engine.types import (
    ActionKind,
    BagItem,
    Cell,
    Epochs,
    Frame,
    GameEvent,
    GroundItem,
    Intent,
    JsonValue,
    SelfState,
    SkillState,
    Ticket,
    TicketState,
    Unit,
    UnitKind,
)
from ro_agent.rules.geometry import line, skill_distance, square_distance

# The answer to something sent at one decision comes with the frame this many decisions later.
ANSWER_POLLS = 2
WALK_MS = 150
SHOT_MS = 600
BITE_MS = 1_500
MONSTER_WALK_MS = 400
# How long a bite counts as "it is attacking us".
BITE_MEMORY_MS = 3_000
RESPAWN_MS = 5_000
REST_MS = 1_000

WHITE_POTION, BLUE_POTION, JELLOPY = 504, 505, 909
ARROW, IRON_ARROW = 1750, 1770
DOUBLE_STRAFE, CONCENTRATION = 46, 45
EFST_CONCENTRATION = 3
FLY_WING, TELEPORT = 601, 26
HEALS = {501: ("hp", 45, 65), WHITE_POTION: ("hp", 325, 405), BLUE_POTION: ("sp", 40, 60)}


# Until the end of a journey to another map.
JOURNEY_MS = 4_000
# The kinds the host takes only from someone who stands.
STANDING = frozenset(
    {
        ActionKind.MOVE_TO,
        ActionKind.ATTACK,
        ActionKind.CAST_UNIT,
        ActionKind.CAST_GROUND,
        ActionKind.TELEPORT,
        ActionKind.PICK_UP,
        ActionKind.NAVIGATE,
    }
)

# What the client does by itself: nothing of it is asked of the server, so no answer can be missing.
BY_THE_CLIENT = frozenset({ActionKind.NAVIGATE, ActionKind.CANCEL_NAVIGATION, ActionKind.STOP_ATTACK})
# What the client says of an order that the server has dropped, and after how long (ro_client action_runner.cpp).
DROPPED: dict[ActionKind, tuple[int, str]] = {
    ActionKind.MOVE_TO: (3_600, "NoPath: the server does not walk there"),
    ActionKind.CAST_UNIT: (2_000, "Timeout: the server did not cast it"),
    ActionKind.CAST_GROUND: (2_000, "Timeout: the server did not cast it"),
    ActionKind.TELEPORT: (5_000, "ServerRefused: no menu came"),
}
# These use something up, and the client compares the bag before with the bag after (plugin_host_actions.cpp reconcile).
COUNTED = frozenset(
    {
        ActionKind.USE_ITEM,
        ActionKind.SHOP_BUY,
        ActionKind.SHOP_SELL,
        ActionKind.BARTER_BUY,
        ActionKind.REFINE_DO,
        ActionKind.CARD_INSERT,
        ActionKind.REPAIR,
        ActionKind.STORAGE_PUT,
        ActionKind.STORAGE_TAKE,
        ActionKind.CART_PUT,
        ActionKind.CART_TAKE,
        ActionKind.CART_TO_STORAGE,
        ActionKind.STORAGE_TO_CART,
        ActionKind.BANK_DEPOSIT,
        ActionKind.BANK_WITHDRAW,
        ActionKind.ALLOCATE_STAT,
        ActionKind.ALLOCATE_SKILL,
        ActionKind.PET_FEED,
        ActionKind.HOMUNCULUS_FEED,
    }
)
# How long the client waits for an answer (settle_ms in plugin_actions.cpp), then for a late one, then to compare.
SETTLE_MS, TIMED_OUT_MS, LATE_ANSWER_MS = 5_000, 1_000, 5_000
SETTLES: dict[ActionKind, int] = {
    ActionKind.ATTACK: 15_000,
    ActionKind.PICK_UP: 15_000,
    ActionKind.DIALOG_TALK: 15_000,
    ActionKind.REPAIR: 20_000,
    ActionKind.RESPAWN: 20_000,
    **dict.fromkeys(
        (
            ActionKind.DIALOG_NEXT,
            ActionKind.DIALOG_CLOSE,
            ActionKind.DIALOG_CHOOSE,
            ActionKind.DIALOG_NUMBER,
            ActionKind.DIALOG_TEXT,
            ActionKind.SHOP_OPEN,
            ActionKind.SHOP_BUY,
            ActionKind.SHOP_SELL,
            ActionKind.BARTER_BUY,
            ActionKind.REFINE_DO,
            ActionKind.BANK_DEPOSIT,
            ActionKind.BANK_WITHDRAW,
        ),
        10_000,
    ),
}
# Where accessories are worn (EQP_* of rAthena).
RIGHT_SIDE, EITHER_SIDE = 8, 8 | 128


class Extra:
    """A part of the world that not every scenario has: a party, a boss, companions. It may change the world."""

    def advance(self, world: MockWorld) -> None: ...

    def refuse(self, world: MockWorld, intent: Intent) -> str | None:
        return None

    def answer(self, world: MockWorld, intent: Intent) -> None: ...

    def knows(self, key: JsonValue) -> bool:
        """It is a unit of this part."""
        return False

    def fill(self, world: MockWorld, frame: Frame) -> Frame:
        return frame


class OperationConflict(ValueError):
    """The same operation_id with another content (266 §7.2)."""


@dataclass(slots=True)
class Monster:
    unit_id: int
    class_id: int
    name: str
    cell: Cell
    hp: int = 55
    # What a bite takes; 0: it never bites.
    bite: tuple[int, int] = (6, 12)
    engaged_by_others: bool | None = False
    seq: int = 0
    max_hp: int = 0
    angry: bool = False
    bitten_ms: int | None = None
    next_bite_ms: int = 0
    next_step_ms: int = 0
    # A unit of an extra that it goes for instead of us.
    prey: str | None = None

    def __post_init__(self) -> None:
        self.max_hp = self.max_hp or self.hp

    @property
    def key(self) -> str:
        return f"{self.unit_id}:{self.seq}"


@dataclass(slots=True)
class _Order:
    ticket: Ticket
    intent: Intent
    # Polls until the answer comes; None: it waits for something in the world.
    polls: int | None = None
    # An order without an answer: what the client makes of it, and when.
    fate: list[tuple[int, TicketState, str]] = field(default_factory=list)


@dataclass
class MockWorld:
    now_ms: int
    seed: int
    generation: int = 0
    me: SelfState = field(default_factory=SelfState)
    bag: list[BagItem] = field(default_factory=list)
    skills: list[SkillState] = field(default_factory=list)
    monsters: list[Monster] = field(default_factory=list)
    # Where new monsters come up: two corners.
    field_area: tuple[Cell, Cell] = ((150, 175), (175, 195))
    respawn: bool = True
    # Cells that cannot be walked on.
    blocked: frozenset[Cell] = frozenset()
    # What happens when, in ms from the start of the world.
    script: list[tuple[int, Callable[[MockWorld], None]]] = field(default_factory=list)
    extras: list[Extra] = field(default_factory=list)
    # How far monsters are seen; None: everywhere.
    sight: int | None = None
    save_point: tuple[str, Cell] = ("prontera", (156, 191))
    # Skill id to its own cooldown and to the delay after it, in ms.
    delays: dict[int, tuple[int, int]] = field(default_factory=dict)
    # So long a thing lies on the ground (rathena flooritem_lifetime).
    lies_ms: int = 60_000

    # What a real server does now and then, and the client always. Off unless a test asks for it.
    # One of so many orders has no answer; 0: all have one.
    unheard: int = 0
    # Polls until an answer, from and to.
    answer_polls: tuple[int, int] = (ANSWER_POLLS, ANSWER_POLLS)
    # A cast takes as long as the skill says, and nothing else is taken meanwhile, nor on the way to a thing on the
    # ground.
    one_at_a_time: bool = False

    def __post_init__(self) -> None:
        self.random = random.Random(self.seed)
        # Apart, so that whoever turns this on meets the same monsters.
        self._luck = random.Random(~self.seed)
        self.started_ms = self.now_ms
        self.epochs = Epochs(generation=self.generation, session=1, map=1, control=1)
        self.ground: list[GroundItem] = []
        self._lain_since: dict[str, int] = {}
        self._orders: dict[str, _Order] = {}
        self._events: list[GameEvent] = []
        self._changed: dict[str, Ticket] = {}
        self._corpses: list[Unit] = []
        self._graves: list[tuple[int, Monster]] = []
        self._path: list[Cell] = []
        self._next_step_ms = 0
        self._attacking: str | None = None
        self._next_shot_ms = 0
        self._next_rest_ms = 0
        self._cast_ends_ms = 0
        self._event_seq = 0
        self._spawn_seq = 0
        self._ticket_seq = 0
        self._item_seq = 0
        self._in_sight: set[str] = set()

    # --- asked by the sink ---------------------------------------------------------------------

    def submit(self, operation_id: str, intent: Intent) -> Ticket:
        known = self._orders.get(operation_id)
        if known is not None:
            if (known.intent.kind, known.intent.args) != (intent.kind, intent.args):
                raise OperationConflict(operation_id)
            return known.ticket
        self._ticket_seq += 1
        ticket = Ticket(
            operation_id,
            f"m{self._ticket_seq}",
            intent.kind,
            TicketState.SENT,
            dict(intent.args),
            self.now_ms,
            self.now_ms,
            self.now_ms + intent.ttl_ms,
        )
        order = self._orders[operation_id] = _Order(ticket, intent)
        refusal = self._why_refused(intent)
        if refusal is not None:
            order.ticket = replace(ticket, state=TicketState.REJECTED, reason=refusal)
        elif self._is_so(intent):
            order.ticket = replace(ticket, state=TicketState.NO_OP)
        elif self.unheard and intent.kind not in BY_THE_CLIENT and not self._luck.randrange(self.unheard):
            self._lose(order)
        else:
            self._begin(order)
        # The caller has this state now; only later ones are news.
        self._changed.pop(operation_id, None)
        return order.ticket

    def _is_so(self, intent: Intent) -> bool:
        """There is nothing to do."""
        args = intent.args
        if intent.kind is ActionKind.MOVE_TO:
            return (args["x"], args["y"]) == self.me.cell
        return intent.kind is ActionKind.DISMOUNT and not self.me.mounts and not args.get("all")

    def _lose(self, order: _Order) -> None:
        """The server drops the order without a word. What uses something up it has done, and its answer is lost: of
        those the bag tells later."""
        kind = order.intent.kind
        if kind in COUNTED:
            self._answer(order)
            order.ticket = replace(order.ticket, state=TicketState.SENT)
        elif kind in STANDING:
            self._stand_still(but=order)
        if kind in DROPPED:
            after, why = DROPPED[kind]
            order.fate = [(self.now_ms + after, TicketState.REJECTED, why)]
            return
        end = (TicketState.CONFIRMED, "Reconciled") if kind in COUNTED else (TicketState.REJECTED, "NoEvidence")
        self._leave_open(order, end)

    def _leave_open(self, order: _Order, end: tuple[TicketState, str] = (TicketState.REJECTED, "NoEvidence")) -> None:
        """Nobody answers it. The client waits, says that it does not know, and compares at last."""
        late = self.now_ms + SETTLES.get(order.intent.kind, SETTLE_MS)
        lost = late + TIMED_OUT_MS
        order.fate = [
            (late, TicketState.TIMED_OUT, "Timeout"),
            (lost, TicketState.UNKNOWN, "Timeout"),
            (lost + LATE_ANSWER_MS, *end),
        ]

    def _settle_lost(self) -> None:
        for order in self._orders.values():
            while order.fate and order.ticket.open and self.now_ms >= order.fate[0][0]:
                _, state, why = order.fate.pop(0)
                self._set(order, state, why)

    def _polls(self) -> int:
        return self._luck.randint(*self.answer_polls)

    def cancel_unsent(self) -> None:
        for order in self._orders.values():
            if order.ticket.state is TicketState.APPROACHING:
                self._set(order, TicketState.CANCELLED, "LeaseLost")

    def release(self) -> None:
        """Our hands off: no more walking or shooting, and older intents are no longer good."""
        self._stand_still("LeaseLost")
        self.epochs = replace(self.epochs, control=self.epochs.control + 1)

    def _stand_still(
        self, why: str = "Superseded", but: _Order | None = None, state: TicketState = TicketState.CANCELLED
    ) -> None:
        self._path, self._attacking = [], None
        for order in self._orders.values():
            if order is not but and order.ticket.kind in (ActionKind.MOVE_TO, ActionKind.ATTACK) and order.ticket.open:
                self._set(order, state, why)

    def _why_refused(self, intent: Intent) -> str | None:
        """In the words of the client (ro_client game_api/action_plans.cpp): the planner goes by them."""
        mine, args = self.epochs, intent.args
        if replace(intent.epochs, profile=mine.profile) != mine:
            return "StaleEpoch"
        if intent.kind is ActionKind.RESPAWN:
            return "NotReady: not dead" if self.me.alive else None
        if self.me.alive is not True:
            return "Dead"
        if self.me.sitting and intent.kind in STANDING:
            return "Sitting"
        if self.me.casting and intent.kind in STANDING:
            return "Casting"
        if self.one_at_a_time and intent.kind in STANDING - {ActionKind.NAVIGATE}:
            if any(order.ticket.state is TicketState.APPROACHING for order in self._open(ActionKind.PICK_UP)):
                return "Busy: approaching"
        for extra in self.extras:
            if (refusal := extra.refuse(self, intent)) is not None:
                return refusal
        match intent.kind:
            case ActionKind.USE_ITEM if args.get("item_id") == FLY_WING and self.me.sitting:
                # The client lets it go, and the server says no (rathena pc_useitem, as of every DelayConsume item).
                return "ServerRefused"
            case ActionKind.USE_ITEM | ActionKind.EQUIP_AMMO | ActionKind.EQUIP:
                return _why_not_item(self.bag, args)
            case ActionKind.ATTACK:
                if self._monster(args.get("target")) is None:
                    return "TargetLost"
            case ActionKind.CAST_UNIT | ActionKind.CAST_GROUND:
                skill = self._skill(args.get("skill_id"))
                if skill is None or skill.level <= 0:
                    return "NotLearned"
                if (left := max(skill.ready_at_ms or 0, self.me.global_ready_at_ms or 0) - self.now_ms) > 0:
                    return f"Cooldown: {left} ms"
                if (self.me.sp or 0) < (skill.sp_cost or 0):
                    return "NotEnoughSp"
                target = args.get("target")
                known = self._monster(target) is not None or any(extra.knows(target) for extra in self.extras)
                if target not in (None, "self") and not known:
                    return "TargetLost"
            case ActionKind.TELEPORT:
                hop = self._skill(TELEPORT)
                if hop is None or hop.level <= 0:
                    return "NotLearned"
                if (self.me.sp or 0) < (hop.sp_cost or 0):
                    return "NotEnoughSp"
            case ActionKind.PICK_UP:
                thing = next((item for item in self.ground if item.key == args.get("key")), None)
                if thing is None:
                    return "TargetLost"
                if self._too_heavy(thing):
                    return "Overweight"
            case ActionKind.MOVE_TO:
                if (args.get("x"), args.get("y")) in self.blocked:
                    return "NoPath"
            case ActionKind.NAVIGATE:
                here, goal = self.me.cell, (args.get("x", 0), args.get("y", 0))
                if self.blocked and args.get("map") == self.me.map and here and self.blocked & set(line(here, goal)):
                    return "NoPath"
        return None

    def _begin(self, order: _Order) -> None:
        args = order.intent.args
        match order.intent.kind:
            case ActionKind.MOVE_TO:
                goal = (args["x"], args["y"])
                self._stand_still(but=order)
                order.ticket = replace(order.ticket, state=TicketState.SENT)
                self._walk_to(goal)
            case ActionKind.ATTACK:
                self._stand_still(but=order)
                self._attacking = args["target"]
                order.ticket = replace(order.ticket, state=TicketState.APPROACHING)
            case ActionKind.STOP_ATTACK:
                state = TicketState.NO_OP if self._attacking is None else TicketState.DISPATCHED
                self._stand_still(but=order)
                order.ticket = replace(order.ticket, state=state)
            case ActionKind.PICK_UP:
                self._stand_still(but=order)
                order.ticket = replace(order.ticket, state=TicketState.APPROACHING)
            case ActionKind.NAVIGATE:
                self._stand_still(but=order)
            case ActionKind.CANCEL_NAVIGATION:
                for journey in self._open(ActionKind.NAVIGATE):
                    self._set(journey, TicketState.CANCELLED, "Superseded")
                order.ticket = replace(order.ticket, state=TicketState.DISPATCHED)
            case ActionKind.PARTY_INVITE:
                # Whoever was asked has to answer (mock_party.Seat).
                order.ticket = replace(order.ticket, state=TicketState.SENT)
            case ActionKind.CAST_UNIT | ActionKind.CAST_GROUND | ActionKind.TELEPORT:
                self._stand_still(but=order)
                skill = self._skill(args.get("skill_id"))
                if self.one_at_a_time and skill is not None and skill.cast_ms:
                    self.me = replace(self.me, casting=True)
                    self._cast_ends_ms = self.now_ms + skill.cast_ms
                else:
                    order.polls = self._polls()
            case _:
                order.polls = self._polls()

    # --- the way back --------------------------------------------------------------------------

    def deliver(self) -> bool:
        """One decision period of the network. True: something came back."""
        for order in list(self._orders.values()):
            if order.polls is None or not order.ticket.open:
                continue
            order.polls -= 1
            if order.polls == 0:
                self._answer(order)
        return bool(self._changed)

    def _answer(self, order: _Order) -> None:
        args = order.intent.args
        match order.intent.kind:
            case ActionKind.USE_ITEM if args["item_id"] == FLY_WING:
                self._take(FLY_WING, 1)
                self.fly()
            case ActionKind.TELEPORT:
                skill = self._skill(TELEPORT)
                self.me = replace(self.me, sp=(self.me.sp or 0) - ((skill.sp_cost if skill else 0) or 0))
                self.fly()
            case ActionKind.RESPAWN:
                self.change_map(*self.save_point, expected=True)
                self.me = replace(self.me, alive=True, hp=(self.me.max_hp or 0) // 2, sitting=False, statuses=())
            case ActionKind.EQUIP:
                self._wear(args["index"])
            case ActionKind.DISMOUNT:
                self.me = replace(self.me, mounts=())
            case ActionKind.USE_ITEM:
                self._take(args["item_id"], 1)
                what, low, high = HEALS.get(args["item_id"], ("hp", 0, 0))
                amount = self.random.randint(low, high)
                if what == "hp":
                    self.me = replace(self.me, hp=min(self.me.max_hp or 0, (self.me.hp or 0) + amount))
                else:
                    self.me = replace(self.me, sp=min(self.me.max_sp or 0, (self.me.sp or 0) + amount))
            case ActionKind.EQUIP_AMMO:
                self.me = replace(self.me, ammo_item_id=args["item_id"])
            case ActionKind.SET_SITTING:
                self.me = replace(self.me, sitting=args["sitting"])
                self._next_rest_ms = self.now_ms + REST_MS
            case ActionKind.PICK_UP:
                self._gain(args["key"])
            case ActionKind.CAST_UNIT | ActionKind.CAST_GROUND:
                self._cast(args)
        for extra in self.extras:
            extra.answer(self, order.intent)
        self._set(order, TicketState.CONFIRMED)

    def _cast(self, args: dict[str, JsonValue]) -> None:
        skill = self._skill(args["skill_id"])
        assert skill is not None
        self.me = replace(self.me, sp=(self.me.sp or 0) - (skill.sp_cost or 0))
        if skill.skill_id in self.delays:
            own, after = self.delays[skill.skill_id]
            self.skills[self.skills.index(skill)] = replace(skill, ready_at_ms=self.now_ms + own)
            self.me = replace(self.me, global_ready_at_ms=self.now_ms + after)
        self.tell(events.SKILL_USED, None, source=events.SELF, skill_id=skill.skill_id, target=args.get("target"))
        if skill.skill_id == CONCENTRATION:
            self.me = replace(self.me, statuses=tuple(sorted({*(self.me.statuses or ()), EFST_CONCENTRATION})))
        monster = self._monster(args.get("target"))
        if monster is not None:
            self._hit(monster, self.random.randint(50, 70))

    # --- play ----------------------------------------------------------------------------------

    def advance(self, tick_ms: int) -> None:
        self.now_ms += tick_ms
        since = self.now_ms - self.started_ms
        due = [act for at, act in self.script if at <= since]
        self.script = [(at, act) for at, act in self.script if at > since]
        for act in due:
            act(self)
        for extra in self.extras:
            extra.advance(self)
        self._settle_lost()
        self._clear_away()
        if self.me.alive is not True:
            return
        self._finish_cast()
        self._walk()
        self._shoot()
        self._fetch()
        self._travel()
        for monster in list(self.monsters):
            self._monster_turn(monster)
        self._rest()
        self._respawn()

    def _clear_away(self) -> None:
        for item in self.ground:
            self._lain_since.setdefault(item.key, self.now_ms)
        self.ground = [item for item in self.ground if self.now_ms - self._lain_since[item.key] < self.lies_ms]
        self._lain_since = {item.key: self._lain_since[item.key] for item in self.ground}

    def _finish_cast(self) -> None:
        if not self.me.casting or not self._cast_ends_ms or self.now_ms < self._cast_ends_ms:
            return
        self.me, self._cast_ends_ms = replace(self.me, casting=False), 0
        for order in (*self._open(ActionKind.CAST_UNIT), *self._open(ActionKind.CAST_GROUND)):
            if order.polls is None and not order.fate:
                order.polls = self._polls()

    def _walk_to(self, goal: Cell) -> None:
        assert self.me.cell is not None
        self._path = list(line(self.me.cell, goal))
        self._next_step_ms = self.now_ms + WALK_MS
        self.me = replace(self.me, sitting=False)

    def _walk(self) -> None:
        while self._path and self.now_ms >= self._next_step_ms:
            if self._path[0] in self.blocked:
                # The server says nothing about this: only the lack of progress shows.
                self._path = []
                return
            self.me = replace(self.me, cell=self._path.pop(0))
            self._next_step_ms += WALK_MS
        if not self._path:
            for order in self._open(ActionKind.MOVE_TO):
                if self.me.cell == (order.intent.args["x"], order.intent.args["y"]):
                    self._set(order, TicketState.CONFIRMED)

    def _shoot(self) -> None:
        if self._attacking is None:
            return
        monster = self._monster(self._attacking)
        if monster is None:
            self._stand_still("TargetLost", state=TicketState.REJECTED)
            return
        assert self.me.cell is not None
        if skill_distance(self.me.cell, monster.cell) > 9:
            if not self._path:
                self._walk_to(monster.cell)
            return
        self._path = []
        if self.now_ms < self._next_shot_ms:
            return
        self._next_shot_ms = self.now_ms + SHOT_MS
        ammo = self.me.ammo_item_id
        if not ammo:
            # Only the player is told of that: the client goes on with the attack and waits for the first blow.
            for order in self._open(ActionKind.ATTACK):
                if not order.fate:
                    self._leave_open(order)
            return
        for order in self._open(ActionKind.ATTACK):
            self._set(order, TicketState.CONFIRMED)
        self._take(ammo, 1)
        if all(stack.item_id != ammo for stack in self.bag):
            self.me = replace(self.me, ammo_item_id=0)
        self._hit(monster, self.random.randint(22, 34))

    def _fetch(self) -> None:
        for order in self._open(ActionKind.PICK_UP):
            if order.ticket.state is not TicketState.APPROACHING:
                continue
            item = next((i for i in self.ground if i.key == order.intent.args["key"]), None)
            if item is None:
                self._set(order, TicketState.REJECTED, "TargetLost")
            elif self.me.cell is not None and square_distance(self.me.cell, item.cell) <= 1:
                self._path = []
                order.polls = self._polls()
                self._set(order, TicketState.SENT)
            elif not self._path:
                self._walk_to(item.cell)

    def _travel(self) -> None:
        for order in self._open(ActionKind.NAVIGATE):
            if self.now_ms - order.ticket.created_ms >= JOURNEY_MS:
                args = order.intent.args
                self.change_map(args["map"], (args["x"] or 160, args["y"] or 185), expected=True)
                self._set(order, TicketState.CONFIRMED)

    def _monster_turn(self, monster: Monster) -> None:
        if monster.prey is not None:
            return
        if not monster.angry or monster.bite[1] == 0 or self.me.cell is None:
            return
        if square_distance(self.me.cell, monster.cell) > 1:
            if self.now_ms >= monster.next_step_ms:
                monster.next_step_ms = self.now_ms + MONSTER_WALK_MS
                monster.cell = next(line(monster.cell, self.me.cell))
        elif self.now_ms >= monster.next_bite_ms:
            monster.next_bite_ms = self.now_ms + BITE_MS
            self.hurt(self.random.randint(*monster.bite), monster)

    def _rest(self) -> None:
        if self.me.sitting and self.now_ms >= self._next_rest_ms:
            self._next_rest_ms = self.now_ms + REST_MS
            hp, max_hp, sp, max_sp = (v or 0 for v in (self.me.hp, self.me.max_hp, self.me.sp, self.me.max_sp))
            self.me = replace(self.me, hp=min(max_hp, hp + max_hp * 3 // 100), sp=min(max_sp, sp + max_sp * 3 // 100))

    def _respawn(self) -> None:
        due = [monster for at, monster in self._graves if at <= self.now_ms]
        self._graves = [(at, monster) for at, monster in self._graves if at > self.now_ms]
        for monster in due:
            (x1, y1), (x2, y2) = self.field_area
            cell = (self.random.randint(x1, x2), self.random.randint(y1, y2))
            self.add(replace(monster, cell=cell, hp=monster.max_hp, angry=False, bitten_ms=None))

    # --- for scenarios and tests ---------------------------------------------------------------

    def add(self, monster: Monster) -> Monster:
        self._spawn_seq += 1
        monster.seq = self._spawn_seq
        self.monsters.append(monster)
        self.tell(events.UNIT_SEEN, monster.key)
        return monster

    def tell(self, kind: str, key: str | None = None, **data: JsonValue) -> None:
        self._event_seq += 1
        self._events.append(GameEvent(self._event_seq, kind, self.now_ms, key, data))

    def hurt(self, amount: int, by: Monster | None = None) -> None:
        hp = max(0, (self.me.hp or 0) - amount)
        self.me = replace(self.me, hp=hp)
        if by is not None:
            by.bitten_ms = self.now_ms
        source = {} if by is None else {"source": by.key}
        self.tell(events.DAMAGE, None, target=events.SELF, amount=amount, miss=False, **source)
        if hp == 0:
            self._stand_still("Dead", state=TicketState.REJECTED)
            self.me = replace(self.me, alive=False)
            self.tell(events.DEATH)

    def hurt_to(self, hp: int, by: Monster | None = None) -> None:
        """Whatever has happened before, HP is ``hp`` after this blow."""
        if (self.me.hp or 0) > hp:
            self.hurt((self.me.hp or 0) - hp, by)

    def take_over(self, what: str, step: Cell) -> None:
        """The player moves by hand: our unsent work is dropped and the control epoch goes up."""
        self.cancel_unsent()
        self._stand_still("LeaseLost")
        if self.me.cell is not None:
            self.me = replace(self.me, cell=(self.me.cell[0] + step[0], self.me.cell[1] + step[1]), sitting=False)
        self.epochs = replace(self.epochs, control=self.epochs.control + 1)
        self.tell(events.TAKEOVER, None, what=what)

    def change_map(self, name: str, cell: Cell, *, expected: bool = False) -> None:
        self._stand_still("MapChanged", state=TicketState.REJECTED)
        if name != self.me.map:
            self.monsters, self.ground, self._graves = [], [], []
        self._land(name, cell, expected)

    def fly(self) -> None:
        """Somewhere else on the same map, as far from here as a few tries give."""
        assert self.me.cell is not None and self.me.map is not None
        self._stand_still("MapChanged", state=TicketState.REJECTED)
        (x1, y1), (x2, y2) = self.field_area
        places = [(self.random.randint(x1, x2), self.random.randint(y1, y2)) for _ in range(8)]
        here = self.me.cell
        self._land(self.me.map, max(places, key=lambda cell: square_distance(cell, here)), True)

    def _land(self, name: str, cell: Cell, expected: bool) -> None:
        """The client builds the map anew: whoever is there is seen for the first time, and has lost us."""
        self.me = replace(self.me, map=name, cell=cell)
        self.epochs = replace(self.epochs, map=self.epochs.map + 1)
        self._in_sight = set()
        for monster in self.monsters:
            self._spawn_seq += 1
            monster.seq, monster.bitten_ms = self._spawn_seq, None
            monster.angry = monster.angry and monster.prey is not None
        self.tell(events.MAP_CHANGED, None, map=name, expected=expected)

    # --- small helpers -------------------------------------------------------------------------

    def _set(self, order: _Order, state: TicketState, reason: str | None = None) -> None:
        order.ticket = replace(order.ticket, state=state, updated_ms=self.now_ms, reason=reason)
        self._changed[order.ticket.operation_id] = order.ticket

    def _open(self, kind: ActionKind) -> list[_Order]:
        return [order for order in self._orders.values() if order.ticket.kind is kind and order.ticket.open]

    def _stack(self, index: JsonValue) -> BagItem | None:
        return next((item for item in self.bag if item.index == index), None)

    def _skill(self, skill_id: JsonValue) -> SkillState | None:
        return next((skill for skill in self.skills if skill.skill_id == skill_id), None)

    def _monster(self, key: JsonValue) -> Monster | None:
        return next((monster for monster in self.monsters if monster.key == key), None)

    def _take(self, item_id: int, amount: int) -> None:
        for at, stack in enumerate(self.bag):
            if stack.item_id == item_id:
                left = stack.amount - amount
                self.bag[at : at + 1] = [replace(stack, amount=left)] if left > 0 else []
                self._weigh(-(stack.unit_weight or 0) * amount)
                return

    def _wear(self, index: int) -> None:
        """What was in its place comes off. Without a place it goes into the right hand. An accessory for either side
        goes to the right if nothing is there, else to the left, whatever that has (rathena pc_equipitem)."""
        new = self._stack(index)
        slots = (new.fits_in if new else 0) or 0
        if slots == EITHER_SIDE:
            on = sum(stack.worn_in or 0 for stack in self.bag if stack.equipped and (stack.worn_in or 0) & EITHER_SIDE)
            slots = RIGHT_SIDE if not on & RIGHT_SIDE else EITHER_SIDE - RIGHT_SIDE
        for at, stack in enumerate(self.bag):
            places = (stack.worn_in if stack.equipped else 0) or stack.fits_in
            apart = slots and places and not slots & places
            if stack.index == index:
                self.bag[at] = replace(stack, equipped=True, worn_in=slots or stack.fits_in)
            elif stack.equipped and stack.category == "equipment" and not apart:
                self.bag[at] = replace(stack, equipped=False, worn_in=0)
        self.me = replace(self.me, weapon_broken=False)

    def sees(self, cell: Cell) -> bool:
        return self.sight is None or self.me.cell is None or square_distance(self.me.cell, cell) <= self.sight

    def _gain(self, key: str) -> None:
        item = next((i for i in self.ground if i.key == key), None)
        if item is None:
            return
        self.ground.remove(item)
        self._weigh((item.unit_weight or 0) * item.amount)
        for at, stack in enumerate(self.bag):
            if stack.item_id == item.item_id:
                self.bag[at] = replace(stack, amount=stack.amount + item.amount)
                return
        index = max((stack.index for stack in self.bag), default=0) + 1
        self.bag.append(
            BagItem(
                index,
                item.item_id,
                item.amount,
                f"{item.item_id}-0",
                item.name,
                item.category,
                item.unit_weight,
                identified=True,
                refine=0,
                cards=(),
                options=0,
            )
        )

    def _too_heavy(self, thing: GroundItem) -> bool:
        after = (self.me.weight or 0) + (thing.unit_weight or 0) * thing.amount
        return bool(self.me.max_weight) and after > (self.me.max_weight or 0)

    def _weigh(self, change: int) -> None:
        self.me = replace(self.me, weight=(self.me.weight or 0) + change)

    def _hit(self, monster: Monster, damage: int) -> None:
        monster.hp -= damage
        monster.angry = True
        self.tell(events.DAMAGE, None, source=events.SELF, target=monster.key, amount=damage, miss=False)
        if monster.hp > 0:
            return
        self.monsters.remove(monster)
        self._corpses.append(replace(self._unit(monster), hp=0, alive=False))
        self.tell(events.DEATH, monster.key, by=events.SELF)
        if self._attacking == monster.key:
            self._attacking = None
        self.me = replace(self.me, base_exp=(self.me.base_exp or 0) + 27, job_exp=(self.me.job_exp or 0) + 20)
        self._item_seq += 1
        drop = GroundItem(f"drop:{self._item_seq}", JELLOPY, monster.cell, 1, "傑勒比結晶", True, "material", 10)
        self.ground.append(drop)
        if self.respawn:
            self._graves.append((self.now_ms + RESPAWN_MS, monster))

    def _unit(self, monster: Monster) -> Unit:
        hurt = monster.hp < monster.max_hp
        return Unit(
            monster.key,
            UnitKind.MONSTER,
            monster.cell,
            monster.class_id,
            monster.name,
            # As in the game, the bar only shows once it has been hit.
            hp=monster.hp if hurt else None,
            max_hp=monster.max_hp if hurt else None,
            element="水",
            race="植物",
            size="中型",
            attacking_us=monster.bitten_ms is not None and self.now_ms - monster.bitten_ms <= BITE_MEMORY_MS,
            engaged_by_others=monster.engaged_by_others,
            statuses=(),
            in_sight_line=True,
            path_cells=None if self.me.cell is None else square_distance(self.me.cell, monster.cell),
        )

    def frame(self, index: int) -> Frame:
        """The world as it is now. Events, corpses and ticket news are handed out once."""
        seen = [monster for monster in self.monsters if self.sees(monster.cell)]
        now_seen = {monster.key for monster in seen}
        if self.sight is not None:
            alive = {monster.key for monster in self.monsters}
            for key in sorted(self._in_sight & alive - now_seen):
                self.tell(events.UNIT_LOST, key, reason="outOfSight")
        self._in_sight = now_seen
        units = sorted([*map(self._unit, seen), *self._corpses], key=lambda unit: unit.key)
        frame = Frame(
            index=index,
            now_ms=self.now_ms,
            epochs=self.epochs,
            self=self.me,
            units=tuple(units),
            ground_items=tuple(self.ground),
            bag=tuple(self.bag),
            skills=tuple(self.skills),
            events=tuple(self._events),
            tickets=tuple(self._changed.values()),
            observed_ms=self.now_ms,
        )
        for extra in self.extras:
            frame = extra.fill(self, frame)
        self._events, self._corpses, self._changed = [], [], {}
        return frame


def _why_not_item(where: list[BagItem], args: Mapping[str, JsonValue]) -> str | None:
    """item_refusal of the client: the very thing that was meant, and as much of it."""
    item = next((item for item in where if item.index == args.get("index")), None)
    if item is None or (item.item_id, item.fingerprint) != (args.get("item_id"), args.get("fingerprint")):
        return "StaleFingerprint"
    if (args.get("amount") or 1) > item.amount:
        return f"StaleFingerprint: only {item.amount} left"
    return None
