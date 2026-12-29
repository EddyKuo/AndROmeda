"""The settings and the lease, answer by answer: what comes out of order on a busy computer."""

from __future__ import annotations

import asyncio
from typing import Any

import pytest
from engine_fakes import profile

from ro_agent.engine.ports import Grant, LeaseAnswer
from ro_agent.engine.types import Epochs
from ro_agent.ipc.control import Control
from ro_agent.ipc.errors import TIMEOUT, IpcError
from ro_agent.ipc.protocol import EpochFields, newer


class SlowHost:
    """A link to a host that does at once what it is told, and whose answers can be held back."""

    ready, engine_alive, granted, mode = True, True, None, "active"

    class hello:
        @staticmethod
        def can(cmd: str) -> bool:
            return True

    def __init__(self) -> None:
        self.epochs = Epochs(generation=1)
        self.profile_epoch = self.control_epoch = 0
        self.runs_in = "active"
        self.summaries: list[str] = []
        self.answers = asyncio.Event()
        self.answers.set()

    def saw(self, seen: EpochFields) -> None:
        self.epochs = newer(self.epochs, seen)

    async def call(self, cmd: str, params: dict[str, Any] | None = None, **_: Any) -> dict[str, Any]:
        answer: dict[str, Any] = {}
        if cmd == "profile.commit":
            assert params is not None
            if params["mode"] == "observe":
                # Before anything can go wrong below, as in the game.
                self.runs_in = "observe"
            if params["expected_profile_epoch"] != self.profile_epoch:
                raise IpcError("StaleEpoch", f"profileEpoch is {self.profile_epoch}")
            self.profile_epoch += 1
            self.runs_in = params["mode"]
            self.summaries.append(params["summary"])
        elif cmd == "control.acquire":
            self.control_epoch += 1
            answer = {"controlEpoch": self.control_epoch}
        if cmd.startswith("profile."):
            answer = {"status": "committed", "mode": self.runs_in, "profileEpoch": self.profile_epoch}
        await self.answers.wait()
        return answer


async def settle() -> None:
    for _ in range(20):
        await asyncio.sleep(0)


async def until_held(ask: Any) -> LeaseAnswer:
    for _ in range(9):
        if (answer := ask()).grant is not Grant.WAITING:
            return answer
        await settle()
    raise AssertionError("still waiting")


async def test_settings_told_and_then_dropped_do_not_leave_the_frames_a_version_behind() -> None:
    host = SlowHost()
    control = Control(host, lambda: None)  # type: ignore[arg-type]
    old, new = profile(), profile({"loot": {"mode": "none"}})
    try:
        assert (await until_held(lambda: control.ask(old))).grant is Grant.HELD
        assert control.adopt(new).grant is Grant.WAITING
        await settle()
        # The lease runs out just then, and the run goes on by itself before the new settings are taken up.
        control.lose("控制權逾時，已停止操作")
        await control.release()
        host.answers.clear()
        assert control.ask(old).grant is Grant.WAITING
        await settle()
        assert control.adopt(new).grant is Grant.HELD
        assert control.ask(new).grant is Grant.WAITING
        host.answers.set()
        assert (await until_held(lambda: control.ask(new))).grant is Grant.HELD
        assert control.shown_profile == host.profile_epoch
    finally:
        await control.close()


async def test_new_settings_are_told_again_when_the_old_ones_came_after_them() -> None:
    host = SlowHost()
    control = Control(host, lambda: None)  # type: ignore[arg-type]
    old, new = profile(), profile({"loot": {"mode": "none"}})
    try:
        assert (await until_held(lambda: control.ask(old))).grant is Grant.HELD
        assert control.adopt(new).grant is Grant.WAITING
        await settle()
        control.lose("控制權逾時，已停止操作")
        await control.release()
        assert (await until_held(lambda: control.ask(old))).grant is Grant.HELD
        assert (await until_held(lambda: control.adopt(new))).grant is Grant.HELD
        assert control.shown_profile == host.profile_epoch == 4
    finally:
        await control.close()


async def test_settings_taken_back_on_their_way_leave_the_host_with_those_in_use() -> None:
    host = SlowHost()
    control = Control(host, lambda: None)  # type: ignore[arg-type]
    old, new = profile(name="舊的"), profile({"loot": {"mode": "none"}}, name="新的")
    try:
        assert (await until_held(lambda: control.ask(old))).grant is Grant.HELD
        host.answers.clear()
        assert control.adopt(new).grant is Grant.WAITING
        await settle()
        # The host has the new ones, and we do not know it yet.
        assert "新的" in host.summaries[-1]
        assert control.adopt(old).grant is Grant.WAITING
        host.answers.set()
        assert (await until_held(lambda: control.adopt(old))).grant is Grant.HELD
        await settle()
        assert "舊的" in host.summaries[-1] and control.shown_profile == host.profile_epoch
        # Told once.
        told = len(host.summaries)
        assert control.adopt(old).grant is Grant.HELD
        await settle()
        assert len(host.summaries) == told
    finally:
        host.answers.set()
        await control.close()


