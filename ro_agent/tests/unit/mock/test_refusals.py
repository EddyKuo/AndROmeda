"""The made-up worlds refuse in the words of the real client. The planner goes by them, so a world that says it in its
own words tests nothing of what follows a refusal."""

from __future__ import annotations

import ast
import re
from collections.abc import Callable, Iterator
from dataclasses import replace
from pathlib import Path
from typing import Any

import pytest

from ro_agent.engine.reasons import code_of, explain
from ro_agent.engine.types import ActionKind, BagItem, GroundItem, Intent, Priority, TicketState
from ro_agent.sources import mock_world
from ro_agent.sources.mock import MockSource
from ro_agent.sources.mock_scenarios import Scenario
from ro_agent.sources.mock_town import (
    BOW,
    FIELD,
    INDOORS,
    TOWN,
    TownWorld,
    demo_profile,
    standard,
)
from ro_agent.sources.mock_world import ARROW, DOUBLE_STRAFE, FLY_WING, JELLOPY, WHITE_POTION

ROOT = Path(__file__).parents[4]
WORLDS = [
    *sorted(Path(mock_world.__file__).parent.glob("mock*.py")),
    *sorted((Path(__file__).parents[1] / "job_quest").glob("*_world.py")),
]
CLIENT = [ROOT / "ro_client" / "src" / name for name in ("game_api", "plugins")]
# Who says why: these return it, and to those it is handed.
SAY = re.compile(r"refuse|_?why_\w+")
TOLD = {"_stand_still": 0, "_stop_route": 0, "_set": 2, "replace": None}


def _texts(node: ast.AST) -> Iterator[str]:
    """What stands in it as text; of an f-string what comes before the first value, with "…" for the rest."""
    if isinstance(node, ast.JoinedStr):
        first = node.values[0]
        yield (first.value if isinstance(first, ast.Constant) else "") + "…"
    elif isinstance(node, ast.Constant):
        if isinstance(node.value, str):
            yield node.value
    elif isinstance(node, ast.IfExp):
        yield from _texts(node.body)
        yield from _texts(node.orelse)
    elif isinstance(node, ast.Dict):
        for value in node.values:
            yield from _texts(value)


def _said(path: Path) -> Iterator[tuple[int, str]]:
    for node in ast.walk(ast.parse(path.read_text(encoding="utf-8"))):
        if isinstance(node, ast.FunctionDef) and SAY.fullmatch(node.name):
            for inner in ast.walk(node):
                if isinstance(inner, ast.Return | ast.Assign) and inner.value is not None:
                    yield from ((inner.lineno, text) for text in _texts(inner.value))
        elif isinstance(node, ast.Call):
            name = node.func.attr if isinstance(node.func, ast.Attribute) else getattr(node.func, "id", "")
            if name in TOLD:
                at = TOLD[name]
                found = [] if at is None else node.args[at : at + 1]
                found += [word.value for word in node.keywords if word.arg in ("why", "reason")]
                for value in found:
                    yield from ((node.lineno, text) for text in _texts(value))


def test_every_reason_is_a_code_that_is_known() -> None:
    said = {(path.name, line, text) for path in WORLDS for line, text in _said(path)}
    assert len(said) > 60, "the search above finds them"
    assert not sorted(row for row in said if code_of(row[2].rstrip("…")) is None)


@pytest.mark.skipif(not CLIENT[0].is_dir(), reason="ro_agent stands without the client")
def test_the_client_says_every_one_of_them() -> None:
    words = {
        text
        for folder in CLIENT
        for path in folder.glob("*.cpp")
        for text in re.findall(r'"((?:[^"\\\n]|\\.)*)"', path.read_text(encoding="utf-8"))
    }
    # {"Unsupported", "no such command"} is told as "Unsupported: no such command".
    words |= {
        f"{code}: {text}"
        for folder in CLIENT
        for path in folder.glob("*.cpp")
        for code, text in re.findall(r'\{"(\w+)", "([^"]+)"', path.read_text(encoding="utf-8"))
    }
    # "NotReady: no " + which; "Busy: " + kind; where + " has an unknown key"
    begun = tuple(word for word in words if re.fullmatch(r"\w+: .+ ", word))
    ends = tuple(word for word in words if re.fullmatch(r" \w.{10,}", word))

    def known(text: str) -> bool:
        if text.endswith("…"):
            return text[:-1] in words
        code, _, rest = text.partition(": ")
        return text in words or text.startswith(begun) or (f"{code}: " in words and rest.endswith(ends))

    unknown = {(path.name, line, text) for path in WORLDS for line, text in _said(path) if not known(text)}
    assert not sorted(unknown)


