"""What tools/datagen/weapon_power.py makes of a weapon: the ledger of the grounds and the lists of gear go by it."""

from __future__ import annotations

import importlib
import sys
from pathlib import Path
from types import SimpleNamespace
from typing import Any

import pytest

DATAGEN = Path(__file__).parents[4] / "tools" / "datagen"

pytestmark = pytest.mark.skipif(not DATAGEN.is_dir(), reason="ro_agent stands without the rest of the repository")

STATS = {"str": 100, "agi": 50, "vit": 50, "int": 1, "dex": 50, "luk": 1}
SWORD, BOW, BLESSED, SWIFT, ARROW, SKULL = 1, 2, 3, 4, 50, 60


@pytest.fixture
def forge(monkeypatch: pytest.MonkeyPatch) -> Any:
    """The module, and a few weapons of our own in the place of rAthena's."""
    monkeypatch.setattr(sys, "path", [str(DATAGEN), *sys.path])
    # That one reads the files of rAthena, with a library that only the tools have.
    unread = SimpleNamespace(World=object, body=None, is_boss=None)
    monkeypatch.setitem(sys.modules, "rank_hunting_spots", unread)
    module: Any = importlib.import_module("weapon_power")
    armoury = module.Armoury.__new__(module.Armoury)
    kinds = {"RC_All": 1.0, "Ele_All": 1.0, "Size_All": 1.0, "Class_All": 1.0, "RC_Undead": 0.5, "Size_Large": 0.5}
    armoury.foes = [(1, module.Foes(kinds, {"Holy": 1.5, "Neutral": 1.0}))]
    armoury.rows = {
        SWORD: {"SubType": "2hSword", "Attack": 200, "WeaponLevel": 3},
        BOW: {"SubType": "Bow", "Attack": 100, "WeaponLevel": 3},
        BLESSED: {"SubType": "2hSword", "Attack": 200, "Script": "bonus bAtkEle,Ele_Holy;"},
        SWIFT: {"SubType": "2hSword", "Attack": 200, "Script": "bonus2 bAddRace,RC_Undead,20;"},
    }
    armoury.skills = {"A_BLOW": module.Skill(False, False, False, "Weapon", 0.0)}
    armoury.cards = {SKULL: "bonus2 bAddSize,Size_Large,15; bonus bBaseAtk,5;"}
    armoury.pairs, armoury.shots = {BOW: [(ARROW, "bonus bLongAtkRate,50;")]}, {ARROW: 30}
    module.ours = armoury
    return module


def hits(forge: Any, weapon: int, *kinds: str, shot: int = 0) -> float:
    style = forge.Style(kinds or ("2hSword",), {"A_BLOW": 1.0})
    return float(forge.ours.power(weapon, 0, 150, STATS, style, shot))


def test_an_element_helps_only_the_part_of_the_weapon(forge: Any) -> None:
    # Half as much again, but not of what the status points do.
    assert 1.2 < hits(forge, BLESSED) / hits(forge, SWORD) < 1.4


def test_what_counts_against_one_race_counts_for_as_many_as_there_are(forge: Any) -> None:
    assert hits(forge, SWIFT) / hits(forge, SWORD) == pytest.approx(1.1)


def test_a_bow_and_its_arrow_hit_harder_together(forge: Any) -> None:
    style = forge.Style(("Bow",), {"A_BLOW": 1.0})
    assert hits(forge, BOW, "Bow", shot=ARROW) / hits(forge, BOW, "Bow") == pytest.approx(1.5)
    assert forge.ours.best_shot(BOW, 150, STATS, style, 0) == ARROW
    assert forge.ours.best_shot(SWORD, 150, STATS, style, 0) == 0


def test_each_card_in_its_holes_counts(forge: Any) -> None:
    style = forge.Style(("2hSword",), {"A_BLOW": 1.0})
    none, one, two = (forge.ours.power(SWORD, 0, 150, STATS, style, cards=[SKULL] * n) for n in range(3))
    # Half of the monsters are large.
    assert 1.075 < one / none < 1.1
    assert one / none < two / none < 1.2


def test_every_way_to_fight_has_shares_that_make_a_whole(forge: Any) -> None:
    for key, style in forge.STYLES.items():
        assert sum(style.skills.values()) + style.fixed == pytest.approx(1.0), key
