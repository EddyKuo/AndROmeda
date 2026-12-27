"""Every code the game can send has words for the player."""

from __future__ import annotations

import re
from dataclasses import replace
from pathlib import Path

import pytest
from engine_fakes import WHITE, Plans, item, me, profile, skipped, ticket

from ro_agent.engine.reasons import CODES, explain
from ro_agent.engine.types import ActionKind, TicketState

SOURCES = Path(__file__).parents[4] / "ro_client/src"
CODE = re.compile(r'"([A-Z][a-z]+(?:[A-Z][a-z]+)*)(?:: ?[^"]*)?"')

# What looks like a code in those files but is something else. A new one belongs here or, with words, in CODES.
EVENTS = """
    Resumed AccessChanged BagChanged CastEnded CastStarted ControlChanged DamageObserved Death DialogClosed DialogOpened
    ExpGained HotkeyTriggered ItemUsed LevelUp LocalCommand ManualTakeover ModeChanged Reconnected SkillFailed
    SkillUsed StatusChanged UiControlTriggered UnitLost UnitSeen ZenyChanged
"""
STATES = """
    Approaching Confirmed Dispatched Queued Rejected Sent TimedOut Unknown
    Active Disabled Faulted Handshaking Paused Quiescing Spawning Stopped Waiting
"""
# The login screens (their own words are in the client), a menu entry, headings, a comment and an old state.
OTHERS = "BadCredentials CreateDenied NameTaken PinRejected PluginEmergencyStop Random Storage No Yes Code Invalid"
NOT_CODES = frozenset(f"{EVENTS} {STATES} {OTHERS}".split())


def host_codes() -> set[str]:
    found: set[str] = set()
    for folder in ("game_api", "plugins"):
        for path in (SOURCES / folder).glob("*.[ch]pp"):
            for line in path.read_text(encoding="utf-8").splitlines():
                found.update(CODE.findall(line))
    return found


def test_every_code_of_the_game_has_words() -> None:
    if not SOURCES.is_dir():
        pytest.skip("only this folder is here")
    codes = host_codes()
    assert {"NoPath", "ManualInput", "WrongWeapon", "StaleEpoch"} <= codes
    missing = codes - CODES.keys() - NOT_CODES
    assert not missing, f"no words in reasons.CODES for {sorted(missing)}"
    assert all(re.search(r"[\u4e00-\u9fff]", text) for text in CODES.values())


def test_why_something_waits_is_told_in_words() -> None:
    settings = profile({"recovery_items": [{"item": "白色藥水", "hp_below": "50%"}]})
    refused = replace(ticket(ActionKind.USE_ITEM, TicketState.REJECTED, item_id=WHITE, index=1), reason="ServerRefused")
    seen = Plans(settings).see(own=me(hp=300), bag=(item(WHITE),), tickets=(refused,))
    assert f"剛被拒絕（{explain('ServerRefused')}）" in skipped(seen, "白色藥水")


def test_the_codes_the_player_met() -> None:
    assert explain("BagFull: the cart") == "放不下了：the cart"
    assert explain("ManualInput") == "玩家正在操作"
    # The emergency stop while the agent logs in: the step's own code is inside.
    nested = explain("InvalidParams: ManualInput: the player is using the login screens")
    assert nested == "玩家正在操作：你碰了登入畫面，或按了緊急停止"
    assert explain("InvalidParams: pin must be 4 digits") == "參數不正確：pin must be 4 digits"
    assert explain("Timeout: the server did not cast it").endswith("：伺服器沒有放出來")
    assert explain("ServerRefused: no ammunition") == "伺服器拒絕：沒有裝備這招要用的彈藥"
