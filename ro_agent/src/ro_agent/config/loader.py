"""Loads a profile from the YAML files (265 §2 and §6): read, check each file, look names up, merge, check again.

Nothing outside the returned value changes, so a refused load leaves the profile in use as it was. All problems found
are reported together. Files are named from their own root, in problems and in ``LoadedProfile.sources``: the player's
as ``設定.yaml``, ``control/config.yaml`` or ``profiles/<name>/config.yaml``, the packaged ones as
``presets/control/config.yaml``.
"""

from __future__ import annotations

import os
import re
from collections.abc import Mapping
from dataclasses import dataclass, field, replace
from pathlib import Path

from pydantic import BaseModel

from ro_agent.config import (
    auto_use,
    book,
    builds,
    exp_quests,
    gone,
    job_path,
    job_quests,
    maps,
    route_layer,
    routes,
    shortcuts,
)
from ro_agent.config.check import check
from ro_agent.config.merge import Layer, Rank, goes_with_leader, merge_layers
from ro_agent.config.models import ConfigFile, EncounterFile, JobFile, JobQuests, Settings
from ro_agent.config.profile import Catalog, ConfigError, LoadedProfile, NameTable, Problem, Resolved
from ro_agent.config.resolver import (
    OTHERS,
    CatalogChanged,
    PlacedName,
    add_givers,
    ident,
    look_up,
    pending_warnings,
    problem_of,
    special_problem,
)
from ro_agent.config.rules import cross_check
from ro_agent.config.shortcuts import without_off
from ro_agent.config.towns import Town, Towns
from ro_agent.config.values import Ref
from ro_agent.config.walk import names_in
from ro_agent.config.yaml_reader import Entry, Map, Node, Scalar, Seq, places, read_file, step, to_data
from ro_agent.engine.types import SourceRef
from ro_agent.rules import job_names, roles
from ro_agent.rules.gear_table import GEAR

DEFAULT_NAME = "預設"
RESUME_BELOW = 6
# The folder that held the plans before 設定.yaml did. Plans that are still there go on working.
PLANS = "方案"
# In the presets: what a plan of 設定.yaml begins with, over control/. Other files begin with control/ alone.
PLAYER_FILE = "player.yaml"
MAX_FILES = 64
CATEGORIES: dict[str, tuple[Rank, type[BaseModel]]] = {
    "jobs": (Rank.JOB, JobFile),
    "encounters": (Rank.ENCOUNTER, EncounterFile),
}
SECTIONS: dict[str, type[BaseModel]] = {
    name: info.annotation for name, info in Settings.model_fields.items() if isinstance(info.annotation, type)
}


class FileProfileLoader:
    """engine.ports.ProfileLoader over a folder of presets and the player's folder.

    A profile is a chapter of ``plans`` in 設定.yaml, one file ``<name>.yaml`` or a folder of files, in this order from
    ``book``, from ``plans_dir``, from ``<config_dir>/profiles``, or as it comes with the program from
    ``presets/profiles``. The first is taken whole. What 設定.yaml has at its top holds for each of them. The
    name of a job file, such as ``bow_ranged``, also works and means the shared settings with only that job included, so
    there is something to choose before the player has made a profile.
    """

    def __init__(
        self,
        preset_dir: Path,
        config_dir: Path | None,
        catalog: Catalog,
        plans_dir: Path | None = None,
        book_file: Path | None = None,
    ) -> None:
        self.preset_dir = preset_dir
        self.config_dir = config_dir
        # Beside the program, where the player finds it. None: there is none, or other settings were asked for.
        self.plans_dir = plans_dir
        self.book_file = book_file
        self.catalog = catalog

    def names(self) -> tuple[str, ...]:
        """The player's profiles, the player's shared settings without any profile, the shipped profiles, the jobs."""
        own = self.own_names()
        jobs: set[str] = set()
        for root in filter(None, (self.config_dir, self.preset_dir)):
            jobs |= {p.stem for p in _children(root / "jobs") if p.suffix == ".yaml" and p.is_file()}
        shared = (DEFAULT_NAME,) if self.config_dir and self.config_dir.is_dir() and DEFAULT_NAME not in own else ()
        shipped = set(self.shipped_names()) - set(own)
        return (*own, *shared, *sorted(shipped), *sorted(jobs - set(own) - shipped))

    def own_names(self) -> tuple[str, ...]:
        """Those of 設定.yaml in the order they are written, then those with files of their own."""
        written = self._written()
        files = {name for place in self.own_places() for name in _plans_in(place.folder)}
        return (*written, *sorted(files - set(written)))

    def _written(self) -> tuple[str, ...]:
        if self.book_file is None or not self.book_file.is_file():
            return ()
        tree = book.read_book(self.book_file, [])
        if tree is None:
            return ()
        if plans := book.plan_trees(tree):
            return tuple(name for name, entry in plans.items() if self.defines(name, entry.value))
        return (DEFAULT_NAME,) if book.is_plan(tree) else ()

    def defines(self, name: str, chapter: Node) -> bool:
        """A chapter with nothing but a server in it may belong to a plan in a file of its own."""
        if isinstance(chapter, Map) and book.is_plan(chapter):
            return True
        return all(place.find(name) is None for place in self.own_places())

    def shipped_names(self) -> tuple[str, ...]:
        return _plans_in(self.preset_dir / "profiles")

    def own_places(self) -> tuple[Place, ...]:
        """Where the player's plans are, the first one first."""
        places = [Place(self.plans_dir, self.plans_dir, f"{PLANS}/")] if self.plans_dir else []
        if self.config_dir:
            places.append(Place(self.config_dir / "profiles", self.config_dir, "profiles/"))
        return tuple(places)

    def load(self, name: str | None, current_map: str | None = None) -> LoadedProfile:
        """``current_map``: choose encounter files for this map instead of ``lock_map.map``."""
        profile = _Load(self, name, current_map).run()
        return self._with_later_ones(profile, (profile.name,))

    def _with_later_ones(self, profile: LoadedProfile, before: tuple[str, ...]) -> LoadedProfile:
        """What job_change goes on with is read now: a mistake there must not come up hours later, in the middle."""
        config, warnings = profile.settings.config, list(profile.warnings)
        following: list[tuple[str, tuple[str | int, ...], str]] = [
            (change.then, ("config", "job_change", index, "then"), "轉職後要用的方案")
            for index, change in enumerate(config.job_change)
        ]
        following.append((config.goal.then, ("config", "goal", "then"), "達到目標後要用的方案"))
        for then, path, what in following:
            if not then or then == profile.name:
                continue
            at, name = profile.where(*path), LoadedProfile.path_of(*path)
            if then in before:
                raise ConfigError([Problem(f"方案「{then}」和這一個互相接著用，會換來換去", at, name)])
            try:
                later = _Load(self, then, None).run()
                self._with_later_ones(later, (*before, then))
            except ConfigError as error:
                raise ConfigError([Problem(f"{what}「{then}」不能用：{error.problems[0]}", at, name)]) from error
            theirs = later.settings.config
            if config.mode == "active" and theirs.mode != "active":
                warnings.append(Problem(f"方案「{then}」的 mode 不是 active，換過去後只會觀察", at, name))
            if theirs.character.name and config.character.name and theirs.character.name != config.character.name:
                warnings.append(Problem(f"方案「{then}」寫的是另一個角色「{theirs.character.name}」", at, name))
        return replace(profile, warnings=tuple(warnings))


