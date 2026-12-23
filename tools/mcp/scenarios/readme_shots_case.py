#!/usr/bin/env python3
"""The README's game pictures (docs/images/*.jpg), taken again through the client's
control socket (docs/1-guide/107-mcp.md) against a throw-away ro_server.

  python tools/mcp/scenarios/readme_shots_case.py --out <tmp>/readme [--steps hud,minimap]
  python tools/mcp/scenarios/readme_shots_case.py --out <tmp>/readme --publish

It makes the database ro_readme in ro_server's PostgreSQL container, starts ro_server
on ports 7960-7962 with it, makes one GM account and the character Andromeda, dresses
her with GM commands, walks through the steps and stops both programs. No other
database, account or character is used; --drop removes the database at the end.

The PNGs stay in OUT. --publish writes the ones in OUT to docs/images as JPEG: look at
them first. Only the character Andromeda may be on them.
"""
import argparse
import base64
import io
import json
import os
import subprocess
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.dirname(HERE))
from ro_client_mcp import ControlClient  # noqa: E402
from manual_shots_case import Run, around, click_unit, game_state, npc_near  # noqa: E402
from mount_case import wait_until  # noqa: E402
from world_map_monsters_case import MONSTERS, SECTION, hot, section_index, world_map  # noqa: E402

EXE = ".exe" if os.name == "nt" else ""
PORTS = {"LoginPort": 7960, "CharPort": 7961, "MapPort": 7962}
DB, USER, PASSWORD, NAME = "ro_readme", "readme1", "readme1", "Andromeda"
PG = ["docker", "exec", "ro-server-pg-1", "psql", "-U", "ro", "-d", "ro", "-X", "-q", "-A", "-t", "-c"]
JOB, MAGE = 4252, 4255                       # Dragon Knight, Arch Mage
OUTFIT = [19596, 20524, 5979]                # costume head, garment, low (rathena db/re/item_db_equip.yml)
ARMS = [1163, 2301]
TILT = -6                                    # notches of Shift + wheel for the HD-2D pictures
BAG = [(501, 30), (502, 20), (505, 15), (512, 8), (909, 40), (714, 3), (984, 10), (985, 10), (607, 5), (12214, 1)]


def sql(text):
    return subprocess.run([*PG, text], check=True, capture_output=True, text=True, encoding="utf-8").stdout.strip()


class Shots(Run):
    """Run, with pictures kept in the window's real pixels and an optional enlargement."""

    def shot(self, name, note="", crop=None, zoom=1):
        from PIL import Image
        data = self.c.screenshot(crop=crop, native=True)
        im = Image.open(io.BytesIO(base64.b64decode(data["png_base64"]))).convert("RGB")
        if zoom != 1:
            im = im.resize((im.width * zoom, im.height * zoom), Image.NEAREST)
        im.save(os.path.join(self.out, name + ".png"))
        print(f"  {name} {im.size}", flush=True)

    def button(self, name):
        return next((b for b in self.state("gps").get("minimap_buttons", []) if b["name"] == name), None)

    def press(self, name, pause=1.0):
        x, y, w, h = self.button(name)["rect"]
        self.click(x + w / 2, y + h / 2, pause)

    def away(self):
        """The mouse off every window and unit."""
        c = self.report["canvas"]
        self.mouse("move", c["width"] * 0.5, c["height"] - 4, 0.4)

    def zoom(self, notches):
        c = self.report["canvas"]
        for _ in range(abs(notches)):
            self.c.input([{"kind": "wheel", "x": c["width"] * 0.6, "y": c["height"] * 0.55, "dy": 1 if notches > 0 else -1}])
            time.sleep(0.1)
        time.sleep(1.0)

    def tilt(self, notches):
        """Shift + wheel: the camera lower (negative) or higher."""
        c = self.report["canvas"]
        for _ in range(abs(notches)):
            self.c.input([{"kind": "wheel", "x": c["width"] * 0.6, "y": c["height"] * 0.55,
                           "dy": 1 if notches > 0 else -1, "mods": ["shift"]}])
            time.sleep(0.1)
        time.sleep(0.8)
        self.report.setdefault("pitch", []).append(self.state("canvas")["canvas"]["camera"].get("pitch"))

    def bag_slots(self):
        return self.state("windows").get("bag", {}).get("slots", [])

    def bag_tab(self, n):
        f = self.frames()["inventory"]
        self.click(f[0] + f[2] * (0.13 + 0.245 * n), f[1] + 34, 0.6)

    def clean(self):
        """Every window opened by a step closed again (its X), so that none covers the next picture."""
        for _ in range(3):
            left = {k: f for k, f in self.frames().items() if k not in self.report["fixed"]}
            if not left:
                return
            for f in left.values():
                self.click(f[0] + f[2] - 16, f[1] + 16, 0.5)
        print("  still open:", list(self.frames()))


