#!/usr/bin/env python3
"""Screenshots for the user manual (docs/guides/30-user-manual.md).

The game screens are Gravity's art, so the pictures are not in git: this
script makes them again under assets/manual/ (git-ignored). The manual links
to them by these names.

  offline   01_offline_map.png       ro_client --map prontera --screenshot
  login     02_login.png             login form (--login-script shot:)
            03_servers.png           server list (--server-list-test adds a
                                     second, unreachable entry)
            04_char_select.png       character select, SkillTest1 picked
  game      in game through the control socket (--control-mode input),
            native pixels; window shots are cropped to the window:
            05_hud 06_basic_info 07_minimap 08_chat 09_hotbar (a Red Potion
            dragged onto F1), 10_inventory 11_equipment 12_status
            13_skill_list 14_skill_tree 15_party 16_friends 17_guild
            18_settings 19_key_bindings 20_world_map 21_quest
            22_achievement 23_macro 24_emotion 25_help, 26_camera_far
            (wheel), 27_field 28_attack (prt_fild08), 29_ground_item (an
            Apple dropped from the bag, then picked up), 30_npc_dialog 31_npc_menu
            32_npc_close (Kafra), 33_shop_choose 34_shop_buy 35_shop_sell,
            36_storage, 37_emote, 38_escape_menu
  studio    40_studio_browser.png    ro_studio --tab 0 --preview ...
            41_studio_doll.png       ro_studio --tab 1 --doll ...
            42_studio_items.png      ro_studio --tab 2 --item-filter ...

  python tools/mcp/scenarios/manual_shots_case.py --cwd . \\
      --client dist/ro_client.exe --studio dist/ro_studio.exe \\
      --appearance build/appearance_db.json --out assets/manual

Account skilltest1 / SkillTest1 (char_id 150008) by default; the character
must be offline. It is moved with @warp (prontera, prt_fild08), opens
windows, talks to a Kafra (welcome page -> menu -> Cancel -> close button)
and to a shop NPC (buy / sell lists, then Cancel), opens storage with
@storage, gives itself 4 sample items and an Apple (@item), drops the Apple
on the ground and picks it up again, and attacks a field monster
for a moment. No monster is spawned.
Afterwards (offline) every row of the character's tables this can touch is
put back and compared with the snapshot (report.json "restored_equal").
"""
import argparse
import base64
import json
import os
import subprocess
import sys
import time

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
REPO_ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))))  # tools/mcp/scenarios/ -> repo root
from ro_client_mcp import ControlClient  # noqa: E402
from mount_case import DB, sql, wait_until  # noqa: E402


def table(query):
    """Rows of a select with its column names (NULL kept as None)."""
    env = dict(os.environ, MSYS_NO_PATHCONV="1")
    out = subprocess.run([a for a in DB if a != "-N"] + [query], capture_output=True, text=True, env=env,
                         check=True, encoding="utf-8").stdout
    lines = out.splitlines()
    if not lines:
        return [], []
    cols = lines[0].split("\t")
    rows = [[None if v == "NULL" else v for v in line.split("\t")] for line in lines[1:]]
    return cols, rows


def quote(v):
    return "NULL" if v is None else "'" + v.replace("\\", "\\\\").replace("'", "''") + "'"


def tables(cid, account):
    """The rows this run can change: the character, its items, skills,
    hotkeys, variables, statuses, and the account's storage and variables."""
    return {
        "char": f"char_id={cid}",
        "inventory": f"char_id={cid}",
        "cart_inventory": f"char_id={cid}",
        "skill": f"char_id={cid}",
        "hotkey": f"char_id={cid}",
        "char_reg_num": f"char_id={cid}",
        "char_reg_str": f"char_id={cid}",
        "sc_data": f"char_id={cid}",
        "quest": f"char_id={cid}",
        "memo": f"char_id={cid}",
        "achievement": f"char_id={cid}",
        "skillcooldown": f"char_id={cid}",
        "friends": f"char_id={cid}",
        "storage": f"account_id={account}",
        "global_acc_reg_num": f"account_id={account}",
        "global_acc_reg_str": f"account_id={account}",
        "acc_reg_num": f"account_id={account}",
        "acc_reg_str": f"account_id={account}",
    }


