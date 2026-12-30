"""Who can wear a piece of gear, by his job and level."""

from __future__ import annotations

from ro_agent.rules.gear_table import LINE_OF, LINES, Gear
from ro_agent.rules.job_forms import form_of


def suits(gear: Gear, job_id: int | None, level: int | None, *, later: bool = False) -> bool:
    """``later``: also what asks for a higher level than ours."""
    line = None if job_id is None else LINE_OF.get(job_id)
    if job_id is None or line is None or level is None or not can_wear(gear, line) or gear.own == 2:
        return False
    if gear.classes and not gear.classes & form_of(job_id):
        # Of a fourth job, say, and we are not there yet; whether it is for later, no number of a level tells.
        return False
    return (later or gear.level <= level) and (not gear.until or level <= gear.until)


def can_wear(gear: Gear, line: str) -> bool:
    return bool(gear.wearers >> LINES.index(line) & 1)
