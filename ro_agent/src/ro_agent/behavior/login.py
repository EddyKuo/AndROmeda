"""From the login screen into the map (263 §6.1 step 0): log in, choose the server, PIN, choose or make the character.

Decides one call at a time from what the client shows. A password or PIN that was refused is never tried again, for that
can lock the account; nor is anything after a ban, or when the account is played somewhere else. A server that is away,
busy or silent says nothing about the account: with ``again`` it is asked anew after a while, for as long as it takes.
There is no way here to delete a character, on purpose.
"""

from __future__ import annotations

from collections.abc import Callable, Collection
from dataclasses import dataclass, field

from ro_agent.config.credentials import Credentials
from ro_agent.config.models import Character
from ro_agent.engine.types import CharSlot, JsonValue, LoginState
from ro_agent.rules.permissions import named

# The client loads a map in the last step.
PATIENCE_MS = 60_000
# The wait before each new login while the server is away or gives no answer, the last one for all that follow.
AGAIN_MS = (15_000, 30_000, 60_000, 120_000, 300_000)
# How long an error that was there before a call may stay on the screen and still not be the answer to it.
OLD_ERROR_MS = 3_000

LOGIN = "act.session.login"
SELECT = "act.char.select"
CREATE = "act.char.create"
ALL = frozenset({LOGIN, SELECT, CREATE})

_ERRORS = {
    "BadCredentials": "帳號或密碼被拒絕",
    "PinRejected": "PIN 被拒絕",
    "NameTaken": "角色名稱已經有人用了",
    "CreateDenied": "伺服器不允許建立這個角色",
    "ServerRefused": "伺服器拒絕登入",
    "Disconnected": "和伺服器的連線中斷",
}
# What login_steps.cpp adds to them. The numbers: SC_NOTIFY_BAN (1 closed, 2 somebody else, 8 still logged in, 15 by a
# GM) and the login server's own (3 to 6 refused or banned, 7 too many players), as in rathena.
_DETAILS = {
    "no connection": "連不上",
    "no answer": "沒有回應",
    "no character server": "沒有角色伺服器",
    "code 1": "伺服器關閉中",
    "code 2": "帳號在別的地方登入，或已經過期",
    "code 3": "伺服器不接受這個帳號",
    "code 4": "帳號被封鎖",
    "code 5": "遊戲版本不對",
    "code 6": "帳號被停用一段時間",
    "code 7": "伺服器人數已滿",
    "code 8": "上一次登入還沒清除",
    "code 15": "被 GM 中斷連線",
}
# Of ServerRefused: these pass without anybody doing something. 0: the character server does not know the login (any
# more), as after a restart of the server in between.
_PASSING = frozenset({"no character server", "code 0", "code 1", "code 7", "code 8"})


@dataclass(frozen=True, slots=True)
class LoginCall:
    command: str
    # Not in the repr: it can hold the password.
    params: dict[str, JsonValue] = field(repr=False)
    # What to tell the player. Holds no secret.
    label: str


@dataclass(frozen=True, slots=True)
class LoginStop:
    """Nothing more is tried; the player has to go on by hand."""

    reason: str


