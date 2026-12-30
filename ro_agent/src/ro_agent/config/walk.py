"""Walks settings data along the models' type hints: finds the names in it, and the fields of a model."""

from __future__ import annotations

import types
from collections.abc import Callable, Iterator, Mapping
from dataclasses import dataclass
from functools import cache, partial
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
    # Of ``route`` there are both: a map with its aim, and a list of maps.
    if (owner := model_of(hint)) is not None and (info := owner.model_fields.get(str(part))) is not None:
        return info.annotation
    for arm in _arms(_open(hint)[0]):
        bare = _open(arm)[0]
        if get_origin(bare) in (list, dict):
            return get_args(bare)[-1]
    return None


def rows_of(hint: Any) -> type[BaseModel] | None:
    """What a list holds, or a table, or a table of lists."""
    child = child_hint(hint, 0)
    return None if child is None else model_of(child) or model_of(child_hint(child, 0))


def names_in(model: type[BaseModel], value: Any) -> Iterator[NameUse]:
    """Every name in ``value``. Parts of the wrong shape are passed over: checking the shape is not done here."""
    return _in_model(model, value, ())


# Gives the names in a value that stands at this path.
_Finder = Callable[[Any, Path], Iterator[NameUse]]


@cache
def _fields(model: type[BaseModel]) -> Mapping[str, _Finder]:
    """How to find the names in each field that can have some. Every file of every load asks for this, and to look into
    the type hints takes much longer than to look into the file."""
    found = ((name, _finder(info.annotation, info.metadata)) for name, info in model.model_fields.items())
    return {name: finder for name, finder in found if finder is not None}


def _finder(hint: Any, metadata: list[Any]) -> _Finder | None:
    """None: no name can be in it."""
    hint, domain = _open(hint, metadata)
    if domain is not None:
        return partial(_name, domain)
    arms = [finder for arm in _arms(hint) if (finder := _of_arm(arm)) is not None]
    return partial(_in_any, arms) if len(arms) > 1 else next(iter(arms), None)


def _of_arm(arm: Any) -> _Finder | None:
    bare, domain = _open(arm)
    if domain is not None:
        return partial(_name, domain)
    if get_origin(bare) is list:
        item = _finder(get_args(bare)[0], [])
        return None if item is None else partial(_in_list, item)
    if get_origin(bare) is dict:
        key, value = get_args(bare)
        key_domain, finder = _open(key)[1], _finder(value, [])
        return None if key_domain is None and finder is None else partial(_in_dict, key_domain, finder)
    if isinstance(bare, type) and issubclass(bare, BaseModel) and _fields(bare):
        return partial(_in_model, bare)
    return None


def _name(domain: str, value: Any, path: Path) -> Iterator[NameUse]:
    if isinstance(value, int | str) and not isinstance(value, bool):
        yield NameUse(domain, value, path)


def _in_any(arms: list[_Finder], value: Any, path: Path) -> Iterator[NameUse]:
    for finder in arms:
        yield from finder(value, path)


def _in_list(item: _Finder, value: Any, path: Path) -> Iterator[NameUse]:
    if isinstance(value, list):
        for index, one in enumerate(value):
            yield from item(one, (*path, index))


def _in_dict(domain: str | None, finder: _Finder | None, value: Any, path: Path) -> Iterator[NameUse]:
    if isinstance(value, dict):
        for key, one in value.items():
            if domain is not None:
                yield NameUse(domain, key, (*path, key), True)
            if finder is not None:
                yield from finder(one, (*path, key))


def _in_model(model: type[BaseModel], value: Any, path: Path) -> Iterator[NameUse]:
    if isinstance(value, dict):
        for name, finder in _fields(model).items():
            if name in value:
                yield from finder(value[name], (*path, name))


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