def snapshot(cid, account):
    snap = {}
    for name, where in tables(cid, account).items():
        cols, rows = table(f"select * from `{name}` where {where}")
        rows.sort(key=lambda r: [str(v) for v in r])
        snap[name] = {"cols": cols, "rows": rows}
    return snap


def put_back(cid, account, snap):
    for name, where in tables(cid, account).items():
        cols, rows = snap[name]["cols"], snap[name]["rows"]
        if name == "char":
            # Update in place (the row stays; `online` is the server's).
            values = ",".join(f"`{c}`={quote(v)}" for c, v in zip(cols, rows[0]) if c not in ("char_id", "online"))
            sql(f"update `char` set {values} where {where}")
            continue
        sql(f"delete from `{name}` where {where}")
        for row in rows:
            sql(f"insert into `{name}` ({','.join('`' + c + '`' for c in cols)}) values "
                f"({','.join(quote(v) for v in row)})")


def to_png(bmp, png):
    from PIL import Image
    Image.open(bmp).save(png)
    os.remove(bmp)


class Run:
    def __init__(self, client, out, log_path, report):
        self.c, self.out, self.log_path, self.report = client, out, log_path, report

    def state(self, *fields):
        return self.c.state(list(fields) if fields else None)

    def windows(self):
        return self.state("windows")

    def frames(self):
        return self.windows().get("window_frames", {})

    def shot(self, name, note="", crop=None):
        """A screenshot in the window's real pixels, whole or cropped to a
        rect in logical pixels."""
        data = self.c.screenshot(crop=crop, native=True)
        with open(os.path.join(self.out, name), "wb") as f:
            f.write(base64.b64decode(data["png_base64"]))
        w = self.windows()
        self.report["shots"][name] = {"note": note, "crop": crop, "windows": w.get("windows"),
                                      "frames": w.get("window_frames")}

    def say(self, text, pause=0.8):
        self.c.input([{"kind": "say", "text": text}])
        time.sleep(pause)

    def key(self, name, mods=None, pause=0.8):
        action = {"kind": "key", "key": name}
        if mods:
            action["mods"] = mods
        self.c.input([action])
        time.sleep(pause)

    def click(self, x, y, pause=0.8, button=None, clicks=None):
        action = {"kind": "click", "x": x, "y": y}
        if button:
            action["button"] = button
        if clicks:
            action["clicks"] = clicks
        self.c.input([action])
        time.sleep(pause)

    def mouse(self, kind, x, y, pause=0.25):
        self.c.input([{"kind": kind, "x": x, "y": y}])
        time.sleep(pause)

    def mark(self):
        return os.path.getsize(self.log_path)

    def seen(self, since, text):
        with open(self.log_path, encoding="utf-8", errors="replace") as f:
            f.seek(since)
            return any(text in line for line in f.read().splitlines())

    def wait_seen(self, since, text, timeout=6):
        return bool(wait_until(lambda: self.seen(since, text), timeout))

    def warp(self, where, cell):
        self.say(f"@warp {where} {cell[0]} {cell[1]}", 1.5)
        wait_until(lambda: not self.state("scene").get("loading"), 30)
        time.sleep(2.5)

    def hero_cell(self):
        return tuple(self.state("hero")["hero"]["cell"])

    def units(self, kind):
        """Units of a kind whose box centre is on the canvas (clickable)."""
        c = self.report["canvas"]
        inside = lambda b: 20 < (b[0] + b[2]) / 2 < c["width"] - 20 and 20 < (b[1] + b[3]) / 2 < c["height"] - 20
        return [u for u in self.state("units").get("units", [])
                if u.get("kind") == kind and "box" in u and inside(u["box"])]


def npc_near(r, cell, wanted=""):
    best = None
    for u in r.units("npc"):
        if wanted and wanted not in (u.get("name", "") + u.get("server_name", "")):
            continue
        d = abs(u["cell"][0] - cell[0]) + abs(u["cell"][1] - cell[1])
        if best is None or d < best[0]:
            best = (d, u)
    return best[1] if best else None


