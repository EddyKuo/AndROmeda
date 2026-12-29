"""Mild Wind: the level goes by the element of the target (behavior.mild_wind)."""

from __future__ import annotations

from pathlib import Path
from typing import Any

import pytest
from engine_fakes import NAMES, Plans, me, monster, profile, skill
from fight_fakes import args, kind
from ruamel.yaml import YAML

from ro_agent.behavior.mild_wind import _HITS, WIND, WINDS
from ro_agent.engine.types import ActionKind, SkillTarget

ATTR_FIX = Path(__file__).parents[4] / "upstream/rathena/db/re/attr_fix.yml"
WORDS = {
    **{"無": "Neutral", "水": "Water", "地": "Earth", "火": "Fire", "風": "Wind", "毒": "Poison"},
    **{"聖": "Holy", "暗": "Dark", "念": "Ghost", "不死": "Undead"},
}


@pytest.fixture(autouse=True)
def _names(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setitem(NAMES, ("skill", "溫暖的風"), WIND)


def _see(element: str | None, learned: int = 7, rule: dict[str, Any] | None = None, **own: Any) -> dict[str, Any]:
    plans = Plans(profile({"buffs": [rule or {"skill": "溫暖的風", "use_learned_max": True, "sp_above": "30%"}]}))
    known = skill(WIND, SkillTarget.SELF, level=learned, sp_cost=50 if learned > 4 else 20)
    out = plans.see(own=me(**own), units=(monster(cell=(101, 100), element=element),), skills=(known,), now_ms=0)
    return args(out) if kind(out) is ActionKind.CAST_UNIT else {}


@pytest.mark.parametrize(
    ("element", "level"), [("地", 4), ("風", 1), ("水", 2), ("火", 3), ("聖", 6), ("暗", 7), ("念", 5)]
)
def test_the_level_goes_by_the_target(element: str, level: int) -> None:
    assert _see(element) == {"skill_id": WIND, "level": level, "target": "self"}


def test_of_two_as_good_the_cheaper_one() -> None:
    assert _see("不死")["level"] == 4
    assert _see("不死", learned=3) == {}


def test_nothing_where_it_does_nothing() -> None:
    assert _see("無") == {} and _see(None) == {}
    assert _see("暗", learned=4) == {}
    assert _see("地", sp=20, max_sp=100) == {}


def test_what_is_on_stays_as_long_as_it_will_do() -> None:
    fire, earth = WINDS[4][1], WINDS[1][1]
    assert (
        _see("地", statuses=(fire,)) == {}
        and _see("不死", statuses=(fire,)) == {}
        and _see("無", statuses=(fire,)) == {}
    )
    assert _see("地", statuses=(earth,))["level"] == 4
    # Holy on what is holy does nothing at all: even the lowest one is better.
    assert _see("聖", learned=7, statuses=(WINDS[7][1],))["level"] == 6


def test_a_level_in_the_settings_is_taken_as_it_is() -> None:
    own = {"skill": "溫暖的風", "level": 7, "when_status_missing": [WINDS[7][1]]}
    assert _see("地", rule=own)["level"] == 7


@pytest.mark.skipif(not ATTR_FIX.is_file(), reason="no rathena here")
def test_the_table_is_that_of_the_server() -> None:
    row = next(r for r in YAML(typ="safe").load(ATTR_FIX.read_text(encoding="utf-8"))["Body"] if r["Level"] == 2)
    for foe, hits in _HITS.items():
        for ours in ("無", *(element for element, _ in WINDS.values())):
            assert hits.get(ours, 100) == row.get(WORDS[ours], {}).get(WORDS[foe], 100), (ours, foe)