@dataclass(frozen=True, slots=True)
class Place:
    folder: Path
    # What its files may not lead out of, and how they are called.
    root: Path
    label: str

    def find(self, name: str) -> Path | None:
        """The plan's file, or else its folder."""
        if (file := self.folder / f"{name}.yaml").is_file():
            return file
        return folder if _is_plan_folder(folder := self.folder / name) else None


def _plans_in(parent: Path) -> tuple[str, ...]:
    found = set()
    for path in _children(parent):
        if path.name.startswith((".", "secrets.")):
            continue
        if path.suffix == ".yaml" and path.is_file():
            found.add(path.stem)
        elif _is_plan_folder(path):
            found.add(path.name)
    return tuple(sorted(found))


def _is_plan_folder(path: Path) -> bool:
    """A folder with nothing but an account in it belongs to a plan that is a file somewhere else."""
    if not path.is_dir():
        return False
    names = [p.name for p in _children(path)]
    return not names or any(not name.startswith("secrets.") for name in names)


def _children(folder: Path) -> list[Path]:
    try:
        return sorted(folder.iterdir())
    except OSError:
        return []


@dataclass(slots=True)
class _File:
    label: str
    rank: Rank
    section: str
    model: type[BaseModel]
    root: Map
    path: Path
    names: list[PlacedName] = field(default_factory=list)


