"""Every text of a frame, also of fields that do not exist yet: a name in it does not reach the file."""

from __future__ import annotations

import copy
import types
import typing
from collections.abc import Iterator
from dataclasses import fields, is_dataclass, replace
from enum import Enum
from typing import Any

import pytest
from pydantic import BaseModel
from replay_fakes import OWN, make_profile

from ro_agent.config.models import ConfigFile
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.ports import Command, CommandKind
from ro_agent.engine.types import (
    CharSlot,
    Decision,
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
    told = {"label": text, "leader": OWN}
    tickets = tuple(replace(t, args=told, result=told) for t in frame.tickets)
    # Skill names are the game's own, and what is called like a skill is left alone.
    skills = tuple(replace(skill, name="二連矢") for skill in frame.skills)
    frame = replace(frame, events=events, tickets=tickets, skills=skills)
    everywhere = {path for path, value in texts(frame) if OWN in value}
    assert len(everywhere) > 60 and everywhere >= NOT_A_PERSONS
    redactor = Redactor()
    redactor.profile(make_profile())
    left = {path for path, value in texts(redactor.frame(frame)) if OWN in value}
    assert left == NOT_A_PERSONS


def left_in(value: Any) -> set[str]:
    return {path for path, text in texts(value) if OWN in text}


def test_every_text_of_a_decision_and_a_command() -> None:
    text = f"{OWN}的練功"
    redactor = Redactor((OWN,))
    decision = filled(Decision, text)
    intent = replace(decision.intent, args={"label": text, "leader": OWN})
    seen = redactor.decision(replace(decision, intent=intent))
    # A code, a unit, the number of an operation, and what is used up.
    assert left_in(seen) == {"halt", "target_key", "settled", "intent.cost"}
    # The plan by the name that the command for it and the settings have, or a replay would not know it again.
    command = redactor.command(Command(CommandKind.SELECT_PROFILE, f"{text}＠第二段"))
    settings = redactor.profile(replace(make_profile(), name=text))
    assert command.arg == f"{SELF}的練功＠第二段" and seen.profile == settings["name"] == f"{SELF}的練功"


# Of the settings: maps, NPCs, jobs, items, monsters, skills and the like, by the names the game gives them.
NAMES_OF_THE_GAME = {
    "encounter.boss", "encounter.allow_maps", "danger_casts.skills", "danger_casts.defend_skills",
    "summon_rules.monsters", "combat.auto_ammo", "combat.sit_for_skills", "home",
    "break_schedule.start", "break_schedule.end",
    "lock_map.map", "fallback_areas.map", "recovery_items.item", "route.map", "eden_quests.never",
    "growth_plan.skill_targets.skill", "equip_rules.for_skills", "equip_rules.right_hand",
    "equip_rules.left_hand", "goal.kill_counts", "goal.collect_items", "goal.stock",
    "quest_goals.quest", "quest_goals.npc", "quest_goals.options",
    "job_change.to", "job_change.from_job", "job_change.npc", "job_change.options",
    *(f"town_service.{key}" for key in (
        "save_map", "storage_npc", "shop_npc", "more_shops", "goods", "gear_shops", "far_armouries", "repair_npc",
    )),
    *(f"auto_use.{key}" for key in (
        "use", "cast", "never_use", "never_cast", "status", "missing", "friend_missing", "friend_roles", "monsters",
    )),
    *(f"{rules}.{key}" for rules in ("buffs", "status_cure_skills", "party_skills", "combo_skills", "attack_skills")
      for key in (
        "skill", "when_status_active", "when_status_missing", "monsters", "not_monsters", "target_status_missing",
        "target_roles",
    )),
    "recovery_items.when_status_active", "recovery_items.when_status_missing", "combo_skills.after_skill",
    "story_quests.chapters", "story_quests.done", "story_quests.never",
    # What a style is called is the player's own word; the one that it is like, and all in it, are names of the game.
    "styles.like", "styles.maps", "styles.maps.map", "styles.maps.monsters", "styles.maps.avoid", "styles.maps.arrows",
    "styles.points", "styles.points.skills", "styles.gear.item", "styles.gear.cards",
}  # fmt: skip


def words(kind: Any, text: str) -> Any:
    """Settings as they come out of a file, with ``text`` wherever a text of any kind may be."""
    origin, args = typing.get_origin(kind), typing.get_args(kind)
    if origin is typing.Annotated:
        return words(args[0], text)
    if origin in (typing.Union, types.UnionType):
        found = [words(a, text) for a in args if a is not type(None)]
        return next((one for one in found if one is not None and one != []), None)
    if origin in (list, tuple):
        inner = [words(a, text) for a in args if a is not Ellipsis]
        return [one for one in inner if one is not None]
    if origin is dict:
        inner = words(args[1], text)
        return {text if words(args[0], text) else 1: 1 if inner is None else inner}
    if isinstance(kind, type) and issubclass(kind, BaseModel):
        found = {name: words(f.annotation, text) for name, f in kind.model_fields.items()}
        return {name: one for name, one in found.items() if one not in (None, [], {})}
    return text if kind is str else None


@pytest.mark.parametrize("route", ["one of the player's", "maps"])
def test_every_text_of_the_settings(monkeypatch: pytest.MonkeyPatch, route: str) -> None:
    text = f"{OWN}的練功"
    config = words(ConfigFile, text)
    config["route"] = [{"map": text}] if route == "maps" else text
    stage = [1, 99, "弓箭單人練功1", "一段", "prt_fild08"]
    snapshot = {
        "name": f"{text}＠弓箭單人練功1",
        "settings": {"config": config},
        "sources": {},
        "training": {"plan": text, "current": None, "jobs": {}, "stages": {"11": [stage]}},
    }
    profile = make_profile()
    monkeypatch.setattr(LoadedProfile, "to_snapshot", lambda self: copy.deepcopy(snapshot))
    seen = Redactor().profile(profile)
    config = seen["settings"]["config"]
    left = {path.removeprefix("settings.config.") for path in left_in_data(seen)}
    # The character itself does not get into a snapshot at all.
    assert left - {"character.name", "character.fallback_names"} == NAMES_OF_THE_GAME - (
        set() if route == "maps" else {"route.map"}
    )
    # One plan has one name everywhere.
    names = {seen["training"]["plan"], config["goal"]["then"], config["job_change"][0]["then"]}
    assert names == {f"{SELF}的練功"} and seen["name"].startswith(f"{SELF}的練功")


def left_in_data(value: Any, path: str = "") -> set[str]:
    if isinstance(value, dict):
        keys = {path for key in value if isinstance(key, str) and OWN in key}
        return keys.union(
            *(
                left_in_data(one, path if OWN in str(key) or SELF in str(key) else f"{path}.{key}".lstrip("."))
                for key, one in value.items()
            )
        )
    if isinstance(value, list):
        return set().union(*(left_in_data(one, path) for one in value))
    return {path} if isinstance(value, str) and OWN in value else set()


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
