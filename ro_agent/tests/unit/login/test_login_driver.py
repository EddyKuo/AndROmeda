from __future__ import annotations

from dataclasses import replace

import pytest

from ro_agent.behavior.login import LoginCall, LoginDriver, LoginStop
from ro_agent.config.credentials import Credentials
from ro_agent.config.models import Character
from ro_agent.engine.types import CharSlot, LoginState

ALL = frozenset({"act.session.login", "act.char.select", "act.char.create"})
ACCOUNT = Credentials("me", "hunter2", "0012")
HERO = CharSlot(1, "風鷹艾迪", 11, 78)
MAKER = Character(
    name="風鷹艾迪", fallback_names=["風鷹01", "風鷹02"], create_if_missing=True, race="doram", sex="female"
)


class Screen:
    """Shows the driver one screen after the other, a tenth of a second apart."""

    def __init__(self, driver: LoginDriver) -> None:
        self.driver = driver
        self.now = 0

    def show(self, stage: str, after_ms: int = 100, **rest: object) -> LoginCall | LoginStop | None:
        self.now += after_ms
        return self.driver.next(LoginState(stage, **rest), self.now)  # type: ignore[arg-type]


def screen(character: Character | None = None, account: Credentials = ACCOUNT, granted: frozenset[str] = ALL) -> Screen:
    return Screen(LoginDriver(character or Character(name="風鷹艾迪"), account, lambda: granted))


def reason(answer: object) -> str:
    assert isinstance(answer, LoginStop), answer
    return answer.reason


def command(answer: object) -> tuple[str, dict[str, object]]:
    assert isinstance(answer, LoginCall), answer
    return answer.command, answer.params


def test_all_the_way_into_the_map() -> None:
    at = screen()
    assert command(at.show("login")) == ("session.login", {"user": "me", "password": "hunter2"})
    assert at.show("login") is None  # the same screen as before the call
    assert at.show("busy") is None
    assert command(at.show("servers", servers=((0, "ro"),))) == ("session.select_server", {"index": 0})
    assert at.show("busy") is None
    assert command(at.show("pin_pad", pin_action="enter")) == ("session.submit_pin", {"pin": "0012"})
    others = (CharSlot(0, "倉庫"), HERO)
    assert command(at.show("chars", slots=others, max_slots=9)) == ("char.select", {"slot": 1})
    assert at.show("entering", after_ms=30_000) is None


def test_no_secret_in_what_is_shown() -> None:
    call = screen().show("login")
    assert "hunter2" not in repr(call) + repr(ACCOUNT) + str(ACCOUNT)
    assert "0012" not in repr(ACCOUNT)


@pytest.mark.parametrize(
    ("stage", "rest", "error", "said"),
    [
        ("login", {}, "BadCredentials", "密碼被拒絕"),
        ("pin_pad", {"pin_action": "enter"}, "PinRejected", "PIN 被拒絕"),
        ("servers", {"servers": ((0, "ro"),)}, "ServerRefused", "拒絕登入"),
        ("login", {}, "BadCredentials: code 1", "密碼被拒絕"),
        ("login", {}, "ServerRefused: code 4", "帳號被封鎖"),
        ("servers", {"servers": ((0, "ro"),)}, "ServerRefused: code 2", "在別的地方登入"),
        ("login", {}, "ServerRefused: code 15", "被 GM"),
    ],
)
def test_a_refusal_is_the_end(stage: str, rest: dict[str, object], error: str, said: str) -> None:
    at = screen()
    command(at.show(stage, **rest))
    answer = reason(at.show(stage, error=error, **rest))
    assert said in answer and "不會自動重試" in answer
    # Not even when the screen looks inviting again.
    for _ in range(5):
        assert at.show(stage, after_ms=60_000, **rest) is None


PASSING = [
    "Disconnected",
    "Disconnected: no connection",
    "Disconnected: no answer",
    "ServerRefused: no character server",
    "ServerRefused: code 0",
    "ServerRefused: code 1",
    "ServerRefused: code 7",
    "ServerRefused: code 8",
]


@pytest.mark.parametrize("error", PASSING)
def test_a_server_that_is_away_is_asked_again_and_again(error: str) -> None:
    at = screen()
    command(at.show("login"))
    for number, pause in enumerate((15, 30, 60, 120, 300, 300, 300), 1):
        assert at.show("login", error=error) is None
        said = at.driver.resting(at.now)
        assert said is not None and f"{pause} 秒內" in said and f"第 {number} 次" in said
        assert at.show("login", after_ms=pause * 1000 - 100, error=error) is None
        assert at.driver.stopped is None
        # The old error still stands on the screen when the new login goes out.
        assert command(at.show("login", error=error)) == ("session.login", {"user": "me", "password": "hunter2"})
        assert at.driver.resting(at.now) is None
        at.show("busy")


