"""範本/怎麼寫設定.md: the manual for 設定.yaml, made from the one in the docs, for players who have only the program.

    uv run python -m ro_agent.config.manual          write it
    uv run python -m ro_agent.config.manual --check  only tell whether it is up to date

Change docs/1-guide/12-agent-leveling/12f-how-to-write-yaml.md, never the copy. The two marks of a chapter that tells of
something still being built stay out of the player's copy, with all that stands between them:

    <!-- soon: name -->
    <!-- /soon -->
"""

from __future__ import annotations

import argparse
import re
from pathlib import Path

NAME = "怎麼寫設定.md"
SOURCE = "docs/1-guide/12-agent-leveling/12f-how-to-write-yaml.md"
_PROGRAM = Path(__file__).parents[3]
DOC, COPY = _PROGRAM.parent / SOURCE, _PROGRAM / "presets" / NAME

_SOON = re.compile(r"^<!-- soon: .*? -->\n.*?^<!-- /soon -->\n", re.DOTALL | re.MULTILINE)
# A block of code is kept as it is: [甲](乙) in there would be no link.
_BLOCK = re.compile(r"^```.*?^```$", re.DOTALL | re.MULTILINE)
_HERE = re.compile(r"\[([^\]\n]+)\]\(#[^)\s]+\)")
# With the sentence that it stands in, which says nothing without it.
_ELSEWHERE = re.compile(r"[^。|\n]*\[[^\]\n]+\]\([^#)\s][^)\s]*\)[^。|\n]*。")
_KIND = re.compile(r"^```yaml \w+$", re.MULTILINE)


def for_players(text: str) -> str:
    """Without links, for it is read in Notepad, and without what is said of other docs, for those are not there."""
    text = re.sub(r"^# \w+ ", "# ", _SOON.sub("", text), count=1)
    # The way back to the index of the docs.
    text = re.sub(r"\n\[回 [^\n]*\n*\Z", "", text)
    blocks = _BLOCK.findall(text)
    parts = [_HERE.sub(r"\1", _ELSEWHERE.sub("", part)) for part in _BLOCK.split(text)]
    whole = "".join(part + block for part, block in zip(parts, [*blocks, ""], strict=True))
    return _KIND.sub("```yaml", whole).rstrip("\n") + "\n"


def render() -> str:
    return for_players(DOC.read_text(encoding="utf-8"))


def stale() -> bool:
    return not COPY.is_file() or COPY.read_text(encoding="utf-8") != render()


def main() -> int:
    parser = argparse.ArgumentParser(description=f"Writes presets/{NAME}")
    parser.add_argument("--check", action="store_true")
    if parser.parse_args().check:
        print("stale" if (wrong := stale()) else "up to date")
        return 1 if wrong else 0
    COPY.write_text(render(), encoding="utf-8", newline="\n")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
