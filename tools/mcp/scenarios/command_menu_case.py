#!/usr/bin/env python3
"""The 指令 button, the hidden top-left box and the movable hotkey bar
(gps.md §8, 2026-12-09), against the local rathena.

  c1_menu.png      the 指令 button under GPS, its window open on 視窗
  c2_navi.png      after a click on "/navi": the navigation window opens
  c3_whisper.png   after "/w 名字 內容" (tab 隊伍・好友): the chat box holds
                   "/w " and is typing
  h1_before.png / h2_moved.png   the hotkey bar dragged by an empty slot

  python tools/mcp/scenarios/command_menu_case.py --client build/ro_client/Release/ro_client.exe \
      --cwd . --out <tmp>/command_menu_case

Account skilltest3 / SkillTest3 (char_id 150011). Offline first; its rows are
put back offline at the end (manual_shots_case.snapshot). Runs with
--no-prefs, so the bar position is not saved.
"""
import argparse
import json
import os
import subprocess
import sys
import time

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
from ro_client_mcp import ControlClient  # noqa: E402
from mount_case import sql, wait_until  # noqa: E402
from manual_shots_case import Run, put_back, snapshot  # noqa: E402


def button(r, name):
    for b in r.state("gps").get("minimap_buttons", []):
        if b["name"] == name:
            return b
    return None


def cmd_hots(r):
    """The command menu panel's hots: the world_info panel with tab (1) and
    entry (2) buttons whose title is 指令 (found as the one holding 6 tabs)."""
    shots = r.windows().get("window_panels", {}).get("world_info", [])
    for s in shots:
        tabs = [h for h in s["hots"] if h[4] == 1]
        if len(tabs) == 6:
            return s["hots"]
    return []


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--user", default="skilltest3")
    parser.add_argument("--password", default="tester")
    parser.add_argument("--char-name", default="SkillTest3")
    parser.add_argument("--char-id", type=int, default=150011)
    args = parser.parse_args()
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    cid = args.char_id
    account = sql(f"select account_id from `char` where char_id={cid}")
    if sql(f"select online from `char` where char_id={cid}") != "0":
        raise SystemExit("the character must be offline")
    report = {"checks": {}, "errors": [], "shots": {}}
    checks = report["checks"]
    snap = snapshot(cid, account)
    control = os.path.join(out, "control.json")
    if os.path.exists(control):
        os.remove(control)
    log_path = os.path.join(out, "client.log")
    command = [os.path.abspath(args.client), "--online", "--user", args.user, "--password", args.password,
               "--char", args.char_name, "--no-prefs", "--no-bgm", "--mute", "--trace",
               "--control", control, "--control-mode", "input"]
    proc = subprocess.Popen(command, cwd=args.cwd, stdout=open(log_path, "w", encoding="utf-8"),
                            stderr=subprocess.STDOUT)
    try:
        client = ControlClient(control, connect_timeout=90)
        if not wait_until(lambda: (lambda s: s.get("scene") == "online" and not s.get("loading"))(
                client.state(["scene"])), 90):
            raise RuntimeError("not in game")
        time.sleep(3)
        r = Run(client, out, log_path, report)
        report["canvas"] = r.state("canvas")["canvas"]

        # --- the top-left box is gone (only checked by eye: h1 shows it) ----
        # --- 指令 ------------------------------------------------------------
        gps_b, cmd_b = button(r, "GPS") or button(r, "gps"), button(r, "commands")
        report["buttons"] = r.state("gps").get("minimap_buttons")
        checks["指令 button shown"] = bool(cmd_b)
        if cmd_b:
            x, y, w, h = cmd_b["rect"]
            r.click(x + w / 2, y + h / 2, 1.0)
            hots = cmd_hots(r)
            checks["menu opens"] = bool(hots)
            r.shot("c1_menu.png", "指令 menu")
            entries = [h for h in hots if h[4] == 2]
            if entries:  # tab 視窗: entry 0 is /navi
                e = entries[0]
                r.click(e[0] + e[2] / 2, e[1] + e[3] / 2, 1.2)
                checks["/navi opens the navigation window"] = "world_info" in r.windows().get("windows", []) and any(
                    len([h for h in s["hots"] if h[4] == 3]) > 0 for s in
                    r.windows().get("window_panels", {}).get("world_info", []))
                r.shot("c2_navi.png", "after /navi")
            checks["menu closes after a pick"] = not cmd_hots(r)
            r.key("Escape", None, 0.5)  # the navigation window /navi opened
            r.click(x + w / 2, y + h / 2, 1.0)  # the menu again
            tabs = [h for h in cmd_hots(r) if h[4] == 1]
            if len(tabs) > 2:
                t = tabs[2]  # 隊伍・好友
                r.click(t[0] + t[2] / 2, t[1] + t[3] / 2, 0.8)
                entries = [h for h in cmd_hots(r) if h[4] == 2]
                w_entry = next((h for h in entries if h[5] == 7), None)  # /w
                if w_entry:
                    r.click(w_entry[0] + w_entry[2] / 2, w_entry[1] + w_entry[3] / 2, 1.0)
                    focus = r.state("focus")
                    report["focus_after_w"] = focus
                    r.shot("c3_whisper.png", "after /w")
                    checks["/w fills the chat box"] = "chat" in json.dumps(focus, ensure_ascii=False)
                    r.key("Escape", None, 0.5)

        # --- hotkey bar drag ------------------------------------------------
        frames = r.frames()
        report["frames"] = frames
        bar = frames.get("hotbar")
        checks["hotbar frame known"] = bool(bar)
        if bar:
            bx, by, bw, bh = bar
            r.shot("h1_before.png", "bar at its default place")
            # The last slot of the row is usually empty; grab near the right end.
            sx, sy = bx + bw - 20, by + bh / 2
            r.mouse("down", sx, sy)
            for k in range(1, 9):
                r.mouse("move", sx - 30 * k, sy - 40 * k, 0.05)
            r.mouse("up", sx - 240, sy - 320, 0.6)
            moved = r.frames().get("hotbar")
            report["hotbar_moved"] = moved
            checks["hotbar moved"] = bool(moved) and abs(moved[1] - by) > 200 and abs(moved[0] - bx) > 150
            r.shot("h2_moved.png", "bar dragged up-left")
    except Exception as error:
        report["errors"].append(f"game: {error!r}")
    finally:
        if proc.poll() is None:
            proc.terminate()
            proc.wait(timeout=20)
        wait_until(lambda: sql(f"select online from `char` where char_id={cid}") == "0", 30)
        time.sleep(3)
        put_back(cid, account, snap)
        now = snapshot(cid, account)
        report["restored_equal"] = now == snap
    report["passed"] = bool(checks) and all(checks.values()) and not report["errors"] and report["restored_equal"]
    with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, indent=1, ensure_ascii=False)
    print(json.dumps({k: report.get(k) for k in ("checks", "errors", "restored_equal", "passed")},
                     ensure_ascii=False, indent=1))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
