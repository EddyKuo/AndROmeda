#!/usr/bin/env python3
"""Every number that is written into the thinking of ro-agent (``behavior/`` and ``rules/``), by why it is no setting.

What a player might want otherwise belongs into ``config/models.py`` (265 §5.24, §5.37). The others are of these kinds;
what fits none of them is listed as 還沒分類, and is to be made a setting or given its place below.

    python tools/datagen/list_agent_numbers.py          # how many of each kind
    python tools/datagen/list_agent_numbers.py --all    # each of them with its remark
"""

from __future__ import annotations

import argparse
import ast
import io
import re
import sys
from collections.abc import Iterator
from pathlib import Path
from typing import NamedTuple

SOURCE = Path(__file__).resolve().parents[2] / "ro_agent" / "src" / "ro_agent"
WAITS, AGAIN, DATA, PLACES, QUESTS, RECKONED, BATCHES, DETAILS, OPEN = KINDS = (
    "等待時間",
    "重試次數",
    "遊戲資料和伺服器規則",
    "距離和走法",
    "任務的步驟",
    "估算用的係數",
    "一次做多少、記多少",
    "細部判斷",
    "還沒分類",
)
#: By the name of the constant, the first that fits.
NAMES = (
    (WAITS, r"_MS$|_SEC$|^(MINUTE|HOUR|DAY)$|^SET_OFF|_MIN$|_H$|^(MINUTES|MARGIN_MS)$"),
    (
        AGAIN,
        r"TRIES|REFUS|MISSES|VISITS|FAIL|TURNS|TALKS|HALVINGS|GIVEN_UP|_OFTEN|VAIN|IN_VAIN|SHORT$|ASKED|SOLD_OUT"
        r"|UNHEARD|UNANSWERED|MENUS|PAGES|ROUNDS|FLIGHTS|PUT_OFF|SENT_BACK|FALLS|TRIPS|LOADS|FILLS|LET_IN|BACK$",
    ),
    (
        PLACES,
        r"CELLS|REACH|STRIDE|BESIDE|^NEAR|NEAR$|SIGHT|^STEP|SLANT|WAYS|SPOTS|_Y$|NUDGE|LEAP|ASTRAY|STRAY|EARLY"
        r"|FAR|SLACK|PLACE|SEAT|ANYWHERE|STRIP|PACING|THERE$|HALL|DOORS|LONG_|TRAIL|MARGIN$|LAST_STEPS|ROAMED|DIAGONAL",
    ),
)
#: By the file, for what its name does not tell.
FILES = (
    # Ids of skills, states, items and monsters.
    (
        DATA,
        r"^behavior/(companions|groups|hiding|mech|mounts|needs|spell_fist|targets|wishes|mild_wind)\."
        r"|^behavior/town/(drinker|lessons|looks|magnify|pushcart|state|steeds)\.",
    ),
    (QUESTS, r"^behavior/(job_quest/|voyage|hatred|raising)"),
    (
        RECKONED,
        r"^rules/(grounds|potions|refining|boost_worth|food|arrows|blows|damage)\.|^behavior/(ground_risk|earning"
        r"|balance|town/(balance|pace|potions|gear_goals|forge|brewing|blue_herbs|pharmacist|food|outfitting|goods|why_go))",
    ),
    (DATA, r"^rules/"),
)
#: What the names and the files do not tell.
ONES = {
    f"behavior/{file}.py:{name}": kind
    for kind, rows in {
        DATA: """
            close_up SHIELD
            combat SPHERES_BY_LEVEL ICE_WALL
            company CREATE_LEVEL
            escape TELEPORT
            growth FOURTH_SKILLS
            memory HAND_SLOTS FIRE_WALL
            outfit ENCHANTED SERIES
            situation BOW_ZENY FIST FIST_ON TURNING_TO_STONE SILENCED LEFT_HAND
            steal STEAL MUG
            monsters FULL_THREAT
            town/brews SIGNED
            town/buying MOST_AT_ONCE
            town/cards ONE_SIDE
            town/errands KAFRAS
            town/far_arrows ROOM
            town/travel SAVE_LEVEL
            town/wing_shops WEIGHT
        """,
        AGAIN: """
            memory HEALED_TIMES
        """,
        BATCHES: """
            growth MOST_AT_ONCE MANY
            memory CASTS_KEPT
            planner SWITCH_FRAMES
            recovery NAMED
            town/trip NOTES_SHOWN
            town/state REMEMBERED
        """,
        DETAILS: """
            cart MOST_WEIGHT_PCT LOW_PART
            close_up ON_OUR_HEELS MOST_AROUND
            combat IDLE_CASTS AT_HAND FEW_BLOWS
            company ARRIVES
            escape CROWD_OF_TWO NOT_KNOWN NEARLY_DEAD
            memory BROKEN_CASTS BLOCKED_STEPS
            mend FEW_POTIONS_ZENY
            movement MAX_REGROUPS
            recovery ENOUGH_POTIONS
            setbacks ENOUGH_ZENY
            situation FEW_POTIONS SKILLED UNSKILLED_BASE FEW_WINGS
            town/across KEPT
            town/arrows HARDER ORE_FACTOR
            town/barrow FULL_PCT
            town/brews FULL_PCT
            town/buying POOR_ZENY
            town/errands FETCH_FIRST_PCT
            town/fly_on KEEP
            town/goods INSTANCE_TIMES LEAST_WEIGHT
            town/wing_shops SPARE_ZENY
        """,
    }.items()
    for row in rows.split("\n")
    if row.strip()
    for file, *names in [row.split()]
    for name in names
}


