"""Friends in the made-up game: they walk, fight, get hurt and can be helped. And a party between several such games,
each with a player of its own: who asks whom, who is where."""

from __future__ import annotations

from dataclasses import dataclass, field, replace

from ro_agent.engine import events
from ro_agent.engine.types import (
    ActionKind,
    Cell,
    Frame,
    Intent,
    JsonValue,
    PartyInfo,
    PartyMember,
    TicketState,
    Unit,
    UnitKind,
)
from ro_agent.rules.geometry import line, skill_distance, square_distance
from ro_agent.sources.mock_world import BITE_MS, MONSTER_WALK_MS, WALK_MS, Extra, MockWorld, Monster

HEAL, REVIVE, BLESSING = 28, 54, 34
EFST_BLESSING = 10
FRIEND_SHOT_MS = 900
# rAthena party_share_level.
SHARE_LEVELS = 15


@dataclass(slots=True)
class Friend:
    number: int
    name: str
    job_id: int
    cell: Cell
    map: str
    hp: int = 1000
    max_hp: int = 1000
    leader: bool = False
    online: bool = True
    # Strikes at the monster nearest to them.
    fights: bool = False
    # Where they walk to.
    goal: Cell | None = None
    statuses: tuple[int, ...] = ()
    next_step_ms: int = 0
    next_blow_ms: int = 0

    @property
    def key(self) -> str:
        return f"{9000 + self.number}:1"


