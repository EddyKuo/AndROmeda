"""Lines, messages and one connection, against small servers that do one wrong thing each."""

from __future__ import annotations

import asyncio
import json
from collections.abc import AsyncIterator, Awaitable, Callable
from contextlib import asynccontextmanager
from typing import Any

import pytest

from ro_agent.engine.types import ActionKind, Epochs
from ro_agent.ipc.client import ConnectInfo, IpcClient
from ro_agent.ipc.errors import IpcError
from ro_agent.ipc.framing import REQUEST_BYTES, BadLine, decode, encode
from ro_agent.ipc.protocol import ACTION_ARGS, COMMANDS, EpochFields, action_args, newer, params_for

HELLO: dict[str, Any] = {
    "protocolVersion": 1,
    "clientApi": {"major": 1, "minor": 3, "new": True},
    "pluginId": "ro-agent",
    "generation": 1,
    "limits": {"maxPending": 6, "requestBytes": 2048},
    "somethingNew": [1, 2],
}
TOKEN = "very-secret-token"

Talk = Callable[[asyncio.StreamReader, asyncio.StreamWriter], Awaitable[None]]


@asynccontextmanager
async def server(talk: Talk) -> AsyncIterator[int]:
    """Answers the greeting, then does what it is told."""

    async def serve(reader: asyncio.StreamReader, writer: asyncio.StreamWriter) -> None:
        try:
            await reader.readline()
            writer.write(reply(1, HELLO))
            await talk(reader, writer)
        except (ConnectionError, asyncio.IncompleteReadError, asyncio.CancelledError):
            pass
        finally:
            writer.close()

    running = await asyncio.start_server(serve, "127.0.0.1", 0)
    try:
        yield running.sockets[0].getsockname()[1]
    finally:
        running.close()


def reply(number: int, result: Any) -> bytes:
    return json.dumps({"id": number, "ok": True, "result": result}).encode() + b"\n"


async def ask(reader: asyncio.StreamReader) -> dict[str, Any]:
    line = await reader.readline()
    if not line:
        raise ConnectionResetError
    message: dict[str, Any] = json.loads(line)
    return message


@asynccontextmanager
async def connected(talk: Talk) -> AsyncIterator[IpcClient]:
    async with server(talk) as port:
        client = await IpcClient.open(port)
        await client.hello("ro-agent", TOKEN)
        try:
            yield client
        finally:
            await client.close()


# --- framing -----------------------------------------------------------------------------------


@pytest.mark.parametrize(
    "line",
    [
        b"",
        b"null",
        b"[]",
        b'"x"',
        b'{"a":1',
        b'{"a":1,"a":2}',
        b'{"a":NaN}',
        b'{"a":1e999}',
        b"\xff",
        b'{"a":-Infinity}',
    ],
)
def test_what_is_no_message(line: bytes) -> None:
    with pytest.raises(BadLine):
        decode(line)


def test_half_a_character_does_not_end_the_connection() -> None:
    """The server cuts the name of an NPC of ba_lib at a byte."""
    assert decode(b'{"name":"\xe8\xb2\x93\xe8\xb2","id":1}') == {"name": "貓\ufffd", "id": 1}


def test_a_line_that_is_too_deep_or_too_long() -> None:
    with pytest.raises(BadLine):
        decode(b'{"a":' + b"[" * 200_000 + b"]" * 200_000 + b"}")
    with pytest.raises(BadLine) as long:
        decode(b'{"token":"very-secret"}', 10)
    assert "very-secret" not in str(long.value)
    with pytest.raises(BadLine):
        encode({"a": "字" * REQUEST_BYTES})
    with pytest.raises(BadLine):
        encode({"a": float("nan")})


def test_a_message_is_one_line() -> None:
    line = encode({"text": "一行\n兩行"})
    assert line.count(b"\n") == 1 and decode(line) == {"text": "一行\n兩行"}


# --- messages ----------------------------------------------------------------------------------


def test_what_we_send_is_checked_and_never_quoted() -> None:
    with pytest.raises(IpcError) as unknown:
        params_for("session.login", {"user": "me", "password": 12345})
    assert "12345" not in str(unknown.value) + unknown.value.reason and not unknown.value.sent
    with pytest.raises(IpcError) as extra:
        params_for("session.submit_pin", {"pin": "1234", "note": "1234"})
    assert "1234" not in str(extra.value)
    assert params_for("char.select", {"slot": 3}) == {"slot": 3}


@pytest.mark.parametrize(
    "cmd", ["char.delete", "chat.send", "trade.accept", "mail.send", "vending.open", "guild.storage"]
)
def test_there_is_no_such_command(cmd: str) -> None:
    assert cmd not in COMMANDS
    with pytest.raises(IpcError) as refused:
        params_for(cmd, {})
    assert refused.value.code == "Unsupported"


