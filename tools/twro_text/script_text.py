"""The text of an NPC script as the player gets to read it.

rathena's scripts are English in ASCII or UTF-8, but some that came from Korea
keep signs in EUC-KR: "Mansion Manager α", "▶ Storage 1", the talk of the
Sapha ("⊂∑∀ ∠ ∫∝∝"). The server sends those bytes as they are, and ro_core
reads a text that is not UTF-8 as CP949 (readable_text, ro_core/src/protocol.cpp).
The tables must be read the same way, or their English never meets the server's.
"""

from __future__ import annotations


def decode(line: bytes) -> str:
    for encoding in ("utf-8", "cp949"):
        try:
            return line.decode(encoding)
        except UnicodeDecodeError:
            pass
    return line.decode("latin-1")  # "Señorita"


def read(path) -> str:
    """The whole file, line by line: one line in EUC-KR does not spoil the others."""
    with open(path, "rb") as f:
        return "\n".join(decode(line) for line in f.read().replace(b"\r\n", b"\n").split(b"\n"))
