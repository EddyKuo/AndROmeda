"""A loaded set of settings: checked values, where each was written, and what every name means."""

from __future__ import annotations

import hashlib
import json
from collections.abc import Mapping, Sequence
from dataclasses import dataclass, field
from typing import Any, Protocol

from ro_agent.config import builds, exp_quests, gear_goals, job_quests, routes
from ro_agent.config.models import Character, Settings
from ro_agent.config.plan_name import PlanName
from ro_agent.config.problem import STEP_IS_GONE as STEP_IS_GONE
from ro_agent.config.problem import ConfigError as ConfigError
from ro_agent.config.problem import Problem as Problem
from ro_agent.config.values import Ref
from ro_agent.config.walk import with_number_keys
from ro_agent.engine.types import SourceRef
from ro_agent.rules import job_tree, status_names


@dataclass(frozen=True, slots=True)
class Resolved:
    """266 §8. ``status``: resolved, ambiguous, not_found or unsupported (no table to look in)."""

    status: str
    id: int | None = None
    # The name to show.
    name: str | None = None
    candidates: tuple[str, ...] = ()
    # Everything of this name, when it is several things. A monster's name then means all of them (265 §4.1).
    ids: tuple[int, ...] = ()


class Catalog(Protocol):
    """Looks names up: a fixture for mock and tests, query.resolve_name when live."""

    @property
    def version(self) -> str: ...

    def resolve(self, domain: str, refs: Sequence[Ref]) -> list[Resolved]: ...


@dataclass(frozen=True, slots=True)
class NameTable:
    """What each name in the settings means. Keys are (domain, the name as written)."""

    entries: Mapping[tuple[str, Ref], Resolved] = field(default_factory=dict)
    catalog_version: str = "none"

    def id(self, domain: str, ref: Ref) -> int | None:
        entry = self.entries.get((domain, ref))
        return entry.id if entry else None

    def ids(self, domain: str, ref: Ref) -> tuple[int, ...]:
        """All that ``ref`` means; empty when it is not known. A number stands for itself, looked up or not."""
        entry = self.entries.get((domain, ref))
        if entry and entry.id is not None:
            return (entry.id,)
        if entry and entry.status == "resolved" and entry.ids:
            return entry.ids
        return (ref,) if isinstance(ref, int) else ()

    def label(self, domain: str, ref: Ref) -> str:
        entry = self.entries.get((domain, ref))
        shown = entry.name if entry and entry.name else str(ref)
        return status_names.NAMES.get(shown, shown) if domain == "status" else shown

    def matches(self, domain: str, ref: Ref, wanted_id: int | None) -> bool | None:
        """Does ``ref`` mean ``wanted_id``? None: cannot tell. Knows ranges such as "6001..6046"."""
        if wanted_id is None:
            return None
        if isinstance(ref, str) and ".." in ref:
            low, _, high = ref.partition("..")
            if low.isdigit() and high.isdigit():
                return int(low) <= wanted_id <= int(high)
        found = self.ids(domain, ref)
        return wanted_id in found if found else None

    def narrowest(self, domain: str, refs: Sequence[Ref], wanted_id: int | None) -> int | None:
        """Which of ``refs`` speaks for ``wanted_id``: the one for it alone before a name that it shares."""
        fits = [i for i, ref in enumerate(refs) if self.matches(domain, ref, wanted_id)]
        return min(fits, key=lambda i: (self._width(domain, refs[i]), i), default=None)

    def _width(self, domain: str, ref: Ref) -> int:
        low, _, high = str(ref).partition("..")
        return int(high) - int(low) + 1 if low.isdigit() and high.isdigit() else len(self.ids(domain, ref))


