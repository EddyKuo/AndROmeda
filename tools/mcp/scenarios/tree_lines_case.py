#!/usr/bin/env python3
"""Skill tree lines scenario (docs/development/ro-client-features/window-chrome.md §4.2 skill
tree lines): a GM test account becomes a Cardinal, opens the skill window in
tree view and hovers skills; each shot is the skill window only.

  tab<N>_cell<R>_<C>.png   tab N, the mouse on the cell at row R, column C

  python tools/mcp/scenarios/tree_lines_case.py --client build/ro_client/Release/ro_client.exe \
      --cwd . --out <tmp>/lines --user skilltest1 --char-id 150008

The character must be offline. Its job is put back at the end.
"""
import argparse
import base64
import io
import json
import os
import subprocess
import sys
import time

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
from ro_client_mcp import ControlClient  # noqa: E402
from mount_case import sql, wait_until  # noqa: E402

# skill_window.cpp: grid_x 10, grid_top title_h + 4 + tab_h 22 + 4, cells 40 x 46,
# the icon 24 px from 4 px down; tabs from x pad, list_top title_h + 4.
GRID_X, GRID_TOP, CELL_W, CELL_H = 10, 24 + 4 + 22 + 4, 40, 46


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--user", default="skilltest1")
    parser.add_argument("--password", default="tester")
    parser.add_argument("--char-id", type=int, default=150008)
    parser.add_argument("--job", type=int, default=4256)
    args = parser.parse_args()
    from PIL import Image
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    cid = args.char_id
    job = sql(f"select class from `char` where char_id={cid}")
    control = os.path.join(out, "control.json")
    if os.path.exists(control):
        os.remove(control)
    log_path = os.path.join(out, "client.log")
    cmd = [os.path.abspath(args.client), "--online", "--user", args.user, "--password", args.password, "--no-prefs",
           "--no-bgm", "--mute", "--no-models", "--skill-tree", "--control", control, "--control-mode", "input"]
    proc = subprocess.Popen(cmd, cwd=args.cwd, stdout=open(log_path, "w", encoding="utf-8"), stderr=subprocess.STDOUT)
    shots = []
    try:
        client = ControlClient(control, connect_timeout=60)
        if not wait_until(lambda: (lambda s: s.get("scene") == "online" and not s.get("loading"))(
                client.state(["scene"])), 60):
            raise RuntimeError("not in game")
        client.input([{"kind": "say", "text": f"@jobchange {args.job}"}])
        time.sleep(2)
        client.input([{"kind": "key", "key": "S", "mods": ["alt"]}])
        time.sleep(1)
        x, y, w, h = client.state(["windows"])["window_frames"]["skill"]

        def grab(name):
            png = base64.b64decode(client.screenshot()["png_base64"])
            image = Image.open(io.BytesIO(png))
            sx = image.width / client.state(["scene"]).get("width", image.width)
            image.crop((int((x - 14) * sx), int((y - 14) * sx), int((x + w + 14) * sx), int((y + h + 14) * sx))).save(
                os.path.join(out, name))
            shots.append(name)

        for tab, cells in ((None, [(0, 0), (2, 3), (4, 2)]), (1, [(1, 1), (3, 2)])):
            if tab is not None:
                tabs = 6
                tab_w = (300 - 16) // tabs
                client.input([{"kind": "click", "x": x + 8 + tab * tab_w + tab_w / 2, "y": y + 28 + 11}])
                time.sleep(0.5)
            for row, column in cells:
                client.input([{"kind": "move", "x": x + GRID_X + column * CELL_W + CELL_W / 2,
                               "y": y + GRID_TOP + row * CELL_H + 4 + 12}])
                time.sleep(0.5)
                grab(f"tab{tab if tab is not None else 'last'}_cell{row}_{column}.png")
    finally:
        if proc.poll() is None:
            proc.terminate()
            proc.wait(timeout=20)
        time.sleep(2)
        sql(f"update `char` set class={job} where char_id={cid}")
        print(json.dumps({"shots": shots, "job_restored": sql(f"select class from `char` where char_id={cid}")}))


if __name__ == "__main__":
    main()
