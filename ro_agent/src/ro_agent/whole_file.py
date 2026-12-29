"""Puts a file in place as a whole: who reads it finds the old text or the new one, never half of it and never none."""

from __future__ import annotations

import contextlib
import os
import re
import time
from pathlib import Path

from ro_agent.config.private_file import create_private, is_private

# A half made file as old as this belongs to a program that was ended in the middle.
LEFT_BEHIND_SEC = 60


def write_whole(path: Path, text: str, *, private: bool | None = None, newline: str = "\n") -> None:
    """``private``: only this user of the computer can read it, from the first moment on. None: if it is so now.

    Raises OSError: then the old file is there as it was, and nothing else is."""
    path.parent.mkdir(parents=True, exist_ok=True)
    if private is None:
        private = _is_private_now(path)
    new = path.with_name(f"{path.name}.{os.getpid()}.tmp")
    try:
        new.unlink(missing_ok=True)
        if private:
            create_private(new)
        with new.open("w", encoding="utf-8", newline=newline) as file:
            file.write(text)
            file.flush()
            # Else the name can be on the disk before the text, and a power cut leaves an empty file.
            os.fsync(file.fileno())
        new.replace(path)
    finally:
        # It may hold a password.
        with contextlib.suppress(OSError):
            new.unlink(missing_ok=True)


def sweep(path: Path) -> None:
    """Takes away the half made files that programs which were ended in the middle have left beside this one."""
    # The second kind is from before 2026-12-28.
    ours = re.compile(rf"{re.escape(path.name)}\.\d+\.tmp|\.{re.escape(path.name)}\.\d+")
    with contextlib.suppress(OSError):
        for left in path.parent.iterdir():
            if ours.fullmatch(left.name) and time.time() - left.stat().st_mtime > LEFT_BEHIND_SEC:
                left.unlink()


def _is_private_now(path: Path) -> bool:
    try:
        return is_private(path)
    except FileNotFoundError:
        return False
    except OSError:
        # Nobody can tell, so it is not opened to others.
        return True
