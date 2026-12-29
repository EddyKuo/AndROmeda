"""Hands intents to the game. Each operation id is sent once; after that it is only ever asked about (266 §7)."""

from __future__ import annotations

import asyncio
import contextlib
from typing import TYPE_CHECKING, Any

from pydantic import ValidationError

from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.ports import LeaseAnswer, LeasedSink
from ro_agent.engine.types import Intent, Ticket
from ro_agent.ipc.errors import IpcError
from ro_agent.ipc.protocol import TicketSummary, action_args
from ro_agent.ipc.session import LiveSession

SUBMIT_SEC = 3.0
CANCEL_SEC = 0.5
REASON_CHARS = 120


class LiveSink:
    def __init__(self, session: LiveSession) -> None:
        self._session = session
        # The first answer to each operation, for the case that it is submitted again.
        self._given: dict[str, Ticket] = {}
        # The host asked us to slow down until then.
        self._not_before = 0

    @property
    def can_dispatch(self) -> bool:
        return True

    @property
    def lease(self) -> str:
        return self._session.control.word

    @property
    def mode(self) -> str:
        """The mode the host has this plugin in."""
        return self._session.mode

    def ask(self, profile: LoadedProfile) -> LeaseAnswer:
        return self._session.control.ask(profile)

    def fitted(self, profile: LoadedProfile) -> LoadedProfile:
        return self._session.control.fitted(profile)

    def adopt(self, profile: LoadedProfile) -> LeaseAnswer:
        return self._session.control.adopt(profile)

    async def observe(self) -> None:
        await self._session.control.observe()

    async def submit(self, operation_id: str, intent: Intent) -> Ticket:
        if operation_id in self._given:
            return self._given[operation_id]
        ticket = await self._submit(operation_id, intent)
        self._given[operation_id] = ticket
        if len(self._given) > 1000:
            del self._given[next(iter(self._given))]
        return ticket

    async def _submit(self, operation_id: str, intent: Intent) -> Ticket:
        session, ledger = self._session, self._session.ledger
        ledger.begin(operation_id, intent.kind, intent.args, intent.epochs, session.character)
        try:
            return await self._send(operation_id, intent)
        except BaseException:
            # The controller writes it down as unknown; the host is asked later, which it never is about an order whose
            # answer is still waited for.
            ledger.lose(operation_id, "Timeout: 送出時被中斷")
            raise

    async def _send(self, operation_id: str, intent: Intent) -> Ticket:
        session, ledger = self._session, self._session.ledger
        try:
            params = self._params(operation_id, intent)
        except IpcError as error:
            return ledger.refuse(operation_id, error.reason)
        try:
            with session.engine_waiting():
                result = await session.call("action.submit", params, limit_sec=SUBMIT_SEC, urgent=True)
            summary = TicketSummary.model_validate({"kind": intent.kind.value, **result, "operationId": operation_id})
        except ValidationError:
            return await self._find_out(operation_id, "ProtocolError")
        except IpcError as error:
            return await self._failed(operation_id, error)
        ticket = ledger.take(summary, session.epochs, answer=True)
        return ticket if ticket is not None else await self._find_out(operation_id, "ProtocolError")

    def _params(self, operation_id: str, intent: Intent) -> dict[str, Any]:
        """Refused here: what the host would refuse anyway."""
        session, seen = self._session, intent.epochs
        if session.control.epoch is None:
            raise IpcError("LeaseLost", sent=False)
        if not session.whole:
            # A new copy of the state is on its way: what this was decided on may be old.
            raise IpcError("StaleRevision", sent=False)
        if seen.generation != session.epochs.generation:
            raise IpcError("StaleEpoch", sent=False)
        if session.clock.now_ms() < self._not_before:
            raise IpcError("RateLimited", sent=False)
        kinds = [name for name in session.hello.capabilities if name.startswith("action:")]
        if kinds and f"action:{intent.kind.value}" not in kinds:
            raise IpcError("Unsupported", sent=False)
        return {
            "operation_id": operation_id,
            "generation": seen.generation,
            "session_epoch": seen.session,
            "map_epoch": seen.map,
            "control_epoch": seen.control,
            "profile_epoch": seen.profile,
            "access_epoch": seen.access,
            "ttl_ms": max(1, min(60_000, max(intent.ttl_ms, session.ledger.patience_ms))),
            "kind": intent.kind.value,
            "args": action_args(intent.kind, intent.args),
            "reason": f"{intent.label}：{intent.reason}"[:REASON_CHARS],
        }

    async def _failed(self, operation_id: str, error: IpcError) -> Ticket:
        session, ledger = self._session, self._session.ledger
        if error.open_outcome or error.code == "OperationConflict":
            return await self._find_out(operation_id, error.code)
        if error.retry_after_ms:
            self._not_before = session.clock.now_ms() + error.retry_after_ms
        if error.code == "LeaseLost":
            session.control.lose("控制權已改變")
        reason = "NotSent" if not error.sent else error.reason
        return ledger.refuse(operation_id, reason)

    async def _find_out(self, operation_id: str, why: str) -> Ticket:
        """The answer did not come, or says that the host has this id already: ask, never send again."""
        session, ledger = self._session, self._session.ledger
        if session.ready and operation_id not in ledger.ended:
            try:
                with session.engine_waiting():
                    result = await session.call(
                        "action.lookup", {"operation_id": operation_id}, limit_sec=SUBMIT_SEC, urgent=True
                    )
                summary = TicketSummary.model_validate({**result, "operationId": operation_id})
                if (ticket := ledger.take(summary, session.epochs, answer=True)) is not None:
                    return ticket
            except ValidationError:
                pass
            except IpcError as error:
                if why == "OperationConflict" and not error.open_outcome:
                    # It clashed with something else, and this one was never taken.
                    return ledger.refuse(operation_id, why)
        return ledger.lose(operation_id, f"{why}: 結果不明，等待對帳")

    async def cancel_unsent(self) -> None:
        session = self._session
        if not session.ready:
            return

        async def cancel(operation_id: str) -> None:
            with contextlib.suppress(IpcError):
                await session.call("action.cancel", {"operation_id": operation_id}, limit_sec=CANCEL_SEC, urgent=True)

        await asyncio.gather(*(cancel(operation_id) for operation_id in session.ledger.unsent[:8]))

    async def release(self) -> None:
        await self._session.control.release()


if TYPE_CHECKING:
    _leased: type[LeasedSink] = LiveSink
