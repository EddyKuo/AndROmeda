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
    assert {need.name for need in asked if need.optional} == set(denied._WITHOUT)
    for need in asked:
        if need.name not in REQUIRED:
            found = report(tmp_path, f"deny: [{need.name}]\n{FULL}", "甲")
            left = {one.name for one in needs.permissions_for(found.profile)} if found.profile else {need.name}
            assert found.ok is need.optional and (need.name in left) is not need.optional, need.name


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
