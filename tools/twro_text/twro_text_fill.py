#!/usr/bin/env python3
"""Fills the Chinese cell of rows in a tools/twro_text/tables/*.tsv file from a pairs file.

Translators write their work as pairs instead of editing the table by hand,
so the English cell (the key the client matches) is never touched:

  PAIRS.tsv   English <TAB> Chinese      one pair per line, exactly the
                                         English cell of the row (with its
                                         {*}, \\n and ^RRGGBB as written)
              for mob_names.tsv: id <TAB> Chinese

Rows whose English matches get the Chinese (replacing what was there);
pairs that match no row are listed. Then run tools/twro_text/twro_text_check.py.

usage: twro_text_fill.py FILE.tsv PAIRS.tsv
"""

from __future__ import annotations

import sys

sys.stdout.reconfigure(encoding="utf-8", errors="replace")


def main():
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    table, pairs_path = sys.argv[1], sys.argv[2]
    pairs: dict[str, str] = {}
    for n, line in enumerate(open(pairs_path, encoding="utf-8-sig"), 1):
        line = line.rstrip("\r\n")
        if not line or line.startswith("#"):
            continue
        cells = line.split("\t")
        if len(cells) != 2:
            print(f"{pairs_path}:{n}: needs English<TAB>Chinese, has {len(cells)} cells")
            continue
        pairs[cells[0]] = cells[1]
    used, filled = set(), 0
    out = []
    for line in open(table, encoding="utf-8"):
        line = line.rstrip("\r\n")
        cells = line.split("\t")
        if line.startswith("#") or len(cells) < 3:
            out.append(line)
            continue
        key = cells[1]
        if key in pairs:
            cells[-1] = pairs[key]
            used.add(key)
            filled += 1
            line = "\t".join(cells)
        out.append(line)
    with open(table, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(out) + "\n")
    unmatched = [k for k in pairs if k not in used]
    for k in unmatched[:30]:
        print(f"no row for: {k[:100]}")
    print(f"{table}: {filled} rows filled, {len(unmatched)} pairs matched no row")


if __name__ == "__main__":
    main()