# --- each of them is really said --------------------------------------------------------------------------------


def _world() -> TownWorld:
    source = MockSource(Scenario("town", "", standard, demo_profile(), TownWorld))
    assert isinstance(source.world, TownWorld)
    return source.world


def _item(world: TownWorld, item_id: int, amount: int = 1, where: str = "bag") -> dict[str, Any]:
    item = next(item for item in getattr(world, where) if item.item_id == item_id)
    return {"index": item.index, "item_id": item_id, "fingerprint": item.fingerprint, "amount": amount}


def _shop(world: TownWorld, mode: str, item_id: int, amount: int, **more: Any) -> dict[str, Any]:
    """An order at the counter, with the shop open for it."""
    world.enter(INDOORS, (124, 76), expected=True)
    world.talk_to(next(npc for npc in world.npcs if npc.shop))
    world._shop_mode = mode
    row = {"item_id": item_id, "amount": amount, "unit_price": world.prices.get(item_id, 0)}
    row |= {} if mode == "buy" else _item(world, item_id, amount)
    order = {"shop_key": f"shop:{world._shop_no}", "revision": world.revision, "items": [row]}
    return order | ({"max_total": 1_000_000} if mode == "buy" else {}) | more


def _storage(world: TownWorld) -> None:
    world.enter(TOWN, (153, 29), expected=True)
    world.open_storage()


def _dead(world: TownWorld) -> dict[str, Any]:
    world.hurt(1_000_000)
    return {"x": 160, "y": 186}


def _sitting(world: TownWorld) -> dict[str, Any]:
    world.me = replace(world.me, sitting=True)
    return {"x": 160, "y": 186}


def _wing_on_a_chair(world: TownWorld) -> dict[str, Any]:
    """The client sends it all the same (plan_item); it is the server that says no (rathena pc_useitem)."""
    world.bag.append(BagItem(90, FLY_WING, 1, "601-0", "蒼蠅翅膀", "usable"))
    return _item(world, FLY_WING) | _sitting(world)


def _walled(world: TownWorld) -> dict[str, Any]:
    world.blocked = frozenset({(160, 186)})
    return {"x": 160, "y": 186}


def _talking(world: TownWorld) -> dict[str, Any]:
    world.enter(TOWN, (153, 29), expected=True)
    kafra = world.npcs[0]
    world.talk_to(kafra)
    return {"target": kafra.key, "map": FIELD, "x": 160, "y": 185, "step": world._step, "option": 0, "text": "使用倉庫"}


def _at_the_menu(world: TownWorld) -> dict[str, Any]:
    args = _talking(world)
    world._turn(None)
    return args | {"step": world._step}


def _double(world: TownWorld, **more: Any) -> dict[str, Any]:
    return {"skill_id": DOUBLE_STRAFE, "level": 5, "target": world.monsters[0].key, **more}


def _tired(world: TownWorld) -> dict[str, Any]:
    world.me = replace(world.me, sp=1)
    return _double(world)


def _too_soon(world: TownWorld) -> dict[str, Any]:
    world.me = replace(world.me, global_ready_at_ms=world.now_ms + 700)
    return _double(world)


def _dear(world: TownWorld) -> dict[str, Any]:
    order = _shop(world, "buy", WHITE_POTION, 1)
    world.prices[WHITE_POTION] = 1_500
    return order


def _changed(world: TownWorld) -> dict[str, Any]:
    order = _shop(world, "buy", WHITE_POTION, 1)
    world.revision += 1
    return order


def _wanted(world: TownWorld) -> dict[str, Any]:
    world.protected.add(JELLOPY)
    return _shop(world, "sell", JELLOPY, 1)


