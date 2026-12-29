"""What does not change within one look is reckoned once: the first who asks has the work, all others get its answer.

It lies in the Situation and is thrown away with it, so nothing is out of date on the next frame. Within a look the
frame and the settings stay, but a step may write into the memory before the next step asks. A fact that reads such a
thing names it in ``may_change``, with who writes it, and is reckoned anew when it is another one.

The answer is shared: nobody may change it. tests/unit/town/facts_guard.py has each answer reckoned anew and compares:
a thing that was not named shows there.
"""

from __future__ import annotations

from collections.abc import Callable
from functools import wraps
from typing import cast

from ro_agent.behavior.situation import Situation


def _nothing(s: Situation) -> tuple[object, ...]:
    return ()


def once_a_look[T](
    may_change: Callable[[Situation], tuple[object, ...]] = _nothing,
) -> Callable[[Callable[[Situation], T]], Callable[[Situation], T]]:
    def of(reckon: Callable[[Situation], T]) -> Callable[[Situation], T]:
        @wraps(reckon)
        def ask(s: Situation) -> T:
            now = may_change(s)
            found = s.known.get(reckon)
            if found is None or found[0] != now:
                found = s.known[reckon] = now, reckon(s)
            return cast(T, found[1])

        return ask

    return of
