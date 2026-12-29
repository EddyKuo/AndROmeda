"""``job_change: 盧恩騎士`` written out: every job on the way there, in the merged tree before it is checked (265 §5.8).

A job made here keeps the place of the line that it is for, so that a mistake is told there. The names become the ones
we use ourselves (rules.job_tree), whatever the player calls the job.
"""

from __future__ import annotations

from ro_agent.config.tree import Entry, Map, Node, Scalar, Seq, chapter, plain, step, with_entry
from ro_agent.rules import job_tree

KEY = "job_change"


def write_out(merged: Map) -> Map:
    config = chapter(merged, "config")
    entry = config.entries.get(KEY)
    if entry is None:
        return merged
    # Only the shape: each file has been checked already.
    value = entry.value
    items = value.items if isinstance(value, Seq) else [value] if _text(value) else []
    rows = [_row(item) for item in items]
    written: list[Node] = []
    for name, index in job_tree.filled([(_word(row, "to"), bool(_word(row, "from_job"))) for row in rows]):
        row = rows[index]
        to = Entry(row.at, Scalar(name, row.at), "to")
        own = name == job_tree.official(_word(row, "to"))
        written.append(Map({**row.entries, "to": to} if own else {"to": to}, row.at))
    return with_entry(merged, "config", with_entry(config, KEY, Seq(written, entry.value.at)))


def _row(item: Node) -> Map:
    return item if isinstance(item, Map) else Map({"to": Entry(item.at, item, "to")}, item.at)


def _word(row: Map, name: str) -> str:
    found = step(row, name)
    return _text(found[0]) if found is not None else ""


def _text(node: Node) -> str:
    value = plain(node)
    return "" if value is None else str(value).strip()