class LoginDriver:
    def __init__(
        self,
        character: Character,
        credentials: Credentials,
        granted: Callable[[], Collection[str]],
        again: Callable[[], bool] = lambda: True,
    ) -> None:
        self._character = character
        self._credentials = credentials
        # Asked each time: the player can change it while we wait.
        self._granted = granted
        # safety.login_again: whether to go on trying while the server is away.
        self._again = again
        self._names = [name for name in (character.name, *character.fallback_names) if name]
        self._made: set[tuple[str, str]] = set()
        # Names that the server has said no to. One that was only asked for may still be free.
        self._taken: set[str] = set()
        self._asked_name = ""
        # The call that waits for the screen to change: what it is, the screen it was made on, and when.
        self._waiting: tuple[str, LoginState, int] | None = None
        self._old_error: str | None = None
        # When the login begins anew, how often it has, and why. None: no such wait.
        self._rest: tuple[int, str] | None = None
        self.rests = 0
        self.stopped: LoginStop | None = None

    def stop(self, reason: str) -> LoginStop:
        self.stopped = self.stopped or LoginStop(reason)
        return self.stopped

    def refused(self, message: str) -> LoginStop:
        """The client did not take the call."""
        return self.stop(f"登入停止：{message}")

    def resting(self, now_ms: int) -> str | None:
        """While the server is away: why, and when the next login is. For people."""
        if self._rest is None:
            return None
        until, why = self._rest
        # In steps, or the picture in the game would change with every second.
        seconds = max(5, -(-(until - now_ms) // 5_000) * 5)
        return f"{why}，{seconds} 秒內再登入一次（第 {self.rests} 次）"

    def next(self, login: LoginState, now_ms: int) -> LoginCall | LoginStop | None:
        """None: wait."""
        if self.stopped is not None:
            return None
        if self._rest is not None:
            if now_ms < self._rest[0]:
                return None
            # All from the beginning, but for the names that are taken: those stay taken.
            self._made.clear()
            self._rest = self._waiting = None
            self._old_error = login.error
        try:
            call = self._next(login, now_ms)
        except _Stop as stop:
            return self.stop(str(stop))
        except _Later as later:
            self.rests += 1
            self._rest = now_ms + AGAIN_MS[min(self.rests, len(AGAIN_MS)) - 1], str(later)
            self._waiting = None
            return None
        if call is not None:
            self._waiting = call.command, login, now_ms
            self._old_error = login.error
        return call

    def _next(self, login: LoginState, now_ms: int) -> LoginCall | None:
        if self._waiting is not None:
            command, before, since = self._waiting
            late = now_ms - since
            if login.error != self._old_error:
                self._old_error = None
            error = None if login.error is None or (self._old_error and late < OLD_ERROR_MS) else login.error
            if error is None and (login.stage in ("busy", "entering") or _same(login, before)):
                if late > PATIENCE_MS:
                    raise self._later("等了一分鐘畫面都沒有變化")
                return None
            if error is not None:
                self._answer(command, error)
            self._waiting = None
        elif login.stage in ("busy", "entering"):
            return None
        elif login.error is not None and not _passes(login.error):
            raise _Stop(f"登入停止：{_say(login.error)}。請先自己登入一次")
        match login.stage:
            case "login":
                return self._log_in()
            case "servers":
                return self._choose_server(login.servers)
            case "pin_pad":
                return self._enter_pin(login.pin_action)
            case "chars" | "create":
                return self._choose_character(login)
        raise _Stop(f"登入停止：不認得的畫面「{login.stage}」")

    def _answer(self, command: str, error: str) -> None:
        if command == "char.create" and _code(error) == "NameTaken":
            self._taken.add(self._asked_name)
            return
        if _passes(error):
            raise self._later(_say(error))
        raise _Stop(f"登入停止：{_say(error)}。不會自動重試")

    def _later(self, why: str) -> Exception:
        return (
            _Later(why) if self._again() else _Stop(f"登入停止：{why}。設定寫了不自動重新登入（login_again），不會再試")
        )

    def _call(self, command: str, permission: str, params: dict[str, JsonValue], label: str, once: str) -> LoginCall:
        if permission not in self._granted():
            # The game's plugin window only opens in the map: the player has to get there by hand first.
            raise _Stop(
                f"登入停止：遊戲沒有允許「{named([permission])}」，這次請自己來；"
                "把它從「設定.yaml」的不准清單（deny）刪掉，下次就會自動做"
            )
        if (command, once) in self._made:
            raise self._later(f"「{label}」之後又回到同一個畫面")
        self._made.add((command, once))
        return LoginCall(command, params, label)

    def _log_in(self) -> LoginCall:
        user, password = self._credentials.user, self._credentials.password
        if (user is None) != (password is None):
            raise _Stop("登入停止：帳號和密碼要一起提供")
        # Without them the client uses the account the player has given to it.
        params: dict[str, JsonValue] = {} if user is None else {"user": user, "password": password}
        return self._call("session.login", LOGIN, params, "登入", "")

    def _choose_server(self, servers: tuple[tuple[int, str], ...]) -> LoginCall:
        wanted = self._credentials.server
        found = [index for index, name in servers if wanted in (None, name, str(index))]
        if len(found) != 1:
            names = "、".join(name for _, name in servers) or "（清單是空的）"
            what = "有好幾個伺服器，請指定要用哪一個" if wanted is None else f"找不到伺服器「{wanted}」"
            raise _Stop(f"登入停止：{what}（{names}）")
        return self._call("session.select_server", LOGIN, {"index": found[0]}, "選擇伺服器", "")

    def _enter_pin(self, action: str | None) -> LoginCall:
        pin = self._credentials.pin
        if pin is None:
            raise _Stop("登入停止：伺服器要求 PIN，但沒有提供")
        label = "設定新的 PIN" if action == "create" else "輸入 PIN"
        return self._call("session.submit_pin", LOGIN, {"pin": pin}, label, action or "enter")

    def _choose_character(self, login: LoginState) -> LoginCall:
        if not self._names:
            raise _Stop("登入停止：設定裡沒有寫角色名稱（character），不知道要用哪個角色")
        creates = self._character.create_if_missing
        by_name = {slot.name: slot for slot in login.slots}
        # A fallback name can only be ours when we were allowed to make it, now or in an earlier run.
        for name in self._names if creates else self._names[:1]:
            if name in by_name:
                slot = by_name[name].slot
                return self._call("char.select", SELECT, {"slot": slot}, f"選擇角色「{name}」", "")
        if not creates:
            raise _Stop(f"登入停止：這個帳號沒有角色「{self._names[0]}」，設定也沒有允許自動創角")
        left = [name for name in self._names if name not in self._taken]
        if not left:
            raise _Stop(f"登入停止：{'、'.join(self._names)} 都不能用，請換角色名稱")
        return self._create(left[0], _free_slot(login.slots, login.max_slots, self._character.preferred_slot))

    def _create(self, name: str, slot: int) -> LoginCall:
        wanted = self._character
        params: dict[str, JsonValue] = {
            "slot": slot,
            "name": name,
            "race": wanted.race,
            "sex": wanted.sex,
            "hairStyle": wanted.hair_style,
            "hairColor": wanted.hair_color,
        }
        self._asked_name = name
        return self._call("char.create", CREATE, params, f"建立角色「{name}」", name)


class _Stop(Exception):
    pass


class _Later(Exception):
    """The way in is shut for now, and not because of us."""


def _passes(error: str) -> bool:
    code, _, detail = error.partition(":")
    return code.strip() == "Disconnected" or (code.strip() == "ServerRefused" and detail.strip() in _PASSING)


def _same(now: LoginState, before: LoginState) -> bool:
    return (now.stage, now.pin_action, now.slots) == (before.stage, before.pin_action, before.slots)


def _code(error: str) -> str:
    return error.partition(":")[0].strip()


def _say(error: str) -> str:
    code, _, detail = error.partition(":")
    detail = _DETAILS.get(detail.strip(), detail.strip())
    text = _ERRORS.get(code.strip(), code.strip())
    return f"{text}（{detail}）" if detail else text


def _free_slot(slots: tuple[CharSlot, ...], limit: int | None, preferred: int) -> int:
    if limit is None:
        raise _Stop("登入停止：不知道這個帳號有幾個角色格，不自動創角")
    taken = {slot.slot for slot in slots}
    free = [slot for slot in range(limit) if slot not in taken]
    if not free:
        raise _Stop("登入停止：角色格已經滿了，請自己整理")
    return preferred if preferred in free else free[0]
