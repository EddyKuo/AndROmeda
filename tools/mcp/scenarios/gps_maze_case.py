#!/usr/bin/env python3
"""GPS through the Labyrinth Forest and the world map's teleport click
(gps.md §7, 2026-12-09), against the local rathena.

  m1_start.png     prt_fild01 next to the maze gate, "/gps prt_maze03"
  m2_maze01.png    inside prt_maze01: the GPS walks to a portal back into the
                   same map (the rooms are joined only by warps, rAthena
                   npc/warps/dungeons/prt_maze.txt)
  m3_arrived.png   on prt_maze03 (Baphomet's map)
  w1_toggle.png    world map, "點擊：傳送" switched on
  w2_warped.png    after a click on the prontera rectangle: @warp prontera

  python tools/mcp/scenarios/gps_maze_case.py --client build/ro_client/Release/ro_client.exe \
      --cwd . --out <tmp>/gps_maze_case

Account skilltest1 / SkillTest1 (char_id 150008, GM). The character must be
offline; its rows are snapshotted and put back offline at the end
(manual_shots_case.snapshot). It walks hidden (@hide) so the maze monsters
leave it alone; nothing is spawned.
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


def gps(r):
    return r.state("gps").get("gps", {})


def on_map(r):
    s = r.state("scene")
    return "" if s.get("loading") else s.get("map", "").split(".")[0]


def follow_gps(r, report, goal, timeout):
    """Polls until the GPS stops; records every map and the walk targets."""
    trail, rooms = [], set()
    deadline = time.time() + timeout
    while time.time() < deadline:
        g = gps(r)
        m = on_map(r)
        if m and (not trail or trail[-1][0] != m):
            trail.append((m, r.hero_cell()))
        if m == "prt_maze01" and "m2_maze01.png" not in report["shots"]:
            time.sleep(4)
            r.shot("m2_maze01.png", "inside prt_maze01")
        if m:
            rooms.add((m, g.get("walk_to") and tuple(g["walk_to"])))
        if not g.get("active"):
            break
        time.sleep(1)
    report["maze"] = {"trail": trail, "last_message": gps(r).get("last_message"), "walk_targets": len(rooms)}
    return on_map(r) == goal


def world_map_hots(r):
    """The world map panel's hots [x, y, w, h, action, arg]: of the
    world_info panels, the one with the map rectangles (action 2)."""
    shots = r.windows().get("window_panels", {}).get("world_info", [])
    best = max(shots, key=lambda s: sum(1 for h in s["hots"] if h[4] == 2), default=None)
    return best["hots"] if best else []


def section_rect(r):
    """The world map's prontera rectangle: the panel's hot area whose
    action is WorldMapWindow::section, found by elimination (the buttons are
    known). Returns the panel's buttons and areas as the client lists them."""
    w = r.windows()
    return w.get("window_panels", {}), w.get("window_frames", {})


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--user", default="skilltest1")
    parser.add_argument("--password", default="tester")
    parser.add_argument("--char-name", default="SkillTest1")
    parser.add_argument("--char-id", type=int, default=150008)
    parser.add_argument("--appearance", default="build/appearance_db.json")
    parser.add_argument("--skip-maze", action="store_true")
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
               "--appearance", os.path.abspath(os.path.join(args.cwd, args.appearance)),
               "--control", control, "--control-mode", "input"]
    report["command"] = command[:5] + ["***"] + command[6:]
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

        # --- (m) the maze ---------------------------------------------------
        if args.skip_maze:
            r.warp("prt_fild08", (170, 370))
        else:
          r.warp("prt_fild01", (136, 365))
          r.say("@hide", 1.0)
          r.say("/gps prt_maze03", 2.0)
          r.shot("m1_start.png", "GPS started on prt_fild01")
          g = gps(r)
          report["route"] = g.get("route")
          checks["gps started"] = bool(g.get("active"))
          arrived = follow_gps(r, report, "prt_maze03", 600)
          r.shot("m3_arrived.png", "where the GPS stopped")
          checks["passed prt_maze01"] = any(m == "prt_maze01" for m, _ in report["maze"]["trail"])
          checks["reached prt_maze03"] = arrived
          checks["gps says arrived"] = "已抵達" in (report["maze"]["last_message"] or "")

        # --- (w) world map teleport ----------------------------------------
        r.key("0", ["alt"], 1.5)
        hots = world_map_hots(r)
        report["world_map_hots"] = len(hots)
        toggle = [h for h in hots if h[4] == 4]  # WorldMapWindow::teleport
        checks["toggle button shown"] = bool(toggle)
        if toggle:
            x, y, w, h = toggle[0][:4]
            r.click(x + w / 2, y + h / 2, 1.0)
            r.shot("w1_toggle.png", "teleport mode on")
            sections = [h for h in world_map_hots(r) if h[4] == 2]
            report["sections"] = len(sections)
            target = pick_prontera(args.cwd, sections)
            report["prontera_rect"] = target
            if target:
                since = r.mark()
                r.click(target[0] + target[2] / 2, target[1] + target[3] / 2, 1.5)
                wait_until(lambda: on_map(r) == "prontera", 20)
                time.sleep(2.5)
                checks["warped to prontera"] = on_map(r) == "prontera"
                checks["no navigation started"] = not (gps(r).get("route") or {}).get("active")
                r.shot("w2_warped.png", "after the world map click")
                report["warp_sent"] = r.seen(since, "@warp prontera")
            else:
                checks["prontera rectangle found"] = False
        if not args.skip_maze:
            r.say("@hide", 1.0)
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
        if now != snap:
            report["restored_diff"] = {k: {"before": snap[k]["rows"], "after": now[k]["rows"]}
                                       for k in snap if now[k] != snap[k]}
    report["passed"] = bool(checks) and all(checks.values()) and not report["errors"] and report["restored_equal"]
    with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, indent=1, ensure_ascii=False)
    print(json.dumps({k: report.get(k) for k in ("checks", "errors", "maze", "restored_equal", "passed")},
                     ensure_ascii=False, indent=1))
    return 0 if report["passed"] else 1


def pick_prontera(cwd, sections):
    """sections carry the section index as arg (b[5]); world_info.tsv lists
    the world map's sect rows in order, so prontera's index is its row."""
    path = os.path.join(cwd, "build", "world_info.tsv")
    index, i = -1, 0
    with open(path, encoding="utf-8") as f:
        for line in f:
            cols = line.rstrip("\n").split("\t")
            if cols[0] == "world" and i:
                break
            if cols[0] == "sect" and cols[1] == "worldmap.jpg":
                if cols[2] == "prontera":
                    index = i
                    break
                i += 1
    return next((b for b in sections if len(b) > 5 and b[5] == index), None)


if __name__ == "__main__":
    sys.exit(main())
