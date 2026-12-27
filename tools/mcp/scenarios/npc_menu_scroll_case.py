#!/usr/bin/env python3
"""NPC menu scroll (npc-menu-scroll, 2026-12-22;
docs/3-features/33-ui/334-scrollbar.md §7): the free warper outside
Prontera's south gate (ro_server data/import/npc/warper_tw.txt) has a 37-row
town menu; the NPC window shows 10 rows and scrolls instead of growing past
the screen.

  1  talk to 免費傳送師 (prt_fild08 166,372), Enter on 城鎮
  2  the town menu: scroll bar active (37 rows, 10 shown), window inside the screen
  3  the wheel scrolls down; Up from the first row wraps to the last (list at the end)
  4  drag the thumb back to the top
  5  wheel to the end, click 港口都市 羅札納 (row 35 of 38; the last three are
     下一頁 / 回上一層 / 離開): the character is warped to lasagna

Against the local ro_server (port 7900, RO_TEST_BACKEND=postgres):

  RO_TEST_BACKEND=postgres python tools/mcp/scenarios/npc_menu_scroll_case.py \\
      --client build/ro_client/Release/ro_client.exe --cwd . --out <tmp>/npc_menu_scroll

The character must be offline; its position is put back afterwards.
"""
import argparse
import base64
import json
import os
import subprocess
import sys
import time

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
from ro_client_mcp import ControlClient, ControlError  # noqa: E402
from mount_case import BACKEND, wait_until  # noqa: E402
from npc_markup_case import click_unit, key, npc_near  # noqa: E402

COLUMNS = ["last_map", "last_x", "last_y"]


