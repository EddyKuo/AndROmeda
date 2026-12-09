#!/usr/bin/env python3
"""Item tooltips in the bag and the equipment window (item_tooltip.hpp).

Online with skilltest2 / SkillTest2 (char_id 150009) by default; the
character must be offline. It gives itself a Red Potion stack and a Cotton
Shirt and a costume whose description holds a <NAVI> link (@item), opens the bag (Alt+E), rests the mouse on each and takes a
shot (the costume also with its item information window, right click), puts the shirt on (double-click), opens the equipment window (Alt+Q)
and rests the mouse on the shirt's row (state windows.equip, the worn rows).
The shots are Gravity's art: they stay in OUT, out of git. Afterwards
(offline) every row of the character's tables this can touch is put back and
compared with the snapshot (report.json "restored_equal").

  python tools/mcp/scenarios/item_tooltip_case.py --client build/ro_client/Release/ro_client.exe --out OUT
"""
import argparse
import json
import os
import subprocess
import sys
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import manual_shots_case as m  # noqa: E402  (snapshot, put_back, Run, sql)

REPO_ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))))
POTION, SHIRT = 501, 2301  # Red Potion, Cotton Shirt (rathena item_db)
NAVI_ITEM = 20988  # a costume whose twRO description has a <NAVI> link (ui_partials.tsv)


def rest_on(r, x, y, name):
    """Moves the mouse onto (x, y) in two steps, as a user does, and shoots."""
    r.mouse("move", x - 6, y - 6, pause=0.2)
    r.mouse("move", x, y, pause=0.8)
    r.shot(name + ".png")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", default=REPO_ROOT)
    parser.add_argument("--out", required=True)
    parser.add_argument("--user", default="skilltest2")
    parser.add_argument("--password", default="tester")
    parser.add_argument("--char-name", default="SkillTest2")
    parser.add_argument("--char-id", type=int, default=150009)
    parser.add_argument("--appearance", default="build/appearance_db.json")
    args = parser.parse_args()
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    client_exe = os.path.abspath(args.client)
    report = {"checks": {}, "errors": [], "shots": {}}
    checks = report["checks"]

    cid = args.char_id
    account = m.sql(f"select account_id from `char` where char_id={cid}")
    if m.sql(f"select online from `char` where char_id={cid}") != "0":
        raise SystemExit("the character must be offline")
    snap = m.snapshot(cid, account)
    control = os.path.join(out, "control.json")
    if os.path.exists(control):
        os.remove(control)
    log_path = os.path.join(out, "client.log")
    proc = subprocess.Popen([client_exe, "--online", "--user", args.user, "--password", args.password,
                             "--char", args.char_name, "--no-prefs", "--no-bgm", "--mute",
                             "--appearance", args.appearance, "--control", control, "--control-mode", "input"],
                            cwd=args.cwd, stdout=open(log_path, "w", encoding="utf-8"), stderr=subprocess.STDOUT)
    try:
        client = m.ControlClient(control, connect_timeout=90)
        if not m.wait_until(lambda: (lambda s: s.get("scene") == "online" and not s.get("loading"))(
                client.state(["scene"])), 90):
            raise RuntimeError("not in game")
        time.sleep(3)
        r = m.Run(client, out, log_path, report)
        r.say(f"@item {POTION} 3", 0.5)
        r.say(f"@item {SHIRT} 1", 0.5)
        r.say(f"@item {NAVI_ITEM} 1", 1.0)
        r.key("E", ["alt"], 1.0)

        slots = r.state("windows").get("bag", {}).get("slots", [])  # the first tab (items)
        potion = next((s for s in slots if s["item_id"] == POTION), None)
        checks["potion in the bag"] = potion is not None
        if potion:
            rest_on(r, potion["x"], potion["y"], "bag_potion")
        # The bag's second tab (equipment): the tab row under the title bar
        # (InventoryWindow::pick: title_h, then tabs of (width - 2 pad) / 4).
        bag_frame = r.frames().get("inventory")
        if bag_frame:
            r.click(bag_frame[0] + bag_frame[2] * 0.37, bag_frame[1] + 34, pause=0.8)
        shirt = next((s for s in r.state("windows").get("bag", {}).get("slots", []) if s["item_id"] == SHIRT), None)
        checks["shirt in the bag"] = shirt is not None
        navi = next((s for s in r.state("windows").get("bag", {}).get("slots", []) if s["item_id"] == NAVI_ITEM), None)
        checks["NAVI item in the bag"] = navi is not None
        if navi:
            rest_on(r, navi["x"], navi["y"], "bag_navi")  # the link's label, no <NAVI> / <INFO>
            r.click(navi["x"], navi["y"], pause=1.0, button="right")  # the item information window
            r.shot("iteminfo_navi.png")
            r.key("Escape", None, 0.6)
        if shirt:
            rest_on(r, shirt["x"], shirt["y"], "bag_shirt")
            r.click(shirt["x"], shirt["y"], pause=1.5, clicks=2)  # put it on
        r.key("E", ["alt"], 0.6)
        r.key("Q", ["alt"], 1.0)
        equip = r.state("windows").get("equip", {})
        report["equip"] = equip
        row = next((s for s in equip.get("slots", []) if s["item_id"] == SHIRT), None)
        checks["shirt worn, row in the equipment window"] = row is not None
        if row:
            rest_on(r, row["x"], row["y"], "equip_shirt")
        r.key("Q", ["alt"], 0.6)
    except Exception as error:
        report["errors"].append(repr(error))
    finally:
        if proc.poll() is None:
            proc.terminate()
            proc.wait(timeout=20)
        m.wait_until(lambda: m.sql(f"select online from `char` where char_id={cid}") == "0", 30)
        time.sleep(3)
        m.put_back(cid, account, snap)
        report["restored_equal"] = m.snapshot(cid, account) == snap

    report["passed"] = all(checks.values()) and not report["errors"] and report["restored_equal"]
    with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, indent=1, ensure_ascii=False)
    print(json.dumps({k: report[k] for k in ("checks", "errors", "restored_equal", "passed")},
                     ensure_ascii=False, indent=1))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