def test_the_server_is_back_and_the_way_goes_on_to_the_map() -> None:
    at = screen()
    chars = {"slots": (HERO,), "max_slots": 9}
    command(at.show("login"))
    assert command(at.show("chars", **chars)) == ("char.select", {"slot": 1})
    assert at.show("login", error="Disconnected: no answer") is None
    command(at.show("login", after_ms=15_000))
    at.show("busy")
    # Everything once more, the character too.
    assert command(at.show("chars", **chars)) == ("char.select", {"slot": 1})


def test_a_refusal_after_a_wait_is_still_the_end() -> None:
    at = screen()
    command(at.show("login"))
    at.show("login", error="Disconnected: no connection")
    command(at.show("login", after_ms=15_000, error="Disconnected: no connection"))
    at.show("busy")
    assert "不會自動重試" in reason(at.show("login", error="BadCredentials: code 1"))
    assert at.show("login", after_ms=900_000) is None


@pytest.mark.parametrize("error", ["Disconnected: no connection", "ServerRefused: code 8"])
def test_not_again_when_the_settings_say_so(error: str) -> None:
    at = Screen(LoginDriver(Character(name="風鷹艾迪"), ACCOUNT, lambda: ALL, lambda: False))
    command(at.show("login"))
    assert "login_again" in reason(at.show("login", error=error))


def test_the_same_screen_again_is_not_tried_at_once() -> None:
    at = screen()
    command(at.show("login"))
    at.show("servers", servers=((0, "ro"),))
    assert at.show("login") is None
    assert "回到同一個畫面" in (at.driver.resting(at.now) or "")
    assert at.show("login", after_ms=14_000) is None
    command(at.show("login", after_ms=1_000))


def test_an_error_that_is_already_there_stops_before_anything_is_sent() -> None:
    assert "先自己登入" in reason(screen().show("login", error="BadCredentials"))
    # But for one that says nothing about the account.
    command(screen().show("login", error="Disconnected"))


def test_no_change_for_a_minute_is_no_end() -> None:
    at = screen()
    command(at.show("login"))
    assert at.show("busy", after_ms=59_000) is None
    assert at.driver.resting(at.now) is None
    assert at.show("busy", after_ms=2_000) is None
    assert "沒有變化" in (at.driver.resting(at.now) or "")
    # A game that is still busy with the old call gets no second one.
    assert at.show("busy", after_ms=20_000) is None
    command(at.show("login"))


def test_the_client_may_know_the_account_itself() -> None:
    assert command(screen(account=Credentials()).show("login")) == ("session.login", {})
    assert "一起" in reason(screen(account=Credentials(user="me")).show("login"))
    assert "沒有提供" in reason(screen(account=Credentials()).show("pin_pad", pin_action="enter"))


@pytest.mark.parametrize(("wanted", "index"), [("二服", 1), ("1", 1), ("一服", 0)])
def test_choosing_among_servers(wanted: str, index: int) -> None:
    servers = ((0, "一服"), (1, "二服"))
    at = screen(account=replace(ACCOUNT, server=wanted))
    assert command(at.show("servers", servers=servers)) == ("session.select_server", {"index": index})
    assert "一服、二服" in reason(screen().show("servers", servers=servers))
    assert "找不到" in reason(screen(account=replace(ACCOUNT, server="三服")).show("servers", servers=servers))


def test_every_step_needs_its_permission() -> None:
    assert "登入與選伺服器" in reason(screen(granted=frozenset()).show("login"))
    allowed = frozenset({"act.session.login"})
    assert "選擇角色" in reason(screen(granted=allowed).show("chars", slots=(HERO,), max_slots=9))
    allowed |= {"act.char.select"}
    assert "建立角色" in reason(screen(MAKER, granted=allowed).show("chars", max_slots=9))


def test_a_missing_character_is_made_only_when_the_settings_say_so() -> None:
    assert "沒有允許自動創角" in reason(screen().show("chars", slots=(CharSlot(0, "倉庫"),), max_slots=9))
    # A character with a fallback name is somebody else's as long as we may not make any.
    keeps = MAKER.model_copy(update={"create_if_missing": False})
    assert "沒有允許自動創角" in reason(screen(keeps).show("chars", slots=(CharSlot(0, "風鷹01"),), max_slots=9))
    assert "沒有寫角色名稱（character）" in reason(screen(Character()).show("chars", slots=(HERO,), max_slots=9))


