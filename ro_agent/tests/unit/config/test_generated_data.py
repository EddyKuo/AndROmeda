"""The files that tools/datagen/build_agent_*.py make are as new as what they are made from. By the notes that the
generators leave (agent_stamps.json), so neither rAthena nor the tables in build/ are needed.

Not seen here: a change of the tables in build/ (names out of the game files, agent_catalog.tsv) and local changes
inside of upstream/rathena. ``python tools/datagen/check_agent_data.py`` makes everything anew and sees those too."""

from __future__ import annotations

import importlib.util
import re
import shutil
import subprocess
import sys
from pathlib import Path
from types import ModuleType

import pytest

ROOT = Path(__file__).parents[4]
DATAGEN = ROOT / "tools" / "datagen"
GENERATORS = sorted(DATAGEN.glob("build_agent_*.py"))
# Not in Git: made for the client, into build/.
CATALOG = "build_agent_catalog.py"

pytestmark = pytest.mark.skipif(not GENERATORS, reason="ro_agent stands without the rest of the repository")


@pytest.fixture(scope="module")
def stamps() -> ModuleType:
    spec = importlib.util.spec_from_file_location("agent_stamps", DATAGEN / "agent_stamps.py")
    assert spec is not None and spec.loader is not None
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def test_no_generated_file_is_stale(stamps: ModuleType) -> None:
    found = stamps.at_once(stamps.stale(stamps.read_stamps()))
    told = "\n".join(f"  {generator}: {'; '.join(why[:5])}" for generator, why in found.items())
    assert not found, f"run `python tools/datagen/check_agent_data.py --fix`, it runs these again:\n{told}"


def test_every_generator_leaves_its_notes(stamps: ModuleType) -> None:
    assert set(stamps.read_stamps()) == {path.name for path in GENERATORS} - {CATALOG}


def test_what_is_stale_is_told(stamps: ModuleType, tmp_path: Path) -> None:
    files = {"hand/a.yaml": b"one\r\n", "hand/b.yaml": b"two\n", "made.json": b"{}\n"}
    for name, text in files.items():
        (tmp_path / name).parent.mkdir(exist_ok=True)
        (tmp_path / name).write_bytes(text)
    sources = {name: stamps.digest(files[name]) for name in ("hand/a.yaml", "hand/b.yaml")}
    note = {
        "rathena": "abc",
        "folders": ["hand/*.yaml"],
        "from": sources,
        "made": {"made.json": stamps.digest(files["made.json"])},
    }
    notes = {"build_x.py": note}
    assert stamps.stale(notes, tmp_path) == {}
    # Another computer, other line ends.
    (tmp_path / "hand/a.yaml").write_bytes(b"one\n")
    assert stamps.stale(notes, tmp_path) == {}
    (tmp_path / "hand/a.yaml").write_bytes(b"One\n")
    (tmp_path / "hand/b.yaml").unlink()
    (tmp_path / "hand/c.yaml").write_bytes(b"three\n")
    (tmp_path / "made.json").write_bytes(b"[]\n")
    assert stamps.stale(notes, tmp_path) == {
        "build_x.py": [
            "hand/a.yaml is changed",
            "hand/b.yaml is gone",
            "hand/c.yaml is new",
            "made.json is not what the generator wrote",
        ]
    }


def test_who_imports_a_table_is_stale_when_its_numbers_change(stamps: ModuleType, tmp_path: Path) -> None:
    """The module that names the columns stays the same: the numbers are in the JSON beside it."""
    module, numbers = "rules/gear_table.py", "rules/tables/gear.json"
    (tmp_path / "rules/tables").mkdir(parents=True)
    (tmp_path / module).write_bytes(b"GEAR = 1\n")
    (tmp_path / numbers).write_bytes(b"[1]\n")
    sources = {name: stamps.digest((tmp_path / name).read_bytes()) for name in (module, numbers)}
    note = {"rathena": "abc", "folders": [], "from": sources, "made": {}}
    assert stamps.stale({"build_x.py": note}, tmp_path) == {}
    # Noted when the module still held the numbers itself.
    older = {**note, "from": {module: sources[module]}}
    assert stamps.stale({"build_x.py": older}, tmp_path) == {"build_x.py": [f"{numbers} is new"]}
    (tmp_path / numbers).write_bytes(b"[2]\n")
    assert stamps.stale({"build_x.py": note}, tmp_path) == {"build_x.py": [f"{numbers} is changed"]}


def test_estimates_may_be_older_than_their_sources_but_not_changed_by_hand(stamps: ModuleType) -> None:
    late = next(iter(stamps.LATER))
    by_hand = f"presets/x.json {stamps.BY_HAND}"
    found = {late: ["routes/x.yaml is changed", by_hand], "build_x.py": ["routes/x.yaml is changed"]}
    assert stamps.at_once(found) == {late: [by_hand], "build_x.py": ["routes/x.yaml is changed"]}
    assert stamps.at_once({late: ["routes/x.yaml is changed"]}) == {}


@pytest.mark.parametrize("path", GENERATORS, ids=lambda path: path.stem.removeprefix("build_agent_"))
def test_the_command_in_the_help_can_work(path: Path) -> None:
    text = path.read_text(encoding="utf-8")
    commands = re.findall(rf"^.*{path.name} --rathena.*$", text.split('"""')[1], re.MULTILINE)
    assert commands, "the help says how to run it"
    # The only one of the tables that is not installed into dist/.
    tables = "build" if '"skill_list.tsv"' in text else "dist/data/tables"
    # Those of the quests have their options from build_agent_jobs.generate.
    takes_tables = '"--tables"' in text or "generate(__doc__" in text
    for command in commands:
        named = re.search(r"--tables (\S+)", command)
        assert (named is not None) is takes_tables, command
        assert named is None or named[1] == tables, command


@pytest.mark.skipif(shutil.which("git") is None, reason="no git")
def test_a_catalog_without_the_names_of_the_skills_is_not_made(tmp_path: Path) -> None:
    done = subprocess.run(
        [sys.executable, str(DATAGEN / CATALOG), "--rathena", str(tmp_path), "--tables", str(tmp_path)],
        capture_output=True,
        text=True,
        encoding="utf-8",
    )
    assert done.returncode != 0 and not done.stdout
    assert "skill_list.tsv" in done.stderr
