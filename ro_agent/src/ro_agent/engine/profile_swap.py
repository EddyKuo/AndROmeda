"""Other settings, from the wish for them to the frame from which on they count.

They are read off the event loop, and wait until nothing is open that costs something, and until the game agrees. Until
then the old ones go on. The controller asks in each step and puts the new ones to use itself.
"""

from __future__ import annotations

import asyncio
from collections.abc import Callable, Sequence
from functools import partial
from typing import Protocol, runtime_checkable

from ro_agent.config.plan_name import plan_of
from ro_agent.config.profile import ConfigError, LoadedProfile
from ro_agent.engine.ports import Command, CommandKind, Grant, LeasedSink, ProfileLoader, Recorder, Sink
from ro_agent.engine.status import Status
from ro_agent.engine.ticket_book import TicketBook
from ro_agent.engine.view import ConfigDiff
from ro_agent.rules.error_words import error_text, fault_text

DiffFunction = Callable[[LoadedProfile, LoadedProfile], Sequence[ConfigDiff]]
Loaded = tuple[Command, LoadedProfile]


@runtime_checkable
class TellingLoader(Protocol):
    """A loader that also tells the game what the player allows with what it reads: before that is in use."""

    def used(self) -> None:
        """What was read last is in use from now on."""
        ...

    def put_back(self) -> None:
        """It will not be: what holds for the settings in use holds again. Raises OSError."""
        ...


