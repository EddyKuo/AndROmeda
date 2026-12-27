"""The last level of a job, told by the experience that the game shows for the next one."""

from __future__ import annotations

NEVER = 99_999_999


def is_last(exp_next: int | None) -> bool:
    """The table ends in a number of nothing but nines (rathena db/re/job_exp.yml)."""
    return exp_next is not None and exp_next >= NEVER and set(str(exp_next)) == {"9"}
