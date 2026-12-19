#!/usr/bin/env python3
"""PRD M4-3 side by side (2026-12-12): the everyday flows with two real clients, run once against rAthena and once
against ro_server (ro_server/tools/gate/m43_side_by_side.py runs both and compares). Every step takes screenshots
from both clients and keeps the packets each client sent and received in that step (the --trace log), so the two
runs can be compared packet by packet.

  login    both clients log in (the trace from the start of the log to "in game")
  shop     A buys one item from the Gift Merchant (prontera 105,87) and sells it back
  kafra    A at the Kafra (prontera 146,89): Save; Use Storage (put 2 Red Potions in, take them out, close);
           Use Teleport Service (the first destination), then @warp back; every dialog walked to its end
  party    two_account_case.party: @party, /invite, the small window, @heal -3000, both leave
  trade    A offers 2 Red Potions and 100z, both lock and commit; B has them
  vending  A turns Merchant (@jobchange 5, @allskill, @cart 1), opens a shop from the cart (F1 = MC_VENDING) with
           2 Red Potions at 150z; B clicks the shop sign and buys 1
  guild, chat, friends, buystore, search
           the social windows, m43_social_case.py (2026-12-16)
  gstorage, friendstate, vendsearch
           guild storage, a friend logging out and in, the store search finding a vending shop
           (m43_social_case.py, live batch 22)

  python tools/mcp/scenarios/m43_flows_case.py --client dist/ro_client.exe --cwd . --out <dir> \\
      --a-user m43a --a-char-id N --b-user m43b --b-char-id M [--port P] [--steps shop,kafra,party,trade,vending]

As two_account_case.py: both characters must be offline; everything the test backend saves for them is saved first
and put back at the end (report.json restored_equal). RO_TEST_BACKEND / RO_PG_DATABASE / RO_SERVER_MCP_INFO pick
ro_server's database as there. report.json has "checks", "errors" and "trace": step -> side -> ["-> 0x...", ...].
"""
import argparse
import json
import os
import subprocess
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, ".."))
from ro_client_mcp import ControlClient  # noqa: E402
from mount_case import BACKEND, wait_until  # noqa: E402
from two_account_case import KEEPALIVE, Side, compared, in_game, party  # noqa: E402
import m43_social_case as social  # noqa: E402  (2026-12-16: guild, chat, friends, buystore, search)

SHOP_NPC, SHOP_SPOT = (105, 87), (105, 84)      # Gift Merchant#prt (npc/merchants/shops.txt:248)
KAFRA_NPC, KAFRA_SPOT = (146, 89), (146, 86)    # kaf_prontera5 (npc/kafras/kafras.txt:289)
# F_Kafra's default menu (npc/kafras/functions_kafras.txt:141): picked by position, the client may translate the text
K_SAVE, K_STORAGE, K_TELEPORT, K_CANCEL = 0, 1, 2, 5
POTION = 501


def packets(side, since):
    return [line.strip() for line in side.lines(since)
            if ("] -> 0x" in line or "] <- 0x" in line) and KEEPALIVE not in line]


def frame(side, *names):
    frames = side.windows().get("window_frames", {})
    return next((frames[n] for n in names if n in frames), None)


def centre(rect):
    return rect[0] + rect[2] / 2, rect[1] + rect[3] / 2


def warp(side, where, cell):
    side.say(f"@warp {where} {cell[0]} {cell[1]}", 1.5)
    wait_until(lambda: in_game(side.c), 30)
    time.sleep(2.5)


def npc_at(side, cell):
    def find():
        for u in side.state("units").get("units", []):
            if u.get("kind") == "npc" and u.get("cell") == list(cell):
                return u
        return None
    return wait_until(find, 8)


def click_unit(side, unit, pause=1.5):
    l, t, r, b = unit["box"]
    side.click((l + r) / 2, (t + b) / 2, pause=pause)


def npc_state(side):
    w = side.windows()
    return w.get("npc_dialog"), w.get("npc", {})


