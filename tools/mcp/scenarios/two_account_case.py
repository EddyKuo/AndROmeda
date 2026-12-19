#!/usr/bin/env python3
"""Two-account live checks (2026-12-08): the two items of the review fix list
(docs/9-archive/92-reviews/922-ro-client-fix-list-2026-12-06.md) that need a second
player. Two clients, the local rathena, a screenshot per step from both.

  trade   A asks B to trade (/trade, CZ_REQ_EXCHANGE_ITEM 0x00e4), B
          accepts in its request box (0x00e6, both get 0x01f5). A drags a
          stack into the trade window: the amount box (purpose 4) opens;
          while it is open the stack is deleted and another item takes the
          same index (@delitem / @item): OK must send nothing and say
          「物品已經變動，請重新操作」 (review cr-1205 P1 / refactor-review
          P1). Then the new stack, amount 3: 0x00e8 goes out, 0x00ea comes
          back, B sees the item with amount 3 (0x0b42). Cancelled with the
          window's 取消 button (0x00ed): both get 0x00ee, both windows close
          and A has its 5 back.
  party   A makes a party (@party), invites B (/invite, B accepts in its
          invite box), opens B's small window from the party menu
          ("add small window"), B runs @heal -3000: A's party data and the
          small window's HP bar follow; B heals back. B leaves from its menu
          (0x0100), A's small window for B goes away; A leaves too.

  python tools/mcp/scenarios/two_account_case.py --client build/ro_client/Release/ro_client.exe \\
      --cwd . --out <tmp>/two_account

Both characters must be offline. Everything the test backend saves for them
(test_backend.py: the character row, items, skills, hotkeys, variables,
achievements, ...) is saved first and put back at the end (offline); joining a
party completes "Let's Party~", so the achievement rows matter. The temporary
party is deleted. report.json holds the checks, the rows read back after the
restore (restored_matches: the columns this case always compared) and
restored_equal (the whole snapshot read again equals the first one).

Against ro_server instead of rathena (PRD M4-1, M0-6):

  RO_TEST_BACKEND=postgres RO_PG_DATABASE=<its database> RO_SERVER_MCP_INFO=<its McpInfoFile> \
  python tools/mcp/scenarios/two_account_case.py --client ... --port <its login port> \
      --a-user ... --a-char-id ... --b-user ... --b-char-id ...
"""
import argparse
import json
import os
import subprocess
import sys
import time

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
from ro_client_mcp import ControlClient, ControlError  # noqa: E402
from mount_case import BACKEND, wait_until  # noqa: E402  (BACKEND: test_backend.get_backend())
from ui_live_checks_case import Run  # noqa: E402

CHAR_COLUMNS = ["class", "base_level", "job_level", "base_exp", "job_exp", "zeny", "skill_point", "status_point",
                "option", "body", "party_id", "last_map", "last_x", "last_y", "hp", "sp", "body_direction"]
KEEPALIVE = "0x0360"  # CZ_REQUEST_TIME, sent on its own timer


def in_game(client):
    """The client is online and done loading. While it loads a map its game thread may not answer in time
    (game_thread_timeout); that counts as "not yet", not as a failure."""
    try:
        s = client.state(["scene"])
    except ControlError as error:
        if error.code == "game_thread_timeout":
            return False
        raise
    return s.get("scene") == "online" and not s.get("loading")


class Side(Run):
    def __init__(self, client, out, log_path, tag):
        super().__init__(client, out, log_path)
        self.tag = tag

    def shot(self, name):
        super().shot(f"{name}_{self.tag}.png")

    def chat(self):
        return self.state("chat").get("chat", [])

    def trade(self):
        return self.windows().get("trade", {})

    def party(self):
        return self.windows().get("party", {"members": []})


def sent_ids(side, since):
    return [line for line in side.lines(since) if "] -> 0x" in line and KEEPALIVE not in line]


