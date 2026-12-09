#!/usr/bin/env python3
"""Network-layer refactor scenario (refactor/net-layer, 2026-12-08): the
packets moved to the generated codecs (protocol/packets.yaml) and the window
commands moved out of drawing (ClientApp::send_window_commands), checked on
the live server.

A second account stands next to the first so its context menu can be used.
Each step saves the whole screen and the packets it expects from the trace:

  1_login.png     in game at prontera: AC_ACCEPT_LOGIN 0x0ac4, HC_ACCEPT_ENTER
                  0x006b, HC_NOTIFY_ZONESVR 0x0ac5, ZC_ACCEPT_ENTER 0x02eb
  2_walk.png      a click on the ground: CZ_REQUEST_MOVE2 0x035f, then
                  ZC_NOTIFY_PLAYERMOVE 0x0087, and the hero's cell changes
  3_chat.png      a chat line: CZ_REQUEST_CHAT 0x00f3, echoed by 0x008e
  4_prompt.png    "/leave" asks first (PartialsWindows prompt)
  5_leave.png     "確定": the replayed /leave goes out, CZ_REQ_LEAVE_GROUP 0x0100
                  (the first character joins a party made with @party first)
  6_menu.png      right click on the other player: the social menu
  7_equip.png     its first entry, /viewequip: CZ_EQUIPWIN_MICROSCOPE 0x02d6
  report.json     the checks above, pass or fail

  python tools/mcp/scenarios/net_layer_case.py --client build/ro_client/Release/ro_client.exe \
      --cwd . --out <tmp>/net_layer

Both characters must be offline. The second one is moved next to the
first; both positions are put back at the end (DB, while offline).
"""
import argparse
import base64
import json
import os
import re
import subprocess
import sys
import time

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
from ro_client_mcp import ControlClient  # noqa: E402
from mount_case import sql, wait_until  # noqa: E402


PARTY = "nettest1208"  # made with @party, removed at the end


def shot(client, path):
    data = client.screenshot()
    with open(path, "wb") as f:
        f.write(base64.b64decode(data["png_base64"]))


def sent(log_path, since, pattern):
    """Trace lines after byte offset `since` that match pattern."""
    with open(log_path, encoding="utf-8", errors="replace") as f:
        f.seek(since)
        return [line.strip() for line in f if re.search(pattern, line)]


