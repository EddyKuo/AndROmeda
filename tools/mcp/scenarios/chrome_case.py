#!/usr/bin/env python3
"""Window chrome, skill tree and quit scenario
(docs/ro-client-features/window-chrome.md): one GM test account becomes a
Cardinal and opens its windows; each step saves the whole screen.

  1_windows.png   skill (tree view), inventory, equipment and status windows:
                  neon outlines and close boxes
  2_closed.png    after a click on the inventory's close box
  report.json     the skill tree tabs (from the trace), window frames, and
                  whether "離開遊戲" right after a skill closed the client

  python tools/mcp/scenarios/chrome_case.py --client build/ro_client/Release/ro_client.exe \
      --cwd . --out <tmp>/chrome --user skilltest1 --char-id 150008

The character must be offline. Its job and hotkey F1 are put back at the end.
"""
import argparse
import base64
import json
import os
import subprocess
import sys
import time

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
from ro_client_mcp import ControlClient  # noqa: E402
from mount_case import sql, wait_until  # noqa: E402


def shot(client, path):
    data = client.screenshot()
    with open(path, "wb") as f:
        f.write(base64.b64decode(data["png_base64"]))


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--user", default="skilltest1")
    parser.add_argument("--password", default="tester")
    parser.add_argument("--char-id", type=int, default=150008)
    args = parser.parse_args()
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    cid = args.char_id
    job = sql(f"select class from `char` where char_id={cid}")
    old_f1 = sql(f"select type,itemskill_id,skill_lvl from hotkey where char_id={cid} and hotkey=0")
    sql(f"delete from hotkey where char_id={cid} and hotkey=0")
    sql(f"insert into hotkey values ({cid},0,1,33,1)")  # F1 AL_ANGELUS
    control = os.path.join(out, "control.json")
    if os.path.exists(control):
        os.remove(control)
    log_path = os.path.join(out, "client.log")
    cmd = [os.path.abspath(args.client), "--online", "--user", args.user, "--password", args.password, "--no-prefs",
           "--no-bgm", "--mute", "--no-models", "--skill-tree", "--trace", "--hover-at", "1279,799",
           "--control", control, "--control-mode", "input"]
    proc = subprocess.Popen(cmd, cwd=args.cwd, stdout=open(log_path, "w", encoding="utf-8"), stderr=subprocess.STDOUT)
    report = {}
    try:
        client = ControlClient(control, connect_timeout=60)
        if not wait_until(lambda: (lambda s: s.get("scene") == "online" and not s.get("loading"))(
                client.state(["scene"])), 60):
            raise RuntimeError("not in game")
        for line in ("@jobchange 4256", "@allskill", "@heal"):
            client.input([{"kind": "say", "text": line}])
            time.sleep(1.5)
        time.sleep(1.5)
        for key in ("S", "E", "Q", "A"):
            client.input([{"kind": "key", "key": key, "mods": ["alt"]}])
            time.sleep(0.4)
        time.sleep(1)
        state = client.state(["windows"])
        report["frames"] = state.get("window_frames")
        report["windows"] = state.get("windows")
        shot(client, os.path.join(out, "1_windows.png"))
        # Close each window with its close box, the top one first.
        report["closed"] = []
        for key in ("equip", "status", "skill", "inventory"):
            frames = client.state(["windows"]).get("window_frames", {})
            if key not in frames:
                report["closed"].append([key, "not shown"])
                continue
            x, y, w, h = frames[key]
            client.input([{"kind": "click", "x": x + w - 12, "y": y + 12}])
            time.sleep(0.6)
            left = client.state(["windows"]).get("windows", [])
            report["closed"].append([key, key not in left])
            if key == "equip":
                shot(client, os.path.join(out, "2_closed.png"))
        report["after_close"] = client.state(["windows"]).get("windows")
        before_menu = set(client.state(["windows"]).get("window_frames", {}))
        # Quit right after a skill: rathena refuses (prevent_logout 10 s);
        # the client leaves anyway.
        client.input([{"kind": "key", "key": "F1"}])
        time.sleep(0.8)
        client.input([{"kind": "key", "key": "Escape"}])
        time.sleep(0.6)
        frames = client.state(["windows"]).get("window_frames", {})
        report["escape_frames"] = frames
        menu = next((k for k in frames if k not in before_menu), None)
        report["menu_key"] = menu
        if menu:
            mx, my, mw, mh = frames[menu]
            # Escape menu buttons (misc_windows.cpp): 回到角色選擇, 設定,
            # 快捷鍵設定, 離開遊戲, 取消; 26 high every 32 from title_h + 8.
            client.input([{"kind": "click", "x": mx + mw / 2, "y": my + 24 + 8 + 3 * 32 + 13}])
        started = time.time()
        try:
            proc.wait(timeout=8)
            report["quit_after_s"] = round(time.time() - started, 1)
        except subprocess.TimeoutExpired:
            report["quit_after_s"] = None
    finally:
        if proc.poll() is None:
            proc.terminate()
            proc.wait(timeout=20)
        time.sleep(12)  # rathena keeps a refused quitter 10 s (clif_delayquit)
        sql(f"update `char` set class={job} where char_id={cid}")
        sql(f"delete from hotkey where char_id={cid} and hotkey=0")
        for row in old_f1.splitlines():
            t, i, l = row.split("\t")
            sql(f"insert into hotkey values ({cid},0,{t},{i},{l})")
        with open(log_path, encoding="utf-8", errors="replace") as f:
            log = f.read()
        report["tree_tabs"] = [l for l in log.splitlines() if "skill tree" in l.lower()][:5]
        report["refused_quit"] = "ui: close box" in log
        with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
            json.dump(report, f, indent=1, ensure_ascii=False)
        print(json.dumps(report, ensure_ascii=False, indent=1))


if __name__ == "__main__":
    main()