def test_making_a_character_goes_through_the_names() -> None:
    at = screen(MAKER)
    slots = (CharSlot(0, "倉庫"),)
    chars = {"slots": slots, "max_slots": 3}
    what, params = command(at.show("chars", **chars))
    assert what == "char.create"
    assert params == {"slot": 1, "name": "風鷹艾迪", "race": "doram", "sex": "female", "hairStyle": 1, "hairColor": 0}
    assert command(at.show("chars", error="NameTaken", **chars))[1]["name"] == "風鷹01"
    # Still the answer to the name before: it must not use up another one.
    assert at.show("chars", error="NameTaken", **chars) is None
    assert at.show("busy") is None
    assert command(at.show("chars", error="NameTaken", **chars))[1]["name"] == "風鷹02"
    assert at.show("busy") is None
    made = (*slots, CharSlot(1, "風鷹02"))
    assert command(at.show("chars", slots=made, max_slots=3)) == ("char.select", {"slot": 1})


def test_the_same_error_counts_when_it_stays() -> None:
    at = screen(MAKER)
    command(at.show("chars", max_slots=3))
    command(at.show("chars", max_slots=3, error="NameTaken"))
    assert at.show("chars", max_slots=3, error="NameTaken") is None
    assert command(at.show("chars", after_ms=3_000, max_slots=3, error="NameTaken"))[1]["name"] == "風鷹02"
    assert "都不能用" in reason(at.show("chars", after_ms=3_000, max_slots=3, error="NameTaken"))


@pytest.mark.parametrize("names", [[], ["風鷹01"]])
def test_a_name_is_taken_only_when_the_server_says_so(names: list[str]) -> None:
    """The line broke before an answer came: the name counted as taken, and another one was made or none at all."""
    at = screen(MAKER.model_copy(update={"fallback_names": names}))
    command(at.show("login"))
    assert command(at.show("chars", max_slots=3))[1]["name"] == "風鷹艾迪"
    assert at.show("login", error="Disconnected: no answer") is None
    command(at.show("login", after_ms=15_000))
    at.show("busy")
    assert command(at.show("chars", max_slots=3))[1]["name"] == "風鷹艾迪"


def test_a_name_that_is_taken_stays_so_after_a_break() -> None:
    at = screen(MAKER)
    command(at.show("login"))
    command(at.show("chars", max_slots=3))
    assert command(at.show("chars", max_slots=3, error="NameTaken"))[1]["name"] == "風鷹01"
    assert at.show("login", error="Disconnected: no answer") is None
    command(at.show("login", after_ms=15_000))
    at.show("busy")
    assert command(at.show("chars", max_slots=3))[1]["name"] == "風鷹01"


def test_no_answer_to_a_new_character_uses_up_no_name() -> None:
    at = screen(MAKER)
    command(at.show("chars", max_slots=3))
    assert at.show("busy") is None
    # Back again, without a word and without the character.
    assert at.show("chars", after_ms=61_000, max_slots=3) is None
    assert "沒有變化" in (at.driver.resting(at.now) or "")
    assert command(at.show("chars", after_ms=15_000, max_slots=3))[1]["name"] == "風鷹艾迪"


def test_other_refusals_of_a_character_stop() -> None:
    at = screen(MAKER)
    command(at.show("chars", max_slots=3))
    assert "不允許建立" in reason(at.show("chars", max_slots=3, error="CreateDenied"))


def test_an_earlier_run_made_a_fallback_character() -> None:
    found = screen(MAKER).show("chars", slots=(CharSlot(2, "風鷹01"),), max_slots=3)
    assert command(found) == ("char.select", {"slot": 2})


def test_where_a_character_goes() -> None:
    wanted = MAKER.model_copy(update={"preferred_slot": 2})
    assert command(screen(wanted).show("chars", max_slots=3))[1]["slot"] == 2
    assert command(screen(wanted).show("chars", slots=(CharSlot(2, "a"),), max_slots=3))[1]["slot"] == 0
    full = tuple(CharSlot(i, f"n{i}") for i in range(3))
    assert "滿了" in reason(screen(wanted).show("chars", slots=full, max_slots=3))
    assert "幾個角色格" in reason(screen(wanted).show("chars"))


def test_there_is_no_call_that_deletes() -> None:
    import inspect

    from ro_agent.behavior import login

    source = inspect.getsource(login)
    called = {part.split('"')[1] for part in source.split("self._call(")[1:]}
    assert called == {"session.login", "session.select_server", "session.submit_pin", "char.select", "char.create"}
