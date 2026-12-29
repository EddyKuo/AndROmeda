#!/usr/bin/env python3
"""build_twro_text: which twRO row is whose name plate (own_rows), and which pattern comes first (most_words_first).
CTest ro_npc_plates_selftest."""

import sys

from build_twro_text import HERE, most_words_first, own_rows, plates


def main() -> int:
    kafra, notice, ghost, girl = (10, 10, "Kafra (zh)"), (29, 98, "Notice (zh)"), (97, 112, "Ghost (zh)"), (97, 112, "Girl (zh)")
    cases = [
        ("on its cell", [(10, 10, "Kafra")], [kafra], {(10, 10, "Kafra"): 0}),
        ("moved by two cells", [(11, 11, "Kafra")], [kafra], {(11, 11, "Kafra"): 0}),
        ("too far away", [(12, 12, "Kafra")], [kafra], {}),
        ("the mailbox beside the Kafra", [(10, 10, "Kafra"), (11, 10, "Mailbox")], [kafra],
         {(10, 10, "Kafra"): 0, (11, 10, "Mailbox"): None}),
        ("one NPC in two scripts", [(10, 10, "Shop"), (11, 10, "Shop 2")], [kafra], {(10, 10, "Shop"): 0, (11, 10, "Shop 2"): 0}),
        ("the neighbour has a row of its own", [(10, 12, "Joel"), (10, 9, "Zenhi")], [kafra, (10, 12, "Joel (zh)")],
         {(10, 12, "Joel"): 1, (10, 9, "Zenhi"): 0}),
        ("two rows equally near, one of them free", [(12, 10, "Child"), (10, 10, "Wickebine")], [(12, 10, "Child (zh)"), (8, 10, "W (zh)")],
         {(12, 10, "Child"): 0, (10, 10, "Wickebine"): 1}),
        ("two rows on one cell", [(96, 112, "Fragile Woman")], [ghost, girl], {(96, 112, "Fragile Woman"): 0}),
        ("nobody nearer: left to npc_plates.tsv", [(29, 95, "Runane")], [notice], {(29, 95, "Runane"): 0}),
    ]
    bad = [f"{what}: {got}, wanted {wanted}" for what, standing, rows, wanted in cases if (got := own_rows(standing, rows, 3)) != wanted]
    general, special, exact, twin = "say\t[{*}]\\nI am {*}.\tA", "say\t[{*}]\\nI am sorry, {*}.\tB", "say\tI am here.\tC", "say\t[{*}]\\nI am sorry; {*}.\tD"
    if (got := most_words_first([general, exact, special, twin])) != [special, exact, twin, general]:
        bad.append(f"patterns: {got}")
    ours = plates(HERE + "/tables")
    if ours.get(("moc_para01", 29, 95, "Runane")) != "魯那茵":
        bad.append("npc_plates.tsv: Runane")
    print("\n".join(bad) or f"{len(cases)} cases, {len(ours)} plates: OK")
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main())
