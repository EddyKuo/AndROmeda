"""The lock of the archive in the laboratory of Einbroch (npc/quests/quests_airship.txt) and the screen on the fourth
floor of Thanatos Tower (npc/quests/thana_quest.txt): three different digits from 1 to 9, five tries, and after each it
says how many digits stand right and how many are in the wrong place.

Asking what divides the numbers that are left into the most groups opens it at 447 of the 504 numbers within the five
tries. The lock takes a new number for the next visit.
"""

from __future__ import annotations

import re
from itertools import permutations

# ``value`` of an input of a step: worked out here.
GUESS = "<guess>"
ALL = tuple(permutations(range(1, 10), 3))
FIRST, LAST_TRY = (1, 2, 3), 5
# What was typed in, or one of the two counts that are shown for it. The same in every language: ``1 - 2 - 3`` at the
# one, ``1, 2, 3`` or ``1、2、3`` at the other.
SHOWN = re.compile(r"(\d) ?[-,、] ?(\d) ?[-,、] ?(\d)|[:：]\s*(\d)(?!\d| ?[-,、])")
COUNTS, FEW = 2, 2


def compare(code: tuple[int, ...], guess: tuple[int, ...]) -> tuple[int, int]:
    right = sum(a == b for a, b in zip(code, guess, strict=True))
    return right, len({*code} & {*guess}) - right


def tries(heard: str) -> dict[tuple[int, ...], tuple[int, int]]:
    """What was typed in during this talk, and the answer to each."""
    found: dict[tuple[int, ...], tuple[int, int]] = {}
    guess: tuple[int, ...] | None = None
    counts: list[int] = []
    for match in SHOWN.finditer(heard):
        if match[1]:
            guess, counts = tuple(int(digit) for digit in match.groups()[:3]), []
            continue
        counts.append(int(match[4]))
        if guess is not None and len(counts) == COUNTS:
            found[guess] = counts[0], counts[1]
    return found


def next_guess(heard: str) -> int:
    known = tries(heard)
    left = [code for code in ALL if all(compare(code, guess) == said for guess, said in known.items())]
    if not known or not left:
        best = FIRST
    elif len(left) <= FEW or len(known) >= LAST_TRY - 1:
        best = left[0]
    else:
        # One of them, if it divides as well as any other.
        best = max(ALL, key=lambda guess: (len({compare(code, guess) for code in left}), guess in left))
    return int("".join(map(str, best)))
