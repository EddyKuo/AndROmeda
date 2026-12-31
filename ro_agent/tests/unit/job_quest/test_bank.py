"""The money of the rebirth, when the bank keeps quiet or refuses, or when the program ends in between."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import dataclass, replace
from pathlib import Path
from typing import Any

import pytest
from course_world import CourseWorld, Run
from juno_world import DONATION, Juno, book, run

from ro_agent.behavior.keeping import PATIENCE_MS
from ro_agent.behavior.planner import RulePlanner
from ro_agent.behavior.town.bank import Bank, Transfer
from ro_agent.engine.reasons import GAME_GONE
from ro_agent.engine.types import ActionKind, Quest, Ticket, TicketState
from ro_agent.sources.mock_town import ARROW, FIELD
from ro_agent.sources.mock_world import _Order
from ro_agent.telemetry.characters import CharacterFiles

LOOK, DEPOSIT, WITHDRAW = ActionKind.BANK_LOOK, ActionKind.BANK_DEPOSIT, ActionKind.BANK_WITHDRAW
SAVINGS, PURSE = 7_000_000, 60_000


@dataclass
class QuietBank(Juno):
    """Some of its answers never come."""

    quiet: tuple[ActionKind, ...] = ()
    # Whether it does what it does not answer to, and what the client says of it.
    does: bool = False
    why: str = "Timeout"
    # As clients before 2026-12-28: the balance is taken for the answer to the deposit as well.
    mixes_up: bool = False
    # The line has gone dead behind the last order: the purse is shown as it was.
    dead: bool = False
    # So often it refuses to give anything back.
    refusals: int = 0
    full: bool = False
    turned_down: int = 0
    asked: tuple[ActionKind, ...] = ()

    def _begin(self, order: _Order) -> None:
        kind = order.intent.kind
        if kind in (LOOK, DEPOSIT, WITHDRAW):
            self.asked = (*self.asked, kind)
        if kind not in self.quiet:
            super()._begin(order)
            if kind is LOOK and self.mixes_up:
                for lost in self._open(DEPOSIT):
                    self._set(lost, TicketState.CONFIRMED, None)
            return
        if self.does:
            before, purse = order.ticket, self.me.zeny
            self._answer(order)
            order.ticket = before
            if self.dead:
                self.quiet, self.does = (LOOK, DEPOSIT, WITHDRAW), False
                self.me = replace(self.me, zeny=purse)
        self._set(order, TicketState.UNKNOWN, self.why)

    def _why_refused(self, intent: Any) -> str | None:
        if intent.kind is WITHDRAW and self.refusals:
            self.refusals -= 1
            return "PendingReconciliation: another operation is still open"
        if intent.kind is DEPOSIT and self.full:
            self.turned_down += 1
            return "BagFull: the bank"
        return super()._why_refused(intent)


def before_the_maze(zeny: int = PURSE, savings: int = SAVINGS, **more: Any) -> Callable[[CourseWorld], None]:
    """The book has been read, and the bag is in the storage."""

    def change(world: CourseWorld) -> None:
        world.quests, world.bank, world.bag = [Quest(1000, "進階")], savings, []
        world.me = replace(world.me, zeny=zeny, weight=0)
        world.enter("yuno_in02", (82, 20), expected=False)
        for name, value in more.items():
            setattr(world, name, value)

    return change


def banked(folder: Path, r: Run) -> int:
    return int((book(folder).load(r.world.me.name or "") or {}).get("banked", 0))


async def minutes(r: Run, many: float) -> None:
    end = r.world.now_ms + many * 60_000
    await r.until(lambda: r.world.now_ms >= end)


def quiet(r: Run) -> QuietBank:
    assert isinstance(r.world, QuietBank)
    return r.world


# --- no answer -------------------------------------------------------------------------------------


async def test_a_deposit_without_an_answer_is_told_and_not_sent_again(tmp_path: Path) -> None:
    r = run(tmp_path, before_the_maze(quiet=(DEPOSIT,)), book(tmp_path), QuietBank)
    await r.until(lambda: DEPOSIT in quiet(r).asked)
    began = r.world.now_ms
    await r.until(lambda: any("為了不重複存" in reason for reason in r.reasons))
    assert r.world.now_ms - began < 60_000
    # And it does not stand there for ever.
    await r.until(lambda: r.world.me.map == FIELD)
    assert quiet(r).asked.count(DEPOSIT) == 1


async def test_who_denies_it_is_asked_to_put_the_money_away_alone(tmp_path: Path) -> None:
    r = run(tmp_path, before_the_maze(), besides="deny: [存入倉庫]")
    await r.until(lambda: any("設定不准存入倉庫" in reason and "Ctrl+B" in reason for reason in r.reasons))
    assert r.world.me.zeny == PURSE and ActionKind.BANK_DEPOSIT not in {kind for kind, _ in r.world.done}


async def test_a_closed_bank_is_told_before_any_money_is_sent(tmp_path: Path) -> None:
    """Else that order would be open for ever, and nothing could be bought or sold any more."""
    r = run(tmp_path, before_the_maze(quiet=(LOOK, DEPOSIT)), book(tmp_path), QuietBank)
    await r.until(lambda: LOOK in quiet(r).asked)
    began = r.world.now_ms
    await r.until(lambda: any("查不到存款" in reason for reason in r.reasons))
    told = r.world.now_ms
    assert told - began < 60_000
    # Long enough to be read, and without a question every few seconds. Then the hunt goes on.
    asked = quiet(r).asked.count(LOOK)
    await minutes(r, 0.5)
    decision = r.controller.view().decision
    assert decision is not None and "查不到存款" in decision.reason and quiet(r).asked.count(LOOK) == asked
    await r.until(lambda: r.world.me.map == FIELD)
    assert r.world.now_ms - told < 5 * 60_000 and DEPOSIT not in quiet(r).asked


async def test_a_game_that_was_started_anew_does_not_keep_the_money(tmp_path: Path) -> None:
    """Nobody can answer for the order any more. The balance does, and trade goes on."""
    r = run(tmp_path, before_the_maze(quiet=(DEPOSIT,), does=True, why=GAME_GONE), book(tmp_path), QuietBank)
    await r.until(r.changed)
    await r.until(lambda: r.world.bank == SAVINGS and banked(tmp_path, r) == 0)
    assert quiet(r).asked.count(DEPOSIT) == 1 and not r.controller._book.consumption_unknown


async def test_what_did_not_arrive_before_the_game_was_started_anew_is_sent_once_more(tmp_path: Path) -> None:
    r = run(tmp_path, before_the_maze(quiet=(DEPOSIT,), why=GAME_GONE), book(tmp_path), QuietBank)
    await r.until(lambda: DEPOSIT in quiet(r).asked)
    quiet(r).quiet = ()
    await r.until(r.changed)
    assert r.world.bank == SAVINGS + PURSE and quiet(r).asked.count(DEPOSIT) == 2


async def test_the_hunt_goes_on_when_the_bank_does_not_answer_afterwards(tmp_path: Path) -> None:
    r = run(tmp_path, before_the_maze(quiet=(WITHDRAW,)), book(tmp_path), QuietBank)
    await r.until(r.changed)
    r.world.give(ARROW, 500)
    changed = r.world.now_ms
    await r.until(lambda: r.world.me.map == FIELD and r.world._attacking is not None)
    assert r.world.now_ms - changed < 5 * 60_000
    assert banked(tmp_path, r) == PURSE and quiet(r).asked.count(WITHDRAW) == 1


# --- refused ---------------------------------------------------------------------------------------


async def test_three_refusals_do_not_make_us_forget_the_money(tmp_path: Path) -> None:
    r = run(tmp_path, before_the_maze(refusals=3), book(tmp_path), QuietBank)
    await r.until(r.changed)
    await r.until(lambda: not quiet(r).refusals)
    view = r.controller.view()
    await minutes(r, 0.2)
    view = r.controller.view()
    assert view.decision is not None
    told = [skipped.reason for skipped in view.decision.skipped if "存進銀行的錢" in skipped.label]
    assert told and f"{PURSE:,} Zeny 還在銀行" in told[0] and "對帳" in told[0]
    assert banked(tmp_path, r) == PURSE and r.world.bank == SAVINGS + PURSE
    await r.until(lambda: r.world.bank == SAVINGS)
    await r.until(lambda: banked(tmp_path, r) == 0)


async def test_a_full_bank_is_not_asked_all_the_time(tmp_path: Path) -> None:
    r = run(tmp_path, before_the_maze(full=True), book(tmp_path), QuietBank)
    await r.until(lambda: any("存不進去" in reason for reason in r.reasons))
    await minutes(r, 0.5)
    assert quiet(r).turned_down == 3 and banked(tmp_path, r) == 0
    quiet(r).full = False
    await r.until(r.changed)
    await r.until(lambda: r.world.bank == SAVINGS)


async def test_a_bank_without_room_is_told_before_anything_is_sent(tmp_path: Path) -> None:
    """A GM's bank held 2,147,483,647: the player saw only "no room: the bank", after three tries (2026-12-29)."""
    r = run(tmp_path, before_the_maze(savings=2_147_483_647), book(tmp_path), QuietBank)
    await r.until(lambda: any("放不下" in reason for reason in r.reasons))
    why = next(reason for reason in r.reasons if "放不下" in reason)
    assert "2,147,483,647" in why and f"@zeny -{PURSE}" in why and DEPOSIT not in quiet(r).asked
    # The player empties the purse, and it goes on to the Valkyrie.
    r.world.me = replace(r.world.me, zeny=0)
    await r.until(r.changed)
    assert DEPOSIT not in quiet(r).asked and r.world.bank == 2_147_483_647