def test_every_action_has_its_arguments() -> None:
    assert set(ACTION_ARGS) == set(ActionKind)
    bag = {"index": 2, "item_id": 504, "fingerprint": "f"}
    assert action_args(ActionKind.USE_ITEM, bag) == {"index": 2, "itemId": 504, "fingerprint": "f", "amount": 1}
    assert action_args(ActionKind.PICK_UP, {"key": "9:1", "item_id": 909, "amount": 2}) == {"key": "9:1"}
    line = {"item_id": 504, "amount": 10, "unit_price": 1200}
    bought = {"shop_key": "s", "revision": 1, "items": [line], "max_total": 12000}
    assert action_args(ActionKind.SHOP_BUY, bought)["items"] == [{"itemId": 504, "amount": 10, "unitPrice": 1200}]
    swap = {"shop_key": "s", "revision": 1, "rows": [{"row": 1, "item_id": 985, "amount": 2}], "max_total": 0}
    assert action_args(ActionKind.BARTER_BUY, swap)["rows"] == [{"row": 1, "itemId": 985, "amount": 2}]
    refine = action_args(ActionKind.REFINE_DO, bag | {"material": 985, "max_total": 2000})
    assert (refine["material"], refine["blessing"], refine["maxTotal"]) == (985, False, 2000)
    card = action_args(ActionKind.CARD_INSERT, bag | {"card_index": 9, "card_item_id": 4035})
    assert (card["index"], card["cardIndex"], card["cardItemId"]) == (2, 9, 4035)


@pytest.mark.parametrize(
    ("kind", "args"),
    [
        (ActionKind.MOVE_TO, {"x": 1}),
        (ActionKind.MOVE_TO, {"x": 1, "y": 2, "z": 3}),
        (ActionKind.MOVE_TO, {"x": "1", "y": 2}),
        (ActionKind.USE_ITEM, {"index": 2, "item_id": 504, "fingerprint": "f", "amount": 2}),
        (ActionKind.TELEPORT, {"choice": "home"}),
        (ActionKind.SHOP_SELL, {"shop_key": "s", "revision": 1, "items": []}),
        (ActionKind.BARTER_BUY, {"shop_key": "s", "revision": 1, "rows": [], "max_total": 0}),
        # Never without a limit, and never without the material.
        (ActionKind.REFINE_DO, {"index": 2, "item_id": 1201, "fingerprint": "f", "material": 1010}),
        (ActionKind.REFINE_DO, {"index": 2, "item_id": 1201, "fingerprint": "f", "max_total": 200}),
    ],
)
def test_wrong_arguments_never_leave(kind: ActionKind, args: dict[str, Any]) -> None:
    with pytest.raises(IpcError) as refused:
        action_args(kind, args)
    assert refused.value.code == "InvalidParams" and not refused.value.sent


def test_epochs_only_go_up_within_a_generation() -> None:
    now = Epochs(1, 5, 5, 5, 5, 5)
    assert newer(now, EpochFields(session_epoch=4, map_epoch=6)) == Epochs(1, 5, 6, 5, 5, 5)
    assert newer(now, EpochFields(generation=2, session_epoch=1)) == Epochs(2, 1, 0, 0, 0, 0)


# --- a connection ------------------------------------------------------------------------------


def test_the_token_shows_nowhere() -> None:
    assert TOKEN not in repr(ConnectInfo(1, TOKEN)) + str(ConnectInfo(1, TOKEN))


async def test_answers_find_their_question() -> None:
    async def talk(reader: asyncio.StreamReader, writer: asyncio.StreamWriter) -> None:
        first, second = await ask(reader), await ask(reader)
        assert (first["id"], second["id"]) == (2, 3)
        writer.write(reply(99, {"stray": True}))
        writer.write(reply(second["id"], {"operations": ["second"]}))
        writer.write(reply(first["id"], {"operations": ["first"]}) * 2)
        third = await ask(reader)
        writer.write(reply(third["id"], {"operations": ["third"]}))
        await reader.read()

    async with connected(talk) as client:
        answers = await asyncio.gather(client.call("action.pending"), client.call("action.pending"))
        assert [answer["operations"] for answer in answers] == [["first"], ["second"]]
        assert (await client.call("action.pending"))["operations"] == ["third"]
        assert client.pending == 0


async def test_an_answer_in_pieces_and_a_long_one() -> None:
    async def talk(reader: asyncio.StreamReader, writer: asyncio.StreamWriter) -> None:
        line = reply((await ask(reader))["id"], {"operations": ["字" * 100_000]})
        for start in range(0, len(line), 50_000):
            writer.write(line[start : start + 50_000])
            await writer.drain()
            await asyncio.sleep(0.001)
        await reader.read()

    async with connected(talk) as client:
        assert len((await client.call("action.pending"))["operations"][0]) == 100_000


async def test_a_line_over_the_limit_ends_it() -> None:
    async def talk(reader: asyncio.StreamReader, writer: asyncio.StreamWriter) -> None:
        await ask(reader)
        writer.write(b'{"id":2,"ok":true,"result":{"a":"' + b"x" * 1_100_000 + b'"}}\n')
        await reader.read()

    async with connected(talk) as client:
        with pytest.raises(IpcError) as lost:
            await client.call("action.pending")
        assert lost.value.open_outcome and not client.usable


