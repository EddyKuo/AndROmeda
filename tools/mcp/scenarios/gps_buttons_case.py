#!/usr/bin/env python3
"""The GPS button's four states and the 取消 button (351-gps.md §9, 2026-12-11),
against the local rathena.

  s1_find.png       no route: GPS opens the navigation window and waits
                    (lit), 取消 shows while it waits
  s2_route.png      "/navi prt_fild08 170 365": a route, GPS off; 取消 shows
  s3_running.png    GPS pressed: lit, the hero walks
  s4_paused.png     GPS pressed again: paused, the route stays, 取消 stays
  s5_resumed.png    GPS pressed again: walks again
  s6_cancelled.png  取消 pressed: GPS off, no route, 取消 gone
  o1_covered.png    the inventory dragged over the buttons, the navigation
                    window raised: a click on the inventory where it covers
                    取消 / GPS does not press them

  python tools/mcp/scenarios/gps_buttons_case.py --client build/ro_client/Release/ro_client.exe \
      --cwd . --out <tmp>/gps_buttons_case

Account skilltest1 / SkillTest1 (char_id 150008, at prontera). Offline first;
its rows are put back offline at the end (manual_shots_case.snapshot). Runs
with --no-prefs, so window positions are not saved. No monster is spawned.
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


def buttons(r):
    return {b["name"]: b for b in r.state("gps").get("minimap_buttons", [])}


def gps(r):
    return r.state("gps").get("gps", {})


def route_on(g):
    route = g.get("route", {})
    return bool(route.get("active")) and not route.get("arrived")


def chat_has(r, text):
    return any(text in json.dumps(line, ensure_ascii=False) for line in r.state("chat").get("chat", []))


def nav_panel(r):
    """The navigation window: the biggest world_info panel (the buttons are
    panels of that module too)."""
    shots = r.windows().get("window_panels", {}).get("world_info", [])
    nav = max(shots, key=lambda s: s["frame"][2] * s["frame"][3]) if shots else None
    return nav if nav and nav["frame"][2] > 100 else None


def centre(b):
    x, y, w, h = b["rect"]
    return x + w / 2, y + h / 2


def press(r, name, pause=1.0):
    b = buttons(r).get(name)
    if not b:
        return False
    r.click(*centre(b), pause)
    return True


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--out", required=True)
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
    report = {"checks": {}, "errors": [], "shots": {}, "states": {}}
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
        r.warp("prontera", (156, 191))

        def note(tag):
            report["states"][tag] = {"buttons": buttons(r), "gps": {k: v for k, v in gps(r).items() if k != "route"},
                                     "route_on": route_on(gps(r)), "hero": r.hero_cell()}

        # --- find -------------------------------------------------------------
        b = buttons(r)
        checks["start: GPS shown, no 取消"] = "gps" in b and "gps_cancel" not in b
        press(r, "gps")
        g, b = gps(r), buttons(r)
        checks["find: armed and lit, navigation window open"] = bool(g.get("armed")) and b.get("gps", {}).get("lit")
        checks["find: 取消 shown while waiting"] = "gps_cancel" in b
        checks["find: 取消 left of GPS, same row"] = ("gps_cancel" in b and
                                                     b["gps_cancel"]["rect"][0] + 40 < b["gps"]["rect"][0] + 1 and
                                                     b["gps_cancel"]["rect"][1] == b["gps"]["rect"][1])
        note("find")
        r.shot("s1_find.png", "find: armed, navigation window open")
        press(r, "gps")  # stop waiting
        checks["find again: waiting stops, 取消 gone"] = not gps(r).get("armed") and "gps_cancel" not in buttons(r)
        r.say("/navi")  # the navigation window the GPS button opened (toggles)

        # --- start ------------------------------------------------------------
        r.say("/navi prt_fild08 170 365", 1.2)
        g, b = gps(r), buttons(r)
        checks["route: GPS off, 取消 shown"] = route_on(g) and not g.get("active") and "gps_cancel" in b
        note("route")
        r.shot("s2_route.png", "route set, GPS off")
        press(r, "gps", 2.5)
        g = gps(r)
        checks["start: GPS running and lit"] = bool(g.get("active")) and buttons(r).get("gps", {}).get("lit")
        note("running")
        r.shot("s3_running.png", "GPS running")

        # --- pause ------------------------------------------------------------
        press(r, "gps", 1.5)
        g = gps(r)
        here = r.hero_cell()
        time.sleep(1.5)
        checks["pause: GPS off, route kept, 取消 kept"] = (not g.get("active") and route_on(g)
                                                          and "gps_cancel" in buttons(r))
        checks["pause: the hero stays"] = r.hero_cell() == here
        checks["pause: chat says paused"] = chat_has(r, "GPS 已暫停")
        note("paused")
        r.shot("s4_paused.png", "paused")

        # --- resume -----------------------------------------------------------
        press(r, "gps", 2.5)
        checks["resume: GPS running again"] = bool(gps(r).get("active")) and r.hero_cell() != here
        note("resumed")
        r.shot("s5_resumed.png", "resumed")

        # --- cancel -----------------------------------------------------------
        press(r, "gps_cancel", 1.5)
        g = gps(r)
        checks["cancel: GPS off, route cleared, 取消 gone"] = (not g.get("active") and not route_on(g)
                                                               and "gps_cancel" not in buttons(r))
        checks["cancel: chat says cancelled"] = chat_has(r, "導航路線已取消")
        note("cancelled")
        r.shot("s6_cancelled.png", "cancelled")
        press(r, "gps", 1.0)
        checks["after cancel: GPS finds again (armed)"] = bool(gps(r).get("armed"))
        press(r, "gps", 0.6)
        r.say("/navi")

        # --- a window over the buttons -----------------------------------------
        # Route again, so 取消 shows; drag the inventory (ClientApp's window)
        # over the column, raise the navigation window (world_info) above it,
        # then click the inventory where it covers 取消 and GPS.
        r.say("/navi prt_fild08 170 365", 1.2)
        if not nav_panel(r):
            r.say("/navi", 0.8)  # the navigation window (world_info group) open
        b = buttons(r)
        r.key("e", ["alt"], 1.0)
        frames = r.frames()
        report["frames_before_drag"] = frames
        inv = frames.get("inventory")
        if inv and "gps_cancel" in b:
            ix, iy, iw, ih = inv
            cx, cy = centre(b["gps_cancel"])
            gx, gy = centre(b["gps"])
            # Grab the title bar; drop it so the window's middle lands over 取消.
            sx, sy = ix + 30, iy + 8
            tx, ty = cx - iw / 2 + 30, cy - 20
            r.mouse("down", sx, sy)
            for k in range(1, 11):
                r.mouse("move", sx + (tx - sx) * k / 10, sy + (ty - sy) * k / 10, 0.05)
            r.mouse("up", tx, ty, 0.6)
            inv = r.frames().get("inventory")
            report["inventory_after_drag"] = inv
            covers = lambda px, py: inv and inv[0] <= px < inv[0] + inv[2] and inv[1] <= py < inv[1] + inv[3]
            checks["overlap: the inventory covers 取消 and GPS"] = bool(covers(cx, cy) and covers(gx, gy))
            # Raise the navigation window: a click on its title bar.
            nav = nav_panel(r)
            checks["overlap: navigation window open"] = bool(nav)
            if nav:
                fx, fy, fw, fh = nav["frame"]
                r.click(fx + fw / 2, fy + 6, 0.6)
            order = r.windows().get("windows", [])
            report["stack_before_click"] = order
            # The case the fix is for: world_info above the inventory.
            checks["overlap: world_info above the inventory"] = (
                "world_info" in order and "inventory" in order and order.index("world_info") > order.index("inventory"))
            before = gps(r)
            r.click(cx, cy, 0.8)
            r.click(gx, gy, 0.8)
            after = gps(r)
            report["overlap_gps"] = {"before": {k: v for k, v in before.items() if k != "route"},
                                     "after": {k: v for k, v in after.items() if k != "route"},
                                     "route_before": route_on(before), "route_after": route_on(after)}
            checks["overlap: clicks on the inventory press neither button"] = (
                route_on(after) and not after.get("active") and not after.get("armed"))
            r.shot("o1_covered.png", "inventory over the buttons, clicked there")
        else:
            checks["overlap: inventory frame and 取消 known"] = False
        r.key("e", ["alt"], 0.6)
        press(r, "gps_cancel", 1.0)
    except Exception as error:
        report["errors"].append(f"game: {error!r}")
    finally:
        if proc.poll() is None:
            proc.terminate()
            proc.wait(timeout=20)
        wait_until(lambda: not BACKEND.is_online(cid), 30)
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
