"""The files that the player opens: the settings, the templates, the lists and the texts of the pack. Their comments are
Chinese and hold nothing that a player cannot know."""

from __future__ import annotations

import re
from pathlib import Path

import pytest
from speech import CJK, faults

from ro_agent import home
from ro_agent.config import gear_goals, manual, reference

ROOT = Path(__file__).resolve().parents[3]
PRESETS = ROOT / "presets"
#: English for people. A switched-off piece of the settings ("# goal: { max_deaths: 0 }") has no three words in a row.
_ENGLISH = re.compile(r"[A-Za-z']{2,} [A-Za-z']{2,} [A-Za-z']{2,}")
#: What a template may say besides, and why.
KNOWN = {
    "AC_OWL": "a skill may be written with the name that the game files have",
    "WH_GALESTORM": "the same",
    "ABR": "the game calls the machines of the Meister so",
    "A": "the repair kits are called so in the game",
    "B": "the same",
    "C": "the same",
    "GPS": "the button of our client is called so",
    "presets": "a folder that the player can open",
    "profiles": "the same",
    "program/ro-agent/presets": "the same",
    "control": "the same",
}
#: Skills and items of the game with a word that we ourselves would not use, or with a letter: 「P.短劍Ⅰ」.
NAMES = (
    *("為您服務", "設置用陷阱道具"),
    *{goal.name for career in gear_goals.read(PRESETS).careers.values() for goal in career.goals},
)


def _files() -> dict[str, str]:
    found = {f"templates/{name}": text for name, text in home.templates(PRESETS).items()}
    found |= {
        str(path.relative_to(PRESETS).as_posix()): path.read_text(encoding="utf-8")
        for path in sorted(PRESETS.rglob("*"))
        if path.suffix in {".yaml", ".txt"}
    }
    found["the reference"] = reference.render(PRESETS)
    found[manual.NAME] = (PRESETS / manual.NAME).read_text(encoding="utf-8")
    found["說明.txt"] = home._README
    found["設定.yaml"] = home._SETTINGS
    return found


FILES = _files()


def _told(name: str, text: str) -> list[tuple[int, str]]:
    rows = list(enumerate(text.splitlines(), 1))
    if name.endswith((".txt", ".md")):
        return rows
    return [(number, row.partition("#")[2]) for number, row in rows if "#" in row]


@pytest.mark.parametrize("name", FILES)
def test_a_template_is_chinese(name: str) -> None:
    wrong: list[str] = []
    for number, said in _told(name, FILES[name]):
        if CJK.search(said) is None:
            if _ENGLISH.search(said) is not None:
                wrong.append(f"{number}: 英文 | {said.strip()}")
            continue
        # The manual is full of examples: there only the wording is looked at, not each key.
        found = [
            fault
            for fault in faults(said, NAMES, settings=True)
            if fault.removeprefix("英文 ") not in KNOWN and not (name.endswith((".txt", ".md")) and "英文" in fault)
        ]
        if found:
            wrong.append(f"{number}: {'、'.join(found)} | {said.strip()}")
    assert not wrong, f"{name}\n" + "\n".join(wrong)
