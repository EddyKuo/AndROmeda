"""Walks settings data along the models' type hints: finds the names in it, and the fields of a model."""

from __future__ import annotations

import types
from collections.abc import Iterator
from dataclasses import dataclass
from typing import Annotated, Any, Union, get_args, get_origin

from pydantic import BaseModel

from ro_agent.config.values import Domain, Ref

Path = tuple[str | int, ...]


@dataclass(frozen=True, slots=True)
class NameUse:
    domain: str
    ref: Ref
    # For a dict key the last part is the key itself.
    path: Path
    is_key: bool = False


def _open(hint: Any, metadata: list[Any] | None = None) -> tuple[Any, str | None]:
    """The hint without Annotated, and its Domain."""
    marks = list(metadata or [])
    while get_origin(hint) is Annotated:
        hint, *extra = get_args(hint)
        marks += extra
    return hint, next((m.name for m in marks if isinstance(m, Domain)), None)


def _arms(hint: Any) -> tuple[Any, ...]:
    if get_origin(hint) in (Union, types.UnionType):
        return tuple(arm for arm in get_args(hint) if arm is not type(None))
    return (hint,)


def model_of(hint: Any) -> type[BaseModel] | None:
    for arm in _arms(_open(hint)[0]):
        bare = _open(arm)[0]
        if isinstance(bare, type) and issubclass(bare, BaseModel):
            return bare
    return None


def child_hint(hint: Any, part: str | int) -> Any:
    """The hint of a field, a list item or a dict value; None if there is none."""
    if (owner := model_of(hint)) is not None:
        info = owner.model_fields.get(str(part))
        return info.annotation if info else None
    for arm in _arms(_open(hint)[0]):
        bare = _open(arm)[0]
        if get_origin(bare) in (list, dict):
            return get_args(bare)[-1]
    return None


def names_in(hint: Any, value: Any, path: Path = (), metadata: list[Any] | None = None) -> Iterator[NameUse]:
    """Every name in ``value``. Parts of the wrong shape are passed over: checking the shape is not done here."""
    hint, domain = _open(hint, metadata)
    if domain is not None:
        if isinstance(value, int | str) and not isinstance(value, bool):
            yield NameUse(domain, value, path)
        return
    for arm in _arms(hint):
        bare, _ = _open(arm)
        if arm is not hint and _open(arm)[1] is not None:
            yield from names_in(arm, value, path)
        elif get_origin(bare) is list and isinstance(value, list):
            for index, item in enumerate(value):
                yield from names_in(get_args(bare)[0], item, (*path, index))
        elif get_origin(bare) is dict and isinstance(value, dict):
            key_hint, value_hint = get_args(bare)
            key_domain = _open(key_hint)[1]
            for key, item in value.items():
                if key_domain is not None:
                    yield NameUse(key_domain, key, (*path, key), True)
                yield from names_in(value_hint, item, (*path, key))
        elif isinstance(bare, type) and issubclass(bare, BaseModel) and isinstance(value, dict):
            for name, info in bare.model_fields.items():
                if name in value:
                    yield from names_in(info.annotation, value[name], (*path, name), info.metadata)


def with_number_keys(hint: Any, value: Any) -> Any:
    """Undoes what JSON does to number keys, only in the dicts whose keys may be numbers."""
    hint, _ = _open(hint)
    for arm in _arms(hint):
        bare, _ = _open(arm)
        if get_origin(bare) is list and isinstance(value, list):
            return [with_number_keys(get_args(bare)[0], item) for item in value]
        if get_origin(bare) is dict and isinstance(value, dict):
            key_hint, value_hint = get_args(bare)
            numbers = int in _arms(_open(key_hint)[0])
            return {
                (as_number(key) if numbers else key): with_number_keys(value_hint, item) for key, item in value.items()
            }
        if isinstance(bare, type) and issubclass(bare, BaseModel) and isinstance(value, dict):
            fields = bare.model_fields
            return {
                key: with_number_keys(fields[key].annotation, item) if key in fields else item
                for key, item in value.items()
            }
    return value


def as_number(ref: Ref) -> Ref:
    """``"501"`` is the number 501. Other digits, such as "²", stay text."""
    return int(ref) if isinstance(ref, str) and ref.isascii() and ref.isdigit() and len(ref) <= 18 else ref
