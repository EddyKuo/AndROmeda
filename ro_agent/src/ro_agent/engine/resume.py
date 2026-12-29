"""How a run goes on after it has stopped: what it waits for until then, and what ends the wait.

The controller tells what has happened and is told when to start. All that is kept for it is here, but nothing is
started, asked for or given back here: whether we may have the control of the game is the controller's to settle.
"""

from __future__ import annotations

from typing import Final

from ro_agent.config.models import Safety
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.comeback import BY_HAND, Comeback, ended_by_player
from ro_agent.engine.command_bus import closes_gate
from ro_agent.engine.leader import LEADER_LOST, Leaderless
from ro_agent.engine.ports import REFUSED_BY_PLAYER, Command, CommandKind
from ro_agent.engine.state_store import CONTROL_EXPIRED, touched, who_ended_it, who_took_control
from ro_agent.engine.status import Status
from ro_agent.engine.types import Frame, RunState

# Control that ran out is asked for again at once this often within the window; then only after a wait.
ASK_AGAIN_LIMIT, ASK_AGAIN_WINDOW_MS, ASK_AGAIN_WAIT_MS = 5, 600_000, 5_000
# The reason for lost control comes this soon after it, or not at all.
UNTOLD_MS = 3_000
# With safety.keep_going: after an error of our own it goes on this long after, so many times within the span. With
# more of them it waits longer each time, but never for good.
MEND_MS, MEND_LIMIT, MEND_SPAN_MS, MEND_LATER_MS = 10_000, 3, 3_600_000, 300_000
MENDED = "內部錯誤後重新開始"
NOT_BY_ITSELF: Final = "不會自動繼續，請按開始"

# What the player means when they do not want us to go on by ourselves.
_ENDS_THE_WAIT = frozenset({CommandKind.PAUSE, CommandKind.STOP, CommandKind.QUIT, CommandKind.SELECT_SCENARIO})
_SETTINGS = (CommandKind.RELOAD, CommandKind.SELECT_PROFILE)
_WAITING = (RunState.PAUSED, RunState.READY)


