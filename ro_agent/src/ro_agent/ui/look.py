"""The dark and the light look of the console, and the small file that keeps which one the player chose."""

from __future__ import annotations

import contextlib
import json
from dataclasses import replace
from pathlib import Path
from typing import Any

from rich.terminal_theme import TerminalTheme
from textual.app import App
from textual.color import Color
from textual.theme import Theme

FILE = "畫面.json"
DARK, LIGHT = "ro-dark", "ro-light"

#: What gauges and charts are drawn with, and the shades they have of each.
GAUGES = ("primary", "secondary", "accent", "success", "warning", "error")
STEPS = 6


def _shades(theme: Theme, plain: bool = False) -> Theme:
    """A gauge begins dim and is brightest where it ends. ``part``: the cell where it ends, a quarter to three full.
    ``plain``: a terminal with few colours has none in between."""
    ground, track = Color.parse(theme.surface or ""), Color.parse(theme.variables["track"])
    for name in GAUGES:
        colour = Color.parse(getattr(theme, name))
        if plain:
            theme.variables |= {f"{name}-step-{step}": colour.hex for step in range(STEPS)}
            theme.variables |= {f"{name}-part-{n}": (track if n == 1 else colour).hex for n in (1, 2, 3)}
            continue
        for step in range(STEPS):
            theme.variables[f"{name}-step-{step}"] = ground.blend(colour, 0.5 + 0.5 * step / (STEPS - 1)).hex
        for quarters in (1, 2, 3):
            theme.variables[f"{name}-part-{quarters}"] = track.blend(colour, quarters / 4).hex
    return theme


# Night over Prontera, and the paper of an old map. What each colour means is in ui.draw: gold is where we are now and
# the purse, green is HP and all is well, blue is SP, rose is experience, red is the foe and danger.
THEMES = (
    _shades(
        Theme(
            DARK,
            primary="#e3b04b",
            secondary="#4b9be8",
            accent="#cf74b6",
            success="#52b071",
            warning="#ee8f4a",
            error="#e8646a",
            foreground="#dde4f0",
            background="#0c111c",
            surface="#141b2a",
            panel="#1f2940",
            dark=True,
            variables={
                "ink": "#10141d",
                "track": "#29344e",
                "track-line": "#3d4a68",
                "hero": "#1a2030",
                "footer-key-foreground": "#e3b04b",
                "footer-description-foreground": "#b9c2d4",
                "block-cursor-background": "#e3b04b",
                "block-cursor-foreground": "#10141d",
                "block-cursor-text-style": "bold",
                "scrollbar": "#33405e",
                "scrollbar-hover": "#4a5a80",
                "scrollbar-active": "#e3b04b",
                "scrollbar-background": "#0c111c",
                "scrollbar-background-hover": "#0c111c",
                "scrollbar-background-active": "#0c111c",
            },
        )
    ),
    _shades(
        Theme(
            LIGHT,
            primary="#8f5c00",
            secondary="#1f64b4",
            accent="#a23a83",
            success="#2a7a45",
            warning="#b04a00",
            error="#b5283c",
            foreground="#2b2417",
            background="#ebe1cb",
            surface="#fbf6ea",
            panel="#dccfb0",
            dark=False,
            variables={
                "ink": "#fffaf0",
                "track": "#e2d6bb",
                "track-line": "#c4b48f",
                "hero": "#fff9e8",
                "footer-key-foreground": "#8f5c00",
                "footer-description-foreground": "#4a402c",
                "block-cursor-background": "#8f5c00",
                "block-cursor-foreground": "#fffaf0",
                "block-cursor-text-style": "bold",
                "scrollbar": "#c4b48f",
                "scrollbar-hover": "#a8966c",
                "scrollbar-active": "#8f5c00",
                "scrollbar-background": "#ebe1cb",
                "scrollbar-background-hover": "#ebe1cb",
                "scrollbar-background-active": "#ebe1cb",
            },
        )
    ),
)


