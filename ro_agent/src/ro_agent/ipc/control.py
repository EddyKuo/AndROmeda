"""Mode, settings and lease: everything that must be granted before an action may be sent (266 §7.5, §9).

``ask`` and ``adopt`` never wait. They start the work, say how it stands, and are called again each step until there
is an answer. ``release`` gives back at once whatever there is.
"""

from __future__ import annotations

import asyncio
import contextlib
from collections.abc import Callable
from typing import Any, Protocol

from ro_agent.config.denied import not_granted
from ro_agent.config.job_quests import is_automatic
from ro_agent.config.needs import permissions_for
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.ports import REFUSED_BY_PLAYER, Grant, LeaseAnswer
from ro_agent.engine.reasons import explain
from ro_agent.engine.types import Epochs, Mode
from ro_agent.engine.words import CONTROL_LOST
from ro_agent.ipc.errors import CONTROL_GONE, IpcError
from ro_agent.ipc.protocol import CommitReply, EpochFields, EventMessage, Hello, LeaseReply
from ro_agent.rules.error_words import error_text
from ro_agent.rules.permissions import named

# Between two questions whether the player has answered.
ASKING = "等待授權：請在遊戲內確認"
SETTLING = "前一筆消耗還沒對帳，有結果後才能開始：可以在遊戲裡重新確認，或重新登入"
CONFIRM_POLL_SEC = 0.5
RELEASE_SEC = 1.0
MONEY_SEC = 0.3


class Link(Protocol):
    """What this needs of the session."""

    @property
    def hello(self) -> Hello: ...
    @property
    def ready(self) -> bool: ...
    @property
    def engine_alive(self) -> bool: ...
    @property
    def granted(self) -> frozenset[str] | None: ...

    epochs: Epochs
    mode: str

    async def call(
        self, cmd: str, params: dict[str, Any] | None = None, *, limit_sec: float = ..., urgent: bool = False
    ) -> dict[str, Any]: ...
    def saw(self, seen: EpochFields) -> None: ...