def walk_dialog(side, picks, until=None, limit=40):
    """Answers the NPC dialog to its end: Return on next / close, the menu entry at the next position of `picks`
    (the last entry, the script's own Cancel, when none is left). Stops when the dialog is gone or `until()`."""
    picks = list(picks)
    for _ in range(limit):
        if until and until():
            return True
        visible, st = npc_state(side)
        wait = st.get("wait", "none")
        if not visible and wait == "none":
            return True
        if wait == "menu":
            options = st.get("options", [])
            want = picks.pop(0) if picks else len(options) - 1
            want = min(want, len(options) - 1)
            here = (st.get("selected") or 0) - 1  # npc_dialog.hpp: 1-based, 0 = nothing highlighted yet
            for _ in range(abs(want - here)):
                side.key("Down" if want > here else "Up", pause=0.12)
            side.key("Return", pause=1.0)
        elif wait in ("next", "close"):
            side.key("Return", pause=0.9)
        else:
            time.sleep(0.5)
    return False


def amount_box(side, purpose):
    return wait_until(lambda: (lambda a: a if a.get("visible") and a.get("purpose") == purpose else None)(
        side.windows()["amount"]), 5)


def shop_state(side):
    return side.windows().get("shop", {})


def shop(a, checks):
    a.say("@zeny 20000", 1)
    warp(a, "prontera", SHOP_SPOT)
    npc = npc_at(a, SHOP_NPC)
    checks["shop: merchant in sight"] = bool(npc)
    if not npc:
        return
    sa = a.mark()
    click_unit(a, npc)
    s = wait_until(lambda: (lambda s: s if s.get("visible") and s.get("mode") == "choose" else None)(shop_state(a)), 6)
    checks["shop: buy or sell (0x00c4)"] = bool(s) and a.seen(sa, "<- 0x00c4")
    a.shot("shop_1_choose")
    if not s:
        return
    a.click(*s["buy"], pause=1.5)
    s = wait_until(lambda: (lambda s: s if s.get("mode") == "buy" and s.get("rows") else None)(shop_state(a)), 6)
    checks["shop: buy list (0x00c5 -> 0x0b77)"] = bool(s) and a.seen(sa, "-> 0x00c5") and a.seen(sa, "<- 0x0b77")
    a.shot("shop_2_buy_list")
    if not s:
        return
    row = s["rows"][0]
    item = row["item_id"]
    a.click(row["x"], row["y"], pause=1)
    if amount_box(a, 1):
        a.amount_ok(1)
    sa = a.mark()
    a.click(*shop_state(a)["ok"], pause=2)
    checks["shop: bought (0x00c8 -> 0x00ca)"] = a.seen(sa, "-> 0x00c8") and bool(
        wait_until(lambda: a.seen(sa, "<- 0x00ca"), 6))
    a.shot("shop_3_bought")
    if shop_state(a).get("visible"):
        a.key("Escape", pause=1)

    sa = a.mark()
    click_unit(a, npc)
    s = wait_until(lambda: (lambda s: s if s.get("visible") and s.get("mode") == "choose" else None)(shop_state(a)), 6)
    if not s:
        checks["shop: sell list"] = False
        return
    a.click(*s["sell"], pause=1.5)
    s = wait_until(lambda: (lambda s: s if s.get("mode") == "sell" and s.get("rows") else None)(shop_state(a)), 6)
    row = next((r for r in (s or {}).get("rows", []) if r["item_id"] == item and "x" in r), None)
    checks["shop: sell list has it (0x00c7)"] = bool(row) and a.seen(sa, "<- 0x00c7")
    a.shot("shop_4_sell_list")
    if not row:
        a.key("Escape", pause=1)
        return
    a.click(row["x"], row["y"], pause=1)
    if amount_box(a, 1):
        a.amount_ok(1)
    sa = a.mark()
    a.click(*shop_state(a)["ok"], pause=2)
    checks["shop: sold (0x00c9 -> 0x00cb)"] = a.seen(sa, "-> 0x00c9") and bool(
        wait_until(lambda: a.seen(sa, "<- 0x00cb"), 6))
    a.shot("shop_5_sold")
    if shop_state(a).get("visible"):
        a.key("Escape", pause=1)


