"""One connection to the plugin host: a line out, a line back, matched by request id (266 §6).

Knows nothing of the game. One task reads; whoever calls writes a whole line at once. When the connection ends, every
waiting call ends with LinkLost and the client is finished: a new connection is a new client with a new token.
"""

from __future__ import annotations

import asyncio
import contextlib
from collections.abc import Callable
from dataclasses import dataclass, field
from typing import Any, Final

from pydantic import ValidationError

from ro_agent.engine import host_words
from ro_agent.engine.reasons import CODES, explain
from ro_agent.ipc.errors import CONNECT_FAILED, LINK_LOST, PROTOCOL, TIMEOUT, IpcError
from ro_agent.ipc.framing import REQUEST_BYTES, RESPONSE_BYTES, BadLine, decode, encode
from ro_agent.ipc.protocol import CLIENT_API_MAJOR, PROTOCOL_VERSION, Hello, Limits, params_for
from ro_agent.rules.error_words import error_text

HOST: Final = "127.0.0.1"
CONNECT_SEC = 5.0
HELLO_SEC = 5.0
CALL_SEC = 5.0
# The host stopped reading for this long: the connection is taken for dead.
DRAIN_SEC = 5.0
CLOSE_SEC = 1.0
# Places among the host's maxPending that only stopping, renewing and the like may use.
KEPT_FREE = 4


@dataclass(frozen=True, slots=True)
class ConnectInfo:
    """What the start channel gave us. The token works once (266 §2) and must not reach a log, a file or an argv."""

    port: int
    token: str = field(repr=False)