async def test_what_the_player_has_taken_out_is_forgotten(tmp_path: Path) -> None:
    r = run(tmp_path, before_the_maze(savings=0), book(tmp_path), QuietBank)
    await r.until(lambda: r.world.bank == PURSE)
    await r.until(lambda: r.world.me.map == "valkyrie")
    r.world.bank, r.world.me = 0, replace(r.world.me, bank=0)
    await r.until(r.changed)
    await r.until(lambda: any("不用領了" in reason for reason in r.reasons))
    await r.until(lambda: banked(tmp_path, r) == 0)
    assert WITHDRAW not in quiet(r).asked


# --- a new start -----------------------------------------------------------------------------------


async def test_a_new_start_before_the_answer_brings_the_money_back(tmp_path: Path) -> None:
    """The server has the money, and nobody was there to hear it say so."""
    r = run(tmp_path, before_the_maze(quiet=(DEPOSIT,), does=True), book(tmp_path), QuietBank)
    await r.until(lambda: r.world.bank > SAVINGS)
    n = run(tmp_path, before_the_maze(zeny=0, savings=r.world.bank), book(tmp_path), QuietBank)
    await n.until(n.changed)
    await n.until(lambda: n.world.bank == SAVINGS)
    await minutes(n, 1)
    assert n.world.bank == SAVINGS and quiet(n).asked.count(WITHDRAW) == 1