def kafra(a, checks, report):
    a.say(f"@item {POTION} 3", 1)
    a.say("@zeny 20000", 1)  # the storage fee (40z) and the teleport (600z and up)
    a.say("@allskill", 1)  # F_CanOpenStorage wants NV_BASIC 6 (npc/other/Global_Functions.txt:618)
    warp(a, "prontera", KAFRA_SPOT)
    npc = npc_at(a, KAFRA_NPC)
    checks["kafra: in sight"] = bool(npc)
    if not npc:
        return
    # Save
    click_unit(a, npc)
    a.shot("kafra_1_welcome")
    checks["kafra save: dialog walked to its end"] = walk_dialog(a, [K_SAVE])
    a.shot("kafra_2_saved")

    # Storage: put 2 in, take 2 out, close it, then Cancel
    sa = a.mark()
    click_unit(a, npc)
    opened = walk_dialog(a, [K_STORAGE], until=lambda: a.windows()["storage"]["visible"])
    checks["kafra storage: opened (0x00f2 + list)"] = opened and a.windows()["storage"]["visible"] and a.seen(
        sa, "<- 0x00f2")
    a.shot("kafra_3_storage")
    if a.windows()["storage"]["visible"]:
        if not a.windows()["bag"]["visible"]:
            a.key("e", ["alt"], 1)
        s = a.slot("bag", POTION)
        store = frame(a, "storage")
        if s and store:
            sa = a.mark()
            a.drag(s["x"], s["y"], *centre(store))
            if amount_box(a, 3):
                a.amount_ok(2)
            got = wait_until(lambda: a.slot("storage", POTION), 5)
            checks["kafra storage: put 2 (0x0364 -> 0x0b44)"] = bool(got) and got["amount"] >= 2 and a.seen(
                sa, "-> 0x0364")
            a.shot("kafra_4_stored")
            bag = frame(a, "bag", "inventory")
            if got and bag:
                sa = a.mark()
                a.drag(got["x"], got["y"], *centre(bag))
                if amount_box(a, 2):
                    a.amount_ok(2)
                back = wait_until(lambda: (lambda s: s if s and s["amount"] >= 3 else None)(a.slot("bag", POTION)), 5)
                checks["kafra storage: took 2 back (0x0365 -> 0x00f6)"] = bool(back) and a.seen(sa, "-> 0x0365")
                a.shot("kafra_5_taken")
        sa = a.mark()
        a.key("Escape", pause=1.2)
        checks["kafra storage: closed (0x0193 -> 0x00f8)"] = a.seen(sa, "-> 0x0193") and bool(
            wait_until(lambda: a.seen(sa, "<- 0x00f8"), 5))
    checks["kafra storage: dialog walked to its end"] = walk_dialog(a, [])
    a.shot("kafra_6_storage_done")

    # Teleport: the first destination
    start_map = a.state("scene").get("map")
    click_unit(a, npc)
    warped = walk_dialog(a, [K_TELEPORT, 0], until=lambda: a.state("scene").get("map") not in (start_map, None))
    wait_until(lambda: in_game(a.c), 30)
    time.sleep(2.5)
    where = a.state("scene").get("map")
    report["kafra_teleport"] = {"from": start_map, "to": where}
    checks["kafra teleport: on another map"] = warped and where not in (start_map, None)
    a.shot("kafra_7_teleported")
    report["kafra_teleport"]["dialog_left_open"] = bool(npc_state(a)[0])
    walk_dialog(a, [], limit=4)
    warp(a, "prontera", KAFRA_SPOT)


def beside(a, b):
    """A next to B on prontera 150,150 / 151,150: trading wants them close, vending wants no NPC within
    min_npc_vendchat_distance (3; prontera 156,191 has ten NPCs around it)."""
    warp(a, "prontera", (150, 150))
    warp(b, "prontera", (151, 150))


