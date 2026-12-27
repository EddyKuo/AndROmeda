"""One JSON object a line, UTF-8, ended by LF (266 §1)."""

from __future__ import annotations

import json
import math
from typing import Any, Final

REQUEST_BYTES: Final = 65_536
RESPONSE_BYTES: Final = 1_048_576


class BadLine(ValueError):
    """Not a message of this protocol. The text never quotes the line: a token could be in it."""


def encode(message: dict[str, Any], limit: int = REQUEST_BYTES) -> bytes:
    """With its LF. Raises BadLine when it is longer than ``limit``, or holds a value JSON does not have."""
    try:
        line = json.dumps(message, ensure_ascii=False, allow_nan=False, separators=(",", ":")).encode()
    except (ValueError, TypeError, RecursionError) as error:
        raise BadLine(f"message cannot be written as JSON ({type(error).__name__})") from None
    if len(line) > limit:
        raise BadLine(f"message of {len(line)} bytes, the limit is {limit}")
    return line + b"\n"


def decode(line: bytes, limit: int = RESPONSE_BYTES) -> dict[str, Any]:
    """``line`` with or without its LF."""
    line = line.removesuffix(b"\n")
    if len(line) > limit:
        raise BadLine(f"line of {len(line)} bytes, the limit is {limit}")
    try:
        # Not strict: the server cuts long names at a byte, and a client before 2026-12-26 passes half a character on.
        value = json.loads(
            line.decode("utf-8", "replace"), object_pairs_hook=_object, parse_constant=_no_constant, parse_float=_finite
        )
    except BadLine:
        raise
    except (ValueError, RecursionError) as error:
        raise BadLine(f"not a JSON object ({type(error).__name__})") from None
    if not isinstance(value, dict):
        raise BadLine("not a JSON object")
    return value


def _object(pairs: list[tuple[str, Any]]) -> dict[str, Any]:
    found = dict(pairs)
    if len(found) != len(pairs):
        raise BadLine("the same key twice")
    return found


def _no_constant(_: str) -> Any:
    raise BadLine("a number that is not finite")


def _finite(text: str) -> float:
    value = float(text)
    if not math.isfinite(value):
        raise BadLine("a number that is not finite")
    return value