class IpcClient:
    def __init__(self, reader: asyncio.StreamReader, writer: asyncio.StreamWriter) -> None:
        self._reader, self._writer = reader, writer
        self._ids = 0
        self._waiting: dict[int, asyncio.Future[dict[str, Any]]] = {}
        self._limits = Limits()
        self._room = asyncio.Semaphore(1)
        self._reading: asyncio.Task[None] | None = None
        self._loop = asyncio.get_running_loop()
        self._closed = False
        # Set once the connection is over, for whatever reason.
        self.lost = asyncio.Event()
        self.lost_why: IpcError | None = None
        # plugin.shutdown came; the milliseconds we have left.
        self.on_shutdown: Callable[[int], None] | None = None
        self.last_heard = self._loop.time()

    @classmethod
    async def open(cls, port: int) -> IpcClient:
        """This machine only: the token must never go anywhere else."""
        try:
            async with asyncio.timeout(CONNECT_SEC):
                # Room for the longest reply and its LF.
                reader, writer = await asyncio.open_connection(HOST, port, limit=RESPONSE_BYTES + 1)
        except (OSError, TimeoutError, OverflowError) as error:
            raise IpcError(CONNECT_FAILED, f"連不上遊戲（{error_text(error)}）", sent=False) from None
        return cls(reader, writer)

    async def hello(self, plugin_id: str, token: str) -> Hello:
        """The first and only message before the host knows us. Closes the connection when it is refused."""
        try:
            message = {
                "cmd": "plugin.hello",
                "protocolVersion": PROTOCOL_VERSION,
                "pluginId": plugin_id,
                "token": token,
            }
            self._reading = asyncio.create_task(self._read(), name="ro-agent-ipc-reader")
            result = await self._exchange(message, HELLO_SEC)
            try:
                hello = Hello.model_validate(result)
            except ValidationError as error:
                raise IpcError(PROTOCOL, f"握手回覆的「{_where(error)}」不正確") from None
            if hello.protocol_version != PROTOCOL_VERSION or hello.client_api.major != CLIENT_API_MAJOR:
                found = (
                    f"第 {hello.protocol_version} 版協定、第 {hello.client_api.major}.{hello.client_api.minor} 版介面"
                )
                raise IpcError("VersionMismatch", f"遊戲用的是{found}，這個 RO Agent 不支援")
            if hello.plugin_id != plugin_id:
                raise IpcError("AuthFailed", "遊戲把這條連線認成別的外掛")
        except BaseException:
            await self.close()
            raise
        self._limits = hello.limits
        self._room = asyncio.Semaphore(max(1, hello.limits.max_pending - KEPT_FREE))
        return hello

    @property
    def usable(self) -> bool:
        return not self._closed and not self.lost.is_set()

    @property
    def pending(self) -> int:
        return len(self._waiting)

    async def call(
        self, cmd: str, params: dict[str, Any] | None = None, *, limit_sec: float = CALL_SEC, urgent: bool = False
    ) -> dict[str, Any]:
        """``urgent``: stopping, renewing, polling; does not wait behind other requests. Raises IpcError."""
        message = {"cmd": cmd, "params": params_for(cmd, params or {})}
        if urgent:
            return await self._exchange(message, limit_sec)
        try:
            async with asyncio.timeout(limit_sec):
                await self._room.acquire()
        except TimeoutError:
            raise IpcError(TIMEOUT, "排隊等候的要求太多", sent=False) from None
        try:
            return await self._exchange(message, limit_sec)
        finally:
            self._room.release()

    async def _exchange(self, message: dict[str, Any], limit_sec: float) -> dict[str, Any]:
        if not self.usable:
            raise IpcError(LINK_LOST, sent=False)
        number = self._ids + 1
        try:
            line = encode({"id": number, **message}, min(REQUEST_BYTES, self._limits.request_bytes))
        except BadLine:
            raise IpcError("RecordTooLarge", sent=False) from None
        # No await between taking the number and writing: the host wants them rising.
        self._ids = number
        answer: asyncio.Future[dict[str, Any]] = self._loop.create_future()
        self._waiting[number] = answer
        try:
            self._writer.write(line)
            await self._drain()
            async with asyncio.timeout(limit_sec):
                return await answer
        except TimeoutError:
            raise IpcError(TIMEOUT) from None
        finally:
            # An answer that comes after this belongs to nobody and is dropped.
            self._waiting.pop(number, None)
            if answer.done() and not answer.cancelled():
                answer.exception()

    async def _drain(self) -> None:
        try:
            async with asyncio.timeout(DRAIN_SEC):
                await self._writer.drain()
        except TimeoutError:
            self._end(IpcError(LINK_LOST, "遊戲沒有在讀取要求，中斷連線"))
        except (OSError, RuntimeError):
            self._end(IpcError(LINK_LOST))
        if self.lost.is_set():
            raise IpcError(LINK_LOST, self.lost_why.message if self.lost_why else None)

    # --- reading -------------------------------------------------------------------------------

    async def _read(self) -> None:
        why = IpcError(LINK_LOST)
        try:
            while True:
                line = await self._reader.readuntil(b"\n")
                self.last_heard = self._loop.time()
                self._take(decode(line, min(RESPONSE_BYTES, self._limits.response_bytes)))
        except (asyncio.IncompleteReadError, OSError):
            # The end; half a line at the end is no message.
            pass
        except asyncio.LimitOverrunError:
            why = IpcError(PROTOCOL, "遊戲送來過長的回覆，中斷連線")
        except BadLine:
            why = IpcError(PROTOCOL, "遊戲送來的內容無法解讀，中斷連線")
        except asyncio.CancelledError:
            pass
        finally:
            self._end(why)

    def _take(self, message: dict[str, Any]) -> None:
        number = message.get("id")
        if number is None:
            if message.get("cmd") == "plugin.shutdown" and self.on_shutdown is not None:
                params = message.get("params")
                grace = params.get("graceMs") if isinstance(params, dict) else None
                self.on_shutdown(grace if type(grace) is int and grace >= 0 else 1500)
            return
        # An answer nobody waits for any more, or the same one twice, changes nothing.
        answer = self._waiting.pop(number, None) if type(number) is int else None
        if answer is None or answer.done():
            return
        if message.get("ok") is True:
            result = message.get("result")
            if isinstance(result, dict) or result is None:
                answer.set_result(result or {})
                return
        elif message.get("ok") is False:
            answer.set_exception(_refusal(message.get("error")))
            return
        answer.set_exception(IpcError(PROTOCOL))

    def _end(self, why: IpcError) -> None:
        if self.lost.is_set():
            return
        self.lost_why = why
        self.lost.set()
        for answer in self._waiting.values():
            if not answer.done():
                answer.set_exception(IpcError(why.code, why.message))
        self._waiting.clear()
        with contextlib.suppress(Exception):
            self._writer.close()

    def drop(self, why: IpcError) -> None:
        """Ends it from this side at once; what is waiting for an answer gets ``why``."""
        self._end(why)

    async def close(self) -> None:
        """Safe to call twice."""
        self._closed = True
        self._end(IpcError(LINK_LOST, "連線已關閉"))
        if self._reading is not None and self._reading is not asyncio.current_task():
            self._reading.cancel()
            await asyncio.wait({self._reading}, timeout=CLOSE_SEC)
        with contextlib.suppress(Exception):
            async with asyncio.timeout(CLOSE_SEC):
                await self._writer.wait_closed()


def _refusal(error: object) -> IpcError:
    if not isinstance(error, dict) or not isinstance(error.get("code"), str):
        return IpcError(PROTOCOL)
    code, message, wait = error["code"][:64], error.get("message"), error.get("retryAfterMs")
    detail = message.strip()[:300] if isinstance(message, str) else ""
    return IpcError(
        code,
        # Our words for a code we know, and what the host adds to it. Else what the host says.
        explain(f"{code}: {detail}") if code in CODES else host_words.told(detail) or None,
        detail=detail,
        retry_after_ms=wait if type(wait) is int and wait >= 0 else None,
    )


def _where(error: ValidationError) -> str:
    return ".".join(str(part) for part in error.errors(include_url=False, include_input=False)[0]["loc"])
