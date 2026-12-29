"""Who may import whom, read from the source. The parts of the program can be changed, tested and understood one by one
only as long as this holds, and nothing else would notice when it no longer does."""

from __future__ import annotations

import ast
from collections.abc import Iterable, Iterator
from functools import cache
from pathlib import Path

ROOT = Path(__file__).parents[2] / "src" / "ro_agent"

#: What a package may import besides itself: a package, or one module of it. The modules at the top put everything
#: together (app, live, cli …) and may import all of it.
MAY = {
    "engine": ("config", "rules"),
    "rules": ("engine",),
    # The words of the game that everybody uses, and nothing of the run. ``whole_file`` only writes files.
    "config": ("rules", "engine.types", "whole_file"),
    "behavior": ("engine", "rules", "config"),
    "ipc": ("engine", "rules", "config"),
    "sources": ("engine", "rules", "config", "ipc"),
    "telemetry": ("engine", "rules", "config", "whole_file"),
    "ui": ("engine", "rules"),
}

#: What goes the wrong way all the same. A line that is not needed any more must go; no line may be added without a
#: reason that is written here.
EXCEPTIONS = {
    # A condition is read with the settings and the names it stands in.
    ("rules.conditions", "config.models"),
    ("rules.conditions", "config.profile"),
    ("rules.conditions", "config.values"),
    ("rules.names", "config.profile"),
    ("rules.names", "config.values"),
    # What the console and the game show of the settings.
    ("config.listing", "engine.play"),
    ("config.validate", "engine.ports"),
    ("config.validate", "engine.view"),
    # A replay is a source, and what it is compared with is a recording.
    ("sources.replay", "telemetry.compare"),
    ("sources.replay", "telemetry.format"),
    ("telemetry.replay_runner", "sources.replay"),
    # The menu shows what the starter knows.
    ("ui.start", "starter"),
}

#: The modules of ``behavior`` that import each other in a ring, so that none can be loaded, moved or tested without
#: the others. The ring may only get smaller: whoever takes an edge out deletes it here.
RING = {
    "company": "town.travel",
    "job_quest.beset": "recovery town.fly_on",
    "job_quest.lessons": "job_quest.offers town.goods",
    "job_quest.offers": "company town.goods town.jobs",
    "recovery": "town.goods",
    "town.fly_on": "recovery",
    "town.goods": "job_quest.lessons",
    "town.jobs": "town.goods town.travel",
    "town.travel": "job_quest.beset town.fly_on town.goods town.wing_shops",
    "town.wing_shops": "town.goods town.travel",
}

#: Inside the ring whole modules are imported and no names of them: with a name the order of loading would decide
#: whether the program starts at all.
NAMES_IN_THE_RING: set[tuple[str, str]] = set()


@cache
def modules() -> dict[str, Path]:
    found = {}
    for path in ROOT.rglob("*.py"):
        parts = path.relative_to(ROOT).with_suffix("").parts
        found[".".join(parts[:-1] if parts[-1] == "__init__" else parts)] = path
    return found


def _imports(node: ast.AST) -> Iterator[ast.Import | ast.ImportFrom]:
    """Those inside of functions too, but not what only the type checker sees."""
    for child in ast.iter_child_nodes(node):
        if isinstance(child, ast.Import | ast.ImportFrom):
            yield child
        elif isinstance(child, ast.If) and "TYPE_CHECKING" in ast.unparse(child.test):
            for other in child.orelse:
                yield from _imports(ast.Module([other], []))
        else:
            yield from _imports(child)


def _targets(node: ast.Import | ast.ImportFrom) -> Iterator[tuple[str, str | None]]:
    """The module, and the name that is taken from it; None: the module itself."""
    if isinstance(node, ast.Import):
        wanted = [(alias.name, None) for alias in node.names]
    else:
        assert not node.level, "imports are written in full here"
        whole = [f"{node.module}.{alias.name}" for alias in node.names]
        wanted = [(name, None) if _own(name) in modules() else (node.module or "", name) for name in whole]
    for name, taken in wanted:
        if name.split(".")[0] == "ro_agent":
            yield _own(name), taken


def _own(name: str) -> str:
    return name.removeprefix("ro_agent").removeprefix(".")


@cache
def edges() -> dict[tuple[str, str], bool]:
    """Who imports whom, and whether it takes names out of it."""
    found: dict[tuple[str, str], bool] = {}
    for module, path in modules().items():
        for node in _imports(ast.parse(path.read_text(encoding="utf-8"))):
            for target, name in _targets(node):
                if target != module:
                    found[module, target] = found.get((module, target), False) or name is not None
    return found


def package(module: str) -> str:
    """ "" for the modules at the top."""
    first = module.split(".")[0]
    return first if first in MAY else ""


def allowed(module: str, target: str) -> bool:
    ours = package(module)
    # "": the package itself, for its version.
    if not ours or target == "" or package(target) == ours:
        return True
    return any(target == other or target.startswith(f"{other}.") for other in MAY[ours])


def ring() -> set[tuple[str, str]]:
    """Who imports somebody that comes back to them. The one between the starter and its menu is in EXCEPTIONS."""
    pairs = [pair for pair in edges() if pair not in EXCEPTIONS]
    ways: dict[str, set[str]] = {}
    for module, target in pairs:
        ways.setdefault(module, set()).add(target)

    @cache
    def reached(module: str) -> frozenset[str]:
        seen: set[str] = set()
        ahead = [module]
        while ahead:
            for target in ways.get(ahead.pop(), ()):
                if target not in seen:
                    seen.add(target)
                    ahead.append(target)
        return frozenset(seen)

    return {(module, target) for module, target in pairs if module in reached(target)}


def told(pairs: Iterable[tuple[str, str]]) -> str:
    return "\n".join(f"  {module} -> {target}" for module, target in sorted(pairs))


def test_every_package_has_its_place() -> None:
    packages = {path.parent.name for path in ROOT.glob("*/__init__.py")}
    assert packages == set(MAY)


def test_nobody_imports_against_the_direction() -> None:
    wrong = {pair for pair in edges() if not allowed(*pair)}
    assert not wrong - EXCEPTIONS, f"against the direction of the layers:\n{told(wrong - EXCEPTIONS)}"
    assert not EXCEPTIONS - wrong, f"not needed any more, delete it from EXCEPTIONS:\n{told(EXCEPTIONS - wrong)}"


def test_the_ring_gets_only_smaller() -> None:
    known = {(f"behavior.{module}", f"behavior.{to}") for module, all_ in RING.items() for to in all_.split()}
    now = ring()
    assert not now - known, f"new in the ring of modules that import each other:\n{told(now - known)}"
    assert not known - now, f"out of the ring, delete it from RING:\n{told(known - now)}"


def test_in_the_ring_only_whole_modules_are_imported() -> None:
    names = {pair for pair in ring() if edges()[pair]}
    known = {(f"behavior.{module}", f"behavior.{target}") for module, target in NAMES_IN_THE_RING}
    assert not names - known, f"import the module here, not names of it:\n{told(names - known)}"
    assert not known - names, f"not needed any more, delete it from NAMES_IN_THE_RING:\n{told(known - names)}"
