from __future__ import annotations

import json

import pytest
from pydantic import TypeAdapter, ValidationError

from ro_agent.config.models import ConfigFile, Settings
from ro_agent.config.profile import LoadedProfile, NameTable, Resolved
from ro_agent.config.values import Amount
from ro_agent.engine.types import Epochs, Frame, SelfState, SourceRef, Unit, UnitKind


def test_amount_is_exact_and_unknown_stays_unknown() -> None:
    assert Amount.parse("45%").below(420, 1000) is True
    assert Amount.parse("45%").below(450, 1000) is False
    assert Amount.parse("20%").reserve(1000) == 200
    assert Amount.parse("20%").reserve(999) == 200  # rounded up
    assert Amount.parse("45%").below(420, None) is None
    assert Amount.parse("45%").below(0, 0) is None
    assert Amount.parse(800).above(None, 1000) is None


@pytest.mark.parametrize("bad", ["101%", "-1%", "5 %", "05%", -1, True, 1.5, None, "12"])
def test_amount_refuses(bad: object) -> None:
    with pytest.raises(ValueError):
        Amount.parse(bad)


def test_models_do_not_convert_quietly() -> None:
    for bad in (
        {"goal": {"max_minutes": "60"}},
        {"loot": {"min_free_slots": True}},
        {"town_service": {"return_weight_pct": "65%"}},
        {"sit_auto": {"enabled": 1}},
        {"nonsense": 1},
        {"recovery_items": None},
    ):
        with pytest.raises(ValidationError):
            ConfigFile.model_validate(bad)


def test_frame_survives_json() -> None:
    frame = Frame(
        index=3,
        now_ms=100,
        epochs=Epochs(session=1),
        self=SelfState(hp=1, statuses=(3, 10), cell=(1, 2)),
        units=(Unit("50:79", UnitKind.MONSTER, (8, 4), class_id=1002),),
    )
    adapter = TypeAdapter(Frame)
    assert adapter.validate_json(adapter.dump_json(frame)) == frame


def test_profile_snapshot_round_trip_leaves_the_character_out() -> None:
    settings = Settings.model_validate(
        {
            "config": {
                "character": {"name": "某人"},
                "recovery_items": [{"item": "白色藥水", "hp_below": "45%"}],
                "goal": {"kill_counts": {1002: 5}},
            }
        }
    )
    profile = LoadedProfile(
        "p",
        settings,
        NameTable({("item", "白色藥水"): Resolved("resolved", 504, "白色藥水")}, "v"),
        {"config.recovery_items.0": SourceRef("control/config.yaml", 23, 5)},
    )
    text = json.dumps(profile.to_snapshot(), ensure_ascii=False)
    assert "某人" not in text
    again = LoadedProfile.from_snapshot(json.loads(text))
    assert again.digest() == profile.digest()
    assert again.settings.config.goal.kill_counts == {1002: 5}
    assert str(again.where("config", "recovery_items", 0, "hp_below")) == "control/config.yaml:23"