class _Load:
    def __init__(self, loader: FileProfileLoader, name: str | None, current_map: str | None) -> None:
        self.loader = loader
        # A step of the training route has a name of its own behind that of the plan.
        plan, mark, stage = (name or "").rpartition(routes.MARK)
        self.whole_name = name
        self.name = plan if mark else name
        stage, self.gathering = job_quests.split(stage)
        self.stage = stage or None if self.gathering else stage if mark else None
        # Everything about the step but how it is called is told without the part in the party before it.
        self.part, step_name = routes.part_of(self.stage or "")
        self.step_name = step_name if self.stage else None
        self.route: str | None = None
        # The maps that ``route`` names instead of a route.
        self.choices: tuple[maps.Choice, ...] = ()
        # The last file that has ``party``.
        self.party: Entry | None = None
        self.current_map = current_map
        self.problems: list[Problem] = []
        self.warnings: list[Problem] = []
        self.files: list[_File] = []
        self.count = 0
        # The job file to include when the name is that of a job and not of a folder.
        self.job: str | None = None
        # Real path of each included file to where it was first asked for.
        self.included: dict[str, SourceRef] = {}
        self.towns = Towns.read(loader.preset_dir)
        # (root folder, how its files are called), searched in this order for an include.
        self.roots: list[tuple[Path, str]] = []

    def run(self) -> LoadedProfile:
        self.read_control_files()
        if not self.files:
            self.fail_if_problems()
        self.read_route()
        self.read_gathering()
        self.read_includes()
        table, version = self.resolve_names()
        self.fail_if_problems()
        merged = self.merge(table)
        self.problems += check(Settings, merged)
        self.fail_if_problems()
        settings = Settings.model_validate(to_data(merged))
        used = names_of(Settings, merged)
        names = NameTable(
            {
                (n.use.domain, n.use.ref): table[(n.use.domain, n.use.ref)]
                for n in used
                if (n.use.domain, n.use.ref) in table
            },
            version,
        )
        profile = LoadedProfile(self.whole_name or DEFAULT_NAME, settings, names, dict(places(merged)))
        profile = _below_the_players(profile)
        profile = replace(profile, builds=self.builds_of(profile))
        profile = replace(profile, training=self.training_of(profile), job_quests=self.quests_of(profile))
        profile = replace(profile, exp_quests=self.exp_quests_of(profile), skill_quests=self.lessons_of(profile))
        problems, warnings = cross_check(profile, job_quests.read_by_hand(self.loader.preset_dir))
        self.problems += problems
        self.fail_if_problems()
        warnings = [*self.warnings, *warnings, *pending_warnings(used, names)]
        return replace(profile, warnings=tuple(warnings))

    def fail_if_problems(self) -> None:
        if self.problems:
            raise ConfigError(self.problems)

    # --- finding and reading files ---

    def read_control_files(self) -> None:
        preset, own = self.loader.preset_dir, self.loader.config_dir
        if not (preset / "control").is_dir():
            self.problems.append(Problem(f"找不到隨附的預設設定：{preset / 'control'}"))
            return
        self.read_folder(preset / "control", "presets/control", preset, Rank.PRESET)
        if own:
            self.read_folder(own / "control", "control", own, Rank.PLAYER)
        written = self.read_book()
        if written and (path := preset / PLAYER_FILE).is_file():
            label = f"presets/{PLAYER_FILE}"
            if opened := self.open(path, label, preset, SourceRef(label, 1)):
                self.keep_plan(opened[0], label, opened[1], Rank.PRESET)
        if not written and (found := self.find_profile()):
            path, place = found
            label = place.label + path.name
            if path.is_dir():
                self.read_folder(path, label, place.root, Rank.PROFILE)
                self.roots.append((path, label + "/"))
            else:
                self.read_plan(path, label, place.root)
        if own:
            self.roots.append((own, ""))
        self.roots.append((preset, "presets/"))

    def read_book(self) -> bool:
        """設定.yaml: its top for all plans, and the chapter of this one. True: the plan is in it."""
        file = self.loader.book_file
        if file is None or not file.is_file():
            return False
        tree = book.read_book(file, self.problems)
        if tree is None:
            # Not to be told as well that the plan is not to be found.
            return True
        if wrong := book.shape_problems(tree):
            self.problems += wrong
            return True
        plans = book.plan_trees(tree)
        if shared := book.part_of(tree, of_home=False).entries:
            self.keep_plan(file, book.NAME, Map(shared, tree.at), Rank.PLAYER)
        own = plans.get(self.name or "")
        if own is None:
            return self.name in (None, DEFAULT_NAME) and not plans
        if not self.loader.defines(str(self.name), own.value):
            return False
        assert isinstance(own.value, Map)
        self.keep_plan(file, book.NAME, book.part_of(own.value, of_home=False), Rank.PROFILE)
        for place in self.loader.own_places():
            if other := place.find(str(self.name)):
                text = f"有兩個「{self.name}」，用的是 {book.NAME} 裡的，沒有用 {place.label}{other.name}"
                self.warnings.append(Problem(text, own.at))
        return True

    def find_profile(self) -> tuple[Path, Place] | None:
        """The profile's file or folder. None for the shared settings alone, or with ``job`` set for a job's name."""
        name = self.name
        if name is None:
            return None
        if name in ("", ".", "..") or any(c in name for c in '/\\:*?"<>|') or name != name.strip(" ."):
            self.problems.append(Problem(f"方案名稱「{name}」不能用，請只寫檔名，不用寫 .yaml"))
            return None
        preset = self.loader.preset_dir
        shipped = Place(preset / "profiles", preset, "presets/profiles/")
        own = [(path, place) for place in self.loader.own_places() if (path := place.find(name))]
        if len(own) > 1:
            first, other = (place.label + path.name for path, place in own[:2])
            self.warnings.append(Problem(f"有兩個「{name}」，用的是 {first}，沒有用 {other}", SourceRef(first, 1)))
        if own:
            return own[0]
        if path := shipped.find(name):
            return path, shipped
        if name == DEFAULT_NAME:
            return None
        if name in self.loader.names():
            self.job = f"jobs/{name}.yaml"
        else:
            known = "、".join(self.loader.names()) or "（沒有）"
            self.problems.append(Problem(f"找不到方案「{name}」，可以用的有：{known}"))
        return None

    def read_route(self) -> None:
        """The step of the training route, as a layer below what the player writes."""
        known, grounds = routes.read(self.loader.preset_dir), maps.read(self.loader.preset_dir)
        written: Node | None = None
        for file in self.files:
            entry = file.root.entries.get("route") if file.section == "config" else None
            if entry is not None:
                written, at = entry.value, entry.at
                self.route = str(written.value or "").strip() if isinstance(written, Scalar) else "maps"
            if file.section == "config" and (found_party := file.root.entries.get("party")) is not None:
                self.party = found_party
        if self.party is not None and not self.route:
            self.route, at = builds.AUTO[0], self.party.at
        if not self.route:
            if self.stage is not None:
                self.problems.append(Problem(f"方案「{self.name}」沒有寫 route，不能用「{self.stage}」"))
            self.read_ground(grounds)
            return
        if self.problems:
            # Its shape may be wrong too.
            return
        if written is not None and not (isinstance(written, Scalar) and routes.is_known(known, self.route)):
            if not isinstance(written, Scalar) or grounds.is_map(self.route):
                self.choices = maps.choose(grounds, written, self.problems)
                self.warnings += maps.warnings(self.choices)
                if not self.choices:
                    return
        for file in self.files:
            if file.rank >= Rank.PLAYER and file.section == "config" and _entry(file.root, ("lock_map", "map")):
                text = "route 會自己選練功地圖，不能再寫 lock_map 的 map。兩個留一個就好"
                self.problems.append(Problem(text, at, "config.route"))
            if self.party and file.rank >= Rank.PLAYER and _is_on(file, "party_follow", "enabled"):
                text = "party 會自己跟著隊長，不能再打開 party_follow。兩個留一個就好"
                self.problems.append(Problem(text, self.party.at, "config.party"))
        found = None
        if self.step_name is not None:
            found = maps.step_of(grounds, self.choices, known, self.step_name, self.sold_at_home())
            found = found or routes.step_of(known, self.step_name)
        if self.stage is not None and (found is None or (self.part and self.party is None)):
            self.problems.append(Problem(f"沒有「{self.stage}」這一段練功路線", at, "config.route"))
            return
        path = self.loader.preset_dir / routes.NAME
        told = [f for f in self.files if f.section == "config" and _entry(f.root, ("party_follow", "enabled"))]
        follows = self.part in (routes.HEAL, routes.FIGHT) or bool(told and _is_on(told[-1], "party_follow", "enabled"))
        ground = grounds.known.get(found[1].map) if found and not self.says_what_to_sell() else None
        layers = [route_layer.layers(*(found or (None, None)), follows=follows, ground=ground)]
        if self.part is not None and self.party is not None:
            leader = step(self.party.value, "leader")
            name = leader[0].value if leader and isinstance(leader[0], Scalar) else ""
            layers.append(route_layer.party_layers(self.part, str(name), found[0].key if found else ""))
        for layer in layers:
            for section, tree in layer.items():
                model = ConfigFile if section == "config" else SECTIONS[section]
                self.keep(path, route_layer.LABEL, tree, Rank.ROUTE, section, model)
        # The last file with ``includes`` decides, and that should be the player's.
        self.files.sort(key=lambda file: file.rank)

    def read_ground(self, grounds: maps.Grounds) -> None:
        """A plan without a route gets what is known of its map: what to sell, the bosses, points to walk round."""
        own = [file.root for file in self.files if file.section == "config" and file.rank >= Rank.PLAYER]
        named = [entry.value for root in own if (entry := _entry(root, ("lock_map", "map")))]
        usual = [entry.value for file in self.files if (entry := _entry(file.root, ("lock_map", "map")))]
        if not named or not isinstance(named[-1], Scalar) or not isinstance(usual[0], Scalar):
            return
        some = grounds.find(str(named[-1].value or ""))
        if len(some) != 1:
            return
        # The one of the presets has its area there.
        places = some[0].map == usual[0].value or any(
            _entry(root, ("lock_map", place)) for root in own for place in ("center", "polygon", "waypoints")
        )
        path = self.loader.preset_dir / maps.NAME
        bosses = not any(file.rank == Rank.ENCOUNTER for file in self.files)
        found = route_layer.ground_layers(some[0], places=not places, bosses=bosses, loot=not self.says_what_to_sell())
        for section, tree in found.items():
            model = ConfigFile if section == "config" else SECTIONS[section]
            self.keep(path, maps.LABEL, tree, Rank.ROUTE, section, model)
        self.files.sort(key=lambda file: file.rank)

    def says_what_to_sell(self) -> bool:
        """Of all things: then nothing is sold because of the map. With the rest to be stored what the map drops is sold
        all the same, for it is named and the rest is not. Every template has that word, and seen live a wizard sold
        nothing at all for twenty minutes."""
        own = [file.root for file in self.files if file.section == "items" and file.rank >= Rank.PLAYER]
        words = [step(entry.value, "do") for root in own if (entry := _entry(root, ("each", OTHERS)))]
        keeps = any(word and isinstance(word[0], Scalar) and word[0].value == "keep" for word in words)
        return keeps or any("sell_whitelist" in root.entries for root in own)

    def sold_at_home(self) -> set[int] | None:
        """What the town sells that the player has chosen, if any."""
        own = [file.root for file in self.files if file.rank >= Rank.PLAYER and "home" in file.root.entries]
        town = self.home_of(own[-1]) if own else None
        return {item for goods in town.shops.values() for item in goods} if town else None

    def read_gathering(self) -> None:
        """Where to hunt for what a job quest asks for: that goes over all that the player writes."""
        if not self.gathering:
            return
        presets = self.loader.preset_dir
        aside = {**exp_quests.read(presets).known, **job_quests.read_for_skills(presets)}
        found = job_quests.find({**job_quests.read(presets), **aside}, self.gathering)
        if found is None:
            self.problems.append(Problem(f"沒有「{self.gathering}」這項轉職材料"))
            return
        path = self.loader.preset_dir / job_quests.NAME
        place = found[2]
        ground = maps.read(self.loader.preset_dir).known.get(place.map) if place is not None else None
        for section, tree in route_layer.quest_layers(*found, ground, self.boss_wings()).items():
            self.keep(path, job_quests.LABEL, tree, Rank.QUEST, section, SECTIONS[section])

    def boss_wings(self) -> int:
        """job_quests.boss_wings, needed before the files are put together: the last word on it."""
        said = [
            (file.rank, at, node[0].value)
            for at, file in enumerate(self.files)
            if file.section == "config" and (node := step(file.root, "job_quests")) and isinstance(node[0], Map)
            if (node := step(node[0], "boss_wings")) and isinstance(node[0], Scalar)
        ]
        wings = max(said)[2] if said else None
        return wings if isinstance(wings, int) and not isinstance(wings, bool) else JobQuests().boss_wings

    def read_folder(self, folder: Path, label: str, root: Path, rank: Rank) -> None:
        for path in _children(folder):
            if path.is_dir() or path.suffix.lower() not in (".yaml", ".yml") or path.name.startswith("secrets."):
                continue
            here = f"{label}/{path.name}"
            if told := gone.file_word(path.stem, SourceRef(here, 1)):
                self.warnings.append(told)
                continue
            if path.suffix != ".yaml" or path.stem not in SECTIONS:
                known = "、".join(f"{s}.yaml" for s in SECTIONS)
                self.warnings.append(Problem(f"這個檔案沒有載入，檔名要是 {known} 其中之一", SourceRef(here, 1)))
                continue
            self.read(path, here, root, rank, path.stem, SECTIONS[path.stem], SourceRef(here, 1))

    def read_plan(self, path: Path, label: str, root: Path) -> None:
        """One file with everything: config.yaml's fields at the top, each other file's under the name of that file."""
        opened = self.open(path, label, root, SourceRef(label, 1))
        if opened is None:
            return
        self.keep_plan(opened[0], label, opened[1], Rank.PROFILE)

    def keep_plan(self, real: Path, label: str, tree: Map, rank: Rank) -> None:
        parts = {name: entry for name, entry in tree.entries.items() if name in SECTIONS and name != "config"}
        rest = Map({name: entry for name, entry in tree.entries.items() if name not in parts}, tree.at)
        self.keep(real, label, rest, rank, "config", ConfigFile)
        for name, entry in parts.items():
            part = entry.value
            if isinstance(part, Map):
                self.keep(real, label, part, rank, str(name), SECTIONS[str(name)])
            else:
                self.problems.append(Problem("要寫成「欄位: 值」，並往右縮排", part.at, str(name)))

    def read(
        self, path: Path, label: str, root: Path, rank: Rank, section: str, model: type[BaseModel], asked: SourceRef
    ) -> _File | None:
        """Reads and checks one file."""
        opened = self.open(path, label, root, asked)
        return self.keep(opened[0], label, opened[1], rank, section, model) if opened else None

    def open(self, path: Path, label: str, root: Path, asked: SourceRef) -> tuple[Path, Map] | None:
        """It must really be inside its root, links followed."""
        try:
            real = path.resolve(strict=True)
            inside = real.is_relative_to(root.resolve(strict=True))
        except (OSError, RuntimeError):
            self.problems.append(Problem(f"檔案讀不到：{label}", asked))
            return None
        if not inside:
            self.problems.append(Problem(f"「{label}」連到設定資料夾外面，不能使用", asked))
            return None
        if not real.is_file():
            self.problems.append(Problem(f"「{label}」不是檔案", asked))
            return None
        self.count += 1
        if self.count > MAX_FILES:
            if self.count == MAX_FILES + 1:
                self.problems.append(Problem(f"設定檔太多，最多 {MAX_FILES} 個", asked))
            return None
        tree = read_file(real, label, self.problems)
        return None if tree is None else (real, tree)

    def keep(self, real: Path, label: str, tree: Map, rank: Rank, section: str, model: type[BaseModel]) -> _File:
        self.warnings += gone.drop(section, tree)
        if section == "config":
            shortcuts.write_out_switch(tree)
        self.problems += check(model, tree, (section,))
        if section == "items":
            shortcuts.write_out_words(tree)
        if section == "config":
            auto_use.tidy(tree)
        file = _File(label, rank, section, model, tree, real)
        file.names = names_of(model, tree, section)
        self.files.append(file)
        return file

    def read_includes(self) -> None:
        """Only control files choose the includes: the last one that has ``includes`` replaces the whole list."""
        wanted: list[tuple[str, SourceRef]] = []
        for file in self.files:
            if file.section == "config" and (entry := file.root.entries.get("includes")):
                wanted = _texts(entry.value)
        if self.job:
            wanted = [(self.job, SourceRef(self.job, 1))]
        for rel, asked in wanted:
            self.include(rel, asked, None, ())

    def include(self, rel: str, asked: SourceRef, category: str | None, chain: tuple[tuple[str, str], ...]) -> None:
        parts = rel.split("/")
        if (
            any(part in ("", ".", "..") or part != part.strip(" .") for part in parts)
            or any(c in rel for c in '\\:*?"<>|')
            or len(parts) < 2
            or parts[0] not in CATEGORIES
            or not rel.endswith(".yaml")
        ):
            text = f"不能引入「{rel}」：只能寫 jobs/ 或 encounters/ 開頭的相對路徑，副檔名是 .yaml，不能有「..」"
            self.problems.append(Problem(text, asked))
            return
        if category and parts[0] != category:
            self.problems.append(Problem(f"{category}/ 的檔案只能再引入 {category}/ 的檔案，不能引入「{rel}」", asked))
            return
        # The first folder that has the file wins and the file is taken whole, even if it turns out to be broken.
        root, label = next(
            ((root, label) for root, label in self.roots if os.path.lexists(root.joinpath(*parts))), (None, "")
        )
        if root is None:
            where = "、".join(label + rel for _, label in self.roots)
            self.problems.append(Problem(f"找不到引入的檔案「{rel}」，找過：{where}", asked))
            return
        path = root.joinpath(*parts)
        key = os.path.normcase(os.path.realpath(path))
        open_keys = [k for k, _ in chain]
        if key in open_keys:
            loop = " → ".join([*(r for _, r in chain[open_keys.index(key) :]), rel])
            self.problems.append(Problem(f"引入繞成一圈：{loop}", asked))
            return
        if first := self.included.get(key):
            self.problems.append(Problem(f"「{rel}」重複引入，{first.file} 第 {first.line} 行已經引入過", asked))
            return
        self.included[key] = asked
        rank, model = CATEGORIES[parts[0]]
        # Files nested in this one go below it, so its place in the list is after theirs.
        file = self.read(path, label + rel, root, rank, "config", model, asked)
        if file is None:
            return
        self.files.remove(file)
        if entry := file.root.entries.get("includes"):
            for nested, at in _texts(entry.value):
                self.include(nested, at, parts[0], (*chain, (key, rel)))
        self.files.append(file)

    # --- names ---

    def resolve_names(self) -> tuple[dict[tuple[str, Ref], Resolved], str]:
        plain: list[PlacedName] = []
        for file in self.files:
            for placed in file.names:
                wrong = special_problem(placed.use)
                if wrong is None:
                    plain.append(placed)
                elif wrong:
                    self.problems.append(Problem(wrong, placed.source, placed.path))
        homes: list[tuple[str, Ref]] = [("map", town.map) for file in self.files if (town := self.home_of(file.root))]
        eaten: list[tuple[str, Ref]] = [("item", id_) for file in self.files for id_ in auto_use.meant(file.root)]
        try:
            written = [(p.use.domain, p.use.ref) for p in plain]
            table, version = look_up(self.loader.catalog, [*written, *homes, *eaten])
            every = [(p.use.domain, p.use.ref) for file in self.files for p in file.names]
            add_givers(self.loader.catalog, table, every, version)
            auto_use.settle(table, eaten, (p.use for p in plain))
        except CatalogChanged:
            self.problems.append(Problem("名稱目錄在核對途中換了版本，請再試一次"))
            return {}, "none"
        for placed in plain:
            found = table[(placed.use.domain, placed.use.ref)]
            if not auto_use.is_shared(placed.use, found) and (problem := problem_of(placed, found)):
                self.problems.append(problem)
        for file in self.files:
            self.refuse_lost_numbers(file, table)
            self.mark_keys(file, table)
        return table, version

    def refuse_lost_numbers(self, file: _File, table: Mapping[tuple[str, Ref], Resolved]) -> None:
        """波利 #1002 without quotes is 波利 and a comment: it would quietly mean every 波利."""
        shared = [
            p for p in file.names if (e := table.get((p.use.domain, p.use.ref))) and e.status == "resolved" and e.ids
        ]
        if not shared:
            return
        lines = file.path.read_text(encoding="utf-8-sig", errors="replace").splitlines()
        for placed in shared:
            at = placed.source
            rest = lines[at.line - 1][at.column - 1 :] if at.line <= len(lines) else ""
            if lost := re.match(re.escape(str(placed.use.ref)) + r"\s+#(\d+)", rest):
                text = f'「{placed.use.ref}」後面的編號被當成註解，要加引號寫成 "{placed.use.ref} #{lost[1]}"'
                self.problems.append(Problem(text, at, placed.path))

    def mark_keys(self, file: _File, table: Mapping[tuple[str, Ref], Resolved]) -> None:
        """Lets the merge see that 波利 in one file and PORING in another are one key; in one file that is an error."""
        seen: dict[tuple[str, object], Entry] = {}
        for placed in file.names:
            if not placed.use.is_key:
                continue
            path = placed.use.path
            entry = _entry(file.root, path)
            if entry is None:
                continue
            entry.ident = ident(placed.use.domain, placed.use.ref, table)
            mark = (LoadedProfile.path_of(*path[:-1]), entry.ident)
            if first := seen.get(mark):
                text = f"「{placed.use.ref}」和第 {first.at.line} 行指的是同一個，請合成一條"
                self.problems.append(Problem(text, entry.at, placed.path))
            else:
                seen[mark] = entry

    # --- merging ---

    def builds_of(self, profile: LoadedProfile) -> dict[int, builds.Build]:
        jobs = builds.read(self.loader.preset_dir)
        changes = profile.settings.config.job_change
        last = job_names.ids(changes[-1].to) if changes else ()
        found, known = builds.pick(jobs, wanted := profile.settings.config.build, last)
        if self.party is not None and builds.is_auto(wanted):
            found |= builds.for_party(jobs, last, roles.HELPERS)
        if not known:
            text = f"沒有「{wanted}」這個流派，可以寫 自動，或：{'、'.join(builds.style_names(jobs))}"
            self.problems.append(Problem(text, profile.where("config", "build"), "config.build"))
        return found

    def quests_of(self, profile: LoadedProfile) -> dict[str, job_quests.JobQuest]:
        known = job_quests.read(self.loader.preset_dir)
        wanted = [change.to for change in profile.settings.config.job_change if not change.npc]
        return {name: known[name] for name in wanted if name in known}

    def exp_quests_of(self, profile: LoadedProfile) -> exp_quests.ExpQuests:
        """On a route that finds its own maps all of them; where the player has named the maps only what is there."""
        config = profile.settings.config
        if not config.exp_quests.enabled:
            return exp_quests.ExpQuests()
        known = exp_quests.read(self.loader.preset_dir)
        if self.route and not self.choices:
            return known
        maps_ = [choice.ground.map for choice in self.choices]
        if not maps_ and config.lock_map.map is not None:
            maps_ = [profile.names.label("map", config.lock_map.map)]
        return known.only(frozenset(name.casefold() for name in maps_))

    def lessons_of(self, profile: LoadedProfile) -> dict[str, job_quests.JobQuest]:
        """The quests for skills. On maps that the player has named they wait until all the materials are there."""
        if not profile.settings.items.craft_arrows.enabled or not self.route:
            return {}
        return dict(job_quests.read_for_skills(self.loader.preset_dir))

    def training_of(self, profile: LoadedProfile) -> routes.Training | None:
        if not self.route:
            return None
        known = routes.read(self.loader.preset_dir)
        if not self.choices and not routes.is_known(known, self.route):
            names = "、".join(dict.fromkeys(route.name for route in known))
            text = (
                f"沒有「{self.route}」這條練功路線，也沒有這張地圖。可以寫 自動、組隊、"
                f"地圖的代號或名稱，例如 pay_fild02，或：{names}"
            )
            self.problems.append(Problem(text, profile.where("config", "route"), "config.route"))
            return None
        styles = profile.builds or builds.pick(builds.read(self.loader.preset_dir), builds.AUTO[0])[0]
        if self.choices:
            ways = routes.pick(known, builds.AUTO[0], styles)
            plan, leads = self.name or DEFAULT_NAME, self.party is not None
            return maps.training(
                plan, self.stage, self.choices, ways, lambda way: routes.asides(known, way), leads=leads
            )
        alone, leading = self.route, None
        if self.party is not None:
            leading = routes.pick(known, routes.PARTY[0], styles)
            alone = builds.AUTO[0] if self.route.casefold() in routes.PARTY else self.route
        by_job = routes.pick(known, alone, styles)
        return routes.training(self.name or DEFAULT_NAME, self.stage, by_job, known, leading)

    def home_of(self, config: Map) -> Town | None:
        """The town that ``home`` names. One that is not known is a mistake."""
        entry = config.entries.get("home")
        name = entry.value.value if entry and isinstance(entry.value, Scalar) else None
        if entry is None or not isinstance(name, str) or not name.strip():
            return None
        if (town := self.towns.find(name)) is None:
            text = f"不認得城鎮「{name}」，可以寫的有：{self.towns.labels}"
            problem = Problem(text, entry.value.at, "config.home")
            if problem not in self.problems:
                self.problems.append(problem)
        return town

    def write_out(self, layers: list[Layer], table: Mapping[tuple[str, Ref], Resolved]) -> Map:
        """All layers as one, with what is written short written out."""
        draft = without_off(merge_layers(layers, table))
        assert isinstance(draft, Map)
        draft = auto_use.write_out(draft, table, [], [])
        entry = _entry(draft, ("config", "home"))
        town = self.home_of(config) if entry and isinstance(config := draft.entries["config"].value, Map) else None
        if town is not None and entry is not None:
            written = shortcuts.own_potions_first(shortcuts.write_out_items(draft, table, {}, []), table)
            besides = shortcuts.bought_besides(written, table)
            gear = self.towns.gear if shortcuts.buys_gear(written) else ()
            afar = self.towns.armouries_but(town, _weapons()) if gear else {}
            home = shortcuts.home_layer(
                town, shortcuts.bought(written, table), entry.at, besides, gear=gear, afar=self.towns.sold_in(afar)
            )
            layers = [*layers, home]
        merged = without_off(merge_layers(layers, table, self.warnings))
        assert isinstance(merged, Map)
        merged = auto_use.write_out(merged, table, self.problems, self.warnings)
        prices: dict[int, int] = {}
        for place in reversed(shortcuts.shops_of(merged)) if town else ():
            prices |= town.goods(place) or {} if town else {}
        merged = shortcuts.own_potions_first(shortcuts.write_out_items(merged, table, prices, self.problems), table)
        merged = shortcuts.within_reach(job_path.write_out(merged))
        self.warnings += shortcuts.written_twice(layers, table)
        if town is not None:
            self.warnings += shortcuts.not_sold_there(merged, table, town)
        return merged

    def merge(self, table: Mapping[tuple[str, Ref], Resolved]) -> Map:
        base = [Layer(f.rank, f.section, f.root) for f in self.files if f.rank is not Rank.ENCOUNTER]
        fights = self.matching_encounters(merge_layers(base, table), table)
        # Layers of one rank stay in the order they were read: nested first, then as listed.
        merged = self.write_out([*base, *(Layer(f.rank, f.section, f.root) for f in fights)], table)
        if self.job and isinstance(config := merged.entries["config"].value, Map):
            at = SourceRef(self.files[-1].label, 1)
            config.entries["includes"] = Entry(at, Seq([Scalar(self.job, at)], at), "includes")
        return merged

    def matching_encounters(self, base: Map, table: Mapping[tuple[str, Ref], Resolved]) -> list[_File]:
        """The encounter files for the map in use.

        Offline only the map is known, so only the map is compared: ``encounter.allow_maps`` must have the current
        map, or ``lock_map.map`` when none is given. An empty or absent list of a first file means every map; a later
        file without a list goes with the file before it, so that ``baphomet_local.yaml`` needs only what it changes.
        If no map is set, a file that names maps does not apply, but for a party follower: the leader chooses the map,
        and the planner compares it again. Whether the boss itself is there is for the planner
        to see: it must check ``encounter.boss`` against the units in sight before it uses the rules.
        """
        here: Ref | None = self.current_map
        if here is None and (config := step(base, "config")) and (lock := step(config[0], "lock_map")):
            chosen = step(lock[0], "map")
            here = chosen[0].value if chosen and isinstance(chosen[0], Scalar) else None  # type: ignore[assignment]
        wanted = ident("map", here, table) if here is not None else None
        anywhere = here is None and goes_with_leader([Layer(f.rank, f.section, f.root) for f in self.files])
        matching = []
        applies = True
        for file in self.files:
            if file.rank is not Rank.ENCOUNTER:
                continue
            entry = _entry(file.root, ("encounter", "allow_maps"))
            maps = [ref for ref, _ in _texts(entry.value)] if entry else []
            if maps:
                applies = anywhere or wanted in [ident("map", ref, table) for ref in maps]
            if applies:
                matching.append(file)
            else:
                limits = f"只用在 {'、'.join(maps)}" if maps else "跟著前一個檔案"
                text = f"沒有套用「{file.label}」：{limits}，練功地圖是 {here or '（沒有設定）'}"
                self.warnings.append(Problem(text, entry.at if entry else SourceRef(file.label, 1)))
        return matching