def click_unit(r, unit, pause=1.5):
    l, t, rr, b = unit["box"]
    r.click((l + rr) / 2, (t + b) / 2, pause)


# --- game steps -------------------------------------------------------------


MARGIN = 12  # logical pixels around a cropped window


def around(*rects):
    """The crop {x, y, w, h} holding every rect [x, y, w, h], plus a margin."""
    rects = [r for r in rects if r]
    x0 = max(0, min(r[0] for r in rects) - MARGIN)
    y0 = max(0, min(r[1] for r in rects) - MARGIN)
    x1 = max(r[0] + r[2] for r in rects) + MARGIN
    y1 = max(r[1] + r[3] for r in rects) + MARGIN
    return {"x": x0, "y": y0, "w": x1 - x0, "h": y1 - y0}


SAMPLE_ITEMS = [(501, 10), (909, 5), (1201, 1), (2301, 1)]  # Red Potion, Jellopy, Knife, Cotton Shirt
HOTBAR_F1 = (4 + 26 + 17, 4 + 17)  # HotkeyBar::slot_centre(0) from the bar's corner (hotkey_bar.cpp)


def items(r, checks):
    """A few items in the bag (@item; put back at the end), and a Red Potion
    dragged from the bag onto F1 of the hotbar."""
    for item, amount in SAMPLE_ITEMS:
        r.say(f"@item {item} {amount}", 0.4)
    time.sleep(1.0)
    r.key("E", ["alt"], 1.0)
    bag = r.state("windows").get("bag", {})
    potion = next((s for s in bag.get("slots", []) if s["item_id"] == 501), None)
    bar = r.frames().get("hotbar")
    checks["items: potion in the bag"] = potion is not None
    if potion and bar:
        target = (bar[0] + HOTBAR_F1[0], bar[1] + HOTBAR_F1[1])
        r.mouse("down", potion["x"], potion["y"])
        r.mouse("move", (potion["x"] + target[0]) / 2, (potion["y"] + target[1]) / 2)
        r.mouse("move", *target)
        r.mouse("up", *target, pause=1.0)
    r.key("E", ["alt"], 0.6)


def hud(r, checks):
    r.warp("prontera", (156, 191))
    r.shot("05_hud.png", "HUD: basic info, minimap, chat, hotbar")
    f = r.frames()
    r.report["hud_panels"] = r.windows().get("window_panels", {})
    # The BasicInfo box with its menu buttons under it (ui_polish_ui.cpp).
    basic = f.get("basic_info")
    checks["hud: basic info drawn"] = basic is not None
    if basic:
        r.shot("06_basic_info.png", "basic info and its menu", around([basic[0], basic[1], basic[2], basic[3] + 52]))
    width = r.report["canvas"]["width"]
    r.shot("07_minimap.png", "minimap (top right)", {"x": width - 290, "y": 0, "w": 290, "h": 200})
    if f.get("chat"):
        r.shot("08_chat.png", "chat box", around(f["chat"]))
    if f.get("hotbar"):
        r.shot("09_hotbar.png", "hotbar F1-F9", around(f["hotbar"]))


def camera(r, checks):
    """Wheel zoom out on the map (no window there), then back."""
    r.warp("prontera", (156, 191))
    canvas = r.report["canvas"]
    cx, cy = canvas["width"] * 0.62, canvas["height"] * 0.45
    for _ in range(6):
        r.c.input([{"kind": "wheel", "x": cx, "y": cy, "dy": -1}])
        time.sleep(0.15)
    time.sleep(1.0)
    r.shot("26_camera_far.png", "wheel down: the camera further away")
    for _ in range(6):
        r.c.input([{"kind": "wheel", "x": cx, "y": cy, "dy": 1}])
        time.sleep(0.15)
    time.sleep(0.8)