def log_size(path):
    return os.path.getsize(path) if os.path.exists(path) else 0


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--user", default="skilltest1")
    parser.add_argument("--password", default="tester")
    parser.add_argument("--char-id", type=int, default=150008)
    parser.add_argument("--other-user", default="skilltest3")
    parser.add_argument("--other-char-id", type=int, default=150011)
    args = parser.parse_args()
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    exe = os.path.abspath(args.client)

    where = sql(f"select last_map,last_x,last_y from `char` where char_id={args.char_id}").split("\t")
    other_where = sql(f"select last_map,last_x,last_y from `char` where char_id={args.other_char_id}").split("\t")
    other_name = sql(f"select name from `char` where char_id={args.other_char_id}")
    sql(f"update `char` set last_map='{where[0]}',last_x={int(where[1]) + 3},last_y={where[2]} "
        f"where char_id={args.other_char_id}")

    common = ["--online", "--password", args.password, "--no-prefs", "--no-bgm", "--mute", "--trace"]
    other_log = os.path.join(out, "other.log")
    other = subprocess.Popen([exe, *common, "--user", args.other_user], cwd=args.cwd,
                             stdout=open(other_log, "w", encoding="utf-8"), stderr=subprocess.STDOUT)
    control = os.path.join(out, "control.json")
    if os.path.exists(control):
        os.remove(control)
    log_path = os.path.join(out, "client.log")
    proc = subprocess.Popen([exe, *common, "--user", args.user, "--hover-at", "1279,799", "--control", control,
                             "--control-mode", "input"],
                            cwd=args.cwd, stdout=open(log_path, "w", encoding="utf-8"), stderr=subprocess.STDOUT)
    report = {"checks": {}}
    checks = report["checks"]
    try:
        client = ControlClient(control, connect_timeout=60)
        if not wait_until(lambda: (lambda s: s.get("scene") == "online" and not s.get("loading"))(
                client.state(["scene"])), 60):
            raise RuntimeError("not in game")
        time.sleep(3)
        shot(client, os.path.join(out, "1_login.png"))
        for name, pattern in (("login 0x0ac4", r"\[login\] <- 0x0ac4"), ("char list 0x006b", r"\[char\] <- 0x006b"),
                              ("zone 0x0ac5", r"\[char\] <- 0x0ac5"), ("map enter 0x02eb", r"\[map\] <- 0x02eb")):
            checks[name] = bool(sent(log_path, 0, pattern))
        start = client.state(["hero", "canvas"])
        report["start_cell"] = start["hero"]["cell"]
        width, height = start["canvas"]["width"], start["canvas"]["height"]

        # Walk: a click left of and below the hero (the camera keeps it in the middle).
        mark = log_size(log_path)
        client.input([{"kind": "click", "x": width / 2 - 120, "y": height / 2 + 60}])
        wait_until(lambda: client.state(["hero"])["hero"]["cell"] != report["start_cell"], 5)
        time.sleep(2.5)
        report["walk_cell"] = client.state(["hero"])["hero"]["cell"]
        shot(client, os.path.join(out, "2_walk.png"))
        checks["walk sends 0x035f"] = bool(sent(log_path, mark, r"\[map\] -> 0x035f"))
        checks["walk gets 0x0087"] = bool(sent(log_path, mark, r"\[map\] <- 0x0087"))
        checks["hero moved"] = report["walk_cell"] != report["start_cell"]

        # Chat.
        text = "net-layer test 1208"
        mark = log_size(log_path)
        client.input([{"kind": "say", "text": text}])
        time.sleep(1.5)
        shot(client, os.path.join(out, "3_chat.png"))
        checks["chat sends 0x00f3"] = bool(sent(log_path, mark, r"\[map\] -> 0x00f3"))
        checks["chat echo 0x008e"] = bool(sent(log_path, mark, r"\[map\] <- 0x008e"))
        chat = client.state(["chat"]).get("chat", [])
        report["chat_state"] = chat
        checks["chat line shown"] = any(text in str(line) for line in chat)

        # PartialsWindows: /leave asks first, then the confirmed line is sent
        # again. Online::party_leave sends only in a party: make one first.
        client.input([{"kind": "say", "text": "@party " + PARTY}])
        wait_until(lambda: sql(f"select party_id from `char` where char_id={args.char_id}") not in ("", "0"), 5)
        report["party_id"] = sql(f"select party_id from `char` where char_id={args.char_id}")
        time.sleep(1)
        before = set(client.state(["windows"]).get("window_frames", {}))
        mark = log_size(log_path)
        client.input([{"kind": "say", "text": "/leave"}])
        time.sleep(1)
        frames = client.state(["windows"]).get("window_frames", {})
        prompt = next((k for k in frames if k not in before), None)
        report["prompt_key"] = prompt
        shot(client, os.path.join(out, "4_prompt.png"))
        checks["/leave not sent before 確定"] = not sent(log_path, mark, r"\[map\] -> 0x0100")
        if prompt:
            x, y, w, h = frames[prompt]
            # PromptWindow::refresh: 確定 is 62x24 at (w - pad - 132, h - 34), pad 8.
            client.input([{"kind": "click", "x": x + w - 8 - 132 + 31, "y": y + h - 34 + 12}])
            time.sleep(1.5)
        shot(client, os.path.join(out, "5_leave.png"))
        checks["/leave sent after 確定 (0x0100)"] = bool(sent(log_path, mark, r"\[map\] -> 0x0100"))

        # SocialWindows: right click on the other player, first entry (/viewequip).
        units = client.state(["units"]).get("units", [])
        target = next((u for u in units if u.get("name") == other_name), None)
        report["other_unit"] = target
        checks["other player in sight"] = target is not None
        if target:
            l, t, r, b = target["box"]
            before = set(client.state(["windows"]).get("window_frames", {}))
            client.input([{"kind": "click", "x": (l + r) / 2, "y": (t + b) / 2, "button": "right"}])
            time.sleep(1)
            frames = client.state(["windows"]).get("window_frames", {})
            menu = next((k for k in frames if k not in before), None)
            report["menu_key"] = menu
            shot(client, os.path.join(out, "6_menu.png"))
            mark = log_size(log_path)
            if menu:
                x, y, w, h = frames[menu]
                # SocialWindows menu: entries row_h 22 from title_h (24) + 4.
                client.input([{"kind": "click", "x": x + w / 2, "y": y + 24 + 4 + 10}])
                time.sleep(1.5)
            shot(client, os.path.join(out, "7_equip.png"))
            checks["menu sends /viewequip (0x02d6)"] = bool(sent(log_path, mark, r"\[map\] -> 0x02d6"))
    finally:
        for p in (proc, other):
            if p.poll() is None:
                p.terminate()
                p.wait(timeout=20)
        time.sleep(3)
        sql(f"update `char` set last_map='{other_where[0]}',last_x={other_where[1]},last_y={other_where[2]} "
            f"where char_id={args.other_char_id}")
        sql(f"update `char` set last_map='{where[0]}',last_x={where[1]},last_y={where[2]},party_id=0 "
            f"where char_id={args.char_id}")
        sql(f"delete from party where name='{PARTY}'")
        report["restored"] = {
            "main": sql(f"select last_map,last_x,last_y from `char` where char_id={args.char_id}"),
            "other": sql(f"select last_map,last_x,last_y from `char` where char_id={args.other_char_id}"),
        }
        report["passed"] = bool(checks) and all(checks.values())
        with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
            json.dump(report, f, indent=1, ensure_ascii=False)
        print(json.dumps(report, ensure_ascii=False, indent=1))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
