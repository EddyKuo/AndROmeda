#!/usr/bin/env python3
"""GPS scenario (gps.md, 2026-12-08): the small button column left of the
minimap and the GPS following a route by itself, against the local rathena.

  0_column_before.png  (with --old-client) the old 64 x 28 buttons at
                       screen_w - 260, for comparison
  0_column_after.png   the 40 x 18 column hugging the minimap: 商城, 輪盤, GPS
  c1_started.png / c2_cancelled.png   (c) GPS on a walk to prt_fild08, then a
                       click on the ground: GPS stops, the route stays
  b1_armed.png .. b4_arrived.png   (b) GPS pressed with no target: the
                       navigation window opens, "prt_fild08" searched and
                       picked, GPS walks out of prontera onto the field
  a1_to_kafra.png .. a6_arrived.png   (a) "/navi pay_fild08 40 74", GPS
                       button: walk to the Kafra (prontera 146,89), her pages
                       and menus answered (Use Teleport Service, Payon), warp
                       to payon, walk to the field portal, the cell on
                       pay_fild08
  d1_kafra.png / d2_stopped.png   (d) zeny 0: F_KafTele's "not enough zeny"
                       page closed the script's own way (0x00b6 -> 0x0146),
                       GPS stopped with a chat line
  report.json          checks, GPS states, the DB snapshot before and after

  python tools/mcp/scenarios/gps_case.py --client <worktree>/build/ro_client/Release/ro_client.exe \
      --cwd . --appearance build/appearance_db.json --out <tmp>/gps_case \
      [--old-client dist/ro_client.exe]

Account skilltest3 / SkillTest3 (char_id 150011). The character must be
offline. Its map, cell and zeny and its inventory are saved first and put
back at the end (the Kafra takes 1200 zeny on the server). No spawns.
"""
import argparse
import base64
import hashlib
import json
import os
import subprocess
import sys
import time

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
from ro_client_mcp import ControlClient  # noqa: E402
from mount_case import sql, wait_until  # noqa: E402
from npc_markup_case import log_size, seen  # noqa: E402

START = ("prontera", 156, 120)


def shot(client, path, crop=None):
    data = client.screenshot(crop=crop) if crop else client.screenshot()
    with open(path, "wb") as f:
        f.write(base64.b64decode(data["png_base64"]))


def gps(client):
    return client.state(["gps"]).get("gps", {})


def buttons(client):
    return {b["name"]: b for b in client.state(["gps"]).get("minimap_buttons", [])}


def scene(client):
    return client.state(["scene", "hero"])


def say(client, text, pause=0.8):
    client.input([{"kind": "say", "text": text}])
    time.sleep(pause)


def click(client, x, y, pause=0.6):
    client.input([{"kind": "click", "x": x, "y": y}])
    time.sleep(pause)


def press(client, name):
    b = buttons(client).get(name)
    if not b:
        return False
    x, y, w, h = b["rect"]
    click(client, x + w / 2, y + h / 2)
    return True


def snapshot(cid):
    row = sql(f"select last_map,last_x,last_y,zeny from `char` where char_id={cid}")
    inv = sql(f"select nameid,amount,equip,identify,refine,attribute,card0,card1,card2,card3,unique_id "
              f"from inventory where char_id={cid} order by id")
    return {"char": row, "inventory_rows": len(inv.splitlines()) if inv else 0,
            "inventory_md5": hashlib.md5(inv.encode()).hexdigest()}


def launch(args, out, tag):
    control = os.path.join(out, f"control_{tag}.json")
    if os.path.exists(control):
        os.remove(control)
    log_path = os.path.join(out, f"client_{tag}.log")
    exe = args.old_client if tag == "old" else args.client
    proc = subprocess.Popen([os.path.abspath(exe), "--online", "--user", args.user, "--password", args.password,
                             "--no-prefs", "--no-bgm", "--mute", "--trace", "--hover-at", "640,600",
                             "--appearance", os.path.abspath(args.appearance),
                             "--control", control, "--control-mode", "input"],
                            cwd=args.cwd, stdout=open(log_path, "w", encoding="utf-8"), stderr=subprocess.STDOUT)
    client = ControlClient(control, connect_timeout=60)
    ok = wait_until(lambda: (lambda s: s.get("scene") == "online" and not s.get("loading"))(client.state(["scene"])), 60)
    time.sleep(3)
    return proc, client, log_path, bool(ok)


def stop(proc):
    if proc and proc.poll() is None:
        proc.terminate()
        proc.wait(timeout=20)
    time.sleep(3)


def on_map(client, name):
    s = client.state(["scene"])
    return s.get("map", "").startswith(name) and not s.get("loading")


def nav_open(client):
    # The navigation window is the biggest ui::Panel of "world_info" (the GPS
    # button is one too).
    shots = client.state(["windows"]).get("window_panels", {}).get("world_info", [])
    return max(shots, key=lambda s: s["frame"][2] * s["frame"][3]) if shots else None


def close_nav(client):
    nav = nav_open(client)
    if nav and nav["frame"][2] > 100:
        say(client, "/navi")  # toggles the window