def _of_worth(**what: Any) -> Callable[[TownWorld], dict[str, Any]]:
    """Something that a shop would take, but for what it is."""

    def arrange(world: TownWorld) -> dict[str, Any]:
        order = _shop(world, "sell", JELLOPY, 1)
        world.bag = [replace(item, **what) if item.item_id == JELLOPY else item for item in world.bag]
        return order

    return arrange


def _laden(world: TownWorld) -> dict[str, Any]:
    world.ground.append(GroundItem("drop:9", JELLOPY, (160, 186), 1, unit_weight=10))
    world.me = replace(world.me, weight=(world.me.max_weight or 0) - 9)
    return {"key": "drop:9"}


def _full(world: TownWorld) -> dict[str, Any]:
    _storage(world)
    world.storage_max = len(world.stored)
    return _item(world, JELLOPY)


def _worn(world: TownWorld) -> dict[str, Any]:
    _storage(world)
    return _item(world, BOW)


def _broken(world: TownWorld, zeny: int) -> dict[str, Any]:
    world.enter(INDOORS, (65, 54), expected=True)
    world.break_weapon()
    world.me = replace(world.me, zeny=zeny)
    return {"target": next(npc for npc in world.npcs if npc.cell == (63, 54)).key}


def _cut_off(world: TownWorld) -> dict[str, Any]:
    world.break_connection()
    return {"x": 160, "y": 186}


KIND = ActionKind
CASES: list[tuple[ActionKind, str, Callable[[TownWorld], dict[str, Any]]]] = [
    (KIND.MOVE_TO, "Dead", _dead),
    (KIND.MOVE_TO, "Sitting", _sitting),
    (KIND.MOVE_TO, "NoPath", _walled),
    (KIND.MOVE_TO, "NoPath: the server does not walk there", lambda w: _talking(w) | {"x": 150, "y": 30}),
    (KIND.MOVE_TO, "NotReady: not in the game", _cut_off),
    (KIND.RESPAWN, "NotReady: not dead", lambda w: {}),
    (KIND.ATTACK, "TargetLost", lambda w: {"target": "999:1"}),
    (KIND.CAST_UNIT, "TargetLost", lambda w: _double(w, target="999:1")),
    (KIND.CAST_UNIT, "NotLearned", lambda w: _double(w, skill_id=47)),
    (KIND.CAST_UNIT, "NotEnoughSp", _tired),
    (KIND.CAST_UNIT, "Cooldown: 700 ms", _too_soon),
    (KIND.TELEPORT, "NotLearned", lambda w: {"choice": "random"}),
    (KIND.PICK_UP, "TargetLost", lambda w: {"key": "drop:1"}),
    (KIND.PICK_UP, "Overweight", _laden),
    (KIND.USE_ITEM, "StaleFingerprint", lambda w: _item(w, WHITE_POTION) | {"fingerprint": "older"}),
    (KIND.USE_ITEM, "ServerRefused", _wing_on_a_chair),
    (KIND.EQUIP_AMMO, "StaleFingerprint", lambda w: _item(w, ARROW) | {"index": 77}),
    (KIND.NAVIGATE, "NoPath: none that is free", lambda w: {"map": "nowhere", "x": 1, "y": 1, "max_zeny": 0}),
    (KIND.NAVIGATE, "Busy: a dialog is open", _talking),
    (KIND.DIALOG_TALK, "Busy: a dialog is open", _talking),
    (KIND.DIALOG_TALK, "TargetLost", lambda w: {"target": w.npcs[0].key}),
    (KIND.DIALOG_NEXT, "StaleStep", lambda w: _talking(w) | {"step": 99}),
    (KIND.DIALOG_CHOOSE, "StaleStep: no menu", _talking),
    (KIND.DIALOG_CHOOSE, "StaleStep: the option reads differently", _at_the_menu),
    (KIND.SHOP_OPEN, "StaleStep: another shop, or none", lambda w: {"shop_key": "shop:1", "mode": "buy"}),
    (KIND.SHOP_BUY, "StaleStep: the list changed", _changed),
    (KIND.SHOP_BUY, "BudgetExceeded: item 504 costs 1500", _dear),
    (KIND.SHOP_BUY, "BudgetExceeded: 2400", lambda w: _shop(w, "buy", WHITE_POTION, 2, max_total=1_200)),
    (KIND.SHOP_BUY, "NotEnoughZeny", lambda w: _shop(w, "buy", WHITE_POTION, 42)),
    (KIND.SHOP_BUY, "Overweight", lambda w: _shop(w, "buy", WHITE_POTION, 20)),
    (KIND.SHOP_SELL, "StaleFingerprint: only 279 left", lambda w: _shop(w, "sell", JELLOPY, 280)),
    (KIND.SHOP_SELL, "ProtectedItem: a quest needs it", _wanted),
    (KIND.SHOP_SELL, "ProtectedItem: worn", _of_worth(equipped=True)),
    (KIND.SHOP_SELL, "ProtectedItem: refined", _of_worth(refine=4)),
    (KIND.SHOP_SELL, "ProtectedItem: cards or a maker's name", _of_worth(cards=(4_001,))),
    (KIND.SHOP_SELL, "ProtectedItem: a card or a pet's", _of_worth(category="card")),
    (KIND.SHOP_SELL, "ProtectedItem: not identified", _of_worth(identified=False)),
    (KIND.STORAGE_PUT, "NotReady: the storage is closed", lambda w: _item(w, JELLOPY)),
    (KIND.STORAGE_PUT, "BagFull: the storage", _full),
    (KIND.STORAGE_PUT, "ProtectedItem: worn", _worn),
    (KIND.REPAIR, "BudgetExceeded: 5000", lambda w: _broken(w, 50_000) | {"max_total": 4_000}),
    (KIND.REPAIR, "NotEnoughZeny", lambda w: _broken(w, 4_000) | {"max_total": 9_000}),
    (KIND.BANK_WITHDRAW, "NotReady: the balance is not known, look first", lambda w: {"zeny": 1}),
    (KIND.BANK_DEPOSIT, "NotEnoughZeny", lambda w: {"zeny": 50_001}),
    (KIND.CART_PUT, "NotReady: no cart", lambda w: _item(w, JELLOPY)),
]