def windows_tour(r, checks):
    r.warp("prontera", (156, 191))
    tour = [
        ("E", ["alt"], "10_inventory.png", "inventory (Alt+E)"),
        ("Q", ["alt"], "11_equipment.png", "equipment (Alt+Q)"),
        ("A", ["alt"], "12_status.png", "status (Alt+A)"),
        ("Z", ["alt"], "15_party.png", "party (Alt+Z)"),
        ("H", ["alt"], "16_friends.png", "friends (Alt+H)"),
        ("G", ["alt"], "17_guild.png", "guild (Alt+G)"),
        ("0", ["alt"], "20_world_map.png", "world map (Alt+0)"),
        ("U", ["alt"], "21_quest.png", "quest (Alt+U)"),
        ("K", ["alt"], "22_achievement.png", "achievement (Alt+K)"),
        ("M", ["alt"], "23_macro.png", "macro (Alt+M)"),
        ("L", ["alt"], "24_emotion.png", "emotions (Alt+L)"),
        ("/", ["alt"], "25_help.png", "command help (Alt+/)"),
    ]
    for key, mods, name, note in tour:
        before = set(r.windows().get("windows", []))
        r.key(key, mods, 1.0)
        w = r.windows()
        opened = [k for k in w.get("windows", []) if k not in before]
        r.report["opened"][name] = opened
        checks[f"{note}: a window opened"] = bool(opened)
        frames = w.get("window_frames", {})
        r.shot(name, note, around(*(frames.get(k) for k in opened)) if opened else None)
        r.key(key, mods, 0.6)


def skills(r, checks):
    """Alt+S: the list page, then the tree page (the list/tree button at the
    window's foot, as scrollbar_case.py clicks it)."""
    r.key("S", ["alt"], 1.0)
    frame = r.frames().get("skill")
    checks["skill window open"] = frame is not None
    if not frame:
        return
    r.shot("13_skill_list.png", "skills, list page (Alt+S)", around(frame))
    r.click(frame[0] + 266, frame[1] + 293, 1.0)
    frame2 = r.frames().get("skill", frame)
    r.shot("14_skill_tree.png", "skills, tree page", around(frame2))
    r.click(frame2[0] + 266, frame2[1] + 293, 0.6)
    r.key("S", ["alt"], 0.6)


def settings(r, checks):
    """Alt+O, then its 快捷鍵設定… button (the last button of the panel)."""
    r.key("O", ["alt"], 1.0)
    w = r.windows()
    frame = w["window_frames"].get("game_windows")
    checks["settings open"] = frame is not None
    if not frame:
        return
    r.shot("18_settings.png", "settings (Alt+O)", around(frame))
    hots = [h for p in w.get("window_panels", {}).get("game_windows", []) for h in p["hots"]]
    r.report["settings_hots"] = hots
    # The widest button lowest in the window: 快捷鍵設定… (settings_window.cpp).
    lowest = max(hots, key=lambda h: (h[1], h[2])) if hots else None
    if lowest:
        r.click(lowest[0] + lowest[2] / 2, lowest[1] + lowest[3] / 2, 1.0)
        # The key binding window (shortcut_window.cpp) is one more panel of
        # game_windows: the biggest one now.
        w2 = r.windows()
        shots = w2.get("window_panels", {}).get("game_windows", [])
        big = max(shots, key=lambda p: p["frame"][2] * p["frame"][3]) if shots else None
        checks["key binding window opened"] = bool(big) and big["frame"][2] > frame[2] + 100
        if big:
            r.report["key_binding_hots"] = big["hots"]
            r.shot("19_key_bindings.png", "key bindings", around(big["frame"]))
            # 取消 (the bottom-right button) drops any change, then the
            # close box (action Panel::close, -1) closes the window.
            cancel = max(big["hots"], key=lambda h: (h[1], h[0]))
            r.click(cancel[0] + cancel[2] / 2, cancel[1] + cancel[3] / 2, 0.6)
            box = next((h for h in big["hots"] if h[4] == -1), None)
            if box:
                r.click(box[0] + box[2] / 2, box[1] + box[3] / 2, 0.8)
            shots = r.windows().get("window_panels", {}).get("game_windows", [])
            checks["key binding window closed"] = not shots or max(p["frame"][2] * p["frame"][3] for p in shots) < big["frame"][2] * big["frame"][3]
    if "game_windows" in r.windows().get("windows", []):
        r.key("O", ["alt"], 0.6)


