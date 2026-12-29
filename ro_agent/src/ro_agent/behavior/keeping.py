"""What a new start of the program must not forget, for no client can tell it again: the money in the bank, that a step
of a quest has been paid for, what the Eden Group has had from us, and which of its courses have killed us too often
(telemetry/characters.py has the files)."""

from __future__ import annotations

from collections.abc import Mapping
from dataclasses import dataclass, field
from typing import Any, Protocol

from ro_agent.behavior.job_quest.offers import FULL
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.rests import Rests
from ro_agent.behavior.situation import Hold, Outcome, Situation
from ro_agent.behavior.town.bank import Bank, Transfer, transfer_of
from ro_agent.engine.types import ActionKind, Frame, Intent, Mode

# After the disk has refused; and for so long money waits for it.
AGAIN_MS, PATIENCE_MS = 1_000, 30_000


class Book(Protocol):
    """One page for each character."""

    def wall_ms(self) -> int: ...

    def load(self, character: str) -> dict[str, Any] | None: ...

    def save(self, character: str, row: Mapping[str, Any]) -> bool: ...


@dataclass(frozen=True, slots=True)
class Kept:
    """``rested``: until when, by the planner's clock. ``too_hard``: below which level."""

    level: int = 0
    banked: int = 0
    moving: Transfer | None = None
    paid: Mapping[str, int] = field(default_factory=dict)
    finished: frozenset[str] = frozenset()
    rested: Mapping[str, int] = field(default_factory=dict)
    too_hard: Mapping[str, int] = field(default_factory=dict)

    @property
    def empty(self) -> bool:
        return not (self.banked or self.moving or self.paid or self.finished or self.rested or self.too_hard)

    @classmethod
    def read(cls, row: Mapping[str, Any], ahead_ms: int) -> Kept:
        """``ahead_ms``: the clock on the wall is so far ahead of ours."""
        moving, finished = row.get("moving"), row.get("finished")
        order = moving if isinstance(moving, dict) else {}
        zeny, balance = _whole(order.get("zeny")), _whole(order.get("balance"))
        names = finished if isinstance(finished, list) else []
        return cls(
            level=_whole(row.get("level")),
            banked=max(0, _whole(row.get("banked"))),
            moving=Transfer(zeny, balance) if zeny else None,
            paid=_numbers(row.get("paid")),
            finished=frozenset(name for name in names if isinstance(name, str)),
            rested={name: until - ahead_ms for name, until in _numbers(row.get("rested")).items()},
            too_hard=_numbers(row.get("too_hard")),
        )

    def row(self, ahead_ms: int) -> dict[str, Any]:
        return {
            "level": self.level,
            "banked": self.banked,
            "moving": None if self.moving is None else {"zeny": self.moving.zeny, "balance": self.moving.balance},
            "paid": dict(self.paid),
            "finished": sorted(self.finished),
            "rested": {name: until + ahead_ms for name, until in sorted(self.rested.items())},
            "too_hard": dict(self.too_hard),
        }


class Keeping:
    def __init__(self, book: Book | None) -> None:
        self._book = book
        self.forget()

    def forget(self) -> None:
        # Whose memory this is, and what of it is written down. None: not read yet.
        self._name: str | None = None
        self._written: Kept | None = None
        self._again_ms = 0
        # Since when money waits for the disk.
        self._waits_ms: int | None = None

    def recall(self, memory: Memory, frame: Frame) -> None:
        """Before anything else is made of the frame: an answer that is in it may be about an order of the last run."""
        name, level, now = frame.self.name, frame.self.base_level, frame.now_ms
        if self._book is None or name is None or level is None:
            return
        if name != self._name:
            if self._name is not None:
                # Another character has none of it.
                memory.town.bank, memory.paid = Bank(), {}
                memory.chains.finished, memory.chains.rested, memory.chains.rests = set(), Rests(), Rests()
            self._name, self._written, self._again_ms = name, None, 0
        if self._written is not None or now < self._again_ms:
            return
        if (row := self._book.load(name)) is None:
            self._again_ms = now + AGAIN_MS
            return
        self._written = found = Kept.read(row, self._book.wall_ms() - now)
        bank = memory.town.bank
        bank.ours += found.banked
        if found.moving is not None and bank.moving is None:
            bank.begin(found.moving, now)
        if level < found.level:
            # Somebody else of the same name, or born anew.
            return
        memory.paid = {**found.paid, **memory.paid}
        memory.chains.finished |= found.finished
        for quest, until in found.rested.items():
            if until > now:
                memory.chains.rested.put_off(quest, until_ms=until)
        if frame.self.base_exp_next not in FULL:
            # On the last level no other one will come. There a new start is how one tries again, with better gear.
            known = memory.chains.rests.levels()
            for quest, until in found.too_hard.items():
                if until > level and quest not in known:
                    memory.chains.rests.put_off(quest, level=until)

    def write(self, memory: Memory, frame: Frame) -> bool:
        """False: it is not on the disk, and will be tried again."""
        level, now = frame.self.base_level, frame.now_ms
        if self._book is None:
            return True
        if self._name is None or self._written is None or level is None or now < self._again_ms:
            return False
        chains, bank = memory.chains, memory.town.bank
        kept = Kept(
            level,
            bank.ours,
            bank.moving,
            dict(memory.paid),
            frozenset(chains.finished),
            chains.rested.ends(),
            chains.rests.levels(above=level),
        )
        if kept == self._written or (kept.empty and self._written.empty):
            return True
        if not self._book.save(self._name, kept.row(self._book.wall_ms() - now)):
            self._again_ms = now + AGAIN_MS
            return False
        self._written = kept
        return True

    def close(self, s: Situation, out: Outcome) -> Outcome:
        """The end of a look. Money is noted before it goes: whoever is ended a moment later knows of it."""
        bank, order = s.memory.town.bank, None
        if isinstance(out, Intent) and s.context.mode is Mode.ACTIVE:
            order = _order(out, s.me.bank or 0)
        if order is not None:
            bank.begin(order, s.now)
        written = self.write(s.memory, s.frame)
        if order is None or written:
            self._waits_ms = None if written else self._waits_ms
            return out
        assert isinstance(out, Intent)
        self._waits_ms = s.now if self._waits_ms is None else self._waits_ms
        if s.now - self._waits_ms >= PATIENCE_MS:
            s.skip(out.label, "「紀錄」資料夾寫不進去：這筆錢只記在記憶體裡，重開程式後要自己領")
            return out
        bank.moving = None
        return Hold(f"{out.label}：先把金額記下來，「紀錄」資料夾現在寫不進去")


def _order(out: Intent, balance: int) -> Transfer | None:
    zeny = out.args.get("zeny")
    if out.kind not in (ActionKind.BANK_DEPOSIT, ActionKind.BANK_WITHDRAW) or not isinstance(zeny, int):
        return None
    return transfer_of(out.kind, zeny, balance)


def _whole(value: object) -> int:
    return value if isinstance(value, int) and not isinstance(value, bool) else 0


def _numbers(value: object) -> dict[str, int]:
    if not isinstance(value, dict):
        return {}
    return {name: number for name, number in value.items() if isinstance(name, str) and _whole(number)}