def dress(r):
    r.say(f"@jobchange {JOB}", 1.5)
    r.say("@blvl 250", 0.8)
    r.say("@jlvl 50", 0.8)
    r.say("@allstats", 0.6)
    r.say("@allskill", 1.0)
    r.say("@zeny 1250000", 0.4)
    for item, amount in BAG:
        r.say(f"@item {item} {amount}", 0.3)
    for item in OUTFIT + ARMS:
        r.say(f"@item {item} 1", 0.3)
    r.say("@heal", 0.6)
    r.key("E", ["alt"], 1.0)
    r.bag_tab(1)
    for item in OUTFIT + ARMS:
        slot = next((s for s in r.bag_slots() if s["item_id"] == item), None)
        if slot:
            r.click(slot["x"], slot["y"], 1.0, clicks=2)
        else:
            print("  not in the bag:", item)
    r.bag_tab(0)
    bar = r.frames().get("hotbar")
    for n, item in enumerate((501, 502, 505, 607)):
        slot = next((s for s in r.bag_slots() if s["item_id"] == item), None)
        if slot and bar:
            to = (bar[0] + 47 + 34 * n, bar[1] + 21)
            r.mouse("down", slot["x"], slot["y"])
            r.mouse("move", (slot["x"] + to[0]) / 2, (slot["y"] + to[1]) / 2)
            r.mouse("move", *to)
            r.mouse("up", *to, pause=0.5)
    r.key("E", ["alt"], 0.5)


def hud(r):
    r.warp("prontera", (148, 200))
    r.away()
    r.shot("hud")


def minimap(r):
    r.warp("prontera", (156, 188))
    w = r.report["canvas"]["width"]
    marks = [m for m in r.state("minimap")["minimap"]["marks"] if m.get("name")]
    r.report["marks"] = marks[:60]
    if marks:
        m = next((m for m in marks if m["name"].startswith("→")), marks[0])
        r.mouse("move", m["x"], m["y"], 0.8)
    r.shot("minimap", crop={"x": w - 290, "y": 0, "w": 290, "h": 200}, zoom=2)
    r.away()


def boss(r):
    r.warp("prt_fild08", (170, 365))
    r.say("@hide", 0.6)
    r.say("@monster 1090 1", 0.8)
    r.say("@monster 1086 1", 2.0)
    marks = r.state("minimap")["minimap"]["marks"]
    r.report["boss_marks"] = marks
    m = next((m for m in marks if m["name"] == "黃金蟲"), None)
    if m:
        r.mouse("move", m["x"], m["y"], 0.8)
    w = r.report["canvas"]["width"]
    r.shot("minimap_boss", crop={"x": w - 290, "y": 0, "w": 290, "h": 200}, zoom=2)
    r.say("@killmonster2", 1.0)
    r.say("@hide", 0.8)
    r.away()


