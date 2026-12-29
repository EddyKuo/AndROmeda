"""A file is replaced as a whole, and nothing of it stays behind or is opened to others."""

from __future__ import annotations

import os
from pathlib import Path

import pytest

from ro_agent import whole_file
from ro_agent.config.private_file import is_private
from ro_agent.whole_file import sweep, write_whole


def names(folder: Path) -> list[str]:
    return sorted(path.name for path in folder.iterdir())


def test_the_text_is_there_with_its_line_ends(tmp_path: Path) -> None:
    file = tmp_path / "資料 夾" / "a.yaml"
    write_whole(file, "一\n二\n")
    write_whole(file, "三\n四\n", newline="\r\n")
    assert file.read_bytes() == "三\r\n四\r\n".encode() and names(file.parent) == ["a.yaml"]


@pytest.mark.parametrize("private", [True, False])
def test_a_file_in_use_stays_as_it_was_and_alone(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch, private: bool
) -> None:
    file = tmp_path / "a.yaml"
    write_whole(file, "old", private=private)

    def in_use(self: Path, target: Path) -> Path:
        # What an editor or a virus scanner brings about that has the file open.
        assert is_private(self) == private and self.read_text(encoding="utf-8") == "hunter2"
        raise PermissionError(13, "in use")

    monkeypatch.setattr(Path, "replace", in_use)
    with pytest.raises(PermissionError):
        write_whole(file, "hunter2", private=private)
    assert file.read_text(encoding="utf-8") == "old" and names(tmp_path) == ["a.yaml"]


def test_what_is_private_stays_so(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    file, other = tmp_path / "a.yaml", tmp_path / "b.yaml"
    write_whole(file, "1", private=True)
    write_whole(file, "2")
    write_whole(other, "1")
    assert is_private(file) and not is_private(other)

    def cannot_tell(path: Path) -> bool:
        raise PermissionError(5, "no")

    monkeypatch.setattr(whole_file, "is_private", cannot_tell)
    write_whole(other, "2")
    assert is_private(other)


def test_what_a_program_left_that_was_ended_is_swept_away(tmp_path: Path) -> None:
    for name in ("a.yaml", "a.yaml.12.tmp", ".a.yaml.13", "a.yaml.99.tmp", "a.yaml.2026", "b.yaml.12.tmp"):
        (tmp_path / name).touch()
        if "99" not in name:
            os.utime(tmp_path / name, (1, 1))
    sweep(tmp_path / "a.yaml")
    # 99 is just being written, and the rest is the player's.
    assert names(tmp_path) == ["a.yaml", "a.yaml.2026", "a.yaml.99.tmp", "b.yaml.12.tmp"]