async def test_taking_settings_back_does_not_bring_active_mode_back() -> None:
    host = SlowHost()
    control = Control(host, lambda: None)  # type: ignore[arg-type]
    old, new = profile(name="舊的"), profile({"loot": {"mode": "none"}}, name="新的")
    try:
        assert (await until_held(lambda: control.ask(old))).grant is Grant.HELD
        host.answers.clear()
        assert control.adopt(new).grant is Grant.WAITING
        await settle()
        # Refused for its old number, it asks for the one that holds. Meanwhile the player goes back to looking on.
        assert control.adopt(old).grant is Grant.WAITING
        await settle()
        looking = asyncio.create_task(control.observe())
        await settle()
        assert host.runs_in == "observe"
        host.answers.set()
        await looking
        assert (await until_held(lambda: control.adopt(old))).grant is Grant.HELD
        await settle()
        assert host.runs_in == host.mode == "observe" and control.shown_profile == host.profile_epoch
    finally:
        host.answers.set()
        await control.close()


async def test_looking_on_is_told_again_when_the_host_threw_it_away_unread() -> None:
    """It does that to all that waits when the permissions change, such as those that are put back."""
    host = SlowHost()
    control = Control(host, lambda: None)  # type: ignore[arg-type]
    call, unread = host.call, [IpcError("StaleEpoch", detail="permissions changed")]

    async def changing(cmd: str, params: dict[str, Any] | None = None, **more: Any) -> dict[str, Any]:
        if params is not None and params.get("mode") == "observe" and unread:
            raise unread.pop()
        return await call(cmd, params, **more)

    try:
        assert (await until_held(lambda: control.ask(profile()))).grant is Grant.HELD
        host.call = changing  # type: ignore[method-assign]
        await control.release()
        await control.observe()
        assert not unread and host.runs_in == host.mode == "observe"
    finally:
        await control.close()


async def test_looking_on_is_told_again_when_nobody_answered() -> None:
    """Giving control back tells it first, when active mode is being asked for; only the second time it gets through."""
    host = SlowHost()
    control = Control(host, lambda: None)  # type: ignore[arg-type]
    call, lost = host.call, [IpcError(TIMEOUT)]

    async def deaf(cmd: str, params: dict[str, Any] | None = None, **more: Any) -> dict[str, Any]:
        if params is not None and params.get("mode") == "observe" and lost:
            raise lost.pop()
        return await call(cmd, params, **more)

    try:
        assert (await until_held(lambda: control.ask(profile()))).grant is Grant.HELD
        host.answers.clear()
        assert control.adopt(profile(name="新的")).grant is Grant.WAITING
        await settle()
        host.answers.set()
        host.call = deaf  # type: ignore[method-assign]
        await control.release()
        assert not lost and host.runs_in == "active"
        await control.observe()
        assert host.runs_in == "observe"
    finally:
        host.answers.set()
        await control.close()


async def test_settings_that_wait_at_a_busy_host_are_taken_back_too(monkeypatch: pytest.MonkeyPatch) -> None:
    """They wait there for the player. It is too busy to say so, and that is no proof that it dropped them."""
    monkeypatch.setattr("ro_agent.ipc.control.CONFIRM_POLL_SEC", 0)
    host = SlowHost()
    control = Control(host, lambda: None)  # type: ignore[arg-type]
    old, new, call = profile(name="舊的"), profile(name="新的"), host.call

    async def waits(cmd: str, params: dict[str, Any] | None = None, **more: Any) -> dict[str, Any]:
        if cmd == "profile.status":
            raise IpcError("RateLimited")
        return {**await call(cmd, params, **more), "status": "pending_operations"}

    try:
        assert (await until_held(lambda: control.ask(old))).grant is Grant.HELD
        host.call = waits  # type: ignore[method-assign]
        assert (await until_held(lambda: control.adopt(new))).grant is Grant.REFUSED
        host.call = call  # type: ignore[method-assign]
        assert (await until_held(lambda: control.adopt(old))).grant is Grant.HELD
        assert "舊的" in host.summaries[-1] and control.shown_profile == host.profile_epoch
    finally:
        await control.close()
