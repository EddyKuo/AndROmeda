"""What a plan needs the player's leave for."""

from __future__ import annotations

import json
from itertools import groupby
from pathlib import Path

import pytest
from settings_folders import PRESETS

from ro_agent import home
from ro_agent.config import book, book_edit, denied, needs
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.validate import ValidationReport, validate_profile
from ro_agent.rules.permissions import LABELS, REQUIRED

ALL = set(
    "read.self read.world read.bag read.skills query.catalog query.path control.acquire act.move act.attack act.skill "
    "act.item act.pickup act.equip act.navigate act.dialog act.companion act.allocate.stat act.allocate.skill".split()
)
TOWN = set("act.shop.buy act.shop.sell act.shop.repair act.refine act.storage.deposit act.storage.withdraw".split())
# What the player is asked for who takes a plan as it is shipped. A line changes only with what the plan does.
ASKED = {
    "新手練功": ALL,
    "瞬移找怪": ALL,
    "自動組隊": ALL | TOWN | {"read.party", "act.party"},
    "組隊補助": ALL | TOWN | {"read.party"},
    "組隊補師": (ALL | TOWN | {"read.party"}) - {"act.pickup"},
    "組隊輸出": ALL | TOWN | {"read.party"},
}


def report(folder: Path, text: str, name: str) -> ValidationReport:
    file = folder / book.NAME
    file.write_text(text, encoding="utf-8")
    return validate_profile(FileProfileLoader(PRESETS, None, JsonCatalog.demo(), None, file), name)


@pytest.mark.parametrize("name", sorted(path.stem for path in (PRESETS / "profiles").glob("*.yaml")))
def test_what_the_shipped_plans_ask_for(tmp_path: Path, name: str) -> None:
    body = home.templates(PRESETS)[f"{name}.yaml"].replace('leader_name: ""', 'leader_name: "小隊長"')
    found = report(tmp_path, book_edit.add_plan(home.default_settings(), name, body), name)
    assert found.ok, found.problems
    assert {need.name for need in found.permissions} == ASKED.get(name, ALL | TOWN)


# Nearly all that there is.
FULL = """\
plans:
  甲:
    mode: active
    route: 自動
    build: 自動
    character: { name: 小艾, create_if_missing: true }
    companions: { pet: { auto_feed: true } }
    party: { name: 我們, leader: 小艾, members: [小貝] }
"""


def test_a_plan_can_be_denied_what_is_optional_and_nothing_else(tmp_path: Path) -> None:
    asked = report(tmp_path, FULL, "甲").permissions
    # Shopping can be left out only where nobody goes to town for supplies.
    assert {need.name for need in asked if need.optional} == set(denied._WITHOUT) - {"act.shop.buy"}
    for need in asked:
        if need.name not in REQUIRED:
            found = report(tmp_path, f"deny: [{need.name}]\n{FULL}", "甲")
            left = {one.name for one in needs.permissions_for(found.profile)} if found.profile else {need.name}
            assert found.ok is need.optional and (need.name in left) is not need.optional, need.name


# Nothing else in it that puts things on or into the storage.
JOB = """\
plans:
  甲:
    mode: active
    job_change: [{{ to: {to} }}]
    town_service: {{ enabled: true, storage_npc: prontera 151 29, auto_storage: false, auto_repair: false }}
    combat: {{ auto_ammo: [] }}
    equip_rules: []
    items: {{ gear: {{ enabled: false }}, refine: {{ enabled: false }}, cards: {{ enabled: false }} }}
"""
PUT_BY = {"act.storage.deposit", "act.storage.withdraw", "act.equip"}


@pytest.mark.parametrize("to", ["轉生", "盧恩龍爵", "遊俠"])
def test_who_must_own_nothing_for_a_job_asks_to_put_it_away(tmp_path: Path, to: str) -> None:
    """It was asked for only once the character stood before the rebirth, and the game refused it."""
    found = report(tmp_path, JOB.format(to=to), "甲")
    assert found.ok, found.problems
    needed = {need.name for need in found.permissions if not need.optional}
    assert needed >= PUT_BY, PUT_BY - needed


@pytest.mark.parametrize("to", ["盧恩龍爵", "轉生"])
def test_and_who_is_denied_that_hears_it_before_the_start(tmp_path: Path, to: str) -> None:
    found = report(tmp_path, "deny: [存入倉庫]\n" + JOB.format(to=to), "甲")
    assert not found.ok
    assert "deny 有「存入倉庫」" in str(found.problems[0]) and "存進倉庫" in str(found.problems[0])


def test_who_switched_the_storage_off_hears_that_too(tmp_path: Path) -> None:
    """It stops there and lets the player do it. ``auto_storage: false`` as it is built in says only that no trip goes
    to the storage: who never wrote it is reborn as before."""
    said = "轉生的任務要空手才能說話，但設定關掉了自動存領倉（auto_storage）"
    text = JOB.format(to="轉生")
    mine, built_in = report(tmp_path, text, "甲"), report(tmp_path, text.replace("auto_storage: false, ", ""), "甲")
    assert mine.ok and built_in.ok
    assert any(said in str(told) for told in mine.warnings)
    assert not any("要空手才能說話" in str(told) for told in built_in.warnings)
    assert built_in.profile is not None and not built_in.profile.settings.config.town_service.auto_storage


@pytest.mark.parametrize(
    ("more", "asks"),
    [
        ("route: 自動", True),
        ("route: 自動, items: { gear: { goals: false } }", False),
        ("lock_map: { map: prt_fild08 }", False),
    ],
)
def test_gear_that_is_exchanged_for_asks_for_the_shop(tmp_path: Path, more: str, asks: bool) -> None:
    """Also of who never goes to town to buy: the order at that counter is one of shopping (barter_buy). Not where the
    player has named the map, for that one is not left for a piece."""
    text = f"plans:\n  甲: {{ mode: active, town_service: {{ enabled: false }}, {more} }}\n"
    found = report(tmp_path, text, "甲")
    assert found.ok, found.problems
    why = {need.name: need.reason for need in found.permissions}.get("act.shop.buy", "")
    assert ("裝備清單" in why) is asks, why
    # And the plan does without it.
    denies = report(tmp_path, f"deny: [向 NPC 買東西]\n{text}", "甲")
    assert denies.ok and "act.shop.buy" not in {need.name for need in denies.permissions}, denies.problems
    assert any("不照清單準備裝備" in str(told) for told in denies.warnings) is asks
    # Nor does it go for the medals that are given for it (「王宮宴會」 alone costs 50,000 Zeny).
    assert denies.profile is not None and not denies.profile.gear_goals.careers and not denies.profile.eden_quests


def test_the_table() -> None:
    names = [name for name, _ in groupby(needs._ROWS, lambda row: row.name)]
    assert len(names) == len(set(names)) and set(names) <= set(LABELS)
    # What is not in it is asked for by no plan: it belongs to the window, the login and the menu.
    others = {"ui.panel", "ui.map_overlay", "command.local", "input.binding", "store.own"}
    assert set(LABELS) - set(names) == others | {"act.session.login", "act.char.select"}
    manifest = json.loads((PRESETS.parent / "packaging" / "plugin.json").read_text(encoding="utf-8"))
    asked = {*manifest["permissions"], *manifest["optional_permissions"]}
    assert set(names) <= {*asked, *manifest["newer_permissions"]}
    # A client from before 2026-12-29 refuses a plugin whose optional permissions it does not know.
    assert manifest["newer_permissions"] == ["act.refine"] and not asked & {*manifest["newer_permissions"]}
