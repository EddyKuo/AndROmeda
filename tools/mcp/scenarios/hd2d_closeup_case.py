#!/usr/bin/env python3
"""HD-2D dialog close-up occlusion check (docs/development/ro-client-features/hd2d.md §4.8).

Online with skilltest1 (char 150008) through the control socket, at three
Kafra Employees whose script ends the same way (rathena
npc/kafras/functions_kafras.txt F_Kafra default menu, Cancel is the 6th
entry; F_KafEnd close3):

  prontera 146,89 (kafras.txt:289), payon 181,104 (kafras.txt:190),
  geffen 120,62 (kafras.txt:130)

For each: @warp the hero a few cells in front, a shot without the dialog,
click the Kafra, wait for the close-up, a shot and the drawn camera
(canvas.camera, canvas.hd2d), then next -> menu -> Cancel -> close button
(0x0146) and check the close-up is over.

--graphics is handed to the client as is (e.g. "hd2d on" or
"hd2d on;occluderFade alpha"), so the same script makes the before and after
pictures with an older exe. No monster is spawned. Afterwards (offline) the
character's rows are put back and compared with the snapshot
(report.json "restored_equal").

  python tools/mcp/scenarios/hd2d_closeup_case.py --client build/ro_client/Release/ro_client.exe \\
      --graphics "hd2d on" --out <hd-tools>/report/hd2d2/closeup_after
"""
import argparse
import json
import os
import subprocess
import sys
import time

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
REPO_ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))))  # tools/mcp/scenarios/ -> repo root
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from ro_client_mcp import ControlClient  # noqa: E402
from mount_case import sql, wait_until  # noqa: E402
from manual_shots_case import Run, click_unit, npc_near, put_back, snapshot  # noqa: E402

# (map, kafra cell, hero cells to try)
SITES = [
    ("prontera", (146, 89), [(146, 84), (146, 85)]),
    ("payon", (181, 104), [(181, 99), (180, 99), (182, 99), (181, 100)]),
    ("geffen", (120, 62), [(120, 57), (119, 57), (121, 57), (120, 58)]),
]


def camera(r):
    return r.state("canvas")["canvas"]["camera"]


def site(r, checks, report, name, kafra, cells):
    for cell in cells:
        r.warp(name, cell)
        if r.hero_cell() == cell:
            break
    report["sites"][name] = {"hero": list(r.hero_cell())}
    npc = wait_until(lambda: npc_near(r, kafra), 8)
    checks[f"{name}: kafra in sight"] = npc is not None and npc["cell"] == list(kafra)
    if not npc:
        return
    time.sleep(1.0)
    r.shot(f"{name}_0_before.png", "before the dialog")
    mark = r.mark()
    click_unit(r, npc)
    checks[f"{name}: first page"] = r.wait_seen(mark, "npc next", 8)
    time.sleep(1.5)
    s = r.state("canvas")["canvas"]
    report["sites"][name]["during"] = {"camera": s["camera"], "hd2d": s.get("hd2d")}
    r.shot(f"{name}_1_closeup.png", "dialog close-up")
    mark = r.mark()
    r.key("Return", None, 0.3)  # next
    checks[f"{name}: menu"] = r.wait_seen(mark, "npc menu", 6)
    time.sleep(0.8)
    mark = r.mark()
    for _ in range(5):
        r.key("Down", None, 0.15)
    r.key("Return", None, 0.3)  # Cancel (functions_kafras.txt:142, the 6th entry)
    checks[f"{name}: script closed (0x00b6)"] = r.wait_seen(mark, "<- 0x00b6", 6)
    time.sleep(0.8)
    mark = r.mark()
    r.key("Return", None, 0.5)  # close button
    checks[f"{name}: close button sent (0x0146)"] = r.wait_seen(mark, "-> 0x0146", 6)
    time.sleep(1.5)
    after = camera(r)
    report["sites"][name]["after"] = after
    checks[f"{name}: dialog gone"] = not r.state("windows").get("npc_dialog")
    checks[f"{name}: close-up over"] = not after["close_up"]


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", default=REPO_ROOT)
    parser.add_argument("--out", required=True)
    parser.add_argument("--graphics", default="hd2d on")
    parser.add_argument("--sites", default="prontera,payon,geffen")
    parser.add_argument("--user", default="skilltest1")
    parser.add_argument("--password", default="tester")
    parser.add_argument("--char-name", default="SkillTest1")
    parser.add_argument("--char-id", type=int, default=150008)
    parser.add_argument("--appearance", default="build/appearance_db.json")
    args = parser.parse_args()
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    cid = args.char_id
    account = sql(f"select account_id from `char` where char_id={cid}")
    if sql(f"select online from `char` where char_id={cid}") != "0":
        raise SystemExit("the character must be offline")
    report = {"graphics": args.graphics, "checks": {}, "errors": [], "shots": {}, "sites": {}}
    checks = report["checks"]
    snap = snapshot(cid, account)
    with open(os.path.join(out, "snapshot.json"), "w", encoding="utf-8") as f:
        json.dump(snap, f, indent=1, ensure_ascii=False)
    control = os.path.join(out, "control.json")
    if os.path.exists(control):
        os.remove(control)
    log_path = os.path.join(out, "client.log")
    command = [args.client, "--online", "--user", args.user, "--password", args.password, "--char", args.char_name,
               "--no-prefs", "--no-bgm", "--mute", "--trace", "--appearance", args.appearance,
               "--graphics", args.graphics, "--control", control, "--control-mode", "input"]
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
        wanted = args.sites.split(",")
        for name, kafra, cells in SITES:
            if name in wanted:
                site(r, checks, report, name, kafra, cells)
        r.warp("prontera", (146, 84))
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
    print(json.dumps({k: report.get(k) for k in ("checks", "errors", "restored_equal", "passed")},
                     ensure_ascii=False, indent=1))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