def gps(r):
    r.warp("prontera", (156, 188))
    r.say("/navi prt_fild08 170 365", 1.5)
    r.press("gps", 0.5)
    r.clean()  # the navigation window; the walk goes on
    r.away()
    r.shot("gps")
    if r.button("gps_cancel"):
        r.press("gps_cancel")
    else:
        r.press("gps")
    r.key("Escape", None, 0.6)


def commands(r):
    r.warp("prontera", (156, 188))
    names = [b["name"] for b in r.state("gps").get("minimap_buttons", [])]
    r.report["buttons"] = names
    r.press("commands" if "commands" in names else "menu" if "menu" in names else names[-1])
    r.away()
    frames = r.frames()
    r.shot("command_menu", crop=around(frames["world_info"]) if "world_info" in frames else None)
    r.key("Escape", None, 0.6)


def bag(r):
    r.warp("prontera", (156, 188))
    r.key("E", ["alt"], 1.0)
    s = next(s for s in r.bag_slots() if s["item_id"] == 607)
    r.mouse("move", s["x"] - 5, s["y"] - 5)
    r.mouse("move", s["x"], s["y"], 0.9)
    f = r.frames()["inventory"]
    r.shot("inventory", crop=around([f[0], f[1], f[2] + 190, f[3]]))
    r.key("E", ["alt"], 0.5)


def windows(r):
    r.warp("prontera", (156, 188))
    for key, name in (("Q", "equipment"), ("A", "status"), ("L", "emotion"), ("/", "help")):
        before = set(r.windows().get("windows", []))
        r.key(key, ["alt"], 1.0)
        r.away()
        w = r.windows()
        opened = [k for k in w["windows"] if k not in before]
        r.shot(name, crop=around(*(w["window_frames"].get(k) for k in opened)))
        r.key(key, ["alt"], 0.5)


def skills(r):
    r.warp("prontera", (156, 188))
    r.key("S", ["alt"], 1.0)
    f = r.frames()["skill"]
    r.away()
    r.shot("skill_list", crop=around(f))
    r.click(f[0] + 266, f[1] + 293, 1.0)
    f2 = r.frames()["skill"]
    r.away()
    r.shot("skill_tree", crop=around(f2))
    r.click(f2[0] + 266, f2[1] + 293, 0.5)
    r.key("S", ["alt"], 0.5)


def settings(r):
    r.warp("prontera", (156, 188))
    r.key("O", ["alt"], 1.0)
    r.away()
    r.shot("settings", crop=around(r.frames()["game_windows"]))
    r.key("O", ["alt"], 0.5)
    before = set(r.windows().get("windows", []))
    r.say("/graphics", 1.0)
    w = r.windows()
    opened = [k for k in w["windows"] if k not in before]
    r.report["graphics"] = {k: w.get("window_panels", {}).get(k) for k in opened}
    if opened:
        hots = [h for k in opened for p in w["window_panels"].get(k, []) for h in p["hots"]]
        tabs = [h for h in hots if h[4] == 1]
        if len(tabs) >= 3:
            r.click(tabs[2][0] + tabs[2][2] / 2, tabs[2][1] + tabs[2][3] / 2, 0.8)
        r.away()
        r.shot("graphics", crop=around(*(r.frames().get(k) for k in opened)))
        r.key("Escape", None, 0.5)


def worldmap(r):
    r.key("0", ["alt"], 1.5)
    panel = world_map(r)
    toggle = hot(panel, MONSTERS)
    r.click(toggle[0] + toggle[2] / 2, toggle[1] + toggle[3] / 2, 0.8)
    h = hot(world_map(r), SECTION, section_index(os.path.join(ROOT, "build", "world_info.tsv"), "worldmap.jpg", "prt_fild08"))
    r.mouse("move", h[0] + h[2] / 2, h[1] + h[3] / 2, 0.9)
    r.shot("world_map", crop=around(panel["frame"]))
    r.key("0", ["alt"], 0.6)