def kafra(r, checks):
    """Kafra Employee (rathena npc/kafras/kafras.txt:289, prontera 146,89,
    F_Kafra 5,0,0,40,800): welcome page -> next -> menu -> Cancel (the 6th
    entry, functions_kafras.txt:142) -> F_KafEnd close3 -> close button."""
    r.warp("prontera", (146, 86))
    npc = wait_until(lambda: npc_near(r, (146, 89)), 8)
    checks["kafra in sight"] = npc is not None and npc["cell"] == [146, 89]
    if not npc:
        return
    mark = r.mark()
    click_unit(r, npc)
    checks["kafra: first page"] = r.wait_seen(mark, "npc next", 8)
    time.sleep(1.0)
    r.shot("30_npc_dialog.png", "NPC dialog, a page with the next button")
    mark = r.mark()
    r.key("Return", None, 0.3)  # next
    checks["kafra: menu"] = r.wait_seen(mark, "npc menu", 6)
    time.sleep(1.0)
    r.shot("31_npc_menu.png", "NPC menu")
    mark = r.mark()
    for _ in range(5):
        r.key("Down", None, 0.15)
    r.key("Return", None, 0.3)  # Cancel
    checks["kafra: script closed (0x00b6)"] = r.wait_seen(mark, "<- 0x00b6", 6)
    time.sleep(1.0)
    r.shot("32_npc_close.png", "NPC dialog, the last page with the close button")
    mark = r.mark()
    r.key("Return", None, 0.5)  # the close button
    checks["kafra: close button sent (0x0146)"] = r.wait_seen(mark, "-> 0x0146", 6)
    time.sleep(0.5)
    checks["kafra: dialog gone"] = not r.state("windows").get("npc_dialog")


def shop(r, checks):
    """Amatsu Trader#nin (rathena npc/re/merchants/shops.txt:146, prontera
    178,244): buy or sell, the buy list, Cancel; again for the sell list."""
    for cell in ((178, 241), (177, 241), (179, 241), (178, 240)):
        r.warp("prontera", cell)
        if r.hero_cell() == cell:
            break
    trader = wait_until(lambda: npc_near(r, (178, 244)), 8)
    checks["shop npc in sight"] = trader is not None and trader["cell"] == [178, 244]
    if not trader:
        return
    for mode in ("buy", "sell"):
        click_unit(r, trader)
        frame = wait_until(lambda: r.frames().get("shop"), 5)
        checks[f"shop {mode}: buy or sell"] = frame is not None
        if not frame:
            return
        if mode == "buy":
            r.shot("33_shop_choose.png", "shop: buy or sell", around(frame))
        # ShopWindow::button_centre (shop_window.cpp): buy x+82, sell x+180.
        r.click(frame[0] + (82 if mode == "buy" else 180), frame[1] + 64, 1.5)
        frame = r.frames().get("shop")
        f = r.frames()
        name = "34_shop_buy.png" if mode == "buy" else "35_shop_sell.png"
        r.shot(name, f"shop: {mode} list", around(frame, f.get("inventory")))
        mark = r.mark()
        r.click(frame[0] + 307, frame[1] + frame[3] - 20, 1.0)  # 取消
        checks[f"shop {mode}: cancel closes it"] = "shop" not in r.frames()
        checks[f"shop {mode}: cancel sends CZ_NPC_TRADE_QUIT (0x09d4)"] = r.wait_seen(mark, "-> 0x09d4", 4)
        time.sleep(1.0)


def storage(r, checks):
    r.warp("prontera", (156, 191))
    r.key("E", ["alt"], 0.8)  # the bag beside it: double-click or drag between the two
    r.say("@storage", 2.0)
    f = r.frames()
    checks["storage open"] = "storage" in f
    if "storage" in f:
        r.shot("36_storage.png", "storage (@storage) beside the bag", around(f["storage"], f.get("inventory")))
        mark = r.mark()
        r.key("Escape", None, 1.0)  # closes the storage (12-tools-usage.md §4 Esc)
        checks["storage closed (0x0193)"] = r.wait_seen(mark, "-> 0x0193", 4)
    if "inventory" in r.frames():
        r.key("E", ["alt"], 0.6)