@pytest.mark.parametrize(("kind", "why", "arrange"), CASES, ids=[f"{kind}-{why}" for kind, why, _ in CASES])
def test_it_is_refused_with(kind: ActionKind, why: str, arrange: Callable[[TownWorld], dict[str, Any]]) -> None:
    world = _world()
    args = arrange(world)
    ticket = world.submit("a", Intent(kind, args, Priority.COMBAT, "", "", world.epochs))
    assert (ticket.state, ticket.reason) == (TicketState.REJECTED, why)
    # And the player reads it in Chinese.
    assert (explain(why) or "").partition("：")[0] != why


def test_nothing_to_get_off_is_no_refusal() -> None:
    world = _world()
    ticket = world.submit("a", Intent(KIND.DISMOUNT, {}, Priority.COMBAT, "", "", world.epochs))
    assert ticket.state is TicketState.NO_OP


def test_what_was_under_way_ends_as_in_the_client() -> None:
    """A walk over the edge of the map, a blow at a monster that is gone, and what a newer order has replaced."""
    world = _world()
    x, y = world.me.cell or (0, 0)

    def order(name: str, kind: ActionKind, **args: Any) -> str:
        world.submit(name, Intent(kind, args, Priority.COMBAT, "", "", world.epochs))
        return name

    def ended(name: str) -> tuple[TicketState, str | None]:
        ticket = world._orders[name].ticket
        return ticket.state, ticket.reason

    walk = order("walk", KIND.MOVE_TO, x=x + 5, y=y)
    blow = order("blow", KIND.ATTACK, target=world.monsters[0].key)
    assert ended(walk) == (TicketState.CANCELLED, "Superseded")
    world.monsters.clear()
    world.advance(100)
    assert ended(blow) == (TicketState.REJECTED, "TargetLost")
    walk = order("on", KIND.MOVE_TO, x=x + 5, y=y)
    world.enter(TOWN, (150, 150), expected=True)
    assert ended(walk) == (TicketState.REJECTED, "MapChanged")