async def test_the_balance_is_not_the_answer_to_the_deposit(tmp_path: Path) -> None:
    """Seen live: counted twice, and 60,000 of the player's own savings came out as well."""
    r = run(tmp_path, before_the_maze(quiet=(DEPOSIT,), mixes_up=True), book(tmp_path), QuietBank)
    await r.until(lambda: DEPOSIT in quiet(r).asked)
    quiet(r).quiet = ()
    await r.until(r.changed)
    await r.until(lambda: WITHDRAW in quiet(r).asked)
    await minutes(r, 0.2)
    assert r.world.bank == SAVINGS and quiet(r).asked.count(DEPOSIT) == 2


async def test_a_line_that_has_gone_dead_proves_nothing(tmp_path: Path) -> None:
    """Seen live: the server had the money, the purse was shown as before, and that was taken for the answer."""
    r = run(tmp_path, before_the_maze(quiet=(DEPOSIT,), does=True, dead=True), book(tmp_path), QuietBank)
    await r.until(lambda: any("也查不到存款" in reason for reason in r.reasons))
    assert r.world.me.zeny == PURSE and quiet(r).asked.count(DEPOSIT) == 1
    n = run(tmp_path, before_the_maze(zeny=0, savings=r.world.bank), book(tmp_path), QuietBank)
    await n.until(n.changed)
    await n.until(lambda: n.world.bank == SAVINGS)
    assert (n.world.me.zeny or 0) >= PURSE


async def test_a_new_start_before_the_server_had_it_touches_no_savings(tmp_path: Path) -> None:
    r = run(tmp_path, before_the_maze(quiet=(DEPOSIT,)), book(tmp_path), QuietBank)
    await r.until(lambda: DEPOSIT in quiet(r).asked)
    n = run(tmp_path, before_the_maze(), book(tmp_path), QuietBank)
    await n.until(n.changed)
    assert n.world.bank == SAVINGS + PURSE
    await n.until(lambda: n.world.bank == SAVINGS)
    await minutes(n, 1)
    assert n.world.bank == SAVINGS and quiet(n).asked.count(DEPOSIT) == 1


async def test_a_new_start_while_it_is_taken_out_does_not_take_it_twice(tmp_path: Path) -> None:
    r = run(tmp_path, before_the_maze(quiet=(WITHDRAW,), does=True), book(tmp_path), QuietBank)
    await r.until(lambda: WITHDRAW in quiet(r).asked)
    assert r.world.bank == SAVINGS and banked(tmp_path, r) == PURSE
    r.controller._planner = RulePlanner(book(tmp_path))
    await r.until(lambda: banked(tmp_path, r) == 0)
    await minutes(r, 1)
    assert r.world.bank == SAVINGS and quiet(r).asked.count(WITHDRAW) == 1