class Number(NamedTuple):
    file: str
    line: int
    name: str
    value: str
    remark: str


def is_number(node: ast.expr) -> bool:
    match node:
        case ast.UnaryOp(operand=inner):
            return is_number(inner)
        case ast.Constant(value=value):
            return isinstance(value, int | float) and not isinstance(value, bool)
        case ast.BinOp(left=left, right=right):
            return is_number(left) and is_number(right)
        case ast.Tuple(elts=parts):
            return bool(parts) and all(map(is_number, parts))
        case ast.Dict(values=parts):
            return 0 < len(parts) <= 12 and all(map(is_number, parts))
    return False


def numbers(source: Path) -> Iterator[Number]:
    for path in sorted([*(source / "behavior").rglob("*.py"), *(source / "rules").rglob("*.py")]):
        text, file = path.read_text(encoding="utf-8"), path.relative_to(source).as_posix()
        rows = text.splitlines()
        for node in ast.parse(text).body:
            if isinstance(node, ast.Assign):
                target, value = node.targets[0], node.value
            elif isinstance(node, ast.AnnAssign) and node.value is not None:
                target, value = node.target, node.value
            else:
                continue
            if not is_number(value):
                continue
            above, at = list[str](), node.lineno - 2
            while at >= 0 and rows[at].startswith("#"):
                above.insert(0, rows[at].lstrip("#: "))
                at -= 1
            # ``A, B = 1, 2`` is two of them.
            names = target.elts if isinstance(target, ast.Tuple) else [target]
            values = (
                value.elts if isinstance(target, ast.Tuple) and isinstance(value, ast.Tuple) else [value] * len(names)
            )
            for name, one in zip(names, values, strict=True):
                yield Number(file, node.lineno, ast.unparse(name), ast.unparse(one), " ".join(above))


def kind_of(number: Number) -> str:
    if (known := ONES.get(f"{number.file}:{number.name}") or ONES.get(number.file)) is not None:
        return known
    by_name = next((kind for kind, words in NAMES if re.search(words, number.name)), None)
    by_file = next((kind for kind, words in FILES if re.search(words, number.file)), None)
    if number.file.startswith("rules/") and by_name != WAITS:
        return by_file or DATA
    return by_name or by_file or OPEN


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0] if __doc__ else "")
    parser.add_argument("--all", action="store_true", help="each of them, with the remark above it")
    parser.add_argument("--open", action="store_true", help="only those that have no place yet")
    options = parser.parse_args()
    if isinstance(sys.stdout, io.TextIOWrapper):
        sys.stdout.reconfigure(encoding="utf-8")
    found = [(kind_of(number), number) for number in numbers(SOURCE)]
    for kind in KINDS:
        rows = [number for this, number in found if this == kind]
        print(f"{kind}：{len(rows)}")
        if options.all or (options.open and kind == OPEN):
            for number in rows:
                print(f"  {number.file}:{number.line} {number.name} = {number.value[:60]}　{number.remark[:140]}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
