"""Offline checks for ``--validate``, and the difference between two loaded profiles for a reload."""

from __future__ import annotations

from collections.abc import Callable, Sequence
from dataclasses import dataclass, replace
from typing import Any

from ro_agent.config import titles
from ro_agent.config.models import Settings
from ro_agent.config.needs import PermissionNeed, permissions_for
from ro_agent.config.profile import ConfigError, LoadedProfile, Problem
from ro_agent.config.resolver import DOMAIN_LABELS
from ro_agent.config.values import Ref
from ro_agent.config.walk import NameUse, names_in
from ro_agent.engine.ports import ProfileLoader
from ro_agent.engine.types import SourceRef
from ro_agent.engine.view import ConfigDiff
from ro_agent.rules import job_tree
from ro_agent.rules.permissions import LABELS

# How many steps of the training route have been read, and of how many. Told before each of them.
Progress = Callable[[int, int], None]


@dataclass(frozen=True, slots=True)
class PendingName:
    """A name that the tables at hand cannot tell. Not a mistake, but not checked either."""

    domain: str
    ref: Ref
    sources: tuple[SourceRef, ...]

    def __str__(self) -> str:
        return f"{DOMAIN_LABELS.get(self.domain, self.domain)}「{self.ref}」"


@dataclass(frozen=True, slots=True)
class ValidationReport:
    # No problems. Pending names do not make it False, but the profile is not ready to run then: see ``ready``.
    ok: bool
    profile_name: str | None
    profile: LoadedProfile | None = None
    problems: tuple[Problem, ...] = ()
    warnings: tuple[Problem, ...] = ()
    pending: tuple[PendingName, ...] = ()
    permissions: tuple[PermissionNeed, ...] = ()

    @property
    def ready(self) -> bool:
        return self.ok and not self.pending


def validate_profile(
    loader: ProfileLoader,
    name: str | None,
    *,
    stages: bool = False,
    observe: bool = False,
    progress: Progress | None = None,
) -> ValidationReport:
    """``observe``: only to watch, whatever the plan says. ``stages``: also every step of the training route that the
    character may come to. They are read one by one, so not before a run begins: that takes up to half a minute,
    and ``progress`` hears how far it is."""
    try:
        profile = loader.load(name)
    except ConfigError as error:
        return ValidationReport(False, name, problems=error.problems)
    if not observe and (problems := _not_without(profile)):
        return ValidationReport(False, profile.name, problems=problems)
    if stages and (problems := _of_the_stages(loader, profile, progress)):
        return ValidationReport(False, profile.name, problems=problems)
    return ValidationReport(
        True,
        profile.name,
        profile,
        warnings=profile.warnings,
        pending=pending_names(profile),
        permissions=permissions_for(profile),
    )


def _not_without(profile: LoadedProfile) -> tuple[Problem, ...]:
    """What the plan wants to do and is denied. The functions that can be left out are off already (denied.without)."""
    if not profile.denied or profile.settings.config.mode != "active":
        return ()
    return tuple(
        Problem(
            f"deny 有「{LABELS[need.name]}」，可是這個方案要用到（{need.reason}），這樣不能開始。"
            "請從 deny 拿掉，或在方案裡關掉那個功能",
            profile.denied[need.name],
            "deny",
        )
        for need in permissions_for(profile)
        if need.name in profile.denied
    )


def _of_the_stages(loader: ProfileLoader, profile: LoadedProfile, progress: Progress | None) -> tuple[Problem, ...]:
    """A mistake that shows only with the settings of a later step would else stop the run in the middle."""
    plan = profile.training
    if plan is None or plan.current is not None:
        return ()
    way = [job for change in profile.settings.config.job_change if (job := job_tree.find(change.to)) is not None]
    jobs = {0, *(number for job in way for number in job.every)} if way else set(plan.by_job)
    found: dict[str, Problem] = {}
    names = tuple(dict.fromkeys(stage.name for job in sorted(jobs) for stage in plan.of_job(job)))
    for done, stage in enumerate(names):
        if progress is not None:
            progress(done, len(names))
        try:
            problems = _not_without(loader.load(plan.profile_of(stage)))
        except ConfigError as error:
            problems = error.problems
        for problem in problems:
            found.setdefault(problem.message, replace(problem, message=f"練到「{stage}」時：{problem.message}"))
    return tuple(found.values())


def pending_names(profile: LoadedProfile) -> tuple[PendingName, ...]:
    found: dict[tuple[str, Ref], list[SourceRef]] = {}
    data = _plain(profile)
    for use in names_in(Settings, data):
        entry = profile.names.entries.get((use.domain, use.ref))
        if entry is not None and entry.status == "unsupported":
            places = found.setdefault((use.domain, use.ref), [])
            if (at := _place(profile, use)) and at not in places:
                places.append(at)
    return tuple(PendingName(domain, ref, tuple(places)) for (domain, ref), places in found.items())


