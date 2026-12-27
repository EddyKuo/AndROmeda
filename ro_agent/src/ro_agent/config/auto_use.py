"""``auto_use``: one line for each "when this, use that", written out into the lists that the program goes by: potions,
skills, resting and flying off (265 §5.25).

* A line of the player goes before the rules that come with the program, and takes the place of those for the same
  thing: nothing has to be said twice.
* ``never_use``, ``never_cast`` and ``never_do`` take such rules out; ``auto_use_defaults`` takes out all, or all of a
  kind.

Everything made here keeps the place of the line it comes from: a reason in the log leads there.
"""

from __future__ import annotations

from collections.abc import Hashable, Iterable, Iterator, Mapping, Sequence
from dataclasses import dataclass, field

from ro_agent.config import job_quests
from ro_agent.config.models import AutoUse
from ro_agent.config.profile import Problem, Resolved
from ro_agent.config.resolver import ident
from ro_agent.config.values import Amount, Ref
from ro_agent.config.walk import NameUse
from ro_agent.config.yaml_reader import Entry, Map, Node, Scalar, Seq, step, to_data
from ro_agent.engine.types import SourceRef
from ro_agent.rules import effects
from ro_agent.rules.boost_table import SPEED, SYRUP
from ro_agent.rules.food import MEALS

NAME, DEFAULTS = "auto_use", "auto_use_defaults"
ITEMS, SKILLS, SIT, FLY = KINDS = ("道具", "技能", "坐下", "瞬移")
_LISTS = ("recovery_items", "buffs", "status_cure_skills", "party_skills")
_MANY = ("use", "cast", "never_use", "never_cast", "never_do", "status", "missing", "friend_missing", "friend_roles")
# As a condition is called in the lists, where that differs.
CALLED = {
    "status": "when_status_active",
    "missing": "when_status_missing",
    "friend_hp_below": "target_hp_below",
    "friend_dead": "target_dead",
    "friend_missing": "target_status_missing",
    "friend_roles": "target_roles",
}
ACTIONS = ("use", "cast", "do", "never_use", "never_cast", "never_do")
# How much more than at the start there is to be when we get up again, if nobody says.
REST = 40

Names = Mapping[tuple[str, Ref], Resolved]


def tidy(config: Map) -> None:
    """``use: 肉`` as ``use: [肉]``, so that names are found in one place."""
    for rule in _items(config, NAME):
        if isinstance(rule, Map):
            for name in _MANY:
                entry = rule.entries.get(name)
                if entry is not None and isinstance(entry.value, Scalar):
                    entry.value = Seq([entry.value], entry.value.at)


def meant(config: Map) -> Iterator[int]:
    """The items that groups stand for: their names are wanted too."""
    for rule in _items(config, NAME):
        for node in _items(rule, "use") if isinstance(rule, Map) else ():
            if isinstance(node, Scalar):
                yield from effects.members(node.value) or ()


def is_shared(use: NameUse, found: Resolved) -> bool:
    """Several items have this name: here all of them are meant. Nothing is sold by such a name, only drunk."""
    return use.domain == "item" and NAME in use.path and found.status == "ambiguous" and bool(found.ids)


def settle(table: dict[tuple[str, Ref], Resolved], items: Sequence[tuple[str, Ref]], uses: Iterable[NameUse]) -> None:
    """The numbers of a group are right, whether these tables have a name for them or not."""
    for use in uses:
        found = table.get((use.domain, use.ref))
        if found is not None and is_shared(use, found):
            for item in found.ids:
                table.setdefault(("item", item), Resolved("resolved", item, str(use.ref)))
    for key in items:
        if table[key].status != "resolved" and isinstance(key[1], int):
            table[key] = Resolved("resolved", key[1])


def write_out(merged: Map, names: Names, problems: list[Problem], warnings: list[Problem]) -> Map:
    config = _map(merged, "config")
    rules = [rule for rule in _items(config, NAME) if isinstance(rule, Map)]
    kept = _kept(config)
    if not rules and len(kept) == len(KINDS):
        return _with(merged, "config", _without(config, NAME, DEFAULTS))
    work = _Work(merged, names, problems, warnings, {key: _items(config, key) for key in _LISTS})
    work.drop_kinds(kept)
    for rule in rules:
        work.line(rule)
    return work.done()


def _kept(config: Map) -> Sequence[str]:
    found = step(config, DEFAULTS)
    if found is None:
        return KINDS
    if isinstance(found[0], Seq):
        return [str(node.value) for node in found[0].items if isinstance(node, Scalar)]
    return KINDS if not isinstance(found[0], Scalar) or found[0].value is not False else ()