def emote(r, checks):
    """/! in the chat line: the emotion over the hero's head (3 s). The camera
    follows the hero, who stands a little above the canvas centre."""
    r.warp("prontera", (156, 191))
    c = r.report["canvas"]
    crop = {"x": c["width"] / 2 - 160, "y": c["height"] / 2 - 300, "w": 320, "h": 380}
    mark = r.mark()
    r.say("/!", 0.7)
    checks["emote: ZC_EMOTION (0x00c0) back"] = r.wait_seen(mark, "<- 0x00c0", 3)
    r.shot("37_emote.png", "/! over the head", crop)


def escape(r, checks):
    """Esc with no window open: the 選項 menu (misc_windows.cpp EscapeMenu);
    its 取消 button (the last one) closes it again."""
    r.warp("prontera", (156, 191))
    before = r.windows()
    r.key("Escape", None, 1.0)
    w = r.windows()
    opened = [k for k in w.get("windows", []) if k not in before.get("windows", [])]
    checks["escape menu opened"] = bool(opened)
    if not opened:
        return
    r.report["opened"]["38_escape_menu.png"] = opened
    r.shot("38_escape_menu.png", "Esc: the options menu", around(*(w["window_frames"].get(k) for k in opened)))
    hots = [h for k in opened for p in w.get("window_panels", {}).get(k, []) for h in p["hots"] if h[4] != -1]
    if hots:
        last = max(hots, key=lambda h: h[1])  # 取消
        r.click(last[0] + last[2] / 2, last[1] + last[3] / 2, 0.8)
    checks["escape menu closed"] = not [k for k in r.windows().get("windows", []) if k in opened]


def field(r, checks):
    """prt_fild08: click a monster (attack, the yellow mark over it), then
    walk away; a dropped item if one is there."""
    mobs = []
    for _ in range(5):  # a random cell each time (@warp without a cell)
        r.say("@warp prt_fild08", 2.0)
        wait_until(lambda: not r.state("scene").get("loading"), 30)
        time.sleep(3.0)
        hero = r.hero_cell()
        mobs = sorted(r.units("monster"), key=lambda u: abs(u["cell"][0] - hero[0]) + abs(u["cell"][1] - hero[1]))
        if mobs:
            break
    checks["field: a monster in sight"] = bool(mobs)
    if not mobs:
        return
    r.shot("27_field.png", "a field with monsters")
    click_unit(r, mobs[0], 0.6)
    r.shot("28_attack.png", "attacking: the yellow mark over the target")
    time.sleep(4.0)
    # Walk a few cells away (stops attacking).
    canvas = r.report["canvas"]
    r.click(canvas["width"] / 2 + 60, canvas["height"] / 2 + 60, 1.0)


# Apple: not among SAMPLE_ITEMS, so the slot holds just this one and the drop
# needs no amount prompt; a usable item, so it is on the bag's first tab
# (equipment such as a Knife is on another tab, with no slot to drag).
GROUND_ITEM = 512
# An open bit of the south road, away from the NPCs round 156,191 whose names
# would sit over the item (rathena drops it on a free cell next to the hero).
GROUND_ITEM_CELL = (156, 120)