def _place(profile: LoadedProfile, use: NameUse) -> SourceRef | None:
    return profile.where(*use.path)


# --- difference --------------------------------------------------------------------------------

# What tells the rules of a list apart, so that a moved rule shows as moved and not as many changed fields.
IDENTITY = ("skill", "item", "name", "map", "stat", "quest", "monsters", "skills", "start")


def diff_profiles(old: LoadedProfile, new: LoadedProfile) -> tuple[ConfigDiff, ...]:
    """What changed, in the order of the settings. Values that are only defaults are compared too.

    ``source`` is where the new value is written; for a value that is gone, where the old one was.
    """
    found: list[ConfigDiff] = []
    _compare(_plain(old), _plain(new), (), (), _Pair(old, new), found)
    return tuple(found)


@dataclass(frozen=True, slots=True)
class _Pair:
    old: LoadedProfile
    new: LoadedProfile

    def add(
        self, found: list[ConfigDiff], before: Any, after: Any, was: tuple[str | int, ...], now: tuple[str | int, ...]
    ) -> None:
        source = self.new.sources.get(LoadedProfile.path_of(*now)) or self.old.sources.get(LoadedProfile.path_of(*was))
        if source is None:
            source = self.new.where(*now) or self.old.where(*was)
        path = LoadedProfile.path_of(*(now or was))
        found.append(ConfigDiff(path, text_of(before), text_of(after), source, _told(now or was)))


def _told(path: tuple[str | int, ...]) -> str:
    return titles.path_text(Settings, path)


def _plain(profile: LoadedProfile) -> dict[str, Any]:
    # Python mode keeps number keys as numbers; the amounts still come out as they are written.
    data: dict[str, Any] = profile.settings.model_dump()
    return data


def _compare(
    before: Any,
    after: Any,
    was: tuple[str | int, ...],
    now: tuple[str | int, ...],
    pair: _Pair,
    found: list[ConfigDiff],
) -> None:
    if before == after:
        return
    if isinstance(before, dict) and isinstance(after, dict):
        for key in (*after, *(key for key in before if key not in after)):
            if key not in before:
                pair.add(found, None, after[key], (*was, key), (*now, key))
            elif key not in after:
                pair.add(found, before[key], None, (*was, key), (*now, key))
            else:
                _compare(before[key], after[key], (*was, key), (*now, key), pair, found)
    elif _are_rules(before) and _are_rules(after) and (before or after):
        _compare_rules(before, after, was, now, pair, found)
    else:
        pair.add(found, before, after, was, now)


def _are_rules(value: Any) -> bool:
    return isinstance(value, list) and all(isinstance(item, dict) for item in value)


def _compare_rules(
    before: list[dict[str, Any]],
    after: list[dict[str, Any]],
    was: tuple[str | int, ...],
    now: tuple[str | int, ...],
    pair: _Pair,
    found: list[ConfigDiff],
) -> None:
    old_ids, new_ids = _numbered(before), _numbered(after)
    kept_old = [id_ for id_ in old_ids if id_ in new_ids]
    kept_new = [id_ for id_ in new_ids if id_ in old_ids]
    if kept_old != kept_new:
        order = " → ".join(name for name, _ in old_ids), " → ".join(name for name, _ in new_ids)
        source = pair.new.where(*now)
        found.append(ConfigDiff(LoadedProfile.path_of(*now), *order, source, _told(now)))
    for id_, index in new_ids.items():
        if id_ in old_ids:
            place = old_ids[id_]
            _compare(before[place], after[index], (*was, place), (*now, index), pair, found)
        else:
            pair.add(found, None, _short(after[index]), (*was, index), (*now, index))
    for id_, index in old_ids.items():
        if id_ not in new_ids:
            source = pair.old.where(*was, index)
            path = LoadedProfile.path_of(*was, index)
            found.append(ConfigDiff(path, text_of(_short(before[index])), None, source, _told((*was, index))))


def _numbered(rules: Sequence[dict[str, Any]]) -> dict[tuple[str, int], int]:
    """(name, how many of that name came before) to index."""
    seen: dict[str, int] = {}
    result = {}
    for index, rule in enumerate(rules):
        name = next((text_of(rule[key]) for key in IDENTITY if rule.get(key)), None) or f"第 {index + 1} 項"
        result[(name, seen.get(name, 0))] = index
        seen[name] = seen.get(name, 0) + 1
    return result


def _short(rule: dict[str, Any]) -> dict[str, Any]:
    return {key: value for key, value in rule.items() if value not in (None, [], False)}


def text_of(value: Any) -> str | None:
    if value is None:
        return None
    if isinstance(value, bool):
        return "true" if value else "false"
    if isinstance(value, list):
        return "[" + ", ".join(text_of(item) or "null" for item in value) + "]"
    if isinstance(value, dict):
        return "{ " + ", ".join(f"{key}: {text_of(item) or 'null'}" for key, item in value.items()) + " }"
    return str(value)
