"""The party: a row for each friend, and two or three beside each other when there are more than rows."""

from __future__ import annotations

from rich.cells import cell_len
from textual.content import Content

from ro_agent.engine.types import PartyMember
from ro_agent.engine.view import DashboardView
from ro_agent.rules import job_names, map_names
from ro_agent.ui.draw import BAD, GOOD, MAIN, SOFT, WARN, bar, head, number, pad, percent, right, row, rows
from ro_agent.ui.text import UNKNOWN, clean

#: Narrower than this a member says nothing any more.
LEAST = 18


def others(view: DashboardView) -> tuple[PartyMember, ...]:
    """Those besides us. We have a card of our own."""
    party = None if view.live is None else view.live.party
    return tuple(member for member in party or () if not member.is_self)


def health(now: int | None, top: int | None) -> str:
    share = 100 if now is None or not top else now * 100 // top
    return BAD if share < 25 else WARN if share < 50 else GOOD


def party(view: DashboardView, width: int, height: int) -> Content:
    friends = others(view)
    here = sum(1 for member in friends if _far(view, member) is not None)
    title = head(f"隊伍　{len(friends) + 1} 人", width, f"{here} 人在同一張地圖")
    room, space = max(1, height - 1), width - 2
    columns = min(max(1, -(-len(friends) // room)), max(1, space // LEAST))
    shown = friends
    if len(friends) > columns * room:
        shown = friends[: columns * room - 1]
    cell = (space - 2 * (columns - 1)) // columns
    cells = [member_row(view, member, cell) for member in shown]
    if more := len(friends) - len(shown):
        cells.append(row((pad(f"另 {more} 人", cell), SOFT)))
    deep = -(-len(cells) // columns)
    return rows([title, *(Content("  ").join(cells[at::deep]).pad_left(1) for at in range(deep if cells else 0))])


def _far(view: DashboardView, member: PartyMember) -> int | None:
    """In cells; None: not on our map, or not known."""
    at, me = member.cell, view.self
    if member.online is False or at is None or me.cell is None or member.map not in (None, me.map):
        return None
    return max(abs(at[0] - me.cell[0]), abs(at[1] - me.cell[1]))


def _where(view: DashboardView, member: PartyMember) -> str:
    if (far := _far(view, member)) is not None:
        return f"{far} 格"
    if member.online is False or member.map is None:
        return ""
    return "同地圖" if member.map == view.self.map else map_names.name(member.map) or member.map


def member_row(view: DashboardView, member: PartyMember, width: int) -> Content:
    """Mark, job, name, HP, how far. What matters least goes first when it gets narrow."""
    job = 0 if width < 36 else 8 if width < 48 else 11
    where = 0 if width < 26 else 7 if width < 36 else 8 if width < 56 else 12
    level, numbers = 6 if width >= 60 else 0, 17 if width >= 80 else 0
    name = min(16, max(8, (width - 2 - job - where - 5) // 2))
    gauge = width - 2 - job - level - name - 1 - 5 - numbers - where
    lost = member.online is False
    found = [
        ("◆ " if member.leader else "  ", MAIN),
        (pad(job_names.name(member.job_id), job - 1) + " " if job else "", SOFT),
        (pad(f"Lv {member.level}" if member.level else "", level), SOFT),
        (f"{pad(clean(member.name), name)} ", SOFT if lost else "bold"),
    ]
    if lost or member.alive is False:
        found.append((pad("離線" if lost else "倒地", gauge + 5 + numbers), SOFT if lost else f"bold {BAD}"))
        gauges = Content("")
    else:
        share = percent(member.hp, member.max_hp)
        told = f"  {number(member.hp)} / {number(member.max_hp)}" if share != UNKNOWN else ""
        gauges = Content.assemble(
            bar(member.hp, member.max_hp, gauge, health(member.hp, member.max_hp)),
            (right(share, 5), "bold" if share != UNKNOWN else SOFT),
            (pad(told, numbers), SOFT),
        )
    at = _where(view, member)
    if cell_len(at) >= where:
        at = pad(at, where - 1) if where else ""
    return Content.assemble(*found, gauges, (right(at, where), SOFT))