def trade(a, b, checks, b_name):
    beside(a, b)
    a.say(f"@item {POTION} 2", 1)
    a.say("@zeny 1000", 1)
    if not a.windows()["bag"]["visible"]:
        a.key("e", ["alt"], 1)
    a.bag_tab(0)
    sa, sb = a.mark(), b.mark()
    a.say(f"/trade {b_name}", 1)
    box = wait_until(lambda: (lambda w: w if w["trade_box"]["visible"] else None)(b.windows()), 8)
    checks["trade: request (0x00e4 -> 0x01f4)"] = a.seen(sa, "-> 0x00e4") and b.seen(sb, "<- 0x01f4") and bool(box)
    if not box:
        return
    b.click(*box["trade_box"]["accept"], pause=1.5)
    opened = wait_until(lambda: a.trade().get("visible") and b.trade().get("visible"), 8)
    checks["trade: both windows open (0x01f5)"] = bool(opened)
    if not opened:
        return
    f = frame(a, "trade")
    s = a.slot("bag", POTION)
    a.drag(s["x"], s["y"], f[0] + f[2] * 0.75, f[1] + 120)
    if amount_box(a, 4):
        a.amount_ok(2)
    a.click(*a.trade()["buttons"]["zeny"], pause=1)
    if amount_box(a, 5):
        a.amount_ok(100)
    offered = wait_until(lambda: (lambda t: t if t.get("theirs") else None)(b.trade()), 6)
    checks["trade: B sees the potions"] = bool(offered)
    a.shot("trade_1_offered")
    b.shot("trade_1_offered")
    sa, sb = a.mark(), b.mark()
    a.click(*a.trade()["buttons"]["lock"], pause=1)
    b.click(*b.trade()["buttons"]["lock"], pause=1.5)
    locked = wait_until(lambda: a.trade().get("their_lock") and b.trade().get("their_lock"), 6)
    checks["trade: both locked (0x00eb -> 0x00ec)"] = bool(locked) and a.seen(sa, "-> 0x00eb") and b.seen(sb, "-> 0x00eb")
    a.shot("trade_2_locked")
    sa, sb = a.mark(), b.mark()
    a.click(*a.trade()["buttons"]["commit"], pause=1)
    b.click(*b.trade()["buttons"]["commit"], pause=2)
    done = wait_until(lambda: a.seen(sa, "<- 0x00f0") and b.seen(sb, "<- 0x00f0"), 8)
    if not b.windows()["bag"]["visible"]:
        b.key("e", ["alt"], 1)
    b.bag_tab(0)
    got = wait_until(lambda: b.slot("bag", POTION), 6)
    checks["trade: done (0x00ef -> 0x00f0), B has the potions"] = bool(done) and bool(got)
    a.shot("trade_3_done")
    b.shot("trade_3_done")