def trade(a, b, checks, b_name):
    a.say("@item 501 5", 1.5)
    if not a.windows()["bag"]["visible"]:
        a.key("e", ["alt"], 1)
    a.bag_tab(0)
    sa, sb = a.mark(), b.mark()
    a.say(f"/trade {b_name}", 1)
    box = wait_until(lambda: (lambda w: w if w["trade_box"]["visible"] else None)(b.windows()), 8)
    checks["trade: request sent (0x00e4) and shown on B (0x01f4)"] = (
        a.seen(sa, "-> 0x00e4") and b.seen(sb, "<- 0x01f4") and bool(box))
    b.shot("trade_1_request")
    sa, sb = a.mark(), b.mark()
    b.click(*box["trade_box"]["accept"], pause=1.5)
    opened = wait_until(lambda: a.trade().get("visible") and b.trade().get("visible"), 8)
    checks["trade: accepted (0x00e6), both windows open (0x01f5)"] = (
        b.seen(sb, "-> 0x00e6") and a.seen(sa, "<- 0x01f5") and b.seen(sb, "<- 0x01f5") and bool(opened))
    a.shot("trade_2_open")
    b.shot("trade_2_open")

    frame = a.windows()["window_frames"]["trade"]
    target = (frame[0] + frame[2] * 0.75, frame[1] + 120)  # the hero's side of the list

    # The guard: the stack is replaced while the amount box is open.
    s = a.slot("bag", 501)
    a.drag(s["x"], s["y"], *target)
    amount = a.windows()["amount"]
    checks["trade guard: amount box (purpose 4)"] = amount["visible"] and amount.get("purpose") == 4
    a.shot("trade_3_box")
    a.say("@delitem 501 5")
    a.say("@item 502 5", 1.5)
    replaced = a.slot("bag", 502)
    checks["trade guard: index reused (501 -> 502)"] = bool(replaced) and replaced["index"] == s["index"]
    sa, sb = a.mark(), b.mark()
    a.amount_ok()
    time.sleep(1)
    checks["trade guard: OK after the swap sends nothing"] = not sent_ids(a, sa)
    checks["trade guard: 「物品已經變動」 shown, box closed"] = (
        any("物品已經變動" in line for line in a.chat()) and not a.windows()["amount"]["visible"])
    checks["trade guard: B got no item"] = not b.seen(sb, "<- 0x0b42") and not b.trade().get("theirs")
    a.shot("trade_4_refused")

    # The normal path: 3 of the new stack.
    s = a.slot("bag", 502)
    sa, sb = a.mark(), b.mark()
    a.drag(s["x"], s["y"], *target)
    a.amount_ok(3)
    offered = wait_until(lambda: (lambda t: t if t.get("theirs") else None)(b.trade()), 6) or {}
    mine = a.trade().get("mine", [])
    checks["trade: 3 offered (0x00e8 sent, 0x00ea back)"] = (
        a.seen(sa, "-> 0x00e8") and a.seen(sa, "<- 0x00ea") and
        any(m["item_id"] == 502 and m["amount"] == 3 for m in mine))
    checks["trade: B sees 502 x3 (0x0b42)"] = b.seen(sb, "<- 0x0b42") and any(
        t["item_id"] == 502 and t["amount"] == 3 for t in offered.get("theirs", []))
    left = a.slot("bag", 502)
    checks["trade: 2 left in A's bag"] = bool(left) and left["amount"] == 2
    a.shot("trade_5_offered")
    b.shot("trade_5_offered")

    # Cancel with the window's button.
    sa, sb = a.mark(), b.mark()
    a.click(*a.trade()["buttons"]["cancel"], pause=2)
    closed = wait_until(lambda: not a.trade().get("open") and not b.trade().get("open")
                        and not a.trade().get("visible") and not b.trade().get("visible"), 6)
    checks["trade: cancelled (0x00ed), both closed (0x00ee)"] = (
        a.seen(sa, "-> 0x00ed") and a.seen(sa, "<- 0x00ee") and b.seen(sb, "<- 0x00ee") and bool(closed))
    back = wait_until(lambda: (lambda s: s if s and s["amount"] == 5 else None)(a.slot("bag", 502)), 6)
    checks["trade: A has 502 x5 back, B none"] = bool(back) and not any(
        it["item_id"] == 502 for it in b.windows()["bag"]["slots"])
    a.shot("trade_6_cancelled")
    b.shot("trade_6_cancelled")
    a.say("@delitem 502 5")
    a.key("e", ["alt"], 0.8)


def member_row(side, aid):
    """The party window row of a member (leader first, then by name)."""
    members = side.party()["members"]
    ordered = sorted(members, key=lambda m: (not m["leader"], m["name"]))
    f = side.windows()["window_frames"]["party"]
    row = next(i for i, m in enumerate(ordered) if m["aid"] == aid)
    return f[0] + 52, f[1] + 40 + 40 * row  # party_window.cpp: row_h 40


