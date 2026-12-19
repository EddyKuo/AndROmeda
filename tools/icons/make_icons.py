"""Draws the Windows icons (.ico) for every program this repo ships.

All icons share one picture: the Andromeda constellation and galaxy on a night
sky in a rounded square (the project is called AndROmeda). Each program gets its
own sky colour and, except ro_client, a short label so they can be told apart.
The art is drawn here from shapes; nothing is taken from the game data.

    python tools/icons/make_icons.py            # write every .ico
    python tools/icons/make_icons.py --preview out.png   # also a contact sheet

C++ icons go to tools/icons/<program>.ico; CMake's ro_install_program embeds
them (CMakeLists.txt). The ro_server icons go next to each .csproj
(ApplicationIcon), so ro_server stays self-contained.
"""

from __future__ import annotations

import argparse
import math
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = Path(__file__).resolve().parents[2]
ICON_DIR = Path(__file__).resolve().parent
SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]
S = 1024  # drawing size, scaled down for each icon size

# Program -> (output path, sky top colour, sky bottom colour, label or None).
PROGRAMS: dict[str, tuple[Path, tuple[int, int, int], tuple[int, int, int], str | None]] = {
    "ro_client": (ICON_DIR / "ro_client.ico", (52, 30, 110), (12, 10, 40), None),
    "ro_studio": (ICON_DIR / "ro_studio.ico", (16, 92, 112), (6, 24, 44), "STUDIO"),
    "ro_grf_tool": (ICON_DIR / "ro_grf_tool.ico", (120, 76, 20), (36, 20, 10), "GRF"),
    "ro_lub_dump": (ICON_DIR / "ro_lub_dump.ico", (30, 96, 48), (8, 30, 16), "LUB"),
    "ro_map_survey": (ICON_DIR / "ro_map_survey.ico", (24, 70, 130), (8, 20, 48), "MAP"),
    "ro_appearance_audit": (ICON_DIR / "ro_appearance_audit.ico", (112, 30, 90), (34, 8, 30), "LOOK"),
    "ro_connect_test": (ICON_DIR / "ro_connect_test.ico", (70, 70, 84), (18, 18, 26), "NET"),
    "ro_server": (ROOT / "ro_server/src/RoServer.Host/ro_server.ico", (140, 34, 34), (40, 8, 14), "SERVER"),
    "ro_bot": (ROOT / "ro_server/tools/RoServer.Bot/ro_bot.ico", (150, 70, 20), (44, 16, 8), "BOT"),
    "ro_diff": (ROOT / "ro_server/tools/RoServer.Diff/ro_diff.ico", (120, 40, 60), (36, 10, 20), "DIFF"),
    "ro_proxy": (ROOT / "ro_server/tools/RoServer.Proxy/ro_proxy.ico", (100, 46, 30), (30, 12, 10), "PROXY"),
}

# Andromeda's main stars, projected to the icon (x, y in 0..1, relative size).
# Alpheratz, delta, Mirach, Almach, with the branch through mu and nu And.
STARS = [
    (0.20, 0.66, 1.00),  # Alpheratz
    (0.36, 0.55, 0.70),  # delta And
    (0.54, 0.46, 0.95),  # Mirach
    (0.80, 0.30, 0.90),  # Almach
    (0.50, 0.32, 0.55),  # mu And
    (0.47, 0.20, 0.45),  # nu And
]
LINES = [(0, 1), (1, 2), (2, 3), (2, 4), (4, 5)]
GALAXY = (0.40, 0.16)  # M31 sits just beside nu And


def lerp(a: tuple[int, int, int], b: tuple[int, int, int], t: float) -> tuple[int, int, int]:
    return tuple(round(a[i] + (b[i] - a[i]) * t) for i in range(3))  # type: ignore[return-value]


def rounded_mask(size: int, radius: float) -> Image.Image:
    m = Image.new("L", (size, size), 0)
    ImageDraw.Draw(m).rounded_rectangle((0, 0, size - 1, size - 1), radius=radius, fill=255)
    return m


def sky(top: tuple[int, int, int], bottom: tuple[int, int, int]) -> Image.Image:
    img = Image.new("RGBA", (S, S))
    d = ImageDraw.Draw(img)
    for y in range(S):
        d.line((0, y, S, y), fill=lerp(top, bottom, y / (S - 1)) + (255,))
    # Faint background stars, fixed positions so the output never changes.
    seed = 12345
    for _ in range(90):
        seed = (seed * 1103515245 + 12345) & 0x7FFFFFFF
        x = seed % S
        seed = (seed * 1103515245 + 12345) & 0x7FFFFFFF
        y = seed % S
        r = 2 + seed % 4
        d.ellipse((x - r, y - r, x + r, y + r), fill=(255, 255, 255, 70 + seed % 80))
    return img


def galaxy(img: Image.Image) -> None:
    layer = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    cx, cy = GALAXY[0] * S, GALAXY[1] * S + 30
    for i in range(14, 0, -1):
        w, h = 34 * i, 11 * i
        a = int(16 + 14 * (14 - i))
        d.ellipse((cx - w, cy - h, cx + w, cy + h), fill=(210, 190, 255, min(a, 200)))
    layer = layer.filter(ImageFilter.GaussianBlur(18))
    layer = layer.rotate(-28, center=(cx, cy), resample=Image.BICUBIC)
    img.alpha_composite(layer)
    core = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    ImageDraw.Draw(core).ellipse((cx - 40, cy - 22, cx + 40, cy + 22), fill=(255, 245, 225, 255))
    img.alpha_composite(core.rotate(-28, center=(cx, cy), resample=Image.BICUBIC).filter(ImageFilter.GaussianBlur(6)))


