"""The name of the program in big letters, for the start menu. Drawn here, two dots to a cell."""

from __future__ import annotations

from textual.content import Content

from ro_agent.ui.draw import MAIN, SOFT, row, rows, spread

_LETTERS = {
    "R": ("#####.", "##..##", "##..##", "#####.", "##.##.", "##..##"),
    "O": (".####.", "##..##", "##..##", "##..##", "##..##", ".####."),
    "A": (".####.", "##..##", "##..##", "######", "##..##", "##..##"),
    "G": (".####.", "##..##", "##....", "##.###", "##..##", ".####."),
    "E": ("######", "##....", "#####.", "##....", "##....", "######"),
    "N": ("##..##", "###.##", "######", "##.###", "##..##", "##..##"),
    "T": ("######", "..##..", "..##..", "..##..", "..##..", "..##.."),
    " ": ("..",) * 6,
}
_DOTS = {("#", "#"): "█", ("#", "."): "▀", (".", "#"): "▄", (".", "."): " "}
_SHADES = (MAIN, f"{MAIN}-step-4", f"{MAIN}-step-3")

ABOUT = "自動遊玩助手"
#: Smaller than this and the name is written small.
WIDTH, HEIGHT = 72, 28


def big(word: str) -> list[str]:
    dots = [" ".join(_LETTERS[char][at] for char in word).replace(" ", ".") for at in range(6)]
    return ["".join(_DOTS[pair] for pair in zip(*dots[at : at + 2], strict=True)) for at in (0, 2, 4)]


def banner(width: int, roomy: bool) -> Content:
    if not roomy:
        return row((" RO ", f"bold $ink on {MAIN}"), (f" {ABOUT}", "bold"))
    found = [row((text, shade)) for text, shade in zip(big("RO AGENT"), _SHADES, strict=True)]
    empty, about = row(""), row((ABOUT, "bold"))
    beside = (empty, about, row(("補給、練功、回城、賣東西，都交給它", SOFT))) if width >= 96 else (empty, empty, about)
    return rows(spread(name, told, width) for name, told in zip(found, beside, strict=True))
