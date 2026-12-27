"""Failures of the link, with the codes of 266 §10 and a few of our own. The message is for the player."""

from __future__ import annotations

from typing import Final

from ro_agent.engine.reasons import CODES

# Ours: they never come over the wire.
LINK_LOST: Final = "LinkLost"
TIMEOUT: Final = "Timeout"
PROTOCOL: Final = "ProtocolError"
CONNECT_FAILED: Final = "ConnectFailed"

#: The request may have been carried out: nobody told us.
OPEN_OUTCOMES: Final = frozenset({LINK_LOST, TIMEOUT, PROTOCOL})
#: Drop the half-applied data and take a new snapshot.
RESYNC: Final = frozenset({"Gap", "StaleRevision", "PageExpired", "StaleEpoch"})
#: A section or method we may not use, or that this host does not have.
NOT_FOR_US: Final = frozenset({"Forbidden", "Unsupported"})
#: The control lease is gone.
CONTROL_GONE: Final = frozenset({"LeaseLost", "StaleEpoch", "Forbidden"})

_LOCAL = {
    LINK_LOST: "和遊戲的連線中斷",
    TIMEOUT: "遊戲沒有在時限內回覆",
    PROTOCOL: "遊戲送來的內容不符合協定",
    CONNECT_FAILED: "連不上遊戲",
}


class IpcError(Exception):
    """``sent``: the request had left, so with one of OPEN_OUTCOMES its result is not known."""

    def __init__(
        self,
        code: str,
        message: str | None = None,
        *,
        detail: str = "",
        retry_after_ms: int | None = None,
        sent: bool = True,
    ) -> None:
        self.code = code
        # What the host added to the code, in its own words.
        self.detail = detail
        self.message = message or _LOCAL.get(code) or CODES.get(code) or "遊戲拒絕了這個要求"
        self.retry_after_ms = retry_after_ms
        self.sent = sent
        super().__init__(f"{self.message}（{code}）")

    @property
    def reason(self) -> str:
        """As in Ticket.reason: the code, then the details."""
        return f"{self.code}: {self.detail}" if self.detail else self.code

    @property
    def open_outcome(self) -> bool:
        return self.sent and self.code in OPEN_OUTCOMES


class Gap(Exception):
    """The mirror no longer fits what the host sends."""
