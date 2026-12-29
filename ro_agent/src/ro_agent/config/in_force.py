"""The rules in force, in the notation of ``auto_use``: what the player reads can be copied into 設定.yaml.

``python -m ro_agent.config.in_force`` writes presets/auto_use_list.txt, which becomes 範本/自動使用清單.txt: what every
job file brings (265 §5.26)."""

from __future__ import annotations

import sys
from collections.abc import Iterator
from dataclasses import dataclass
from pathlib import Path
from tempfile import TemporaryDirectory
from typing import Any

from ro_agent.config import auto_use
from ro_agent.config.models import AutoUse, RecoveryItem, SkillRule
from ro_agent.config.profile import LoadedProfile, NameTable
from ro_agent.config.reference import flow
from ro_agent.config.rule_words import sentence
from ro_agent.config.values import Amount, Ref
from ro_agent.engine.types import SourceRef
from ro_agent.rules import effects
from ro_agent.rules.conditions import keeps_up

NAME = "auto_use_list.txt"
_WORDS = {called: word for word, called in auto_use.CALLED.items()}
# How the lists say what needs no saying here.
_SILENT = ("off", "item", "skill", "or_else", "after_skills", "mine", "use_learned_max")
# These are always written as lists.
_STATES = ("status", "missing", "friend_missing")
_LISTS = ("forbid_mount", "require_mount", "monsters")
_FIRST = ("hp_below", "sp_below", "ap_below", *auto_use.CALLED)


@dataclass(frozen=True, slots=True)
class Line:
    # "{ hp_below: 55%, use: 白色藥水 }"
    text: str
    # Where the rule is written; None: a value of the program.
    source: SourceRef | None
    # One of auto_use.KINDS.
    kind: str
    # What the notation has no word for.
    note: str = ""
    # The same as a sentence: 「HP 低於 55% → 用白色藥水」.
    said: str = ""

    @property
    def place(self) -> str:
        if self.source is None or self.source.file.startswith("presets/"):
            return "內建"
        return f"{self.source.file} 第 {self.source.line} 行"


def lines(profile: LoadedProfile) -> tuple[Line, ...]:
    """From top to bottom, as they are gone through."""
    return tuple(_lines(profile))


def report(profile: LoadedProfile) -> list[str]:
    """For the check of the settings: each line with where it is written."""
    return [f"- {line.text}　# {'，'.join(filter(None, (line.place, line.note)))}" for line in lines(profile)]


def _lines(profile: LoadedProfile) -> Iterator[Line]:
    config = profile.settings.config
    fly = config.teleport_auto
    if fly.enabled and fly.hp_below is not None:
        others = {"min_threat_weight": fly.min_threat_weight, "single_hit_damage": fly.single_hit_damage}
        more = [f"{name} {value}" for name, value in others.items() if value is not None]
        more += ["on_deadly_blow"] if fly.on_deadly_blow else []
        note = f"另外還看 teleport_auto 的 {'、'.join(more)}" if more else ""
        source = profile.where("config", "teleport_auto", "hp_below")
        yield _line({"hp_below": fly.hp_below, "do": auto_use.FLY}, source, auto_use.FLY, note)
    if fly.enabled and config.lock_map.max_hostiles:
        source = profile.where("config", "lock_map", "max_hostiles")
        many = {"min_aggressives": config.lock_map.max_hostiles + 1, "do": auto_use.FLY}
        yield _line(many, source, auto_use.FLY, "打得很痛才飛" if fly.scratch_pct else "")
    yield from _items_and_skills(profile)
    for index, rule in enumerate(config.status_cure_skills):
        yield _skill(profile, rule, "status_cure_skills", index)
    for index, rule in enumerate(config.party_skills):
        yield _skill(profile, rule, "party_skills", index)
    yield from _speed(profile)
    yield from _rests(profile)