# Terminals with few colours take the nearest they have: our night blue became plain blue or teal, and what stands on it
# hard to read. So with 256 the grounds are grey, and with sixteen all colours are ones they have.
_GROUNDS = ("background", "surface", "hero", "panel", "track", "track-line")
_COLOURS = ("primary", "secondary", "accent", "success", "warning", "error", "foreground", "ink")
_FEW: dict[str, dict[str, tuple[str, str]]] = {
    "256": {
        DARK: ("#121212 #1c1c1c #262626 #303030 #444444 #626262", ""),
        LIGHT: ("#dadada #ffffff #eeeeee #c6c6c6 #d0d0d0 #a8a8a8", ""),
    },
    "standard": {
        DARK: (
            "#000000 #000000 #000000 #0000aa #0000aa #555555",
            "#ffff55 #55ffff #ff55ff #55ff55 #aa5500 #ff5555 #ffffff #000000",
        ),
        LIGHT: (
            "#aaaaaa #ffffff #ffffff #aaaaaa #aaaaaa #555555",
            "#0000aa #0000aa #aa00aa #00aa00 #aa5500 #aa0000 #000000 #ffffff",
        ),
    },
}


def themes(colours: str | None) -> tuple[Theme, ...]:
    """Dark and light for a terminal with so many colours, as Rich names it."""
    few = _FEW.get("standard" if colours == "windows" else colours or "")
    return THEMES if few is None else tuple(_with_few(theme, *few[theme.name]) for theme in THEMES)


def _with_few(theme: Theme, grounds: str, colours: str) -> Theme:
    named = dict(zip(_GROUNDS, grounds.split(), strict=True))
    if colours:
        named |= dict(zip(_COLOURS, colours.split(), strict=True))
    fields: dict[str, Any] = {name: named.pop(name) for name in list(named) if hasattr(theme, name)}
    variables = theme.variables | named
    main = fields.get("primary", theme.primary)
    for name in ("footer-key-foreground", "block-cursor-background", "scrollbar-active"):
        variables[name] = main
    variables["block-cursor-foreground"] = variables["ink"]
    variables["footer-description-foreground"] = fields.get("foreground", theme.foreground or "")
    for name in ("", "-hover", "-active"):
        variables[f"scrollbar-background{name}"] = fields["background"]
    variables["scrollbar"], variables["scrollbar-hover"] = variables["track-line"], main
    return _shades(replace(theme, variables=variables, **fields), plain=True)


def _ansi(theme: Theme) -> TerminalTheme:
    """The sixteen names of colours that Rich text uses ("yellow"), as this theme has them."""

    def rgb(colour: str | None) -> tuple[int, int, int]:
        assert colour is not None
        return int(colour[1:3], 16), int(colour[3:5], 16), int(colour[5:7], 16)

    grey, white = rgb(theme.panel), rgb(theme.foreground)
    eight = [
        grey,
        rgb(theme.error),
        rgb(theme.success),
        rgb(theme.warning),
        rgb(theme.secondary),
        rgb(theme.accent),
        rgb(theme.secondary),
        white,
    ]
    return TerminalTheme(rgb(theme.background), white, eight, eight)


ANSI_DARK, ANSI_LIGHT = map(_ansi, THEMES)


def dress(app: App[Any], theme: str) -> None:
    for each in themes(app.console.color_system):
        app.register_theme(each)
    app.ansi_theme_dark, app.ansi_theme_light = ANSI_DARK, ANSI_LIGHT
    app.theme = theme


class Look:
    """``file`` None: the choice lasts as long as the program."""

    def __init__(self, file: Path | None = None) -> None:
        self._file = file
        self.theme = self._read()

    def _read(self) -> str:
        if self._file is None:
            return DARK
        try:
            told = json.loads(self._file.read_text(encoding="utf-8"))
        except (OSError, ValueError):
            return DARK
        return LIGHT if isinstance(told, dict) and told.get("theme") == "light" else DARK

    def switch(self) -> str:
        self.theme = DARK if self.theme == LIGHT else LIGHT
        if self._file is not None:
            text = json.dumps({"theme": "light" if self.theme == LIGHT else "dark"}) + "\n"
            # A look that is not kept is no reason to disturb the run.
            with contextlib.suppress(OSError):
                self._file.parent.mkdir(parents=True, exist_ok=True)
                self._file.write_text(text, encoding="utf-8", newline="\n")
        return self.theme
