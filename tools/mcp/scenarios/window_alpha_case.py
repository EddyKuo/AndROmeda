#!/usr/bin/env python3
"""Window opacity scenario (window-alpha, 2026-12-08): window backgrounds let
the map show through; text, icons and frames stay opaque; the settings
window's "視窗不透明度" button cycles 100 .. 50 and every open window redraws.

  1_open_70.png   inventory, status, equipment, skills, settings at the
                  default 70%
  2_60.png, 3_50.png, 4_100.png  after one, two and three more clicks
  report.json     the window frames, how much each step changed the pixels
                  inside the windows, pass / fail

  python tools/mcp/scenarios/window_alpha_case.py --client build/ro_client/Release/ro_client.exe \
      --cwd . --out <tmp>/window_alpha

Runs with --no-prefs (nothing saved). The character only stands; it opens
no NPC or server window.
"""
import argparse
import base64
import io
import json
import os
import subprocess
import sys
import time

from PIL import Image, ImageChops, ImageStat

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
from ro_client_mcp import ControlClient  # noqa: E402
from mount_case import sql, wait_until  # noqa: E402

# settings_window.cpp: rows 26 px from title_h + 8; "視窗不透明度" is row 9
# (after 2 headings and 7 rows), its button at x 172..280, 20 high.
BUTTON = (172 + 54, 24 + 8 + 9 * 26 + 10)


def shot(client, path):
    data = base64.b64decode(client.screenshot()["png_base64"])
    with open(path, "wb") as f:
        f.write(data)
    return Image.open(io.BytesIO(data)).convert("RGB")


def key(client, name, mods=()):
    client.input([{"kind": "key", "key": name, "mods": list(mods)}])
    time.sleep(0.6)


def region_change(a, b, frames):
    """Mean per-channel change inside every window frame (logical = screenshot pixels at 100%)."""
    out = {}
    for name, (x, y, w, h) in frames.items():
        box = (int(x) + 2, int(y) + 2, int(x + w) - 2, int(y + h) - 2)
        diff = ImageChops.difference(a.crop(box), b.crop(box))
        out[name] = round(sum(ImageStat.Stat(diff).mean) / 3, 2)
    return out


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--user", default="skilltest1")
    parser.add_argument("--password", default="tester")
    parser.add_argument("--char-id", type=int, default=150008)
    parser.add_argument("--appearance", default="build/appearance_db.json")
    args = parser.parse_args()
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    cid = args.char_id
    where = sql(f"select last_map,last_x,last_y from `char` where char_id={cid}").split("\t")
    control = os.path.join(out, "control.json")
    if os.path.exists(control):
        os.remove(control)
    log_path = os.path.join(out, "client.log")
    proc = subprocess.Popen([os.path.abspath(args.client), "--online", "--user", args.user, "--password", args.password,
                             "--no-prefs", "--no-bgm", "--mute", "--trace", "--hover-at", "1279,799",
                             "--appearance", os.path.abspath(args.appearance),
                             "--control", control, "--control-mode", "input"],
                            cwd=args.cwd, stdout=open(log_path, "w", encoding="utf-8"), stderr=subprocess.STDOUT)
    report = {"checks": {}}
    checks = report["checks"]
    try:
        client = ControlClient(control, connect_timeout=60)
        if not wait_until(lambda: (lambda s: s.get("scene") == "online" and not s.get("loading"))(
                client.state(["scene"])), 60):
            raise RuntimeError("not in game")
        time.sleep(3)
        for k in ("e", "a", "q", "s", "o"):  # inventory, status, equipment, skills, settings
            key(client, k, ["alt"])
        time.sleep(1.5)
        state = client.state(["windows"])
        frames = state.get("window_frames", {})
        report["windows"] = state.get("windows")
        report["frames"] = frames
        # The settings window is drawn in the "game_windows" group (the only
        # one of that group open here), at its default place 420, 160.
        settings = frames.get("game_windows")
        checks["settings window open"] = settings is not None
        images = {70: shot(client, os.path.join(out, "1_open_70.png"))}
        if settings:
            # Keep the other windows' frames to measure; the settings window
            # changes its own button text too.
            measured = {k: v for k, v in frames.items() if v[2] > 60 and v[3] > 60 and k != "game_windows"}
            for step, (percent, name) in enumerate([(60, "2_60.png"), (50, "3_50.png"), (100, "4_100.png")]):
                client.input([{"kind": "click", "x": settings[0] + BUTTON[0], "y": settings[1] + BUTTON[1]}])
                time.sleep(1.2)
                images[percent] = shot(client, os.path.join(out, name))
            report["change_70_to_100"] = region_change(images[70], images[100], measured)
            report["change_60_to_50"] = region_change(images[60], images[50], measured)
            checks["every window redrew when the setting changed"] = bool(measured) and all(
                v > 1.0 for v in report["change_70_to_100"].values())
            checks["50% differs from 60%"] = all(v > 0.5 for v in report["change_60_to_50"].values())
            # Back at 70% (one more click from 100% goes to 90%; three more to 70%).
            for _ in range(3):
                client.input([{"kind": "click", "x": settings[0] + BUTTON[0], "y": settings[1] + BUTTON[1]}])
                time.sleep(0.8)
            again = shot(client, os.path.join(out, "5_back_70.png"))
            back = region_change(images[70], again, measured)
            report["change_70_to_back_70"] = back
            # The map behind keeps moving (NPCs, animations): "the same" is far
            # below what the 70 -> 100 step changed.
            checks["back at 70% matches the first shot"] = all(
                v < report["change_70_to_100"][k] / 4 for k, v in back.items())
        for k in ("e", "a", "q", "s", "o"):
            key(client, k, ["alt"])
    finally:
        if proc.poll() is None:
            proc.terminate()
            proc.wait(timeout=20)
        time.sleep(3)
        sql(f"update `char` set last_map='{where[0]}',last_x={where[1]},last_y={where[2]} where char_id={cid}")
        report["restored"] = sql(f"select last_map,last_x,last_y from `char` where char_id={cid}")
        report["passed"] = bool(checks) and all(checks.values())
        with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
            json.dump(report, f, indent=1, ensure_ascii=False)
        print(json.dumps(report, ensure_ascii=False, indent=1))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
