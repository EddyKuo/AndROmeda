"""Commands from the console, the in-game panel and the program itself, in the order they came."""

from __future__ import annotations

from collections import deque

from ro_agent.engine.ports import Command, CommandKind
from ro_agent.engine.types import Mode


def closes_gate(command: Command) -> bool:
    """Commands after which nothing may be sent, from the moment they are posted."""
    return command.kind in (
        CommandKind.PAUSE,
        CommandKind.STOP,
        CommandKind.QUIT,
        CommandKind.SELECT_SCENARIO,
    ) or (command.kind is CommandKind.SET_MODE and command.arg == Mode.OBSERVE.value)


class CommandBus:
    def __init__(self) -> None:
        self._queue: deque[Command] = deque()

    def post(self, command: Command) -> None:
        self._queue.append(command)

    @property
    def closing(self) -> bool:
        """A command that ends dispatching waits to be handled."""
        return any(closes_gate(command) for command in self._queue)

    def take(self) -> Command | None:
        return self._queue.popleft() if self._queue else None