@dataclass(frozen=True, slots=True)
class LoadedProfile:
    name: str
    settings: Settings
    names: NameTable = field(default_factory=NameTable)
    # Dotted path ("config.recovery_items.1.hp_below") to where the winning value was written.
    # A dict key that has a dot in it is kept as is: build paths with path_of.
    sources: Mapping[str, SourceRef] = field(default_factory=dict)
    warnings: tuple[Problem, ...] = ()
    # The permissions that the player denies, and where each is written. The settings do without them where they can.
    denied: Mapping[str, SourceRef | None] = field(default_factory=dict)
    # Job id to how it spends its points, when the settings name a ``build``.
    builds: Mapping[int, builds.Build] = field(default_factory=dict)
    # For people: what goes as the player has written it under ``styles`` and not by itself.
    own: tuple[str, ...] = ()
    # Where to train at which level, when the settings name a ``route``.
    training: routes.Training | None = None
    # Those that teach a skill, by its name.
    skill_quests: Mapping[str, job_quests.JobQuest] = field(default_factory=dict)
    # Those of the Eden Group that are more than a hunt, by name, in the order in which they are done.
    eden_quests: Mapping[str, job_quests.JobQuest] = field(default_factory=dict)
    # The pieces of the stories, by name, in the order in which they are done.
    story_quests: Mapping[str, job_quests.JobQuest] = field(default_factory=dict)
    # Those of them that the player has done himself, with all that come before them; also when they are off.
    stories_done: frozenset[str] = frozenset()
    # Which gear the career wants, when ``items.gear`` goes by the list.
    gear_goals: gear_goals.GearGoals = field(default_factory=gear_goals.GearGoals)
    # The official quests that ``job_change`` leaves to us, by the name of the job.
    job_quests: Mapping[str, job_quests.JobQuest] = field(default_factory=dict)
    # Those done for experience, when the settings leave them on and there is a ground to come back to.
    exp_quests: exp_quests.ExpQuests = field(default_factory=exp_quests.ExpQuests)

    @staticmethod
    def path_of(*parts: str | int) -> str:
        return ".".join(str(p) for p in parts)

    @property
    def title(self) -> str:
        return self.title_of(self.name)

    def title_of(self, name: str) -> str:
        """The name of settings, this one or another step of the same plan (config.plan_name), as a player reads it:
        「練功｜斐揚洞穴 1樓（pay_dun00）｜轉職成獵人：瑪哪樹枝」."""
        told = PlanName.parse(name)
        errands = (
            self.job_quests,
            self.skill_quests,
            self.eden_quests,
            self.story_quests,
            self.exp_quests.known,
            self.gear_goals.pieces,
        )
        names = [known for quests in errands for known in quests]
        stage = routes.told_stage(self.training, told.stage)
        return "｜".join(part for part in (told.plan, stage, job_quests.told_errand(told, names)) if part)

    def is_aside(self, quest: str) -> bool:
        """Not for a job."""
        chains = (self.eden_quests, self.story_quests)
        others = (self.exp_quests.known, self.skill_quests, *chains, self.gear_goals.pieces)
        return any(quest in known for known in others)

    def where(self, *parts: str | int) -> SourceRef | None:
        """The place of a setting, else of the nearest thing around it; None for a built-in default."""
        for end in range(len(parts), 0, -1):
            if found := self.sources.get(self.path_of(*parts[:end])):
                return found
        return None

    @property
    def character(self) -> Character:
        """Who plays, and what is made when there is nobody yet: then the jobs it is to have tell its sex."""
        who = self.settings.config.character
        if who.sex != "auto":
            return who
        return who.model_copy(update={"sex": job_tree.sex_for(change.to for change in self.settings.config.job_change)})

    def to_snapshot(self) -> dict[str, Any]:
        """Enough to decide the same again without the files. The character's name is left out (267 §6)."""
        settings = self.settings.model_dump(mode="json", exclude_unset=True)
        settings.get("config", {}).pop("character", None)
        return {
            "name": self.name,
            "settings": settings,
            "names": [
                [domain, ref, entry.status, entry.id, entry.name, *([list(entry.ids)] if entry.ids else [])]
                for (domain, ref), entry in sorted(self.names.entries.items(), key=lambda kv: (kv[0][0], str(kv[0][1])))
            ],
            "catalogVersion": self.names.catalog_version,
            "sources": {
                path: [ref.file, ref.line, ref.column]
                for path, ref in sorted(self.sources.items())
                if not path.startswith("config.character")
            },
            **({"builds": builds.to_data(self.builds)} if self.builds else {}),
            **({"training": self.training.to_data()} if self.training else {}),
            **({"jobQuests": [quest.data for quest in self.job_quests.values()]} if self.job_quests else {}),
            **({"expQuests": self.exp_quests.to_data()} if self.exp_quests.known else {}),
            **({"skillQuests": [quest.data for quest in self.skill_quests.values()]} if self.skill_quests else {}),
            **({"edenQuests": [quest.data for quest in self.eden_quests.values()]} if self.eden_quests else {}),
            **({"storyQuests": [quest.data for quest in self.story_quests.values()]} if self.story_quests else {}),
            **({"storiesDone": sorted(self.stories_done)} if self.stories_done else {}),
            **({"gearGoals": self.gear_goals.to_data()} if self.gear_goals.careers else {}),
        }

    @classmethod
    def from_snapshot(cls, data: Mapping[str, Any]) -> LoadedProfile:
        return cls(
            name=data["name"],
            settings=Settings.model_validate(with_number_keys(Settings, data["settings"])),
            names=NameTable(
                {
                    (d, ref): Resolved(status, id_, label, ids=tuple(ids[0]) if ids else ())
                    for d, ref, status, id_, label, *ids in data["names"]
                },
                data["catalogVersion"],
            ),
            sources={path: SourceRef(*ref) for path, ref in data["sources"].items()},
            builds=builds.from_data(data.get("builds", {})),
            training=routes.Training.from_data(data["training"]) if "training" in data else None,
            job_quests={quest.name: quest for quest in map(job_quests.from_data, data.get("jobQuests", ()))},
            exp_quests=exp_quests.ExpQuests.from_data(data["expQuests"])
            if "expQuests" in data
            else exp_quests.ExpQuests(),
            skill_quests={quest.name: quest for quest in map(job_quests.from_data, data.get("skillQuests", ()))},
            eden_quests={quest.name: quest for quest in map(job_quests.from_data, data.get("edenQuests", ()))},
            story_quests={quest.name: quest for quest in map(job_quests.from_data, data.get("storyQuests", ()))},
            stories_done=frozenset(data.get("storiesDone", ())),
            gear_goals=gear_goals.GearGoals.from_data(data["gearGoals"])
            if "gearGoals" in data
            else gear_goals.GearGoals(),
        )

    def digest(self) -> str:
        text = json.dumps(self.to_snapshot(), ensure_ascii=False, sort_keys=True, separators=(",", ":"))
        return hashlib.sha256(text.encode()).hexdigest()
