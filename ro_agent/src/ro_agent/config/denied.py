"""``deny`` of 設定.yaml: what a plan does without, and what it cannot do without.

A function that can be left out is switched off as if the plan said so, so that nothing asks the game for it later.
What is left (needs.permissions_for) keeps the plan from starting, and that is told before the game is opened.
"""

from __future__ import annotations

from collections.abc import Callable, Collection, Mapping
from dataclasses import replace

from pydantic import BaseModel

from ro_agent.config.book import HomeKeys
from ro_agent.config.gear_goals import GearGoals
from ro_agent.config.models import Settings
from ro_agent.config.needs import permissions_for
from ro_agent.config.profile import ConfigError, LoadedProfile, Problem
from ro_agent.engine.types import SourceRef
from ro_agent.rules.permissions import LABELS, REQUIRED

Places = Mapping[str, SourceRef]
_NAMES = {label: name for name, label in LABELS.items()} | {name: name for name in LABELS}


def read(keys: HomeKeys, places: Places | None = None) -> dict[str, SourceRef | None]:
    """The permissions, and where each is denied. Raises ConfigError for a word that is none."""
    problems: list[Problem] = []
    denied: dict[str, SourceRef | None] = {}
    for index, word in enumerate(keys.deny):
        at = (places or {}).get(f"deny.{index}")
        name = _NAMES.get(word)
        if name is None:
            known = "、".join(label for permission, label in LABELS.items() if permission not in REQUIRED)
            problems.append(Problem(f"沒有「{word}」這一項，可以寫的有：{known}", at, "deny"))
        elif name in REQUIRED:
            problems.append(Problem(f"「{word}」不能關，沒有它就不能執行", at, "deny"))
        else:
            denied.setdefault(name, at)
    if problems:
        raise ConfigError(problems)
    return denied


def _set(settings: Settings, path: str, value: object) -> Settings:
    def changed(model: BaseModel, parts: list[str]) -> BaseModel:
        head, *rest = parts
        new = changed(getattr(model, head), rest) if rest else value
        return model.model_copy(update={head: new})

    done = changed(settings, path.split("."))
    assert isinstance(done, Settings)
    return done


def _off(*rows: tuple[str, object]) -> Callable[[LoadedProfile], LoadedProfile]:
    def without_it(profile: LoadedProfile) -> LoadedProfile:
        settings = profile.settings
        for path, value in rows:
            settings = _set(settings, path, value)
        return replace(profile, settings=settings)

    return without_it


def _no_stats(profile: LoadedProfile) -> LoadedProfile:
    builds = {job: replace(build, stats=()) for job, build in profile.builds.items()}
    return replace(_off(("config.growth_plan.stat_targets", []))(profile), builds=builds)


def _no_skills(profile: LoadedProfile) -> LoadedProfile:
    builds = {job: replace(build, skills=()) for job, build in profile.builds.items()}
    return replace(_off(("config.growth_plan.skill_targets", []))(profile), builds=builds)


def _no_list(profile: LoadedProfile) -> LoadedProfile:
    """The list of gear goes, and with it the quests that were read for it alone: what is left is what
    ``loader.chains_of`` reads where the player has switched the list off."""
    asked = profile.settings.config.eden_quests.enabled
    kept = {name: quest for name, quest in profile.eden_quests.items() if quest.chain and quest.chain.kind != "token"}
    without_it = _off(("items.gear.goals", False))(profile)
    return replace(without_it, gear_goals=GearGoals(), eden_quests=kept if asked else {})


def _no_loot(profile: LoadedProfile) -> LoadedProfile:
    return _no_list(_off(("config.loot.mode", "none"))(profile))


# Not the storage's other half: things would go in that nobody takes out again.
_WITHOUT: Mapping[str, tuple[Callable[[LoadedProfile], LoadedProfile], str]] = {
    # What a trip to town buys cannot be done without; that keeps the plan from starting all the same.
    "act.shop.buy": (_no_list, "不照清單準備裝備"),
    "act.shop.sell": (_off(("config.town_service.auto_sell_whitelist", False)), "不賣東西"),
    "act.shop.repair": (_off(("config.town_service.auto_repair", False)), "不修理裝備"),
    "act.refine": (_off(("items.refine.enabled", False), ("items.cards.enabled", False)), "不精煉裝備，也不插卡片"),
    "act.storage.deposit": (_off(("config.town_service.auto_storage", False)), "不用倉庫，不存也不拿"),
    "act.pickup": (_no_loot, "不撿東西，也不照清單準備裝備"),
    "act.companion": (
        _off(
            ("config.companions.fight_along", False),
            ("config.companions.pet.auto_feed", False),
            ("config.companions.homunculus.auto_feed", False),
            ("config.companions.homunculus.rest_hp_below", None),
        ),
        "不指揮也不餵寵物、生命體和傭兵",
    ),
    "act.char.create": (_off(("config.character.create_if_missing", False)), "不自動建立角色"),
    "act.allocate.stat": (_no_stats, "不配素質點數"),
    "act.allocate.skill": (_no_skills, "不配技能點數"),
}


def keeps_out_of_storage(profile: LoadedProfile) -> str:
    """Why nothing is to be put into the storage for a job, as the player has written it. Empty: it may be. Not for the
    built-in ``auto_storage: false``: that one says only that no trip goes there."""
    if "act.storage.deposit" in profile.denied:
        return "設定不准存入倉庫（deny）"
    at = profile.sources.get(profile.path_of("config", "town_service", "auto_storage"))
    if profile.settings.config.town_service.auto_storage or at is None or at.file.startswith("presets/"):
        return ""
    return "設定關掉了自動存領倉（auto_storage）"


IN_THE_PLAN = "deny 有「{}」，所以{}"
IN_THE_GAME = "遊戲沒有准許「{}」，所以{}。准許以後重新載入設定就會用"


def without(profile: LoadedProfile, denied: Mapping[str, SourceRef | None], words: str = IN_THE_PLAN) -> LoadedProfile:
    """The plan as it is with that denied, and a line for each function that it had."""
    asked = {need.name for need in permissions_for(profile) if need.optional}
    warnings = list(profile.warnings)
    for name, at in denied.items():
        if name in _WITHOUT:
            leave_out, what = _WITHOUT[name]
            profile = leave_out(profile)
            if name in asked:
                warnings.append(Problem(words.format(LABELS[name], what), at, "deny"))
    return replace(profile, warnings=tuple(warnings), denied={**profile.denied, **denied})


def not_granted(profile: LoadedProfile, granted: Collection[str]) -> LoadedProfile:
    """Without what the game does not permit, as far as the plan can do without it. The same one: it permits all of
    that."""
    lacking = [need for need in permissions_for(profile) if need.optional and need.name not in granted]
    asked = [need for need in lacking if need.name not in profile.denied]
    return without(profile, {need.name: need.source for need in asked}, IN_THE_GAME) if asked else profile