def kafra(r):
    r.warp("prontera", (146, 86))
    npc = wait_until(lambda: npc_near(r, (146, 89)), 8)
    click_unit(r, npc, 1.8)
    r.away()
    r.shot("npc_dialog")
    r.key("Return", None, 1.2)
    r.shot("npc_menu")
    leave_kafra(r)


def leave_kafra(r):
    """The script's own way out: the last entry of the menu, then the close button."""
    npc = r.windows().get("npc") or {}
    for _ in range(max(len(npc.get("options", [])) - 1, 0)):
        r.key("Down", None, 0.12)
    r.key("Return", None, 1.0)
    r.key("Return", None, 1.0)


def shop(r):
    r.warp("prontera", (178, 241))
    trader = wait_until(lambda: npc_near(r, (178, 244)), 8)
    click_unit(r, trader)
    f = wait_until(lambda: r.frames().get("shop"), 5)
    r.click(f[0] + 82, f[1] + 64, 1.5)  # 購買, ShopWindow::button_centre
    s = r.windows()["shop"]
    row = [x for x in s["rows"] if "x" in x][2]
    f = r.frames()["shop"]
    r.mouse("move", row["x"] - 5, row["y"] - 3)
    r.mouse("move", row["x"], row["y"], 0.9)
    r.shot("shop_buy", crop=around([f[0], f[1], f[2] + 60, f[3]]))
    r.click(f[0] + 307, f[1] + f[3] - 20, 1.0)  # 取消


def storage(r):
    r.warp("prontera", (156, 188))
    r.say("@storage", 1.5)
    if "inventory" not in r.frames():
        r.key("E", ["alt"], 0.8)
    for item in (909, 984, 985, 714):
        s = next((s for s in r.bag_slots() if s["item_id"] == item), None)
        if s is None:
            r.bag_tab(2)
            s = next((s for s in r.bag_slots() if s["item_id"] == item), None)
        if s:
            r.click(s["x"], s["y"], 0.8, clicks=2)
            r.key("Return", None, 0.6)
    r.bag_tab(0)
    f = r.frames()
    r.click(f["storage"][0] + f["storage"][2] * 0.87, f["storage"][1] + 34, 0.8)  # 其他
    r.away()
    r.shot("storage", crop=around(f["storage"], f.get("inventory")))
    r.key("Escape", None, 1.0)
    if "inventory" in r.frames():
        r.key("E", ["alt"], 0.5)


def camera(r):
    r.warp("prontera", (148, 200))
    r.say("/fog", 0.5)  # off: far out the map's fog covers everything
    r.zoom(-5)
    r.away()
    r.shot("camera_far")
    r.zoom(5)
    r.say("/fog", 0.5)


def field(r):
    r.warp("prt_fild08", (200, 200))
    r.say("@monster 1002 6", 1.2)
    r.say("@monster 1063 3", 1.5)
    mobs = r.units("monster")
    hero = r.hero_cell()
    mobs.sort(key=lambda u: abs(u["cell"][0] - hero[0]) + abs(u["cell"][1] - hero[1]))
    click_unit(r, mobs[0], 0.0)
    for n in range(8):
        time.sleep(0.15)
        r.shot(f"field_{n}")
    r.say("@killmonster2", 0.8)


def sprite(r):
    """The hero, enlarged, with the sprite smoothing off and on (Alt+F10)."""
    r.warp("prontera", (156, 120))
    r.zoom(4)
    c = r.report["canvas"]
    crop = {"x": c["width"] / 2 - 75, "y": c["height"] / 2 - 178, "w": 150, "h": 205}
    r.click(c["width"] / 2, c["height"] / 2 + 110, 2.5)  # a few cells south: she faces the camera
    r.mouse("move", 5, c["height"] - 5, 0.4)
    r.shot("sprite_pixel", crop=crop, zoom=3)  # off is the default
    r.key("F10", ["alt"], 0.8)
    r.shot("sprite_smooth", crop=crop, zoom=3)
    r.key("F10", ["alt"], 0.8)
    r.report["hd2d_state"] = r.state("canvas").get("hd2d")
    r.zoom(-4)