def nav_hot(client, action, arg=None):
    nav = nav_open(client)
    if not nav or nav["frame"][2] <= 100:
        return None
    for h in nav["hots"]:
        if h[4] == action and (arg is None or h[5] == arg):
            return h[0] + h[2] / 2, h[1] + h[3] / 2  # hots are screen rectangles (window_stack.cpp)
    return None


def gps_idle(client):
    g = gps(client)
    if g.get("active") or g.get("armed"):
        press(client, "gps")


def wait_gps_off(client, timeout):
    return wait_until(lambda: (lambda g: g if not g.get("active") else None)(gps(client)), timeout)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", required=True)
    parser.add_argument("--old-client")
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--user", default="skilltest3")
    parser.add_argument("--password", default="tester")
    parser.add_argument("--char-id", type=int, default=150011)
    parser.add_argument("--appearance", default="build/appearance_db.json")
    args = parser.parse_args()
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    cid = args.char_id
    report = {"checks": {}, "states": {}}
    checks, states = report["checks"], report["states"]
    before = snapshot(cid)
    report["db_before"] = before
    place = lambda m, x, y: sql(f"update `char` set last_map='{m}',last_x={x},last_y={y} where char_id={cid}")
    crop = {"x": 980, "y": 0, "w": 300, "h": 200}
    proc = None
    try:
        # --- the old column, for comparison.
        if args.old_client:
            place(*START)
            proc, client, log_path, ok = launch(args, out, "old")
            shot(client, os.path.join(out, "0_column_before.png"), crop)
            stop(proc)
            proc = None

        # --- session 1: (c), (b), (a).
        place(*START)
        proc, client, log_path, ok = launch(args, out, "main")
        checks["in game"] = ok
        col = buttons(client)
        states["minimap_buttons"] = col
        shot(client, os.path.join(out, "0_column_after.png"), crop)
        if all(k in col for k in ("cash", "roulette", "gps")):
            xs = {round(b["rect"][0]) for b in col.values()}
            checks["one column of 40x18 buttons, 4 px from the minimap"] = (
                len(xs) == 1 and all(b["rect"][2:] == [40, 18] for b in col.values())
                and abs(col["gps"]["rect"][0] + 40 + 4 - (1280 - 8 - 162)) < 1
                and col["cash"]["rect"][1] == 8 and col["roulette"]["rect"][1] == 30 and col["gps"]["rect"][1] == 52)
        else:
            checks["one column of 40x18 buttons, 4 px from the minimap"] = False

        # (c) cancel by clicking the ground.
        say(client, "/navi prt_fild08 170 365")
        close_nav(client)
        checks["c: GPS button with a target starts"] = press(client, "gps") and bool(
            wait_until(lambda: gps(client).get("active"), 5))
        time.sleep(3)
        states["c_running"] = gps(client)
        checks["c: GPS walks"] = scene(client)["hero"]["cell"] != [START[1], START[2]]
        checks["c: button lit"] = buttons(client).get("gps", {}).get("lit") is True
        shot(client, os.path.join(out, "c1_started.png"))
        click(client, 640, 560)  # the ground below the hero
        g = wait_gps_off(client, 5)
        states["c_stopped"] = g
        checks["c: a ground click stops GPS"] = bool(g) and "自己移動" in g.get("last_message", "")
        checks["c: the route stays"] = bool(g) and g["route"]["active"]
        time.sleep(1)
        shot(client, os.path.join(out, "c2_cancelled.png"))

        # (b) no target: the button opens the navigation window; pick prt_fild08.
        say(client, "/navi stop")
        press(client, "gps")
        g = gps(client)
        checks["b: armed, navigation window open"] = g.get("armed") is True and "world_info" in client.state(
            ["windows"]).get("windows", [])
        field = nav_hot(client, 1)  # NavigationWindow::search_field
        shot(client, os.path.join(out, "b1_armed.png"))
        if field:
            click(client, *field)
            client.input([{"kind": "text", "text": "prt_fild08"}])
            time.sleep(0.3)
            client.input([{"kind": "key", "key": "Return"}])
            time.sleep(1)
            result = nav_hot(client, 4, 0)  # the first result
            shot(client, os.path.join(out, "b2_search.png"))
            if result:
                click(client, *result)
        checks["b: picking a result starts GPS"] = bool(wait_until(lambda: gps(client).get("active"), 5))
        states["b_started"] = gps(client)
        close_nav(client)
        time.sleep(4)
        shot(client, os.path.join(out, "b3_walking.png"))
        g = wait_gps_off(client, 120)
        states["b_end"] = g
        checks["b: arrives on prt_fild08 (walk only)"] = bool(g) and "已抵達" in g.get("last_message", "") and on_map(
            client, "prt_fild08")
        checks["b: no Kafra on the walk-only route"] = all(
            s["type"] == 200 or s["type"] == 0 for s in states["b_started"].get("route", {}).get("steps", []))
        time.sleep(1)
        shot(client, os.path.join(out, "b4_arrived.png"))

        # (a) Kafra teleport plus walking, with a cell.
        say(client, "@warp prontera 156 120", 1)
        wait_until(lambda: on_map(client, "prontera"), 30)
        time.sleep(3)
        gps_idle(client)
        mark = log_size(log_path)
        say(client, "/navi pay_fild08 40 74")
        close_nav(client)
        press(client, "gps")
        g = gps(client)
        states["a_started"] = g
        steps = g.get("route", {}).get("steps", [])
        checks["a: route = Kafra to payon, then walk"] = (
            len(steps) == 3 and steps[0]["type"] == 204 and steps[0]["to_map"] == "payon" and steps[0]["at"] == [146, 89])
        wait_until(lambda: gps(client).get("phase") == "kafra_walk", 5)
        time.sleep(2)
        shot(client, os.path.join(out, "a1_to_kafra.png"))
        checks["a: talks to the Kafra"] = bool(wait_until(lambda: gps(client).get("phase") == "talking", 60))
        wait_until(lambda: seen(log_path, mark, "npc menu"), 10)
        time.sleep(0.2)
        shot(client, os.path.join(out, "a2_kafra_menu.png"))
        checks["a: chose Use Teleport Service"] = bool(wait_until(
            lambda: seen(log_path, mark, "[Izlude -> 600 z]") or seen(log_path, mark, "Payon -> "), 10))
        time.sleep(0.15)
        shot(client, os.path.join(out, "a3_destinations.png"))
        checks["a: warped to payon"] = bool(wait_until(lambda: on_map(client, "payon"), 20))
        time.sleep(2)
        states["a_payon"] = gps(client)
        checks["a: no dialog left after the warp"] = not client.state(["windows"]).get("npc_dialog")
        checks["a: GPS goes on in payon"] = states["a_payon"].get("active") is True
        shot(client, os.path.join(out, "a4_payon.png"))
        checks["a: walked into pay_fild08"] = bool(wait_until(lambda: on_map(client, "pay_fild08"), 150))
        time.sleep(2)
        shot(client, os.path.join(out, "a5_field.png"))
        g = wait_gps_off(client, 60)
        states["a_end"] = g
        hero = scene(client)["hero"]["cell"]
        report["a_final_cell"] = hero
        checks["a: arrived at the cell (within 3)"] = bool(g) and "已抵達" in g.get("last_message", "") and max(
            abs(hero[0] - 40), abs(hero[1] - 74)) <= 3
        with open(log_path, encoding="utf-8", errors="replace") as f:
            f.seek(mark)
            text = f.read()
        checks["a: CZ_CHOOSE_MENU (0x00b8) sent twice"] = text.count("-> 0x00b8") == 2
        report["a_dialog_trace"] = [l for l in text.splitlines() if l.startswith("npc ")][:20]
        shot(client, os.path.join(out, "a6_arrived.png"))
        stop(proc)
        proc = None

        # --- session 2: (d) zeny 0.
        sql(f"update `char` set zeny=0 where char_id={cid}")
        place("prontera", 150, 96)
        proc, client, log_path, ok = launch(args, out, "zeny0")
        mark = log_size(log_path)
        say(client, "/navi pay_fild08 40 74")
        close_nav(client)
        press(client, "gps")
        checks["d: talks to the Kafra"] = bool(wait_until(lambda: gps(client).get("phase") == "talking", 40))
        checks["d: script closes (0x00b6)"] = bool(wait_until(lambda: seen(log_path, mark, "<- 0x00b6"), 20))
        time.sleep(0.15)
        shot(client, os.path.join(out, "d1_kafra.png"))
        g = wait_gps_off(client, 10)
        states["d_end"] = g
        checks["d: GPS stops: not enough zeny"] = bool(g) and "Zeny 不夠" in g.get("last_message", "")
        checks["d: close answered (0x0146)"] = bool(wait_until(lambda: seen(log_path, mark, "-> 0x0146"), 5))
        checks["d: no dialog left"] = bool(wait_until(lambda: not client.state(["windows"]).get("npc_dialog"), 3))
        checks["d: still in prontera"] = on_map(client, "prontera")
        time.sleep(0.5)
        shot(client, os.path.join(out, "d2_stopped.png"))
        with open(log_path, encoding="utf-8", errors="replace") as f:
            f.seek(mark)
            report["d_dialog_trace"] = [l for l in f.read().splitlines()
                                        if l.startswith("npc ") or "0x00b6" in l or "0x0146" in l][:30]
    finally:
        stop(proc)
        m, x, y, z = before["char"].split("\t")
        sql(f"update `char` set last_map='{m}',last_x={x},last_y={y},zeny={z} where char_id={cid}")
        after = snapshot(cid)
        report["db_after"] = after
        checks["DB restored (map, cell, zeny, inventory)"] = after == before
        report["passed"] = bool(checks) and all(checks.values())
        with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
            json.dump(report, f, indent=1, ensure_ascii=False)
        print(json.dumps(report, ensure_ascii=False, indent=1))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
