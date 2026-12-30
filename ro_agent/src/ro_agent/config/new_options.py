"""What can be written in 設定.yaml now and could not when the player last began. An update never touches that file, so
nobody would hear of it (265 §5.38)."""

from __future__ import annotations

import contextlib
import json
from collections.abc import Iterator
from pathlib import Path

from pydantic import BaseModel

from ro_agent.config import reference, titles
from ro_agent.config.book import Book
from ro_agent.config.walk import model_of, rows_of
from ro_agent.whole_file import write_whole

# The options that there were before anybody was told of new ones, for who has settings and no list of their own yet.
# It stays as it is: whoever has begun once since then has ``SEEN``.
BEFORE = "options_before.json"
# In the folder of the records: what the player has been told of, or has begun with.
SEEN = "seen_options.json"
# So many of a chapter by their names. The others are in the file that explains them.
SHOWN = 4


def every() -> dict[str, bool]:
    """All that can be written, as ``items.gear.least_attack``; true: hardly anybody will want to change it."""
    return dict(_of(Book, "", ()))


def _of(model: type[BaseModel], above: str, way: tuple[type[BaseModel], ...]) -> Iterator[tuple[str, bool]]:
    for name, info in model.model_fields.items():
        about = info.description or ""
        if about.startswith(reference.OLD):
            continue
        yield above + name, about.startswith(reference.FINE)
        inner = model_of(info.annotation) or rows_of(info.annotation)
        # In a plan is what may stand at the top as well.
        if inner is not None and inner not in (*way, model) and name != "plans":
            yield from _of(inner, f"{above}{name}.", (*way, model))


def tell(records: Path, presets: Path, *, first_time: bool) -> str:
    """What is new, once; empty if nothing is. ``first_time``: nobody has played with these settings yet."""
    now, seen = every(), _read(records / SEEN)
    if seen is not None and seen >= now.keys():
        return ""
    with contextlib.suppress(OSError):
        records.mkdir(parents=True, exist_ok=True)
        write_whole(records / SEEN, json.dumps(sorted(now), indent=0))
    if seen is None:
        seen = None if first_time else _read(presets / BEFORE)
    if seen is None:
        return ""
    # Of a chapter that is new as a whole only its own name.
    new = [path for path in now if path not in seen and not _is_in_a_new_one(path, now, seen)]
    return "\n".join(_rows(new, now))


def _is_in_a_new_one(path: str, now: dict[str, bool], seen: set[str]) -> bool:
    above = path.rpartition(".")[0]
    return above in now and above not in seen


def _rows(new: list[str], now: dict[str, bool]) -> Iterator[str]:
    fine = sum(now[path] for path in new)
    yield f"更新以後，「設定.yaml」多了 {len(new)} 個可以寫的選項。你的檔案沒有改過，沒寫的都照預設值，不用做什麼。"
    chapters: dict[str, list[str]] = {}
    for path in new:
        if not now[path]:
            chapters.setdefault(path.rpartition(".")[0], []).append(path)
    for chapter, paths in chapters.items():
        head = titles.path_text(Book, chapter.split(".")) if chapter else "最外層或方案裡"
        names = "、".join(titles.path_text(Book, path.split(".")).rpartition(" › ")[2] for path in paths[:SHOWN])
        more = f"，還有 {len(paths) - SHOWN} 個" if len(paths) > SHOWN else ""
        yield f"  {head}：{names}{more}"
    if fine:
        yield f"  其中 {fine} 個標著{reference.FINE}，平常不用改，這裡沒有列出來。"
    yield f"每一個的意思、預設值和寫法在「範本」資料夾的「{reference.NAME}」。這段話只會出現一次。"


def _read(file: Path) -> set[str] | None:
    try:
        found = json.loads(file.read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return None
    return {str(name) for name in found} if isinstance(found, list) else None