def hd2d(r):
    r.say("/fog", 0.5)
    r.warp("prontera", (146, 176))
    r.tilt(TILT)
    r.away()
    r.shot("hd2d_off")
    r.say("/graphics hd2d on", 1.5)
    r.away()
    r.shot("hd2d_on")
    r.tilt(-TILT)
    r.warp("prontera", (146, 86))
    npc = wait_until(lambda: npc_near(r, (146, 89)), 8)
    click_unit(r, npc, 3.5)
    r.away()
    r.shot("hd2d_closeup")
    r.key("Return", None, 1.0)
    leave_kafra(r)
    r.warp("prt_fild08", (206, 200))
    r.tilt(TILT)
    c = r.report["canvas"]
    crop = {"x": c["width"] * 0.15, "y": 0, "w": c["width"] * 0.62, "h": c["height"] * 0.8}
    for notches, name in ((-4, "far"), (3, "mid"), (3, "near")):
        r.zoom(notches)
        r.shot("hd2d_dof_" + name, crop=crop)
    r.zoom(-2)
    r.tilt(-TILT)
    r.say("/fog", 0.5)
    r.say("/graphics hd2d off", 0.8)


def snow(r):
    r.warp("xmas", (147, 134))
    time.sleep(3)
    r.away()
    r.shot("snow")