def vending(a, b, checks, a_aid):
    beside(a, b)
    b.say("@zeny 1000", 1)  # the price (the test characters start with no zeny; 0x0135 result 1 otherwise)
    for line in ("@jobchange 5", "@allskill", "@cart 1", "@heal"):
        a.say(line, 1.5)
    sa = a.mark()
    a.key("F1", pause=1.5)
    s = wait_until(lambda: (lambda s: s if s.get("visible") and s.get("vend") == 1 else None)(shop_state(a)), 8)
    checks["vending: setup from the cart (0x012d)"] = bool(s) and a.seen(sa, "<- 0x012d")
    a.shot("vend_1_setup")
    if not s:
        return
    row = next((r for r in s["rows"] if r["item_id"] == POTION and "x" in r), None)
    if not row:
        checks["vending: potion in the cart"] = False
        a.key("Escape", pause=1)
        return
    a.click(row["x"], row["y"], pause=1)
    if amount_box(a, 8):
        a.amount_ok(2)
    if amount_box(a, 9):
        # the price box starts with a longer number than amount_ok's six BackSpaces clear (the first run asked
        # 1,000,000 z, more than B had: 0x0135 on both servers)
        for _ in range(10):
            a.key("BackSpace", pause=0.05)
        a.amount_ok(150)
    sa = a.mark()
    a.click(*shop_state(a)["ok"], pause=2)
    checks["vending: opened (0x01b2 -> 0x0b40)"] = a.seen(sa, "-> 0x01b2") and bool(
        wait_until(lambda: a.seen(sa, "<- 0x0b40"), 6))
    a.shot("vend_2_open")
    sign = wait_until(lambda: next((g for g in shop_state(b).get("signs", []) if g["vend"] and g["id"] == a_aid), None), 8)
    checks["vending: B sees the sign (0x0131)"] = bool(sign)
    b.shot("vend_3_sign")
    if not sign:
        return
    sb = b.mark()
    b.click(sign["x"], sign["y"], pause=1.5)
    s = wait_until(lambda: (lambda s: s if s.get("visible") and s.get("vend") == 2 and s.get("rows") else None)(
        shop_state(b)), 6)
    checks["vending: B browses (0x0130 -> 0x0b3d)"] = bool(s) and b.seen(sb, "-> 0x0130") and b.seen(sb, "<- 0x0b3d")
    b.shot("vend_4_list")
    if not s:
        return
    row = s["rows"][0]
    b.click(row["x"], row["y"], pause=1)
    if amount_box(b, 1):
        b.amount_ok(1)
    sa, sb = a.mark(), b.mark()
    b.click(*shop_state(b)["ok"], pause=2)
    if not b.windows()["bag"]["visible"]:
        b.key("e", ["alt"], 1)
    b.bag_tab(0)
    bought = wait_until(lambda: b.slot("bag", POTION) and a.seen(sa, "<- 0x09e5"), 8)
    checks["vending: B bought 1 (0x0801), A told (0x09e5)"] = bool(bought) and b.seen(sb, "-> 0x0801")
    a.shot("vend_5_sold")
    b.shot("vend_5_bought")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--client", required=True)
    ap.add_argument("--cwd", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--appearance", default="build/appearance_db.json")
    ap.add_argument("--a-user", required=True)
    ap.add_argument("--a-char-id", type=int, required=True)
    ap.add_argument("--b-user", required=True)
    ap.add_argument("--b-char-id", type=int, required=True)
    ap.add_argument("--password", default="tester")
    ap.add_argument("--party-name", default="M43Check")
    ap.add_argument("--steps", default="shop,kafra,party,trade,vending")
    ap.add_argument("--port", type=int)
    args = ap.parse_args()
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    ids = [args.a_char_id, args.b_char_id]
    if BACKEND.online_count(ids):
        raise SystemExit("both characters must be offline")
    if BACKEND.party_exists(args.party_name):
        raise SystemExit(f"a party named {args.party_name} exists already")
    names = {cid: BACKEND.char_name(cid) for cid in ids}
    aids = {cid: int(BACKEND.account_of(cid)) for cid in ids}
    saved = {cid: BACKEND.snapshot(cid, aids[cid]) for cid in ids}
    before = {cid: compared(cid, aids[cid], saved[cid]) for cid in ids}
    with open(os.path.join(out, "snapshot.json"), "w", encoding="utf-8") as f:
        json.dump({"backend": BACKEND.name, **{str(k): v for k, v in saved.items()}}, f, ensure_ascii=False, indent=1,
                  default=str)
    BACKEND.set_position(ids[0], "prontera", 156, 191)
    BACKEND.set_position(ids[1], "prontera", 157, 191)
    BACKEND.set_hotkey(ids[0], 0, 1, 41, 10)   # F1: MC_VENDING (the vending step)
    BACKEND.add_cart_items(ids[0], ("nameid", "amount", "identify"), [(POTION, 5, 1)])

    procs, sides = [], []
    report = {"backend": BACKEND.name, "checks": {}, "errors": [], "trace": {}}
    checks = report["checks"]

    def launch(user, tag, log_name):
        control = os.path.join(out, f"control_{log_name}.json")
        if os.path.exists(control):
            os.remove(control)
        log_path = os.path.join(out, f"client_{log_name}.log")
        command = [os.path.abspath(args.client), "--online", "--user", user, "--password", args.password,
                   "--no-prefs", "--no-bgm", "--mute", "--trace", "--hover-at", "1279,799",
                   "--appearance", os.path.abspath(args.appearance), "--control", control,
                   "--control-mode", "input"] + (["--port", str(args.port)] if args.port else [])
        procs.append(subprocess.Popen(command, cwd=args.cwd, stdout=open(log_path, "w", encoding="utf-8"),
                                      stderr=subprocess.STDOUT))
        client = ControlClient(control, connect_timeout=60)
        if not wait_until(lambda: in_game(client), 90):
            raise RuntimeError(f"{tag}: not in game")
        return Side(client, out, log_path, tag)

    relaunches = [0]

    def relaunch_b(between):
        """friendstate (live batch 22): B's client closed (its process ended, as a player closing the window), then
        started again with a new log (client_B2.log ...) and back in game."""
        nonlocal b
        proc = procs[1] if relaunches[0] == 0 else procs[-1]
        proc.terminate()
        proc.wait(timeout=20)
        BACKEND.wait_offline([ids[1]], 30)
        between()
        relaunches[0] += 1
        b = launch(args.b_user, "B", f"B{relaunches[0] + 1}")
        time.sleep(4)
        return b

    try:
        for user, tag in ((args.a_user, "A"), (args.b_user, "B")):
            sides.append(launch(user, tag, tag))
        a, b = sides
        time.sleep(4)
        report["trace"]["login"] = {"A": packets(a, 0), "B": packets(b, 0)}
        checks["login: both in game"] = True
        a.shot("00_login")
        b.shot("00_login")
        steps = {"shop": lambda: shop(a, checks),
                 "kafra": lambda: kafra(a, checks, report),
                 # side by side first: rathena sends a party mate's HP to the members in sight only
                 # (clif_party_hp, PARTY_AREA_WOS), and the Kafra step leaves A by the Kafra
                 "party": lambda: (beside(a, b), party(a, b, checks, args.party_name, names[ids[1]], aids[ids[1]],
                                                       aids[ids[0]], report)),
                 "trade": lambda: trade(a, b, checks, names[ids[1]]),
                 "vending": lambda: vending(a, b, checks, aids[ids[0]]),
                 "guild": lambda: social.guild(a, b, checks, names[ids[1]]),
                 "chat": lambda: social.chat(a, b, checks),
                 "friends": lambda: social.friends(a, b, checks, names[ids[0]], names[ids[1]]),
                 "buystore": lambda: social.buystore(a, b, checks, aids[ids[0]]),
                 "search": lambda: social.search(a, b, checks),
                 "gstorage": lambda: social.gstorage(a, b, checks, names[ids[1]], report),
                 "friendstate": lambda: social.friendstate(a, b, checks, names[ids[0]], names[ids[1]], relaunch_b, report),
                 "vendsearch": lambda: social.vendsearch(a, b, checks, aids[ids[0]], vending)}
        for name in args.steps.split(","):
            sa, sb = a.mark(), b.mark()
            try:
                steps[name]()
            except Exception as error:  # keep going: the next step does not depend on it
                report["errors"].append(f"{name}: {error!r}")
            time.sleep(1)
            before_b = sides[1]
            # a relaunched B (friendstate): the old client's part of the step; the new one's login is not compared
            report["trace"][name] = {"A": packets(a, sa), "B": packets(before_b if b is not before_b else b, sb)}
            sides[1] = b
    finally:
        for proc in procs:
            if proc.poll() is None:
                proc.terminate()
                proc.wait(timeout=20)
        BACKEND.wait_offline(ids, 30)
        time.sleep(5)
        BACKEND.delete_party(args.party_name)
        social.cleanup()
        BACKEND.put_back_all([(cid, aids[cid], saved[cid]) for cid in ids])
        after = {cid: BACKEND.snapshot(cid, aids[cid]) for cid in ids}
        report["restored_matches"] = all(compared(cid, aids[cid], after[cid]) == before[cid] for cid in ids)
        report["restored_equal"] = all(after[cid] == saved[cid] for cid in ids)
        report["passed"] = bool(checks) and all(checks.values()) and not report["errors"]
        with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
            json.dump(report, f, indent=1, ensure_ascii=False, default=str)
        print(json.dumps({k: report[k] for k in ("checks", "errors", "passed", "restored_equal")}, ensure_ascii=False,
                         indent=1, default=str))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