@dataclass(slots=True)
class _Work:
    merged: Map
    names: Names
    problems: list[Problem]
    warnings: list[Problem]
    # Those that were there; what the player writes in auto_use goes before them.
    old: dict[str, list[Node]]
    new: dict[str, list[Node]] = field(default_factory=lambda: {key: [] for key in _LISTS})
    # Potions of speed in the lines, in their order.
    fast: list[Node] = field(default_factory=list)

    # --- what comes with the program ---

    def drop_kinds(self, kept: Sequence[str]) -> None:
        if ITEMS not in kept:
            self.old["recovery_items"] = [row for row in self.old["recovery_items"] if not _is_shipped(row.at)]
            self.put("items", "boosts", {"speed": Seq([], self.merged.at)}, shipped_only=True)
            self.put("items", "potions", {"eat_found": Scalar(False, self.merged.at)}, shipped_only=True)
        if SKILLS not in kept:
            for key in _LISTS[1:]:
                self.old[key] = [row for row in self.old[key] if not _is_shipped(row.at)]
        if SIT not in kept:
            self.forget("sit_auto", ("hp_enter", "hp_exit", "sp_enter", "sp_exit"))
        if FLY not in kept:
            self.forget("teleport_auto", ("hp_below", "min_threat_weight", "single_hit_damage", "on_deadly_blow"))
            self.put("config", "lock_map", {"max_hostiles": Scalar(0, self.merged.at)}, shipped_only=True)

    def forget(self, part: str, names: Sequence[str]) -> None:
        config = _map(self.merged, "config")
        row = _map(config, part)
        ours = [name for name in names if (e := row.entries.get(name)) is not None and _is_shipped(e.at)]
        self.merged = _with(self.merged, "config", _with(config, part, _without(row, *ours)))
        self.put("config", part, {"enabled": Scalar(False, row.at)}, shipped_only=True)

    def put(
        self,
        section: str,
        part: str,
        values: Mapping[str, Node],
        *,
        at: SourceRef | None = None,
        shipped_only: bool = False,
    ) -> None:
        """Sets values of ``section.part``. ``shipped_only``: not where the player has written one."""
        whole = _map(self.merged, section)
        row = _map(whole, part)
        entries = dict(row.entries)
        for name, value in values.items():
            old = entries.get(name)
            if shipped_only and old is not None and not _is_shipped(old.at):
                continue
            entries[name] = Entry(at or value.at, value, name)
        self.merged = _with(self.merged, section, _with(whole, part, Map(entries, row.at)))

    # --- one line ---

    def line(self, rule: Map) -> None:
        action = next((name for name in ACTIONS if _is_written(rule, name)), None)
        if action == "use":
            self.use(rule)
        elif action == "cast":
            self.cast(rule)
        elif action == "do":
            self.do(rule)
        elif action is not None:
            self.never(rule, action)

    def use(self, rule: Map) -> None:
        items = self.things(rule, "use")
        marks = [mark for node in items if (mark := self.mark("item", node)) is not None]
        if _is_written(rule, "missing"):
            self.fast += [node for node in items if self.mark("item", node) in _FAST_MARKS]
        self.old["recovery_items"] = list(self.unlike(self.old["recovery_items"], "item", marks, rule))
        # Healing above this line is tried first.
        before = len(self.new["buffs"])
        for index, node in enumerate(items):
            row = self.conditions(rule)
            row["item"] = Entry(rule.at, node, "item")
            row["mine"] = Entry(rule.at, Scalar(True, rule.at), "mine")
            if index:
                row["or_else"] = Entry(rule.at, Scalar(True, rule.at), "or_else")
            if before:
                row["after_skills"] = Entry(rule.at, Scalar(before, rule.at), "after_skills")
            self.new["recovery_items"].append(Map(row, rule.at))

    def cast(self, rule: Map) -> None:
        skills = _items(rule, "cast")
        friend = any(_is_written(rule, name) for name in CALLED if name.startswith("friend"))
        marks = [mark for node in skills if (mark := self.mark("skill", node)) is not None]
        where = "party_skills" if friend else "buffs"
        for key in ("party_skills",) if friend else ("buffs", "status_cure_skills"):
            self.old[key] = list(self.unlike(self.old[key], "skill", marks, rule))
        for node in skills:
            if not friend and (wrong := self.never_due(rule, node)):
                self.problems.append(Problem(wrong, node.at, f"config.{NAME}"))
            row = self.conditions(rule)
            row["skill"] = Entry(rule.at, node, "skill")
            self.new[where].append(Map(row, rule.at))

    def never_due(self, rule: Map, skill: Node) -> str:
        if any(_is_written(rule, name) for name in ("status", "missing", "cooldown_sec", "spirits_below")):
            return ""
        mark = self.mark("skill", skill)
        if mark is None or not isinstance(mark[1], int):
            return ""
        if effects.refills(mark[1], hp=_is_written(rule, "hp_below"), sp=_is_written(rule, "sp_below")):
            return ""
        return (
            f"「{_text(skill)}」不會補 HP 或 SP，只寫 HP、SP 會一直重放。"
            "請再寫 missing（身上沒有這個狀態才放）或 cooldown_sec（隔幾秒放一次）"
        )

    def do(self, rule: Map) -> None:
        found = {name: entry.value for name, entry in rule.entries.items()}
        on = Scalar(True, rule.at)
        if _text(found["do"]) == FLY:
            self.put("config", "teleport_auto", {"enabled": on}, at=rule.at)
            if "hp_below" in found:
                self.put("config", "teleport_auto", {"hp_below": found["hp_below"]}, at=rule.at)
                return
            most = step(_map(_map(self.merged, "config"), "lock_map"), "max_hostiles")
            if most is None or most[1].file != job_quests.LABEL:
                many = found["min_aggressives"]
                limit = many.value - 1 if isinstance(many, Scalar) and isinstance(many.value, int) else 0
                self.put("config", "lock_map", {"max_hostiles": Scalar(limit, many.at)}, at=rule.at)
            return
        name = "hp" if "hp_below" in found else "sp"
        low = found[f"{name}_below"]
        sit = _map(_map(self.merged, "config"), "sit_auto")
        until = found.get("until") or self.rest_until(low, step(sit, f"{name}_exit"))
        always = [*_items(sit, "always"), Scalar(name, rule.at)]
        values = {"enabled": on, f"{name}_enter": low, f"{name}_exit": until, "always": Seq(always, rule.at)}
        self.put("config", "sit_auto", values, at=rule.at)

    def rest_until(self, low: Node, usual: tuple[Node, SourceRef] | None) -> Node:
        least = _amount(low)
        there = None if usual is None else _amount(usual[0])
        if usual is not None and there and there.percent == least.percent and there.value > least.value:
            return usual[0]
        if not least.percent:
            text = "低於多少是固定數值時，要用 until 寫休息到多少"
            self.problems.append(Problem(text, low.at, f"config.{NAME}"))
        return Scalar(str(Amount(min(100, least.value + REST), True)) if least.percent else least.value + 1, low.at)

    def never(self, rule: Map, action: str) -> None:
        nodes = self.things(rule, action)
        if action == "never_do":
            for node in nodes:
                part = "teleport_auto" if _text(node) == FLY else "sit_auto"
                self.put("config", part, {"enabled": Scalar(False, node.at)}, at=node.at)
            return
        domain, lists = ("item", _LISTS[:1]) if action == "never_use" else ("skill", _LISTS[1:])
        marks = {self.mark(domain, node) for node in nodes}
        gone = 0
        for key in lists:
            rest = [r for r in self.old[key] if not (_is_shipped(r.at) and self.mark_of(r, domain) in marks)]
            gone += len(self.old[key]) - len(rest)
            self.old[key] = rest
        if domain == "item":
            speed = _items(_map(_map(self.merged, "items"), "boosts"), "speed")
            slow = [node for node in speed if self.mark("item", node) not in marks]
            if len(slow) < len(speed):
                gone += 1
                self.put("items", "boosts", {"speed": Seq(slow, rule.at)}, at=rule.at)
            # What is found is eaten without a rule.
            potions = _map(_map(self.merged, "items"), "potions")
            if food := [node for node in nodes if (mark := self.mark("item", node)) and mark[1] in MEALS]:
                gone += 1
                self.put("items", "potions", {"never_eat": Seq([*_items(potions, "never_eat"), *food], rule.at)})
        if not gone:
            text = f"內建規則本來就沒有用到「{'、'.join(map(_text, _items(rule, action)))}」，這一條沒有作用"
            self.warnings.append(Problem(text, rule.at, f"config.{NAME}"))

    # --- rows ---

    def shared(self, ref: object) -> tuple[int, ...]:
        """All the items that have this one name."""
        known = self.names.get(("item", ref)) if isinstance(ref, str) else None
        return known.ids if known is not None and known.status == "ambiguous" else ()

    def things(self, rule: Map, action: str) -> list[Node]:
        """What is named, with each group written out."""
        life, spirit = _is_written(rule, "hp_below"), _is_written(rule, "sp_below")
        found: list[Node] = []
        for node in _items(rule, action):
            ref = node.value if isinstance(node, Scalar) else None
            if effects.is_group(ref) and action == "use" and life == spirit:
                text = f'"{ref}" 要配 hp_below 或 sp_below 其中一種，才知道要挑哪些'
                self.problems.append(Problem(text, node.at, f"config.{NAME}"))
            elif (some := effects.members(ref, hp=life or not spirit, sp=spirit or not life)) is not None:
                found += [Scalar(item, node.at) for item in some]
            elif shared := self.shared(ref):
                found += [Scalar(item, node.at) for item in shared]
            else:
                found.append(node)
        return found

    def conditions(self, rule: Map) -> dict[str | int, Entry]:
        return {
            CALLED.get(str(name), name): Entry(entry.at, entry.value, CALLED.get(str(name), name))
            for name, entry in rule.entries.items()
            if name not in (*ACTIONS, "off", "until") and _is_written(rule, str(name))
        }

    def unlike(self, rows: list[Node], domain: str, marks: Sequence[Hashable], rule: Map) -> Iterator[Node]:
        """The rules that came with the program, without those that the line takes the place of."""
        line = Map(self.conditions(rule), rule.at)
        cured = {self.mark("status", node) for node in _items(line, "when_status_active")}
        for row in rows:
            if not isinstance(row, Map) or not _is_shipped(row.at) or self.mark_of(row, domain) not in marks:
                yield row
            elif (ends := _items(row, "when_status_active")) and _purpose(row, domain) == {"active"}:
                rest = [node for node in ends if self.mark("status", node) not in cured]
                if rest:
                    yield _with(row, "when_status_active", Seq(rest, row.at))
            elif not _purpose(row, domain) & _purpose(line, domain):
                yield row

    def mark_of(self, row: Node, domain: str) -> Hashable:
        found = step(row, domain)
        return None if found is None else self.mark(domain, found[0])

    def mark(self, domain: str, node: Node) -> tuple[str, Hashable] | None:
        ref = node.value if isinstance(node, Scalar) else None
        return ident(domain, ref, self.names) if isinstance(ref, int | str) and not isinstance(ref, bool) else None

    def done(self) -> Map:
        if self.fast:
            self.put("items", "boosts", {"speed": Seq(self.fast, self.fast[0].at)}, at=self.fast[0].at)
        lists = {key: [*self.new[key], *self.old[key]] for key in _LISTS}
        if not any(self.mark_of(row, "item") == ("item", SYRUP) for row in lists["recovery_items"]):
            # Nobody would drink it.
            self.put("items", "boosts", {"syrups": Scalar(0, self.merged.at)}, shipped_only=True)
        config = _without(_map(self.merged, "config"), NAME, DEFAULTS)
        for key, rows in lists.items():
            if rows or key in config.entries:
                at = rows[0].at if rows else config.entries[key].at
                config = _with(config, key, Seq(rows, at))
        return _with(self.merged, "config", config)