def _below_the_players(profile: LoadedProfile) -> LoadedProfile:
    """Who writes only ``return_weight_pct`` means that one: the presets' weight to leave with goes below it."""
    source = profile.where("config", "town_service", "resume_weight_pct")
    town = profile.settings.config.town_service
    if source is None or not source.file.startswith("presets/") or town.resume_weight_pct < town.return_weight_pct:
        return profile
    town = town.model_copy(update={"resume_weight_pct": max(0, town.return_weight_pct - RESUME_BELOW)})
    config = profile.settings.config.model_copy(update={"town_service": town})
    return replace(profile, settings=profile.settings.model_copy(update={"config": config}))


def names_of(model: type[BaseModel], root: Map, *section: str) -> list[PlacedName]:
    found = []
    for use in names_in(model, to_data(root)):
        if use.ref == "":
            # Told once already, as a value that is not a name.
            continue
        node: Node = root
        at = root.at
        for part in use.path:
            child = step(node, part)
            assert child is not None
            node, key_at = child
            at = key_at if use.is_key else node.at
        found.append(PlacedName(use, at, LoadedProfile.path_of(*section, *use.path)))
    return found


def _entry(root: Map, path: tuple[str | int, ...]) -> Entry | None:
    node: Node = root
    for part in path[:-1]:
        child = step(node, part)
        if child is None:
            return None
        node = child[0]
    return node.entries.get(path[-1]) if isinstance(node, Map) else None


def _is_on(file: _File, *path: str) -> bool:
    entry = _entry(file.root, path)
    return entry is not None and isinstance(entry.value, Scalar) and entry.value.value is True


def _texts(node: Node) -> list[tuple[str, SourceRef]]:
    items = node.items if isinstance(node, Seq) else []
    return [(item.value, item.at) for item in items if isinstance(item, Scalar) and isinstance(item.value, str)]


def _weapons() -> dict[int, tuple[str, int]]:
    return {item: (gear.kind, max(gear.power, gear.magic)) for item, gear in GEAR.items() if gear.kind}