def _items_and_skills(profile: LoadedProfile) -> Iterator[Line]:
    """Potions, with the skills that go before one of them before it."""
    config = profile.settings.config
    told = 0
    row: list[tuple[int, RecoveryItem]] = []

    def item_line() -> Line:
        index, rule = row[0]
        words = _conditions(rule) | {"use": _things(profile, "item", [each.item for _, each in row], rule)}
        return _line(words, profile.where("config", "recovery_items", index), auto_use.ITEMS, names=profile.names)

    for index, item in enumerate(config.recovery_items):
        if row and not item.or_else:
            yield item_line()
            row = []
        for at in range(told, 0 if item.or_else else item.after_skills):
            yield _skill(profile, config.buffs[at], "buffs", at)
            told = at + 1
        row.append((index, item))
    if row:
        yield item_line()
    for at in range(told, len(config.buffs)):
        yield _skill(profile, config.buffs[at], "buffs", at)


def _speed(profile: LoadedProfile) -> Iterator[Line]:
    boosts, rules = profile.settings.items.boosts, profile.settings.config.recovery_items
    by_line = {_id(profile, "item", rule.item) for rule in rules if keeps_up(rule)}
    speed = [ref for ref in boosts.speed if _id(profile, "item", ref) not in by_line]
    if boosts.enabled and speed:
        words = {"missing": effects.FAST, "use": _things(profile, "item", speed, None), "only_when_fighting": True}
        source = profile.where("items", "boosts", "speed")
        yield _line(words, source, auto_use.ITEMS, "會普攻的職業才喝。要買幾瓶在 items 的 boosts")


def _rests(profile: LoadedProfile) -> Iterator[Line]:
    sit = profile.settings.config.sit_auto
    if not sit.enabled:
        return
    notes = {"hp": "有藥水或買得起時不坐", "sp": "會普攻、不靠技能補血的不坐"}
    for name, enter, leave in (("hp", sit.hp_enter, sit.hp_exit), ("sp", sit.sp_enter, sit.sp_exit)):
        if enter is not None:
            note = notes[name] if sit.only_when_needed and name not in sit.always else ""
            words = {f"{name}_below": enter} | ({"until": leave} if leave else {}) | {"do": auto_use.SIT}
            yield _line(words, profile.where("config", "sit_auto", f"{name}_enter"), auto_use.SIT, note)


def _skill(profile: LoadedProfile, rule: SkillRule, key: str, index: int) -> Line:
    words = _conditions(rule) | {"cast": _things(profile, "skill", [rule.skill], None)}
    other = [name for name in words if name not in AutoUse.model_fields]
    note = f"另外還看 {key} 的 {'、'.join(other)}" if other else ""
    words = {name: value for name, value in words.items() if name not in other}
    return _line(words, profile.where("config", key, index), auto_use.SKILLS, note, profile.names)


def _conditions(rule: RecoveryItem | SkillRule) -> dict[str, Any]:
    """Only those that are written, called as in auto_use, the main one first."""
    fields = type(rule).model_fields
    found = {
        _WORDS.get(name, name): value
        for name in fields
        if name not in _SILENT and (value := getattr(rule, name)) != fields[name].get_default()
    }
    return dict(sorted(found.items(), key=lambda pair: _FIRST.index(pair[0]) if pair[0] in _FIRST else len(_FIRST)))


def _things(profile: LoadedProfile, domain: str, refs: list[Ref], rule: RecoveryItem | None) -> Any:
    """As the player would write them: a group by its word, several of one name by that name."""
    if domain == "item" and [_id(profile, domain, ref) for ref in refs] == effects.members(effects.FAST):
        return effects.FAST
    if rule is not None and len(refs) > 1:
        for group in effects.EDIBLE:
            if refs == effects.members(f"@{group}", hp=rule.hp_below is not None, sp=rule.sp_below is not None):
                return f"@{group}"
    names = [profile.names.label(domain, ref) if isinstance(ref, int) else ref for ref in refs]
    told: dict[Any, None] = {}
    for ref, name in zip(refs, names, strict=True):
        alone = isinstance(ref, int) and str(ref) != name and names.count(name) == 1
        told[f"{name} #{ref}" if alone and "#" not in str(name) else ref if str(ref) == name else name] = None
    return next(iter(told)) if len(told) == 1 else list(told)


