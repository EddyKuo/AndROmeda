"""Helpers for the JSON that ro_lub_dump (tools/src/lub_dump.cpp) prints.

ro_lub_dump writes a Lua table as a list of [key, value] pairs and any
non-ASCII string, keys included, as {"bytes_hex": "..."} because LUB text is
CP949 (kRO tables, GRF paths) or CP950 (twRO text) and only the caller knows
which. A dict cannot be a Python dict key, so keys are decoded here before
they are used (921-full-review-2026-12-06.md T1 and tools review #24).
"""


def decode(value, codec):
    """A lub string as str: plain, or {"bytes_hex": ...} decoded with codec.
    Anything else is returned unchanged."""
    if isinstance(value, dict) and "bytes_hex" in value:
        return bytes.fromhex(value["bytes_hex"]).decode(codec, "replace")
    return value


def key(value, codec):
    """A table key usable in a Python dict: strings decoded, whole floats as int."""
    value = decode(value, codec)
    if isinstance(value, float) and value.is_integer():
        return int(value)
    return value


def is_pairs(value):
    return isinstance(value, list) and all(isinstance(p, list) and len(p) == 2 for p in value)


def pairs(value, codec):
    """[[key, value], ...] as a dict with decoded keys (values unchanged); {} for
    anything that is not such a list."""
    if not is_pairs(value):
        return {}
    return {key(k, codec): v for k, v in value}


def sort_key(item):
    """For sorted(d.items()) on tables whose keys mix numbers and strings:
    numbers first in numeric order, then strings."""
    k = item[0]
    if isinstance(k, (int, float)) and not isinstance(k, bool):
        return (0, k, "")
    return (1, 0, str(k))


def tsv_field(value):
    """Text for one TSV field: tabs and line breaks would split the row."""
    return str(value).replace("\t", " ").replace("\r", " ").replace("\n", " ")