_FAST_MARKS = frozenset(("item", item) for item in SPEED)


def _purpose(row: Map, domain: str) -> set[str]:
    """What a rule is for. Two for the same thing and the same purpose are one too many."""
    if domain == "skill":
        for name, what in (("target_dead", "dead"), ("target_hp_below", "heal"), ("target_status_missing", "friend")):
            if _is_written(row, name):
                return {what}
        for name in ("when_status_active",):
            if _is_written(row, name) and not _is_written(row, "when_status_missing"):
                return {"active"}
        return {"own"}
    gates = {"hp_below": "hp", "sp_below": "sp", "ap_below": "ap"}
    found = {what for name, what in gates.items() if _is_written(row, name)}
    if found:
        return found
    return {"active"} if _is_written(row, "when_status_active") else {"missing"}


def _is_shipped(at: SourceRef) -> bool:
    return at.file.startswith("presets/")


def _is_written(rule: Map, name: str) -> bool:
    """``friend_dead: false`` and an empty list say no more than nothing does."""
    entry = rule.entries.get(name)
    if entry is None:
        return False
    if isinstance(entry.value, Seq):
        return bool(entry.value.items)
    return not isinstance(entry.value, Scalar) or entry.value.value not in (None, False)


def _amount(node: Node) -> Amount:
    return Amount.parse(node.value if isinstance(node, Scalar) else None)


def _text(node: Node) -> str:
    return str(to_data(node))


def _map(node: Map, name: str | int) -> Map:
    entry = node.entries.get(name)
    return entry.value if entry is not None and isinstance(entry.value, Map) else Map({}, node.at)


def _items(node: Map, name: str) -> list[Node]:
    entry = node.entries.get(name)
    return list(entry.value.items) if entry is not None and isinstance(entry.value, Seq) else []


def _with(node: Map, name: str, value: Node) -> Map:
    old = node.entries.get(name)
    return Map(node.entries | {name: Entry(value.at if old is None else old.at, value, name)}, node.at)


def _without(node: Map, *names: str) -> Map:
    return Map({name: entry for name, entry in node.entries.items() if name not in names}, node.at)


WORDS = tuple(name for name in AutoUse.model_fields if name != "off")
