"""Every text in the code that a player can come to read is in Chinese, and says nothing in the words of the program."""

from __future__ import annotations

import ast
from collections.abc import Iterator
from pathlib import Path

import pytest
from speech import CJK, faults

ROOT = Path(__file__).resolve().parents[3]
CODE = ROOT / "src" / "ro_agent"

#: Modules of which nothing is shown, and why.
NOT_SHOWN = {
    "config/catalog_build.py": "makes a table, and is run by whoever changes the program",
    "config/titles.py": "keys beside their names, looked at by test_titles.py",
    "telemetry/redact.py": "words that are looked for, not said",
}
#: In these the player is told how the file is written: a key may stand alone there.
SETTINGS = ("config/", "home.py")
#: Raised where a fault in the program would show, or caught by us. The player reads ``error_words.fault_text``.
INTERNAL = frozenset(
    {"AssertionError", "BadLine", "Gap", "KeyError", "LookupError", "NotImplementedError", "RuntimeError", "TypeError",
     "ValueError"}
)  # fmt: skip


def modules() -> list[str]:
    found = [path.relative_to(CODE).as_posix() for path in CODE.rglob("*.py") if not path.name.endswith("_table.py")]
    return sorted(set(found) - set(NOT_SHOWN))


def _texts(tree: ast.Module) -> Iterator[tuple[int, str]]:
    """All literals but docstrings and patterns; what a formatted one puts in stands as "…"."""
    passed: set[int] = set()
    for node in ast.walk(tree):
        if isinstance(node, ast.Expr) and isinstance(node.value, ast.Constant):
            passed.add(id(node.value))
        elif isinstance(node, ast.Call) and isinstance(node.func, ast.Attribute):
            if getattr(node.func.value, "id", "") == "re":
                passed |= {id(part) for each in node.args for part in ast.walk(each)}
        elif isinstance(node, ast.JoinedStr):
            passed |= {id(part) for part in node.values}
    for node in ast.walk(tree):
        if id(node) in passed:
            continue
        if isinstance(node, ast.JoinedStr):
            yield node.lineno, "".join(str(p.value) if isinstance(p, ast.Constant) else "…" for p in node.values)
        elif isinstance(node, ast.Constant) and isinstance(node.value, str):
            yield node.lineno, node.value


@pytest.mark.parametrize("module", modules())
def test_a_text_for_the_player_is_chinese(module: str) -> None:
    tree = ast.parse((CODE / module).read_text(encoding="utf-8"))
    wrong = [
        f"{module}:{line} {'、'.join(found)}：{text[:120]}"
        for line, text in _texts(tree)
        if CJK.search(text) and (found := faults(text, settings=module.startswith(SETTINGS)))
    ]
    assert not wrong, "\n".join(wrong)


@pytest.mark.parametrize("module", modules())
def test_an_error_of_our_own_is_told_in_chinese(module: str) -> None:
    tree = ast.parse((CODE / module).read_text(encoding="utf-8"))
    wrong = []
    for node in ast.walk(tree):
        if not isinstance(node, ast.Raise) or not isinstance(node.exc, ast.Call) or not node.exc.args:
            continue
        kind = node.exc.func.id if isinstance(node.exc.func, ast.Name) else ast.unparse(node.exc.func)
        texts = [text for _, text in _texts(ast.Module([ast.Expr(node.exc.args[0])], []))]
        if kind not in INTERNAL and any(" " in text.strip() and not CJK.search(text) for text in texts):
            wrong.append(f"{module}:{node.lineno} {kind}：{texts[0][:120]}")
    assert not wrong, "\n".join(wrong)


@pytest.mark.parametrize("path", sorted((ROOT / "packaging").glob("*.py")), ids=lambda path: path.name)
def test_what_the_packing_tells_is_chinese(path: Path) -> None:
    """The licences and the makers keep their names, and a player sees nothing else of it: only the wording counts."""
    told = [text for _, text in _texts(ast.parse(path.read_text(encoding="utf-8"))) if CJK.search(text)]
    found = [(text, fault) for text in told for fault in faults(text, settings=True) if not fault.startswith("英文")]
    assert not found


def test_what_the_file_for_the_double_click_tells_is_chinese() -> None:
    rows = (ROOT / "packaging" / "start-agent.cmd").read_text(encoding="utf-8").splitlines()
    told = [row.partition("]")[2] for row in rows if row.startswith("::")]
    assert len(told) >= 8
    assert not [(text, found) for text in told if (found := faults(text, settings=True))]
