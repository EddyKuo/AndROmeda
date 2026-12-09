#!/usr/bin/env python3
"""UI live checks (ui-live-checks, 2026-12-08): the items the review fix list
(docs/development/issues/ro-client-fix-list-2026-12-06.md) had left untested,
one account, the local rathena, a screenshot per step.

  emote       /! over the head (ZC_EMOTION 0x00c0), then a second emote
              within a second: rathena clif_parse_Emotion refuses it
              (emotionlasttime + 1 >= now -> ZC_ACK_TOUSESKILL 0x0110,
              "basic skill level" message)
  drop        the amount box for dropping a stack; while it is open the
              stack is deleted and another item takes the same index
              (@delitem / @item): OK must send nothing (review cr-1205 P1)
  storage     the same while putting into storage (@storage), then a normal
              put of 1 and take back; closed with its close box (0x0193)
  cart        the same for the cart (@cart 1 ... @cart 0)
  mail        RODEX: check a receiver, change the name, send -> refused
              (msg 2611, no 0x09ec; review client#38); the attachment amount
              box closes when its stack is replaced (refactor-review P1);
              attach 2 and take them back; cancel, close the box
  party       @party, the member's small window (party menu "add small
              window"), its HP bar after @heal -3000, leave from the menu
              (one question, then 0x0100; review U6)
  equip       right-click compare (with and without a worn item), the
              equipment switch: add, switch, remove (0x0a97 / 0x0a9c / 0x0a99)
  make        a cooking list (Outdoor Cooking Kit, 0x025a) cancelled
              (0x025b); Mini Furnace (as Blacksmith with @allskill) ->
              0x018d -> Iron -> the forge step window; cancelled (0x018e
              with 0xffffffff); @kick self -> reconnect -> the step opens
              again (review U5); cancelled
  capture     prt_fild08, @monster Poring, Unripe Apple: the slot machine
              (review U4), click, result (0x019f / 0x01a0)
  wheel       /quest under /graphics: the wheel over GraphicsOption does not
              zoom the map (review A6)
  warp        an emote just before @warp is gone after it (review A5)

  python tools/mcp/scenarios/ui_live_checks_case.py --client build/ro_client/Release/ro_client.exe \\
      --cwd . --out <tmp>/ui_live_checks

The character must be offline. Afterwards (offline) its row, skills,
inventory, storage, cart, party, mail and pets are put back as they were.
A Poring left on prt_fild08 after a failed capture is not removed.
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

CHAR_COLUMNS = ["class", "base_level", "job_level", "base_exp", "job_exp", "zeny", "skill_point", "status_point",
                "option", "body", "party_id", "last_map", "last_x", "last_y", "uniqueitem_counter", "body_direction"]


class Run:
    def __init__(self, client, out, log_path):
        self.c, self.out, self.log_path = client, out, log_path

    def state(self, *fields):
        return self.c.state(list(fields) if fields else None)

    def shot(self, name):
        data = self.c.screenshot()
        with open(os.path.join(self.out, name), "wb") as f:
            f.write(base64.b64decode(data["png_base64"]))

    def say(self, text, pause=1.0):
        self.c.input([{"kind": "say", "text": text}])
        time.sleep(pause)

    def key(self, name, mods=None, pause=0.6):
        action = {"kind": "key", "key": name}
        if mods:
            action["mods"] = mods
        self.c.input([action])
        time.sleep(pause)

    def click(self, x, y, button=None, clicks=None, pause=0.8):
        action = {"kind": "click", "x": x, "y": y}
        if button:
            action["button"] = button
        if clicks:
            action["clicks"] = clicks
        self.c.input([action])
        time.sleep(pause)

    def text(self, text):
        self.c.input([{"kind": "text", "text": text}])
        time.sleep(0.3)

    def drag(self, x0, y0, x1, y1):
        for action in ({"kind": "down", "x": x0, "y": y0}, {"kind": "move", "x": (x0 + x1) / 2, "y": (y0 + y1) / 2},
                       {"kind": "move", "x": x1, "y": y1}, {"kind": "up", "x": x1, "y": y1}):
            self.c.input([action])
            time.sleep(0.2)
        time.sleep(0.8)

    def mark(self):
        return os.path.getsize(self.log_path)

    def lines(self, since):
        with open(self.log_path, encoding="utf-8", errors="replace") as f:
            f.seek(since)
            return f.read().splitlines()

    def seen(self, since, text):
        return any(text in line for line in self.lines(since))

    def windows(self):
        return self.state("windows")

    def slot(self, where, item_id):
        for s in self.windows()[where]["slots"]:
            if s["item_id"] == item_id:
                return s
        return None

    def hot(self, key, action, arg=None, frame_x=None):
        """Centre of a ui::Panel button (state window_panels)."""
        for panel in self.windows()["window_panels"].get(key, []):
            if frame_x is not None and abs(panel["frame"][0] - frame_x) > 1:
                continue
            for h in panel["hots"]:
                if h[4] == action and (arg is None or h[5] == arg):
                    return h[0] + h[2] / 2, h[1] + h[3] / 2
        return None

    def bag_tab(self, tab):
        x, y = self.windows()["window_frames"]["inventory"][:2]
        self.click(x + 30 + 65 * tab, y + 34, pause=0.6)

    def amount_ok(self, amount=None):
        box = self.windows()["amount"]
        if amount is not None:
            for _ in range(6):
                self.key("BackSpace", pause=0.05)
            self.text(str(amount))
        self.click(*box["ok"], pause=1.5)


def emote(r, checks):
    since = r.mark()
    r.say("/!", 0.4)
    r.shot("01_emote.png")
    checks["emote shown (0x00c0)"] = bool(wait_until(lambda: r.seen(since, "<- 0x00c0"), 5))
    time.sleep(2.5)
    since = r.mark()
    r.say("/!", 0.3)
    r.say("/?", 1.5)
    checks["second emote within 1 s refused (0x0110)"] = r.seen(since, "<- 0x0110")


def reuse_index(r, checks, name, item_from, item_to, target, purpose):
    """Opens the amount box by dragging item_from to target, replaces the
    stack (same index) and presses OK: nothing may be sent."""
    s = r.slot("bag", item_from)
    r.drag(s["x"], s["y"], *target)
    box = r.windows()["amount"]
    checks[f"{name}: amount box (purpose {purpose})"] = box["visible"] and box.get("purpose") == purpose
    r.shot(f"{name}_1_box.png")
    r.say(f"@delitem {item_from} 5")
    r.say(f"@item {item_to} 5", 1.5)
    replaced = r.slot("bag", item_to)
    checks[f"{name}: index reused"] = bool(replaced) and replaced["index"] == s["index"]
    since = r.mark()
    r.amount_ok()
    sent = [line for line in r.lines(since) if "-> 0x" in line and "0x0360" not in line]
    checks[f"{name}: OK after the swap sends nothing"] = not sent
    r.shot(f"{name}_2_refused.png")


def storage_and_cart(r, checks):
    r.say("@item 501 5")
    r.key("e", ["alt"], 1)
    r.bag_tab(0)
    reuse_index(r, checks, "drop", 501, 502, (640, 520), 0)
    r.say("@storage", 1.5)
    f = r.windows()["window_frames"]["storage"]
    centre = (f[0] + f[2] / 2, f[1] + f[3] / 2)
    reuse_index(r, checks, "storage", 502, 503, centre, 3)
    since = r.mark()
    s = r.slot("bag", 503)
    r.drag(s["x"], s["y"], *centre)
    r.amount_ok(1)
    stored = r.slot("storage", 503)
    checks["storage: 1 put in (0x0364)"] = r.seen(since, "-> 0x0364") and bool(stored) and stored["amount"] == 1
    r.drag(stored["x"], stored["y"], 100, 300)
    if r.windows()["amount"]["visible"]:
        r.amount_ok(1)
    time.sleep(1)
    checks["storage: taken back (0x0365)"] = r.seen(since, "-> 0x0365") and r.slot("bag", 503)["amount"] == 5
    r.shot("storage_3_back.png")
    since = r.mark()
    r.click(f[0] + f[2] - 11, f[1] + 9, pause=1)
    checks["storage closed (0x0193)"] = r.seen(since, "-> 0x0193")

    r.say("@cart 1", 1.5)
    r.key("w", ["alt"], 1)
    f = r.windows()["window_frames"]["cart"]
    centre = (f[0] + f[2] / 2, f[1] + f[3] / 2)
    reuse_index(r, checks, "cart", 503, 504, centre, 7)
    since = r.mark()
    s = r.slot("bag", 504)
    r.drag(s["x"], s["y"], *centre)
    r.amount_ok(2)
    time.sleep(1)
    in_cart = r.slot("cart", 504)
    checks["cart: 2 put in (0x0126)"] = r.seen(since, "-> 0x0126") and bool(in_cart) and in_cart["amount"] == 2
    r.drag(in_cart["x"], in_cart["y"], 100, 300)
    if r.windows()["amount"]["visible"]:
        r.amount_ok(2)
    wait_until(lambda: r.slot("bag", 504) and r.slot("bag", 504)["amount"] == 5, 5)
    checks["cart: taken back (0x0127)"] = r.seen(since, "-> 0x0127") and r.slot("bag", 504)["amount"] == 5
    r.shot("cart_3_back.png")
    r.say("@cart 0", 1.5)


def mail(r, checks):
    since = r.mark()
    r.say("/mail", 1.5)
    checks["mail box opened (0x0ac0)"] = r.seen(since, "-> 0x0ac0")
    box_x = r.windows()["window_panels"]["mail_refine"][0]["frame"][0]
    r.click(*r.hot("mail_refine", 2, frame_x=box_x), pause=1.2)  # write
    write_x = [p["frame"][0] for p in r.windows()["window_panels"]["mail_refine"] if p["frame"][0] != box_x][0]
    since = r.mark()
    r.click(*r.hot("mail_refine", 1, 0, write_x), pause=0.3)
    r.text("SkillTest2")
    r.click(*r.hot("mail_refine", 2, 0, write_x), pause=1.5)  # check
    checks["receiver checked (0x0a51)"] = r.seen(since, "<- 0x0a51")
    r.shot("mail_1_checked.png")
    r.click(*r.hot("mail_refine", 1, 0, write_x), pause=0.3)
    r.key("BackSpace", pause=0.1)
    r.text("3")
    r.click(*r.hot("mail_refine", 1, 1, write_x), pause=0.3)
    r.text("t")
    since = r.mark()
    r.click(*r.hot("mail_refine", 3, 0, write_x), pause=1.5)  # send
    checks["changed receiver: send refused, no 0x09ec"] = not r.seen(since, "-> 0x09ec")
    r.shot("mail_2_send_refused.png")
    s = r.slot("bag", 504)
    r.click(s["x"], s["y"], clicks=2, pause=1.2)
    checks["attachment amount box"] = r.hot("mail_refine", 6, 0, write_x) is not None
    r.shot("mail_3_amount.png")
    r.say("@delitem 504 5")
    r.say("@item 505 5", 1.5)
    checks["attachment amount box closed when its stack was replaced"] = r.hot("mail_refine", 6, 0, write_x) is None
    r.shot("mail_4_replaced.png")
    s = r.slot("bag", 505)
    since = r.mark()
    r.click(s["x"], s["y"], clicks=2, pause=1.0)
    r.click(*r.hot("mail_refine", 1, 4, write_x), pause=0.3)
    for _ in range(4):
        r.key("BackSpace", pause=0.05)
    r.text("2")
    r.click(*r.hot("mail_refine", 6, 0, write_x), pause=1.5)
    checks["2 attached (0x0a04)"] = r.seen(since, "-> 0x0a04") and r.hot("mail_refine", 5, 0, write_x) is not None
    r.shot("mail_5_attached.png")
    since = r.mark()
    r.click(*r.hot("mail_refine", 5, 0, write_x), pause=1.5)
    checks["attachment taken back (0x0a06)"] = r.seen(since, "-> 0x0a06")
    since = r.mark()
    r.click(*r.hot("mail_refine", 4, 0, write_x), pause=1.0)  # cancel writing
    r.click(*r.hot("mail_refine", -1, frame_x=box_x), pause=1.0)  # close the box
    checks["write cancelled (0x0a03), box closed (0x09e9)"] = r.seen(since, "-> 0x0a03") and r.seen(since, "-> 0x09e9")


def party(r, checks, party_name):
    r.say(f"@party {party_name}", 2)
    r.key("z", ["alt"], 1.2)
    f = r.windows()["window_frames"]["party"]
    row = (f[0] + 52, f[1] + 40)
    r.click(*row, button="right", pause=1)
    r.click(*r.hot("social", 1, 18), pause=1.2)  # e_detach: the small window
    mini = [p for p in r.windows()["window_panels"].get("social", []) if p["frame"][2] == 190]
    checks["party small window"] = bool(mini)
    r.key("e", ["alt"], 0.8)  # the bag off, so nothing covers it
    r.shot("party_1_mini.png")
    r.say("@heal -3000", 2)
    r.shot("party_2_mini_hp.png")
    r.say("@heal", 1.5)
    if mini:
        r.click(*r.hot("social", -1, frame_x=mini[0]["frame"][0]), pause=0.8)
    r.click(*row, button="right", pause=1)
    r.click(*r.hot("social", 1, 15), pause=1.2)  # e_leave
    r.shot("party_3_question.png")
    since = r.mark()
    r.click(*r.hot("social", 2), pause=2)  # yes
    checks["leave: one question, then 0x0100"] = (r.seen(since, "-> 0x0100") and
                                                 not r.windows()["window_panels"].get("partials"))
    r.shot("party_4_left.png")
    r.key("z", ["alt"], 0.6)


def equip(r, checks):
    for item in (1201, 1202, 2301, 2302):
        r.say(f"@item {item} 1", 0.8)
    r.key("e", ["alt"], 0.8)
    r.bag_tab(1)
    s = r.slot("bag", 1202)
    r.click(s["x"], s["y"], button="right", pause=1.2)
    checks["compare window (nothing worn)"] = "equip_misc" in r.windows()["windows"]
    r.shot("equip_1_compare_empty.png")
    r.click(s["x"], s["y"], button="right", pause=0.8)  # the same item closes it
    s = r.slot("bag", 2301)
    since = r.mark()
    r.click(s["x"], s["y"], clicks=2, pause=1.5)
    checks["shirt worn"] = r.seen(since, "result 0")
    s = r.slot("bag", 2302)
    r.click(s["x"], s["y"], button="right", pause=1.2)
    r.shot("equip_2_compare_worn.png")
    r.click(s["x"], s["y"], button="right", pause=0.8)
    r.key("q", ["alt"], 1)
    r.click(*r.hot("equip_misc", 2), pause=1.2)  # EquipBar open_switch
    panels = r.windows()["window_panels"]["equip_misc"]
    switch = [p for p in panels if p["frame"][3] > 300][0]
    sx, sy, sw, sh = switch["frame"]
    since = r.mark()
    s = r.slot("bag", 2302)
    r.drag(s["x"], s["y"], sx + sw * 0.6, sy + 120)
    checks["added to the switch list (0x0a97)"] = r.seen(since, "-> 0x0a97")
    since = r.mark()
    r.click(*r.hot("equip_misc", 2, frame_x=sx), pause=2)
    checks["switched (0x0a9c)"] = r.seen(since, "-> 0x0a9c") and r.seen(since, "<- 0x0a9d")
    r.shot("equip_3_switched.png")
    time.sleep(10)  # the switch delay
    since = r.mark()
    row = r.hot("equip_misc", 1, frame_x=sx)
    r.click(*row, clicks=2, pause=1.5)
    checks["removed from the switch list (0x0a99)"] = r.seen(since, "-> 0x0a99")
    r.click(*r.hot("equip_misc", -1, frame_x=sx), pause=0.5)
    r.key("q", ["alt"], 0.6)


def make(r, checks):
    for item in ("7472 1", "940 5", "7031 1", "7457 1", "12125 1"):
        r.say("@item " + item, 0.7)
    r.bag_tab(0)
    s = r.slot("bag", 12125)
    since = r.mark()
    r.click(s["x"], s["y"], clicks=2, pause=2)
    checks["cooking list (0x025a)"] = r.seen(since, "<- 0x025a") and r.hot("equip_misc", 1, 12041) is not None
    r.shot("make_1_cooking.png")
    since = r.mark()
    r.click(*r.hot("equip_misc", 3), pause=1.5)
    checks["cooking list cancelled (0x025b)"] = r.seen(since, "-> 0x025b")
    for cmd in ("@jobchange 10", "@allskill", "@item 612 2", "@item 1002 1"):
        r.say(cmd, 1.2)

    def forge(tag):
        s = r.slot("bag", 612)
        since = r.mark()
        r.click(s["x"], s["y"], clicks=2, pause=2)
        checks[f"{tag}: produce list (0x018d)"] = r.seen(since, "<- 0x018d")
        r.click(*r.hot("equip_misc", 1, 998), pause=0.5)
        r.click(*r.hot("equip_misc", 2), pause=1.5)
        step = r.hot("partials", 2)
        checks[f"{tag}: forge step window"] = step is not None
        r.shot(f"make_{tag}_forge_step.png")
        since = r.mark()
        if step:
            r.click(*step, pause=1.5)
        checks[f"{tag}: step cancelled (0x018e)"] = r.seen(since, "-> 0x018e")

    forge("2_before")
    since = r.mark()
    r.say(f"@kick {r.name}", 3)
    checks["reconnected after @kick"] = bool(wait_until(lambda: r.seen(since, "reconnect: logged in again"), 40))
    wait_until(lambda: not r.state("scene").get("loading"), 30)
    time.sleep(3)
    if not r.windows()["bag"]["visible"]:
        r.key("e", ["alt"], 0.8)
    r.bag_tab(0)
    forge("3_after_reconnect")


def capture(r, checks):
    r.say("@warp prt_fild08 170 375", 1)
    wait_until(lambda: (lambda s: s.get("map") == "prt_fild08" and not s.get("loading"))(r.state("scene")), 30)
    time.sleep(3)
    r.say("@monster 1002 1", 2)
    r.say("@item 619 1")
    if not r.windows()["bag"]["visible"]:
        r.key("e", ["alt"], 0.8)
    r.bag_tab(0)
    s = r.slot("bag", 619)
    since = r.mark()
    r.click(s["x"], s["y"], clicks=2, pause=1.5)
    checks["capture started (0x019e)"] = r.seen(since, "<- 0x019e")
    mob = [u for u in r.state("units")["units"] if u["kind"] == "monster"]
    if mob:
        b = mob[0]["box"]
        r.click(min(max((b[0] + b[2]) / 2, 5), 1275), min(max((b[1] + b[3]) / 2, 5), 795), pause=1.2)
    r.shot("capture_1_slot_machine.png")
    since = r.mark()
    canvas = r.state("canvas")["canvas"]
    r.click(canvas["width"] / 2, canvas["height"] / 2 + 50, pause=0.6)  # SlotMachine.js: the machine
    r.shot("capture_2_spinning.png")
    checks["slot machine tried (0x019f), result (0x01a0)"] = bool(
        wait_until(lambda: r.seen(since, "-> 0x019f") and r.seen(since, "<- 0x01a0"), 5))
    time.sleep(1)
    r.shot("capture_3_result.png")


def wheel_and_warp(r, checks):
    from PIL import Image, ImageChops
    r.say("@warp prontera 156 187", 1)
    wait_until(lambda: (lambda s: s.get("map") == "prontera" and not s.get("loading"))(r.state("scene")), 30)
    time.sleep(3)
    if r.windows()["bag"]["visible"]:
        r.key("e", ["alt"], 0.6)
    r.say("/quest", 0.8)
    r.say("/graphics", 1)
    f = r.windows()["window_frames"]["graphics"]
    r.shot("wheel_1_before.png")
    for _ in range(3):
        r.c.input([{"kind": "wheel", "x": f[0] + 100, "y": f[1] + 130, "dy": -3}])
        time.sleep(0.3)
    time.sleep(1)
    r.shot("wheel_2_after.png")
    crop = (900, 420, 1270, 630)
    a = Image.open(os.path.join(r.out, "wheel_1_before.png")).convert("RGB").crop(crop)
    b = Image.open(os.path.join(r.out, "wheel_2_after.png")).convert("RGB").crop(crop)
    checks["wheel over GraphicsOption does not zoom the map"] = ImageChops.difference(a, b).getbbox() is None
    r.say("/graphics", 0.5)
    r.say("/quest", 0.8)
    time.sleep(2)
    r.say("/!", 0.3)
    r.say("@warp prontera 156 191", 1.5)
    wait_until(lambda: not r.state("scene").get("loading"), 20)
    r.shot("warp_1_no_emote.png")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--user", default="skilltest1")
    parser.add_argument("--password", default="tester")
    parser.add_argument("--char-id", type=int, default=150008)
    parser.add_argument("--appearance", default="build/appearance_db.json")
    parser.add_argument("--party-name", default="UiLiveCheck")
    args = parser.parse_args()
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    cid = args.char_id
    account = int(sql(f"select account_id from `char` where char_id={cid}"))
    name = sql(f"select name from `char` where char_id={cid}")
    saved = sql(f"select {','.join('`' + c + '`' for c in CHAR_COLUMNS)} from `char` where char_id={cid}").split("\t")
    skills = sql(f"select id,lv,flag from skill where char_id={cid}")
    counts = {t: sql(q) for t, q in {
        "inventory": f"select count(*) from inventory where char_id={cid}",
        "cart": f"select count(*) from cart_inventory where char_id={cid}",
        "storage": f"select count(*) from storage where account_id={account}",
        "mail": f"select count(*) from mail where send_id={cid} or dest_id={cid}",
        "pet": f"select count(*) from pet where account_id={account}"}.items()}
    if any(v != "0" for v in counts.values()):
        raise SystemExit(f"the character must start with nothing in these: {counts}")
    sql(f"update `char` set last_map='prontera',last_x=156,last_y=191 where char_id={cid}")
    control = os.path.join(out, "control.json")
    if os.path.exists(control):
        os.remove(control)
    log_path = os.path.join(out, "client.log")
    command = [os.path.abspath(args.client), "--online", "--user", args.user, "--password", args.password,
               "--no-prefs", "--no-bgm", "--mute", "--trace", "--hover-at", "1279,799",
               "--appearance", os.path.abspath(args.appearance), "--control", control, "--control-mode", "input"]
    proc = subprocess.Popen(command, cwd=args.cwd, stdout=open(log_path, "w", encoding="utf-8"),
                            stderr=subprocess.STDOUT)
    report = {"command": command, "checks": {}, "errors": []}
    checks = report["checks"]
    try:
        client = ControlClient(control, connect_timeout=60)
        if not wait_until(lambda: (lambda s: s.get("scene") == "online" and not s.get("loading"))(
                client.state(["scene"])), 60):
            raise RuntimeError("not in game")
        time.sleep(3)
        r = Run(client, out, log_path)
        r.name = name
        for step in (emote, storage_and_cart, mail, lambda r, c: party(r, c, args.party_name), equip, make,
                     capture, wheel_and_warp):
            try:
                step(r, checks)
            except Exception as error:  # keep going: the later steps do not depend on it
                report["errors"].append(f"{getattr(step, '__name__', 'step')}: {error!r}")
        r.say("@jobchange " + saved[0], 2)
    finally:
        if proc.poll() is None:
            proc.terminate()
            proc.wait(timeout=20)
        time.sleep(5)
        values = ",".join(f"`{c}`='{v}'" for c, v in zip(CHAR_COLUMNS, saved))
        sql(f"update `char` set {values} where char_id={cid}")
        sql(f"delete from skill where char_id={cid}")
        for row in filter(None, skills.splitlines()):
            sql(f"insert into skill (char_id,id,lv,flag) values ({cid},{','.join(row.split(chr(9)))})")
        sql(f"delete from inventory where char_id={cid}")
        sql(f"delete from cart_inventory where char_id={cid}")
        sql(f"delete from storage where account_id={account}")
        sql(f"delete from pet where account_id={account}")
        sql(f"delete from party where name='{args.party_name}'")
        report["restored"] = {
            "char": sql(f"select {','.join('`' + c + '`' for c in CHAR_COLUMNS)} from `char` where char_id={cid}"),
            "skills": sql(f"select id,lv,flag from skill where char_id={cid}"),
            "left": sql(f"select (select count(*) from inventory where char_id={cid}),"
                        f"(select count(*) from cart_inventory where char_id={cid}),"
                        f"(select count(*) from storage where account_id={account}),"
                        f"(select count(*) from pet where account_id={account}),"
                        f"(select count(*) from mail where send_id={cid} or dest_id={cid}),"
                        f"(select count(*) from party where name='{args.party_name}')")}
        report["passed"] = bool(checks) and all(checks.values()) and not report["errors"]
        with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
            json.dump(report, f, indent=1, ensure_ascii=False)
        print(json.dumps(report, ensure_ascii=False, indent=1))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