def ground_item(r, checks):
    """An item on the ground every time (29_ground_item): an Apple from @item
    dragged out of the bag onto the map, which drops it next to the hero
    (client_events.cpp: released away from every window -> online->drop,
    CZ_ITEM_THROW; one in the slot, so no amount prompt). Then a click on it
    picks it up again (CZ_ITEM_PICKUP). The @item is put back with the rest
    of the inventory at the end."""
    r.warp("prontera", GROUND_ITEM_CELL)
    r.say(f"@item {GROUND_ITEM} 1", 1.2)
    r.key("E", ["alt"], 1.0)
    bag = r.state("windows").get("bag", {})
    slot = next((s for s in bag.get("slots", []) if s["item_id"] == GROUND_ITEM and s["amount"] == 1), None)
    checks["ground item: one apple in the bag"] = slot is not None
    bag_frame = r.frames().get("inventory")
    if not slot:
        r.key("E", ["alt"], 0.6)
        return
    canvas = r.report["canvas"]
    # A free bit of map right of the hero (the camera follows him to the
    # canvas centre); the bag sits at the left (inventory window frame).
    target = (canvas["width"] / 2 + 90, canvas["height"] / 2 + 40)
    if bag_frame and bag_frame[0] <= target[0] <= bag_frame[0] + bag_frame[2] and             bag_frame[1] <= target[1] <= bag_frame[1] + bag_frame[3]:
        target = (bag_frame[0] + bag_frame[2] + 80, target[1])
    mark = r.mark()
    r.mouse("down", slot["x"], slot["y"])
    r.mouse("move", (slot["x"] + target[0]) / 2, (slot["y"] + target[1]) / 2)
    r.mouse("move", *target)
    r.mouse("up", *target, pause=1.5)
    r.key("E", ["alt"], 0.8)  # close the bag so it does not cover the picture
    r.mouse("move", canvas["width"] - 40, canvas["height"] / 2, pause=0.5)  # no cursor or cell box on it
    wait_until(lambda: r.units("item"), 5)
    hero = r.hero_cell()
    on_ground = sorted(r.units("item"), key=lambda u: abs(u["cell"][0] - hero[0]) + abs(u["cell"][1] - hero[1]))
    checks["ground item: dropped next to the hero"] = bool(on_ground)
    r.report["ground_item"] = {"hero": hero, "items": on_ground[:3], "log_mark": mark}
    if not on_ground:
        return
    l, t, rr, b = on_ground[0]["box"]
    r.shot("29_ground_item.png", "a dropped Apple on the ground next to the hero",
           around([l - 140, t - 180, rr - l + 280, b - t + 260]))  # room for the hero over it
    click_unit(r, on_ground[0], 2.5)
    checks["ground item: picked up again"] = not [u for u in r.units("item") if u.get("id") == on_ground[0].get("id")]


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", default="dist/ro_client.exe")
    parser.add_argument("--studio", default="dist/ro_studio.exe")
    parser.add_argument("--cwd", default=REPO_ROOT)
    parser.add_argument("--out", default="assets/manual")
    parser.add_argument("--user", default="skilltest1")
    parser.add_argument("--password", default="tester")
    parser.add_argument("--char-name", default="SkillTest1")
    parser.add_argument("--char-id", type=int, default=150008)
    parser.add_argument("--appearance", default="build/appearance_db.json")
    parser.add_argument("--phases", default="offline,login,game,studio")
    parser.add_argument("--steps", default="items,hud,camera,windows,skills,settings,kafra,shop,storage,emote,escape,ground_item,field")
    args = parser.parse_args()
    cwd = os.path.abspath(args.cwd)
    resolve = lambda p: p if os.path.isabs(p) else os.path.join(cwd, p)
    out = resolve(args.out)
    os.makedirs(out, exist_ok=True)
    client_exe, studio_exe, appearance = resolve(args.client), resolve(args.studio), resolve(args.appearance)
    phases = args.phases.split(",")
    report = {"checks": {}, "errors": [], "shots": {}, "opened": {}}
    checks = report["checks"]

    if "offline" in phases:
        bmp = os.path.join(out, "01_offline_map.bmp")
        subprocess.run([client_exe, "--map", "prontera", "--appearance", appearance, "--mute", "--no-bgm", "--no-prefs",
                        "--cell", "156,191", "--screenshot", bmp, "--screenshot-frame", "240"], cwd=cwd,
                       timeout=180)
        checks["offline map shot"] = os.path.exists(bmp)
        if os.path.exists(bmp):
            to_png(bmp, os.path.join(out, "01_offline_map.png"))

    cid = args.char_id
    account = sql(f"select account_id from `char` where char_id={cid}")
    if ("login" in phases or "game" in phases) and sql(f"select online from `char` where char_id={cid}") != "0":
        raise SystemExit("the character must be offline")

    if "login" in phases:
        shots = {n: os.path.join(out, n + ".bmp") for n in ("02_login", "03_servers", "04_char_select")}
        script = ";".join([
            "until:login", "wait:90", "click:user", f"type:{args.user}", "click:password", f"type:{args.password}",
            "hover:login", "wait:10", f"shot:{shots['02_login']}", "wait:5", "click:login",
            "until:servers", "wait:60", f"shot:{shots['03_servers']}", "wait:5", "key:return",
            "until:chars", f"pick:{args.char_name}", "wait:150", f"shot:{shots['04_char_select']}", "wait:5", "quit"])
        # No --user / --password: the empty form, filled by the script.
        subprocess.run([client_exe, "--online", "--no-prefs", "--mute", "--no-bgm", "--server-list-test",
                        "--appearance", appearance, "--login-script", script], cwd=cwd, timeout=240,
                       stdout=open(os.path.join(out, "login.log"), "w", encoding="utf-8"), stderr=subprocess.STDOUT)
        for name, bmp in shots.items():
            checks[f"{name} shot"] = os.path.exists(bmp)
            if os.path.exists(bmp):
                to_png(bmp, os.path.join(out, name + ".png"))
        wait_until(lambda: sql(f"select online from `char` where char_id={cid}") == "0", 30)

    if "game" in phases:
        snap = snapshot(cid, account)
        with open(os.path.join(out, "snapshot.json"), "w", encoding="utf-8") as f:
            json.dump(snap, f, indent=1, ensure_ascii=False)
        control = os.path.join(out, "control.json")
        if os.path.exists(control):
            os.remove(control)
        log_path = os.path.join(out, "client.log")
        command = [client_exe, "--online", "--user", args.user, "--password", args.password, "--char", args.char_name,
                   "--no-prefs", "--no-bgm", "--mute", "--trace", "--appearance", appearance,
                   "--control", control, "--control-mode", "input"]
        proc = subprocess.Popen(command, cwd=cwd, stdout=open(log_path, "w", encoding="utf-8"),
                                stderr=subprocess.STDOUT)
        try:
            client = ControlClient(control, connect_timeout=90)
            if not wait_until(lambda: (lambda s: s.get("scene") == "online" and not s.get("loading"))(
                    client.state(["scene"])), 90):
                raise RuntimeError("not in game")
            time.sleep(3)
            r = Run(client, out, log_path, report)
            report["canvas"] = r.state("canvas")["canvas"]
            report["char_name"] = args.char_name
            steps = {"items": items, "hud": hud, "camera": camera, "windows": windows_tour, "skills": skills, "settings": settings,
                     "kafra": kafra, "shop": shop, "storage": storage, "emote": emote, "escape": escape, "ground_item": ground_item,
                     "field": field}
            for name in args.steps.split(","):
                try:
                    steps[name](r, checks)
                except Exception as error:  # keep going: the later steps do not depend on it
                    report["errors"].append(f"{name}: {error!r}")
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

    if "studio" in phases:
        runs = [
            ("40_studio_browser.png", ["--tab", "0", "--preview", "data/sprite/몬스터/poring.spr"]),
            ("41_studio_doll.png", ["--tab", "1", "--doll", "4008,5,0,0,0,0,0,0,0,0", "--equip", "2254,1163"]),
            ("42_studio_items.png", ["--tab", "2", "--item-filter", "天使"]),
        ]
        for name, extra in runs:
            path = os.path.join(out, name)
            subprocess.run([studio_exe, *extra, "--screenshot", path], cwd=cwd, timeout=180)
            checks[f"{name}"] = os.path.exists(path)

    report["passed"] = bool(checks) and all(checks.values()) and not report["errors"] and \
        report.get("restored_equal", True)
    with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, indent=1, ensure_ascii=False)
    print(json.dumps({k: report.get(k) for k in ("checks", "errors", "restored_equal", "passed")},
                     ensure_ascii=False, indent=1))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