def party(a, b, checks, party_name, b_name, b_aid, a_aid, report):
    from PIL import Image, ImageChops
    a.say(f"@party {party_name}", 2)
    checks["party made (A)"] = a.party()["name"] == party_name
    sb = b.mark()
    a.say(f"/invite {b_name}", 1.5)
    box = wait_until(lambda: (lambda w: w if w["invite_box"]["visible"] else None)(b.windows()), 8)
    checks["invite shown on B"] = bool(box)
    b.shot("party_1_invite")
    if box:
        b.click(*box["invite_box"]["accept"], pause=2)
    joined = wait_until(lambda: len(a.party()["members"]) == 2 and len(b.party()["members"]) == 2, 8)
    checks["B joined: both see 2 members"] = bool(joined)

    a.key("z", ["alt"], 1.2)
    a.click(*member_row(a, b_aid), button="right", pause=1)
    a.click(*a.hot("social", 1, 18), pause=1.2)  # e_detach: the small window
    mini = [p for p in a.windows()["window_panels"].get("social", []) if p["frame"][2] == 190]
    checks["A: B's small window"] = bool(mini)
    a.key("z", ["alt"], 0.8)  # the party window off, so the small window is clear
    a.shot("party_2_mini")
    crop = None
    if mini:
        x, y, w, h = mini[0]["frame"]
        crop = (int(x), int(y), int(x + w), int(y + h))

    def b_hp():
        m = next((m for m in a.party()["members"] if m["aid"] == b_aid), None)
        return (m["hp"], m["max_hp"]) if m else (0, 0)

    full = b_hp()
    b.say("@heal -3000", 1)
    hurt = wait_until(lambda: (lambda hp: hp if hp[0] and hp[0] < full[0] else None)(b_hp()), 6)
    time.sleep(0.5)
    a.shot("party_3_mini_hurt")
    b.shot("party_3_hurt")
    # B regenerates between the two reads: A's copy must match B's own HP
    # (ZC_NOTIFY_HP_TO_GROUPM), and the drop is about 3000.
    own = b.state("hero")["hero"]["hp"]
    report_hp = {"full": full, "hurt_seen_by_A": hurt, "B_own_hp": own}
    report["party_hp"] = report_hp
    checks["A sees B's HP drop by about 3000, same as B's own"] = bool(hurt) and 2500 <= full[0] - hurt[0] <= 3000 and bool(
        wait_until(lambda: b_hp()[0] == b.state("hero")["hero"]["hp"], 4))
    if crop:
        one = Image.open(os.path.join(a.out, "party_2_mini_A.png")).convert("RGB").crop(crop)
        two = Image.open(os.path.join(a.out, "party_3_mini_hurt_A.png")).convert("RGB").crop(crop)
        checks["A: the small window's bar changed"] = ImageChops.difference(one, two).getbbox() is not None
    b.say("@heal", 1)
    healed = wait_until(lambda: (lambda hp: hp if hp[0] == full[0] else None)(b_hp()), 6)
    checks["A sees B healed back"] = bool(healed)
    a.shot("party_4_mini_healed")

    b.key("z", ["alt"], 1.2)
    b.click(*member_row(b, b_aid), button="right", pause=1)
    b.click(*b.hot("social", 1, 15), pause=1.2)  # e_leave
    b.shot("party_5_question")
    sb = b.mark()
    b.click(*b.hot("social", 2), pause=2)  # yes
    gone = wait_until(lambda: len(a.party()["members"]) == 1, 6)
    mini_left = [p for p in a.windows()["window_panels"].get("social", []) if p["frame"][2] == 190]
    checks["B left (0x0100); A: one member, small window gone"] = (
        b.seen(sb, "-> 0x0100") and bool(gone) and not mini_left)
    a.shot("party_6_b_left")
    b.key("z", ["alt"], 0.6)

    a.key("z", ["alt"], 1.2)
    a.click(*member_row(a, a_aid), button="right", pause=1)
    a.click(*a.hot("social", 1, 15), pause=1.2)
    sa = a.mark()
    a.click(*a.hot("social", 2), pause=2)
    checks["A left (0x0100), no party"] = a.seen(sa, "-> 0x0100") and bool(
        wait_until(lambda: not a.party()["name"], 6))
    a.shot("party_7_a_left")
    a.key("z", ["alt"], 0.6)