async def test_half_a_line_at_the_end() -> None:
    async def talk(reader: asyncio.StreamReader, writer: asyncio.StreamWriter) -> None:
        writer.write(reply((await ask(reader))["id"], {})[:-5])

    async with connected(talk) as client:
        with pytest.raises(IpcError) as lost:
            await client.call("action.pending")
        assert (lost.value.code, lost.value.sent) == ("LinkLost", True)
        with pytest.raises(IpcError) as after:
            await client.call("action.pending")
        assert (after.value.code, after.value.sent, after.value.open_outcome) == ("LinkLost", False, False)


async def test_an_answer_that_takes_too_long_is_dropped() -> None:
    async def talk(reader: asyncio.StreamReader, writer: asyncio.StreamWriter) -> None:
        late = await ask(reader)
        await asyncio.sleep(0.15)
        writer.write(reply(late["id"], {"operations": ["late"]}))
        writer.write(reply((await ask(reader))["id"], {"operations": ["on time"]}))
        await reader.read()

    async with connected(talk) as client:
        with pytest.raises(IpcError) as late:
            await client.call("action.pending", limit_sec=0.05)
        assert late.value.code == "Timeout" and late.value.open_outcome
        assert (await client.call("action.pending"))["operations"] == ["on time"]


async def test_a_caller_that_gives_up_leaves_nothing_behind() -> None:
    async def talk(reader: asyncio.StreamReader, writer: asyncio.StreamWriter) -> None:
        given_up = await ask(reader)
        other = await ask(reader)
        writer.write(reply(given_up["id"], {}) + reply(other["id"], {"operations": []}))
        await reader.read()

    async with connected(talk) as client:
        waiting = asyncio.create_task(client.call("action.pending"))
        await asyncio.sleep(0.02)
        waiting.cancel()
        with pytest.raises(asyncio.CancelledError):
            await waiting
        assert client.pending == 0
        assert await client.call("action.pending") == {"operations": []}


async def test_questions_wait_in_line_but_stopping_does_not() -> None:
    seen: list[str] = []
    go = asyncio.Event()

    async def talk(reader: asyncio.StreamReader, writer: asyncio.StreamWriter) -> None:
        waiting: list[int] = []
        while True:
            message = await ask(reader)
            seen.append(message["cmd"])
            if message["cmd"] == "control.release":
                writer.write(reply(message["id"], {}))
                await go.wait()
                for number in waiting:
                    writer.write(reply(number, {}))
                waiting = []
            elif go.is_set():
                writer.write(reply(message["id"], {}))
            else:
                waiting.append(message["id"])

    async with connected(talk) as client:
        # maxPending 6 less the 4 that are kept free.
        questions = [asyncio.create_task(client.call("action.pending")) for _ in range(5)]
        await asyncio.sleep(0.05)
        await client.call("control.release", {"controlEpoch": 1}, urgent=True)
        assert seen == ["action.pending"] * 2 + ["control.release"]
        go.set()
        await asyncio.gather(*questions)
        assert len(seen) == 6


async def test_a_question_that_is_too_long_never_leaves() -> None:
    async def talk(reader: asyncio.StreamReader, writer: asyncio.StreamWriter) -> None:
        await reader.read()

    async with connected(talk) as client:
        with pytest.raises(IpcError) as refused:
            await client.call("api.snapshot", {"sections": ["x" * 3000]})
        assert (refused.value.code, refused.value.sent) == ("RecordTooLarge", False)
        assert client.usable


async def test_a_refusal_says_why() -> None:
    async def talk(reader: asyncio.StreamReader, writer: asyncio.StreamWriter) -> None:
        for error in (
            {"code": "RateLimited", "message": "slow down", "retryAfterMs": 250},
            {"code": "SomethingNew", "message": "a new word"},
            "no error at all",
        ):
            number = (await ask(reader))["id"]
            writer.write(json.dumps({"id": number, "ok": False, "error": error}).encode() + b"\n")
        await reader.read()

    async with connected(talk) as client:
        with pytest.raises(IpcError) as first:
            await client.call("action.pending")
        assert (first.value.code, first.value.retry_after_ms) == ("RateLimited", 250)
        assert first.value.reason == "RateLimited: slow down"
        with pytest.raises(IpcError) as second:
            await client.call("action.pending")
        assert (second.value.code, second.value.message) == ("SomethingNew", "遊戲拒絕了這個要求")
        with pytest.raises(IpcError) as third:
            await client.call("action.pending")
        assert third.value.code == "ProtocolError"


async def test_nobody_listens() -> None:
    async with server(lambda reader, writer: reader.read()) as port:  # type: ignore[arg-type,return-value]
        pass
    with pytest.raises(IpcError) as refused:
        await IpcClient.open(port)
    assert refused.value.code == "ConnectFailed" and "連不上遊戲" in refused.value.message