def scene_is(c, wanted_map=None):
    """In game (on wanted_map) and not loading; a load in progress may not answer."""
    try:
        s = c.state(["scene"])
    except ControlError:
        return False
    return s.get("scene") == "online" and not s.get("loading") and (wanted_map is None or s.get("map") == wanted_map)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--user", default="npccov")
    parser.add_argument("--password", default="tester")
    parser.add_argument("--char-id", type=int, default=150007)
    parser.add_argument("--port", type=int, default=7900)
    parser.add_argument("--appearance", default="dist/data/tables/appearance_db.json")
    args = parser.parse_args()
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    cid = args.char_id
    if BACKEND.is_online(cid):
        raise SystemExit("the character must be offline")
    saved = BACKEND.char_fields(cid, COLUMNS)
    BACKEND.set_position(cid, "prt_fild08", 166, 368)
    control = os.path.join(out, "control.json")
    if os.path.exists(control):
        os.remove(control)
    log_path = os.path.join(out, "client.log")
    command = [os.path.abspath(args.client), "--online", "--host", "127.0.0.1", "--port", str(args.port),
               "--user", args.user, "--password", args.password, "--no-prefs", "--no-bgm", "--mute", "--trace",
               "--appearance", os.path.abspath(args.appearance), "--control", control, "--control-mode", "input",
               "assets/twro/data0.grf", "assets/twro/event.grf", "assets/twro/data.grf"]
    proc = subprocess.Popen(command, cwd=args.cwd, stdout=open(log_path, "w", encoding="utf-8"),
                            stderr=subprocess.STDOUT)
    checks, report = {}, {"command": command}
    shots = []

    def shot(c, name):
        data = c.screenshot()
        with open(os.path.join(out, name), "wb") as f:
            f.write(base64.b64decode(data["png_base64"]))
        shots.append(name)

    def bar(c):
        return c.state(["scrollbars"]).get("scrollbars", {}).get("npc")

    def npc(c):
        return c.state(["windows"]).get("npc") or {}

    try:
        c = ControlClient(control, connect_timeout=60)
        checks["in game"] = bool(wait_until(lambda: scene_is(c), 120))
        time.sleep(3)
        warper = npc_near(c, (166, 372), "傳送師")
        report["warper"] = warper
        checks["warper in sight"] = warper is not None
        click_unit(c, warper)
        checks["first menu"] = bool(wait_until(lambda: npc(c).get("wait") == "menu", 10))
        report["first_menu"] = npc(c).get("options")
        key(c, "Return", 1.5)  # 城鎮
        checks["town menu"] = bool(wait_until(lambda: len(npc(c).get("options", [])) >= 30, 10))
        options = npc(c).get("options", [])
        report["town_options"] = len(options)
        b = bar(c)
        report["bar_top"] = b
        checks["bar active, 10 of all rows"] = bool(b) and b["shown"] == 10 and b["total"] == len(
            [o for o in options if o]) and b["first"] == 0
        frame = c.state(["windows"]).get("window_frames", {}).get("npc")
        screen = c.state(["scene"]).get("screen") or c.state().get("screen")
        report["npc_frame"], report["screen"] = frame, screen
        checks["window inside the screen"] = bool(frame) and frame[1] + frame[3] <= (screen[1] if screen else 720)
        shot(c, "1_town_menu_top.png")

        # Wheel down three notches over the rows.
        at = (frame[0] + frame[2] / 2, frame[1] + frame[3] - 80)
        for _ in range(3):
            c.input([{"kind": "wheel", "x": at[0], "y": at[1], "dy": -1}])
            time.sleep(0.2)
        report["after_wheel"] = bar(c)
        checks["wheel scrolls down"] = (bar(c) or {}).get("first") == 3
        shot(c, "2_after_wheel.png")

        # Up from the selection: wraps to the last option, list at the end.
        c.input([{"kind": "wheel", "x": at[0], "y": at[1], "dy": 5}])
        time.sleep(0.3)
        key(c, "Up", 0.6)
        b = bar(c)
        report["after_up"] = b
        checks["Up wraps to the last, list at the end"] = bool(b) and b["first"] == b["max_first"]
        shot(c, "3_wrapped_to_end.png")

        # Drag the thumb back to the top.
        th = b["thumb"]
        c.input([{"kind": "down", "x": th[0] + 1, "y": th[1] + th[3] / 2},
                 {"kind": "move", "x": th[0] + 1, "y": b["track"][1] - 40},
                 {"kind": "up", "x": th[0] + 1, "y": b["track"][1] - 40}])
        time.sleep(0.6)
        report["after_drag"] = bar(c)
        checks["thumb drag to the top"] = (bar(c) or {}).get("first") == 0
        shot(c, "4_dragged_top.png")

        # Scroll to the end with the wheel and click the last row.
        c.input([{"kind": "wheel", "x": at[0], "y": at[1], "dy": -1}] * 30)  # one row per notch
        time.sleep(0.5)
        b = bar(c)
        frame = c.state(["windows"]).get("window_frames", {}).get("npc")
        options = npc(c).get("options", [])
        rows = [i + 1 for i, o in enumerate(options) if o]
        target = next(i + 1 for i, o in enumerate(options) if "lasagna" in o)
        row = rows.index(target) - b["first"]
        report["lasagna_row_on_screen"] = row
        checks["lasagna row in view after the wheel"] = 0 <= row < b["shown"]
        row_y = b["track"][1] + row * 22 + 11
        shot(c, "5_end.png")
        c.input([{"kind": "click", "x": frame[0] + 80, "y": row_y}])
        checks["warped to the last town"] = bool(wait_until(lambda: scene_is(c, "lasagna"), 60))
        time.sleep(2)
        shot(c, "6_lasagna.png")
    except Exception as error:
        report["error"] = repr(error)
    finally:
        if proc.poll() is None:
            proc.terminate()
            proc.wait(timeout=20)
        wait_until(lambda: not BACKEND.is_online(cid), 30)
        time.sleep(3)
        BACKEND.set_char_fields(cid, dict(zip(COLUMNS, saved)))
        report["restored"] = BACKEND.char_fields(cid, COLUMNS) == saved
    report["checks"], report["shots"] = checks, shots
    with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, indent=1, ensure_ascii=False)
    passed = sum(1 for v in checks.values() if v)
    print(f"{passed}/{len(checks)} checks passed; restored={report['restored']}")
    for k, v in checks.items():
        print(("ok   " if v else "FAIL ") + k)
    if "error" in report:
        print("error:", report["error"])
    sys.exit(0 if passed == len(checks) and report["restored"] else 1)


if __name__ == "__main__":
    main()
