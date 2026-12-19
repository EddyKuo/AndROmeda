#!/usr/bin/env python3
"""The world map's monster card and level colours (336-world-map-monsters.md,
2026-12-11), against the local rathena.

  m1_field.png    Alt+0, the mouse over prt_fild08: the card lists the
                  monsters with level and count and a suggested level
  m2_high.png     the mouse over ra_fild01 (a higher map)
  m3_levels.png   "魔物" on: every map coloured by its suggested level
                  against the hero's level and labelled with the range

  python tools/mcp/scenarios/world_map_monsters_case.py --client build/ro_client/Release/ro_client.exe \
      --cwd . --out <tmp>/world_map_monsters_case

Account skilltest1 / SkillTest1 (char_id 150008). Nothing on the server
changes (the window only reads client tables); the character's rows are
still put back offline at the end (manual_shots_case.snapshot).
"""
import argparse
import json
import os
import subprocess
import sys
import time

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
from ro_client_mcp import ControlClient  # noqa: E402
from mount_case import BACKEND, wait_until  # noqa: E402
from manual_shots_case import Run, put_back, snapshot  # noqa: E402

SECTION, MONSTERS = 2, 3  # WorldMapWindow::Action


def section_index(tsv, picture, map_name):
    """The section's index in its world map (WorldMapWindow hot arg)."""
    i = -1
    with open(tsv, encoding="utf-8") as f:
        for line in f:
            p = line.rstrip("\n").split("\t")
            if p[0] == "sect" and p[1] == picture:
                i += 1
                if p[2] == map_name:
                    return i
    return None


def world_map(r):
    for s in r.windows().get("window_panels", {}).get("world_info", []):
        if sum(1 for h in s["hots"] if h[4] == SECTION) > 20:
            return s
    return None


def hot(panel, action, arg=None):
    for h in panel["hots"]:
        if h[4] == action and (arg is None or h[5] == arg):
            return h
    return None


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--tsv", default="build/world_info.tsv")
    parser.add_argument("--user", default="skilltest1")
    parser.add_argument("--password", default="tester")
    parser.add_argument("--char-name", default="SkillTest1")
    parser.add_argument("--char-id", type=int, default=150008)
    args = parser.parse_args()
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    cid = args.char_id
    account = BACKEND.account_of(cid)
    if BACKEND.is_online(cid):
        raise SystemExit("the character must be offline")
    report = {"checks": {}, "errors": [], "shots": {},
              "base_level": BACKEND.char_fields(cid, ("base_level",), backticks=False)[0]}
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
        r.key("0", ["alt"], 1.5)
        panel = world_map(r)
        checks["world map open"] = bool(panel)
        if panel:
            report["frame"] = panel["frame"]
            for tag, name in (("m1_field.png", "prt_fild08"), ("m2_high.png", "ra_fild01")):
                h = hot(panel, SECTION, section_index(args.tsv, "worldmap.jpg", name))
                checks[f"{name} tile found"] = bool(h)
                if h:
                    r.mouse("move", h[0] + h[2] / 2, h[1] + h[3] / 2, 0.8)
                    r.shot(tag, f"hover {name}")
            toggle = hot(panel, MONSTERS)
            checks["魔物 button found"] = bool(toggle)
            if toggle:
                r.click(toggle[0] + toggle[2] / 2, toggle[1] + toggle[3] / 2, 0.8)
                h = hot(world_map(r), SECTION, section_index(args.tsv, "worldmap.jpg", "pay_fild01"))
                if h:
                    r.mouse("move", h[0] + h[2] / 2, h[1] + h[3] / 2, 0.8)
                r.shot("m3_levels.png", "魔物 on, hover pay_fild01")
            r.key("0", ["alt"], 0.6)
    except Exception as error:
        report["errors"].append(f"game: {error!r}")
    finally:
        if proc.poll() is None:
            proc.terminate()
            proc.wait(timeout=20)
        wait_until(lambda: not BACKEND.is_online(cid), 30)
        time.sleep(3)
        put_back(cid, account, snap)
        report["restored_equal"] = snapshot(cid, account) == snap
    report["passed"] = bool(checks) and all(checks.values()) and not report["errors"] and report["restored_equal"]
    with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, indent=1, ensure_ascii=False)
    print(json.dumps({k: report.get(k) for k in ("checks", "errors", "restored_equal", "passed", "base_level")},
                     ensure_ascii=False, indent=1))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
