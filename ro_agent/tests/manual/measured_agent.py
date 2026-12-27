"""ro-agent as it is, with the time of every request to the game written to a CSV file (measure.py starts it).

    python measured_agent.py FILE [ro-agent options...]

Besides what ro-agent asks by itself, one small request a tenth of a second is sent ("probe"): the plainest round trip.
"""

from __future__ import annotations

import asyncio
import contextlib
import sys
import time
from pathlib import Path
from typing import IO, Any

from ro_agent.cli import main
from ro_agent.ipc.client import IpcClient
from ro_agent.ipc.errors import IpcError

PROBE = "profile.status"
PROBE_SEC = 0.1


def watch(out: IO[str]) -> None:
    exchange, hello = IpcClient._exchange, IpcClient.hello
    probes: set[asyncio.Task[None]] = set()

    async def timed(self: IpcClient, message: dict[str, Any], limit_sec: float) -> dict[str, Any]:
        # The host waits on purpose before it answers a poll that has nothing to tell.
        wait = (message.get("params") or {}).get("waitMs", 0)
        name, good = str(message.get("_as", message["cmd"])), 1
        message = {key: value for key, value in message.items() if key != "_as"}
        begun = time.perf_counter()
        try:
            return await exchange(self, message, limit_sec)
        except BaseException:
            good = 0
            raise
        finally:
            out.write(f"{time.time():.3f},{name},{(time.perf_counter() - begun) * 1000:.4f},{wait},{good}\n")

    async def probe(client: IpcClient) -> None:
        while client.usable:
            with contextlib.suppress(IpcError):
                await client._exchange({"cmd": PROBE, "_as": "probe", "params": {}}, 5.0)
            await asyncio.sleep(PROBE_SEC)

    async def greeted(self: IpcClient, plugin_id: str, token: str) -> Any:
        told = await hello(self, plugin_id, token)
        task = asyncio.create_task(probe(self))
        probes.add(task)
        task.add_done_callback(probes.discard)
        return told

    IpcClient._exchange = timed  # type: ignore[method-assign]
    IpcClient.hello = greeted  # type: ignore[method-assign]


if __name__ == "__main__":
    # A line at a time: the run may be ended from outside.
    with Path(sys.argv[1]).open("w", encoding="utf-8", buffering=1) as file:
        file.write("at,cmd,ms,wait_ms,good\n")
        watch(file)
        main(sys.argv[2:])