class Resume:
    """``replays``: a recording has the starts that came of it among its commands, so nothing goes on by itself."""

    def __init__(self, status: Status, replays: bool) -> None:
        self._status, self._replays = status, replays
        # A command that needs the control of the game and waits for it. It counts, and is recorded, once granted.
        self.asking: Command | None = None
        # When the control ran out with nobody taking it, and we asked for it again by ourselves.
        self._asked_again: list[int] = []
        # Control went at this time and nobody has said why.
        self._untold_at: int | None = None
        # When to ask for it again after it ran out too often.
        self._ask_at: int | None = None
        # Paused because the party leader is gone; the player has not touched anything since.
        self._leaderless: Leaderless | None = None
        # Paused by itself, and to go on by itself (safety.keep_going).
        self._comeback: Comeback | None = None
        # Errors of our own after which it went on by itself.
        self._mended: list[int] = []

    @property
    def waits(self) -> bool:
        """It goes on by itself, unless somebody ends that."""
        starts = self.asking is not None and self.asking.kind is CommandKind.START
        return starts or self._comeback is not None or self._ask_at is not None or self._leaderless is not None

    @property
    def mends(self) -> bool:
        """It is worth while to go on asking for frames after an error."""
        return self._comeback is not None

    # --- what has happened ---------------------------------------------------------------------

    def forget(self) -> None:
        """It runs, or has stopped for another reason: what was waited for before no longer counts."""
        self._untold_at = self._ask_at = self._leaderless = self._comeback = None

    def stopped(self, code: str, frame: Frame | None, profile: LoadedProfile, untold: bool = False) -> None:
        """``untold``: the control is gone, and the game may still tell why."""
        self._mean_to_come_back(code, frame, profile.settings.config.safety)
        if frame is None:
            return
        if code == LEADER_LOST:
            self._leaderless = Leaderless.since(frame, profile)
        elif untold:
            self._untold_at = frame.now_ms

    def broke(self, now_ms: int, frame: Frame | None, safety: Safety) -> None:
        """An error of our own."""
        self._mended = [at for at in self._mended if now_ms - at < MEND_SPAN_MS]
        if not safety.keep_going or self._replays:
            self._comeback = None
            return
        often = len(self._mended) >= MEND_LIMIT
        if not often:
            self._mended.append(now_ms)
        name = None if frame is None else frame.self.name
        self._comeback = Comeback(
            "fault", None, MEND_LATER_MS if often else MEND_MS, safety.resume_after_sec * 1000, name
        )

    def heard(self, command: Command) -> None:
        """Whatever the player wants now counts more than why control was lost."""
        if self._leaderless is not None and closes_gate(command):
            self._status.say("狀態", "不再等隊長回來")
        if command.kind not in _SETTINGS:
            # Other settings are no word about going on: with them alone it would stand there for good.
            self._untold_at = self._ask_at = self._leaderless = None
        if self._comeback is None:
            return
        if command.kind in _ENDS_THE_WAIT:
            # Not so a start: when it cannot be done now, what made us pause passes all the same.
            self._stay()
            if self._status.state in _WAITING:
                self._status.because("使用者暫停")
                self._status.say("狀態", NOT_BY_ITSELF)
        elif command.kind is CommandKind.START and self._status.state is RunState.FAULTED:
            self._status.become(RunState.PAUSED, MENDED)

    def refused(self, command: Command, why: str, frame: Frame | None, safety: Safety) -> None:
        """The game does not give us the control for this command."""
        if self._comeback is None:
            if why != REFUSED_BY_PLAYER:
                self._try_later(command, frame, safety)
        elif why == REFUSED_BY_PLAYER:
            self._stay()
        else:
            self._comeback.refused()

    def tried(self) -> None:
        """We have done what we could to go on. Where that was not enough, the next try comes later."""
        if self.asking is None and self._comeback is not None:
            self._comeback.refused()

    def ask_again(self, again: Command, now_ms: int) -> None:
        """The player's yes still counts, nobody touched the game: go on, after a while if it happens again and again.

        A replay gets the command that this ends in, as one that anybody gave.
        """
        self._comeback = None
        self._asked_again = [at for at in self._asked_again if now_ms - at < ASK_AGAIN_WINDOW_MS]
        often = len(self._asked_again) >= ASK_AGAIN_LIMIT
        self._asked_again.append(now_ms)
        if often:
            # Never for good: a character that is left standing in a field dies there.
            self._ask_at = now_ms + ASK_AGAIN_WAIT_MS
            wait = ASK_AGAIN_WAIT_MS // 1000
            self._status.say("狀態", f"控制權一直逾時，{wait} 秒後再繼續：電腦可能太忙，關掉一些程式會比較順")
            return
        self.asking = again
        self._status.say("狀態", "電腦剛才太忙，重新取得控制權後自動繼續")

    # --- a frame in which nothing runs, in this order ------------------------------------------

    def ended(self, frame: Frame) -> bool:
        """Pressed while we were about to go on by ourselves: that is over, and the control goes back."""
        asking = self.asking is not None and self.asking.origin == "system"
        about_to = self._status.state in _WAITING and (asking or self._ask_at is not None)
        if not about_to or not ended_by_player(frame):
            return False
        self.asking = self._ask_at = None
        self._stay()
        return True

    def ran_out(self, frame: Frame, safety: Safety) -> bool:
        """What took our control may be told only after we have stopped. True: nobody did, it has run out."""
        if self._untold_at is None:
            return False
        if self._status.state is not RunState.PAUSED or frame.now_ms - self._untold_at > UNTOLD_MS:
            self._untold_at = None
            return False
        if (taken := who_took_control(frame)) is None:
            return False
        self._untold_at = None
        self._status.become(RunState.PAUSED, taken.reason)
        if taken.code == CONTROL_EXPIRED:
            # What we wait for stays until it can be asked for again: the line may be cut just now.
            return True
        if self._comeback is not None:
            self._comeback = Comeback.after(taken.code, frame, safety.resume_after_sec)
        return False

    def leader_is_back(self, frame: Frame, profile: LoadedProfile, may_start: bool) -> bool:
        """Go on as if the player had pressed start, unless the player did anything meanwhile."""
        if self._leaderless is None or self._replays:
            return False
        if self._status.state is not RunState.PAUSED or touched(frame):
            self._leaderless = None
            if self._status.state is RunState.PAUSED:
                self._mean_to_come_back(BY_HAND, frame, profile.settings.config.safety)
                if self._comeback is None:
                    self._status.say("狀態", "你動過角色了，隊長回來也不會自動繼續，請按開始")
            return False
        if not self._leaderless.back(frame, profile) or not may_start:
            return False
        self._leaderless = None
        self._status.say("狀態", "隊長回來了，自動繼續")
        return True

    def leave_it_to_the_player(self, frame: Frame, safety: Safety) -> None:
        """Somebody steers while we wait to ask for the control: they keep it for as long as after any other hand."""
        if self._ask_at is None or not touched(frame):
            return
        self._ask_at = None
        self._mean_to_come_back(BY_HAND, frame, safety)
        if self._comeback is None:
            self._status.say("狀態", f"你動過角色了，{NOT_BY_ITSELF}")

    def has_passed(self, frame: Frame, may_be_dead: bool) -> bool:
        """What made us pause is over: go on as if the player had pressed start."""
        back = self._comeback
        if back is None or self.asking is not None or self._status.state in (RunState.DISABLED, RunState.RUNNING):
            return False
        go = back.see(frame, may_be_dead)
        if go is None:
            self._stay()
            if (ended := who_ended_it(frame)) is not None:
                self._status.become(RunState.PAUSED, ended.reason)
            self._status.say("狀態", NOT_BY_ITSELF)
            return False
        if not go:
            seconds = back.seconds(frame.now_ms)
            # In steps, or the picture in the game would change with every second.
            self._status.promise(None if seconds is None else f"{-(-seconds // 5) * 5} 秒內沒有狀況就自動繼續")
            return False
        self._status.say("狀態", "自動繼續")
        if self._status.state is RunState.FAULTED:
            self._status.become(RunState.PAUSED, MENDED)
        return True

    def is_due(self, now_ms: int) -> bool:
        """Control that ran out too often may be asked for again."""
        if self._ask_at is None or now_ms < self._ask_at:
            return False
        self._ask_at = None
        return True

    # --- what follows from it ------------------------------------------------------------------

    def _mean_to_come_back(self, code: str, frame: Frame | None, safety: Safety) -> None:
        if safety.keep_going and frame is not None and not self._replays:
            self._comeback = Comeback.after(code, frame, safety.resume_after_sec)

    def _try_later(self, command: Command, frame: Frame | None, safety: Safety) -> None:
        """Our own wish to begin or go on was refused, by a game that was busy or gone for a moment. It is put again,
        less and less often. What a person has asked for is answered once."""
        ours = command.kind is CommandKind.START and command.origin == "system"
        if ours and safety.keep_going and frame is not None and self._status.state in _WAITING:
            hand = safety.resume_after_sec * 1000
            self._comeback = Comeback(CONTROL_EXPIRED, None, ASK_AGAIN_WAIT_MS, hand, frame.self.name)

    def _stay(self) -> None:
        """We do not go on by ourselves, and do not say so any longer."""
        self._comeback = None
        self._status.promise(None)