def _id(profile: LoadedProfile, domain: str, ref: Ref) -> Ref:
    found = profile.names.id(domain, ref)
    return ref if found is None else found


def _line(
    words: dict[str, Any], source: SourceRef | None, kind: str, note: str = "", names: NameTable | None = None
) -> Line:
    told = {name: _plain(value) if name not in _LISTS else value for name, value in words.items()}
    said = {name: _called(value, names) if name in _STATES else value for name, value in told.items()}
    return Line(flow(told), source, kind, note, sentence(said))


def _called(value: Any, names: NameTable | None) -> Any:
    """States by the name that is shown, where the file has one that only the game knows."""
    if names is None:
        return value
    found = [names.label("status", ref) for ref in (value if isinstance(value, list) else [value])]
    return found if len(found) > 1 else found[0]


def _plain(value: Any) -> Any:
    if isinstance(value, Amount):
        return str(value) if value.percent else value.value
    if isinstance(value, float) and value.is_integer():
        return int(value)
    if isinstance(value, list) and len(value) == 1:
        return value[0]
    return value


# --- the list for the player's folder ---------------------------------------------------------------

_HEAD = """自動使用清單：每種打法內建的規則

這份清單只給你看，改了沒有作用。每一行都可以抄到「設定.yaml」的 auto_use 底下再改：

plans:
  我的方案:
    auto_use:
      - { hp_below: 60%, use: [肉, 蘋果, 紅色藥水] }

撿到的食物會先吃，不在下面（items.potions 的 eat_found）。
你寫的排在內建的前面。同一樣東西、同樣用途的，以你寫的為準，內建那一行就不用了；沒寫到的照內建。
不要內建的某一條，寫 { never_use: 白色藥水 }、{ never_cast: 加速術 } 或 { never_do: 坐下 }。
全部都不要，在方案裡加一行 auto_use_defaults: false。
攻擊技能不在這裡，看「範本」裡同名打法檔的 attack_skills。
"""


def render(presets: Path) -> str:
    rows = [_HEAD]
    usual: list[str] | None = None
    paths = sorted((presets / "jobs").glob("*.yaml"))
    for path, found in zip(paths, _of_each(presets, paths), strict=True):
        common = [_told(line) for line in found if line.kind != auto_use.SKILLS]
        if usual is None:
            usual = common
            rows += ["════ 所有打法都一樣的 ════", *usual, "", "════ 各種打法的技能 ════"]
        title = path.read_text(encoding="utf-8").splitlines()[2].lstrip("# ")
        skills = [_told(line) for line in found if line.kind == auto_use.SKILLS]
        rows += ["", f"【{title}】", *(skills or ["（沒有）"])]
        rows += [row for row in common if row not in usual]
    return "\n".join(rows) + "\n"


def _of_each(presets: Path, jobs: list[Path]) -> Iterator[tuple[Line, ...]]:
    """What a plan of 設定.yaml has with each of these job files."""
    from ro_agent.config import book
    from ro_agent.config.catalog import JsonCatalog
    from ro_agent.config.loader import FileProfileLoader

    with TemporaryDirectory() as folder:
        file = Path(folder) / book.NAME
        loader = FileProfileLoader(presets, None, JsonCatalog.demo(), None, file)
        for path in jobs:
            file.write_text(f"character: {{ name: 小艾 }}\nincludes: [jobs/{path.name}]\n", encoding="utf-8")
            yield lines(loader.load(None))


def _told(line: Line) -> str:
    return f"  - {line.text}" + (f"　# {line.note}" if line.note else "")


if __name__ == "__main__":
    PRESETS = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).parents[3] / "presets"
    (PRESETS / NAME).write_text(render(PRESETS), encoding="utf-8", newline="\n")