def glow(r):
    """The basic information window in each of the 8 outline styles (設定 → 視窗光框), 4 a row."""
    from PIL import Image
    r.warp("prontera", (156, 188))
    r.key("O", ["alt"], 1.0)
    f, box = r.frames()["game_windows"], around(r.frames()["basic_info"])
    for n in range(8):
        r.away()
        time.sleep(0.6)
        r.shot(f"glow_{n}", crop=box)
        r.click(f[0] + 226, f[1] + 30 + 8 + 25 * 11 + 10, 0.4)  # settings_window.cpp: the 12th row's right button
    r.key("O", ["alt"], 0.5)
    parts = [Image.open(os.path.join(r.out, f"glow_{n}.png")) for n in range(8)]
    w, h = parts[0].size
    sheet = Image.new("RGB", (w * 4, h * 2))
    for n, im in enumerate(parts):
        sheet.paste(im, (n % 4 * w, n // 4 * h))
    sheet.save(os.path.join(r.out, "window_glow.png"))


def warper(r):
    r.warp("prt_fild08", (166, 368))
    npc = wait_until(lambda: npc_near(r, (166, 372)), 8)
    click_unit(r, npc, 1.8)
    r.key("Return", None, 1.5)  # 城鎮
    r.away()
    r.shot("warper", crop=around(r.frames()["npc"]))
    leave_kafra(r)  # 離開 is the last entry here too


def opened(r, name, press):
    before = set(r.windows().get("windows", []))
    press()
    time.sleep(1.5)
    r.away()
    w = r.windows()
    frames = [w["window_frames"].get(k) for k in w["windows"] if k not in before]
    r.shot(name, crop=around(*[f for f in frames if f]) if any(frames) else None)
    r.clean()


def find(r, text):
    r.say("/navi", 1.0)
    f = r.frames()["world_info"]
    r.click(f[0] + 100, f[1] + 40, 0.4)
    r.c.input([{"kind": "text", "text": text}])
    r.click(f[0] + 345, f[1] + 40, 0.8)  # 搜尋


def more(r):
    r.warp("prontera", (156, 188))
    opened(r, "cash_shop", lambda: r.press("cash"))
    opened(r, "navigation", lambda: find(r, "普隆德拉"))
    opened(r, "achievement", lambda: r.key("K", ["alt"]))
    opened(r, "roulette", lambda: r.press("roulette"))
    r.say("/organize Andromeda", 1.0)
    opened(r, "party", lambda: r.key("Z", ["alt"]))


def city(r):
    """The game played in the remade 3D towns; needs --city-dir."""
    for where, cell, sky, name in (("prontera", (156, 178), "10:30", "play_prontera"), ("geffen", (119, 80), "19:30", "play_geffen"),
                                   ("payon", (160, 170), "16:00", "play_payon"), ("prontera", (156, 178), "rain", "play_rain"),
                                   ("alberta", (120, 60), "9:00", "play_alberta"), ("comodo", (200, 145), "21:00", "play_comodo")):
        r.warp(where, cell)
        r.say(f"/sky {sky}", 0.5)
        if sky != "rain":
            r.say("/sky clear", 0.5)
        r.away()
        time.sleep(12)  # the town's file is read in the background; the chat lines fade
        r.shot(name)


STEPS = {f.__name__: f for f in (hud, minimap, boss, gps, commands, bag, windows, skills, settings, worldmap, kafra, shop,
                                storage, camera, field, sprite, hd2d, snow, glow, warper, more, city)}


def to_png(bmp, png):
    from PIL import Image
    Image.open(bmp).convert("RGB").save(png)
    os.remove(bmp)


def login(client, out, env):
    shots = {n: os.path.join(out, n + ".bmp") for n in ("login", "char_select")}
    script = ";".join(["until:login", "wait:90", "click:user", f"type:{USER}", "click:password", f"type:{PASSWORD}",
                       "hover:login", "wait:10", f"shot:{shots['login']}", "wait:5", "click:login", "until:chars",
                       f"pick:{NAME}", "wait:150", f"shot:{shots['char_select']}", "wait:5", "quit"])
    with open(os.path.join(out, "login.log"), "w", encoding="utf-8") as log:
        subprocess.run([client, "--online", "--port", str(PORTS["LoginPort"]), *env, "--login-script", script],
                       cwd=ROOT, timeout=240, stdout=log, stderr=subprocess.STDOUT)
    for name, bmp in shots.items():
        if os.path.exists(bmp):
            to_png(bmp, os.path.join(out, name + ".png"))
            print("  " + name)


def play(client, out, env, steps, extra=(), report=None):
    """A client in the game, the steps, the client closed."""
    control, log_path = os.path.join(out, "control.json"), os.path.join(out, "client.log")
    if os.path.exists(control):
        os.remove(control)
    proc = subprocess.Popen([client, "--online", "--port", str(PORTS["LoginPort"]), "--user", USER, "--password", PASSWORD,
                             "--char", NAME, *env, "--trace", "--control", control, *extra], cwd=ROOT,
                            stdout=open(log_path, "w", encoding="utf-8"), stderr=subprocess.STDOUT)
    try:
        c = ControlClient(control, connect_timeout=90)
        if not wait_until(lambda: (lambda s: s.get("scene") == "online" and not s.get("loading"))(game_state(c, ["scene"])), 90):
            raise RuntimeError("not in game")
        time.sleep(2)
        r = Shots(c, out, log_path, report)
        report["canvas"] = r.state("canvas")["canvas"]
        report["fixed"] = list(r.frames())
        for step in steps:
            print(step.__name__, flush=True)
            try:
                r.clean()
                step(r)
            except Exception as e:  # the later steps do not depend on it
                report["errors"].append(f"{step.__name__}: {e!r}")
                print("  ERROR", repr(e), flush=True)
    finally:
        proc.terminate()
        proc.wait(timeout=20)


def publish(out):
    from PIL import Image
    target = os.path.join(ROOT, "docs", "images")
    for f in sorted(os.listdir(out)):
        if f.endswith(".png") and not f.startswith(("field_", "skill_fx_", "glow_")):
            im = Image.open(os.path.join(out, f)).convert("RGB")
            im.thumbnail((1280, 1280), Image.LANCZOS)
            im.save(os.path.join(target, f[:-4] + ".jpg"), quality=88, optimize=True)
            print(f, im.size)


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--client", default=os.path.join(ROOT, "dist", "ro_client" + EXE))
    ap.add_argument("--server", default=os.path.join(ROOT, "build", "ro_server", "bin", "RoServer.Host", "Release", "net10.0", "ro_server" + EXE))
    ap.add_argument("--out", required=True)
    ap.add_argument("--steps", default="login," + ",".join(n for n in STEPS if n != "city") + ",skill_fx")
    ap.add_argument("--city-dir", help="folder or .grf with the remade towns, for the step city")
    ap.add_argument("--publish", action="store_true")
    ap.add_argument("--drop", action="store_true")
    args = ap.parse_args()
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    if args.publish:
        return publish(out)

    fresh = sql(f"select 1 from pg_database where datname='{DB}'") != "1"
    if fresh:
        sql(f"create database {DB}")
    config = os.path.join(out, "server.json")
    with open(config, "w", encoding="utf-8") as f:
        json.dump({**PORTS, "Database": f"Host=127.0.0.1;Port=5440;Username=ro;Password=ro;Database={DB}"}, f)
    run = [args.server, "--config", config]
    cwd = os.path.join(ROOT, "ro_server")
    subprocess.run([*run, "--migrate"], cwd=cwd, check=True, stdout=subprocess.DEVNULL)
    if fresh:
        subprocess.run([*run, "--add-account", USER, PASSWORD, "F", "99"], cwd=cwd, check=True, stdout=subprocess.DEVNULL)
        subprocess.run([*run, "--add-char", USER, NAME], cwd=cwd, check=True, stdout=subprocess.DEVNULL)
    log_path = os.path.join(out, "server.log")
    report = {"errors": []}
    server = subprocess.Popen(run, cwd=cwd, stdout=open(log_path, "w", encoding="utf-8"), stderr=subprocess.STDOUT)
    try:
        def up():
            if server.poll() is not None:
                raise RuntimeError("ro_server stopped, see server.log")
            with open(log_path, encoding="utf-8", errors="replace") as f:
                return f"map listening on 127.0.0.1:{PORTS['MapPort']}" in f.read()
        if not wait_until(up, 180):
            raise RuntimeError("ro_server did not start, see server.log")
        env = ["--no-prefs", "--mute", "--no-bgm", "--appearance", os.path.join(ROOT, "build", "appearance_db.json"),
               "--window-opacity", "90"]  # the default 70 lets too much of the map through for a picture
        if args.city_dir:
            env += ["--city-dir", args.city_dir]
        names = args.steps.split(",")
        steps = [STEPS[n] for n in names if n in STEPS]
        if fresh or "dress" in names:
            play(args.client, out, env, [dress], report=report)  # its GM lines stay out of the pictures
            time.sleep(2)
        if steps:
            play(args.client, out, env, steps, report=report)
            time.sleep(2)
        if "login" in names:
            login(args.client, out, env)
            time.sleep(2)
        if "skill_fx" in names:
            def mage(r):
                r.say(f"@jobchange {MAGE}", 1.0)
                r.say("@allskill", 1.0)
                r.warp("prt_fild08", (200, 200))
                r.say("@monster 1002 8", 1.0)
                r.away()

            def cast(r):
                for n in range(24):
                    r.shot(f"skill_fx_{n:02d}")
                    time.sleep(0.2)
                r.say("@killmonster2", 0.6)
                r.say(f"@jobchange {JOB}", 1.0)
            play(args.client, out, env, [mage], report=report)
            time.sleep(2)
            play(args.client, out, env, [cast], extra=["--graphics", "hd2d on", "--skill-ground-test", "89:2,2|83:-2,1"], report=report)
    finally:
        server.terminate()
        server.wait(timeout=30)
        with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
            json.dump(report, f, indent=1, ensure_ascii=False)
        if args.drop:
            sql(f"drop database if exists {DB}")
    print("errors:", report["errors"])
    return 1 if report["errors"] else 0


if __name__ == "__main__":
    sys.exit(main())