async def test_the_donation_is_not_saved_up_for_again(tmp_path: Path) -> None:
    def rich(world: CourseWorld) -> None:
        world.me = replace(world.me, zeny=DONATION + PURSE)

    r = run(tmp_path, rich, book(tmp_path))
    await r.until(lambda: (r.world.me.zeny or 0) < DONATION and r.world._page is None)
    donated = r.world.now_ms
    r.controller._planner = RulePlanner(book(tmp_path))
    maps: set[str | None] = set()
    await r.until(lambda: bool(maps.add(r.world.me.map) or r.world.quests))
    assert maps == {"yuno_in02"} and r.world.now_ms - donated < 60_000
    await r.until(r.changed)
    assert not (book(tmp_path).load(r.world.me.name or "") or {}).get("paid")


async def test_nor_after_a_stop_or_when_the_quest_was_put_off(tmp_path: Path) -> None:
    def rich(world: CourseWorld) -> None:
        world.me = replace(world.me, zeny=DONATION + PURSE)

    r = run(tmp_path, rich)
    await r.until(lambda: (r.world.me.zeny or 0) < DONATION and r.world._page is None)
    r.controller._planner.reset("stop")
    maps: set[str | None] = set()
    await r.until(lambda: bool(maps.add(r.world.me.map) or r.world.quests))
    assert maps == {"yuno_in02"}


# --- what an answer means --------------------------------------------------------------------------


def answer(kind: ActionKind, state: TicketState, zeny: int = 500, name: str = "a", reason: str | None = None) -> Ticket:
    args = {} if kind is LOOK else {"zeny": zeny}
    return Ticket(name, "", kind, state, args, 100, 200, reason=reason)


def test_an_answer_counts_once() -> None:
    bank = Bank()
    bank.begin(Transfer(500, 0), 100)
    for _ in range(3):
        bank.learn(answer(DEPOSIT, TicketState.CONFIRMED), 200)
    assert bank.ours == 500 and bank.moving is None
    # Of an order that had been counted before this start of the program.
    bank.learn(answer(DEPOSIT, TicketState.CONFIRMED, name="b"), 200)
    assert bank.ours == 500


def test_an_answer_after_the_balance_was_read() -> None:
    for went_through in (True, False):
        bank = Bank()
        bank.begin(Transfer(500, 0), 100)
        bank.learn(answer(DEPOSIT, TicketState.UNKNOWN), 200)
        bank.settle(went_through)
        # The client may have taken the answer to our question for the one to the deposit.
        bank.learn(answer(DEPOSIT, TicketState.CONFIRMED), 300)
        assert bank.ours == (500 if went_through else 0) and bank.moving is None


def test_what_the_client_reads_off_the_purse_is_not_an_answer() -> None:
    """Every Zeny spent since then looks to it like the deposit."""
    bank = Bank()
    bank.begin(Transfer(500, 0), 100)
    bank.learn(answer(DEPOSIT, TicketState.UNKNOWN), 200)
    bank.learn(answer(DEPOSIT, TicketState.CONFIRMED, reason="Reconciled"), 300)
    assert bank.ours == 0 and bank.moving == Transfer(500, 0)


def test_only_a_refusal_at_once_says_that_nothing_is_on_its_way() -> None:
    for states, left in (
        ((TicketState.SENT, TicketState.REJECTED), None),
        ((TicketState.SENT, TicketState.UNKNOWN, TicketState.REJECTED), Transfer(500, 0)),
    ):
        bank = Bank()
        bank.begin(Transfer(500, 0), 100)
        for state in states:
            bank.learn(answer(DEPOSIT, state), 200)
        assert bank.moving == left and bank.fails == 1


# --- the disk --------------------------------------------------------------------------------------


async def test_money_waits_for_the_disk_but_not_for_ever(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(CharacterFiles, "save", lambda *_: False)
    r = run(tmp_path, before_the_maze(), book(tmp_path), QuietBank)
    await r.until(lambda: any("寫不進去" in reason for reason in r.reasons))
    began = r.world.now_ms
    assert DEPOSIT not in quiet(r).asked
    await r.until(lambda: DEPOSIT in quiet(r).asked)
    assert PATIENCE_MS <= r.world.now_ms - began < 2 * PATIENCE_MS
    await r.until(r.changed)
    await r.until(lambda: r.world.bank == SAVINGS)


async def test_it_is_on_the_disk_before_it_is_sent(tmp_path: Path) -> None:
    keep, seen = book(tmp_path), []

    class Watched(QuietBank):
        def _begin(self, order: _Order) -> None:
            if order.intent.kind in (DEPOSIT, WITHDRAW):
                seen.append((book(tmp_path).load(self.me.name or "") or {}).get("moving"))
            super()._begin(order)

    r = run(tmp_path, before_the_maze(), keep, Watched)
    await r.until(r.changed)
    await r.until(lambda: r.world.bank == SAVINGS)
    assert seen == [{"zeny": PURSE, "balance": SAVINGS}, {"zeny": -PURSE, "balance": SAVINGS + PURSE}]