class ProfileSwap:
    """At most one request is on its way, from reading its files to the frame it counts from: a new one takes the place
    of whatever came before it, however far that was.

    ``waits``: a load is finished inside the call that begins it, so the swap always lands on the same frame."""

    def __init__(
        self,
        status: Status,
        recorder: Recorder,
        sink: Sink,
        loader: ProfileLoader | None,
        diff: DiffFunction | None,
        waits: bool,
    ) -> None:
        self._status, self._recorder, self._sink = status, recorder, sink
        self._loader, self._compare, self._waits = loader, diff, waits
        self._loading: tuple[Command, asyncio.Task[LoadedProfile]] | None = None
        self._ready: LoadedProfile | None = None
        # The command that brought ``_ready``, not recorded yet: only the game says on which frame it takes effect.
        self._untold: Command | None = None
        # The game was asked about ``_ready``; and about others that were given up since, which it may have by now.
        self._shown = self._astray = False
        # What was said of settings that have to wait.
        self._held_told: str | None = None
        # Of the last ones that were read.
        self.diff: tuple[ConfigDiff, ...] = ()
        self.errors: tuple[str, ...] = ()

    async def begin(self, command: Command, in_use: str, next_index: int) -> Loaded | None:
        """Recorded when the load is done: that is the frame it takes effect on."""
        if self._loader is None:
            self._recorder.command(command, next_index)
            self._refuse(("目前使用示範設定，沒有可重載的檔案",))
            return None
        if self._loading is not None:
            # The newest wish counts; what the older one brings is thrown away.
            self._loading[1].add_done_callback(_ignore_result)
        # Also when it has been read and waits: or it would come in after we said that the old settings stay.
        self._give_up()
        again = command.kind is CommandKind.RELOAD
        load = partial(_load_again, self._loader) if again else self._loader.load
        name = in_use if again else command.arg
        self._loading = command, asyncio.create_task(asyncio.to_thread(load, name))
        if not self._waits:
            return None
        await asyncio.wait((self._loading[1],))
        return self.collect(next_index)

    def is_coming(self, name: str) -> bool:
        """The planner may say in every frame what it wants. To begin anew each time would never end."""
        if self._loading is not None:
            return self._loading[0].kind is CommandKind.SELECT_PROFILE and self._loading[0].arg == name
        return self._ready is not None and self._ready.name == name

    def collect(self, next_index: int) -> Loaded | None:
        """What has been read since the last time. They do not count yet."""
        if self._loading is None or not self._loading[1].done():
            return None
        command, task = self._loading
        self._loading = None
        leased = isinstance(self._sink, LeasedSink)
        if not leased or task.exception() is not None:
            self._recorder.command(command, next_index)
        try:
            loaded = task.result()
        except ConfigError as error:
            self._refuse(tuple(str(problem) for problem in error.problems) or ("設定檔有錯",))
            return None
        except Exception as error:
            self._refuse((f"讀取設定失敗：{error_text(error)}",))
            return None
        self.errors = self.diff = ()
        self._ready = loaded
        self._untold = command if leased else None
        return command, loaded

    def when_free(self, book: TicketBook, in_use: LoadedProfile, next_index: int) -> LoadedProfile | None:
        """The new settings, once they may be used."""
        if self._ready is None:
            self._take_back(in_use)
            return None
        waiting, unknown = book.consumption_open, book.consumption_unknown
        # What nobody knows the end of goes to the game: there the player looks and says that it is settled (266 §7).
        if waiting > unknown or (unknown and not isinstance(self._sink, LeasedSink)):
            self._tell_held(book)
            self._take_back(in_use)
            return None
        if isinstance(self._sink, LeasedSink):
            self._ready = self._sink.fitted(self._ready)
            self._shown = True
            answer = self._sink.adopt(self._ready)
            if answer.grant is Grant.WAITING:
                if unknown:
                    self._tell_held(book)
                return None
            if self._untold is not None:
                self._recorder.command(self._untold, next_index)
                self._untold = None
            if answer.grant is Grant.REFUSED:
                self._give_up()
                self._refuse((f"遊戲沒有接受新設定：{answer.reason}",))
                return None
        new, self._ready = self._ready, None
        self._shown = self._astray = False
        if isinstance(self._loader, TellingLoader):
            self._loader.used()
        try:
            self.diff = tuple(self._compare(in_use, new)) if self._compare is not None else ()
        except Exception as error:
            self.diff = ()
            self._status.say("錯誤", f"比較新舊設定時出錯：{fault_text(error)}")
        return new

    def held(self, book: TicketBook) -> str | None:
        """What new settings wait for; None: there are none."""
        if self._ready is None:
            return None
        waiting, unknown = book.consumption_open, book.consumption_unknown
        if waiting > unknown or (waiting and not isinstance(self._sink, LeasedSink)):
            return f"新設定沒有問題，等 {waiting} 筆花費有結果就換上"
        if unknown:
            return f"新設定已驗證，有 {unknown} 筆操作結果不明：請看過背包和 Zeny，在遊戲的面板按「繼續」後換版"
        return "新設定已驗證，等遊戲確認"

    def forget_ready(self) -> None:
        """Others came in another way, with nothing to compare them with."""
        self._give_up()
        self.diff = self.errors = ()

    def used(self) -> None:
        self._held_told = None

    def close(self) -> None:
        if self._loading is not None:
            self._loading[1].cancel()
            self._loading = None

    def _give_up(self) -> None:
        self._astray = self._astray or self._shown
        self._ready = self._untold = self._held_told = None
        self._shown = False

    def _take_back(self, in_use: LoadedProfile) -> None:
        """The game counts the settings it has taken and refuses orders given under any but the last: when it may have
        some that were given up here, it is told once more what is in use."""
        if not self._astray or not isinstance(self._sink, LeasedSink):
            return
        answer = self._sink.adopt(in_use)
        if answer.grant is Grant.WAITING:
            return
        self._astray = False
        if answer.grant is Grant.REFUSED:
            self._status.say("錯誤", f"遊戲沒有接受原本的設定：{answer.reason}")

    def _tell_held(self, book: TicketBook) -> None:
        """Once for each wait: the old settings go on, and the player should not wonder why."""
        if (why := self.held(book)) is not None and why != self._held_told:
            self._held_told = why
            self._status.say("設定", why)

    def _refuse(self, errors: tuple[str, ...]) -> None:
        self.errors, self.diff = errors, ()
        for error in errors:
            self._status.say("錯誤", error)
        if isinstance(self._loader, TellingLoader):
            try:
                self._loader.put_back()
            except OSError as error:
                self._status.say("錯誤", f"遊戲的權限和花費上限沒有改回來：{error_text(error)}")
        self._status.say("設定", "沿用原本的設定")


def _load_again(loader: ProfileLoader, name: str) -> LoadedProfile:
    """The player may have chosen another map or route: then there is no such step any more, and the plan alone is
    loaded. The planner takes the step from there, as at the start. After any other mistake it could not: what is in
    use goes on."""
    try:
        return loader.load(name)
    except ConfigError as error:
        if not error.step_is_gone:
            raise
        return loader.load(plan_of(name))


def _ignore_result(task: asyncio.Task[LoadedProfile]) -> None:
    if not task.cancelled():
        task.exception()