@dataclass
class Party(Extra):
    friends: list[Friend] = field(default_factory=list)

    def called(self, name: str) -> Friend:
        return next(friend for friend in self.friends if friend.name == name)

    def advance(self, world: MockWorld) -> None:
        for friend in self.friends:
            if friend.hp > 0 and friend.online and friend.map == world.me.map:
                self._walk(world, friend)
                self._strike(world, friend)
        for monster in list(world.monsters):
            victim = next((f for f in self.friends if f.key == monster.prey), None)
            if victim is None:
                continue
            if victim.hp <= 0 or victim.map != world.me.map:
                # The next one it knows of is us.
                monster.prey, monster.angry = None, True
            else:
                self._bite(world, monster, victim)

    def _walk(self, world: MockWorld, friend: Friend) -> None:
        if friend.goal is None or friend.goal == friend.cell:
            friend.goal = None
        elif world.now_ms >= friend.next_step_ms:
            friend.cell = next(line(friend.cell, friend.goal))
            friend.next_step_ms = world.now_ms + WALK_MS

    def _strike(self, world: MockWorld, friend: Friend) -> None:
        if not friend.fights or not world.monsters or world.now_ms < friend.next_blow_ms:
            return
        monster = min(world.monsters, key=lambda m: (square_distance(m.cell, friend.cell), m.key))
        if square_distance(monster.cell, friend.cell) <= 9:
            friend.next_blow_ms = world.now_ms + FRIEND_SHOT_MS
            damage = world.random.randint(5, 9)
            if monster.hp > damage:
                monster.hp -= damage
                world.tell(events.DAMAGE, None, source=friend.key, target=monster.key, amount=damage, miss=False)

    def _bite(self, world: MockWorld, monster: Monster, victim: Friend) -> None:
        if square_distance(monster.cell, victim.cell) > 1:
            if world.now_ms >= monster.next_step_ms:
                monster.next_step_ms = world.now_ms + MONSTER_WALK_MS
                monster.cell = next(line(monster.cell, victim.cell))
        elif world.now_ms >= monster.next_bite_ms:
            monster.next_bite_ms = world.now_ms + BITE_MS
            # What the client calls "attacking us" takes in the party.
            monster.bitten_ms = world.now_ms
            taken = world.random.randint(*monster.bite)
            victim.hp = max(0, victim.hp - taken)
            world.tell(events.DAMAGE, None, source=monster.key, target=victim.key, amount=taken, miss=False)

    def _friend(self, key: JsonValue) -> Friend | None:
        return next((friend for friend in self.friends if friend.key == key), None)

    def knows(self, key: JsonValue) -> bool:
        return self._friend(key) is not None

    def refuse(self, world: MockWorld, intent: Intent) -> str | None:
        friend = self._friend(intent.args.get("target"))
        if intent.kind is not ActionKind.CAST_UNIT or friend is None:
            return None
        skill = next((k for k in world.skills if k.skill_id == intent.args.get("skill_id")), None)
        if friend.map != world.me.map or not world.sees(friend.cell):
            return "TargetLost"
        if skill is not None and world.me.cell is not None:
            if skill_distance(world.me.cell, friend.cell) > (skill.range_cells or 0):
                return "OutOfRange"
        if (friend.hp > 0) == (intent.args.get("skill_id") == REVIVE):
            return "ServerRefused" if friend.hp > 0 else "TargetLost"
        return None

    def answer(self, world: MockWorld, intent: Intent) -> None:
        friend = self._friend(intent.args.get("target"))
        if intent.kind is not ActionKind.CAST_UNIT or friend is None:
            return
        skill_id = intent.args.get("skill_id")
        if skill_id == HEAL and friend.hp > 0:
            friend.hp = min(friend.max_hp, friend.hp + world.random.randint(180, 260))
        elif skill_id == REVIVE:
            friend.hp = max(friend.hp, friend.max_hp * 3 // 10)
        elif skill_id == BLESSING:
            friend.statuses = (EFST_BLESSING,)

    def fill(self, world: MockWorld, frame: Frame) -> Frame:
        me = world.me
        party = [
            PartyMember("0", me.name or "", me.job_id, me.base_level, me.map, me.cell, is_self=True, alive=me.alive)
        ]
        units = list(frame.units)
        for friend in self.friends:
            here = friend.online and friend.map == me.map
            seen = here and world.sees(friend.cell)
            party.append(
                PartyMember(
                    str(friend.number),
                    friend.name,
                    friend.job_id,
                    80,
                    friend.map if friend.online else None,
                    # On another map only its name is told.
                    friend.cell if here else None,
                    friend.hp if here else None,
                    friend.max_hp if here else None,
                    friend.online,
                    friend.leader,
                    friend.hp > 0 if here else None,
                    friend.key if seen else None,
                )
            )
            if seen:
                units.append(
                    Unit(
                        friend.key,
                        UnitKind.PLAYER,
                        friend.cell,
                        name=friend.name,
                        alive=friend.hp > 0,
                        party_member=True,
                        statuses=friend.statuses,
                        in_sight_line=True,
                    )
                )
        return replace(frame, party=tuple(party), units=tuple(units))


# --- several games, one party --------------------------------------------------------------------


@dataclass
class PartyServer:
    """What the games of several players know of each other: the party, the invitations, and where everybody is."""

    worlds: dict[str, MockWorld] = field(default_factory=dict)
    offline: set[str] = field(default_factory=set)
    name: str | None = None
    even: bool = False
    # How what is picked up is shared. None: a client from before this could be told and set, or a party be left.
    items: str | None = None
    # The first one leads.
    members: list[str] = field(default_factory=list)
    # Who is asked, to the name of the party; and what they said, for the one who asked.
    asked: dict[str, str] = field(default_factory=dict)
    answers: dict[str, bool] = field(default_factory=dict)
    # Names of parties that somebody else has.
    taken: set[str] = field(default_factory=set)

    def join(self, name: str, world: MockWorld) -> Seat:
        self.worlds[name] = world
        return Seat(self, name)

    def of(self, name: str) -> str | None:
        return self.name if name in self.members else None

    def leave(self, name: str) -> None:
        self.members.remove(name)
        if not self.members:
            self.name, self.even = None, False

    @property
    def levels_fit(self) -> bool:
        levels = [self.worlds[name].me.base_level or 0 for name in self.members if name not in self.offline]
        return max(levels, default=0) - min(levels, default=0) <= SHARE_LEVELS


@dataclass
class Seat(Extra):
    """One player's place at the server."""

    server: PartyServer
    name: str

    def refuse(self, world: MockWorld, intent: Intent) -> str | None:
        server, args, mine = self.server, intent.args, self.server.of(self.name)
        leads = mine is not None and server.members[0] == self.name
        match intent.kind:
            case ActionKind.PARTY_CREATE:
                if mine is not None:
                    return "InParty"
                return "NameTaken" if args["name"] in {*server.taken, server.name} else None
            case ActionKind.PARTY_SHARE:
                if not leads:
                    return "NotPartyLeader"
                if "items" in args and server.items is None:
                    return "InvalidParams: args has an unknown key"
                return "LevelsTooFar" if args["exp"] == "even" and not server.levels_fit else None
            case ActionKind.PARTY_INVITE:
                who = str(args["name"])
                if not leads:
                    return "NotPartyLeader"
                if who not in server.worlds or who in server.offline:
                    return "Offline"
                taken = "InParty: in another party, or not answered another invitation yet"
                return taken if server.of(who) or who in server.asked else None
            case ActionKind.PARTY_LEAVE:
                if server.items is None:
                    return "Unsupported: this client cannot do that action"
                return None if mine == args["party"] else "StaleStep: in another party"
            case ActionKind.PARTY_ANSWER:
                return (
                    None if server.asked.get(self.name) == args["party"] else "StaleStep: no invitation to this party"
                )
        return None

    def answer(self, world: MockWorld, intent: Intent) -> None:
        server = self.server
        match intent.kind:
            case ActionKind.PARTY_CREATE:
                server.name, server.members, server.even = str(intent.args["name"]), [self.name], False
            case ActionKind.PARTY_SHARE:
                server.even = intent.args["exp"] == "even"
                server.items = str(intent.args.get("items", server.items)) if server.items else None
            case ActionKind.PARTY_LEAVE:
                server.leave(self.name)
            case ActionKind.PARTY_ANSWER:
                del server.asked[self.name]
                server.answers[self.name] = joined = intent.args["accept"] is True and server.name is not None
                if joined:
                    server.members.append(self.name)
                    server.even = server.even and server.levels_fit

    def advance(self, world: MockWorld) -> None:
        for order in world._open(ActionKind.PARTY_INVITE):
            who = str(order.intent.args["name"])
            if (said := self.server.answers.pop(who, None)) is not None:
                world._set(order, TicketState.CONFIRMED if said else TicketState.REJECTED, None if said else "Declined")
            elif who not in self.server.asked:
                self.server.asked[who] = self.server.name or ""

    def _sees(self, world: MockWorld, other: MockWorld) -> bool:
        return other.me.map == world.me.map and other.me.cell is not None and world.sees(other.me.cell)

    def fill(self, world: MockWorld, frame: Frame) -> Frame:
        server, mine = self.server, self.server.of(self.name)
        shared = None if mine is None else "even" if server.even else "each"
        info = PartyInfo(mine, shared, server.asked.get(self.name), server.items)
        party, units = [], list(frame.units)
        for number, name in enumerate(server.members if mine is not None else ()):
            me, online = server.worlds[name].me, name not in server.offline
            here = online and me.map == world.me.map
            party.append(
                PartyMember(
                    str(number),
                    name,
                    me.job_id,
                    me.base_level,
                    me.map if online else None,
                    me.cell if here else None,
                    me.hp if here else None,
                    me.max_hp if here else None,
                    online,
                    number == 0,
                    me.alive if here else None,
                    f"{9500 + number}:1" if here and name != self.name else None,
                    is_self=name == self.name,
                )
            )
        for name, other in server.worlds.items():
            if name == self.name or name in server.offline or not self._sees(world, other):
                continue
            number = server.members.index(name) if name in server.members else 90 + list(server.worlds).index(name)
            assert other.me.cell is not None
            units.append(
                Unit(
                    f"{9500 + number}:1",
                    UnitKind.PLAYER,
                    other.me.cell,
                    name=name,
                    alive=other.me.alive is not False,
                    party_member=mine is not None and name in server.members,
                    statuses=(),
                    in_sight_line=True,
                    sitting=other.me.sitting,
                )
            )
        return replace(frame, party=tuple(party), party_info=info, units=tuple(units))