def star(d: ImageDraw.ImageDraw, x: float, y: float, r: float) -> None:
    """Four-point sparkle with a round core."""
    pts = []
    for k in range(8):
        ang = math.pi / 4 * k - math.pi / 2
        rr = r if k % 2 == 0 else r * 0.28
        pts.append((x + rr * math.cos(ang), y + rr * math.sin(ang)))
    d.polygon(pts, fill=(255, 236, 170, 255))
    c = r * 0.36
    d.ellipse((x - c, y - c, x + c, y + c), fill=(255, 255, 240, 255))


def constellation(img: Image.Image, low_detail: bool, labelled: bool) -> None:
    # With a label band along the bottom, squeeze the stars into the space above it.
    scale, shift = (0.80, 10) if labelled else (1.0, 80)
    pts = [(x * S, y * S * scale + shift, s) for x, y, s in STARS]
    glow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    gd = ImageDraw.Draw(glow)
    for x, y, s in pts:
        r = 70 * s
        gd.ellipse((x - r, y - r, x + r, y + r), fill=(255, 220, 140, 120))
    img.alpha_composite(glow.filter(ImageFilter.GaussianBlur(30)))
    d = ImageDraw.Draw(img)
    if not low_detail:
        for a, b in LINES:
            d.line((pts[a][0], pts[a][1], pts[b][0], pts[b][1]), fill=(200, 210, 255, 150), width=12)
    for x, y, s in pts:
        star(d, x, y, (95 if low_detail else 80) * s)


def label(img: Image.Image, text: str) -> None:
    font_path = Path("C:/Windows/Fonts/bahnschrift.ttf")
    if not font_path.exists():
        font_path = Path("C:/Windows/Fonts/segoeuib.ttf")
    size = 300 if len(text) <= 3 else (230 if len(text) <= 4 else 170)
    font = ImageFont.truetype(str(font_path), size)
    try:
        font.set_variation_by_name("Bold")
    except (OSError, ValueError, AttributeError):
        pass
    d = ImageDraw.Draw(img)
    box = d.textbbox((0, 0), text, font=font)
    w, h = box[2] - box[0], box[3] - box[1]
    band_h = int(h + 90)
    band = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    ImageDraw.Draw(band).rectangle((0, S - band_h - 40, S, S), fill=(0, 0, 0, 150))
    img.alpha_composite(band)
    x = (S - w) / 2 - box[0]
    y = S - band_h - 40 + (band_h - h) / 2 - box[1]
    d.text((x, y), text, font=font, fill=(255, 255, 255, 255))


def render(top: tuple[int, int, int], bottom: tuple[int, int, int], text: str | None, low_detail: bool) -> Image.Image:
    img = sky(top, bottom)
    galaxy(img)
    constellation(img, low_detail, labelled=bool(text) and not low_detail)
    if text and not low_detail:
        label(img, text)
    # Thin light rim so the icon stands out on dark taskbars.
    rim = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    ImageDraw.Draw(rim).rounded_rectangle((6, 6, S - 7, S - 7), radius=190, outline=(255, 255, 255, 90), width=14)
    img.alpha_composite(rim)
    out = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    out.paste(img, (0, 0), rounded_mask(S, 200))
    return out


def build(name: str) -> list[Image.Image]:
    path, top, bottom, text = PROGRAMS[name]
    full = render(top, bottom, text, low_detail=False)
    small = render(top, bottom, text, low_detail=True)  # no lines or label below 32 px
    frames = []
    for size in SIZES:
        src = small if size < 32 else full
        frames.append(src.resize((size, size), Image.LANCZOS))
    path.parent.mkdir(parents=True, exist_ok=True)
    frames[-1].save(path, format="ICO", sizes=[(s, s) for s in SIZES], append_images=frames[:-1])
    return frames


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--preview", type=Path, help="also write a contact sheet PNG here")
    args = ap.parse_args()
    sheets = []
    for name in PROGRAMS:
        frames = build(name)
        print(f"{name}: {PROGRAMS[name][0].relative_to(ROOT)}")
        sheets.append((name, frames))
    if args.preview:
        cell = 300
        sheet = Image.new("RGBA", (cell * 4, cell * ((len(sheets) + 3) // 4)), (40, 40, 40, 255))
        d = ImageDraw.Draw(sheet)
        for i, (name, frames) in enumerate(sheets):
            ox, oy = (i % 4) * cell, (i // 4) * cell
            big = frames[-1].resize((180, 180), Image.LANCZOS)
            sheet.alpha_composite(big, (ox + 10, oy + 10))
            y = oy + 20
            for f in frames[:6]:  # 16..48 at their real size
                sheet.alpha_composite(f, (ox + 200, y))
                y += f.height + 6
            d.text((ox + 10, oy + 200), name, fill=(230, 230, 230, 255))
        sheet.save(args.preview)
        print(f"preview: {args.preview}")


if __name__ == "__main__":
    main()
