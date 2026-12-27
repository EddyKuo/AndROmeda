"""Every text of a frame, also of fields that do not exist yet: a name in it does not reach the file."""

from __future__ import annotations

import types
import typing
from collections.abc import Iterator
from dataclasses import fields, is_dataclass, replace
from enum import Enum
from typing import Any

from replay_fakes import OWN, make_profile

from ro_agent.engine.types import (
    CharSlot,
    DialogState,
    Frame,
    HelperState,
    LoginState,
    PartyMember,
    PetState,
    Unit,
    UnitKind,
)
from ro_agent.telemetry.redact import SELF, Redactor

# Identifiers, words out of a fixed list, and names the game gives. A new text field is either redacted or goes here.
NOT_A_PERSONS = {
    "scene", "blocking_window", "unread",
    "self.job_name", "self.sex", "self.map", "self.mounts", "self.key", "self.attack_target", "self.stats",
    "units.key", "units.element", "units.race", "units.size", "units.cast_target",
    "ground_items.key", "ground_items.category", "bag.fingerprint", "bag.category",
    "events.type", "events.key",
    "tickets.operation_id", "tickets.ticket_id",
    "login.stage", "login.pin_action", "login.slots.map",
    "hazards.key", "hazards.owner",
    "party.key", "party.map", "party.unit_key", "party_info.exp", "party_info.items",
    "homunculus.key", "mercenary.key",
    "nav.phase", "nav.map",
    "dialog.npc", "dialog.kind", "item_pick.kind", "make_list.kind",
    "shop.shop_key", "shop.mode",
    "storage.kind", "storage.items.fingerprint", "storage.items.category",
    "cart.fingerprint", "cart.category",
}  # fmt: skip


def filled(kind: Any, text: str) -> Any:
    """A value of this type with ``text`` wherever a text may be."""
    origin, args = typing.get_origin(kind), typing.get_args(kind)
    if origin in (typing.Union, types.UnionType):
        return filled(next(a for a in args if a is not type(None)), text)
    if origin is tuple:
        return (filled(args[0], text),) if args[-1] is Ellipsis else tuple(filled(a, text) for a in args)
    if origin is dict:
        return {filled(args[0], text): filled(args[1], text)}
    if is_dataclass(kind) and isinstance(kind, type):
        hints = typing.get_type_hints(kind)
        return kind(**{f.name: filled(hints[f.name], text) for f in fields(kind)})
    if isinstance(kind, type) and issubclass(kind, Enum):
        return UnitKind.PLAYER if kind is UnitKind else next(iter(kind))
    if kind is str:
        return text
    # Whatever JSON holds: event data and ticket arguments.
    return {bool: True, int: 1}.get(kind, text)


def texts(value: Any, path: str = "") -> Iterator[tuple[str, str]]:
    if isinstance(value, Enum):
        return
    if isinstance(value, str):
        yield path, value
    elif is_dataclass(value):
        for f in fields(value):
            yield from texts(getattr(value, f.name), f"{path}.{f.name}".lstrip("."))
    elif isinstance(value, dict):
        for key, inner in value.items():
            yield from texts(key, path)
            yield from texts(inner, path)
    elif isinstance(value, tuple | list):
        for inner in value:
            yield from texts(inner, path)


def test_every_text_of_a_frame() -> None:
    text = f"{OWN}的東西"
    frame = filled(Frame, text)
    # The keys of event data and arguments are ours, not the game's.
    events = tuple(replace(e, data={"note": text, "leader": OWN}) for e in frame.events)
    tickets = tuple(replace(t, args={"label": text, "leader": OWN}) for t in frame.tickets)
    # Skill names are the game's own, and what is called like a skill is left alone.
    skills = tuple(replace(skill, name="二連矢") for skill in frame.skills)
    frame = replace(frame, events=events, tickets=tickets, skills=skills)
    everywhere = {path for path, value in texts(frame) if OWN in value}
    assert len(everywhere) > 60 and everywhere >= NOT_A_PERSONS
    redactor = Redactor()
    redactor.profile(make_profile())
    left = {path for path, value in texts(redactor.frame(frame)) if OWN in value}
    assert left == NOT_A_PERSONS


def test_names_nobody_told_us_of_before() -> None:
    names = ["分身甲", "分身乙", "路人丙", "隊友丁", "寵物戊", "生命體己", "傭兵庚"]
    frame = Frame(
        0,
        0,
        filled(Frame, "").epochs,
        filled(Frame, "").self,
        units=(Unit("1:1", UnitKind.PLAYER, (1, 1), name=names[2]),),
        login=LoginState("chars", slots=(CharSlot(0, names[0]), CharSlot(1, names[1])), error=f"{names[1]} 已被使用"),
        party=(PartyMember("7", names[3]), PartyMember("8", OWN, is_self=True)),
        pet=PetState(names[4]),
        homunculus=HelperState(name=names[5]),
        mercenary=HelperState(name=names[6]),
        dialog=DialogState(True, "2:1", "看板", 1, "menu", f"{names[3]}，你好。", (f"找{names[2]}",)),
    )
    seen = Redactor().frame(frame)
    assert not [value for _, value in texts(seen) if any(name in value for name in (*names, OWN))]
    assert seen.login is not None and seen.party is not None and seen.dialog is not None
    # Each has an alias of their own, and the same one everywhere.
    assert seen.login.slots[0].name != seen.login.slots[1].name
    assert seen.party[1].name == SELF and seen.party[0].name in seen.dialog.text
    assert seen.dialog.npc_name == "看板"