def compared(cid, account, snap):
    """What this case always compared after the restore: CHAR_COLUMNS, the bag (item, amount) and the achievement
    rows. Joining a party completes achievement 220005 ("Let's Party~", rathena achievement_update_objective)."""
    bag = snap.get("inventory") or snap.get("item")
    cols = bag["cols"]
    rows = [r for r in bag["rows"] if "container" not in cols or str(r[cols.index("container")]) == "0"]
    items = sorted((str(r[cols.index("nameid")]), str(r[cols.index("amount")])) for r in rows)
    achievements = (snap.get("achievement") or {"rows": []})["rows"]
    return {"char": BACKEND.char_fields(cid, CHAR_COLUMNS), "inventory": items, "achievements": achievements}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--appearance", default="build/appearance_db.json")
    parser.add_argument("--a-user", default="skilltest3")
    parser.add_argument("--a-char-id", type=int, default=150011)
    parser.add_argument("--b-user", default="skilltest4")
    parser.add_argument("--b-char-id", type=int, default=150012)
    parser.add_argument("--password", default="tester")
    parser.add_argument("--party-name", default="TwoAcctCheck")
    parser.add_argument("--steps", default="trade,party")
    parser.add_argument("--port", type=int, help="login port of the server (default: the client's, rathena's 6900)")
    args = parser.parse_args()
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
    BACKEND.set_position(ids[0], 'prontera', 156, 191)
    BACKEND.set_position(ids[1], 'prontera', 157, 191)

    procs, sides = [], []
    report = {"checks": {}, "errors": []}
    checks = report["checks"]
    try:
        for cid, user, tag in ((ids[0], args.a_user, "A"), (ids[1], args.b_user, "B")):
            control = os.path.join(out, f"control_{tag}.json")
            if os.path.exists(control):
                os.remove(control)
            log_path = os.path.join(out, f"client_{tag}.log")
            command = [os.path.abspath(args.client), "--online", "--user", user, "--password", args.password,
                       "--no-prefs", "--no-bgm", "--mute", "--trace", "--hover-at", "1279,799",
                       "--appearance", os.path.abspath(args.appearance), "--control", control,
                       "--control-mode", "input"] + (["--port", str(args.port)] if args.port else [])
            procs.append(subprocess.Popen(command, cwd=args.cwd, stdout=open(log_path, "w", encoding="utf-8"),
                                          stderr=subprocess.STDOUT))
            client = ControlClient(control, connect_timeout=60)
            if not wait_until(lambda: in_game(client), 90):
                raise RuntimeError(f"{tag}: not in game")
            sides.append(Side(client, out, log_path, tag))
        a, b = sides
        time.sleep(4)
        checks["A sees B"] = bool(wait_until(lambda: any(
            u["kind"] == "player" and u["id"] == aids[ids[1]] for u in a.state("units")["units"]), 10))
        a.shot("00_start")
        b.shot("00_start")
        steps = {"trade": lambda: trade(a, b, checks, names[ids[1]]),
                 "party": lambda: party(a, b, checks, args.party_name, names[ids[1]], aids[ids[1]], aids[ids[0]],
                                         report)}
        for name in args.steps.split(","):
            try:
                steps[name]()
            except Exception as error:  # keep going: the other step does not depend on it
                report["errors"].append(f"{name}: {error!r}")
    finally:
        for proc in procs:
            if proc.poll() is None:
                proc.terminate()
                proc.wait(timeout=20)
        BACKEND.wait_offline(ids, 30)
        time.sleep(5)
        BACKEND.delete_party(args.party_name)
        BACKEND.put_back_all([(cid, aids[cid], saved[cid]) for cid in ids])
        after = {cid: BACKEND.snapshot(cid, aids[cid]) for cid in ids}
        report["restored"] = {str(cid): compared(cid, aids[cid], after[cid]) for cid in ids}
        report["restored_matches"] = all(report["restored"][str(cid)] == before[cid] for cid in ids)
        report["restored_equal"] = all(after[cid] == saved[cid] for cid in ids)
        report["party_left"] = int(BACKEND.party_exists(args.party_name))
        report["passed"] = bool(checks) and all(checks.values()) and not report["errors"]
        with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
            json.dump(report, f, indent=1, ensure_ascii=False, default=str)
        print(json.dumps(report, ensure_ascii=False, indent=1, default=str))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