class Control:
    def __init__(self, link: Link, on_lost: Callable[[], None]) -> None:
        self._link, self._on_lost = link, on_lost
        # The control epoch we hold the lease under; None: we hold none.
        self._held: int | None = None
        # What frames show. It follows only when the controller has taken notice, so that our own gain of control is
        # never taken for somebody else's.
        self.shown_control = 0
        # A gain that no frame has shown yet, and the number to show after it when it is lost before that.
        self._untold, self._next_shown = False, None  # type: bool, int | None
        self.shown_profile = 0
        self.lost_why: str | None = None
        # What the player's limits in the game still allow, all together and in one payment. None: not told.
        self.pay_left: int | None = None
        self.pay_once: int | None = None
        self._work: asyncio.Task[LeaseAnswer] | None = None
        self._wanted: str | None = None
        self._refresh: asyncio.Task[LeaseAnswer] | None = None
        self._refreshing: str | None = None
        self._beat: asyncio.Task[None] | None = None
        # What the host was last told to run with.
        self._committed: str | None = None
        self._candidates = 0
        self._waiting_for = ASKING
        # A question about active mode may be open on the player's screen.
        self._asking_player = False
        # Kept here so that it is not collected half way.
        self._last_words: asyncio.Task[None] | None = None

    # --- for the controller --------------------------------------------------------------------

    @property
    def epoch(self) -> int | None:
        return self._held

    @property
    def word(self) -> str:
        if self._held is not None:
            return "持有"
        return "等待授權" if self._work is not None else "無"

    def ask(self, profile: LoadedProfile) -> LeaseAnswer:
        """Active mode with these settings, and the lease."""
        digest = profile.digest()
        if self._held is not None and self._committed == digest:
            self.shown_control, self.shown_profile = self._held, self._link.epochs.profile
            self._untold, self._next_shown = True, None
            return LeaseAnswer(Grant.HELD)
        if not self._link.ready:
            return LeaseAnswer(Grant.REFUSED, "還沒連上遊戲")
        if self._work is None or self._wanted != digest:
            self._drop_work()
            self._wanted, self._waiting_for = digest, ASKING
            self._work = asyncio.create_task(self._activate(profile, digest), name="ro-agent-activate")
        if not self._work.done():
            return LeaseAnswer(Grant.WAITING, self._waiting_for)
        done, self._work = self._work, None
        answer = _result(done)
        if answer.grant is Grant.HELD:
            return self.ask(profile) if self._held is not None else LeaseAnswer(Grant.REFUSED, self.lost_why or "")
        return answer

    def for_a_frame(self) -> int:
        """The number that a frame shows. A run is measured by its first frame: control that was lost before that one
        would never be missed, and every order refused from then on (seen live, on a busy computer)."""
        shown, after = self.shown_control, self._next_shown
        self._untold, self._next_shown = False, None
        if after is not None:
            self.shown_control = after
        return shown

    def fitted(self, profile: LoadedProfile) -> LoadedProfile:
        """Without the functions that the game does not permit and the plan can do without (262 §3)."""
        granted = self._link.granted
        return profile if granted is None or not self._link.ready else not_granted(profile, granted)

    def adopt(self, profile: LoadedProfile) -> LeaseAnswer:
        """Other settings in the mode the host is in now. Without a host they are committed at the next ``ask``."""
        digest = profile.digest()
        # With others on their way it is not known what the host has, or will have once the player has answered: only
        # telling it these anew takes the others back.
        settled = self._committed == digest and self._refresh is None
        if not self._link.ready or not self._link.hello.can("profile.commit") or settled:
            self._refresh = None
            self.shown_profile = self._link.epochs.profile
            return LeaseAnswer(Grant.HELD)
        if self._refresh is None or self._refreshing != digest:
            if self._refresh is not None:
                self._refresh.cancel()
            self._refreshing = digest
            mode = Mode.ACTIVE if self._link.mode == Mode.ACTIVE else Mode.OBSERVE
            self._refresh = asyncio.create_task(self._commit(profile, digest, mode), name="ro-agent-commit")
        if not self._refresh.done():
            return LeaseAnswer(Grant.WAITING, "等遊戲確認新設定")
        done, self._refresh = self._refresh, None
        answer = _result(done)
        if answer.grant is Grant.HELD:
            if self._committed != digest:
                # ``ask`` has told the host others meanwhile.
                return self.adopt(profile)
            self.shown_profile = self._link.epochs.profile
        return answer

    async def release(self) -> None:
        """Stop asking, stop renewing and hand the lease back. Tickets already sent stay open."""
        self._drop_work()
        epoch, self._held = self._held, None
        self._stop_beat()
        if epoch is not None:
            await self._hand_back(epoch)
        if self._asking_player:
            # Take the question back: a yes that comes later must not switch anything on.
            await self._to_observe()

    async def _hand_back(self, epoch: int) -> None:
        if self._link.ready:
            with contextlib.suppress(IpcError):
                await self._link.call("control.release", {"control_epoch": epoch}, limit_sec=RELEASE_SEC, urgent=True)

    async def observe(self) -> None:
        """Tell the host that this run only looks from now on. The lease is gone already."""
        if self._link.mode == Mode.ACTIVE:
            await self._to_observe()

    async def _to_observe(self) -> None:
        self._asking_player = False
        self._committed = None
        if self._refresh is not None:
            # It was begun in active mode, and asks for that again when the host has counted on meanwhile.
            self._refresh.cancel()
            self._refresh = None
        if self._link.ready and self._link.hello.can("profile.commit"):
            with contextlib.suppress(IpcError):
                try:
                    await self._look_on()
                except IpcError as error:
                    if error.code != "StaleEpoch":
                        raise
                    # The number was old, or permissions changed and the host threw it away unread.
                    self._heed(await self._status(None))
                    await self._look_on()

    async def _look_on(self) -> None:
        params = self._candidate(Mode.OBSERVE, (), "只觀察")
        self._heed(await self._link.call("profile.commit", params, limit_sec=RELEASE_SEC, urgent=True))

    # --- for the session -----------------------------------------------------------------------

    def new_connection(self) -> None:
        """Nothing of an older generation is worth anything."""
        self.lose("連線中斷")
        self._drop_work()
        if self._refresh is not None:
            self._refresh.cancel()
            self._refresh = None
        self._committed, self._asking_player = None, False

    def heard(self, event: EventMessage) -> None:
        if event.type != "ControlChanged" or self._held is None:
            return
        data = event.data or {}
        epoch = data.get("controlEpoch")
        if isinstance(epoch, int) and epoch > self._held:
            self.lose(CONTROL_LOST.get(str(data.get("reason")), "控制權已改變"))

    def lose(self, why: str) -> None:
        if self._held is None:
            return
        # The number must move even when we have not been told the new one.
        gone = max(self._link.epochs.control, self._held + 1)
        if self._untold:
            self._next_shown = gone
        else:
            self.shown_control = gone
        self._held, self.lost_why = None, why
        self._stop_beat()
        self._on_lost()

    async def close(self) -> None:
        await self.release()
        if self._refresh is not None:
            self._refresh.cancel()

    # --- the work ------------------------------------------------------------------------------

    def _drop_work(self) -> None:
        if self._work is not None:
            if not self._work.done():
                # It may have told the host other settings, and then the host counts one version more than we know of.
                # Seen live, on a busy computer: every order was refused from then on (profileEpoch is 4).
                self._committed = None
            self._work.cancel()
            self._work = None

    async def _activate(self, profile: LoadedProfile, digest: str) -> LeaseAnswer:
        missing = self._missing(profile)
        if missing:
            return LeaseAnswer(Grant.REFUSED, f"缺少權限：{named(missing)}。請看「設定.yaml」的不准清單（deny）")
        if self._link.mode != Mode.ACTIVE or self._committed != digest:
            answer = await self._commit(profile, digest, Mode.ACTIVE)
            if answer.grant is not Grant.HELD:
                return answer
        if self._held is not None:
            return LeaseAnswer(Grant.HELD)
        asking = asyncio.create_task(self._link.call("control.acquire", urgent=True))
        try:
            seen = LeaseReply.model_validate(await asyncio.shield(asking))
        except asyncio.CancelledError:
            # Too late to take it back, so give it back when it comes.
            asking.add_done_callback(self._unwanted)
            raise
        except IpcError as error:
            return LeaseAnswer(Grant.REFUSED, f"拿不到控制權：{error.message}")
        if seen.control_epoch is None:
            return LeaseAnswer(Grant.REFUSED, "拿不到控制權：遊戲的回覆不完整")
        self._link.saw(seen)
        self.pay_left, self.pay_once = seen.pay_left, seen.pay_once
        self._held, self.lost_why = seen.control_epoch, None
        self._beat = asyncio.create_task(self._keep(seen.control_epoch), name="ro-agent-lease")
        return LeaseAnswer(Grant.HELD)

    def _unwanted(self, asking: asyncio.Task[dict[str, Any]]) -> None:
        if asking.cancelled() or asking.exception() is not None:
            return
        epoch = EpochFields.model_validate(asking.result()).control_epoch
        if epoch is not None:
            self._last_words = asyncio.create_task(self._hand_back(epoch))

    def _missing(self, profile: LoadedProfile) -> list[str]:
        granted = self._link.granted
        if granted is None:
            return []
        return [need.name for need in permissions_for(profile) if need.name not in granted]

    def _candidate(self, mode: Mode, permissions: tuple[str, ...], summary: str) -> dict[str, Any]:
        # A new number for every new wish: the same one again would only bring back the old answer.
        self._candidates += 1
        return {
            "expected_profile_epoch": self._link.epochs.profile,
            "candidate_id": f"g{self._link.epochs.generation}-{self._candidates}",
            "mode": mode.value,
            "permissions": list(permissions),
            "summary": summary[:200],
        }

    async def _commit(self, profile: LoadedProfile, digest: str, mode: Mode) -> LeaseAnswer:
        granted = self._link.granted
        needs = tuple(
            need.name
            for need in permissions_for(profile)
            if (mode is Mode.ACTIVE or not need.only_active) and (granted is None or need.name in granted)
        )
        what = "自動操作" if mode is Mode.ACTIVE else "只觀察"
        params = self._candidate(mode, needs, f"方案「{profile.title}」，{what}{_no_way_back(profile, mode)}")
        told, fresh = False, False
        while True:
            try:
                if told:
                    result = await self._status(params["candidate_id"])
                else:
                    self._asking_player = mode is Mode.ACTIVE
                    result = await self._link.call("profile.commit", params)
                reply = CommitReply.model_validate(result)
            except IpcError as error:
                if error.code == "StaleEpoch" and not fresh:
                    # The host has another version than we thought.
                    fresh = True
                    self._heed(await self._status(None))
                    params = self._candidate(mode, needs, params["summary"])
                    continue
                if not error.open_outcome or not self._link.ready:
                    if told:
                        # The host may have them, or take them later.
                        self._committed = None
                    return LeaseAnswer(Grant.REFUSED, error.message)
                # The answer was lost, so ask what became of it.
                told = True
                await asyncio.sleep(CONFIRM_POLL_SEC)
                continue
            self._heed(result)
            match reply.status:
                case "committed":
                    self._committed, self._asking_player = digest, False
                    return LeaseAnswer(Grant.HELD)
                case "awaiting_confirmation" | "pending_operations":
                    told = True
                    self._waiting_for = ASKING if reply.status == "awaiting_confirmation" else SETTLING
                    await asyncio.sleep(CONFIRM_POLL_SEC)
                case "rejected":
                    self._asking_player = False
                    return LeaseAnswer(Grant.REFUSED, REFUSED_BY_PLAYER)
                case _:
                    return LeaseAnswer(Grant.REFUSED, f"遊戲沒有接受設定（{reply.status[:40]}）")

    async def _status(self, candidate: str | None) -> dict[str, Any]:
        return await self._link.call("profile.status", {} if candidate is None else {"candidate_id": candidate})

    def _heed(self, result: dict[str, Any]) -> None:
        reply = CommitReply.model_validate(result)
        self._link.saw(reply)
        if reply.mode in (Mode.ACTIVE.value, Mode.OBSERVE.value):
            self._link.mode = reply.mode

    async def _keep(self, epoch: int) -> None:
        """Renews on its own, but only for an engine that still decides."""
        # Not less often than MONEY_SEC: the answer also says what may be spent, and after a sale that is more.
        period = min(self._link.hello.limits.lease_ms / 3000, MONEY_SEC)
        while True:
            await asyncio.sleep(period)
            if not self._link.engine_alive:
                self.lose("決策停住，交回控制權")
                await self._hand_back(epoch)
                return
            try:
                # A late answer must not hold up the next renewal.
                answer = await self._link.call(
                    "control.heartbeat", {"control_epoch": epoch}, limit_sec=max(period, 0.05), urgent=True
                )
                said = LeaseReply.model_validate(answer)
                self.pay_left, self.pay_once = said.pay_left, said.pay_once
            except IpcError as error:
                if error.code in CONTROL_GONE:
                    self.lose(explain(error.code) or "")
                    return
                if not self._link.ready:
                    return

    def _stop_beat(self) -> None:
        beat, self._beat = self._beat, None
        if beat is not None and beat is not asyncio.current_task():
            beat.cancel()


def _no_way_back(profile: LoadedProfile, mode: Mode) -> str:
    """For the game's question: what the player cannot undo."""
    changes = profile.settings.config.job_change
    jobs = "、".join(change.to for change in changes if is_automatic(change, profile.job_quests))
    return f"。會自動轉職成{jobs}，不能復原" if jobs and mode is Mode.ACTIVE else ""


def _result(done: asyncio.Task[LeaseAnswer]) -> LeaseAnswer:
    if done.cancelled():
        return LeaseAnswer(Grant.REFUSED, "已取消")
    error = done.exception()
    if error is None:
        return done.result()
    text = error.message if isinstance(error, IpcError) else error_text(error)
    return LeaseAnswer(Grant.REFUSED, f"無法取得授權：{text}")
